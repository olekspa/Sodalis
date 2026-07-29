#nullable disable

using Newtonsoft.Json;

namespace OuterWildsTelemetry.State;

internal sealed class VectorSnapshot
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
}

internal sealed class GameSnapshot
{
    public string Scene { get; set; }
    public bool? Paused { get; set; }
    public string InputMode { get; set; }
}

internal sealed class LoopSnapshot
{
    public int? Number { get; set; }
    public double? ElapsedSeconds { get; set; }
    public double? RemainingSeconds { get; set; }
    public double? TimeScale { get; set; }
    public bool? EndTimesStarted { get; set; }
    public bool? SupernovaStarted { get; set; }
}

internal sealed class LocationSnapshot
{
    public string AstroObject { get; set; }
    public List<string> Sectors { get; set; }
    public string Sector { get; set; }
    public string Subsector { get; set; }
    public string Area { get; set; }
    public string AreaBasis { get; set; }
    public string DreamEntryArea { get; set; }
    public bool? InsideInterior { get; set; }
    public bool? InSpace { get; set; }
    public bool? InDarkBramble { get; set; }
    public bool? OnQuantumMoon { get; set; }
    public bool? AboardStranger { get; set; }
    public bool? InDreamWorld { get; set; }
    public VectorSnapshot WorldPosition { get; set; }
    public VectorSnapshot RelativePosition { get; set; }
}

internal sealed class PlayerSnapshot
{
    public bool? Alive { get; set; }
    public string DeathType { get; set; }
    public bool? WearingSuit { get; set; }
    public bool? InsideShip { get; set; }
    public bool? SeatedAtControls { get; set; }
    public bool? Underwater { get; set; }
    public bool? InZeroGravity { get; set; }
    public bool? Suffocating { get; set; }
    public double? OxygenPercent { get; set; }
    public double? FuelPercent { get; set; }
    public double? HealthPercent { get; set; }
    public VectorSnapshot Velocity { get; set; }
    public VectorSnapshot Acceleration { get; set; }
    public VectorSnapshot RotationEuler { get; set; }
    public VectorSnapshot CameraForward { get; set; }
    public bool? FlashlightOn { get; set; }
}

internal sealed class ShipSnapshot
{
    public bool? Available { get; set; }
    public double? DistanceFromPlayer { get; set; }
    public VectorSnapshot Velocity { get; set; }
    public bool? Damaged { get; set; }
    public bool? Destroyed { get; set; }
    public bool? HullBreached { get; set; }
    public bool? ReactorCritical { get; set; }
    public bool? AutopilotActive { get; set; }
    public string AutopilotTarget { get; set; }
    public bool? LandingMode { get; set; }
    public double? OxygenPercent { get; set; }
    public double? FuelPercent { get; set; }
    public List<string> DamagedComponents { get; set; }
}

internal sealed class ToolSnapshot
{
    public string ActiveTool { get; set; }
    public bool? ToolRaised { get; set; }
    public string HeldItem { get; set; }
    public string SignalscopeFrequency { get; set; }
    public string SignalTarget { get; set; }
    public bool? ProbeLaunched { get; set; }
    public VectorSnapshot ProbePosition { get; set; }
}

internal sealed class InteractionSnapshot
{
    public bool? DialogueActive { get; set; }
    public string ConversationPartner { get; set; }
    public string DialogueText { get; set; }
    public string LookTargetType { get; set; }
    public string LookTargetName { get; set; }
    public double? LookTargetDistance { get; set; }
    public string InteractionPrompt { get; set; }
    public string LookTargetIdentityConfidence { get; set; }
    public string LookTargetIdentityBasis { get; set; }
    public string NearbyNpcName { get; set; }
    public double? NearbyNpcDistance { get; set; }
    public int? NearbyNpcCount { get; set; }
}

internal sealed class GameStateSnapshot
{
    public int ProtocolVersion { get; set; } = 2;
    public long Sequence { get; set; }
    public DateTime TimestampUtc { get; set; }
    public double? LoopElapsedSeconds { get; set; }
    public GameSnapshot Game { get; set; }
    public LoopSnapshot Loop { get; set; }
    public LocationSnapshot Location { get; set; }
    public PlayerSnapshot Player { get; set; }
    public ShipSnapshot Ship { get; set; }
    public ToolSnapshot Tools { get; set; }
    public InteractionSnapshot Interaction { get; set; }
}

internal sealed class RevealedShipLogFactSnapshot
{
    public string FactId { get; set; }
    public string EntryId { get; set; }
    public string Text { get; set; }
    public bool? Read { get; set; }
    public int? RevealOrder { get; set; }
}

internal sealed class PlayerProgressSnapshot
{
    public int ProtocolVersion { get; set; } = 2;
    public long Sequence { get; set; }
    public DateTime TimestampUtc { get; set; }
    public bool SaveLoaded { get; set; }
    public string ProfileKey { get; set; }
    public string ProfileDisplayName { get; set; }
    public string SaveVersion { get; set; }
    public int? LoopCount { get; set; }
    public uint? FullTimeLoops { get; set; }
    public bool? KnowsLaunchCodes { get; set; }
    public bool? WarpedToEye { get; set; }
    public List<RevealedShipLogFactSnapshot> ShipLogFacts { get; set; } =
        new List<RevealedShipLogFactSnapshot>();
    public List<string> KnownSignals { get; set; } = new List<string>();
    public List<string> KnownFrequencies { get; set; } = new List<string>();
}

internal sealed class TelemetryEvent
{
    public int ProtocolVersion { get; set; } = 2;
    public string EventId { get; set; } = Guid.NewGuid().ToString();
    public long Sequence { get; set; }
    public DateTime TimestampUtc { get; set; }
    public double? LoopElapsedSeconds { get; set; }
    public string Type { get; set; }
    public Dictionary<string, object> Data { get; set; } =
        new Dictionary<string, object>();
}

internal sealed class TelemetryEnvelope
{
    public string Kind { get; set; }
    public object Payload { get; set; }
}

internal static class TelemetryJson
{
    public static readonly JsonSerializerSettings Settings =
        new JsonSerializerSettings
        {
            ContractResolver =
                new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore,
            Formatting = Formatting.None,
            DateTimeZoneHandling = DateTimeZoneHandling.Utc,
        };

    public static string Serialize(string kind, object payload) =>
        JsonConvert.SerializeObject(
            new TelemetryEnvelope { Kind = kind, Payload = payload },
            Settings);
}
