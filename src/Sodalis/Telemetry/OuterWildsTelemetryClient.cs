using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Sodalis.Configuration;
using Sodalis.Diagnostics;

namespace Sodalis.Telemetry;

public sealed class OuterWildsTelemetryClient : IAsyncDisposable
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaximumReconnectDelay = TimeSpan.FromSeconds(10);
    private const int MaximumBufferedEvents = 64;
    private const int MaximumSnapshotHistory = 48;
    private const int MaximumPendingDiscoveries = 32;
    private static readonly HashSet<string> RetainedDiscoveryEvents =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "SHIP_LOG_FACT_REVEALED",
            "NOMAI_TEXT_REVEALED",
            "SIGNAL_IDENTIFIED",
        };
    private static readonly HashSet<string> ContextPushEvents =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "SCENE_LOADED",
            "LOOP_STARTED",
            "LOOP_ENDED",
            "LOCATION_CHANGED",
            "PLAYER_ENTERED_SHIP",
            "PLAYER_EXITED_SHIP",
            "ITEM_INSERTED",
            "ITEM_REMOVED",
            "LOOK_TARGET_CHANGED",
            "CONVERSATION_STARTED",
            "CONVERSATION_ENDED",
            "PLAYER_DIED",
            "PLAYER_DAMAGED",
            "DREAM_WORLD_ENTERED",
            "DREAM_WORLD_EXITED",
            "MAJOR_WORLD_EVENT",
            "SHIP_LOG_FACT_REVEALED",
            "NOMAI_TEXT_REVEALED",
            "SIGNAL_IDENTIFIED",
        };

    private readonly AppSettings _settings;
    private readonly AppPaths _paths;
    private readonly AppLog _log;
    private readonly object _gate = new();
    private readonly Queue<TelemetryEvent> _events = new();
    private readonly Queue<TelemetrySnapshot> _snapshotHistory = new();
    private readonly Dictionary<string, TelemetryEvent> _pendingDiscoveries =
        new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _runLoop;
    private TelemetrySnapshot? _snapshot;
    private TelemetryPlayerProgress? _progress;
    private OuterWildsTelemetryStatus _status =
        new(false, false, "WebSocket", null, null, null, null, 0, null, null);

    public OuterWildsTelemetryClient(
        AppSettings settings,
        AppPaths paths,
        AppLog log)
    {
        _settings = settings;
        _paths = paths;
        _log = log;
    }

    public event EventHandler? StateChanged;

    public event EventHandler<TelemetryEvent>? ImportantEventReceived;

    public event EventHandler<TelemetryPlayerProgress>? ProgressReceived;

    public static bool IsRealtimeContextPushEvent(string eventType) =>
        ContextPushEvents.Contains(eventType);

    public void Start()
    {
        lock (_gate)
        {
            _runLoop ??= Task.Run(() => RunAsync(_shutdown.Token));
            _status = _status with { Running = true };
        }
    }

    public TelemetrySnapshot? GetCurrentGameState()
    {
        lock (_gate)
        {
            return _snapshot;
        }
    }

    public TelemetryPlayerProgress? GetCurrentPlayerProgress()
    {
        lock (_gate)
        {
            return _progress;
        }
    }

    public IReadOnlyList<TelemetryEvent> GetRecentGameEvents(
        TimeSpan? maximumAge = null,
        int maximumCount = 20,
        DateTimeOffset? now = null)
    {
        var cutoff = (now ?? DateTimeOffset.UtcNow)
            - (maximumAge ?? TimeSpan.FromSeconds(90));
        lock (_gate)
        {
            return _events
                .Where(item => item.TimestampUtc >= cutoff)
                .TakeLast(Math.Clamp(maximumCount, 1, MaximumBufferedEvents))
                .ToArray();
        }
    }

    public IReadOnlyList<string> GetPendingDiscoveryEventIds()
    {
        lock (_gate)
        {
            return _pendingDiscoveries.Keys.ToArray();
        }
    }

    public void AcknowledgeDiscoveryEvents(IEnumerable<string> eventIds)
    {
        lock (_gate)
        {
            foreach (var eventId in eventIds)
            {
                _pendingDiscoveries.Remove(eventId);
            }
        }
    }

    public OuterWildsTelemetryStatus GetTelemetryStatus()
    {
        lock (_gate)
        {
            return _status;
        }
    }

    public string BuildContext(
        DateTimeOffset? now = null,
        bool includeIdentityEvidence = true,
        bool includeLoopState = true) =>
        GameStateContextFormatter.Format(
            GetCurrentGameState(),
            GetContextEvents(now ?? DateTimeOffset.UtcNow),
            GetTelemetryStatus(),
            TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds),
            now ?? DateTimeOffset.UtcNow,
            includeIdentityEvidence: includeIdentityEvidence,
            includeLoopState: includeLoopState);

    public string BuildRealtimeToolContext(
        DateTimeOffset? now = null,
        bool includeLoopState = true) =>
        RealtimeGameStateToolFormatter.Format(
            GetCurrentGameState(),
            GetTelemetryStatus(),
            TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds),
            now ?? DateTimeOffset.UtcNow,
            includeLoopState);

    public string BuildContextForEvidence(
        DateTimeOffset evidenceTimestamp,
        DateTimeOffset? now = null,
        bool includeIdentityEvidence = true,
        bool includeLoopState = true)
    {
        TelemetrySnapshot? snapshot;
        lock (_gate)
        {
            snapshot = _snapshotHistory
                .OrderBy(item =>
                    Math.Abs((item.TimestampUtc - evidenceTimestamp).Ticks))
                .FirstOrDefault()
                ?? _snapshot;
        }

        return GameStateContextFormatter.Format(
            snapshot,
            GetContextEvents(evidenceTimestamp),
            GetTelemetryStatus(),
            TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds),
            now ?? DateTimeOffset.UtcNow,
            evidenceTimestamp,
            includeIdentityEvidence,
            includeLoopState);
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        if (_runLoop is not null)
        {
            try
            {
                await _runLoop;
            }
            catch (OperationCanceledException)
            {
            }
        }

        lock (_gate)
        {
            _status = _status with { Running = false, Connected = false };
        }

        _shutdown.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var delay = ReconnectDelay;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
                var uri = new Uri(
                    $"ws://127.0.0.1:{_settings.TelemetryWebSocketPort}/telemetry/");
                await socket.ConnectAsync(uri, cancellationToken);
                var connectedAt = DateTimeOffset.UtcNow;
                lock (_gate)
                {
                    _status = _status with
                    {
                        Connected = true,
                        ConnectedAt = connectedAt,
                        Transport = "WebSocket",
                        LastError = null,
                    };
                }

                _log.Info($"Outer Wilds telemetry connected at {uri}.");
                StateChanged?.Invoke(this, EventArgs.Empty);
                delay = ReconnectDelay;
                await ReceiveLoopAsync(socket, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                var fallbackRead = TryReadFileFallback();
                lock (_gate)
                {
                    _status = _status with
                    {
                        Connected = false,
                        Transport = fallbackRead ? "Atomic JSON fallback" : "WebSocket",
                        LastError = exception.Message,
                    };
                }

                if (!fallbackRead)
                {
                    _log.WarningRateLimited(
                        "telemetry-connect",
                        $"Outer Wilds telemetry is unavailable: {exception.Message}",
                        TimeSpan.FromSeconds(30));
                }

                StateChanged?.Invoke(this, EventArgs.Empty);
                await Task.Delay(delay, cancellationToken);
                delay = TimeSpan.FromSeconds(
                    Math.Min(delay.TotalSeconds * 2, MaximumReconnectDelay.TotalSeconds));
            }
            finally
            {
                lock (_gate)
                {
                    _status = _status with { Connected = false };
                }
            }
        }
    }

    private async Task ReceiveLoopAsync(
        ClientWebSocket socket,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (socket.State == WebSocketState.Open
            && !cancellationToken.IsCancellationRequested)
        {
            message.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                message.Write(buffer, 0, result.Count);
                if (message.Length > 1024 * 1024)
                {
                    throw new InvalidDataException(
                        "Telemetry message exceeded the 1 MiB safety limit.");
                }
            }
            while (!result.EndOfMessage);

            var json = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            AcceptMessage(TelemetryProtocolParser.Parse(json), DateTimeOffset.UtcNow);
        }
    }

    public void AcceptMessage(
        ParsedTelemetryMessage message,
        DateTimeOffset receivedAt)
    {
        TelemetryEvent? important = null;
        TelemetryPlayerProgress? progress = null;
        lock (_gate)
        {
            switch (message.Kind)
            {
                case TelemetryMessageKind.Hello when message.Hello is not null:
                    _status = _status with
                    {
                        ModVersion = message.Hello.ModVersion,
                        LastMessageAt = receivedAt,
                    };
                    break;
                case TelemetryMessageKind.Snapshot when message.Snapshot is not null:
                    if (_snapshot is null
                        || message.Snapshot.Sequence > _snapshot.Sequence
                        || message.Snapshot.TimestampUtc > _snapshot.TimestampUtc)
                    {
                        _snapshot = message.Snapshot;
                        _snapshotHistory.Enqueue(message.Snapshot);
                        while (_snapshotHistory.Count > MaximumSnapshotHistory)
                        {
                            _snapshotHistory.Dequeue();
                        }
                    }

                    _status = _status with
                    {
                        LastMessageAt = receivedAt,
                        SnapshotTimestamp = _snapshot.TimestampUtc,
                        SnapshotSequence = _snapshot.Sequence,
                    };
                    break;
                case TelemetryMessageKind.Progress when message.Progress is not null:
                    if (_progress is null
                        || message.Progress.Sequence >= _progress.Sequence
                        || message.Progress.TimestampUtc > _progress.TimestampUtc)
                    {
                        _progress = message.Progress;
                        progress = message.Progress;
                    }

                    _status = _status with
                    {
                        LastMessageAt = receivedAt,
                    };
                    break;
                case TelemetryMessageKind.Event when message.Event is not null:
                    if (_events.All(item => item.EventId != message.Event.EventId))
                    {
                        _events.Enqueue(message.Event);
                        while (_events.Count > MaximumBufferedEvents)
                        {
                            _events.Dequeue();
                        }

                        if (RetainedDiscoveryEvents.Contains(message.Event.Type))
                        {
                            _pendingDiscoveries[message.Event.EventId] = message.Event;
                            while (_pendingDiscoveries.Count > MaximumPendingDiscoveries)
                            {
                                var oldest = _pendingDiscoveries.Values
                                    .OrderBy(item => item.TimestampUtc)
                                    .First();
                                _pendingDiscoveries.Remove(oldest.EventId);
                            }
                        }

                        if (IsRealtimeContextPushEvent(message.Event.Type))
                        {
                            important = message.Event;
                        }
                    }

                    _status = _status with
                    {
                        LastMessageAt = receivedAt,
                        BufferedEvents = _events.Count,
                    };
                    break;
            }
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
        if (important is not null)
        {
            ImportantEventReceived?.Invoke(this, important);
        }
        if (progress is not null)
        {
            ProgressReceived?.Invoke(this, progress);
        }
    }

    private IReadOnlyList<TelemetryEvent> GetContextEvents(DateTimeOffset now)
    {
        var recent = GetRecentGameEvents(now: now);
        lock (_gate)
        {
            var pending = _pendingDiscoveries.Values
                .OrderBy(item => item.TimestampUtc)
                .ToArray();
            var pendingIds = pending
                .Select(item => item.EventId)
                .ToHashSet(StringComparer.Ordinal);
            var ordinary = recent
                .Where(item => !pendingIds.Contains(item.EventId))
                .TakeLast(Math.Max(0, MaximumBufferedEvents - pending.Length));
            return ordinary.Concat(pending).ToArray();
        }
    }

    private bool TryReadFileFallback()
    {
        if (!_settings.TelemetryFileFallbackEnabled)
        {
            return false;
        }

        try
        {
            var path = Path.Combine(
                _paths.TelemetryDirectory,
                "current-state.json");
            if (!File.Exists(path))
            {
                return false;
            }

            var writeTime = File.GetLastWriteTimeUtc(path);
            if (DateTime.UtcNow - writeTime
                > TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds))
            {
                return false;
            }

            AcceptMessage(
                TelemetryProtocolParser.Parse(File.ReadAllText(path)),
                DateTimeOffset.UtcNow);
            var progressPath = Path.Combine(
                _paths.TelemetryDirectory,
                "current-progress.json");
            if (File.Exists(progressPath)
                && DateTime.UtcNow - File.GetLastWriteTimeUtc(progressPath)
                    <= TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds))
            {
                AcceptMessage(
                    TelemetryProtocolParser.Parse(File.ReadAllText(progressPath)),
                    DateTimeOffset.UtcNow);
            }
            return true;
        }
        catch (Exception exception)
        {
            _log.WarningRateLimited(
                "telemetry-file-fallback",
                $"Telemetry file fallback could not be read: {exception.Message}",
                TimeSpan.FromSeconds(30));
            return false;
        }
    }
}
