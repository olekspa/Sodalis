[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot

Push-Location $projectRoot
try {
    dotnet restore .\Sodalis.slnx
    dotnet build .\Sodalis.slnx --configuration Release --no-restore
    dotnet test .\Sodalis.slnx --configuration Release --no-build
}
finally {
    Pop-Location
}
