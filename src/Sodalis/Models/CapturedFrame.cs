using System.Drawing;

namespace Sodalis.Models;

public sealed record CapturedFrame(
    Bitmap Bitmap,
    DateTimeOffset CapturedAt,
    nint WindowHandle,
    string WindowTitle,
    string Backend) : IDisposable
{
    public void Dispose() => Bitmap.Dispose();
}

public sealed record StoredFrame(
    string Path,
    DateTimeOffset CapturedAt,
    string WindowTitle,
    string Backend,
    int Width,
    int Height,
    double SceneConfidence,
    bool IsBlack,
    string Trigger);

public sealed record VisualStatus(
    bool GameFound,
    bool Paused,
    string? WindowTitle,
    string? CaptureBackend,
    DateTimeOffset? LastAnalyzedAt,
    DateTimeOffset? LastSelectedAt,
    bool LastFrameBlack,
    bool LastFrameStale,
    double LastSceneConfidence,
    string? LastError);
