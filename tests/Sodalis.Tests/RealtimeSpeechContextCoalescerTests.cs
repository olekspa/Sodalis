using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class RealtimeSpeechContextCoalescerTests
{
    [Fact]
    public void LocalAndServerSpeechSignalsShareOneContextAppend()
    {
        var coalescer = new RealtimeSpeechContextCoalescer();
        var now = DateTimeOffset.UtcNow;

        Assert.True(coalescer.ShouldAppend("local-traveler-speech", now));
        Assert.False(
            coalescer.ShouldAppend(
                "traveler-speech",
                now.AddMilliseconds(400)));
        Assert.True(
            coalescer.ShouldAppend(
                "traveler-speech",
                now.AddSeconds(2)));
    }

    [Fact]
    public void NonSpeechEventsAreNeverCoalesced()
    {
        var coalescer = new RealtimeSpeechContextCoalescer();
        var now = DateTimeOffset.UtcNow;

        Assert.True(coalescer.ShouldAppend("event:DISCOVERY", now));
        Assert.True(coalescer.ShouldAppend("event:DISCOVERY", now));
    }
}
