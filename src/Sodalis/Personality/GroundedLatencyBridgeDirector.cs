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
            "Mm-mm, mm-mmâ€¦ oh, this has my full attention.",
            "Doo-doo, mmâ€¦ now you have me completely curious.",
            "Hm-hm-hmmmâ€¦ all right, curiosity has the controls.",
            "Mmm, ba-da-dumâ€¦ there goes my scientific self-control.",
            "Oh, this has my full attention.",
            "Now you have me completely curious.",
            "All right, curiosity has the controls.",
            "There goes my scientific self-control.",
            "This deserves one careful thought.",
            "Scientific dignity remains optional.",
            "Now we are properly investigating.",
            "You have me thoroughly invested.",
        ],
        [
            "Our last theory may matter here.",
            "My sensible hunch is getting nervous.",
            "Patience is briefly winning this argument.",
            "There is another angle worth holding onto.",
            "The obvious choice has not earned our trust.",
            "Scientific patience is a cruel discipline.",
            "One possibility is starting to stand out.",
            "That detail may connect to something familiar.",
        ],
        [
            "I think our next experiment can separate the possibilities.",
            "One useful prediction is beginning to emerge.",
            "The easy conclusion still deserves some suspicion.",
            "I nearly have a test worth trying.",
            "That is starting to hold together.",
            "One last possibility needs to behave itself.",
            "I think we can corner this cleanly.",
            "Our next move is becoming clearer.",
        ],
    ];

    private static readonly string[] ConversationFillers =
    [
        "Mm-mm, mm-mmâ€¦",
        "Doo-doo, mmâ€¦",
        "Hm-hm-hmmmâ€¦",
        "Mmm, ba-da-dumâ€¦",
        "Hehâ€¦ one good thought.",
        "Oohâ€”wait.",
        "Pffâ€¦ okay, brain, behave.",
        "Mmâ€¦ nearly.",
    ];

    private static readonly TimeSpan[] InvestigationFillerDelays =
    [
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(3200),
        TimeSpan.FromMilliseconds(4200),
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

    public InvestigationFillerBeat NextConversationFillerBeat()
    {
        var sequence = Interlocked.Increment(ref _sequence) - 1;
        var text = ConversationFillers[sequence % ConversationFillers.Length];
        return new InvestigationFillerBeat(
            TimeSpan.FromMilliseconds(850),
            text,
            OpeningKey(text));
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
