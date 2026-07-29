$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$plugin = Join-Path $root 'plugins\sodalis'
$manifestPath = Join-Path $plugin '.codex-plugin\plugin.json'
$mcpPath = Join-Path $plugin '.mcp.json'
$marketplacePath = Join-Path $root '.agents\plugins\marketplace.json'

foreach ($path in @($manifestPath, $mcpPath, $marketplacePath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing plugin file: $path"
    }
    Get-Content -LiteralPath $path -Raw | ConvertFrom-Json | Out-Null
}

$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.name -ne 'sodalis' -or $manifest.mcpServers -ne './.mcp.json') {
    throw 'Plugin manifest name or MCP declaration is invalid.'
}

$mcpText = Get-Content -LiteralPath $mcpPath -Raw
if ($mcpText -match '[A-Z]:\\' -or $mcpText -match 'Users[\\/]') {
    throw 'Plugin MCP configuration contains an absolute machine path.'
}

$marketplace = Get-Content -LiteralPath $marketplacePath -Raw | ConvertFrom-Json
$entry = $marketplace.plugins | Where-Object name -eq 'sodalis'
if ($null -eq $entry -or $entry.source.path -ne './plugins/sodalis') {
    throw 'Marketplace does not point to ./plugins/sodalis.'
}

Write-Host 'Sodalis plugin and marketplace validation passed.'
