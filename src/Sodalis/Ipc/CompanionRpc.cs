using Sodalis.Models;

namespace Sodalis.Ipc;

public static class CompanionRpc
{
    public const string PipeName = "Sodalis.Companion.v1";
}

public sealed record CompanionRequest(
    string Id,
    string Method,
    string? Trigger = null,
    int? TimeoutSeconds = null,
    double? MinimumConfidence = null,
    int? MaxAgeSeconds = null,
    bool? ForceCapture = null,
    bool? Paused = null);

public sealed record ExpeditionLaunchStatus(
    bool Ok,
    bool GameStarted,
    bool GameWindowReady,
    bool GameForeground,
    bool TelemetryEnabled,
    bool TelemetryReady,
    string? TelemetryTransport,
    bool OwnedVoiceRunning,
    bool OwnedVoiceStarted,
    string? ThreadId,
    string Message);

public sealed record ExpeditionStopStatus(
    bool Ok,
    bool OwnedVoiceStopped,
    bool NativeVoiceStopped,
    bool GameWasRunning,
    bool GameClosed,
    bool GameForceClosed,
    bool OwmlLauncherWasRunning,
    bool OwmlLauncherClosed,
    string Message);

public sealed record CompanionResponse(
    string Id,
    bool Ok,
    string? Error = null,
    StoredFrame? Frame = null,
    VisualStatus? Status = null,
    ExpeditionLaunchStatus? Expedition = null,
    ExpeditionStopStatus? Stop = null);
