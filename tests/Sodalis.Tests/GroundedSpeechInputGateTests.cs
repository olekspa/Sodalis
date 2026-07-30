using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class GroundedSpeechInputGateTests
{
    [Fact]
    public void UnprotectedInputPassesImmediately()
    {
        var gate = new GroundedSpeechInputGate();
        var chunk = new byte[] { 1 };

        var result = gate.Process(
            chunk,
            peak: 0,
            activityThreshold: 0.025,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(500));

        Assert.Same(chunk, Assert.Single(result.Chunks));
        Assert.False(result.BargeInGrantedNow);
    }

    [Fact]
    public void ActiveReflectsProtectionLifecycle()
    {
        var gate = new GroundedSpeechInputGate();

        Assert.False(gate.Active);
        gate.Begin(allowBargeIn: false);
        Assert.True(gate.Active);
        gate.ObserveOutputActivity(active: true);
        gate.ObserveOutputActivity(active: false);
        Assert.False(gate.Active);
    }

    [Fact]
    public void BriefNoiseIsDiscardedWhileGroundedSpeechOwnsTheFloor()
    {
        var gate = new GroundedSpeechInputGate();
        gate.Begin();
        var now = DateTimeOffset.UtcNow;

        var noise = gate.Process(
            new byte[] { 1 },
            peak: 0.1,
            activityThreshold: 0.025,
            now,
            TimeSpan.FromMilliseconds(500));
        var silence = gate.Process(
            new byte[] { 2 },
            peak: 0,
            activityThreshold: 0.025,
            now + TimeSpan.FromMilliseconds(250),
            TimeSpan.FromMilliseconds(500));

        Assert.Empty(noise.Chunks);
        Assert.Empty(silence.Chunks);
    }

    [Fact]
    public void SustainedSpeechReleasesBufferedPhraseAndOpensBargeIn()
    {
        var gate = new GroundedSpeechInputGate();
        gate.Begin();
        var now = DateTimeOffset.UtcNow;
        GroundedSpeechInputDecision result =
            new([], BargeInGrantedNow: false);

        for (var index = 0; index <= 5; index++)
        {
            result = gate.Process(
                new[] { (byte)index },
                peak: 0.1,
                activityThreshold: 0.025,
                now + TimeSpan.FromMilliseconds(index * 100),
                TimeSpan.FromMilliseconds(500));
        }

        Assert.True(result.BargeInGrantedNow);
        Assert.Equal(6, result.Chunks.Count);

        var following = new byte[] { 99 };
        var afterGrant = gate.Process(
            following,
            peak: 0,
            activityThreshold: 0.025,
            now + TimeSpan.FromMilliseconds(600),
            TimeSpan.FromMilliseconds(500));
        Assert.Same(following, Assert.Single(afterGrant.Chunks));
    }

    [Fact]
    public void ProtectionEndsAfterObservedGroundedOutputFinishes()
    {
        var gate = new GroundedSpeechInputGate();
        gate.Begin();
        gate.ObserveOutputActivity(active: true);
        gate.ObserveOutputActivity(active: false);
        var chunk = new byte[] { 7 };

        var result = gate.Process(
            chunk,
            peak: 0,
            activityThreshold: 0.025,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(500));

        Assert.Same(chunk, Assert.Single(result.Chunks));
    }

    [Fact]
    public void NonInterruptibleSpeechNeverOpensBargeIn()
    {
        var gate = new GroundedSpeechInputGate();
        gate.Begin(allowBargeIn: false);
        var now = DateTimeOffset.UtcNow;

        GroundedSpeechInputDecision result =
            new([], BargeInGrantedNow: false);
        for (var index = 0; index <= 20; index++)
        {
            result = gate.Process(
                new[] { (byte)index },
                peak: 0.1,
                activityThreshold: 0.025,
                now + TimeSpan.FromMilliseconds(index * 100),
                TimeSpan.FromMilliseconds(500));
        }

        Assert.Empty(result.Chunks);
        Assert.False(result.BargeInGrantedNow);
    }

    [Fact]
    public void CommittedHeartbeatRequiresLongerSustainedSpeech()
    {
        var gate = new GroundedSpeechInputGate();
        gate.Begin(
            minimumBargeInHold: TimeSpan.FromMilliseconds(1500));
        var now = DateTimeOffset.UtcNow;
        GroundedSpeechInputDecision result =
            new([], BargeInGrantedNow: false);

        for (var index = 0; index <= 10; index++)
        {
            result = gate.Process(
                new[] { (byte)index },
                peak: 0.1,
                activityThreshold: 0.025,
                now + TimeSpan.FromMilliseconds(index * 100),
                TimeSpan.FromMilliseconds(500));
        }

        Assert.False(result.BargeInGrantedNow);

        for (var index = 11; index <= 15; index++)
        {
            result = gate.Process(
                new[] { (byte)index },
                peak: 0.1,
                activityThreshold: 0.025,
                now + TimeSpan.FromMilliseconds(index * 100),
                TimeSpan.FromMilliseconds(500));
        }

        Assert.True(result.BargeInGrantedNow);
        Assert.Equal(16, result.Chunks.Count);
    }

    [Fact]
    public void InvestigationProtectionSurvivesUnrelatedOutputCompletion()
    {
        var gate = new GroundedSpeechInputGate();
        gate.Begin(
            allowBargeIn: false,
            endOnOutputCompletion: false);
        gate.ObserveOutputActivity(active: true);
        gate.ObserveOutputActivity(active: false);

        var result = gate.Process(
            new byte[] { 1 },
            peak: 0.1,
            activityThreshold: 0.025,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(500));

        Assert.Empty(result.Chunks);
        Assert.False(result.BargeInGrantedNow);
    }

    [Fact]
    public void LocalOnsetPreemptionReleasesBufferedTravelerAudio()
    {
        var gate = new GroundedSpeechInputGate();
        gate.Begin(
            minimumBargeInHold: TimeSpan.FromMilliseconds(1500));
        var now = DateTimeOffset.UtcNow;

        gate.Process(
            new byte[] { 1 },
            peak: 0.1,
            activityThreshold: 0.025,
            now,
            TimeSpan.FromMilliseconds(500));
        gate.Process(
            new byte[] { 2 },
            peak: 0.1,
            activityThreshold: 0.025,
            now.AddMilliseconds(50),
            TimeSpan.FromMilliseconds(500));

        Assert.Equal(
            [new byte[] { 1 }, new byte[] { 2 }],
            gate.ForceOpen());
        var next = new byte[] { 3 };
        Assert.Same(
            next,
            Assert.Single(
                gate.Process(
                    next,
                    peak: 0.1,
                    activityThreshold: 0.025,
                    now.AddMilliseconds(100),
                    TimeSpan.FromMilliseconds(500)).Chunks));
    }
}
