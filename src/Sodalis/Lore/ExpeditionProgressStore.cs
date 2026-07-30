using System.Text.Json;
using Sodalis.Configuration;
using Sodalis.Telemetry;

namespace Sodalis.Lore;

public sealed record DiscoveryRecord(
    string Section,
    string? Notes,
    DateTimeOffset DiscoveredAt);

public sealed record CompanionMemoryRecord(
    string Key,
    string Value,
    DateTimeOffset UpdatedAt);

public sealed record GameProgressFact(
    string FactId,
    string? EntryId,
    string? Text,
    bool? Read,
    int? RevealOrder);

public sealed class AuthoritativeGameProgress
{
    public DateTimeOffset? SyncedAt { get; set; }
    public string? SaveVersion { get; set; }
    public int? LoopCount { get; set; }
    public uint? FullTimeLoops { get; set; }
    public bool? KnowsLaunchCodes { get; set; }
    public bool? WarpedToEye { get; set; }
    public List<GameProgressFact> ShipLogFacts { get; set; } = [];
    public List<string> KnownSignals { get; set; } = [];
    public List<string> KnownFrequencies { get; set; } = [];
}

public sealed class ExpeditionProgress
{
    public int SchemaVersion { get; set; } = 2;
    public string CampaignState { get; set; } =
        "No campaign summary has been recorded for this Outer Wilds profile.";
    public string? ProfileKey { get; set; }
    public string? ProfileDisplayName { get; set; }
    public AuthoritativeGameProgress GameProgress { get; set; } = new();
    public List<DiscoveryRecord> Discoveries { get; set; } = [];
    public List<CompanionMemoryRecord> CompanionMemories { get; set; } = [];
}

public sealed class ExpeditionProgressStore
{
    private readonly AppPaths _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ExpeditionProgressStore(AppPaths paths)
    {
        _paths = paths;
    }

    public async Task<ExpeditionProgress> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await LoadWithoutLockAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<DiscoveryRecord> RecordAsync(
        string section,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        RequireActiveProfile();
        if (string.IsNullOrWhiteSpace(section))
        {
            throw new ArgumentException("A discovery section is required.", nameof(section));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var progress = await LoadWithoutLockAsync(cancellationToken);
            var existingIndex = progress.Discoveries.FindIndex(
                item => string.Equals(item.Section, section.Trim(), StringComparison.OrdinalIgnoreCase));
            var record = new DiscoveryRecord(section.Trim(), notes?.Trim(), DateTimeOffset.UtcNow);
            if (existingIndex >= 0)
            {
                progress.Discoveries[existingIndex] = record;
            }
            else
            {
                progress.Discoveries.Add(record);
            }

            await SaveWithoutLockAsync(progress, cancellationToken);
            return record;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CompanionMemoryRecord> RememberAsync(
        string key,
        string value,
        CancellationToken cancellationToken = default)
    {
        RequireActiveProfile();
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("A companion-memory key is required.", nameof(key));
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A companion-memory value is required.", nameof(value));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var progress = await LoadWithoutLockAsync(cancellationToken);
            var normalizedKey = key.Trim();
            var existingIndex = progress.CompanionMemories.FindIndex(
                item => string.Equals(item.Key, normalizedKey, StringComparison.OrdinalIgnoreCase));
            var record = new CompanionMemoryRecord(
                normalizedKey,
                value.Trim(),
                DateTimeOffset.UtcNow);
            if (existingIndex >= 0)
            {
                progress.CompanionMemories[existingIndex] = record;
            }
            else
            {
                progress.CompanionMemories.Add(record);
            }

            await SaveWithoutLockAsync(progress, cancellationToken);
            return record;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SyncGameProgressAsync(
        TelemetryPlayerProgress telemetry,
        CancellationToken cancellationToken = default)
    {
        if (!telemetry.SaveLoaded
            || string.IsNullOrWhiteSpace(telemetry.ProfileKey))
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var progress = await LoadWithoutLockAsync(cancellationToken);
            progress.SchemaVersion = 2;
            progress.ProfileKey = telemetry.ProfileKey;
            progress.ProfileDisplayName = telemetry.ProfileDisplayName;
            progress.GameProgress = new AuthoritativeGameProgress
            {
                SyncedAt = telemetry.TimestampUtc,
                SaveVersion = telemetry.SaveVersion,
                LoopCount = telemetry.LoopCount,
                FullTimeLoops = telemetry.FullTimeLoops,
                KnowsLaunchCodes = telemetry.KnowsLaunchCodes,
                WarpedToEye = telemetry.WarpedToEye,
                ShipLogFacts = (telemetry.ShipLogFacts ?? [])
                    .Where(static item =>
                        item.Read is true
                        || item.RevealOrder is >= 0)
                    .Select(item => new GameProgressFact(
                        item.FactId,
                        item.EntryId,
                        item.Text,
                        item.Read,
                        item.RevealOrder))
                    .ToList(),
                KnownSignals = (telemetry.KnownSignals ?? []).ToList(),
                KnownFrequencies = (telemetry.KnownFrequencies ?? []).ToList(),
            };
            await SaveWithoutLockAsync(progress, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ExpeditionProgress> LoadWithoutLockAsync(CancellationToken cancellationToken)
    {
        var path = _paths.ProgressReadFile;
        if (!File.Exists(path))
        {
            return new ExpeditionProgress();
        }

        try
        {
            var json = await File.ReadAllTextAsync(path, cancellationToken);
            var progress = JsonSerializer.Deserialize<ExpeditionProgress>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? new ExpeditionProgress();
            progress.Discoveries ??= [];
            progress.CompanionMemories ??= [];
            progress.GameProgress ??= new AuthoritativeGameProgress();
            progress.GameProgress.ShipLogFacts ??= [];
            progress.GameProgress.KnownSignals ??= [];
            progress.GameProgress.KnownFrequencies ??= [];
            return progress;
        }
        catch (JsonException)
        {
            return new ExpeditionProgress();
        }
    }

    private async Task SaveWithoutLockAsync(
        ExpeditionProgress progress,
        CancellationToken cancellationToken)
    {
        _paths.EnsureRuntimeDirectories();
        var temporary = _paths.ProgressFile + ".tmp";
        await File.WriteAllTextAsync(
            temporary,
            JsonSerializer.Serialize(
                progress,
                new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken);
        File.Move(temporary, _paths.ProgressFile, overwrite: true);
    }

    private void RequireActiveProfile()
    {
        if (!_paths.HasActiveProfile)
        {
            throw new InvalidOperationException(
                "No active Outer Wilds profile is available. Start or resume the game "
                + "through OWML before recording expedition memory.");
        }
    }
}
