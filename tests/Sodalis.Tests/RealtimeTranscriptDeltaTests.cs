using System.Text.Json;
using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class RealtimeTranscriptDeltaTests
{
    [Theory]
    [InlineData("""{"role":"user","text":"please investigate"}""")]
    [InlineData("""{"role":"user","delta":"please investigate"}""")]
    [InlineData(
        """{"delta":{"role":"user","transcript":"please investigate"}}""")]
    [InlineData(
        """{"item":{"role":"user","text":"please investigate"}}""")]
    public void ReadsSupportedUserDeltaShapes(string json)
    {
        using var document = JsonDocument.Parse(json);

        Assert.True(
            RealtimeTranscriptDelta.TryGetUserText(
                document.RootElement,
                travelerSpeechIsActive: false,
                out var text));
        Assert.Equal("please investigate", text);
    }

    [Fact]
    public void AcceptsRolelessDeltaOnlyDuringTravelerSpeech()
    {
        using var document = JsonDocument.Parse(
            """{"delta":"please investigate"}""");

        Assert.False(
            RealtimeTranscriptDelta.TryGetUserText(
                document.RootElement,
                travelerSpeechIsActive: false,
                out _));
        Assert.True(
            RealtimeTranscriptDelta.TryGetUserText(
                document.RootElement,
                travelerSpeechIsActive: true,
                out var text));
        Assert.Equal("please investigate", text);
    }

    [Fact]
    public void RejectsAssistantDelta()
    {
        using var document = JsonDocument.Parse(
            """{"role":"assistant","delta":"investigate"}""");

        Assert.False(
            RealtimeTranscriptDelta.TryGetUserText(
                document.RootElement,
                travelerSpeechIsActive: true,
                out _));
    }
}
