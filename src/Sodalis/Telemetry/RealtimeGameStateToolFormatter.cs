using System.Globalization;
using System.Text;

namespace Sodalis.Telemetry;

public static class RealtimeGameStateToolFormatter
{
    public static string Format(
        TelemetrySnapshot? snapshot,
        OuterWildsTelemetryStatus status,
        TimeSpan staleAfter,
        DateTimeOffset now,
        bool includeLoopState)
    {
        if (snapshot is null)
        {
            return "status=unavailable";
        }

        var ageSeconds = Math.Max(0, (now - snapshot.TimestampUtc).TotalSeconds);
        var fresh = ageSeconds <= staleAfter.TotalSeconds;
        var lines = new List<string>
        {
            $"status={(fresh ? "fresh" : "stale")}",
            $"ageSeconds={ageSeconds.ToString("F1", CultureInfo.InvariantCulture)}",
            $"sequence={snapshot.Sequence}",
            $"observedAtUtc={snapshot.TimestampUtc:O}",
        };

        if (!fresh)
        {
            lines.Add("staleRule=do not state any field below as current fact");
        }

        Add(lines, "scene", snapshot.Game?.Scene);
        Add(lines, "paused", snapshot.Game?.Paused);

        if (includeLoopState && snapshot.Loop is not null)
        {
            Add(lines, "loopNumber", snapshot.Loop.Number);
            AddDuration(lines, "loopElapsed", snapshot.Loop.ElapsedSeconds);
            AddDuration(lines, "loopRemaining", snapshot.Loop.RemainingSeconds);
            AddTrue(lines, "endTimesStarted", snapshot.Loop.EndTimesStarted);
            AddTrue(lines, "supernovaStarted", snapshot.Loop.SupernovaStarted);
        }

        var location = snapshot.Location;
        Add(lines, "astroObject", location?.AstroObject);
        Add(lines, "sector", location?.Sector);
        Add(lines, "subsector", location?.Subsector);
        Add(lines, "area", location?.Area);
        Add(lines, "dreamEntryArea", location?.DreamEntryArea);
        AddTrue(lines, "inSpace", location?.InSpace);
        AddTrue(lines, "inDreamWorld", location?.InDreamWorld);
        AddTrue(lines, "aboardStranger", location?.AboardStranger);

        var player = snapshot.Player;
        AddFalse(lines, "alive", player?.Alive);
        AddTrue(lines, "insideShip", player?.InsideShip);
        AddTrue(lines, "underwater", player?.Underwater);
        AddTrue(lines, "zeroGravity", player?.InZeroGravity);
        AddTrue(lines, "suffocating", player?.Suffocating);
        AddThreshold(lines, "healthPercent", player?.HealthPercent, 50);
        AddThreshold(lines, "oxygenPercent", player?.OxygenPercent, 40);
        AddThreshold(lines, "fuelPercent", player?.FuelPercent, 30);

        var interaction = snapshot.Interaction;
        AddTrue(lines, "dialogueActive", interaction?.DialogueActive);
        if (interaction?.DialogueActive is true)
        {
            Add(lines, "conversationPartner", interaction.ConversationPartner);
            Add(lines, "dialogueText", interaction.DialogueText, 240);
        }
        Add(lines, "lookTargetType", interaction?.LookTargetType);
        Add(lines, "lookTargetName", interaction?.LookTargetName);
        Add(lines, "lookTargetDistance", interaction?.LookTargetDistance);
        Add(lines, "lookTargetIdentityConfidence", interaction?.LookTargetIdentityConfidence);
        Add(lines, "nearbyNpcName", interaction?.NearbyNpcName);
        Add(lines, "nearbyNpcDistance", interaction?.NearbyNpcDistance);
        Add(lines, "nearbyNpcCount", interaction?.NearbyNpcCount);
        Add(lines, "interactionPrompt", interaction?.InteractionPrompt, 160);

        var tools = snapshot.Tools;
        Add(lines, "activeTool", tools?.ToolRaised is true ? tools.ActiveTool : null);
        Add(lines, "heldItem", tools?.HeldItem);
        Add(lines, "signalscopeFrequency", tools?.SignalscopeFrequency);
        Add(lines, "signalTarget", tools?.SignalTarget);
        AddTrue(lines, "probeLaunched", tools?.ProbeLaunched);

        var ship = snapshot.Ship;
        AddTrue(lines, "shipDestroyed", ship?.Destroyed);
        AddTrue(lines, "shipHullBreached", ship?.HullBreached);
        AddTrue(lines, "shipReactorCritical", ship?.ReactorCritical);
        Add(lines, "autopilotTarget", ship?.AutopilotActive is true ? ship.AutopilotTarget : null);

        lines.Add(
            "supersessionRule=newest result replaces all older current-state claims; "
            + "an omitted field is not positive evidence");
        return string.Join('\n', lines);
    }

    private static void Add(
        ICollection<string> lines,
        string name,
        string? value,
        int maximumLength = 120)
    {
        value = value?.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (value.Length > maximumLength)
        {
            value = value[..maximumLength];
        }
        lines.Add($"{name}={value.Replace('\n', ' ').Replace('\r', ' ')}");
    }

    private static void Add(
        ICollection<string> lines,
        string name,
        bool? value)
    {
        if (value is not null)
        {
            lines.Add($"{name}={value.Value.ToString().ToLowerInvariant()}");
        }
    }

    private static void Add(
        ICollection<string> lines,
        string name,
        int? value)
    {
        if (value is not null)
        {
            lines.Add($"{name}={value.Value}");
        }
    }

    private static void Add(
        ICollection<string> lines,
        string name,
        double? value)
    {
        if (value is not null)
        {
            lines.Add(
                $"{name}={value.Value.ToString("F1", CultureInfo.InvariantCulture)}");
        }
    }

    private static void AddTrue(
        ICollection<string> lines,
        string name,
        bool? value)
    {
        if (value is true)
        {
            lines.Add($"{name}=true");
        }
    }

    private static void AddFalse(
        ICollection<string> lines,
        string name,
        bool? value)
    {
        if (value is false)
        {
            lines.Add($"{name}=false");
        }
    }

    private static void AddThreshold(
        ICollection<string> lines,
        string name,
        double? value,
        double threshold)
    {
        if (value <= threshold)
        {
            Add(lines, name, value);
        }
    }

    private static void AddDuration(
        ICollection<string> lines,
        string name,
        double? seconds)
    {
        if (seconds is null)
        {
            return;
        }

        var duration = TimeSpan.FromSeconds(Math.Max(0, seconds.Value));
        lines.Add($"{name}={(int)duration.TotalMinutes:00}:{duration.Seconds:00}");
    }
}
