[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('start', 'stop')]
    [string]$Action
)

$ErrorActionPreference = 'Stop'
$programRoot = Join-Path $env:LOCALAPPDATA 'Programs\Sodalis\current'
$executable = Join-Path $programRoot 'Sodalis.exe'
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw "Sodalis is not installed at '$executable'."
}

$startInfo = [System.Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = $executable
# Windows PowerShell can silently ignore ProcessStartInfo.ArgumentList.
$startInfo.Arguments = 'mcp'
$startInfo.UseShellExecute = $false
$startInfo.RedirectStandardInput = $true
$startInfo.RedirectStandardOutput = $true
$startInfo.RedirectStandardError = $true
$startInfo.CreateNoWindow = $true

$process = [System.Diagnostics.Process]::new()
$process.StartInfo = $startInfo
$null = $process.Start()
try {
    $initialize = @{
        jsonrpc = '2.0'
        id = 1
        method = 'initialize'
        params = @{
            protocolVersion = '2025-03-26'
            capabilities = @{}
            clientInfo = @{
                name = 'sodalis-expedition-fallback'
                version = '1.0'
            }
        }
    } | ConvertTo-Json -Compress -Depth 8
    $process.StandardInput.WriteLine($initialize)
    $process.StandardInput.Flush()
    $initializeTask = $process.StandardOutput.ReadLineAsync()
    if (-not $initializeTask.Wait(5000)) {
        throw 'Sodalis MCP did not initialize within five seconds.'
    }

    $initialized = @{
        jsonrpc = '2.0'
        method = 'notifications/initialized'
        params = @{}
    } | ConvertTo-Json -Compress -Depth 5
    $toolName = if ($Action -eq 'start') {
        'start_expedition'
    } else {
        'stop_expedition'
    }
    $call = @{
        jsonrpc = '2.0'
        id = 2
        method = 'tools/call'
        params = @{
            name = $toolName
            arguments = @{}
        }
    } | ConvertTo-Json -Compress -Depth 8
    $process.StandardInput.WriteLine($initialized)
    $process.StandardInput.WriteLine($call)
    $process.StandardInput.Flush()

    $timeoutSeconds = if ($Action -eq 'start') { 150 } else { 45 }
    $callTask = $process.StandardOutput.ReadLineAsync()
    if (-not $callTask.Wait($timeoutSeconds * 1000)) {
        throw "$toolName did not return within $timeoutSeconds seconds."
    }

    $reply = $callTask.Result | ConvertFrom-Json
    if ($null -ne $reply.error) {
        throw "$toolName failed: $($reply.error.message)"
    }

    $text = @($reply.result.content |
        Where-Object { $_.type -eq 'text' } |
        ForEach-Object { $_.text })
    if ($reply.result.isError) {
        throw "$toolName failed: $($text -join [Environment]::NewLine)"
    }

    $text
}
finally {
    $process.StandardInput.Close()
    if (-not $process.WaitForExit(3000)) {
        $process.Kill()
        $process.WaitForExit()
    }
    $process.Dispose()
}
