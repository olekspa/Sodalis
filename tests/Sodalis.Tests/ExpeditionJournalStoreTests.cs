using Sodalis.Configuration;
using Sodalis.Lore;

namespace Sodalis.Tests;

public sealed class ExpeditionJournalStoreTests : IDisposable
{
    private readonly string _temporaryDirectory =
        Path.Combine(Path.GetTempPath(), $"sodalis-journal-tests-{Guid.NewGuid():N}");

    [Fact]
    public async Task LoadUsesLegacyContinuityUntilProfileResolves()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        await File.WriteAllTextAsync(
            paths.LegacyJournalFile,
            """
            {"id":"legacy","kind":"next-step","title":"Return to the archive","details":"Continue the raft-transition investigation.","location":"The Stranger","status":"open","tags":[],"recordedAt":"2026-07-29T00:00:00Z"}

            """);

        var briefing = await new ExpeditionJournalStore(paths)
            .LoadBriefingAsync();

        Assert.False(paths.HasActiveProfile);
        Assert.Equal(1, briefing.TotalEntries);
        Assert.Equal("Return to the archive", briefing.OpenThreads.Single().Title);
    }

    [Fact]
    public async Task JournalPersistsChronologicallyAndRestoresOpenThreads()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        ActivateProfile(paths);
        var store = new ExpeditionJournalStore(paths);

        await store.AppendAsync(
            "theory",
            "Lantern light controls the doors",
            "The first door reacted only while the lantern was raised.",
            "The Stranger",
            "testing",
            ["light", "door"]);
        await store.AppendAsync(
            "running-joke",
            "OSHA would fear Hearthians",
            "The raft launch was treated as both transport and impact testing.",
            "River Lowlands",
            "remembered",
            ["humor"]);
        await store.AppendAsync(
            "theory",
            "Lantern light controls the doors",
            "The second test disproved direct lantern control.",
            "The Stranger",
            "disproved",
            ["light", "door"]);
        await store.AppendAsync(
            "question",
            "Where does the hidden river lead?",
            "The current continues beyond the visible bend.",
            "River Lowlands",
            "open",
            ["river"]);

        var briefing = await store.LoadBriefingAsync();

        Assert.Equal(4, briefing.TotalEntries);
        Assert.Equal(4, briefing.RecentEntries.Count);
        var openThread = Assert.Single(briefing.OpenThreads);
        Assert.Equal("Where does the hidden river lead?", openThread.Title);
        Assert.Equal("open", openThread.Status);
    }

    [Fact]
    public async Task JournalSkipsMalformedLinesWithoutLosingValidHistory()
    {
        Directory.CreateDirectory(_temporaryDirectory);
        var paths = new AppPaths(_temporaryDirectory, _temporaryDirectory);
        ActivateProfile(paths);
        var store = new ExpeditionJournalStore(paths);

        await store.AppendAsync(
            "reflection",
            "First view of the Stranger",
            "We noticed deliberate concealment rather than natural darkness.",
            "The Stranger",
            "remembered",
            ["first-visit"]);
        await File.AppendAllTextAsync(paths.JournalFile, "not-json" + Environment.NewLine);

        var briefing = await store.LoadBriefingAsync();

        Assert.Equal(1, briefing.TotalEntries);
        Assert.Single(briefing.RecentEntries);
    }

    public void Dispose()
    {
        if (Directory.Exists(_temporaryDirectory))
        {
            Directory.Delete(_temporaryDirectory, recursive: true);
        }
    }

    private static void ActivateProfile(AppPaths paths) =>
        paths.SetActiveProfile(new string('b', 64), "Test Traveler");
}
