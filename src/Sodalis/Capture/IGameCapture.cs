using Sodalis.Models;

namespace Sodalis.Capture;

public interface IGameCapture : IDisposable
{
    string Name { get; }

    Task<CapturedFrame> CaptureAsync(
        GameWindow window,
        CancellationToken cancellationToken = default);
}

public sealed record GameWindow(
    nint Handle,
    uint ProcessId,
    string ProcessName,
    string Title,
    bool IsMinimized,
    bool IsVisible);

public sealed class GameCaptureException : Exception
{
    public GameCaptureException(string message)
        : base(message)
    {
    }

    public GameCaptureException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
