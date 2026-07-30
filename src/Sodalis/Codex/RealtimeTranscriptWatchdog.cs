namespace Sodalis.Codex;

public sealed class RealtimeTranscriptWatchdog
{
    private static readonly TimeSpan ObservationWindow =
        TimeSpan.FromSeconds(45);
    private static readonly TimeSpan MinimumStallDuration =
        TimeSpan.FromSeconds(20);
    private static readonly TimeSpan RequiredQuietPeriod =
        TimeSpan.FromSeconds(2);
    private const int RequiredLocalOnsets = 5;

    private DateTimeOffset? _firstLocalOnsetAt;
    private DateTimeOffset? _lastLocalOnsetAt;
    private DateTimeOffset? _lastInputForwardedAt;
    private long _inputBytesAtFirstOnset;
    private long _latestInputBytes;
    private int _localOnsetCount;
    private bool _recoveryReported;

    public void ObserveLocalSpeech(DateTimeOffset now, long inputBytesForwarded)
    {
        if (_firstLocalOnsetAt is null
            || now - _firstLocalOnsetAt.Value > ObservationWindow)
        {
            Reset();
            _firstLocalOnsetAt = now;
            _inputBytesAtFirstOnset = inputBytesForwarded;
        }

        _lastLocalOnsetAt = now;
        _localOnsetCount++;
    }

    public void ObserveInputForwarded(
        DateTimeOffset now,
        long totalInputBytesForwarded)
    {
        _lastInputForwardedAt = now;
        _latestInputBytes = totalInputBytesForwarded;
    }

    public void ObserveServerSpeechOrTranscript() => Reset();

    public bool ShouldRecover(
        DateTimeOffset now,
        bool microphoneActive,
        bool transportConnected)
    {
        if (_recoveryReported
            || microphoneActive
            || !transportConnected
            || _localOnsetCount < RequiredLocalOnsets
            || _firstLocalOnsetAt is null
            || _lastLocalOnsetAt is null
            || _lastInputForwardedAt is null
            || _lastInputForwardedAt.Value < _firstLocalOnsetAt.Value
            || _latestInputBytes <= _inputBytesAtFirstOnset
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
        _lastInputForwardedAt = null;
        _inputBytesAtFirstOnset = 0;
        _latestInputBytes = 0;
        _localOnsetCount = 0;
        _recoveryReported = false;
    }
}
