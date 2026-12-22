# Security

Anode gives an autonomous agent a real Windows session running as you. That is the point, and it is
also the whole risk. This page states plainly what changes on your machine, what the seat is and is
not isolated from, and how to stop it.

## What `anode setup` changes

Four settings, all documented and reversible by hand, applied only after you approve one UAC prompt.
Decline the prompt and nothing changes. `anode setup --undo` reverts child sessions only.

| Setting | Key | Default | Anode sets | Why |
| --- | --- | --- | --- | --- |
| Remote Desktop host | `HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server` → `fDenyTSConnections` | `1` | `0` | A child session is a loopback RDP connection. Without a host there is nothing to connect to. |
| Child sessions | `WTSEnableChildSessions(TRUE)` | off | on | The documented switch for the feature. |
| Frame cap (`--fps 60`) | `...\Terminal Server\WinStations` → `DWMFRAMEINTERVAL` | unset (30 fps) | `15` (60 fps) | Remote sessions are capped at 30 fps otherwise. |
| GPU (`--gpu`) | `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services` → `bEnumerateHWBeforeSW` | unset | `1` | Lets the seat render on a real GPU instead of the software adapter. |

Setup also starts `TermService`, or restarts it when the host setting changed or its loopback
listener is missing. Restarting can disconnect existing Remote Desktop sessions. Previously running
dependent services are restored. Setup verifies the listener and reports failure when it remains
unavailable; it does not repair certificate stores or change system crypto-folder permissions.

**`fDenyTSConnections = 0` is the one to think about.** It enables the Remote Desktop listener on this
machine. Anode does **not** add a Windows Firewall rule, and Windows does not filter loopback, so a
child session works while inbound Remote Desktop from the network stays blocked by the firewall's
default deny. That is a meaningfully smaller change than "enable Remote Desktop" in Settings, which
also opens the firewall. It is not zero: if something else later opens the port, or the machine has a
permissive firewall profile, the listener is now there to be reached. Check with:

```powershell
Get-NetFirewallRule -DisplayGroup "Remote Desktop" | Select-Object DisplayName, Enabled, Profile
```

To undo:

```powershell
anode setup --undo    # turns child sessions off
```

It deliberately leaves Remote Desktop enabled, because other software on your machine may now depend
on it and silently disabling someone's RDP is worse than leaving a setting they can see. Turn it off
yourself in **Settings → System → Remote Desktop**, or set `fDenyTSConnections` back to `1`.

`--undo` first signs out any running seat, closing its programs. It does not remove the optional
`--fps 60` or `--gpu` values. If you set them, remove them from an elevated PowerShell and reboot:

```powershell
Remove-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations' -Name DWMFRAMEINTERVAL
Remove-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services' -Name bEnumerateHWBeforeSW
```

Leave `bEnumerateHWBeforeSW` alone if your organization's Group Policy sets it.

### Turning child sessions off without Anode

`anode setup --undo` needs `anode.exe`. After an uninstall that left child sessions on, run this
from an administrator PowerShell while no Anode runs. It prints `True` once they are off; `False`
usually means the PowerShell wasn't run as administrator. `setup --undo` signs out the seat first,
which this doesn't, so if a seat may still be signed in, for example after Anode was ended by
force, restart Windows first.

```powershell
Add-Type -Namespace Wts -Name ChildSessions -MemberDefinition '[DllImport("wtsapi32.dll")] public static extern bool WTSEnableChildSessions(bool enable);'
[Wts.ChildSessions]::WTSEnableChildSessions($false)
```

## Per-user background rendering

Before creating its RDP viewer, the daemon sets the DWORD
`HKCU\Software\Microsoft\Terminal Server Client\RemoteDesktop_SuppressWhenMinimized`
to `2`. This affects other RDP clients launched by the same user as well as Anode.
It changes rendering behavior, not authentication or firewall settings. Anode saves
the previous value in `rdp-rendering-backup.json` in its state directory. Unexpected
registry types are left unchanged and logged. To restore the saved value after
stopping Anode, run `anode rendering --restore` with the same `--state-dir` if used.
Run from your own terminal without `--state-dir`, it also finds the backup of a daemon that a
packaged app, such as the Claude desktop app, started, in `%LOCALAPPDATA%\Packages\<app>\LocalCache\Local\Anode`;
inside such an app it refuses, because the app may keep its file and registry changes to itself.
The next daemon startup configures rendering again unless `--no-background-rendering`
is supplied. A configured value alone does not prove that capture works.

Without `anode.exe`, for example after an uninstall, set the value back from the backup in your own
PowerShell, naming the backup the uninstaller listed. Like `anode rendering --restore`, it changes
the value, and deletes the backup, only while the value is still Anode's `2`. Anything else means
something changed it later, so the backup is out of date: delete it yourself. A wrong path changes
nothing. If the uninstaller listed several backups, each saved by a different app's Anode, use the
one with the earlier value you want and delete the others.

```powershell
$backup = "$env:LOCALAPPDATA\Anode\rdp-rendering-backup.json"
$key = 'HKCU:\Software\Microsoft\Terminal Server Client'
$saved = Get-Content -LiteralPath $backup -Raw | ConvertFrom-Json
if ($saved -and (Get-ItemProperty -LiteralPath $key).RemoteDesktop_SuppressWhenMinimized -eq 2) {
    if ($null -eq $saved.PreviousValue) { Remove-ItemProperty -LiteralPath $key -Name RemoteDesktop_SuppressWhenMinimized }
    else { Set-ItemProperty -LiteralPath $key -Name RemoteDesktop_SuppressWhenMinimized -Value $saved.PreviousValue -Type DWord }
    Remove-Item -LiteralPath $backup
}
```

## Desktop inspection

Window enumeration and UI Automation execute inside a worker process that verifies
its child-session identity with the parent daemon before it reads its first request. Every target is checked against
the worker's session, process identity and observed control identity. Actions never
fall back to the parent desktop. Workers have a deadline and are terminated if an
app's accessibility provider hangs; an interrupted action may already have happened.

App titles and control text are untrusted content. Reports HTML-escape those values,
and terminal summaries strip control characters. Password control values are omitted
and password element actions are refused. Other visible text and screenshots may
contain private information; reports remain local until you choose to share them.

## What the seat is isolated from

| | |
| --- | --- |
| Your mouse pointer | **Isolated.** The seat has its own. The viewer is the one component on your desktop that could move yours (the Remote Desktop control applies the seat's programmatic cursor moves locally), so the daemon gates that call: it only passes while you have taken control in a visible, focused viewer. Check `pointerGuard` in `anode status --json`. |
| Your keyboard focus and foreground window | **Isolated.** |
| Your desktop and window list | **Isolated.** The seat's windows never appear on your monitors. |
| Your clipboard | **Isolated by default.** `--clipboard` shares it. |
| Drives, printers, ports, smart cards | **Not redirected**, by explicit setting. |
| Windows-key shortcuts | Go to you, not the seat, unless the viewer is full screen or you pass `--winkeys`. |
| Audio | **Muted by default.** `--audio` plays the seat's sound on your speakers and enables [agent audio tools](AUDIO.md). Capture/playback require a verified child session and an active Remote Audio render endpoint; physical devices and microphone capture are refused. |

## What the seat is **not** isolated from

Read this list before you point an agent at it.

- **Your user account.** The seat signs in as you. It has your token, your profile, your
  `%USERPROFILE%`, your `HKCU`, your saved credentials, your browser profile directories, your SSH
  keys, your cloud-drive folders. **A seat is not a sandbox.** An agent in the seat can read and
  delete anything you can.
- **Apps that restore your session.** Windows 11 Notepad, browsers on your usual profile and many
  editors reopen what you last had open when they start, unsaved documents included. Started in the
  seat, they reopen yours, where an agent can read them.
- **The file system and the network.** Full access to both, as you.
- **Your Steam client.** A Steam game launched through Anode runs in the seat and talks to the Steam
  client on your desktop, signed in as you, as any game you start does. To let it, the seat host
  links two names in the seat's own object namespace to that client's handshake objects; nothing
  outside the seat resolves differently, and the links end with the seat host. When Steam is not
  running, Anode starts it on your desktop, minimized.
- **Sites you sign in to in the seat browser.** `seat_browser` and `anode browser` keep a Chrome or
  Edge profile for the seat (`%LOCALAPPDATA%\AnodeChrome`, `AnodeEdge`) that persists between seats.
  Any agent that holds the desktop lease can use the sites signed in there, as you, until you sign out
  or delete the folder. Sign in only to what agents should act on.
- **adb and Android devices.** One adb server serves every session. Anode's Android tools act only on
  emulators running in the seat, but a program in the seat, or an agent's own shell, can run adb
  against any device, including a phone on USB.
- **Other sessions' data at rest.** Separate sessions, one disk.
- **The virtual gamepad, without HidHide.** A ViGEm pad is a device on the **machine**, not in a
  session. By itself every session can open it, exactly like a controller plugged into USB, so a game
  on your own screen reads the input an agent generates. With [HidHide](https://github.com/nefarius/HidHide/releases)
  installed, the seat lists each virtual pad and every device Windows makes for it with HidHide,
  jailed to the seat's session, and only programs in the seat can open it (see
  [the virtual controller](#the-virtual-controller)).
- **Machine-wide state.** Services, scheduled tasks, and anything else a standard user can change.
- **UAC.** The seat runs unelevated, and elevation prompts inside a child session are awkward at best.
  Do not plan on the seat installing software.

If you need a real boundary, put Anode inside a Windows Sandbox, a VM, or run it under a separate,
less privileged Windows user. Anode's isolation is about **attention**, not about **authority**.

## The virtual controller

Games read controllers through devices that any session can open. With HidHide installed, the seat
host puts each virtual pad on HidHide's list as `instance path!session`, which HidHide reads as
"refuse every program outside this session". Programs in the seat open the pad as usual. Programs on
your desktop, services and other sessions are refused, whether they use XInput, DirectInput, raw
input, Windows.Gaming.Input or HID directly. That includes Steam and the Xbox Game Bar, so the guide
button opens neither on your desktop.

- **What is listed.** Anode's own controllers, and any other ViGEm pad plugged in while the seat runs,
  such as a seat program's own pad. While a program outside the seat uses ViGEm (DS4Windows, for
  example), a new pad could be that program's, so only Anode's own are listed. Pads that existed
  before the seat started are never listed.
- **Listed before it exists.** HidHide checks each open, not handles already open. The seat lists the
  names ViGEm hands out next, with every device name Windows has recorded under them, before a pad
  takes them. Windows names the pad's HID device after a counter that restarts at boot. The first
  time that counter reaches a value it never had before, the new device is listed the moment Windows
  announces it, and a desktop program that opens HID devices as they arrive can open it first.
- **Checked from your desktop.** After plugging a controller in, the seat asks the daemon, which runs
  in your session, to open it the way XInput and HID readers do. If your session can, Anode unplugs
  it again and the attach fails with `not_isolated`. It also refuses to plug one in while HidHide is
  switched off with other devices listed, or while HidHide's application list is inverted. A pad a
  seat program plugged in is checked the same way once; Anode cannot unplug it, so a failure is logged
  and shown by `anode gamepad state` (`verifiedFromDesktop`).
- **Programs HidHide allows everywhere.** A program on HidHide's application list opens hidden devices
  from any session. `anode gamepad state` names them.
- **Your HidHide settings.** Anode adds and removes only its own entries, which end in `!` and a
  session number. It switches HidHide on only when nothing else is listed, and never changes the
  application list or the inverse setting. When a seat ends, the daemon removes its entries; a seat
  that ended without the daemon, at a restart for example, is cleaned up the next time Anode starts.
- **Without HidHide** controllers are machine-wide, and each attach says so (`seatOnly: false`).

## Stopping the seat

Four triggers, one path, and all of them work when the seat is wedged:

- **`Ctrl+Alt+Shift+K`** from anywhere on your desktop
- the **Stop seat** button in the viewer toolbar
- **Stop the seat** in the tray menu
- **`anode kill`**, or the `seat_stop` MCP tool

Each calls `WTSLogoffSession` on the child session, which force-terminates every process in it. If
that call fails, Anode enumerates the processes carrying that session id and kills them directly.

The seat also dies on its own when you sign out of Windows, because a child session is tied to its
parent session. Nothing survives your sign-out.

`anode ps kill` refuses to touch any process outside the seat's session id, so a confused agent
cannot reach across and kill something of yours.

## Agents, leases and command jobs

Desktop leases coordinate agents sharing one Windows identity; agent IDs are cooperative labels,
not authenticated principals. A same-user program can impersonate an ID or use native Windows APIs.
Lease ownership does not restrict filesystem/network access or autonomous application behavior.
Command job APIs enforce their recorded agent ID for discovery, reads and cancellation. See
[multiple agents](MULTI-AGENT.md) for scope and emergency Stop behavior.

`seat_exec` adds noninteractive command execution with captured output. The command runs as the
seat user, with inherited environment and shared files/network access. A Windows job owns only its
new worker and descendants, with hard lifetime/output limits. Output may contain application secrets;
the request, argument values and environment overrides are not logged. Jobs are not a filesystem or
network sandbox. Do not restart the seat host while an agent depends on a running build/server.

`scripts/repair-seat-input.ps1` is an opt-in administrator repair for a stuck GameInput helper.
It uses Windows' child-session API to verify the caller's child, checks the requested process's name,
session and relationship to the running GameInput service, then stops only that helper. It does not
stop or reconfigure either machine-wide GameInput service. `-WhatIf` verifies the target without
stopping it. The service may recreate a helper; this is not an automatic recurring repair.

- Give it the **MCP server**, not a shell in your session. Its tools act in the seat and on the
  agent's own jobs, but they include `seat_exec`, which runs any command as you, process control and
  the seat browser profiles, so connect only agents you would trust with your account.
- The daemon and an agent share one seat. **Your stop button always wins**, because the daemon owns
  the lifecycle and the agent is a client. Over MCP, only `seat_start` and `seat_lease` acquisition
  start a seat; other tools report that Anode or its seat is not running instead of bringing back
  a seat you stopped.
- Watch the log at `%LOCALAPPDATA%\Anode\anode.log`. Every launch, stop and failure is recorded with a
  timestamp and a role.
- The CLI/MCP runtime has no telemetry, update check or remote control endpoint. The seat uses
  loopback RDP. The separately invoked installer downloads releases and checksums from GitHub;
  offline installation is available. Agent registration uses the installed clients' CLIs.

## Reporting a problem

Report a security problem privately: on GitHub, open this repository's **Security** tab and choose
**Report a vulnerability** (https://github.com/skulitom/Anode/security/advisories/new). Please don't
open a public issue for it. For any other problem, open an issue at
https://github.com/skulitom/Anode/issues.
