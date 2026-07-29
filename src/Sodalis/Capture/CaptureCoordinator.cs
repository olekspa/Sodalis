using System.Threading.Channels;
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
    private readonly Channel<StoredFrame> _events;
    private readonly SemaphoreSlim _captureGate = new(1, 1);
    private readonly SemaphoreSlim _eventWaitGate = new(1, 1);
    private readonly object _stateGate = new();
    private readonly CancellationTokenSource _shutdown = new();

    private Task? _loop;
    private SceneFingerprint? _previousFingerprint;
    private SceneFingerprint? _lastSelectedFingerprint;
    private DateTimeOffset? _stableSince;
    private StoredFrame? _latest;
    private StoredFrame? _pinned;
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
        _events = Channel.CreateBounded<StoredFrame>(
            new BoundedChannelOptions(1)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = false,
                SingleWriter = false,
            });
    }

    public bool IsRunning => _loop is not null;

    public bool IsPaused
    {
        get
        {
            lock (_stateGate)
            {
                return _status.Paused;
            }
        }
    }

    public void Start()
    {
        if (_loop is not null)
        {
            return;
        }

        _loop = Task.Run(() => RunLoopAsync(_shutdown.Token));
        _log.Info("Capture watcher started.");
    }

    public void SetPaused(bool paused)
    {
        lock (_stateGate)
        {
            _status = _status with { Paused = paused };
        }

        _log.Info(paused ? "Capture watcher paused." : "Capture watcher resumed.");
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

    public StoredFrame? GetLatest()
    {
        lock (_stateGate)
        {
            return _latest ?? _frameStore.GetLatest();
        }
    }

    public StoredFrame? TakePinned()
    {
        lock (_stateGate)
        {
            var pinned = _pinned;
            _pinned = null;
            return pinned;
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
            return await CaptureAndSelectAsync(trigger, notifyEvent: false, cancellationToken);
        }
        finally
        {
            _captureGate.Release();
        }
    }

    public async Task<StoredFrame> MarkVisualEventAsync(
        string trigger,
        CancellationToken cancellationToken = default)
    {
        await _captureGate.WaitAsync(cancellationToken);
        try
        {
            var frame = await CaptureAndSelectAsync(trigger, notifyEvent: true, cancellationToken);
            lock (_stateGate)
            {
                _pinned = frame;
            }

            return frame;
        }
        finally
        {
            _captureGate.Release();
        }
    }

    public async Task<StoredFrame?> WaitForVisualEventAsync(
        TimeSpan timeout,
        double minimumConfidence,
        CancellationToken cancellationToken = default)
    {
        if (!await _eventWaitGate.WaitAsync(0, cancellationToken))
        {
            throw new InvalidOperationException("Only one await_visual_event call may be active.");
        }

        try
        {
            while (_events.Reader.TryRead(out _))
            {
                // A waiter should receive only events that happen after it starts waiting.
            }

            _log.Info(
                $"Visual heartbeat armed for {timeout.TotalSeconds:F0} seconds "
                + $"(minimum confidence {minimumConfidence:F2}).");
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            while (await _events.Reader.WaitToReadAsync(timeoutSource.Token))
            {
                if (_events.Reader.TryRead(out var frame)
                    && frame.SceneConfidence >= minimumConfidence)
                {
                    _log.Info(
                        $"Visual heartbeat completed early for scene change "
                        + $"(confidence {frame.SceneConfidence:F3}).");
                    return frame;
                }
            }

            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _log.Info(
                $"Visual heartbeat interval elapsed after {timeout.TotalSeconds:F0} seconds; "
                + "capturing a fresh heartbeat frame.");
            return await CaptureNowAsync("heartbeat", cancellationToken);
        }
        finally
        {
            _eventWaitGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        if (_loop is not null)
        {
            try
            {
                await _loop;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _events.Writer.TryComplete();
        _primaryCapture?.Dispose();
        _fallbackCapture.Dispose();
        _captureGate.Dispose();
        _eventWaitGate.Dispose();
        _shutdown.Dispose();
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        var delay = TimeSpan.FromSeconds(1d / _settings.AnalysisFramesPerSecond);
        using var timer = new PeriodicTimer(delay);

        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            if (IsPaused)
            {
                continue;
            }

            if (!await _captureGate.WaitAsync(0, cancellationToken))
            {
                continue;
            }

            try
            {
                await AnalyzeNextFrameAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                UpdateError(exception.Message);
                LogWarningThrottled($"Capture analysis failed: {exception.Message}");
            }
            finally
            {
                _captureGate.Release();
            }
        }
    }

    private async Task AnalyzeNextFrameAsync(CancellationToken cancellationToken)
    {
        var window = _windowLocator.Find();
        if (window is null)
        {
            lock (_stateGate)
            {
                _status = _status with
                {
                    GameFound = false,
                    WindowTitle = null,
                    LastError = "Outer Wilds window not found.",
                };
            }

            return;
        }

        lock (_stateGate)
        {
            _status = _status with
            {
                GameFound = true,
                WindowTitle = window.Title,
            };
        }

        using var capture = await CaptureWithFallbackAsync(window, cancellationToken);
        var fingerprint = _analyzer.CreateFingerprint(capture.Bitmap, capture.CapturedAt);
        var previousComparison = _analyzer.Compare(fingerprint, _previousFingerprint);
        var selectedComparison = _analyzer.Compare(fingerprint, _lastSelectedFingerprint);

        if (previousComparison.PixelDifference <= 0.06
            && previousComparison.ColorDifference <= 0.10)
        {
            _stableSince ??= capture.CapturedAt;
        }
        else
        {
            _stableSince = null;
        }

        var stableFor = _stableSince is null
            ? TimeSpan.Zero
            : capture.CapturedAt - _stableSince.Value;
        var lastSelectedAt = _latest?.CapturedAt;
        var baselineDue = lastSelectedAt is null
            || capture.CapturedAt - lastSelectedAt >= TimeSpan.FromSeconds(_settings.BaselineCaptureSeconds);
        var cooldownElapsed = lastSelectedAt is null
            || capture.CapturedAt - lastSelectedAt >= TimeSpan.FromSeconds(_settings.AutomaticCooldownSeconds);
        var highConfidenceChange = selectedComparison.Difference >= _settings.MinimumSceneConfidence;
        var notDuplicate = selectedComparison.Difference >= _settings.DuplicateThreshold;
        var stable = stableFor >= TimeSpan.FromMilliseconds(_settings.StableSceneMilliseconds);

        lock (_stateGate)
        {
            _status = _status with
            {
                GameFound = true,
                WindowTitle = window.Title,
                CaptureBackend = capture.Backend,
                LastAnalyzedAt = capture.CapturedAt,
                LastFrameBlack = selectedComparison.IsBlack,
                LastFrameStale = false,
                LastSceneConfidence = selectedComparison.Difference,
                LastError = null,
            };
        }

        if (!selectedComparison.IsBlack
            && stable
            && notDuplicate
            && ((highConfidenceChange && cooldownElapsed) || baselineDue))
        {
            var trigger = highConfidenceChange ? "scene-change" : "baseline";
            SelectFrame(capture, fingerprint, selectedComparison, trigger, notifyEvent: highConfidenceChange);
        }

        _previousFingerprint = fingerprint;
    }

    private async Task<StoredFrame> CaptureAndSelectAsync(
        string trigger,
        bool notifyEvent,
        CancellationToken cancellationToken)
    {
        var window = _windowLocator.Find()
            ?? throw new GameCaptureException("Outer Wilds window not found.");
        using var capture = await CaptureWithFallbackAsync(window, cancellationToken);
        var fingerprint = _analyzer.CreateFingerprint(capture.Bitmap, capture.CapturedAt);
        var comparison = _analyzer.Compare(fingerprint, _lastSelectedFingerprint);
        return SelectFrame(capture, fingerprint, comparison, trigger, notifyEvent);
    }

    private StoredFrame SelectFrame(
        CapturedFrame capture,
        SceneFingerprint fingerprint,
        SceneComparison comparison,
        string trigger,
        bool notifyEvent)
    {
        var stored = _frameStore.Save(
            capture,
            comparison.Difference,
            comparison.IsBlack,
            trigger);
        _lastSelectedFingerprint = fingerprint;
        _previousFingerprint = fingerprint;
        _stableSince = capture.CapturedAt;

        lock (_stateGate)
        {
            _latest = stored;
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

        if (notifyEvent)
        {
            _events.Writer.TryWrite(stored);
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

    private void UpdateError(string error)
    {
        lock (_stateGate)
        {
            _status = _status with { LastError = error };
        }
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
