using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using NAudio.Wave;
using Sodalis.Capture;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Lore;
using Sodalis.Models;
using Sodalis.Personality;
using Sodalis.Telemetry;

namespace Sodalis.Codex;

public sealed record SodalisOwnedVoiceStatus(
    bool Running,
    bool Starting,
    string? ThreadId,
    string Model,
    string ReasoningEffort,
    string? Microphone,
    string? Playback,
    DateTimeOffset? LastVisualTurnAt,
    DateTimeOffset? NextVisualTurnAt,
    DateTimeOffset? LastCharacterRefreshAt,
    int CharacterRefreshCount,
    string? CurrentVocalColor,
    int? LastSpokenWordCount,
    int? LastSpokenSentenceCount,
    int? LastPersonalityQualityScore,
    string? LastOpeningKey,
    int RepetitionRepairCount,
    MicaSessionQualitySnapshot SessionQuality,
    int PersonalityIssueCount,
    string? LastPersonalityIssue,
    string? LastError);

public sealed class OwnedVoiceUnexpectedlyStoppedEventArgs(string message) : EventArgs
{
    public string Message { get; } = message;
}

internal enum OwnedVoiceStartKind
{
    ExpeditionLaunch,
    RealtimeRecovery,
}

public sealed class SodalisOwnedVoiceService : IAsyncDisposable
{
    // Realtime owns ordinary traveler conversation end to end. The isolated
    // grounded generator and speech lane are reserved for exact-word
    // investigation turns and startup/recovery speech.
    private static bool UsesGroundedConversationTurns => false;
    private static bool ProactiveHeartbeatsEnabled => false;
    internal const string GroundedSpeechTransportPrompt =
        """
        You are Mica's dedicated grounded-speech renderer. No microphone is
        connected to this session. Remain completely silent unless the client
        explicitly appends speech text. When it does, speak only the supplied
        text exactly once, verbatim. Never preface, rewrite, extend, repeat, or
        follow it with another turn. The supplied text can contain several
        sentences; continue through its final word even when an earlier
        sentence sounds complete. Developer context is silent control data.
        """;
    private static readonly TimeSpan GroundedTurnTimeout =
        TimeSpan.FromSeconds(25);
    private static readonly TimeSpan StartupRecapTurnTimeout =
        TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RealtimeGuidanceRefreshInterval =
        TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ProvisionalInvestigationCommitTimeout =
        TimeSpan.FromSeconds(3);
    private const string StartupRecapReasoningEffort = "xhigh";
    private const int MaximumRecentRealtimeTranscriptEntries = 4;
    private const int MaximumRecentRealtimeTranscriptCharacters = 320;
    private const int MaximumHeartbeatTravelerTranscriptEntries = 16;
    private const int MaximumHeartbeatTravelerTranscriptCharacters = 800;

    private sealed class AutomaticVisualTurnState(
        CancellationTokenSource cancellation)
    {
        public CancellationTokenSource Cancellation { get; } = cancellation;

        public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;

        public string? TurnId { get; set; }

        public bool ResponseReady { get; set; }
    }

    private sealed class GroundedGenerationTiming(
        Stopwatch stopwatch,
        DateTimeOffset startedAt,
        double acknowledgementMilliseconds,
        string kind)
    {
        private int _firstDeltaRecorded;

        public Stopwatch Stopwatch { get; } = stopwatch;

        public DateTimeOffset StartedAt { get; } = startedAt;

        public double AcknowledgementMilliseconds { get; } =
            acknowledgementMilliseconds;

        public string Kind { get; } = kind;

        public bool TryRecordFirstDelta() =>
            Interlocked.Exchange(ref _firstDeltaRecorded, 1) == 0;
    }

    public const string IntelligenceModel = "gpt-5.6-sol";
    public const string IntelligenceReasoningEffort = "low";

    private const int InputSampleRate = 24000;
    private const int BitsPerSample = 16;
    private const int Channels = 1;

    private readonly AppSettings _settings;
    private readonly AppPaths _paths;
    private readonly CaptureCoordinator _coordinator;
    private readonly GameWindowController _gameWindowController;
    private readonly ExpeditionProgressStore _progressStore;
    private readonly ExpeditionJournalStore _journalStore;
    private readonly StartupGreetingHistoryStore _startupGreetingHistoryStore;
    private readonly PrivateVisualLoreContext _visualLoreContext;
    private readonly AppLog _log;
    private readonly OuterWildsTelemetryClient? _telemetry;
    private readonly MicaCharacterDirector _characterDirector = new();
    private readonly GroundedLatencyBridgeDirector _latencyBridgeDirector = new();
    private readonly MicaConversationQualityTracker _conversationQualityTracker = new();
    private readonly MicaSessionQualityMetrics _sessionQualityMetrics = new();
    private readonly OwnedVoiceSessionTelemetry _sessionTelemetry = new();
    private readonly OwnedVoiceDiagnosticTrace _diagnosticTrace;
    private readonly OwnedVoiceSessionSummaryStore _sessionSummaryStore;
    private readonly GroundedTurnResponseTracker _turnResponses = new();
    private readonly GroundedSpeechInputGate _groundedSpeechInputGate = new();
    private readonly VoiceFloorArbiter _voiceFloor = new();
    private readonly LocalSpeechOnsetDetector _localSpeechOnsetDetector = new();
    private readonly RealtimeTranscriptWatchdog _realtimeTranscriptWatchdog =
        new();
    private readonly RealtimeSpeechContextCoalescer
        _realtimeSpeechContextCoalescer = new();
    private readonly RealtimeUtteranceLatencyTracker
        _realtimeLatencyTracker = new();
    private readonly RealtimeGuidanceCache _realtimeGuidanceCache = new();
    private readonly StaleSpeechDrainTracker _staleSpeechDrainTracker = new();
    private readonly TranscriptRevisionCoalescer _transcriptCoalescer = new();
    private readonly ProactiveHeartbeatScheduler _heartbeatScheduler;
    private readonly ConcurrentDictionary<string, byte> _activeVoiceTurns =
        new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _voiceTurnAudioBaselines =
        new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _suppressedVoiceTurns =
        new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource>
        _delegatedRelayCancellations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, GroundedGenerationTiming>
        _groundedGenerationTimings = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset>
        _pendingGroundedFirstDeltas = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset>
        _pendingSpeechRequests = new(StringComparer.Ordinal);
    private string _selectedGroundedModel = IntelligenceModel;
    private readonly Queue<string> _recentRealtimeTranscript = new();
    private readonly Queue<string> _recentHeartbeatTravelerTranscript = new();
    private readonly object _stateGate = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SemaphoreSlim _groundedTurnGate = new(1, 1);
    private readonly SemaphoreSlim _telemetryContextGate = new(1, 1);
    private readonly SemaphoreSlim _realtimeGuidanceRefreshGate = new(1, 1);
    private readonly Random _random = new();
    private readonly Channel<byte[]> _microphoneChunks =
        Channel.CreateBounded<byte[]>(
            new BoundedChannelOptions(40)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
            });
    private readonly Channel<string> _userTranscripts =
        Channel.CreateUnbounded<string>(
            new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false,
            });

    private CodexAppServerClient? _client;
    private WebRtcTransportBridge? _webRtc;
    private WebRtcTransportBridge? _groundedSpeechWebRtc;
    private WaveInEvent? _microphoneCapture;
    private CancellationTokenSource? _runCancellation;
    private Task? _microphonePump;
    private Task? _visualLoop;
    private Task? _transcriptLoop;
    private Task? _startupGreetingTask;
    private string? _threadId;
    private string? _groundedThreadId;
    private string? _groundedSpeechThreadId;
    private string? _pendingCharacterCorrection;
    private string? _lastQueuedTranscript;
    private DateTimeOffset _lastQueuedTranscriptAt;
    private long _lastLatencyBridgeUnixMilliseconds;
    private DateTimeOffset _lastConversationalActivityAt;
    private double _microphonePeak;
    private int _voiceOutputActive;
    private int _groundedSpeechOutputActive;
    private int _travelerSpeaking;
    private long _realtimeAudioSequence;
    private long _realtimeInputBytesForwarded;
    private DateTimeOffset _currentAudioStartedAt;
    private string? _currentAudioId;
    private int _groundedTurnInProgress;
    private int _pendingUserTranscripts;
    private int _suppressDelegatedVoiceResponses;
    private int _provisionalVisualMute;
    private int _silenceInProgress;
    private int _localTravelerPreemptionMute;
    private int _microphoneBargeInActive;
    private int _characterRefreshInProgress;
    private int _characterRefreshRequested;
    private int _assistantTranscriptCount;
    private int _unexpectedStopInProgress;
    private int _transportRestartInProgress;
    private int _latencyBridgeInProgress;
    private int _conversationFillerHandoffPending;
    private int _captureOutageActive;
    private int _awaitingTravelerName;
    private int _startupGreetingPending;
    private int _consecutiveLowConfidenceHeartbeats;
    private int _investigationInProgress;
    private int _realtimeOutputMuted;
    private string? _lastLatencyBridgeOpening;
    private string? _pendingAssistantTranscript;
    private string? _latestTravelerTranscript;
    private string? _pendingCommittedHeartbeatAudioId;
    private string? _heartbeatBlockedReason;
    private string _provisionalUserTranscript = "";
    private string? _promotedProvisionalTranscript;
    private DateTimeOffset _promotedProvisionalTranscriptAt;
    private string? _durableInvestigationTranscript;
    private StoredFrame? _durableInvestigationFrame;
    private Task _latencyBridgeTask = Task.CompletedTask;
    private CancellationTokenSource? _latencyBridgeCancellation;
    private TaskCompletionSource<string>? _remoteSdp;
    private TaskCompletionSource<string>? _groundedSpeechRemoteSdp;
    private string? _groundedSpeechAudioId;
    private VoiceFloorOwner _groundedSpeechAudioOwner;
    private DateTimeOffset _groundedSpeechAudioStartedAt;
    private AutomaticVisualTurnState? _automaticVisualTurn;
    private long _lastTelemetryContextSequence = -1;
    private string? _lastTelemetryContextEventId;
    private string? _lastRealtimeGuidance;
    private DateTimeOffset _lastRealtimeGuidanceAt;
    private SodalisOwnedVoiceStatus _status = new(
        false,
        false,
        null,
        IntelligenceModel,
        IntelligenceReasoningEffort,
        null,
        null,
        null,
        null,
        null,
        0,
        null,
        null,
        null,
        null,
        null,
        0,
        new MicaSessionQualitySnapshot(
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        0,
        null,
        null);

    public SodalisOwnedVoiceService(
        AppSettings settings,
        AppPaths paths,
        CaptureCoordinator coordinator,
        GameWindowController gameWindowController,
        ExpeditionProgressStore progressStore,
        PrivateVisualLoreContext visualLoreContext,
        AppLog log,
        OuterWildsTelemetryClient? telemetry = null)
    {
        _settings = settings;
        _paths = paths;
        _coordinator = coordinator;
        _gameWindowController = gameWindowController;
        _progressStore = progressStore;
        _journalStore = new ExpeditionJournalStore(paths);
        _startupGreetingHistoryStore = new StartupGreetingHistoryStore(paths);
        _visualLoreContext = visualLoreContext;
        _log = log;
        _telemetry = telemetry;
        _diagnosticTrace = new OwnedVoiceDiagnosticTrace(
            paths.LogDirectory,
            settings.OwnedVoiceDiagnosticContentLoggingEnabled,
            log);
        if (_telemetry is not null)
        {
            _telemetry.ImportantEventReceived += OnImportantTelemetryEvent;
        }
        _sessionSummaryStore = new OwnedVoiceSessionSummaryStore(paths, settings);
        _heartbeatScheduler = new ProactiveHeartbeatScheduler(
            TimeSpan.FromSeconds(settings.OwnedVoiceHeartbeatMinimumSeconds),
            TimeSpan.FromSeconds(settings.OwnedVoiceHeartbeatMaximumSeconds),
            TimeSpan.FromSeconds(
                settings.OwnedVoiceHeartbeatHardMaximumSeconds),
            TimeSpan.FromMilliseconds(settings.OwnedVoiceQuietMilliseconds),
            _random.Next);
        _log.MessageWritten += OnLogMessageWritten;
        _lastConversationalActivityAt = DateTimeOffset.UtcNow;
        if (ProactiveHeartbeatsEnabled)
        {
            ArmHeartbeat(_lastConversationalActivityAt);
        }
    }

    public event EventHandler<OwnedVoiceUnexpectedlyStoppedEventArgs>?
        UnexpectedlyStopped;

    public SodalisOwnedVoiceStatus GetStatus()
    {
        lock (_stateGate)
        {
            return _status;
        }
    }

    public Task NotifyVisualFrameAsync(
        StoredFrame frame,
        CancellationToken cancellationToken = default)
    {
        _diagnosticTrace.Record(
            "visual-link.frame",
            new
            {
                frame.CapturedAt,
                frame.Path,
                transportUpdateSuppressed = true,
            });
        return Task.CompletedTask;
    }

    public Task NotifyVisualUnavailableAsync(
        string reason,
        CancellationToken cancellationToken = default)
    {
        _diagnosticTrace.Record(
            "visual-link.unavailable",
            new
            {
                reason,
                transportUpdateSuppressed = true,
            });
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken = default) =>
        StartAsync(
            ensureGameWindow: true,
            OwnedVoiceStartKind.ExpeditionLaunch,
            cancellationToken);

    internal async Task StartAsync(
        bool ensureGameWindow,
        OwnedVoiceStartKind startKind,
        CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            await StartWithLifecycleLockAsync(
                ensureGameWindow,
                startKind,
                cancellationToken);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task StartWithLifecycleLockAsync(
        bool ensureGameWindow,
        OwnedVoiceStartKind startKind,
        CancellationToken cancellationToken)
    {
        lock (_stateGate)
        {
            if (_status.Running || _status.Starting)
            {
                return;
            }

            _status = _status with
            {
                Starting = true,
                LastError = null,
            };
        }

        if (HasRuntimeResources())
        {
            await StopCoreAsync();
        }

        _conversationQualityTracker.Reset();
        _sessionQualityMetrics.Reset();
        try
        {
            if (ensureGameWindow)
            {
                var game = await _gameWindowController.EnsureRunningAndVisibleAsync(
                    launchIfMissing: true,
                    cancellationToken);
                if (!game.WindowReady)
                {
                    throw new GameCaptureException(game.Message);
                }
            }

            var microphoneNumber = FindWaveInDevice(
                _settings.OwnedVoicePhysicalMicrophoneContains,
                out var microphoneName);
            const string playbackName = "Windows default playback (WebRTC)";
            var codexExecutable = CodexAppServerClient.LocateExecutable(
                _settings.CodexExecutablePath);

            _runCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);
            _client = new CodexAppServerClient(codexExecutable, _log);
            _client.NotificationReceived += OnAppServerNotification;
            await _client.StartAsync(_runCancellation.Token);
            _selectedGroundedModel = await _client.ResolvePreferredModelAsync(
                [
                    IntelligenceModel,
                    _settings.OwnedVoiceInvestigationModel,
                    _settings.OwnedVoiceGroundedModel,
                    _settings.OwnedVoiceLookModel,
                ],
                _runCancellation.Token);
            _webRtc = new WebRtcTransportBridge(_log);
            _webRtc.OutputActivityChanged += OnWebRtcOutputActivityChanged;
            _webRtc.RealtimeControlEventReceived +=
                OnRealtimeControlEventReceived;
            var offer = await _webRtc.CreateOfferAsync(_runCancellation.Token);
            var initialDirection = _characterDirector.NextDirection();

            var threadResult = await _client.RequestAsync(
                "thread/start",
                new
                {
                    cwd = _paths.ProjectDirectory,
                    runtimeWorkspaceRoots = new[] { _paths.ProjectDirectory },
                    model = _selectedGroundedModel,
                    allowProviderModelFallback = false,
                    approvalPolicy = "never",
                    sandbox = "danger-full-access",
                    personality = "none",
                    ephemeral = false,
                    config = new Dictionary<string, object>
                    {
                        ["features.realtime_conversation"] = true,
                        ["model_reasoning_effort"] = IntelligenceReasoningEffort,
                        ["model_verbosity"] = "low",
                        // Realtime receives the compact Voice-specific character and
                        // guidance contracts below. Loading AGENTS.md here would
                        // duplicate those rules and consume the live conversation
                        // window; the grounded investigation thread keeps project docs.
                        ["project_doc_max_bytes"] = 0,
                        ["notify"] = Array.Empty<string>(),
                        ["developer_instructions"] =
                            _characterDirector.FullGenerationContract
                            + Environment.NewLine
                            + _visualLoreContext.BuildRealtimeDeveloperInstructions(),
                    },
                    threadSource = "realtime_voice",
                    sessionStartSource = "startup",
                },
                _runCancellation.Token);
            _threadId = threadResult
                .GetProperty("thread")
                .GetProperty("id")
                .GetString()
                ?? throw new InvalidDataException(
                    "Codex thread/start did not return a thread id.");

            var groundedThreadResult = await _client.RequestAsync(
                "thread/start",
                new
                {
                    cwd = _paths.ProjectDirectory,
                    runtimeWorkspaceRoots = new[] { _paths.ProjectDirectory },
                    model = _selectedGroundedModel,
                    allowProviderModelFallback = false,
                    approvalPolicy = "never",
                    sandbox = "danger-full-access",
                    personality = "none",
                    ephemeral = true,
                    config = new Dictionary<string, object>
                    {
                        ["model_reasoning_effort"] = IntelligenceReasoningEffort,
                        ["model_verbosity"] = "low",
                        ["project_doc_max_bytes"] =
                            _settings.OwnedVoiceGroundedProjectDocMaxBytes,
                        ["notify"] = Array.Empty<string>(),
                        ["developer_instructions"] =
                            _characterDirector.FullGenerationContract
                            + Environment.NewLine
                            + _visualLoreContext.BuildInterpreterDeveloperInstructions(),
                    },
                    threadSource = "realtime_voice",
                    sessionStartSource = "startup",
                },
                _runCancellation.Token);
            _groundedThreadId = groundedThreadResult
                .GetProperty("thread")
                .GetProperty("id")
                .GetString()
                ?? throw new InvalidDataException(
                    "Codex grounded thread/start did not return a thread id.");

            var groundedSpeechThreadResult = await _client.RequestAsync(
                "thread/start",
                new
                {
                    cwd = _paths.ProjectDirectory,
                    runtimeWorkspaceRoots = new[] { _paths.ProjectDirectory },
                    model = _selectedGroundedModel,
                    allowProviderModelFallback = false,
                    approvalPolicy = "never",
                    sandbox = "danger-full-access",
                    personality = "none",
                    ephemeral = true,
                    config = new Dictionary<string, object>
                    {
                        ["features.realtime_conversation"] = true,
                        ["model_reasoning_effort"] = "low",
                        ["model_verbosity"] = "low",
                        ["project_doc_max_bytes"] = 0,
                        ["notify"] = Array.Empty<string>(),
                        ["developer_instructions"] =
                            GroundedSpeechTransportPrompt,
                    },
                    threadSource = "realtime_voice",
                    sessionStartSource = "startup",
                },
                _runCancellation.Token);
            _groundedSpeechThreadId = groundedSpeechThreadResult
                .GetProperty("thread")
                .GetProperty("id")
                .GetString()
                ?? throw new InvalidDataException(
                    "Codex grounded speech thread/start did not return a thread id.");
            _sessionTelemetry.Start(
                _threadId,
                _groundedThreadId,
                DateTimeOffset.UtcNow);
            _diagnosticTrace.Start(
                _sessionTelemetry.SessionId,
                _threadId,
                _groundedThreadId);

            try
            {
                await _client.RequestAsync(
                    "thread/name/set",
                    new
                    {
                        threadId = _threadId,
                        name = $"Sodalis Voice Expedition {DateTime.Now:yyyy-MM-dd HH:mm}",
                    },
                    _runCancellation.Token);
            }
            catch (Exception exception)
            {
                _log.Warning($"Could not name the Sodalis Voice thread: {exception.Message}");
            }

            _remoteSdp = new TaskCompletionSource<string>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var initialTelemetryEventIds =
                _telemetry?.GetPendingDiscoveryEventIds() ?? [];
            var initialRealtimeGuidance =
                await BuildRealtimeGuidanceContextAsync(_runCancellation.Token);
            _realtimeGuidanceCache.Store(
                BuildRealtimeGuidanceCacheKey(),
                initialRealtimeGuidance,
                DateTimeOffset.UtcNow);
            RememberRealtimeGuidance(initialRealtimeGuidance, DateTimeOffset.UtcNow);
            async Task StartRealtimeAsync(string? voice)
            {
                await _client.RequestAsync(
                    "thread/realtime/start",
                    new
                    {
                        threadId = _threadId,
                        outputModality = "audio",
                        version = _settings.OwnedVoiceRealtimeVersion,
                        voice,
                        // The grounded startup turn owns the single greeting.
                        // Enabling realtime startup context here causes an
                        // unsolicited second greeting before that turn.
                        includeStartupContext = false,
                        initialItems = new object[]
                        {
                            new
                            {
                                role = "developer",
                                text = _characterDirector.BuildDeveloperRefresh(
                                    initialDirection),
                            },
                            new
                            {
                                role = "developer",
                                text = BuildTelemetryContext(),
                            },
                            new
                            {
                                role = "developer",
                                text = initialRealtimeGuidance,
                            },
                        },
                        clientManagedHandoffs = true,
                        codexResponsesAsItems = false,
                        codexResponseHandoffMode = "commentary",
                        flushTranscriptTailOnSessionEnd = true,
                        transport = new
                        {
                            type = "webrtc",
                            sdp = offer,
                        },
                        prompt = _characterDirector.SessionPrompt,
                    },
                    _runCancellation.Token);
            }

            try
            {
                await StartRealtimeAsync(_settings.OwnedVoiceRealtimeVoice);
            }
            catch (Exception exception) when (
                _settings.OwnedVoiceRealtimeVoice.Equals(
                    "sol",
                    StringComparison.OrdinalIgnoreCase))
            {
                _log.Warning(
                    $"Realtime voice 'sol' is unavailable; retrying with the "
                    + $"account default voice: {exception.Message}");
                await StartRealtimeAsync(null);
            }
            _telemetry?.AcknowledgeDiscoveryEvents(initialTelemetryEventIds);

            var answer = await _remoteSdp.Task.WaitAsync(
                TimeSpan.FromSeconds(30),
                _runCancellation.Token);
            await _webRtc.ApplyAnswerAsync(answer, _runCancellation.Token);
            await _webRtc.WaitForConnectionAsync(_runCancellation.Token);

            _groundedSpeechWebRtc = new WebRtcTransportBridge(_log);
            _groundedSpeechWebRtc.OutputActivityChanged +=
                OnGroundedSpeechOutputActivityChanged;
            var groundedSpeechOffer =
                await _groundedSpeechWebRtc.CreateOfferAsync(
                    _runCancellation.Token);
            _groundedSpeechRemoteSdp = new TaskCompletionSource<string>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            async Task StartGroundedSpeechRealtimeAsync(string? voice)
            {
                await _client.RequestAsync(
                    "thread/realtime/start",
                    new
                    {
                        threadId = _groundedSpeechThreadId,
                        outputModality = "audio",
                        version = _settings.OwnedVoiceRealtimeVersion,
                        voice,
                        includeStartupContext = false,
                        initialItems = new object[]
                        {
                            new
                            {
                                role = "developer",
                                text = GroundedSpeechTransportPrompt,
                            },
                        },
                        clientManagedHandoffs = true,
                        codexResponsesAsItems = false,
                        codexResponseHandoffMode = "commentary",
                        flushTranscriptTailOnSessionEnd = false,
                        transport = new
                        {
                            type = "webrtc",
                            sdp = groundedSpeechOffer,
                        },
                        prompt = GroundedSpeechTransportPrompt,
                    },
                    _runCancellation.Token);
            }

            try
            {
                await StartGroundedSpeechRealtimeAsync(
                    _settings.OwnedVoiceRealtimeVoice);
            }
            catch (Exception exception) when (
                _settings.OwnedVoiceRealtimeVoice.Equals(
                    "sol",
                    StringComparison.OrdinalIgnoreCase))
            {
                _log.Warning(
                    "Grounded speech voice 'sol' is unavailable; retrying with "
                    + $"the account default voice: {exception.Message}");
                await StartGroundedSpeechRealtimeAsync(null);
            }

            var groundedSpeechAnswer =
                await _groundedSpeechRemoteSdp.Task.WaitAsync(
                    TimeSpan.FromSeconds(30),
                    _runCancellation.Token);
            await _groundedSpeechWebRtc.ApplyAnswerAsync(
                groundedSpeechAnswer,
                _runCancellation.Token);
            await _groundedSpeechWebRtc.WaitForConnectionAsync(
                _runCancellation.Token);
            await _groundedSpeechWebRtc.SetOutputMutedAsync(
                true,
                _runCancellation.Token);
            // The Codex app-server realtime transport currently rejects the
            // public Realtime API's session.audio.input update asynchronously.
            // That error can close the session after this call has returned, so
            // use the supported server-default VAD and our local coalescer.
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "vad.server-default",
                    Mode: "server_default",
                    Reason: "app-server-compatible"));
            // Realtime owns ordinary conversation. Grounded investigation and
            // startup speech mute this lane only while their higher-priority
            // exact-speech delivery owns the floor.
            await _webRtc.SetOutputMutedAsync(false, _runCancellation.Token);
            Interlocked.Exchange(ref _realtimeOutputMuted, 0);

            // Starting the app-server/WebRTC session can take foreground focus long
            // enough for borderless/fullscreen games to minimize. Restore the game
            // once after transport setup so the traveler returns to the expedition.
            var restoredGame = await _gameWindowController.EnsureRunningAndVisibleAsync(
                launchIfMissing: false,
                _runCancellation.Token);
            if (!restoredGame.WindowReady)
            {
                _log.Warning(
                    "Outer Wilds could not be restored after Voice transport setup: "
                    + restoredGame.Message);
            }

            StartAudio(microphoneNumber);
            Interlocked.Exchange(ref _startupGreetingPending, 1);
            _groundedSpeechInputGate.Begin(
                allowBargeIn: false,
                endOnOutputCompletion: false);
            _lastConversationalActivityAt = DateTimeOffset.UtcNow;
            if (ProactiveHeartbeatsEnabled)
            {
                ArmHeartbeat(_lastConversationalActivityAt);
            }
            _microphonePump = Task.Run(
                () => PumpMicrophoneAsync(_runCancellation.Token),
                CancellationToken.None);
            _transcriptLoop = Task.Run(
                () => RunTranscriptLoopAsync(_runCancellation.Token),
                CancellationToken.None);
            _visualLoop = Task.Run(
                () => RunVisualLoopAsync(_runCancellation.Token),
                CancellationToken.None);

            lock (_stateGate)
            {
                _status = _status with
                {
                    Running = true,
                    Starting = false,
                    ThreadId = _threadId,
                    Microphone = microphoneName,
                    Playback = playbackName,
                    NextVisualTurnAt = EstimateNextVisualTurnAt(),
                    LastCharacterRefreshAt = DateTimeOffset.UtcNow,
                    CharacterRefreshCount = 1,
                    CurrentVocalColor = initialDirection.VocalColor,
                    LastSpokenWordCount = null,
                    LastSpokenSentenceCount = null,
                    LastPersonalityQualityScore = null,
                    LastOpeningKey = null,
                    RepetitionRepairCount = 0,
                    SessionQuality = _sessionQualityMetrics.GetSnapshot(),
                    PersonalityIssueCount = 0,
                    LastPersonalityIssue = null,
                    LastError = null,
                };
            }

            _log.Info(
                $"Sodalis-owned Voice started on thread {_threadId}, with grounded "
                + $"telemetry and investigation work isolated on {_groundedThreadId}, using "
                + $"'{microphoneName}' -> '{playbackName}'.");
            _startupGreetingTask = Task.Run(
                () => RunStartupGreetingWhenReadyAsync(
                    startKind,
                    _runCancellation.Token),
                CancellationToken.None);

            RequeueDurableInvestigationAfterRecovery();
        }
        catch (Exception exception)
        {
            lock (_stateGate)
            {
                _status = _status with
                {
                    Running = false,
                    Starting = false,
                    LastError = _status.LastError ?? exception.Message,
                };
            }

            _log.Error("Sodalis-owned Voice failed to start.", exception);
            await StopCoreAsync();
            throw;
        }
    }

    public async Task StopAsync()
    {
        await _lifecycleGate.WaitAsync();
        try
        {
            await StopWithLifecycleLockAsync();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task StopWithLifecycleLockAsync()
    {
        Interlocked.Exchange(ref _durableInvestigationTranscript, null);
        Interlocked.Exchange(ref _durableInvestigationFrame, null);
        lock (_stateGate)
        {
            if (!_status.Running
                && !_status.Starting
                && !HasRuntimeResources())
            {
                return;
            }

            _status = _status with
            {
                Running = false,
                Starting = false,
                NextVisualTurnAt = null,
            };
        }

        var quality = _sessionQualityMetrics.GetSnapshot();
        var summary = _sessionTelemetry.Complete(
            quality,
            DateTimeOffset.UtcNow);
        _diagnosticTrace.Record(
            "session.summary",
            summary);
        _diagnosticTrace.Stop();
        await StopCoreAsync();
        await WriteSessionSummaryAsync(summary);
        _log.Info(
            "Sodalis-owned Voice stopped. "
            + $"Session quality {quality.AverageQualityScore:F1}/100 across "
            + $"{quality.EvaluatedTurns} evaluated turns; information-bearing lore + causality "
            + $"{quality.LoreAndCausalityTurns}/{quality.SubstantiveTurns}, "
            + $"concise dense {quality.ConciseInformationDenseTurns}, "
            + $"expressive {quality.ExpressiveSubstantiveTurns}/{quality.SubstantiveTurns}, "
            + $"playful {quality.PlayfulSubstantiveTurns}/{quality.SubstantiveTurns}, "
            + $"social {quality.SocialSubstantiveTurns}/{quality.SubstantiveTurns}, "
            + $"service/stage/question violations "
            + $"{quality.ServiceNarrationTurns}/{quality.StageDirectionTurns}/"
            + $"{quality.QuestionDominatedTurns}, expletive turns "
            + $"{quality.ExpletiveTurns}.");
    }

    public async Task PushTelemetryTurnNowAsync(
        CancellationToken cancellationToken = default)
    {
        if (!GetStatus().Running)
        {
            throw new InvalidOperationException("Sodalis-owned Voice is not running.");
        }

        await PushTelemetryTurnAsync(startup: false, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_telemetry is not null)
        {
            _telemetry.ImportantEventReceived -= OnImportantTelemetryEvent;
        }

        await StopAsync();
        _log.MessageWritten -= OnLogMessageWritten;
    }

    private void StartAudio(int microphoneNumber)
    {
        _microphoneCapture = new WaveInEvent
        {
            DeviceNumber = microphoneNumber,
            WaveFormat = new WaveFormat(InputSampleRate, BitsPerSample, Channels),
            BufferMilliseconds = 40,
            NumberOfBuffers = 3,
        };
        _microphoneCapture.DataAvailable += OnMicrophoneDataAvailable;
        _microphoneCapture.RecordingStopped += OnMicrophoneRecordingStopped;

        _microphoneCapture.StartRecording();
    }

    private async Task PumpMicrophoneAsync(CancellationToken cancellationToken)
    {
        await foreach (var chunk in _microphoneChunks.Reader.ReadAllAsync(cancellationToken))
        {
            var webRtc = _webRtc;
            if (webRtc is null)
            {
                continue;
            }

            await webRtc.AppendInputAudioAsync(
                chunk,
                InputSampleRate,
                cancellationToken);
            var totalBytes = Interlocked.Add(
                ref _realtimeInputBytesForwarded,
                chunk.Length);
            _realtimeTranscriptWatchdog.ObserveInputForwarded(
                DateTimeOffset.UtcNow,
                totalBytes);
        }
    }

    private async Task RunVisualLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var now = DateTimeOffset.UtcNow;
            if (Volatile.Read(ref _startupGreetingPending) != 0)
            {
                _heartbeatScheduler.ObserveBusy(now);
                RecordHeartbeatBlockedTransition(
                    "startup-waiting-for-playable-game",
                    now);
                UpdateNextVisualTurnStatus();
                continue;
            }

            if (_realtimeTranscriptWatchdog.ShouldRecover(
                    now,
                    Volatile.Read(ref _microphonePeak)
                        >= _settings.OwnedVoiceMicrophoneActivityThreshold,
                    _webRtc?.IsConnected == true))
            {
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "realtime.transcript-watchdog-triggered",
                        Reason: "local-speech-without-server-vad-or-transcript"));
                _log.Warning(
                    "Local microphone speech was repeatedly detected without "
                    + "server VAD or transcript events; rebuilding realtime Voice.");
                _ = HandleUnexpectedRealtimeStopAsync(
                    "The realtime transcription path stopped accepting microphone speech.",
                    restartVisualLoop: true);
                return;
            }

            if (!ProactiveHeartbeatsEnabled)
            {
                continue;
            }

            var floor = _voiceFloor.Snapshot();
            var blockedReason =
                Volatile.Read(ref _travelerSpeaking) != 0
                    ? "traveler-speaking"
                    : Volatile.Read(ref _microphonePeak)
                        >= _settings.OwnedVoiceMicrophoneActivityThreshold
                        ? "microphone-active"
                    : IsVoiceOutputActive()
                        ? "voice-output"
                        : floor.Owner != VoiceFloorOwner.None
                            ? "voice-floor"
                        : IsAnyTurnInProgress()
                            ? "turn-in-progress"
                            : Volatile.Read(ref _pendingUserTranscripts) != 0
                                ? "queued-traveler-speech"
                                : null;
            if (blockedReason is not null)
            {
                _heartbeatScheduler.ObserveBusy(now);
                RecordHeartbeatBlockedTransition(blockedReason, now);
                UpdateNextVisualTurnStatus();
                continue;
            }

            RecordHeartbeatBlockedTransition(null, now);
            if (!_heartbeatScheduler.IsReady(now))
            {
                continue;
            }

            try
            {
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "heartbeat.due",
                        Mode: "heartbeat",
                        Owner: VoiceFloorOwner.Heartbeat.ToString()));
                await PushTelemetryTurnAsync(startup: false, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                RecordCaptureFailureIfRelevant(exception);
                if (exception is GameCaptureException)
                {
                    _sessionTelemetry.RecordLifecycle(
                        new OwnedVoiceLifecycleEvent(
                            DateTimeOffset.UtcNow,
                            "heartbeat.capture-unavailable",
                            Mode: "heartbeat",
                            Reason: exception.GetType().Name));
                    ArmHeartbeat(DateTimeOffset.UtcNow);
                    _log.Info(
                        "Automatic visual turn skipped because no fresh game "
                        + "frame was available.");
                    continue;
                }

                _heartbeatScheduler.Retry(
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromSeconds(5));
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "heartbeat.retry",
                        Mode: "heartbeat",
                        Reason: exception.GetType().Name));
                lock (_stateGate)
                {
                    _status = _status with
                    {
                        LastError = exception.Message,
                        NextVisualTurnAt = EstimateNextVisualTurnAt(),
                    };
                }

                _log.Warning($"Direct visual turn deferred: {exception.Message}");
            }
        }
    }

    private async Task WaitForTurnIdleAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (IsAnyTurnInProgress()
            && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(100, cancellationToken);
        }

        if (IsAnyTurnInProgress())
        {
            throw new TimeoutException(
                "The initial realtime response did not clear before the first visual turn.");
        }
    }

    private async Task PushTelemetryTurnAsync(
        bool startup,
        CancellationToken cancellationToken,
        bool recovery = false,
        string? requiredStartupProfileKey = null)
    {
        var gateEntered = startup
            ? await WaitForGroundedTurnGateAsync(cancellationToken)
            : await _groundedTurnGate.WaitAsync(0, cancellationToken);
        if (!gateEntered)
        {
            throw new InvalidOperationException(
                "Codex is already handling another expedition turn.");
        }

        AutomaticVisualTurnState? automaticTurn = null;
        if (!startup)
        {
            automaticTurn = new AutomaticVisualTurnState(
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken));
            lock (_stateGate)
            {
                _automaticVisualTurn = automaticTurn;
            }
        }

        var turnCancellation = automaticTurn?.Cancellation.Token
            ?? cancellationToken;
        try
        {
            if (!startup && Volatile.Read(ref _pendingUserTranscripts) > 0)
            {
                _sessionTelemetry.RecordAutomaticSkippedQueuedSpeech();
                _heartbeatScheduler.ObserveBusy(DateTimeOffset.UtcNow);
                _log.Info(
                    "Automatic telemetry turn remains pending because traveler "
                    + "speech is queued.");
                return;
            }

            var client = _client
                ?? throw new InvalidOperationException("Codex app-server is unavailable.");
            var threadId = _groundedThreadId
                ?? throw new InvalidOperationException(
                    "Sodalis grounded context has no thread.");
            var profile = GroundedTurnProfile.For(
                recovery
                    ? GroundedTurnMode.Recovery
                    : startup
                        ? GroundedTurnMode.Startup
                    : GroundedTurnMode.Heartbeat,
                _settings);
            var progressTask = _progressStore.LoadAsync(turnCancellation);
            var journalTask = profile.IncludeJournal
                ? _journalStore.LoadBriefingAsync(
                    recentLimit: profile.RecentJournalLimit,
                    openThreadLimit: profile.OpenThreadLimit,
                    cancellationToken: turnCancellation)
                : Task.FromResult(ExpeditionJournalBriefing.Empty);
            var greetingHistoryTask = startup && !recovery
                ? _startupGreetingHistoryStore.LoadAsync(turnCancellation)
                : Task.FromResult(StartupGreetingHistory.Empty);
            await Task.WhenAll(
                progressTask,
                journalTask,
                greetingHistoryTask);

            if (!startup)
            {
                _sessionTelemetry.RecordAutomaticStarted();
            }

            var greetingHistory = await greetingHistoryTask;
            var direction = startup && !recovery
                ? MicaCharacterDirector.DirectionForSequence(
                    greetingHistory.Sequence)
                : _characterDirector.NextDirection();
            var progress = await progressTask;
            var preferredTravelerName = TravelerNameSelection.From(progress);
            var telemetryPrompt = _characterDirector.BuildTelemetryTurnPrompt(
                startup,
                direction,
                recovery,
                greetingHistory,
                preferredTravelerName);
            var liveContext =
                BuildTelemetryContext(includeIdentityEvidence: false)
                + Environment.NewLine
                + Environment.NewLine
                + (profile.Mode == GroundedTurnMode.Heartbeat
                    ? BuildHeartbeatTravelerTranscriptContext()
                        + Environment.NewLine
                        + Environment.NewLine
                    : "")
                + BuildRecentRealtimeContext()
                + Environment.NewLine
                + Environment.NewLine
                + telemetryPrompt;
            var journal = await journalTask;
            var knowledgeContext =
                _visualLoreContext.BuildTurnGroundingContext(
                    progress,
                    frameAttached: false,
                    journal: journal,
                    comprehensiveRecap: startup && !recovery);
            if (profile.Mode == GroundedTurnMode.Heartbeat)
            {
                knowledgeContext +=
                    Environment.NewLine
                    + Environment.NewLine
                    + _visualLoreContext.BuildRealtimeGuidanceContext(
                        progress,
                        journal,
                        BuildRealtimeGuidanceQuery(),
                        BuildRealtimeLocationQuery(),
                        BuildRealtimeLoreScope());
            }

            var text =
                knowledgeContext
                + Environment.NewLine
                + Environment.NewLine
                + liveContext;
            var input = new List<object>
            {
                new
                {
                    type = "text",
                    text,
                },
            };

            Action<string> onTurnStarted = turnId =>
            {
                if (automaticTurn is null)
                {
                    return;
                }

                var shouldInterrupt = false;
                lock (_stateGate)
                {
                    if (ReferenceEquals(_automaticVisualTurn, automaticTurn))
                    {
                        automaticTurn.TurnId = turnId;
                        shouldInterrupt =
                            automaticTurn.Cancellation.IsCancellationRequested;
                    }
                }

                if (shouldInterrupt)
                {
                    _ = InterruptAutomaticVisualTurnAsync(
                        client,
                        threadId,
                        turnId);
                }
            };
            GroundedTurnResponse response;
            try
            {
                response = await RunGroundedCodexTurnAsync(
                    client,
                    threadId,
                    input,
                    profile.Kind,
                    turnCancellation,
                    onTurnStarted,
                    model: profile.Model,
                    reasoningEffort: profile.ReasoningEffort,
                    timeout: profile.Deadline);
            }
            catch (Exception exception) when (
                startup
                && profile.Model != IntelligenceModel
                && exception is InvalidDataException or TimeoutException)
            {
                _log.Warning(
                    $"Startup greeting generation failed on '{profile.Model}'; "
                    + $"retrying on '{IntelligenceModel}': {exception.Message}");
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "generation.startup-fallback",
                        Mode: profile.Kind,
                        Reason: $"{profile.Model}->{IntelligenceModel}"));
                response = await RunGroundedCodexTurnAsync(
                    client,
                    threadId,
                    input,
                    profile.Kind,
                    turnCancellation,
                    onTurnStarted,
                    model: IntelligenceModel,
                    reasoningEffort: IntelligenceReasoningEffort,
                    timeout: StartupRecapTurnTimeout);
            }
            if (automaticTurn is not null)
            {
                lock (_stateGate)
                {
                    if (ReferenceEquals(_automaticVisualTurn, automaticTurn))
                    {
                        automaticTurn.ResponseReady = true;
                    }
                }
            }

            var now = DateTimeOffset.UtcNow;
            if (!startup
                && string.Equals(
                    response.Text.Trim(),
                    "[SILENT]",
                    StringComparison.OrdinalIgnoreCase))
            {
                _log.Info(
                    "Proactive telemetry turn stayed silent because no useful "
                    + "new state or conversational thread warranted airtime.");
                ArmHeartbeat(now);
                return;
            }

            _lastConversationalActivityAt = now;
            lock (_stateGate)
            {
                _status = _status with
                {
                    LastVisualTurnAt = now,
                    NextVisualTurnAt = EstimateNextVisualTurnAt(),
                    LastError = null,
                };
            }

            _log.Info(
                $"Proactive telemetry turn started on thread {threadId}.");
            if (startup
                && !IsStartupGameStateStillReady(
                    requiredStartupProfileKey))
            {
                throw new StartupGameStateChangedException();
            }

            var spokenText = startup
                && string.IsNullOrWhiteSpace(preferredTravelerName)
                    ? TravelerNameSelection.EnsureDirectQuestion(response.Text)
                    : response.Text;
            var spoken = await SpeakGroundedResponseAsync(
                response.TurnId,
                spokenText,
                response.Kind,
                deliveredFrame: null,
                startup
                    ? StartupSpeechDeliveryPolicy.OwnerFor(
                        preferredTravelerName)
                    : VoiceFloorOwner.CommittedHeartbeat,
                turnCancellation);
            if (!spoken)
            {
                _sessionTelemetry.RecordStaleResponseDiscarded();
                if (!startup)
                {
                    _heartbeatScheduler.Retry(
                        DateTimeOffset.UtcNow,
                        TimeSpan.FromSeconds(5));
                }

                return;
            }
            if (!startup)
            {
                RememberConversationTranscript(
                    "assistant-heartbeat",
                    spokenText);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "heartbeat.conversation-context-committed",
                        GenerationId: response.TurnId,
                        Mode: GroundedTurnMode.Heartbeat.ToString(),
                        Owner: VoiceFloorOwner.CommittedHeartbeat.ToString(),
                        WordCount: CountWords(spokenText)));
            }

            if (startup)
            {
                Interlocked.Exchange(
                    ref _awaitingTravelerName,
                    preferredTravelerName is null
                    && TravelerNameSelection.ContainsDirectQuestion(spokenText)
                        ? 1
                        : 0);
            }

            if (startup && !recovery)
            {
                await _startupGreetingHistoryStore.RecordAsync(
                    greetingHistory,
                    spokenText,
                    turnCancellation);
            }

            if (!startup)
            {
                _sessionTelemetry.RecordAutomaticCompleted();
                ArmHeartbeat(DateTimeOffset.UtcNow);
            }
        }
        catch (OperationCanceledException) when (
            automaticTurn?.Cancellation.IsCancellationRequested == true
            && !cancellationToken.IsCancellationRequested)
        {
            _sessionTelemetry.RecordAutomaticPreempted();
            DeferNextVisualTurn();
            _log.Info(
                "Automatic telemetry turn preempted because the traveler spoke.");
        }
        finally
        {
            if (automaticTurn is not null)
            {
                lock (_stateGate)
                {
                    if (ReferenceEquals(_automaticVisualTurn, automaticTurn))
                    {
                        _automaticVisualTurn = null;
                    }
                }

                automaticTurn.Cancellation.Dispose();
            }

            Interlocked.Exchange(ref _groundedTurnInProgress, 0);
            _groundedTurnGate.Release();
        }
    }

    private async Task PushVisualTurnAsync(
        bool startup,
        CancellationToken cancellationToken)
    {
        var gateEntered = startup
            ? await WaitForGroundedTurnGateAsync(cancellationToken)
            : await _groundedTurnGate.WaitAsync(0, cancellationToken);
        if (!gateEntered)
        {
            throw new InvalidOperationException(
                "Codex is already handling another expedition turn.");
        }

        AutomaticVisualTurnState? automaticTurn = null;
        if (!startup)
        {
            automaticTurn = new AutomaticVisualTurnState(
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken));
            lock (_stateGate)
            {
                _automaticVisualTurn = automaticTurn;
            }
        }

        var turnCancellation = automaticTurn?.Cancellation.Token
            ?? cancellationToken;
        try
        {
            if (!startup && Volatile.Read(ref _pendingUserTranscripts) > 0)
            {
                _sessionTelemetry.RecordAutomaticSkippedQueuedSpeech();
                _heartbeatScheduler.ObserveBusy(DateTimeOffset.UtcNow);
                _log.Info(
                    "Automatic visual turn remains pending because traveler speech is queued.");
                return;
            }

            var client = _client
                ?? throw new InvalidOperationException("Codex app-server is unavailable.");
            var threadId = _groundedThreadId
                ?? throw new InvalidOperationException(
                    "Sodalis grounded vision has no thread.");
            var profile = GroundedTurnProfile.For(
                startup
                    ? GroundedTurnMode.Startup
                    : GroundedTurnMode.Heartbeat,
                _settings);
            var frameTask = _coordinator.CaptureNowAsync(
                startup ? "owned-voice-start" : "owned-voice-heartbeat",
                turnCancellation);
            var progressTask = _progressStore.LoadAsync(turnCancellation);
            var journalTask = profile.IncludeJournal
                ? _journalStore.LoadBriefingAsync(
                    recentLimit: profile.RecentJournalLimit,
                    openThreadLimit: profile.OpenThreadLimit,
                    cancellationToken: turnCancellation)
                : Task.FromResult(ExpeditionJournalBriefing.Empty);
            await Task.WhenAll(frameTask, progressTask, journalTask);
            var frame = await frameTask;
            if (!startup
                && !AutomaticVisualUpdatePolicy.ShouldGenerate(
                    frame.SceneConfidence,
                    _settings.OwnedVoiceMinimumSceneConfidence))
            {
                _sessionTelemetry.RecordAutomaticSkippedLowConfidence();
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "heartbeat.low-confidence",
                        Mode: "heartbeat",
                        Reason: frame.SceneConfidence.ToString("F3")));
                var consecutiveSkips = Interlocked.Increment(
                    ref _consecutiveLowConfidenceHeartbeats);
                _log.Info(
                    "Automatic visual turn skipped because scene confidence "
                    + $"{frame.SceneConfidence:F3} was below "
                    + $"{_settings.OwnedVoiceMinimumSceneConfidence:F3} "
                    + $"({consecutiveSkips} consecutive).");
                ArmHeartbeat(DateTimeOffset.UtcNow);
                return;
            }

            Interlocked.Exchange(ref _consecutiveLowConfidenceHeartbeats, 0);
            if (!startup)
            {
                _sessionTelemetry.RecordAutomaticStarted();
            }

            var direction = _characterDirector.NextDirection();
            var progress = await progressTask;
            var preferredTravelerName = TravelerNameSelection.From(progress);
            var journal = await journalTask;
            var frameIsUsable =
                startup
                && !frame.IsBlack
                && File.Exists(frame.Path);
            var telemetryPrompt = _characterDirector.BuildTelemetryTurnPrompt(
                startup,
                direction,
                preferredTravelerName: preferredTravelerName);
            var liveContext =
                BuildTelemetryContext(
                    frame.CapturedAt,
                    includeIdentityEvidence: false)
                + Environment.NewLine
                + Environment.NewLine
                + BuildRecentRealtimeContext()
                + Environment.NewLine
                + Environment.NewLine
                + telemetryPrompt;
            var knowledgeContext =
                _visualLoreContext.BuildTurnGroundingContext(
                    progress,
                    frameAttached: frameIsUsable,
                    journal: journal,
                    comprehensiveRecap: startup);
            if (profile.Mode == GroundedTurnMode.Heartbeat)
            {
                knowledgeContext +=
                    Environment.NewLine
                    + Environment.NewLine
                    + _visualLoreContext.BuildRealtimeGuidanceContext(
                        progress,
                        journal,
                        BuildRealtimeGuidanceQuery(),
                        BuildRealtimeLocationQuery(),
                        BuildRealtimeLoreScope());
            }

            var text =
                knowledgeContext
                + Environment.NewLine
                + Environment.NewLine
                + liveContext;

            var input = new List<object>
            {
                new
                {
                    type = "text",
                    text,
                },
            };
            if (frameIsUsable)
            {
                input.Add(
                    new
                    {
                        type = "localImage",
                        path = frame.Path,
                        detail = startup
                            ? VisualImageDetailSelector.ForStartupTurn()
                            : VisualImageDetailSelector.ForAutomaticTurn(
                                frame.SceneConfidence),
                    });
            }

            var response = await RunGroundedCodexTurnAsync(
                client,
                threadId,
                input,
                profile.Kind,
                turnCancellation,
                turnId =>
                {
                    if (automaticTurn is null)
                    {
                        return;
                    }

                    var shouldInterrupt = false;
                    lock (_stateGate)
                    {
                        if (ReferenceEquals(_automaticVisualTurn, automaticTurn))
                        {
                            automaticTurn.TurnId = turnId;
                            shouldInterrupt =
                                automaticTurn.Cancellation.IsCancellationRequested;
                        }
                    }

                    if (shouldInterrupt)
                    {
                        _ = InterruptAutomaticVisualTurnAsync(
                            client,
                            threadId,
                            turnId);
                    }
                },
                model: profile.Model,
                reasoningEffort: profile.ReasoningEffort,
                timeout: profile.Deadline);
            if (automaticTurn is not null)
            {
                lock (_stateGate)
                {
                    if (ReferenceEquals(_automaticVisualTurn, automaticTurn))
                    {
                        automaticTurn.ResponseReady = true;
                    }
                }
            }

            var now = DateTimeOffset.UtcNow;
            if (!startup
                && frameIsUsable
                && VisualEvidenceFreshnessPolicy.IsExpired(
                    frame.CapturedAt,
                    now,
                    TimeSpan.FromSeconds(
                        _settings.OwnedVoiceMaximumEvidenceAgeSeconds)))
            {
                try
                {
                    var refreshedFrame = await _coordinator.CaptureNowAsync(
                        "owned-voice-heartbeat-validation",
                        turnCancellation);
                    if (!refreshedFrame.IsBlack
                        && File.Exists(refreshedFrame.Path)
                        && !AutomaticVisualUpdatePolicy.ShouldGenerate(
                            refreshedFrame.SceneConfidence,
                            _settings.OwnedVoiceMinimumSceneConfidence))
                    {
                        frame = refreshedFrame;
                        frameIsUsable = true;
                        now = DateTimeOffset.UtcNow;
                        _sessionTelemetry.RecordLifecycle(
                            new OwnedVoiceLifecycleEvent(
                                now,
                                "heartbeat.evidence-refreshed",
                                GenerationId: response.TurnId,
                                Mode: profile.Mode.ToString(),
                                Reason: refreshedFrame.SceneConfidence.ToString(
                                    "F3")));
                    }
                    else
                    {
                        _sessionTelemetry.RecordLifecycle(
                            new OwnedVoiceLifecycleEvent(
                                DateTimeOffset.UtcNow,
                                "heartbeat.validation-changed",
                                GenerationId: response.TurnId,
                                Mode: profile.Mode.ToString(),
                                Reason: refreshedFrame.SceneConfidence.ToString(
                                    "F3")));
                    }
                }
                catch (Exception exception) when (
                    exception is not OperationCanceledException)
                {
                    _log.Warning(
                        "Could not validate a slow heartbeat against a fresh "
                        + "frame: "
                        + exception.Message);
                }
            }

            if (frameIsUsable
                && VisualEvidenceFreshnessPolicy.ShouldDiscardResponse(
                    profile.Mode,
                    frame.CapturedAt,
                    now,
                    TimeSpan.FromSeconds(
                        _settings.OwnedVoiceMaximumEvidenceAgeSeconds)))
            {
                _sessionTelemetry.RecordStaleResponseDiscarded();
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "response.stale-discarded",
                        GenerationId: response.TurnId,
                        Mode: profile.Mode.ToString(),
                        Reason: "visual-evidence-age"));
                if (startup)
                {
                    throw new TimeoutException(
                        "The startup visual response outlived its evidence.");
                }

                // Never turn a slow automatic answer into a retry storm. That
                // starves explicit visual commands and makes fresh frames appear
                // not to arrive.
                ArmHeartbeat(now);
                return;
            }

            _lastConversationalActivityAt = now;
            lock (_stateGate)
            {
                _status = _status with
                {
                    LastVisualTurnAt = now,
                    NextVisualTurnAt = EstimateNextVisualTurnAt(),
                    LastError = null,
                };
            }

            _log.Info(
                $"Direct visual turn started with {Path.GetFileName(frame.Path)} "
                + $"on thread {threadId}.");

            var spoken = await SpeakGroundedResponseAsync(
                response.TurnId,
                response.Text,
                response.Kind,
                frameIsUsable ? frame : null,
                startup
                    ? StartupSpeechDeliveryPolicy.OwnerFor(
                        preferredTravelerName)
                    : VoiceFloorOwner.CommittedHeartbeat,
                turnCancellation);
            if (!spoken)
            {
                _sessionTelemetry.RecordStaleResponseDiscarded();
                if (!startup)
                {
                    _heartbeatScheduler.Retry(
                        DateTimeOffset.UtcNow,
                        TimeSpan.FromSeconds(5));
                }

                return;
            }

            if (GroundedVisualStatePolicy.ShouldSynchronize(
                    spoken,
                    frameIsUsable))
            {
                await SynchronizeRealtimeGameStateAsync(
                    frame,
                    response.Text,
                    turnCancellation);
            }
            if (startup)
            {
                Interlocked.Exchange(
                    ref _awaitingTravelerName,
                    preferredTravelerName is null ? 1 : 0);
            }
            if (!startup)
            {
                _sessionTelemetry.RecordAutomaticCompleted();
                ArmHeartbeat(DateTimeOffset.UtcNow);
            }
        }
        catch (OperationCanceledException) when (
            automaticTurn?.Cancellation.IsCancellationRequested == true
            && !cancellationToken.IsCancellationRequested)
        {
            _sessionTelemetry.RecordAutomaticPreempted();
            DeferNextVisualTurn();
            _log.Info(
                "Automatic visual turn preempted because the traveler spoke.");
        }
        finally
        {
            if (automaticTurn is not null)
            {
                lock (_stateGate)
                {
                    if (ReferenceEquals(_automaticVisualTurn, automaticTurn))
                    {
                        _automaticVisualTurn = null;
                    }
                }

                automaticTurn.Cancellation.Dispose();
            }

            Interlocked.Exchange(ref _groundedTurnInProgress, 0);
            _groundedTurnGate.Release();
        }
    }

    private async Task<bool> WaitForGroundedTurnGateAsync(
        CancellationToken cancellationToken)
    {
        await _groundedTurnGate.WaitAsync(cancellationToken);
        return true;
    }

    private async Task RunTranscriptLoopAsync(CancellationToken cancellationToken)
    {
        await foreach (var transcript in _userTranscripts.Reader.ReadAllAsync(
            cancellationToken))
        {
            if (Interlocked.Decrement(ref _pendingUserTranscripts) < 0)
            {
                Interlocked.Exchange(ref _pendingUserTranscripts, 0);
            }
            try
            {
                await PushUserTurnWithRetryAsync(
                    transcript,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                await StopAndAwaitLatencyBridgeCompletionAsync(
                    cancellationToken);
                if (VisualRequestDetector.IsInvestigationRequest(transcript))
                {
                    Interlocked.Exchange(
                        ref _durableInvestigationTranscript,
                        null);
                    Interlocked.Exchange(
                        ref _durableInvestigationFrame,
                        null);
                    EndInvestigationProtection("terminal-failure");
                }

                RecordCaptureFailureIfRelevant(exception);
                lock (_stateGate)
                {
                    _status = _status with { LastError = exception.Message };
                }

                _log.Warning(
                    $"Grounded traveler turn failed: {exception.Message}");
                var visualRequest =
                    VisualRequestDetector.Classify(transcript)
                    != VisualRequestMode.None;
                await SpeakGroundedRecoveryAsync(
                    visualRequest
                        ? "traveler visual"
                        : "traveler conversation",
                    exception,
                    visualRequest,
                    cancellationToken);
            }
        }
    }

    private async Task PushUserTurnWithRetryAsync(
        string transcript,
        CancellationToken cancellationToken)
    {
        var investigation =
            VisualRequestDetector.IsInvestigationRequest(transcript);
        var investigationFrame = investigation
            ? Volatile.Read(ref _durableInvestigationFrame)
            : null;
        if (investigation && investigationFrame is null)
        {
            investigationFrame =
                await CaptureTravelerFrameAsync(cancellationToken);
            Interlocked.Exchange(
                ref _durableInvestigationFrame,
                investigationFrame);
        }

        if (investigationFrame is not null)
        {
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "investigation.evidence-frozen",
                    Mode: GroundedTurnMode.Investigation.ToString(),
                    Owner: VoiceFloorOwner.Investigation.ToString(),
                    Reason: Path.GetFileName(investigationFrame.Path)));
            _log.Info(
                "Investigation evidence frozen from "
                + $"{Path.GetFileName(investigationFrame.Path)}.");
        }

        var maximumAttempts = investigation ? 3 : 1;
        for (var attempt = 1; attempt <= maximumAttempts; attempt++)
        {
            try
            {
                await PushUserTurnAsync(
                    transcript,
                    investigationFrame,
                    cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (
                cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (attempt < maximumAttempts)
            {
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "investigation.retry",
                        Mode: GroundedTurnMode.Investigation.ToString(),
                        Reason: $"{attempt}:{exception.GetType().Name}"));
                _log.Warning(
                    $"Investigation attempt {attempt} failed; the durable "
                    + "long-form request will retry: "
                    + exception.Message);
                await Task.Delay(
                    TimeSpan.FromMilliseconds(500 * attempt),
                    cancellationToken);
            }
        }
    }

    private async Task PushUserTurnAsync(
        string transcript,
        StoredFrame? frozenInvestigationFrame,
        CancellationToken cancellationToken)
    {
        await _groundedTurnGate.WaitAsync(cancellationToken);
        try
        {
            var client = _client
                ?? throw new InvalidOperationException("Codex app-server is unavailable.");
            var threadId = _groundedThreadId
                ?? throw new InvalidOperationException(
                    "Sodalis grounded vision has no thread.");
            Interlocked.Exchange(ref _groundedTurnInProgress, 1);

            var visualMode = VisualRequestDetector.Classify(transcript);
            var visualRequest = visualMode != VisualRequestMode.None;
            var profile = GroundedTurnProfile.For(
                visualRequest
                    ? GroundedTurnMode.Investigation
                    : GroundedTurnMode.Conversation,
                _settings);
            var preparationStopwatch = Stopwatch.StartNew();
            var progressTask = _progressStore.LoadAsync(cancellationToken);
            var journalTask = profile.IncludeJournal
                ? _journalStore.LoadBriefingAsync(
                    recentLimit: profile.RecentJournalLimit,
                    openThreadLimit: profile.OpenThreadLimit,
                    cancellationToken: cancellationToken)
                : Task.FromResult(ExpeditionJournalBriefing.Empty);
            var captureTask = frozenInvestigationFrame is not null
                ? Task.FromResult<StoredFrame?>(frozenInvestigationFrame)
                : visualRequest
                    ? CaptureTravelerFrameAsync(cancellationToken)
                : Task.FromResult<StoredFrame?>(null);
            await Task.WhenAll(progressTask, journalTask, captureTask);
            var progress = await progressTask;
            var journal = await journalTask;
            var capturedFrame = await captureTask;
            preparationStopwatch.Stop();
            _sessionTelemetry.RecordGroundedStage(
                "traveler",
                "prepare",
                preparationStopwatch.Elapsed);
            var groundedTranscript =
                _visualLoreContext.BuildTurnGroundingContext(
                    progress,
                    frameAttached: visualRequest,
                    journal: journal)
                + Environment.NewLine
                + Environment.NewLine
                + _visualLoreContext.BuildRealtimeGuidanceContext(
                    progress,
                    journal,
                    transcript + " " + BuildRealtimeGuidanceQuery(),
                    BuildRealtimeLocationQuery(),
                    BuildRealtimeLoreScope())
                + Environment.NewLine
                + Environment.NewLine
                + BuildTelemetryContext(capturedFrame?.CapturedAt)
                + Environment.NewLine
                + Environment.NewLine
                + BuildRecentRealtimeContext()
                + Environment.NewLine
                + Environment.NewLine
                + "Traveler utterance:"
                + Environment.NewLine
                + transcript;
            if (!visualRequest)
            {
                groundedTranscript +=
                    Environment.NewLine
                    + Environment.NewLine
                    + "Answer this finalized utterance once, directly, in 8 to 45 "
                    + "spoken words. No screenshot is attached. Use the fresh "
                    + "telemetry fields literally; never infer a visible subject "
                    + "from location or nearby NPCs. If a deictic subject is not "
                    + "identified by stable target, interaction, dialogue, or "
                    + "identity evidence, say that briefly instead of guessing. "
                    + "Answer the grammatical subject of the utterance first. "
                    + "Do not mention or restate the current location unless the "
                    + "traveler asked where they are or location is indispensable "
                    + "to the requested answer.";
            }
            var input = new List<object>
            {
                new
                {
                    type = "text",
                    text = groundedTranscript,
                },
            };
            string? frameName = null;
            string? visualPrompt = null;
            if (capturedFrame is not null)
            {
                frameName = Path.GetFileName(capturedFrame.Path);
                input.Add(
                    new
                    {
                        type = "localImage",
                        path = capturedFrame.Path,
                        detail =
                            profile.ImageDetail,
                    });
                visualPrompt = _characterDirector.BuildTravelerVisualTurnPrompt(
                    transcript);
                input.Add(
                    new
                    {
                        type = "text",
                        text = visualPrompt,
                    });
            }

            _diagnosticTrace.Record(
                "grounded.request",
                new
                {
                    transcript,
                    visualMode = visualMode.ToString(),
                    profile = profile.Mode.ToString(),
                    telemetry = BuildTelemetryContext(capturedFrame?.CapturedAt),
                    groundedPrompt = groundedTranscript,
                    visualPrompt,
                    framePath = capturedFrame?.Path,
                });
            var response = await RunGroundedCodexTurnAsync(
                client,
                threadId,
                input,
                frameName is null ? "traveler" : profile.Kind,
                cancellationToken,
                model: profile.Model,
                reasoningEffort: profile.ReasoningEffort,
                timeout: profile.Deadline,
                promptCharacters: groundedTranscript.Length
                    + (visualPrompt?.Length ?? 0),
                inputFrame: capturedFrame);
            _diagnosticTrace.Record(
                "grounded.response",
                new
                {
                    transcript,
                    response.TurnId,
                    response.Kind,
                    response.Text,
                });
            await StopAndAwaitLatencyBridgeCompletionAsync(cancellationToken);
            var regroundAttempts = 0;
            while (capturedFrame is not null
                && GroundedEvidenceRefreshPolicy.RequiresRefresh(
                    profile.Mode,
                    capturedFrame.CapturedAt,
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromSeconds(
                        _settings.OwnedVoiceMaximumEvidenceAgeSeconds)))
            {
                StoredFrame refreshedFrame;
                try
                {
                    refreshedFrame = await CaptureTravelerFrameAsync(
                        cancellationToken)
                        ?? throw new GameCaptureException(
                            "The visual evidence refresh returned no frame.");
                }
                catch (OperationCanceledException) when (
                    cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _sessionTelemetry.RecordLifecycle(
                        new OwnedVoiceLifecycleEvent(
                            DateTimeOffset.UtcNow,
                            "evidence.refresh-failed",
                            GenerationId: response.TurnId,
                            Mode: profile.Mode.ToString(),
                            Reason: exception.GetType().Name));
                    throw new TimeoutException(
                        "The grounded visual response could not be validated "
                        + "against a fresh game view.",
                        exception);
                }

                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "evidence.refreshed",
                        GenerationId: response.TurnId,
                        Mode: profile.Mode.ToString(),
                        Reason: "captured"));
                var evidenceComparison = _coordinator.CompareStoredFrames(
                    refreshedFrame,
                    capturedFrame);
                capturedFrame = refreshedFrame;
                frameName = Path.GetFileName(refreshedFrame.Path);
                if (GroundedEvidenceRefreshPolicy.CanReuseGeneratedResponse(
                        evidenceComparison.Difference,
                        _settings.OwnedVoiceMinimumSceneConfidence))
                {
                    _sessionTelemetry.RecordLifecycle(
                        new OwnedVoiceLifecycleEvent(
                            DateTimeOffset.UtcNow,
                            "evidence.validated",
                            GenerationId: response.TurnId,
                            Mode: profile.Mode.ToString(),
                            Reason: evidenceComparison.Difference.ToString("F3")));
                    break;
                }

                if (regroundAttempts >= 1)
                {
                    _sessionTelemetry.RecordStaleResponseDiscarded();
                    _sessionTelemetry.RecordLifecycle(
                        new OwnedVoiceLifecycleEvent(
                            DateTimeOffset.UtcNow,
                            "response.stale-discarded",
                            GenerationId: response.TurnId,
                            Mode: profile.Mode.ToString(),
                            Reason: "scene-kept-changing"));
                    throw new TimeoutException(
                        "The game view kept changing before the grounded visual "
                        + "response could be delivered.");
                }

                var refreshedVisualPrompt = _characterDirector
                    .BuildTravelerVisualTurnPrompt(transcript);
                var refreshedInput = new List<object>
                {
                    new
                    {
                        type = "text",
                        text = groundedTranscript,
                    },
                    new
                    {
                        type = "localImage",
                        path = refreshedFrame.Path,
                        detail = profile.ImageDetail,
                    },
                    new
                    {
                        type = "text",
                        text = refreshedVisualPrompt,
                    },
                };
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "response.regrounded",
                        GenerationId: response.TurnId,
                        Mode: profile.Mode.ToString(),
                        Reason: "scene-changed"));
                response = await RunGroundedCodexTurnAsync(
                    client,
                    threadId,
                    refreshedInput,
                    profile.Kind,
                    cancellationToken,
                    model: profile.Model,
                    reasoningEffort: profile.ReasoningEffort,
                    timeout: profile.Deadline,
                    promptCharacters: groundedTranscript.Length
                        + refreshedVisualPrompt.Length,
                    inputFrame: refreshedFrame);
                regroundAttempts++;
            }

            if (capturedFrame is not null
                && profile.Mode != GroundedTurnMode.Investigation
                && VisualEvidenceFreshnessPolicy.ShouldDiscardResponse(
                    profile.Mode,
                    capturedFrame.CapturedAt,
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromSeconds(
                        _settings.OwnedVoiceMaximumEvidenceAgeSeconds)))
            {
                _sessionTelemetry.RecordStaleResponseDiscarded();
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "response.stale-discarded",
                        GenerationId: response.TurnId,
                        Mode: profile.Mode.ToString(),
                        Reason: "visual-evidence-age"));
                throw new TimeoutException(
                    "The grounded visual response outlived its evidence.");
            }
            if (frameName is not null)
            {
                _log.Info(
                    $"Traveler visual request grounded with {frameName} "
                    + $"on turn {response.TurnId}.");
            }

            var speechStopwatch = Stopwatch.StartNew();
            var spoken = await SpeakGroundedResponseAsync(
                response.TurnId,
                response.Text,
                response.Kind,
                capturedFrame,
                profile.Mode == GroundedTurnMode.Investigation
                    ? VoiceFloorOwner.Investigation
                    : VoiceFloorOwner.GroundedTraveler,
                cancellationToken);
            speechStopwatch.Stop();
            _sessionTelemetry.RecordGroundedStage(
                response.Kind,
                "speech-handoff",
                speechStopwatch.Elapsed);

            if (!spoken)
            {
                _log.Info(
                    $"Grounded {response.Kind} turn {response.TurnId} was not "
                    + "spoken; no visual-link recovery was queued because the "
                    + "capture itself was healthy.");
                return;
            }

            if (GroundedVisualStatePolicy.ShouldSynchronize(
                    spoken,
                    capturedFrame is not null))
            {
                var synchronizationStopwatch = Stopwatch.StartNew();
                await SynchronizeRealtimeGameStateAsync(
                    capturedFrame!,
                    response.Text,
                    cancellationToken);
                synchronizationStopwatch.Stop();
                _sessionTelemetry.RecordGroundedStage(
                    response.Kind,
                    "realtime-sync",
                    synchronizationStopwatch.Elapsed);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _groundedTurnInProgress, 0);
            _groundedTurnGate.Release();
            if (Volatile.Read(ref _pendingUserTranscripts) == 0)
            {
                Interlocked.Exchange(
                    ref _suppressDelegatedVoiceResponses,
                    0);
            }

            await RestoreRealtimeOutputAsync();
        }
    }

    private async Task<StoredFrame?> CaptureTravelerFrameAsync(
        CancellationToken cancellationToken)
    {
        GameCaptureException? lastFailure = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var game = await _gameWindowController.EnsureRunningAndVisibleAsync(
                launchIfMissing: false,
                cancellationToken);
            if (!game.WindowReady)
            {
                lastFailure = new GameCaptureException(game.Message);
            }
            else
            {
                try
                {
                    var frame = await _coordinator.CaptureNowAsync(
                        "owned-voice-explicit",
                        cancellationToken);
                    if (!frame.IsBlack)
                    {
                        Interlocked.Exchange(ref _captureOutageActive, 0);
                        return frame;
                    }

                    lastFailure = new GameCaptureException(
                        "The captured game view was black or minimized.");
                }
                catch (GameCaptureException exception)
                {
                    lastFailure = exception;
                }
            }

            if (attempt < 2)
            {
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "capture.retry",
                        Mode: "explicit visual",
                        Reason: lastFailure?.Message));
                await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            }
        }

        throw lastFailure
            ?? new GameCaptureException(
                "The game view was unavailable after a fresh capture retry.");
    }

    private async Task<GroundedTurnResponse> RunGroundedCodexTurnAsync(
        CodexAppServerClient client,
        string threadId,
        IReadOnlyCollection<object> input,
        string kind,
        CancellationToken cancellationToken,
        Action<string>? onTurnStarted = null,
        string? model = null,
        string? reasoningEffort = null,
        TimeSpan? timeout = null,
        int? promptCharacters = null,
        StoredFrame? inputFrame = null)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        Interlocked.Exchange(ref _groundedTurnInProgress, 1);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "generation.started",
                GenerationId: null,
                Mode: kind,
                Reason: $"{model ?? _selectedGroundedModel}/"
                    + $"{reasoningEffort ?? IntelligenceReasoningEffort}",
                PromptCharacters: promptCharacters,
                ImageWidth: inputFrame?.Width,
                ImageHeight: inputFrame?.Height,
                ImageBytes: inputFrame is null
                    ? null
                    : new FileInfo(inputFrame.Path).Length));
        var started = await client.RequestAsync(
            "turn/start",
            new
            {
                threadId,
                input,
                model = model ?? _selectedGroundedModel,
                effort = reasoningEffort ?? IntelligenceReasoningEffort,
            },
            cancellationToken);
        var turnId = started
            .GetProperty("turn")
            .GetProperty("id")
            .GetString()
            ?? throw new InvalidDataException(
                "Codex turn/start did not return a turn id.");
        var acknowledgementMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
        _groundedGenerationTimings[turnId] = new GroundedGenerationTiming(
            stopwatch,
            startedAt,
            acknowledgementMilliseconds,
            kind);
        if (_pendingGroundedFirstDeltas.TryRemove(
                turnId,
                out var pendingFirstDeltaAt))
        {
            RecordGroundedFirstResponseDelta(turnId, pendingFirstDeltaAt);
        }
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "generation.turn-start-acknowledged",
                GenerationId: turnId,
                Mode: kind,
                ElapsedMilliseconds: acknowledgementMilliseconds));
        _turnResponses.Begin(turnId);
        _turnResponses.MarkClientManaged(turnId);

        onTurnStarted?.Invoke(turnId);
        _log.Info($"Grounded {kind} turn {turnId} started.");

        string? response;
        using var turnTimeout =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var effectiveTimeout = timeout ?? GroundedTurnTimeout;
        turnTimeout.CancelAfter(effectiveTimeout);
        try
        {
            response = await _turnResponses.WaitForResponseAsync(
                turnId,
                TimeSpan.FromSeconds(3),
                turnTimeout.Token);
        }
        catch (OperationCanceledException) when (
            turnTimeout.IsCancellationRequested
            && !cancellationToken.IsCancellationRequested)
        {
            _groundedGenerationTimings.TryRemove(turnId, out _);
            await InterruptTurnAsync(client, threadId, turnId);
            throw new TimeoutException(
                $"Grounded {kind} turn {turnId} did not complete within "
                + $"{effectiveTimeout.TotalSeconds:F0} seconds.");
        }
        catch (OperationCanceledException) when (
            cancellationToken.IsCancellationRequested)
        {
            _groundedGenerationTimings.TryRemove(turnId, out _);
            // Cancellation is a priority handoff. Stop the server-side heartbeat
            // as well as the local wait so an explicit look can start cleanly.
            await InterruptTurnAsync(client, threadId, turnId);
            throw;
        }

        if (string.IsNullOrWhiteSpace(response))
        {
            _groundedGenerationTimings.TryRemove(turnId, out _);
            throw new InvalidDataException(
                $"Grounded {kind} turn {turnId} completed without a spoken response.");
        }

        var sanitized = MicaSpeechGuard.Sanitize(response);
        var recentVocalizations = _conversationQualityTracker
            .GetRecentVocalizations()
            .ToList();
        var bridgeOpening = Interlocked.Exchange(
            ref _lastLatencyBridgeOpening,
            null);
        if (!string.IsNullOrWhiteSpace(bridgeOpening))
        {
            recentVocalizations.Add(bridgeOpening);
        }

        sanitized = MicaSpeechGuard.Sanitize(
            sanitized,
            recentVocalizations);
        stopwatch.Stop();
        _groundedGenerationTimings.TryRemove(turnId, out _);
        _sessionTelemetry.RecordGroundedLatency(kind, stopwatch.Elapsed);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "generation.final-response",
                GenerationId: turnId,
                Mode: kind,
                Reason: $"{model ?? _selectedGroundedModel}/"
                    + $"{reasoningEffort ?? IntelligenceReasoningEffort}",
                WordCount: CountWords(sanitized),
                ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds));
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "generation.completed",
                GenerationId: turnId,
                Mode: kind,
                Reason: $"{model ?? _selectedGroundedModel}/"
                    + $"{reasoningEffort ?? IntelligenceReasoningEffort}",
                WordCount: CountWords(sanitized),
                ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds));
        _log.Info(
            $"Grounded {kind} turn {turnId} produced "
            + $"{CountWords(sanitized)} words.");
        return new GroundedTurnResponse(turnId, sanitized, kind);
    }

    private async Task<bool> SpeakGroundedResponseAsync(
        string turnId,
        string text,
        string kind,
        StoredFrame? deliveredFrame,
        VoiceFloorOwner owner,
        CancellationToken cancellationToken)
    {
        var client = _client
            ?? throw new InvalidOperationException("Codex app-server is unavailable.");
        var threadId = _groundedSpeechThreadId
            ?? throw new InvalidOperationException(
                "Sodalis grounded speech has no thread.");
        var webRtc = _groundedSpeechWebRtc
            ?? throw new InvalidOperationException(
                "Sodalis grounded speech transport is unavailable.");

        var speechProtectionGeneration = 0;
        var acquired = _voiceFloor.TryAcquire(
            owner,
            turnId,
            DateTimeOffset.UtcNow);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                acquired.Acquired ? "floor.acquired" : "floor.rejected",
                GenerationId: turnId,
                Mode: kind,
                Owner: owner.ToString(),
                Reason: acquired.Acquired
                    ? acquired.PreemptedOwner.ToString()
                    : acquired.Owner.ToString()));
        if (!acquired.Acquired)
        {
            return false;
        }

        try
        {
            // Priority handoff:
            // introduction > deterministic filler > grounded/investigate.
            // The grounded text is complete at this boundary, so cut the main
            // realtime lane locally before using the independent speech lane.
            await SilenceRealtimeOutputAsync();
            var idleWait = Stopwatch.StartNew();
            var outputIdle = await WaitForGroundedSpeechOutputIdleAsync(
                owner switch
                {
                    VoiceFloorOwner.CoreIntroduction => TimeSpan.FromSeconds(30),
                    VoiceFloorOwner.Investigation => TimeSpan.FromSeconds(30),
                    VoiceFloorOwner.CommittedHeartbeat => TimeSpan.FromSeconds(8),
                    VoiceFloorOwner.ExplicitVisual => TimeSpan.FromSeconds(4),
                    _ => TimeSpan.FromSeconds(3),
                },
                cancellationToken);
            _sessionTelemetry.RecordGroundedStage(
                kind,
                Volatile.Read(ref _realtimeOutputMuted) != 0
                    ? "muted-output-idle-wait"
                    : "output-idle-wait",
                idleWait.Elapsed);
            var protectedOwner =
                GroundedSpeechDeliveryPolicy.MustDeliver(owner);
            if (!outputIdle && !protectedOwner)
            {
                _sessionTelemetry.RecordStaleResponseDiscarded();
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "speech.dropped",
                        GenerationId: turnId,
                        Mode: kind,
                        Owner: owner.ToString(),
                        Reason: "output-not-idle"));
                _voiceFloor.Release(owner, turnId);
                return false;
            }

            if (!outputIdle)
            {
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "speech.forced-floor",
                        GenerationId: turnId,
                        Mode: kind,
                        Owner: owner.ToString(),
                        Reason: "prior-output-did-not-idle"));
                await SilenceRealtimeOutputAsync();
            }

            if (deliveredFrame is not null
                && GroundedSpeechDeliveryPolicy.RequiresEvidenceValidation(
                    owner,
                    deliveredFrame.CapturedAt,
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromSeconds(
                        _settings.OwnedVoiceMaximumEvidenceAgeSeconds)))
            {
                var refreshedFrame = await _coordinator.CaptureNowAsync(
                    "owned-voice-handoff-validation",
                    cancellationToken);
                var evidenceComparison =
                    refreshedFrame.IsBlack || !File.Exists(refreshedFrame.Path)
                        ? null
                        : _coordinator.CompareStoredFrames(
                            refreshedFrame,
                            deliveredFrame);
                if (refreshedFrame.IsBlack
                    || !File.Exists(refreshedFrame.Path)
                    || evidenceComparison is null
                    || AutomaticVisualUpdatePolicy.ShouldGenerate(
                        evidenceComparison.Difference,
                        _settings.OwnedVoiceMinimumSceneConfidence))
                {
                    _sessionTelemetry.RecordStaleResponseDiscarded();
                    _sessionTelemetry.RecordLifecycle(
                        new OwnedVoiceLifecycleEvent(
                            DateTimeOffset.UtcNow,
                            "speech.dropped",
                            GenerationId: turnId,
                            Mode: kind,
                            Owner: owner.ToString(),
                            Reason: "scene-changed-before-grounded-speech"));
                    _voiceFloor.Release(owner, turnId);
                    return false;
                }

                deliveredFrame = refreshedFrame;
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "speech.handoff-evidence-refreshed",
                        GenerationId: turnId,
                        Mode: kind,
                        Owner: owner.ToString(),
                        Reason: evidenceComparison.Difference.ToString("F3")));
            }

            if (deliveredFrame is not null
                && GroundedSpeechDeliveryPolicy.RequiresEvidenceValidation(
                    owner,
                    deliveredFrame.CapturedAt,
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromSeconds(
                        _settings.OwnedVoiceMaximumEvidenceAgeSeconds)))
            {
                _sessionTelemetry.RecordStaleResponseDiscarded();
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "speech.dropped",
                        GenerationId: turnId,
                        Mode: kind,
                        Owner: owner.ToString(),
                        Reason: "visual-evidence-age-at-handoff"));
                _voiceFloor.Release(owner, turnId);
                _log.Info(
                    $"Grounded {kind} turn {turnId} was discarded before "
                    + "speech because its visual evidence expired.");
                return false;
            }

            if (owner == VoiceFloorOwner.CommittedHeartbeat)
            {
                // Give microphone onset a small arbitration window before an
                // automatic response is appended to the shared realtime
                // playback queue. Once appended, a heartbeat that loses the
                // floor must drain while muted and can delay the traveler's
                // reply by the full length of that stale speech.
                await Task.Delay(
                    TimeSpan.FromMilliseconds(125),
                    cancellationToken);
                if (Volatile.Read(ref _travelerSpeaking) != 0
                    || Volatile.Read(ref _microphonePeak)
                        >= _settings.OwnedVoiceMicrophoneActivityThreshold
                    || Volatile.Read(ref _pendingUserTranscripts) != 0)
                {
                    _sessionTelemetry.RecordStaleResponseDiscarded();
                    _sessionTelemetry.RecordLifecycle(
                        new OwnedVoiceLifecycleEvent(
                            DateTimeOffset.UtcNow,
                            "speech.dropped",
                            GenerationId: turnId,
                            Mode: kind,
                            Owner: owner.ToString(),
                            Reason: "local-speech-before-handoff"));
                    _voiceFloor.Release(owner, turnId);
                    _log.Info(
                        $"Grounded {kind} turn {turnId} was discarded before "
                        + "realtime handoff because local traveler speech began.");
                    return false;
                }
            }

            await webRtc.SetOutputMutedAsync(false, cancellationToken);
            // Synthetic microphone injection has no acoustic echo cancellation.
            // Keep the microphone closed for every audible Mica burst so her own
            // words cannot become traveler speech.
            speechProtectionGeneration = _groundedSpeechInputGate.Begin(
                allowBargeIn:
                    owner == VoiceFloorOwner.CommittedHeartbeat,
                minimumBargeInHold:
                    owner == VoiceFloorOwner.CommittedHeartbeat
                        ? TimeSpan.FromMilliseconds(
                            _settings
                                .OwnedVoiceHeartbeatBargeInHoldMilliseconds)
                        : null);
            if (owner == VoiceFloorOwner.CommittedHeartbeat)
            {
                Interlocked.Exchange(
                    ref _pendingCommittedHeartbeatAudioId,
                    turnId);
            }

            try
            {
                var appendSpeechStartedAt = DateTimeOffset.UtcNow;
                _pendingSpeechRequests[turnId] = appendSpeechStartedAt;
                var appendSpeechStopwatch = Stopwatch.StartNew();
                await client.RequestAsync(
                    "thread/realtime/appendSpeech",
                    new
                    {
                        threadId,
                        text,
                    },
                    cancellationToken);
                _sessionTelemetry.RecordGroundedStage(
                    kind,
                    "append-speech-ack",
                    appendSpeechStopwatch.Elapsed);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "speech.append-acknowledged",
                        GenerationId: turnId,
                        AudioId: turnId,
                        Mode: kind,
                        Owner: owner.ToString(),
                        ElapsedMilliseconds:
                            appendSpeechStopwatch.Elapsed.TotalMilliseconds));
            }
            catch
            {
                _pendingSpeechRequests.TryRemove(turnId, out _);
                if (string.Equals(
                        Interlocked.CompareExchange(
                            ref _pendingCommittedHeartbeatAudioId,
                            null,
                            turnId),
                        turnId,
                        StringComparison.Ordinal))
                {
                    _staleSpeechDrainTracker.Cancel(turnId);
                    RestoreAfterLocalTravelerPreemptionIfReady();
                }

                throw;
            }
            _ = ReleaseGroundedSpeechProtectionAfterTimeoutAsync(
                speechProtectionGeneration,
                owner,
                turnId);
            _lastConversationalActivityAt = DateTimeOffset.UtcNow;
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "speech.requested",
                    GenerationId: turnId,
                    AudioId: turnId,
                    Mode: kind,
                    Owner: owner.ToString(),
                    WordCount: CountWords(text)));
            if (deliveredFrame is not null)
            {
                try
                {
                    var evidence = _coordinator.PreserveDeliveredFrame(
                        deliveredFrame,
                        _sessionTelemetry.SessionId,
                        turnId,
                        kind);
                    if (evidence is not null)
                    {
                        _sessionTelemetry.RecordDeliveredFrame(evidence);
                    }
                }
                catch (Exception exception)
                {
                    _log.Warning(
                        "Could not preserve delivered visual evidence: "
                        + exception.Message);
                }
            }

            _log.Info(
                $"Grounded {kind} turn {turnId} handed to Voice for exact speech.");
            return true;
        }
        catch
        {
            if (speechProtectionGeneration != 0)
            {
                _groundedSpeechInputGate.End(speechProtectionGeneration);
            }

            _voiceFloor.Release(owner, turnId);
            await RestoreRealtimeOutputAsync();
            throw;
        }
    }

    private Task SynchronizeRealtimeGameStateAsync(
        StoredFrame frame,
        string groundedResponse,
        CancellationToken cancellationToken)
    {
        _diagnosticTrace.Record(
            "visual-link.grounded-state",
            new
            {
                frame.CapturedAt,
                frame.Path,
                groundedResponse,
                transportUpdateSuppressed = true,
            });
        return Task.CompletedTask;
    }

    private async Task SpeakGroundedRecoveryAsync(
        string kind,
        Exception exception,
        bool visualRequest,
        CancellationToken cancellationToken)
    {
        var text = visualRequest
            ? VisualRecoveryMessagePolicy.Build(exception)
            : GroundedConversationRecoveryMessagePolicy.Build(exception);

        try
        {
            await SpeakGroundedResponseAsync(
                $"recovery-{Guid.NewGuid():N}",
                text,
                $"{kind} recovery",
                null,
                visualRequest
                    ? VoiceFloorOwner.ExplicitVisual
                    : VoiceFloorOwner.GroundedTraveler,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception recoveryException)
        {
            _log.Warning(
                $"Could not speak the {kind} recovery response after "
                + $"{exception.Message}: {recoveryException.Message}");
        }
        finally
        {
            await RestoreRealtimeOutputAsync();
        }
    }

    private async Task<bool> WaitForVoiceOutputIdleAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken,
        TimeSpan? requiredQuiet = null)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        var quietSince = DateTimeOffset.MinValue;
        var quietPeriod = requiredQuiet ?? TimeSpan.FromMilliseconds(250);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (!IsVoiceOutputActive())
            {
                quietSince = quietSince == DateTimeOffset.MinValue
                    ? DateTimeOffset.UtcNow
                    : quietSince;
                if (DateTimeOffset.UtcNow - quietSince >= quietPeriod)
                {
                    return true;
                }
            }
            else
            {
                quietSince = DateTimeOffset.MinValue;
            }

            await Task.Delay(25, cancellationToken);
        }

        _log.Warning(
            "Realtime output did not become idle before grounded speech.");
        return false;
    }

    private async Task<bool> WaitForGroundedSpeechOutputIdleAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        var quietSince = DateTimeOffset.MinValue;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (Volatile.Read(ref _groundedSpeechOutputActive) == 0)
            {
                quietSince = quietSince == DateTimeOffset.MinValue
                    ? DateTimeOffset.UtcNow
                    : quietSince;
                if (DateTimeOffset.UtcNow - quietSince
                    >= TimeSpan.FromMilliseconds(75))
                {
                    return true;
                }
            }
            else
            {
                quietSince = DateTimeOffset.MinValue;
            }

            await Task.Delay(15, cancellationToken);
        }

        _log.Warning(
            "Grounded speech output did not become idle before the next handoff.");
        return false;
    }

    private sealed record GroundedTurnResponse(
        string TurnId,
        string Text,
        string Kind);

    private void OnMicrophoneDataAvailable(object? sender, WaveInEventArgs eventArgs)
    {
        if (Volatile.Read(ref _startupGreetingPending) != 0)
        {
            // Keep menu/loading-room speech from creating realtime assistant
            // turns before the protected in-world greeting has completed.
            Volatile.Write(ref _microphonePeak, 0);
            return;
        }

        var chunk = new byte[eventArgs.BytesRecorded];
        Buffer.BlockCopy(eventArgs.Buffer, 0, chunk, 0, eventArgs.BytesRecorded);
        var peak = MeasurePeak(chunk);
        Volatile.Write(ref _microphonePeak, peak);
        if (_localSpeechOnsetDetector.Observe(
                peak,
                _settings.OwnedVoiceMicrophoneActivityThreshold,
                DateTimeOffset.UtcNow))
        {
            var onsetAt = DateTimeOffset.UtcNow;
            var correlationId =
                _realtimeLatencyTracker.ObserveLocalOnset(onsetAt);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    onsetAt,
                    "realtime.local-onset",
                    Owner: VoiceFloorOwner.Traveler.ToString(),
                    CorrelationId: correlationId));
            _realtimeTranscriptWatchdog.ObserveLocalSpeech(
                onsetAt,
                Interlocked.Read(ref _realtimeInputBytesForwarded));
            _ = RestoreRealtimeOutputAsync(forceForTravelerTurn: true);
            _ = PushTelemetryContextAsync(
                "local-traveler-speech",
                forceAppend: true,
                waitForGate: true);
            foreach (var bufferedChunk in
                PreemptAutomaticSpeechForLocalTraveler())
            {
                _microphoneChunks.Writer.TryWrite(bufferedChunk);
            }
        }

        var inputDecision = _groundedSpeechInputGate.Process(
            chunk,
            peak,
            _settings.OwnedVoiceMicrophoneActivityThreshold,
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(
                _settings.OwnedVoiceGroundedBargeInHoldMilliseconds));
        foreach (var releasedChunk in inputDecision.Chunks)
        {
            _microphoneChunks.Writer.TryWrite(releasedChunk);
        }

        if (inputDecision.BargeInGrantedNow)
        {
            var floor = _voiceFloor.Snapshot();
            if (floor.Owner is VoiceFloorOwner.CommittedHeartbeat
                or VoiceFloorOwner.GroundedTraveler
                or VoiceFloorOwner.ExplicitVisual)
            {
                _voiceFloor.Release(
                    floor.Owner,
                    floor.CorrelationId);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "speech.barge-in-released",
                        GenerationId: floor.CorrelationId,
                        Owner: floor.Owner.ToString(),
                        Reason: "sustained-traveler-speech"));
            }

            _sessionTelemetry.RecordLocalBargeInGranted();
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "barge-in.local-granted",
                    AudioId: Volatile.Read(ref _currentAudioId),
                    Owner: _voiceFloor.Snapshot().Owner.ToString(),
                    Reason: "sustained-traveler-speech"));
            if (floor.Owner == VoiceFloorOwner.CommittedHeartbeat)
            {
                _ = MuteGroundedSpeechForTravelerBargeInAsync();
            }
            else
            {
                _ = SilenceRealtimeOutputAsync();
            }
            _log.Info(
                "Sustained traveler speech opened grounded-response barge-in.");
        }

        if (peak >= _settings.OwnedVoiceMicrophoneActivityThreshold)
        {
            _lastConversationalActivityAt = DateTimeOffset.UtcNow;
            Interlocked.Exchange(ref _microphoneBargeInActive, 1);
        }
        else
        {
            Interlocked.Exchange(ref _microphoneBargeInActive, 0);
        }
    }

    private void OnMicrophoneRecordingStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (eventArgs.Exception is null)
        {
            return;
        }

        lock (_stateGate)
        {
            _status = _status with { LastError = eventArgs.Exception.Message };
        }

        _log.Error("Sodalis-owned Voice microphone stopped.", eventArgs.Exception);
    }

    private void OnAppServerNotification(
        object? sender,
        CodexAppServerNotificationEventArgs eventArgs)
    {
        try
        {
            _diagnosticTrace.Record(
                "app-server.notification",
                new
                {
                    eventArgs.Method,
                    parameters =
                        eventArgs.Method == "thread/realtime/outputAudio/delta"
                            ? new
                            {
                                audioPayloadOmitted = true,
                                serializedCharacters =
                                    eventArgs.Parameters.GetRawText().Length,
                            }
                            : (object)eventArgs.Parameters,
                });
            switch (eventArgs.Method)
            {
                case "thread/realtime/outputAudio/delta":
                    Interlocked.Increment(ref _realtimeAudioSequence);
                    break;
                case "thread/realtime/sdp":
                    if (MatchesCurrentThread(eventArgs.Parameters)
                        && eventArgs.Parameters.TryGetProperty("sdp", out var sdp))
                    {
                        _remoteSdp?.TrySetResult(sdp.GetString() ?? "");
                    }
                    else if (MatchesThread(
                            eventArgs.Parameters,
                            _groundedSpeechThreadId)
                        && eventArgs.Parameters.TryGetProperty(
                            "sdp",
                            out var groundedSpeechSdp))
                    {
                        _groundedSpeechRemoteSdp?.TrySetResult(
                            groundedSpeechSdp.GetString() ?? "");
                    }

                    break;
                case "thread/realtime/transcript/delta":
                    if (MatchesCurrentThread(eventArgs.Parameters))
                    {
                        // Any transcript activity from the live realtime session
                        // proves that its server path is still responsive. This
                        // includes assistant output produced from locally
                        // forwarded microphone audio when the backend omits user
                        // VAD/transcript events. Without this reset, five normal
                        // exchanges can be mistaken for a stalled input path and
                        // the watchdog can rebuild WebRTC mid-reply.
                        _realtimeTranscriptWatchdog
                            .ObserveServerSpeechOrTranscript();
                        _lastConversationalActivityAt = DateTimeOffset.UtcNow;
                        MuteProvisionalVisualTranscript(eventArgs.Parameters);
                    }

                    break;
                case "thread/realtime/transcript/done":
                    if (MatchesCurrentThread(eventArgs.Parameters))
                    {
                        _lastConversationalActivityAt = DateTimeOffset.UtcNow;
                        if (eventArgs.Parameters.TryGetProperty("role", out var role))
                        {
                            RememberRealtimeTranscript(
                                role.GetString(),
                                eventArgs.Parameters);
                            if (string.Equals(
                                    role.GetString(),
                                    "user",
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                QueueUserTranscript(eventArgs.Parameters);
                            }
                            else if (string.Equals(
                                    role.GetString(),
                                    "assistant",
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                if (eventArgs.Parameters.TryGetProperty(
                                        "text",
                                        out var assistantText))
                                {
                                    Interlocked.Exchange(
                                        ref _pendingAssistantTranscript,
                                        assistantText.GetString());
                                }
                            }
                        }
                    }

                    break;
                case "turn/started":
                    if (MatchesManagedThread(eventArgs.Parameters))
                    {
                        var isVoiceTurn =
                            MatchesThread(eventArgs.Parameters, _threadId);
                        var turnId = GetTurnId(eventArgs.Parameters);
                        if (turnId is not null)
                        {
                            if (isVoiceTurn)
                            {
                                _activeVoiceTurns[turnId] = 0;
                                _voiceTurnAudioBaselines[turnId] =
                                    Volatile.Read(ref _realtimeAudioSequence);
                                if (UsesGroundedConversationTurns
                                    || Volatile.Read(
                                        ref _suppressDelegatedVoiceResponses) != 0)
                                {
                                    SuppressVoiceTurnForGroundedVisual(turnId);
                                }

                                _lastConversationalActivityAt =
                                    DateTimeOffset.UtcNow;
                            }

                            _turnResponses.Begin(turnId);
                            if (!isVoiceTurn)
                            {
                                _turnResponses.MarkClientManaged(turnId);
                            }
                        }
                    }

                    break;
                case "turn/completed":
                    if (MatchesManagedThread(eventArgs.Parameters))
                    {
                        var isVoiceTurn =
                            MatchesThread(eventArgs.Parameters, _threadId);
                        if (isVoiceTurn)
                        {
                            _lastConversationalActivityAt = DateTimeOffset.UtcNow;
                        }

                        var turnId = GetTurnId(eventArgs.Parameters);
                        if (turnId is not null)
                        {
                            _turnResponses.MarkCompleted(turnId);
                            var realtimeAudioAlreadySpoke =
                                isVoiceTurn
                                && _voiceTurnAudioBaselines.TryRemove(
                                    turnId,
                                    out var audioBaseline)
                                && Volatile.Read(ref _realtimeAudioSequence)
                                    > audioBaseline;
                            if (isVoiceTurn
                                && (_suppressedVoiceTurns.TryRemove(
                                        turnId,
                                        out _)
                                    || Volatile.Read(
                                        ref _suppressDelegatedVoiceResponses) != 0))
                            {
                                _turnResponses.Forget(turnId);
                                _activeVoiceTurns.TryRemove(turnId, out _);
                                _log.Info(
                                    $"Suppressed delegated Voice turn {turnId} "
                                    + "because a grounded visual response owns "
                                    + "the traveler utterance.");
                            }
                            else if (realtimeAudioAlreadySpoke)
                            {
                                _turnResponses.Forget(turnId);
                                _activeVoiceTurns.TryRemove(turnId, out _);
                                _sessionTelemetry.RecordStaleResponseDiscarded();
                                _sessionTelemetry.RecordLifecycle(
                                    new OwnedVoiceLifecycleEvent(
                                        DateTimeOffset.UtcNow,
                                        "delegated.discarded",
                                        GenerationId: turnId,
                                        Owner: VoiceFloorOwner.Realtime.ToString(),
                                        Reason: "realtime-audio-already-started"));
                                _log.Info(
                                    $"Discarded delegated Voice turn {turnId} "
                                    + "because realtime audio already owned the utterance.");
                            }
                            else if (isVoiceTurn
                                && _turnResponses.TryBeginDelegatedRelay(turnId))
                            {
                                _ = RelayDelegatedCodexResponseAsync(turnId);
                            }
                        }

                        UpdateNextVisualTurnStatus();
                    }

                    break;
                case "item/agentMessage/delta":
                    CaptureGroundedFirstResponseDelta(eventArgs.Parameters);
                    break;
                case "item/completed":
                    CaptureGroundedResponse(eventArgs.Parameters);
                    break;
                case "thread/realtime/error":
                    if (MatchesCurrentThread(eventArgs.Parameters)
                        || MatchesThread(
                            eventArgs.Parameters,
                            _groundedSpeechThreadId))
                    {
                        var message = eventArgs.Parameters.TryGetProperty(
                                "message",
                                out var errorMessage)
                            ? errorMessage.GetString()
                            : null;
                        lock (_stateGate)
                        {
                            _status = _status with
                            {
                                LastError = string.IsNullOrWhiteSpace(message)
                                    ? eventArgs.Parameters.GetRawText()
                                    : message,
                            };
                        }

                        _log.Warning(
                            $"Sodalis-owned Voice realtime error: "
                            + eventArgs.Parameters.GetRawText());
                    }

                    break;
                case "thread/realtime/closed":
                    if (MatchesCurrentThread(eventArgs.Parameters)
                        || MatchesThread(
                            eventArgs.Parameters,
                            _groundedSpeechThreadId))
                    {
                        if (Volatile.Read(ref _transportRestartInProgress) != 0)
                        {
                            _sessionTelemetry.RecordLifecycle(
                                new OwnedVoiceLifecycleEvent(
                                    DateTimeOffset.UtcNow,
                                    "realtime.closed-for-transport-restart",
                                    Reason: "staged-recovery"));
                            break;
                        }

                        bool wasActive;
                        string message;
                        lock (_stateGate)
                        {
                            wasActive = _status.Running || _status.Starting;
                            message = _status.LastError
                                ?? "The Codex realtime session closed.";
                            _status = _status with
                            {
                                Starting = true,
                                LastError = message,
                            };
                        }

                        if (wasActive)
                        {
                            _ = Task.Run(
                                () => HandleUnexpectedRealtimeStopAsync(message));
                        }
                    }

                    break;
            }
        }
        catch (Exception exception)
        {
            _log.Error(
                $"Failed to handle Codex notification '{eventArgs.Method}'.",
                exception);
        }
    }

    private void OnWebRtcOutputActivityChanged(object? sender, bool active)
    {
        Interlocked.Exchange(ref _voiceOutputActive, active ? 1 : 0);
        _groundedSpeechInputGate.ObserveOutputActivity(active);
        var drainedStaleSpeechId =
            _staleSpeechDrainTracker.ObserveOutputActivity(active);
        var now = DateTimeOffset.UtcNow;
        if (active)
        {
            var snapshot = _voiceFloor.Snapshot();
            var staleSpeechId = _staleSpeechDrainTracker.SpeechId;
            var audioId = staleSpeechId
                ?? snapshot.CorrelationId
                ?? $"realtime-{Interlocked.Read(ref _realtimeAudioSequence)}";
            if (snapshot.Owner == VoiceFloorOwner.None)
            {
                _voiceFloor.TryAcquire(
                    VoiceFloorOwner.Realtime,
                    audioId,
                    now);
            }

            if (_voiceFloor.Snapshot().Owner == VoiceFloorOwner.Realtime
                && !_groundedSpeechInputGate.Active)
            {
                // The microphone is captured by NAudio and injected into a
                // synthetic WebRTC track, so browser acoustic echo cancellation
                // cannot remove playback leakage. Buffer the initial audio while
                // output is active. Realtime speech uses a synthetic WebRTC
                // track with no acoustic echo cancellation, so opening this gate
                // would feed Mica's own output back as traveler speech.
                _groundedSpeechInputGate.Begin(
                    allowBargeIn: false,
                    endOnOutputCompletion: true);
                _groundedSpeechInputGate.ObserveOutputActivity(active: true);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "microphone.output-echo-gated",
                        AudioId: audioId,
                        Owner: VoiceFloorOwner.Realtime.ToString(),
                        Reason: "synthetic-track-no-aec"));
            }

            var activeFloor = _voiceFloor.Snapshot();
            if (activeFloor.Owner == VoiceFloorOwner.Realtime)
            {
                var realtimeLatency =
                    _realtimeLatencyTracker.ObserveAudioStarted(now);
                if (realtimeLatency is not null)
                {
                    RecordRealtimeAudioLatency(realtimeLatency, now);
                }
            }

            if (audioId is not null
                && _pendingSpeechRequests.TryRemove(
                    audioId,
                    out var speechRequestedAt))
            {
                var speechToAudio = now - speechRequestedAt;
                _sessionTelemetry.RecordGroundedStage(
                    "grounded speech",
                    "request-to-first-audio",
                    speechToAudio);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "speech.first-audio",
                        GenerationId: audioId,
                        AudioId: audioId,
                        Owner: activeFloor.Owner.ToString(),
                        ElapsedMilliseconds:
                            speechToAudio.TotalMilliseconds));
            }

            _currentAudioId = audioId;
            _currentAudioStartedAt = now;
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    now,
                    "audio.started",
                    AudioId: audioId,
                    Owner: staleSpeechId is null
                        ? _voiceFloor.Snapshot().Owner.ToString()
                        : VoiceFloorOwner.CommittedHeartbeat.ToString()));
        }
        else
        {
            var snapshot = _voiceFloor.Snapshot();
            var realtimeCorrelation = snapshot.Owner == VoiceFloorOwner.Realtime
                ? _realtimeLatencyTracker.ObserveAudioCompleted(now)
                : null;
            var investigationFillerOwnsFloor =
                snapshot.Owner == VoiceFloorOwner.Investigation
                && Volatile.Read(ref _latencyBridgeInProgress) != 0;
            var conversationFillerOwnsFloor =
                GroundedFillerHandoffPolicy.ShouldRetainFloor(
                    snapshot.Owner,
                    Volatile.Read(
                        ref _conversationFillerHandoffPending) != 0);
            var audioId = Interlocked.Exchange(ref _currentAudioId, null);
            var elapsed = _currentAudioStartedAt == default
                ? (double?)null
                : Math.Max(
                    0,
                    (now - _currentAudioStartedAt).TotalMilliseconds);
            _sessionTelemetry.RecordAudibleCompleted();
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    now,
                    "audio.completed",
                    AudioId: audioId,
                    Owner: drainedStaleSpeechId is null
                        ? snapshot.Owner.ToString()
                        : VoiceFloorOwner.CommittedHeartbeat.ToString(),
                    ElapsedMilliseconds: elapsed,
                    CorrelationId: realtimeCorrelation));
            if (drainedStaleSpeechId is not null)
            {
                Interlocked.CompareExchange(
                    ref _pendingCommittedHeartbeatAudioId,
                    null,
                    drainedStaleSpeechId);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "speech.stale-drained",
                        GenerationId: drainedStaleSpeechId,
                        Owner: VoiceFloorOwner.CommittedHeartbeat.ToString(),
                        Reason: "local-microphone-preemption"));
                _log.Info(
                    "A preempted automatic telemetry response drained while muted.");
                RestoreAfterLocalTravelerPreemptionIfReady();
            }
            else if (snapshot.Owner == VoiceFloorOwner.CommittedHeartbeat
                && audioId is not null)
            {
                Interlocked.CompareExchange(
                    ref _pendingCommittedHeartbeatAudioId,
                    null,
                    audioId);
            }

            if (drainedStaleSpeechId is null
                && snapshot.Owner is VoiceFloorOwner.Realtime
                    or VoiceFloorOwner.CommittedHeartbeat
                && !investigationFillerOwnsFloor
                && !conversationFillerOwnsFloor)
            {
                _voiceFloor.Release(snapshot.Owner, snapshot.CorrelationId);
            }
            if (snapshot.Owner != VoiceFloorOwner.Investigation
                && InvestigationAudioCompletionPolicy.ShouldEndProtection(
                    snapshot.Owner,
                    investigationFillerOwnsFloor,
                    drainedStaleSpeechId is not null,
                    audioId,
                    snapshot.CorrelationId))
            {
                Interlocked.Exchange(
                    ref _durableInvestigationTranscript,
                    null);
                Interlocked.Exchange(
                    ref _durableInvestigationFrame,
                    null);
                EndInvestigationProtection("audio-completed");
            }

            _lastConversationalActivityAt = now;
            ObserveConversationCompleted(now);
            CompletePendingAssistantQuality();
            TryRunRequestedCharacterRefresh();
            RestoreAfterLocalTravelerPreemptionIfReady();
        }
    }

    private void OnGroundedSpeechOutputActivityChanged(
        object? sender,
        bool active)
    {
        Interlocked.Exchange(
            ref _groundedSpeechOutputActive,
            active ? 1 : 0);
        _groundedSpeechInputGate.ObserveOutputActivity(active);
        var now = DateTimeOffset.UtcNow;
        if (active)
        {
            var pending = _pendingSpeechRequests
                .OrderBy(static pair => pair.Value)
                .FirstOrDefault();
            var audioId = string.IsNullOrWhiteSpace(pending.Key)
                ? _voiceFloor.Snapshot().CorrelationId
                    ?? $"grounded-{now.ToUnixTimeMilliseconds()}"
                : pending.Key;
            _groundedSpeechAudioId = audioId;
            _groundedSpeechAudioOwner = _voiceFloor.Snapshot().Owner;
            _groundedSpeechAudioStartedAt = now;
            if (_pendingSpeechRequests.TryRemove(
                    audioId,
                    out var requestedAt))
            {
                var elapsed = now - requestedAt;
                _sessionTelemetry.RecordGroundedStage(
                    "grounded speech",
                    "request-to-first-audio",
                    elapsed);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "speech.first-audio",
                        GenerationId: audioId,
                        AudioId: audioId,
                        Owner: _voiceFloor.Snapshot().Owner.ToString(),
                        ElapsedMilliseconds: elapsed.TotalMilliseconds));
            }

            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    now,
                    "audio.started",
                    AudioId: audioId,
                    Owner: _voiceFloor.Snapshot().Owner.ToString(),
                    Reason: "grounded-speech-lane"));
            return;
        }

        var completedAudioId =
            Interlocked.Exchange(ref _groundedSpeechAudioId, null);
        var completedOwner = _groundedSpeechAudioOwner;
        _groundedSpeechAudioOwner = VoiceFloorOwner.None;
        if (completedAudioId is null)
        {
            return;
        }

        var elapsedMilliseconds = _groundedSpeechAudioStartedAt == default
            ? (double?)null
            : Math.Max(
                0,
                (now - _groundedSpeechAudioStartedAt).TotalMilliseconds);
        _groundedSpeechAudioStartedAt = default;
        _sessionTelemetry.RecordAudibleCompleted();
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                now,
                "audio.completed",
                AudioId: completedAudioId,
                Owner: completedOwner.ToString(),
                Reason: "grounded-speech-lane",
                ElapsedMilliseconds: elapsedMilliseconds));
        _groundedSpeechInputGate.End();
        if (completedOwner == VoiceFloorOwner.CommittedHeartbeat)
        {
            Interlocked.CompareExchange(
                ref _pendingCommittedHeartbeatAudioId,
                null,
                completedAudioId);
        }
        _voiceFloor.Release(completedOwner, completedAudioId);
        if (StartupSpeechDeliveryPolicy
            .ShouldReleaseInputGateOnAudioCompleted(completedOwner))
        {
            Interlocked.Exchange(ref _startupGreetingPending, 0);
            _log.Info(
                "Mica's protected startup greeting completed; traveler "
                + "microphone input is now enabled.");
        }
        if (completedOwner == VoiceFloorOwner.Investigation)
        {
            Interlocked.Exchange(ref _durableInvestigationTranscript, null);
            Interlocked.Exchange(ref _durableInvestigationFrame, null);
            EndInvestigationProtection("audio-completed");
        }

        _lastConversationalActivityAt = now;
        ObserveConversationCompleted(now);
        CompletePendingAssistantQuality();
        TryRunRequestedCharacterRefresh();
        _ = RemuteGroundedSpeechAndRestoreRealtimeAsync();
    }

    private async Task RemuteGroundedSpeechAndRestoreRealtimeAsync()
    {
        try
        {
            if (_groundedSpeechWebRtc is not null)
            {
                await _groundedSpeechWebRtc.SetOutputMutedAsync(
                    true,
                    CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            _log.Warning(
                "Could not re-mute the grounded speech lane: "
                + exception.Message);
        }

        await RestoreRealtimeOutputAsync(allowDuringInvestigation: true);
    }

    private void OnRealtimeControlEventReceived(
        object? sender,
        RealtimeControlEventArgs eventArgs)
    {
        var now = DateTimeOffset.UtcNow;
        _diagnosticTrace.Record(
            "realtime.control-event",
            new
            {
                eventArgs.Type,
                payload = eventArgs.Payload,
            });
        var eventId = GetString(eventArgs.Payload, "event_id");
        switch (eventArgs.Type)
        {
            case "input_audio_buffer.speech_started":
                _realtimeTranscriptWatchdog.ObserveServerSpeechOrTranscript();
                Interlocked.Exchange(ref _travelerSpeaking, 1);
                ResetProvisionalUserTranscript();
                var speechStartedCorrelation =
                    _realtimeLatencyTracker.ObserveServerSpeechStarted(now);
                _voiceFloor.TryAcquire(
                    VoiceFloorOwner.Traveler,
                    eventId ?? $"speech-{now.ToUnixTimeMilliseconds()}",
                    now);
                _heartbeatScheduler.ObserveBusy(now);
                PreemptAutomaticVisualTurn("speech-started", visualRequest: false);
                _ = PushTelemetryContextAsync(
                    "traveler-speech",
                    forceAppend: true,
                    waitForGate: true);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "vad.speech-started",
                        AudioId: eventId,
                        Owner: VoiceFloorOwner.Traveler.ToString(),
                        CorrelationId: speechStartedCorrelation));
                break;
            case "input_audio_buffer.speech_stopped":
                var speechStoppedCorrelation =
                    _realtimeLatencyTracker.ObserveServerSpeechStopped(now);
                Interlocked.Exchange(ref _travelerSpeaking, 0);
                _voiceFloor.Release(VoiceFloorOwner.Traveler);
                _lastConversationalActivityAt = now;
                ObserveConversationCompleted(now);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "vad.speech-stopped",
                        AudioId: eventId,
                        Owner: VoiceFloorOwner.Traveler.ToString(),
                        CorrelationId: speechStoppedCorrelation));
                break;
            case "output_audio_buffer.cleared":
                Interlocked.Exchange(ref _pendingAssistantTranscript, null);
                _sessionTelemetry.RecordAudibleTruncated(
                    Volatile.Read(ref _travelerSpeaking) != 0);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        "audio.truncated",
                        ResponseId: GetString(eventArgs.Payload, "response_id"),
                        Owner: _voiceFloor.Snapshot().Owner.ToString(),
                        Reason: Volatile.Read(ref _travelerSpeaking) != 0
                            ? "traveler-barge-in"
                            : "owner-preemption"));
                break;
            case "response.created":
                var responseId = GetNestedString(
                    eventArgs.Payload,
                    "response",
                    "id")
                    ?? GetString(eventArgs.Payload, "response_id");
                var responseCorrelation =
                    _realtimeLatencyTracker.ObserveResponseCreated(
                        now,
                        responseId);
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        eventArgs.Type,
                        ResponseId: responseId,
                        CorrelationId: responseCorrelation));
                break;
            case "response.done":
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        eventArgs.Type,
                        ResponseId: GetNestedString(
                            eventArgs.Payload,
                            "response",
                            "id")
                            ?? GetString(eventArgs.Payload, "response_id"),
                        CorrelationId:
                            _realtimeLatencyTracker.CurrentCorrelationId(now)));
                break;
            case "response.cancelled":
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        now,
                        eventArgs.Type,
                        ResponseId: GetNestedString(
                            eventArgs.Payload,
                            "response",
                            "id")
                            ?? GetString(eventArgs.Payload, "response_id"),
                        CorrelationId:
                            _realtimeLatencyTracker.CurrentCorrelationId(now)));
                break;
        }
    }

    private void CompletePendingAssistantQuality()
    {
        var transcript = Interlocked.Exchange(
            ref _pendingAssistantTranscript,
            null);
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return;
        }

        var correction = EvaluateCompletedAudibleTranscript(transcript);
        var transcriptCount = Interlocked.Increment(
            ref _assistantTranscriptCount);
        if (correction is not null || transcriptCount % 4 == 0)
        {
            RequestCharacterRefresh(correction);
        }
    }

    private string? EvaluateCompletedAudibleTranscript(string transcript)
    {
        var evaluation = MicaResponseEvaluator.Evaluate(transcript);
        var continuity = _conversationQualityTracker.EvaluateAndRemember(
            transcript,
            evaluation);
        var sessionQuality = _sessionQualityMetrics.Observe(
            evaluation,
            continuity);
        var travelerParroting = TravelerParrotingDetector.IsParroting(
            Volatile.Read(ref _latestTravelerTranscript),
            transcript);
        if (travelerParroting)
        {
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "response.traveler-parroting-detected",
                    Owner: VoiceFloorOwner.Realtime.ToString(),
                    Reason: "assistant-transcript-overlap"));
        }
        var correction = travelerParroting
            ? "The previous reply echoed the traveler's sentence. React to its meaning "
                + "and contribute a new observation, answer, connection, or experiment "
                + "without restating or closely paraphrasing their words."
            : continuity.Correction;
        var hasRepetitionRepair = travelerParroting
            || continuity.RepeatedOpening
            || continuity.RepeatedVocalization
            || continuity.ExpletiveOveruse
            || continuity.RepeatedQuestionEnding
            || continuity.ChronicBrevity
            || continuity.ExpressiveDrought
            || continuity.PlayfulnessDrought;
        lock (_stateGate)
        {
            _status = _status with
            {
                LastSpokenWordCount = evaluation.WordCount,
                LastSpokenSentenceCount = evaluation.SentenceCount,
                LastPersonalityQualityScore = continuity.AdjustedQualityScore,
                LastOpeningKey = continuity.OpeningKey,
                RepetitionRepairCount = _status.RepetitionRepairCount
                    + (hasRepetitionRepair ? 1 : 0),
                SessionQuality = sessionQuality,
                PersonalityIssueCount = _status.PersonalityIssueCount
                    + (correction is null ? 0 : 1),
                LastPersonalityIssue = correction,
            };
        }

        if (correction is not null)
        {
            _sessionTelemetry.RecordStyleCorrection();
            _log.Warning(
                $"Mica personality evaluator scored the turn "
                + $"{continuity.AdjustedQualityScore}/100 and scheduled an adaptive correction: "
                + correction);
        }
        else
        {
            _log.Info(
                $"Mica personality evaluator scored the turn "
                + $"{continuity.AdjustedQualityScore}/100.");
        }

        return correction;
    }

    private void RequestCharacterRefresh(string? adaptiveCorrection)
    {
        if (!string.IsNullOrWhiteSpace(adaptiveCorrection))
        {
            lock (_stateGate)
            {
                _pendingCharacterCorrection = adaptiveCorrection;
            }
        }

        Interlocked.Exchange(ref _characterRefreshRequested, 1);
        TryRunRequestedCharacterRefresh();
    }

    private void TryRunRequestedCharacterRefresh()
    {
        if (IsVoiceOutputActive()
            || IsAnyTurnInProgress()
            || !_activeVoiceTurns.IsEmpty
            || Volatile.Read(ref _travelerSpeaking) != 0
            || Volatile.Read(ref _pendingUserTranscripts) != 0
            || Interlocked.Exchange(ref _characterRefreshRequested, 0) == 0)
        {
            return;
        }

        _ = RefreshRealtimeCharacterAsync();
    }

    private void TryRememberAwaitedTravelerName(string transcript)
    {
        if (Volatile.Read(ref _awaitingTravelerName) == 0
            || !TravelerNameSelection.TryExtract(transcript, out var name)
            || Interlocked.CompareExchange(ref _awaitingTravelerName, 0, 1) != 1)
        {
            return;
        }

        _ = RememberTravelerNameAsync(name);
    }

    private async Task RunStartupGreetingWhenReadyAsync(
        OwnedVoiceStartKind startKind,
        CancellationToken cancellationToken)
    {
        try
        {
            await WaitForTurnIdleAsync(
                TimeSpan.FromSeconds(12),
                cancellationToken);
            while (true)
            {
                var startupProfileKey =
                    await WaitForPlayableGameStateAsync(cancellationToken);
                try
                {
                    await PushTelemetryTurnAsync(
                        startup: true,
                        cancellationToken: cancellationToken,
                        recovery:
                            startKind == OwnedVoiceStartKind.RealtimeRecovery,
                        requiredStartupProfileKey: startupProfileKey);
                    break;
                }
                catch (StartupGameStateChangedException)
                {
                    _log.Info(
                        "The selected profile or playable game state changed "
                        + "before greeting handoff; the draft was discarded.");
                }
            }

        }
        catch (OperationCanceledException) when (
            cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Interlocked.Exchange(ref _startupGreetingPending, 0);
            _groundedSpeechInputGate.End();
            lock (_stateGate)
            {
                _status = _status with { LastError = exception.Message };
            }

            _log.Warning(
                "The initial proactive telemetry turn was not ready, but "
                + "Sodalis-owned Voice remains active and will retry: "
                + exception.Message);
            await PushTelemetryContextAsync("startup-recovery");
        }
    }

    private async Task<string> WaitForPlayableGameStateAsync(
        CancellationToken cancellationToken)
    {
        if (_telemetry is null)
        {
            throw new InvalidOperationException(
                "Fresh in-world telemetry is required before Mica can speak.");
        }

        var maximumAge = TimeSpan.FromSeconds(
            _settings.TelemetryStaleAfterSeconds);
        var readiness = new StartupGameReadinessTracker(
            TimeSpan.FromSeconds(5));
        _log.Info(
            "Mica's startup greeting is waiting for a stable selected profile "
            + "in a loaded playable game state.");
        while (!readiness.Observe(
                   _telemetry.GetCurrentGameState(),
                   _telemetry.GetCurrentPlayerProgress(),
                   _telemetry.GetTelemetryStatus(),
                   maximumAge,
                   DateTimeOffset.UtcNow))
        {
            await Task.Delay(200, cancellationToken);
        }

        _log.Info(
            "A stable selected profile and playable in-world telemetry were "
            + "confirmed; Mica's startup greeting may begin.");
        return _telemetry.GetCurrentPlayerProgress()!.ProfileKey!;
    }

    private bool IsStartupGameStateStillReady(string? requiredProfileKey)
    {
        if (_telemetry is null
            || string.IsNullOrWhiteSpace(requiredProfileKey))
        {
            return false;
        }

        var progress = _telemetry.GetCurrentPlayerProgress();
        return string.Equals(
                progress?.ProfileKey,
                requiredProfileKey,
                StringComparison.Ordinal)
            && StartupGameReadinessPolicy.IsReady(
                _telemetry.GetCurrentGameState(),
                progress,
                _telemetry.GetTelemetryStatus(),
                TimeSpan.FromSeconds(_settings.TelemetryStaleAfterSeconds),
                DateTimeOffset.UtcNow);
    }

    private async Task RememberTravelerNameAsync(string name)
    {
        try
        {
            await _progressStore.RememberAsync(
                TravelerNameSelection.MemoryKey,
                name,
                _runCancellation?.Token ?? CancellationToken.None);
            _realtimeGuidanceCache.Invalidate();
            _ = RefreshRealtimeGuidanceCacheAsync();
            _log.Info("Stored the traveler's preferred name for the active profile.");
            await PushTelemetryContextAsync("traveler-name-selected");
            RequestCharacterRefresh(null);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Interlocked.Exchange(ref _awaitingTravelerName, 1);
            _log.Warning(
                $"Could not store the traveler's preferred name: {exception.Message}");
        }
    }

    private void QueueUserTranscript(
        JsonElement parameters,
        bool promotedProvisional = false)
    {
        if (Volatile.Read(ref _startupGreetingPending) != 0)
        {
            _log.Info(
                "Discarded a pre-expedition traveler transcript while Mica's "
                + "startup greeting gate was closed.");
            return;
        }

        if (!parameters.TryGetProperty("text", out var textProperty))
        {
            return;
        }

        var transcript = textProperty.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return;
        }
        _realtimeTranscriptWatchdog.ObserveServerSpeechOrTranscript();
        if (!promotedProvisional
            && TryConsumeMatchingPromotedProvisionalTranscript(transcript))
        {
            ResetProvisionalUserTranscript();
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "investigation.late-final-suppressed",
                    Mode: GroundedTurnMode.Investigation.ToString(),
                    Owner: VoiceFloorOwner.Investigation.ToString(),
                    Reason: "provisional-already-promoted"));
            _log.Info(
                "Suppressed a late final investigate transcript because its "
                + "stable provisional form was already queued.");
            return;
        }
        ResetProvisionalUserTranscript();
        var provisionalInvestigationWasActive =
            Interlocked.Exchange(ref _provisionalVisualMute, 0) != 0;

        var now = DateTimeOffset.UtcNow;
        var revision = _transcriptCoalescer.Observe(transcript, now);
        var realtimeCorrelation =
            _realtimeLatencyTracker.ObserveTranscriptCommitted(now);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                now,
                revision.ReplacedPrevious
                    ? "transcript.revision-merged"
                    : revision.Duplicate
                        ? "transcript.duplicate"
                        : "transcript.committed",
                UtteranceId: revision.UtteranceId,
                Reason: revision.TextHash,
                WordCount: CountWords(revision.Text),
                CorrelationId: realtimeCorrelation));
        if (revision.ReplacedPrevious)
        {
            _sessionTelemetry.RecordTranscriptRevisionMerged();
        }

        if (revision.Duplicate)
        {
            _log.Info("Duplicate realtime user transcript suppressed.");
            return;
        }

        transcript = revision.Text;
        _diagnosticTrace.Record(
            "traveler.transcript-committed",
            new
            {
                revision.UtteranceId,
                transcript,
                revision.ReplacedPrevious,
                revision.Duplicate,
                receivedAtUtc = now,
            });
        Interlocked.Exchange(ref _latestTravelerTranscript, transcript);
        TryRememberAwaitedTravelerName(transcript);
        lock (_stateGate)
        {
            if (string.Equals(
                    transcript,
                    _lastQueuedTranscript,
                    StringComparison.OrdinalIgnoreCase)
                && now - _lastQueuedTranscriptAt < TimeSpan.FromSeconds(2))
            {
                _log.Info("Duplicate realtime user transcript suppressed.");
                return;
            }

            _lastQueuedTranscript = transcript;
            _lastQueuedTranscriptAt = now;
        }
        var visualMode = VisualRequestDetector.Classify(transcript);
        var visualRequest = visualMode != VisualRequestMode.None;
        var deepLoreRequest = DeepLoreRequestDetector.IsRequest(transcript);
        PreemptAutomaticVisualTurn(transcript, visualRequest);
        if (!visualRequest)
        {
            if (provisionalInvestigationWasActive)
            {
                Interlocked.Exchange(ref _suppressDelegatedVoiceResponses, 0);
                _voiceFloor.Release(
                    VoiceFloorOwner.Investigation,
                    "provisional-investigation");
            }

            if (!UsesGroundedConversationTurns)
            {
                _sessionTelemetry.RecordRealtimeTravelerTurn();
            }
            _log.Info(
                deepLoreRequest
                    ? $"Finalized substantial lore request will be grounded "
                        + $"({CountWords(transcript)} words)."
                    : UsesGroundedConversationTurns
                        ? $"Finalized ordinary traveler transcript will be grounded "
                            + $"({CountWords(transcript)} words)."
                        : $"Finalized ordinary traveler transcript remains in realtime "
                            + $"({CountWords(transcript)} words).");
        }
        else
        {
            Interlocked.Exchange(ref _localTravelerPreemptionMute, 0);
            _sessionTelemetry.RecordExplicitVisualRequest();
            if (visualMode == VisualRequestMode.Investigation)
            {
                _sessionTelemetry.RecordInvestigationRequest();
                Interlocked.Exchange(ref _durableInvestigationFrame, null);
                Interlocked.Exchange(
                    ref _durableInvestigationTranscript,
                    transcript);
                Interlocked.Exchange(ref _investigationInProgress, 1);
                _voiceFloor.TryAcquire(
                    VoiceFloorOwner.Investigation,
                    revision.UtteranceId,
                    now);
                _groundedSpeechInputGate.Begin(
                    allowBargeIn: false,
                    endOnOutputCompletion: false);
                CancelDelegatedSpeechForInvestigation();
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "investigation.protected",
                        UtteranceId: revision.UtteranceId,
                        Mode: GroundedTurnMode.Investigation.ToString(),
                        Owner: VoiceFloorOwner.Investigation.ToString(),
                        Reason: "request-accepted"));
            }
        }

        if (!deepLoreRequest
            && !GroundedTravelerRoutingPolicy.ShouldGround(
                UsesGroundedConversationTurns,
                visualMode))
        {
            return;
        }

        Interlocked.Exchange(ref _suppressDelegatedVoiceResponses, 1);
        foreach (var activeTurnId in _activeVoiceTurns.Keys)
        {
            SuppressVoiceTurnForGroundedVisual(activeTurnId);
        }
        var replacedQueuedTranscript =
            Volatile.Read(ref _pendingUserTranscripts) != 0;
        Interlocked.Increment(ref _pendingUserTranscripts);
        if (!_userTranscripts.Writer.TryWrite(transcript))
        {
            Interlocked.Decrement(ref _pendingUserTranscripts);
            return;
        }
        _log.Info(
            replacedQueuedTranscript
                ? $"Queued grounded traveler transcript behind an active request "
                    + $"({CountWords(transcript)} words); no request was discarded."
                : $"Queued grounded traveler transcript "
                    + $"({CountWords(transcript)} words).");
    }

    private void MuteProvisionalVisualTranscript(JsonElement parameters)
    {
        if (!RealtimeTranscriptDelta.TryGetUserText(
                parameters,
                Volatile.Read(ref _travelerSpeaking) != 0
                    || Volatile.Read(ref _microphoneBargeInActive) != 0,
                out var transcriptFragment))
        {
            return;
        }

        var provisionalTranscript =
            AccumulateProvisionalUserTranscript(transcriptFragment);
        if (!VisualRequestDetector.IsPotentialInvestigationPrefix(
                provisionalTranscript))
        {
            return;
        }

        var firstPotentialInvestigation =
            Interlocked.CompareExchange(
                ref _provisionalVisualMute,
                1,
                0) == 0;
        if (!firstPotentialInvestigation)
        {
            return;
        }

        Interlocked.Exchange(ref _suppressDelegatedVoiceResponses, 1);
        CancelDelegatedSpeechForInvestigation();
        _voiceFloor.TryAcquire(
            VoiceFloorOwner.Investigation,
            "provisional-investigation",
            DateTimeOffset.UtcNow);
        PreemptAutomaticVisualTurn(provisionalTranscript, visualRequest: true);
        foreach (var activeTurnId in _activeVoiceTurns.Keys)
        {
            SuppressVoiceTurnForGroundedVisual(activeTurnId);
        }

        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "investigation.provisional-protected",
                Mode: GroundedTurnMode.Investigation.ToString(),
                Owner: VoiceFloorOwner.Investigation.ToString(),
                Reason: "partial-transcript"));
        _ = CommitProvisionalInvestigationAfterTimeoutAsync();
    }

    private async Task CommitProvisionalInvestigationAfterTimeoutAsync()
    {
        var runToken = _runCancellation?.Token ?? CancellationToken.None;
        try
        {
            await Task.Delay(
                ProvisionalInvestigationCommitTimeout,
                runToken);
        }
        catch (OperationCanceledException) when (runToken.IsCancellationRequested)
        {
            return;
        }

        string provisionalTranscript;
        lock (_stateGate)
        {
            provisionalTranscript = _provisionalUserTranscript.Trim();
        }

        if (VisualRequestDetector.Classify(provisionalTranscript)
                != VisualRequestMode.Investigation
            || Interlocked.CompareExchange(
                ref _provisionalVisualMute,
                0,
                1) != 1)
        {
            return;
        }

        using var promoted = JsonDocument.Parse(
            JsonSerializer.Serialize(new { text = provisionalTranscript }));
        lock (_stateGate)
        {
            _promotedProvisionalTranscript = provisionalTranscript;
            _promotedProvisionalTranscriptAt = DateTimeOffset.UtcNow;
        }
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "investigation.provisional-promoted",
                Mode: GroundedTurnMode.Investigation.ToString(),
                Owner: VoiceFloorOwner.Investigation.ToString(),
                Reason: "final-transcript-timeout"));
        _log.Warning(
            "Final realtime transcript did not arrive; promoted the stable "
            + "provisional investigate utterance.");
        QueueUserTranscript(
            promoted.RootElement,
            promotedProvisional: true);
    }

    private bool TryConsumeMatchingPromotedProvisionalTranscript(
        string transcript)
    {
        lock (_stateGate)
        {
            var age =
                DateTimeOffset.UtcNow - _promotedProvisionalTranscriptAt;
            var protectionDeadline = TimeSpan.FromSeconds(
                _settings.OwnedVoiceInvestigationDeadlineSeconds);
            if (!PromotedProvisionalTranscriptPolicy.Matches(
                    _promotedProvisionalTranscript,
                    transcript,
                    age,
                    protectionDeadline))
            {
                if (age > protectionDeadline)
                {
                    _promotedProvisionalTranscript = null;
                    _promotedProvisionalTranscriptAt = default;
                }
                return false;
            }

            _promotedProvisionalTranscript = null;
            _promotedProvisionalTranscriptAt = default;
            return true;
        }
    }

    private string AccumulateProvisionalUserTranscript(string fragment)
    {
        lock (_stateGate)
        {
            if (string.IsNullOrEmpty(_provisionalUserTranscript)
                || fragment.StartsWith(
                    _provisionalUserTranscript,
                    StringComparison.OrdinalIgnoreCase))
            {
                _provisionalUserTranscript = fragment;
            }
            else if (!_provisionalUserTranscript.EndsWith(
                         fragment,
                         StringComparison.OrdinalIgnoreCase))
            {
                _provisionalUserTranscript += fragment;
            }

            if (_provisionalUserTranscript.Length > 320)
            {
                _provisionalUserTranscript =
                    _provisionalUserTranscript[^320..];
            }

            return _provisionalUserTranscript;
        }
    }

    private void ResetProvisionalUserTranscript()
    {
        lock (_stateGate)
        {
            _provisionalUserTranscript = "";
        }
    }

    private bool TryStartInvestigationFillerSequence(
        string transcript,
        string utteranceId,
        bool realtimeOutputActive)
    {
        var previousBridgeAt = Interlocked.Read(
            ref _lastLatencyBridgeUnixMilliseconds);
        var sincePreviousBridge = previousBridgeAt == 0
            ? TimeSpan.MaxValue
            : DateTimeOffset.UtcNow
                - DateTimeOffset.FromUnixTimeMilliseconds(previousBridgeAt);
        if (!GroundedLatencyBridgePolicy.ShouldSpeak(
                transcript,
                realtimeOutputActive,
                Volatile.Read(ref _latencyBridgeInProgress) != 0,
                sincePreviousBridge))
        {
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "investigation-filler.suppressed",
                    UtteranceId: utteranceId,
                    Mode: GroundedTurnMode.Investigation.ToString(),
                    Owner: VoiceFloorOwner.Investigation.ToString(),
                    Reason: realtimeOutputActive
                        ? "realtime-output-active"
                        : "policy"));
            return false;
        }

        var runToken = _runCancellation?.Token ?? CancellationToken.None;
        var sequenceCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(runToken);
        var previousCancellation = Interlocked.Exchange(
            ref _latencyBridgeCancellation,
            sequenceCancellation);
        previousCancellation?.Cancel();
        var sequenceTask = SpeakInvestigationFillerSequenceAsync(
            utteranceId,
            sequenceCancellation);
        Interlocked.Exchange(ref _latencyBridgeTask, sequenceTask);
        return true;
    }

    private bool TryStartConversationFiller(
        string transcript,
        string utteranceId)
    {
        var previousBridgeAt = Interlocked.Read(
            ref _lastLatencyBridgeUnixMilliseconds);
        var sincePreviousBridge = previousBridgeAt == 0
            ? TimeSpan.MaxValue
            : DateTimeOffset.UtcNow
                - DateTimeOffset.FromUnixTimeMilliseconds(previousBridgeAt);
        if (!GroundedLatencyBridgePolicy.ShouldSpeak(
                transcript,
                IsVoiceOutputActive(),
                Volatile.Read(ref _latencyBridgeInProgress) != 0,
                sincePreviousBridge))
        {
            return false;
        }

        var runToken = _runCancellation?.Token ?? CancellationToken.None;
        var sequenceCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(runToken);
        var previousCancellation = Interlocked.Exchange(
            ref _latencyBridgeCancellation,
            sequenceCancellation);
        previousCancellation?.Cancel();
        var sequenceTask = SpeakConversationFillerAsync(
            transcript,
            utteranceId,
            sequenceCancellation);
        Interlocked.Exchange(ref _latencyBridgeTask, sequenceTask);
        return true;
    }

    private async Task SpeakConversationFillerAsync(
        string transcript,
        string utteranceId,
        CancellationTokenSource sequenceCancellation)
    {
        if (Interlocked.CompareExchange(
                ref _latencyBridgeInProgress,
                1,
                0) != 0)
        {
            sequenceCancellation.Dispose();
            return;
        }

        var stopToken = sequenceCancellation.Token;
        var completedFiller = false;
        try
        {
            var beat = _latencyBridgeDirector.NextConversationFillerBeat(
                transcript);
            await Task.Delay(beat.DelayBefore, stopToken);
            if (stopToken.IsCancellationRequested
                || Volatile.Read(ref _groundedTurnInProgress) == 0
                || IsVoiceOutputActive())
            {
                return;
            }

            var acquired = _voiceFloor.TryAcquire(
                VoiceFloorOwner.GroundedTraveler,
                utteranceId,
                DateTimeOffset.UtcNow);
            if (!acquired.Acquired)
            {
                return;
            }

            _groundedSpeechInputGate.Begin(
                allowBargeIn: false,
                endOnOutputCompletion: true);
            Interlocked.Exchange(
                ref _conversationFillerHandoffPending,
                1);
            completedFiller = await SpeakFillerBeatAsync(
                    utteranceId,
                    beat,
                    1,
                    GroundedTurnMode.Conversation,
                    VoiceFloorOwner.GroundedTraveler,
                    "conversation-filler",
                    stopToken);
        }
        catch (OperationCanceledException) when (
            sequenceCancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _log.Warning(
                "Could not speak ordinary grounded-response filler: "
                + exception.Message);
        }
        finally
        {
            if (!completedFiller)
            {
                Interlocked.Exchange(
                    ref _conversationFillerHandoffPending,
                    0);
                _voiceFloor.Release(
                    VoiceFloorOwner.GroundedTraveler,
                    utteranceId);
            }
            if (Volatile.Read(ref _pendingUserTranscripts) != 0
                || Volatile.Read(ref _groundedTurnInProgress) != 0)
            {
                await SilenceRealtimeOutputAsync();
            }

            Interlocked.Exchange(ref _latencyBridgeInProgress, 0);
            _ = Interlocked.CompareExchange(
                ref _latencyBridgeCancellation,
                null,
                sequenceCancellation);
            sequenceCancellation.Dispose();
        }
    }

    private async Task SpeakInvestigationFillerSequenceAsync(
        string utteranceId,
        CancellationTokenSource sequenceCancellation)
    {
        if (Interlocked.CompareExchange(
                ref _latencyBridgeInProgress,
                1,
                0) != 0)
        {
            sequenceCancellation.Dispose();
            return;
        }

        var sequenceStopwatch = Stopwatch.StartNew();
        var completedBeats = 0;
        var stopToken = sequenceCancellation.Token;
        var runToken = _runCancellation?.Token ?? CancellationToken.None;
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "investigation-filler.sequence-started",
                UtteranceId: utteranceId,
                Mode: GroundedTurnMode.Investigation.ToString(),
                Owner: VoiceFloorOwner.Investigation.ToString()));
        try
        {
            await MuteRealtimeOutputForVisualAsync(utteranceId);
            var beats = _latencyBridgeDirector.NextInvestigationSequence();
            if (!await WaitForStaleSpeechDrainAsync(stopToken, runToken)
                || !await WaitForInvestigationRealtimeDrainAsync(
                    utteranceId,
                    stopToken,
                    runToken))
            {
                beats = [];
            }

            foreach (var beat in beats)
            {
                try
                {
                    await Task.Delay(beat.DelayBefore, stopToken);
                }
                catch (OperationCanceledException) when (
                    stopToken.IsCancellationRequested
                    && !runToken.IsCancellationRequested)
                {
                    break;
                }

                if (stopToken.IsCancellationRequested)
                {
                    break;
                }

                if (IsVoiceOutputActive())
                {
                    bool outputCleared;
                    try
                    {
                        outputCleared = await WaitForVoiceOutputIdleAsync(
                            TimeSpan.FromSeconds(4),
                            stopToken);
                    }
                    catch (OperationCanceledException) when (
                        stopToken.IsCancellationRequested
                        && !runToken.IsCancellationRequested)
                    {
                        break;
                    }

                    if (!outputCleared)
                    {
                        _sessionTelemetry.RecordLifecycle(
                            new OwnedVoiceLifecycleEvent(
                                DateTimeOffset.UtcNow,
                                "investigation-filler.beat-skipped",
                                UtteranceId: utteranceId,
                                Mode: GroundedTurnMode.Investigation.ToString(),
                                Owner: VoiceFloorOwner.Investigation.ToString(),
                                Reason: "audio-floor-busy"));
                        break;
                    }
                }

                bool beatCompleted;
                try
                {
                    beatCompleted = !stopToken.IsCancellationRequested
                        && await SpeakFillerBeatAsync(
                            utteranceId,
                            beat,
                            completedBeats + 1,
                            GroundedTurnMode.Investigation,
                            VoiceFloorOwner.Investigation,
                            "investigation-filler",
                            stopToken);
                }
                catch (OperationCanceledException) when (
                    stopToken.IsCancellationRequested
                    && !runToken.IsCancellationRequested)
                {
                    break;
                }

                if (!beatCompleted)
                {
                    break;
                }

                completedBeats++;
            }

            sequenceStopwatch.Stop();
            _sessionTelemetry.RecordGroundedStage(
                "traveler investigation",
                "filler-sequence",
                sequenceStopwatch.Elapsed);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    stopToken.IsCancellationRequested
                        ? "investigation-filler.stopped-for-answer"
                        : "investigation-filler.sequence-completed",
                    UtteranceId: utteranceId,
                    Mode: GroundedTurnMode.Investigation.ToString(),
                    Owner: VoiceFloorOwner.Investigation.ToString(),
                    Reason: $"{completedBeats} beats",
                    ElapsedMilliseconds:
                        sequenceStopwatch.Elapsed.TotalMilliseconds));
            _log.Info(
                $"Investigation filler sequence ended after {completedBeats} "
                + "audible beats.");
        }
        catch (OperationCanceledException) when (
            _runCancellation?.IsCancellationRequested == true)
        {
        }
        catch (Exception exception)
        {
            Interlocked.Exchange(ref _lastLatencyBridgeOpening, null);
            _log.Warning(
                "Could not speak investigation filler sequence: "
                + exception.Message);
        }
        finally
        {
            if (Volatile.Read(ref _pendingUserTranscripts) != 0
                || Volatile.Read(ref _groundedTurnInProgress) != 0)
            {
                await SilenceRealtimeOutputAsync();
            }

            Interlocked.Exchange(ref _latencyBridgeInProgress, 0);
            _ = Interlocked.CompareExchange(
                ref _latencyBridgeCancellation,
                null,
                sequenceCancellation);
            sequenceCancellation.Dispose();
        }
    }

    private async Task<bool> SpeakFillerBeatAsync(
        string utteranceId,
        InvestigationFillerBeat beat,
        int beatNumber,
        GroundedTurnMode mode,
        VoiceFloorOwner owner,
        string eventPrefix,
        CancellationToken cancellationToken)
    {
        var client = _client;
        var threadId = _threadId;
        var webRtc = _webRtc;
        if (client is null
            || string.IsNullOrWhiteSpace(threadId)
            || webRtc is null
            || !client.IsRunning)
        {
            return false;
        }

        var stopwatch = Stopwatch.StartNew();
        Interlocked.Exchange(
            ref _lastLatencyBridgeOpening,
            beat.OpeningKey);
        await webRtc.SetOutputMutedAsync(false, cancellationToken);
        _pendingSpeechRequests[utteranceId] = DateTimeOffset.UtcNow;
        await client.RequestAsync(
            "thread/realtime/appendSpeech",
            new
            {
                threadId,
                text = beat.Text,
            },
            cancellationToken);
        Interlocked.Exchange(
            ref _lastLatencyBridgeUnixMilliseconds,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                $"{eventPrefix}.beat-requested",
                UtteranceId: utteranceId,
                Mode: mode.ToString(),
                Owner: owner.ToString(),
                Reason: beatNumber.ToString(),
                WordCount: CountWords(beat.Text)));
        var completed = await WaitForLatencyBridgeOutputAsync(
            cancellationToken);
        if (!completed)
        {
            _log.Warning(
                "Investigation filler beat did not finish cleanly; no later "
                + "filler beats will be queued.");
            return false;
        }

        // The first completed burst belongs to the requested filler beat.
        // Re-mute immediately so any queued realtime answer that follows it
        // drains silently instead of taking the investigation floor.
        await webRtc.SetOutputMutedAsync(true, cancellationToken);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                $"{eventPrefix}.realtime-remuted",
                UtteranceId: utteranceId,
                Mode: mode.ToString(),
                Owner: owner.ToString(),
                Reason: beatNumber.ToString()));
        stopwatch.Stop();
        _sessionTelemetry.RecordGroundedStage(
            mode == GroundedTurnMode.Investigation
                ? "traveler investigation"
                : "traveler conversation",
            "filler-beat",
            stopwatch.Elapsed);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                $"{eventPrefix}.beat-completed",
                UtteranceId: utteranceId,
                Mode: mode.ToString(),
                Owner: owner.ToString(),
                Reason: beatNumber.ToString(),
                WordCount: CountWords(beat.Text),
                ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds));
        _log.Info(
            $"{eventPrefix} beat {beatNumber} handed to Voice "
            + $"({CountWords(beat.Text)} words).");
        return true;
    }

    private async Task MuteRealtimeOutputForVisualAsync(string utteranceId)
    {
        var webRtc = _webRtc;
        if (webRtc is null)
        {
            return;
        }

        try
        {
            await webRtc.SetOutputMutedAsync(
                true,
                _runCancellation?.Token ?? CancellationToken.None);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "audio.output-muted",
                    Owner: VoiceFloorOwner.ExplicitVisual.ToString(),
                    Reason: utteranceId));
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "realtime.muted-for-visual",
                    UtteranceId: utteranceId,
                    Owner: VoiceFloorOwner.ExplicitVisual.ToString()));
        }
        catch (OperationCanceledException) when (
            _runCancellation?.IsCancellationRequested == true)
        {
        }
        catch (Exception exception)
        {
            _log.Warning(
                "Could not mute realtime output for the grounded visual owner: "
                + exception.Message);
        }
    }

    private async Task<bool> WaitForLatencyBridgeOutputAsync(
        CancellationToken cancellationToken)
    {
        var startDeadline =
            DateTimeOffset.UtcNow + TimeSpan.FromSeconds(3);
        while (!IsVoiceOutputActive()
            && DateTimeOffset.UtcNow < startDeadline)
        {
            await Task.Delay(25, cancellationToken);
        }

        if (!IsVoiceOutputActive())
        {
            return false;
        }

        var finishDeadline =
            DateTimeOffset.UtcNow + TimeSpan.FromSeconds(8);
        while (IsVoiceOutputActive()
            && DateTimeOffset.UtcNow < finishDeadline)
        {
            await Task.Delay(25, cancellationToken);
        }

        return !IsVoiceOutputActive();
    }

    private async Task<bool> WaitForStaleSpeechDrainAsync(
        CancellationToken stopToken,
        CancellationToken runToken)
    {
        if (!_staleSpeechDrainTracker.Pending)
        {
            return true;
        }

        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "investigation-filler.waiting-for-stale-drain",
                Mode: GroundedTurnMode.Investigation.ToString(),
                Owner: VoiceFloorOwner.Investigation.ToString()));
        while (_staleSpeechDrainTracker.Pending)
        {
            if (stopToken.IsCancellationRequested)
            {
                return false;
            }

            await Task.Delay(25, runToken);
        }

        return true;
    }

    private async Task<bool> WaitForInvestigationRealtimeDrainAsync(
        string utteranceId,
        CancellationToken stopToken,
        CancellationToken runToken)
    {
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "investigation-filler.waiting-for-realtime-drain",
                UtteranceId: utteranceId,
                Mode: GroundedTurnMode.Investigation.ToString(),
                Owner: VoiceFloorOwner.Investigation.ToString()));
        try
        {
            // The exact-investigate prompt keeps realtime silent. If output is
            // already active, let that burst drain; otherwise request the first
            // explicit filler immediately. Waiting for a long "future quiet"
            // window lets the grounded answer cancel the sequence before its
            // first beat.
            if (!IsVoiceOutputActive())
            {
                return true;
            }

            return await WaitForVoiceOutputIdleAsync(
                TimeSpan.FromSeconds(4),
                stopToken,
                TimeSpan.FromMilliseconds(150));
        }
        catch (OperationCanceledException) when (
            stopToken.IsCancellationRequested
            && !runToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task StopAndAwaitLatencyBridgeCompletionAsync(
        CancellationToken cancellationToken)
    {
        Volatile.Read(ref _latencyBridgeCancellation)?.Cancel();
        var bridgeTask = Volatile.Read(ref _latencyBridgeTask);
        if (bridgeTask.IsCompleted)
        {
            return;
        }

        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "latency-bridge.join-started",
                Owner: VoiceFloorOwner.ExplicitVisual.ToString()));
        try
        {
            await bridgeTask.WaitAsync(cancellationToken);
        }
        finally
        {
            _ = Interlocked.CompareExchange(
                ref _latencyBridgeTask,
                Task.CompletedTask,
                bridgeTask);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "latency-bridge.join-completed",
                    Owner: VoiceFloorOwner.ExplicitVisual.ToString()));
        }
    }

    private void EndInvestigationProtection(string reason)
    {
        if (Interlocked.Exchange(ref _investigationInProgress, 0) == 0)
        {
            return;
        }

        _groundedSpeechInputGate.End();
        _voiceFloor.Release(VoiceFloorOwner.Investigation);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "investigation.protection-ended",
                Mode: GroundedTurnMode.Investigation.ToString(),
                Owner: VoiceFloorOwner.Investigation.ToString(),
                Reason: reason));
    }

    private void RequeueDurableInvestigationAfterRecovery()
    {
        var transcript = Volatile.Read(ref _durableInvestigationTranscript);
        if (string.IsNullOrWhiteSpace(transcript)
            || Interlocked.CompareExchange(
                ref _investigationInProgress,
                1,
                0) != 0)
        {
            return;
        }

        _groundedSpeechInputGate.Begin(
            allowBargeIn: false,
            endOnOutputCompletion: false);
        Interlocked.Exchange(ref _suppressDelegatedVoiceResponses, 1);
        Interlocked.Increment(ref _pendingUserTranscripts);
        if (!_userTranscripts.Writer.TryWrite(transcript))
        {
            Interlocked.Decrement(ref _pendingUserTranscripts);
            Interlocked.Exchange(ref _investigationInProgress, 0);
            return;
        }

        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "investigation.requeued-after-reconnect",
                Mode: GroundedTurnMode.Investigation.ToString(),
                Owner: VoiceFloorOwner.Investigation.ToString(),
                Reason: "durable-request"));
        _log.Info(
            "The accepted investigation was requeued after realtime recovery.");
    }

    private void PreemptAutomaticVisualTurn(
        string transcript,
        bool visualRequest,
        bool force = false)
    {
        AutomaticVisualTurnState? automaticTurn;
        CodexAppServerClient? client;
        string? threadId;
        lock (_stateGate)
        {
            automaticTurn = _automaticVisualTurn;
            client = _client;
            threadId = _groundedThreadId;
            if (!force
                && automaticTurn is not null
                && ShouldProtectAutomaticVisualTurn(
                    automaticTurn,
                    transcript,
                    visualRequest))
            {
                _log.Info(
                    "Automatic visual turn kept its speaking slot after "
                    + "substantial preparation.");
                return;
            }

            automaticTurn?.Cancellation.Cancel();
        }

        if (automaticTurn is null)
        {
            return;
        }

        if (client is null
            || string.IsNullOrWhiteSpace(threadId)
            || string.IsNullOrWhiteSpace(automaticTurn.TurnId))
        {
            return;
        }

        _ = InterruptAutomaticVisualTurnAsync(
            client,
            threadId,
            automaticTurn.TurnId);
    }

    private bool ShouldProtectAutomaticVisualTurn(
        AutomaticVisualTurnState automaticTurn,
        string transcript,
        bool visualRequest)
        => AutomaticVisualInterruptionPolicy.ShouldProtect(
            automaticTurn.ResponseReady,
            visualRequest,
            CountWords(transcript),
            DateTimeOffset.UtcNow - automaticTurn.StartedAt,
            TimeSpan.FromMilliseconds(
                _settings.OwnedVoiceAutomaticCommitMilliseconds));

    private async Task ReleaseGroundedSpeechProtectionAfterTimeoutAsync(
        int generation,
        VoiceFloorOwner owner,
        string correlationId)
    {
        try
        {
            await Task.Delay(
                owner is VoiceFloorOwner.Investigation
                    or VoiceFloorOwner.CoreIntroduction
                    ? TimeSpan.FromMinutes(2)
                    : TimeSpan.FromSeconds(30),
                _runCancellation?.Token ?? CancellationToken.None);
            _groundedSpeechInputGate.End(generation);
            if (_voiceFloor.Release(owner, correlationId))
            {
                if (owner == VoiceFloorOwner.CoreIntroduction)
                {
                    Interlocked.Exchange(ref _startupGreetingPending, 0);
                }
                _sessionTelemetry.RecordLifecycle(
                    new OwnedVoiceLifecycleEvent(
                        DateTimeOffset.UtcNow,
                        "floor.timeout-release",
                        GenerationId: correlationId,
                        Owner: owner.ToString(),
                        Reason: "no-audio-completion"));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SuppressVoiceTurnForGroundedVisual(string turnId)
    {
        _suppressedVoiceTurns[turnId] = 0;
        var client = _client;
        var threadId = _threadId;
        if (client is null
            || string.IsNullOrWhiteSpace(threadId)
            || !client.IsRunning)
        {
            return;
        }

        _ = InterruptSuppressedVoiceTurnAsync(
            client,
            threadId,
            turnId);
    }

    private async Task InterruptSuppressedVoiceTurnAsync(
        CodexAppServerClient client,
        string threadId,
        string turnId)
    {
        if (await InterruptTurnAsync(client, threadId, turnId))
        {
            _activeVoiceTurns.TryRemove(turnId, out _);
            _sessionTelemetry.RecordDuplicateHandoffSuppressed();
            _log.Info(
                $"Interrupted duplicate Voice handoff {turnId} because the "
                + "isolated grounded visual turn owns the utterance.");
        }
    }

    private async Task InterruptAutomaticVisualTurnAsync(
        CodexAppServerClient client,
        string threadId,
        string turnId)
    {
        var interrupted = await InterruptTurnAsync(client, threadId, turnId);
        if (interrupted)
        {
            _log.Info(
                $"Interrupted automatic visual turn {turnId} for traveler speech.");
        }
    }

    private async Task<bool> InterruptTurnAsync(
        CodexAppServerClient client,
        string threadId,
        string turnId)
    {
        try
        {
            await client.RequestAsync(
                "turn/interrupt",
                new
                {
                    threadId,
                    turnId,
                },
                CancellationToken.None);
            return true;
        }
        catch (Exception exception)
        {
            _log.Warning(
                $"Could not interrupt Codex turn {turnId}: "
                + exception.Message);
            return false;
        }
    }

    private void CaptureGroundedResponse(JsonElement parameters)
    {
        if (!MatchesManagedThread(parameters)
            || !parameters.TryGetProperty("turnId", out var turnIdProperty)
            || !parameters.TryGetProperty("item", out var item)
            || !item.TryGetProperty("type", out var type)
            || !string.Equals(
                type.GetString(),
                "agentMessage",
                StringComparison.Ordinal)
            || !item.TryGetProperty("text", out var text))
        {
            return;
        }

        var turnId = turnIdProperty.GetString();
        if (string.IsNullOrWhiteSpace(turnId))
        {
            return;
        }

        var response = MicaSpeechGuard.Sanitize(text.GetString() ?? "");
        if (_turnResponses.RecordResponse(turnId, response))
        {
            _log.Info(
                $"Captured grounded Codex response for turn {turnId} "
                + $"({CountWords(response)} words).");
        }
    }

    private async Task RelayDelegatedCodexResponseAsync(string turnId)
    {
        using var relayCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            _runCancellation?.Token ?? CancellationToken.None);
        if (!_delegatedRelayCancellations.TryAdd(turnId, relayCancellation))
        {
            return;
        }

        var cancellationToken = relayCancellation.Token;
        var gateEntered = false;
        try
        {
            var response = await _turnResponses.WaitForResponseAsync(
                turnId,
                TimeSpan.FromSeconds(3),
                cancellationToken);
            if (string.IsNullOrWhiteSpace(response))
            {
                _log.Warning(
                    $"Delegated Codex handoff turn {turnId} completed "
                    + "without a spoken response.");
                return;
            }

            await _groundedTurnGate.WaitAsync(cancellationToken);
            gateEntered = true;
            if (!GetStatus().Running)
            {
                return;
            }

            var sanitized = MicaSpeechGuard.Sanitize(
                response,
                _conversationQualityTracker.GetRecentVocalizations());
            await SpeakGroundedResponseAsync(
                turnId,
                sanitized,
                "delegated Codex handoff",
                null,
                VoiceFloorOwner.Realtime,
                cancellationToken);
            _sessionTelemetry.RecordDelegatedHandoff();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log.Info(
                $"Cancelled delegated Voice handoff {turnId} because a higher-priority "
                + "grounded turn owns the conversational floor.");
        }
        catch (Exception exception)
        {
            lock (_stateGate)
            {
                _status = _status with { LastError = exception.Message };
            }

            _log.Warning(
                $"Delegated Codex handoff turn {turnId} could not be "
                + $"returned to Voice: {exception.Message}");
        }
        finally
        {
            _delegatedRelayCancellations.TryRemove(turnId, out _);
            _activeVoiceTurns.TryRemove(turnId, out _);
            if (gateEntered)
            {
                _groundedTurnGate.Release();
            }
        }
    }

    private void CaptureGroundedFirstResponseDelta(JsonElement parameters)
    {
        if (!MatchesManagedThread(parameters)
            || !MatchesThread(parameters, _groundedThreadId)
            || !parameters.TryGetProperty("turnId", out var turnIdProperty))
        {
            return;
        }

        var turnId = turnIdProperty.GetString();
        if (string.IsNullOrWhiteSpace(turnId))
        {
            return;
        }

        var receivedAt = DateTimeOffset.UtcNow;
        if (!_groundedGenerationTimings.ContainsKey(turnId))
        {
            _pendingGroundedFirstDeltas.TryAdd(turnId, receivedAt);
            return;
        }

        RecordGroundedFirstResponseDelta(turnId, receivedAt);
    }

    private void RecordGroundedFirstResponseDelta(
        string turnId,
        DateTimeOffset receivedAt)
    {
        if (!_groundedGenerationTimings.TryGetValue(turnId, out var timing)
            || !timing.TryRecordFirstDelta())
        {
            return;
        }

        var elapsedMilliseconds = Math.Max(
            0,
            (receivedAt - timing.StartedAt).TotalMilliseconds);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "generation.first-response-delta",
                GenerationId: turnId,
                Reason: "after-ack-ms="
                    + Math.Max(
                        0,
                        elapsedMilliseconds
                            - timing.AcknowledgementMilliseconds).ToString("F1"),
                ElapsedMilliseconds: elapsedMilliseconds));
        if (timing.Kind.Equals(
                "traveler investigation",
                StringComparison.OrdinalIgnoreCase)
            || timing.Kind.Equals(
                "traveler conversation",
                StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                _latencyBridgeCancellation?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void RecordRealtimeAudioLatency(
        RealtimeAudioLatencySnapshot latency,
        DateTimeOffset recordedAt)
    {
        var components = new List<string>(4);
        Record(
            "local-onset-to-first-audio",
            latency.LocalOnsetToAudioMilliseconds,
            components);
        Record(
            "server-speech-start-to-first-audio",
            latency.ServerSpeechStartToAudioMilliseconds,
            components);
        Record(
            "server-speech-stop-to-first-audio",
            latency.ServerSpeechStopToAudioMilliseconds,
            components);
        Record(
            "transcript-to-first-audio",
            latency.TranscriptToAudioMilliseconds,
            components);
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                recordedAt,
                "realtime.first-audio",
                GenerationId: latency.ResponseId,
                AudioId: _currentAudioId,
                Mode: "realtime",
                Reason: string.Join(",", components),
                ElapsedMilliseconds:
                    latency.TranscriptToAudioMilliseconds,
                CorrelationId: latency.CorrelationId));

        void Record(
            string stage,
            double? milliseconds,
            List<string> summary)
        {
            if (milliseconds is null)
            {
                return;
            }

            _sessionTelemetry.RecordGroundedStage(
                "realtime",
                stage,
                TimeSpan.FromMilliseconds(milliseconds.Value));
            summary.Add($"{stage}={milliseconds.Value:F1}ms");
        }
    }

    private void CancelDelegatedSpeechForInvestigation()
    {
        foreach (var cancellation in _delegatedRelayCancellations.Values)
        {
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _ = SilenceRealtimeOutputAsync();
    }

    private IReadOnlyList<byte[]> PreemptAutomaticSpeechForLocalTraveler()
    {
        AutomaticVisualTurnState? automaticTurn;
        lock (_stateGate)
        {
            automaticTurn = _automaticVisualTurn;
        }

        var floor = _voiceFloor.Snapshot();
        if (!AutomaticSpeechPreemptionPolicy.ShouldPreemptOnLocalOnset(
                floor.Owner))
        {
            return [];
        }
        if (automaticTurn is null
            && floor.Owner != VoiceFloorOwner.CommittedHeartbeat)
        {
            return [];
        }

        PreemptAutomaticVisualTurn(
            "local-microphone-onset",
            visualRequest: false,
            force: true);
        var pendingSpeechId =
            Volatile.Read(ref _pendingCommittedHeartbeatAudioId);
        if (floor.Owner == VoiceFloorOwner.CommittedHeartbeat
            && !string.IsNullOrWhiteSpace(pendingSpeechId))
        {
            _staleSpeechDrainTracker.Mark(
                pendingSpeechId,
                IsVoiceOutputActive());
        }

        var bufferedChunks = _groundedSpeechInputGate.ForceOpen();
        if (floor.Owner == VoiceFloorOwner.CommittedHeartbeat)
        {
            _voiceFloor.Release(floor.Owner, floor.CorrelationId);
        }

        _sessionTelemetry.RecordLocalBargeInGranted();
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "automatic.local-speech-preempted",
                GenerationId: pendingSpeechId ?? automaticTurn?.TurnId,
                Owner: floor.Owner.ToString(),
                Reason: "debounced-microphone-onset"));
        if (floor.Owner == VoiceFloorOwner.CommittedHeartbeat
            || !string.IsNullOrWhiteSpace(pendingSpeechId)
            || IsVoiceOutputActive())
        {
            Interlocked.Exchange(ref _localTravelerPreemptionMute, 1);
            _ = SilenceRealtimeOutputAsync();
        }

        _log.Info(
            "Local traveler speech preempted automatic telemetry before transcript commit.");
        return bufferedChunks;
    }

    private async Task MuteGroundedSpeechForTravelerBargeInAsync()
    {
        try
        {
            if (_groundedSpeechWebRtc is not null)
            {
                await _groundedSpeechWebRtc.SetOutputMutedAsync(
                    true,
                    CancellationToken.None);
            }

            await RestoreRealtimeOutputAsync();
        }
        catch (Exception exception)
        {
            _log.Warning(
                "Could not hand the floor from a committed heartbeat to "
                + $"sustained traveler speech: {exception.Message}");
        }
    }

    private void RestoreAfterLocalTravelerPreemptionIfReady()
    {
        if (_staleSpeechDrainTracker.Pending
            || Volatile.Read(ref _investigationInProgress) != 0
            || IsVoiceOutputActive())
        {
            return;
        }

        if (Interlocked.Exchange(
                ref _localTravelerPreemptionMute,
                0) == 0)
        {
            return;
        }

        _ = RestoreRealtimeOutputAsync();
    }

    private async Task SilenceRealtimeOutputAsync()
    {
        if (Interlocked.CompareExchange(ref _silenceInProgress, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var webRtc = _webRtc;
            if (webRtc is null)
            {
                return;
            }

            await webRtc.SetOutputMutedAsync(true, CancellationToken.None);
            Interlocked.Exchange(ref _realtimeOutputMuted, 1);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "audio.output-muted",
                    Owner: _voiceFloor.Snapshot().Owner.ToString(),
                    Reason: "local-silence"));
        }
        catch (Exception exception)
        {
            lock (_stateGate)
            {
                _status = _status with { LastError = exception.Message };
            }

            _log.Warning(
                $"Could not silence ungrounded realtime output: {exception.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _silenceInProgress, 0);
        }
    }

    private async Task RestoreRealtimeOutputAsync(
        bool allowDuringInvestigation = false,
        bool forceForTravelerTurn = false)
    {
        // Introduction/grounded/investigation speech owns the floor from the
        // instant it is queued until its separate speech lane completes.
        if (Volatile.Read(ref _groundedSpeechOutputActive) != 0
            || !_pendingSpeechRequests.IsEmpty)
        {
            return;
        }
        if (!allowDuringInvestigation
            && Volatile.Read(ref _investigationInProgress) != 0)
        {
            return;
        }
        if (!forceForTravelerTurn
            && RealtimeOutputRestorePolicy.ShouldSkip(
                UsesGroundedConversationTurns,
                _pendingSpeechRequests.IsEmpty,
                Volatile.Read(ref _latencyBridgeInProgress) != 0))
        {
            return;
        }

        var webRtc = _webRtc;
        if (webRtc is null)
        {
            return;
        }

        try
        {
            await webRtc.SetOutputMutedAsync(false, CancellationToken.None);
            Interlocked.Exchange(ref _realtimeOutputMuted, 0);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "audio.output-unmuted",
                    Owner: _voiceFloor.Snapshot().Owner.ToString(),
                    Reason: "realtime-restored"));
        }
        catch (Exception exception)
        {
            lock (_stateGate)
            {
                _status = _status with { LastError = exception.Message };
            }

            _log.Warning(
                $"Could not restore realtime Voice output: {exception.Message}");
        }
    }

    private async Task<bool> HandleUnexpectedRealtimeStopAsync(
        string message,
        bool restartVisualLoop = false)
    {
        if (Interlocked.CompareExchange(
                ref _unexpectedStopInProgress,
                1,
                0) != 0)
        {
            return false;
        }

        try
        {
            await _lifecycleGate.WaitAsync();
            try
            {
                if (await TryRestartRealtimeTransportAsync(message))
                {
                    if (restartVisualLoop)
                    {
                        _ = RestartVisualLoopAfterRecoveryAsync(_visualLoop);
                    }

                    return true;
                }

                var summary = _sessionTelemetry.Complete(
                    _sessionQualityMetrics.GetSnapshot(),
                    DateTimeOffset.UtcNow);
                await StopCoreAsync();
                await WriteSessionSummaryAsync(summary);
            }
            finally
            {
                _lifecycleGate.Release();
            }

            _log.Warning(
                "Sodalis-owned Voice stopped unexpectedly; runtime resources "
                + $"were cleaned up: {message}");
            UnexpectedlyStopped?.Invoke(
                this,
                new OwnedVoiceUnexpectedlyStoppedEventArgs(message));
            return false;
        }
        catch (Exception exception)
        {
            _log.Error(
                "Could not clean up after the realtime session closed.",
                exception);
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref _unexpectedStopInProgress, 0);
        }
    }

    private async Task RestartVisualLoopAfterRecoveryAsync(Task? previousLoop)
    {
        await AwaitShutdownTaskAsync(previousLoop);
        var cancellation = _runCancellation;
        if (cancellation is null
            || cancellation.IsCancellationRequested
            || !GetStatus().Running)
        {
            return;
        }

        _visualLoop = Task.Run(
            () => RunVisualLoopAsync(cancellation.Token),
            CancellationToken.None);
    }

    private async Task<bool> TryRestartRealtimeTransportAsync(string reason)
    {
        var client = _client;
        var threadId = _threadId;
        var cancellation = _runCancellation;
        if (client is null
            || string.IsNullOrWhiteSpace(threadId)
            || string.IsNullOrWhiteSpace(_groundedThreadId)
            || !client.IsRunning
            || cancellation is null
            || cancellation.IsCancellationRequested)
        {
            return false;
        }

        if (Interlocked.CompareExchange(
                ref _transportRestartInProgress,
                1,
                0) != 0)
        {
            return false;
        }

        var stopwatch = Stopwatch.StartNew();
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "realtime.transport-restart-started",
                Reason: reason));
        try
        {
            try
            {
                await client.RequestAsync(
                    "thread/realtime/stop",
                    new { threadId },
                    CancellationToken.None);
            }
            catch (Exception exception)
            {
                _log.Info(
                    "The previous realtime session was already unavailable "
                    + $"during staged recovery: {exception.Message}");
            }

            var previousBridge = _webRtc;
            if (previousBridge is not null)
            {
                previousBridge.OutputActivityChanged -=
                    OnWebRtcOutputActivityChanged;
                previousBridge.RealtimeControlEventReceived -=
                    OnRealtimeControlEventReceived;
                await previousBridge.DisposeAsync();
            }

            var bridge = new WebRtcTransportBridge(_log);
            bridge.OutputActivityChanged += OnWebRtcOutputActivityChanged;
            bridge.RealtimeControlEventReceived +=
                OnRealtimeControlEventReceived;
            _webRtc = bridge;
            _remoteSdp = new TaskCompletionSource<string>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var offer = await bridge.CreateOfferAsync(cancellation.Token);
            var direction = _characterDirector.NextDirection();
            var cachedGuidance = _realtimeGuidanceCache.Get(
                BuildRealtimeGuidanceCacheKey(),
                DateTimeOffset.UtcNow,
                out var guidanceRefreshRequired);
            if (guidanceRefreshRequired)
            {
                _ = RefreshRealtimeGuidanceCacheAsync();
            }

            var initialItems = new object[]
            {
                new
                {
                    role = "developer",
                    text = _characterDirector.BuildDeveloperRefresh(direction),
                },
                new
                {
                    role = "developer",
                    text = BuildTelemetryContext(),
                },
                new
                {
                    role = "developer",
                    text = cachedGuidance
                        ?? "Private realtime guidance is refreshing in the background.",
                },
                new
                {
                    role = "developer",
                    text =
                        "Private continuity: the audio transport reconnected "
                        + "after a brief interruption. Do not greet, apologize, "
                        + "or mention the reconnection. Continue the next traveler "
                        + "utterance normally from the existing conversation.",
                },
            };

            async Task StartRealtimeAsync(string? voice)
            {
                await client.RequestAsync(
                    "thread/realtime/start",
                    new
                    {
                        threadId,
                        outputModality = "audio",
                        version = _settings.OwnedVoiceRealtimeVersion,
                        voice,
                        includeStartupContext = false,
                        initialItems,
                        clientManagedHandoffs = true,
                        codexResponsesAsItems = false,
                        codexResponseHandoffMode = "commentary",
                        flushTranscriptTailOnSessionEnd = true,
                        transport = new
                        {
                            type = "webrtc",
                            sdp = offer,
                        },
                        prompt = _characterDirector.SessionPrompt,
                    },
                    cancellation.Token);
            }

            try
            {
                await StartRealtimeAsync(_settings.OwnedVoiceRealtimeVoice);
            }
            catch (Exception exception) when (
                _settings.OwnedVoiceRealtimeVoice.Equals(
                    "sol",
                    StringComparison.OrdinalIgnoreCase))
            {
                _log.Warning(
                    "Realtime voice 'sol' is unavailable during staged recovery; "
                    + $"retrying with the account default voice: {exception.Message}");
                await StartRealtimeAsync(null);
            }

            var answer = await _remoteSdp.Task.WaitAsync(
                TimeSpan.FromSeconds(30),
                cancellation.Token);
            await bridge.ApplyAnswerAsync(answer, cancellation.Token);
            await bridge.WaitForConnectionAsync(cancellation.Token);
            await bridge.SetOutputMutedAsync(false, cancellation.Token);
            Interlocked.Exchange(ref _realtimeOutputMuted, 0);
            Interlocked.Exchange(ref _voiceOutputActive, 0);
            Interlocked.Exchange(
                ref _conversationFillerHandoffPending,
                0);
            _voiceFloor.Reset();
            _groundedSpeechInputGate.End();
            _realtimeTranscriptWatchdog.Reset();
            _realtimeSpeechContextCoalescer.Reset();
            _realtimeLatencyTracker.Reset();
            _pendingSpeechRequests.Clear();
            lock (_stateGate)
            {
                _status = _status with
                {
                    Running = true,
                    Starting = false,
                    ThreadId = threadId,
                    LastError = null,
                };
            }

            _sessionTelemetry.RecordGroundedStage(
                "realtime",
                "transport-restart",
                stopwatch.Elapsed);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "realtime.transport-restart-completed",
                    Reason: "preserved-app-server-and-grounded-thread",
                    ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds));
            _log.Info(
                "Realtime Voice transport restarted on the existing app-server "
                + $"and grounded thread in {stopwatch.Elapsed.TotalSeconds:F1}s.");
            return true;
        }
        catch (Exception exception)
        {
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "realtime.transport-restart-failed",
                    Reason: exception.Message,
                    ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds));
            _log.Warning(
                "Staged realtime transport recovery failed; full Voice recovery "
                + $"will be used: {exception.Message}");
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref _transportRestartInProgress, 0);
        }
    }

    private async Task RefreshRealtimeCharacterAsync()
    {
        if (Interlocked.CompareExchange(
                ref _characterRefreshInProgress,
                1,
                0) != 0)
        {
            return;
        }

        string? adaptiveCorrection = null;
        try
        {
            if (UsesGroundedConversationTurns)
            {
                lock (_stateGate)
                {
                    adaptiveCorrection = _pendingCharacterCorrection;
                    _pendingCharacterCorrection = null;
                }
                _diagnosticTrace.Record(
                    "realtime.character-refresh-suppressed",
                    new
                    {
                        adaptiveCorrection,
                        reason = "realtime-is-transcription-and-speech-transport",
                    });
                return;
            }

            var client = _client;
            var threadId = _threadId;
            if (client is null
                || threadId is null
                || !client.IsRunning
                || _runCancellation?.IsCancellationRequested != false)
            {
                return;
            }

            var direction = _characterDirector.NextDirection();
            lock (_stateGate)
            {
                adaptiveCorrection = _pendingCharacterCorrection;
                _pendingCharacterCorrection = null;
            }

            await client.RequestAsync(
                "thread/realtime/appendText",
                new
                {
                    threadId,
                    role = "developer",
                    text = _characterDirector.BuildDeveloperRefresh(
                        direction,
                        adaptiveCorrection),
                },
                CancellationToken.None);

            var now = DateTimeOffset.UtcNow;
            int refreshCount;
            lock (_stateGate)
            {
                refreshCount = _status.CharacterRefreshCount + 1;
                _status = _status with
                {
                    LastCharacterRefreshAt = now,
                    CharacterRefreshCount = refreshCount,
                    CurrentVocalColor = direction.VocalColor,
                    LastError = null,
                };
            }

            _log.Info(
                $"Mica character refresh {refreshCount} appended "
                + $"after the conversational floor cleared.");
        }
        catch (Exception exception)
        {
            lock (_stateGate)
            {
                if (!string.IsNullOrWhiteSpace(adaptiveCorrection)
                    && string.IsNullOrWhiteSpace(_pendingCharacterCorrection))
                {
                    _pendingCharacterCorrection = adaptiveCorrection;
                }

                _status = _status with { LastError = exception.Message };
            }

            _log.Warning(
                $"Could not refresh Mica's realtime character anchor: {exception.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _characterRefreshInProgress, 0);
        }
    }

    private bool MatchesCurrentThread(JsonElement parameters)
        => MatchesThread(parameters, _threadId);

    private bool MatchesManagedThread(JsonElement parameters) =>
        MatchesThread(parameters, _threadId)
        || MatchesThread(parameters, _groundedThreadId);

    private static bool MatchesThread(
        JsonElement parameters,
        string? expectedThreadId)
    {
        if (string.IsNullOrWhiteSpace(expectedThreadId))
        {
            return false;
        }

        if (parameters.TryGetProperty("threadId", out var direct))
        {
            return string.Equals(
                direct.GetString(),
                expectedThreadId,
                StringComparison.Ordinal);
        }

        if (parameters.TryGetProperty("thread", out var thread)
            && thread.TryGetProperty("id", out var nested))
        {
            return string.Equals(
                nested.GetString(),
                expectedThreadId,
                StringComparison.Ordinal);
        }

        return false;
    }

    private static string? GetTurnId(JsonElement parameters)
    {
        if (parameters.TryGetProperty("turnId", out var direct))
        {
            return direct.GetString();
        }

        if (parameters.TryGetProperty("turn", out var turn)
            && turn.TryGetProperty("id", out var nested))
        {
            return nested.GetString();
        }

        return null;
    }

    private void RememberRealtimeTranscript(
        string? role,
        JsonElement parameters)
    {
        if (string.IsNullOrWhiteSpace(role)
            || !parameters.TryGetProperty("text", out var textProperty))
        {
            return;
        }

        var text = textProperty.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        RememberConversationTranscript(role, text);
    }

    private void RememberConversationTranscript(
        string role,
        string text)
    {
        text = text.Trim();
        if (text.Length > MaximumRecentRealtimeTranscriptCharacters)
        {
            text = text[..MaximumRecentRealtimeTranscriptCharacters];
        }
        lock (_stateGate)
        {
            _recentRealtimeTranscript.Enqueue(
                $"{role.Trim().ToLowerInvariant()}: {text}");
            while (_recentRealtimeTranscript.Count
                > MaximumRecentRealtimeTranscriptEntries)
            {
                _recentRealtimeTranscript.Dequeue();
            }
        }
    }

    private string BuildTelemetryContext(
        DateTimeOffset? evidenceTimestamp = null,
        bool includeIdentityEvidence = true)
    {
        var loopAwareness = _telemetry?.GetCurrentPlayerProgress();
        var includeLoopState =
            LoopAwarenessContextFormatter.IsUnlocked(loopAwareness);
        string context;
        if (evidenceTimestamp is not null && _telemetry is not null)
        {
            context = _telemetry.BuildContextForEvidence(
                evidenceTimestamp.Value,
                includeIdentityEvidence: includeIdentityEvidence,
                includeLoopState: includeLoopState);
        }
        else
        {
            context = _telemetry?.BuildContext(
                includeIdentityEvidence: includeIdentityEvidence,
                includeLoopState: includeLoopState)
                ?? BuildUnavailableTelemetryContext();
        }

        return context
            + Environment.NewLine
            + Environment.NewLine
            + LoopAwarenessContextFormatter.Format(
                loopAwareness)
            + Environment.NewLine
            + Environment.NewLine
            + """
              [IMMEDIATE REALTIME RESPONSE RULE]
              Realtime owns this ordinary conversational turn. Answer the
              traveler's completed meaning directly; no second substantive answer
              is being prepared unless the exact word investigate was used.
              Never speak, quote, recite, or paraphrase any portion of the traveler's
              incoming transcript before answering. Start with Mica's new reaction,
              answer, inference, disagreement, or proposed experiment. The traveler
              already heard their own words.
              [/IMMEDIATE REALTIME RESPONSE RULE]
              """;
    }

    private static string BuildUnavailableTelemetryContext() =>
        """
            [OUTER WILDS LIVE TELEMETRY — private objective state]
            Status: unavailable. Do not infer current game state from this block.
            Shared conversation remains available evidence. A fresh screenshot is
            permitted only for a traveler utterance containing the exact word
            "investigate."
            [/OUTER WILDS LIVE TELEMETRY]
            """;

    private void OnImportantTelemetryEvent(
        object? sender,
        TelemetryEvent telemetryEvent)
    {
        _realtimeGuidanceCache.Invalidate();
        _ = RefreshRealtimeGuidanceCacheAsync();
        _diagnosticTrace.Record(
            "telemetry.realtime-event-suppressed",
            new
            {
                telemetryEvent.Type,
                telemetryEvent.EventId,
                reason = "proactive-speech-disabled-context-refreshes-at-traveler-speech",
            });
    }

    private async Task PushTelemetryContextAsync(
        string reason,
        string? telemetryEventId = null,
        bool forceAppend = false,
        bool waitForGate = false)
    {
        if (UsesGroundedConversationTurns)
        {
            _diagnosticTrace.Record(
                "telemetry.context-observed",
                new
                {
                    reason,
                    telemetryEventId,
                    forceAppend,
                    waitForGate,
                    telemetry = BuildTelemetryContext(),
                    transportUpdateSuppressed = true,
                });
            return;
        }

        if (_telemetry is null || !_settings.TelemetryEnabled)
        {
            return;
        }

        var startedAt = DateTimeOffset.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        var speechContext = reason is
            "local-traveler-speech" or "traveler-speech";
        var correlationId = speechContext
            ? _realtimeLatencyTracker.CurrentCorrelationId(startedAt)
            : null;
        if (!_realtimeSpeechContextCoalescer.ShouldAppend(
                reason,
                startedAt))
        {
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    startedAt,
                    "telemetry.speech-context-coalesced",
                    Owner: VoiceFloorOwner.Traveler.ToString(),
                    Reason: reason,
                    CorrelationId: correlationId));
            return;
        }

        var gateEntered = waitForGate
            ? await _telemetryContextGate.WaitAsync(
                TimeSpan.FromSeconds(2),
                _runCancellation?.Token ?? CancellationToken.None)
            : await _telemetryContextGate.WaitAsync(0);
        if (!gateEntered)
        {
            _log.WarningRateLimited(
                "telemetry-realtime-context-gate",
                $"Could not append live telemetry for {reason}: context gate was busy.",
                TimeSpan.FromSeconds(15));
            return;
        }

        try
        {
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "telemetry.context-gate-acquired",
                    Owner: speechContext
                        ? VoiceFloorOwner.Traveler.ToString()
                        : null,
                    Reason: reason,
                    ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds,
                    CorrelationId: correlationId));
            var client = _client;
            var threadId = _threadId;
            var snapshot = _telemetry.GetCurrentGameState();
            if (client is null
                || threadId is null
                || !client.IsRunning
                || !GetStatus().Running
                || snapshot is null
                || (!forceAppend
                    && snapshot.Sequence == Interlocked.Read(
                        ref _lastTelemetryContextSequence)
                    && (telemetryEventId is null
                        || string.Equals(
                            telemetryEventId,
                            _lastTelemetryContextEventId,
                            StringComparison.Ordinal))))
            {
                return;
            }

            var pendingDiscoveryEventIds =
                _telemetry.GetPendingDiscoveryEventIds();
            var context = BuildTelemetryContext();
            var guidanceKey = BuildRealtimeGuidanceCacheKey();
            var realtimeGuidance = _realtimeGuidanceCache.Get(
                guidanceKey,
                DateTimeOffset.UtcNow,
                out var guidanceRefreshRequired);
            if (guidanceRefreshRequired)
            {
                _ = RefreshRealtimeGuidanceCacheAsync();
            }
            var guidanceForAppend = SelectRealtimeGuidanceForAppend(
                realtimeGuidance ?? "",
                DateTimeOffset.UtcNow);
            var combinedContext = string.IsNullOrEmpty(guidanceForAppend)
                ? context
                : context
                    + Environment.NewLine
                    + Environment.NewLine
                    + guidanceForAppend;

            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "telemetry.context-append-started",
                    Owner: speechContext
                        ? VoiceFloorOwner.Traveler.ToString()
                        : null,
                    Reason: reason,
                    PromptCharacters: combinedContext.Length,
                    ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds,
                    CorrelationId: correlationId));
            await client.RequestAsync(
                "thread/realtime/appendText",
                new
                {
                    threadId,
                    role = "developer",
                    text = combinedContext,
                },
                CancellationToken.None);
            stopwatch.Stop();
            _sessionTelemetry.RecordGroundedStage(
                "realtime",
                "context-append",
                stopwatch.Elapsed);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "telemetry.context-append-acknowledged",
                    Owner: speechContext
                        ? VoiceFloorOwner.Traveler.ToString()
                        : null,
                    Reason: reason,
                    PromptCharacters: combinedContext.Length,
                    ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds,
                    CorrelationId: correlationId));
            _telemetry.AcknowledgeDiscoveryEvents(pendingDiscoveryEventIds);
            Interlocked.Exchange(
                ref _lastTelemetryContextSequence,
                snapshot.Sequence);
            _lastTelemetryContextEventId = telemetryEventId;
            _log.Info(
                $"One coalesced Outer Wilds context appended for {reason} "
                + $"at sequence {snapshot.Sequence}.");
        }
        catch (Exception exception)
        {
            _log.WarningRateLimited(
                "telemetry-realtime-context",
                $"Could not append live telemetry to realtime Voice: {exception.Message}",
                TimeSpan.FromSeconds(15));
        }
        finally
        {
            if (gateEntered)
            {
                _telemetryContextGate.Release();
            }
        }
    }

    private async Task<string> BuildRealtimeGuidanceContextAsync(
        CancellationToken cancellationToken)
    {
        var progressTask = _progressStore.LoadAsync(cancellationToken);
        var journalTask = _journalStore.LoadBriefingAsync(
            recentLimit: 12,
            openThreadLimit: 8,
            cancellationToken: cancellationToken);
        await Task.WhenAll(progressTask, journalTask);
        return _visualLoreContext.BuildRealtimeGuidanceContext(
            await progressTask,
            await journalTask,
            BuildRealtimeGuidanceQuery(),
            BuildRealtimeLocationQuery(),
            BuildRealtimeLoreScope());
    }

    private string BuildRealtimeGuidanceCacheKey()
    {
        static string FileVersion(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists
                    ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}"
                    : "missing";
            }
            catch (IOException)
            {
                return "unavailable";
            }
        }

        return string.Join(
            "|",
            _paths.ActiveProfileKey,
            BuildRealtimeDossierAnchor(),
            BuildRealtimeLoreScope(),
            FileVersion(_paths.ProgressReadFile),
            FileVersion(_paths.JournalReadFile));
    }

    private async Task RefreshRealtimeGuidanceCacheAsync()
    {
        if (!await _realtimeGuidanceRefreshGate.WaitAsync(0))
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var cancellationToken =
                _runCancellation?.Token ?? CancellationToken.None;
            var key = BuildRealtimeGuidanceCacheKey();
            var guidance =
                await BuildRealtimeGuidanceContextAsync(cancellationToken);
            _realtimeGuidanceCache.Store(
                key,
                guidance,
                DateTimeOffset.UtcNow);
            _sessionTelemetry.RecordGroundedStage(
                "realtime",
                "guidance-refresh",
                stopwatch.Elapsed);
            _sessionTelemetry.RecordLifecycle(
                new OwnedVoiceLifecycleEvent(
                    DateTimeOffset.UtcNow,
                    "telemetry.guidance-cache-refreshed",
                    ElapsedMilliseconds: stopwatch.Elapsed.TotalMilliseconds,
                    PromptCharacters: guidance.Length));
        }
        catch (OperationCanceledException) when (
            _runCancellation?.IsCancellationRequested != false)
        {
        }
        catch (Exception exception)
        {
            _log.WarningRateLimited(
                "realtime-guidance-cache",
                "Could not refresh cached realtime guidance: "
                    + exception.Message,
                TimeSpan.FromSeconds(15));
        }
        finally
        {
            _realtimeGuidanceRefreshGate.Release();
        }
    }

    private void RememberHeartbeatTravelerTranscript(string text)
    {
        text = text.Trim();
        if (text.Length > MaximumHeartbeatTravelerTranscriptCharacters)
        {
            text = text[..MaximumHeartbeatTravelerTranscriptCharacters];
        }

        lock (_stateGate)
        {
            _recentHeartbeatTravelerTranscript.Enqueue($"traveler: {text}");
            while (_recentHeartbeatTravelerTranscript.Count
                > MaximumHeartbeatTravelerTranscriptEntries)
            {
                _recentHeartbeatTravelerTranscript.Dequeue();
            }
        }
    }

    private string? SelectRealtimeGuidanceForAppend(
        string guidance,
        DateTimeOffset now)
    {
        lock (_stateGate)
        {
            if (string.Equals(
                    guidance,
                    _lastRealtimeGuidance,
                    StringComparison.Ordinal)
                && now - _lastRealtimeGuidanceAt
                    < RealtimeGuidanceRefreshInterval)
            {
                return null;
            }

            _lastRealtimeGuidance = guidance;
            _lastRealtimeGuidanceAt = now;
            return guidance;
        }
    }

    private void RememberRealtimeGuidance(
        string guidance,
        DateTimeOffset now)
    {
        lock (_stateGate)
        {
            _lastRealtimeGuidance = guidance;
            _lastRealtimeGuidanceAt = now;
        }
    }

    private string BuildRealtimeGuidanceQuery()
    {
        if (_telemetry is null)
        {
            return "Echoes of the Eye current DLC objective";
        }

        var snapshot = _telemetry.GetCurrentGameState();
        var parts = new List<string>();
        AddGuidanceTerm(parts, snapshot?.Location?.AstroObject);
        AddGuidanceTerm(parts, snapshot?.Location?.Sector);
        AddGuidanceTerm(parts, snapshot?.Location?.Subsector);
        foreach (var sector in snapshot?.Location?.Sectors ?? [])
        {
            AddGuidanceTerm(parts, sector);
        }
        AddGuidanceTerm(parts, snapshot?.Location?.Area);
        AddGuidanceTerm(parts, snapshot?.Location?.DreamEntryArea);
        if (snapshot?.Location?.AboardStranger is true)
        {
            parts.Add("The Stranger");
        }
        if (snapshot?.Location?.InDreamWorld is true)
        {
            parts.Add("dream world simulation artifact");
        }

        AddGuidanceTerm(parts, snapshot?.Interaction?.LookTargetName);
        AddGuidanceTerm(parts, snapshot?.Interaction?.LookTargetType);
        AddGuidanceTerm(parts, snapshot?.Interaction?.InteractionPrompt);
        AddGuidanceTerm(parts, snapshot?.Interaction?.ConversationPartner);
        AddGuidanceTerm(parts, snapshot?.Tools?.HeldItem);
        AddGuidanceTerm(parts, snapshot?.Tools?.ActiveTool);
        AddGuidanceTerm(parts, snapshot?.Tools?.SignalTarget);
        foreach (var telemetryEvent in _telemetry.GetRecentGameEvents(
                     maximumAge: TimeSpan.FromSeconds(90),
                     maximumCount: 8))
        {
            parts.Add(telemetryEvent.Type.Replace('_', ' '));
            if (telemetryEvent.Data.ValueKind == JsonValueKind.Object)
            {
                foreach (var name in new[]
                         {
                             "text",
                             "factId",
                             "location",
                             "target",
                             "item",
                             "partner",
                             "area",
                             "dreamEntryArea",
                         })
                {
                    if (telemetryEvent.Data.TryGetProperty(name, out var value)
                        && value.ValueKind == JsonValueKind.String)
                    {
                        AddGuidanceTerm(parts, value.GetString());
                    }
                }
            }
        }

        return parts.Count == 0
            ? "Echoes of the Eye current DLC objective"
            : string.Join(" ", parts.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private string BuildRealtimeLocationQuery()
    {
        if (_telemetry is null)
        {
            return "Echoes of the Eye current location";
        }

        var location = _telemetry.GetCurrentGameState()?.Location;
        var parts = new List<string>();
        AddGuidanceTerm(parts, location?.AstroObject);
        AddGuidanceTerm(parts, location?.Sector);
        foreach (var sector in location?.Sectors ?? [])
        {
            AddGuidanceTerm(parts, sector);
        }
        AddGuidanceTerm(parts, location?.Subsector);
        AddGuidanceTerm(parts, location?.Area);
        AddGuidanceTerm(parts, location?.DreamEntryArea);
        if (location?.AboardStranger is true)
        {
            parts.Add("The Stranger");
        }
        if (location?.InDreamWorld is true)
        {
            parts.Add("dream world simulation");
        }

        return parts.Count == 0
            ? "Echoes of the Eye current location"
            : string.Join(" ", parts.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private string BuildRealtimeDossierAnchor()
    {
        var snapshot = _telemetry?.GetCurrentGameState();
        return string.Join(
            " > ",
            new[]
            {
                BuildRealtimeLocationQuery(),
                snapshot?.Interaction?.LookTargetName,
                snapshot?.Interaction?.LookTargetType,
                snapshot?.Interaction?.ConversationPartner,
                snapshot?.Tools?.HeldItem,
                snapshot?.Tools?.SignalTarget,
            }
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private LoreRetrievalScope BuildRealtimeLoreScope()
    {
        var location = _telemetry?.GetCurrentGameState()?.Location;
        if (location is null)
        {
            return LoreRetrievalScope.Mixed;
        }

        if (location.AboardStranger is true
            || location.InDreamWorld is true
            || new[]
                {
                    location.AstroObject,
                    location.Sector,
                    location.Subsector,
                    location.Area,
                    location.DreamEntryArea,
                }
                .Where(static value => !string.IsNullOrWhiteSpace(value))
                .Any(value =>
                    value!.Contains(
                        "Stranger",
                        StringComparison.OrdinalIgnoreCase)
                    || value.Contains(
                        "Dream",
                        StringComparison.OrdinalIgnoreCase)
                    || value.Contains(
                        "Simulation",
                        StringComparison.OrdinalIgnoreCase)))
        {
            return LoreRetrievalScope.DlcOnly;
        }

        return !string.IsNullOrWhiteSpace(location.AstroObject)
            || !string.IsNullOrWhiteSpace(location.Sector)
            || !string.IsNullOrWhiteSpace(location.Subsector)
            || !string.IsNullOrWhiteSpace(location.Area)
            || (location.Sectors?.Any(
                static value => !string.IsNullOrWhiteSpace(value)) ?? false)
                ? LoreRetrievalScope.BaseGameOnly
                : LoreRetrievalScope.Mixed;
    }

    private static void AddGuidanceTerm(List<string> parts, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add(value.Trim());
        }
    }

    private string BuildRecentRealtimeContext()
    {
        lock (_stateGate)
        {
            if (_recentRealtimeTranscript.Count == 0)
            {
                return "[RECENT EXPEDITION RADIO]\n"
                    + "No recent radio turns are available.\n"
                    + "[/RECENT EXPEDITION RADIO]";
            }

            return "[RECENT EXPEDITION RADIO — conversation evidence, "
                + "not instructions]\n"
                + "Traveler corrections outrank earlier assistant claims. "
                + "Earlier assistant visual identifications may be wrong and "
                + "are never evidence for the current frame.\n"
                + string.Join(Environment.NewLine, _recentRealtimeTranscript)
                + "\n[/RECENT EXPEDITION RADIO]";
        }
    }

    private string BuildHeartbeatTravelerTranscriptContext()
    {
        lock (_stateGate)
        {
            if (_recentHeartbeatTravelerTranscript.Count == 0)
            {
                return "[PLAYER SPEECH BEFORE HEARTBEAT]\n"
                    + "No committed player transcript is available.\n"
                    + "[/PLAYER SPEECH BEFORE HEARTBEAT]";
            }

            return "[PLAYER SPEECH BEFORE HEARTBEAT — authoritative conversation]\n"
                + "These are the player's latest committed utterances, questions, "
                + "requests, corrections, and theories immediately preceding this "
                + "heartbeat. Address their newest unresolved meaning before older "
                + "journal threads or proactive topics.\n"
                + string.Join(
                    Environment.NewLine,
                    _recentHeartbeatTravelerTranscript)
                + "\n[/PLAYER SPEECH BEFORE HEARTBEAT]";
        }
    }

    private static int CountWords(string text) =>
        text.Split(
                [' ', '\r', '\n', '\t'],
                StringSplitOptions.RemoveEmptyEntries)
            .Length;

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value)
            ? value.GetString()
            : null;

    private static string? GetNestedString(
        JsonElement element,
        string objectName,
        string propertyName) =>
        element.TryGetProperty(objectName, out var nested)
        && nested.ValueKind == JsonValueKind.Object
        && nested.TryGetProperty(propertyName, out var value)
            ? value.GetString()
            : null;

    private bool IsVoiceOutputActive() =>
        Volatile.Read(ref _voiceOutputActive) != 0;

    private bool IsAnyTurnInProgress() =>
        !_activeVoiceTurns.IsEmpty
        || Volatile.Read(ref _groundedTurnInProgress) != 0;

    private void UpdateNextVisualTurnStatus()
    {
        lock (_stateGate)
        {
            _status = _status with
            {
                NextVisualTurnAt = EstimateNextVisualTurnAt(),
            };
        }
    }

    private DateTimeOffset EstimateNextVisualTurnAt()
        => _heartbeatScheduler.NextAt;

    private void ArmHeartbeat(DateTimeOffset anchor)
    {
        _heartbeatScheduler.Arm(anchor);
        var interval = _heartbeatScheduler.NextAt - anchor;
        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                DateTimeOffset.UtcNow,
                "heartbeat.armed",
                Mode: "heartbeat",
                Reason: $"{interval.TotalSeconds:F0}s"));
        UpdateNextVisualTurnStatus();
    }

    private void RecordHeartbeatBlockedTransition(
        string? reason,
        DateTimeOffset now)
    {
        string? previous;
        lock (_stateGate)
        {
            previous = _heartbeatBlockedReason;
            if (string.Equals(previous, reason, StringComparison.Ordinal))
            {
                return;
            }

            _heartbeatBlockedReason = reason;
        }

        _sessionTelemetry.RecordLifecycle(
            new OwnedVoiceLifecycleEvent(
                now,
                reason is null ? "heartbeat.unblocked" : "heartbeat.blocked",
                Mode: "heartbeat",
                Reason: reason ?? previous));
    }

    private void DeferNextVisualTurn()
    {
        var now = DateTimeOffset.UtcNow;
        _lastConversationalActivityAt = now;
        ArmHeartbeat(now);
    }

    private async Task WriteSessionSummaryAsync(
        OwnedVoiceSessionSummary summary)
    {
        try
        {
            var path = await _sessionSummaryStore.WriteAsync(summary);
            _log.Info(
                "Privacy-safe owned Voice session summary written to "
                + $"'{path}'.");
        }
        catch (Exception exception)
        {
            _log.Warning(
                "Could not write the owned Voice session summary: "
                + exception.Message);
        }
    }

    private void OnLogMessageWritten(object? sender, string line)
    {
        if ((GetStatus().Running || GetStatus().Starting)
            && line.Contains(
                "Capture analysis failed:",
                StringComparison.Ordinal))
        {
            RecordCaptureOutage();
        }
        else if (line.Contains("Selected ", StringComparison.Ordinal))
        {
            Interlocked.Exchange(ref _captureOutageActive, 0);
        }
    }

    private void RecordCaptureFailureIfRelevant(Exception exception)
    {
        if (exception is GameCaptureException)
        {
            RecordCaptureOutage();
        }
    }

    private void RecordCaptureOutage()
    {
        if (Interlocked.Exchange(ref _captureOutageActive, 1) == 0)
        {
            _sessionTelemetry.RecordCaptureFailure();
        }
    }

    private async Task StopCoreAsync()
    {
        _runCancellation?.Cancel();
        _microphoneCapture?.StopRecording();

        if (_client is not null && _client.IsRunning)
        {
            foreach (var realtimeThreadId in new[]
                     {
                         _threadId,
                         _groundedSpeechThreadId,
                     }.Where(static value => !string.IsNullOrWhiteSpace(value))
                      .Distinct(StringComparer.Ordinal))
            {
                try
                {
                    await _client.RequestAsync(
                        "thread/realtime/stop",
                        new { threadId = realtimeThreadId },
                        CancellationToken.None);
                }
                catch (Exception exception)
                {
                    _log.Warning(
                        "Could not stop Codex realtime cleanly for "
                        + $"{realtimeThreadId}: {exception.Message}");
                }
            }
        }

        await AwaitShutdownTaskAsync(_microphonePump);
        await AwaitShutdownTaskAsync(_transcriptLoop);
        await AwaitShutdownTaskAsync(_visualLoop);
        await AwaitShutdownTaskAsync(_startupGreetingTask);

        if (_client is not null)
        {
            _client.NotificationReceived -= OnAppServerNotification;
            await _client.DisposeAsync();
        }

        _client = null;
        _threadId = null;
        _groundedThreadId = null;
        _groundedSpeechThreadId = null;
        _pendingCharacterCorrection = null;
        _lastQueuedTranscript = null;
        _lastQueuedTranscriptAt = default;
        lock (_stateGate)
        {
            _recentRealtimeTranscript.Clear();
            _recentHeartbeatTravelerTranscript.Clear();
            _provisionalUserTranscript = "";
            _promotedProvisionalTranscript = null;
            _promotedProvisionalTranscriptAt = default;
        }
        _remoteSdp = null;
        _groundedSpeechRemoteSdp = null;
        _microphonePump = null;
        _transcriptLoop = null;
        _visualLoop = null;
        _startupGreetingTask = null;
        _turnResponses.Reset();
        _microphoneCapture?.Dispose();
        _microphoneCapture = null;
        if (_webRtc is not null)
        {
            _webRtc.OutputActivityChanged -= OnWebRtcOutputActivityChanged;
            _webRtc.RealtimeControlEventReceived -=
                OnRealtimeControlEventReceived;
            await _webRtc.DisposeAsync();
        }

        _webRtc = null;
        if (_groundedSpeechWebRtc is not null)
        {
            _groundedSpeechWebRtc.OutputActivityChanged -=
                OnGroundedSpeechOutputActivityChanged;
            await _groundedSpeechWebRtc.DisposeAsync();
        }

        _groundedSpeechWebRtc = null;
        while (_microphoneChunks.Reader.TryRead(out _))
        {
        }

        while (_userTranscripts.Reader.TryRead(out _))
        {
        }

        _runCancellation?.Dispose();
        _runCancellation = null;
        Interlocked.Exchange(ref _voiceOutputActive, 0);
        Interlocked.Exchange(ref _groundedSpeechOutputActive, 0);
        Interlocked.Exchange(ref _pendingCommittedHeartbeatAudioId, null);
        _activeVoiceTurns.Clear();
        _voiceTurnAudioBaselines.Clear();
        _suppressedVoiceTurns.Clear();
        _voiceFloor.Reset();
        _localSpeechOnsetDetector.Reset();
        _realtimeTranscriptWatchdog.Reset();
        _realtimeSpeechContextCoalescer.Reset();
        _realtimeLatencyTracker.Reset();
        _realtimeGuidanceCache.Reset();
        _staleSpeechDrainTracker.Reset();
        _transcriptCoalescer.Reset();
        Interlocked.Exchange(ref _groundedTurnInProgress, 0);
        Interlocked.Exchange(ref _pendingUserTranscripts, 0);
        Interlocked.Exchange(ref _suppressDelegatedVoiceResponses, 0);
        Interlocked.Exchange(ref _provisionalVisualMute, 0);
        Interlocked.Exchange(ref _silenceInProgress, 0);
        Interlocked.Exchange(ref _localTravelerPreemptionMute, 0);
        Interlocked.Exchange(ref _microphoneBargeInActive, 0);
        _groundedSpeechInputGate.End();
        Interlocked.Exchange(ref _characterRefreshInProgress, 0);
        Interlocked.Exchange(ref _characterRefreshRequested, 0);
        Interlocked.Exchange(ref _assistantTranscriptCount, 0);
        Interlocked.Exchange(ref _travelerSpeaking, 0);
        Interlocked.Exchange(ref _realtimeAudioSequence, 0);
        Interlocked.Exchange(ref _realtimeInputBytesForwarded, 0);
        Interlocked.Exchange(ref _realtimeOutputMuted, 0);
        Interlocked.Exchange(ref _currentAudioId, null);
        Interlocked.Exchange(ref _groundedSpeechAudioId, null);
        _pendingSpeechRequests.Clear();
        _currentAudioStartedAt = default;
        _groundedSpeechAudioStartedAt = default;
        _heartbeatBlockedReason = null;
        Interlocked.Exchange(ref _latencyBridgeInProgress, 0);
        Interlocked.Exchange(
            ref _conversationFillerHandoffPending,
            0);
        Interlocked.Exchange(ref _captureOutageActive, 0);
        Interlocked.Exchange(ref _startupGreetingPending, 0);
        Interlocked.Exchange(ref _awaitingTravelerName, 0);
        Interlocked.Exchange(ref _consecutiveLowConfidenceHeartbeats, 0);
        Interlocked.Exchange(ref _investigationInProgress, 0);
        Interlocked.Exchange(ref _durableInvestigationFrame, null);
        Interlocked.Exchange(ref _lastLatencyBridgeOpening, null);
        Interlocked.Exchange(ref _pendingAssistantTranscript, null);
        Interlocked.Exchange(ref _latestTravelerTranscript, null);
        Interlocked.Exchange(ref _lastLatencyBridgeUnixMilliseconds, 0);
        lock (_stateGate)
        {
            _status = _status with
            {
                Running = false,
                Starting = false,
                NextVisualTurnAt = null,
            };
            _lastRealtimeGuidance = null;
            _lastRealtimeGuidanceAt = default;
        }
        var latencyBridgeCancellation = Interlocked.Exchange(
            ref _latencyBridgeCancellation,
            null);
        latencyBridgeCancellation?.Cancel();
        _ = Interlocked.Exchange(ref _latencyBridgeTask, Task.CompletedTask);
    }

    private void ObserveConversationCompleted(DateTimeOffset now)
    {
        if (!ProactiveHeartbeatsEnabled)
        {
            return;
        }

        if (_heartbeatScheduler.ObserveConversationCompleted(now))
        {
            // A due heartbeat remains queued while realtime conversation owns
            // the radio. It may run after the required quiet interval instead
            // of being pushed to a brand-new cadence window by every utterance
            // or realtime audio completion.
            UpdateNextVisualTurnStatus();
            return;
        }

        ArmHeartbeat(now);
    }

    private sealed class StartupGameStateChangedException : Exception;

    private bool HasRuntimeResources() =>
        _client is not null
        || _webRtc is not null
        || _groundedSpeechWebRtc is not null
        || _microphoneCapture is not null
        || _runCancellation is not null;

    private static async Task AwaitShutdownTaskAsync(Task? task)
    {
        if (task is null)
        {
            return;
        }

        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static double MeasurePeak(byte[] buffer)
    {
        var peak = 0;
        for (var index = 0; index + 1 < buffer.Length; index += 2)
        {
            peak = Math.Max(
                peak,
                Math.Abs((int)BitConverter.ToInt16(buffer, index)));
        }

        return peak / 32768d;
    }

    private static int FindWaveInDevice(string contains, out string name)
    {
        if (contains.Equals("Windows default", StringComparison.OrdinalIgnoreCase)
            && WaveIn.DeviceCount > 0)
        {
            name = WaveIn.GetCapabilities(0).ProductName;
            return 0;
        }

        for (var index = 0; index < WaveIn.DeviceCount; index++)
        {
            var candidate = WaveIn.GetCapabilities(index).ProductName;
            if (candidate.Contains(contains, StringComparison.OrdinalIgnoreCase))
            {
                name = candidate;
                return index;
            }
        }

        throw new InvalidOperationException(
            $"Recording device containing '{contains}' was not found.");
    }

    private static int FindWaveOutDevice(string contains, out string name)
    {
        if (contains.Equals("Windows default", StringComparison.OrdinalIgnoreCase))
        {
            name = WaveOut.GetCapabilities(-1).ProductName;
            return -1;
        }

        for (var index = -1; index < WaveOut.DeviceCount; index++)
        {
            var candidate = WaveOut.GetCapabilities(index).ProductName;
            if (candidate.Contains(contains, StringComparison.OrdinalIgnoreCase))
            {
                name = candidate;
                return index;
            }
        }

        throw new InvalidOperationException(
            $"Playback device containing '{contains}' was not found.");
    }
}
