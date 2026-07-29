#nullable disable

namespace OuterWildsTelemetry.Trackers;

internal static class InteractionSemantics
{
    public static string CleanPrompt(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return null;
        }

        return System.Text.RegularExpressions.Regex
            .Replace(prompt, "<[^>]+>", "")
            .Trim();
    }

    public static bool IsGenericObjectName(string name)
    {
        var normalized = name?.ToLowerInvariant() ?? "";
        return normalized.Contains("attach point")
            || normalized.Contains("receiver")
            || normalized.Contains("volume")
            || normalized.Contains("collider")
            || normalized.Contains("collision")
            || normalized.StartsWith("props ");
    }

    public static string Category(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return null;
        }

        if (prompt.IndexOf("marshmallow", StringComparison.OrdinalIgnoreCase) >= 0)
            return "CAMPFIRE";
        if (prompt.StartsWith("Talk", StringComparison.OrdinalIgnoreCase))
            return "NPC";
        if (prompt.IndexOf("translate", StringComparison.OrdinalIgnoreCase) >= 0)
            return "NOMAI_TEXT";
        if (prompt.IndexOf("repair", StringComparison.OrdinalIgnoreCase) >= 0)
            return "SHIP_COMPONENT";
        if (prompt.IndexOf("pick up", StringComparison.OrdinalIgnoreCase) >= 0)
            return "PICKUP_ITEM";
        if (prompt.IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0)
            return "DOOR";
        return null;
    }

    public static string Name(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return null;
        }

        if (prompt.IndexOf("marshmallow", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Campfire";
        if (prompt.IndexOf("wear suit", StringComparison.OrdinalIgnoreCase) >= 0
            || prompt.IndexOf("suit up", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Spacesuit";
        if (prompt.IndexOf("enter ship", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Ship";
        if (prompt.IndexOf("buckle", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Flight Controls";
        if (prompt.IndexOf("ship log", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Ship Log";
        if (prompt.IndexOf("translate", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Nomai Text";
        return null;
    }
}
