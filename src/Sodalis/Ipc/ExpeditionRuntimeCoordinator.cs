using Sodalis.Audio;
using Sodalis.Capture;
using Sodalis.Codex;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Models;
using Sodalis.Telemetry;

namespace Sodalis.Ipc;

public sealed class ExpeditionRuntimeCoordinator
{
    private readonly AppSettings _settings;
    private readonly GameWindowController _gameWindowController;
    private readonly NativeVoicePulseService _nativeVoicePulse;
    private readonly SodalisOwnedVoiceService _ownedVoice;
    private readonly OuterWildsTelemetryClient _telemetry;
    private readonly AppLog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _startupStateGate = new();
    private CancellationTokenSource? _startupCancellation;
    private int _expeditionActive;

    public ExpeditionRuntimeCoordinator(
        AppSettings settings,
        GameWindowController gameWindowController,
        NativeVoicePulseService nativeVoicePulse,
        SodalisOwnedVoiceService ownedVoice,
        OuterWildsTelemetryClient telemetry,
        AppLog log)
    {
        _settings = settings;
        _gameWindowController = gameWindowController;
        _nativeVoicePulse = nativeVoicePulse;
        _ownedVoice = ownedVoice;
        _telemetry = telemetry;
        _log = log;
        _ownedVoice.UnexpectedlyStopped += OnOwnedVoiceUnexpectedlyStopped;
    }

    public async Task<ExpeditionLaunchStatus> StartAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        using var startupCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_startupStateGate)
        {
            _startupCancellation = startupCancellation;
        }

        try
        {
            var startupToken = startupCancellation.Token;
            _log.Info("Expedition startup: preparing Outer Wilds.");
            var game = await _gameWindowController.EnsureRunningAndVisibleAsync(
                launchIfMissing: true,
                startupToken);
            if (!game.WindowReady)
            {
                Interlocked.Exchange(ref _expeditionActive, 0);
                return new ExpeditionLaunchStatus(
                    false,
                    game.StartedProcess,
                    false,
                    game.Foreground,
                    _settings.TelemetryEnabled,
                    false,
                    null,
                    false,
                    false,
                    null,
                    game.Message);
            }

            Interlocked.Exchange(ref _expeditionActive, 1);
            _log.Info(
                "Expedition startup: Outer Wilds is ready; resolving telemetry "
                + "and the active player profile before owned Voice starts.");
            var telemetry = await WaitForTelemetryAsync(startupToken);
            var priorVoice = _ownedVoice.GetStatus();
            if (_nativeVoicePulse.GetStatus().Running)
            {
                await _nativeVoicePulse.StopAsync();
            }

            try
            {
                // The coordinator already proved that the game window is ready.
                // Repeating the full game startup wait here can strand the command
                // behind a transient window transition and prevent stop from
                // acquiring the lifecycle gate.
                await _ownedVoice.StartAsync(
                    ensureGameWindow: false,
                    startupToken);
            }
            catch
            {
                TryStartNativeFallback();
                throw;
            }

            var voice = _ownedVoice.GetStatus();
            var ok = voice.Running;
            if (!ok)
            {
                TryStartNativeFallback();
            }

            var message = ok
                ? voice.LastVisualTurnAt is not null
                    ? BuildReadyMessage(
                        telemetry,
                        "Outer Wilds, the camera feed, and Sodalis-owned Voice are ready; Sol's grounded greeting has started.")
                    : BuildReadyMessage(
                        telemetry,
                        "Outer Wilds is foregrounded and Sodalis-owned Voice is active; the initial visual greeting will retry automatically.")
                : voice.LastError
                    ?? "Sodalis-owned Voice did not become active.";
            return new ExpeditionLaunchStatus(
                ok,
                game.StartedProcess,
                game.WindowReady,
                game.Foreground,
                _settings.TelemetryEnabled,
                telemetry.Ready,
                telemetry.Transport,
                voice.Running,
                !priorVoice.Running && voice.Running,
                voice.ThreadId,
                message);
        }
        finally
        {
            lock (_startupStateGate)
            {
                if (ReferenceEquals(
                        _startupCancellation,
                        startupCancellation))
                {
                    _startupCancellation = null;
                }
            }

            _gate.Release();
        }
    }

    public bool IsOwnedVoiceRunning => _ownedVoice.GetStatus().Running;

    public async Task StopOwnedVoiceAsync(
        bool startNativeFallback = true,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await _ownedVoice.StopAsync();
            if (startNativeFallback)
            {
                TryStartNativeFallback();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ExpeditionStopStatus> StopExpeditionAsync(
        CancellationToken cancellationToken = default)
    {
        CancelActiveStartup();
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Interlocked.Exchange(ref _expeditionActive, 0);
            var ownedVoiceStopped = false;
            var nativeVoiceStopped = false;
            var errors = new List<string>();
            try
            {
                await _ownedVoice.StopAsync();
                ownedVoiceStopped = true;
            }
            catch (Exception exception)
            {
                errors.Add($"owned Voice: {exception.Message}");
                _log.Warning($"Could not stop owned Voice cleanly: {exception.Message}");
            }

            try
            {
                await _nativeVoicePulse.StopAsync();
                nativeVoiceStopped = true;
            }
            catch (Exception exception)
            {
                errors.Add($"native pulse: {exception.Message}");
                _log.Warning($"Could not stop native Voice pulse cleanly: {exception.Message}");
            }

            GameStopStatus game;
            try
            {
                game = await _gameWindowController.StopGameAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                errors.Add($"Outer Wilds: {exception.Message}");
                _log.Warning($"Could not close Outer Wilds cleanly: {exception.Message}");
                game = new GameStopStatus(
                    true,
                    false,
                    false,
                    null,
                    false,
                    false,
                    exception.Message);
            }

            var ok = ownedVoiceStopped
                && nativeVoiceStopped
                && game.Closed
                && game.LauncherClosed;
            var message = errors.Count == 0
                ? "Outer Wilds, the configured OWML launcher, Sol's Voice session, "
                    + "expedition audio, visual capture, telemetry, and the Sodalis "
                    + "tray are shutting down."
                : "The expedition shutdown encountered: " + string.Join("; ", errors);
            return new ExpeditionStopStatus(
                ok,
                ownedVoiceStopped,
                nativeVoiceStopped,
                game.WasRunning,
                game.Closed,
                game.ForceClosed,
                game.LauncherWasRunning,
                game.LauncherClosed,
                message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void CancelActiveStartup()
    {
        CancellationTokenSource? startup;
        lock (_startupStateGate)
        {
            startup = _startupCancellation;
        }

        if (startup is null)
        {
            return;
        }

        try
        {
            startup.Cancel();
            _log.Info(
                "Expedition shutdown interrupted an in-progress startup.");
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task<TelemetryLaunchStatus> WaitForTelemetryAsync(
        CancellationToken cancellationToken)
    {
        if (!_settings.TelemetryEnabled)
        {
            return new TelemetryLaunchStatus(false, false, null);
        }

        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(12);
        do
        {
            var status = _telemetry.GetTelemetryStatus();
            if (status.IsFresh(
                    TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds))
                && _telemetry.GetCurrentPlayerProgress() is
                {
                    SaveLoaded: true,
                    ProfileKey.Length: > 0,
                })
            {
                return new TelemetryLaunchStatus(true, true, status.Transport);
            }

            await Task.Delay(200, cancellationToken);
        }
        while (DateTimeOffset.UtcNow < deadline);

        var final = _telemetry.GetTelemetryStatus();
        var progressReady = _telemetry.GetCurrentPlayerProgress() is
        {
            SaveLoaded: true,
            ProfileKey.Length: > 0,
        };
        return new TelemetryLaunchStatus(
            final.IsFresh(
                TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds)),
            progressReady,
            final.Transport);
    }

    private string BuildReadyMessage(
        TelemetryLaunchStatus telemetry,
        string readyMessage)
    {
        if (!_settings.TelemetryEnabled)
        {
            return readyMessage;
        }

        return telemetry.Ready
            ? $"{readyMessage} Objective game-state telemetry is live over "
                + $"{telemetry.Transport ?? "the local transport"}"
                + (telemetry.ProgressReady
                    ? ", and this profile's saved discoveries are synchronized."
                    : "; saved progress is still loading and will synchronize automatically.")
            : $"{readyMessage} Telemetry has not produced a fresh snapshot yet; "
                + "Sol will use visual grounding until it reconnects automatically.";
    }

    private sealed record TelemetryLaunchStatus(
        bool Ready,
        bool ProgressReady,
        string? Transport);

    public Task NotifyVisualFrameAsync(
        StoredFrame frame,
        CancellationToken cancellationToken = default) =>
        _ownedVoice.NotifyVisualFrameAsync(frame, cancellationToken);

    public Task NotifyVisualUnavailableAsync(
        string reason,
        CancellationToken cancellationToken = default) =>
        _ownedVoice.NotifyVisualUnavailableAsync(reason, cancellationToken);

    private void TryStartNativeFallback()
    {
        if (!_settings.NativeVoicePulseEnabled
            || _nativeVoicePulse.GetStatus().Running)
        {
            return;
        }

        try
        {
            _nativeVoicePulse.RefreshSupportStatus();
            if (_nativeVoicePulse.GetStatus().Supported)
            {
                _nativeVoicePulse.Start();
            }
        }
        catch (Exception exception)
        {
            _log.Warning(
                $"Could not restore the native Voice fallback: {exception.Message}");
        }
    }

    private void OnOwnedVoiceUnexpectedlyStopped(
        object? sender,
        OwnedVoiceUnexpectedlyStoppedEventArgs eventArgs)
    {
        _ = RestoreNativeFallbackAfterUnexpectedStopAsync(eventArgs.Message);
    }

    private async Task RestoreNativeFallbackAfterUnexpectedStopAsync(
        string reason)
    {
        await _gate.WaitAsync();
        try
        {
            if (Volatile.Read(ref _expeditionActive) == 0)
            {
                return;
            }

            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt));
                    if (Volatile.Read(ref _expeditionActive) == 0)
                    {
                        return;
                    }

                    await _ownedVoice.StartAsync();
                    if (_ownedVoice.GetStatus().Running)
                    {
                        if (_nativeVoicePulse.GetStatus().Running)
                        {
                            await _nativeVoicePulse.StopAsync();
                        }

                        _log.Info(
                            "Sodalis-owned Voice recovered automatically after "
                            + $"an unexpected realtime disconnect (attempt {attempt}).");
                        return;
                    }
                }
                catch (Exception exception)
                {
                    _log.Warning(
                        $"Sodalis-owned Voice recovery attempt {attempt} failed: "
                        + exception.Message);
                }
            }

            TryStartNativeFallback();
            _log.Warning(
                "Sodalis-owned Voice could not reconnect after two attempts; "
                + "native Voice fallback was restored when available: "
                + reason);
        }
        finally
        {
            _gate.Release();
        }
    }
}
