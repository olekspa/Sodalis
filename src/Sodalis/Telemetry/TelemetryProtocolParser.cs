using System.Text.Json;

namespace Sodalis.Telemetry;

public enum TelemetryMessageKind
{
    Unknown,
    Hello,
    Snapshot,
    Progress,
    Event,
}

public sealed record ParsedTelemetryMessage(
    TelemetryMessageKind Kind,
    TelemetryHello? Hello = null,
    TelemetrySnapshot? Snapshot = null,
    TelemetryPlayerProgress? Progress = null,
    TelemetryEvent? Event = null);

public static class TelemetryProtocolParser
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
        };

    public static ParsedTelemetryMessage Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var kind = root.TryGetProperty("kind", out var kindProperty)
            ? kindProperty.GetString()
            : null;
        var payload = root.TryGetProperty("payload", out var payloadProperty)
            ? payloadProperty
            : root;

        return kind?.ToLowerInvariant() switch
        {
            "hello" => new ParsedTelemetryMessage(
                TelemetryMessageKind.Hello,
                Hello: Deserialize<TelemetryHello>(payload)),
            "snapshot" => new ParsedTelemetryMessage(
                TelemetryMessageKind.Snapshot,
                Snapshot: Deserialize<TelemetrySnapshot>(payload)),
            "progress" => new ParsedTelemetryMessage(
                TelemetryMessageKind.Progress,
                Progress: Deserialize<TelemetryPlayerProgress>(payload)),
            "event" => new ParsedTelemetryMessage(
                TelemetryMessageKind.Event,
                Event: Deserialize<TelemetryEvent>(payload)),
            _ when root.TryGetProperty("game", out _) => new ParsedTelemetryMessage(
                TelemetryMessageKind.Snapshot,
                Snapshot: Deserialize<TelemetrySnapshot>(root)),
            _ when root.TryGetProperty("eventId", out _) => new ParsedTelemetryMessage(
                TelemetryMessageKind.Event,
                Event: Deserialize<TelemetryEvent>(root)),
            _ => new ParsedTelemetryMessage(TelemetryMessageKind.Unknown),
        };
    }

    private static T Deserialize<T>(JsonElement element) =>
        element.Deserialize<T>(JsonOptions)
        ?? throw new InvalidDataException(
            $"Telemetry payload could not be deserialized as {typeof(T).Name}.");
}
