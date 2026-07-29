using Sodalis.Configuration;

namespace Sodalis.Tests;

public sealed class ConfigurationTests
{
    [Fact]
    public void DefaultsFavorFastButNonInterruptingVisualTurns()
    {
        var settings = new AppSettings();

        Assert.Equal(2.0, settings.AnalysisFramesPerSecond);
        Assert.Equal(20, settings.BaselineCaptureSeconds);
        Assert.Equal(10, settings.AutomaticCooldownSeconds);
        Assert.Equal(8, settings.NativeVoicePulseMinimumSeconds);
        Assert.Equal(18, settings.NativeVoicePulseMaximumSeconds);
        Assert.Equal(24, settings.OwnedVoiceHeartbeatHardMaximumSeconds);
        Assert.Equal(1000, settings.NativeVoiceQuietMilliseconds);
        Assert.Equal(45, settings.OwnedVoiceActiveConversationWindowSeconds);
        Assert.Equal(3, settings.OwnedVoiceActiveConversationUtterances);
        Assert.Equal(3000, settings.OwnedVoiceActiveQuietMilliseconds);
        Assert.Equal(0.18, settings.OwnedVoiceMinimumSceneConfidence);
        Assert.Equal(32, settings.DeliveredFrameRetentionCount);
        Assert.Equal(360, settings.DeliveredFrameTtlMinutes);
        Assert.Equal(50, settings.SessionSummaryRetentionCount);
        Assert.Equal(2048, settings.MaximumLongEdgePixels);
        Assert.Equal(85, settings.JpegQuality);
        Assert.True(settings.VisualCenterCropEnabled);
        Assert.Equal(0.56, settings.VisualCenterCropWidthRatio);
        Assert.Equal(0.78, settings.VisualCenterCropHeightRatio);
        Assert.Equal("gpt-5.6-luna", settings.OwnedVoiceGroundedModel);
        Assert.Equal("gpt-5.6-luna", settings.OwnedVoiceLookModel);
        Assert.Equal("gpt-5.6-sol", settings.OwnedVoiceInvestigationModel);
        Assert.Equal("low", settings.OwnedVoiceHeartbeatReasoningEffort);
        Assert.Equal("low", settings.OwnedVoiceLookReasoningEffort);
        Assert.Equal("medium", settings.OwnedVoiceInvestigationReasoningEffort);
        Assert.Equal(12, settings.OwnedVoiceHeartbeatDeadlineSeconds);
        Assert.Equal(12, settings.OwnedVoiceLookDeadlineSeconds);
        Assert.Equal(8, settings.OwnedVoiceMaximumEvidenceAgeSeconds);
        Assert.Equal(8192, settings.OwnedVoiceGroundedProjectDocMaxBytes);
        Assert.Equal(2500, settings.OwnedVoiceAutomaticCommitMilliseconds);
        Assert.Equal(500, settings.OwnedVoiceGroundedBargeInHoldMilliseconds);
        Assert.Equal(1500, settings.OwnedVoiceHeartbeatBargeInHoldMilliseconds);
        Assert.True(settings.TelemetryEnabled);
        Assert.Equal(27831, settings.TelemetryWebSocketPort);
        Assert.Equal(3, settings.TelemetryStaleAfterSeconds);
        Assert.True(settings.TelemetryFileFallbackEnabled);
    }

    [Fact]
    public void RejectsUnsafeTelemetryConfiguration()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "sodalis-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var settingsPath = Path.Combine(directory, "sodalis.settings.json");
        try
        {
            File.WriteAllText(
                settingsPath,
                """
                {
                  "telemetryWebSocketPort": 80,
                  "telemetryStaleAfterSeconds": 0
                }
                """);

            Assert.Throws<InvalidDataException>(() => AppSettings.Load(settingsPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LoadsConfiguredOuterWildsLaunchTargets()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "sodalis-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var settingsPath = Path.Combine(directory, "sodalis.settings.json");
        try
        {
            File.WriteAllText(
                settingsPath,
                """
                {
                  "gameProcessNames": ["OuterWilds"],
                  "gameExecutablePath": "C:\\Games\\Outer Wilds\\OuterWilds.exe",
                  "gameLaunchUri": "steam://rungameid/753640",
                  "gameStartupTimeoutSeconds": 120
                }
                """);

            var settings = AppSettings.Load(settingsPath);

            Assert.Equal(
                @"C:\Games\Outer Wilds\OuterWilds.exe",
                settings.GameExecutablePath);
            Assert.Equal("steam://rungameid/753640", settings.GameLaunchUri);
            Assert.Equal(120, settings.GameStartupTimeoutSeconds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
