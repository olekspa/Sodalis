using System.Text.RegularExpressions;
using Sodalis.Lore;

namespace Sodalis.Personality;

public static partial class TravelerNameSelection
{
    public const string MemoryKey = "preferred-name";
    public const string DirectQuestion =
        "Before we launch into trouble together—what should I call you?";

    public static string? From(ExpeditionProgress progress)
    {
        var stored = progress.CompanionMemories
            .LastOrDefault(memory =>
                string.Equals(memory.Key, MemoryKey, StringComparison.OrdinalIgnoreCase))
            ?.Value;
        return TryExtract(stored ?? "", out var name) ? name : null;
    }

    public static bool TryExtract(string transcript, out string name)
    {
        name = "";
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return false;
        }

        var text = transcript.Trim();
        var match = NamedReplyPattern().Match(text);
        var candidate = (match.Success ? match.Groups["name"].Value : text)
            .Trim().Trim('.', ',', '!', '?', '"', '\'');
        if (candidate.Length is < 1 or > 40
            || candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 4
            || RejectedReplyPattern().IsMatch(candidate)
            || !ValidNamePattern().IsMatch(candidate))
        {
            return false;
        }

        name = candidate;
        return true;
    }

    public static bool ContainsDirectQuestion(string text) =>
        !string.IsNullOrWhiteSpace(text)
        && DirectNameQuestionPattern().IsMatch(text);

    public static string EnsureDirectQuestion(string text)
    {
        var trimmed = text.Trim();
        return ContainsDirectQuestion(trimmed)
            ? trimmed
            : $"{trimmed} {DirectQuestion}";
    }

    [GeneratedRegex(
        @"^(?:(?:my name is|call me|you can call me|i(?:'d| would) like to be called|i go by)\s+)(?<name>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedReplyPattern();

    [GeneratedRegex(
        @"^(?:yes|yeah|yep|no|nope|okay|ok|sure|whatever|anything|traveler|the traveler|tell me(?:\s+about)?|what(?:'s| is| are| do| should)\b.*|where\b.*|who\b.*|why\b.*|how\b.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RejectedReplyPattern();

    [GeneratedRegex(
        @"^[\p{L}\p{M}][\p{L}\p{M}'’\- ]*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex ValidNamePattern();

    [GeneratedRegex(
        @"\b(?:what should I call you|what (?:do|would) you (?:want|like) to be called|what's your name|what is your name)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DirectNameQuestionPattern();
}
