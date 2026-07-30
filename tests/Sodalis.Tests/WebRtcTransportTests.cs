using System.Reflection;
using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class WebRtcTransportTests
{
    [Fact]
    public void OwnedVoicePageAcceptsHostInjectedPcmOnWebRtcTrack()
    {
        var formType = typeof(WebRtcTransportBridge).GetNestedType(
            "HiddenWebRtcForm",
            BindingFlags.NonPublic);
        var pageField = formType?.GetField(
            "Page",
            BindingFlags.NonPublic | BindingFlags.Static);
        var page = Assert.IsType<string>(pageField?.GetRawConstantValue());

        Assert.Contains("input-audio", page);
        Assert.Contains("createBufferSource", page);
        Assert.Contains("inputDestination", page);
        Assert.Contains("output-muted", page);
        Assert.Contains("output-activity-sample", page);
        Assert.Contains("createDataChannel(\"oai-events\")", page);
        Assert.DoesNotContain("input_audio.append", page);
        Assert.Contains("control-event", page);
        Assert.Contains("eventChannel.send", page);
        Assert.Contains("control-event-received", page);
        Assert.NotNull(typeof(WebRtcTransportBridge)
            .GetMethod("ConfigureSemanticVadAsync"));
        Assert.NotNull(typeof(WebRtcTransportBridge)
            .GetMethod("ConfigureGroundingToolsAsync"));
        Assert.NotNull(typeof(WebRtcTransportBridge)
            .GetMethod("SubmitFunctionCallOutputAsync"));
        Assert.Null(typeof(WebRtcTransportBridge)
            .GetMethod("CancelOutputAsync"));
        Assert.DoesNotContain("response.cancel", page);
        Assert.DoesNotContain("output_audio_buffer.clear", page);
    }
}
