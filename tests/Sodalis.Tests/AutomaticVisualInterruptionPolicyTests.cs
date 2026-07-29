using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class AutomaticVisualInterruptionPolicyTests
{
    [Fact]
    public void ReadyResponseKeepsItsCommittedFloor()
    {
        Assert.True(
            AutomaticVisualInterruptionPolicy.ShouldProtect(
                responseReady: true,
                visualRequest: false,
                transcriptWordCount: 8,
                preparationTime: TimeSpan.Zero,
                commitAfter: TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void FreshExplicitVisualRequestPreemptsUnreadyAutomaticTurn()
    {
        Assert.False(
            AutomaticVisualInterruptionPolicy.ShouldProtect(
                responseReady: false,
                visualRequest: true,
                transcriptWordCount: 4,
                preparationTime: TimeSpan.FromSeconds(8),
                commitAfter: TimeSpan.FromSeconds(5)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ShortUtteranceDoesNotPreemptAfterCommitPoint(int wordCount)
    {
        Assert.True(
            AutomaticVisualInterruptionPolicy.ShouldProtect(
                responseReady: false,
                visualRequest: false,
                transcriptWordCount: wordCount,
                preparationTime: TimeSpan.FromSeconds(6),
                commitAfter: TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void ShortUtterancePreemptsBeforeCommitPoint()
    {
        Assert.False(
            AutomaticVisualInterruptionPolicy.ShouldProtect(
                responseReady: false,
                visualRequest: false,
                transcriptWordCount: 2,
                preparationTime: TimeSpan.FromSeconds(3),
                commitAfter: TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void MeaningfulSpeechPreemptsAfterOldCommitPoint()
    {
        Assert.False(
            AutomaticVisualInterruptionPolicy.ShouldProtect(
                responseReady: false,
                visualRequest: false,
                transcriptWordCount: 4,
                preparationTime: TimeSpan.FromSeconds(6),
                commitAfter: TimeSpan.FromSeconds(5)));
    }
}
