using System.Diagnostics;
using System.Drawing;
using Sodalis.Audio;
using Sodalis.Capture;
using Sodalis.Codex;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Ipc;
using Sodalis.Telemetry;

namespace Sodalis.Tray;

public sealed class SodalisApplicationContext : ApplicationContext
{
    private readonly AppPaths _paths;
    private readonly CaptureCoordinator _coordinator;
    private readonly CompanionPipeServer _pipeServer;
    private readonly NativeVoicePulseService _nativeVoicePulse;
    private readonly SodalisOwnedVoiceService _ownedVoice;
    private readonly ExpeditionRuntimeCoordinator _expeditionRuntime;
    private readonly OuterWildsTelemetryClient _telemetry;
    private readonly AppLog _log;
    private readonly bool _telemetryOnlyVisualMode;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _voicePulseItem;
    private readonly ToolStripMenuItem _testVoicePulseItem;
    private readonly ToolStripMenuItem _ownedVoiceItem;
    private readonly ToolStripMenuItem _pushOwnedTelemetryItem;
    private readonly GlobalHotkeyWindow? _hotkey;
    private bool _disposed;

    public SodalisApplicationContext(
        AppPaths paths,
        CaptureCoordinator coordinator,
        CompanionPipeServer pipeServer,
        NativeVoicePulseService nativeVoicePulse,
        SodalisOwnedVoiceService ownedVoice,
        ExpeditionRuntimeCoordinator expeditionRuntime,
        OuterWildsTelemetryClient telemetry,
        AppLog log,
        bool background,
        bool startNativeVoicePulse,
        bool telemetryOnlyVisualMode)
    {
        _paths = paths;
        _coordinator = coordinator;
        _pipeServer = pipeServer;
        _nativeVoicePulse = nativeVoicePulse;
        _ownedVoice = ownedVoice;
        _expeditionRuntime = expeditionRuntime;
        _telemetry = telemetry;
        _log = log;
        _telemetryOnlyVisualMode = telemetryOnlyVisualMode;
        _pipeServer.ShutdownRequested += OnShutdownRequested;

        var menu = new ContextMenuStrip();
        var statusItem = menu.Items.Add("Visual status");
        statusItem.Click += (_, _) => ShowStatus();
        var captureItem = menu.Items.Add("Capture now (Ctrl+Shift+F9)");
        captureItem.Click += async (_, _) => await CaptureNowAsync("tray-menu");
        captureItem.Enabled = !telemetryOnlyVisualMode;
        _pauseItem = new ToolStripMenuItem("Pause watcher");
        _pauseItem.Click += (_, _) => TogglePause();
        _pauseItem.Enabled = !telemetryOnlyVisualMode;
        menu.Items.Add(_pauseItem);
        var folderItem = menu.Items.Add("Open screenshot folder");
        folderItem.Click += (_, _) => OpenFrameFolder();
        menu.Items.Add(new ToolStripSeparator());
        _voicePulseItem = new ToolStripMenuItem("Start native Voice pulse");
        _voicePulseItem.Click += async (_, _) => await ToggleNativeVoicePulseAsync();
        menu.Items.Add(_voicePulseItem);
        _testVoicePulseItem = new ToolStripMenuItem("Test native Voice pulse now");
        _testVoicePulseItem.Click += async (_, _) => await TestNativeVoicePulseAsync();
        menu.Items.Add(_testVoicePulseItem);
        _ownedVoiceItem = new ToolStripMenuItem("Start Sodalis-owned Voice");
        _ownedVoiceItem.Click += async (_, _) => await ToggleOwnedVoiceAsync();
        menu.Items.Add(_ownedVoiceItem);
        _pushOwnedTelemetryItem =
            new ToolStripMenuItem("Push telemetry turn to owned Voice now");
        _pushOwnedTelemetryItem.Click +=
            async (_, _) => await PushOwnedTelemetryTurnAsync();
        menu.Items.Add(_pushOwnedTelemetryItem);
        menu.Items.Add(new ToolStripSeparator());
        var resetProfileItem = menu.Items.Add("Reset companion data for current profile...");
        resetProfileItem.Click += async (_, _) => await ResetCurrentProfileDataAsync();
        menu.Items.Add(new ToolStripSeparator());
        var exitItem = menu.Items.Add("Exit Sodalis");
        exitItem.Click += (_, _) => ExitThread();

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Information,
            Text = "Sodalis — Outer Wilds visual companion",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => ShowStatus();

        try
        {
            if (!telemetryOnlyVisualMode)
            {
                _hotkey = new GlobalHotkeyWindow();
                _hotkey.Pressed +=
                    async (_, _) => await CaptureNowAsync("manual-hotkey");
            }
        }
        catch (InvalidOperationException exception)
        {
            _log.Warning(exception.Message);
        }

        if (!telemetryOnlyVisualMode)
        {
            _coordinator.Start();
        }
        else
        {
            _log.Info(
                "Passive screenshot watcher disabled; live telemetry owns "
                + "ordinary game-state awareness and screenshots are captured "
                + "only for investigate turns.");
        }

        _pipeServer.Start();
        if (startNativeVoicePulse && !telemetryOnlyVisualMode)
        {
            try
            {
                _nativeVoicePulse.Start();
            }
            catch (Exception exception)
            {
                _log.Warning($"Native Voice pulse did not start: {exception.Message}");
            }
        }

        RefreshNativeVoicePulseMenu();
        RefreshOwnedVoiceMenu();
        if (!background)
        {
            _notifyIcon.ShowBalloonTip(
                4000,
                "Sodalis is listening",
                "Start Outer Wilds in borderless mode. Ctrl+Shift+F9 marks the current view.",
                ToolTipIcon.Info);
        }

        _ = ReleaseUpdateChecker.CheckAndNotifyAsync(
            AppSettings.Load(_paths.SettingsFile),
            _log);
    }

    protected override void ExitThreadCore()
    {
        if (!_disposed)
        {
            _disposed = true;
            _pipeServer.ShutdownRequested -= OnShutdownRequested;
            _notifyIcon.Visible = false;
            _hotkey?.Dispose();
            _ownedVoice.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _telemetry.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _nativeVoicePulse.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _pipeServer.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _coordinator.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _notifyIcon.Dispose();
        }

        base.ExitThreadCore();
    }

    private void OnShutdownRequested(object? sender, EventArgs eventArgs)
    {
        if (_disposed)
        {
            return;
        }

        Application.Exit();
    }

    private async Task ResetCurrentProfileDataAsync()
    {
        if (!_paths.HasActiveProfile)
        {
            MessageBox.Show(
                "Start or resume an Outer Wilds profile before resetting its companion data.",
                "No active profile",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var confirmation = MessageBox.Show(
            "Reset Sol's journal, companion memories, and cached progress for the current "
                + "Outer Wilds profile?\n\nThe game save will not be changed. A timestamped "
                + "backup will be kept.",
            "Reset current profile companion data",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (confirmation != DialogResult.Yes)
        {
            return;
        }

        try
        {
            if (_ownedVoice.GetStatus().Running)
            {
                await _ownedVoice.StopAsync();
            }

            var backup = _paths.ArchiveAndResetActiveProfileData();
            _notifyIcon.ShowBalloonTip(
                5000,
                "Current profile reset",
                $"Sol's data was reset. Backup retained in {backup}.",
                ToolTipIcon.Info);
        }
        catch (Exception exception)
        {
            _log.Warning($"Current-profile reset failed: {exception.Message}");
            MessageBox.Show(
                exception.Message,
                "Profile reset failed",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private async Task CaptureNowAsync(string trigger)
    {
        try
        {
            var frame = await _coordinator.MarkVisualEventAsync(trigger);
            _notifyIcon.ShowBalloonTip(
                2200,
                "Visual event marked",
                $"{frame.Width}×{frame.Height} frame ready for Sol.",
                ToolTipIcon.Info);
        }
        catch (Exception exception)
        {
            _log.Warning($"Manual capture failed: {exception.Message}");
            _notifyIcon.ShowBalloonTip(
                3000,
                "Visual capture unavailable",
                exception.Message,
                ToolTipIcon.Warning);
        }
    }

    private void TogglePause()
    {
        var paused = !_coordinator.IsPaused;
        _coordinator.SetPaused(paused);
        _pauseItem.Text = paused ? "Resume watcher" : "Pause watcher";
        _notifyIcon.Text = paused
            ? "Sodalis — visual watcher paused"
            : "Sodalis — Outer Wilds visual companion";
    }

    private void ShowStatus()
    {
        var status = _coordinator.GetStatus();
        var voicePulse = _nativeVoicePulse.GetStatus();
        var ownedVoice = _ownedVoice.GetStatus();
        var telemetry = _telemetry.GetTelemetryStatus();
        var message = status.GameFound
            ? $"Outer Wilds: found\n"
                + $"Window: {status.WindowTitle}\n"
                + $"Backend: {status.CaptureBackend}\n"
                + $"Last analyzed: {FormatTime(status.LastAnalyzedAt)}\n"
                + $"Last selected: {FormatTime(status.LastSelectedAt)}\n"
                + $"Scene confidence: {status.LastSceneConfidence:F3}\n"
                + $"Paused: {status.Paused}\n"
                + $"Black frame: {status.LastFrameBlack}\n"
                + $"Stale: {status.LastFrameStale}\n\n"
                + FormatNativeVoicePulseStatus(voicePulse)
                + "\n\n"
                + FormatOwnedVoiceStatus(ownedVoice)
                + "\n\n"
                + FormatTelemetryStatus(telemetry)
            : $"Outer Wilds: not found\nPaused: {status.Paused}\n"
                + $"Last error: {status.LastError ?? "None"}\n\n"
                + FormatNativeVoicePulseStatus(voicePulse)
                + "\n\n"
                + FormatOwnedVoiceStatus(ownedVoice)
                + "\n\n"
                + FormatTelemetryStatus(telemetry);
        MessageBox.Show(
            message,
            "Sodalis visual status",
            MessageBoxButtons.OK,
            status.GameFound ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void OpenFrameFolder()
    {
        _paths.EnsureRuntimeDirectories();
        _ = Process.Start(
            new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{_paths.FrameDirectory}\"",
                UseShellExecute = true,
            });
    }

    private async Task ToggleNativeVoicePulseAsync()
    {
        if (_telemetryOnlyVisualMode)
        {
            MessageBox.Show(
                "Native screenshot pulses are disabled while telemetry-first "
                + "mode is active. Use Sodalis-owned Voice; say investigate "
                + "for the one screenshot-backed mode.",
                "Sodalis telemetry-first mode",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        try
        {
            if (_nativeVoicePulse.GetStatus().Running)
            {
                await _nativeVoicePulse.StopAsync();
            }
            else
            {
                if (_ownedVoice.GetStatus().Running)
                {
                    await _ownedVoice.StopAsync();
                }

                _nativeVoicePulse.Start();
            }
        }
        catch (Exception exception)
        {
            _log.Warning($"Native Voice pulse toggle failed: {exception.Message}");
            MessageBox.Show(
                exception.Message,
                "Native Voice pulse",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            RefreshNativeVoicePulseMenu();
            RefreshOwnedVoiceMenu();
        }
    }

    private async Task TestNativeVoicePulseAsync()
    {
        if (_telemetryOnlyVisualMode)
        {
            return;
        }

        try
        {
            await _nativeVoicePulse.TriggerNowAsync();
            _notifyIcon.ShowBalloonTip(
                2200,
                "Native Voice pulse sent",
                "The private wake phrase and a fresh game frame are ready.",
                ToolTipIcon.Info);
        }
        catch (Exception exception)
        {
            _log.Warning($"Native Voice pulse test failed: {exception.Message}");
            MessageBox.Show(
                exception.Message,
                "Native Voice pulse test",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            RefreshNativeVoicePulseMenu();
        }
    }

    private void RefreshNativeVoicePulseMenu()
    {
        _nativeVoicePulse.RefreshSupportStatus();
        var status = _nativeVoicePulse.GetStatus();
        _voicePulseItem.Text = status.Running
            ? "Stop native Voice pulse"
            : _telemetryOnlyVisualMode
                ? "Native Voice pulse (disabled by telemetry-first mode)"
            : status.Supported
                ? "Start native Voice pulse"
                : "Native Voice pulse (install VB-CABLE)";
        _voicePulseItem.Enabled =
            !_telemetryOnlyVisualMode && (status.Running || status.Supported);
        _testVoicePulseItem.Enabled =
            !_telemetryOnlyVisualMode && status.Running;
    }

    private static string FormatNativeVoicePulseStatus(NativeVoicePulseStatus status) =>
        $"Native Voice pulse: {(status.Running ? "running" : status.Supported ? "ready" : "unavailable")}\n"
        + $"Microphone relay: {status.Microphone ?? "not found"}\n"
        + $"Virtual cable: {status.CablePlayback ?? "not found"}\n"
        + $"Last pulse: {FormatTime(status.LastPulseAt)}\n"
        + $"Next eligible pulse: {FormatTime(status.NextPulseAt)}\n"
        + $"Pulse error: {status.LastError ?? "None"}";

    private async Task ToggleOwnedVoiceAsync()
    {
        try
        {
            var status = _ownedVoice.GetStatus();
            if (status.Running || status.Starting)
            {
                await _expeditionRuntime.StopOwnedVoiceAsync();
            }
            else
            {
                _ownedVoiceItem.Text = "Starting Sodalis-owned Voice...";
                _ownedVoiceItem.Enabled = false;
                var launch = await _expeditionRuntime.StartAsync();
                if (!launch.Ok)
                {
                    throw new InvalidOperationException(launch.Message);
                }

                _notifyIcon.ShowBalloonTip(
                    3500,
                    "Sodalis-owned Voice started",
                    "Sol now owns the realtime session and receives live game-state telemetry.",
                    ToolTipIcon.Info);
            }
        }
        catch (Exception exception)
        {
            _log.Warning($"Sodalis-owned Voice toggle failed: {exception.Message}");
            MessageBox.Show(
                exception.Message,
                "Sodalis-owned Voice",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            RefreshOwnedVoiceMenu();
            RefreshNativeVoicePulseMenu();
        }
    }

    private async Task PushOwnedTelemetryTurnAsync()
    {
        try
        {
            await _ownedVoice.PushTelemetryTurnNowAsync();
            _notifyIcon.ShowBalloonTip(
                2200,
                "Telemetry turn pushed",
                "Fresh objective game state is now a proactive Sol turn.",
                ToolTipIcon.Info);
        }
        catch (Exception exception)
        {
            _log.Warning($"Direct telemetry turn failed: {exception.Message}");
            MessageBox.Show(
                exception.Message,
                "Sodalis-owned Voice",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            RefreshOwnedVoiceMenu();
        }
    }

    private void RefreshOwnedVoiceMenu()
    {
        var status = _ownedVoice.GetStatus();
        _ownedVoiceItem.Text = status.Starting
            ? "Starting Sodalis-owned Voice..."
            : status.Running
                ? "Stop Sodalis-owned Voice"
                : "Start Sodalis-owned Voice";
        _ownedVoiceItem.Enabled = !status.Starting;
        _pushOwnedTelemetryItem.Enabled = status.Running;
    }

    private static string FormatOwnedVoiceStatus(SodalisOwnedVoiceStatus status) =>
        $"Sodalis-owned Voice: {(status.Starting ? "starting" : status.Running ? "running" : "stopped")}\n"
        + $"Thread: {status.ThreadId ?? "None"}\n"
        + $"Intelligence: {status.Model} ({status.ReasoningEffort} reasoning)\n"
        + $"Microphone: {status.Microphone ?? "not active"}\n"
        + $"Playback: {status.Playback ?? "not active"}\n"
        + $"Last proactive telemetry turn: {FormatTime(status.LastVisualTurnAt)}\n"
        + $"Next eligible telemetry turn: {FormatTime(status.NextVisualTurnAt)}\n"
        + $"Last character refresh: {FormatTime(status.LastCharacterRefreshAt)}\n"
        + $"Character refreshes: {status.CharacterRefreshCount}\n"
        + $"Next vocal color: {status.CurrentVocalColor ?? "not armed"}\n"
        + $"Last spoken size: {status.LastSpokenWordCount?.ToString() ?? "n/a"} words, "
        + $"{status.LastSpokenSentenceCount?.ToString() ?? "n/a"} sentences\n"
        + $"Last personality quality: {status.LastPersonalityQualityScore?.ToString() ?? "n/a"}/100\n"
        + $"Last opening key: {status.LastOpeningKey ?? "n/a"}\n"
        + $"Repetition repairs: {status.RepetitionRepairCount}\n"
        + $"Session quality average: {status.SessionQuality.AverageQualityScore:F1}/100 "
        + $"across {status.SessionQuality.EvaluatedTurns} turns\n"
        + $"Lore + causality: {status.SessionQuality.LoreAndCausalityTurns}/"
        + $"{status.SessionQuality.SubstantiveTurns} information-bearing turns\n"
        + $"Concise information-dense turns: "
        + $"{status.SessionQuality.ConciseInformationDenseTurns}\n"
        + $"Average distinct substance markers: "
        + $"{status.SessionQuality.AverageSubstanceMarkersPerTurn:F1}\n"
        + $"Expressive texture: {status.SessionQuality.ExpressiveSubstantiveTurns}/"
        + $"{status.SessionQuality.SubstantiveTurns} information-bearing turns\n"
        + $"Playful texture: {status.SessionQuality.PlayfulSubstantiveTurns}/"
        + $"{status.SessionQuality.SubstantiveTurns} information-bearing turns\n"
        + $"Social expedition beat: {status.SessionQuality.SocialSubstantiveTurns}/"
        + $"{status.SessionQuality.SubstantiveTurns} information-bearing turns\n"
        + $"Service/stage/question violations: {status.SessionQuality.ServiceNarrationTurns}/"
        + $"{status.SessionQuality.StageDirectionTurns}/"
        + $"{status.SessionQuality.QuestionDominatedTurns}\n"
        + $"Turns with an expletive: {status.SessionQuality.ExpletiveTurns}\n"
        + $"Personality repairs: {status.PersonalityIssueCount}\n"
        + $"Last personality issue: {status.LastPersonalityIssue ?? "None"}\n"
        + $"Owned Voice error: {status.LastError ?? "None"}";

    private static string FormatTelemetryStatus(OuterWildsTelemetryStatus status) =>
        $"Game telemetry: {(status.Connected ? "connected" : status.Running ? "waiting" : "disabled")}\n"
        + $"Transport: {status.Transport}\n"
        + $"Mod version: {status.ModVersion ?? "not reported"}\n"
        + $"Last message: {FormatTime(status.LastMessageAt)}\n"
        + $"Snapshot sequence: {status.SnapshotSequence?.ToString() ?? "none"}\n"
        + $"Recent events: {status.BufferedEvents}\n"
        + $"Telemetry error: {status.LastError ?? "None"}";

    private static string FormatTime(DateTimeOffset? value) =>
        value?.ToLocalTime().ToString("T") ?? "Never";
}
