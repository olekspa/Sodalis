using System.Text.Json;

namespace Sodalis.Configuration;

public sealed class AppSettings
{
    public string[] GameProcessNames { get; init; } = ["OuterWilds"];
    public string GameWindowTitleContains { get; init; } = "Outer Wilds";
    public string? GameExecutablePath { get; init; }
    public string? GameLaunchUri { get; init; } = "steam://rungameid/753640";
    public string? OwmlLauncherPath { get; init; }
    public int GameStartupTimeoutSeconds { get; init; } = 90;
    public string CaptureBackend { get; init; } = "desktop";
    public int MaximumLongEdgePixels { get; init; } = 1600;
    public int JpegQuality { get; init; } = 85;
    public bool VisualCenterCropEnabled { get; init; } = true;
    public double VisualCenterCropWidthRatio { get; init; } = 0.56;
    public double VisualCenterCropHeightRatio { get; init; } = 0.78;
    public int RingBufferSize { get; init; } = 8;
    public int FrameTtlMinutes { get; init; } = 90;
    public int DeliveredFrameRetentionCount { get; init; } = 32;
    public int DeliveredFrameTtlMinutes { get; init; } = 360;
    public int SessionSummaryRetentionCount { get; init; } = 50;
    public string OwnedVoicePhysicalMicrophoneContains { get; init; } = "Windows default";
    public int OwnedVoiceHeartbeatMinimumSeconds { get; init; } = 18;
    public int OwnedVoiceHeartbeatMaximumSeconds { get; init; } = 32;
    public int OwnedVoiceHeartbeatHardMaximumSeconds { get; init; } = 45;
    public int OwnedVoiceQuietMilliseconds { get; init; } = 1000;
    public int OwnedVoiceActiveConversationWindowSeconds { get; init; } = 45;
    public int OwnedVoiceActiveConversationUtterances { get; init; } = 3;
    public int OwnedVoiceActiveQuietMilliseconds { get; init; } = 3000;
    public double OwnedVoiceMinimumSceneConfidence { get; init; } = 0.18;
    public double OwnedVoiceMicrophoneActivityThreshold { get; init; } = 0.025;
    public string OwnedVoicePlaybackContains { get; init; } = "Windows default";
    public string OwnedVoiceRealtimeVoice { get; init; } = "sol";
    public string OwnedVoiceRealtimeVersion { get; init; } = "v3";
    public string OwnedVoiceGroundedModel { get; init; } = "gpt-5.6-luna";
    public string OwnedVoiceLookModel { get; init; } = "gpt-5.6-luna";
    public string OwnedVoiceInvestigationModel { get; init; } = "gpt-5.6-luna";
    public string OwnedVoiceHeartbeatReasoningEffort { get; init; } = "xhigh";
    public string OwnedVoiceLookReasoningEffort { get; init; } = "xhigh";
    public string OwnedVoiceInvestigationReasoningEffort { get; init; } = "medium";
    public int OwnedVoiceHeartbeatDeadlineSeconds { get; init; } = 24;
    public int OwnedVoiceLookDeadlineSeconds { get; init; } = 12;
    public int OwnedVoiceInvestigationDeadlineSeconds { get; init; } = 90;
    public int OwnedVoiceMaximumEvidenceAgeSeconds { get; init; } = 8;
    public int OwnedVoiceGroundedProjectDocMaxBytes { get; init; } = 8192;
    public int OwnedVoiceAutomaticCommitMilliseconds { get; init; } = 2500;
    public int OwnedVoiceGroundedBargeInHoldMilliseconds { get; init; } = 500;
    public int OwnedVoiceHeartbeatBargeInHoldMilliseconds { get; init; } = 1500;
    public bool OwnedVoiceDiagnosticContentLoggingEnabled { get; init; }
    public bool TelemetryEnabled { get; init; } = true;
    public int TelemetryWebSocketPort { get; init; } = 27831;
    public int TelemetryStaleAfterSeconds { get; init; } = 3;
    public bool TelemetryFileFallbackEnabled { get; init; } = true;
    public bool UpdateCheckEnabled { get; init; } = true;
    public string? CodexExecutablePath { get; init; }

    public static AppSettings Load(string path)
    {
        if (!File.Exists(path))
        {
            return new AppSettings();
        }

        var json = File.ReadAllText(path);
        var settings = JsonSerializer.Deserialize<AppSettings>(
            json,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }) ?? new AppSettings();

        settings.Validate();
        return settings;
    }

    private void Validate()
    {
        if (GameProcessNames.Length == 0 || GameProcessNames.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("At least one non-empty game process name is required.");
        }

        if (GameStartupTimeoutSeconds is < 10 or > 300)
        {
            throw new InvalidDataException(
                "gameStartupTimeoutSeconds must be between 10 and 300.");
        }

        if (!string.Equals(CaptureBackend, "desktop", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(
                CaptureBackend,
                "windows-graphics-capture",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "captureBackend must be either 'desktop' or 'windows-graphics-capture'.");
        }

        if (MaximumLongEdgePixels is < 640 or > 3840)
        {
            throw new InvalidDataException("maximumLongEdgePixels must be between 640 and 3840.");
        }

        if (JpegQuality is < 30 or > 100)
        {
            throw new InvalidDataException("jpegQuality must be between 30 and 100.");
        }

        if (VisualCenterCropWidthRatio is < 0.40 or > 1
            || VisualCenterCropHeightRatio is < 0.40 or > 1)
        {
            throw new InvalidDataException(
                "Visual center crop ratios must be between 0.40 and 1.");
        }

        if (RingBufferSize is < 2 or > 50)
        {
            throw new InvalidDataException("ringBufferSize must be between 2 and 50.");
        }

        if (DeliveredFrameRetentionCount is < 4 or > 200
            || DeliveredFrameTtlMinutes is < 90 or > 1440
            || SessionSummaryRetentionCount is < 5 or > 500)
        {
            throw new InvalidDataException(
                "Delivered-frame and session-summary retention settings are out of range.");
        }

        if (OwnedVoiceHeartbeatMinimumSeconds is < 3 or > 600
            || OwnedVoiceHeartbeatMaximumSeconds < OwnedVoiceHeartbeatMinimumSeconds
            || OwnedVoiceHeartbeatMaximumSeconds > 600
            || OwnedVoiceHeartbeatHardMaximumSeconds
                < OwnedVoiceHeartbeatMaximumSeconds
            || OwnedVoiceHeartbeatHardMaximumSeconds > 600)
        {
            throw new InvalidDataException(
                "Owned Voice heartbeat seconds must be ordered and between 3 and 600.");
        }

        if (OwnedVoiceQuietMilliseconds is < 500 or > 10000)
        {
            throw new InvalidDataException(
                "ownedVoiceQuietMilliseconds must be between 500 and 10000.");
        }

        if (OwnedVoiceActiveConversationWindowSeconds is < 10 or > 300
            || OwnedVoiceActiveConversationUtterances is < 2 or > 20
            || OwnedVoiceActiveQuietMilliseconds < OwnedVoiceQuietMilliseconds
            || OwnedVoiceActiveQuietMilliseconds > 10000)
        {
            throw new InvalidDataException(
                "Owned Voice adaptive conversation settings are invalid.");
        }

        if (OwnedVoiceMinimumSceneConfidence is < 0 or > 1)
        {
            throw new InvalidDataException(
                "ownedVoiceMinimumSceneConfidence must be between 0 and 1.");
        }

        if (OwnedVoiceGroundedProjectDocMaxBytes is < 0 or > 65536
            || OwnedVoiceAutomaticCommitMilliseconds is < 1000 or > 20000
            || OwnedVoiceGroundedBargeInHoldMilliseconds is < 500 or > 3000
            || OwnedVoiceHeartbeatBargeInHoldMilliseconds is < 500 or > 5000
            || OwnedVoiceHeartbeatDeadlineSeconds is < 3 or > 30
            || OwnedVoiceLookDeadlineSeconds is < 5 or > 60
            || OwnedVoiceInvestigationDeadlineSeconds is < 10 or > 90
            || OwnedVoiceMaximumEvidenceAgeSeconds is < 3 or > 30)
        {
            throw new InvalidDataException(
                "Owned Voice grounded latency and barge-in settings are invalid.");
        }

        if (OwnedVoiceMicrophoneActivityThreshold is < 0 or > 1)
        {
            throw new InvalidDataException(
                "Owned Voice microphone activity threshold must be between 0 and 1.");
        }

        if (TelemetryWebSocketPort is < 1024 or > 65535
            || TelemetryStaleAfterSeconds is < 1 or > 30)
        {
            throw new InvalidDataException(
                "Telemetry port and staleness settings are invalid.");
        }

        if (string.IsNullOrWhiteSpace(OwnedVoicePhysicalMicrophoneContains)
            || string.IsNullOrWhiteSpace(OwnedVoicePlaybackContains)
            || string.IsNullOrWhiteSpace(OwnedVoiceRealtimeVoice)
            || string.IsNullOrWhiteSpace(OwnedVoiceRealtimeVersion)
            || string.IsNullOrWhiteSpace(OwnedVoiceGroundedModel)
            || string.IsNullOrWhiteSpace(OwnedVoiceLookModel)
            || string.IsNullOrWhiteSpace(OwnedVoiceInvestigationModel)
            || !IsReasoningEffort(OwnedVoiceHeartbeatReasoningEffort)
            || !IsReasoningEffort(OwnedVoiceLookReasoningEffort)
            || !IsReasoningEffort(OwnedVoiceInvestigationReasoningEffort))
        {
            throw new InvalidDataException(
                "Owned Voice audio device and model settings cannot be empty.");
        }

        if (OwnedVoiceRealtimeVersion is not "v3")
        {
            throw new InvalidDataException(
                "ownedVoiceRealtimeVersion must be v3 because Sodalis uses "
                + "developer-role initial items and per-turn character refreshes.");
        }
    }

    private static bool IsReasoningEffort(string value) =>
        value is "low" or "medium" or "high" or "xhigh" or "max";
}
