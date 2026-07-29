using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class TelemetryProtocolParserTests
{
    [Fact]
    public void ParseSnapshotEnvelopePreservesObjectiveState()
    {
        const string json =
            """
            {
              "kind": "snapshot",
              "payload": {
                "protocolVersion": 1,
                "sequence": 42,
                "timestampUtc": "2026-07-27T18:00:00Z",
                "loopElapsedSeconds": 315,
                "game": { "scene": "SolarSystem", "paused": false, "inputMode": "Character" },
                "location": {
                  "astroObject": "Brittle Hollow",
                  "sectors": ["Brittle Hollow", "Hanging City"],
                  "sector": "Brittle Hollow",
                  "subsector": "Hanging City",
                  "area": "Hanging City crossroads",
                  "areaBasis": "active sector hierarchy",
                  "dreamEntryArea": "Hidden Gorge",
                  "inDreamWorld": false
                },
                "player": { "alive": true, "wearingSuit": true, "insideShip": false },
                "tools": { "activeTool": "Signalscope", "probeLaunched": false },
                "interaction": {
                  "lookTargetType": "NPC",
                  "lookTargetName": "Riebeck",
                  "lookTargetDistance": 2.5,
                  "lookTargetIdentityConfidence": "direct",
                  "lookTargetIdentityBasis": "CharacterDialogueTree canonical character name"
                }
              }
            }
            """;

        var result = TelemetryProtocolParser.Parse(json);

        Assert.Equal(TelemetryMessageKind.Snapshot, result.Kind);
        Assert.Equal(42, result.Snapshot!.Sequence);
        Assert.Equal("Hanging City", result.Snapshot.Location!.Subsector);
        Assert.Equal("Hanging City crossroads", result.Snapshot.Location.Area);
        Assert.Equal("active sector hierarchy", result.Snapshot.Location.AreaBasis);
        Assert.Equal("Hidden Gorge", result.Snapshot.Location.DreamEntryArea);
        Assert.Equal("Riebeck", result.Snapshot.Interaction!.LookTargetName);
        Assert.Equal(
            "direct",
            result.Snapshot.Interaction.LookTargetIdentityConfidence);
        Assert.Contains(
            "canonical character name",
            result.Snapshot.Interaction.LookTargetIdentityBasis);
    }

    [Fact]
    public void ParseEventEnvelopePreservesTypedPayload()
    {
        const string json =
            """
            {
              "kind": "event",
              "payload": {
                "protocolVersion": 1,
                "eventId": "event-1",
                "sequence": 9,
                "timestampUtc": "2026-07-27T18:00:01Z",
                "type": "SHIP_LOG_FACT_REVEALED",
                "data": { "factId": "BH_HANGING_CITY_X1" }
              }
            }
            """;

        var result = TelemetryProtocolParser.Parse(json);

        Assert.Equal(TelemetryMessageKind.Event, result.Kind);
        Assert.Equal("SHIP_LOG_FACT_REVEALED", result.Event!.Type);
        Assert.Equal("BH_HANGING_CITY_X1", result.Event.Data.GetProperty("factId").GetString());
    }

    [Fact]
    public void ParseProgressV2PreservesProfileAndExistingKnowledge()
    {
        const string json =
            """
            {
              "kind": "progress",
              "payload": {
                "protocolVersion": 2,
                "sequence": 7,
                "timestampUtc": "2026-07-29T18:00:00Z",
                "saveLoaded": true,
                "profileKey": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                "profileDisplayName": "Traveler",
                "saveVersion": "1.1.16",
                "loopCount": 12,
                "fullTimeLoops": 9,
                "knowsLaunchCodes": true,
                "warpedToEye": false,
                "shipLogFacts": [
                  {
                    "factId": "TH_VILLAGE_X1",
                    "entryId": "TH_VILLAGE",
                    "text": "The launch codes are available.",
                    "read": true,
                    "revealOrder": 3
                  }
                ],
                "knownSignals": ["SIGNAL_TRAVELER"],
                "knownFrequencies": ["Traveler"]
              }
            }
            """;

        var result = TelemetryProtocolParser.Parse(json);

        Assert.Equal(TelemetryMessageKind.Progress, result.Kind);
        Assert.True(result.Progress!.SaveLoaded);
        Assert.Equal("Traveler", result.Progress.ProfileDisplayName);
        Assert.Equal(
            "TH_VILLAGE_X1",
            Assert.Single(result.Progress.ShipLogFacts ?? []).FactId);
        Assert.Equal(
            "Traveler",
            Assert.Single(result.Progress.KnownFrequencies ?? []));
    }
}
