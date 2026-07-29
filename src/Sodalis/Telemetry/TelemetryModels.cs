using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sodalis.Telemetry;

public sealed record TelemetryVector3(
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("z")] double Z);

public sealed record TelemetryGameState(
    string? Scene,
    bool? Paused,
    string? InputMode);

public sealed record TelemetryLoopState(
    int? Number,
    double? ElapsedSeconds,
    double? RemainingSeconds,
    double? TimeScale,
    bool? EndTimesStarted,
    bool? SupernovaStarted);

public sealed record TelemetryLocationState(
    string? AstroObject,
    IReadOnlyList<string>? Sectors,
    string? Sector,
    string? Subsector,
    bool? InsideInterior,
    bool? InSpace,
    bool? InDarkBramble,
    bool? OnQuantumMoon,
    bool? AboardStranger,
    bool? InDreamWorld,
    TelemetryVector3? WorldPosition,
    TelemetryVector3? RelativePosition)
{
    public string? Area { get; init; }
    public string? AreaBasis { get; init; }
    public string? DreamEntryArea { get; init; }
}

public sealed record TelemetryPlayerState(
    bool? Alive,
    string? DeathType,
    bool? WearingSuit,
    bool? InsideShip,
    bool? SeatedAtControls,
    bool? Underwater,
    bool? InZeroGravity,
    bool? Suffocating,
    double? OxygenPercent,
    double? FuelPercent,
    double? HealthPercent,
    TelemetryVector3? Velocity,
    TelemetryVector3? Acceleration,
    TelemetryVector3? RotationEuler,
    TelemetryVector3? CameraForward,
    bool? FlashlightOn);

public sealed record TelemetryShipState(
    bool? Available,
    double? DistanceFromPlayer,
    TelemetryVector3? Velocity,
    bool? Damaged,
    bool? Destroyed,
    bool? HullBreached,
    bool? ReactorCritical,
    bool? AutopilotActive,
    string? AutopilotTarget,
    bool? LandingMode,
    double? OxygenPercent,
    double? FuelPercent,
    IReadOnlyList<string>? DamagedComponents);

public sealed record TelemetryToolState(
    string? ActiveTool,
    bool? ToolRaised,
    string? HeldItem,
    string? SignalscopeFrequency,
    string? SignalTarget,
    bool? ProbeLaunched,
    TelemetryVector3? ProbePosition);

public sealed record TelemetryInteractionState(
    bool? DialogueActive,
    string? ConversationPartner,
    string? DialogueText,
    string? LookTargetType,
    string? LookTargetName,
    double? LookTargetDistance,
    string? InteractionPrompt)
{
    public string? LookTargetIdentityConfidence { get; init; }
    public string? LookTargetIdentityBasis { get; init; }
    public string? NearbyNpcName { get; init; }
    public double? NearbyNpcDistance { get; init; }
    public int? NearbyNpcCount { get; init; }
}

public sealed record TelemetrySnapshot(
    int ProtocolVersion,
    long Sequence,
    DateTimeOffset TimestampUtc,
    double? LoopElapsedSeconds,
    TelemetryGameState? Game,
    TelemetryLoopState? Loop,
    TelemetryLocationState? Location,
    TelemetryPlayerState? Player,
    TelemetryShipState? Ship,
    TelemetryToolState? Tools,
    TelemetryInteractionState? Interaction);

public sealed record TelemetryEvent(
    int ProtocolVersion,
    string EventId,
    long Sequence,
    DateTimeOffset TimestampUtc,
    double? LoopElapsedSeconds,
    string Type,
    JsonElement Data);

public sealed record TelemetryShipLogFact(
    string FactId,
    string? EntryId,
    string? Text,
    bool? Read,
    int? RevealOrder);

public sealed record TelemetryPlayerProgress(
    int ProtocolVersion,
    long Sequence,
    DateTimeOffset TimestampUtc,
    bool SaveLoaded,
    string? ProfileKey,
    string? ProfileDisplayName,
    string? SaveVersion,
    int? LoopCount,
    uint? FullTimeLoops,
    bool? KnowsLaunchCodes,
    bool? WarpedToEye,
    IReadOnlyList<TelemetryShipLogFact>? ShipLogFacts,
    IReadOnlyList<string>? KnownSignals,
    IReadOnlyList<string>? KnownFrequencies);

public sealed record TelemetryHello(
    int ProtocolVersion,
    string? ModVersion,
    string? GameScene,
    IReadOnlyList<string>? Capabilities);

public sealed record OuterWildsTelemetryStatus(
    bool Running,
    bool Connected,
    string Transport,
    DateTimeOffset? ConnectedAt,
    DateTimeOffset? LastMessageAt,
    DateTimeOffset? SnapshotTimestamp,
    long? SnapshotSequence,
    int BufferedEvents,
    string? ModVersion,
    string? LastError)
{
    public bool IsFresh(TimeSpan maximumAge, DateTimeOffset? now = null) =>
        SnapshotTimestamp is not null
        && (now ?? DateTimeOffset.UtcNow) - SnapshotTimestamp.Value <= maximumAge;
}
