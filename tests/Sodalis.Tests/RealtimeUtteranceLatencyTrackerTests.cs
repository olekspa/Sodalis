using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class RealtimeUtteranceLatencyTrackerTests
{
    [Fact]
    public void CorrelatesOnsetVadTranscriptResponseAndFirstAudio()
    {
        var tracker = new RealtimeUtteranceLatencyTracker();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");
        var correlationId = tracker.ObserveLocalOnset(started);

        Assert.Equal(
            correlationId,
            tracker.ObserveServerSpeechStarted(started.AddMilliseconds(100)));
        Assert.Equal(
            correlationId,
            tracker.ObserveServerSpeechStopped(started.AddMilliseconds(600)));
        Assert.Equal(
            correlationId,
            tracker.ObserveTranscriptCommitted(started.AddMilliseconds(800)));
        Assert.Equal(
            correlationId,
            tracker.ObserveResponseCreated(
                started.AddMilliseconds(900),
                "response-1"));

        var snapshot = tracker.ObserveAudioStarted(
            started.AddMilliseconds(1_300));

        Assert.NotNull(snapshot);
        Assert.Equal(correlationId, snapshot.CorrelationId);
        Assert.Equal("response-1", snapshot.ResponseId);
        Assert.Equal(1_300, snapshot.LocalOnsetToAudioMilliseconds);
        Assert.Equal(1_200, snapshot.ServerSpeechStartToAudioMilliseconds);
        Assert.Equal(700, snapshot.ServerSpeechStopToAudioMilliseconds);
        Assert.Equal(500, snapshot.TranscriptToAudioMilliseconds);
    }
}
