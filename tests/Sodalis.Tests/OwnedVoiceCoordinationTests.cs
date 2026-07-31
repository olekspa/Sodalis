using Sodalis.Codex;
using Sodalis.Configuration;
using Sodalis.Capture;
using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class OwnedVoiceCoordinationTests
{
    [Fact]
    public void RoutineVisualResponsesExpireButInvestigationIsDurable()
    {
        var capturedAt = DateTimeOffset.UtcNow;
        var completedAt = capturedAt + TimeSpan.FromSeconds(20);
        var maximumAge = TimeSpan.FromSeconds(8);

        Assert.True(
            VisualEvidenceFreshnessPolicy.ShouldDiscardResponse(
                GroundedTurnMode.Heartbeat,
                capturedAt,
                completedAt,
                maximumAge));
        Assert.True(
            VisualEvidenceFreshnessPolicy.ShouldDiscardResponse(
                GroundedTurnMode.Look,
                capturedAt,
                completedAt,
                maximumAge));
        Assert.False(
            VisualEvidenceFreshnessPolicy.ShouldDiscardResponse(
                GroundedTurnMode.Investigation,
                capturedAt,
                completedAt,
                maximumAge));
        Assert.True(
            VisualEvidenceFreshnessPolicy.ShouldDiscardResponse(
                GroundedTurnMode.Startup,
                capturedAt,
                completedAt,
                maximumAge));
    }

    [Fact]
    public void ExpiredExplicitVisualCanReuseAnswerOnlyAfterUnchangedRefresh()
    {
        var capturedAt = DateTimeOffset.UtcNow;
        var now = capturedAt.AddSeconds(14);
        var maximumAge = TimeSpan.FromSeconds(8);

        Assert.True(
            GroundedEvidenceRefreshPolicy.RequiresRefresh(
                GroundedTurnMode.Look,
                capturedAt,
                now,
                maximumAge));
        Assert.False(
            GroundedEvidenceRefreshPolicy.RequiresRefresh(
                GroundedTurnMode.Look,
                capturedAt,
                capturedAt.AddSeconds(4),
                maximumAge));
        Assert.False(
            GroundedEvidenceRefreshPolicy.RequiresRefresh(
                GroundedTurnMode.Investigation,
                capturedAt,
                capturedAt.AddMinutes(5),
                maximumAge));
        Assert.True(
            GroundedEvidenceRefreshPolicy.CanReuseGeneratedResponse(
                0.04,
                0.18));
        Assert.False(
            GroundedEvidenceRefreshPolicy.CanReuseGeneratedResponse(
                0.24,
                0.18));
    }

    [Fact]
    public void GroundedProfilesIncreaseReasoningForExplicitAttention()
    {
        var settings = new AppSettings();

        var heartbeat = GroundedTurnProfile.For(
            GroundedTurnMode.Heartbeat,
            settings);
        var conversation = GroundedTurnProfile.For(
            GroundedTurnMode.Conversation,
            settings);
        var look = GroundedTurnProfile.For(GroundedTurnMode.Look, settings);
        var investigate = GroundedTurnProfile.For(
            GroundedTurnMode.Investigation,
            settings);

        Assert.Equal(("gpt-5.6-luna", "xhigh", "high"), (
            heartbeat.Model,
            heartbeat.ReasoningEffort,
            heartbeat.ImageDetail));
        Assert.Equal(("gpt-5.6-luna", "medium", "high"), (
            conversation.Model,
            conversation.ReasoningEffort,
            conversation.ImageDetail));
        Assert.Equal(("gpt-5.6-luna", "xhigh", "high"), (
            look.Model,
            look.ReasoningEffort,
            look.ImageDetail));
        Assert.Equal(("gpt-5.6-luna", "medium", "high"), (
            investigate.Model,
            investigate.ReasoningEffort,
            investigate.ImageDetail));
        Assert.False(look.IncludeJournal);
        Assert.False(conversation.IncludeJournal);
        Assert.True(investigate.IncludeJournal);
        Assert.Equal(TimeSpan.FromSeconds(90), investigate.Deadline);
        Assert.True(heartbeat.IncludeJournal);
        Assert.Equal(20, heartbeat.RecentJournalLimit);
        Assert.Equal(12, heartbeat.OpenThreadLimit);
        Assert.Equal((14, 42), (heartbeat.MinimumWords, heartbeat.MaximumWords));
        Assert.Equal(
            (8, 28),
            (conversation.MinimumWords, conversation.MaximumWords));
        Assert.Equal((25, 60), (look.MinimumWords, look.MaximumWords));
        Assert.Equal(
            (70, 100),
            (investigate.MinimumWords, investigate.MaximumWords));
    }

    [Theory]
    [InlineData(VoiceFloorOwner.ExplicitVisual, true)]
    [InlineData(VoiceFloorOwner.Investigation, true)]
    [InlineData(VoiceFloorOwner.CoreIntroduction, true)]
    [InlineData(VoiceFloorOwner.CommittedHeartbeat, true)]
    [InlineData(VoiceFloorOwner.Heartbeat, false)]
    [InlineData(VoiceFloorOwner.Realtime, false)]
    public void TravelerOwnedGroundedSpeechIsNeverDroppedForMutedRealtimeAudio(
        VoiceFloorOwner owner,
        bool expected)
    {
        Assert.Equal(expected, GroundedSpeechDeliveryPolicy.MustDeliver(owner));
    }

    [Theory]
    [InlineData(VoiceFloorOwner.CommittedHeartbeat, false)]
    [InlineData(VoiceFloorOwner.Heartbeat, true)]
    [InlineData(VoiceFloorOwner.Realtime, true)]
    [InlineData(VoiceFloorOwner.None, true)]
    public void CommittedHeartbeatResistsIncidentalLocalSpeechOnset(
        VoiceFloorOwner owner,
        bool expected)
    {
        Assert.Equal(
            expected,
            AutomaticSpeechPreemptionPolicy.ShouldPreemptOnLocalOnset(owner));
    }

    [Fact]
    public void InvestigationAlwaysDeliversAgainstItsFrozenTriggerFrame()
    {
        var capturedAt = DateTimeOffset.UtcNow;
        var deliveredAt = capturedAt.AddMinutes(5);
        var maximumAge = TimeSpan.FromSeconds(8);

        Assert.False(
            GroundedSpeechDeliveryPolicy.RequiresEvidenceValidation(
                VoiceFloorOwner.Investigation,
                capturedAt,
                deliveredAt,
                maximumAge));
        Assert.True(
            GroundedSpeechDeliveryPolicy.RequiresEvidenceValidation(
                VoiceFloorOwner.ExplicitVisual,
                capturedAt,
                deliveredAt,
                maximumAge));
        Assert.False(
            GroundedSpeechDeliveryPolicy.RequiresEvidenceValidation(
                VoiceFloorOwner.CoreIntroduction,
                capturedAt,
                deliveredAt,
                maximumAge));
    }

    [Fact]
    public void EveryStartupReceivesCoreIntroductionPriority()
    {
        Assert.Equal(
            VoiceFloorOwner.CoreIntroduction,
            StartupSpeechDeliveryPolicy.OwnerFor(null));
        Assert.Equal(
            VoiceFloorOwner.CoreIntroduction,
            StartupSpeechDeliveryPolicy.OwnerFor("   "));
        Assert.Equal(
            VoiceFloorOwner.CoreIntroduction,
            StartupSpeechDeliveryPolicy.OwnerFor("Hatchling"));
    }

    [Theory]
    [InlineData(VoiceFloorOwner.CoreIntroduction, true)]
    [InlineData(VoiceFloorOwner.Realtime, false)]
    [InlineData(VoiceFloorOwner.CommittedHeartbeat, false)]
    [InlineData(VoiceFloorOwner.Investigation, false)]
    public void StartupInputGateReleasesOnlyAfterIntroductionAudioCompletes(
        VoiceFloorOwner completedOwner,
        bool expected)
    {
        Assert.Equal(
            expected,
            StartupSpeechDeliveryPolicy
                .ShouldReleaseInputGateOnAudioCompleted(completedOwner));
    }

    [Theory]
    [InlineData("SolarSystem", "Character", 1.0, true, false, true, true)]
    [InlineData("EyeOfTheUniverse", "Character", 1.0, true, false, true, true)]
    [InlineData("SolarSystem", "Menu", 1.0, true, false, true, false)]
    [InlineData("SolarSystem", "Character", null, true, false, true, false)]
    [InlineData("TitleScreen", "Character", 1.0, true, false, true, false)]
    [InlineData("SolarSystem", "Character", 1.0, true, true, true, false)]
    [InlineData("SolarSystem", "Character", 1.0, false, false, true, false)]
    [InlineData("SolarSystem", "Character", 1.0, true, false, false, false)]
    public void StartupGreetingRequiresFreshLoadedPlayableGameState(
        string scene,
        string inputMode,
        double? loopElapsedSeconds,
        bool playerAlive,
        bool paused,
        bool saveLoaded,
        bool expected)
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new TelemetrySnapshot(
            1,
            1,
            now,
            loopElapsedSeconds,
            new TelemetryGameState(scene, paused, inputMode),
            null,
            null,
            new TelemetryPlayerState(
                playerAlive,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            null,
            null,
            null);
        var progress = new TelemetryPlayerProgress(
            1,
            1,
            now,
            saveLoaded,
            saveLoaded ? new string('a', 64) : null,
            "Traveler",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null);
        var status = new OuterWildsTelemetryStatus(
            true,
            true,
            "WebSocket",
            now,
            now,
            now,
            1,
            0,
            "test",
            null);

        Assert.Equal(
            expected,
            StartupGameReadinessPolicy.IsReady(
                snapshot,
                progress,
                status,
                TimeSpan.FromSeconds(3),
                now));
    }

    [Fact]
    public void StartupReadinessResetsWhenProfileSelectionChanges()
    {
        var now = DateTimeOffset.UtcNow;
        var tracker = new StartupGameReadinessTracker(
            TimeSpan.FromMilliseconds(1500));
        var snapshot = PlayableSnapshot(now);
        var status = FreshTelemetryStatus(now);
        var profileA = LoadedProfile(new string('a', 64), now);
        var profileB = LoadedProfile(new string('b', 64), now);

        Assert.False(tracker.Observe(
            snapshot,
            profileA,
            status,
            TimeSpan.FromSeconds(3),
            now));
        Assert.False(tracker.Observe(
            snapshot with { TimestampUtc = now.AddSeconds(1) },
            profileB with { TimestampUtc = now.AddSeconds(1) },
            status with { SnapshotTimestamp = now.AddSeconds(1) },
            TimeSpan.FromSeconds(3),
            now.AddSeconds(1)));
        Assert.False(tracker.Observe(
            snapshot with
            {
                TimestampUtc = now.AddSeconds(3),
                LoopElapsedSeconds = 1,
            },
            profileB with { TimestampUtc = now.AddSeconds(3) },
            status with { SnapshotTimestamp = now.AddSeconds(3) },
            TimeSpan.FromSeconds(3),
            now.AddSeconds(3)));
        Assert.True(tracker.Observe(
            snapshot with
            {
                Sequence = 3,
                TimestampUtc = now.AddSeconds(4),
                LoopElapsedSeconds = 1,
            },
            profileB with { TimestampUtc = now.AddSeconds(4) },
            status with { SnapshotTimestamp = now.AddSeconds(4) },
            TimeSpan.FromSeconds(3),
            now.AddSeconds(4)));
    }

    [Fact]
    public void StartupReadinessDoesNotRequireLoopClockToAdvance()
    {
        var now = DateTimeOffset.UtcNow;
        var tracker = new StartupGameReadinessTracker(
            TimeSpan.FromSeconds(5));
        var snapshot = PlayableSnapshot(now);
        var profile = LoadedProfile(new string('a', 64), now);
        var status = FreshTelemetryStatus(now);

        Assert.False(tracker.Observe(
            snapshot,
            profile,
            status,
            TimeSpan.FromSeconds(3),
            now));
        Assert.True(tracker.Observe(
            snapshot with
            {
                Sequence = snapshot.Sequence + 1,
                TimestampUtc = now.AddSeconds(5),
            },
            profile with { TimestampUtc = now.AddSeconds(5) },
            status with { SnapshotTimestamp = now.AddSeconds(5) },
            TimeSpan.FromSeconds(3),
            now.AddSeconds(5)));
    }

    private static TelemetrySnapshot PlayableSnapshot(DateTimeOffset now) =>
        new(
            1,
            1,
            now,
            1,
            new TelemetryGameState("SolarSystem", false, "Character"),
            null,
            null,
            new TelemetryPlayerState(
                true,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            null,
            null,
            null);

    private static TelemetryPlayerProgress LoadedProfile(
        string profileKey,
        DateTimeOffset now) =>
        new(
            1,
            1,
            now,
            true,
            profileKey,
            "Traveler",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null);

    private static OuterWildsTelemetryStatus FreshTelemetryStatus(
        DateTimeOffset now) =>
        new(
            true,
            true,
            "WebSocket",
            now,
            now,
            now,
            1,
            0,
            "test",
            null);

    [Fact]
    public void StartupProfileIsBriefAndFast()
    {
        var startup = GroundedTurnProfile.For(
            GroundedTurnMode.Startup,
            new AppSettings());

        Assert.Equal("xhigh", startup.ReasoningEffort);
        Assert.Equal(TimeSpan.FromSeconds(20), startup.Deadline);
        Assert.Equal((12, 8), (
            startup.RecentJournalLimit,
            startup.OpenThreadLimit));
        Assert.Equal((80, 125), (
            startup.MinimumWords,
            startup.MaximumWords));
    }

    [Fact]
    public void RecoveryProfileIsShortAndFast()
    {
        var recovery = GroundedTurnProfile.For(
            GroundedTurnMode.Recovery,
            new AppSettings());

        Assert.Equal("recovery telemetry", recovery.Kind);
        Assert.Equal("xhigh", recovery.ReasoningEffort);
        Assert.Equal(TimeSpan.FromSeconds(10), recovery.Deadline);
        Assert.Equal((4, 4), (
            recovery.RecentJournalLimit,
            recovery.OpenThreadLimit));
        Assert.Equal((18, 40), (
            recovery.MinimumWords,
            recovery.MaximumWords));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void RealtimeStateRequiresDeliveredGroundedSpeech(
        bool speechDelivered,
        bool frameAttached,
        bool expected)
    {
        Assert.Equal(
            expected,
            GroundedVisualStatePolicy.ShouldSynchronize(
                speechDelivered,
                frameAttached));
    }

    [Fact]
    public void VisualRecoveryOnlyBlamesTheViewForCaptureFailures()
    {
        var captureMessage = VisualRecoveryMessagePolicy.Build(
            new GameCaptureException("black"));
        var staleMessage = VisualRecoveryMessagePolicy.Build(
            new TimeoutException("stale"));
        var otherMessage = VisualRecoveryMessagePolicy.Build(
            new InvalidOperationException("busy"));

        Assert.Contains("dark or minimized", captureMessage);
        Assert.DoesNotContain("link", captureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("view changed", staleMessage);
        Assert.DoesNotContain("link", staleMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("missed that visual turn", otherMessage);
        Assert.DoesNotContain("link", otherMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConversationRecoveryNeverPretendsThatVisualEvidenceFailed()
    {
        var timeoutMessage = GroundedConversationRecoveryMessagePolicy.Build(
            new TimeoutException("slow"));
        var failureMessage = GroundedConversationRecoveryMessagePolicy.Build(
            new ArgumentNullException("journal"));

        Assert.Contains("words reached me", timeoutMessage);
        Assert.Contains("radio stumbled", failureMessage);
        Assert.DoesNotContain("view", timeoutMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("visual", failureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("show me", failureMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, true, false, false)]
    public void GroundedConversationKeepsRealtimeMutedBetweenExplicitSpeech(
        bool usesGroundedConversationTurns,
        bool pendingSpeechRequestsEmpty,
        bool latencyBridgeInProgress,
        bool expectedSkip)
    {
        Assert.Equal(
            expectedSkip,
            RealtimeOutputRestorePolicy.ShouldSkip(
                usesGroundedConversationTurns,
                pendingSpeechRequestsEmpty,
                latencyBridgeInProgress));
    }

    [Theory]
    [InlineData(VoiceFloorOwner.GroundedTraveler, true, true)]
    [InlineData(VoiceFloorOwner.GroundedTraveler, false, false)]
    [InlineData(VoiceFloorOwner.Realtime, true, false)]
    [InlineData(VoiceFloorOwner.Investigation, true, false)]
    public void ConversationFillerRetainsItsFloorUntilGroundedHandoff(
        VoiceFloorOwner owner,
        bool handoffPending,
        bool expected)
    {
        Assert.Equal(
            expected,
            GroundedFillerHandoffPolicy.ShouldRetainFloor(
                owner,
                handoffPending));
        Assert.True(
            GroundedFillerHandoffPolicy.OutputIdleTimeout
                > TimeSpan.FromSeconds(3));
        Assert.True(
            GroundedFillerHandoffPolicy.RequiredQuiet
                > TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(false, VisualRequestMode.None, false)]
    [InlineData(false, VisualRequestMode.Investigation, true)]
    [InlineData(true, VisualRequestMode.None, true)]
    public void TravelerRoutingCanIsolateOrdinaryConversationAndAlwaysGroundsVisualWork(
        bool usesGroundedConversationTurns,
        VisualRequestMode visualMode,
        bool expected)
    {
        Assert.Equal(
            expected,
            GroundedTravelerRoutingPolicy.ShouldGround(
                usesGroundedConversationTurns,
                visualMode));
    }

    [Theory]
    [InlineData(
        "investigate what's in front of me",
        "investigate what's in front of me",
        12,
        true)]
    [InlineData(
        "investigate what's in front",
        "investigate what's in front of me",
        89,
        true)]
    [InlineData(
        "investigate what's in front of me",
        "where should I go",
        12,
        false)]
    [InlineData(
        "investigate what's in front of me",
        "investigate what's in front of me",
        91,
        false)]
    public void LateFinalInvestigationIsDeduplicatedForTheProtectedTurn(
        string promoted,
        string final,
        int ageSeconds,
        bool expected)
    {
        Assert.Equal(
            expected,
            PromotedProvisionalTranscriptPolicy.Matches(
                promoted,
                final,
                TimeSpan.FromSeconds(ageSeconds),
                TimeSpan.FromSeconds(90)));
    }

    [Theory]
    [InlineData(0.18, 0.18, true)]
    [InlineData(0.179, 0.18, false)]
    [InlineData(double.NaN, 0.18, false)]
    public void AutomaticVisualTurnsRequireMeaningfulFreshEvidence(
        double sceneConfidence,
        double minimumSceneConfidence,
        bool expected)
    {
        Assert.Equal(
            expected,
            AutomaticVisualUpdatePolicy.ShouldGenerate(
                sceneConfidence,
                minimumSceneConfidence));
    }

    [Fact]
    public void CommittedSpeechKeepsTheFloorUntilExplicitlyReleased()
    {
        var arbiter = new VoiceFloorArbiter();
        var now = DateTimeOffset.UtcNow;

        Assert.True(
            arbiter.TryAcquire(
                VoiceFloorOwner.Heartbeat,
                "heartbeat",
                now).Acquired);
        var traveler = arbiter.TryAcquire(
            VoiceFloorOwner.Traveler,
            "traveler",
            now.AddMilliseconds(1));
        Assert.True(traveler.Acquired);
        Assert.Equal(VoiceFloorOwner.Heartbeat, traveler.PreemptedOwner);
        var committed = arbiter.TryAcquire(
            VoiceFloorOwner.CommittedHeartbeat,
            "committed",
            now.AddMilliseconds(2));
        Assert.True(committed.Acquired);
        Assert.Equal(VoiceFloorOwner.Traveler, committed.PreemptedOwner);
        Assert.False(
            arbiter.TryAcquire(
                VoiceFloorOwner.Traveler,
                "brief-interruption",
                now.AddMilliseconds(3)).Acquired);
        var visual = arbiter.TryAcquire(
            VoiceFloorOwner.ExplicitVisual,
            "visual",
            now.AddMilliseconds(4));
        Assert.True(visual.Acquired);
        Assert.Equal(VoiceFloorOwner.CommittedHeartbeat, visual.PreemptedOwner);
        var investigation = arbiter.TryAcquire(
            VoiceFloorOwner.Investigation,
            "investigation",
            now.AddMilliseconds(5));
        Assert.True(investigation.Acquired);
        Assert.Equal(VoiceFloorOwner.ExplicitVisual, investigation.PreemptedOwner);
        var introduction = arbiter.TryAcquire(
            VoiceFloorOwner.CoreIntroduction,
            "core-introduction",
            now.AddMilliseconds(6));
        Assert.True(introduction.Acquired);
        Assert.Equal(VoiceFloorOwner.Investigation, introduction.PreemptedOwner);
        Assert.False(
            arbiter.TryAcquire(
                VoiceFloorOwner.Traveler,
                "late-realtime",
                now.AddMilliseconds(7)).Acquired);
    }

    [Fact]
    public void PrefixTranscriptRevisionsRemainOneUtterance()
    {
        var coalescer = new TranscriptRevisionCoalescer();
        var now = DateTimeOffset.UtcNow;

        var first = coalescer.Observe("Can you", now);
        var second = coalescer.Observe(
            "Can you look at this",
            now.AddMilliseconds(500));
        var duplicate = coalescer.Observe(
            "Can you look at this",
            now.AddMilliseconds(700));

        Assert.Equal(first.UtteranceId, second.UtteranceId);
        Assert.True(second.ReplacedPrevious);
        Assert.Equal(1, second.Revision);
        Assert.True(duplicate.Duplicate);
        Assert.Equal(second.TextHash, duplicate.TextHash);
    }

    [Fact]
    public void DueHeartbeatWaitsForStableQuietWithoutRearming()
    {
        var scheduler = new ProactiveHeartbeatScheduler(
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(45),
            TimeSpan.FromMilliseconds(1500),
            static (_, _) => 15);
        var start = DateTimeOffset.UtcNow;
        scheduler.Arm(start);

        scheduler.ObserveBusy(start.AddSeconds(16));
        Assert.True(scheduler.Pending);
        scheduler.ObserveQuiet(start.AddSeconds(20));
        Assert.False(scheduler.IsReady(start.AddSeconds(21)));
        Assert.True(scheduler.IsReady(start.AddSeconds(21.5)));
        Assert.Equal(start.AddSeconds(15), scheduler.NextAt);
    }

    [Fact]
    public void DueHeartbeatSurvivesConversationCompletion()
    {
        var scheduler = new ProactiveHeartbeatScheduler(
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(45),
            TimeSpan.FromMilliseconds(1500),
            static (_, _) => 15);
        var start = DateTimeOffset.UtcNow;
        scheduler.Arm(start);
        scheduler.ObserveBusy(start.AddSeconds(16));

        Assert.True(
            scheduler.ObserveConversationCompleted(start.AddSeconds(20)));
        Assert.True(scheduler.Pending);
        Assert.Equal(start.AddSeconds(15), scheduler.NextAt);
        Assert.False(scheduler.IsReady(start.AddSeconds(21)));
        Assert.True(scheduler.IsReady(start.AddSeconds(21.5)));
    }

    [Fact]
    public void EarlyConversationCompletionStillRequestsRearm()
    {
        var scheduler = new ProactiveHeartbeatScheduler(
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(45),
            TimeSpan.FromMilliseconds(1500),
            static (_, _) => 15);
        var start = DateTimeOffset.UtcNow;
        scheduler.Arm(start);

        Assert.False(
            scheduler.ObserveConversationCompleted(start.AddSeconds(5)));
        Assert.False(scheduler.Pending);
    }

    [Fact]
    public void ThirtyMinuteQuietSoakKeepsEveryHeartbeatInsideCadence()
    {
        var sequence = 14;
        var scheduler = new ProactiveHeartbeatScheduler(
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(45),
            TimeSpan.FromMilliseconds(1500),
            (_, _) => sequence = sequence == 30 ? 15 : sequence + 1);
        var start = DateTimeOffset.UtcNow;
        var previous = start;
        var now = start;
        var intervals = new List<TimeSpan>();
        scheduler.Arm(start);

        while (now < start.AddMinutes(30))
        {
            now = now.AddMilliseconds(500);
            if (!scheduler.IsReady(now))
            {
                continue;
            }

            intervals.Add(now - previous);
            previous = now;
            scheduler.Arm(now);
        }

        Assert.True(intervals.Count >= 60);
        Assert.All(
            intervals,
            interval => Assert.InRange(
                interval,
                TimeSpan.FromSeconds(15),
                TimeSpan.FromSeconds(30)));
    }
}
