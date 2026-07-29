# Architecture

## Objective telemetry and visual evidence

The installed OWML mod samples read-only game state at 4 Hz and publishes
versioned snapshot/event envelopes over a loopback-only WebSocket. An atomic
JSON state file is the reconnect fallback. `OuterWildsTelemetryClient` retains
only the newest snapshot and a bounded recent-event queue.

Owned Voice receives telemetry in its initial developer context, at traveler
speech onset, when an important event arrives, and in every quiet-floor-aware
proactive turn. This keeps ordinary conversation on the low-latency realtime
path while allowing Sol to react to objective game state without image latency.
Telemetry is authoritative only while fresh and only for its defined fields.
One fresh high-detail screenshot is captured solely when the traveler uses the
exact word `investigate`.

```mermaid
flowchart LR
    OW["Visible Outer Wilds window"] --> CAP["Border-free Desktop BitBlt<br/>4K source retained"]
    CAP --> ANALYZE["Local 32 x 18 scene analyzer<br/>one sample per 5 seconds"]
    ANALYZE --> RING["Private JPEG ring buffer"]
    RING --> TRAY["Tray coordinator"]
    TRAY <-->|"current-user named pipe"| MCP["stdio MCP process"]
    LORE["Lore corpus + expedition memory"] --> MCP
    PLUGIN["Personal Sodalis plugin<br/>Sol skill + MCP registration"] --> MCP
    PLUGIN --> NATIVE["Stock Codex Voice task"]
    MCP --> NATIVE
    TRAY --> PULSE["VB-CABLE private wake cue"]
    PULSE --> NATIVE
    TRAY --> OWNED["Sodalis-owned Codex thread<br/>app-server + WebRTC"]
    MCP -->|"start_expedition"| LAUNCH["Game restore/launch + foreground<br/>owned Voice coordinator"]
    LAUNCH --> TRAY
    LAUNCH --> OW
    LAUNCH --> OWNED
    RING --> OWNED
    DIRECTOR["Sol character director<br/>rotating per-turn anchor"] --> OWNED
    OWNED --> EVAL["Single-turn evaluator + six-turn continuity tracker"]
    EVAL -->|"adaptive correction"| DIRECTOR
    EVAL --> METRICS["Privacy-safe session acceptance metrics"]
```

`Sodalis.exe tray` is a single-instance WinForms tray application. In the current telemetry-first configuration it does not start the passive screenshot watcher, visual hotkey, or native screenshot pulse. It owns the telemetry receiver and Voice runtime; the capture coordinator remains available on demand for one `investigate` frame and for explicit diagnostics. A current-user named pipe exposes lifecycle and diagnostic operations.

`Sodalis.exe mcp` is a lifecycle-bound stdio server launched by Codex. It never emits diagnostics to stdout. The official MCP C# SDK maps mixed text and image results into Codex's dynamic tool path.

The repository plugin at `plugins/sodalis` supplies the explicit
`$sodalis-expedition` skill. Its bundled PowerShell launcher resolves the
per-user installed `Sodalis.exe mcp` path without machine-specific configuration.
Active expeditions may launch the tray on demand. No path creates a Startup
entry, Run key, service, or scheduled task.

`start_expedition` is the normal text-task entry point for complete startup, with “start the expedition” as the canonical invocation phrase. It ensures the tray pipe exists, launches through the configured OWML loader, restores and foregrounds the window, starts and validates telemetry, disables the VB-CABLE compatibility bridge, starts Sodalis-owned Voice, and restores persistent context before Sol’s telemetry-grounded greeting begins. Concurrent requests converge through lifecycle gates, so repeated launch requests are idempotent. The only intended manual step is clicking Resume Expedition in the game menu.

`stop_expedition` is the paired complete-shutdown entry point. The exact “stop expedition” phrase authorizes it to stop owned Voice and native expedition audio, request a normal Outer Wilds window close, force-close the game only after a bounded timeout, and ask the WinForms message loop to dispose capture, pipe, audio, and tray resources after the MCP response is delivered. The plugin’s lightweight MCP process is intentionally not part of expedition runtime shutdown, allowing a later start command from the same task.

## Proactive owned Voice

`SodalisOwnedVoiceService` launches the installed official `codex.exe app-server --stdio`, enables the thread-scoped `realtime_conversation` feature, and starts a repository-rooted realtime Voice thread. A hidden local WebView2 control negotiates the documented WebRTC transport under the user's existing Codex login.

A continuously available outbound audio track creates the required bidirectional SDP. Physical microphone PCM is monitored locally and scheduled into that WebRTC input track; it is not sent through the V3-incompatible `input_audio.append` event. WebRTC output-level analysis keeps the visual timer deferred while Sol speaks.

Startup and heartbeat `turn/start` inputs contain text context only: fresh telemetry, bounded expedition history, focused private DLC guidance, and recent radio context. “Look at this,” “can you see this?”, location questions, target questions, and feed questions stay in realtime and do not produce `localImage`. Only `investigate` captures a fresh frame and creates a high-detail `localImage` turn. The app captures the completed Codex `agentMessage` and delivers it with `thread/realtime/appendSpeech`. The path uses no API key and creates no separate API billing.

`investigate` is the only screenshot command and the privileged long-form path. Partial transcript detection provisionally mutes and suppresses realtime output before the final ASR transcript arrives, reserves `VoiceFloorOwner.Investigation`, and preempts automatic work. Once accepted, the request freezes a fresh high-detail frame and combines it with capture-aligned telemetry, recent radio context, confirmed progress, open journal threads, focused DLC lore/wiki/walkthrough excerpts, and the complete private corpus. Filler speech retains the investigation floor between beats; the floor and input protection are released only after the final grounded answer finishes or the request terminates.

Every proactive telemetry and investigation turn carries a compact Sol character refresh in addition to repository instructions: lively Hearthian identity, grounded initiative, natural humor, concise useful speech, directly relevant lore or physics, and the ban on process narration such as “checking.” Light clever flirtation is optional and never treated as a quota.

## Personality control loop

Personality is enforced as a layered control system rather than one enormous prompt:

1. `AGENTS.md` defines the durable repository-wide role, lore behavior, spoiler boundaries, memory contract, and expedition style.
2. The installed plugin skill provides the same essential behavior when stock Voice starts outside a reliably attached repository task.
3. The owned thread uses Codex personality `none`, high model verbosity, a 64 KB project-document allowance, and compact developer instructions. Disabling the generic friendly personality avoids competition from a customer-service voice.
4. Realtime starts with a short labeled prompt plus a V3 developer-role initial item. The structure follows current OpenAI Realtime guidance: explicit role, tone, verbosity, preambles, tools, and long-context behavior.
5. `SolCharacterDirector` creates a new developer-role anchor after every completed assistant utterance. `thread/realtime/appendText` adds that item without requesting another spoken response.
6. The director rotates vocal texture, scene-specific joke target, relationship beat, and optional earned expletive. Rotation prevents a strong rule from becoming one repeated catchphrase.
7. `SolResponseEvaluator` inspects completed assistant transcripts. It scores service narration, spoken performance labels, expressive texture, distinct world/physics substance, causal reasoning, social presence, question-dominated passivity, brevity, and reaction excess.
8. `SolConversationQualityTracker` retains six compact in-memory fingerprints. It detects repeated openings and vocalizations, three consecutive question endings or short replies, and expletives appearing in at least three of four turns. The next developer anchor includes the targeted repair.
9. `SolSessionQualityMetrics` measures information density from concise replies as well as long ones. It aggregates acceptance counts without storing complete response transcripts.
10. Codex-generated visual responses pass through `SolSpeechGuard` before `appendSpeech`, mechanically removing forbidden process filler, spoken stage labels, and any opening vocalization already used in the recent four-turn window.
11. `OwnedVoiceSessionTelemetry` writes a bounded privacy-safe JSON summary with latency percentiles, proactive starts/completions/preemptions, duplicate suppression, capture failures, quality counts, and delivered-frame references—never response or traveler text.

At realtime startup and traveler speech onset, the client also injects a bounded private guidance packet containing recent confirmed DLC progress, open investigative threads, up to four deep current-location lore/walkthrough excerpts, and one additional objective excerpt selected from target, interaction, tools, and important events. Exact-location excerpts come from an in-memory cache and identical packets are suppressed for five minutes, so district changes refresh Sol's private awareness without adding network retrieval. Sol uses canonical solutions and optional secrets privately, then speaks only one spoiler-safe observation, theory question, or discriminating experiment.

Routine model-facing telemetry deliberately omits ship distance, destination/location, nominal status, oxygen, and fuel. Only actionable ship alerts such as damage, a hull breach, a critical reactor, active autopilot, or landing mode remain, preventing on-foot DLC conversation from fixating on an irrelevant ship.

This loop improves adherence but does not make probabilistic speech generation mathematically deterministic. The tray exposes refresh counts, response size, the latest issue, and aggregate session metrics so live sessions can be measured instead of judged from memory.

## Stock Voice compatibility

`NativeVoicePulseService` is a legacy compatibility path. It is disabled whenever telemetry-first mode is enabled, along with passive screenshot sampling and the visual hotkey. Installations that explicitly disable telemetry may still use its VB-CABLE screenshot wake behavior.

The cue creates a normal native Voice input turn. The Sodalis skill recognizes it, calls `look_at_game` silently, and resumes in character. Physical-microphone peaks and Codex/ChatGPT render-session peaks reset the timer, preventing the cue from interrupting either speaker. Each cue also includes a newly rotated character texture, giving the native session a recurring personality refresh even though Sodalis cannot append a developer-role item to the desktop-owned conversation.

Typed messages in stock Voice are internally forwarded to `thread/realtime/appendText`, but the desktop owns that app-server over private stdio. No supported cross-process API exposes the active session to the tray, and separate app-server instances do not provide live co-presence. Sodalis therefore does not inject keystrokes, automate the composer, manipulate local databases, or attach to private desktop pipes.

## MCP visual events and memory

`await_visual_event` is a long-running cancellable tool call. Only one wait may be active; queued stale events are discarded and the bounded channel drops intermediate frames. A stable high-confidence change completes early, otherwise it supplies a fresh frame after 4–9 seconds. This remains useful within ordinary Codex turns but cannot independently force stock Voice to begin a new spoken turn.

`expedition-progress.json` is the compact idempotent snapshot of confirmed discoveries and relationship preferences. `expedition-journal.jsonl` is an append-only ledger for theories, questions, experiments, routes, next steps, jokes, emotional moments, and recaps. `expedition_progress` combines these into one bounded startup briefing.

## Capture and privacy

The default desktop BitBlt backend is dormant during ordinary telemetry-first play. An accepted `investigate` request captures the visible desktop rectangle cropped to the game window. It does not display a capture indicator and does not use `PrintWindow`, but it cannot capture a minimized or obscured game correctly. Investigation frames that reach Voice are retained separately for up to six hours or 32 deliveries.

`Windows.Graphics.Capture` remains opt-in. Because Sodalis is unpackaged, Windows may display a colored capture border and the backend is not the default.

Frames and microphone data remain local until explicitly sent as Codex context. Microphone PCM is never persisted. The two Voice bridges are mutually exclusive and manually started.
