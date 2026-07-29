$ErrorActionPreference = 'Stop'
$programRoot = Join-Path $env:LOCALAPPDATA 'Programs\Sodalis\current'
$executable = Join-Path $programRoot 'Sodalis.exe'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw "Sodalis is not installed at '$executable'. Install the latest Windows release from https://github.com/olekspa/Sodalis/releases."
}

& $executable mcp
exit $LASTEXITCODE
