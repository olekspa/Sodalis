using System.Text.Json;
using Sodalis.Configuration;
using Sodalis.Personality;

namespace Sodalis.Diagnostics;

public sealed record LatencySummary(
    int Count,
    double AverageMilliseconds,
    double P50Milliseconds,
    double P95Milliseconds,
    double MaximumMilliseconds);

public sealed record DeliveredVisualEvidence(
    string FileName,
    string Kind,
    DateTimeOffset CapturedAt,
    double SceneConfidence);

public sealed record OwnedVoiceLifecycleEvent(
    DateTimeOffset At,
    string Event,
    string? UtteranceId = null,
    string? GenerationId = null,
    string? ResponseId = null,
    string? ItemId = null,
    string? AudioId = null,
    string? Mode = null,
    string? Owner = null,
    string? Reason = null,
    int? WordCount = null,
    double? ElapsedMilliseconds = null,
    int? PromptCharacters = null,
    int? ImageWidth = null,
    int? ImageHeight = null,
    long? ImageBytes = null,
    string? CorrelationId = null);

public sealed record OwnedVoiceSessionSummary(
    string SessionId,
    string? VoiceThreadId,
    string? GroundedThreadId,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    double DurationSeconds,
    MicaSessionQualitySnapshot Quality,
    int RealtimeTravelerTurns,
    int ExplicitVisualRequests,
    int InvestigationRequests,
    int DelegatedHandoffs,
    int AutomaticTurnsStarted,
    int AutomaticTurnsCompleted,
    int AutomaticTurnsPreempted,
    int AutomaticTurnsSkippedLowConfidence,
    int AutomaticTurnsSkippedQueuedSpeech,
    int DuplicateHandoffsSuppressed,
    int CaptureFailures,
    int StyleCorrections,
    IReadOnlyDictionary<string, LatencySummary> GroundedLatencies,
    IReadOnlyDictionary<string, LatencySummary> GroundedStageLatencies,
    IReadOnlyList<DeliveredVisualEvidence> DeliveredVisualFrames,
    int SchemaVersion,
    MicaSessionQualitySnapshot GenerationQuality,
    int AudibleCompletedTurns,
    int AudibleTruncatedTurns,
    int AssistantOnAssistantInterruptions,
    int TravelerBargeIns,
    int LocalBargeInGrants,
    int TranscriptRevisionsMerged,
    int StaleResponsesDiscarded,
    IReadOnlyDictionary<string, int> LifecycleCounts,
    IReadOnlyList<OwnedVoiceLifecycleEvent> LifecycleEvents);

public sealed class OwnedVoiceSessionTelemetry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<double>> _latencies =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<double>> _stageLatencies =
        new(StringComparer.Ordinal);
    private readonly List<DeliveredVisualEvidence> _deliveredFrames = [];
    private readonly Dictionary<string, int> _lifecycleCounts =
        new(StringComparer.Ordinal);
    private readonly List<OwnedVoiceLifecycleEvent> _lifecycleEvents = [];

    private string _sessionId = Guid.NewGuid().ToString("N");
    private string? _voiceThreadId;
    private string? _groundedThreadId;
    private DateTimeOffset _startedAt;
    private int _realtimeTravelerTurns;
    private int _explicitVisualRequests;
    private int _investigationRequests;
    private int _delegatedHandoffs;
    private int _automaticTurnsStarted;
    private int _automaticTurnsCompleted;
    private int _automaticTurnsPreempted;
    private int _automaticTurnsSkippedLowConfidence;
    private int _automaticTurnsSkippedQueuedSpeech;
    private int _duplicateHandoffsSuppressed;
    private int _captureFailures;
    private int _styleCorrections;
    private int _audibleCompletedTurns;
    private int _audibleTruncatedTurns;
    private int _assistantOnAssistantInterruptions;
    private int _travelerBargeIns;
    private int _localBargeInGrants;
    private int _transcriptRevisionsMerged;
    private int _staleResponsesDiscarded;

    public string SessionId
    {
        get
        {
            lock (_gate)
            {
                return _sessionId;
            }
        }
    }

    public void Start(
        string? voiceThreadId,
        string? groundedThreadId,
        DateTimeOffset startedAt)
    {
        lock (_gate)
        {
            _sessionId = Guid.NewGuid().ToString("N");
            _voiceThreadId = voiceThreadId;
            _groundedThreadId = groundedThreadId;
            _startedAt = startedAt;
            _realtimeTravelerTurns = 0;
            _explicitVisualRequests = 0;
            _investigationRequests = 0;
            _delegatedHandoffs = 0;
            _automaticTurnsStarted = 0;
            _automaticTurnsCompleted = 0;
            _automaticTurnsPreempted = 0;
            _automaticTurnsSkippedLowConfidence = 0;
            _automaticTurnsSkippedQueuedSpeech = 0;
            _duplicateHandoffsSuppressed = 0;
            _captureFailures = 0;
            _styleCorrections = 0;
            _audibleCompletedTurns = 0;
            _audibleTruncatedTurns = 0;
            _assistantOnAssistantInterruptions = 0;
            _travelerBargeIns = 0;
            _localBargeInGrants = 0;
            _transcriptRevisionsMerged = 0;
            _staleResponsesDiscarded = 0;
            _latencies.Clear();
            _stageLatencies.Clear();
            _deliveredFrames.Clear();
            _lifecycleCounts.Clear();
            _lifecycleEvents.Clear();
        }
    }

    public void RecordRealtimeTravelerTurn() => Increment(
        () => _realtimeTravelerTurns++);

    public void RecordExplicitVisualRequest() => Increment(
        () => _explicitVisualRequests++);

    public void RecordInvestigationRequest() => Increment(
        () => _investigationRequests++);

    public void RecordDelegatedHandoff() => Increment(
        () => _delegatedHandoffs++);

    public void RecordAutomaticStarted() => Increment(
        () => _automaticTurnsStarted++);

    public void RecordAutomaticCompleted() => Increment(
        () => _automaticTurnsCompleted++);

    public void RecordAutomaticPreempted() => Increment(
        () => _automaticTurnsPreempted++);

    public void RecordAutomaticSkippedLowConfidence() => Increment(
        () => _automaticTurnsSkippedLowConfidence++);

    public void RecordAutomaticSkippedQueuedSpeech() => Increment(
        () => _automaticTurnsSkippedQueuedSpeech++);

    public void RecordDuplicateHandoffSuppressed() => Increment(
        () => _duplicateHandoffsSuppressed++);

    public void RecordCaptureFailure() => Increment(
        () => _captureFailures++);

    public void RecordStyleCorrection() => Increment(
        () => _styleCorrections++);

    public void RecordAudibleCompleted() => Increment(
        () => _audibleCompletedTurns++);

    public void RecordAudibleTruncated(bool travelerBargeIn)
    {
        Increment(
            () =>
            {
                _audibleTruncatedTurns++;
                if (travelerBargeIn)
                {
                    _travelerBargeIns++;
                }
                else
                {
                    _assistantOnAssistantInterruptions++;
                }
            });
    }

    public void RecordLocalBargeInGranted() => Increment(
        () => _localBargeInGrants++);

    public void RecordTranscriptRevisionMerged() => Increment(
        () => _transcriptRevisionsMerged++);

    public void RecordStaleResponseDiscarded() => Increment(
        () => _staleResponsesDiscarded++);

    public void RecordLifecycle(OwnedVoiceLifecycleEvent lifecycleEvent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lifecycleEvent.Event);
        lock (_gate)
        {
            _lifecycleCounts[lifecycleEvent.Event] =
                _lifecycleCounts.GetValueOrDefault(lifecycleEvent.Event) + 1;
            if (_lifecycleEvents.Count >= 2000)
            {
                _lifecycleEvents.RemoveAt(0);
            }

            _lifecycleEvents.Add(lifecycleEvent);
        }
    }

    public void RecordGroundedLatency(string kind, TimeSpan elapsed)
    {
        lock (_gate)
        {
            RecordLatency(_latencies, kind, elapsed);
        }
    }

    public void RecordGroundedStage(
        string kind,
        string stage,
        TimeSpan elapsed)
    {
        lock (_gate)
        {
            RecordLatency(
                _stageLatencies,
                $"{kind}/{stage}",
                elapsed);
        }
    }

    public void RecordDeliveredFrame(DeliveredVisualEvidence evidence)
    {
        lock (_gate)
        {
            _deliveredFrames.Add(evidence);
        }
    }

    public OwnedVoiceSessionSummary Complete(
        MicaSessionQualitySnapshot quality,
        DateTimeOffset endedAt)
    {
        lock (_gate)
        {
            var latencies = _latencies.ToDictionary(
                static pair => pair.Key,
                static pair => Summarize(pair.Value),
                StringComparer.Ordinal);
            var stageLatencies = _stageLatencies.ToDictionary(
                static pair => pair.Key,
                static pair => Summarize(pair.Value),
                StringComparer.Ordinal);
            return new OwnedVoiceSessionSummary(
                _sessionId,
                _voiceThreadId,
                _groundedThreadId,
                _startedAt,
                endedAt,
                Math.Max(0, (endedAt - _startedAt).TotalSeconds),
                quality,
                _realtimeTravelerTurns,
                _explicitVisualRequests,
                _investigationRequests,
                _delegatedHandoffs,
                _automaticTurnsStarted,
                _automaticTurnsCompleted,
                _automaticTurnsPreempted,
                _automaticTurnsSkippedLowConfidence,
                _automaticTurnsSkippedQueuedSpeech,
                _duplicateHandoffsSuppressed,
                _captureFailures,
                _styleCorrections,
                latencies,
                stageLatencies,
                _deliveredFrames.ToArray(),
                4,
                quality,
                _audibleCompletedTurns,
                _audibleTruncatedTurns,
                _assistantOnAssistantInterruptions,
                _travelerBargeIns,
                _localBargeInGrants,
                _transcriptRevisionsMerged,
                _staleResponsesDiscarded,
                new Dictionary<string, int>(
                    _lifecycleCounts,
                    StringComparer.Ordinal),
                _lifecycleEvents.ToArray());
        }
    }

    private static void RecordLatency(
        IDictionary<string, List<double>> destination,
        string key,
        TimeSpan elapsed)
    {
        if (!destination.TryGetValue(key, out var values))
        {
            values = [];
            destination[key] = values;
        }

        values.Add(elapsed.TotalMilliseconds);
    }

    private void Increment(Action action)
    {
        lock (_gate)
        {
            action();
        }
    }

    private static LatencySummary Summarize(IReadOnlyCollection<double> values)
    {
        var ordered = values.Order().ToArray();
        return new LatencySummary(
            ordered.Length,
            Math.Round(ordered.Average(), 1),
            Math.Round(Percentile(ordered, 0.50), 1),
            Math.Round(Percentile(ordered, 0.95), 1),
            Math.Round(ordered[^1], 1));
    }

    private static double Percentile(IReadOnlyList<double> ordered, double percentile)
    {
        if (ordered.Count == 1)
        {
            return ordered[0];
        }

        var position = percentile * (ordered.Count - 1);
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);
        if (lower == upper)
        {
            return ordered[lower];
        }

        var fraction = position - lower;
        return ordered[lower] + ((ordered[upper] - ordered[lower]) * fraction);
    }
}

public sealed class OwnedVoiceSessionSummaryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly AppPaths _paths;
    private readonly AppSettings _settings;

    public OwnedVoiceSessionSummaryStore(AppPaths paths, AppSettings settings)
    {
        _paths = paths;
        _settings = settings;
    }

    public async Task<string> WriteAsync(
        OwnedVoiceSessionSummary summary,
        CancellationToken cancellationToken = default)
    {
        _paths.EnsureRuntimeDirectories();
        var fileName =
            $"{summary.StartedAt:yyyyMMdd-HHmmss}-{summary.SessionId}.json";
        var path = Path.Combine(_paths.SessionSummaryDirectory, fileName);
        await File.WriteAllTextAsync(
            path,
            JsonSerializer.Serialize(summary, JsonOptions),
            cancellationToken);
        Prune();
        return path;
    }

    private void Prune()
    {
        var files = new DirectoryInfo(_paths.SessionSummaryDirectory)
            .EnumerateFiles("*.json")
            .OrderByDescending(static file => file.LastWriteTimeUtc)
            .ToArray();
        foreach (var file in files.Skip(_settings.SessionSummaryRetentionCount))
        {
            try
            {
                file.Delete();
            }
            catch (IOException)
            {
            }
        }
    }
}
