using Sodalis.Configuration;

namespace Sodalis.Tests;

public sealed class DistributionTests
{
    private readonly string _root = new AppPaths().ProjectDirectory;

    [Fact]
    public void PublicSettingsContainNoMachineSpecificPathsOrAudioDevices()
    {
        var settings = File.ReadAllText(
            Path.Combine(_root, "config", "sodalis.settings.json"));

        Assert.DoesNotContain(@"C:\Users\", settings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".CODEX_Projects", settings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\Games\", settings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CORSAIR", settings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("VB-CABLE", settings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CABLE Input", settings, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("nativeVoice", settings, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LegacyVirtualAudioAndPassiveHotkeyPathsAreNotShipped()
    {
        Assert.False(
            File.Exists(
                Path.Combine(
                    _root,
                    "src",
                    "Sodalis",
                    "Audio",
                    "NativeVoicePulseService.cs")));
        Assert.False(
            File.Exists(
                Path.Combine(
                    _root,
                    "src",
                    "Sodalis",
                    "Tray",
                    "GlobalHotkeyWindow.cs")));

        var readme = File.ReadAllText(Path.Combine(_root, "README.md"));
        Assert.DoesNotContain("VB-CABLE", readme, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ctrl+Shift+F9", readme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("investigate", readme, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InstallerPreservesUserDataAndOwmlConfiguration()
    {
        var installer = File.ReadAllText(
            Path.Combine(_root, "installer", "Sodalis.iss"));

        Assert.Contains("onlyifdoesntexist", installer);
        Assert.DoesNotContain(
            @"{localappdata}\Sodalis",
            InstallerDeleteSection(installer),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("codexplugin", installer);
    }

    [Fact]
    public void MarketplaceAndLauncherAreRepositoryPortable()
    {
        var marketplace = File.ReadAllText(
            Path.Combine(_root, ".agents", "plugins", "marketplace.json"));
        var launcher = File.ReadAllText(
            Path.Combine(_root, "plugins", "sodalis", "scripts", "launch-mcp.ps1"));

        Assert.Contains("./plugins/sodalis", marketplace);
        Assert.Contains(@"Programs\Sodalis\current", launcher);
        Assert.DoesNotContain(_root, marketplace);
        Assert.DoesNotContain(_root, launcher);
    }

    [Fact]
    public void ChatGptInstallationRunbookDefinesSafeAgentCompletion()
    {
        var guide = File.ReadAllText(
            Path.Combine(_root, "INSTALL_WITH_CHATGPT.md"));

        Assert.Contains("SHA256SUMS.txt", guide);
        Assert.Contains("codex plugin marketplace add olekspa/Sodalis", guide);
        Assert.Contains("Adding a marketplace is not proof", guide);
        Assert.Contains("start_expedition", guide);
        Assert.Contains("stop_expedition", guide);
        Assert.Contains("Do not request", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OpenAI API key", guide);
        Assert.Contains("Never report installation", guide);
    }

    private static string InstallerDeleteSection(string installer)
    {
        var start = installer.IndexOf(
            "[UninstallDelete]",
            StringComparison.OrdinalIgnoreCase);
        var end = installer.IndexOf("[Code]", start, StringComparison.OrdinalIgnoreCase);
        return start >= 0 && end > start
            ? installer[start..end]
            : installer;
    }
}
