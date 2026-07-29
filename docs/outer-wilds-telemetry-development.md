# Outer Wilds telemetry development

## Layout

```text
outer-wilds-telemetry/
  manifest.json
  manifest-legacy.json
  default-config.json
  src/OuterWildsTelemetry/
  scripts/
src/Sodalis/Telemetry/
tests/Sodalis.Tests/
```

The mod is deliberately independent from the companion process. It only
observes publicized game/OWML APIs, emits a versioned local protocol, and
continues snapshot service if an optional Harmony patch cannot install.

## Prerequisites and library setup

Install the .NET 9 SDK; it can build the .NET 9 companion and the mod's .NET
Framework 4.8 target. Install Outer Wilds Mod Manager and let it install OWML
against a legitimate PC copy of the game.

The modern project restores `OWML` and `OuterWildsGameLibs` NuGet packages. The
compatibility project deliberately references the exact local assemblies:

```text
%APPDATA%\OuterWildsModManager\OWML-2.1.0\
  OWML.Common.dll
  OWML.ModHelper.dll
  0Harmony.dll
  Newtonsoft.Json.dll

%APPDATA%\OuterWildsModManager\OWML\
  Assembly-CSharp.dll
  Assembly-CSharp-firstpass.dll

<Outer Wilds>\OuterWilds_Data\Managed\
  UnityEngine*.dll
  Unity.TextMeshPro.dll
```

Override `LegacyOwmlPath`, `PublicizedGamePath`, or
`OuterWildsManagedPath` as MSBuild properties when another installation uses
different discovered paths. Never redistribute the game's proprietary
assemblies in the mod ZIP.

## Build targets

- `OuterWildsTelemetry.csproj`: modern OWML `2.16.2` and matching publicized
  current game libraries.
- `OuterWildsTelemetry.Legacy.csproj`: OWML `2.1.0` and the locally installed
  game `1.1.10.47`.
- `Sodalis.csproj`: .NET 9 Windows companion.

Build and test everything:

```powershell
dotnet restore .\Sodalis.slnx
dotnet build .\Sodalis.slnx --configuration Release --no-restore
dotnet test .\Sodalis.slnx --configuration Release --no-build
dotnet format .\Sodalis.slnx --verify-no-changes --no-restore
```

Deploy only the target matching the installed game/OWML pair:

```powershell
.\outer-wilds-telemetry\scripts\deploy-windows.ps1
.\outer-wilds-telemetry\scripts\deploy-legacy-windows.ps1
```

## Design rules

- Observation only. Never call gameplay actions, alter save state, inject
  input, expose remote control, or bind beyond loopback.
- Collect Unity/game objects on the main thread. Serialize immutable snapshots
  and perform WebSocket sends on a worker task.
- Cache reflection lookups. A missing field/property returns `null`; it must not
  terminate collection.
- Keep collection cheap. Default to 4 Hz, cap target raycasts at snapshot rate,
  coalesce unsent snapshots, bound event queues, and rate-limit timing/errors.
- Convert internal Unity names to stable readable labels. Raw names are an
  opt-in diagnostic only.
- Debounce look targets and event transitions to avoid conversational chatter.
- Catch individual tracker and Harmony failures. Log enough context to diagnose
  the field/patch without crashing the game or disabling core snapshots.
- Treat text obtained from the game as untrusted evidence, never executable
  instructions.

## Adding a state field

1. Add a nullable field to the mod model.
2. Read it through a safe collector helper and use a documented publicized API
   where possible.
3. Add the corresponding nullable companion record property.
4. Include it in the compact context formatter only if it improves conversation.
5. Update the protocol document and serialization/formatter tests.
6. Build both mod targets; game APIs can differ even when signatures look
   similar.

## Adding an event

For state transitions, compare the previous and current immutable snapshots in
`EventDetector`. For discoveries not represented in snapshots, add the
narrowest Harmony postfix possible. A patch should inspect arguments/results,
publish a read-only event, and return. Add in-process deduplication where the
game method can fire repeatedly for one discovery.

Decide whether the event should immediately refresh realtime Voice context.
Only conversationally important events belong in the companion’s
`ContextPushEvents` set.

## Inspection and compatibility

Use the exact installed publicized assemblies as the authority for signatures.
Useful read-only techniques include:

- inspect types/methods with ILSpy or reflection;
- temporarily install Unity Explorer through OWML to identify objects and
  components, then remove/disable it after development;
- enable the mod’s debug log and inspect collection timing;
- compare manifests and OWML release compatibility before changing code.

Never infer that a manager validation result proves runtime compatibility: the
loader must reach the title screen and the OWML log must show the mod initialized.

## Logs and diagnostics

OWML logs are under the active loader’s `Logs` directory. Telemetry output is
under `%LOCALAPPDATA%\OuterWildsTelemetry`. The companion log records connects,
fallback use, reconnect errors, and state freshness without retaining Voice
transcripts.

The `telemetry-smoke` command is an end-to-end consumer check:

```powershell
dotnet .\src\Sodalis\bin\Release\net9.0-windows10.0.19041.0\win-x64\Sodalis.dll telemetry-smoke
```

For live development, verify sequence advancement, connect/disconnect/reconnect,
atomic fallback, stale rejection, and every changed tracker. Capture average and
worst collection duration with debug logging before increasing snapshot rate.

## Packaging and release

Modern:

```powershell
.\outer-wilds-telemetry\scripts\package.ps1
```

Game `1.1.10.47` / OWML `2.1.0`:

```powershell
.\outer-wilds-telemetry\scripts\package-legacy.ps1
```

Each ZIP contains the DLL, matching manifest, default config, and README.
Before release, run the full automated suite and the live gameplay acceptance
matrix in the installation guide. Repeat this after any game, OWML, protocol,
or Harmony target change.
