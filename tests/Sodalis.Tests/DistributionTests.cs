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
