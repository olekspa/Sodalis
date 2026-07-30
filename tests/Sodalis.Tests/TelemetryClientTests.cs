using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class TelemetryClientTests
{
    [Fact]
    public void RealtimeToolContextIsCompactFreshAndIncludesUsefulLiveState()
    {
        var timestamp = DateTimeOffset.Parse("2026-07-30T16:00:00Z");
        var snapshot = new TelemetrySnapshot(
            1,
            42,
            timestamp,
            754,
            new TelemetryGameState("SolarSystem", false, "Character"),
            new TelemetryLoopState(3, 754, 566, 1, false, false),
            new TelemetryLocationState(
                "Timber Hearth",
                ["Village"],
                "Village",
                null,
                false,
                false,
                false,
                false,
                false,
                false,
                null,
                null)
            {
                Area = "Village campfire",
                AreaBasis = "volume",
            },
            new TelemetryPlayerState(
                true,
                null,
                true,
                false,
                false,
                false,
                false,
                false,
                100,
                100,
                100,
                null,
                null,
                null,
                null,
                false),
            new TelemetryShipState(
                true,
                20,
                null,
                false,
                false,
                false,
                false,
                false,
                null,
                false,
                100,
                100,
                null),
            new TelemetryToolState(
                "Signalscope",
                true,
                null,
                "Outer Wilds Ventures",
                "Esker",
                false,
                null),
            new TelemetryInteractionState(
                false,
                null,
                null,
                "NPC",
                "Slate",
                2.2,
                "Talk")
            {
                LookTargetIdentityConfidence = "direct",
                NearbyNpcName = "Slate",
                NearbyNpcDistance = 2.2,
                NearbyNpcCount = 1,
            });
        var status = new OuterWildsTelemetryStatus(
            true,
            true,
            "websocket",
            timestamp,
            timestamp,
            timestamp,
            42,
            0,
            "test",
            null);

        var context = RealtimeGameStateToolFormatter.Format(
            snapshot,
            status,
            TimeSpan.FromSeconds(3),
            timestamp.AddSeconds(0.5),
            includeLoopState: true);

        Assert.Contains("status=fresh", context);
        Assert.Contains("loopElapsed=12:34", context);
        Assert.Contains("loopRemaining=09:26", context);
        Assert.Contains("area=Village campfire", context);
        Assert.Contains("lookTargetName=Slate", context);
        Assert.Contains("signalTarget=Esker", context);
        Assert.DoesNotContain("healthPercent=100", context);
        Assert.DoesNotContain("[OUTER WILDS LIVE TELEMETRY", context);
        Assert.True(context.Length < 900);
    }

    [Theory]
    [InlineData("LOOK_TARGET_CHANGED")]
    [InlineData("CONVERSATION_STARTED")]
    public void IdentityBearingEventsPreloadRealtimeContext(string eventType)
    {
        Assert.True(
            OuterWildsTelemetryClient.IsRealtimeContextPushEvent(eventType));
    }

    [Fact]
    public async Task RecentEventQueueIsBoundedAndDeduplicated()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "sodalis-tests",
            Guid.NewGuid().ToString("N"));
        var paths = new AppPaths(dataDirectoryOverride: directory);
        await using var client = new OuterWildsTelemetryClient(
            new AppSettings(),
            paths,
            new AppLog(paths, "telemetry-test"));

        try
        {
            var timestamp = DateTimeOffset.UtcNow;
            var importantEvents = new List<string>();
            client.ImportantEventReceived +=
                (_, telemetryEvent) => importantEvents.Add(telemetryEvent.Type);
            client.AcceptMessage(
                new ParsedTelemetryMessage(
                    TelemetryMessageKind.Event,
                    Event: new TelemetryEvent(
                        1,
                        "cockpit-entry",
                        0,
                        timestamp,
                        null,
                        "PLAYER_ENTERED_COCKPIT",
                        System.Text.Json.JsonDocument.Parse("{}")
                            .RootElement
                            .Clone())),
                timestamp);
            Assert.DoesNotContain("PLAYER_ENTERED_COCKPIT", importantEvents);

            for (var index = 0; index < 70; index++)
            {
                var telemetryEvent = new TelemetryEvent(
                    1,
                    $"event-{index}",
                    index,
                    timestamp,
                    null,
                    "LOCATION_CHANGED",
                    System.Text.Json.JsonDocument.Parse("{}").RootElement.Clone());
                client.AcceptMessage(
                    new ParsedTelemetryMessage(
                        TelemetryMessageKind.Event,
                        Event: telemetryEvent),
                    timestamp);
            }

            var duplicate = new TelemetryEvent(
                1,
                "event-69",
                70,
                timestamp,
                null,
                "LOCATION_CHANGED",
                System.Text.Json.JsonDocument.Parse("{}").RootElement.Clone());
            client.AcceptMessage(
                new ParsedTelemetryMessage(
                    TelemetryMessageKind.Event,
                    Event: duplicate),
                timestamp);

            var events = client.GetRecentGameEvents(
                maximumAge: TimeSpan.FromMinutes(1),
                maximumCount: 64,
                now: timestamp);

            Assert.Equal(64, events.Count);
            Assert.Equal("event-6", events[0].EventId);
            Assert.Equal("event-69", events[^1].EventId);
            Assert.Equal(64, events.Select(item => item.EventId).Distinct().Count());

            var discovery = new TelemetryEvent(
                1,
                "discovery-1",
                71,
                timestamp.AddMinutes(-5),
                null,
                "SHIP_LOG_FACT_REVEALED",
                System.Text.Json.JsonDocument.Parse(
                    """{"factId":"TEST_FACT"}""").RootElement.Clone());
            client.AcceptMessage(
                new ParsedTelemetryMessage(
                    TelemetryMessageKind.Event,
                    Event: discovery),
                timestamp);

            Assert.Contains(
                "discovery-1",
                client.GetPendingDiscoveryEventIds());
            Assert.Contains(
                "TEST_FACT",
                client.BuildContext(timestamp));

            client.AcknowledgeDiscoveryEvents(["discovery-1"]);
            Assert.DoesNotContain(
                "discovery-1",
                client.GetPendingDiscoveryEventIds());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
