using Sodalis.Configuration;
using System.Collections.Concurrent;

namespace Sodalis.Diagnostics;

public sealed class AppLog
{
    private readonly string _path;
    private readonly object _sync = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastWarnings =
        new(StringComparer.Ordinal);

    public AppLog(AppPaths paths, string component)
    {
        paths.EnsureRuntimeDirectories();
        _path = Path.Combine(paths.LogDirectory, $"{component}-{DateTime.UtcNow:yyyyMMdd}.log");
    }

    public event EventHandler<string>? MessageWritten;

    public void Info(string message) => Write("INFO", message);

    public void Warning(string message) => Write("WARN", message);

    public void WarningRateLimited(
        string key,
        string message,
        TimeSpan minimumInterval)
    {
        var now = DateTimeOffset.UtcNow;
        if (_lastWarnings.TryGetValue(key, out var previous)
            && now - previous < minimumInterval)
        {
            return;
        }

        _lastWarnings[key] = now;
        Write("WARN", message);
    }

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message} {exception}");

    private void Write(string level, string message)
    {
        var line = $"{DateTimeOffset.Now:O} [{level}] {message}";
        lock (_sync)
        {
            File.AppendAllText(_path, line + Environment.NewLine);
        }

        MessageWritten?.Invoke(this, line);
    }
}
