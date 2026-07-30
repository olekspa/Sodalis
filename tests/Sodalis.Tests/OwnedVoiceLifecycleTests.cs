using System.Reflection;
using System.Text.Json;
using Sodalis.Codex;
using Sodalis.Configuration;
using Sodalis.Diagnostics;

namespace Sodalis.Tests;

public sealed class OwnedVoiceLifecycleTests
{
    [Fact]
    public async Task RealtimeCloseCleansUpAndRaisesUnexpectedStop()
    {
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "Sodalis.Tests",
            Guid.NewGuid().ToString("N"));
        var paths = new AppPaths(
            AppContext.BaseDirectory,
            dataDirectory);
        var service = new SodalisOwnedVoiceService(
            new AppSettings(),
            paths,
            null!,
            null!,
            null!,
            null!,
            new AppLog(paths, "owned-voice-lifecycle-test"));
        var stopped = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        service.UnexpectedlyStopped += (_, eventArgs) =>
            stopped.TrySetResult(eventArgs.Message);

        SetPrivateField(service, "_threadId", "thread-1");
        var initialStatus = service.GetStatus() with
        {
            Running = true,
            ThreadId = "thread-1",
        };
        SetPrivateField(service, "_status", initialStatus);

        InvokeNotification(
            service,
            "thread/realtime/error",
            """
            {"threadId":"thread-1","message":"unsupported realtime control"}
            """);
        InvokeNotification(
            service,
            "thread/realtime/closed",
            """
            {"threadId":"thread-1"}
            """);

        var reason = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3));

        Assert.Equal("unsupported realtime control", reason);
        Assert.False(service.GetStatus().Running);
        Assert.Equal("unsupported realtime control", service.GetStatus().LastError);
        Assert.Null(GetPrivateField(service, "_threadId"));

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task GroundedWorkerTurnIsNeverRelayedAsRealtimeDelegation()
    {
        var (service, dataDirectory) = CreateService();
        SetPrivateField(service, "_threadId", "voice-thread");
        SetPrivateField(service, "_groundedThreadId", "grounded-thread");

        InvokeNotification(
            service,
            "turn/started",
            """
            {"threadId":"grounded-thread","turn":{"id":"grounded-turn"}}
            """);

        var tracker = Assert.IsType<GroundedTurnResponseTracker>(
            GetPrivateField(service, "_turnResponses"));
        Assert.False(tracker.TryBeginDelegatedRelay("grounded-turn"));
        Assert.Empty(GetActiveVoiceTurns(service));

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task PendingVisualRequestSuppressesCompetingVoiceHandoff()
    {
        var (service, dataDirectory) = CreateService();
        SetPrivateField(service, "_threadId", "voice-thread");
        SetPrivateField(service, "_groundedThreadId", "grounded-thread");
        SetPrivateField(service, "_suppressDelegatedVoiceResponses", 1);

        InvokeNotification(
            service,
            "turn/started",
            """
            {"threadId":"voice-thread","turn":{"id":"duplicate-turn"}}
            """);
        InvokeNotification(
            service,
            "item/completed",
            """
            {
              "threadId":"voice-thread",
              "turnId":"duplicate-turn",
              "item":{"type":"agentMessage","text":"Duplicate visual reply."}
            }
            """);
        SetPrivateField(service, "_suppressDelegatedVoiceResponses", 0);
        InvokeNotification(
            service,
            "turn/completed",
            """
            {"threadId":"voice-thread","turn":{"id":"duplicate-turn"}}
            """);

        Assert.Empty(GetActiveVoiceTurns(service));

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task PartialInvestigateTranscriptProvisionallyOwnsTheVoiceFloor()
    {
        var (service, dataDirectory) = CreateService();
        SetPrivateField(service, "_threadId", "voice-thread");

        InvokeNotification(
            service,
            "thread/realtime/transcript/delta",
            """
            {"threadId":"voice-thread","role":"user","text":"please investigat"}
            """);

        var floor = Assert.IsType<VoiceFloorArbiter>(
            GetPrivateField(service, "_voiceFloor")).Snapshot();
        Assert.Equal(VoiceFloorOwner.Investigation, floor.Owner);
        Assert.Equal("provisional-investigation", floor.CorrelationId);
        Assert.Equal(1, GetPrivateField(service, "_provisionalVisualMute"));
        Assert.Equal(1, GetPrivateField(service, "_suppressDelegatedVoiceResponses"));

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task FragmentedInvestigateTranscriptProvisionallyOwnsTheVoiceFloor()
    {
        var (service, dataDirectory) = CreateService();
        SetPrivateField(service, "_threadId", "voice-thread");

        InvokeNotification(
            service,
            "thread/realtime/transcript/delta",
            """
            {"threadId":"voice-thread","role":"user","text":"please "}
            """);
        InvokeNotification(
            service,
            "thread/realtime/transcript/delta",
            """
            {"threadId":"voice-thread","role":"user","text":"in"}
            """);
        InvokeNotification(
            service,
            "thread/realtime/transcript/delta",
            """
            {"threadId":"voice-thread","role":"user","text":"vestigate"}
            """);

        var floor = Assert.IsType<VoiceFloorArbiter>(
            GetPrivateField(service, "_voiceFloor")).Snapshot();
        Assert.Equal(VoiceFloorOwner.Investigation, floor.Owner);
        Assert.Equal("provisional-investigation", floor.CorrelationId);

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task CompletedOrdinaryWordRemainsRealtimeWithoutFalseInvestigation()
    {
        var (service, dataDirectory) = CreateService();
        SetPrivateField(service, "_threadId", "voice-thread");

        InvokeNotification(
            service,
            "thread/realtime/transcript/delta",
            """
            {"threadId":"voice-thread","role":"user","text":"investment"}
            """);
        Assert.Equal(
            VoiceFloorOwner.None,
            Assert.IsType<VoiceFloorArbiter>(
                GetPrivateField(service, "_voiceFloor")).Snapshot().Owner);

        InvokeNotification(
            service,
            "thread/realtime/transcript/delta",
            """
            {"threadId":"voice-thread","role":"user","text":"invest"}
            """);
        InvokeNotification(
            service,
            "thread/realtime/transcript/done",
            """
            {"threadId":"voice-thread","role":"user","text":"investment"}
            """);

        var floor = Assert.IsType<VoiceFloorArbiter>(
            GetPrivateField(service, "_voiceFloor")).Snapshot();
        Assert.Equal(VoiceFloorOwner.None, floor.Owner);
        Assert.Equal(0, GetPrivateField(service, "_provisionalVisualMute"));
        Assert.Equal(0, GetPrivateField(service, "_suppressDelegatedVoiceResponses"));
        Assert.Equal(0, GetPrivateField(service, "_pendingUserTranscripts"));

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task MissingFinalTranscriptPromotesStableProvisionalInvestigation()
    {
        var (service, dataDirectory) = CreateService();
        SetPrivateField(service, "_threadId", "voice-thread");

        InvokeNotification(
            service,
            "thread/realtime/transcript/delta",
            """
            {"threadId":"voice-thread","role":"user","text":"please investigate"}
            """);

        await Task.Delay(TimeSpan.FromMilliseconds(3250));

        Assert.Equal(0, GetPrivateField(service, "_provisionalVisualMute"));
        Assert.Equal(1, GetPrivateField(service, "_pendingUserTranscripts"));
        Assert.Equal(
            "please investigate",
            GetPrivateField(service, "_lastQueuedTranscript"));

        InvokeNotification(
            service,
            "thread/realtime/transcript/done",
            """
            {"threadId":"voice-thread","role":"user","text":"please investigate this"}
            """);

        Assert.Equal(1, GetPrivateField(service, "_pendingUserTranscripts"));
        Assert.Equal(
            "please investigate",
            GetPrivateField(service, "_lastQueuedTranscript"));

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task DeferredHeartbeatMovesDeadlineBeyondCurrentActivity()
    {
        var (service, dataDirectory) = CreateService();

        InvokePrivateMethod(service, "DeferNextVisualTurn");

        var scheduler = Assert.IsType<ProactiveHeartbeatScheduler>(
            GetPrivateField(service, "_heartbeatScheduler"));
        Assert.True(scheduler.NextAt > DateTimeOffset.UtcNow);

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    [Fact]
    public async Task RealtimeOutputKeepsEchoGateClosedForSyntheticMicrophone()
    {
        var (service, dataDirectory) = CreateService();
        var floor = Assert.IsType<VoiceFloorArbiter>(
            GetPrivateField(service, "_voiceFloor"));
        Assert.True(floor.TryAcquire(
            VoiceFloorOwner.Realtime,
            "realtime-test",
            DateTimeOffset.UtcNow).Acquired);

        InvokeOutputActivity(service, active: true);

        var gate = Assert.IsType<GroundedSpeechInputGate>(
            GetPrivateField(service, "_groundedSpeechInputGate"));
        var now = DateTimeOffset.UtcNow;
        GroundedSpeechInputDecision decision =
            new([], BargeInGrantedNow: false);
        for (var index = 0; index <= 5; index++)
        {
            decision = gate.Process(
                new[] { (byte)index },
                peak: 0.1,
                activityThreshold: 0.025,
                now + TimeSpan.FromMilliseconds(index * 100),
                TimeSpan.FromMilliseconds(500));
        }

        Assert.False(decision.BargeInGrantedNow);
        Assert.Empty(decision.Chunks);

        await service.DisposeAsync();
        Directory.Delete(dataDirectory, recursive: true);
    }

    private static (SodalisOwnedVoiceService Service, string DataDirectory)
        CreateService()
    {
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "Sodalis.Tests",
            Guid.NewGuid().ToString("N"));
        var paths = new AppPaths(
            AppContext.BaseDirectory,
            dataDirectory);
        var service = new SodalisOwnedVoiceService(
            new AppSettings(),
            paths,
            null!,
            null!,
            null!,
            null!,
            new AppLog(paths, "owned-voice-lifecycle-test"));
        return (service, dataDirectory);
    }

    private static IReadOnlyDictionary<string, byte> GetActiveVoiceTurns(
        SodalisOwnedVoiceService service) =>
        Assert.IsAssignableFrom<IReadOnlyDictionary<string, byte>>(
            GetPrivateField(service, "_activeVoiceTurns"));

    private static void InvokeNotification(
        SodalisOwnedVoiceService service,
        string method,
        string parameters)
    {
        using var document = JsonDocument.Parse(parameters);
        var handler = typeof(SodalisOwnedVoiceService).GetMethod(
            "OnAppServerNotification",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(handler);
        handler.Invoke(
            service,
            [
                null,
                new CodexAppServerNotificationEventArgs(
                    method,
                    document.RootElement.Clone()),
            ]);
    }

    private static void InvokePrivateMethod(
        SodalisOwnedVoiceService service,
        string name)
    {
        var method = typeof(SodalisOwnedVoiceService).GetMethod(
            name,
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        method.Invoke(service, null);
    }

    private static void InvokeOutputActivity(
        SodalisOwnedVoiceService service,
        bool active)
    {
        var method = typeof(SodalisOwnedVoiceService).GetMethod(
            "OnWebRtcOutputActivityChanged",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        method.Invoke(service, [null, active]);
    }

    private static object? GetPrivateField(
        SodalisOwnedVoiceService service,
        string name)
    {
        var field = typeof(SodalisOwnedVoiceService).GetField(
            name,
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return field.GetValue(service);
    }

    private static void SetPrivateField(
        SodalisOwnedVoiceService service,
        string name,
        object? value)
    {
        var field = typeof(SodalisOwnedVoiceService).GetField(
            name,
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        field.SetValue(service, value);
    }
}
