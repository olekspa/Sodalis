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
        "Oh—self-control gone.",
        "Heh… curiosity wins.",
        "Oh, stars…",
        "Mm—carefully now.",
        "Huh—dignity optional.",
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
        "Oh… yes. Something strange just volunteered as field data.",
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
            "Heh, oh, this has my full attention.",
            "Ah, now you have me completely curious.",
            "Hmm, all right, curiosity has the controls.",
            "Mm-hmm, there goes my scientific self-control.",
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
        "Um, let me think.",
        "Hold on, one thought.",
        "Okay, let me think.",
        "Uh, one thought.",
        "Hmm, let’s see.",
        "Mm, let me think.",
        "Heh, one thought.",
        "Huh, let’s think.",
        "Right, one good thought.",
        "Okay, give me one thought.",
        "Ah, let me turn that over.",
        "Mm-hmm, one moment.",
        "Uh-huh, let me think.",
        "Oh, that needs one thought.",
        "All right, thinking.",
        "Hm, let’s untangle that.",
    ];

    private static readonly string[] PlayfulConversationFillers =
    [
        "Heh, okay, you’ve got me.",
        "Hah, one good thought.",
        "Oh, that’s a fun one.",
        "Heh, my brain likes this.",
        "Hah, okay, let’s think.",
        "Oh, you little troublemaker.",
        "Heh, scientific dignity can wait.",
        "Hah, curiosity wins again.",
        "Okay, okay, one clever thought.",
        "Heh, let me enjoy this.",
        "Oh, now that’s delightful.",
        "Hah, give me one thought.",
        "Mm-hmm, mischief acknowledged.",
        "Heh, I’m properly invested.",
        "Oh, this one has teeth.",
        "Hah, excellent little problem.",
    ];

    private static readonly string[] WonderConversationFillers =
    [
        "Oh, stars above.",
        "Wow, hold that thought.",
        "Ah, that has me curious.",
        "Oh, let me take that in.",
        "Wow, one careful thought.",
        "Ah, there’s something lovely there.",
        "Oh, that’s wonderfully strange.",
        "Mm, I want one good thought.",
        "Wow, okay, full attention.",
        "Ah, curiosity has me.",
        "Oh, now I’m fascinated.",
        "Wow, give me one moment.",
        "Mm-hmm, that’s got me.",
        "Oh, I adore this question.",
        "Ah, one bright little thought.",
        "Wow, let’s hold onto that.",
    ];

    private static readonly string[] UneasyConversationFillers =
    [
        "Uh, okay, carefully.",
        "Oof, one careful thought.",
        "Oh, stars, let me think.",
        "Mm, easy now.",
        "Uh-huh, carefully.",
        "Oof, that needs care.",
        "Okay, one steady thought.",
        "Ah, let’s be precise.",
        "Oh, that has me nervous.",
        "Mm, one cautious thought.",
        "Uh, let’s not rush that.",
        "Oof, okay, full attention.",
        "Right, carefully now.",
        "Oh, one steady thought.",
        "Mm-hmm, I’m with you.",
        "Ah, gently, gently.",
    ];

    private static readonly string[] TenderConversationFillers =
    [
        "Oh, give me one gentle thought.",
        "Mm, okay, gently.",
        "Ah, let me sit with that.",
        "Oh, that landed softly.",
        "Mm-hmm, I hear you.",
        "Ah, one careful thought.",
        "Oh, let me hold that gently.",
        "Mm, that deserves some care.",
        "Okay, I’m here.",
        "Ah, give me one moment.",
        "Oh, that’s a tender one.",
        "Mm-hmm, gently now.",
        "Ah, I want to answer well.",
        "Oh, one honest thought.",
        "Mm, let’s take that slowly.",
        "Okay, one soft thought.",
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

    public InvestigationFillerBeat NextConversationFillerBeat(
        string? travelerTranscript = null)
    {
        var sequence = Interlocked.Increment(ref _sequence) - 1;
        var palette = SelectConversationFillerPalette(travelerTranscript);
        var text = palette[sequence % palette.Length];
        return new InvestigationFillerBeat(
            TimeSpan.FromMilliseconds(100),
            text,
            OpeningKey(text));
    }

    private static string[] SelectConversationFillerPalette(
        string? travelerTranscript)
    {
        var transcript = travelerTranscript ?? "";
        if (ContainsAny(
                transcript,
                "sad",
                "sorry",
                "miss",
                "lonely",
                "hurt",
                "upset",
                "cry"))
        {
            return TenderConversationFillers;
        }

        if (ContainsAny(
                transcript,
                "afraid",
                "scared",
                "creepy",
                "danger",
                "dangerous",
                "terrifying",
                "nervous",
                "worried"))
        {
            return UneasyConversationFillers;
        }

        if (ContainsAny(
                transcript,
                "wow",
                "amazing",
                "beautiful",
                "incredible",
                "wonder",
                "strange",
                "discovered",
                "discovery"))
        {
            return WonderConversationFillers;
        }

        if (ContainsAny(
                transcript,
                "funny",
                "joke",
                "worked",
                "win",
                "awesome"))
        {
            return PlayfulConversationFillers;
        }

        return ConversationFillers;
    }

    private static bool ContainsAny(
        string transcript,
        params string[] candidates) =>
        candidates.Any(
            candidate => transcript.Contains(
                candidate,
                StringComparison.OrdinalIgnoreCase));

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
