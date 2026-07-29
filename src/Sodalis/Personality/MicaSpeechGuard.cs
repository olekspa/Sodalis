using System.Text.RegularExpressions;

namespace Sodalis.Personality;

public static partial class MicaSpeechGuard
{
    private static readonly string[] EnvelopePrefixes =
    [
        "[COMPLETE]",
        "[STATUS]",
        "[ACTION]",
        "[FINAL]",
        "[COMMENTARY]",
    ];

    public static string Sanitize(
        string text,
        IReadOnlyCollection<string>? recentVocalizations = null)
    {
        var result = text.Trim();
        foreach (var prefix in EnvelopePrefixes)
        {
            if (result.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                result = result[prefix.Length..].TrimStart();
                break;
            }
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var cleaned = ForbiddenOpening().Replace(result, "").TrimStart();
            if (string.Equals(cleaned, result, StringComparison.Ordinal))
            {
                break;
            }

            result = cleaned;
        }

        result = ScreenshotOpening().Replace(result, "").TrimStart();
        result = SpokenStageDirection().Replace(result, "").Trim();
        result = MidSentenceProcessLead().Replace(result, "$1").Trim();
        result = RepeatedWhitespace().Replace(result, " ");

        if (recentVocalizations is not null
            && recentVocalizations.Count > 0)
        {
            var opening = OpeningVocalization().Match(result);
            if (opening.Success
                && recentVocalizations.Contains(
                    opening.Groups["voice"].Value.ToLowerInvariant(),
                    StringComparer.Ordinal))
            {
                result = result[opening.Length..].TrimStart();
            }
        }

        return string.IsNullOrWhiteSpace(result)
            ? "The suit-camera link went strangely quiet. Give me one more clear angle."
            : result;
    }

    public static bool ContainsForbiddenOpening(string text) =>
        ForbiddenOpening().IsMatch(text.TrimStart());

    [GeneratedRegex(
        @"^(?:(?:okay|alright|sure)[,!.:\s-]*)?(?:"
        + @"checking(?:\s+that)?|let\s+me\s+check(?:\s+that)?|i(?:'|’)?ll\s+check|"
        + @"i(?:'|’)?m\s+checking|one\s+sec(?:ond)?|just\s+a\s+sec(?:ond)?|"
        + @"hang\s+on|give\s+me\s+a\s+moment|let\s+me\s+see|"
        + @"let\s+me\s+look(?:\s+that)?\s+up|i(?:'|’)?ll\s+pull\s+that\s+up"
        + @")[.!,:;—\-\s]*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForbiddenOpening();

    [GeneratedRegex(
        @"^(?:based\s+on\s+the\s+image[,]?\s*|the\s+screenshot\s+shows\s+(?:that\s+)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ScreenshotOpening();

    [GeneratedRegex(
        @"(?:\[(?:laughs?|giggles?|chuckles?|gasps?)\]|"
        + @"\((?:laughs?|giggles?|chuckles?|gasps?)\)|"
        + @"\b(?:soft|tiny|warm|loud)\s+laugh\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SpokenStageDirection();

    [GeneratedRegex(
        @"(^|[.!?]\s+)(?:(?:okay|alright|sure)[,!.:\s-]*)?(?:"
        + @"checking(?:\s+that)?|let\s+me\s+check(?:\s+that)?|"
        + @"i(?:'|’)?ll\s+check|i(?:'|’)?m\s+checking|"
        + @"one\s+sec(?:ond)?|just\s+a\s+sec(?:ond)?|hang\s+on|"
        + @"give\s+me\s+a\s+moment|let\s+me\s+see|"
        + @"let\s+me\s+look(?:\s+that)?\s+up|"
        + @"i(?:'|’)?ll\s+pull\s+that\s+up)[.!,:;—\-\s]*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MidSentenceProcessLead();

    [GeneratedRegex(
        @"^\s*(?<voice>h+m+|m+m+|heh|hah|ha+|oh(?:,\s*stars)?|"
        + @"stars\s+above|ah+|uh+|um+|wow+|whoa+|ugh+|oof+|huh+|"
        + @"pff|damn|what\s+the\s+hell|oh\s+shit|"
        + @"wait(?:,\s*wait)?)[!?,.…—\-\s]*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpeningVocalization();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex RepeatedWhitespace();
}
