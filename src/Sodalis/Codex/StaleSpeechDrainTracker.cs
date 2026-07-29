namespace Sodalis.Codex;

public sealed class StaleSpeechDrainTracker
{
    private readonly object _gate = new();
    private string? _speechId;
    private bool _activitySeen;

    public bool Pending
    {
        get
        {
            lock (_gate)
            {
                return _speechId is not null;
            }
        }
    }

    public string? SpeechId
    {
        get
        {
            lock (_gate)
            {
                return _speechId;
            }
        }
    }

    public bool Mark(string speechId, bool outputActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(speechId);
        lock (_gate)
        {
            if (string.Equals(
                    _speechId,
                    speechId,
                    StringComparison.Ordinal))
            {
                _activitySeen |= outputActive;
                return false;
            }

            _speechId = speechId;
            _activitySeen = outputActive;
            return true;
        }
    }

    public string? ObserveOutputActivity(bool active)
    {
        lock (_gate)
        {
            if (_speechId is null)
            {
                return null;
            }

            if (active)
            {
                _activitySeen = true;
                return null;
            }

            if (!_activitySeen)
            {
                return null;
            }

            var drainedSpeechId = _speechId;
            _speechId = null;
            _activitySeen = false;
            return drainedSpeechId;
        }
    }

    public bool Cancel(string speechId)
    {
        lock (_gate)
        {
            if (!string.Equals(
                    _speechId,
                    speechId,
                    StringComparison.Ordinal))
            {
                return false;
            }

            _speechId = null;
            _activitySeen = false;
            return true;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _speechId = null;
            _activitySeen = false;
        }
    }
}
