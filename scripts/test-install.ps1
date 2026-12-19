#requires -Version 5.1
<# Disposable package/install checks. Never changes user PATH, the Start menu, Installed apps or real client configuration. #>
param([string]$ArchiveDirectory = (Join-Path $PSScriptRoot '..\artifacts\release'))
$ErrorActionPreference = 'Stop'
$ArchiveDirectory = (Resolve-Path -LiteralPath $ArchiveDirectory).Path
$workspace = Join-Path ([IO.Path]::GetTempPath()) ('anode-install-check-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $workspace
$installer = Join-Path $PSScriptRoot 'install.ps1'
$package = Join-Path $ArchiveDirectory 'anode-windows-x64.zip'
$checksums = Join-Path $ArchiveDirectory 'SHA256SUMS'
$installation = Join-Path $workspace 'Anode with spaces'
$startMenu = Join-Path $workspace 'Start Menu'
$originalPath = [Environment]::GetEnvironmentVariable('Path', 'User')
$realShortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Anode.lnk'
function Get-ShortcutStamp { if (Test-Path -LiteralPath $realShortcut) { (Get-Item -LiteralPath $realShortcut).LastWriteTimeUtc.Ticks } else { 0 } }
$originalShortcut = Get-ShortcutStamp
$registration = 'HKCU:\Software\Anode-install-check-' + [Guid]::NewGuid().ToString('N')
$realRegistration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Anode'
function Get-RegistrationStamp { if (Test-Path -LiteralPath $realRegistration) { Get-ItemProperty -LiteralPath $realRegistration | ConvertTo-Json -Compress } else { '' } }
$originalRegistration = Get-RegistrationStamp
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Assert-Shortcut([string]$Message) {
    $shell = New-Object -ComObject WScript.Shell
    try {
        $link = $shell.CreateShortcut((Join-Path $startMenu 'Anode.lnk'))
        Assert ($link.TargetPath -eq (Join-Path $installation 'anode.exe') -and $link.WorkingDirectory -eq $installation -and $link.Arguments -eq '') $Message
    } finally { $null = [Runtime.InteropServices.Marshal]::ReleaseComObject($shell) }
}
function Expect-Failure([scriptblock]$Action, [string]$Pattern) {
    $failure = $null
    try { & $Action } catch { $failure = $_.Exception.Message }
    Assert ($failure -and $failure -match $Pattern) "Expected failure '$Pattern', got '$failure'."
}
$connectorChecks = $null
try {
    # The archive must install into an arbitrary path without setup or an installed runtime.
    # A filtered agent environment may omit OS even on Windows. Change only this test process.
    $originalOs = [Environment]::GetEnvironmentVariable('OS', 'Process')
    try {
        $env:OS = $null
        $installOutput = @(& $installer -PackagePath $package -ChecksumPath $checksums -InstallDirectory $installation -NoPath -StartMenuDirectory $startMenu -RegistrationKey $registration 6>&1 | ForEach-Object { "$_" }) -join "`n"
    } finally { $env:OS = $originalOs }
    Write-Host $installOutput
    $exe = Join-Path $installation 'anode.exe'
    $quotedExe = "& '" + $exe.Replace("'", "''") + "'"
    Assert ($installOutput.Contains("$quotedExe doctor | Out-Host") -and $installOutput.Contains("$quotedExe configure | Out-Host")) 'Next steps must use the installed path without PATH.'
    Assert (-not $installOutput.Contains('Added to your user PATH') -and $installOutput.Contains('#set-up-and-connect')) 'Installer closing text is wrong for -NoPath.'
    Assert ($installOutput.Contains('Added Anode to the Start menu')) 'First installation did not announce its Start menu shortcut.'
    Assert-Shortcut 'The Start menu shortcut does not open the installed executable from its folder.'
    Write-Host '[ok] Start menu shortcut opens the installed executable'
    $version = (& $exe version | Out-String).Trim()
    Assert ($LASTEXITCODE -eq 0 -and $version -match '^anode \d+\.\d+\.\d+$') 'Installed executable failed.'
    $entry = Get-ItemProperty -LiteralPath $registration
    $uninstallCommand = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $installation 'uninstall.ps1') + '"'
    Assert ($installOutput.Contains('Added Anode to Installed apps') -and $entry.DisplayName -eq 'Anode' -and $entry.DisplayVersion -eq $version.Substring(6) -and
        $entry.InstallLocation -eq $installation -and $entry.UninstallString -eq $uninstallCommand -and $entry.QuietUninstallString -eq "$uninstallCommand -Quiet" -and
        $entry.NoModify -eq 1 -and $entry.EstimatedSize -gt 0 -and (Test-Path -LiteralPath (Join-Path $installation 'uninstall.ps1'))) 'The Installed apps entry does not uninstall this installation.'
    Write-Host '[ok] Installed apps entry runs the installed uninstaller'
    $guide = (& $exe guide --json | Out-String) | ConvertFrom-Json
    Assert ($LASTEXITCODE -eq 0 -and $guide.name -eq 'anode' -and $guide.guide.Length -gt 100) 'Standalone guide unavailable.'
    Assert (Test-Path -LiteralPath (Join-Path $installation 'skills\anode-desktop\SKILL.md')) 'Packaged skill is missing.'
    Assert (Test-Path -LiteralPath (Join-Path $installation 'assets\anode.svg')) 'Installed README icon is missing.'
    Write-Host '[ok] installation without OS environment variable, including the README icon'
    & $exe configure --help | Out-Host
    Assert ($LASTEXITCODE -eq 0) 'Configure help failed.'
    $ErrorActionPreference = 'Continue'
    & $exe configure invalid-client 2>$null | Out-Host
    $ErrorActionPreference = 'Stop'
    Assert ($LASTEXITCODE -eq 2) 'Invalid client must fail before configuration.'
    # Exercise the real CLI launcher with a recording sidecar, never a real agent CLI.
    $sidecar = Join-Path $installation 'connect-agents.ps1'
    $sidecarText = [IO.File]::ReadAllText($sidecar)
    try {
        [IO.File]::WriteAllText($sidecar, @'
param([string]$Client, [string]$Anode, [switch]$NoSkill)
@{ client = $Client; anode = $Anode; noSkill = [bool]$NoSkill } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'configure-call.json')
Write-Output 'connector-output-ok'
'@)
        $configureOutput = (& $exe configure codex | Out-String)
        Assert ($LASTEXITCODE -eq 0) 'Configure launcher failed.'
        Assert ($configureOutput.Contains('connector-output-ok')) 'Configure launcher lost script output.'
        $record = Get-Content -LiteralPath (Join-Path $installation 'configure-call.json') -Raw | ConvertFrom-Json
        Assert ($record.client -eq 'codex' -and $record.anode -eq $exe) 'Configure launcher lost arguments or path with spaces.'
        & $exe configure codex --no-skill | Out-Host
        $record = Get-Content -LiteralPath (Join-Path $installation 'configure-call.json') -Raw | ConvertFrom-Json
        Assert ($LASTEXITCODE -eq 0 -and $record.noSkill) 'Configure lost the skill opt-out.'
        [IO.File]::WriteAllText($sidecar, 'exit 7')
        & $exe configure codex | Out-Host
        Assert ($LASTEXITCODE -eq 7) 'Configure launcher lost script failure code.'
    } finally { [IO.File]::WriteAllText($sidecar, $sidecarText) }
    Write-Host '[ok] install, executable and configure argument validation'

    # Exercise the download path with local assets; no network access.
    # Globals: the mocks run inside install.ps1, whose $Version parameter hides this script's $version.
    $global:AnodeTestAssets = $ArchiveDirectory
    $global:AnodeTestTag = 'v' + $version.Substring(6)
    function Invoke-RestMethod {
        param([string]$Uri, [hashtable]$Headers, [int]$TimeoutSec)
        [pscustomobject]@{ tag_name = $global:AnodeTestTag; assets = @('anode-windows-x64.zip', 'SHA256SUMS' | ForEach-Object {
            [pscustomobject]@{ name = $_; size = (Get-Item -LiteralPath (Join-Path $global:AnodeTestAssets $_)).Length
                browser_download_url = "https://github.com/skulitom/Anode/releases/download/$global:AnodeTestTag/$_" } }) }
    }
    function Invoke-WebRequest {
        param([switch]$UseBasicParsing, [Uri]$Uri, [string]$OutFile, [int]$TimeoutSec)
        if ($ProgressPreference -ne 'SilentlyContinue') { throw 'Download progress was not suppressed.' }
        Microsoft.PowerShell.Management\Copy-Item -LiteralPath (Join-Path $global:AnodeTestAssets ([IO.Path]::GetFileName($Uri.AbsolutePath))) -Destination $OutFile
    }
    try {
        # A space in the folder name: the connector checks below run this copy.
        $downloaded = Join-Path $workspace 'Downloaded Anode'
        $skippedMenu = Join-Path $workspace 'Skipped Start Menu'
        $downloadOutput = @(& $installer -InstallDirectory $downloaded -NoPath -NoShortcut -StartMenuDirectory $skippedMenu -RegistrationKey '' 6>&1 | ForEach-Object { "$_" }) -join "`n"
    } finally { Remove-Item -LiteralPath Function:\Invoke-RestMethod, Function:\Invoke-WebRequest }
    Assert ($downloadOutput -match 'Downloading v\d+\.\d+\.\d+/anode-windows-x64\.zip \(\d+ MB\)' -and
        (Test-Path -LiteralPath (Join-Path $downloaded 'anode.exe'))) "Release download path failed: $downloadOutput"
    Assert (-not (Test-Path -LiteralPath $skippedMenu) -and -not $downloadOutput.Contains('Start menu')) '-NoShortcut still touched the Start menu.'
    Assert (-not $downloadOutput.Contains('Installed apps')) "-RegistrationKey '' still registered the installation."
    Write-Host '[ok] release download path without progress redraws; -NoShortcut adds no shortcut'

    # A separate process owns fake client homes and fake CLIs. No real client is invoked.
    # It runs the downloaded copy, which nothing else touches, while the installer cases below change the first one.
    $clientRoot = Join-Path $workspace 'clients'
    $null = New-Item -ItemType Directory -Path $clientRoot
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = Join-Path $PSHOME 'powershell.exe'
    if (-not (Test-Path -LiteralPath $start.FileName)) { $start.FileName = 'powershell.exe' }
    $script = Join-Path $PSScriptRoot 'test-connect-agents.ps1'
    $start.Arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + $script + '" -Anode "' + (Join-Path $downloaded 'anode.exe') + '"'
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    # PowerShell 7's module folders hide 5.1's Get-FileHash; let 5.1 build its own module path.
    $start.EnvironmentVariables.Remove('PSModulePath')
    $start.EnvironmentVariables['CODEX_HOME'] = Join-Path $clientRoot 'codex'
    $start.EnvironmentVariables['CLAUDE_CONFIG_DIR'] = Join-Path $clientRoot 'claude'
    $start.EnvironmentVariables['ANODE_TEST_CLIENT_ROOT'] = $clientRoot
    $start.EnvironmentVariables['USERPROFILE'] = Join-Path $clientRoot 'profile'
    $connectorChecks = [Diagnostics.Process]::Start($start)
    $stdout = $connectorChecks.StandardOutput.ReadToEndAsync()
    $stderr = $connectorChecks.StandardError.ReadToEndAsync()

    $sentinel = Join-Path $installation 'user-note.txt'
    Set-Content -LiteralPath $sentinel -Value 'keep this'
    $updateOutput = @(& $installer -PackagePath $package -ChecksumPath $checksums -InstallDirectory $installation -NoPath -StartMenuDirectory $startMenu -RegistrationKey $registration 6>&1 | ForEach-Object { "$_" }) -join "`n"
    Write-Host $updateOutput
    Assert ($updateOutput.Contains('Reopen agent sessions') -and -not $updateOutput.Contains('Next:')) 'Repeat installation must not repeat first-run steps.'
    Assert (-not $updateOutput.Contains('Added Anode to the Start menu')) 'Repeat installation announced an existing shortcut again.'
    Assert-Shortcut 'Repeat installation broke the Start menu shortcut.'
    Assert ((Get-Content -LiteralPath $sentinel -Raw).Trim() -eq 'keep this') 'Update removed unrelated data.'
    Write-Host '[ok] repeat installation preserves unrelated files and the shortcut'

    $badHash = Join-Path $workspace 'bad-checksums'
    Set-Content -LiteralPath $badHash -Value (('0' * 64) + '  anode-windows-x64.zip')
    $originalHash = (Get-FileHash -LiteralPath $exe).Hash
    Expect-Failure { & $installer -PackagePath $package -ChecksumPath $badHash -InstallDirectory $installation -NoPath -NoShortcut -RegistrationKey $registration } 'SHA-256 mismatch'
    Assert ((Get-FileHash -LiteralPath $exe).Hash -eq $originalHash) 'Hash failure changed installed files.'
    Write-Host '[ok] corrupt download rejected before replacing files'

    # A scanner's brief hold on a file the update just wrote cleared during the installer's real wait.
    # Wait for such holds here instead, so the refusal below can only be for the locked anode.exe.
    $settle = [Diagnostics.Stopwatch]::StartNew()
    foreach ($file in @(Get-ChildItem -LiteralPath $installation -Recurse -File)) {
        while ($true) {
            try { [IO.File]::Open($file.FullName, 'Open', 'ReadWrite', 'None').Dispose(); break }
            catch { if ($settle.ElapsedMilliseconds -ge 10000) { throw } [Threading.Thread]::Sleep(50) }
        }
    }
    $lock = [IO.File]::Open($exe, 'Open', 'Read', 'Read')
    # The installer's sleeps are its only clock, so this stand-in makes its five-second wait for a locked
    # file take no real time. Over a thousand sleeps means a retry loop that does not stop.
    $global:AnodeTestSleeps = 0
    $global:AnodeTestSlept = 0
    $global:AnodeTestLastSleep = 0
    function Start-Sleep {
        param([int]$Milliseconds)
        if (++$global:AnodeTestSleeps -gt 1000) { throw 'The installer slept more than 1,000 times for one locked file.' }
        $global:AnodeTestSlept += $Milliseconds
        $global:AnodeTestLastSleep = $Milliseconds
    }
    try {
        Expect-Failure { & $installer -PackagePath $package -ChecksumPath $checksums -InstallDirectory $installation -NoPath -NoShortcut -RegistrationKey $registration } 'Cannot replace .*\\anode\.exe\. '
    } finally { $lock.Dispose(); Remove-Item -LiteralPath Function:\Start-Sleep }
    # Its last sleep began at or before the five-second mark.
    Assert ($global:AnodeTestSlept -ge 5000 -and $global:AnodeTestSlept - $global:AnodeTestLastSleep -le 5000) "A locked file must be retried for five seconds, then refused; the installer slept $($global:AnodeTestSlept) ms."
    Assert ((Get-FileHash -LiteralPath $exe).Hash -eq $originalHash) 'Locked-file failure changed installation.'
    Write-Host '[ok] locked executable retried for five seconds, then refused without changes'

    # Fail after earlier files have been replaced and confirm the prior install is restored.
    $readme = Join-Path $installation 'README.md'
    [IO.File]::WriteAllText($readme, 'previous installed documentation')
    $global:AnodeInstallInjectFailure = $true
    function Copy-Item {
        param([string]$LiteralPath, [string]$Destination, [switch]$Force)
        if ($global:AnodeInstallInjectFailure -and $LiteralPath -like '*\payload\README.md') {
            $global:AnodeInstallInjectFailure = $false
            throw 'Injected file replacement failure'
        }
        Microsoft.PowerShell.Management\Copy-Item @PSBoundParameters
    }
    try {
        Expect-Failure { & $installer -PackagePath $package -ChecksumPath $checksums -InstallDirectory $installation -NoPath -NoShortcut -RegistrationKey $registration } 'Injected file replacement failure'
        Assert ([IO.File]::ReadAllText($readme) -eq 'previous installed documentation') 'Rollback did not restore documentation.'
        Assert ((Get-FileHash -LiteralPath $exe).Hash -eq $originalHash) 'Rollback did not restore executable.'
    } finally { Remove-Item -LiteralPath Function:\Copy-Item }
    Write-Host '[ok] failed update rolls back replaced files'

    $unmanaged = Join-Path $workspace 'unmanaged'
    $null = New-Item -ItemType Directory -Path $unmanaged
    Set-Content -LiteralPath (Join-Path $unmanaged 'keep.txt') -Value 'keep'
    Expect-Failure { & $installer -PackagePath $package -ChecksumPath $checksums -InstallDirectory $unmanaged -NoPath -NoShortcut -RegistrationKey $registration } 'not an installer-managed'
    Expect-Failure { & $installer -PackagePath $package -InstallDirectory $installation -NoPath -NoShortcut -RegistrationKey $registration } 'both -PackagePath'
    Write-Host '[ok] existing folders and offline parameters protected'

    # A valid checksum must not permit a path-traversal archive to escape extraction.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $unsafeZip = Join-Path $workspace 'unsafe.zip'
    $zip = [IO.Compression.ZipFile]::Open($unsafeZip, 'Create')
    try { $null = $zip.CreateEntry('../escaped.txt') } finally { $zip.Dispose() }
    $unsafeHash = Join-Path $workspace 'unsafe-checksums'
    Set-Content -LiteralPath $unsafeHash -Value ((Get-FileHash -LiteralPath $unsafeZip).Hash + '  unsafe.zip')
    Expect-Failure { & $installer -PackagePath $unsafeZip -ChecksumPath $unsafeHash -InstallDirectory $installation -NoPath -NoShortcut -RegistrationKey $registration } 'Unsafe archive path'
    Write-Host '[ok] archive traversal rejected'

    # The connector checks run the downloaded copy, so check that the installation the cases above updated, rolled
    # back and refused to change is the same: it has every file of the downloaded copy, byte for byte (README.md is
    # the rollback case's own), and its anode.exe runs, as the connector checks run it.
    # -Name gives paths relative to the folder; FullName can spell an 8.3 TEMP (RUNNER~1) out in full.
    $fresh = @(Get-ChildItem -LiteralPath $downloaded -Recurse -File -Name | Where-Object { $_ -notin @('README.md', 'anode.exe', '.anode-install.json') })
    foreach ($relative in $fresh) {
        Assert ((Get-FileHash -LiteralPath (Join-Path $installation $relative)).Hash -eq (Get-FileHash -LiteralPath (Join-Path $downloaded $relative)).Hash) "The update or its rollback changed $relative."
    }
    Assert ((& $exe version | Out-String).Trim() -ceq $version -and $LASTEXITCODE -eq 0) 'The updated and rolled-back anode.exe does not run.'
    Write-Host "[ok] the updated and rolled-back installation runs and matches a fresh one ($($fresh.Count + 1) files)"

    $connectorChecks.WaitForExit()
    Write-Host $stdout.GetAwaiter().GetResult()
    Write-Host $stderr.GetAwaiter().GetResult()
    Assert ($connectorChecks.ExitCode -eq 0) 'Isolated connector checks failed.'

    # Uninstall with no agent CLI visible, so no real client configuration is read or changed, and
    # -Quiet, so nothing asks, quits Anode or undoes machine setup.
    function Get-Command { param([string]$Name, [string]$ErrorAction) if ($Name -notin @('codex', 'claude')) { Microsoft.PowerShell.Core\Get-Command @PSBoundParameters } }
    # A stand-in %LOCALAPPDATA% holds leftovers the closing message must name, with how to remove them without anode.exe.
    $appData = Join-Path $workspace 'LocalAppData'
    $packagedState = Join-Path $appData 'Packages\Test.App_x\LocalCache\Local\Anode'
    foreach ($folder in @((Join-Path $appData 'Anode'), $packagedState, (Join-Path $appData 'AnodeChrome'))) { $null = [IO.Directory]::CreateDirectory($folder) }
    # The uninstaller lists packaged folders with Get-ChildItem, which spells out an 8.3 TEMP such as RUNNER~1; expect the same.
    $packagedState = Join-Path (Get-ChildItem -LiteralPath (Join-Path $appData 'Packages') -Directory).FullName 'LocalCache\Local\Anode'
    Set-Content -LiteralPath (Join-Path $packagedState 'rdp-rendering-backup.json') -Value '{"PreviousValue":null}'
    $originalAppData = $env:LOCALAPPDATA
    try {
        $env:LOCALAPPDATA = $appData
        $uninstallOutput = @(& (Join-Path $installation 'uninstall.ps1') -Quiet 6>&1 | ForEach-Object { "$_" }) -join "`n"
        $uninstallCode = $LASTEXITCODE
    } finally { Remove-Item -LiteralPath Function:\Get-Command; $env:LOCALAPPDATA = $originalAppData }
    Write-Host $uninstallOutput
    Assert ($uninstallCode -eq 0 -and $uninstallOutput.Contains('Anode is uninstalled.')) "Uninstall failed: $uninstallOutput"
    Assert (-not (Test-Path -LiteralPath $exe) -and -not (Test-Path -LiteralPath (Join-Path $installation 'docs')) -and
        -not (Test-Path -LiteralPath (Join-Path $installation 'uninstall.ps1')) -and
        -not (Test-Path -LiteralPath (Join-Path $installation '.anode-install.json'))) 'Uninstall left installed files.'
    Assert ((Get-Content -LiteralPath $sentinel -Raw).Trim() -eq 'keep this' -and $uninstallOutput.Contains('you added')) 'Uninstall removed a file the user added.'
    Assert (-not (Test-Path -LiteralPath (Join-Path $startMenu 'Anode.lnk')) -and -not (Test-Path -LiteralPath $registration)) 'Uninstall left its shortcut or Installed apps entry.'
    # The backup's advice depends on this machine's own rendering value, so only its path is checked.
    Assert ($uninstallOutput.Contains("Logs and saved settings in $(Join-Path $appData 'Anode'):") -and $uninstallOutput.Contains("Logs and saved settings in ${packagedState}:") -and
        $uninstallOutput.Contains((Join-Path $packagedState 'rdp-rendering-backup.json')) -and
        $uninstallOutput.Contains("still signed in to any site or account you signed in to there: $(Join-Path $appData 'AnodeChrome'). ") -and
        -not $uninstallOutput.Contains('setup --undo')) "The closing message does not list what stays and how to remove it without anode.exe: $uninstallOutput"
    Write-Host '[ok] uninstall lists what stays, with how to remove each without anode.exe'
    $stray = Join-Path $workspace 'not installed'
    $null = New-Item -ItemType Directory -Path $stray
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'uninstall.ps1') -Destination $stray
    Set-Content -LiteralPath (Join-Path $stray 'keep.txt') -Value 'keep'
    $strayOutput = @(& (Join-Path $stray 'uninstall.ps1') -Quiet 6>&1 | ForEach-Object { "$_" }) -join "`n"
    Assert ($LASTEXITCODE -eq 1 -and $strayOutput.Contains('Nothing was removed') -and
        (Test-Path -LiteralPath (Join-Path $stray 'keep.txt'))) 'Uninstall acted on a folder install.ps1 did not create.'
    Write-Host '[ok] uninstall removes its files, shortcut and entry, keeps user files and refuses other folders'
    Assert ([Environment]::GetEnvironmentVariable('Path', 'User') -ceq $originalPath) 'Tests changed user PATH.'
    Assert ((Get-ShortcutStamp) -eq $originalShortcut) 'Tests changed the real Start menu shortcut.'
    Assert ((Get-RegistrationStamp) -ceq $originalRegistration) 'Tests changed the real Installed apps entry.'
    Write-Host 'All installation and configuration checks passed.' -ForegroundColor Green
} finally {
    # A failed case can leave the connector checks running in the workspace: let them finish before it goes.
    if ($connectorChecks) { $connectorChecks.WaitForExit(); $connectorChecks.Dispose() }
    if (Test-Path -LiteralPath $registration) { Remove-Item -LiteralPath $registration -Recurse -Force }
    $resolved = [IO.Path]::GetFullPath($workspace)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolved) -like 'anode-install-check-*') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
