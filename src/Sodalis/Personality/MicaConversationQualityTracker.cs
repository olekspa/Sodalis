using System.Text.RegularExpressions;

namespace Sodalis.Personality;

public sealed record MicaConversationContinuityEvaluation(
    string OpeningKey,
    string? VocalizationKey,
    string? ExpletiveKey,
    bool RepeatedOpening,
    bool RepeatedVocalization,
    bool ExpletiveOveruse,
    bool RepeatedQuestionEnding,
    bool ChronicBrevity,
    bool ExpressiveDrought,
    bool PlayfulnessDrought,
    bool HoldingPatternDrift,
    int AdjustedQualityScore,
    string? Correction);

public sealed partial class MicaConversationQualityTracker
{
    private const int HistoryLimit = 6;
    private readonly object _gate = new();
    private readonly Queue<TurnFingerprint> _history = new();

    public MicaConversationContinuityEvaluation EvaluateAndRemember(
        string text,
        MicaResponseEvaluation response)
    {
        lock (_gate)
        {
            var fingerprint = CreateFingerprint(text, response);
            var recent = _history.ToArray();
            var previous = recent.LastOrDefault();
            var recentThree = recent.TakeLast(3).ToArray();
            var recentFive = recent.TakeLast(5).ToArray();

            var repeatedOpening = fingerprint.OpeningKey.Length > 0
                && (string.Equals(
                        fingerprint.OpeningKey,
                        previous?.OpeningKey,
                        StringComparison.Ordinal)
                    || recentThree.Count(item => string.Equals(
                        item.OpeningKey,
                        fingerprint.OpeningKey,
                        StringComparison.Ordinal)) >= 2);
            var repeatedVocalization = fingerprint.VocalizationKey is not null
                && (string.Equals(
                        fingerprint.VocalizationKey,
                        previous?.VocalizationKey,
                        StringComparison.Ordinal)
                    || recentFive.Count(item => string.Equals(
                        fingerprint.VocalizationKey,
                        item.VocalizationKey,
                        StringComparison.Ordinal)) >= 2);
            var expletiveOveruse = fingerprint.ExpletiveKey is not null
                && recentThree.Count(item => item.ExpletiveKey is not null) >= 2;
            var repeatedQuestionEnding = fingerprint.EndsWithQuestion
                && recent.TakeLast(2).Count(item => item.EndsWithQuestion) == 2;
            // Short conversational replies are a desired Voice behavior. Earlier
            // builds treated three concise turns as drift and injected increasingly
            // verbose character corrections, which created a self-reinforcing
            // rambling loop.
            const bool chronicBrevity = false;
            var expressiveExempt = SolemnOrUrgentContext().IsMatch(text)
                || (response.WordCount >= 80 && response.CausalMarkerCount >= 2);
            var expressiveDrought = fingerprint.IsSubstantive
                && !fingerprint.HasExpressiveVocalization
                && !expressiveExempt
                && recent.TakeLast(3).Count(item =>
                    item.IsSubstantive && !item.HasExpressiveVocalization) == 3;
            var playfulnessDrought = fingerprint.IsSubstantive
                && !fingerprint.HasHumorBeat
                && !expressiveExempt
                && recentFive.Count(item =>
                    item.IsSubstantive && !item.HasHumorBeat) == 5;
            var holdingPatternDrift = fingerprint.HasHoldingPatternFiller
                && recent.TakeLast(2).Any(
                    static item => item.HasHoldingPatternFiller);

            var corrections = new List<string>();
            var adjustedQualityScore = response.QualityScore;
            if (repeatedOpening)
            {
                adjustedQualityScore -= 12;
                corrections.Add(
                    $"The opening “{fingerprint.OpeningKey}” has become repetitive. "
                    + "Begin the next turn with a genuinely different rhythm and reaction.");
            }

            if (repeatedVocalization)
            {
                adjustedQualityScore -= 8;
                corrections.Add(string.Equals(
                        fingerprint.VocalizationKey,
                        "hmm",
                        StringComparison.Ordinal)
                    ? "Retire “hmm” completely for at least the next six turns. Begin directly "
                        + "as an automatic opening. A thoughtful hmm remains allowed later for "
                        + "real uncertainty; otherwise choose a different tiny laugh, realization sound, "
                        + "interruption, or scene-specific reaction."
                    : $"The vocalization “{fingerprint.VocalizationKey}” repeated too often in "
                        + "recent turns. Choose a genuinely different sound or begin directly with "
                        + "the observation.");
            }

            if (expletiveOveruse)
            {
                adjustedQualityScore -= 10;
                corrections.Add(
                    "Expletives appeared in at least three of the last four turns. Reserve the "
                    + "next one for a discovery, danger, or failure that genuinely earns it.");
            }

            if (repeatedQuestionEnding)
            {
                adjustedQualityScore -= 10;
                corrections.Add(
                    "Three consecutive turns ended by handing the conversational work back to "
                    + "the traveler. End the next turn with Mica’s opinion, prediction, or chosen experiment.");
            }

            if (expressiveDrought)
            {
                adjustedQualityScore -= 6;
                corrections.Add(
                    "Several substantive turns have sounded emotionally flat. If the current "
                    + "scene is not solemn or urgent, let the next thought form audibly with one "
                    + "earned laugh, wow, ah, ugh, huh, hesitation, self-correction, or brief pause.");
            }

            if (playfulnessDrought)
            {
                adjustedQualityScore -= 4;
                corrections.Add(
                    "Ordinary expedition conversation has gone too long without playful energy. "
                    + "If the scene permits, aim one short joke, amused sound, or mock-serious "
                    + "complaint at the current machine, landing, hazard, theory, or Hearthian "
                    + "safety decision, then return to useful evidence.");
            }

            if (holdingPatternDrift)
            {
                adjustedQualityScore -= 20;
                corrections.Add(
                    "Replies have repeated generic waiting or listening filler. Answer the "
                    + "next traveler question directly and do not mention quiet, waiting, or "
                    + "listening unless it was explicitly requested or a current sound matters.");
            }

            _history.Enqueue(fingerprint);
            while (_history.Count > HistoryLimit)
            {
                _history.Dequeue();
            }

            var continuityCorrection = corrections.Count == 0
                ? null
                : string.Join(" ", corrections);
            var combinedCorrection = CombineCorrections(
                response.Correction,
                continuityCorrection);
            return new MicaConversationContinuityEvaluation(
                fingerprint.OpeningKey,
                fingerprint.VocalizationKey,
                fingerprint.ExpletiveKey,
                repeatedOpening,
                repeatedVocalization,
                expletiveOveruse,
                repeatedQuestionEnding,
                chronicBrevity,
                expressiveDrought,
                playfulnessDrought,
                holdingPatternDrift,
                Math.Max(0, adjustedQualityScore),
                combinedCorrection);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _history.Clear();
        }
    }

    public IReadOnlyCollection<string> GetRecentVocalizations(int maximum = 1)
    {
        lock (_gate)
        {
            return _history
                .TakeLast(Math.Max(0, maximum))
                .Select(static item => item.VocalizationKey)
                .Where(static item => item is not null)
                .Cast<string>()
                .ToArray();
        }
    }

    private static TurnFingerprint CreateFingerprint(
        string text,
        MicaResponseEvaluation response)
    {
        var normalized = text.Trim();
        var vocalization = OpeningVocalization().Match(normalized);
        var expletive = Expletive().Match(normalized);
        return new TurnFingerprint(
            GetOpeningKey(normalized, vocalization),
            vocalization.Success
                ? vocalization.Groups["voice"].Value.ToLowerInvariant()
                : null,
            expletive.Success ? expletive.Value.ToLowerInvariant() : null,
            normalized.EndsWith('?'),
            response.WordCount,
            response.WordCount >= 8,
            response.HasExpressiveVocalization,
            response.HasHumorBeat,
            response.HoldingPatternMarkerCount > 0);
    }

    private static string GetOpeningKey(string text, Match vocalization)
    {
        if (vocalization.Success)
        {
            return vocalization.Groups["voice"].Value.ToLowerInvariant();
        }

        return string.Join(
            " ",
            OpeningWords()
                .Matches(text)
                .Select(match => match.Value.ToLowerInvariant())
                .Take(3));
    }

    private static string? CombineCorrections(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first))
        {
            return string.IsNullOrWhiteSpace(second) ? null : second;
        }

        return string.IsNullOrWhiteSpace(second)
            ? first
            : $"{first} {second}";
    }

    [GeneratedRegex(
        @"^\s*(?:(?<voice>h+m+|m+m+|heh|hah|ha+|oh(?:,\s*stars)?|"
        + @"stars\s+above|ah+|uh+|um+|wow+|whoa+|ugh+|oof+|huh+|pff|"
        + @"damn|what\s+the\s+hell|oh\s+shit|"
        + @"wait(?:,\s*wait)?))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpeningVocalization();

    [GeneratedRegex(
        @"\b(?:damn|what\s+the\s+hell|oh\s+shit|timber\s+and\s+stardust)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Expletive();

    [GeneratedRegex(@"\b[\p{L}\p{N}’'-]+\b")]
    private static partial Regex OpeningWords();

    [GeneratedRegex(
        @"\b(?:grief|grieving|mourn|mourning|funeral|tragedy|tragic|solemn|"
        + @"memorial|died|death|dead|dying|terrified|afraid|danger|urgent|"
        + @"immediately|right\s+now|evacuate|run|move|watch\s+out)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SolemnOrUrgentContext();

    private sealed record TurnFingerprint(
        string OpeningKey,
        string? VocalizationKey,
        string? ExpletiveKey,
        bool EndsWithQuestion,
        int WordCount,
        bool IsSubstantive,
        bool HasExpressiveVocalization,
        bool HasHumorBeat,
        bool HasHoldingPatternFiller);
}
