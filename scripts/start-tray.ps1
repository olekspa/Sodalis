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

Write-Host 'Sodalis started. Look for its tray icon; Ctrl+Shift+F9 marks a visual event.'
