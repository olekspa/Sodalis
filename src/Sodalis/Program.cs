using System.Runtime.Versioning;
using NAudio.Wave;
using Sodalis.Analysis;
using Sodalis.Audio;
using Sodalis.Capture;
using Sodalis.Codex;
using Sodalis.Configuration;
using Sodalis.Diagnostics;
using Sodalis.Ipc;
using Sodalis.Lore;
using Sodalis.Mcp;
using Sodalis.Personality;
using Sodalis.Storage;
using Sodalis.Telemetry;
using Sodalis.Tray;

[SupportedOSPlatform("windows10.0.19041.0")]
internal static class Program
{
    [STAThread]
    private static async Task<int> Main(string[] args)
    {
        var mode = args.FirstOrDefault()?.TrimStart('-', '/').ToLowerInvariant() ?? "tray";
        var paths = new AppPaths();
        paths.EnsureRuntimeDirectories();

        switch (mode)
        {
            case "mcp":
                await SodalisMcpHost.RunAsync(paths, CancellationToken.None);
                return 0;
            case "version":
                return 0;
            case "appserver-smoke":
                await RunAppServerSmokeAsync(paths);
                return 0;
            case "appserver-visual-smoke":
                await RunAppServerVisualSmokeAsync(paths);
                return 0;
            case "appserver-investigation-smoke":
                await RunAppServerVisualSmokeAsync(paths, investigation: true);
                return 0;
            case "audio-devices":
                PrintAudioDevices();
                return 0;
            case "native-pulse-smoke":
                await RunNativePulseSmokeAsync(paths);
                return 0;
            case "telemetry-smoke":
                await RunTelemetrySmokeAsync(paths);
                return 0;
            case "setup":
                return FirstRunSetupWizard.EnsureConfigured(paths, force: true) ? 0 : 1;
            case "setup-validate":
                var setupErrors = FirstRunSetupWizard.Validate(paths);
                foreach (var error in setupErrors)
                {
                    Console.Error.WriteLine(error);
                }
                return setupErrors.Count == 0 ? 0 : 1;
            case "tray":
                if (!FirstRunSetupWizard.EnsureConfigured(paths))
                {
                    return 1;
                }
                RunTray(paths, args.Contains("--background", StringComparer.OrdinalIgnoreCase));
                return 0;
            default:
                MessageBox.Show(
                    "Usage: Sodalis.exe [tray [--background] | mcp | appserver-smoke "
                    + "| appserver-visual-smoke | appserver-investigation-smoke "
                    + "| audio-devices | native-pulse-smoke "
                    + "| telemetry-smoke "
                    + "| setup | setup-validate "
                    + "| version]",
                    "Sodalis",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return 2;
        }
    }

    private static void PrintAudioDevices()
    {
        Console.WriteLine("Recording endpoints:");
        for (var index = 0; index < WaveIn.DeviceCount; index++)
        {
            Console.WriteLine(
                $"  {index}: {WaveIn.GetCapabilities(index).ProductName}");
        }

        Console.WriteLine("Playback endpoints:");
        for (var index = -1; index < WaveOut.DeviceCount; index++)
        {
            Console.WriteLine(
                $"  {index}: {WaveOut.GetCapabilities(index).ProductName}");
        }
    }

    private static async Task RunTelemetrySmokeAsync(AppPaths paths)
    {
        var settings = AppSettings.Load(paths.SettingsFile);
        var log = new AppLog(paths, "telemetry-smoke");
        await using var telemetry = new OuterWildsTelemetryClient(
            settings,
            paths,
            log);
        telemetry.Start();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (!telemetry.GetTelemetryStatus().IsFresh(
            TimeSpan.FromSeconds(settings.TelemetryStaleAfterSeconds)))
        {
            await Task.Delay(100, timeout.Token);
        }

        var status = telemetry.GetTelemetryStatus();
        Console.WriteLine(
            $"Telemetry connected={status.Connected}; transport={status.Transport}; "
            + $"sequence={status.SnapshotSequence}; mod={status.ModVersion ?? "unknown"}.");
        Console.WriteLine(telemetry.BuildContext());
    }

    private static async Task RunNativePulseSmokeAsync(AppPaths paths)
    {
        var settings = AppSettings.Load(paths.SettingsFile);
        var log = new AppLog(paths, "native-pulse-smoke");
        var coordinator = new CaptureCoordinator(
            settings,
            new GameWindowLocator(settings),
            null,
            new GdiWindowCapture(),
            new SceneAnalyzer(),
            new FrameStore(paths, settings),
            log);
        await using var pulse = new NativeVoicePulseService(
            settings,
            coordinator,
            log);
        var support = pulse.GetStatus();
        if (!support.Supported)
        {
            throw new InvalidOperationException(
                support.LastError ?? "The Native Voice pulse is unsupported.");
        }

        pulse.Start();
        try
        {
            pulse.TriggerCueNow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            log.Info(
                $"Native Voice pulse smoke test passed: '{support.Microphone}' -> "
                + $"'{support.CablePlayback}'.");
        }
        finally
        {
            await pulse.StopAsync();
        }
    }

    private static async Task RunAppServerSmokeAsync(AppPaths paths)
    {
        var settings = AppSettings.Load(paths.SettingsFile);
        var log = new AppLog(paths, "appserver-smoke");
        var executable = CodexAppServerClient.LocateExecutable(
            settings.CodexExecutablePath);
        await using var client = new CodexAppServerClient(executable, log);
        await client.StartAsync();
        var voices = await client.RequestAsync(
            "thread/realtime/listVoices",
            new { });
        log.Info($"Realtime voices probe succeeded: {voices.GetRawText()}");
        var thread = await client.RequestAsync(
            "thread/start",
            new
            {
                cwd = paths.ProjectDirectory,
                runtimeWorkspaceRoots = new[] { paths.ProjectDirectory },
                model = SodalisOwnedVoiceService.IntelligenceModel,
                allowProviderModelFallback = false,
                approvalPolicy = "never",
                sandbox = "danger-full-access",
                personality = "none",
                ephemeral = true,
                config = new Dictionary<string, object>
                {
                    ["features.realtime_conversation"] = true,
                    ["model_reasoning_effort"] =
                        SodalisOwnedVoiceService.IntelligenceReasoningEffort,
                    ["model_verbosity"] = "low",
                    ["project_doc_max_bytes"] = 0,
                    ["notify"] = Array.Empty<string>(),
                    ["developer_instructions"] =
                        "Sodalis realtime context-budget smoke test.",
                },
                threadSource = "realtime_voice",
                sessionStartSource = "startup",
            });
        log.Info(
            "Realtime zero-project-document thread probe succeeded: "
            + thread.GetProperty("thread").GetProperty("id").GetString());
    }

    private static async Task RunAppServerVisualSmokeAsync(
        AppPaths paths,
        bool investigation = false)
    {
        var frame = Directory
            .EnumerateFiles(paths.FrameDirectory, "*.jpg", SearchOption.TopDirectoryOnly)
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault()
            ?? throw new FileNotFoundException(
                "No Sodalis frame is available for the visual app-server smoke test.");
        var settings = AppSettings.Load(paths.SettingsFile);
        var log = new AppLog(paths, "appserver-visual-smoke");
        var characterDirector = new SolCharacterDirector();
        var visualLoreContext = new PrivateVisualLoreContext(paths);
        var progress = await new ExpeditionProgressStore(paths).LoadAsync();
        var initialDirection = characterDirector.NextDirection();
        var executable = CodexAppServerClient.LocateExecutable(
            settings.CodexExecutablePath);
        await using var client = new CodexAppServerClient(executable, log);
        var transcript = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var codexReply = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var outputStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var remoteSdp = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        string? threadId = null;
        client.NotificationReceived += (_, eventArgs) =>
        {
            if (eventArgs.Method == "thread/realtime/transcript/done"
                && eventArgs.Parameters.TryGetProperty("threadId", out var thread)
                && string.Equals(thread.GetString(), threadId, StringComparison.Ordinal)
                && eventArgs.Parameters.TryGetProperty("role", out var role)
                && string.Equals(
                    role.GetString(),
                    "assistant",
                    StringComparison.OrdinalIgnoreCase)
                && eventArgs.Parameters.TryGetProperty("text", out var text))
            {
                transcript.TrySetResult(text.GetString() ?? "");
            }
            else if (eventArgs.Method == "thread/realtime/sdp"
                && eventArgs.Parameters.TryGetProperty("threadId", out var sdpThread)
                && string.Equals(sdpThread.GetString(), threadId, StringComparison.Ordinal)
                && eventArgs.Parameters.TryGetProperty("sdp", out var sdp))
            {
                remoteSdp.TrySetResult(sdp.GetString() ?? "");
            }
            else if (eventArgs.Method == "thread/realtime/error")
            {
                transcript.TrySetException(
                    new InvalidOperationException(eventArgs.Parameters.GetRawText()));
            }
            else if (eventArgs.Method == "item/completed"
                && eventArgs.Parameters.TryGetProperty("threadId", out var itemThread)
                && string.Equals(itemThread.GetString(), threadId, StringComparison.Ordinal)
                && eventArgs.Parameters.TryGetProperty("item", out var item)
                && item.TryGetProperty("type", out var itemType)
                && string.Equals(
                    itemType.GetString(),
                    "agentMessage",
                    StringComparison.Ordinal)
                && item.TryGetProperty("text", out var itemText))
            {
                codexReply.TrySetResult(itemText.GetString() ?? "");
            }
        };

        await client.StartAsync();
        await using var webRtc = new WebRtcTransportBridge(log);
        webRtc.OutputActivityChanged += (_, active) =>
        {
            if (active)
            {
                outputStarted.TrySetResult();
            }
        };
        var offer = await webRtc.CreateOfferAsync();
        var started = await client.RequestAsync(
            "thread/start",
            new
            {
                cwd = paths.ProjectDirectory,
                runtimeWorkspaceRoots = new[] { paths.ProjectDirectory },
                model = settings.OwnedVoiceGroundedModel,
                allowProviderModelFallback = false,
                approvalPolicy = "never",
                sandbox = "danger-full-access",
                personality = "none",
                ephemeral = true,
                config = new Dictionary<string, object>
                {
                    ["features.realtime_conversation"] = true,
                    ["model_reasoning_effort"] =
                        SodalisOwnedVoiceService.IntelligenceReasoningEffort,
                    ["model_verbosity"] = "high",
                    ["project_doc_max_bytes"] =
                        settings.OwnedVoiceGroundedProjectDocMaxBytes,
                    ["developer_instructions"] =
                        characterDirector.CodexDeveloperInstructions
                        + Environment.NewLine
                        + visualLoreContext.BuildInterpreterDeveloperInstructions(),
                },
                threadSource = "realtime_voice",
            });
        threadId = started.GetProperty("thread").GetProperty("id").GetString();
        await client.RequestAsync(
            "thread/realtime/start",
            new
            {
                threadId,
                outputModality = "audio",
                version = settings.OwnedVoiceRealtimeVersion,
                voice = settings.OwnedVoiceRealtimeVoice,
                includeStartupContext = true,
                initialItems = new object[]
                {
                    new
                    {
                        role = "developer",
                        text = characterDirector.BuildDeveloperRefresh(
                            initialDirection),
                    },
                },
                clientManagedHandoffs = true,
                transport = new
                {
                    type = "webrtc",
                    sdp = offer,
                },
                prompt = characterDirector.SessionPrompt,
            });
        var answer = await remoteSdp.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await webRtc.ApplyAnswerAsync(answer);
        await webRtc.WaitForConnectionAsync();
        await webRtc.SetOutputMutedAsync(true);
        await client.RequestAsync(
            "turn/start",
            new
            {
                threadId,
                model = settings.OwnedVoiceGroundedModel,
                effort = SodalisOwnedVoiceService.IntelligenceReasoningEffort,
                input = new object[]
                {
                    new
                    {
                        type = "text",
                        text =
                            visualLoreContext.BuildTurnGroundingContext(
                                progress,
                                frameAttached: true)
                            + Environment.NewLine
                            + Environment.NewLine
                            + (investigation
                                ? "Traveler utterance:\nInvestigate this.\n\n"
                                    + characterDirector.BuildTravelerVisualTurnPrompt(
                                        "Investigate this.")
                                : "This is a transport smoke test. Briefly identify one concrete visible "
                                    + "detail in the supplied Outer Wilds frame. Do not call tools."),
                    },
                    new
                    {
                        type = "localImage",
                        path = frame.FullName,
                        detail = "high",
                    },
                },
            });

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var registration = timeout.Token.Register(
            static state =>
            {
                var completion = (TaskCompletionSource<string>)state!;
                completion.TrySetCanceled();
            },
            transcript);
        using var codexRegistration = timeout.Token.Register(
            static state =>
            {
                var completion = (TaskCompletionSource<string>)state!;
                completion.TrySetCanceled();
            },
            codexReply);
        using var outputRegistration = timeout.Token.Register(
            static state =>
            {
                var completion = (TaskCompletionSource)state!;
                completion.TrySetCanceled();
            },
            outputStarted);
        var reply = SolSpeechGuard.Sanitize(await codexReply.Task);
        if (investigation)
        {
            var wordCount = reply.Split(
                    [' ', '\r', '\n', '\t'],
                    StringSplitOptions.RemoveEmptyEntries)
                .Length;
            if (wordCount is < 70 or > 180)
            {
                throw new InvalidDataException(
                    $"Investigation smoke response contained {wordCount} words; "
                    + "expected a bounded deep response between 70 and 180 words.");
            }
        }

        await client.RequestAsync(
            "thread/realtime/appendSpeech",
            new
            {
                threadId,
                text = reply,
            });
        await outputStarted.Task;
        await client.RequestAsync(
            "thread/realtime/appendText",
            new
            {
                threadId,
                role = "developer",
                text = characterDirector.BuildDeveloperRefresh(
                    characterDirector.NextDirection()),
            });
        log.Info(
            $"{(investigation ? "Investigation" : "Visual")} realtime speech and "
            + "per-turn character refresh started for "
            + $"{frame.Name}: {reply}");
        await client.RequestAsync(
            "thread/realtime/stop",
            new { threadId });
    }

    private static void RunTray(AppPaths paths, bool background)
    {
        using var mutex = new Mutex(
            initiallyOwned: true,
            name: "Local\\Sodalis.Companion.Tray.v1",
            createdNew: out var createdNew);
        if (!createdNew)
        {
            return;
        }

        var settings = AppSettings.Load(paths.SettingsFile);
        var log = new AppLog(paths, "tray");
        IGameCapture? primary = null;
        if (string.Equals(
                settings.CaptureBackend,
                "windows-graphics-capture",
                StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                primary = new WindowsGraphicsCapture();
                log.Warning(
                    "Windows.Graphics.Capture initialized. Windows may draw a colored capture border.");
            }
            catch (Exception exception)
            {
                log.Warning(
                    $"Windows.Graphics.Capture unavailable; desktop capture only: {exception.Message}");
            }
        }
        else
        {
            log.Info("Border-free visible-desktop capture initialized.");
        }

        var windowLocator = new GameWindowLocator(settings);
        var coordinator = new CaptureCoordinator(
            settings,
            windowLocator,
            primary,
            new GdiWindowCapture(),
            new SceneAnalyzer(),
            new FrameStore(paths, settings),
            log);
        var gameWindowController = new GameWindowController(
            settings,
            windowLocator,
            log);
        var nativeVoicePulse = new NativeVoicePulseService(settings, coordinator, log);
        var progressStore = new ExpeditionProgressStore(paths);
        var visualLoreContext = new PrivateVisualLoreContext(paths);
        var telemetry = new OuterWildsTelemetryClient(settings, paths, log);
        if (settings.TelemetryEnabled)
        {
            telemetry.Start();
        }

        var ownedVoice = new SodalisOwnedVoiceService(
            settings,
            paths,
            coordinator,
            gameWindowController,
            progressStore,
            visualLoreContext,
            log,
            telemetry);
        var profileProgress = new PlayerProfileProgressCoordinator(
            paths,
            telemetry,
            progressStore,
            log);
        profileProgress.ActiveProfileChanged += async (_, _) =>
        {
            if (!ownedVoice.GetStatus().Running)
            {
                return;
            }

            log.Info(
                "Restarting owned Voice to isolate the newly active Outer Wilds profile.");
            await ownedVoice.StopAsync();
            await ownedVoice.StartAsync();
        };
        profileProgress.Start();
        var expeditionRuntime = new ExpeditionRuntimeCoordinator(
            settings,
            gameWindowController,
            nativeVoicePulse,
            ownedVoice,
            telemetry,
            log);
        var pipeServer = new CompanionPipeServer(
            coordinator,
            expeditionRuntime,
            log);

        ApplicationConfiguration.Initialize();
        try
        {
            Application.Run(
                new SodalisApplicationContext(
                paths,
                coordinator,
                pipeServer,
                nativeVoicePulse,
                ownedVoice,
                expeditionRuntime,
                telemetry,
                log,
                background,
                    settings.NativeVoicePulseEnabled,
                    settings.TelemetryEnabled));
        }
        finally
        {
            profileProgress.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
