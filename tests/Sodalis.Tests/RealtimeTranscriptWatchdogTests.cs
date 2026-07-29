using Sodalis.Codex;

namespace Sodalis.Tests;

public sealed class RealtimeTranscriptWatchdogTests
{
    [Fact]
    public void RecoversAfterRepeatedLocalSpeechWithoutServerEvents()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        watchdog.ObserveLocalSpeech(started);
        watchdog.ObserveLocalSpeech(started.AddSeconds(3));
        watchdog.ObserveLocalSpeech(started.AddSeconds(7));

        Assert.True(watchdog.ShouldRecover(
            started.AddSeconds(8),
            microphoneActive: false));
        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(9),
            microphoneActive: false));
    }

    [Fact]
    public void ServerSpeechClearsPendingRecovery()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        watchdog.ObserveLocalSpeech(started);
        watchdog.ObserveLocalSpeech(started.AddSeconds(2));
        watchdog.ObserveLocalSpeech(started.AddSeconds(4));
        watchdog.ObserveServerSpeechOrTranscript();

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(12),
            microphoneActive: false));
    }

    [Fact]
    public void DoesNotRecoverWhileTravelerIsStillSpeaking()
    {
        var watchdog = new RealtimeTranscriptWatchdog();
        var started = DateTimeOffset.Parse("2026-07-29T22:29:40Z");

        watchdog.ObserveLocalSpeech(started);
        watchdog.ObserveLocalSpeech(started.AddSeconds(3));
        watchdog.ObserveLocalSpeech(started.AddSeconds(6));

        Assert.False(watchdog.ShouldRecover(
            started.AddSeconds(10),
            microphoneActive: true));
    }
}
