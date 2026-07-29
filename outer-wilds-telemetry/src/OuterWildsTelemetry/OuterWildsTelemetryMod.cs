using HarmonyLib;
using OuterWildsTelemetry.Configuration;
using OuterWildsTelemetry.Events;
using OuterWildsTelemetry.State;
using OuterWildsTelemetry.Trackers;
using OuterWildsTelemetry.Transport;
using OWML.Common;
using OWML.ModHelper;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OuterWildsTelemetry;

public sealed class OuterWildsTelemetryMod : ModBehaviour
{
    internal static OuterWildsTelemetryMod Instance { get; private set; }

    private TelemetryConfig _config;
    private GameStateCollector _collector;
    private PlayerProgressCollector _progressCollector;
    private EventDetector _events;
    private LoopbackWebSocketServer _server;
    private FileTelemetryWriter _files;
    private Harmony _harmony;
    private float _nextSnapshotAt;
    private float _nextProgressAt;
    private long _sequence;
    private GameStateSnapshot _latest;
    private PlayerProgressSnapshot _latestProgress;
    private string _progressSignature;
    private readonly HashSet<string> _discoveryKeys =
        new HashSet<string>(StringComparer.Ordinal);
    private readonly List<IWorldEventTracker> _worldTrackers =
        new List<IWorldEventTracker>();
    private int _consecutiveSlowSnapshots;
    private float _lastSlowWarningAt = -1000f;

    private void Start()
    {
        Instance = this;
        _config = TelemetryConfig.From(ModHelper.Config);
        _collector = new GameStateCollector(_config);
        _progressCollector = new PlayerProgressCollector();
        _events = new EventDetector();
        _files = new FileTelemetryWriter();
        _worldTrackers.Add(new MajorWorldEventTracker(PublishEvent));
        ModHelper.Console.WriteLine(
            "[Telemetry] Starting mod 0.2.0 with protocol 2.",
            MessageType.Info);
        StartServer();

        _harmony = new Harmony("Sodalis.OuterWildsTelemetry");
        try
        {
            _harmony.PatchAll(typeof(OuterWildsTelemetryMod).Assembly);
        }
        catch (Exception exception)
        {
            ModHelper.Console.WriteLine(
                $"One or more discovery hooks were unavailable; "
                + $"snapshot telemetry will continue: {exception.Message}",
                MessageType.Warning);
        }
        SceneManager.sceneLoaded += OnSceneLoaded;
        InitializeCurrentScene();
        ModHelper.Console.WriteLine(
            "Sodalis telemetry initialized (read-only, loopback only).",
            MessageType.Success);
    }

    public override void Configure(IModConfig config)
    {
        _config = TelemetryConfig.From(config);
        if (_collector == null)
            return;
        _collector = new GameStateCollector(_config);
        InitializeCurrentScene();
        StartServer();
    }

    private void Update()
    {
        if (_collector == null)
            return;
        if (Time.realtimeSinceStartup >= _nextProgressAt)
        {
            _nextProgressAt = Time.realtimeSinceStartup + 2f;
            CollectAndPublishProgress();
        }
        if (Time.realtimeSinceStartup < _nextSnapshotAt)
            return;
        _nextSnapshotAt = Time.realtimeSinceStartup + 1f / _config.SnapshotRateHz;

        try
        {
            var startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            var snapshot = _collector.Collect(Interlocked.Increment(ref _sequence));
            _latest = snapshot;
            Publish("snapshot", snapshot);
            if (_config.FileOutputEnabled)
                _files.WriteSnapshot(snapshot);
            foreach (var telemetryEvent in _events.Compare(snapshot))
                PublishEvent(telemetryEvent);
            foreach (var worldTracker in _worldTrackers)
                worldTracker.Update(snapshot);
            RecordSnapshotTiming(startedAt);
        }
        catch (Exception exception)
        {
            ModHelper.Console.WriteLine(
                $"Telemetry snapshot failed safely: {exception.Message}",
                MessageType.Error);
        }
    }

    private void CollectAndPublishProgress()
    {
        try
        {
            var progress = _progressCollector.Collect(
                Interlocked.Read(ref _sequence));
            var signature = PlayerProgressCollector.Signature(progress);
            if (string.Equals(signature, _progressSignature, StringComparison.Ordinal))
                return;
            _progressSignature = signature;
            _latestProgress = progress;
            Publish("progress", progress);
            if (_config.FileOutputEnabled)
                _files.WriteProgress(progress);
        }
        catch (Exception exception)
        {
            ModHelper.Console.WriteLine(
                $"Player progress collection deferred safely: {exception.Message}",
                MessageType.Warning);
        }
    }

    private void RecordSnapshotTiming(long startedAt)
    {
        var elapsedMilliseconds =
            (System.Diagnostics.Stopwatch.GetTimestamp() - startedAt)
            * 1000d
            / System.Diagnostics.Stopwatch.Frequency;
        if (_config.DebugLogging && _sequence % 20 == 0)
        {
            ModHelper.Console.WriteLine(
                $"[Telemetry.Performance] Snapshot {_sequence} took "
                + $"{elapsedMilliseconds:F2} ms.",
                MessageType.Info);
        }

        _consecutiveSlowSnapshots = elapsedMilliseconds > 25
            ? _consecutiveSlowSnapshots + 1
            : 0;
        if (_consecutiveSlowSnapshots >= 4
            && Time.realtimeSinceStartup - _lastSlowWarningAt >= 30f)
        {
            _lastSlowWarningAt = Time.realtimeSinceStartup;
            ModHelper.Console.WriteLine(
                $"[Telemetry.Performance] Snapshot collection repeatedly exceeded "
                + $"25 ms (latest {elapsedMilliseconds:F2} ms).",
                MessageType.Warning);
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) =>
        InitializeCurrentScene();

    private void InitializeCurrentScene()
    {
        try
        {
            var scene = LoadManager.GetCurrentScene();
            _collector.InitializeScene(scene);
            _events.Reset();
            foreach (var worldTracker in _worldTrackers)
                worldTracker.Initialize();
            _nextProgressAt = 0f;
            ModHelper.Console.WriteLine(
                $"[Telemetry.Scene] Initialized {scene}.",
                MessageType.Info);
        }
        catch (Exception exception)
        {
            ModHelper.Console.WriteLine(
                $"Scene telemetry initialization deferred: {exception.Message}",
                MessageType.Warning);
        }
    }

    private void StartServer()
    {
        _server?.Dispose();
        _server = null;
        if (!_config.WebSocketEnabled)
            return;
        try
        {
            _server = new LoopbackWebSocketServer(
                _config.WebSocketPort,
                message => ModHelper.Console.WriteLine(message, MessageType.Info),
                InitialMessages);
            _server.Start();
            if (_latest != null)
                Publish("snapshot", _latest);
        }
        catch (Exception exception)
        {
            ModHelper.Console.WriteLine(
                $"WebSocket unavailable; atomic file telemetry remains available: "
                + exception.Message,
                MessageType.Warning);
        }
    }

    internal void PublishExternal(string type, params (string Key, object Value)[] data)
    {
        if (!ShouldPublish(type))
        {
            return;
        }

        if (type == "SHIP_LOG_FACT_REVEALED"
            || type == "NOMAI_TEXT_REVEALED"
            || type == "SIGNAL_IDENTIFIED")
        {
            var key = type + ":"
                + string.Join("|", data.Select(item => item.Value?.ToString() ?? ""));
            if (!_discoveryKeys.Add(key))
                return;
            _nextProgressAt = 0f;
        }

        var telemetryEvent = new TelemetryEvent
        {
            Type = type,
            Sequence = Interlocked.Read(ref _sequence),
            TimestampUtc = DateTime.UtcNow,
            LoopElapsedSeconds = _latest?.LoopElapsedSeconds,
        };
        foreach (var pair in data)
            telemetryEvent.Data[pair.Key] = pair.Value;
        if (_latest?.Location != null)
        {
            telemetryEvent.Data["astroObject"] = _latest.Location.AstroObject;
            telemetryEvent.Data["sector"] = _latest.Location.Sector;
            telemetryEvent.Data["subsector"] = _latest.Location.Subsector;
        }

        PublishEvent(telemetryEvent);
    }

    private bool ShouldPublish(string type) =>
        type switch
        {
            "SHIP_LOG_FACT_REVEALED" => _config.TrackShipLog,
            "NOMAI_TEXT_REVEALED" => _config.TrackNomaiText,
            "SIGNAL_IDENTIFIED" => _config.TrackSignals,
            "PROBE_PHOTO_TAKEN" => _config.TrackProbe,
            _ => true,
        };

    internal static void TryPublishExternal(
        string type,
        params (string Key, object Value)[] data)
    {
        try
        {
            Instance?.PublishExternal(type, data);
        }
        catch (Exception exception)
        {
            Instance?.ModHelper.Console.WriteLine(
                $"[Telemetry.Patch] {type} failed safely: {exception.Message}",
                MessageType.Warning);
        }
    }

    private void PublishEvent(TelemetryEvent telemetryEvent)
    {
        Publish("event", telemetryEvent);
        if (_config.FileOutputEnabled)
            _files.AppendEvent(telemetryEvent);
    }

    private void Publish(string kind, object value) =>
        _server?.Broadcast(TelemetryJson.Serialize(kind, value));

    private IEnumerable<string> InitialMessages()
    {
        yield return TelemetryJson.Serialize(
            "hello",
            new
            {
                protocolVersion = 2,
                modVersion = "0.2.0",
                gameScene = _latest?.Game?.Scene ?? "Unknown",
                capabilities = new[]
                {
                    "snapshots",
                    "events",
                    "location",
                    "look-target",
                    "discoveries",
                    "player-progress",
                    "file-fallback",
                },
            });
        if (_latest != null)
            yield return TelemetryJson.Serialize("snapshot", _latest);
        if (_latestProgress != null)
            yield return TelemetryJson.Serialize("progress", _latestProgress);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        _harmony?.UnpatchSelf();
        _server?.Dispose();
        foreach (var worldTracker in _worldTrackers)
            worldTracker.Dispose();
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }
}
