using System.Text.Json;
using Sodalis.Configuration;

namespace Sodalis.Personality;

public sealed record StartupGreetingHistory(
    int Sequence,
    IReadOnlyList<string> RecentOpenings)
{
    public static StartupGreetingHistory Empty { get; } = new(0, []);
}

public sealed class StartupGreetingHistoryStore
{
    private const int MaximumRecentOpenings = 3;
    private const int MaximumOpeningCharacters = 180;
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
        };

    private readonly AppPaths _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public StartupGreetingHistoryStore(AppPaths paths)
    {
        _paths = paths;
    }

    public async Task<StartupGreetingHistory> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await LoadWithoutLockAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RecordAsync(
        StartupGreetingHistory previous,
        string spokenGreeting,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(previous);
        if (string.IsNullOrWhiteSpace(spokenGreeting))
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            _paths.EnsureRuntimeDirectories();
            var opening = ExtractOpening(spokenGreeting);
            var openings = previous.RecentOpenings
                .Where(static item => !string.IsNullOrWhiteSpace(item))
                .Append(opening)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .TakeLast(MaximumRecentOpenings)
                .ToArray();
            var updated = new StartupGreetingHistory(
                previous.Sequence + 1,
                openings);
            var temporary = _paths.StartupGreetingHistoryFile + ".tmp";
            await File.WriteAllTextAsync(
                temporary,
                JsonSerializer.Serialize(updated, JsonOptions),
                cancellationToken);
            File.Move(
                temporary,
                _paths.StartupGreetingHistoryFile,
                overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<StartupGreetingHistory> LoadWithoutLockAsync(
        CancellationToken cancellationToken)
    {
        if (!File.Exists(_paths.StartupGreetingHistoryFile))
        {
            return StartupGreetingHistory.Empty;
        }

        try
        {
            await using var stream = new FileStream(
                _paths.StartupGreetingHistoryFile,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                useAsync: true);
            return await JsonSerializer.DeserializeAsync<StartupGreetingHistory>(
                    stream,
                    JsonOptions,
                    cancellationToken)
                ?? StartupGreetingHistory.Empty;
        }
        catch (JsonException)
        {
            return StartupGreetingHistory.Empty;
        }
    }

    private static string ExtractOpening(string greeting)
    {
        var compact = string.Join(
            " ",
            greeting.Split(
                [' ', '\r', '\n', '\t'],
                StringSplitOptions.RemoveEmptyEntries));
        var sentenceEnd = compact.IndexOfAny(['.', '!', '?']);
        var length = sentenceEnd >= 0
            ? sentenceEnd + 1
            : compact.Length;
        return compact[..Math.Min(length, MaximumOpeningCharacters)].Trim();
    }
}
