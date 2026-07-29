using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class InvestigationAudioCompletionPolicyTests
{
    [Fact]
    public void StaleRealtimeAudioCannotEndInvestigationProtection()
    {
        Assert.False(
            InvestigationAudioCompletionPolicy.ShouldEndProtection(
                VoiceFloorOwner.Investigation,
                fillerOwnsFloor: false,
                staleSpeechDrained: false,
                completedAudioId: "realtime-0",
                floorCorrelationId: "investigation-turn"));
    }

    [Fact]
    public void MatchingInvestigationAudioEndsProtection()
    {
        Assert.True(
            InvestigationAudioCompletionPolicy.ShouldEndProtection(
                VoiceFloorOwner.Investigation,
                fillerOwnsFloor: false,
                staleSpeechDrained: false,
                completedAudioId: "investigation-turn",
                floorCorrelationId: "investigation-turn"));
    }

    [Fact]
    public void FillerCompletionKeepsInvestigationProtected()
    {
        Assert.False(
            InvestigationAudioCompletionPolicy.ShouldEndProtection(
                VoiceFloorOwner.Investigation,
                fillerOwnsFloor: true,
                staleSpeechDrained: false,
                completedAudioId: "investigation-turn",
                floorCorrelationId: "investigation-turn"));
    }

    [Fact]
    public void DrainedAutomaticSpeechCannotEndInvestigationProtection()
    {
        Assert.False(
            InvestigationAudioCompletionPolicy.ShouldEndProtection(
                VoiceFloorOwner.Investigation,
                fillerOwnsFloor: false,
                staleSpeechDrained: true,
                completedAudioId: "investigation-turn",
                floorCorrelationId: "investigation-turn"));
    }
}
