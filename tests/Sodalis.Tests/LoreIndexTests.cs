using Sodalis.Lore;

namespace Sodalis.Tests;

public sealed class LoreIndexTests
{
    private static readonly string[] Corpus =
    [
        "1. BASE GAME",
        "The Nomai built a time loop around the Ash Twin Project.",
        "",
        "10. ECHOES OF THE EYE — COMPLETE LORE",
        "THE STRANGER",
        "The Stranger is a hidden ring world with a river.",
        "",
        "THE SIMULATION",
        "A green flame and artifact connect a sleeper to the simulation.",
    ];

    [Fact]
    public void LoreIndexExposesOnlyObservationLevelGuidance()
    {
        Assert.Equal(
            ["Observation"],
            Enum.GetNames<HintLevel>());
    }

    [Fact]
    public void SearchFindsDlcSynonym()
    {
        var index = new LoreIndex(Corpus);
        var progress = new ExpeditionProgress();

        var results = index.Search("dream lantern", HintLevel.Observation, progress);

        Assert.NotEmpty(results);
        Assert.Contains(
            results,
            result => result.Heading == "THE SIMULATION" && result.IsDlc);
    }

    [Fact]
    public void RecordedDiscoveryIsMarked()
    {
        var index = new LoreIndex(Corpus);
        var progress = new ExpeditionProgress
        {
            Discoveries =
            [
                new DiscoveryRecord("THE STRANGER", null, DateTimeOffset.UtcNow),
            ],
        };

        var result = Assert.Single(index.Search("hidden ring river", HintLevel.Observation, progress), item => item.Heading == "THE STRANGER");

        Assert.True(result.IsDiscovered);
    }

    [Fact]
    public void ObservationDetailCanExpandWithoutRaisingTheHintCeiling()
    {
        var index = new LoreIndex(Corpus);
        var progress = new ExpeditionProgress();

        var brief = index.Search(
            "simulation flame",
            HintLevel.Observation,
            progress,
            detail: LoreDetail.Brief).First();
        var deep = index.Search(
            "simulation flame",
            HintLevel.Observation,
            progress,
            detail: LoreDetail.Deep).First();

        Assert.True(brief.Excerpt.Length <= deep.Excerpt.Length);
    }

    [Fact]
    public void RichLoreCanBeLongerWithoutRaisingHintLevel()
    {
        var index = new LoreIndex(
        [
            "THE NOMAI",
            "Nomai architecture exposes the purpose of its mechanisms through visible paths and moving parts.",
            "",
            "Nomai settlements also preserve conversations in public writing, turning engineering spaces into historical records.",
        ]);
        var progress = new ExpeditionProgress();

        var brief = index.Search(
            "Nomai architecture engineering",
            HintLevel.Observation,
            progress,
            detail: LoreDetail.Brief).Single();
        var rich = index.Search(
            "Nomai architecture engineering",
            HintLevel.Observation,
            progress,
            detail: LoreDetail.Rich).Single();

        Assert.True(rich.Excerpt.Length > brief.Excerpt.Length);
    }
}
