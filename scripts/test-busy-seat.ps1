#requires -Version 5.1
<#
.SYNOPSIS
Time a dev seat's CLI calls during CPU load (#158). Outputs one JSON report, never a window list or log.
.DESCRIPTION
By default use an existing hidden dev seat and the caller's lease. -ColdStart takes a separate lease,
which starts a hidden dev seat and leaves it running. Never stops a seat or changes the viewer.
-LoadThreads opts into at most 30 seconds of low-priority work. -DryRun stubs both Anode and the load.
#>
param(
    [string]$Anode,
    [switch]$ColdStart,
    [ValidateRange(0,32)][int]$LoadThreads = 0,
    [switch]$DryRun,
    [ValidateSet('startup','waiting','channel','windows','windows-pending','inspect','quiet',
        'stale-id','existing-seat','unverified-seat','missing-seat','duplicate-seat')][string]$DryRunCase
)
$ErrorActionPreference = 'Stop'
if ($DryRunCase -and !$DryRun) { throw '-DryRunCase requires -DryRun.' }
if (!$ColdStart -and $DryRunCase -in 'startup','stale-id','existing-seat','unverified-seat','missing-seat','duplicate-seat') {
    throw 'Use -ColdStart for a startup or seat preflight case.'
}
if (!$DryRun) {
    if (!$Anode) { throw 'Pass -Anode with a freshly built anode.exe.' }
    $Anode = (Resolve-Path -LiteralPath $Anode).Path
    if ([IO.Path]::GetFileName($Anode) -ne 'anode.exe') { throw 'Pass anode.exe directly.' }
    $product = (Get-Item -LiteralPath $Anode).VersionInfo.ProductVersion
    if ($product -notmatch '^(\d+\.\d+\.\d+)(\+|$)' -or [version]$Matches[1] -lt [version]'0.11.6') { throw 'Use a 0.11.6 or newer build.' }
    $version = $Matches[1]
    if ($LoadThreads -gt [Math]::Max(0, [Environment]::ProcessorCount - 2)) { throw 'Leave at least two logical processors free.' }
    # The threads belong to this process. Each checks its own deadline even if PowerShell is interrupted.
    if (!('AnodeBusySeat' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
public sealed class AnodeBusySeat {
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    public static long[] Read() {
        long idle, kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user)) throw new InvalidOperationException();
        return new long[] { idle, kernel + user };
    }
    readonly Stopwatch clock = Stopwatch.StartNew();
    public volatile bool Stop;
    public AnodeBusySeat(int threads) {
        for (int i = 0; i < threads; i++) {
            var worker = new Thread(() => {
                while (!Stop && clock.ElapsedMilliseconds < 30000) Thread.SpinWait(10000);
            });
            worker.IsBackground = true;
            worker.Priority = ThreadPriority.Lowest;
            worker.Start();
        }
    }
}
'@
    }
}

$mode = if ($ColdStart) { 'cold' } else { 'reuse' }
$agent = $env:ANODE_AGENT_ID
$token = $env:ANODE_LEASE_TOKEN
if ($DryRun) { $version = '0.0.0'; $agent = 'mock'; $token = 'mock-token'; $Anode = 'mock\anode.exe' }
if ($ColdStart) { $agent = 'busy-' + [Guid]::NewGuid().ToString('N'); $token = $null }
$parent = [Diagnostics.Process]::GetCurrentProcess().SessionId
$samples = New-Object Collections.Generic.List[object]
$report = [ordered]@{
    dryRun = [bool]$DryRun; mode = $mode; loadThreads = $LoadThreads; version = $version
    outcome = 'failed'; failure = $null; fixtureClosed = $null; leaseReleased = $null; samples = $samples
}
$load = $fixture = $fixtureStarted = $window = $null
$phase = 'preflight'
$pendingSeen = $false
function Fail-Check([string]$Reason) {
    if (!$report.failure) { $report.failure = $Reason }
    throw 'Busy seat check failed.'
}

# Test doubles exercise the same lease, observation, failure and cleanup paths without touching a seat.
function Get-Stub([string]$Step, [string[]]$Words) {
    if ($Step -eq $DryRunCase) { Fail-Check "$Step-timeout" }
    switch ($Words[0]) {
        'doctor' {
            $checks = @(@{ name = 'Apps on your desktop'; state = 'pass' })
            $seat = @{ name = 'Existing seat'; state = 'pass'; detail = 'none' }
            switch ($DryRunCase) {
                'stale-id' { $seat.detail = 'none (Windows retained child ID 42, but that session is absent)' }
                'existing-seat' { $seat.detail = 'child session 42 exists' }
                'unverified-seat' { $seat.state = 'warn'; $seat.detail = 'Windows reports child ID 42; could not verify whether that session exists' }
                'duplicate-seat' { $checks += $seat }
            }
            if ($DryRunCase -ne 'missing-seat') { $checks += $seat }
            @{ checks = $checks }
        }
        'status' { @{ state = 'ready'; channel = $(if ($DryRunCase -eq 'channel') {'main'} else {'dev'})
            session = $parent + 1; parentSession = $parent; agentReady = $true; viewerVisible = $false; seat = @{ pid = 42 } } }
        'lease' {
            if (!$ColdStart -and $Words[1] -in 'acquire','release') { Fail-Check 'unexpected-lease-change' }
            @{ ownerAgentId = $agent; leaseToken = 'mock-token'; waiting = @($DryRunCase | Where-Object { $_ -eq 'waiting' }) }
        }
        'run' {
            if (($Words -join ' ') -ne "run $Anode --channel dev __desktop-fixture") { Fail-Check 'unexpected-launch' }
            @{ pid = 77; session = $parent + 1; agentId = $agent }
        }
        'windows' {
            if ($DryRunCase -eq 'windows-pending' -and !$pendingSeen) { $script:pendingSeen = $true; return @{ windows = @() } }
            @{ windows = @(@{ windowId = 'w_123456789abc'; pid = 77 }) }
        }
        'inspect' { @{ elements = @(@{ automationId = 'DraftNote' }) } }
        'capabilities' { @{ session = $parent + 1; version = '0.0.0'; capture = @{ tested = $false } } }
        'window' { if ($Words[2] -ne 'close') { Fail-Check 'unexpected-window-action' } }
        'ps' { if (($Words -join ' ') -ne 'ps kill 77') { Fail-Check 'unexpected-process' } }
        default { Fail-Check 'unexpected-command' }
    }
}

# All commands, including the child fixture, select dev explicitly. Pass credentials only to that client.
function Invoke-Dev([string]$Step, [string[]]$Words) {
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = $Anode
    $start.Arguments = '--channel dev ' + (($Words | ForEach-Object { '"' + $_ + '"' }) -join ' ')
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.EnvironmentVariables['ANODE_CHANNEL'] = 'dev'
    $start.EnvironmentVariables['ANODE_AGENT_ID'] = $agent
    $start.EnvironmentVariables.Remove('ANODE_AGENT_NAME')
    $start.EnvironmentVariables.Remove('ANODE_LEASE_TOKEN')
    if ($token) { $start.EnvironmentVariables['ANODE_LEASE_TOKEN'] = $token }
    if ($DryRun) { return Get-Stub $Step $Words }
    $client = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $client.StandardOutput.ReadToEndAsync()
        $stderr = $client.StandardError.ReadToEndAsync()
        $limit = if ($Step -eq 'startup') { 190000 } else { 65000 }
        if (!$client.WaitForExit($limit)) {
            $client.Kill() # Only this CLI process. Never repeat a start whose outcome is unknown.
            Fail-Check "$Step-client-timeout"
        }
        if (![Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($stdout,$stderr), 2000)) { Fail-Check "$Step-output-timeout" }
        if ($client.ExitCode -ne 0) {
            $kind = switch -Regex ($stderr.Result) {
                'host never answered|host started but did not answer' { 'host-silent'; break }
                'timed out|within \d+ seconds|took longer|in time' { 'timeout'; break }
                'signing in|sign-in' { 'sign-in'; break }
                default { "exit-$($client.ExitCode)" }
            }
            Fail-Check "$Step-$kind"
        }
        return $stdout.Result | ConvertFrom-Json
    } finally { $client.Dispose() }
}

function Measure-Call([string]$Step, [string[]]$Words) {
    $sample = [ordered]@{ phase = $phase; call = $Step; utc = [DateTime]::UtcNow.ToString('o'); ms = 0; cpuPercent = $null; ok = $false }
    $samples.Add($sample)
    if (!$DryRun) { $before = [AnodeBusySeat]::Read() }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $reply = Invoke-Dev $Step $Words
        # Empty startup polls measure the wait for a window, not a successful discovery under load.
        if ($Step -eq 'windows' -and !$reply.windows.Count) { $sample.call = 'windows-pending' }
        $sample.ok = $true
        return $reply
    } finally {
        $sample.ms = $watch.ElapsedMilliseconds
        if ($DryRun) {
            $quiet = $DryRunCase -eq 'quiet' -or $phase -eq 'baseline' -or ($DryRunCase -eq 'windows-pending' -and $sample.call -eq 'windows')
            $sample.cpuPercent = if ($quiet) { 20 } else { 80 }
        }
        else {
            $after = [AnodeBusySeat]::Read()
            $total = $after[1] - $before[1]
            if ($total -gt 0) { $sample.cpuPercent = [Math]::Round(100 * (1 - ($after[0] - $before[0]) / $total), 1) }
        }
    }
}

function Get-ReadySeat {
    $status = Measure-Call 'status' @('status','--json')
    if ($status.channel -ne 'dev' -or $status.state -ne 'ready' -or !$status.agentReady -or $status.viewerVisible -ne $false -or
        $status.parentSession -ne $parent -or $status.session -le 0 -or $status.session -eq $parent -or !$status.seat.pid) { Fail-Check 'expected-hidden-ready-dev-seat' }
    if (!$DryRun) {
        $seat = Get-Process -Id $status.seat.pid
        if ($seat.SessionId -ne $status.session -or $seat.Path -ne $Anode) { Fail-Check 'unexpected-seat-build' }
    }
    return $status
}
function Test-Lease {
    $lease = Invoke-Dev 'lease' @('lease','status')
    if ($lease.ownerAgentId -cne $agent -or $lease.operationRunning -or $lease.waiting.Count) { Fail-Check 'desktop-busy' }
}
function Measure-Desktop([int]$Count) {
    for ($i = 0; $i -lt $Count; $i++) {
        if ($discovery.Elapsed.TotalSeconds -gt 90) { Fail-Check 'sampling-timeout' }
        Test-Lease
        do {
            $listed = Measure-Call 'windows' @('windows','--pid',"$fixturePid",'--json')
            if ($listed.windows.Count) { break }
            if ($window -or $discovery.Elapsed.TotalSeconds -gt 15) { Fail-Check 'fixture-missing' }
            Start-Sleep -Milliseconds 200
        } while ($true)
        $item = $listed.windows[0]
        if ($listed.windows.Count -ne 1 -or $item.pid -ne $fixturePid -or $item.windowId -notmatch '^w_[0-9a-f]{12}$') { Fail-Check 'unexpected-window' }
        $script:window = $item.windowId
        $tree = Measure-Call 'inspect' @('inspect',$window,'--json')
        if ($tree.elements.automationId -notcontains 'DraftNote') { Fail-Check 'missing-control' }
        $caps = Measure-Call 'capabilities' @('capabilities','--no-capture','--json')
        if ($caps.session -ne $initial.session -or $caps.capture.tested -ne $false -or $caps.version -ne $version) { Fail-Check 'unexpected-capabilities' }
    }
}

try {
    if ($ColdStart) {
        $doctor = Invoke-Dev 'doctor' @('doctor','--json')
        $apps = @($doctor.checks | Where-Object { $_.name -eq 'Apps on your desktop' })
        if ($apps.Count -ne 1 -or $apps[0].state -ne 'pass' -or $apps[0].detail -like 'could not*') { Fail-Check 'desktop-app-warning' }
        # A signed-in session can outlive its pipes. Doctor reports an existing session as a pass too.
        $existing = @($doctor.checks | Where-Object { $_.name -eq 'Existing seat' })
        if ($existing.Count -ne 1 -or $existing[0].state -cne 'pass' -or $existing[0].detail -isnot [string] -or
            $existing[0].detail -cnotmatch '\Anone( \(Windows retained child ID [0-9]+, but that session is absent\))?\z') {
            Fail-Check 'seat-absence-unconfirmed'
        }
        if (!$DryRun -and ([IO.Directory]::GetFiles('\\.\pipe\') -match '\\anode-(seat|control)(-|$)')) { Fail-Check 'seat-already-in-use' }
        $phase = 'cold'
        if ($LoadThreads -and !$DryRun) { $load = [AnodeBusySeat]::new($LoadThreads) }
        $token = (Measure-Call 'startup' @('lease','acquire','--ttl','120')).leaseToken
        if (!$token) { Fail-Check 'no-lease' }
        $report.leaseReleased = $false
    } elseif (!$agent -or !$token) { Fail-Check 'existing-dev-lease-required' }
    $initial = Get-ReadySeat
    Test-Lease
    if (!$ColdStart) { $null = Invoke-Dev 'renew' @('lease','renew','--ttl','120') }
    $launchTime = [DateTime]::Now
    $created = Measure-Call 'fixture' @('run',$Anode,'--channel','dev','__desktop-fixture')
    if (!$created.pid -or $created.session -ne $initial.session -or $created.agentId -cne $agent -or
        $created.pid -eq $initial.seat.pid) { Fail-Check 'fixture-start-uncertain' }
    $fixturePid = [int]$created.pid
    $report.fixtureClosed = $false
    if (!$DryRun) {
        $fixture = Get-Process -Id $fixturePid
        $null = $fixture.Handle
        if ($fixture.SessionId -ne $initial.session -or $fixture.Path -ne $Anode -or $fixture.StartTime -lt $launchTime) { Fail-Check 'unexpected-fixture' }
        $fixtureStarted = $fixture.StartTime
    }
    $discovery = [Diagnostics.Stopwatch]::StartNew()
    if (!$ColdStart -and $LoadThreads) {
        $phase = 'baseline'
        Measure-Desktop 3
        Test-Lease
        if (!$DryRun) { $load = [AnodeBusySeat]::new($LoadThreads) }
    }
    $phase = 'sample'
    Measure-Desktop 5
    if ($load) { $load.Stop = $true }
    $phase = 'verify'
    $final = Get-ReadySeat
    if ($final.session -ne $initial.session -or $final.seat.pid -ne $initial.seat.pid) { Fail-Check 'seat-changed' }
    $required = @('windows','inspect','capabilities')
    if ($ColdStart) { $required += 'startup' }
    $busy = @($samples | Where-Object { $_.phase -in 'cold','sample' -and $_.cpuPercent -ge 66 } | ForEach-Object { $_.call })
    $report.outcome = if (@($required | Where-Object { $_ -notin $busy }).Count) { 'inconclusive' } else { 'passed' }
} catch {
    if (!$report.failure) { $report.failure = 'check-error' }
} finally {
    if ($load) { $load.Stop = $true }
    # A timed-out windows call can leave no window ID. Hold the original process handle and verify it again before ps kill.
    if ($fixtureStarted -or ($DryRun -and $report.fixtureClosed -eq $false)) {
        if ($window -and ($DryRun -or !$fixture.HasExited)) {
            try { $null = Invoke-Dev 'close' @('window',$window,'close','--json') } catch { }
        }
        try {
            if (!$window -or (!$DryRun -and !$fixture.WaitForExit(3000))) {
                $current = if (!$DryRun) { Get-Process -Id $fixturePid -ErrorAction SilentlyContinue }
                if ($DryRun -or ($current -and $current.SessionId -eq $initial.session -and $current.StartTime -eq $fixtureStarted -and
                    $current.Path -eq $Anode -and !$fixture.HasExited)) {
                    $null = Invoke-Dev 'end-fixture' @('ps','kill',"$fixturePid")
                }
            }
            $report.fixtureClosed = $DryRun -or $fixture.WaitForExit(3000)
        } catch { $report.fixtureClosed = $false }
    }
    if ($fixture) { $fixture.Dispose() }
    if ($report.leaseReleased -eq $false) {
        try { $null = Invoke-Dev 'release' @('lease','release'); $report.leaseReleased = $true } catch { }
    }
    if ($report.fixtureClosed -eq $false -or $report.leaseReleased -eq $false) {
        if (!$report.failure) { $report.failure = 'cleanup-incomplete' }
    }
    if ($report.failure) { $report.outcome = 'failed' }
    $report | ConvertTo-Json -Depth 5
}
if ($report.failure) { exit 1 }
if ($report.outcome -eq 'inconclusive') { exit 2 }
exit 0
