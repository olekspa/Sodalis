using Sodalis.Configuration;
using Sodalis.Capture;
using Sodalis.Telemetry;

namespace Sodalis.Codex;

public enum GroundedTurnMode
{
    Heartbeat,
    Conversation,
    Look,
    Investigation,
    Startup,
    Recovery,
}

public sealed record GroundedTurnProfile(
    GroundedTurnMode Mode,
    string Kind,
    string Model,
    string ReasoningEffort,
    string ImageDetail,
    bool IncludeJournal,
    int RecentJournalLimit,
    int OpenThreadLimit,
    TimeSpan Deadline,
    int MinimumWords,
    int MaximumWords)
{
    public static GroundedTurnProfile For(
        GroundedTurnMode mode,
        AppSettings settings) =>
        mode switch
        {
            GroundedTurnMode.Heartbeat => new(
                mode,
                "automatic telemetry",
                settings.OwnedVoiceGroundedModel,
                settings.OwnedVoiceHeartbeatReasoningEffort,
                VisualImageDetailSelector.ForAutomaticTurn(),
                true,
                20,
                12,
                TimeSpan.FromSeconds(settings.OwnedVoiceHeartbeatDeadlineSeconds),
                14,
                42),
            GroundedTurnMode.Conversation => new(
                mode,
                "traveler conversation",
                settings.OwnedVoiceGroundedModel,
                "medium",
                VisualImageDetailSelector.ForAutomaticTurn(),
                false,
                0,
                0,
                TimeSpan.FromSeconds(settings.OwnedVoiceLookDeadlineSeconds),
                8,
                28),
            GroundedTurnMode.Look => new(
                mode,
                "legacy traveler visual",
                settings.OwnedVoiceLookModel,
                settings.OwnedVoiceLookReasoningEffort,
                "high",
                false,
                0,
                0,
                TimeSpan.FromSeconds(settings.OwnedVoiceLookDeadlineSeconds),
                25,
                60),
            GroundedTurnMode.Investigation => new(
                mode,
                "traveler investigation",
                settings.OwnedVoiceInvestigationModel,
                settings.OwnedVoiceInvestigationReasoningEffort,
                "high",
                true,
                24,
                12,
                TimeSpan.FromSeconds(
                    settings.OwnedVoiceInvestigationDeadlineSeconds),
                70,
                100),
            GroundedTurnMode.Startup => new(
                mode,
                "startup telemetry",
                settings.OwnedVoiceGroundedModel,
                "xhigh",
                VisualImageDetailSelector.ForStartupTurn(),
                true,
                12,
                8,
                TimeSpan.FromSeconds(20),
                80,
                125),
            GroundedTurnMode.Recovery => new(
                mode,
                "recovery telemetry",
                settings.OwnedVoiceGroundedModel,
                "xhigh",
                VisualImageDetailSelector.ForStartupTurn(),
                true,
                4,
                4,
                TimeSpan.FromSeconds(10),
                18,
                40),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
}

public static class VisualEvidenceFreshnessPolicy
{
    public static bool IsExpired(
        DateTimeOffset capturedAt,
        DateTimeOffset now,
        TimeSpan maximumAge) =>
        now - capturedAt > maximumAge;

    public static bool ShouldDiscardResponse(
        GroundedTurnMode mode,
        DateTimeOffset capturedAt,
        DateTimeOffset now,
        TimeSpan maximumAge) =>
        mode != GroundedTurnMode.Investigation
        && IsExpired(capturedAt, now, maximumAge);
}

public static class GroundedEvidenceRefreshPolicy
{
    public static bool RequiresRefresh(
        GroundedTurnMode mode,
        DateTimeOffset capturedAt,
        DateTimeOffset now,
        TimeSpan maximumAge) =>
        mode != GroundedTurnMode.Investigation
        && VisualEvidenceFreshnessPolicy.IsExpired(
            capturedAt,
            now,
            maximumAge);

    public static bool CanReuseGeneratedResponse(
        double refreshedSceneConfidence,
        double meaningfulChangeThreshold) =>
        !double.IsNaN(refreshedSceneConfidence)
        && refreshedSceneConfidence < meaningfulChangeThreshold;
}

public static class GroundedVisualStatePolicy
{
    public static bool ShouldSynchronize(
        bool speechDelivered,
        bool frameAttached) =>
        speechDelivered && frameAttached;
}

public static class GroundedSpeechDeliveryPolicy
{
    public static bool MustDeliver(VoiceFloorOwner owner) =>
        owner is VoiceFloorOwner.GroundedTraveler
            or VoiceFloorOwner.ExplicitVisual
            or VoiceFloorOwner.Investigation
            or VoiceFloorOwner.CommittedHeartbeat
            or VoiceFloorOwner.CoreIntroduction;

    public static bool RequiresEvidenceValidation(
        VoiceFloorOwner owner,
        DateTimeOffset capturedAt,
        DateTimeOffset now,
        TimeSpan maximumAge) =>
        owner is not VoiceFloorOwner.Investigation
            and not VoiceFloorOwner.CoreIntroduction
        && VisualEvidenceFreshnessPolicy.IsExpired(
            capturedAt,
            now,
            maximumAge);
}

public static class AutomaticSpeechPreemptionPolicy
{
    public static bool ShouldPreemptOnLocalOnset(VoiceFloorOwner owner) =>
        owner != VoiceFloorOwner.CommittedHeartbeat;
}

public static class StartupSpeechDeliveryPolicy
{
    public static VoiceFloorOwner OwnerFor(string? preferredTravelerName) =>
        VoiceFloorOwner.CoreIntroduction;

    public static bool ShouldReleaseInputGateOnAudioCompleted(
        VoiceFloorOwner owner) =>
        owner == VoiceFloorOwner.CoreIntroduction;
}

public static class StartupGameReadinessPolicy
{
    public static bool IsReady(
        TelemetrySnapshot? snapshot,
        TelemetryPlayerProgress? progress,
        OuterWildsTelemetryStatus status,
        TimeSpan maximumAge,
        DateTimeOffset now)
    {
        if (!status.IsFresh(maximumAge, now)
            || snapshot is null
            || now - snapshot.TimestampUtc > maximumAge
            || progress is not
            {
                SaveLoaded: true,
                ProfileKey.Length: > 0,
            }
            || snapshot.Game is null
            || !string.Equals(
                snapshot.Game.InputMode,
                "Character",
                StringComparison.Ordinal)
            || snapshot.Player?.Alive is not true
            || snapshot.Game.Paused is true
            || snapshot.LoopElapsedSeconds is not double loopElapsedSeconds
            || !double.IsFinite(loopElapsedSeconds))
        {
            return false;
        }

        return snapshot.Game.Scene is "SolarSystem" or "EyeOfTheUniverse";
    }
}

public sealed class StartupGameReadinessTracker(TimeSpan stabilityWindow)
{
    private string? _profileKey;
    private DateTimeOffset? _readySince;
    private long? _initialSnapshotSequence;

    public bool Observe(
        TelemetrySnapshot? snapshot,
        TelemetryPlayerProgress? progress,
        OuterWildsTelemetryStatus status,
        TimeSpan maximumAge,
        DateTimeOffset now)
    {
        if (!StartupGameReadinessPolicy.IsReady(
                snapshot,
                progress,
                status,
                maximumAge,
                now))
        {
            _profileKey = null;
            _readySince = null;
            _initialSnapshotSequence = null;
            return false;
        }

        var profileKey = progress!.ProfileKey!;
        if (!string.Equals(
                _profileKey,
                profileKey,
                StringComparison.Ordinal))
        {
            _profileKey = profileKey;
            _readySince = now;
            _initialSnapshotSequence = snapshot!.Sequence;
            return stabilityWindow <= TimeSpan.Zero;
        }

        return _readySince is not null
            && now - _readySince.Value >= stabilityWindow
            && _initialSnapshotSequence is not null
            && snapshot!.Sequence > _initialSnapshotSequence.Value;
    }
}

public static class VisualRecoveryMessagePolicy
{
    public static string Build(Exception exception) =>
        exception switch
        {
            GameCaptureException =>
                "The game view itself was dark or minimized for that moment. "
                + "Bring it back into view and show me again.",
            TimeoutException =>
                "That view changed before I could answer it cleanly. "
                + "Hold on this angle for a beat and show me again.",
            _ =>
                "I missed that visual turn, but I'm still right here. "
                + "Show me again and we'll pick it back up.",
        };
}

public static class GroundedConversationRecoveryMessagePolicy
{
    public static string Build(Exception exception) =>
        exception is TimeoutException
            ? "Your words reached me, but my answer got tangled. Say that once more?"
            : "Oh—my radio stumbled on that sentence. Say it once more?";
}

public static class RealtimeOutputRestorePolicy
{
    public static bool ShouldSkip(
        bool usesGroundedConversationTurns,
        bool pendingSpeechRequestsEmpty,
        bool latencyBridgeInProgress) =>
        usesGroundedConversationTurns
        && pendingSpeechRequestsEmpty
        && !latencyBridgeInProgress;
}

public static class GroundedFillerHandoffPolicy
{
    public static TimeSpan OutputIdleTimeout => TimeSpan.FromSeconds(8);

    public static TimeSpan RequiredQuiet => TimeSpan.FromMilliseconds(1600);

    public static bool ShouldRetainFloor(
        VoiceFloorOwner owner,
        bool conversationFillerHandoffPending) =>
        owner == VoiceFloorOwner.GroundedTraveler
        && conversationFillerHandoffPending;
}

public static class GroundedTravelerRoutingPolicy
{
    public static bool ShouldGround(
        bool usesGroundedConversationTurns,
        VisualRequestMode visualMode) =>
        usesGroundedConversationTurns
        || visualMode != VisualRequestMode.None;
}

public static class PromotedProvisionalTranscriptPolicy
{
    public static bool Matches(
        string? promotedTranscript,
        string finalTranscript,
        TimeSpan age,
        TimeSpan protectionDeadline)
    {
        if (string.IsNullOrWhiteSpace(promotedTranscript)
            || age > protectionDeadline)
        {
            return false;
        }

        var promoted = promotedTranscript.Trim();
        var final = finalTranscript.Trim();
        return final.StartsWith(
                promoted,
                StringComparison.OrdinalIgnoreCase)
            || promoted.StartsWith(
                final,
                StringComparison.OrdinalIgnoreCase);
    }
}
