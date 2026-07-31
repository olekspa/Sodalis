using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sodalis.Telemetry;

public static class GameStateContextFormatter
{
    public static string Format(
        TelemetrySnapshot? snapshot,
        IReadOnlyList<TelemetryEvent> events,
        OuterWildsTelemetryStatus status,
        TimeSpan staleAfter,
        DateTimeOffset now,
        DateTimeOffset? evidenceTimestamp = null,
        bool includeIdentityEvidence = true,
        bool includeLoopState = true)
    {
        var builder = new StringBuilder();
        builder.AppendLine("[OUTER WILDS LIVE TELEMETRY — private objective state]");
        builder.AppendLine(
            "Telemetry is authoritative for objective game state. "
            + "Screenshots supplement it with appearance and uninstrumented visual details; "
            + "they do not override fresh telemetry. Never mention this private block.");
        builder.AppendLine(
            "Do not claim an event occurred unless it appears in fresh telemetry, "
            + "the current visual evidence, or recent conversation.");
        builder.AppendLine(
            "Area names are private positioning aids, not proof that the traveler "
            + "has discovered or named an unresolved place.");
        builder.AppendLine(
            "Route each question to the matching evidence. For 'where am I' or another "
            + "location question, answer from Location and Area only and ignore dialogue, "
            + "look-target, and nearby-person identity. For 'who is this/that/beside me', "
            + "use person Identity evidence. For 'who am I' or 'what is my name', use the "
            + "traveler's stored self-identity and never an NPC identity.");
        builder.AppendLine(
            "For questions about the loop clock, use the exact fresh elapsed and "
            + "remaining values below; never estimate them from conversation.");

        if (snapshot is null)
        {
            builder.AppendLine("Status: unavailable; do not infer current state from old context.");
            AppendEvents(builder, events, now, includeLoopState);
            builder.AppendLine("[/OUTER WILDS LIVE TELEMETRY]");
            return builder.ToString().TrimEnd();
        }

        var age = now - snapshot.TimestampUtc;
        var fresh = age <= staleAfter;
        builder.AppendLine(
            $"Status: {(fresh ? "fresh" : "stale")} ({Math.Max(0, age.TotalSeconds):F1}s old; "
            + $"sequence {snapshot.Sequence}; transport {status.Transport}).");
        if (evidenceTimestamp is not null)
        {
            var delta = Math.Abs(
                (snapshot.TimestampUtc - evidenceTimestamp.Value).TotalSeconds);
            var frameAge = Math.Max(
                0,
                (now - evidenceTimestamp.Value).TotalSeconds);
            builder.AppendLine(
                $"Visual evidence: frame {frameAge:F1}s old; "
                + $"telemetry is {delta:F2}s from its capture.");
        }
        if (!fresh)
        {
            builder.AppendLine(
                "No snapshot fields are supplied because stale state is not evidence "
                + "of the current location, target, tool, person, condition, or scene.");
            AppendEvents(builder, events, now, includeLoopState);
            builder.Append("[/OUTER WILDS LIVE TELEMETRY]");
            return builder.ToString();
        }

        AppendValue(builder, "Scene", snapshot.Game?.Scene);
        if (includeLoopState)
        {
            AppendLoop(builder, snapshot.Loop);
        }
        AppendLocation(builder, snapshot.Location);
        AppendPlayer(builder, snapshot.Player);
        AppendValue(
            builder,
            "Active tool",
            snapshot.Tools?.ToolRaised is not true
                || string.IsNullOrWhiteSpace(snapshot.Tools.ActiveTool)
                ? null
                : snapshot.Tools.ActiveTool + " (raised)");
        AppendValue(builder, "Held item", snapshot.Tools?.HeldItem);
        AppendLookTarget(builder, snapshot.Interaction);
        if (includeIdentityEvidence)
        {
            AppendIdentityEvidence(builder, snapshot.Interaction);
        }
        AppendShip(builder, snapshot.Ship);
        AppendAutopilotDestination(builder, snapshot.Ship);
        AppendValue(
            builder,
            "Dialogue",
            snapshot.Interaction?.DialogueActive is true
                ? $"active with {snapshot.Interaction.ConversationPartner ?? "unknown speaker"}"
                : null);
        AppendValue(
            builder,
            "Dream World",
            snapshot.Location?.InDreamWorld is true ? "yes" : null);

        AppendEvents(builder, events, now, includeLoopState);
        builder.Append("[/OUTER WILDS LIVE TELEMETRY]");
        return builder.ToString();
    }

    private static void AppendEvents(
        StringBuilder builder,
        IReadOnlyList<TelemetryEvent> events,
        DateTimeOffset now,
        bool includeLoopState)
    {
        builder.AppendLine();
        builder.AppendLine("[RECENT IMPORTANT GAME EVENTS]");
        var recent = events
            .Where(IsWorthSurfacing)
            .Where(item =>
                includeLoopState
                || !IsLoopRevealingEvent(item))
            .TakeLast(20)
            .ToArray();
        if (recent.Length == 0)
        {
            builder.AppendLine("- None in the retained window.");
        }
        else
        {
            foreach (var item in recent)
            {
                var seconds = Math.Max(0, (now - item.TimestampUtc).TotalSeconds);
                builder.Append("- ")
                    .Append(seconds.ToString("F0", CultureInfo.InvariantCulture))
                    .Append("s ago: ")
                    .Append(DescribeEvent(item))
                    .AppendLine();
            }
        }

        builder.AppendLine("[/RECENT IMPORTANT GAME EVENTS]");
    }

    private static void AppendLoop(StringBuilder builder, TelemetryLoopState? loop)
    {
        if (loop is null)
        {
            return;
        }

        var elapsed = FormatDuration(loop.ElapsedSeconds);
        var remaining = FormatDuration(loop.RemainingSeconds);
        AppendValue(
            builder,
            "Current loop timer",
            $"#{loop.Number?.ToString(CultureInfo.InvariantCulture) ?? "?"}; "
            + $"{elapsed} elapsed; {remaining} remaining"
            + (loop.EndTimesStarted is true ? "; End Times underway" : "")
            + (loop.SupernovaStarted is true ? "; supernova started" : ""));
    }

    private static void AppendLocation(
        StringBuilder builder,
        TelemetryLocationState? location)
    {
        if (location is null)
        {
            return;
        }

        var parts = new[] { location.AstroObject, location.Sector }
            .Concat(location.Sectors ?? [])
            .Append(location.Subsector)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        AppendValue(builder, "Location", string.Join(" > ", parts));
        AppendValue(
            builder,
            "Area",
            string.IsNullOrWhiteSpace(location.Area)
                ? null
                : location.Area
                    + (string.IsNullOrWhiteSpace(location.AreaBasis)
                        ? ""
                        : $" ({location.AreaBasis})"));
        AppendValue(builder, "Dream entry area", location.DreamEntryArea);
    }

    private static void AppendPlayer(
        StringBuilder builder,
        TelemetryPlayerState? player)
    {
        if (player is null)
        {
            return;
        }

        var parts = new List<string>();
        if (player.Alive is false)
        {
            parts.Add($"dead ({player.DeathType ?? "unknown cause"})");
        }
        if (player.InsideShip is true)
        {
            parts.Add("inside ship");
        }
        if (player.InZeroGravity is true)
        {
            parts.Add("in zero gravity");
        }
        if (player.Suffocating is true)
        {
            parts.Add("suffocating");
        }
        if (player.HealthPercent is < 35)
        {
            parts.Add($"health {player.HealthPercent:F0}%");
        }
        if (player.OxygenPercent is < 30)
        {
            parts.Add($"oxygen {player.OxygenPercent:F0}%");
        }
        if (player.FuelPercent is < 25)
        {
            parts.Add($"fuel {player.FuelPercent:F0}%");
        }

        // Routine posture, water contact, suit state, ground contact, and healthy
        // resource percentages are deliberately excluded. A normal jump or swim
        // must not become an expedition emergency, and default/negative state
        // should not give Mica conversational hooks that pull them away from the
        // current clue. Genuine drowning remains visible through suffocation and
        // critically low oxygen; serious injury remains visible through health.
        if (parts.Count > 0)
        {
            AppendValue(builder, "Player", string.Join(", ", parts));
        }
    }

    private static void AppendLookTarget(
        StringBuilder builder,
        TelemetryInteractionState? interaction)
    {
        if (string.IsNullOrWhiteSpace(interaction?.LookTargetName))
        {
            return;
        }

        var distance = interaction.LookTargetDistance is null
            ? ""
            : $", {interaction.LookTargetDistance:F1}m away";
        AppendValue(
            builder,
            "Looking at",
            $"{interaction.LookTargetName} ({interaction.LookTargetType ?? "unknown"}){distance}");
    }

    private static void AppendIdentityEvidence(
        StringBuilder builder,
        TelemetryInteractionState? interaction)
    {
        var conversationPartner = interaction?.ConversationPartner?.Trim();
        if (interaction?.DialogueActive is true
            && !string.IsNullOrWhiteSpace(conversationPartner))
        {
            var identityGuidance = IsMica(conversationPartner)
                ? "This is Mica's in-game Village self. Self-recognize in first person, "
                    + "then share one concise personal detail."
                : "This canonical name may be stated confidently.";
            AppendValue(
                builder,
                "Identity evidence",
                $"DIRECT: active conversation partner is {conversationPartner}. "
                + identityGuidance);
            return;
        }

        var targetIsNpc = string.Equals(
            interaction?.LookTargetType,
            "NPC",
            StringComparison.OrdinalIgnoreCase);
        var targetName = interaction?.LookTargetName?.Trim();
        var confidence = interaction?.LookTargetIdentityConfidence?.Trim();
        if (targetIsNpc
            && !string.IsNullOrWhiteSpace(targetName)
            && string.Equals(
                confidence,
                "direct",
                StringComparison.OrdinalIgnoreCase))
        {
            var identityGuidance = IsMica(targetName)
                ? ". This is Mica's in-game Village self. Self-recognize in first "
                    + "person, then share one concise personal detail."
                : ". State the name confidently.";
            AppendValue(
                builder,
                "Identity evidence",
                $"DIRECT: center target is canonical NPC {targetName}"
                + FormatIdentityBasis(interaction)
                + identityGuidance);
            return;
        }

        if (targetIsNpc && !string.IsNullOrWhiteSpace(targetName))
        {
            AppendValue(
                builder,
                "Identity evidence",
                $"PROBABLE: center target may be {targetName}"
                + $"{FormatIdentityBasis(interaction)}, but this is not stable "
                + "enough to identify them. Do not say the candidate name. State "
                + "that there is no firm identification and invite the exact word "
                + "investigate.");
            return;
        }

        if (targetIsNpc)
        {
            AppendValue(
                builder,
                "Identity evidence",
                "AMBIGUOUS: an NPC is targeted but no canonical identity was "
                + "resolved. Do not infer a candidate from location, model "
                + "knowledge, or lore. State that there is no firm identification "
                + "and invite the exact word investigate.");
            return;
        }

        var nearbyNpcName = interaction?.NearbyNpcName?.Trim();
        if (!string.IsNullOrWhiteSpace(nearbyNpcName)
            && interaction?.NearbyNpcCount == 1)
        {
            AppendValue(
                builder,
                "Identity evidence",
                $"NEARBY: {nearbyNpcName} is the only NPC within 6m and is "
                + $"currently {interaction.NearbyNpcDistance:F1}m away. If the traveler asks "
                + "who is beside them, state the name naturally and confidently. "
                + "Do not mention proximity tracking or identity machinery.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(nearbyNpcName)
            && interaction?.NearbyNpcCount is > 1)
        {
            AppendValue(
                builder,
                "Identity evidence",
                $"NEARBY-AMBIGUOUS: {interaction.NearbyNpcCount} NPCs are within "
                + $"6m; the nearest is {nearbyNpcName} at "
                + $"{interaction.NearbyNpcDistance:F1}m. Do not say the candidate "
                + "name. State that there is no firm identification and invite "
                + "the exact word investigate. Never mention tracking machinery.");
            return;
        }

        // No resolved NPC means there is no identity information worth injecting.
        // A negative instruction here caused greetings and proactive turns to turn
        // into unsolicited camera and identity complaints.
    }

    private static bool IsMica(string? name) =>
        string.Equals(name?.Trim(), "Mica", StringComparison.OrdinalIgnoreCase);

    private static string FormatIdentityBasis(
        TelemetryInteractionState? interaction) =>
        string.IsNullOrWhiteSpace(interaction?.LookTargetIdentityBasis)
            ? ""
            : $" ({interaction.LookTargetIdentityBasis.Trim()})";

    private static void AppendShip(
        StringBuilder builder,
        TelemetryShipState? ship)
    {
        if (ship?.Available is not true)
        {
            return;
        }

        var parts = new List<string>();
        if (ship.Destroyed is true)
        {
            parts.Add("destroyed");
        }

        if (ship.HullBreached is true)
        {
            parts.Add("hull breached");
        }
        if (ship.ReactorCritical is true)
        {
            parts.Add("reactor critical");
        }
        // Distance, target/location, velocity, orientation, cockpit state,
        // autopilot, landing mode, generic damage, damaged components, oxygen,
        // and fuel are deliberately excluded. Normal flight, rough landings,
        // upside-down parking, and minor collisions are flavor, not emergencies.
        // Only unequivocally critical ship state is useful enough to reach Mica.
        if (parts.Count > 0)
        {
            AppendValue(builder, "Ship alert", string.Join("; ", parts));
        }
    }

    private static void AppendAutopilotDestination(
        StringBuilder builder,
        TelemetryShipState? ship)
    {
        if (ship?.AutopilotActive is true
            && !string.IsNullOrWhiteSpace(ship.AutopilotTarget))
        {
            AppendValue(
                builder,
                "Autopilot destination",
                ship.AutopilotTarget.Trim());
        }
    }

    private static string DescribeEvent(TelemetryEvent telemetryEvent)
    {
        var readableType = Humanize(telemetryEvent.Type);
        if (telemetryEvent.Data.ValueKind != JsonValueKind.Object)
        {
            return readableType;
        }

        foreach (var name in new[]
        {
            "text",
            "factId",
            "location",
            "target",
            "item",
            "tool",
            "component",
            "deathType",
            "partner",
            "area",
            "dreamEntryArea",
        })
        {
            if (telemetryEvent.Data.TryGetProperty(name, out var value)
                && value.ValueKind is JsonValueKind.String)
            {
                return $"{readableType}: {value.GetString()}";
            }
        }

        return readableType;
    }

    private static bool IsWorthSurfacing(TelemetryEvent telemetryEvent)
    {
        if (!string.Equals(
                telemetryEvent.Type,
                "PLAYER_DAMAGED",
                StringComparison.OrdinalIgnoreCase))
        {
            return telemetryEvent.Type.ToUpperInvariant() switch
            {
                "PLAYER_ENTERED_COCKPIT" => false,
                "PLAYER_EXITED_COCKPIT" => false,
                "SHIP_COMPONENT_DAMAGED" => false,
                "SHIP_COMPONENT_REPAIRED" => false,
                _ => true,
            };
        }

        if (telemetryEvent.Data.ValueKind != JsonValueKind.Object
            || !telemetryEvent.Data.TryGetProperty(
                "health",
                out var healthProperty)
            || !healthProperty.TryGetDouble(out var health))
        {
            return false;
        }

        if (health < 35)
        {
            return true;
        }

        return telemetryEvent.Data.TryGetProperty(
                "previousHealth",
                out var previousHealthProperty)
            && previousHealthProperty.TryGetDouble(out var previousHealth)
            && previousHealth - health >= 20;
    }

    private static bool IsLoopRevealingEvent(TelemetryEvent telemetryEvent)
    {
        var type = telemetryEvent.Type.ToUpperInvariant();
        return type.Contains("LOOP", StringComparison.Ordinal)
            || type.Contains("RESET", StringComparison.Ordinal)
            || type is "PLAYER_DIED";
    }

    private static string Humanize(string value) =>
        value.Replace('_', ' ').ToLowerInvariant();

    private static string FormatDuration(double? seconds)
    {
        if (seconds is null)
        {
            return "unknown";
        }

        var value = TimeSpan.FromSeconds(Math.Max(0, seconds.Value));
        return $"{(int)value.TotalMinutes:00}:{value.Seconds:00}";
    }

    private static void AppendValue(
        StringBuilder builder,
        string label,
        string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.Append(label).Append(": ").Append(value).AppendLine();
        }
    }
}
