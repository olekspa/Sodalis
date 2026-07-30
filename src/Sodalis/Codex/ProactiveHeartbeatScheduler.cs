namespace Sodalis.Codex;

public sealed class ProactiveHeartbeatScheduler
{
    private readonly TimeSpan _minimum;
    private readonly TimeSpan _maximum;
    private readonly TimeSpan _hardMaximum;
    private readonly TimeSpan _requiredQuiet;
    private readonly Func<int, int, int> _next;
    private DateTimeOffset _anchor;
    private DateTimeOffset _dueAt;
    private DateTimeOffset _hardDueAt;
    private DateTimeOffset? _quietSince;
    private bool _pending;

    public ProactiveHeartbeatScheduler(
        TimeSpan minimum,
        TimeSpan maximum,
        TimeSpan hardMaximum,
        TimeSpan requiredQuiet,
        Func<int, int, int>? next = null)
    {
        if (minimum <= TimeSpan.Zero
            || maximum < minimum
            || hardMaximum < maximum
            || requiredQuiet < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(minimum));
        }

        _minimum = minimum;
        _maximum = maximum;
        _hardMaximum = hardMaximum;
        _requiredQuiet = requiredQuiet;
        _next = next ?? Random.Shared.Next;
    }

    public DateTimeOffset NextAt => _dueAt;

    public bool Pending => _pending;

    public void Arm(DateTimeOffset anchor)
    {
        _anchor = anchor;
        var seconds = _next(
            (int)_minimum.TotalSeconds,
            (int)_maximum.TotalSeconds + 1);
        _dueAt = anchor + TimeSpan.FromSeconds(seconds);
        _hardDueAt = anchor + _hardMaximum;
        _quietSince = anchor;
        _pending = false;
    }

    public void ObserveBusy(DateTimeOffset now)
    {
        _quietSince = null;
        if (now >= _dueAt)
        {
            _pending = true;
        }
    }

    public void ObserveQuiet(DateTimeOffset now)
    {
        _quietSince ??= now;
        if (now >= _dueAt || now >= _hardDueAt)
        {
            _pending = true;
        }
    }

    public bool ObserveConversationCompleted(DateTimeOffset now)
    {
        if (!_pending)
        {
            return false;
        }

        ObserveQuiet(now);
        return true;
    }

    public bool IsReady(DateTimeOffset now)
    {
        ObserveQuiet(now);
        return _pending
            && _quietSince is not null
            && now - _quietSince.Value >= _requiredQuiet;
    }

    public void Retry(DateTimeOffset now, TimeSpan delay)
    {
        _dueAt = now + delay;
        if (now < _hardDueAt && _dueAt > _hardDueAt)
        {
            _dueAt = _hardDueAt;
        }

        _pending = false;
        _quietSince = now;
    }
}
