using System.Text.Json;

namespace Sodalis.Codex;

public static class RealtimeTranscriptDelta
{
    public static bool TryGetUserText(
        JsonElement parameters,
        bool travelerSpeechIsActive,
        out string text)
    {
        text = "";
        var role = FirstString(
            parameters,
            ["role"],
            ["speaker"],
            ["item", "role"],
            ["delta", "role"]);
        if (!string.IsNullOrWhiteSpace(role)
            && !string.Equals(role, "user", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(role) && !travelerSpeechIsActive)
        {
            return false;
        }

        text = FirstString(
                parameters,
                ["text"],
                ["transcript"],
                ["delta"],
                ["delta", "text"],
                ["delta", "transcript"],
                ["item", "text"],
                ["item", "transcript"])
            ?? "";
        return !string.IsNullOrWhiteSpace(text);
    }

    private static string? FirstString(
        JsonElement root,
        params string[][] paths)
    {
        foreach (var path in paths)
        {
            var current = root;
            var found = true;
            foreach (var segment in path)
            {
                if (current.ValueKind != JsonValueKind.Object
                    || !current.TryGetProperty(segment, out current))
                {
                    found = false;
                    break;
                }
            }

            if (found && current.ValueKind == JsonValueKind.String)
            {
                return current.GetString();
            }
        }

        return null;
    }
}
