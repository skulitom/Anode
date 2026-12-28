## What's new in 0.11.6

This patch fixes several bugs, updates two dependencies, and lets `seat_screenshot` save its picture to a
file; the README now comes in Chinese too. There are still 41 tools.

- **`seat_observe` reaches a web page in one call.** In Chrome, Edge and Electron windows, the tabs and
  toolbars used the observation up before its page, and the first call often had no page at all. The
  page now comes first, `maxDepth` counts from it, and a page that isn't there yet gets up to a second
  to appear, so agents find a page's fields and buttons with the default limits. Observations of every
  window are also faster, most of all on a PC with many programs running.
- **`anode configure` works from a PowerShell 7 terminal.** Typed in PowerShell 7 (`pwsh`), it
  registered the MCP server, then stopped with "Get-FileHash is not recognized" while installing
  the agent skill: it exited with an error, and with both Codex and Claude Code installed, Claude
  Code was never registered. Windows PowerShell and cmd were not affected. If you ran it from
  PowerShell 7 before, later runs leave the half-installed skill alone: delete the `anode-desktop`
  folder under `.agents\skills` or `.claude\skills` in your user folder, then run `anode configure`
  again.
- **`anode --version` at a PowerShell or cmd prompt prints, and the prompt waits.** Typed at a
  prompt, short commands such as `anode --version` printed nothing and set no exit code, because
  `anode.exe` is a GUI program and shells don't wait for one. The package now has `anode.com`, a
  7 KB console launcher that shells find first when you type `anode`; it runs `anode.exe`, waits,
  and returns its exit code. `| Out-Host` is no longer needed at a prompt.

- **`seat_screenshot` can save the picture as evidence.** Pass `saveAs` (a new file name such as
  `step-1.png`, or `.jpg`/`.jpeg` with `format: "jpeg"`) and the image is also written to Anode's
  `screenshots` folder, beside `anode.log`; the reply gives the file's full path and SHA-256 beside
  the picture, so the screenshot outlives the agent session. An existing file is never replaced.

- **Apps a seat disturbs on your desktop are named.** A seat is your account signing in again, and
  some apps react on your desktop: TeamViewer signs out until the seat stops, and Raycast, when it
  opens at sign-in, exits. `anode doctor` warns about both, `anode start` prints the note once the
  seat is ready, and `seat_capabilities` reports it as `desktopApps`, each with its fix. Anode
  can't prevent either.
- **An agent that paused carries on without a failed call.** After a pause longer than its lease, an
  agent's next desktop call was refused with "The desktop lease is absent or expired", even with the
  desktop free. The MCP server now takes a free desktop again, for the lifetime the agent had asked
  for, runs the call once and says that it took a new lease. Pointer, keyboard and gamepad input
  still waits until the agent looks at the desktop, and a desktop another agent has taken stays
  theirs. Releasing a lease that had already ended now succeeds.
- **`seat_wait` can return just the control it waited for.** A match returned every control in the
  window, often more than 20,000 characters for a browser window. With `reply: "match"` (CLI:
  `anode wait --match`) it returns only the matching controls, at most 20, with a `snapshotId` to
  act on them, and cuts a long page text around the match. Without `reply` nothing changes.
- **Run in Windows' "Open File - Security Warning" works.** Windows shows that dialog for a downloaded
  program. `invoke` on its Run button reported success, but nothing ran, and later clicks on it did
  nothing either. It now starts the program. When a Windows dialog is still open after `invoke`, the
  result says so.
- **`anode type` can type slower.** `anode type --per-char-ms 40 "text"` sets the milliseconds between
  characters, for a program that loses some at the usual 15. The option goes before the text, and
  everything after it is typed.
- **`anode.log` no longer grows without limit.** At 10 MB the log becomes `anode.1.log`, replacing the one
  before it, so the two together stay near 20 MB. Copy the older one first if you need to keep its lines.
  A log that is already longer when you update is renamed whole, so the space it takes comes back only
  after the next 10 MB.
- **A slow writer no longer costs other log lines.** Each part of Anode locked the shared log while it wrote, so
  when one stalled, the others gave up after a second and lost their line. They now write side by side.
- **Listing windows is many times faster.** For each window, Anode asked .NET three times which Windows
  session its process is in, and .NET answers by listing every process on the PC. With 33 windows and
  about 770 processes, listing the windows took 1.9 seconds on a fast PC, and longer the busier it was; it now
  takes about 5 ms. Windows are still refused outside the seat's session (#158).
- **Looking at windows and controls on a busy PC.** A user reported that with the CPU near its limit
  `seat_windows` and `seat_capabilities` failed with "The app's accessibility provider did not
  respond within 10 seconds", though neither asks an app's provider. Each of these calls, and each
  observation and control action, started an Anode process of its own and paid for the start out of
  those ten seconds. One process now stays and serves them in turn, so most calls no longer pay for a
  start (about 0.1 seconds on a fast PC, more on a busy one). The ten-second failures themselves were
  not reproduced, so this is not shown to end them. The start, the wait for the process to take
  the request and the work now have limits of their own, and the error names the one that ran out and
  says that a busy PC can cause it. A process that ran out of time is ended and replaced, and an action
  is never sent twice. Window actions still get a process of their own (#158).
- **Startup no longer waits for optional diagnostics.** A seat could be ready while the CLI or MCP
  reported a timeout after five seconds. Both now ask the daemon directly whether the seat is ready.
  `anode status` still checks the seat host, Steam and the desktop lease (#158).
- **A seat whose host is slow to answer once.** After starting a seat, Anode asked its host for a sign
  of life once and gave the seat up when none came within ten seconds. On a busy PC it now asks again
  for about 30 seconds, until Stop, and both messages about a host that doesn't answer say that a busy
  PC can cause it (#158).
- **A seat host that can't reach a busy Anode at first keeps asking.** Before it serves, the seat host asks the
  daemon whether its session is the seat. It took five to ten seconds of silence for a no and ended, and the
  seat failed 90 seconds after it was started with "its host never answered". It now asks a silent daemon again
  for up to a minute, and the process that looks at windows and controls for up to 25 seconds. A daemon's
  answer that the session is not the seat is still final at once, and the error and `anode.log` now tell the
  two apart. A question that fails in another way, such as access refused by an Anode started as administrator,
  leaves a line there too, with what to do; it used to end the host without a word. A seat also takes one seat host at a time, so one started while the first still asks can't serve
  the same seat beside it. This was found by reading the code; whether it is behind the reported failures is
  not known (#158).
- **What to quit when another Anode has the seat.** The refusal now says that stopping the other
  Anode's seat is not enough, and that quitting it (**Quit Anode** in its tray menu) is.
- **`ps kill` on a program that has already closed.** When the program had exited before the seat
  closed it, `anode ps kill <pid>` and `seat_kill_process` failed and the seat host logged an error.
  They now answer that it had already exited (`"alreadyExited": true`), and nothing is logged as an
  error. A process outside the seat is still refused.
- **.NET 10.0.16.** Release builds include Microsoft's 8 December security update of the .NET 10
  runtime (10.0.16, from 10.0.14).
- **Dependencies.** Seat audio uses NAudio.Wasapi 3.4.0 (was 3.3.0), with NAudio.Core 3.4.0. `anode
  setup`'s Remote Desktop service handling uses System.ServiceProcess.ServiceController 11.0.1 (was
  10.0.14). It brings System.Diagnostics.EventLog 11.0.1, which replaces the .NET runtime's own copy;
  Anode reads the Remote Desktop client's event log with it to say why a seat could not connect. No
  change in behaviour.
- **One seat per PC.** When another Anode has the seat, the refusal and `anode help` now say that
  Windows allows one seat per PC at a time, as the docs do; they said "per session".
- **A README in Chinese.** `README.zh-CN.md` translates the README; the English one prevails, and
  the linked docs stay in English, apart from the page below. The README's first screen now says
  when the seat is hidden: when your agent starts Anode over MCP, or you run `anode start --hidden`;
  `anode start` and `anode up` open its viewer, and `anode show` opens it later.
- **Sharing one seat between agent sessions.** A new page, in English and Chinese
  (`docs/SHARING-A-SEAT.md`), covers waiting in line for the desktop, what ends a lease, what keeps
  the next session waiting, keeping a screenshot as a file, and the smallest seat display.
- **The privacy page names every request.** `docs/PRIVACY.md` now also lists the installer's
  release lookup on GitHub's API, the help links that open a docs page in your browser when you
  choose one, the seat audio an agent can record, and the `screenshots` folder that `saveAs` fills.
- **winget.** `winget install skulitom.Anode` is in the README and the installation guide, with
  how to update and remove it.
- **The Windows-MCP guide is brought up to date.** `docs/WINDOWS-MCP.md` was tested with Windows-MCP
  0.8.8. It now names the three security advisories that cover that release (its start script
  enables none of those tools) and the opt-out and gate policies released since. The changelog's
  dates for 0.11.3 to 0.11.5 now match the days those releases were published.

**Known issues.** A long web page can use an observation's limits up, so the browser's address bar
may be missing from it: press Ctrl+L with `seat_key` to reach it.

**Validation.** The quick checks, the documentation check and Windows CI (build, packaging,
installation, distribution, and the environment self-test on a GitHub-hosted Windows runner) passed
on the release commit. The owner's live check, `scripts\release-check.ps1` (native controls, Chrome
forms, real input, File Explorer, an agent's MCP calls and display changes on Windows 11), runs on the
release commit before it is tagged; its summary and coverage limits are in the
[validation record](https://github.com/skulitom/Anode/blob/main/docs/RELEASE-READINESS.md#0116-release-validation).
See the [changelog](https://github.com/skulitom/Anode/blob/main/CHANGELOG.md) for every change.

## Install or upgrade

Download **anode-windows-x64.zip** for the portable executable, agent connector and docs. Release
builds include .NET 10.0.16; no SDK or runtime installation is needed.

For a per-user installation, download **install.ps1** and run it in PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

It adds Anode to your PATH, the Start menu and **Settings → Apps → Installed apps**. For a first
installation, open a new terminal and run:

```powershell
anode doctor | Out-Host
anode setup | Out-Host
anode configure | Out-Host
anode start --hidden | Out-Host
anode capabilities | Out-Host
```

`configure` finds installed Codex and Claude Code CLIs and backs up their settings. Restart the
agent afterward. Other MCP clients can launch `anode.exe` with the argument `mcp`.

**Upgrading:** save seat work, run `anode quit` (which closes every program in the seat), and close
agent sessions using Anode. Install 0.11.6, start Anode again and restart those agent sessions.
Run `anode configure` to refresh the installed skill.

Requires 64-bit Windows 10/11 Pro, Enterprise or Education, or Windows Server with a Remote Desktop
host. Windows Home is unsupported; ARM64 is not validated. `setup` asks for administrator permission
to enable Remote Desktop and child sessions and can restart Remote Desktop Services.

The installer verifies **SHA256SUMS**. Binaries and scripts remain unsigned, so Windows may display
a SmartScreen warning. Checksums detect corruption; build attestations identify the release
workflow. Anode is desktop isolation for trusted agents, not a security sandbox.

See [installation, updates and removal](https://github.com/skulitom/Anode/blob/main/docs/INSTALL.md),
[agent configuration](https://github.com/skulitom/Anode/blob/main/docs/CONNECTING-AGENTS.md),
and the [changelog](https://github.com/skulitom/Anode/blob/main/CHANGELOG.md).
