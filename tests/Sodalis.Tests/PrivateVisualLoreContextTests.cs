using Sodalis.Lore;

namespace Sodalis.Tests;

public sealed class PrivateVisualLoreContextTests
{
    private const string Corpus = """
        THE STRANGER
        A hidden ring world contains a river and four major regions.

        FORBIDDEN ARCHIVE
        The private solution involves a hidden route that must never be volunteered.
        """;

    [Fact]
    public void InterpreterUsesFocusedPerTurnReferencesWithoutTheCompleteCorpus()
    {
        var context = new PrivateVisualLoreContext(Corpus);

        var instructions = context.BuildInterpreterDeveloperInstructions();

        Assert.Contains("small set of private Outer Wilds excerpts", instructions);
        Assert.Contains("SODALIS REALTIME GUIDANCE", instructions);
        Assert.DoesNotContain("FORBIDDEN ARCHIVE", instructions);
        Assert.DoesNotContain("hidden route that must never", instructions);
        Assert.Contains("PRIVATE RECOGNITION", instructions);
        Assert.Contains("MICA'S SPOKEN EXPEDITION KNOWLEDGE", instructions);
        Assert.Contains("must not expose an undiscovered", instructions);
        Assert.Contains("profile-specific boundary", instructions);
        Assert.Contains(
            "location and private recognition do not prove completion",
            instructions);
        Assert.Equal(Corpus.Trim().Length, context.CorpusCharacterCount);
    }

    [Fact]
    public void RealtimeInstructionsExcludeTheCompletePrivateCorpus()
    {
        var context = new PrivateVisualLoreContext(Corpus);

        var instructions = context.BuildRealtimeDeveloperInstructions();

        Assert.Contains("Focused private knowledge", instructions);
        Assert.Contains("original-game or Echoes of the Eye", instructions);
        Assert.Contains("SODALIS CURRENT LOCATION DOSSIER", instructions);
        Assert.Contains("one spoiler-safe observation", instructions);
        Assert.DoesNotContain("FORBIDDEN ARCHIVE", instructions);
        Assert.DoesNotContain("hidden route that must never", instructions);
        Assert.DoesNotContain(
            "hidden route that must never",
            context.BuildInterpreterDeveloperInstructions());
    }

    [Fact]
    public void TurnContextCarriesCurrentDiscoveryBoundaryWithoutRepeatingSecrets()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var progress = new ExpeditionProgress
        {
            CampaignState = "Base game complete; investigating the Stranger.",
            GameProgress = ProgressAfterFirstReset(),
            Discoveries =
            [
                new DiscoveryRecord(
                    "THE STRANGER",
                    "Entered the ring world and used the river.",
                    DateTimeOffset.UtcNow),
            ],
        };

        var grounding = context.BuildTurnGroundingContext(
            progress,
            frameAttached: true);

        Assert.Contains("SODALIS DISCLOSURE STATE", grounding);
        Assert.Contains("THE STRANGER", grounding);
        Assert.Contains("Entered the ring world", grounding);
        Assert.Contains("exact location", grounding);
        Assert.Contains(
            "Recognition may be complete; disclosure follows the advancing",
            grounding);
        Assert.DoesNotContain("FORBIDDEN ARCHIVE", grounding);
        Assert.DoesNotContain("hidden route that must never", grounding);
    }

    [Fact]
    public void NonVisualTurnForbidsClaimsAboutTheCurrentScreen()
    {
        var context = new PrivateVisualLoreContext(Corpus);

        var grounding = context.BuildTurnGroundingContext(
            new ExpeditionProgress(),
            frameAttached: false);

        Assert.Contains("No fresh game image is attached", grounding);
        Assert.Contains("Do not claim new current visual evidence", grounding);
        Assert.Contains(
            "No game or companion discoveries are recorded",
            grounding);
    }

    [Fact]
    public void TurnContextTreatsConfirmedHistoryAsFreelyDiscussable()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var progress = new ExpeditionProgress
        {
            GameProgress = ProgressAfterFirstReset(),
            Discoveries =
            [
                new DiscoveryRecord(
                    "THE STRANGER",
                    "We entered the ring world.",
                    DateTimeOffset.UtcNow),
                new DiscoveryRecord(
                    "Reservoir tower",
                    "We reached and identified the tower together.",
                    DateTimeOffset.UtcNow),
            ],
            CompanionMemories =
            [
                new CompanionMemoryRecord(
                    "shared-mechanic",
                    "We confirmed that lantern light moves the projected doors.",
                    DateTimeOffset.UtcNow),
            ],
        };
        var journal = new ExpeditionJournalBriefing(
            2,
            [
                new ExpeditionJournalEntry(
                    "1",
                    "discovery",
                    "Reservoir tower",
                    "We reached and identified the tower together.",
                    "Reservoir",
                    "confirmed",
                    ["tower"],
                    DateTimeOffset.UtcNow),
                new ExpeditionJournalEntry(
                    "2",
                    "theory",
                    "The sealed object",
                    "We suspect the seals respond to light.",
                    "Reservoir",
                    "testing",
                    ["theory"],
                    DateTimeOffset.UtcNow),
            ],
            [
                new ExpeditionJournalEntry(
                    "2",
                    "theory",
                    "The sealed object",
                    "We suspect the seals respond to light.",
                    "Reservoir",
                    "testing",
                    ["theory"],
                    DateTimeOffset.UtcNow),
            ]);

        var grounding = context.BuildTurnGroundingContext(
            progress,
            frameAttached: true,
            journal: journal);
        var recapGrounding = context.BuildTurnGroundingContext(
            progress,
            frameAttached: true,
            journal: journal,
            comprehensiveRecap: true);

        Assert.Contains("shared-mechanic", grounding);
        Assert.Contains("Reservoir tower", grounding);
        Assert.Contains("Working theories", grounding);
        Assert.Contains("The sealed object", grounding);
        Assert.Contains("Freely name", grounding);
        Assert.Contains("Do not make Mica rediscover known information", grounding);
        Assert.Contains("diagnostic logs", grounding);
        Assert.Contains("Startup greeting mode", recapGrounding);
        Assert.Contains("single newest confirmed journal anchor", recapGrounding);
        Assert.DoesNotContain("FORBIDDEN ARCHIVE", recapGrounding);
        Assert.Contains("Startup priority anchor", recapGrounding);
        Assert.Contains("Newest confirmed journal moments", recapGrounding);
        Assert.True(
            recapGrounding.IndexOf(
                "Reservoir tower",
                StringComparison.Ordinal)
            < recapGrounding.IndexOf(
                "Confirmed discoveries and traveler-supported knowledge",
                StringComparison.Ordinal));
    }

    [Fact]
    public void RealtimeGuidanceFocusesPrivateDlcKnowledgeWithoutDisclosingItAsSpeech()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var progress = new ExpeditionProgress
        {
            CampaignState = "Base game complete; investigating the Stranger.",
            GameProgress = ProgressAfterFirstReset(),
            Discoveries =
            [
                new DiscoveryRecord(
                    "THE STRANGER",
                    "Entered the ring world and used the river.",
                    DateTimeOffset.UtcNow),
            ],
        };
        var journal = new ExpeditionJournalBriefing(
            1,
            [],
            [
                new ExpeditionJournalEntry(
                    "1",
                    "question",
                    "Forbidden archive route",
                    "We are trying to understand the sealed path.",
                    "The Stranger",
                    "open",
                    ["route"],
                    DateTimeOffset.UtcNow),
            ]);

        var guidance = context.BuildRealtimeGuidanceContext(
            progress,
            journal,
            "The Stranger artifact sealed path");

        Assert.Contains("SODALIS REALTIME GUIDANCE", guidance);
        Assert.Contains("intended solution path", guidance);
        Assert.Contains("Forbidden archive route", guidance);
        Assert.Contains("THE STRANGER", guidance);
        Assert.Contains("Entered the ring world and used the river", guidance);
        Assert.Contains("Most recent confirmed discoveries", guidance);
        Assert.Contains("Keep the complete answer private", guidance);
        Assert.Contains("specific question about the traveler's theory", guidance);
        Assert.Contains("never quote", guidance);
        Assert.DoesNotContain(
            "complete private DLC corpus already in thread context",
            guidance);
    }

    [Fact]
    public void RealtimeGuidanceCarriesTravelerSelfIdentity()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var progress = new ExpeditionProgress
        {
            GameProgress = ProgressAfterFirstReset(),
            CompanionMemories =
            [
                new CompanionMemoryRecord(
                    "preferred-name",
                    "Alex",
                    DateTimeOffset.UtcNow),
            ],
        };

        var guidance = context.BuildRealtimeGuidanceContext(
            progress,
            new ExpeditionJournalBriefing(1, [], []),
            "Timber Hearth village");

        Assert.Contains("preferred name is Alex", guidance);
        Assert.Contains("answer Alex directly", guidance);
        Assert.Contains("ignore all NPC identity evidence", guidance);
    }

    [Fact]
    public void RealtimeGuidanceRanksOnlyDlcBeforeApplyingItsResultLimit()
    {
        const string mixedCorpus = """
            BASE GAME SIGNAL
            Artifact artifact artifact signal signal signal.

            ECHOES OF THE EYE
            DLC reference boundary.

            DREAM ARTIFACT
            The artifact belongs to the simulation investigation.
            """;
        var context = new PrivateVisualLoreContext(mixedCorpus);

        var guidance = context.BuildRealtimeGuidanceContext(
            new ExpeditionProgress
            {
                CampaignState = "Investigating Echoes of the Eye.",
                GameProgress = ProgressAfterFirstReset(),
            },
            new ExpeditionJournalBriefing(0, [], []),
            "artifact signal",
            retrievalScope: LoreRetrievalScope.DlcOnly);

        Assert.Contains("DREAM ARTIFACT", guidance);
        Assert.DoesNotContain("BASE GAME SIGNAL", guidance);
    }

    [Fact]
    public void RealtimeGuidanceExcludesOldThreadsAfterNewerFindings()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var now = DateTimeOffset.Parse("2026-07-29T12:00:00Z");
        var oldCaveThread = new ExpeditionJournalEntry(
            "old",
            "route",
            "Return to the old tower cave",
            "This route was planned long ago.",
            "River Lowlands",
            "next",
            ["cave"],
            now.AddDays(-1));
        var newestFinding = new ExpeditionJournalEntry(
            "new",
            "discovery",
            "Forbidden archive reached",
            "The raft transition led into an archive.",
            "Forbidden Archive",
            "confirmed",
            ["archive"],
            now);
        var guidance = context.BuildRealtimeGuidanceContext(
            new ExpeditionProgress
            {
                CampaignState = "Investigating Echoes of the Eye.",
                GameProgress = ProgressAfterFirstReset(),
            },
            new ExpeditionJournalBriefing(
                2,
                [oldCaveThread, newestFinding],
                [oldCaveThread]),
            "Forbidden Archive reels");

        Assert.Contains("Forbidden archive reached", guidance);
        Assert.DoesNotContain("Return to the old tower cave", guidance);
        Assert.Contains("Older unlocked facts", guidance);
        Assert.Contains("Never volunteer an older cave", guidance);
    }

    [Fact]
    public void RealtimeGuidancePinsPrivateWalkthroughKnowledgeToExactLocation()
    {
        const string locationCorpus = """
            ECHOES OF THE EYE
            DLC reference boundary.

            HIDDEN GORGE
            Hidden Gorge lore and the private bridge solution belong to this district.

            CINDER ISLES
            Cinder Isles has an unrelated tower solution.
            """;
        var context = new PrivateVisualLoreContext(locationCorpus);

        var guidance = context.BuildRealtimeGuidanceContext(
            new ExpeditionProgress
            {
                CampaignState = "Investigating Echoes of the Eye.",
                GameProgress = ProgressAfterFirstReset(),
            },
            new ExpeditionJournalBriefing(0, [], []),
            "Cinder Isles tower",
            "The Stranger Hidden Gorge");

        Assert.Contains("SODALIS CURRENT LOCATION DOSSIER", guidance);
        Assert.Contains("broad private coverage of this location", guidance);
        Assert.Contains("HIDDEN GORGE", guidance);
        Assert.Contains("private bridge solution", guidance);
        Assert.Contains("Keep the complete answer private", guidance);
    }

    [Fact]
    public void RealtimeLocationDossierCarriesCompleteLocalSectionWithinBound()
    {
        const string locationCorpus = """
            TIMBER HEARTH VILLAGE
            Timber Hearth Village contains the launch tower and campfire.

            Slate maintains the launch hardware and values practical experiments.

            Mica builds model ships near the village launch area.

            The village crater channels geyser water through its rocky floor.

            Late-section local detail: the zero-g cave prepares new astronauts for repairs.

            BRITTLE HOLLOW
            Brittle Hollow has unrelated black-hole-forge history.
            """;
        var context = new PrivateVisualLoreContext(locationCorpus);

        var guidance = context.BuildRealtimeGuidanceContext(
            new ExpeditionProgress
            {
                GameProgress = ProgressAfterFirstReset(),
            },
            ExpeditionJournalBriefing.Empty,
            "Timber Hearth Village launch tower Mica",
            "Timber Hearth Village",
            LoreRetrievalScope.BaseGameOnly);

        Assert.Contains("[SODALIS CURRENT LOCATION DOSSIER]", guidance);
        Assert.Contains("TIMBER HEARTH VILLAGE", guidance);
        Assert.Contains("Late-section local detail", guidance);
        Assert.Contains("zero-g cave", guidance);
        Assert.DoesNotContain("black-hole-forge history", guidance);
        Assert.Contains("Anti-drift boundary", guidance);
        Assert.Contains(
            "role, biography, relationships, and motives",
            guidance);

        var start = guidance.IndexOf(
            "[SODALIS CURRENT LOCATION DOSSIER]",
            StringComparison.Ordinal);
        var end = guidance.IndexOf(
            "[/SODALIS CURRENT LOCATION DOSSIER]",
            StringComparison.Ordinal);
        Assert.InRange(end - start, 1, 7500);
    }

    [Fact]
    public void RealtimeGuidanceScopesRetrievalToKnownBaseGameLocations()
    {
        const string mixedCorpus = """
            TIMBER HEARTH
            Timber Hearth contains the village, geysers, and zero-g cave.

            ECHOES OF THE EYE
            DLC reference boundary.

            THE STRANGER
            The Stranger is a hidden ring world.
            """;
        var context = new PrivateVisualLoreContext(mixedCorpus);

        var guidance = context.BuildRealtimeGuidanceContext(
            new ExpeditionProgress
            {
                GameProgress = ProgressAfterFirstReset(),
            },
            new ExpeditionJournalBriefing(0, [], []),
            "Timber Hearth village Stranger ring",
            "Timber Hearth village",
            LoreRetrievalScope.BaseGameOnly);

        Assert.Contains("Retrieval scope: BaseGameOnly", guidance);
        Assert.Contains("TIMBER HEARTH", guidance);
        Assert.DoesNotContain("hidden ring world", guidance);
    }

    [Fact]
    public void RealtimeGuidanceUsesMixedRetrievalWhenLocationIsAmbiguous()
    {
        const string mixedCorpus = """
            TIMBER HEARTH
            Timber Hearth contains the village geysers.

            ECHOES OF THE EYE
            DLC reference boundary.

            THE STRANGER
            The Stranger contains a river.
            """;
        var context = new PrivateVisualLoreContext(mixedCorpus);

        var guidance = context.BuildRealtimeGuidanceContext(
            new ExpeditionProgress
            {
                GameProgress = ProgressAfterFirstReset(),
            },
            new ExpeditionJournalBriefing(0, [], []),
            "Timber Hearth geysers Stranger river",
            retrievalScope: LoreRetrievalScope.Mixed);

        Assert.Contains("Retrieval scope: Mixed", guidance);
        Assert.Contains("TIMBER HEARTH", guidance);
        Assert.Contains("THE STRANGER", guidance);
    }

    [Fact]
    public void FirstExpeditionDoesNotRetrievePrivateWalkthroughKnowledge()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var progress = new ExpeditionProgress
        {
            GameProgress = new AuthoritativeGameProgress
            {
                LoopCount = 1,
                FullTimeLoops = 0,
            },
        };

        var guidance = context.BuildRealtimeGuidanceContext(
            progress,
            new ExpeditionJournalBriefing(0, [], []),
            "The Stranger Forbidden Archive",
            "The Stranger");

        Assert.Contains("FIRST-EXPEDITION HARD LOCK", guidance);
        Assert.Contains("no reset has completed", guidance);
        Assert.DoesNotContain("hidden route that must never", guidance);
        Assert.DoesNotContain("A hidden ring world", guidance);
        Assert.Contains("No location section matched", guidance);
    }

    [Fact]
    public void FirstExpeditionConversationUsesAnExplicitEmptyJournal()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var progress = new ExpeditionProgress
        {
            GameProgress = new AuthoritativeGameProgress
            {
                LoopCount = 1,
                FullTimeLoops = 0,
                KnowsLaunchCodes = false,
                ShipLogFacts =
                [
                    new GameProgressFact(
                        "TH_VILLAGE_X1",
                        "TH_VILLAGE",
                        "The one and only Hearthian village.",
                        false,
                        0),
                ],
            },
        };

        var grounding = context.BuildTurnGroundingContext(
            progress,
            frameAttached: false,
            journal: ExpeditionJournalBriefing.Empty);
        var guidance = context.BuildRealtimeGuidanceContext(
            progress,
            ExpeditionJournalBriefing.Empty,
            "Who is this person?");

        Assert.Contains("FIRST-EXPEDITION HARD LOCK", grounding);
        Assert.Contains("FIRST-EXPEDITION HARD LOCK", guidance);
        Assert.Contains("The one and only Hearthian village", grounding);
        Assert.Contains("No additional confirmed journal entries", grounding);
        Assert.DoesNotContain("hidden route that must never", guidance);
    }

    [Fact]
    public void ContaminatedUnrevealedFactsNeverEnterDisclosureContext()
    {
        var context = new PrivateVisualLoreContext(Corpus);
        var progress = new ExpeditionProgress
        {
            GameProgress = new AuthoritativeGameProgress
            {
                LoopCount = 1,
                FullTimeLoops = 0,
                ShipLogFacts =
                [
                    new GameProgressFact(
                        "SECRET",
                        "ENDGAME",
                        "The hidden endgame solution.",
                        false,
                        -1),
                    new GameProgressFact(
                        "VISIBLE",
                        "VILLAGE",
                        "The village has a launch tower.",
                        false,
                        0),
                ],
            },
        };

        var grounding = context.BuildTurnGroundingContext(
            progress,
            frameAttached: true);
        var guidance = context.BuildRealtimeGuidanceContext(
            progress,
            new ExpeditionJournalBriefing(0, [], []),
            "hidden endgame solution");

        Assert.Contains("FIRST-EXPEDITION HARD LOCK", grounding);
        Assert.Contains("The village has a launch tower", grounding);
        Assert.DoesNotContain("The hidden endgame solution", grounding);
        Assert.DoesNotContain("The hidden endgame solution", guidance);
    }

    private static AuthoritativeGameProgress ProgressAfterFirstReset() =>
        new()
        {
            LoopCount = 2,
            FullTimeLoops = 1,
        };
}
