namespace Sodalis.Telemetry;

public static class LoopAwarenessContextFormatter
{
    public static bool IsUnlocked(TelemetryPlayerProgress? progress) =>
        progress?.SaveLoaded is true
        && (progress.LoopCount is > 0 || progress.FullTimeLoops is > 0);

    public static string Format(TelemetryPlayerProgress? progress) =>
        IsUnlocked(progress)
            ? """
              [MICA LOOP AWARENESS — UNLOCKED]
              At least one reset has occurred on this save. Mica now understands that time is looping, remembers prior loops through the receiver's carried memory imprint, and may naturally use shared-loop continuity.
              [/MICA LOOP AWARENESS]
              """
            : """
              [MICA LOOP AWARENESS — LOCKED]
              No reset has yet occurred on this save. Mica experiences events as one continuous first expedition and does not know that a time loop exists. Do not mention or foreshadow loops, resets, repeated deaths, waking again, future attempts, the statue transferring memories, or knowledge from prior attempts. This lock overrides lore, journals, stored memories, and backstory.
              [/MICA LOOP AWARENESS]
              """;
}
