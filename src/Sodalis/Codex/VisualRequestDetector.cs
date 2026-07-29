using System.Text.RegularExpressions;

namespace Sodalis.Codex;

public enum VisualRequestMode
{
    None,
    Normal,
    Investigation,
}

public static partial class VisualRequestDetector
{
    public static VisualRequestMode Classify(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return VisualRequestMode.None;
        }

        return InvestigationWord().IsMatch(transcript)
            || LikelyStandaloneInvestigationAsrVariant().IsMatch(transcript)
            ? VisualRequestMode.Investigation
            : VisualRequestMode.None;
    }

    public static bool IsVisualRequest(string transcript) =>
        Classify(transcript) == VisualRequestMode.Investigation;

    public static bool IsInvestigationRequest(string transcript) =>
        Classify(transcript) == VisualRequestMode.Investigation;

    public static bool IsPotentialInvestigationPrefix(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return false;
        }

        return InvestigationWord().IsMatch(transcript)
            || LikelyStandaloneInvestigationAsrVariant().IsMatch(transcript)
            || PartialInvestigationWord().IsMatch(transcript)
            || PartialStandaloneInvestigationAsrVariant().IsMatch(transcript);
    }

    [GeneratedRegex(
        @"\binvestigate\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InvestigationWord();

    [GeneratedRegex(
        @"^\s*(?:(?:hey|okay|ok)[,\s]+)*(?:mica[,\s]+)?"
        + @"(?:(?:please|let'?s)[,\s]+)*(?:invest[\s-]*(?:a[\s-]*)?gate)"
        + @"[\s.!?…]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LikelyStandaloneInvestigationAsrVariant();

    [GeneratedRegex(
        @"\binves(?:t(?:i(?:g(?:a(?:t(?:e)?)?)?)?)?)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartialInvestigationWord();

    [GeneratedRegex(
        @"(?:^|[\s,])invest[\s-]+(?:a[\s-]*)?(?:g(?:a(?:t(?:e)?)?)?)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartialStandaloneInvestigationAsrVariant();
}
