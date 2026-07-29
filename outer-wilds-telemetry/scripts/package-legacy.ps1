param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path $PSScriptRoot -Parent
$project = Join-Path $projectRoot "src\OuterWildsTelemetry\OuterWildsTelemetry.Legacy.csproj"
$output = Join-Path $projectRoot "src\OuterWildsTelemetry\bin\Legacy\$Configuration"
$packageDirectory = Join-Path $projectRoot "artifacts"
$packagePath = Join-Path $packageDirectory "Sodalis.OuterWildsTelemetry-owml-2.1.0.zip"

dotnet build $project --configuration $Configuration
if ($LASTEXITCODE -ne 0) {
    throw "Legacy telemetry mod build failed."
}

New-Item -ItemType Directory -Path $packageDirectory -Force | Out-Null
$staging = Join-Path $packageDirectory "package-legacy"
if (Test-Path -LiteralPath $staging) {
    Remove-Item -LiteralPath $staging -Recurse -Force
}
New-Item -ItemType Directory -Path $staging | Out-Null
Copy-Item -LiteralPath (Join-Path $output "OuterWildsTelemetry.dll") -Destination $staging
Copy-Item -LiteralPath (Join-Path $projectRoot "manifest-legacy.json") `
    -Destination (Join-Path $staging "manifest.json")
Copy-Item -LiteralPath (Join-Path $projectRoot "default-config.json") -Destination $staging
Copy-Item -LiteralPath (Join-Path $projectRoot "README.md") -Destination $staging
Compress-Archive -Path (Join-Path $staging "*") -DestinationPath $packagePath -Force
Remove-Item -LiteralPath $staging -Recurse -Force
Write-Host "Created '$packagePath'."
