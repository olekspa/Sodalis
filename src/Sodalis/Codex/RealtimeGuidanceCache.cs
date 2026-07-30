namespace Sodalis.Codex;

public sealed class RealtimeGuidanceCache(TimeSpan? maximumAge = null)
{
    private readonly object _gate = new();
    private readonly TimeSpan _maximumAge =
        maximumAge ?? TimeSpan.FromSeconds(30);
    private string? _key;
    private string? _value;
    private DateTimeOffset _storedAt;
    private bool _invalidated = true;

    public string? Get(
        string key,
        DateTimeOffset now,
        out bool refreshRequired)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (_gate)
        {
            refreshRequired = _invalidated
                || !string.Equals(_key, key, StringComparison.Ordinal)
                || now - _storedAt >= _maximumAge;
            return _value;
        }
    }

    public void Store(string key, string value, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        lock (_gate)
        {
            _key = key;
            _value = value;
            _storedAt = now;
            _invalidated = false;
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _invalidated = true;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _key = null;
            _value = null;
            _storedAt = default;
            _invalidated = true;
        }
    }
}
