using System.Text.Json;

namespace Sodalis.Diagnostics;

public sealed class OwnedVoiceDiagnosticTrace
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly bool _enabled;
    private readonly string _logDirectory;
    private readonly AppLog _log;
    private readonly object _sync = new();
    private string? _path;

    public OwnedVoiceDiagnosticTrace(
        string logDirectory,
        bool enabled,
        AppLog log)
    {
        _logDirectory = logDirectory;
        _enabled = enabled;
        _log = log;
    }

    public bool Enabled => _enabled;

    public string? Path
    {
        get
        {
            lock (_sync)
            {
                return _path;
            }
        }
    }

    public void Start(
        string sessionId,
        string? voiceThreadId,
        string? groundedThreadId)
    {
        if (!_enabled)
        {
            return;
        }

        Directory.CreateDirectory(_logDirectory);
        lock (_sync)
        {
            _path = System.IO.Path.Combine(
                _logDirectory,
                $"owned-voice-debug-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{sessionId}.jsonl");
        }

        Record(
            "session.started",
            new
            {
                sessionId,
                voiceThreadId,
                groundedThreadId,
                privacyWarning =
                    "Contains full traveler transcripts, model output, prompts, "
                    + "and Outer Wilds telemetry. Delete after diagnosis.",
            });
        _log.Warning(
            "Sensitive owned Voice diagnostic content logging is ENABLED at "
            + $"'{Path}'. Delete this trace after diagnosis.");
    }

    public void Record(string kind, object? content)
    {
        if (!_enabled)
        {
            return;
        }

        try
        {
            var entry = JsonSerializer.Serialize(
                new
                {
                    timestampUtc = DateTimeOffset.UtcNow,
                    kind,
                    content,
                },
                SerializerOptions);
            lock (_sync)
            {
                if (_path is not null)
                {
                    File.AppendAllText(
                        _path,
                        entry + Environment.NewLine);
                }
            }
        }
        catch (Exception exception)
        {
            _log.WarningRateLimited(
                "owned-voice-diagnostic-trace",
                "Could not write the sensitive owned Voice diagnostic trace: "
                + exception.Message,
                TimeSpan.FromSeconds(30));
        }
    }

    public void Stop()
    {
        Record("session.stopped", new { });
        lock (_sync)
        {
            _path = null;
        }
    }
}
