using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Lore;
using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class PlayerProfileProgressCoordinatorTests
{
    [Fact]
    public async Task ExplicitSynchronizationMigratesLegacyHistoryBeforeStartupContinues()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "sodalis-tests",
            Guid.NewGuid().ToString("N"));
        var paths = new AppPaths(dataDirectoryOverride: directory);
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(
            paths.LegacyProgressFile,
            """
            {
              "schemaVersion": 2,
              "campaignState": "We are pursuing the newest archive thread.",
              "discoveries": [],
              "companionMemories": []
            }
            """);
        await File.WriteAllTextAsync(
            paths.LegacyJournalFile,
            """
            {"schemaVersion":1,"id":"recent","recordedAt":"2026-07-29T18:00:00Z","kind":"discovery","status":"confirmed","title":"Newest archive","details":"We reached it.","location":"The Stranger","tags":[]}
            """);

        await using var telemetry = new OuterWildsTelemetryClient(
            new AppSettings(),
            paths,
            new AppLog(paths, "profile-sync-test"));
        var store = new ExpeditionProgressStore(paths);
        await using var coordinator = new PlayerProfileProgressCoordinator(
            paths,
            telemetry,
            store,
            new AppLog(paths, "profile-sync-test"));
        var profileKey = new string('a', 64);
        telemetry.AcceptMessage(
            new ParsedTelemetryMessage(
                TelemetryMessageKind.Progress,
                Progress: new TelemetryPlayerProgress(
                    1,
                    1,
                    DateTimeOffset.UtcNow,
                    true,
                    profileKey,
                    "Traveler",
                    "1",
                    10,
                    10,
                    true,
                    false,
                    [],
                    [],
                    [])),
            DateTimeOffset.UtcNow);

        await coordinator.EnsureSynchronizedAsync();

        Assert.True(paths.HasActiveProfile);
        Assert.True(File.Exists(paths.ProgressFile));
        Assert.True(File.Exists(paths.JournalFile));
        Assert.False(File.Exists(paths.LegacyProgressFile));
        Assert.False(File.Exists(paths.LegacyJournalFile));
        var migrated = await store.LoadAsync();
        Assert.Equal(
            "We are pursuing the newest archive thread.",
            migrated.CampaignState);

        Directory.Delete(directory, recursive: true);
    }
}
