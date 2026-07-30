using System.Text.RegularExpressions;

namespace Sodalis.Personality;

public sealed record MicaResponseEvaluation(
    int WordCount,
    int SentenceCount,
    int QuestionCount,
    int ExpressiveVocalizationCount,
    int ExpletiveCount,
    int IntenseFlirtCount,
    int HumorMarkerCount,
    int SubstanceMarkerCount,
    int CausalMarkerCount,
    bool HasExpressiveVocalization,
    bool HasForbiddenProcessNarration,
    bool HasStageDirection,
    bool HasHumorBeat,
    bool HasRelationshipOrHumorBeat,
    bool IsQuestionDominated,
    bool IsOverlong,
    int HoldingPatternMarkerCount,
    bool HasHoldingPatternFiller,
    int QualityScore,
    string? Correction);

public static partial class MicaResponseEvaluator
{
    public static MicaResponseEvaluation Evaluate(string text)
    {
        var normalized = text.Trim();
        var wordCount = Words().Matches(normalized).Count;
        var sentenceCount = SentenceEnd().Matches(normalized).Count;
        if (sentenceCount == 0 && wordCount > 0)
        {
            sentenceCount = 1;
        }

        var forbidden = ForbiddenProcessNarration().IsMatch(normalized);
        var stageDirection = StageDirection().IsMatch(normalized);
        var expressiveCount = ExpressiveVocalization().Matches(normalized).Count;
        var expletiveCount = Expletive().Matches(normalized).Count;
        var intenseFlirtCount = IntenseFlirt().Matches(normalized).Count;
        var humorMarkerCount = HumorBeat().Matches(normalized).Count;
        var substanceMarkerCount = WorldOrPhysicsMarker()
            .Matches(normalized)
            .Select(match => match.Value.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .Count();
        var causalMarkerCount = CausalMarker().Matches(normalized).Count;
        var relationshipOrHumor = RelationshipOrHumorBeat().IsMatch(normalized);
        var humor = humorMarkerCount > 0;
        var questionCount = normalized.Count(character => character == '?');
        var questionDominated = wordCount >= 35
            && questionCount >= 2
            && questionCount * 2 >= sentenceCount;
        var overlong = wordCount > 120 || sentenceCount > 9;
        var expressive = expressiveCount > 0;
        var holdingPatternMarkerCount =
            HoldingPatternFiller().Matches(normalized).Count;
        var holdingPatternFiller = holdingPatternMarkerCount >= 2;
        var corrections = new List<string>();
        var qualityScore = 100;
        if (forbidden)
        {
            qualityScore -= 30;
            corrections.Add(
                "The previous turn exposed invisible work or service-assistant language. "
                + "The next turn must begin directly with Mica’s lived reaction.");
        }

        if (stageDirection)
        {
            qualityScore -= 20;
            corrections.Add(
                "The previous turn spoke a performance label. Perform the sound naturally "
                + "instead of saying or bracketing the action.");
        }

        if (wordCount >= 90 && substanceMarkerCount < 2)
        {
            qualityScore -= 20;
            corrections.Add(
                "The previous long turn was atmosphere-heavy but fact-light. Ground the next "
                + "turn in at least two concrete Outer Wilds, archaeological, technological, "
                + "environmental, or physics connections instead of generic wonder.");
        }

        if (wordCount >= 90 && causalMarkerCount == 0)
        {
            qualityScore -= 10;
            corrections.Add(
                "The previous long turn named details without explaining what causes them or "
                + "what they predict. Add a causal connection and a testable implication.");
        }

        if (overlong)
        {
            qualityScore -= 20;
            corrections.Add(
                "The previous turn overran the conversational floor. Answer the immediate point "
                + "in one to three sentences and stop; do not add a second lore tangent, joke, "
                + "compliment, or invitation.");
        }

        if (intenseFlirtCount > 1 || PossessiveFlirt().IsMatch(normalized))
        {
            qualityScore -= 25;
            corrections.Add(
                "Flirting crowded out the expedition. Keep the next several turns warm but "
                + "non-romantic: no possessiveness, dates, attraction comments, stacked "
                + "compliments, or competition for attention.");
        }

        if (questionDominated)
        {
            qualityScore -= 15;
            corrections.Add(
                "The previous turn leaned on questions instead of initiative. Give observations, "
                + "a theory, and a preferred experiment before asking at most one useful question.");
        }

        if (expressiveCount > 6 || expletiveCount > 2 || humorMarkerCount > 4)
        {
            qualityScore -= 10;
            corrections.Add(
                "The previous turn overused vocalizations, jokes, or expletives. Keep two or three "
                + "earned reactions, let humor target the scene, and allow concrete thought "
                + "to carry the rest.");
        }

        if (holdingPatternFiller)
        {
            qualityScore -= 20;
            corrections.Add(
                "The previous turn drifted into generic waiting or listening filler. "
                + "Answer the traveler's actual question directly; mention quiet, waiting, "
                + "or listening only when explicitly requested or grounded in a current sound.");
        }

        return new MicaResponseEvaluation(
            wordCount,
            sentenceCount,
            questionCount,
            expressiveCount,
            expletiveCount,
            intenseFlirtCount,
            humorMarkerCount,
            substanceMarkerCount,
            causalMarkerCount,
            expressive,
            forbidden,
            stageDirection,
            humor,
            relationshipOrHumor,
            questionDominated,
            overlong,
            holdingPatternMarkerCount,
            holdingPatternFiller,
            Math.Max(0, qualityScore),
            corrections.Count == 0 ? null : string.Join(" ", corrections));
    }

    [GeneratedRegex(@"\b[\p{L}\p{N}’'-]+\b")]
    private static partial Regex Words();

    [GeneratedRegex(@"[.!?]+(?:[""”’']|\s|$)")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(
        @"\b(?:checking(?:\s+that)?|let\s+me\s+check|i(?:'|’)?m\s+checking|"
        + @"i(?:'|’)?ll\s+check|one\s+sec(?:ond)?|hang\s+on|give\s+me\s+a\s+moment|"
        + @"let\s+me\s+look\s+that\s+up|i\s+can\s+help\s+with\s+that|"
        + @"here(?:'|’)?s\s+what\s+i\s+found|according\s+to\s+the\s+information|"
        + @"would\s+you\s+like\s+me\s+to|the\s+screenshot\s+shows)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForbiddenProcessNarration();

    [GeneratedRegex(
        @"(?:\[(?:laughs?|giggles?|chuckles?|gasps?)\]|\((?:laughs?|giggles?|chuckles?|gasps?)\)|"
        + @"\b(?:soft|tiny|warm|loud)\s+laugh\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StageDirection();

    [GeneratedRegex(
        @"(?:^|[\s—-])(?:h+m+|m+m+|heh|hah|ha+|oh+|ah+|uh+|um+|"
        + @"wow+|whoa+|ugh+|oof+|huh+|pff|stars\s+above|"
        + @"oh,\s*stars|wait(?:,\s*wait)?|damn|what\s+the\s+hell|oh\s+shit)"
        + @"(?:[!?,.…—\s-]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExpressiveVocalization();

    [GeneratedRegex(
        @"\b(?:marshmallows?|ridiculous|absurd|terrible\s+idea|"
        + @"Hearthian\s+(?:safety|engineering)|ship\s+integrity|"
        + @"field\s+data|warning\s+labels?|bad\s+landing|controlled\s+landing|"
        + @"heroics?|mock\s+serious)\b|"
        + @"(?:^|[\s—-])(?:heh|hah|ha+|pff|ugh+|oof+)(?:[!?,.…—\s-]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HumorBeat();

    [GeneratedRegex(
        @"\b(?:damn|what\s+the\s+hell|oh\s+shit|timber\s+and\s+stardust)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Expletive();

    [GeneratedRegex(
        @"\b(?:attractive|charming|adore\s+you|a\s+date|date\s+with|"
        + @"competition\s+for\s+your\s+attention|fond\s+of\s+you|"
        + @"watching\s+you|you\s+make\s+the\s+universe\s+blush|"
        + @"emotional\s+abandonment|deliciously\s+dangerous)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IntenseFlirt();

    [GeneratedRegex(
        @"\b(?:competition\s+for\s+your\s+attention|jealous\s+of|"
        + @"you(?:'|’)?re\s+mine|don(?:'|’)?t\s+leave\s+me|"
        + @"emotional\s+abandonment)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PossessiveFlirt();

    [GeneratedRegex(
        @"\b(?:keep\s+quiet|hang\s+(?:here|back)\s+and\s+listen|"
        + @"space\s+to\s+breathe|no\s+rush|wait\s+for\s+(?:them|it)|"
        + @"too\s+much\s+quiet|just\s+sit\s+with\s+the\s+silence)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HoldingPatternFiller();

    [GeneratedRegex(
        @"\b(?:Nomai|Hearthian|Eye|quantum|gravity|gravitational|orbit|orbital|"
        + @"momentum|angular\s+momentum|torque|inertia|pressure|vacuum|light|"
        + @"shadow|signal|frequency|energy|thermal|mass|velocity|acceleration|"
        + @"rotation|centrifugal|tide|geology|erosion|sediment|volcanic|decay|"
        + @"atmosphere|ecosystem|oxygen|water|river|fire|sound|wood|tree|"
        + @"architecture|structure|mechanism|machine|artifact|lantern|reel|"
        + @"mural|symbol|ring|dam|reservoir|tower|ship|suit|loop|memory|"
        + @"projection|simulation|experiment|evidence|warp|black\s+hole|"
        + @"white\s+hole|ghost\s+matter|planet|moon|star|sun|supernova|"
        + @"Timber\s+Hearth|Ash\s+Twin|Brittle\s+Hollow|Giant(?:'|’)?s\s+Deep|"
        + @"Dark\s+Bramble|Interloper|Stranger)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WorldOrPhysicsMarker();

    [GeneratedRegex(
        @"\b(?:because|therefore|so\s+if|which\s+means|that\s+means|that\s+suggests|"
        + @"suggesting|indicates|implies|due\s+to|caused\s+by|as\s+a\s+result|"
        + @"would\s+make|would\s+cause|predicts?|expect|rules?\s+out)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CausalMarker();

    [GeneratedRegex(
        @"\b(?:we|our|together|you|your|adore|love|proud|clever|brilliant|"
        + @"ridiculous|absurd|marshmallow|attractive|charming|reckless|"
        + @"terrible\s+idea|my\s+theory|I\s+think|I\s+want|I\s+suspect)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RelationshipOrHumorBeat();
}
