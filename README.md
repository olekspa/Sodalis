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

Sodalis is a Windows companion for playing **Outer Wilds** with Mica in Codex Voice. Its OWML telemetry mod supplies precise objective game state for realtime conversation and proactive reactions. A fresh screenshot is used only when the traveler says the exact word **“investigate”**, providing visual appearance and uninstrumented details for that one deep turn.

- a fully proactive Sodalis-owned Codex Voice session with on-demand visual investigation.

Frames stay in a small local ring buffer. They leave the machine only when supplied to Codex as visual context.

## What is implemented

- Border-free visible-desktop capture cropped to the Outer Wilds window.
- A read-only OWML telemetry mod for scene, loop, location, player, ship,
  tool, stable look-target, dialogue, probe, signal, and discovery state.
- Loopback WebSocket snapshots/events with an atomic local JSON fallback.
- Fresh telemetry injected into ordinary realtime turns at speech start and
  important events, without routing every utterance through image analysis.
- Optional Windows Graphics Capture for systems where its colored border is acceptable.
- On-demand frames with a configurable long edge (1600 pixels by default), black-frame detection, and a tiny downsampled fingerprint for comparison.
- A tray process with status, diagnostic capture-now, owned-Voice, frame-folder, profile-reset, and exit controls.
- A current-user named-pipe bridge between the tray and Codex-launched MCP process.
- Screenshot capture retained for owned-Voice investigation and tray diagnostics; ordinary phrases and heartbeats remain telemetry-only.
- Spoiler-aware lore retrieval, durable discovery tracking, expedition journaling, and traveler/relationship memory.
- Extensive Mica characterization in [AGENTS.md](AGENTS.md) and the personal `sodalis` plugin.
- A Sodalis-owned Codex Voice mode that uses the installed Codex app-server and WebRTC under the existing ChatGPT/Codex login. It needs no API key, uses realtime for final speech transcription and exact audio playback, grounds each finalized traveler utterance with one fresh telemetry snapshot, runs telemetry-only proactive turns on its quiet cadence, and reserves `localImage` for `investigate`.
- Microphone activity detection plus a conversation-aware 1.5–3 second quiet floor so proactive turns back off during rapid dialogue without becoming sluggish during quiet exploration.
- A restrained personality director for owned Voice. It disables the generic Codex personality, refreshes Mica after detected drift or every eighth completed reply, and rotates optional vocal color, humor target, social warmth, and earned expletives without turning them into quotas.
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

The build finishes with a scoped MCP initialize/tools-list probe. The probe
passes the `mcp` mode explicitly and refuses to continue if the executable
falls through to normal tray/setup mode.

The telemetry setup, protocol, and deployment runbook is in
[docs/TELEMETRY.md](docs/TELEMETRY.md). `start_expedition` launches through
OWML whenever telemetry is enabled.

The tray never starts at Windows login. Launch it from the Desktop shortcut, the PowerShell helper, an explicitly active expedition's `start_visual_companion` tool, or tell Codex **“Start the expedition”** to invoke the complete `start_expedition` launcher.

Tell Codex **“Stop expedition”** to end owned Voice and expedition audio, close Outer Wilds, stop visual capture, and exit the tray. This exact phrase authorizes the complete shutdown without a second confirmation. The lightweight plugin MCP process remains available for a later start command.

## Sodalis-owned Voice

This path gives Sodalis direct ownership of the Voice session, live telemetry context, proactive telemetry turns, and investigation-only image turns. It uses Codex's app-server WebRTC transport with the existing Codex account. It does not use `OPENAI_API_KEY` and does not create separate API billing.

1. From an ordinary Codex text task with the refreshed Sodalis plugin, say **“Start the expedition.”** The tool starts the tray, launches or restores Outer Wilds, foregrounds it, establishes the camera feed and persistent context, and connects owned Voice.
2. Alternatively, launch Outer Wilds and right-click the tray icon, then select **Start Sodalis-owned Voice**. The same launcher now restores a minimized game automatically.
3. After telemetry resolves the loaded player profile and its persistent history, one grounded telemetry-only greeting recalls the newest confirmed journal moment and the newest open investigative thread. At the game menu, your only intended manual step is clicking **Resume Expedition**.
4. Ordinary conversation is generated and spoken immediately by the owned realtime Voice session using fresh telemetry and a compact, spoiler-filtered RAG packet retrieved from the full private corpus. The exact word **“investigate”** is the sole screenshot trigger and uses the isolated grounded generator for extra reasoning over one fresh high-detail frame. No synonym or other visual phrase activates image capture.
5. Realtime privately uses a brief response buffer to form the complete thought and verify the grammatical subject before speaking. This is prompt-guided silent planning, not audible filler or a guaranteed client-side delay. Present-tense game-state questions naturally gain an additional evidence boundary because Realtime must complete the local state lookup before answering.
6. Use **Push telemetry turn to owned Voice now** in the tray when testing cadence and proactive personality.

The owned session uses Windows' default playback device. Its microphone is selected by `ownedVoicePhysicalMicrophoneContains` in [config/sodalis.settings.json](config/sodalis.settings.json).

The realtime thread deliberately uses Codex personality `none` and receives Mica's complete conversational contract, fresh speech-onset telemetry, confirmed disclosure state, and a bounded location/object/open-thread RAG packet. It owns ordinary answers. Retrieval searches the full private corpus but injects at most four focused excerpts, with location matches capped separately so current questions still receive contextual results. Realtime also has a local read-only `get_current_game_state` function tool and must call it for present-tense location, NPC, target, interaction, ship, tool, signal, probe, or danger questions. Its compact freshness-stamped result includes the disclosed loop clock, current location/area, meaningful hazards, dialogue/targets/NPC evidence, raised tools/signals/probe, and critical ship state while omitting healthy defaults and bulk prompt policy; each result supersedes older live-state context. The isolated grounded thread is reserved for startup/recovery, quiet-floor proactive turns, and exact-word `investigate`; only investigation attaches a screenshot.

The distributable plugin source is in `plugins/sodalis`. The installer can add
`olekspa/Sodalis` as a Codex marketplace and enable the plugin only with
explicit consent. Restart Codex Desktop afterward. Its skill is explicit-only
so ordinary Codex tasks do not become Mica expeditions.

For local development, use this repository's `.agents/plugins/marketplace.json`
and install `sodalis@sodalis`. Keep `plugins/sodalis` as the single editable
plugin source; do not maintain a second copy under the user profile. Codex's
generated plugin cache is disposable installation state, not source.

## Tool behavior

- The owned runtime captures one fresh high-detail frame only for a traveler utterance containing `investigate`.
- `visual_status` reports game-window and capture health.
- `start_visual_companion` starts the tray for an active expedition without creating Windows autostart.
- `start_expedition` idempotently starts the tray and telemetry receiver, launches or restores Outer Wilds through OWML when telemetry is enabled, waits briefly for a fresh objective-state snapshot, foregrounds the window, establishes vision and continuity, and starts Sodalis-owned Voice from the canonical **“start the expedition”** text request. It refuses to silently launch an unmodded session when the configured OWML loader is missing.
- `stop_expedition` idempotently ends Voice and audio, closes Outer Wilds and the exact configured OWML launcher with bounded force-close fallbacks, stops capture and telemetry, returns a complete shutdown result, and then exits the tray from the canonical **“stop expedition”** text request.
- `consult_expedition_notes` retrieves small private excerpts from `outer_wilds_complete_lore_and_walkthrough.txt`.
- Lore help is permanently capped at observation-level nudges for unresolved content in both the original campaign and Echoes of the Eye. The loaded profile may be new, mid-game, or complete; only synchronized ship-log facts, confirmed discoveries, prior conversation, expedition journal history, and traveler memories are freely discussable, so Mica’s shared knowledge grows with that traveler.
- `record_discovery` writes only confirmed discoveries.
- `record_expedition_moment` appends meaningful theories, questions, experiments, routes, next steps, jokes, reflections, and recaps.
- `remember_traveler_detail` stores concise preferences, names, running jokes, favorite discoveries, and shared moments.
- `expedition_progress` injects confirmed discoveries, relationship memory, recent journal history, and unresolved threads at startup.

The owned route uses telemetry for startup, ordinary conversation, and proactive cadence turns. Startup waits for active-profile synchronization before reading progress, performs exactly one grounded greeting, and records a short profile-local opening history so later greetings vary without retaining full speech. It creates a direct Codex image turn only for `investigate` and does not automate the Codex UI.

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
      startup-greeting-history.json
      expedition-progress.json
      expedition-journal.jsonl
%LOCALAPPDATA%\OuterWildsTelemetry\
  current-state.json
  current-progress.json
  events.jsonl
```

The ordinary ring buffer defaults to eight JPEGs, a 1600-pixel maximum long edge, a center crop covering 56% of the width and 78% of the height, and a 90-minute TTL. The crop removes the suit HUD from both scene comparison and model input. Visual frames actually handed to Voice are copied into a separate 32-frame, six-hour diagnostic buffer with transcript-free metadata. Completed sessions also write a bounded aggregate JSON summary containing turn counts, latency percentiles, proactive completion and cancellation counts, style corrections, duplicate suppression, capture failures, and delivered-frame references.

The default `desktop` backend does not create Windows' yellow capture indicator, but the game must remain visible and unobscured. The optional `windows-graphics-capture` backend may display a colored Windows outline because this is an unpackaged executable.

Microphone PCM exists only in memory while Sodalis-owned Voice is active. By default, Sodalis never stores microphone audio or complete Voice transcripts. Personality telemetry and session summaries retain aggregate counts and may expose a short normalized opening key when diagnosing repetition; they do not retain the response body or traveler utterances. For an explicitly authorized playtest, `ownedVoiceDiagnosticContentLoggingEnabled` writes a sensitive `owned-voice-debug-*.jsonl` file containing exact transcript deltas, finalized utterances, full telemetry prompts, grounded prompts and responses, and lifecycle notifications. Audio payload bytes are omitted. Disable the switch and delete those files after diagnosis. Sodalis does not control Outer Wilds, automate the Codex interface, inspect or edit Codex conversation databases, or register Windows-login autostart.

## Install a release

Download `Sodalis-Setup-<version>.exe` and `SHA256SUMS.txt` from the matching
GitHub prerelease. Verify the checksum, run the installer, and complete the
first-run wizard. It first reads the Mod Manager/OWML installation metadata so
the matching `OuterWilds.exe` and `OWML.Launcher.exe` can be accepted without a
prompt, then falls back to Steam app 753640, Epic manifests, and resilient file
pickers. Invalid or stale saved paths reopen setup rather than failing later.
Upgrades and uninstall preserve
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

1. Start the tray and verify telemetry connects; screenshot capture should remain idle until `investigate` or an explicit tray diagnostic.
2. For the preferred path, select **Start Sodalis-owned Voice** and confirm exactly one telemetry-grounded greeting uses the newest confirmed journal moment/open thread, never says the progress record is empty, and contains no invented visual claims.
3. Stay silent through two telemetry opportunities and confirm proactive speech waits until Mica and the traveler have both been quiet for at least 1.5 seconds; unchanged or low-value state may remain silent.
4. Hold a rapid conversation and confirm the quiet floor expands to 3 seconds. A meaningful early utterance should cancel a new automatic turn; a one- or two-word sound, or speech after the five-second preparation commitment point, should let Mica finish.
5. During a grounded response, confirm a cough or short acknowledgment does not interrupt Mica while sustained speech of roughly 1.2 seconds deliberately opens barge-in.
6. Say “look at this,” “can you see this?”, and “where am I” and confirm all remain realtime telemetry turns with no screenshot. Then say `investigate` and confirm exactly one fresh high-detail frame is captured.
7. Use `/mcp` to verify the Sodalis tools, including `start_expedition` and `stop_expedition`.
8. Check dark rooms, menus, flight, alt-tab recovery, and the Stranger.
9. Enter and leave the cockpit repeatedly and confirm the transitions produce no proactive reaction. Confirm minor damage, swimming, and normal landing also remain quiet while critical hazards still surface.
10. Confirm refresh turns remain lively, lore-rich, humorous, and free of “checking” phrases.

Logs are written to `%LOCALAPPDATA%\Sodalis\logs`.

See [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md) for the complete project scope, capability status, known limitations, evidence, runbook, and next validation gates. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the capture, Voice, memory, and personality-control design.
