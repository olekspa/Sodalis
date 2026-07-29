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
        "Oh—full attention.",
        "Wait—hah, proper thought.",
        "Ah… properly curious.",
        "Ooh—self-control gone.",
        "Heh… curiosity wins.",
        "Oh, stars…",
        "Mm—carefully now.",
        "Pff—dignity optional.",
    ];

    private static readonly string[] InvestigationIntentions =
    [
        "Let’s give this proper attention.",
        "One thought at a time.",
        "My sensible hunch is nervous.",
        "Curiosity has the controls.",
        "Scientific dignity remains optional.",
        "I refuse to rush this.",
        "One angle, then we pounce.",
        "Let’s corner this properly.",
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
            "Oh—hah, now you have my attention.",
            "Wait—oh, I’m properly curious.",
            "Ooh… yes, I’m completely invested.",
            "Ah! There goes my scientific self-control.",
            "Oh! Hah—one careful thought.",
            "Pff—dignity remains strictly optional.",
            "Uh—oh! Curiosity has the controls.",
            "Ooh… now we’re talking.",
        ],
        [
            "Mm… one thought at a time.",
            "Ooh? My sensible hunch is nervous.",
            "Heh… patience, Sol. Briefly.",
            "Um… one more angle.",
            "Ooh, I refuse to rush this.",
            "Pff—scientific patience is cruel.",
            "Uh… hah, nearly there.",
            "Mm… let that settle.",
        ],
        [
            "Mm… the obvious choice feels smug.",
            "Um—one last careful pass.",
            "Heh… I distrust easy conclusions.",
            "Mm-hm… almost ready to argue.",
            "Ooh… one more angle.",
            "Ah… patience for science.",
            "Mm… I think that matters.",
            "Uh-huh… nearly cornered.",
        ],
        [
            "Aha! Oh—nearly ready.",
            "Ooh! I think we have it.",
            "Hah—now I can argue.",
            "Ah! That thought finally behaved.",
            "Mm… yes, that holds together.",
            "Wait—ooh! One last thought.",
            "Uh—ah! All right, ready.",
            "Ooh… yes. Our turn.",
        ],
    ];

    private static readonly TimeSpan[] InvestigationFillerDelays =
    [
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(600),
        TimeSpan.FromMilliseconds(850),
        TimeSpan.FromMilliseconds(1100),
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
            || sincePreviousBridge < TimeSpan.FromSeconds(1))
        {
            return false;
        }

        return !SensitiveSceneWords.Any(
            word => transcript.Contains(
                word,
                StringComparison.OrdinalIgnoreCase));
    }
}
