using System.Collections.Concurrent;

namespace Sodalis.Codex;

public sealed class GroundedTurnResponseTracker
{
    private sealed class TurnState
    {
        public TaskCompletionSource<string?> Response { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Completed { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ClientManaged;

        public int DelegatedRelayStarted;
    }

    private readonly ConcurrentDictionary<string, TurnState> _turns =
        new(StringComparer.Ordinal);

    public void Begin(string turnId)
    {
        if (string.IsNullOrWhiteSpace(turnId))
        {
            return;
        }

        _turns.GetOrAdd(turnId, static _ => new TurnState());
    }

    public void MarkClientManaged(string turnId)
    {
        if (string.IsNullOrWhiteSpace(turnId))
        {
            return;
        }

        var state = _turns.GetOrAdd(turnId, static _ => new TurnState());
        Interlocked.Exchange(ref state.ClientManaged, 1);
    }

    public bool TryBeginDelegatedRelay(string turnId)
    {
        if (string.IsNullOrWhiteSpace(turnId))
        {
            return false;
        }

        var state = _turns.GetOrAdd(turnId, static _ => new TurnState());
        return Volatile.Read(ref state.ClientManaged) == 0
            && Interlocked.CompareExchange(
                ref state.DelegatedRelayStarted,
                1,
                0) == 0;
    }

    public bool RecordResponse(string turnId, string response)
    {
        if (string.IsNullOrWhiteSpace(turnId)
            || string.IsNullOrWhiteSpace(response))
        {
            return false;
        }

        var state = _turns.GetOrAdd(turnId, static _ => new TurnState());
        return state.Response.TrySetResult(response);
    }

    public void MarkCompleted(string turnId)
    {
        if (string.IsNullOrWhiteSpace(turnId))
        {
            return;
        }

        var state = _turns.GetOrAdd(turnId, static _ => new TurnState());
        state.Completed.TrySetResult();
    }

    public void Forget(string turnId)
    {
        if (string.IsNullOrWhiteSpace(turnId))
        {
            return;
        }

        if (_turns.TryRemove(turnId, out var state))
        {
            state.Response.TrySetCanceled();
            state.Completed.TrySetCanceled();
        }
    }

    public async Task<string?> WaitForResponseAsync(
        string turnId,
        TimeSpan responseGracePeriod,
        CancellationToken cancellationToken)
    {
        var state = _turns.GetOrAdd(turnId, static _ => new TurnState());
        try
        {
            await state.Completed.Task.WaitAsync(cancellationToken);
            return await state.Response.Task.WaitAsync(
                responseGracePeriod,
                cancellationToken);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            _turns.TryRemove(turnId, out _);
        }
    }

    public void Reset()
    {
        foreach (var state in _turns.Values)
        {
            state.Response.TrySetCanceled();
            state.Completed.TrySetCanceled();
        }

        _turns.Clear();
    }
}
