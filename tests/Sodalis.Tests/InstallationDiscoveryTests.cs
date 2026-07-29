using System.Text.Json;
using Sodalis.Configuration;

namespace Sodalis.Tests;

public sealed class InstallationDiscoveryTests
{
    [Fact]
    public void UsesOwmlConfiguredGameWhenSteamDoesNotOwnTheInstall()
    {
        using var installation = new TemporaryOwmlInstallation();
        installation.AddOwml("OWML", "2.16.2");

        var detected = InstallationDiscovery.DetectFromOwmlRoot(
            installation.ManagerRoot);

        Assert.Equal(installation.GameExecutable, detected.GameExecutablePath);
        Assert.Equal(
            Path.Combine(installation.ManagerRoot, "OWML", "OWML.Launcher.exe"),
            detected.OwmlLauncherPath);
        Assert.Equal("OWML", detected.Source);
    }

    [Fact]
    public void PrefersLoaderMatchingTheVersionInstalledIntoTheGame()
    {
        using var installation = new TemporaryOwmlInstallation();
        installation.AddOwml("OWML", "2.16.2");
        installation.AddOwml("OWML-2.1.0", "2.1.0");
        installation.SetInstalledOwmlVersion("2.1.0");

        var detected = InstallationDiscovery.DetectFromOwmlRoot(
            installation.ManagerRoot);

        Assert.Equal(
            Path.Combine(
                installation.ManagerRoot,
                "OWML-2.1.0",
                "OWML.Launcher.exe"),
            detected.OwmlLauncherPath);
        Assert.Equal(installation.GameExecutable, detected.GameExecutablePath);
    }

    private sealed class TemporaryOwmlInstallation : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "sodalis-tests",
            Guid.NewGuid().ToString("N"));

        public TemporaryOwmlInstallation()
        {
            ManagerRoot = Path.Combine(_root, "OuterWildsModManager");
            var gameDirectory = Path.Combine(_root, "Games", "Outer Wilds");
            Directory.CreateDirectory(gameDirectory);
            GameExecutable = Path.Combine(gameDirectory, "OuterWilds.exe");
            File.WriteAllBytes(GameExecutable, []);
        }

        public string ManagerRoot { get; }
        public string GameExecutable { get; }

        public void AddOwml(string directoryName, string version)
        {
            var directory = Path.Combine(ManagerRoot, directoryName);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, "OWML.Launcher.exe"), []);
            WriteJson(
                Path.Combine(directory, "OWML.Config.json"),
                new { gamePath = Path.GetDirectoryName(GameExecutable) });
            WriteJson(
                Path.Combine(directory, "OWML.Manifest.json"),
                new { version });
        }

        public void SetInstalledOwmlVersion(string version)
        {
            var managed = Path.Combine(
                Path.GetDirectoryName(GameExecutable)!,
                "OuterWilds_Data",
                "Managed");
            Directory.CreateDirectory(managed);
            WriteJson(Path.Combine(managed, "OWML.Manifest.json"), new { version });
        }

        public void Dispose()
        {
            Directory.Delete(_root, recursive: true);
        }

        private static void WriteJson(string path, object value)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(value));
        }
    }
}
