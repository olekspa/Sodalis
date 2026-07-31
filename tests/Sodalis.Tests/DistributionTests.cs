using System.Text.Json;
using System.Text.RegularExpressions;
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
    public void ReleaseAndPluginVersionsStaySynchronized()
    {
        var project = File.ReadAllText(
            Path.Combine(_root, "src", "Sodalis", "Sodalis.csproj"));
        var installer = File.ReadAllText(
            Path.Combine(_root, "installer", "Sodalis.iss"));
        using var manifest = JsonDocument.Parse(
            File.ReadAllText(
                Path.Combine(
                    _root,
                    "plugins",
                    "sodalis",
                    ".codex-plugin",
                    "plugin.json")));

        var projectVersion = Regex.Match(
            project,
            "<Version>([^<]+)</Version>").Groups[1].Value;
        var installerVersion = Regex.Match(
            installer,
            "#define AppVersion \"([^\"]+)\"").Groups[1].Value;
        var pluginVersion = manifest.RootElement
            .GetProperty("version")
            .GetString()!
            .Split('+', 2)[0];

        Assert.False(string.IsNullOrWhiteSpace(projectVersion));
        Assert.Equal(projectVersion, installerVersion);
        Assert.Equal(projectVersion, pluginVersion);
    }

    [Fact]
    public void PublishedMcpProbeCannotFallThroughToTraySetupMode()
    {
        var probe = File.ReadAllText(
            Path.Combine(_root, "scripts", "test-mcp-handshake.ps1"));
        var build = File.ReadAllText(
            Path.Combine(_root, "scripts", "build.ps1"));

        Assert.Contains("$startInfo.Arguments = 'mcp'", probe);
        Assert.DoesNotContain("ArgumentList.Add", probe);
        Assert.Contains("CommandLine -notmatch", probe);
        Assert.Contains("test-mcp-handshake.ps1", build);
    }

    [Fact]
    public void ShippedVoiceRuntimeUsesRealtimeConversationAndIsolatedInvestigation()
    {
        var service = File.ReadAllText(
            Path.Combine(
                _root,
                "src",
                "Sodalis",
                "Codex",
                "SodalisOwnedVoiceService.cs"));

        Assert.Contains(
            "UsesGroundedConversationTurns => false",
            service);
        Assert.Contains(
            "await _webRtc.SetOutputMutedAsync(false, _runCancellation.Token);",
            service);
        Assert.Contains(
            "await bridge.SetOutputMutedAsync(false, cancellation.Token);",
            service);
        Assert.Contains(
            "\"generation.startup-fallback\"",
            service);
        Assert.DoesNotContain(
            "UsesGroundedConversationTurns => true",
            service);
        Assert.DoesNotContain(
            "TryStartProvisionalInvestigationFillerAfterDebounceAsync",
            service);
        Assert.DoesNotContain(
            "_ = MuteRealtimeOutputForVisualAsync(revision.UtteranceId);",
            service);
        Assert.Contains("GroundedSpeechTransportPrompt", service);
        Assert.Equal(
            2,
            Regex.Matches(
                service,
                @"_characterDirector\.FullGenerationContract").Count);
        Assert.Contains(
            "[\"developer_instructions\"] =\n"
                + "                            GroundedSpeechTransportPrompt",
            service.Replace("\r\n", "\n", StringComparison.Ordinal));
        Assert.Contains("_groundedSpeechWebRtc", service);
        Assert.Contains("OnGroundedSpeechOutputActivityChanged", service);
        Assert.Contains("ProactiveHeartbeatsEnabled => false", service);
        Assert.DoesNotContain(
            "RememberHeartbeatTravelerTranscript(transcript)",
            service);
        Assert.Single(
            Regex.Matches(service, @"TryStartConversationFiller\("));
        Assert.Contains("await SilenceRealtimeOutputAsync();", service);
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
