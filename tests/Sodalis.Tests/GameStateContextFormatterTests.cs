using System.Text.Json;
using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class GameStateContextFormatterTests
{
    private static readonly DateTimeOffset Now =
        DateTimeOffset.Parse("2026-07-27T18:00:02Z");

    [Fact]
    public void FreshTelemetryIsMarkedAuthoritativeAndReadable()
    {
        var snapshot = Snapshot(Now.AddSeconds(-1));
        var telemetryEvent = new TelemetryEvent(
            1, "event-1", 12, Now.AddSeconds(-1), 315, "ITEM_PICKED_UP",
            JsonDocument.Parse("""{"item":"Warp Core"}""").RootElement.Clone());
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 1, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot, [telemetryEvent], status, TimeSpan.FromSeconds(3), Now);

        Assert.Contains("Status: fresh", context);
        Assert.Contains("Location: Brittle Hollow > Hanging City", context);
        Assert.Contains(
            "Area: Hanging City crossroads (active sector hierarchy)",
            context);
        Assert.Contains("Dream entry area: Hidden Gorge", context);
        Assert.Contains("Looking at: Riebeck (NPC), 2.5m away", context);
        Assert.DoesNotContain("200m away", context);
        Assert.DoesNotContain("Ship:", context);
        Assert.DoesNotContain("airborne", context);
        Assert.DoesNotContain("grounded", context);
        Assert.DoesNotContain("outside ship", context);
        Assert.DoesNotContain("not at controls", context);
        Assert.DoesNotContain("Dialogue: inactive", context);
        Assert.DoesNotContain("Dream World: no", context);
        Assert.Contains("item picked up: Warp Core", context);
        Assert.Contains(
            "Current loop timer: #8; 05:15 elapsed; 16:45 remaining",
            context);
        Assert.Contains("never estimate them from conversation", context);
        Assert.Contains(
            "For 'where am I' or another location question, answer from Location and Area only",
            context);
        Assert.Contains(
            "For 'who am I' or 'what is my name', use the traveler's stored self-identity",
            context);
    }

    [Fact]
    public void LockedFirstExpeditionOmitsLoopTimerAndLoopEvents()
    {
        var snapshot = Snapshot(Now.AddSeconds(-1));
        var loopEvent = new TelemetryEvent(
            1,
            "event-loop",
            12,
            Now.AddSeconds(-1),
            315,
            "LOOP_STARTED",
            JsonDocument.Parse("""{"loop":1}""").RootElement.Clone());
        var status = new OuterWildsTelemetryStatus(
            true,
            true,
            "websocket",
            Now,
            Now,
            snapshot.TimestampUtc,
            snapshot.Sequence,
            1,
            "0.1.0",
            null);

        var context = GameStateContextFormatter.Format(
            snapshot,
            [loopEvent],
            status,
            TimeSpan.FromSeconds(3),
            Now,
            includeLoopState: false);

        Assert.DoesNotContain("Current loop timer", context);
        Assert.DoesNotContain("loop started", context);
    }

    [Fact]
    public void CanonicalNpcTargetProducesDirectIdentityEvidence()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                LookTargetIdentityConfidence = "direct",
                LookTargetIdentityBasis =
                    "CharacterDialogueTree canonical character name",
            },
        };
        var context = Format(snapshot);

        Assert.Contains(
            "Identity evidence: DIRECT: center target is canonical NPC Riebeck",
            context);
        Assert.Contains("State the name confidently", context);
    }

    [Fact]
    public void CanonicalMicaTargetProducesSelfRecognitionEvidence()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                LookTargetName = "Mica",
                LookTargetIdentityConfidence = "direct",
                LookTargetIdentityBasis =
                    "CharacterDialogueTree canonical character name",
            },
        };
        var context = Format(snapshot);

        Assert.Contains("canonical NPC Mica", context);
        Assert.Contains("Mica's in-game Village self", context);
        Assert.Contains("Self-recognize in first person", context);
    }

    [Fact]
    public void ActiveConversationPartnerOutranksLookTargetInference()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                DialogueActive = true,
                ConversationPartner = "Slate",
            },
        };
        var context = Format(snapshot);

        Assert.Contains(
            "Identity evidence: DIRECT: active conversation partner is Slate",
            context);
    }

    [Fact]
    public void SingleNearbyNpcCanBeNamedWithoutCenteringThem()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                LookTargetType = null,
                LookTargetName = null,
                NearbyNpcName = "Slate",
                NearbyNpcDistance = 1.4,
                NearbyNpcCount = 1,
            },
        };
        var context = Format(snapshot);

        Assert.Contains(
            "Identity evidence: NEARBY: Slate is the only NPC within 6m",
            context);
        Assert.Contains("state the name naturally and confidently", context);
        Assert.Contains("Do not mention proximity tracking", context);
    }

    [Fact]
    public void MultipleNearbyNpcsFailClosed()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                LookTargetType = null,
                LookTargetName = null,
                NearbyNpcName = "Slate",
                NearbyNpcDistance = 1.4,
                NearbyNpcCount = 2,
            },
        };
        var context = Format(snapshot);

        Assert.Contains("Identity evidence: NEARBY-AMBIGUOUS", context);
        Assert.Contains("6m; the nearest is Slate", context);
        Assert.Contains("Do not say the candidate name", context);
        Assert.Contains("exact word investigate", context);
    }

    [Fact]
    public void ReadableNpcHierarchyNameFailsClosed()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                LookTargetIdentityConfidence = "probable",
                LookTargetIdentityBasis =
                    "NPC dialogue component and readable hierarchy name",
            },
        };
        var context = Format(snapshot);

        Assert.Contains("Identity evidence: PROBABLE", context);
        Assert.Contains("Do not say the candidate name", context);
        Assert.Contains("exact word investigate", context);
    }

    [Fact]
    public void UnnamedNpcFailsClosed()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                LookTargetName = null,
            },
        };
        var context = Format(snapshot);

        Assert.Contains("Identity evidence: AMBIGUOUS", context);
        Assert.Contains("Do not infer a candidate", context);
        Assert.Contains("exact word investigate", context);
    }

    [Fact]
    public void MissingNpcProducesNoIdentityInstruction()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Interaction = baseline.Interaction! with
            {
                LookTargetType = null,
                LookTargetName = null,
            },
        };
        var context = Format(snapshot);

        Assert.DoesNotContain("Identity evidence:", context);
        Assert.DoesNotContain("talk prompt", context);
        Assert.DoesNotContain("face the person", context);
    }

    [Fact]
    public void IdentityEvidenceCanBeExcludedFromProactiveContext()
    {
        var snapshot = Snapshot(Now.AddSeconds(-1));
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 0, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot,
            [],
            status,
            TimeSpan.FromSeconds(3),
            Now,
            includeIdentityEvidence: false);

        Assert.Contains("Looking at: Riebeck (NPC)", context);
        Assert.DoesNotContain("Identity evidence:", context);
    }

    [Fact]
    public void PlayerContextIncludesOnlyAffirmativeOrActionableState()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Player = baseline.Player! with
            {
                InsideShip = true,
                SeatedAtControls = true,
                Underwater = true,
                InZeroGravity = true,
                Suffocating = true,
                HealthPercent = 60,
                OxygenPercent = 20,
                FuelPercent = 15,
            },
        };
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 0, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot, [], status, TimeSpan.FromSeconds(3), Now);

        Assert.Contains(
            "Player: inside ship, in zero gravity, "
                + "suffocating, oxygen 20%, fuel 15%",
            context);
        Assert.DoesNotContain("underwater", context);
        Assert.DoesNotContain("health 60%", context);
        Assert.DoesNotContain("suited", context);
        Assert.DoesNotContain("airborne", context);
        Assert.DoesNotContain("grounded", context);
    }

    [Fact]
    public void RoutineWaterContactAndMinorDamageAreNotConversationalHooks()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Player = baseline.Player! with
            {
                Underwater = true,
                HealthPercent = 82,
                OxygenPercent = 100,
                Suffocating = false,
            },
        };
        var minorDamage = new TelemetryEvent(
            1,
            "minor-damage",
            snapshot.Sequence,
            Now.AddSeconds(-1),
            315,
            "PLAYER_DAMAGED",
            JsonDocument.Parse(
                """{"previousHealth":88,"health":82}""")
                .RootElement
                .Clone());
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 1, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot,
            [minorDamage],
            status,
            TimeSpan.FromSeconds(3),
            Now);

        Assert.DoesNotContain("underwater", context);
        Assert.DoesNotContain("health 82%", context);
        Assert.DoesNotContain("player damaged", context);
    }

    [Fact]
    public void GenuineDrowningOrSevereDamageStillReachesMica()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Player = baseline.Player! with
            {
                Underwater = true,
                HealthPercent = 25,
                OxygenPercent = 12,
                Suffocating = true,
            },
        };
        var severeDamage = new TelemetryEvent(
            1,
            "severe-damage",
            snapshot.Sequence,
            Now.AddSeconds(-1),
            315,
            "PLAYER_DAMAGED",
            JsonDocument.Parse(
                """{"previousHealth":55,"health":25}""")
                .RootElement
                .Clone());
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 1, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot,
            [severeDamage],
            status,
            TimeSpan.FromSeconds(3),
            Now);

        Assert.Contains("suffocating", context);
        Assert.Contains("health 25%", context);
        Assert.Contains("oxygen 12%", context);
        Assert.Contains("player damaged", context);
        Assert.DoesNotContain("underwater", context);
    }

    [Fact]
    public void HolsteredToolAndMissingLookTargetAreOmitted()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Tools = baseline.Tools! with { ToolRaised = false },
            Interaction = baseline.Interaction! with
            {
                LookTargetName = null,
                DialogueActive = false,
            },
        };
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 0, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot, [], status, TimeSpan.FromSeconds(3), Now);

        Assert.DoesNotContain("Active tool:", context);
        Assert.DoesNotContain("holstered", context);
        Assert.DoesNotContain("Looking at:", context);
        Assert.DoesNotContain("Dialogue:", context);
    }

    [Fact]
    public void ShipTelemetryIncludesOnlyActionableStateWithoutDistanceOrTarget()
    {
        var snapshot = Snapshot(Now.AddSeconds(-1)) with
        {
            Ship = new TelemetryShipState(
                true, 42, null, true, false, true, true, true,
                "The Stranger", false, 12, 34, ["reactor"]),
        };
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 0, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot, [], status, TimeSpan.FromSeconds(3), Now);

        Assert.Contains("Ship alert: hull breached; reactor critical", context);
        Assert.DoesNotContain("damaged", context);
        Assert.Contains("Autopilot destination: The Stranger", context);
        Assert.DoesNotContain("landing mode", context);
        Assert.DoesNotContain("42m", context);
        Assert.DoesNotContain("oxygen 12", context);
        Assert.DoesNotContain("fuel 34", context);
    }

    [Fact]
    public void RoutinePilotingRoughLandingAndMinorShipDamageAreOmitted()
    {
        var baseline = Snapshot(Now.AddSeconds(-1));
        var snapshot = baseline with
        {
            Player = baseline.Player! with
            {
                InsideShip = true,
                SeatedAtControls = true,
            },
            Ship = new TelemetryShipState(
                true,
                0,
                new TelemetryVector3(4, -2, 1),
                true,
                false,
                false,
                false,
                true,
                "The Stranger",
                true,
                100,
                80,
                ["left landing gear"]),
        };
        var componentDamage = new TelemetryEvent(
            1,
            "landing-gear-bump",
            snapshot.Sequence,
            Now.AddSeconds(-1),
            315,
            "SHIP_COMPONENT_DAMAGED",
            JsonDocument.Parse(
                """{"component":"left landing gear"}""")
                .RootElement
                .Clone());
        var cockpitEntry = new TelemetryEvent(
            1,
            "cockpit-entry",
            snapshot.Sequence,
            Now.AddSeconds(-1),
            315,
            "PLAYER_ENTERED_COCKPIT",
            JsonDocument.Parse("{}").RootElement.Clone());
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 2, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot,
            [componentDamage, cockpitEntry],
            status,
            TimeSpan.FromSeconds(3),
            Now);

        Assert.Contains("Player: inside ship", context);
        Assert.DoesNotContain("flight controls", context);
        Assert.DoesNotContain("Ship alert", context);
        Assert.Contains("Autopilot destination: The Stranger", context);
        Assert.DoesNotContain("landing", context);
        Assert.DoesNotContain("component damaged", context);
        Assert.DoesNotContain("cockpit", context, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AutopilotWithoutNamedDestinationIsOmitted()
    {
        var snapshot = Snapshot(Now.AddSeconds(-1)) with
        {
            Ship = new TelemetryShipState(
                true, 0, null, false, false, false, false,
                true, null, false, 100, 100, []),
        };
        var status = new OuterWildsTelemetryStatus(
            true, true, "websocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 0, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot, [], status, TimeSpan.FromSeconds(3), Now);

        Assert.DoesNotContain("Autopilot", context);
    }

    [Fact]
    public void StaleTelemetryExplicitlyForbidsCurrentStateClaims()
    {
        var snapshot = Snapshot(Now.AddSeconds(-10));
        var status = new OuterWildsTelemetryStatus(
            true, false, "file", null, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 0, null, "socket reconnecting");

        var context = GameStateContextFormatter.Format(
            snapshot, [], status, TimeSpan.FromSeconds(3), Now);

        Assert.Contains("Status: stale", context);
        Assert.Contains("No snapshot fields are supplied", context);
        Assert.DoesNotContain("Location:", context);
        Assert.DoesNotContain("Active tool:", context);
    }

    [Fact]
    public void VisualContextReportsFrameAndSnapshotAlignment()
    {
        var frame = Now.AddSeconds(-1);
        var snapshot = Snapshot(frame.AddMilliseconds(-250));
        var status = new OuterWildsTelemetryStatus(
            true, true, "WebSocket", Now, Now, snapshot.TimestampUtc,
            snapshot.Sequence, 0, "0.1.0", null);

        var context = GameStateContextFormatter.Format(
            snapshot,
            [],
            status,
            TimeSpan.FromSeconds(3),
            Now,
            frame);

        Assert.Contains("frame 1.0s old", context);
        Assert.Contains("telemetry is 0.25s from its capture", context);
    }

    private static TelemetrySnapshot Snapshot(DateTimeOffset timestamp) =>
        new(
            1,
            12,
            timestamp,
            315,
            new TelemetryGameState("SolarSystem", false, "Character"),
            new TelemetryLoopState(8, 315, 1005, 1, false, false),
            new TelemetryLocationState(
                "Brittle Hollow", ["Hanging City"], "Brittle Hollow",
                "Hanging City", true, false, false, false, false, false, null, null)
            {
                Area = "Hanging City crossroads",
                AreaBasis = "active sector hierarchy",
                DreamEntryArea = "Hidden Gorge",
            },
            new TelemetryPlayerState(
                true, null, true, false, false, false, false, false,
                100, 90, 100, null, null, null, null, true),
            new TelemetryShipState(
                true, 200, null, false, false, false, false, false, null, false,
                100, 100, []),
            new TelemetryToolState(
                "Signalscope", true, null, null, null, false, null),
            new TelemetryInteractionState(
                false, null, null, "NPC", "Riebeck", 2.5, "Talk"));

    private static string Format(TelemetrySnapshot snapshot)
    {
        var status = new OuterWildsTelemetryStatus(
            true,
            true,
            "websocket",
            Now,
            Now,
            snapshot.TimestampUtc,
            snapshot.Sequence,
            0,
            "0.1.0",
            null);
        return GameStateContextFormatter.Format(
            snapshot,
            [],
            status,
            TimeSpan.FromSeconds(3),
            Now);
    }
}
