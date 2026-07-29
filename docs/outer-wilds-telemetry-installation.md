# Outer Wilds telemetry installation

## What this installs

Sodalis uses a local, read-only OWML mod to obtain objective game state at
roughly 4 Hz. The mod listens only on `127.0.0.1:27831` and writes an atomic
fallback snapshot under `%LOCALAPPDATA%\OuterWildsTelemetry`. It accepts no
commands and does not modify saves, progression, input, physics, or gameplay.

Screenshots remain enabled for visual facts the game API cannot express:
appearance, murals, symbols, lighting, spatial layout, and novel objects.
Fresh telemetry is authoritative for location, player state, equipment, ship
state, centered target, dialogue, and measured transitions.

## Installation paths

The public beta supports the current game and current OWML. Sodalis first
enumerates installed Mod Manager/OWML roots, reads each launcher's configured
game executable, and prefers the loader version matching the game installation.
It then falls back to Steam app `753640` and Epic manifests. When both valid
executables are found, first run completes automatically; otherwise the setup
wizard supplies guarded file pickers. A picker failure is reported in the
wizard instead of terminating the tray.

Typical per-user paths:

```text
Manager CLI:       %LOCALAPPDATA%\Programs\OuterWildsModManagerCLI\owmods.exe
Current OWML:      %APPDATA%\OuterWildsModManager\OWML
Telemetry mod:     %APPDATA%\OuterWildsModManager\OWML\Mods\Sodalis.OuterWildsTelemetry
Telemetry data:    %LOCALAPPDATA%\OuterWildsTelemetry
```

## Prerequisites

- A legitimate PC installation of Outer Wilds.
- Outer Wilds Mod Manager and an OWML version compatible with that game build.
- The compiled `Sodalis.OuterWildsTelemetry` package.
- The Sodalis companion application.
- The .NET 9 SDK only when building or running the developer smoke command.

## Fresh installation

1. Install Outer Wilds Mod Manager from its official release.
2. Let the manager locate the legitimate Outer Wilds installation; verify the
   selected executable rather than assuming a drive or Steam-library path.
3. Install or enable OWML through the manager.
4. Determine the manager's actual OWML directory from its settings.
5. Extract the telemetry ZIP as one mod directory directly under `OWML\Mods`,
   with `manifest.json` and `OuterWildsTelemetry.dll` at that directory's root.
6. Confirm **Outer Wilds Telemetry for Sodalis** appears in the manager and is
   enabled.
7. Start or restart the Sodalis companion.
8. Launch Outer Wilds through the manager/OWML launcher.
9. Confirm the OWML log reports the loopback WebSocket and the companion reports
   `connected=True`.
10. Resume an expedition and verify readable location and changing loop time.

## Install or refresh

The public beta uses the modern project:

```powershell
.\outer-wilds-telemetry\scripts\deploy-windows.ps1
.\outer-wilds-telemetry\scripts\package.ps1
```

The owner-only legacy compatibility project remains available for older local
installations and requires explicit build properties rather than committed
machine paths:

```powershell
$env:OUTER_WILDS_DIR = '<legitimate-game-install-directory>'
.\outer-wilds-telemetry\scripts\package-legacy.ps1
```

Do not mix the modern DLL with OWML 2.1.0 or the legacy DLL with modern game
assemblies.

## Configuration

The OWML Mods menu exposes:

- snapshot rate, default `4 Hz`;
- WebSocket enable/port, default loopback port `27831`;
- atomic JSON fallback, disabled in distributable defaults after WebSocket
  stabilization but enabled locally when fallback diagnostics are wanted;
- optional position fields;
- stable look-target delay, default `350 ms`;
- discovery, dialogue, probe, signal, and dream-state trackers;
- debug timing logs and raw internal object names.

Sodalis marks a snapshot stale after three seconds. Port and staleness values
are validated at companion startup.

## Verify

1. Launch through OWML, not the unmodded executable.
2. In the OWML log, find `Sodalis telemetry initialized` and the loopback
   WebSocket listening message.
3. Confirm `%LOCALAPPDATA%\OuterWildsTelemetry\current-state.json` changes
   several times per second.
4. Run:

   ```powershell
   dotnet .\src\Sodalis\bin\Release\net9.0-windows10.0.19041.0\win-x64\Sodalis.dll telemetry-smoke
   ```

5. Expect `connected=True`, `transport=WebSocket`, an advancing sequence, and
   formatted objective state.
6. Enter a save and exercise location, suit/tool, look target, ship, probe,
   dialogue, damage, and discovery transitions.
7. Exit the game and confirm the companion reports telemetry stale rather than
   continuing to assert old state.

## Troubleshooting

- **OWML fails before loading user mods:** confirm the game/OWML compatibility
  pair. For game `1.1.10.47`, use the isolated OWML `2.1.0` path.
- **The mod is absent:** run `owmods.exe list` and `owmods.exe validate`; confirm
  the manager points at the same OWML directory as Sodalis. Check for a missing
  DLL or an extra nested directory such as
  `Mods\Sodalis.OuterWildsTelemetry\Sodalis.OuterWildsTelemetry\manifest.json`.
- **The mod is disabled:** enable it in the manager or use its CLI, then restart
  the OWML game session.
- **Wrong game selected:** compare the manager's executable with the actual
  running `OuterWilds.exe` path.
- **No WebSocket connection:** check that only one process owns TCP port
  `27831`, then inspect the OWML log. Do not expose the port through a firewall
  rule; it is intentionally loopback-only.
- **WebSocket unavailable but JSON advances:** the companion will use the atomic
  JSON fallback while reconnecting. Restart only the game/OWML session if the
  server failed to bind. It is safe to start the companion after the game; its
  reconnect loop will attach automatically.
- **State is stale:** verify the game is running through OWML and snapshot
  timestamps advance. Old JSON is deliberately rejected.
- **Wrong or flickering target:** increase `Look Target Stable Milliseconds`.
  The target is a camera-center raycast, not an aim-assist or control surface.
- **Performance concern:** enable debug logging temporarily. Collection timing
  warnings are rate-limited; network sends run off the Unity main thread.
- **DLC state is unavailable:** absence of the DLC or a scene where its objects
  do not exist produces nullable fields, not a loader failure.
- **Serialization failure:** inspect the prefixed OWML error, keep the last
  valid snapshot, and disable only the failing optional tracker while fixing
  its value conversion.
- **Duplicate events or spam:** confirm only one mod instance is enabled, then
  inspect event IDs and raise the look-target stability delay. Discovery events
  are deduplicated in-process and queues are bounded.
- **After a game or OWML update:** rebuild against that version, redeploy, and
  repeat the live acceptance matrix before trusting state during Voice.

## In-game acceptance checklist

- [x] Title screen loads through OWML without mod errors.
- [x] Solar System initializes trackers.
- [x] Loop count, elapsed time, and remaining time update.
- [x] Player position, rotation, velocity, and condition update.
- [x] Entering and exiting the ship each emit one event.
- [x] Suit state changes correctly.
- [x] Location transitions are readable and emit once (Timber Hearth to
  Attlerock validated).
- [x] Probe launch, recall, position, and photo events work.
- [x] Conversation start/end and partner identity work (Slate validated).
- [x] Stable look-target identity and interaction prompt work (Slate and
  `Roast Marshmallow` validated).
- [ ] Nomai text emits meaningful segments without per-frame duplicates.
- [ ] A newly revealed ship-log fact emits once.
- [ ] Death includes a death type.
- [ ] Loop reset clears transient target/dialogue state.
- [ ] Dream World entry and exit work when the DLC is present.
- [x] Companion disconnect does not affect title-screen or Solar System play.
- [x] Four consecutive WebSocket reconnects succeed.
- [ ] Port-in-use failure leaves atomic-file telemetry operational.
- [ ] Ship destruction and missing/destroyed probe objects remain safe.
- [ ] Eye and credits scenes remain safe.
