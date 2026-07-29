using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Sodalis.Ipc;

public sealed class CompanionPipeClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CompanionResponse> SendAsync(
        CompanionRequest request,
        CancellationToken cancellationToken = default)
    {
        NamedPipeClientStream? pipe = null;
        try
        {
            pipe = await ConnectAsync(TimeSpan.FromMilliseconds(700), cancellationToken);
        }
        catch (TimeoutException)
        {
            return new CompanionResponse(
                request.Id,
                false,
                "The Sodalis tray is not running. Call start_visual_companion or request a fresh game view to launch it for this expedition.");
        }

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

        await writer.WriteLineAsync(
            JsonSerializer.Serialize(request, JsonOptions).AsMemory(),
            cancellationToken);

        var extraSeconds = request.Method.ToLowerInvariant() switch
        {
            "await" => Math.Clamp(request.TimeoutSeconds ?? 45, 5, 120) + 10,
            "start-expedition" => Math.Clamp(
                request.TimeoutSeconds ?? 120,
                30,
                300) + 15,
            "stop-expedition" => Math.Clamp(
                request.TimeoutSeconds ?? 30,
                15,
                60) + 10,
            _ => 10,
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(extraSeconds));
        var line = await reader.ReadLineAsync(timeout.Token)
            ?? throw new IOException("The Sodalis tray closed the companion pipe unexpectedly.");
        return JsonSerializer.Deserialize<CompanionResponse>(line, JsonOptions)
            ?? throw new IOException("The Sodalis tray returned an invalid response.");
    }

    private static async Task<NamedPipeClientStream> ConnectAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var pipe = new NamedPipeClientStream(
            ".",
            CompanionRpc.PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync(timeout, cancellationToken);
            return pipe;
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
    }

}
