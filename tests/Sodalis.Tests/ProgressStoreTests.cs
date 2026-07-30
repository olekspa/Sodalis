using Sodalis.Configuration;
using Sodalis.Lore;
using Sodalis.Mcp;
using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class ProgressStoreTests : IDisposable
{
    private readonly string _temporaryDirectory =
        Path.Combine(Path.GetTempPath(), $"sodalis-tests-{Guid.NewGuid():N}");

    [Fact]
    public async Task LoadUsesLegacyContinuityUntilProfileResolves()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        await File.WriteAllTextAsync(
            paths.LegacyProgressFile,
            """
            {
              "schemaVersion": 2,
              "campaignState": "Base game complete; investigating the Stranger.",
              "discoveries": [],
              "companionMemories": []
            }
            """);

        var progress = await new ExpeditionProgressStore(paths).LoadAsync();

        Assert.False(paths.HasActiveProfile);
        Assert.Equal(
            "Base game complete; investigating the Stranger.",
            progress.CampaignState);
    }

    [Fact]
    public async Task RecordDiscoveryPersistsAndUpdatesIdempotently()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        ActivateProfile(paths);
        var store = new ExpeditionProgressStore(paths);

        await store.RecordAsync("THE STRANGER", "First sighting");
        await store.RecordAsync("THE STRANGER", "Entered the hangar");
        var progress = await store.LoadAsync();

        var discovery = Assert.Single(progress.Discoveries);
        Assert.Equal("THE STRANGER", discovery.Section);
        Assert.Equal("Entered the hangar", discovery.Notes);
    }

    [Fact]
    public async Task CompanionMemoryPersistsAndUpdatesIdempotently()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        ActivateProfile(paths);
        var store = new ExpeditionProgressStore(paths);

        await store.RememberAsync("preferred-name", "Hatchling");
        await store.RememberAsync("preferred-name", "Slate");
        await store.RememberAsync(
            "running-joke",
            "Every uncontrolled landing is an aerobraking experiment.");
        var progress = await store.LoadAsync();

        Assert.Equal(2, progress.CompanionMemories.Count);
        Assert.Equal(
            "Slate",
            progress.CompanionMemories.Single(
                memory => memory.Key == "preferred-name").Value);
    }

    [Fact]
    public async Task StartupBriefingCombinesProgressMemoryAndOpenJournalThreads()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        ActivateProfile(paths);
        var progressStore = new ExpeditionProgressStore(paths);
        var journalStore = new ExpeditionJournalStore(paths);

        await progressStore.RecordAsync("THE STRANGER", "Entered the hangar");
        await progressStore.RememberAsync("preferred-name", "Hatchling");
        await journalStore.AppendAsync(
            "theory",
            "The signal was hidden deliberately",
            "The cloaking field makes accidental concealment unlikely.",
            "The Stranger",
            "supported",
            ["signal", "cloaking"]);

        var briefing = await SodalisTools.ExpeditionProgressAsync(
            progressStore,
            journalStore);

        Assert.Contains("startupDirective", briefing);
        Assert.Contains("THE STRANGER", briefing);
        Assert.Contains("Hatchling", briefing);
        Assert.Contains("The signal was hidden deliberately", briefing);
        Assert.Contains("openThreads", briefing);
    }

    [Fact]
    public async Task ProfileDataIsIsolatedAndGameFactsReplaceAtomically()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        var profileA = new string('c', 64);
        var profileB = new string('d', 64);
        paths.SetActiveProfile(profileA, "Alpha");
        var store = new ExpeditionProgressStore(paths);
        await store.RememberAsync("favorite-place", "Timber Hearth");
        await store.SyncGameProgressAsync(
            Progress(profileA, "Alpha", "FACT_A"));

        paths.SetActiveProfile(profileB, "Beta");
        var fresh = await store.LoadAsync();
        Assert.Empty(fresh.CompanionMemories);
        Assert.Empty(fresh.GameProgress.ShipLogFacts);
        await store.RememberAsync("favorite-place", "Brittle Hollow");
        await store.SyncGameProgressAsync(
            Progress(profileB, "Beta", "FACT_B"));

        paths.SetActiveProfile(profileA, "Alpha");
        var restored = await store.LoadAsync();
        Assert.Equal("Timber Hearth", Assert.Single(restored.CompanionMemories).Value);
        Assert.Equal("FACT_A", Assert.Single(restored.GameProgress.ShipLogFacts).FactId);

        await store.SyncGameProgressAsync(
            Progress(profileA, "Alpha", "FACT_C"));
        var replaced = await store.LoadAsync();
        Assert.Equal("FACT_C", Assert.Single(replaced.GameProgress.ShipLogFacts).FactId);
        Assert.Equal("Timber Hearth", Assert.Single(replaced.CompanionMemories).Value);
    }

    [Fact]
    public async Task SyncExcludesUnrevealedShipLogDatabaseFacts()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        var profile = new string('f', 64);
        paths.SetActiveProfile(profile, "Fresh");
        var store = new ExpeditionProgressStore(paths);
        var telemetry = Progress(profile, "Fresh", "VISIBLE") with
        {
            ShipLogFacts =
            [
                new TelemetryShipLogFact(
                    "VISIBLE",
                    "VILLAGE",
                    "A fact revealed on this save.",
                    false,
                    0),
                new TelemetryShipLogFact(
                    "HIDDEN",
                    "ASH_TWIN_PROJECT",
                    "An unrevealed database fact.",
                    false,
                    -1),
            ],
        };

        await store.SyncGameProgressAsync(telemetry);
        var progress = await store.LoadAsync();

        Assert.Equal(
            "VISIBLE",
            Assert.Single(progress.GameProgress.ShipLogFacts).FactId);
    }

    [Fact]
    public async Task MemoryWritesRequireResolvedProfile()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        var store = new ExpeditionProgressStore(paths);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.RememberAsync("name", "Traveler"));

        Assert.Contains("No active Outer Wilds profile", exception.Message);
    }

    [Fact]
    public async Task ResetArchivesCurrentProfileWithoutTouchingOtherProfiles()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        var active = new string('e', 64);
        paths.SetActiveProfile(active, "Active");
        var store = new ExpeditionProgressStore(paths);
        await store.RememberAsync("running-joke", "Aerobraking");
        var backup = paths.ArchiveAndResetActiveProfileData();

        Assert.True(Directory.Exists(backup));
        Assert.True(File.Exists(Path.Combine(backup, "expedition-progress.json")));
        Assert.Empty((await store.LoadAsync()).CompanionMemories);
        Assert.Equal(active, paths.ActiveProfileKey);
    }

    public void Dispose()
    {
        if (Directory.Exists(_temporaryDirectory))
        {
            Directory.Delete(_temporaryDirectory, recursive: true);
        }
    }

    private static void ActivateProfile(AppPaths paths) =>
        paths.SetActiveProfile(new string('a', 64), "Test Traveler");

    private static TelemetryPlayerProgress Progress(
        string key,
        string displayName,
        string factId) =>
        new(
            ProtocolVersion: 2,
            Sequence: 1,
            TimestampUtc: DateTimeOffset.UtcNow,
            SaveLoaded: true,
            ProfileKey: key,
            ProfileDisplayName: displayName,
            SaveVersion: "test",
            LoopCount: 3,
            FullTimeLoops: 2,
            KnowsLaunchCodes: true,
            WarpedToEye: false,
            ShipLogFacts:
            [
                new TelemetryShipLogFact(
                    factId,
                    factId.Split('_')[0],
                    $"Known fact {factId}",
                    true,
                    1),
            ],
            KnownSignals: [],
            KnownFrequencies: []);
}
