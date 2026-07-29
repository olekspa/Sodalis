using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class OutputActivityStabilizerTests
{
    [Fact]
    public void NaturalPausesDoNotSplitOneSpokenTurn()
    {
        var stabilizer = new OutputActivityStabilizer(quietSamplesRequired: 8);

        Assert.True(stabilizer.Observe(sampleActive: true));
        for (var index = 0; index < 7; index++)
        {
            Assert.Null(stabilizer.Observe(sampleActive: false));
        }

        Assert.Null(stabilizer.Observe(sampleActive: true));
        Assert.True(stabilizer.Active);
    }

    [Fact]
    public void SustainedQuietCompletesTheSpokenTurnOnce()
    {
        var stabilizer = new OutputActivityStabilizer(quietSamplesRequired: 3);

        Assert.True(stabilizer.Observe(sampleActive: true));
        Assert.Null(stabilizer.Observe(sampleActive: false));
        Assert.Null(stabilizer.Observe(sampleActive: false));
        Assert.False(stabilizer.Observe(sampleActive: false));
        Assert.Null(stabilizer.Observe(sampleActive: false));
        Assert.False(stabilizer.Active);
    }

    [Fact]
    public void ResetOnlyReportsARealActiveToIdleTransition()
    {
        var stabilizer = new OutputActivityStabilizer();

        Assert.Null(stabilizer.Reset());
        Assert.True(stabilizer.Observe(sampleActive: true));
        Assert.False(stabilizer.Reset());
        Assert.Null(stabilizer.Reset());
    }
}
