using System.Runtime.InteropServices;
using System.Drawing;
using Sodalis.Analysis;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Models;
using Sodalis.Storage;

namespace Sodalis.Capture;

public sealed class CaptureCoordinator : IAsyncDisposable
{
    private readonly AppSettings _settings;
    private readonly GameWindowLocator _windowLocator;
    private readonly IGameCapture? _primaryCapture;
    private readonly IGameCapture _fallbackCapture;
    private readonly SceneAnalyzer _analyzer;
    private readonly FrameStore _frameStore;
    private readonly AppLog _log;
    private readonly SemaphoreSlim _captureGate = new(1, 1);
    private readonly object _stateGate = new();

    private SceneFingerprint? _lastSelectedFingerprint;
    private string? _lastLoggedWarning;
    private DateTimeOffset _lastLoggedWarningAt;
    private VisualStatus _status = new(
        false,
        false,
        null,
        null,
        null,
        null,
        false,
        true,
        0,
        null);

    public CaptureCoordinator(
        AppSettings settings,
        GameWindowLocator windowLocator,
        IGameCapture? primaryCapture,
        IGameCapture fallbackCapture,
        SceneAnalyzer analyzer,
        FrameStore frameStore,
        AppLog log)
    {
        _settings = settings;
        _windowLocator = windowLocator;
        _primaryCapture = primaryCapture;
        _fallbackCapture = fallbackCapture;
        _analyzer = analyzer;
        _frameStore = frameStore;
        _log = log;
    }

    public VisualStatus GetStatus()
    {
        lock (_stateGate)
        {
            var stale = _status.LastAnalyzedAt is null
                || DateTimeOffset.UtcNow - _status.LastAnalyzedAt > TimeSpan.FromSeconds(5);
            return _status with { LastFrameStale = stale };
        }
    }

    public DeliveredVisualEvidence? PreserveDeliveredFrame(
        StoredFrame frame,
        string sessionId,
        string turnId,
        string kind) =>
        _frameStore.PreserveDelivered(frame, sessionId, turnId, kind);

    public SceneComparison CompareStoredFrames(
        StoredFrame current,
        StoredFrame reference)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(reference);
        using var currentBitmap = new Bitmap(current.Path);
        using var referenceBitmap = new Bitmap(reference.Path);
        var currentFingerprint = _analyzer.CreateFingerprint(
            currentBitmap,
            current.CapturedAt);
        var referenceFingerprint = _analyzer.CreateFingerprint(
            referenceBitmap,
            reference.CapturedAt);
        return _analyzer.Compare(currentFingerprint, referenceFingerprint);
    }

    public async Task<StoredFrame> CaptureNowAsync(
        string trigger,
        CancellationToken cancellationToken = default)
    {
        await _captureGate.WaitAsync(cancellationToken);
        try
        {
            return await CaptureAndSelectAsync(trigger, cancellationToken);
        }
        finally
        {
            _captureGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Task.CompletedTask;
        _primaryCapture?.Dispose();
        _fallbackCapture.Dispose();
        _captureGate.Dispose();
    }

    private async Task<StoredFrame> CaptureAndSelectAsync(
        string trigger,
        CancellationToken cancellationToken)
    {
        var window = _windowLocator.Find()
            ?? throw new GameCaptureException("Outer Wilds window not found.");
        using var capture = await CaptureWithFallbackAsync(window, cancellationToken);
        var fingerprint = _analyzer.CreateFingerprint(capture.Bitmap, capture.CapturedAt);
        var comparison = _analyzer.Compare(fingerprint, _lastSelectedFingerprint);
        return SelectFrame(capture, fingerprint, comparison, trigger);
    }

    private StoredFrame SelectFrame(
        CapturedFrame capture,
        SceneFingerprint fingerprint,
        SceneComparison comparison,
        string trigger)
    {
        var stored = _frameStore.Save(
            capture,
            comparison.Difference,
            comparison.IsBlack,
            trigger);
        _lastSelectedFingerprint = fingerprint;

        lock (_stateGate)
        {
            _status = _status with
            {
                GameFound = true,
                WindowTitle = capture.WindowTitle,
                CaptureBackend = capture.Backend,
                LastAnalyzedAt = capture.CapturedAt,
                LastSelectedAt = capture.CapturedAt,
                LastFrameBlack = comparison.IsBlack,
                LastFrameStale = false,
                LastSceneConfidence = comparison.Difference,
                LastError = null,
            };
        }

        _log.Info(
            $"Selected {Path.GetFileName(stored.Path)} ({trigger}, confidence {stored.SceneConfidence:F3}, {stored.Backend}).");
        return stored;
    }

    private async Task<CapturedFrame> CaptureWithFallbackAsync(
        GameWindow window,
        CancellationToken cancellationToken)
    {
        if (!GameWindowLocator.IsConfiguredGameProcess(
                window.ProcessName,
                _settings.GameProcessNames))
        {
            throw new GameCaptureException(
                $"Refusing to capture window '{window.Title}' from unexpected process "
                + $"'{window.ProcessName}'.");
        }

        if (_primaryCapture is not null)
        {
            if (window.IsMinimized)
            {
                throw new GameCaptureException(
                    "Outer Wilds is minimized; capture is waiting for the window to return.");
            }

            try
            {
                var primary = await _primaryCapture.CaptureAsync(
                    window,
                    cancellationToken);
                return VisualFrameCropper.Apply(primary, _settings);
            }
            catch (Exception exception) when (
                exception is GameCaptureException
                or COMException
                or InvalidOperationException)
            {
                LogWarningThrottled(
                    $"Primary capture failed; using desktop fallback: {exception.Message}");
            }
        }

        var fallback = await _fallbackCapture.CaptureAsync(
            window,
            cancellationToken);
        return VisualFrameCropper.Apply(fallback, _settings);
    }

    private void LogWarningThrottled(string message)
    {
        var now = DateTimeOffset.UtcNow;
        if (string.Equals(message, _lastLoggedWarning, StringComparison.Ordinal)
            && now - _lastLoggedWarningAt < TimeSpan.FromSeconds(15))
        {
            return;
        }

        _lastLoggedWarning = message;
        _lastLoggedWarningAt = now;
        _log.Warning(message);
    }
}
