using System.Diagnostics;
using System.Drawing;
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
    private readonly SodalisOwnedVoiceService _ownedVoice;
    private readonly ExpeditionRuntimeCoordinator _expeditionRuntime;
    private readonly OuterWildsTelemetryClient _telemetry;
    private readonly AppLog _log;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _ownedVoiceItem;
    private readonly ToolStripMenuItem _pushOwnedTelemetryItem;
    private bool _disposed;

    public SodalisApplicationContext(
        AppPaths paths,
        CaptureCoordinator coordinator,
        CompanionPipeServer pipeServer,
        SodalisOwnedVoiceService ownedVoice,
        ExpeditionRuntimeCoordinator expeditionRuntime,
        OuterWildsTelemetryClient telemetry,
        AppLog log,
        bool background)
    {
        _paths = paths;
        _coordinator = coordinator;
        _pipeServer = pipeServer;
        _ownedVoice = ownedVoice;
        _expeditionRuntime = expeditionRuntime;
        _telemetry = telemetry;
        _log = log;
        _pipeServer.ShutdownRequested += OnShutdownRequested;

        var menu = new ContextMenuStrip();
        var statusItem = menu.Items.Add("Visual status");
        statusItem.Click += (_, _) => ShowStatus();
        var captureItem = menu.Items.Add("Capture diagnostic frame now");
        captureItem.Click += async (_, _) => await CaptureNowAsync("tray-diagnostic");
        var folderItem = menu.Items.Add("Open screenshot folder");
        folderItem.Click += (_, _) => OpenFrameFolder();
        menu.Items.Add(new ToolStripSeparator());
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

        _log.Info(
            "Screenshot capture is on demand only; owned Voice captures a frame "
            + "for investigate turns and the tray can capture diagnostics.");

        _pipeServer.Start();
        RefreshOwnedVoiceMenu();
        if (!background)
        {
            _notifyIcon.ShowBalloonTip(
                4000,
                "Sodalis is listening",
                "Start Outer Wilds in borderless mode, then start Sodalis-owned Voice.",
                ToolTipIcon.Info);
        }

        if (!background)
        {
            _ = ReleaseUpdateChecker.CheckAndNotifyAsync(
                AppSettings.Load(_paths.SettingsFile),
                _log);
        }
    }

    protected override void ExitThreadCore()
    {
        if (!_disposed)
        {
            _disposed = true;
            _pipeServer.ShutdownRequested -= OnShutdownRequested;
            _notifyIcon.Visible = false;
            _ownedVoice.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _telemetry.DisposeAsync().AsTask().GetAwaiter().GetResult();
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
            "Reset Mica's journal, companion memories, and cached progress for the current "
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
                $"Mica's data was reset. Backup retained in {backup}.",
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
            var frame = await _coordinator.CaptureNowAsync(trigger);
            _notifyIcon.ShowBalloonTip(
                2200,
                "Visual event marked",
                $"{frame.Width}×{frame.Height} frame ready for Mica.",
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

    private void ShowStatus()
    {
        var status = _coordinator.GetStatus();
        var ownedVoice = _ownedVoice.GetStatus();
        var telemetry = _telemetry.GetTelemetryStatus();
        var message = status.GameFound
            ? $"Outer Wilds: found\n"
                + $"Window: {status.WindowTitle}\n"
                + $"Backend: {status.CaptureBackend}\n"
                + $"Last analyzed: {FormatTime(status.LastAnalyzedAt)}\n"
                + $"Last selected: {FormatTime(status.LastSelectedAt)}\n"
                + $"Scene confidence: {status.LastSceneConfidence:F3}\n"
                + $"Black frame: {status.LastFrameBlack}\n"
                + $"Stale: {status.LastFrameStale}\n\n"
                + FormatOwnedVoiceStatus(ownedVoice)
                + "\n\n"
                + FormatTelemetryStatus(telemetry)
            : "Outer Wilds: not found\n"
                + $"Last error: {status.LastError ?? "None"}\n\n"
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
                    "Mica now owns the realtime session and receives live game-state telemetry.",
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
                "Fresh objective game state is now a proactive Mica turn.",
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
