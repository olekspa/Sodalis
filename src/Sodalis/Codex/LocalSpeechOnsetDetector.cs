namespace Sodalis.Codex;

public sealed class LocalSpeechOnsetDetector
{
    private static readonly TimeSpan MaximumSpeechGap =
        TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan RequiredActivity =
        TimeSpan.FromMilliseconds(100);

    private DateTimeOffset? _voiceStartedAt;
    private DateTimeOffset? _lastVoiceAt;
    private bool _reported;

    public bool Observe(
        double peak,
        double activityThreshold,
        DateTimeOffset now)
    {
        if (peak >= activityThreshold)
        {
            if (_lastVoiceAt is null
                || now - _lastVoiceAt.Value > MaximumSpeechGap)
            {
                _voiceStartedAt = now;
                _reported = false;
            }

            _lastVoiceAt = now;
            if (!_reported
                && _voiceStartedAt is not null
                && now - _voiceStartedAt.Value >= RequiredActivity)
            {
                _reported = true;
                return true;
            }

            return false;
        }

        if (_lastVoiceAt is not null
            && now - _lastVoiceAt.Value > MaximumSpeechGap)
        {
            Reset();
        }

        return false;
    }

    public void Reset()
    {
        _voiceStartedAt = null;
        _lastVoiceAt = null;
        _reported = false;
    }
}
