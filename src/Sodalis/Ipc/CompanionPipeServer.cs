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
            return request.Method.ToLowerInvariant() switch
            {
                "status" => new CompanionResponse(
                    request.Id,
                    true,
                    Status: _coordinator.GetStatus()),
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

}
