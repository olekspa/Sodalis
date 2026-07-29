#nullable disable

using OuterWildsTelemetry.State;

namespace OuterWildsTelemetry.Events;

internal interface IWorldEventTracker : IDisposable
{
    string Name { get; }

    void Initialize();

    void Update(GameStateSnapshot current);
}
