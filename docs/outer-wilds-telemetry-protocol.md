# Outer Wilds telemetry protocol

## Transport and framing

Protocol version `2` sends one UTF-8 JSON envelope per WebSocket message at:

```text
ws://127.0.0.1:27831/telemetry/
```

The server binds only to IPv4 loopback. It is outbound-only: clients receive
state and cannot issue commands. On connection the server sends `hello`, then
the newest coalesced snapshot, complete progress snapshot, and queued events. Slow clients cannot stall the
Unity thread; only the latest snapshot is retained and the event queue is
bounded.

```json
{
  "kind": "snapshot",
  "payload": {
    "protocolVersion": 2,
    "sequence": 42,
    "timestampUtc": "2026-07-27T22:33:56.250Z"
  }
}
```

`kind` is `hello`, `snapshot`, `progress`, or `event`. Unknown kinds and unknown fields
must be ignored. Missing or `null` fields mean unavailable, not false. Clients
must reject unsupported protocol versions and messages larger than 1 MiB.

The fallbacks `current-state.json` and `current-progress.json` contain their
respective envelopes and are written by atomic replacement. `events.jsonl`
contains event envelopes.

## Hello

```json
{
  "kind": "hello",
  "payload": {
    "protocolVersion": 2,
    "modVersion": "0.2.0",
    "gameScene": "SolarSystem",
    "capabilities": [
      "snapshots",
      "events",
      "location",
      "look-target",
      "discoveries",
      "player-progress",
      "file-fallback"
    ]
  }
}
```

## Snapshot

Every snapshot has:

- `protocolVersion`: schema major version.
- `sequence`: monotonically increasing within one mod process.
- `timestampUtc`: capture time in UTC.
- `loopElapsedSeconds`: convenience copy of loop elapsed time.
- `game`: `scene`, `paused`, `inputMode`.
- `loop`: `number`, `elapsedSeconds`, `remainingSeconds`, `timeScale`,
  `endTimesStarted`, `supernovaStarted`.
- `location`: `astroObject`, ordered `sectors`, deepest `sector`, `subsector`,
  optional `area`, `areaBasis`, and `dreamEntryArea`, `insideInterior`,
  `inSpace`, `inDarkBramble`, `onQuantumMoon`,
  `aboardStranger`, `inDreamWorld`, optional `worldPosition` and astro-relative
  `relativePosition`.
- `player`: alive/death state, suit/ship/cockpit state, underwater/zero-g/
  suffocation flags, oxygen/fuel/health percentages, velocity, acceleration,
  Euler rotation, camera forward vector, and flashlight. Ground-contact state
  is intentionally omitted because ordinary jumps created a misleading
  `airborne` conversational cue.
- `ship`: availability, player distance, velocity, damage/destruction/breach/
  reactor state, autopilot state and target, landing mode, and readable damaged
  component names, plus ship oxygen and fuel percentages.
- `tools`: active tool, raised state, held item, signalscope frequency and
  target, probe launch state and position.
- `interaction`: dialogue state, partner and visible text, stable centered
  target category/name/distance, and interaction prompt when available.

Vectors are `{ "x": number, "y": number, "z": number }`. Percentages are
normalized `0..100`. Coordinates are diagnostic context and should normally
be translated into human-readable location names before reaching Mica.
`area` adds district-level positioning when the game's generic sector detector
is too coarse. On the Stranger and in its connected dream regions this is a
nearest-anchor estimate labeled by `areaBasis`; `dreamEntryArea` is the exact
physical green-fire district associated with the current dream entry when
available. These private names do not establish player discovery.

## Player progress

`progress` is a complete, read-only snapshot of the loaded Outer Wilds profile.
It includes an opaque SHA-256 profile key, optional display name, loaded state,
save version, loop counters, launch-code and Eye-completion state, all revealed
ship-log facts with entry/text/read/reveal-order metadata, and known signals and
frequencies.

Unavailable or partially loaded state is `saveLoaded: false`; consumers must
treat it as pending, never as an empty new game. A complete snapshot is sent at
startup, on reconnect, after profile/save/discovery changes, and on a
low-cadence poll. The mod never modifies `PlayerData` or the game save.

## Events

Each event includes `protocolVersion`, unique `eventId`, source `sequence`,
`timestampUtc`, optional `loopElapsedSeconds`, `type`, and a type-specific
`data` object. Transition events are emitted only when state changes.
Discovery patches are deduplicated in-process.

Implemented transition events:

```text
SCENE_LOADED
LOOP_STARTED
LOOP_ENDED
PAUSE_STATE_CHANGED
LOCATION_CHANGED
PLAYER_ENTERED_SHIP
PLAYER_EXITED_SHIP
PLAYER_ENTERED_COCKPIT
PLAYER_EXITED_COCKPIT
SUIT_EQUIPPED
SUIT_REMOVED
ACTIVE_TOOL_CHANGED
ITEM_PICKED_UP
ITEM_DROPPED
LOOK_TARGET_CHANGED
CONVERSATION_STARTED
CONVERSATION_ENDED
PROBE_LAUNCHED
PROBE_RECALLED
PLAYER_DIED
PLAYER_DAMAGED
DREAM_WORLD_ENTERED
DREAM_WORLD_EXITED
MAJOR_WORLD_EVENT
SHIP_COMPONENT_DAMAGED
SHIP_COMPONENT_REPAIRED
```

Implemented discovery/action events:

```text
SHIP_LOG_FACT_REVEALED
SIGNAL_IDENTIFIED
PROBE_PHOTO_TAKEN
NOMAI_TEXT_REVEALED
ITEM_INSERTED
ITEM_REMOVED
```

Event data may contain names, IDs, text excerpts, old/new values, component
names, or the current location. Consumers must not assume every optional key is
present.

## Ordering, reconnects, and freshness

- `sequence` orders snapshots and associates events with their source state.
- A reconnect starts with `hello` and the latest available state and progress; clients
  retain their newest sequence and discard older duplicates.
- The companion deduplicates events by `eventId` and stores at most 64.
- The mod queues at most 128 outbound events and coalesces snapshots.
- The companion retries with bounded exponential backoff from one to ten
  seconds and reads the atomic file when WebSocket is unavailable.
- A state older than the configured freshness window, three seconds by
  default, is not current evidence.
- For a screenshot-grounded turn, the companion selects the closest sample
  from a bounded snapshot history and reports its time delta from the frame.

The companion continues accepting v1 snapshots and events with progress
synchronization disabled. Within v2, optional fields and event types remain
backward-compatible.
