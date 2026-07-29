# Install Sodalis with the ChatGPT Windows app

This is the authoritative installation and recovery runbook for a ChatGPT or
Codex agent helping someone install Sodalis from
[`olekspa/Sodalis`](https://github.com/olekspa/Sodalis).

Sodalis is a local Windows companion. It uses the player's own signed-in
ChatGPT/Codex account and legitimate Outer Wilds installation. It does **not**
need an OpenAI API key.

The installation request must run in a **local Codex task** with permission to
work on that PC. An ordinary ChatGPT web/mobile conversation cannot download
and launch a Windows installer or verify local files. If the current chat has
no local filesystem or command capability, provide this guide to a local Codex
task instead of pretending to install it remotely.

## Short prompt for the user

Open a local Codex task in the ChatGPT Windows app and paste:

> Install Sodalis from https://github.com/olekspa/Sodalis. Read
> INSTALL_WITH_CHATGPT.md completely and follow it. Use the newest non-draft
> prerelease, verify SHA256SUMS.txt before running anything, ask before launching
> the installer or changing my Codex plugins, and do not request an API key.
> Finish by verifying the Sodalis tools, then tell me to restart the app if
> required.

The agent must follow the instructions below rather than improvising an
installation from source.

## Instructions for the installing agent

### Safety and authorization

1. Confirm the computer is Windows 10/11 and that the user has a legitimate
   Steam or Epic installation of Outer Wilds.
2. Do not request, create, print, or store an OpenAI API key. Sodalis uses the
   account already signed into the ChatGPT/Codex app.
3. Do not download game binaries, game saves, proprietary game assemblies, user
   memories, or another player's configuration.
4. Obtain explicit confirmation before:
   - launching the unsigned installer;
   - approving a Windows SmartScreen exception;
   - adding the GitHub marketplace or enabling the plugin.
5. Never disable antivirus, SmartScreen, PowerShell security, or certificate
   validation. Never install Sodalis as Administrator; it is a per-user app.
6. Do not create Windows-login autostart, a service, a scheduled task, a
   registry Run key, or a Startup-folder entry.
7. Treat an unavailable Outer Wilds save as pending. Never reset data because a
   profile temporarily appears empty.

### 1. Select and verify the release

Use the newest non-draft prerelease from the repository's
[Releases page](https://github.com/olekspa/Sodalis/releases). It must contain:

- `Sodalis-Setup-<version>.exe`
- `Sodalis.OuterWildsTelemetry.zip`
- `SHA256SUMS.txt`

Prefer a purpose-built GitHub connector or `gh` when available. Otherwise,
download from the browser-visible `github.com/olekspa/Sodalis/releases` page.
Do not use mirrors, search-result download links, or third-party package sites.

Verify the installer before launching it. Example PowerShell, after replacing
the paths with the actual downloaded files:

```powershell
$downloads = Join-Path $env:USERPROFILE 'Downloads'
$checksums = Get-Content (Join-Path $downloads 'SHA256SUMS.txt')
$installer = Get-ChildItem $downloads -Filter 'Sodalis-Setup-*.exe' |
    Sort-Object LastWriteTimeUtc -Descending |
    Select-Object -First 1
$actual = (Get-FileHash $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$expectedLine = $checksums |
    Where-Object { $_ -match ([regex]::Escape($installer.Name) + '$') } |
    Select-Object -First 1
if (-not $expectedLine) { throw 'The installer is absent from SHA256SUMS.txt.' }
$expected = ($expectedLine -split '\s+', 2)[0].ToLowerInvariant()
if ($actual -ne $expected) { throw 'Sodalis installer checksum mismatch.' }
```

Stop immediately on a missing or mismatched checksum. Report the exact filenames
without running the installer.

### 2. Run the installer interactively

After user confirmation, launch the verified installer without elevation.

The first public betas are unsigned. SmartScreen may identify the publisher as
unknown. Explain that this is expected for the beta, show the verified checksum,
and let the user decide whether to continue. Do not click through silently.

During installation:

1. Keep the default per-user installation path.
2. Leave expedition data preservation enabled.
3. With explicit user consent, select the task that adds `olekspa/Sodalis` as a
   Codex marketplace and opens the Sodalis plugin page.
4. Complete the Sodalis setup wizard:
   - if the matching game and OWML executables are detected, setup completes
     automatically with no file prompt;
   - otherwise accept a detected valid Outer Wilds executable or select
     `OuterWilds.exe`;
   - accept the compatible detected `OWML.Launcher.exe` or select it;
   - keep Windows default microphone/playback unless the user wants a specific
     device;
   - no virtual-audio cable is required or supported.
5. Do not import anybody else's profile data. Existing Outer Wilds progress is
   discovered read-only after that profile is loaded in game.

The supported marketplace command is:

```powershell
codex plugin marketplace add olekspa/Sodalis
```

Adding a marketplace is not proof that the plugin is installed or enabled.
Current Codex guidance uses the Plugins Directory for that final action. Open
the Sodalis plugin page, let the user select **Install** or **Enable**, restart
the ChatGPT/Codex Windows app, and begin a new task. Do not claim success from
the marketplace command alone.

### 3. Verify the installation

After the app restart, verify in this order:

1. The Sodalis plugin is shown as installed and enabled.
2. The `sodalis` MCP server is connected.
3. Its tool list includes at minimum:
   - `start_expedition`
   - `stop_expedition`
   - `expedition_progress`
   - `record_discovery`
   - `remember_traveler_detail`
4. `%LOCALAPPDATA%\Programs\Sodalis\current\Sodalis.exe` exists.
5. Starting an expedition launches through OWML, receives current telemetry,
   resolves and synchronizes the player-progress profile before Voice starts,
   and produces exactly one greeting grounded in that profile's recent journal.

Do not treat a successful installer exit, MCP handshake, or telemetry socket by
itself as complete gameplay acceptance. The final check is a loaded Outer Wilds
profile followed by a working owned-Voice greeting.

### 4. Commands the user can say

In a new task with the Sodalis plugin enabled:

- **“Start expedition.”** Starts/restores the tray, launches Outer Wilds through
  OWML, waits for current telemetry and the active profile, restores that
  profile's Mica memory, and starts owned Voice. The user may still need to click
  **Resume Expedition** in the game.
- **“Stop expedition.”** Stops owned Voice and expedition audio, closes Outer
  Wilds, shuts down capture/telemetry, and exits the tray. It preserves the game
  save and all profile memories.
- **“Investigate.”** During an active expedition, this exact word allows one
  fresh high-detail screenshot. Similar words do not.

Starting a different Outer Wilds profile automatically switches to that
profile's isolated progress, journal, and companion memory. It must never reuse
another profile's relationship memory or expedition history.

### 5. Reconfigure or repair

For path or audio-device changes, stop the expedition first and run:

```powershell
& "$env:LOCALAPPDATA\Programs\Sodalis\current\Sodalis.exe" setup
```

Validate afterward:

```powershell
& "$env:LOCALAPPDATA\Programs\Sodalis\current\Sodalis.exe" setup-validate
if ($LASTEXITCODE -ne 0) { throw 'Sodalis setup validation failed.' }
```

For plugin failures, diagnose layer by layer:

1. Confirm the marketplace exists with `codex plugin marketplace list`.
2. Refresh it with `codex plugin marketplace upgrade sodalis`.
3. Confirm the plugin is installed/enabled in the Plugins Directory.
4. Restart the app and start a new task.
5. Confirm the portable launcher can find
   `%LOCALAPPDATA%\Programs\Sodalis\current\Sodalis.exe`.
6. Re-run the setup wizard for missing Outer Wilds or OWML paths.

Do not edit `active-profile.json`, progress JSON, journals, or the Outer Wilds
save as a repair technique.

### 6. Updates and removal

Sodalis may notify the user about a newer GitHub release. It never installs an
update silently. Repeat checksum verification before approving a new installer.

Upgrades and uninstall preserve `%LOCALAPPDATA%\Sodalis` by default. The tray's
confirmed **Reset companion data for current profile** action resets only
Sodalis data for that active profile, retains a timestamped backup, and never
touches the Outer Wilds save.

## Installation completion report

The installing agent should finish with a short factual report:

- release version and official GitHub URL;
- installer checksum result;
- detected Steam/Epic game and OWML paths, without exposing unrelated user
  directories;
- whether the marketplace was added;
- whether the plugin is installed and enabled;
- whether an app restart/new task is still required;
- whether `start_expedition` and `stop_expedition` are visible;
- any step that still requires the user.

Never report installation, plugin enablement, Voice connection, or profile
synchronization as successful unless that specific state was observed.
