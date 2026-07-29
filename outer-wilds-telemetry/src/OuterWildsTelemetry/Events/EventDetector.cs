#nullable disable

using OuterWildsTelemetry.State;

namespace OuterWildsTelemetry.Events;

internal sealed class EventDetector
{
    private GameStateSnapshot _previous;

    public IEnumerable<TelemetryEvent> Compare(GameStateSnapshot current)
    {
        if (_previous == null)
        {
            _previous = current;
            yield return Create("SCENE_LOADED", current, "scene", current.Game.Scene);
            if (current.Loop.Number.HasValue)
            {
                yield return Create(
                    "LOOP_STARTED",
                    current,
                    "loopNumber",
                    current.Loop.Number.Value);
            }

            yield break;
        }

        foreach (var change in Changes(_previous, current))
        {
            yield return change;
        }

        _previous = current;
    }

    public void Reset() => _previous = null;

    private static IEnumerable<TelemetryEvent> Changes(
        GameStateSnapshot prior,
        GameStateSnapshot current)
    {
        if (!Same(prior.Game.Scene, current.Game.Scene))
            yield return Create("SCENE_LOADED", current, "scene", current.Game.Scene);
        if (prior.Loop.Number != current.Loop.Number)
        {
            if (prior.Loop.Number.HasValue)
                yield return Create("LOOP_ENDED", current, "loopNumber", prior.Loop.Number);
            if (current.Loop.Number.HasValue)
                yield return Create("LOOP_STARTED", current, "loopNumber", current.Loop.Number);
        }
        if (prior.Game.Paused != current.Game.Paused)
            yield return Create("PAUSE_STATE_CHANGED", current, "paused", current.Game.Paused);
        if (!Same(prior.Location.AstroObject, current.Location.AstroObject)
            || !Same(prior.Location.Subsector, current.Location.Subsector)
            || !Same(prior.Location.Area, current.Location.Area)
            || !Same(prior.Location.DreamEntryArea, current.Location.DreamEntryArea)
            || !Same(prior.Location.Sectors, current.Location.Sectors))
            yield return Create(
                "LOCATION_CHANGED",
                current,
                ("astroObject", current.Location.AstroObject),
                ("sector", current.Location.Sector),
                ("subsector", current.Location.Subsector),
                ("sectorPath", current.Location.Sectors),
                ("area", current.Location.Area),
                ("areaBasis", current.Location.AreaBasis),
                ("dreamEntryArea", current.Location.DreamEntryArea));
        if (prior.Player.InsideShip != current.Player.InsideShip)
            yield return Create(
                current.Player.InsideShip == true
                    ? "PLAYER_ENTERED_SHIP"
                    : "PLAYER_EXITED_SHIP",
                current);
        if (prior.Player.SeatedAtControls != current.Player.SeatedAtControls)
            yield return Create(
                current.Player.SeatedAtControls == true
                    ? "PLAYER_ENTERED_COCKPIT"
                    : "PLAYER_EXITED_COCKPIT",
                current);
        if (prior.Player.WearingSuit != current.Player.WearingSuit)
            yield return Create(
                current.Player.WearingSuit == true ? "SUIT_EQUIPPED" : "SUIT_REMOVED",
                current);
        if (!Same(prior.Tools.ActiveTool, current.Tools.ActiveTool))
            yield return Create("ACTIVE_TOOL_CHANGED", current, "tool", current.Tools.ActiveTool);
        if (!Same(prior.Tools.HeldItem, current.Tools.HeldItem))
            yield return Create(
                string.IsNullOrWhiteSpace(current.Tools.HeldItem)
                    ? "ITEM_DROPPED"
                    : "ITEM_PICKED_UP",
                current,
                "item",
                current.Tools.HeldItem ?? prior.Tools.HeldItem);
        if (!Same(prior.Interaction.LookTargetName, current.Interaction.LookTargetName)
            || !Same(prior.Interaction.LookTargetType, current.Interaction.LookTargetType))
            yield return Create(
                "LOOK_TARGET_CHANGED",
                current,
                ("targetType", current.Interaction.LookTargetType),
                ("targetName", current.Interaction.LookTargetName),
                ("distance", current.Interaction.LookTargetDistance),
                ("prompt", current.Interaction.InteractionPrompt));
        if (prior.Interaction.DialogueActive != current.Interaction.DialogueActive)
            yield return Create(
                current.Interaction.DialogueActive == true
                    ? "CONVERSATION_STARTED"
                    : "CONVERSATION_ENDED",
                current,
                "partner",
                current.Interaction.ConversationPartner);
        if (prior.Tools.ProbeLaunched != current.Tools.ProbeLaunched)
            yield return Create(
                current.Tools.ProbeLaunched == true ? "PROBE_LAUNCHED" : "PROBE_RECALLED",
                current);
        if (prior.Player.Alive != current.Player.Alive && current.Player.Alive == false)
            yield return Create("PLAYER_DIED", current, "deathType", current.Player.DeathType);
        if (prior.Player.HealthPercent.HasValue
            && current.Player.HealthPercent.HasValue
            && current.Player.HealthPercent.Value
                < prior.Player.HealthPercent.Value - 0.25)
            yield return Create(
                "PLAYER_DAMAGED",
                current,
                ("previousHealth", prior.Player.HealthPercent),
                ("health", current.Player.HealthPercent));
        if (prior.Location.InDreamWorld != current.Location.InDreamWorld)
            yield return Create(
                current.Location.InDreamWorld == true
                    ? "DREAM_WORLD_ENTERED"
                    : "DREAM_WORLD_EXITED",
                current);
        var priorDamage = new HashSet<string>(
            prior.Ship.DamagedComponents ?? new List<string>(),
            StringComparer.OrdinalIgnoreCase);
        var currentDamage = new HashSet<string>(
            current.Ship.DamagedComponents ?? new List<string>(),
            StringComparer.OrdinalIgnoreCase);
        foreach (var component in currentDamage.Except(priorDamage))
            yield return Create("SHIP_COMPONENT_DAMAGED", current, "component", component);
        foreach (var component in priorDamage.Except(currentDamage))
            yield return Create("SHIP_COMPONENT_REPAIRED", current, "component", component);
    }

    private static bool Same(string left, string right) =>
        string.Equals(left, right, StringComparison.Ordinal);

    private static bool Same(
        IReadOnlyList<string> left,
        IReadOnlyList<string> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }
        if (left == null || right == null || left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!Same(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static TelemetryEvent Create(
        string type,
        GameStateSnapshot snapshot,
        string key = null,
        object value = null)
    {
        var result = new TelemetryEvent
        {
            Type = type,
            Sequence = snapshot.Sequence,
            TimestampUtc = snapshot.TimestampUtc,
            LoopElapsedSeconds = snapshot.LoopElapsedSeconds,
        };
        if (key != null)
            result.Data[key] = value;
        return result;
    }

    private static TelemetryEvent Create(
        string type,
        GameStateSnapshot snapshot,
        params (string Key, object Value)[] values)
    {
        var result = Create(type, snapshot);
        foreach (var value in values)
            result.Data[value.Key] = value.Value;
        return result;
    }
}
