#requires -Version 5.1
<#
.SYNOPSIS
Tests what agents rely on over MCP in an already running Anode seat: a lease that ended during a pause, short waits,
saved screenshots, typing pace, closing a program and Windows' "Open File - Security Warning".
Never starts a seat or activates the parent viewer.
.DESCRIPTION
Hold the desktop lease first, with ANODE_AGENT_ID and ANODE_LEASE_TOKEN set. The script starts its own `anode mcp` under
the same agent ID and lets the lease end once, so ANODE_LEASE_TOKEN is out of date afterwards: run
`anode lease acquire` again to get the new one. scripts\release-check.ps1 does that itself.
Everything it starts, it closes; the files it makes are in -OutputDirectory, apart from one screenshot in Anode's
screenshots folder, which it deletes.
#>
param([string]$Anode = (Join-Path $PSScriptRoot '..\dist\anode.exe'), [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\agent-calls-test'))
$ErrorActionPreference = 'Stop'
$Anode = (Resolve-Path -LiteralPath $Anode).Path
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$utf8 = New-Object Text.UTF8Encoding $false
$checks = New-Object Collections.Generic.List[string]
$warnings = New-Object Collections.Generic.List[string]

function Assert-That($Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Call-Anode([string[]]$Arguments) {
    $text = (& $Anode @Arguments | Out-String)
    if ($LASTEXITCODE -ne 0) { throw "Anode command failed: $($Arguments[0])" }
    if ($text.Trim().StartsWith('{')) { return $text | ConvertFrom-Json }
}
# Asks again until the answer is there or the time is up, and returns it (or nothing).
function Wait-Until([scriptblock]$Ask, [int]$Seconds = 10) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $answer = & $Ask
        if ($answer) { return $answer }
        if ($watch.Elapsed.TotalSeconds -ge $Seconds) { return }
        Start-Sleep -Milliseconds 200
    }
}

# One MCP server over stdio, as an agent's client starts it. Requests go out one at a time.
$server = $null
$requestId = 0
function Send-Mcp([string]$Method, $Params, [switch]$Notification) {
    $request = [ordered]@{ jsonrpc = '2.0'; method = $Method }
    if (-not $Notification) { $script:requestId++; $request.id = $requestId }
    if ($null -ne $Params) { $request.params = $Params }
    $bytes = $utf8.GetBytes((ConvertTo-Json -InputObject $request -Depth 8 -Compress) + "`n")
    $server.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $server.StandardInput.BaseStream.Flush()
    if ($Notification) { return }
    while ($true) {
        $line = $server.StandardOutput.ReadLineAsync()
        Assert-That ($line.Wait(90000)) "MCP did not answer $Method within 90 s."
        Assert-That ($null -ne $line.Result) "The MCP server ended before it answered $Method."
        $reply = $line.Result | ConvertFrom-Json
        if ($reply.id -eq $requestId) { break }
    }
    if ($reply.error) { throw "MCP $Method failed: $($reply.error.message)" }
    return $reply.result
}
# Text: every text block. Data: the structured result, or the JSON a text block begins with when there is none (Anode
# may add a note after it).
function Call-Tool([string]$Name, [hashtable]$Arguments = @{}) {
    $result = Send-Mcp 'tools/call' @{ name = $Name; arguments = $Arguments }
    $blocks = @($result.content | Where-Object { $_.type -eq 'text' } | ForEach-Object { $_.text })
    if ($result.isError) { throw "$Name failed: $($blocks -join ' ')" }
    $data = $result.structuredContent
    if ($null -eq $data) { foreach ($block in $blocks) { if ($block.TrimStart().StartsWith('{')) { $data = $block.Substring(0, $block.LastIndexOf('}') + 1) | ConvertFrom-Json; break } } }
    return [pscustomobject]@{ Text = ($blocks -join "`n"); Data = $data }
}
function Get-Windows([hashtable]$Filter = @{}) { @((Call-Tool 'seat_windows' $Filter).Data.windows | Where-Object { $_ }) }
function Wait-Control([string]$AutomationId, [hashtable]$More = @{}) {
    $wait = @{ windowId = $windowId; automationId = $AutomationId; waitMs = 10000 }
    foreach ($key in $More.Keys) { $wait[$key] = $More[$key] }
    $found = Call-Tool 'seat_wait' $wait
    Assert-That $found.Data.matched "seat_wait did not find $AutomationId$(if ($More.textContains) { " reading '$($More.textContains)'" }) within 10 s."
    return $found
}
function Use-Control($Observation, [string]$AutomationId, [string]$Action, [hashtable]$More = @{}) {
    $control = @($Observation.Data.elements | Where-Object { $_.automationId -eq $AutomationId })[0]
    Assert-That $control "The fixture did not list $AutomationId."
    $use = @{ snapshotId = $Observation.Data.snapshotId; elementId = $control.id; action = $Action }
    foreach ($key in $More.Keys) { $use[$key] = $More[$key] }
    return Call-Tool 'seat_element' $use
}

# A busy PC can answer without the seat's part, so ask again for a few seconds.
$status = $null
$null = Wait-Until { $script:status = Call-Anode @('status', '--json'); $status.state -ne 'ready' -or $status.seat.pid } 5
Assert-That ($status.state -eq 'ready' -and $status.session -ne $status.parentSession) 'An existing verified seat is required.'
Assert-That $status.seat.pid 'The seat did not name its process.'
Assert-That ($env:ANODE_AGENT_ID -and $env:ANODE_LEASE_TOKEN) 'Take the desktop lease first, and set ANODE_AGENT_ID and ANODE_LEASE_TOKEN.'
# The caller supplies the first lease, so this opt-in test never starts a seat. It takes a new one only in check 1.
$null = Call-Anode @('lease', 'renew', '--ttl', '600')

$fixture = $null
$prompted = $false
$savedPath = $null
try {
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = $Anode
    $start.Arguments = 'mcp'
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.StandardOutputEncoding = $utf8
    $server = [Diagnostics.Process]::Start($start)
    $null = Send-Mcp 'initialize' @{ protocolVersion = '2025-11-25'; capabilities = @{}; clientInfo = @{ name = 'anode-live-check'; version = '1' } }
    Send-Mcp 'notifications/initialized' $null -Notification

    # 1. A lease that ended during a pause. The next call takes the free desktop again and runs, once.
    $null = Call-Tool 'seat_lease' @{ action = 'acquire' }
    $line = @((Call-Anode @('lease', 'status')).waiting | Where-Object { $_ } | ForEach-Object { if ($_.agentName) { $_.agentName } else { $_.agentId } })
    Assert-That ($line.Count -eq 0) "Another agent is waiting for the desktop and would get it during this check: $($line -join ', '). Run this again when it has finished."
    $null = Call-Tool 'seat_lease' @{ action = 'renew'; ttlSeconds = 10 }
    $ran = Join-Path $OutputDirectory "ran-$stamp.txt"
    $counter = Join-Path $OutputDirectory "count-$stamp.cmd"
    # %~dp0 is the batch file's own folder: cmd would misread a path with letters outside its code page.
    [IO.File]::WriteAllText($counter, "@echo ran>>`"%~dp0ran-$stamp.txt`"`r`n")
    Start-Sleep -Seconds 12
    $lease = Call-Anode @('lease', 'status')
    Assert-That (-not $lease.ownerAgentId) "The lease was meant to end after 10 s, but $($lease.ownerAgentId) holds the desktop."
    $run = Call-Tool 'seat_run' @{ path = $counter }
    # The new lease lasts 10 s too, less than the waits below. Acquiring takes it again if it has ended by now, but
    # leaves the lifetime of one still held alone; renewing sets it.
    $null = Call-Tool 'seat_lease' @{ action = 'acquire' }
    $null = Call-Tool 'seat_lease' @{ action = 'renew'; ttlSeconds = 600 }
    Assert-That ($run.Text -match 'took a new one') "A call after the lease ended did not say that Anode took a new lease: $($run.Text)"
    Assert-That (Wait-Until { Test-Path -LiteralPath $ran }) 'The program started after the lease ended did not run.'
    Start-Sleep -Seconds 2
    $times = @([IO.File]::ReadAllLines($ran)).Count
    Assert-That ($times -eq 1) "The program started after the lease ended ran $times times, not once."
    $checks.Add('a call after the lease ended took a new one and ran once')
    # The CLI commands below need the new lease's token; the same agent ID gets it back.
    $env:ANODE_LEASE_TOKEN = (Call-Anode @('lease', 'acquire')).leaseToken

    # 2. A screenshot saved as a file. SHA-256 through .NET: Get-FileHash can be missing under a PowerShell 7 parent.
    $shot = Call-Tool 'seat_screenshot' @{ saveAs = "anode-live-check-$stamp.png"; maxWidth = 640 }
    if ($shot.Text -match "Saved to (.+?anode-live-check-$stamp\.png)") { $savedPath = $Matches[1] } # deleted at the end, also after a failure
    Assert-That ($shot.Text -match 'Saved to (.+) \((\d+) bytes, SHA-256 ([0-9a-f]{64})\)') "seat_screenshot did not say where it saved the file: $($shot.Text)"
    $savedPath, $savedBytes, $savedHash = $Matches[1], [int]$Matches[2], $Matches[3]
    $bytes = [IO.File]::ReadAllBytes($savedPath)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = -join ($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') }) } finally { $sha.Dispose() }
    Assert-That ($bytes.Length -eq $savedBytes -and $hash -eq $savedHash -and $bytes[1] -eq 0x50 -and $bytes[2] -eq 0x4E -and $bytes[3] -eq 0x47) `
        "The saved screenshot does not match its reply: $($bytes.Length) bytes, SHA-256 $hash."
    $checks.Add('a screenshot was saved as the file its reply names')

    # 3. seat_wait with reply "match" returns only the control, which can be acted on.
    $launched = (Call-Tool 'seat_run' @{ path = $Anode; args = @('__desktop-fixture') }).Data
    Assert-That $launched.pid "seat_run did not name the fixture's process: $($launched | ConvertTo-Json -Compress)"
    Assert-That ($launched.session -eq $status.session) 'The fixture started in the wrong session.'
    $fixture = Get-Process -Id ([int]$launched.pid)
    $null = $fixture.Handle # keeps the process ID from being used again
    $window = Wait-Until { @(Get-Windows @{ pid = $fixture.Id })[0] } 15
    Assert-That $window 'The fixture did not open its window.'
    $windowId = $window.windowId
    $whole = Wait-Control 'ApplyNote'
    $short = Wait-Control 'ApplyNote' @{ reply = 'match' }
    Assert-That (@($short.Data.elements).Count -eq 1 -and $short.Data.omittedElements -gt 0 -and $short.Text.Length -lt $whole.Text.Length) `
        "seat_wait with reply match returned $(@($short.Data.elements).Count) control(s) in $($short.Text.Length) characters; the whole window took $($whole.Text.Length)."
    $null = Use-Control $short 'ApplyNote' 'invoke'
    $null = Wait-Control 'Result' @{ textContains = 'Applied: Initial draft'; reply = 'match' }
    $checks.Add('a short wait returned one control, and pressing it worked')

    # 4. The CLI's typing pace. 18 characters 100 ms apart take 1.7 s; at the usual 15 ms, a quarter of a second.
    $typed = 'Anode types slower'
    $blocker = (Call-Anode @('capabilities', '--no-capture', '--json')).input.warning
    if ($blocker) { $warnings.Add("typing was not tested: $blocker") }
    else {
        $null = Call-Tool 'seat_window' @{ windowId = $windowId; action = 'focus' }
        $null = Use-Control (Wait-Control 'DraftNote') 'DraftNote' 'set_value' @{ value = '' }
        $null = Use-Control (Wait-Control 'DraftNote') 'DraftNote' 'focus'
        $typing = Call-Anode @('type', '--per-char-ms', '100', $typed)
        $null = Wait-Control 'DraftNote' @{ textContains = $typed; reply = 'match' }
        # Anode's own time, without the start of anode.exe, which can hide a pace that is too fast.
        Assert-That ($typing.typed -eq 18 -and $typing.perCharMs -eq 100 -and $typing.elapsedMs -ge 1700) `
            "anode type --per-char-ms 100 did not type 18 characters 100 ms apart: $($typing | ConvertTo-Json -Compress)"
        $checks.Add('anode type kept the pace it was given')
    }

    # 5. Closing a program, and asking again once it has gone.
    $null = Call-Tool 'seat_kill_process' @{ pid = $fixture.Id }
    Assert-That ($fixture.WaitForExit(5000)) 'seat_kill_process did not close the fixture.'
    $again = Call-Tool 'seat_kill_process' @{ pid = $fixture.Id }
    Assert-That ($again.Data.alreadyExited -eq $true) "Closing a program that had already gone answered: $($again.Text)"
    $checks.Add('a program was closed, and closing it again said that it had already gone')

    # 6. Run in Windows' "Open File - Security Warning", which a file marked as downloaded shows.
    $opened = Join-Path $OutputDirectory "opened-$stamp.txt"
    $downloaded = Join-Path $OutputDirectory "downloaded-$stamp.cmd"
    [IO.File]::WriteAllText($downloaded, "@echo ran> `"%~dp0opened-$stamp.txt`"`r`n")
    Set-Content -LiteralPath $downloaded -Stream 'Zone.Identifier' -Value "[ZoneTransfer]`r`nZoneId=3"
    # The seat host starts the program, so the warning is its window. No other program's dialog is ever touched.
    $before = @(Get-Windows @{ pid = [int]$status.seat.pid } | ForEach-Object { $_.windowId })
    $findWarning = { @(Get-Windows @{ pid = [int]$status.seat.pid } | Where-Object { $_.className -eq '#32770' -and $_.windowId -notin $before })[0] }
    $prompted = $true
    $null = Call-Tool 'seat_run' @{ path = $downloaded }
    $warning = Wait-Until $findWarning
    if (-not $warning -and (Test-Path -LiteralPath $opened)) { $warnings.Add('Windows opened a file marked as downloaded without its security warning, so Run was not tested') }
    else {
        Assert-That $warning "Windows' security warning for a downloaded file did not appear."
        # A new dialog can list its controls late. Run comes before Cancel, and both are named in Windows' language.
        $seen = Wait-Until {
            $look = Call-Tool 'seat_observe' @{ windowId = $warning.windowId; includeScreenshot = $false }
            $first = @($look.Data.elements | Where-Object { $_.className -eq 'Button' -and $_.actions -contains 'invoke' })[0]
            if ($first) { [pscustomobject]@{ Data = $look.Data; Button = $first } }
        } 5
        Assert-That $seen "The security warning '$($warning.title)' listed no button."
        $button = $seen.Button
        $pressed = Call-Tool 'seat_element' @{ snapshotId = $seen.Data.snapshotId; elementId = $button.id; action = 'invoke' }
        Assert-That (Wait-Until { Test-Path -LiteralPath $opened }) "Pressing '$($button.name)' in '$($warning.title)' did not start the program: $($pressed.Text)"
        if ($pressed.Data.dialogOpen) { $warnings.Add('Run started the program, but its dialog took more than half a second to close') }
        $checks.Add("Run in Windows' security warning started the program")
    }
    $prompted = $false

    foreach ($warning in $warnings) { Write-Warning $warning }
    [pscustomobject]@{ passed = $true; session = $status.session; checks = $checks.ToArray(); warnings = $warnings.ToArray() } |
        ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $OutputDirectory 'result.json')
} finally {
    # Each step on its own: one that fails must not skip the rest or hide the error that ended the test.
    if ($prompted) {
        try { $left = Wait-Until $findWarning 3; if ($left) { $null = Call-Tool 'seat_window' @{ windowId = $left.windowId; action = 'close' } } }
        catch { Write-Warning "Windows' security warning may still be open in the seat: $_" }
    }
    if ($fixture) { try { if (-not $fixture.HasExited) { $fixture.Kill() }; $fixture.Dispose() } catch { Write-Warning "The test window may still be open in the seat: $_" } }
    if ($savedPath) { try { if (Test-Path -LiteralPath $savedPath) { Remove-Item -LiteralPath $savedPath -Force } } catch { Write-Warning "The screenshot $savedPath was not deleted: $_" } }
    if ($server) {
        # With a fixed agent ID the lease outlives the server, so the caller can go on with it.
        try { $server.StandardInput.Close(); if (-not $server.WaitForExit(5000)) { $server.Kill() }; $server.Dispose() }
        catch { Write-Warning "The MCP server this test started may still be running: $_" }
    }
}
