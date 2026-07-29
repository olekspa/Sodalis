namespace Sodalis.Codex;

public sealed class ConversationActivityTracker
{
    private readonly object _gate = new();
    private readonly Queue<DateTimeOffset> _travelerUtterances = new();

    public void RecordTravelerUtterance(DateTimeOffset at)
    {
        lock (_gate)
        {
            _travelerUtterances.Enqueue(at);
            Prune(at, TimeSpan.FromMinutes(5));
        }
    }

    public TimeSpan GetRequiredQuiet(
        DateTimeOffset now,
        TimeSpan baseQuiet,
        TimeSpan activeQuiet,
        TimeSpan activityWindow,
        int activeUtteranceThreshold)
    {
        lock (_gate)
        {
            Prune(now, activityWindow);
            return _travelerUtterances.Count >= activeUtteranceThreshold
                ? activeQuiet
                : baseQuiet;
        }
    }

    public int CountRecent(DateTimeOffset now, TimeSpan activityWindow)
    {
        lock (_gate)
        {
            Prune(now, activityWindow);
            return _travelerUtterances.Count;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _travelerUtterances.Clear();
        }
    }

    private void Prune(DateTimeOffset now, TimeSpan window)
    {
        var cutoff = now - window;
        while (_travelerUtterances.TryPeek(out var timestamp)
            && timestamp < cutoff)
        {
            _travelerUtterances.Dequeue();
        }
    }
}
