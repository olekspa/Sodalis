using OWML.Common;

namespace OuterWildsTelemetry.Configuration;

internal sealed class TelemetryConfig
{
    public float SnapshotRateHz { get; private set; } = 4f;
    public bool WebSocketEnabled { get; private set; } = true;
    public int WebSocketPort { get; private set; } = 27831;
    public bool FileOutputEnabled { get; private set; }
    public bool IncludeWorldPosition { get; private set; } = true;
    public bool IncludeRelativePosition { get; private set; } = true;
    public bool TrackLookTarget { get; private set; } = true;
    public int LookTargetStableMilliseconds { get; private set; } = 350;
    public bool TrackNomaiText { get; private set; } = true;
    public bool TrackDialogueText { get; private set; } = true;
    public bool TrackShipLog { get; private set; } = true;
    public bool TrackProbe { get; private set; } = true;
    public bool TrackSignals { get; private set; } = true;
    public bool TrackDreamWorld { get; private set; } = true;
    public bool DebugLogging { get; private set; }
    public bool IncludeRawObjectNames { get; private set; }

    public static TelemetryConfig From(IModConfig config)
    {
        var result = new TelemetryConfig
        {
            SnapshotRateHz = Clamp(
                Read(config, "Snapshot Rate Hz", 4f),
                1f,
                10f),
            WebSocketEnabled = Read(config, "WebSocket Enabled", true),
            WebSocketPort = Clamp(
                Read(config, "WebSocket Port", 27831),
                1024,
                65535),
            FileOutputEnabled = Read(config, "File Output Enabled", false),
            IncludeWorldPosition = Read(config, "Include World Position", true),
            IncludeRelativePosition = Read(config, "Include Relative Position", true),
            TrackLookTarget = Read(config, "Track Look Target", true),
            LookTargetStableMilliseconds = Clamp(
                Read(config, "Look Target Stable Milliseconds", 350),
                100,
                2000),
            TrackNomaiText = Read(config, "Track Nomai Text", true),
            TrackDialogueText = Read(config, "Track Dialogue Text", true),
            TrackShipLog = Read(config, "Track Ship Log", true),
            TrackProbe = Read(config, "Track Probe", true),
            TrackSignals = Read(config, "Track Signals", true),
            TrackDreamWorld = Read(config, "Track Dream World", true),
            DebugLogging = Read(config, "Debug Logging", false),
            IncludeRawObjectNames = Read(config, "Include Raw Object Names", false),
        };
        return result;
    }

    private static T Read<T>(IModConfig config, string key, T fallback)
    {
        try
        {
            return config.GetSettingsValue<T>(key);
        }
        catch
        {
            return fallback;
        }
    }

    private static int Clamp(int value, int minimum, int maximum) =>
        Math.Max(minimum, Math.Min(maximum, value));

    private static float Clamp(float value, float minimum, float maximum) =>
        Math.Max(minimum, Math.Min(maximum, value));
}
