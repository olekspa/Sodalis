using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class RealtimeTranscriptWatchdogTests
{
    [Fact]
    public void RecoversAfterRepeatedLocalSpeechWithoutServerEvents()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        watchdog.ObserveLocalSpeech(started, 0);
        watchdog.ObserveLocalSpeech(started.AddSeconds(4), 1_000);
        watchdog.ObserveLocalSpeech(started.AddSeconds(8), 2_000);
        watchdog.ObserveLocalSpeech(started.AddSeconds(12), 3_000);
        watchdog.ObserveLocalSpeech(started.AddSeconds(18), 4_000);
        watchdog.ObserveInputForwarded(started.AddSeconds(18), 5_000);

        Assert.True(watchdog.ShouldRecover(
            started.AddSeconds(20),
            microphoneActive: false,
            transportConnected: true));
        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(21),
            microphoneActive: false,
            transportConnected: true));
    }

    [Fact]
    public void ServerSpeechClearsPendingRecovery()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        ObserveSpeechWithForwardedAudio(watchdog, started, 0);
        ObserveSpeechWithForwardedAudio(watchdog, started, 2);
        ObserveSpeechWithForwardedAudio(watchdog, started, 4);
        ObserveSpeechWithForwardedAudio(watchdog, started, 6);
        ObserveSpeechWithForwardedAudio(watchdog, started, 8);
        watchdog.ObserveServerSpeechOrTranscript();

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(12),
            microphoneActive: false,
            transportConnected: true));
    }

    [Fact]
    public void AssistantTranscriptActivityClearsLocalOnsetsWithoutUserVad()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-30T19:44:02Z");

        for (var seconds = 0; seconds <= 24; seconds += 6)
        {
            ObserveSpeechWithForwardedAudio(watchdog, started, seconds);

            // The backend can respond to forwarded microphone audio without
            // emitting a user VAD or transcript event. Its assistant transcript
            // still proves that the realtime path is responsive.
            watchdog.ObserveServerSpeechOrTranscript();
        }

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(27),
            microphoneActive: false,
            transportConnected: true));
    }

    [Fact]
    public void DoesNotRecoverWhileTravelerIsStillSpeaking()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        ObserveSpeechWithForwardedAudio(watchdog, started, 0);
        ObserveSpeechWithForwardedAudio(watchdog, started, 3);
        ObserveSpeechWithForwardedAudio(watchdog, started, 6);
        ObserveSpeechWithForwardedAudio(watchdog, started, 12);
        ObserveSpeechWithForwardedAudio(watchdog, started, 18);

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(20),
            microphoneActive: true,
            transportConnected: true));
    }

    [Fact]
    public void BriefLocalOnlyDetectionsDoNotRebuildRealtimeVoice()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        ObserveSpeechWithForwardedAudio(watchdog, started, 0);
        ObserveSpeechWithForwardedAudio(watchdog, started, 3);
        ObserveSpeechWithForwardedAudio(watchdog, started, 8);

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(30),
            microphoneActive: false,
            transportConnected: true));
    }

    [Fact]
    public void RecoveryWaitsForAQuietEndToTheOutage()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        ObserveSpeechWithForwardedAudio(watchdog, started, 0);
        ObserveSpeechWithForwardedAudio(watchdog, started, 5);
        ObserveSpeechWithForwardedAudio(watchdog, started, 10);
        ObserveSpeechWithForwardedAudio(watchdog, started, 15);
        ObserveSpeechWithForwardedAudio(watchdog, started, 20);

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(21),
            microphoneActive: false,
            transportConnected: true));
        Assert.True(watchdog.ShouldRecover(
            started.AddSeconds(22),
            microphoneActive: false,
            transportConnected: true));
    }

    [Fact]
    public void OnsetsAloneDoNotTriggerRecoveryWithoutForwardedAudio()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        for (var seconds = 0; seconds <= 20; seconds += 5)
        {
            watchdog.ObserveLocalSpeech(started.AddSeconds(seconds), 0);
        }

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(22),
            microphoneActive: false,
            transportConnected: true));
    }

    private static void ObserveSpeechWithForwardedAudio(
        RealtimeTranscriptWatchdog watchdog,
        DateTimeOffset started,
        int seconds)
    {
        var now = started.AddSeconds(seconds);
        var bytes = (seconds + 1L) * 1_000;
        watchdog.ObserveLocalSpeech(now, bytes - 500);
        watchdog.ObserveInputForwarded(now, bytes);
    }
}
