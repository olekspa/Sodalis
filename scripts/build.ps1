[CmdletBinding()]
param(
    [switch]$SkipTests,
    [string]$BuildVersion
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $projectRoot 'Sodalis.slnx'
$project = Join-Path $projectRoot 'src\Sodalis\Sodalis.csproj'
$output = Join-Path $projectRoot 'artifacts\sodalis'

Push-Location $projectRoot
try {
    dotnet restore $solution
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet restore failed with exit code $LASTEXITCODE"
    }

    if (-not $SkipTests) {
        dotnet test $solution --no-restore --configuration Release
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet test failed with exit code $LASTEXITCODE"
        }
    }

    $publishArguments = @(
        'publish',
        $project,
        '--configuration', 'Release',
        '--runtime', 'win-x64',
        '--self-contained', 'true',
        '--output', $output,
        '-p:PublishSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true'
    )
    if (-not [string]::IsNullOrWhiteSpace($BuildVersion)) {
        $publishArguments += "-p:Version=$BuildVersion"
    }

    dotnet @publishArguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE"
    }

    $executable = Join-Path $output 'Sodalis.exe'
    if (-not (Test-Path -LiteralPath $executable)) {
        throw "Publish completed without producing $executable"
    }

    & (Join-Path $PSScriptRoot 'test-mcp-handshake.ps1') `
        -ExecutablePath $executable
    if ($LASTEXITCODE -ne 0) {
        throw "MCP handshake failed with exit code $LASTEXITCODE"
    }

    Write-Host "Sodalis published to $executable"
    Write-Host 'For Voice, install or refresh the personal sodalis plugin, then start a new Voice task.'
    Write-Host 'Mica can launch the tray on demand during an expedition; .\scripts\start-tray.ps1 and the Desktop shortcut remain manual fallbacks.'
    Write-Host 'Sodalis does not register itself to start when Windows signs in.'
}
finally {
    Pop-Location
}
