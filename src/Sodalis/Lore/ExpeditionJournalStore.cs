using System.Text;
using System.Text.Json;
using Sodalis.Configuration;

namespace Sodalis.Lore;

public sealed record ExpeditionJournalEntry(
    string Id,
    string Kind,
    string Title,
    string Details,
    string? Location,
    string Status,
    IReadOnlyList<string> Tags,
    DateTimeOffset RecordedAt);

public sealed record ExpeditionJournalBriefing(
    int TotalEntries,
    IReadOnlyList<ExpeditionJournalEntry> RecentEntries,
    IReadOnlyList<ExpeditionJournalEntry> OpenThreads)
{
    public static ExpeditionJournalBriefing Empty { get; } = new(0, [], []);
}

public sealed class ExpeditionJournalStore
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> ClosedStatuses =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "confirmed",
            "resolved",
            "closed",
            "complete",
            "completed",
            "disproved",
            "abandoned",
            "archived",
        };

    private static readonly HashSet<string> ThreadKinds =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "theory",
            "question",
            "experiment",
            "next-step",
            "mystery",
            "route",
        };

    private readonly AppPaths _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ExpeditionJournalStore(AppPaths paths)
    {
        _paths = paths;
    }

    public async Task<ExpeditionJournalEntry> AppendAsync(
        string kind,
        string title,
        string details,
        string? location,
        string status,
        IEnumerable<string>? tags,
        CancellationToken cancellationToken = default)
    {
        if (!_paths.HasActiveProfile)
        {
            throw new InvalidOperationException(
                "No active Outer Wilds profile is available. Start or resume the game "
                + "through OWML before recording an expedition journal entry.");
        }

        var normalizedKind = RequireAndLimit(kind, nameof(kind), 60);
        var normalizedTitle = RequireAndLimit(title, nameof(title), 180);
        var normalizedDetails = RequireAndLimit(details, nameof(details), 2000);
        var normalizedStatus = string.IsNullOrWhiteSpace(status)
            ? "noted"
            : Limit(status.Trim(), 60);
        var normalizedLocation = string.IsNullOrWhiteSpace(location)
            ? null
            : Limit(location.Trim(), 180);
        var normalizedTags = (tags ?? [])
            .Where(static tag => !string.IsNullOrWhiteSpace(tag))
            .Select(static tag => Limit(tag.Trim(), 60))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToArray();

        var entry = new ExpeditionJournalEntry(
            Guid.NewGuid().ToString("N"),
            normalizedKind,
            normalizedTitle,
            normalizedDetails,
            normalizedLocation,
            normalizedStatus,
            normalizedTags,
            DateTimeOffset.UtcNow);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            _paths.EnsureRuntimeDirectories();
            await using var stream = new FileStream(
                _paths.JournalFile,
                FileMode.Append,
                FileAccess.Write,
                FileShare.Read,
                bufferSize: 4096,
                useAsync: true);
            await using var writer = new StreamWriter(
                stream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            await writer.WriteLineAsync(
                JsonSerializer.Serialize(entry, JsonOptions).AsMemory(),
                cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        return entry;
    }

    public async Task<ExpeditionJournalBriefing> LoadBriefingAsync(
        int recentLimit = 24,
        int openThreadLimit = 12,
        CancellationToken cancellationToken = default)
    {
        recentLimit = Math.Clamp(recentLimit, 1, 100);
        openThreadLimit = Math.Clamp(openThreadLimit, 1, 50);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var path = _paths.JournalReadFile;
            if (!File.Exists(path))
            {
                return ExpeditionJournalBriefing.Empty;
            }

            var totalEntries = 0;
            var recent = new Queue<ExpeditionJournalEntry>(recentLimit);
            var latestThreads = new Dictionary<string, ExpeditionJournalEntry>(
                StringComparer.OrdinalIgnoreCase);

            await foreach (var line in File.ReadLinesAsync(
                               path,
                               cancellationToken))
            {
                ExpeditionJournalEntry? entry;
                try
                {
                    entry = JsonSerializer.Deserialize<ExpeditionJournalEntry>(
                        line,
                        JsonOptions);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (entry is null)
                {
                    continue;
                }

                totalEntries++;
                if (recent.Count == recentLimit)
                {
                    recent.Dequeue();
                }

                recent.Enqueue(entry);
                if (ThreadKinds.Contains(entry.Kind))
                {
                    latestThreads[$"{entry.Kind}:{entry.Title}"] = entry;
                }
            }

            var openThreads = latestThreads.Values
                .Where(entry => !ClosedStatuses.Contains(entry.Status))
                .OrderByDescending(static entry => entry.RecordedAt)
                .Take(openThreadLimit)
                .ToArray();
            return new ExpeditionJournalBriefing(
                totalEntries,
                recent.ToArray(),
                openThreads);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string RequireAndLimit(string value, string parameterName, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{parameterName} is required.", parameterName);
        }

        return Limit(value.Trim(), maximumLength);
    }

    private static string Limit(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];
}
