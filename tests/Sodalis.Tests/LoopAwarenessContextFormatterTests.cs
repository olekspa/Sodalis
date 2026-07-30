using Sodalis.Telemetry;

namespace Sodalis.Tests;

public sealed class LoopAwarenessContextFormatterTests
{
    [Fact]
    public void MissingProgressConservativelyLocksLoopKnowledge()
    {
        var context = LoopAwarenessContextFormatter.Format(null);

        Assert.Contains("LOOP AWARENESS — LOCKED", context);
        Assert.Contains("overrides lore, journals, stored memories", context);
    }

    [Fact]
    public void FirstLoopLocksLoopKnowledge()
    {
        var context = LoopAwarenessContextFormatter.Format(Progress(0, 0));

        Assert.Contains("LOOP AWARENESS — LOCKED", context);
        Assert.False(LoopAwarenessContextFormatter.IsUnlocked(Progress(0, 0)));
    }

    [Fact]
    public void FirstResetUnlocksLoopKnowledge()
    {
        var context = LoopAwarenessContextFormatter.Format(Progress(1, 0));

        Assert.Contains("LOOP AWARENESS — UNLOCKED", context);
        Assert.Contains("receiver's carried memory imprint", context);
        Assert.True(LoopAwarenessContextFormatter.IsUnlocked(Progress(1, 0)));
    }

    [Fact]
    public void UnloadedSaveNeverUnlocksFromStaleCounters()
    {
        var progress = Progress(4, 3) with { SaveLoaded = false };

        Assert.False(LoopAwarenessContextFormatter.IsUnlocked(progress));
    }

    private static TelemetryPlayerProgress Progress(
        int loopCount,
        uint fullTimeLoops) =>
        new(
            1,
            1,
            DateTimeOffset.UtcNow,
            true,
            "profile",
            "Traveler",
            "1",
            loopCount,
            fullTimeLoops,
            false,
            false,
            [],
            [],
            []);
}
