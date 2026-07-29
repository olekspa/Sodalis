# Sodalis

> **Development beta:** Sodalis is not yet a stable release. Initial public
> packages are unsigned and may trigger Windows SmartScreen. Verify the
> published SHA-256 checksum before running an installer.

## Install through the ChatGPT Windows app

Give the repository URL to a local Codex task in the ChatGPT Windows app and
ask it to follow [INSTALL_WITH_CHATGPT.md](INSTALL_WITH_CHATGPT.md). That
agent-focused runbook covers release selection, checksum verification, the
interactive setup wizard, explicit plugin consent, restart/new-task behavior,
tool verification, natural-language controls, and repair steps.
An ordinary web/mobile chat without local computer access cannot perform the
installation.

Minimal prompt:

> Install Sodalis from https://github.com/olekspa/Sodalis. Read
> INSTALL_WITH_CHATGPT.md completely and follow it. Verify the release checksum,
> ask before running the installer or changing plugins, and do not request an
> API key.

Sodalis is a Windows companion for playing **Outer Wilds** with Sol in Codex Voice. Its OWML telemetry mod supplies precise objective game state for realtime conversation and proactive reactions. A fresh screenshot is used only when the traveler says the exact word **“investigate”**, providing visual appearance and uninstrumented details for that one deep turn.

- a fully proactive Sodalis-owned Codex Voice session; and
- a VB-CABLE compatibility bridge for the stock Codex Voice button.

Frames stay in a small local ring buffer. They leave the machine only when supplied to Codex as visual context.

## What is implemented

- Border-free visible-desktop capture cropped to the Outer Wilds window.
- A read-only OWML telemetry mod for scene, loop, location, player, ship,
  tool, stable look-target, dialogue, probe, signal, and discovery state.
- Loopback WebSocket snapshots/events with an atomic local JSON fallback.
- Fresh telemetry injected into ordinary realtime turns at speech start and
  important events, without routing every utterance through image analysis.
- Optional Windows Graphics Capture for systems where its colored border is acceptable.
- One passive sample every five seconds, 45-second baseline selection, stability and black-frame filtering, duplicate suppression, and a 30-second scene-change cooldown.
- Selected frames with a configurable long edge (2048 pixels by default) and a tiny downsampled fingerprint for scene analysis.
- A tray process with pause/resume, status, capture-now, Voice-mode, frame-folder, and exit controls.
- `Ctrl+Shift+F9` as the manual visual-event hotkey.
- A current-user named-pipe bridge between the tray and Codex-launched MCP process.
- Multimodal visual tools retained for investigation and diagnostics; owned Voice does not use them for ordinary phrases or heartbeats.
- Spoiler-aware lore retrieval, durable discovery tracking, expedition journaling, and traveler/relationship memory.
- Extensive Sol characterization in [AGENTS.md](AGENTS.md) and the personal `sodalis` plugin.
- A Sodalis-owned Codex Voice mode that uses the installed Codex app-server and WebRTC under the existing ChatGPT/Codex login. It needs no API key, answers ordinary conversation directly through realtime Voice, injects fresh telemetry at speech and important events, runs telemetry-only proactive turns on its quiet cadence, and reserves `localImage` for `investigate`.
- A stock-Voice compatibility mode that relays the physical microphone through VB-CABLE and injects a private wake/personality cue only while both speakers are quiet.
- Microphone and Voice-output activity detection plus a conversation-aware 1.5–3 second quiet floor so proactive turns back off during rapid dialogue without becoming sluggish during quiet exploration.
- A restrained personality director for owned Voice. It disables the generic Codex personality, refreshes Sol after detected drift or every eighth completed reply, and rotates optional vocal color, humor target, social warmth, and earned expletives without turning them into quotas.
- Adaptive personality evaluation. Service-assistant language, spoken stage directions, overlong replies, excessive romantic flirting, generic fact-light monologues, question-dominated passivity, repeated openings or vocal tics, and reflexive expletives produce a targeted correction for the next turn. Concise replies are explicitly accepted. Tray status exposes the quality score and latest measurements.
- A final speech guard that removes forbidden process narration and spoken stage labels, and suppresses recently repeated vocal openings, before Codex-generated visual responses are handed to the realtime speaker.

## Build and start

Requirements: Windows 10 version 2004 or newer, PowerShell, and the installed .NET 9 SDK.

```powershell
git clone https://github.com/olekspa/Sodalis.git
Set-Location Sodalis
.\scripts\build.ps1
.\scripts\start-tray.ps1
```

The telemetry setup, protocol, and deployment runbook is in
[docs/TELEMETRY.md](docs/TELEMETRY.md). `start_expedition` launches through
OWML whenever telemetry is enabled.

The tray never starts at Windows login. Launch it from the Desktop shortcut, the PowerShell helper, an explicitly active expedition's `start_visual_companion` tool, or tell Codex **“Start the expedition”** to invoke the complete `start_expedition` launcher.

Tell Codex **“Stop expedition”** to end owned Voice and expedition audio, close Outer Wilds, stop visual capture, and exit the tray. This exact phrase authorizes the complete shutdown without a second confirmation. The lightweight plugin MCP process remains available for a later start command.

## Choose a Voice path

### Preferred: proactive Sodalis-owned Voice

This path gives Sodalis direct ownership of the Voice session, live telemetry context, proactive telemetry turns, and investigation-only image turns. It uses Codex's app-server WebRTC transport with the existing Codex account. It does not use `OPENAI_API_KEY` and does not create separate API billing.

1. From an ordinary Codex text task with the refreshed Sodalis plugin, say **“Start the expedition.”** The tool starts the tray, launches or restores Outer Wilds, foregrounds it, establishes the camera feed and persistent context, and connects owned Voice.
2. Alternatively, launch Outer Wilds and right-click the tray icon, then select **Start Sodalis-owned Voice**. The same launcher now restores a minimized game automatically.
3. Once the stack and first fresh frame are ready, Sol greets you warmly and gently. At the game menu, your only intended manual step is clicking **Resume Expedition**.
4. Ordinary conversation stays on the low-latency realtime path. “Look at this,” “can you see this?”, “what is that?”, “where am I?”, target questions, and feed questions are ordinary realtime phrases answered from fresh telemetry and shared context; they do not capture screenshots. A randomized 15–30 second telemetry heartbeat waits for the conversational floor, then gives Sol a telemetry-only opportunity to react to meaningful location, target, movement, interaction, danger, tool, ship, signal, probe, dialogue, discovery, loop, or world-event changes. It may remain silent when nothing useful changed. The exact word **“investigate”** is the sole screenshot trigger and activates one high-detail 100–150 word examination. No synonym or other visual phrase activates it.
5. Use **Push telemetry turn to owned Voice now** in the tray when testing cadence and proactive personality.

The owned session uses Windows' default playback device. Its microphone is selected by `nativeVoicePhysicalMicrophoneContains` in [config/sodalis.settings.json](config/sodalis.settings.json).

The realtime thread deliberately uses Codex personality `none`, `model_verbosity=low`, and V3 developer-role initial items. The isolated visual thread uses the configured fast grounded model and an 8 KB project-document allowance while retaining the private visual-lore context. Repository instructions remain the broad expedition contract; the compact realtime prompt and periodic or corrective developer refresh contain the behavior that must survive long conversations.

### Legacy compatibility: stock Codex Voice button

This screenshot-pulse path is disabled while telemetry-first mode is enabled. It remains in the codebase only for installations that explicitly disable telemetry and choose the native Codex Voice overlay.

1. Install the personal `sodalis` plugin from the Codex plugin screen.
2. Start a new empty task in Voice. Existing tasks do not reload newly installed skills or MCP servers.
3. Select **CABLE Output (VB-Audio Virtual Cable)** as the Voice microphone. Sodalis relays the configured physical microphone into that endpoint.
4. In the tray, select **Start native Voice pulse**.
5. Say, “Use the Sodalis expedition skill and begin our expedition with Sol.” If text input is available, `$sodalis-expedition` is the unambiguous activation form.
6. Start Outer Wilds in borderless windowed mode.
7. Ask “Can you see this?”, say “Look at this,” or press `Ctrl+Shift+F9`.

When telemetry is disabled, the legacy path can capture a frame and privately inject a short character-refresh cue into the virtual microphone. The current telemetry-first configuration does not start this pulse, register its hotkey, or run the passive screenshot watcher.

Each private cue rotates the requested vocal texture. Native Voice therefore gets compact reminders to remain observant, concise, proactive, naturally playful, and visually grounded. Laughter and scene-specific humor are encouraged when earned; lore stays relevant, and light clever flirtation remains an occasional accent rather than a recurring requirement.

The remaining native limitation is deliberate: an MCP server cannot append a brand-new turn to a desktop-owned Voice session. The Voice composer itself uses `thread/realtime/appendText`, so manually typing works, but the desktop exposes no supported cross-process handle for Sodalis to call that method on its private app-server. Background keyboard and UI automation are omitted because they can steal game focus.

Use `/mcp` in a stock Voice task to confirm that `sodalis` and its eleven tools are connected. If the current build offers a voice named `sol`, it is a fitting option, but any built-in voice works.

The distributable plugin source is in `plugins/sodalis`. The installer can add
`olekspa/Sodalis` as a Codex marketplace and enable the plugin only with
explicit consent. Restart Codex Desktop afterward. Its skill is explicit-only
so ordinary Codex tasks do not become Sol expeditions.

## Tool behavior

- `look_at_game` and `await_visual_event` remain diagnostic/legacy tools. Sodalis-owned Voice rejects this second visual path while its runtime is active.
- The owned runtime captures one fresh high-detail frame only for a traveler utterance containing `investigate`.
- `visual_status` reports game-window and capture health.
- `start_visual_companion` starts the tray for an active expedition without creating Windows autostart.
- `start_expedition` idempotently starts the tray and telemetry receiver, launches or restores Outer Wilds through OWML when telemetry is enabled, waits briefly for a fresh objective-state snapshot, foregrounds the window, establishes vision and continuity, and starts Sodalis-owned Voice from the canonical **“start the expedition”** text request. It refuses to silently launch an unmodded session when the configured OWML loader is missing.
- `stop_expedition` idempotently ends Voice and audio, closes Outer Wilds and the exact configured OWML launcher with bounded force-close fallbacks, stops capture and telemetry, returns a complete shutdown result, and then exits the tray from the canonical **“stop expedition”** text request.
- `consult_expedition_notes` retrieves small private excerpts from `outer_wilds_complete_lore_and_walkthrough.txt`.
- Lore help is permanently capped at observation-level nudges for unresolved content. Confirmed discoveries, prior conversation, expedition journal history, shown ship-log facts, and traveler memories remain freely discussable so Sol’s shared knowledge advances across expeditions.
- `record_discovery` writes only confirmed discoveries.
- `record_expedition_moment` appends meaningful theories, questions, experiments, routes, next steps, jokes, reflections, and recaps.
- `remember_traveler_detail` stores concise preferences, names, running jokes, favorite discoveries, and shared moments.
- `expedition_progress` injects confirmed discoveries, relationship memory, recent journal history, and unresolved threads at startup.

The owned route uses telemetry for startup, ordinary conversation, and proactive cadence turns. It creates a direct Codex image turn only for `investigate`. The legacy stock route and its VB-CABLE screenshot wake cue require telemetry to be disabled. Neither route automates the Codex UI.

## Runtime data and privacy

Runtime data is stored under:

```text
%LOCALAPPDATA%\Sodalis\
  frames\
  logs\
  profiles\
    <opaque-profile-key>\
      delivered-frames\
      session-summaries\
      expedition-progress.json
      expedition-journal.jsonl
%LOCALAPPDATA%\OuterWildsTelemetry\
  current-state.json
  current-progress.json
  events.jsonl
```

The ordinary ring buffer defaults to eight JPEGs, a 2048-pixel maximum long edge, a center crop covering 56% of the width and 78% of the height, and a 90-minute TTL. The crop removes the suit HUD from both scene comparison and model input. Visual frames actually handed to Voice are copied into a separate 32-frame, six-hour diagnostic buffer with transcript-free metadata. Completed sessions also write a bounded aggregate JSON summary containing turn counts, latency percentiles, proactive completion and cancellation counts, style corrections, duplicate suppression, capture failures, and delivered-frame references.

The default `desktop` backend does not create Windows' yellow capture indicator, but the game must remain visible and unobscured. The optional `windows-graphics-capture` backend may display a colored Windows outline because this is an unpackaged executable.

Microphone PCM exists only in memory while one of the two explicitly selected Voice modes is active. Sodalis never stores microphone audio or complete Voice transcripts. Personality telemetry and session summaries retain aggregate counts and may expose a short normalized opening key when diagnosing repetition; they do not retain the response body or traveler utterances. Sodalis does not control Outer Wilds, automate the Codex interface, inspect or edit Codex conversation databases, or register Windows-login autostart. VB-CABLE compatibility is disabled by default and must be explicitly enabled; starting Sodalis-owned Voice stops that relay so the two bridges cannot compete.

## Install a release

Download `Sodalis-Setup-<version>.exe` and `SHA256SUMS.txt` from the matching
GitHub prerelease. Verify the checksum, run the installer, and complete the
first-run wizard. It searches OWML, Steam app 753640, and Epic manifests, with
file pickers as a fallback. Upgrades and uninstall preserve
`%LOCALAPPDATA%\Sodalis` by default.

The optional update check only notifies you. It opens the approved GitHub
installer URL after confirmation and never installs silently. Set
`updateCheckEnabled` to `false` in the per-user settings to opt out.

Game progress is read from the loaded Outer Wilds profile without modifying the
save. Existing ship-log facts, signals, and frequencies synchronize immediately.
Manual discoveries, journal entries, and relationship memories remain additive
within the active profile only. The tray can reset one profile's companion data
with confirmation while retaining a timestamped backup and leaving the game
save untouched.

## Verification

```powershell
.\scripts\verify.ps1
```

The automated suite validates scene analysis, lore search, progress persistence, native capture against a real test window, MCP stdio discovery, character-prompt structure, expressive variation, service-preamble removal, single-turn substance, multi-turn repetition, question-ending habits, expletive balance, and adaptive personality-drift detection.

Gameplay acceptance:

1. Start the tray and verify telemetry connects; the passive screenshot watcher should report disabled.
2. For the preferred path, select **Start Sodalis-owned Voice** and confirm the initial telemetry-grounded greeting contains no invented visual claims.
3. Stay silent through two telemetry opportunities and confirm proactive speech waits until Sol and the traveler have both been quiet for at least 1.5 seconds; unchanged or low-value state may remain silent.
4. Hold a rapid conversation and confirm the quiet floor expands to 3 seconds. A meaningful early utterance should cancel a new automatic turn; a one- or two-word sound, or speech after the five-second preparation commitment point, should let Sol finish.
5. During a grounded response, confirm a cough or short acknowledgment does not interrupt Sol while sustained speech of roughly 1.2 seconds deliberately opens barge-in.
6. Say “look at this,” “can you see this?”, and “where am I” and confirm all remain realtime telemetry turns with no screenshot. Then say `investigate` and confirm exactly one fresh high-detail frame is captured.
7. Use `/mcp` to verify all eleven tools, including `start_expedition` and `stop_expedition`.
8. Check dark rooms, menus, flight, alt-tab recovery, and the Stranger.
9. Confirm refresh turns remain lively, lore-rich, humorous, and free of “checking” phrases.

Logs are written to `%LOCALAPPDATA%\Sodalis\logs`.

See [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md) for the complete project scope, capability status, known limitations, evidence, runbook, and next validation gates. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the capture, Voice, memory, and personality-control design.
