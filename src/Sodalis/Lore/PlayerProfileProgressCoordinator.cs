using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Telemetry;

namespace Sodalis.Lore;

public sealed class PlayerProfileProgressCoordinator : IAsyncDisposable
{
    private readonly AppPaths _paths;
    private readonly OuterWildsTelemetryClient _telemetry;
    private readonly ExpeditionProgressStore _progressStore;
    private readonly AppLog _log;
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private string? _profileKey;
    private bool _started;

    public PlayerProfileProgressCoordinator(
        AppPaths paths,
        OuterWildsTelemetryClient telemetry,
        ExpeditionProgressStore progressStore,
        AppLog log)
    {
        _paths = paths;
        _telemetry = telemetry;
        _progressStore = progressStore;
        _log = log;
    }

    public event EventHandler<string>? ActiveProfileChanged;

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _telemetry.ProgressReceived += OnProgressReceived;
        var current = _telemetry.GetCurrentPlayerProgress();
        if (current is not null)
        {
            _ = SyncAsync(current);
        }
    }

    private void OnProgressReceived(
        object? sender,
        TelemetryPlayerProgress progress) =>
        _ = SyncAsync(progress);

    public async Task EnsureSynchronizedAsync(
        CancellationToken cancellationToken = default)
    {
        var current = _telemetry.GetCurrentPlayerProgress();
        if (current is null
            || !current.SaveLoaded
            || string.IsNullOrWhiteSpace(current.ProfileKey))
        {
            return;
        }

        await SyncAsync(current, cancellationToken);
    }

    private async Task SyncAsync(
        TelemetryPlayerProgress progress,
        CancellationToken cancellationToken = default)
    {
        if (!progress.SaveLoaded
            || string.IsNullOrWhiteSpace(progress.ProfileKey))
        {
            return;
        }

        await _syncGate.WaitAsync(cancellationToken);
        try
        {
            var changed = !string.Equals(
                _profileKey,
                progress.ProfileKey,
                StringComparison.Ordinal);
            _paths.SetActiveProfile(
                progress.ProfileKey,
                progress.ProfileDisplayName);
            MigrateLegacyData();
            await _progressStore.SyncGameProgressAsync(progress);
            _profileKey = progress.ProfileKey;
            if (changed)
            {
                _log.Info(
                    $"Active Outer Wilds profile changed to "
                    + $"{progress.ProfileKey[..12]}.");
                ActiveProfileChanged?.Invoke(this, progress.ProfileKey);
            }
        }
        catch (Exception exception)
        {
            _log.WarningRateLimited(
                "profile-progress-sync",
                $"Could not synchronize Outer Wilds profile progress: {exception.Message}",
                TimeSpan.FromSeconds(15));
        }
        finally
        {
            _syncGate.Release();
        }
    }

    private void MigrateLegacyData()
    {
        MigrateLegacyFile(_paths.LegacyProgressFile, _paths.ProgressFile);
        MigrateLegacyFile(_paths.LegacyJournalFile, _paths.JournalFile);
    }

    private void MigrateLegacyFile(string source, string destination)
    {
        if (!File.Exists(source))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (!File.Exists(destination))
        {
            File.Copy(source, destination);
        }

        var backupDirectory = Path.Combine(_paths.DataDirectory, "legacy-backups");
        Directory.CreateDirectory(backupDirectory);
        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var backup = Path.Combine(
            backupDirectory,
            $"{Path.GetFileName(source)}.{timestamp}.bak");
        File.Move(source, backup);
        _log.Info(
            $"Migrated legacy expedition data to the active profile; backup: {backup}.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_started)
        {
            _telemetry.ProgressReceived -= OnProgressReceived;
        }
        await _syncGate.WaitAsync();
        _syncGate.Release();
        _syncGate.Dispose();
    }
}
