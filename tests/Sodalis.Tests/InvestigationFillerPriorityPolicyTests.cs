using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class InvestigationFillerPriorityPolicyTests
{
    [Theory]
    [InlineData("investigate", true)]
    [InlineData("Mica, investigate this", true)]
    [InlineData("inves", false)]
    [InlineData("investigating", false)]
    [InlineData("look at this", false)]
    public void StartsOnlyForDebouncedExactInvestigation(
        string transcript,
        bool expected)
    {
        Assert.Equal(
            expected,
            InvestigationFillerPriorityPolicy
                .ShouldStartFromProvisionalTranscript(
                    provisionalMuteActive: true,
                    transcript,
                    fillerAlreadyInProgress: false));
    }

    [Fact]
    public void ExistingFillerOrReleasedMutePreventsDuplicateStart()
    {
        Assert.False(
            InvestigationFillerPriorityPolicy
                .ShouldStartFromProvisionalTranscript(
                    provisionalMuteActive: false,
                    "investigate",
                    fillerAlreadyInProgress: false));
        Assert.False(
            InvestigationFillerPriorityPolicy
                .ShouldStartFromProvisionalTranscript(
                    provisionalMuteActive: true,
                    "investigate",
                    fillerAlreadyInProgress: true));
    }
}
