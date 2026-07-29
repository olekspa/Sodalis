using System.Text.Json;
using Microsoft.Win32;

namespace Sodalis.Configuration;

public sealed record InstallationCandidates(
    string? GameExecutablePath,
    string? OwmlLauncherPath,
    string? Source);

public static class InstallationDiscovery
{
    public static InstallationCandidates Detect()
    {
        var owml = DetectFromOwmlRoot(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OuterWildsModManager"));
        if (owml.GameExecutablePath is not null)
        {
            return owml;
        }

        var steam = DetectSteam();
        if (steam is not null)
        {
            return new InstallationCandidates(
                steam,
                owml.OwmlLauncherPath,
                "Steam");
        }

        var epic = DetectEpic();
        return new InstallationCandidates(
            epic,
            owml.OwmlLauncherPath,
            epic is null ? null : "Epic Games");
    }

    public static InstallationCandidates DetectFromOwmlRoot(string managerRoot)
    {
        if (!Directory.Exists(managerRoot))
        {
            return new InstallationCandidates(null, null, null);
        }

        var installations = Directory
            .EnumerateFiles(
                managerRoot,
                "OWML.Launcher.exe",
                SearchOption.AllDirectories)
            .Select(
                launcher => new OwmlInstallation(
                    launcher,
                    ReadOwmlGameExecutable(launcher),
                    ReadOwmlVersion(Path.GetDirectoryName(launcher))))
            .OrderByDescending(
                static installation =>
                    File.GetLastWriteTimeUtc(installation.Launcher))
            .ToList();
        if (installations.Count == 0)
        {
            return new InstallationCandidates(null, null, null);
        }

        var withGame = installations
            .Where(static installation => installation.GameExecutable is not null)
            .ToList();
        var matching = withGame.FirstOrDefault(
            installation =>
            {
                var installedVersion = ReadInstalledOwmlVersion(
                    installation.GameExecutable!);
                return installedVersion is not null
                    && string.Equals(
                        installedVersion,
                        installation.OwmlVersion,
                        StringComparison.OrdinalIgnoreCase);
            });
        var selected = matching
            ?? withGame.FirstOrDefault()
            ?? installations[0];

        return new InstallationCandidates(
            selected.GameExecutable,
            selected.Launcher,
            selected.GameExecutable is null ? null : "OWML");
    }

    private static string? ReadOwmlGameExecutable(string launcher)
    {
        var directory = Path.GetDirectoryName(launcher);
        if (directory is null)
        {
            return null;
        }

        var config = Path.Combine(directory, "OWML.Config.json");
        if (!File.Exists(config))
        {
            config = Path.Combine(directory, "OWML.DefaultConfig.json");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(config));
            if (!document.RootElement.TryGetProperty("gamePath", out var property))
            {
                return null;
            }

            var gamePath = property.GetString();
            if (string.IsNullOrWhiteSpace(gamePath))
            {
                return null;
            }

            var executable = Path.Combine(gamePath, "OuterWilds.exe");
            return File.Exists(executable) ? Path.GetFullPath(executable) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadInstalledOwmlVersion(string gameExecutable)
    {
        var gameDirectory = Path.GetDirectoryName(gameExecutable);
        return gameDirectory is null
            ? null
            : ReadOwmlVersion(
                Path.Combine(gameDirectory, "OuterWilds_Data", "Managed"));
    }

    private static string? ReadOwmlVersion(string? directory)
    {
        if (directory is null)
        {
            return null;
        }

        var manifest = Path.Combine(directory, "OWML.Manifest.json");
        if (!File.Exists(manifest))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            return document.RootElement.TryGetProperty("version", out var property)
                ? property.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? DetectSteam()
    {
        var steamRoot = ReadRegistryString(
                Registry.CurrentUser,
                @"Software\Valve\Steam",
                "SteamPath")
            ?? ReadRegistryString(
                Registry.LocalMachine,
                @"SOFTWARE\WOW6432Node\Valve\Steam",
                "InstallPath");
        if (string.IsNullOrWhiteSpace(steamRoot))
        {
            return null;
        }

        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            steamRoot,
        };
        var libraryFile = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (File.Exists(libraryFile))
        {
            foreach (var line in File.ReadLines(libraryFile))
            {
                var marker = "\"path\"";
                var markerIndex = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (markerIndex < 0)
                {
                    continue;
                }

                var value = line[(markerIndex + marker.Length)..]
                    .Trim()
                    .Trim('"')
                    .Replace(@"\\", @"\");
                if (!string.IsNullOrWhiteSpace(value))
                {
                    libraries.Add(value);
                }
            }
        }

        foreach (var library in libraries)
        {
            var executable = Path.Combine(
                library,
                "steamapps",
                "common",
                "Outer Wilds",
                "OuterWilds.exe");
            if (File.Exists(executable))
            {
                return executable;
            }
        }

        return null;
    }

    private static string? DetectEpic()
    {
        var manifests = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic",
            "EpicGamesLauncher",
            "Data",
            "Manifests");
        if (!Directory.Exists(manifests))
        {
            return null;
        }

        foreach (var manifest in Directory.EnumerateFiles(manifests, "*.item"))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(manifest));
                var root = document.RootElement;
                var displayName = root.TryGetProperty("DisplayName", out var name)
                    ? name.GetString()
                    : null;
                if (!string.Equals(
                        displayName,
                        "Outer Wilds",
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var install = root.GetProperty("InstallLocation").GetString();
                var executable = string.IsNullOrWhiteSpace(install)
                    ? null
                    : Path.Combine(install, "OuterWilds.exe");
                if (executable is not null && File.Exists(executable))
                {
                    return executable;
                }
            }
            catch (JsonException)
            {
            }
        }

        return null;
    }

    private static string? ReadRegistryString(
        RegistryKey hive,
        string subKey,
        string valueName)
    {
        using var key = hive.OpenSubKey(subKey);
        return key?.GetValue(valueName) as string;
    }

    private sealed record OwmlInstallation(
        string Launcher,
        string? GameExecutable,
        string? OwmlVersion);
}
