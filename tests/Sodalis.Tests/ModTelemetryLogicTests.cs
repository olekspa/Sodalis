using Newtonsoft.Json.Linq;
using OuterWildsTelemetry.Events;
using OuterWildsTelemetry.State;
using OuterWildsTelemetry.Trackers;

namespace Sodalis.Tests;

public sealed class ModTelemetryLogicTests
{
    [Theory]
    [InlineData("Sector_MeltwaterDistrict", "Sector Meltwater District")]
    [InlineData("NomaiWall_Text-Arc", "Nomai Wall Text Arc")]
    [InlineData("ProbeLauncher(Clone)", "Probe Launcher(Clone)")]
    public void ReadableNameNormalizationSplitsTechnicalIdentifiers(
        string input,
        string expected)
    {
        Assert.Equal(expected, ReadableNameNormalizer.Humanize(input));
    }

    [Fact]
    public void InteractionPromptBecomesReadableSemanticTarget()
    {
        var prompt = InteractionSemantics.CleanPrompt(
            "<CMD> Roast Marshmallow");

        Assert.Equal("Roast Marshmallow", prompt);
        Assert.Equal("CAMPFIRE", InteractionSemantics.Category(prompt));
        Assert.Equal("Campfire", InteractionSemantics.Name(prompt));
        Assert.True(InteractionSemantics.IsGenericObjectName("Attach Point"));
    }

    [Theory]
    [InlineData("DarkMatterBubbleController", "HAZARD", "Ghost Matter")]
    [InlineData("DreamCampfire", "CAMPFIRE", "Campfire")]
    [InlineData("DreamLanternItem", "ARTIFACT", "Artifact")]
    [InlineData("SlideReelSocket", "SLIDE_REEL", "Slide Reel")]
    [InlineData("SingleSlideProjector", "PROJECTION_DEVICE", "Slide Projector")]
    [InlineData("MindProjectorTrigger", "PROJECTION_DEVICE", "Projection Device")]
    [InlineData("VisionTorchItem", "PROJECTION_DEVICE", "Vision Torch")]
    [InlineData("WarpCoreItem", "WARP_CORE", "Warp Core")]
    public void SemanticRegistryRecognizesImportantWorldObjects(
        string componentName,
        string expectedCategory,
        string expectedName)
    {
        var match = SemanticObjectRegistry.Match(
            new[] { componentName },
            Array.Empty<string>(),
            null);

        Assert.NotNull(match);
        Assert.Equal(expectedCategory, match.Category);
        Assert.Equal(expectedName, match.Name);
        Assert.Equal("semantic component registry", match.Basis);
    }

    [Fact]
    public void SemanticRegistryRecognizesGhostMatterFromColliderHierarchy()
    {
        var match = SemanticObjectRegistry.Match(
            new[] { "SphereCollider" },
            new[] { "DarkMatterVolume" },
            null);

        Assert.NotNull(match);
        Assert.Equal("HAZARD", match.Category);
        Assert.Equal("Ghost Matter", match.Name);
        Assert.Equal("semantic hierarchy registry", match.Basis);
    }

    [Fact]
    public void SnapshotSerializationUsesVersionedCamelCaseEnvelope()
    {
        var snapshot = Snapshot(4, loop: 3, location: "Village");

        var json = JObject.Parse(TelemetryJson.Serialize("snapshot", snapshot));

        Assert.Equal("snapshot", json["kind"]!.Value<string>());
        Assert.Equal(2, json["payload"]!["protocolVersion"]!.Value<int>());
        Assert.Equal(4, json["payload"]!["sequence"]!.Value<long>());
        Assert.Equal("Village", json["payload"]!["location"]!["subsector"]!.Value<string>());
    }

    [Fact]
    public void EventDetectorEmitsTransitionsOnceAndDeduplicatesStableState()
    {
        var detector = new EventDetector();
        _ = detector.Compare(Snapshot(1, loop: 3, location: "Village")).ToArray();

        var changed = Snapshot(2, loop: 4, location: "Launch Tower");
        changed.Player.HealthPercent = 80;
        var events = detector.Compare(changed).ToArray();
        var unchanged = detector.Compare(Snapshot(3, loop: 4, location: "Launch Tower"))
            .ToArray();

        Assert.Contains(events, item => item.Type == "LOOP_ENDED");
        Assert.Contains(events, item => item.Type == "LOOP_STARTED");
        Assert.Contains(events, item => item.Type == "LOCATION_CHANGED");
        Assert.Contains(events, item => item.Type == "PLAYER_DAMAGED");
        Assert.Empty(unchanged);
    }

    [Fact]
    public void EventDetectorTracksDetailedAreaAndSectorPathChanges()
    {
        var detector = new EventDetector();
        var initial = Snapshot(1, loop: 3, location: "Dream World");
        initial.Location.Area = "Dream region linked to River Lowlands";
        initial.Location.Sectors = new List<string> { "Dream World", "Forest" };
        _ = detector.Compare(initial).ToArray();

        var moved = Snapshot(2, loop: 3, location: "Dream World");
        moved.Location.Area = "Dream region linked to Hidden Gorge";
        moved.Location.AreaBasis = "nearest dream district anchor; approximate";
        moved.Location.DreamEntryArea = "Hidden Gorge";
        moved.Location.Sectors = new List<string> { "Dream World", "Canyon" };

        var locationEvent = Assert.Single(
            detector.Compare(moved),
            item => item.Type == "LOCATION_CHANGED");

        Assert.Equal(
            "Dream region linked to Hidden Gorge",
            locationEvent.Data["area"]);
        Assert.Equal("Hidden Gorge", locationEvent.Data["dreamEntryArea"]);
        Assert.Equal(
            new List<string> { "Dream World", "Canyon" },
            locationEvent.Data["sectorPath"]);
    }

    [Fact]
    public void LookTargetRequiresConfiguredStableDuration()
    {
        var filter = new StableLookTargetFilter();
        var first = new LookTargetReading { Category = "NPC", Name = "Slate" };
        var second = new LookTargetReading { Category = "CONTROL", Name = "Elevator" };

        Assert.Null(filter.Observe(first, 0f, 350));
        Assert.Null(filter.Observe(first, 0.34f, 350));
        Assert.Same(first, filter.Observe(first, 0.36f, 350));
        Assert.Same(first, filter.Observe(second, 0.50f, 350));
        Assert.Same(second, filter.Observe(second, 0.86f, 350));
    }

    [Fact]
    public void MajorWorldTrackerEmitsEachObservedTransitionOnce()
    {
        var events = new List<TelemetryEvent>();
        var tracker = new MajorWorldEventTracker(events.Add);
        var initial = Snapshot(1, loop: 3, location: "Village");
        initial.Loop.EndTimesStarted = false;
        initial.Loop.SupernovaStarted = false;
        tracker.Initialize();
        tracker.Update(initial);

        var endTimes = Snapshot(2, loop: 3, location: "Village");
        endTimes.Loop.EndTimesStarted = true;
        endTimes.Loop.SupernovaStarted = false;
        tracker.Update(endTimes);
        tracker.Update(endTimes);

        var supernova = Snapshot(3, loop: 3, location: "Village");
        supernova.Loop.EndTimesStarted = true;
        supernova.Loop.SupernovaStarted = true;
        tracker.Update(supernova);

        Assert.Collection(
            events,
            item => Assert.Equal(
                "END_TIMES_STARTED",
                item.Data["event"]),
            item => Assert.Equal(
                "SUPERNOVA_STARTED",
                item.Data["event"]));
    }

    private static GameStateSnapshot Snapshot(
        long sequence,
        int loop,
        string location) =>
        new GameStateSnapshot
        {
            Sequence = sequence,
            TimestampUtc = DateTime.UtcNow,
            Game = new GameSnapshot { Scene = "SolarSystem", Paused = false },
            Loop = new LoopSnapshot { Number = loop, ElapsedSeconds = 10 },
            Location = new LocationSnapshot
            {
                AstroObject = "Timber Hearth",
                Sector = "Timber Hearth",
                Subsector = location,
                Sectors = new List<string> { location },
            },
            Player = new PlayerSnapshot
            {
                Alive = true,
                HealthPercent = 100,
                InsideShip = false,
                WearingSuit = false,
            },
            Ship = new ShipSnapshot { DamagedComponents = new List<string>() },
            Tools = new ToolSnapshot { ActiveTool = "None" },
            Interaction = new InteractionSnapshot { DialogueActive = false },
        };
}
