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
            "Player: inside ship, at flight controls, underwater, in zero gravity, "
                + "suffocating, health 60%, oxygen 20%, fuel 15%",
            context);
        Assert.DoesNotContain("suited", context);
        Assert.DoesNotContain("airborne", context);
        Assert.DoesNotContain("grounded", context);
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

        Assert.Contains("Ship alert: damaged; hull breached; reactor critical; autopilot active", context);
        Assert.DoesNotContain("42m", context);
        Assert.DoesNotContain("The Stranger", context);
        Assert.DoesNotContain("oxygen 12", context);
        Assert.DoesNotContain("fuel 34", context);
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
        Assert.Contains("Do not present location, target, tool, or condition", context);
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
}
