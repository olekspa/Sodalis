using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Sodalis.Capture;
using Sodalis.Diagnostics;

namespace Sodalis.Ipc;

public sealed class CompanionPipeServer : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly CaptureCoordinator _coordinator;
    private readonly ExpeditionRuntimeCoordinator _expeditionRuntime;
    private readonly AppLog _log;
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _acceptLoop;

    public event EventHandler? ShutdownRequested;

    public CompanionPipeServer(
        CaptureCoordinator coordinator,
        ExpeditionRuntimeCoordinator expeditionRuntime,
        AppLog log)
    {
        _coordinator = coordinator;
        _expeditionRuntime = expeditionRuntime;
        _log = log;
    }

    public void Start()
    {
        _acceptLoop ??= Task.Run(() => AcceptLoopAsync(_shutdown.Token));
        _log.Info($"Companion pipe server listening on {CompanionRpc.PipeName}.");
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _shutdown.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(
                CompanionRpc.PipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken);
                _ = Task.Run(() => HandleConnectionAsync(pipe, cancellationToken), CancellationToken.None);
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }
    }

    private async Task HandleConnectionAsync(
        NamedPipeServerStream pipe,
        CancellationToken serverCancellationToken)
    {
        await using var ownedPipe = pipe;
        using var reader = new StreamReader(
            pipe,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 4096,
            leaveOpen: true);
        using var writer = new StreamWriter(
            pipe,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 4096,
            leaveOpen: true)
        {
            AutoFlush = true,
        };

        CompanionResponse response;
        CompanionRequest? request = null;
        try
        {
            var line = await reader.ReadLineAsync(serverCancellationToken);
            request = line is null
                ? null
                : JsonSerializer.Deserialize<CompanionRequest>(line, JsonOptions);
            response = request is null
                ? new CompanionResponse("unknown", false, "Invalid companion request.")
                : await DispatchAsync(request, serverCancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Error("Companion pipe request failed.", exception);
            response = new CompanionResponse("unknown", false, exception.Message);
        }

        var stopRequested = string.Equals(
            request?.Method,
            "stop-expedition",
            StringComparison.OrdinalIgnoreCase);
        await writer.WriteLineAsync(
            JsonSerializer.Serialize(response, JsonOptions).AsMemory(),
            serverCancellationToken);
        await writer.FlushAsync(serverCancellationToken);

        if (stopRequested)
        {
            ScheduleShutdownAfterResponse();
        }
    }

    private void ScheduleShutdownAfterResponse()
    {
        _ = Task.Run(
            async () =>
            {
                // Let HandleConnectionAsync return and dispose the pipe before the
                // tray tears down the server. The client must receive the complete
                // stop result even though this command also exits the tray.
                await Task.Delay(TimeSpan.FromMilliseconds(250));
                try
                {
                    ShutdownRequested?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception exception)
                {
                    _log.Error("Deferred companion shutdown failed.", exception);
                }
            },
            CancellationToken.None);
    }

    private async Task<CompanionResponse> DispatchAsync(
        CompanionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            if (_expeditionRuntime.IsOwnedVoiceRunning
                && (request.Method.Equals(
                        "look",
                        StringComparison.OrdinalIgnoreCase)
                    || request.Method.Equals(
                        "await",
                        StringComparison.OrdinalIgnoreCase)))
            {
                return new CompanionResponse(
                    request.Id,
                    false,
                    "Sodalis-owned Voice already owns visual capture and scheduling. "
                    + "Do not start a second visual path; remain silent while the "
                    + "owned runtime routes the traveler request.");
            }

            return request.Method.ToLowerInvariant() switch
            {
                "status" => new CompanionResponse(
                    request.Id,
                    true,
                    Status: _coordinator.GetStatus()),
                "look" => await LookAsync(request, cancellationToken),
                "mark" => await MarkAsync(request, cancellationToken),
                "await" => await AwaitAsync(request, cancellationToken),
                "pause" => SetPaused(request, true),
                "resume" => SetPaused(request, false),
                "start-expedition" => await StartExpeditionAsync(
                    request,
                    cancellationToken),
                "stop-expedition" => await StopExpeditionAsync(
                    request,
                    cancellationToken),
                _ => new CompanionResponse(request.Id, false, $"Unknown method '{request.Method}'."),
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await _expeditionRuntime.NotifyVisualUnavailableAsync(
                exception.Message,
                cancellationToken);
            return new CompanionResponse(request.Id, false, exception.Message);
        }
    }

    private async Task<CompanionResponse> MarkAsync(
        CompanionRequest request,
        CancellationToken cancellationToken)
    {
        var frame = await _coordinator.MarkVisualEventAsync(
            request.Trigger ?? "manual-hotkey",
            cancellationToken);
        await _expeditionRuntime.NotifyVisualFrameAsync(frame, cancellationToken);
        return new CompanionResponse(request.Id, true, Frame: frame);
    }

    private async Task<CompanionResponse> AwaitAsync(
        CompanionRequest request,
        CancellationToken cancellationToken)
    {
        var frame = await _coordinator.WaitForVisualEventAsync(
            TimeSpan.FromSeconds(Math.Clamp(request.TimeoutSeconds ?? 18, 5, 60)),
            Math.Clamp(request.MinimumConfidence ?? 0.72, 0, 1),
            cancellationToken);
        if (frame is not null)
        {
            await _expeditionRuntime.NotifyVisualFrameAsync(frame, cancellationToken);
        }

        return new CompanionResponse(request.Id, true, Frame: frame);
    }

    private async Task<CompanionResponse> StartExpeditionAsync(
        CompanionRequest request,
        CancellationToken cancellationToken)
    {
        var status = await _expeditionRuntime.StartAsync(cancellationToken);
        return new CompanionResponse(
            request.Id,
            status.Ok,
            status.Ok ? null : status.Message,
            Expedition: status);
    }

    private async Task<CompanionResponse> StopExpeditionAsync(
        CompanionRequest request,
        CancellationToken cancellationToken)
    {
        var status = await _expeditionRuntime.StopExpeditionAsync(cancellationToken);
        return new CompanionResponse(
            request.Id,
            status.Ok,
            status.Ok ? null : status.Message,
            Stop: status);
    }

    private CompanionResponse SetPaused(CompanionRequest request, bool fallback)
    {
        _coordinator.SetPaused(request.Paused ?? fallback);
        return new CompanionResponse(request.Id, true, Status: _coordinator.GetStatus());
    }

    private async Task<CompanionResponse> LookAsync(
        CompanionRequest request,
        CancellationToken cancellationToken)
    {
        var pinned = request.ForceCapture is true ? null : _coordinator.TakePinned();
        if (pinned is not null && File.Exists(pinned.Path))
        {
            await _expeditionRuntime.NotifyVisualFrameAsync(
                pinned,
                cancellationToken);
            return new CompanionResponse(request.Id, true, Frame: pinned);
        }

        var latest = _coordinator.GetLatest();
        var maximumAge = TimeSpan.FromSeconds(Math.Clamp(request.MaxAgeSeconds ?? 5, 0, 300));
        if (request.ForceCapture is not true
            && latest is not null
            && DateTimeOffset.UtcNow - latest.CapturedAt <= maximumAge
            && File.Exists(latest.Path))
        {
            await _expeditionRuntime.NotifyVisualFrameAsync(
                latest,
                cancellationToken);
            return new CompanionResponse(request.Id, true, Frame: latest);
        }

        var frame = await _coordinator.CaptureNowAsync(
            request.Trigger ?? "agent-look",
            cancellationToken);
        await _expeditionRuntime.NotifyVisualFrameAsync(frame, cancellationToken);
        return new CompanionResponse(request.Id, true, Frame: frame);
    }
}
