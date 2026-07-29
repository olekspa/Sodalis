# Outer Wilds telemetry

Detailed guides:

- [Installation and troubleshooting](outer-wilds-telemetry-installation.md)
- [Versioned protocol](outer-wilds-telemetry-protocol.md)
- [Development and release](outer-wilds-telemetry-development.md)

## Purpose

`Sodalis.OuterWildsTelemetry` is a read-only OWML mod. It gives Mica fast,
measurable objective state without asking an image model to infer location,
equipment, loop time, ship condition, or the centered gameplay target.
Screenshots remain available for appearance, murals, symbols, lighting,
geometry, and anything the game API does not expose.

Fresh telemetry is authoritative for objective state. After three seconds it
is marked stale and Mica is explicitly forbidden from presenting it as current.

## Local data flow

```text
Outer Wilds + OWML mod
  -> ws://127.0.0.1:27831/telemetry/
  -> Sodalis telemetry client
  -> realtime context at session start, speech start, and important events

Fallback:
  -> %LOCALAPPDATA%\OuterWildsTelemetry\current-state.json (atomic replace)
  -> Sodalis file reader while the WebSocket reconnects
```

The server binds only to IPv4 loopback. It does not accept commands and the
mod does not alter movement, save data, progression, physics, or input.

## Protocol

Each UTF-8 WebSocket message and fallback state file is an envelope:

```json
{"kind":"snapshot","payload":{"protocolVersion":1,"sequence":42,"timestampUtc":"2026-07-27T18:00:00Z"}}
```

`kind` is `snapshot` or `event`. Snapshots cover game/loop, location, player,
ship, tools, probe, signals, stable center look target, active dialogue,
canonical NPC identity evidence, and the nearest active NPC within six meters.
The NPC registry is refreshed every two seconds so streamed characters that
appear after scene initialization are included.
Stable targets also use a spoiler-safe semantic registry for Ghost Matter,
campfires, artifacts, slide reels, projection devices, vision torches, warp
cores, gravity crystals, and scout launchers. These identities primarily ground
direct traveler questions; a target change alone is not a proactive speech cue.
Events are deduplicated transitions such as location/tool/target changes,
death, ship entry, probe launch, discoveries, component damage, and major
world events.

## Build and deploy

```powershell
Set-Location <cloned-Sodalis-repository>
.\outer-wilds-telemetry\scripts\deploy-windows.ps1
.\outer-wilds-telemetry\scripts\package.ps1
```

The mod deploys to
`%APPDATA%\OuterWildsModManager\OWML\Mods\Sodalis.OuterWildsTelemetry`.
Validate or launch it with the installed manager, or:

```powershell
%LOCALAPPDATA%\Programs\OuterWildsModManagerCLI\owmods.exe validate
%LOCALAPPDATA%\Programs\OuterWildsModManagerCLI\owmods.exe run
```

Sodalis discovers or saves the current OWML launcher and uses
`owmlLauncherPath` instead of launching the unmodded executable directly.

## Acceptance checks

1. Start the game through OWML and confirm the mod initialized in the OWML log.
2. Confirm `current-state.json` advances at roughly 4 Hz.
3. Confirm WebSocket snapshot sequence numbers increase.
4. Change location, tool, look target, ship state, and probe state; confirm the
   matching event and next snapshot.
5. Stop the game; after three seconds the companion context must say `stale`.
6. In owned Voice, confirm ordinary speech remains realtime while fresh
   telemetry contains the current state.

The modern mod target uses OWML 2.16.2 and matching game libraries. The local
game currently reports `1.1.10.47`, so this machine uses an isolated official
OWML 2.1.0 compatibility loader whose manifest supports exactly that game
version. Current OWML remains installed separately. The legacy path has loaded
the mod at the title screen and produced advancing WebSocket and atomic-file
snapshots:

```powershell
.\outer-wilds-telemetry\scripts\deploy-legacy-windows.ps1
```

Repeat acceptance after game or OWML updates because publicized game APIs can
change.
