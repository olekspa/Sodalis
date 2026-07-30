namespace Sodalis.Codex;

public sealed class RealtimeSpeechContextCoalescer(
    TimeSpan? coalescingWindow = null)
{
    private readonly object _gate = new();
    private readonly TimeSpan _window =
        coalescingWindow ?? TimeSpan.FromSeconds(2);
    private DateTimeOffset? _lastSpeechContextAt;

    public bool ShouldAppend(string reason, DateTimeOffset now)
    {
        if (!IsSpeechReason(reason))
        {
            return true;
        }

        lock (_gate)
        {
            if (_lastSpeechContextAt is not null
                && now - _lastSpeechContextAt.Value < _window)
            {
                return false;
            }

            _lastSpeechContextAt = now;
            return true;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _lastSpeechContextAt = null;
        }
    }

    private static bool IsSpeechReason(string reason) =>
        reason is "local-traveler-speech" or "traveler-speech";
}
