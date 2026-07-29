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
        var owml = DetectOwml();
        var steam = DetectSteam();
        if (steam is not null)
        {
            return new InstallationCandidates(steam, owml, "Steam");
        }

        var epic = DetectEpic();
        return new InstallationCandidates(
            epic,
            owml,
            epic is null ? null : "Epic Games");
    }

    private static string? DetectOwml()
    {
        var managerRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "OuterWildsModManager");
        if (!Directory.Exists(managerRoot))
        {
            return null;
        }

        return Directory.EnumerateFiles(
                managerRoot,
                "OWML.Launcher.exe",
                SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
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
}
