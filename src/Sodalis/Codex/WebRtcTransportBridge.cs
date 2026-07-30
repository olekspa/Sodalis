using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Sodalis.Diagnostics;

namespace Sodalis.Codex;

public sealed class WebRtcTransportBridge : IAsyncDisposable
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(30);

    private readonly AppLog _log;
    private readonly TaskCompletionSource<string> _offer =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _connected =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _closed =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<HiddenWebRtcForm> _formReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? _uiThread;

    public WebRtcTransportBridge(AppLog log)
    {
        _log = log;
    }

    public event EventHandler<bool>? OutputActivityChanged;
    public event EventHandler<RealtimeControlEventArgs>? RealtimeControlEventReceived;

    public bool IsConnected =>
        _connected.Task.IsCompletedSuccessfully
        && !_closed.Task.IsCompleted;

    public async Task<string> CreateOfferAsync(
        CancellationToken cancellationToken = default)
    {
        if (_uiThread is not null)
        {
            return await _offer.Task.WaitAsync(cancellationToken);
        }

        _uiThread = new Thread(RunUiThread)
        {
            IsBackground = true,
            Name = "Sodalis WebRTC transport",
        };
        _uiThread.SetApartmentState(ApartmentState.STA);
        _uiThread.Start();

        return await _offer.Task.WaitAsync(StartupTimeout, cancellationToken);
    }

    public async Task ApplyAnswerAsync(
        string sdp,
        CancellationToken cancellationToken = default)
    {
        var form = await _formReady.Task.WaitAsync(StartupTimeout, cancellationToken);
        await form.ApplyAnswerAsync(sdp, cancellationToken);
    }

    public Task WaitForConnectionAsync(
        CancellationToken cancellationToken = default) =>
        _connected.Task.WaitAsync(StartupTimeout, cancellationToken);

    public async Task AppendInputAudioAsync(
        byte[] pcm16,
        int sampleRate,
        CancellationToken cancellationToken = default)
    {
        var form = await _formReady.Task.WaitAsync(
            StartupTimeout,
            cancellationToken);
        await form.AppendInputAudioAsync(
            pcm16,
            sampleRate,
            cancellationToken);
    }

    public async Task SetOutputMutedAsync(
        bool muted,
        CancellationToken cancellationToken = default)
    {
        var form = await _formReady.Task.WaitAsync(
            StartupTimeout,
            cancellationToken);
        await form.SetOutputMutedAsync(muted, cancellationToken);
    }

    public async Task ConfigureSemanticVadAsync(
        CancellationToken cancellationToken = default)
    {
        var form = await _formReady.Task.WaitAsync(
            StartupTimeout,
            cancellationToken);
        await form.SendControlEventAsync(
            new
            {
                type = "session.update",
                session = new
                {
                    audio = new
                    {
                        input = new
                        {
                            turn_detection = new
                            {
                                type = "semantic_vad",
                                // Let short visual commands finish before realtime
                                // starts a throwaway acknowledgement such as "Hm".
                                eagerness = "low",
                                create_response = true,
                                interrupt_response = true,
                            },
                        },
                    },
                },
            },
            cancellationToken);
    }

    public async Task ConfigureGroundingToolsAsync(
        CancellationToken cancellationToken = default)
    {
        var form = await _formReady.Task.WaitAsync(
            StartupTimeout,
            cancellationToken);
        await form.SendControlEventAsync(
            new
            {
                type = "session.update",
                session = new
                {
                    tools = new object[]
                    {
                        new
                        {
                            type = "function",
                            name = "get_current_game_state",
                            description =
                                "Return a fresh read-only Outer Wilds telemetry "
                                + "snapshot. Call this before answering any question "
                                + "about the traveler's current location, nearby or "
                                + "centered NPC, current target, interaction, dialogue, "
                                + "ship state, tool, signal, probe, danger, or other "
                                + "present-tense game state. Current tool output "
                                + "supersedes all earlier state in the conversation.",
                            parameters = new
                            {
                                type = "object",
                                properties = new { },
                                additionalProperties = false,
                            },
                        },
                    },
                    tool_choice = "auto",
                },
            },
            cancellationToken);
    }

    public async Task SubmitFunctionCallOutputAsync(
        string callId,
        string output,
        CancellationToken cancellationToken = default)
    {
        var form = await _formReady.Task.WaitAsync(
            StartupTimeout,
            cancellationToken);
        await form.SendControlEventAsync(
            new
            {
                type = "conversation.item.create",
                item = new
                {
                    type = "function_call_output",
                    call_id = callId,
                    output,
                },
            },
            cancellationToken);
        await form.SendControlEventAsync(
            new { type = "response.create" },
            cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_uiThread is null)
        {
            return;
        }

        try
        {
            var form = await _formReady.Task.WaitAsync(TimeSpan.FromSeconds(2));
            form.BeginInvoke(form.Close);
        }
        catch
        {
        }

        try
        {
            await _closed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch
        {
        }

        _uiThread = null;
    }

    private void RunUiThread()
    {
        try
        {
            using var form = new HiddenWebRtcForm(
                _offer,
                _connected,
                active => OutputActivityChanged?.Invoke(this, active),
                OnRealtimeControlEvent,
                _log);
            _formReady.TrySetResult(form);
            Application.Run(form);
        }
        catch (Exception exception)
        {
            _offer.TrySetException(exception);
            _connected.TrySetException(exception);
            _formReady.TrySetException(exception);
            _log.Error("The hidden WebRTC transport failed.", exception);
        }
        finally
        {
            _closed.TrySetResult();
        }
    }

    private void OnRealtimeControlEvent(RealtimeControlEventArgs eventArgs)
    {
        RealtimeControlEventReceived?.Invoke(this, eventArgs);
    }

    private static TaskCompletionSource NewCompletionSource() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class HiddenWebRtcForm : Form
    {
        private const string Page = """
            <!doctype html>
            <html>
            <body>
            <script>
            (() => {
              let peer;
              let eventChannel;
              let inputContext;
              let inputDestination;
              let nextInputTime = 0;
              let playbackAudio;
              const send = value => chrome.webview.postMessage(value);
              const queueInputAudio = message => {
                if (!inputContext || !inputDestination || !message.data) return;
                const binary = atob(message.data);
                const samples = binary.length >> 1;
                const buffer = inputContext.createBuffer(
                  1,
                  samples,
                  message.sampleRate || 24000);
                const channel = buffer.getChannelData(0);
                for (let index = 0; index < samples; index++) {
                  const low = binary.charCodeAt(index * 2);
                  const high = binary.charCodeAt(index * 2 + 1);
                  let value = low | (high << 8);
                  if (value >= 32768) value -= 65536;
                  channel[index] = value / 32768;
                }

                const source = inputContext.createBufferSource();
                source.buffer = buffer;
                source.connect(inputDestination);
                const now = inputContext.currentTime;
                if (nextInputTime < now || nextInputTime - now > 0.35) {
                  nextInputTime = now + 0.02;
                }

                source.start(nextInputTime);
                nextInputTime += buffer.duration;
              };
              chrome.webview.addEventListener("message", event => {
                if (event.data?.type === "input-audio") {
                  queueInputAudio(event.data);
                } else if (event.data?.type === "output-muted") {
                  if (playbackAudio) playbackAudio.muted = !!event.data.muted;
                } else if (event.data?.type === "control-event") {
                  if (!eventChannel || eventChannel.readyState !== "open") {
                    send({ type: "control-send-error", message: "Realtime control channel is not open." });
                    return;
                  }
                  eventChannel.send(JSON.stringify(event.data.event));
                }
              });
              window.sodalisSetAnswer = async sdp => {
                try {
                  await peer.setRemoteDescription({ type: "answer", sdp });
                  send({ type: "answer-applied" });
                } catch (error) {
                  send({ type: "error", message: String(error?.stack || error) });
                }
              };

              async function start() {
                try {
                  peer = new RTCPeerConnection();
                  inputContext = new AudioContext();
                  const oscillator = inputContext.createOscillator();
                  const silentGain = inputContext.createGain();
                  inputDestination = inputContext.createMediaStreamDestination();
                  silentGain.gain.value = 0;
                  oscillator.connect(silentGain).connect(inputDestination);
                  oscillator.start();
                  peer.addTrack(
                    inputDestination.stream.getAudioTracks()[0],
                    inputDestination.stream);
                  playbackAudio = document.createElement("audio");
                  playbackAudio.autoplay = true;
                  playbackAudio.muted = true;
                  playbackAudio.style.display = "none";
                  document.body.appendChild(playbackAudio);
                  peer.ontrack = event => {
                    playbackAudio.srcObject = event.streams[0];
                    playbackAudio.play().catch(error =>
                      send({ type: "error", message: "Audio playback: " + error }));
                    const outputContext = new AudioContext();
                    outputContext.resume().catch(() => {});
                    const source = outputContext.createMediaStreamSource(event.streams[0]);
                    const analyser = outputContext.createAnalyser();
                    analyser.fftSize = 512;
                    source.connect(analyser);
                    const samples = new Uint8Array(analyser.fftSize);
                    setInterval(() => {
                      analyser.getByteTimeDomainData(samples);
                      let energy = 0;
                      for (const sample of samples) {
                        const centered = (sample - 128) / 128;
                        energy += centered * centered;
                      }
                      const active = Math.sqrt(energy / samples.length) > 0.012;
                      send({ type: "output-activity-sample", active });
                    }, 100);
                  };
                  peer.onconnectionstatechange = () => {
                    send({ type: "state", state: peer.connectionState });
                  };
                  eventChannel = peer.createDataChannel("oai-events");
                  eventChannel.onopen = () => {
                    send({ type: "control-ready" });
                  };
                  eventChannel.onmessage = event => {
                    try {
                      const message = JSON.parse(event.data);
                      send({ type: "control-event-received", event: message });
                      if (message.type === "error") {
                        send({
                          type: "control-error",
                          eventId: message.error?.event_id || message.event_id || "",
                          message: message.error?.message || message.message || "Realtime control error"
                        });
                      }
                    } catch (error) {
                      send({ type: "error", message: "Control event: " + String(error) });
                    }
                  };
                  const offer = await peer.createOffer();
                  await peer.setLocalDescription(offer);
                  send({ type: "offer", sdp: offer.sdp });
                } catch (error) {
                  send({ type: "error", message: String(error?.stack || error) });
                }
              }
              start();
            })();
            </script>
            </body>
            </html>
            """;

        private readonly TaskCompletionSource<string> _offer;
        private readonly TaskCompletionSource _connected;
        private readonly TaskCompletionSource _controlReady =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Action<bool> _outputActivityChanged;
        private readonly Action<RealtimeControlEventArgs> _controlEventReceived;
        private readonly AppLog _log;
        private readonly OutputActivityStabilizer _outputActivity = new();
        private readonly WebView2 _webView = new() { Dock = DockStyle.Fill };
        public HiddenWebRtcForm(
            TaskCompletionSource<string> offer,
            TaskCompletionSource connected,
            Action<bool> outputActivityChanged,
            Action<RealtimeControlEventArgs> controlEventReceived,
            AppLog log)
        {
            _offer = offer;
            _connected = connected;
            _outputActivityChanged = outputActivityChanged;
            _controlEventReceived = controlEventReceived;
            _log = log;

            Text = "Sodalis Voice Transport";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(2, 2);
            Opacity = 0;
            Controls.Add(_webView);
            Shown += OnShown;
        }

        protected override bool ShowWithoutActivation => true;

        public async Task ApplyAnswerAsync(
            string sdp,
            CancellationToken cancellationToken)
        {
            if (InvokeRequired)
            {
                var completion = new TaskCompletionSource(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                BeginInvoke(
                    async () =>
                    {
                        try
                        {
                            await ApplyAnswerAsync(sdp, cancellationToken);
                            completion.TrySetResult();
                        }
                        catch (Exception exception)
                        {
                            completion.TrySetException(exception);
                        }
                    });
                await completion.Task.WaitAsync(cancellationToken);
                return;
            }

            var encoded = JsonSerializer.Serialize(sdp);
            await _webView.ExecuteScriptAsync(
                $"window.sodalisSetAnswer({encoded});");
        }

        public async Task AppendInputAudioAsync(
            byte[] pcm16,
            int sampleRate,
            CancellationToken cancellationToken)
        {
            if (InvokeRequired)
            {
                var completion = new TaskCompletionSource(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                BeginInvoke(
                    async () =>
                    {
                        try
                        {
                            await AppendInputAudioAsync(
                                pcm16,
                                sampleRate,
                                cancellationToken);
                            completion.TrySetResult();
                        }
                        catch (Exception exception)
                        {
                            completion.TrySetException(exception);
                        }
                    });
                await completion.Task.WaitAsync(cancellationToken);
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var message = JsonSerializer.Serialize(
                new
                {
                    type = "input-audio",
                    data = Convert.ToBase64String(pcm16),
                    sampleRate,
                });
            _webView.CoreWebView2.PostWebMessageAsJson(message);
        }

        public async Task SetOutputMutedAsync(
            bool muted,
            CancellationToken cancellationToken)
        {
            await PostMessageAsync(
                new
                {
                    type = "output-muted",
                    muted,
                },
                cancellationToken);
        }

        public async Task SendControlEventAsync(
            object controlEvent,
            CancellationToken cancellationToken)
        {
            await _controlReady.Task.WaitAsync(
                StartupTimeout,
                cancellationToken);
            await PostMessageAsync(
                new
                {
                    type = "control-event",
                    @event = controlEvent,
                },
                cancellationToken);
        }

        private async Task PostMessageAsync(
            object message,
            CancellationToken cancellationToken)
        {
            if (InvokeRequired)
            {
                var completion = new TaskCompletionSource(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                BeginInvoke(
                    async () =>
                    {
                        try
                        {
                            await PostMessageAsync(message, cancellationToken);
                            completion.TrySetResult();
                        }
                        catch (Exception exception)
                        {
                            completion.TrySetException(exception);
                        }
                    });
                await completion.Task.WaitAsync(cancellationToken);
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            _webView.CoreWebView2.PostWebMessageAsJson(
                JsonSerializer.Serialize(message));
        }

        private async void OnShown(object? sender, EventArgs eventArgs)
        {
            try
            {
                Shown -= OnShown;
                var userData = Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "Sodalis",
                    "webview2");
                var options = new CoreWebView2EnvironmentOptions(
                    "--autoplay-policy=no-user-gesture-required");
                var environment = await CoreWebView2Environment.CreateAsync(
                    userDataFolder: userData,
                    options: options);
                await _webView.EnsureCoreWebView2Async(environment);
                _webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
                _webView.NavigateToString(Page);
            }
            catch (Exception exception)
            {
                _offer.TrySetException(exception);
                _connected.TrySetException(exception);
                _log.Error("Could not initialize the WebRTC webview.", exception);
            }
        }

        private void OnWebMessageReceived(
            object? sender,
            CoreWebView2WebMessageReceivedEventArgs eventArgs)
        {
            try
            {
                using var document = JsonDocument.Parse(eventArgs.WebMessageAsJson);
                var root = document.RootElement;
                var type = root.GetProperty("type").GetString();
                switch (type)
                {
                    case "offer":
                        _offer.TrySetResult(root.GetProperty("sdp").GetString() ?? "");
                        break;
                    case "state":
                        var state = root.GetProperty("state").GetString();
                        _log.Info($"Owned Voice WebRTC state: {state}.");
                        if (state == "connected")
                        {
                            _connected.TrySetResult();
                        }
                        else if (state is "failed" or "closed")
                        {
                            _connected.TrySetException(
                                new InvalidOperationException(
                                    $"WebRTC entered state '{state}'."));
                        }

                        break;
                    case "output-activity-sample":
                        var activityChange = _outputActivity.Observe(
                            root.GetProperty("active").GetBoolean());
                        if (activityChange is not null)
                        {
                            _outputActivityChanged(activityChange.Value);
                        }

                        break;
                    case "control-error":
                        var eventId = root.TryGetProperty("eventId", out var controlEventId)
                            ? controlEventId.GetString()
                            : null;
                        var controlMessage = root.GetProperty("message").GetString()
                            ?? "Unknown realtime control error.";
                        _log.Warning(
                            $"Owned Voice realtime control error"
                            + $"{(string.IsNullOrWhiteSpace(eventId) ? "" : $" ({eventId})")}: "
                            + controlMessage);
                        break;
                    case "control-ready":
                        _controlReady.TrySetResult();
                        break;
                    case "control-event-received":
                        if (root.TryGetProperty("event", out var controlEvent)
                            && controlEvent.TryGetProperty(
                                "type",
                                out var controlType))
                        {
                            _controlEventReceived(
                                new RealtimeControlEventArgs(
                                    controlType.GetString() ?? "",
                                    controlEvent.Clone()));
                        }

                        break;
                    case "control-send-error":
                        _log.Warning(
                            "Owned Voice realtime control send failed: "
                            + (root.TryGetProperty("message", out var sendError)
                                ? sendError.GetString()
                                : "unknown error"));
                        break;
                    case "error":
                        var message = root.GetProperty("message").GetString()
                            ?? "Unknown WebRTC error.";
                        var exception = new InvalidOperationException(message);
                        _offer.TrySetException(exception);
                        _connected.TrySetException(exception);
                        _log.Warning($"Owned Voice WebRTC error: {message}");
                        break;
                }
            }
            catch (Exception exception)
            {
                _log.Error("Could not process a WebRTC webview message.", exception);
            }
        }
    }
}

public sealed record RealtimeControlEventArgs(
    string Type,
    JsonElement Payload);
