namespace Sodalis.Codex;

public sealed record GroundedSpeechInputDecision(
    IReadOnlyList<byte[]> Chunks,
    bool BargeInGrantedNow);

public sealed class GroundedSpeechInputGate
{
    private static readonly TimeSpan MaximumSpeechGap =
        TimeSpan.FromMilliseconds(180);
    private const int MaximumBufferedChunks = 40;

    private readonly object _gate = new();
    private readonly Queue<byte[]> _buffer = new();
    private bool _active;
    private bool _outputSeen;
    private bool _bargeInGranted;
    private bool _allowBargeIn;
    private bool _endOnOutputCompletion;
    private TimeSpan _minimumBargeInHold;
    private DateTimeOffset? _voiceStartedAt;
    private DateTimeOffset? _lastVoiceAt;
    private int _generation;

    public bool Active
    {
        get
        {
            lock (_gate)
            {
                return _active;
            }
        }
    }

    public int Begin(
        bool allowBargeIn = true,
        bool endOnOutputCompletion = true,
        TimeSpan? minimumBargeInHold = null)
    {
        lock (_gate)
        {
            _generation++;
            _active = true;
            _outputSeen = false;
            _bargeInGranted = false;
            _allowBargeIn = allowBargeIn;
            _endOnOutputCompletion = endOnOutputCompletion;
            _minimumBargeInHold =
                minimumBargeInHold.GetValueOrDefault();
            _voiceStartedAt = null;
            _lastVoiceAt = null;
            _buffer.Clear();
            return _generation;
        }
    }

    public void ObserveOutputActivity(bool active)
    {
        lock (_gate)
        {
            if (!_active)
            {
                return;
            }

            if (active)
            {
                _outputSeen = true;
            }
            else if (_outputSeen && _endOnOutputCompletion)
            {
                EndCore();
            }
        }
    }

    public void End(int? generation = null)
    {
        lock (_gate)
        {
            if (generation is not null && generation.Value != _generation)
            {
                return;
            }

            EndCore();
        }
    }

    public IReadOnlyList<byte[]> ForceOpen()
    {
        lock (_gate)
        {
            if (!_active)
            {
                return [];
            }

            var released = _buffer.ToArray();
            EndCore();
            return released;
        }
    }

    public GroundedSpeechInputDecision Process(
        byte[] chunk,
        double peak,
        double activityThreshold,
        DateTimeOffset now,
        TimeSpan holdDuration)
    {
        lock (_gate)
        {
            if (!_active || _bargeInGranted)
            {
                return new GroundedSpeechInputDecision([chunk], false);
            }

            _buffer.Enqueue(chunk);
            while (_buffer.Count > MaximumBufferedChunks)
            {
                _buffer.Dequeue();
            }

            if (!_allowBargeIn)
            {
                return new GroundedSpeechInputDecision([], false);
            }

            if (peak >= activityThreshold)
            {
                if (_lastVoiceAt is null
                    || now - _lastVoiceAt.Value > MaximumSpeechGap)
                {
                    _voiceStartedAt = now;
                }

                _lastVoiceAt = now;
                var effectiveHold = holdDuration > _minimumBargeInHold
                    ? holdDuration
                    : _minimumBargeInHold;
                if (_voiceStartedAt is not null
                    && now - _voiceStartedAt.Value >= effectiveHold)
                {
                    _bargeInGranted = true;
                    var released = _buffer.ToArray();
                    _buffer.Clear();
                    return new GroundedSpeechInputDecision(released, true);
                }
            }
            else if (_lastVoiceAt is null
                || now - _lastVoiceAt.Value > MaximumSpeechGap)
            {
                _voiceStartedAt = null;
                _lastVoiceAt = null;
                _buffer.Clear();
            }

            return new GroundedSpeechInputDecision([], false);
        }
    }

    private void EndCore()
    {
        _active = false;
        _outputSeen = false;
        _bargeInGranted = false;
        _allowBargeIn = false;
        _endOnOutputCompletion = false;
        _minimumBargeInHold = TimeSpan.Zero;
        _voiceStartedAt = null;
        _lastVoiceAt = null;
        _buffer.Clear();
    }
}
