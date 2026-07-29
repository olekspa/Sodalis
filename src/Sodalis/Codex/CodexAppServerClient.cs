using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sodalis.Diagnostics;

namespace Sodalis.Codex;

public sealed class CodexAppServerNotificationEventArgs(
    string method,
    JsonElement parameters) : EventArgs
{
    public string Method { get; } = method;
    public JsonElement Parameters { get; } = parameters;
}

public sealed class CodexAppServerClient : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _executablePath;
    private readonly AppLog _log;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();

    private Process? _process;
    private StreamWriter? _input;
    private Task? _stdoutLoop;
    private Task? _stderrLoop;
    private long _nextId;

    public CodexAppServerClient(string executablePath, AppLog log)
    {
        _executablePath = executablePath;
        _log = log;
    }

    public event EventHandler<CodexAppServerNotificationEventArgs>? NotificationReceived;

    public bool IsRunning => _process is { HasExited: false };

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (IsRunning)
        {
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = _executablePath,
            Arguments = "app-server --stdio",
            WorkingDirectory = Path.GetDirectoryName(_executablePath)
                ?? Environment.CurrentDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        startInfo.Environment["LOG_FORMAT"] = "json";

        _process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Windows did not start the Codex app-server.");
        _input = _process.StandardInput;
        _input.AutoFlush = true;
        _stdoutLoop = Task.Run(
            () => ReadStdoutAsync(_process.StandardOutput, _shutdown.Token),
            CancellationToken.None);
        _stderrLoop = Task.Run(
            () => ReadStderrAsync(_process.StandardError, _shutdown.Token),
            CancellationToken.None);

        await RequestAsync(
            "initialize",
            new
            {
                clientInfo = new
                {
                    name = "sodalis",
                    title = "Sodalis Outer Wilds companion",
                    version = "0.1.0",
                },
                capabilities = new
                {
                    experimentalApi = true,
                },
            },
            cancellationToken);
        await NotifyAsync("initialized", new { }, cancellationToken);
        _log.Info($"Codex app-server started from '{_executablePath}'.");
    }

    public async Task<JsonElement> RequestAsync(
        string method,
        object? parameters,
        CancellationToken cancellationToken = default)
    {
        if (_input is null || !IsRunning)
        {
            throw new InvalidOperationException("Codex app-server is not running.");
        }

        var id = Interlocked.Increment(ref _nextId);
        var completion = new TaskCompletionSource<JsonElement>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, completion))
        {
            throw new InvalidOperationException("Could not allocate a Codex request identifier.");
        }

        try
        {
            await WriteMessageAsync(
                new
                {
                    method,
                    id,
                    @params = parameters,
                },
                cancellationToken);
            using var registration = cancellationToken.Register(
                static state =>
                {
                    var source = (TaskCompletionSource<JsonElement>)state!;
                    source.TrySetCanceled();
                },
                completion);
            return await completion.Task;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    public async Task<string> ResolvePreferredModelAsync(
        IEnumerable<string?> preferredModels,
        CancellationToken cancellationToken = default)
    {
        var preferred = preferredModels
            .Where(static model => !string.IsNullOrWhiteSpace(model))
            .Select(static model => model!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (preferred.Length == 0)
        {
            throw new ArgumentException("At least one preferred model is required.");
        }

        try
        {
            var result = await RequestAsync("model/list", new { }, cancellationToken);
            var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectModelIds(result, available);
            var match = preferred.FirstOrDefault(available.Contains);
            if (match is not null)
            {
                return match;
            }

            var compatible = available.FirstOrDefault(
                static model => model.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase)
                    || model.StartsWith("codex-", StringComparison.OrdinalIgnoreCase));
            if (compatible is not null)
            {
                _log.Warning(
                    $"Preferred Sodalis models are unavailable; using account-visible model '{compatible}'.");
                return compatible;
            }
        }
        catch (Exception exception)
        {
            _log.Warning(
                $"Could not enumerate account-visible models; using configured fallback "
                + $"'{preferred[0]}': {exception.Message}");
        }

        return preferred[0];
    }

    public Task NotifyAsync(
        string method,
        object? parameters,
        CancellationToken cancellationToken = default) =>
        WriteMessageAsync(
            new
            {
                method,
                @params = parameters,
            },
            cancellationToken);

    private static void CollectModelIds(
        JsonElement element,
        ISet<string> models)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String
                    && property.Name is "id" or "model" or "slug")
                {
                    var value = property.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        models.Add(value);
                    }
                }
                else
                {
                    CollectModelIds(property.Value, models);
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                CollectModelIds(item, models);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        foreach (var completion in _pending.Values)
        {
            completion.TrySetCanceled();
        }

        if (_input is not null)
        {
            try
            {
                await _input.DisposeAsync();
            }
            catch (IOException)
            {
            }
        }

        if (_process is { HasExited: false })
        {
            if (!await WaitForExitAsync(_process, TimeSpan.FromSeconds(2)))
            {
                _process.Kill(entireProcessTree: true);
            }
        }

        if (_stdoutLoop is not null)
        {
            await IgnoreShutdownAsync(_stdoutLoop);
        }

        if (_stderrLoop is not null)
        {
            await IgnoreShutdownAsync(_stderrLoop);
        }

        _process?.Dispose();
        _writeGate.Dispose();
        _shutdown.Dispose();
    }

    public static string LocateExecutable(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath)
            && File.Exists(configuredPath))
        {
            return Path.GetFullPath(configuredPath);
        }

        var environmentPath = Environment.GetEnvironmentVariable("CODEX_CLI_PATH");
        if (!string.IsNullOrWhiteSpace(environmentPath)
            && File.Exists(environmentPath))
        {
            return Path.GetFullPath(environmentPath);
        }

        var binRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OpenAI",
            "Codex",
            "bin");
        if (Directory.Exists(binRoot))
        {
            var candidate = Directory
                .EnumerateFiles(binRoot, "codex.exe", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .FirstOrDefault();
            if (candidate is not null)
            {
                return candidate.FullName;
            }
        }

        throw new FileNotFoundException(
            "Could not locate codex.exe. Set codexExecutablePath in sodalis.settings.json.");
    }

    private async Task WriteMessageAsync(
        object message,
        CancellationToken cancellationToken)
    {
        var input = _input
            ?? throw new InvalidOperationException("Codex app-server input is unavailable.");
        var json = JsonSerializer.Serialize(message, JsonOptions);
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            await input.WriteLineAsync(json.AsMemory(), cancellationToken);
            await input.FlushAsync(cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task ReadStdoutAsync(
        StreamReader output,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await output.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    break;
                }

                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                if (root.TryGetProperty("id", out var idElement)
                    && idElement.TryGetInt64(out var id)
                    && _pending.TryGetValue(id, out var completion))
                {
                    if (root.TryGetProperty("error", out var error))
                    {
                        completion.TrySetException(
                            new InvalidOperationException(
                                $"Codex app-server error: {error.GetRawText()}"));
                    }
                    else if (root.TryGetProperty("result", out var result))
                    {
                        completion.TrySetResult(result.Clone());
                    }
                    else
                    {
                        completion.TrySetException(
                            new InvalidDataException(
                                "Codex app-server response had no result or error."));
                    }

                    continue;
                }

                if (root.TryGetProperty("method", out var methodElement))
                {
                    var method = methodElement.GetString();
                    var parameters = root.TryGetProperty("params", out var paramsElement)
                        ? paramsElement.Clone()
                        : JsonDocument.Parse("{}").RootElement.Clone();
                    if (root.TryGetProperty("id", out var requestId))
                    {
                        await ReplyMethodNotSupportedAsync(
                            requestId.Clone(),
                            method ?? "unknown",
                            cancellationToken);
                    }
                    else if (method is not null)
                    {
                        NotificationReceived?.Invoke(
                            this,
                            new CodexAppServerNotificationEventArgs(method, parameters));
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _log.Error("Codex app-server stdout reader failed.", exception);
            foreach (var completion in _pending.Values)
            {
                completion.TrySetException(exception);
            }
        }
    }

    private async Task ReadStderrAsync(
        StreamReader error,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await error.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    break;
                }

                _log.Info($"Codex app-server: {line}");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (IOException)
        {
        }
    }

    private Task ReplyMethodNotSupportedAsync(
        JsonElement id,
        string method,
        CancellationToken cancellationToken) =>
        WriteMessageAsync(
            new
            {
                id,
                error = new
                {
                    code = -32601,
                    message = $"Sodalis does not handle server request '{method}'.",
                },
            },
            cancellationToken);

    private static async Task<bool> WaitForExitAsync(Process process, TimeSpan timeout)
    {
        using var source = new CancellationTokenSource(timeout);
        try
        {
            await process.WaitForExitAsync(source.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task IgnoreShutdownAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
    }
}
