namespace Sodalis.Codex;

public sealed class RealtimeTranscriptWatchdog
{
    private static readonly TimeSpan ObservationWindow =
        TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MinimumStallDuration =
        TimeSpan.FromSeconds(8);
    private static readonly TimeSpan RequiredQuietPeriod =
        TimeSpan.FromSeconds(1);
    private const int RequiredLocalOnsets = 3;

    private DateTimeOffset? _firstLocalOnsetAt;
    private DateTimeOffset? _lastLocalOnsetAt;
    private int _localOnsetCount;
    private bool _recoveryReported;

    public void ObserveLocalSpeech(DateTimeOffset now)
    {
        if (_firstLocalOnsetAt is null
            || now - _firstLocalOnsetAt.Value > ObservationWindow)
        {
            Reset();
            _firstLocalOnsetAt = now;
        }

        _lastLocalOnsetAt = now;
        _localOnsetCount++;
    }

    public void ObserveServerSpeechOrTranscript() => Reset();

    public bool ShouldRecover(DateTimeOffset now, bool microphoneActive)
    {
        if (_recoveryReported
            || microphoneActive
            || _localOnsetCount < RequiredLocalOnsets
            || _firstLocalOnsetAt is null
            || _lastLocalOnsetAt is null
            || now - _firstLocalOnsetAt.Value < MinimumStallDuration
            || now - _lastLocalOnsetAt.Value < RequiredQuietPeriod)
        {
            return false;
        }

        _recoveryReported = true;
        return true;
    }

    public void Reset()
    {
        _firstLocalOnsetAt = null;
        _lastLocalOnsetAt = null;
        _localOnsetCount = 0;
        _recoveryReported = false;
    }
}
