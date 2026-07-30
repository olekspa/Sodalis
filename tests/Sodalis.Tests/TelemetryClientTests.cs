using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class TelemetryClientTests
{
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
