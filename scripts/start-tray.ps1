[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$executable = Join-Path $projectRoot 'artifacts\sodalis\Sodalis.exe'

if (-not (Test-Path -LiteralPath $executable)) {
    throw "Sodalis has not been published. Run .\scripts\build.ps1 first."
}

Start-Process `
    -FilePath $executable `
    -ArgumentList @('tray') `
    -WorkingDirectory $projectRoot `
    -WindowStyle Hidden

Write-Host 'Sodalis started. Use the tray for status, owned Voice, or a diagnostic capture.'
