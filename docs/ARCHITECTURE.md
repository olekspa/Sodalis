# Architecture

## Objective telemetry and visual evidence

The installed OWML mod samples read-only game state at 4 Hz and publishes
versioned snapshot/event envelopes over a loopback-only WebSocket. An atomic
JSON state file is the reconnect fallback. `OuterWildsTelemetryClient` retains
only the newest snapshot and a bounded recent-event queue.

Owned Voice receives telemetry in its initial developer context, at traveler
speech onset, when an important event arrives, and in every quiet-floor-aware
proactive turn. This keeps ordinary conversation on the low-latency realtime
path while allowing Mica to react to objective game state without image latency.
Telemetry is authoritative only while fresh and only for its defined fields.
One fresh high-detail screenshot is captured solely when the traveler uses the
exact word `investigate`.

```mermaid
flowchart LR
    OW["Visible Outer Wilds window"] --> CAP["On-demand Desktop BitBlt<br/>investigate or tray diagnostic"]
    CAP --> RING["Private JPEG ring buffer"]
    RING --> TRAY["Tray coordinator"]
    TRAY <-->|"current-user named pipe"| MCP["stdio MCP process"]
    LORE["Lore corpus + expedition memory"] --> MCP
    PLUGIN["Personal Sodalis plugin<br/>Mica skill + MCP registration"] --> MCP
    TRAY --> OWNED["Sodalis-owned Codex thread<br/>app-server + WebRTC"]
    MCP -->|"start_expedition"| LAUNCH["Game restore/launch + foreground<br/>owned Voice coordinator"]
    LAUNCH --> TRAY
    LAUNCH --> OW
    LAUNCH --> OWNED
    RING --> OWNED
    DIRECTOR["Mica character director<br/>rotating per-turn anchor"] --> OWNED
    OWNED --> EVAL["Single-turn evaluator + six-turn continuity tracker"]
    EVAL -->|"adaptive correction"| DIRECTOR
    EVAL --> METRICS["Privacy-safe session acceptance metrics"]
```

`Sodalis.exe tray` is a single-instance WinForms tray application. It owns the telemetry receiver and Voice runtime; the capture coordinator runs only on demand for one `investigate` frame or a tray diagnostic capture. A current-user named pipe exposes lifecycle and status operations.

`Sodalis.exe mcp` is a lifecycle-bound stdio server launched by Codex. It never emits diagnostics to stdout. The official MCP C# SDK maps mixed text and image results into Codex's dynamic tool path.

The repository plugin at `plugins/sodalis` supplies the explicit
`$sodalis-expedition` skill. Its bundled PowerShell launcher resolves the
per-user installed `Sodalis.exe mcp` path without machine-specific configuration.
Active expeditions may launch the tray on demand. No path creates a Startup
entry, Run key, service, or scheduled task.

`start_expedition` is the normal text-task entry point for complete startup, with “start the expedition” as the canonical invocation phrase. It ensures the tray pipe exists, launches through the configured OWML loader, restores and foregrounds the window, starts and validates telemetry, awaits active-profile synchronization and any legacy-data migration, and only then starts Sodalis-owned Voice. Concurrent requests converge through lifecycle gates, so repeated launch requests are idempotent. The only intended manual step is clicking Resume Expedition in the game menu.

`stop_expedition` is the paired complete-shutdown entry point. The exact “stop expedition” phrase authorizes it to stop owned Voice and expedition audio, request a normal Outer Wilds window close, force-close the game only after a bounded timeout, and ask the WinForms message loop to dispose capture, pipe, audio, and tray resources after the MCP response is delivered. The plugin’s lightweight MCP process is intentionally not part of expedition runtime shutdown, allowing a later start command from the same task.

## Proactive owned Voice

`SodalisOwnedVoiceService` launches the installed official `codex.exe app-server --stdio`, enables the thread-scoped `realtime_conversation` feature, and starts a repository-rooted realtime Voice thread. A hidden local WebView2 control negotiates the documented WebRTC transport under the user's existing Codex login.

A continuously available outbound audio track creates the required bidirectional SDP. Physical microphone PCM is monitored locally and scheduled into that WebRTC input track; it is not sent through the V3-incompatible `input_audio.append` event. WebRTC output-level analysis keeps the visual timer deferred while Mica speaks.

Startup and heartbeat `turn/start` inputs contain text context only: fresh telemetry, bounded expedition history, focused private DLC guidance, and recent radio context. Realtime startup context is disabled so it cannot emit an unsolicited duplicate welcome; one grounded startup turn owns the greeting. That greeting prioritizes the newest confirmed journal moments and newest open threads, rotates its story shape, and keeps only three short profile-local opening keys to avoid repetitive openings. A realtime reconnection uses a separate short recovery profile and does not replay the expedition welcome. “Look at this,” “can you see this?”, location questions, target questions, and feed questions stay in realtime and do not produce `localImage`. Only `investigate` captures a fresh frame and creates a high-detail `localImage` turn. The app captures the completed Codex `agentMessage` and delivers it with `thread/realtime/appendSpeech`. The path uses no API key and creates no separate API billing.

`investigate` is the only screenshot command and the privileged grounded path. Partial transcript detection immediately mutes and suppresses realtime output before the final ASR transcript arrives, reserves `VoiceFloorOwner.Investigation`, and preempts automatic work. A debounced exact-word provisional transcript starts filler before unrelated realtime speech can claim the playback queue; each completed filler beat immediately re-mutes output so any queued realtime continuation drains silently. Filler exclusively owns the audible floor until the grounded answer is ready, then yields directly to that answer. Once accepted, the request freezes a fresh high-detail frame and combines it with capture-aligned telemetry, recent radio context, confirmed progress, open journal threads, and at most five focused lore/wiki/walkthrough excerpts selected from the exact location, transcript, and current objective. Retrieval is DLC-only on the Stranger or in the simulation, base-game-only at a recognized ordinary location, and mixed when location is ambiguous. The complete private corpus is not injected into the thread or turn. The floor and input protection are released only after the final grounded answer finishes or the request terminates. Lifecycle telemetry records prompt characters, image dimensions and bytes, `turn/start` acknowledgement, first response delta, final response latency, filler priority/remute events, and final output words without storing prompt or response text.

Every proactive telemetry and investigation turn carries a compact Mica character refresh in addition to repository instructions: lively Hearthian identity, grounded initiative, natural humor, concise useful speech, directly relevant lore or physics, and the ban on process narration such as “checking.” Light clever flirtation is optional and never treated as a quota.

## Personality control loop

Personality is enforced as a layered control system rather than one enormous prompt:

1. `AGENTS.md` defines the durable repository-wide role, lore behavior, spoiler boundaries, memory contract, and expedition style.
2. The installed plugin skill provides the same essential behavior when stock Voice starts outside a reliably attached repository task.
3. The owned thread uses Codex personality `none`, high model verbosity, an 8 KB project-document allowance, and compact developer instructions. Disabling the generic friendly personality avoids competition from a customer-service voice.
4. Realtime starts with a short labeled prompt plus a V3 developer-role initial item. The structure follows current OpenAI Realtime guidance: explicit role, tone, verbosity, preambles, tools, and long-context behavior.
5. `MicaCharacterDirector` creates a new developer-role anchor after every completed assistant utterance. `thread/realtime/appendText` adds that item without requesting another spoken response.
6. The director rotates vocal texture, scene-specific joke target, relationship beat, and optional earned expletive. Rotation prevents a strong rule from becoming one repeated catchphrase.
7. `MicaResponseEvaluator` inspects completed assistant transcripts. It scores service narration, spoken performance labels, expressive texture, distinct world/physics substance, causal reasoning, social presence, question-dominated passivity, brevity, and reaction excess.
8. `MicaConversationQualityTracker` retains six compact in-memory fingerprints. It detects repeated openings and vocalizations, three consecutive question endings or short replies, and expletives appearing in at least three of four turns. The next developer anchor includes the targeted repair.
9. `MicaSessionQualityMetrics` measures information density from concise replies as well as long ones. It aggregates acceptance counts without storing complete response transcripts.
10. Codex-generated visual responses pass through `MicaSpeechGuard` before `appendSpeech`, mechanically removing forbidden process filler, spoken stage labels, and any opening vocalization already used in the recent four-turn window.
11. `OwnedVoiceSessionTelemetry` writes a bounded privacy-safe JSON summary with latency percentiles, proactive starts/completions/preemptions, duplicate suppression, capture failures, quality counts, and delivered-frame references—never response or traveler text.

At realtime startup and traveler speech onset, the client also injects a bounded private guidance packet containing recent profile-confirmed progress, open investigative threads, up to four deep current-location lore/walkthrough excerpts, and one additional objective excerpt selected from target, interaction, tools, and important events. Exact-location excerpts come from an in-memory cache and identical packets are suppressed for five minutes, so district changes refresh Mica's private awareness without adding network retrieval. The active profile may be new, mid-game, or substantially complete; synchronized ship-log facts and confirmed shared history determine its disclosure floor. Mica uses canonical solutions and optional secrets privately, then speaks only one spoiler-safe observation, theory question, or discriminating experiment.

Routine model-facing telemetry deliberately omits ship distance/location, cockpit entry and exit, seating state, landing mode, generic damage, damaged components, ship oxygen/fuel, routine water contact, and moderate player health changes. A named autopilot destination remains useful intent. Only unequivocal hazards such as destroyed ship, hull breach, reactor critical, suffocation, critically low oxygen/health, or a large damage event reach Mica, preventing routine movement and piloting from displacing the active investigation.

This loop improves adherence but does not make probabilistic speech generation mathematically deterministic. The tray exposes refresh counts, response size, the latest issue, and aggregate session metrics so live sessions can be measured instead of judged from memory.

## Expedition memory

`expedition-progress.json` is the compact idempotent snapshot of confirmed discoveries and relationship preferences. `expedition-journal.jsonl` is an append-only ledger for theories, questions, experiments, routes, next steps, jokes, emotional moments, and recaps. `startup-greeting-history.json` stores only a sequence and up to three short opening keys. All three live below the opaque active-profile directory. `expedition_progress` combines progress and journal state into a bounded startup briefing; profile synchronization is a required startup barrier so the unresolved placeholder cannot race the greeting.

## Capture and privacy

The default desktop BitBlt backend is dormant during ordinary telemetry-first play. An accepted `investigate` request captures the visible desktop rectangle cropped to the game window. It does not display a capture indicator and does not use `PrintWindow`, but it cannot capture a minimized or obscured game correctly. Investigation frames that reach Voice are retained separately for up to six hours or 32 deliveries.

`Windows.Graphics.Capture` remains opt-in. Because Sodalis is unpackaged, Windows may display a colored capture border and the backend is not the default.

Frames and microphone data remain local until explicitly sent as Codex context. Microphone PCM is never persisted.
