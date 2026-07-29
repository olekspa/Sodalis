using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class StaleSpeechDrainTrackerTests
{
    [Fact]
    public void QueuedSpeechRemainsPendingUntilMutedPlaybackDrains()
    {
        var tracker = new StaleSpeechDrainTracker();

        Assert.True(tracker.Mark("heartbeat", outputActive: false));
        Assert.True(tracker.Pending);
        Assert.Null(tracker.ObserveOutputActivity(active: false));
        Assert.Null(tracker.ObserveOutputActivity(active: true));
        Assert.Equal(
            "heartbeat",
            tracker.ObserveOutputActivity(active: false));
        Assert.False(tracker.Pending);
    }

    [Fact]
    public void CancelledAppendNeverLeavesAStaleDrainWait()
    {
        var tracker = new StaleSpeechDrainTracker();

        tracker.Mark("heartbeat", outputActive: false);

        Assert.True(tracker.Cancel("heartbeat"));
        Assert.False(tracker.Pending);
    }
}
