# Sodalis project guide and status

## July 29 fresh-player progression and spoiler boundary

Mica no longer assumes the active traveler completed the original campaign or
started Echoes of the Eye. Each profile's synchronized ship-log facts, confirmed
discoveries, resolved journal history, traveler memories, and current
conversation form its knowledge floor. A new profile therefore builds history,
theories, experiments, and callbacks with Mica from the beginning; an existing
mid-game or complete profile resumes from its positive progress evidence.

The same spoiler guard now covers both campaigns. Location and private
walkthrough recognition help Mica reason accurately but never prove that the
traveler completed or discovered something.

## July 29 profile-safe loop awareness and realtime clock

Mica's loop knowledge is now gated by the loaded Outer Wilds save. During the
first-ever loop, a private high-priority context explicitly forbids knowledge or
foreshadowing of loops, resets, repeated deaths, future attempts, or the statue's
memory effect. The first reset increments the save's loop counter and unlocks
Mica's shared-loop continuity. Missing or unloaded progress fails safely to the
unaware state, and the lock overrides older journals, memories, and lore.

Every grounded and realtime telemetry injection now labels the exact current
loop clock in `MM:SS` elapsed and remaining form. On traveler speech, core
telemetry and loop-awareness context are force-appended before slower optional
lore guidance, so timer answers no longer depend on `investigate`.

The one-time first-contact greeting explains that Mica's homemade receiver
connects to the traveler's suit radio, camera, and sensors, allowing Mica to hear
and speak with the traveler and share their view. It does not reveal the later
statue-memory explanation while loop awareness remains locked.

## July 29 startup continuity, setup recovery, and telemetry relevance

Expedition startup now treats active-profile synchronization as a hard barrier.
After telemetry identifies the loaded save, legacy root progress and journal
files are migrated into that opaque profile and game progress is synchronized
before owned Voice can read its greeting context. Realtime startup generation
is disabled so only the grounded startup turn speaks. That greeting uses the
newest confirmed journal moments and newest open investigative threads before
older ship-log facts, never describes the history as empty, and stays neutral
at the title screen instead of inventing a location-specific goal.

Greeting delivery now distinguishes a real expedition launch from a realtime
recovery. Launch greetings use medium reasoning, 80–125 words, rotating story
shapes, and a profile-local file containing only a sequence plus three short
opening keys. Recovery uses a separate 18–40 word low-reasoning continuation
and does not replay the welcome or history.

Model-facing telemetry no longer exposes cockpit entry/exit events or seated
state. Routine water contact, normal landing, generic/minor ship damage,
damaged-component churn, and moderate player damage are also suppressed.
Named autopilot destinations remain useful intent; critical player and ship
hazards still surface.

First-run configuration now reads the Mod Manager/OWML launcher metadata,
prefers the loader matching the installed game, and completes without prompting
when both executable paths are valid. Steam and Epic discovery remain
fallbacks. Invalid saved paths reopen setup, and file-picker failures are shown
inside the wizard rather than crashing the tray.

The current Release suite passes 388 tests. The corrected self-contained
artifact is published at `artifacts\sodalis\Sodalis.exe`; live gameplay
acceptance of the new greeting and cockpit suppression remains pending.

## July 28 telemetry-first awareness and investigate-only vision

Owned Voice now uses fresh OWML telemetry for startup context and every traveler
speech onset. Important events invalidate the focused context cache, while
proactive heartbeat speech is disabled.
Each startup and speech-onset update also carries a bounded private current-location
dossier: recent confirmed progress, open investigation threads, up to five complete
ranked local lore/walkthrough sections under a 6,000-character budget, and one small
target/object addendum. Location dossiers are cached in memory and duplicate
packets are suppressed for five minutes. Mica uses canonical solutions privately,
then asks a specific theory question or offers one spoiler-safe observation or
experiment that advances the active puzzle.
Startup and explicit deep-lore turns contain no `localImage`. Phrases such as “look at
this,” “can you see this?”, “what is that?”, “where am I?”, target questions,
and feed questions remain immediate realtime turns and use telemetry plus shared
context. Only an utterance containing the exact word `investigate` captures one
fresh high-detail screenshot and enters the grounded image path.

`investigate` is now the sole visual-analysis command and has provisional as
well as final priority. Incremental ASR fragments such as `inves…` reserve the
investigation floor early, immediately mute/suppress competing realtime output,
and preempt automatic turns. A stabilized provisional exact-word match starts
filler ahead of unrelated realtime playback. Filler re-mutes output after each
completed beat so queued realtime continuation drains silently, and it keeps
exclusive audible priority until the grounded answer takes over. The accepted
long-form turn combines the frozen screenshot,
capture-aligned telemetry, recent conversation, confirmed progress, open
threads, and at most five focused lore/wiki/walkthrough excerpts selected from
the exact location, transcript, and current objective. Retrieval is DLC-only on
the Stranger or in the simulation, base-game-only at recognized ordinary
locations, and mixed when location is ambiguous. The complete private corpus is
not injected. Realtime is explicitly forbidden from acknowledging the command or
complaining about visual access; only the grounded answer is spoken.

The tray has no passive screenshot watcher, global visual hotkey, or virtual
audio relay. The current 8–18 second opportunity cadence, 24-second hard
maximum, and conversational-floor arbitration drive
telemetry-only proactive reactions; Mica may remain silent when current state is
stale, unchanged, or too low-value to justify airtime.

## July 27 objective telemetry path

Implemented a local read-only OWML mod and companion client. Snapshot coverage
includes scene, loop, the full active sector path, district-level Stranger and
dream-region anchors, exact dream-entry district, player, ship, tools, probe,
signals, dialogue, and a debounced center look target. District estimates are
explicitly labeled approximate. Important changes and discoveries are bounded
events. Realtime receives fresh state at startup, traveler speech onset, and
important transitions; grounded visual turns receive the same context. A
three-second freshness gate prevents stale state claims.

The raw protocol still carries complete ship and cockpit state for diagnostics,
but routine model-facing context omits cockpit transitions, seated state, ship
distance/location, landing mode, generic damage, damaged components, oxygen,
and fuel. A named autopilot destination remains useful intent; only critical
ship alerts reach Mica.

Outer Wilds Mod Manager 0.15.7 and current OWML 2.16.2 remain installed. The
local game reports `1.1.10.47`, so Sodalis uses a separate official OWML 2.1.0
loader whose manifest supports that exact version. The mod deploys as
`Sodalis.OuterWildsTelemetry`, validates without dependency or conflict errors,
and expedition launch prefers the compatible OWML path.

Title-screen and core Solar System live acceptance now pass. The loader
initializes without errors; atomic JSON advances at roughly 4 Hz; repeated
WebSocket reconnects work; and the published companion formats the stream
through its real client. Live loop/player/ship/tool/location state, Timber
Hearth-to-Attlerock travel, suit and ship/cockpit transitions, Slate dialogue,
stable targets, interaction prompts, signalscope, and scout launch/photo/recall
were verified. Destructive, rare, discovery, and DLC-specific scenarios remain
listed separately in `outer-wilds-telemetry-installation.md`.

## Project idea

Sodalis is a local Windows companion for exploring **Outer Wilds** with Mica, the nonbinary Hearthian apprentice engineer and model-ship builder from Timber Hearth. The intended experience is not a passive game guide. Mica should feel like an equal expedition partner who can hear the traveler, see the current game view, remember what they discovered together, form opinions and theories, volunteer relevant lore and physics, joke, laugh, react emotionally, use occasional clever flirtation, and initiate conversation during quiet exploration.

The project deliberately uses the existing Codex desktop login and Voice capability. It does not require an OpenAI API key or a separately billed Realtime API application.

## Experience requirements

- Capture a visible borderless Outer Wilds window without the yellow Windows capture border.
- Preserve useful 4K visual detail while performing scene analysis cheaply.
- Supply fresh visual evidence on demand and at a randomized proactive cadence.
- Never interrupt the traveler or Mica while either is speaking.
- Create real proactive spoken turns instead of requiring the traveler to say “look” repeatedly.
- Keep Mica unmistakably in character throughout long sessions.
- Make Mica active, concise unless depth is invited, lore-aware, scientifically explanatory, funny, cute through capable enthusiasm, warm, occasionally and cleverly flirty, and excited by discoveries without monopolizing the radio.
- Use varied natural vocalizations, laughter, interruptions, thinking sounds, and occasional earned mild expletives without reading stage directions.
- Avoid “checking,” “let me check,” “one sec,” service narration, generic scenery filler, and passive question-only replies.
- Protect major future Echoes of the Eye revelations without making ordinary reasoning stiff or evasive.
- Persist confirmed discoveries, theories, experiments, next steps, running jokes, and traveler preferences across tasks.
- Keep screenshots and microphone audio private and local except when explicitly supplied to Codex as current context.
- Never register Windows-login autostart.

## Implemented architecture

### Capture

- `Sodalis.exe tray` locates the Outer Wilds window.
- The default `desktop` backend uses border-free visible-desktop BitBlt cropped to the game rectangle.
- Analysis samples one downscaled frame every five seconds.
- Selected JPEGs use a configurable long edge, currently 1600 pixels by default; fine-evidence requests still use high multimodal detail.
- Stability, black-frame, duplicate, motion, baseline, and cooldown checks reduce useless frames.
- The ring buffer defaults to eight images with automatic expiry.

### Voice path A: Sodalis-owned Voice

This is the preferred proactive path.

- Sodalis launches the installed Codex app-server using the existing Codex login.
- A repository-rooted V3 realtime Voice task starts over a hidden WebView2 WebRTC transport.
- Physical microphone PCM is injected into the owned WebRTC input track; this avoids unsupported V3 `input_audio.append` events.
- Ordinary greetings, banter, lore conversation, and nonvisual questions are answered directly by realtime Voice.
- Only the exact word `investigate` enters a Codex `localImage` turn; its sanitized response is delivered with `thread/realtime/appendSpeech`.
- Proactive opportunities are telemetry-only and may remain silent when no meaningful state changed.
- Microphone and playback activity reset the timer continuously.
- No API key or separate API billing is used.

### Personality enforcement

The personality system intentionally uses several small layers:

- `AGENTS.md`: durable complete expedition contract.
- Personal plugin skill: explicit activation and portable owned-Voice behavior.
- Realtime session prompt: compact labeled role, personality, verbosity, preamble, tool, long-context, and evidence rules.
- Codex thread configuration: generic personality disabled, high verbosity, durable developer instructions, and an 8 KB project-document allowance.
- V3 initial developer item: fresh character lock at session start.
- Per-utterance developer refresh: appended after every completed Mica response without creating a new spoken turn.
- Variation director: rotates natural vocal color, joke target, relationship beat, and optional earned expletive.
- Adaptive evaluator: scores completed transcripts for service drift, expressive texture, world/physics substance, causality, social presence, passivity, and excess, then corrects the next turn.
- Cross-turn quality tracker: retains only six compact fingerprints and detects repeated openings, vocal tics, habitual question endings, chronic brevity, and reflexive expletives.
- Session acceptance metrics: aggregates quality, lore-plus-causality, expressive texture, social presence, service narration, stage directions, question dominance, and expletive-turn frequency without retaining complete response transcripts.
- Speech guard: strips known process filler from Codex-generated visual responses before speech.

### Lore and continuity

- `consult_expedition_notes` retrieves only the relevant portion of the supplied lore corpus.
- `expedition-progress.json` stores confirmed discoveries and traveler preferences.
- `expedition-journal.jsonl` stores meaningful theories, questions, experiments, routes, jokes, emotional moments, and session recaps.
- `expedition_progress` combines both stores into a bounded startup briefing.

## Current capability status

| Capability | Status | Current evidence |
|---|---|---|
| Border-free visible game capture | Implemented | Desktop backend initializes without Windows Graphics Capture; native capture tests pass. |
| Configurable frame retention | Implemented | Current default is a 1600-pixel long edge; delivered frames receive separate bounded diagnostic retention. |
| On-demand investigation capture | Implemented and live-tested | Owned Voice captured and delivered investigation frames during gameplay. |
| Owned Voice autonomous visual turn | Implemented and transport-tested | Release smoke test completed image → Codex response → realtime speech with existing login. |
| Quiet-floor interruption prevention | Implemented | Owned Voice monitors traveler input and Mica output before starting a telemetry-driven turn. |
| Persistent expedition memory | Implemented | Snapshot and append-only journal stores have automated coverage. |
| Long-session character refresh | Implemented | V3 developer initial item plus per-completed-utterance developer refresh. |
| Expressive reaction variation | Implemented | Deterministic rotation with automated uniqueness checks. |
| Adaptive drift correction | Implemented | Single-turn evaluator plus six-turn continuity tracker have automated tests and tray telemetry. |
| Guaranteed perfect roleplay | Not claimable | Model speech remains probabilistic; live multi-turn acceptance testing is required. |
| Windows-login autostart | Intentionally absent | No Startup entry, Run key, service, or scheduled task is created. |

### Current live-test boundary

The published release has passed the full automated suite. Owned Voice has completed live image → Codex response → realtime speech sessions with the existing Codex login. The July 27 beta established that capture is now game-process-correct, but also exposed unacceptable 10–19 second ordinary-response latency and overlapping proactive commentary. The hybrid realtime repair below still requires a fresh gameplay acceptance run.

### July 27 capture and latency repair

A live owned-Voice session exposed two concrete regressions: a Brave tab whose title contained "Outer Wilds" could outrank the actual game process, and grounded turns could start a second visual scheduler on top of the owned runtime. The release now requires the configured `OuterWilds` process, validates it again before capture, forbids nested visual waits, interrupts automatic turns for traveler speech, and retains only the newest pending transcript.

The repaired release passes automated tests and formatting verification and is published to the canonical artifact path. It still requires a fresh live gameplay acceptance run, including an open browser tab whose title contains "Outer Wilds."

### July 27 realtime conversation repair

The second beta showed that every traveler utterance—including “Mica” and “talk to me”—was being routed through a full lore-capable Codex turn before Voice could speak. Logged waits reached roughly 10–19 seconds, while automatic visual turns continued every few seconds and could crowd the conversational floor.

The owned runtime now keeps ordinary conversation in realtime Voice, sends only explicit visual requests through the grounded image path, discards low-confidence proactive scenes, and spaces visual opportunities to 20–45 seconds. The first repair preempted automatic generation at microphone activity onset; the later cadence repair below replaces that overly sensitive behavior. The owned thread also disables the inherited legacy notify command and uses low response verbosity.

### July 27 session-quality and scheduling repair

The 04:39 acceptance session reached 98.6/100 across 95 evaluated turns and confirmed that isolated grounded vision, duplicate-handoff suppression, and traveler-speech preemption work. It also showed that 14 of 19 started proactive generations were canceled during active dialogue, explicit visual turns averaged about 7.3 seconds, and concise replies were invisible to the old 55-word substance metric.

The runtime now expands its quiet floor from 1.5 to 3 seconds after three traveler utterances within 45 seconds, while preserving the faster floor during quiet exploration. Ambient images use low detail and fine-evidence requests select high detail. Repeated grounding context is bounded to four compact radio entries. Grounded speech is sanitized before delivery for service narration, performance labels, and recent vocal openings. Concise information density is measured directly.

Every stopped owned-Voice session now writes a transcript-free aggregate JSON summary, and only visual frames actually handed to Voice receive a separate 32-frame/six-hour diagnostic retention window. Workspace MCP configuration explicitly enables `start_expedition` and `stop_expedition`, closing the gap between server advertisement and Codex tool discovery.

### July 27 visual latency, HUD-focus, and delivery repair

The 11:00 beta produced 14 explicit visual turns averaging 14.6 seconds, with a 13.4-second median and 20.0-second p95. Capture itself normally took under 0.6 seconds; grounded generation was the dominant delay. Nine of 27 proactive generations were canceled, and the realtime transcript showed short traveler sounds cutting across appended grounded speech and provoking repeated fragments.

The grounded visual thread now uses configurable `gpt-5.6-luna`, an 8 KB project-document allowance, low image detail unless fine evidence is requested, and explicit visual prompts capped near 40 words. A published-artifact image-to-speech smoke test completed about 4.4 seconds after WebRTC connection; live gameplay remains the acceptance benchmark.

Frames are center-cropped to 56% width and 78% height before both scene fingerprinting and model delivery, removing most suit HUD and controller hints. Automatic turns ignore raw microphone peaks and one- or two-word transcripts, gain a speaking commitment after five seconds of preparation, and always keep a response that is already ready. During grounded playback, microphone audio is buffered until 1.2 seconds of sustained traveler speech, preserving deliberate barge-in while rejecting noise and short acknowledgments.

## How to build

```powershell
Set-Location <cloned-Sodalis-repository>
.\scripts\build.ps1
```

The self-contained release is written to:

```text
<repository>\artifacts\sodalis\Sodalis.exe
```

Run all verification:

```powershell
.\scripts\verify.ps1
```

## How to run the preferred expedition

1. In an ordinary Codex text task with the refreshed Sodalis plugin, ask **“Start our Sodalis expedition.”** The `start_expedition` tool starts the tray, launches or restores Outer Wilds, foregrounds the game, and starts owned Voice.
2. The manual equivalent is to start `Sodalis Companion`, right-click its tray icon, and select **Start Sodalis-owned Voice**. A minimized game is restored automatically, and a missing game is launched from the configured executable or Steam URI.
3. Confirm exactly one telemetry-grounded greeting uses the loaded profile's newest confirmed journal moment and does not claim the progress history is empty.
4. After Mica finishes, remain quiet through the next 8–18 second opportunity, with its 24-second hard maximum and quiet-floor guard, and confirm any proactive response is telemetry-only.
5. Speak during the waiting period and confirm the telemetry turn is postponed.
6. Select **Visual status** to inspect character refresh count, last spoken size, the 0–100 personality-quality score, opening key, repetition repairs, and the latest adaptive correction.
7. Use **Push telemetry turn to owned Voice now** for an immediate controlled test. Enter and exit the cockpit repeatedly and confirm those transitions remain silent.
8. Select **Stop Sodalis-owned Voice** when the expedition ends.

## Runtime data and logs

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
      startup-greeting-history.json
  webview2\
```

Useful logs:

- `tray-YYYYMMDD.log`
- `appserver-visual-smoke-YYYYMMDD.log`

Microphone PCM remains in memory and is never written to disk.

Complete Voice transcripts are not persisted by default. During an owned-Voice session the app retains aggregate quality counters and six compact in-memory turn fingerprints. Stopping Voice writes only aggregate session diagnostics; no response body or traveler utterance is included. A short normalized opening key may appear in tray diagnostics or a repair log when Mica repeats it; the response body is not stored. An explicit diagnostic-content setting can temporarily write exact transcript deltas, full telemetry prompts, grounded prompts and responses, and lifecycle events to a sensitive JSONL trace; audio payload bytes are omitted.

### July 29 finalized-transcript and echo repair

The 23:01 acceptance session contained only 22 finalized traveler turns but produced 50 local microphone onsets and 78 audible completions. A developer telemetry item containing `Location: Timber Hearth` was appended at microphone onset. Realtime treated that context update as conversational input, spoke the location before the traveler finished, and the synthetic microphone path—with no acoustic echo cancellation—recognized fragments of Mica’s own output as new traveler speech. The corrupted partial history then displaced grammatical query routing, repeated the traveler’s words, and supported hallucinated building and exhibit guesses. The session recorded zero investigation requests, so its screenshot capture and filler path never activated.

Version `0.1.0-beta.4` makes realtime a muted transcription and exact-speech transport. Every finalized traveler utterance is routed once to the isolated grounded thread with a fresh complete telemetry block. Mid-session telemetry, character, and visual-link developer messages are no longer appended to realtime. All audible Mica output is half-duplex, preventing speaker leakage from reopening traveler speech. Ordinary turns may add one delayed humm, laugh, or thinking sound; `investigate` retains its longer protected filler sequence. A temporary full-content diagnostic mode captures word-level transcript notifications, exact finalized utterances, full telemetry, prompts, model responses, and lifecycle events for the next acceptance run.

Version `0.1.0-beta.5` repairs the first live regression in that grounded-conversation route. Profiles that intentionally skip journal retrieval now receive an explicit empty journal briefing instead of a null value, so a brand-new save can answer ordinary telemetry-grounded questions without falling into visual recovery. Ordinary conversation failures also use a radio-specific recovery line rather than claiming that the game view failed. Regression coverage holds the first-expedition disclosure lock with an empty journal. Live audio acceptance remains the final gate.

Version `0.1.0-beta.6` repairs the next live audio gate. Ordinary conversation again stays on the immediate realtime path with fresh speech-onset telemetry, while explicit investigation remains isolated and grounded. A grounded startup or investigation answer can no longer remain muted when WebRTC audio starts before the append-speech acknowledgement returns. This removes the competing ordinary-response generation that caused long delays, clipped speech, and inaudible answers.

Version `0.1.0-beta.7` restores the missing realtime-awareness wiring exposed by the first beta.6 playtest. Stable look-target changes now preload complete game state, and microphone plus server speech onset append a forced fresh snapshot so NPC identity questions can use the same canonical evidence that dialogue events already supplied. The realtime prompt no longer contains the obsolete grounded-transport contradiction. Investigation filler also skips the long speculative quiet wait that allowed a completed grounded answer to cancel the sequence before its first audible humm.

Version `0.1.0-beta.8` makes `%LOCALAPPDATA%\Programs\Sodalis\current` the sole installed runtime directory. The installer no longer duplicates the application into a version-named folder, ignores a remembered legacy install path, and removes obsolete `0.1.0-beta.*` runtime folders during upgrade. Profile state remains separate under `%LOCALAPPDATA%\Sodalis`.

Version `0.1.0-beta.9` restores isolated half-duplex generation for ordinary conversation after live beta.8 evidence showed the realtime provider fabricating traveler transcripts from active Mica output. Realtime remains the microphone and exact-speech transport, while finalized utterances are answered once on the grounded thread with fresh telemetry. This prevents output feedback from reopening traveler turns, cancels the repeated-thought cascade, and keeps late final `investigate` transcripts deduplicated for the full protected investigation deadline instead of only ten seconds.

Version `0.1.0-beta.10` separates proactive companionship from traveler-invoked expedition reasoning. Heartbeats no longer receive journal briefing context and are limited to 5–18 words of social presence: tiny laughter, wonder, curiosity, warmth, or scene-safe humor. They are explicitly forbidden from volunteering quests, objectives, routes, clues, puzzle guidance, lore, theories, experiments, destinations, or next-step advice. Substantive telemetry-and-corpus reasoning remains confined to finalized traveler turns, while `investigate` remains the only screenshot path.

Version `0.1.0-beta.11` aligns vocal guidance with OpenAI's documented Realtime controls and our live playtest evidence. OpenAI documents natural-language instructions for speaking rate, emotional delivery, and laughter, but says they are guidance rather than guarantees and does not publish a supported-vocalization inventory. Hidden “small laugh” guidance is therefore realized only as a short `heh`, `ha`, or `hah`; the conservative lexical palette also includes `um`, `uh`, `erm`, `hmm`, `mm`, `mmm`, `ah`, `oh`, `huh`, `eh`, `hm`, `mm-hmm`, `uh-huh`, `yeah`, `yep`, `right`, `okay`, `got it`, and `I see`. Runtime prompts and latency fillers no longer request humming, singing, gasping, breathiness, chuckling, snorting, or giggling.

Version `0.1.0-beta.12` makes the grounded handoff audible without restoring realtime answer ownership. Every finalized traveler utterance—including ordinary conversation, deictic requests such as “look at this,” and exact-word `investigate`—keeps its substantive answer on the isolated grounded path. A deterministic lexical filler now begins about 100 ms after final transcript routing instead of waiting 850 ms. The realtime model's competing turn remains interrupted and muted; the filler is an explicit app-issued speech item, contains no factual content, and must finish or cancel before grounded audio begins. Sensitive scenes may remain silent rather than forcing an inappropriate beat.

Version `0.1.0-beta.13` closes the remaining filler-to-answer floor gap observed in live play. A completed ordinary filler now retains `GroundedTraveler` ownership until the generated answer takes over. The handoff keeps realtime output muted while requiring a longer post-filler quiet window, so delayed stale realtime audio drains before the final answer is unmuted instead of triggering the three-second forced-floor fallback and clipping the beginning of Mica's sentence.

Version `0.1.0-beta.15` makes the one-command expedition launch resilient at both integration boundaries. The game-window locator now falls back to the configured process's native main-window handle when top-level enumeration misses a valid Outer Wilds window, telemetry and active-profile preparation run concurrently, and the plugin bundles an MCP-backed PowerShell fallback for tasks where Codex does not expose the lifecycle tool. A cold installed-runtime start reached a ready game window, WebSocket telemetry, synchronized profile, and connected owned Voice; an idempotent repeat returned the complete healthy lifecycle status in 1.1 seconds.

Version `0.1.0-beta.16` gives owned Voice an explicit speech priority ladder: the grounded startup introduction owns loading, realtime becomes the immediate provisional voice afterward, and a ready grounded or investigation answer preempts it. Grounded delivery now uses a separate muted-until-needed speech transport, so it does not queue behind a cut-off realtime response. Realtime completion can no longer release an investigation or grounded floor, and shutdown closes both transports. Provisional replies are deliberately cautious, limited to 28 words, and forbidden from narrating hidden work.

Version `0.1.0-beta.17` removes the competing provisional answer after live beta.16 evidence showed it speaking low-quality content immediately before the stronger grounded reply. Realtime is again transcription plus client-issued exact speech only. Ordinary finalized utterances start one deterministic content-free thinking phrase at roughly 100 ms while the isolated grounded response is generated, then hand the protected floor to that single substantive answer. The ordinary grounded ceiling is reduced from 55 to 45 words to modestly improve latency and conversational pace without weakening evidence grounding. Quiet-floor heartbeats remain enabled on the realtime speech transport at the lowest voice priority and cannot displace traveler, filler, grounded, or investigation speech.

Version `0.1.0-beta.18` repairs the live beta.17 filler omission. The contextual filler director and speech sequence were present, but finalized ordinary transcripts never invoked them, producing two to four seconds of dead air before otherwise healthy grounded answers. Successful screenshot-free transcript queueing now starts the deterministic filler sequence immediately, with a distribution regression test requiring that routing call.

Version `0.1.0-beta.19` promotes delivered heartbeats into shared conversational context. A traveler response now receives the exact heartbeat Mica just spoke, so the grounded answer continues that thread instead of sounding unrelated. Heartbeats retain lowest unsolicited floor priority but may use the full fresh telemetry snapshot for concise comments or questions about meaningful location changes, destinations, stable interactions, dialogue, signals, discoveries, world events, damage, and genuine danger. Heartbeat generation now also receives the confirmed disclosure state, sixteen recent journal moments, ten open threads, and focused location-scoped lore guidance. Their range expands to 8–26 words while routine movement and unchanged state remain silent; the added knowledge may increase generation latency.

Version `0.1.0-beta.20` restores ordinary answer ownership to realtime Voice. Each traveler turn receives fresh speech-onset telemetry and a compact, spoiler-filtered RAG packet retrieved from the full private corpus, while the permanent prompt carries behavior and reasoning policy rather than bulk lore. Location retrieval is capped at two results and the complete packet at four 650-character excerpts so current-objective context remains useful without swamping conversation history or first-token latency. Realtime also receives a session-level local `get_current_game_state` function tool and is required to call it for present-tense location, NPC, target, interaction, ship, tool, signal, probe, and danger questions. Its compact freshness-stamped result includes disclosed loop elapsed/remaining time, location/area, meaningful hazards, current dialogue/target/NPC evidence, tools/signals/probe, and critical ship state while omitting healthy defaults and permanent prompt policy; returned live state explicitly invalidates older state. A prompt-guided silent response buffer asks Realtime to form the complete thought and verify its grammatical subject before speaking, but does not pretend to be a deterministic timing primitive or add audible filler. The telemetry stabilizer now clears the prior look target as soon as the gaze changes instead of retaining an old NPC/object during the replacement window. The isolated grounded generator remains available for startup, recovery, proactive telemetry turns, and exact-word `investigate`; only `investigate` captures one fresh high-detail screenshot and receives the deeper visual reasoning path.

Version `0.1.0-beta.21` attempted to repair beta.20 startup silence by omitting `session.tool_choice`, but live playtesting showed the current Codex Realtime bridge also rejects `session.tools`. The greeting could complete before the rejection, then Voice entered a reconnect loop and never committed traveler transcripts.

Version `0.1.0-beta.22` removes Realtime function registration and its unused local formatter/dispatch path. Ordinary conversation continues to receive fresh telemetry at traveler speech onset and important game events; the newest injected state supersedes older live context. Regression coverage now requires the incompatible tool methods to remain absent.

Version `0.1.0-beta.23` repairs the silent beta.22 launch observed in live playtesting. Realtime ordinary-conversation playback now starts unmuted and is silenced only while a higher-priority grounded introduction or investigation owns the floor. If the configured grounded model completes the one-time introduction without a response or times out, startup retries once on `gpt-5.6-sol`; a transient `serverOverloaded` failure can no longer discard the name question permanently. WebRTC microphone injection also exits safely when shutdown has already disposed its WebView, preventing the observed stop-time null-reference race.

Version `0.1.0-beta.30` repairs the beta.28 greeting cut-off caused by an
invalid persisted preferred name such as `Tell me about`; ambiguous questions
and commands are no longer accepted or reused as traveler names, and the
speech renderer is explicitly required to continue through multi-sentence
text. Every first-play and returning startup now opens with the deterministic
radio confirmation, `Hey—Mica here, loud and clear on the radio.` Committed
heartbeats resist incidental microphone onset and yield only after 1.5 seconds
of sustained traveler speech. Ordinary realtime replies are slightly tighter
at one or two sentences and usually 10–32 useful words. Every startup reloads
the active profile's validated `preferred-name`: unnamed profiles receive the
full introduction and direct name question, while named profiles immediately
hear `Good to have you back, <name>.`

Version `0.1.0-beta.31` closes the remaining startup playback race exposed by
the beta.30 live trace. The startup microphone gate now remains closed from
session creation through the grounded speech lane's actual audio-completion
event, rather than opening as soon as the complete greeting text is handed to
Voice. Menu-room or ambient speech therefore cannot create a realtime turn
that interrupts the second half of Mica's introduction. Ordinary realtime
answers are reduced to one sentence and usually 8–24 words, with a second
sentence reserved for one necessary fact or test. Rich grounded heartbeats now
use a 24–42 second opportunity window, a 60-second hard
maximum, and a tighter 14–42-word range.

Version `0.1.0-beta.32` incorporates the next live playtest's radio-balance
feedback. Ordinary realtime replies are now usually one 6–18-word sentence,
remain silent for incidental narration, self-talk, game reactions, and speech
to someone else, and reserve a second sentence for an explicitly requested
explanation. Grounded heartbeat content remains rich, while its opportunity
window moves to 18–32 seconds with a 45-second hard maximum. Once a heartbeat
becomes due during realtime speech, traveler speech-stop and assistant
audio-completion events preserve that pending heartbeat and its original
deadline instead of re-arming a fresh cadence window; it runs after the normal
quiet-floor interval.

Version `0.1.0-beta.40` restores a single conversational owner after live
beta.39 evidence showed realtime bridge speech competing with a second
grounded answer, forced-floor handoffs, and degraded transcript boundaries.
Realtime now owns greetings, banter, ordinary questions, location questions,
and ordinary lore conversation end to end. Grounded Luna generation is
reserved for exact-word `investigate`, explicit deep-explanation phrases,
startup, and recovery; investigations and deep explanations use medium
reasoning for lower latency. Proactive heartbeat speech is disabled while the
lightweight realtime transcript watchdog remains active. The permanent Mica
prompt includes their personal Hearthian engineering background and strict
evidence rules: direct stable targets and canonical single-NPC evidence may be
named, while probable or ambiguous identity fails closed and invites
`investigate`. Fresh speech-onset context retains only useful location, target,
NPC, dialogue, hazard, tool, signal, probe, and critical ship state, plus a
small profile-bounded lore packet. The hard-coded `use maximum buffer` command
has been removed from every prompt layer.

Version `0.1.0-beta.41` replaces Realtime's thin two-by-650-character location
retrieval with a structured current-location dossier. A stable location
receives up to five complete ranked canonical sections under a 6,000-character
budget plus one compact current-target/object addendum. When no stable location
exists, up to four contextual fallback sections preserve useful breadth.
The dossier labels confirmed shared facts separately from private recognition,
keeps first-expedition private retrieval disabled, and makes the fresh location
anchor authoritative over similarly named places, completed older objectives,
and absent NPCs. A telemetry NPC name alone still cannot authorize invented
roles, biographies, relationships, or motives. The cache identity now includes
the complete location/area path plus stable target, target type, conversation
partner, held item, and signal target so meaningful context changes prepare a
new dossier without rebuilding unchanged local lore.

Version `0.1.0-beta.28` repairs the beta.27 startup gate that could remain
silent forever when the loop clock did not advance. Mica still cannot hear or
speak through menus or loading: readiness requires a loaded selected profile,
fresh in-world Character telemetry, a living unpaused player, and multiple
snapshots across five stable seconds. Snapshot progression now proves the game
continued reporting after load without incorrectly requiring simulation time
to advance.

Version `0.1.0-beta.27` restores realtime ownership of ordinary traveler
conversation while keeping greeting, heartbeat, and exact-word `investigate`
work grounded. Realtime receives fresh objective state and focused,
profile-bounded lore at speech onset, but the traveler's grammatical subject
outranks location, retrieval, earlier assistant replies, and nearby targets.
Stale telemetry now omits every snapshot field instead of exposing tempting
outdated location or target values behind a warning.

Version `0.1.0-beta.26` makes the complete startup greeting an uninterruptible
CoreIntroduction turn and restores grounded ownership of every finalized
ordinary traveler utterance. Realtime is transcription and exact-speech
transport only. Grounded answers must answer the utterance's grammatical
subject first and cannot volunteer or repeat location unless it was asked for
or is indispensable.

Version `0.1.0-beta.25` holds microphone audio and discards any late traveler
transcripts until Mica's protected startup greeting has completed. The
playable-state gate now requires Character input mode, a finite advancing loop
clock, and five stable seconds, preventing menu or loading-state speech from
stealing or colliding with the greeting.

Version `0.1.0-beta.24` stops important movement events from being appended
unsolicited into realtime Voice. Realtime still receives fresh objective state
at traveler speech onset, while proactive commentary remains a protected
grounded heartbeat. Heartbeats now run every 30–55 seconds with a 75-second
hard ceiling, use medium reasoning with a 24-second generation allowance,
receive deeper journal continuity, and may speak 18–55 words. Their prompt
requires one relevant lore, physics, history, culture, or engineering connection
and treats zero-gravity, atmospheric, landing, walking, and swimming transitions
as silent routine movement unless another meaningful event warrants speech.

Version `0.1.0-beta.14` removes audible latency filler from both ordinary grounded conversation and investigation. Realtime now supplies microphone transcription and final speech transport only: each finalized utterance produces one direct grounded reply, while the exact word `investigate` produces one direct grounded visual reply. This removes the competing filler burst and filler-to-answer floor transition that caused short interjections, pauses, and clipped answer openings during live play.

## Known limitations

- Desktop BitBlt requires the game to remain visible and unobscured; minimized capture is unavailable.
- The app-server realtime surface is experimental and may change between Codex desktop releases.
- A generated reply may still occasionally violate style. The owned route can detect, sanitize, and correct several failure classes, but it cannot guarantee every probabilistic utterance.
- The personality evaluator uses explainable text heuristics. It can detect the presence of world/physics substance and causal reasoning, but it cannot prove that lore is factually correct or that a joke genuinely fits the visible scene.
- Full confidence requires a measured live expedition covering at least twenty proactive turns, interruptions, quiet travel, danger, solemn scenes, tool failures, and a long-session drift test.

## Next validation gates

1. Complete a twenty-turn owned Voice expedition with Outer Wilds running.
2. Require zero visual turns that begin while either speaker is active.
3. Require zero spoken “checking” or service-assistant preambles from Codex-generated visual turns.
4. Inspect tray telemetry and logs for every adaptive personality correction.
5. Confirm at least eight of ten information-bearing turns contain specific lore or physics and a causal or predictive connection.
6. Confirm vocal openings, laughter, joke targets, and affectionate beats do not repeat mechanically.
7. Test at least one solemn scene to confirm the high-energy rules yield to grief or awe appropriately.
8. Run a forty-five-minute session to measure personality drift and memory continuity.

For a measured twenty-turn acceptance run, use these initial targets:

- at least twenty evaluated assistant turns;
- average personality quality of at least 85/100;
- zero service-narration and spoken-stage-direction turns;
- lore plus causality in at least 80% of information-bearing turns;
- expressive texture in at least 70% of information-bearing turns;
- a social, humorous, affectionate, or shared-expedition beat in at least 75% of information-bearing turns;
- no more than two question-dominated turns;
- expletives present but below 40% of turns, with solemn scenes allowed to lower the rate naturally.

Open **Visual status** during the session for a snapshot. Stopping owned Voice writes the aggregate summary to the tray log without writing the transcript.

## Source guidance behind the design

OpenAI’s Codex guidance recommends `AGENTS.md` for durable repository context, skills for reusable workflows, and concise practical instructions instead of an ever-growing undifferentiated prompt. Current Realtime prompting guidance recommends short labeled sections, precise trigger/action/exception rules, explicit preamble behavior, and long-session state handling. Sodalis applies those principles while retaining the complete field manual as progressive reference material.

- [Codex manual](https://developers.openai.com/codex/codex-manual.md)
- [Using realtime models](https://developers.openai.com/api/docs/guides/realtime-models-prompting)
- [Realtime conversations](https://developers.openai.com/api/docs/guides/realtime-conversations)
- [Codex app-server protocol](https://github.com/openai/codex/blob/main/codex-rs/app-server/README.md)
