param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OwmlPath = "$env:APPDATA\OuterWildsModManager\OWML-2.1.0"
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path $PSScriptRoot -Parent
$project = Join-Path $projectRoot "src\OuterWildsTelemetry\OuterWildsTelemetry.Legacy.csproj"
$output = Join-Path $projectRoot "src\OuterWildsTelemetry\bin\Legacy\$Configuration"
$target = Join-Path $OwmlPath "Mods\Sodalis.OuterWildsTelemetry"

if (-not (Test-Path -LiteralPath (Join-Path $OwmlPath "OWML.Launcher.exe"))) {
    throw "Legacy OWML 2.1.0 is not installed at '$OwmlPath'."
}

dotnet build $project --configuration $Configuration
if ($LASTEXITCODE -ne 0) {
    throw "Legacy telemetry mod build failed."
}

New-Item -ItemType Directory -Path $target -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $output "OuterWildsTelemetry.dll") -Destination $target -Force
Copy-Item -LiteralPath (Join-Path $projectRoot "manifest-legacy.json") `
    -Destination (Join-Path $target "manifest.json") -Force
Copy-Item -LiteralPath (Join-Path $projectRoot "default-config.json") -Destination $target -Force
Copy-Item -LiteralPath (Join-Path $projectRoot "README.md") -Destination $target -Force

$configPath = Join-Path $target "config.json"
if (-not (Test-Path -LiteralPath $configPath)) {
    Copy-Item -LiteralPath (Join-Path $projectRoot "default-config.json") -Destination $configPath
}

Write-Host "Deployed legacy-compatible telemetry to '$target'."
