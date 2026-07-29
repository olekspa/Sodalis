using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class LocalSpeechOnsetDetectorTests
{
    [Fact]
    public void SustainedLocalSpeechPreemptsBeforeTranscriptCommit()
    {
        var detector = new LocalSpeechOnsetDetector();
        var now = DateTimeOffset.UtcNow;

        Assert.False(detector.Observe(0.1, 0.025, now));
        Assert.False(
            detector.Observe(
                0.1,
                0.025,
                now.AddMilliseconds(50)));
        Assert.True(
            detector.Observe(
                0.1,
                0.025,
                now.AddMilliseconds(100)));
        Assert.False(
            detector.Observe(
                0.1,
                0.025,
                now.AddMilliseconds(150)));
    }

    [Fact]
    public void BriefNoiseDoesNotPreemptAutomaticSpeech()
    {
        var detector = new LocalSpeechOnsetDetector();
        var now = DateTimeOffset.UtcNow;

        Assert.False(detector.Observe(0.1, 0.025, now));
        Assert.False(
            detector.Observe(
                0,
                0.025,
                now.AddMilliseconds(250)));
        Assert.False(
            detector.Observe(
                0.1,
                0.025,
                now.AddMilliseconds(300)));
    }
}
