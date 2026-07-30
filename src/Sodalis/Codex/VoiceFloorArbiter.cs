namespace Sodalis.Codex;

public enum VoiceFloorOwner
{
    None = 0,
    Heartbeat = 1,
    Realtime = 2,
    Traveler = 3,
    CommittedHeartbeat = 4,
    GroundedTraveler = 5,
    ExplicitVisual = 6,
    Investigation = 7,
    CoreIntroduction = 8,
}

public sealed record VoiceFloorDecision(
    bool Acquired,
    VoiceFloorOwner Owner,
    string CorrelationId,
    VoiceFloorOwner PreemptedOwner,
    string? PreemptedCorrelationId);

public sealed class VoiceFloorArbiter
{
    private readonly object _gate = new();
    private VoiceFloorOwner _owner;
    private string? _correlationId;
    private DateTimeOffset _acquiredAt;

    public VoiceFloorDecision TryAcquire(
        VoiceFloorOwner owner,
        string correlationId,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        lock (_gate)
        {
            if (_owner == owner
                && string.Equals(
                    _correlationId,
                    correlationId,
                    StringComparison.Ordinal))
            {
                return new VoiceFloorDecision(
                    true,
                    owner,
                    correlationId,
                    VoiceFloorOwner.None,
                    null);
            }

            if (_owner > owner)
            {
                return new VoiceFloorDecision(
                    false,
                    _owner,
                    _correlationId ?? "",
                    VoiceFloorOwner.None,
                    null);
            }

            var preemptedOwner = _owner;
            var preemptedCorrelationId = _correlationId;
            _owner = owner;
            _correlationId = correlationId;
            _acquiredAt = now;
            return new VoiceFloorDecision(
                true,
                owner,
                correlationId,
                preemptedOwner,
                preemptedCorrelationId);
        }
    }

    public bool Release(VoiceFloorOwner owner, string? correlationId = null)
    {
        lock (_gate)
        {
            if (_owner != owner
                || (correlationId is not null
                    && !string.Equals(
                        _correlationId,
                        correlationId,
                        StringComparison.Ordinal)))
            {
                return false;
            }

            _owner = VoiceFloorOwner.None;
            _correlationId = null;
            _acquiredAt = default;
            return true;
        }
    }

    public (VoiceFloorOwner Owner, string? CorrelationId, DateTimeOffset AcquiredAt)
        Snapshot()
    {
        lock (_gate)
        {
            return (_owner, _correlationId, _acquiredAt);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _owner = VoiceFloorOwner.None;
            _correlationId = null;
            _acquiredAt = default;
        }
    }
}
