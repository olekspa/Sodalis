namespace Sodalis.Codex;

public sealed record RealtimeAudioLatencySnapshot(
    string CorrelationId,
    string? ResponseId,
    double? LocalOnsetToAudioMilliseconds,
    double? ServerSpeechStartToAudioMilliseconds,
    double? ServerSpeechStopToAudioMilliseconds,
    double? TranscriptToAudioMilliseconds);

public sealed class RealtimeUtteranceLatencyTracker(
    TimeSpan? maximumUtteranceAge = null)
{
    private sealed class State(string correlationId, DateTimeOffset createdAt)
    {
        public string CorrelationId { get; } = correlationId;
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public DateTimeOffset? LocalOnsetAt { get; set; }
        public DateTimeOffset? ServerSpeechStartedAt { get; set; }
        public DateTimeOffset? ServerSpeechStoppedAt { get; set; }
        public DateTimeOffset? TranscriptCommittedAt { get; set; }
        public string? ResponseId { get; set; }
        public bool AudioStarted { get; set; }
    }

    private readonly object _gate = new();
    private readonly TimeSpan _maximumUtteranceAge =
        maximumUtteranceAge ?? TimeSpan.FromSeconds(45);
    private State? _current;

    public string ObserveLocalOnset(DateTimeOffset now)
    {
        lock (_gate)
        {
            var state = GetOrCreate(now);
            state.LocalOnsetAt ??= now;
            return state.CorrelationId;
        }
    }

    public string ObserveServerSpeechStarted(DateTimeOffset now)
    {
        lock (_gate)
        {
            var state = GetOrCreate(now);
            state.ServerSpeechStartedAt ??= now;
            return state.CorrelationId;
        }
    }

    public string ObserveServerSpeechStopped(DateTimeOffset now)
    {
        lock (_gate)
        {
            var state = GetOrCreate(now);
            state.ServerSpeechStoppedAt = now;
            return state.CorrelationId;
        }
    }

    public string ObserveTranscriptCommitted(DateTimeOffset now)
    {
        lock (_gate)
        {
            var state = GetOrCreate(now);
            state.TranscriptCommittedAt = now;
            return state.CorrelationId;
        }
    }

    public string? ObserveResponseCreated(
        DateTimeOffset now,
        string? responseId)
    {
        lock (_gate)
        {
            if (!TryGetCurrent(now, out var state))
            {
                return null;
            }

            state.ResponseId = responseId;
            return state.CorrelationId;
        }
    }

    public string? CurrentCorrelationId(DateTimeOffset now)
    {
        lock (_gate)
        {
            return TryGetCurrent(now, out var state)
                ? state.CorrelationId
                : null;
        }
    }

    public RealtimeAudioLatencySnapshot? ObserveAudioStarted(
        DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!TryGetCurrent(now, out var state)
                || state.AudioStarted
                || state.TranscriptCommittedAt is null)
            {
                return null;
            }

            state.AudioStarted = true;
            return new RealtimeAudioLatencySnapshot(
                state.CorrelationId,
                state.ResponseId,
                Elapsed(state.LocalOnsetAt, now),
                Elapsed(state.ServerSpeechStartedAt, now),
                Elapsed(state.ServerSpeechStoppedAt, now),
                Elapsed(state.TranscriptCommittedAt, now));
        }
    }

    public string? ObserveAudioCompleted(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!TryGetCurrent(now, out var state)
                || !state.AudioStarted)
            {
                return null;
            }

            var correlationId = state.CorrelationId;
            _current = null;
            return correlationId;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _current = null;
        }
    }

    private State GetOrCreate(DateTimeOffset now)
    {
        if (!TryGetCurrent(now, out var state)
            || state.AudioStarted)
        {
            state = new State(Guid.NewGuid().ToString("N"), now);
            _current = state;
        }

        return state;
    }

    private bool TryGetCurrent(
        DateTimeOffset now,
        out State state)
    {
        state = _current!;
        if (state is null
            || now - state.CreatedAt > _maximumUtteranceAge)
        {
            _current = null;
            state = null!;
            return false;
        }

        return true;
    }

    private static double? Elapsed(
        DateTimeOffset? startedAt,
        DateTimeOffset now) =>
        startedAt is null
            ? null
            : Math.Max(0, (now - startedAt.Value).TotalMilliseconds);
}
