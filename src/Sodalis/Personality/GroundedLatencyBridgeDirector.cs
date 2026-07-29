using Sodalis.Codex;

namespace Sodalis.Personality;

public sealed record GroundedLatencyBridge(
    string Text,
    string OpeningKey);

public sealed record InvestigationFillerBeat(
    TimeSpan DelayBefore,
    string Text,
    string OpeningKey);

public sealed class GroundedLatencyBridgeDirector
{
    private static readonly string[] InvestigationOpeners =
    [
        "Oh—yes.",
        "Wait—wait.",
        "Huh… all right.",
        "Ooh—yes.",
        "Ah, now we’re talking.",
        "Oh, stars…",
        "Mm—yes.",
        "Well now.",
    ];

    private static readonly string[] InvestigationIntentions =
    [
        "Let’s pull this apart; I already have three theories and trust none of them.",
        "This one deserves a proper theory—and perhaps one gloriously wrong backup.",
        "Let’s follow the evidence carefully. Heh, imagine us showing restraint.",
        "Let’s see which possibility survives; my favorite is already looking nervous.",
        "We’ll give this the full expedition treatment: curiosity first, dignity optional.",
        "There are a few threads worth separating here, and I want every one.",
        "Let’s make the details argue with each other. Scientific drama—my favorite kind.",
        "I want to test this from both sides before the universe gets smug.",
    ];

    private static readonly string[] VisualReactions =
    [
        "Oh? Wait—this has exactly the shape of trouble I adore.",
        "Ooh… yes. Something strange just volunteered as field data.",
        "Hah! All right, universe—what are you trying to tell us?",
        "Wow… okay, now I’m delightfully and completely invested.",
        "Heh—there’s that expedition tone. You’ve found something peculiar.",
        "Ah! I knew the quiet wouldn’t last. Come on, mystery.",
        "Well now… I have a terrible little theory forming already.",
        "Oh, stars—yes. One more impossible thing for our collection.",
    ];

    private static readonly string[][] InvestigationFillerStages =
    [
        [
            "Oh—yes. Now this is my kind of mystery.",
            "Wait—wait. Hah, you found a good one.",
            "Ooh… yes. All right, mystery, impress me.",
            "Ah! There goes my scientific self-control.",
            "Wow—okay. I am immediately invested.",
            "Heh. One impossible thing, properly cornered.",
            "Oh, stars… this one has teeth.",
            "Huh—yes. Come on, give us something strange.",
        ],
        [
            "Um—wait, no. I already have competing theories.",
            "Pff—hah, one of my theories just embarrassed itself.",
            "Ah… the sensible explanation is losing badly.",
            "Ooh, I can feel the evidence getting argumentative.",
            "Heh—careful. Curiosity has the controls again.",
            "Uh—no, that possibility is much more fun.",
            "Wow… our little mystery is becoming ambitious.",
            "Hah! Scientific dignity remains strictly optional.",
        ],
        [
            "Mm—the universe is being smug about this one.",
            "Ah, come on… one clean answer, you beautiful menace.",
            "Heh. I vote we distrust the obvious explanation.",
            "Um—wait. There is a wonderfully terrible possibility.",
            "Hah… this is earning a victory marshmallow already.",
            "Oof. My favorite theory may not survive this.",
            "Wow—the details are absolutely plotting something.",
            "Pff—fine. We can be patient for science. Briefly.",
        ],
        [
            "Heh… whichever theory survives owes us a marshmallow.",
            "Ah—almost there, my delightfully troublesome mystery.",
            "Hah! I am far too fond of this experiment.",
            "Um… you do make impossible questions look tempting.",
            "Oh, stars. I want the answer and the argument afterward.",
            "Pff—scientific patience is a cruel little invention.",
            "Wow… yes. This was absolutely worth chasing.",
            "Huh. One last breath before the theory lands.",
        ],
    ];

    private static readonly TimeSpan[] InvestigationFillerDelays =
    [
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(900),
        TimeSpan.FromMilliseconds(1200),
        TimeSpan.FromMilliseconds(1500),
    ];

    private int _sequence;

    public GroundedLatencyBridgeDirector(int startingSequence = 0)
    {
        _sequence = startingSequence;
    }

    public GroundedLatencyBridge Next(VisualRequestMode mode)
    {
        var sequence = Interlocked.Increment(ref _sequence) - 1;
        if (mode != VisualRequestMode.Investigation)
        {
            var reaction = VisualReactions[sequence % VisualReactions.Length];
            return new GroundedLatencyBridge(
                reaction,
                OpeningKey(reaction));
        }

        var opener = InvestigationOpeners[
            sequence % InvestigationOpeners.Length];
        var intention = InvestigationIntentions[
            sequence % InvestigationIntentions.Length];
        return new GroundedLatencyBridge(
            $"{opener} {intention}",
            OpeningKey(opener));
    }

    public IReadOnlyList<InvestigationFillerBeat> NextInvestigationSequence()
    {
        var sequence = Interlocked.Increment(ref _sequence) - 1;
        var beats = new InvestigationFillerBeat[
            InvestigationFillerStages.Length];
        for (var index = 0; index < InvestigationFillerStages.Length; index++)
        {
            var stage = InvestigationFillerStages[index];
            var text = stage[(sequence + (index * 3)) % stage.Length];
            beats[index] = new InvestigationFillerBeat(
                InvestigationFillerDelays[index],
                text,
                OpeningKey(text));
        }

        return beats;
    }

    private static string OpeningKey(string text)
    {
        var key = new string(
            text.TakeWhile(static character =>
                    char.IsLetter(character) || character is '’' or '\'')
                .ToArray());
        return key.ToLowerInvariant();
    }
}

public static class GroundedLatencyBridgePolicy
{
    private static readonly string[] SensitiveSceneWords =
    [
        "danger",
        "dying",
        "death",
        "dead",
        "funeral",
        "memorial",
        "grave",
        "grief",
        "terrified",
        "scared",
        "solemn",
        "quiet",
        "listen",
    ];

    public static bool ShouldSpeak(
        string transcript,
        bool realtimeOutputActive,
        bool bridgeAlreadyInProgress,
        TimeSpan sincePreviousBridge)
    {
        if (realtimeOutputActive
            || bridgeAlreadyInProgress
            || sincePreviousBridge < TimeSpan.FromSeconds(3))
        {
            return false;
        }

        return !SensitiveSceneWords.Any(
            word => transcript.Contains(
                word,
                StringComparison.OrdinalIgnoreCase));
    }
}
