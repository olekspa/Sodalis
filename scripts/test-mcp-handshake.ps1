[CmdletBinding()]
param(
    [string]$ExecutablePath = (
        Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\Sodalis\Sodalis.exe'
    )
)

$ErrorActionPreference = 'Stop'
$resolvedExecutable = (Resolve-Path -LiteralPath $ExecutablePath).Path
$startInfo = [System.Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = $resolvedExecutable
# Windows PowerShell's ProcessStartInfo.ArgumentList can silently fail to pass
# arguments on older runtimes. Use the explicit Arguments string so this probe
# can never fall through to Sodalis's normal tray/setup mode.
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
    $launched = $null
    $processDeadline = [DateTimeOffset]::UtcNow.AddSeconds(2)
    while (
        $null -eq $launched `
        -and [DateTimeOffset]::UtcNow -lt $processDeadline
    ) {
        $launched = Get-CimInstance Win32_Process `
            -Filter "ProcessId=$($process.Id)"
        if ($null -eq $launched) {
            Start-Sleep -Milliseconds 50
        }
    }
    $wrongMode = ($null -eq $launched) `
        -or ($launched.ExecutablePath -ne $resolvedExecutable) `
        -or ($launched.CommandLine -notmatch '(?i)(?:^|\s)mcp(?:\s|$)')
    if ($wrongMode) {
        throw 'The MCP probe did not start with the required mcp argument.'
    }

    $initialize = @{
        jsonrpc = '2.0'
        id = 1
        method = 'initialize'
        params = @{
            protocolVersion = '2025-03-26'
            capabilities = @{}
            clientInfo = @{
                name = 'sodalis-build-check'
                version = '1.0'
            }
        }
    } | ConvertTo-Json -Compress -Depth 8
    $process.StandardInput.WriteLine($initialize)
    $process.StandardInput.Flush()
    $initializeTask = $process.StandardOutput.ReadLineAsync()
    if (-not $initializeTask.Wait(5000)) {
        throw 'Sodalis MCP did not return an initialize response within five seconds.'
    }
    $initializeReply = $initializeTask.Result | ConvertFrom-Json

    $initialized = @{
        jsonrpc = '2.0'
        method = 'notifications/initialized'
        params = @{}
    } | ConvertTo-Json -Compress -Depth 5
    $toolsList = @{
        jsonrpc = '2.0'
        id = 2
        method = 'tools/list'
        params = @{}
    } | ConvertTo-Json -Compress -Depth 5
    $process.StandardInput.WriteLine($initialized)
    $process.StandardInput.WriteLine($toolsList)
    $process.StandardInput.Flush()
    $toolsTask = $process.StandardOutput.ReadLineAsync()
    if (-not $toolsTask.Wait(5000)) {
        throw 'Sodalis MCP did not return tools/list within five seconds.'
    }
    $toolsReply = $toolsTask.Result | ConvertFrom-Json
    $toolNames = @($toolsReply.result.tools.name)
    $missingLifecycleTools =
        ($toolNames -notcontains 'start_expedition') `
        -or ($toolNames -notcontains 'stop_expedition')
    if ($missingLifecycleTools) {
        throw 'Sodalis MCP did not expose the required expedition lifecycle tools.'
    }

    [pscustomobject]@{
        Protocol = $initializeReply.result.protocolVersion
        ToolCount = $toolNames.Count
        HasStart = $true
        HasStop = $true
    }
}
finally {
    $process.StandardInput.Close()
    if (-not $process.WaitForExit(3000)) {
        $process.Kill()
        $process.WaitForExit()
    }
    $process.Dispose()
}
