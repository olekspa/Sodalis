#nullable disable

using OuterWildsTelemetry.State;

namespace OuterWildsTelemetry.Events;

internal sealed class MajorWorldEventTracker : IWorldEventTracker
{
    private readonly Action<TelemetryEvent> _publish;
    private bool? _endTimesStarted;
    private bool? _supernovaStarted;
    private bool _initialized;

    public MajorWorldEventTracker(Action<TelemetryEvent> publish)
    {
        _publish = publish;
    }

    public string Name => "Core major world events";

    public void Initialize()
    {
        _endTimesStarted = null;
        _supernovaStarted = null;
        _initialized = false;
    }

    public void Update(GameStateSnapshot current)
    {
        if (!_initialized)
        {
            _endTimesStarted = current.Loop.EndTimesStarted;
            _supernovaStarted = current.Loop.SupernovaStarted;
            _initialized = true;
            return;
        }

        if (_endTimesStarted != current.Loop.EndTimesStarted
            && current.Loop.EndTimesStarted == true)
        {
            _publish(Create(current, "END_TIMES_STARTED"));
        }

        if (_supernovaStarted != current.Loop.SupernovaStarted
            && current.Loop.SupernovaStarted == true)
        {
            _publish(Create(current, "SUPERNOVA_STARTED"));
        }

        _endTimesStarted = current.Loop.EndTimesStarted;
        _supernovaStarted = current.Loop.SupernovaStarted;
    }

    public void Dispose()
    {
    }

    private static TelemetryEvent Create(
        GameStateSnapshot snapshot,
        string eventName)
    {
        var result = new TelemetryEvent
        {
            Type = "MAJOR_WORLD_EVENT",
            Sequence = snapshot.Sequence,
            TimestampUtc = snapshot.TimestampUtc,
            LoopElapsedSeconds = snapshot.LoopElapsedSeconds,
        };
        result.Data["event"] = eventName;
        return result;
    }
}
