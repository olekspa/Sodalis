# Sodalis Outer Wilds Telemetry

An OWML mod that exposes local, read-only game-state snapshots and important
events to the Sodalis companion. It binds only to `127.0.0.1`, performs no
gameplay actions, and also writes an atomic JSON fallback under
`%LOCALAPPDATA%\OuterWildsTelemetry`.
