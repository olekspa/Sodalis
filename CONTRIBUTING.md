# Contributing

Contributions are welcome. Keep the telemetry mod read-only, preserve
per-profile isolation, maintain the exact-word `investigate` screenshot
boundary, and do not add API-key requirements or Windows-login autostart.

Run `dotnet test Sodalis.slnx --configuration Release` and the plugin validator
before opening a pull request. Never commit game assemblies, saves, build
outputs, logs, frames, local settings, credentials, or signing material.
