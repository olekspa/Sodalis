using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class OwnedVoiceModelTests
{
    [Fact]
    public void OwnedVoicePinsLowLatencyMicaProfile()
    {
        Assert.Equal("gpt-5.6-sol", SodalisOwnedVoiceService.IntelligenceModel);
        Assert.Equal(
            "low",
            SodalisOwnedVoiceService.IntelligenceReasoningEffort);
    }
}
