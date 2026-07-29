using System.Diagnostics;
using System.Runtime.InteropServices;
using Sodalis.Configuration;
using Sodalis.Diagnostics;

namespace Sodalis.Capture;

public sealed record GameLaunchStatus(
    bool WasAlreadyRunning,
    bool StartedProcess,
    bool WindowReady,
    bool Foreground,
    uint? ProcessId,
    string? ExecutablePath,
    string Message);

public sealed record GameStopStatus(
    bool WasRunning,
    bool Closed,
    bool ForceClosed,
    uint? ProcessId,
    bool LauncherWasRunning,
    bool LauncherClosed,
    string Message);

public sealed class GameWindowController
{
    private const int RestoreWindow = 9;
    private const uint NoMove = 0x0002;
    private const uint NoSize = 0x0001;
    private const uint ShowWindowFlag = 0x0040;
    private static readonly nint TopMost = new(-1);
    private static readonly nint NotTopMost = new(-2);

    private readonly AppSettings _settings;
    private readonly GameWindowLocator _locator;
    private readonly AppLog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public GameWindowController(
        AppSettings settings,
        GameWindowLocator locator,
        AppLog log)
    {
        _settings = settings;
        _locator = locator;
        _log = log;
    }

    public async Task<GameLaunchStatus> EnsureRunningAndVisibleAsync(
        bool launchIfMissing = true,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var existingProcess = FindGameProcess();
            var wasAlreadyRunning = existingProcess is not null;
            var startedProcess = false;
            string? executablePath = null;
            if (existingProcess is null)
            {
                if (!launchIfMissing)
                {
                    return new GameLaunchStatus(
                        false,
                        false,
                        false,
                        false,
                        null,
                        null,
                        "Outer Wilds is not running.");
                }

                executablePath = LaunchGame();
                startedProcess = true;
                _log.Info($"Outer Wilds launch requested from '{executablePath}'.");
            }
            else
            {
                executablePath = TryGetExecutablePath(existingProcess);
                existingProcess.Dispose();
            }

            var timeout = TimeSpan.FromSeconds(
                _settings.GameStartupTimeoutSeconds);
            var deadline = DateTimeOffset.UtcNow + timeout;
            GameWindow? window = null;
            while (DateTimeOffset.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                window = _locator.Find();
                if (window is not null)
                {
                    break;
                }

                await Task.Delay(400, cancellationToken);
            }

            if (window is null)
            {
                return new GameLaunchStatus(
                    wasAlreadyRunning,
                    startedProcess,
                    false,
                    false,
                    null,
                    executablePath,
                    $"Outer Wilds did not expose a game window within "
                    + $"{_settings.GameStartupTimeoutSeconds} seconds.");
            }

            var foreground = await RestoreAndForegroundAsync(
                window.Handle,
                cancellationToken);
            var refreshed = _locator.Find();
            var ready = refreshed is { IsMinimized: false, IsVisible: true };
            var message = ready
                ? foreground
                    ? "Outer Wilds is running, restored, and in the foreground."
                    : "Outer Wilds is running and restored; Windows did not confirm foreground focus."
                : "Outer Wilds was found, but its window is still minimized or hidden.";
            return new GameLaunchStatus(
                wasAlreadyRunning,
                startedProcess,
                ready,
                foreground,
                refreshed?.ProcessId ?? window.ProcessId,
                executablePath,
                message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<GameStopStatus> StopGameAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var process = FindGameProcess();
            var gameWasRunning = process is not null;
            var gameClosed = true;
            var gameForceClosed = false;
            uint? processId = null;
            if (process is not null)
            {
                processId = (uint)process.Id;
                var closeRequested = false;
                try
                {
                    closeRequested = process.CloseMainWindow();
                }
                catch (InvalidOperationException)
                {
                }

                if (closeRequested)
                {
                    using var gracefulTimeout =
                        CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    gracefulTimeout.CancelAfter(TimeSpan.FromSeconds(8));
                    try
                    {
                        await process.WaitForExitAsync(gracefulTimeout.Token);
                    }
                    catch (OperationCanceledException) when (
                        !cancellationToken.IsCancellationRequested)
                    {
                        gameForceClosed = true;
                    }
                }
                else
                {
                    gameForceClosed = true;
                }

                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(cancellationToken);
                    gameForceClosed = true;
                }

                gameClosed = process.HasExited;
            }

            var launcher = await StopConfiguredLauncherAsync(cancellationToken);
            var gameMessage = !gameWasRunning
                ? "Outer Wilds was already closed."
                : gameForceClosed
                    ? "Outer Wilds did not close promptly and was force-closed."
                    : "Outer Wilds closed normally.";
            var launcherMessage = !launcher.WasRunning
                ? "The configured OWML launcher was already closed."
                : launcher.ForceClosed
                    ? "The configured OWML launcher was force-closed."
                    : "The configured OWML launcher closed normally.";
            var message = $"{gameMessage} {launcherMessage}";
            _log.Info(message);
            return new GameStopStatus(
                gameWasRunning,
                gameClosed,
                gameForceClosed,
                processId,
                launcher.WasRunning,
                launcher.Closed,
                message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ProcessStopResult> StopConfiguredLauncherAsync(
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_settings.OwmlLauncherPath))
        {
            return new ProcessStopResult(false, true, false);
        }

        var configuredPath = Path.GetFullPath(_settings.OwmlLauncherPath);
        var processName = Path.GetFileNameWithoutExtension(configuredPath);
        var wasRunning = false;
        var forceClosed = false;
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                if (!string.Equals(
                        TryGetExecutablePath(process),
                        configuredPath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                wasRunning = true;
                var closeRequested = false;
                try
                {
                    closeRequested = process.CloseMainWindow();
                }
                catch (InvalidOperationException)
                {
                }

                if (closeRequested)
                {
                    using var gracefulTimeout =
                        CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    gracefulTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                    try
                    {
                        await process.WaitForExitAsync(gracefulTimeout.Token);
                    }
                    catch (OperationCanceledException) when (
                        !cancellationToken.IsCancellationRequested)
                    {
                        forceClosed = true;
                    }
                }
                else
                {
                    forceClosed = true;
                }

                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(cancellationToken);
                    forceClosed = true;
                }
            }
        }

        return new ProcessStopResult(wasRunning, true, forceClosed);
    }

    private string LaunchGame()
    {
        if (_settings.TelemetryEnabled)
        {
            if (string.IsNullOrWhiteSpace(_settings.OwmlLauncherPath)
                || !File.Exists(_settings.OwmlLauncherPath))
            {
                throw new FileNotFoundException(
                    "Telemetry is enabled, but the configured OWML launcher "
                    + $"was not found at '{_settings.OwmlLauncherPath ?? "(not configured)"}'. "
                    + "Refusing to launch an unmodded game session.");
            }

            using var process = Process.Start(
                new ProcessStartInfo
                {
                    FileName = _settings.OwmlLauncherPath,
                    WorkingDirectory = Path.GetDirectoryName(
                        _settings.OwmlLauncherPath),
                    UseShellExecute = true,
                });
            if (process is null)
            {
                throw new InvalidOperationException(
                    "Windows did not start the configured OWML launcher.");
            }

            return _settings.OwmlLauncherPath;
        }

        if (!string.IsNullOrWhiteSpace(_settings.GameExecutablePath)
            && File.Exists(_settings.GameExecutablePath))
        {
            using var process = Process.Start(
                new ProcessStartInfo
                {
                    FileName = _settings.GameExecutablePath,
                    WorkingDirectory = Path.GetDirectoryName(
                        _settings.GameExecutablePath),
                    UseShellExecute = true,
                });
            if (process is null)
            {
                throw new InvalidOperationException(
                    "Windows did not start the configured Outer Wilds executable.");
            }

            return _settings.GameExecutablePath;
        }

        if (!string.IsNullOrWhiteSpace(_settings.GameLaunchUri))
        {
            using var process = Process.Start(
                new ProcessStartInfo
                {
                    FileName = _settings.GameLaunchUri,
                    UseShellExecute = true,
                });
            if (process is null)
            {
                throw new InvalidOperationException(
                    "Windows did not open the configured Outer Wilds launch URI.");
            }

            return _settings.GameLaunchUri;
        }

        throw new FileNotFoundException(
            "Outer Wilds is not running and no valid gameExecutablePath or "
            + "gameLaunchUri is configured.");
    }

    private Process? FindGameProcess()
    {
        foreach (var configured in _settings.GameProcessNames)
        {
            var processName = Path.GetFileNameWithoutExtension(configured);
            foreach (var process in Process.GetProcessesByName(processName))
            {
                try
                {
                    if (!process.HasExited)
                    {
                        return process;
                    }
                }
                catch (InvalidOperationException)
                {
                }

                process.Dispose();
            }
        }

        return null;
    }

    private async Task<bool> RestoreAndForegroundAsync(
        nint handle,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = ShowWindowAsync(handle, RestoreWindow);
            _ = SetWindowPos(
                handle,
                TopMost,
                0,
                0,
                0,
                0,
                NoMove | NoSize | ShowWindowFlag);
            _ = SetWindowPos(
                handle,
                NotTopMost,
                0,
                0,
                0,
                0,
                NoMove | NoSize | ShowWindowFlag);
            _ = SetForegroundWindow(handle);
            if (GetForegroundWindow() == handle && !IsIconic(handle))
            {
                await Task.Delay(350, cancellationToken);
                return true;
            }

            await Task.Delay(200, cancellationToken);
        }

        return GetForegroundWindow() == handle && !IsIconic(handle);
    }

    private static string? TryGetExecutablePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private sealed record ProcessStopResult(
        bool WasRunning,
        bool Closed,
        bool ForceClosed);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindowAsync(nint window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint window,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
