# Changelog

## 0.11.6 — 2026-12-27

- **Run in Windows' "Open File - Security Warning" starts the program.** `seat_element` with `invoke` reported
  success there while nothing ran, and later clicks on Run did nothing either (Compass B-019). .NET's UI
  Automation client had made the button itself the foreground window, which left its dialog inactive, and
  the warning ignores Run then, and for about a second after it comes to the front. Before `invoke`, `toggle` or
  `select`, Anode now brings a Win32 button's window to the front unless it is minimized, puts the focus on the
  button, and gives a dialog that has just come to the front 1.5 seconds, then checks that the button is still the same.
- **`invoke` says when the dialog is still open.** After pressing a button in a Windows dialog, the result has
  `dialogOpen: true` and a note if the dialog hasn't closed within half a second, so a press that
  had no effect no longer looks like one that worked.
- **`anode type --per-char-ms N` sets the pace.** The CLI always typed 15 ms apart, and an option after
  `type` was typed as text, so a program that loses characters at that pace could only be typed into
  through `seat_type` (Compass B-022). The option (0 to 1000) goes before the text; everything after it is
  still typed. A first word `--per-char-ms` or `--perCharMs` is now read as the option.
- **`seat_observe` reaches a web page in one call.** In Chrome, Edge and Electron windows the tabs,
  toolbars and bookmarks used the observation's limits up before its page, the first call often had
  no page at all, and the page's controls sat below the default depth (Compass B-014). Their page is
  now read first, `maxDepth` counts from the page, and a window without one yet gets up to a second
  to list it, so `seat_observe`, `anode inspect` and `seat_wait` find a page's fields and buttons with
  the default limits. The browser's own controls follow, as far as the limits allow. Other windows
  keep their order.
- **Observations read more controls in their four seconds.** For every control, Anode looked up its
  process in a list of all processes on the PC, 20 to 50 ms each time. It now asks Windows about that
  one process: on a PC with 875 of them, a Chrome window's 63 controls took 0.7 seconds instead of 2.3.
  A control outside the seat is still refused.
- **Apps a seat disturbs on your desktop are named before they surprise you** (#150). A seat is your
  account signing in again, and some apps react on your desktop: TeamViewer's service moves to the
  seat and signs TeamViewer out until the seat stops, and Raycast, when it opens at sign-in, starts in
  the seat while the copy on your desktop exits. `anode doctor` now warns about both under **Apps on
  your desktop**, `anode start` prints the note once the seat is ready, and `seat_capabilities` reports
  it as `desktopApps`, each with its fix. Troubleshooting has a section on both. Anode only reads: it
  never ends or reconfigures these apps.
- **`anode configure` from a PowerShell 7 terminal.** The connector's Windows PowerShell 5.1 child
  inherited PowerShell 7's `PSModulePath` and could not find `Get-FileHash`, so configure stopped
  while installing the agent skill, before registering the next client. The child now builds its
  own module path (Compass B-082).
- **`anode --version` at a PowerShell or cmd prompt prints, and the prompt waits.** `anode.exe` is a
  GUI program so that a seat never flashes a console window, and shells don't wait for one: typed at
  a prompt, `anode --version` and other short commands printed nothing and set no exit code (a winget
  moderator met it validating the package). The package now has `anode.com` beside `anode.exe`, a
  7 KB console launcher that shells find first when you type `anode`: it runs `anode.exe`, which
  writes to that console, and returns its exit code, so `$LASTEXITCODE` and `%errorlevel%` work and
  `| Out-Host` is no longer needed. Ctrl+C still stops a command, and `anode up`, a foreground command,
  now holds the prompt until Anode quits, as the usage guide says (`anode start` runs it in the
  background). Scripts and MCP clients that name `anode.exe` by its full path, and the Start menu,
  work as before; an MCP client registered as the bare `anode` goes through the launcher.
- **`seat_screenshot` can save the picture as evidence.** Its new `saveAs` argument (a file name such as
  `step-1.png`, or `.jpg`/`.jpeg` for JPEG) also writes the image as a new file in Anode's
  `screenshots` folder, beside `anode.log`, and the reply gives the file's full path and SHA-256
  beside the picture, so a screenshot outlives the agent session. Paths, device names and existing
  files are refused before anything runs. Without `saveAs` nothing changes. The CLI's `anode shot <file>` already wrote files.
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
  They now answer that it had already exited (`"alreadyExited": true`), and nothing is logged as
  an error. A process outside the seat is still refused.
- **.NET 10.0.16.** Release builds include Microsoft's security updates of the .NET 10 runtime of
  [10 November](https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.15/10.0.15.md) and
  [8 December](https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.16/10.0.16.md) (10.0.16, from
  10.0.14). No change in Anode's behaviour.
- **Dependencies.** Seat audio uses NAudio.Wasapi 3.4.0 (was 3.3.0), with NAudio.Core 3.4.0. `anode
  setup`'s Remote Desktop service handling uses System.ServiceProcess.ServiceController 11.0.1 (was
  10.0.14). It brings System.Diagnostics.EventLog 11.0.1, which replaces the .NET runtime's own copy;
  Anode reads the Remote Desktop client's event log with it to say why a seat could not connect. No
  change in behaviour.
- **One seat per PC, in Anode's own words too.** When another channel's Anode has the seat, the
  refusal and `anode help` said "Windows allows one seat per session". Windows allows one connected
  child session per system, as the README and the docs say, so they now say "one seat per PC at a
  time". The quick check that covers the refusal is renamed "one seat per PC" to match.

## 0.11.5 — 2026-12-02

- **`seat_run` no longer freezes the seat behind a Windows prompt.** Starting a file Windows marks
  as downloaded, such as a script or a shortcut to one, shows "Open File - Security Warning" on the
  thread that asked to start it, and the seat host waited there: the call timed out, and every
  later desktop tool queued behind it until the seat host was ended. The start now runs on a thread
  of its own. If Windows hasn't started the program after 10 seconds (or at the request's
  deadline), `seat_run` and `anode run` answer with `"pending": true` and a summary that says to
  look at the seat and answer the prompt; the program starts once it is answered. Ordinary starts
  and failed starts answer as before.
- **.NET 10.0.14.** Release builds include Microsoft's 25 October security update of the .NET 10
  runtime (10.0.14, from 10.0.13; CVE-2026-111497, CVE-2026-70197, CVE-2026-102870 and
  CVE-2026-114148). No change in Anode's behaviour.
- **Dependencies.** Seat audio uses NAudio.Wasapi 3.3.0 (was 3.2.0), and `anode setup`'s
  Remote Desktop service handling uses System.ServiceProcess.ServiceController 10.0.14 (was
  10.0.13). No change in behaviour.
- **Quoted `--` in the by-hand setup lines.** The docs' `claude mcp add` and `codex mcp add` lines
  write `"--"`, because PowerShell drops a bare one when the client is an npm `.ps1` script. The
  dev channel's `claude` line then failed on `--channel`. `anode configure` registers the same
  entry either way.
- **Says what it is for.** The one-line description that the server, the MCP Registry entry, the
  Claude Code plugin, the MCPB bundle, Scoop and winget show now reads "Background computer use on
  Windows for AI agents: GUI automation, screenshots and app testing.", and the skill's description
  opens with "Background computer use on Windows". The MCPB bundle's long description also says
  that the seat needs your Windows password, again at every Reconnect, if you sign in to Windows
  only with a PIN or Windows Hello. No change in behaviour.
- **An Agent Plugins 1.0.0 package.** A root `plugin.json` and `mcp.json` (`anode mcp` over stdio)
  let clients that read that standard, such as Codex and GitHub Copilot CLI, install Anode as a
  plugin from this repository; `scripts/test-distribution.ps1` checks both. The Claude Code
  plugin in `.claude-plugin/` is unchanged. The format has no tool timeout, so a client that
  installs this package uses its own default (60 seconds in Codex); start the seat with
  `anode start --hidden` first, or register with `anode configure codex` instead of the
  plugin, which sets 420 seconds
  ([Connecting agents](docs/CONNECTING-AGENTS.md#2-codex-cli)).
- **MCP 2026-07-28.** The server also answers the 2026-07-28 revision of MCP: `server/discover`,
  and requests that carry their version and capabilities in `params._meta` instead of following an
  `initialize` handshake. A client that asks only for that revision now sees the tools. Clients
  that use an older revision get the replies they got before.
- **MCP discovery on Linux.** Directories that check servers on Linux can build Anode's MCP host
  from source (the repository's `Dockerfile`, or `src/Anode.Mcp`) and list its tools. Anode still
  runs only on Windows: every tool call on Linux answers that Anode needs Windows 10 or 11.

## 0.11.4 — 2026-10-31

- **A desktop action longer than the lease's lifetime no longer ends with the lease gone.** Each
  action extended its owner's lease to a full lifetime from when it started, so one that ran
  longer, such as a `steam_launch` of up to 175 s under the default 120 s, finished with the lease
  already expired: the agent had to acquire the desktop again (and, over MCP, look again), and an
  agent waiting in line could take it in between. While it ran, the owner's renew was refused as
  expired, and its next action, queued behind it, was refused when its turn came. An action now
  keeps the lease while it runs and leaves a full lifetime from when it ends, as `ttlSeconds`
  ("lease lifetime after your last desktop action") always said. A lease that ends for another
  reason, such as its client exiting, still refuses the queued action.
- **Desktop commands ask for a missing agent ID or lease token before connecting.** With Anode
  stopped, a command such as `anode type hi` run without `ANODE_AGENT_ID` (or `--agent`) said
  "Anode is not running" (exit 1), and once Anode was started it failed again, now for the missing
  ID. Every command that needs the desktop lease now names the missing agent ID or lease token
  first, before it connects (exit 2, as `anode lease` already did); `job` and `jobs` do the same
  for their agent ID. Status, `show`, `hide`, `kill`, `quit` and the other commands that need
  neither behave as before.
- **Scrolling waits for the screen to catch up before it replies.** A wheel scroll or PageDown
  answered before a browser finished drawing it, so the next screenshot could show the old page
  and a click based on it could land on a different element. Wheel scrolling and PageUp, PageDown,
  Home and End now wait for the screen to settle, up to about 2.5 seconds, and report whether it
  settled, stayed unchanged, kept changing or could not be checked. An already moving screen
  skips the wait after input; if capture fails, the input still runs. A reply that says `changing`
  or `unknown` calls for a fresh screenshot before clicking by coordinates.
- **`anode doctor` warns when Windows signs local accounts in as Guest.** With the "Guest only"
  sharing model (`HKLM\SYSTEM\CurrentControlSet\Control\Lsa` `ForceGuest = 1`, set by some
  security suites and hardened images), Windows turns every network sign-in of a local account
  into the built-in Guest account, disabled by default, so the seat could never sign in, even
  with the password the lock screen accepts. `anode doctor` reported every row `[ok]`, and the
  seat's error was only Remote Desktop's generic "extended reason 0". Doctor now has a **Local
  account sign-in** row that warns while it is set, a failed seat sign-in's `lastError` names it, and
  [TROUBLESHOOTING](docs/TROUBLESHOOTING.md#windows-refuses-the-right-password-for-a-local-account)
  covers substatus `0xC0000064`, how to check the setting and its Classic value. Anode never
  changes the setting. ([#57](https://github.com/skulitom/Anode/issues/57))
- **`anode display` says why it can't read the seat's status.** With no size, scale or reset to
  change, it exited 1 and printed nothing when its status request failed: an `ANODE_AGENT_ID`
  that Anode refuses, a daemon refusal, or a lost or timed-out connection, while `anode status`
  in the same terminal gave the reason. It now prints that reason on stderr, with or without
  `--json`, and still exits 1.
- **`anode type`, `anode steam` and `anode gamepad` refuse bad arguments before connecting.**
  Text too long for one call, an empty, over-long or malformed `--exe`, a gamepad `--ms` outside
  0-10,000 and an unknown button name were checked only after the CLI reached Anode, so with
  Anode stopped they answered "Anode is not running" (exit 1) instead of the real error (exit 2).
  An unknown gamepad button, axis or trigger was not checked until the seat host, which first
  asked for an attached controller: `anode gamepad tap jump` said "Attach one first", and over MCP
  `gamepad_tap` and `gamepad_set` took the desktop lease and asked for a fresh look before refusing
  the name. Both now refuse it at once and list the names that work. The CLI's refusals name
  `--exe` (MCP's `steam_launch` now says `arguments.exe`), and a too-long `anode type` names the
  CLI's 15 ms pace instead of `perCharMs`, an MCP argument the CLI doesn't have.
- **Programs Anode starts to outlive a command no longer hold the caller's output.** When the
  CLI or MCP server can't start Anode through the Task Scheduler, it starts it as a child process;
  that child inherited every inheritable handle, including a piped CLI's output or the MCP
  client's pipes, so a command such as `anode lease acquire | Out-String` waited until Anode
  itself exited. `anode browser --sign-in`, piped to `Out-Host` as the README advises in
  PowerShell, likewise waited until the browser was closed. Both now inherit no handles and get
  no standard handles, like a daemon the Task Scheduler starts, so a daemon started this way also
  no longer attaches to the terminal it was started from.
- **A log line waits longer for other writers before it is dropped.** The daemon, the seat host,
  the CLI and MCP servers all append to `anode.log`, and a line waited only about 100 ms for the
  others before it was dropped and `logError` set; eight writers on a slow machine outlasted that.
  A line now waits up to a second. Once a write has failed, later lines wait the old 100 ms until
  one succeeds, so a log another program keeps locked costs one long wait, then 100 ms a line as
  before, not a second a line.
- **New guide: keep working while Windows-MCP clicks.** [docs/WINDOWS-MCP.md](docs/WINDOWS-MCP.md)
  starts CursorTouch's Windows-MCP inside the seat with `anode run`, where its control gate (0.8.8)
  should see only the seat's input, not yours. It has the setup steps, a Claude Code config and a
  measured run with nobody at the PC: 13 tool calls over two clients, no gate trip, and in 240 s the
  user's pointer never moved and their foreground window never changed. Docs only; no code changed.
- **Skill, docs, packaging and dependencies.** The `anode-desktop` skill, which is also
  `anode_guide`'s text, shows the user the exact install commands and waits for their yes; it
  downloads `install.ps1` from a named release, not `latest`, checks its SHA-256 against that
  release's `SHA256SUMS` and installs that version. `SECURITY.md` asks for vulnerability reports
  through GitHub's private **Report a vulnerability**. The Windows scripts and the solution file are
  stored with CRLF line endings that Git never converts, so every checkout and archive has the
  same bytes. CI's actions are pinned to commits and kept current by Dependabot; the build runs
  `actions/checkout` 7.0.1, `actions/setup-dotnet` 6.0.0 and `actions/upload-artifact` 7.0.2. Seat
  audio uses NAudio 3.2.0.

## 0.11.3 — 2026-10-18

- **A seat stopped during a display change stays stopped.** If an agent's `seat_display`
  reconnect failed at the moment someone stopped the seat, the failure could land after the stop
  and report the signed-out seat as `detached`, with advice to press **Reconnect**; and if the
  seat was started again straight away, the late failure could end that start with the old seat's
  reconnect advice, or a late success carry the old seat's display into the new one.
  The same could happen when a lost seat-host connection was noticed during a stop. A change
  that ends after a stop now only answers "The seat was stopped while its display was changing."
- **A refused Reconnect leaves a running seat alone.** If Remote Desktop, its listener or child
  sessions stopped working while a seat ran, **Reconnect** and **Sign in…** were refused, as they
  should be, but the refusal also set the seat to `error` while its programs and agents carried
  on. After that, a `seat_display` reconnect disconnected the viewer and answered "The seat was
  stopped while its display was changing", and the next viewer disconnect dropped the seat's host
  as a failed start, so agents lost the seat. The viewer now says what is missing and that the
  seat keeps running, and nothing else changes.
- **Reconnect works on a seat that signed in with your password, and a detached seat says why
  screenshots fail.** When a seat that had signed in through **Sign in…** lost its viewer, its
  message said to press **Reconnect**, but Reconnect tried automatic sign-in, which can't work
  for that seat (disconnect reason 2055 on every press), and reported "The seat could not start"
  though the seat was still running. Reconnect now asks for the password again, and the seat and
  its programs carry on. Agents saw only `state: detached` and a capture error blaming a hidden
  or minimized viewer; `seat_status` now gives the reason and the user's reconnect step in
  `lastError`, the capture error says the viewer is disconnected, and `seat_display` on such a
  seat gives the same explanation instead of advising `anode quit`. Windows' own causes are
  named: extended reason 17, for example, now reads "The seat's display driver failed" instead
  of blaming an administrator or the network.
- **Log times read the same in every Windows language.** `anode.log` and the emulator log stamped
  each line in the format of Windows' regional settings: on Thai Windows the year came out as 2569,
  on Saudi Windows as a Hijri year, and on Finnish Windows the time as 23.34.16, so logs from
  different PCs didn't sort or parse alike. Screenshot file names and the date `rendering --restore`
  gives for a backup had the same flaw. Log lines now always read `2026-10-13 23:34:16`, and
  screenshot names and backup dates always use the Gregorian calendar.
- **CLI errors name the flags you typed.** `anode audio listen --ms 50` said "--durationMs must be
  at least 100", `anode android adb <serial> --timeout 200` named `--timeoutSeconds`, and
  `anode android shot <serial> --width 0` named `--maxWidth`; retyping those flags failed. They now
  name `--ms`, `--timeout` and `--width`. `anode shot --width 0` and `anode gamepad tap a --ms 70000`
  printed the tool's own `arguments.maxWidth` and `arguments.ms` text, and `shot` connected to the
  daemon before checking; both now name the flag, and `shot` checks first. `anode ps kill 0` is
  refused as a process id below 1.
- **A busy desktop tells CLI users how to wait in line.** `anode lease acquire` on a desktop another
  agent held said "Acquire with waitSeconds to wait in line", an MCP argument the CLI doesn't take;
  it now says `--wait SECONDS`. TROUBLESHOOTING's `seat_busy` section said "there is no queue", so a
  CLI user retried without `--wait` and could keep losing the desktop to agents already in line. It
  now describes the first-come line and `--wait`, and says that an acquire without a wait is refused
  while agents wait, even when the desktop is free.
- **A long key hold no longer takes the seat offline.** `seat_key` accepted `holdMs` up to 60000,
  but the seat held the key for the whole time without watching the request's 60-second deadline.
  A hold near the maximum ran past it: Anode lost its connection to the seat and reported it
  `detached`, every agent's desktop calls failed until someone started the seat again, and the agent
  was told its key timed out though it had been pressed. A key hold or `gamepad_tap` now lets go when
  its request runs out of time and answers `timed_out` in time, and both take at most 10000 ms
  (`gamepad_tap` already stopped at 10 seconds but accepted up to 60000).
- **.NET 10.0.13.** Release builds include Microsoft's October security update of the .NET 10
  runtime (10.0.13, from 10.0.12).
- **`anode selftest` no longer fills your log with things that never happened.** Each quick
  self-test wrote about 110 lines into `anode.log` from its stand-ins: Steam games and emulators
  launched, Chrome opened on Play Console, "Windows could not sign the seat in (disconnect reason
  2055)", "logoff failed: Access is denied". TROUBLESHOOTING's first steps run the self-test and
  then point at that log. The checks now log to `%TEMP%\anode-selftest-<pid>.log`, deleted when
  every check passes and named in the output when one fails; only the real `anode mcp` server one
  check starts still logs its start and stop.
- **Input waits for a look after Anode takes the lease, not just the first call.** When a lease
  lapsed and an agent's next click made Anode take the lease again, that click was refused with a
  request to observe first, but the keys and text the client had already sent behind it ran, and
  could land on whatever window had come forward meanwhile. Now, from the moment Anode takes the
  lease for an agent, or the agent's lease ends, its pointer, keyboard and gamepad input is refused
  until it observes the desktop (`seat_screenshot`, `seat_observe`, an unfiltered `seat_windows`,
  or a `seat_wait` that matched). That includes input after a launch, window or job call that took
  the lease, whose reply now says so, and after acquiring again once a lease ended. The Android
  guide notes that adb run from your own shell doesn't keep the lease.
- **`seat_window` `raise` says when it didn't take.** Raise answered `requested` while Windows
  kept the window behind the foreground window: Anode's desktop worker has no foreground rights,
  which Windows requires to bring a window to the top, and the call succeeds anyway. Raise now
  waits for a minimized window to restore and retries once with the seat's foreground input
  attached, still without activating the window. It answers `raised: true`, or `raised: false`
  with the covering window in `coveredBy`, including its `windowId`; `focus` then brings the window
  forward with keyboard focus. An always-on-top window that still overlaps it is named in
  `topmostAbove`.
- **`seat_key` knows the backtick key by the names agents try.** Anode had the `` ` `` key only as
  `` ` `` or `tilde`, and its "Unknown key" error listed letters, digits and a few names, so agents
  tried `grave`, `backtick`, `oem3` and `Oem3` in turn and gave up. Punctuation keys now also go by
  Windows' names (`VK_OEM_3`, `oem3`) and plain ones (`grave`, `backtick`, `equals`, `hyphen`,
  `apostrophe`), Windows' constant names such as `VK_RETURN` work, and the error lists punctuation
  and `vk<hex>`. A chord with an empty part, such as `ctrl++`, pressed ctrl alone and reported
  success; it is now refused, and the plus key is `plus`. `seat_key`, `anode key` and the daemon
  check the chord before anything reaches the seat, and a `vk<hex>` code outside `vk01` to `vkFE`
  is refused.
- **A refused `gamepad_set` changes nothing.** Anode set each button, stick and trigger of a
  `gamepad_set` as it read them, so when a later name was unknown (`dpad_up`, say) the call
  failed but what came before it stayed in the controller's next report: the agent's following
  `gamepad_set` or `gamepad_tap` sent it, and the game saw A held that the agent thought it never
  pressed. Every name is now checked before anything is set. A trigger passed as a button
  (`gamepad_set` buttons `{"lt": true}`, or `anode gamepad hold lt`) was told "Unknown gamepad
  button 'lt'. Use … lt or rt."; it now hears that `lt` is a trigger, to tap or to set under
  `triggers`. `gamepad_tap` also takes `l2` and `r2`, as `triggers` does.
- **`anode quit` ends Anode while the sign-in dialog is open.** With the credential dialog of
  `anode start --sign-in` waiting for an answer, `quit` stopped the seat but Anode kept running, and
  the CLI gave up after 60 seconds with "Anode accepted quit but is still running". Windows' dialog
  runs its own message loop on the viewer's thread, which took Anode's exit request and kept the
  thread, and the Remote Desktop control can't cancel its prompt. A later `anode start --hidden`
  then reached that Anode, which went back to the credential dialog. Now, when the viewer's
  thread is still held 5 seconds after quit, Anode removes its tray icon and ends its process.
  Once quit has begun, a start, an acquisition or **Sign in…** is refused with "Anode is quitting"
  instead of creating a seat that would outlive the exit.
- **Docs and release tooling.** TROUBLESHOOTING's "type slower" advice now says `perCharMs` is a
  `seat_type` option that `anode type` lacks. The README links the Anode Business licence.
  `scripts\release-check.ps1` runs the release's live check as one command and writes evidence
  that names the commit; CI runs the environment self-test on a GitHub-hosted Windows runner; the
  quick checks take about 2.3 s less. The two checks that create the hidden viewer no longer fail
  when a slow machine takes more than a few seconds to load Remote Desktop's control for the first
  time; a control that never appears, or a hang after it, still fails, and says which and how long.

## 0.11.2 — 2026-10-10

- **Release tooling on Windows PowerShell 5.1.** The registry-entry generator now resolves its
  default output path after parameter binding, so omitting `-OutFile` works in both PowerShell 5.1
  and PowerShell 7.
- **A finished job's reply holds all its output.** `seat_job` and `anode job` could answer `finished: true`
  with the end of the command's output missing, when the command ended while the reply was being put
  together: it read the output first and the status second. An agent that stops reading at `finished:
  true` lost the end of the log, often its summary. The reply now reads the status first, so `finished:
  true` comes only with the output to its end.
- **`set_value` checks that the value took.** On a Chrome drop-down list (`<select>`), `seat_element`
  `set_value` reported `performed` while the list kept its old choice, so an agent could submit a
  form with the wrong option. Anode now reads the control back: if it still shows its old value 1.5
  seconds later, the action fails and says to expand the list and select the option. A control that
  reformats the value succeeds and returns what it now reads.
- **`seat_observe` lists each control once.** While a Chrome drop-down list was open, `seat_observe`
  returned the window's tree nested inside itself, over and over, until its element budget ran out.
  An app can list one control in two places, or even inside itself. The walk now skips a control with
  the same UI Automation runtime ID as one it has already listed, without using the budget, and
  `skippedRepeats` says how many it skipped.
- **Packaged apps' Anode folders.** A daemon started by a desktop app that redirects AppData, such
  as the Claude desktop app, keeps its log and state in that app's
  `%LOCALAPPDATA%\Packages\<app>\LocalCache\Local\Anode`, which the privacy, install and troubleshooting
  pages now say. `anode rendering --restore`, which the uninstaller runs, looked only in
  `%LOCALAPPDATA%\Anode` and reported no backup. Without `--state-dir` it now also restores a backup
  saved there, and lists them with their values, changing nothing, when several apps saved one.
  Inside such an app it refuses and asks for your own terminal.
- **Faster desktop startup.** CLI and MCP skip their initial connection wait when no daemon is
  present, while still waiting for one that is starting. Reconnects retain their existing host
  reuse window.
- **Quicker startup feedback.** Readiness, failure and Stop wake waiting startup calls immediately.
  MCP connects as soon as it launches the daemon, and failed host connections retry sooner.
- **Queued requests keep their deadline.** A request that waited behind another long operation, such as
  typing, got a full 60 seconds of its own once it reached the seat. So it could still be running when
  the daemon gave up on it: the reply was lost and the seat showed as `detached` until it was
  reconnected. The daemon now forwards the time a request has left, the seat takes its own waits off as
  well, and a desktop operation is stopped a second before its time runs out, so one queued behind
  another answers, or fails, in time.
- **A desktop action that runs out of time says so.** An action stopped at its deadline, such as a
  `seat_wait` left with less time than its wait after queueing behind a long display change, answered
  with a bare "TaskCanceledException: A task was canceled.", which said neither that time ran out nor
  whether anything ran. It now fails with `errorCode: "timed_out"` and the time the request had,
  and `started: false` and "Nothing was done" when it was still waiting for the desktop, or
  `started: true` when it was stopped partway; a read-only action says that nothing changed. A request
  whose time ran out before it was even sent also answers `timed_out` with `started: false`.
- **Typing keeps pace with the program.** `seat_type` and `anode type` sent characters as fast as
  Windows took them, so a busy program, such as Chrome editing a long field, could drop and reorder
  them while the call still reported success. Characters now go out 15 ms apart by default, timed
  precisely, and typing pauses while the focused program is busy; `perCharMs` sets the pace. Text
  that can't be typed within the request's time is refused before typing, and a program that stops
  responding, a slow one that runs out the request's time, or input Windows refuses partway ends the
  call with the exact count typed.
- **The sign-in window explains itself.** `anode browser --sign-in` opened a blank window when given
  no address, with its guidance in the terminal behind it. Its first tab now says what the window is
  for and that it must be closed afterwards, and up to 8 addresses open in tabs of their own.
  `seat_browser` and the agent guide hand the user the whole command, address included.
- **A seat profile open on the other desktop is reported.** `seat_browser` and `anode browser
  --sign-in` reported a window while the other desktop had the seat profile open, though a browser
  started there exits without one. Both now refuse, name the browser process that holds the profile's
  lock, found through Restart Manager, and say how to close it, including a Chrome left running in the
  background with no window.
- **Newer control types no longer break observation.** `seat_observe` and `seat_wait` failed on File
  Explorer windows with "Object reference not set to an instance of an object": .NET's UI Automation
  client has no name for the AppBar control type of Explorer's command bar, or for SemanticZoom. Such
  controls now have the role `Unknown`, and `seat_element` acts on them as on any other control. A text
  control that provides no document range or selection is read without them.
- **The uninstaller lists what it leaves.** After removing `anode.exe`, it pointed at `anode setup
  --undo` to turn child sessions off, and named only the logs. It now ends with what really stays on
  the machine, each with how to remove it without Anode: logs and settings (a packaged app's too), a
  Remote Desktop rendering preference not yet restored, the seat's browser and Android Studio
  profiles, still signed in, the copies of agent client settings saved before Anode changed them,
  child sessions, the Remote Desktop host, and the `--fps 60` and `--gpu` values. It says when
  another Anode on the machine shares them. The security page shows how to turn child sessions off
  and restore the rendering preference without `anode.exe`, and a rendering restore that fails
  during removal is reported.

## 0.11.1 — 2026-10-02

- **Safer adb commands.** The seat refuses shared-server commands, including those behind repeated
  `wait-for-*` prefixes, and refuses to replace or remove another device's forwarded local port.
  Emulator startup keeps boot probes inside the caller's reply deadline, including when adb hangs.
- **Display changes are remembered only when confirmed.** The viewer keeps the size Windows
  actually applied. A lost reply is never replayed or recorded as a successful change, and lease
  cleanup still restores the startup display if the original request finishes late.
- **Killed agents release the desktop.** A generated MCP identity tracks its process and start time;
  its lease ends after the process exits and any admitted action finishes. A stable `ANODE_AGENT_ID`
  keeps its existing release-or-expiry behavior.
- **Audio works with older MCP clients.** Protocol `2024-11-05` receives WAV recordings as embedded
  resources; newer clients continue to receive native audio blocks.
- **Tested live on Windows 11.** Native desktop controls, actual Chrome mouse/keyboard delivery,
  four display changes and reset, audio playback/recording, Android boot/capture/stop, hidden-viewer
  pointer isolation and a seat-only Xbox controller passed. A killed MCP client released its lease
  in 406 ms and restored the display before the next client acquired it. Both old and new MCP audio
  formats passed against the running seat. See [release validation](docs/RELEASE-READINESS.md).

- **Ready for directory submissions.** The README leads with desktop isolation and a three-command
  install, keeps a hidden demo GIF placeholder, and includes the MCP Registry ownership marker.
- `publish-registry.yml` publishes to the official MCP Registry using GitHub OIDC, with no secret
  or registry sign-in: a first metadata-only listing on merge, then a per-release MCPB entry once the
  tested bundle is attached. Runs are idempotent. The repository's `server.json` stays metadata-only;
  [the publishing guide](docs/PUBLISHING.md) covers the Claude Desktop test gate and manual directories.
- The Release workflow builds and attests the MCPB bundle and uploads it, its checksum and registry
  entry as a workflow artifact for owner testing. Public release assets remain the ZIP, installer and
  `SHA256SUMS`. CI exercises the generator, validates registry metadata with a pinned publisher, and
  checks the generated entry against the bundle.

## 0.11.0 — 2026-09-29

- **Android apps in the seat.** `android_emulator` (`anode android start|adb|shot|stop`) boots an AVD on
  an emulator inside the seat, on a free port, and returns its serial once it has booted. It starts
  read-only, so tests leave the AVD as it was and can run while the same AVD is open on the desktop.
  `adb` runs for that serial only and refuses commands for adb's server or other devices, and
  `screenshot` returns the device's own pixels. Every Android action checks that its emulator's
  process runs in the seat, so the user's own emulators and phones, which share the adb server, stay
  out of reach. `gpu` picks auto, host or software rendering, naming software as the installed
  emulator does. `android_status` (`anode android`) lists the SDK, AVDs, running emulators and Android
  Studio without starting anything, and the `android_test` prompt walks a release test.
- **Android Studio in the seat.** `android_studio` (`anode android studio`) opens it on a profile of its
  own, with its setup wizard skipped. Android Studio hands a second start on the same settings to the
  instance already running, in any session, so on the user's settings it opened projects on the user's
  desktop; `run` now refuses its launchers. Remains of an uninstalled Studio are skipped.
- **Signed-in web consoles.** `seat_browser` (`anode browser <url>`) opens Chrome or Edge in the seat on
  a persistent seat profile, `%LOCALAPPDATA%\AnodeChrome` or `AnodeEdge`. `anode browser --sign-in`
  opens that profile on the user's own desktop to sign in once, and refuses a terminal inside a
  packaged app, which would keep the sign-in where the seat cannot see it. `run` refuses Chrome and
  Edge on their usual profile, and links they would open, while they run outside the seat, where they
  keep that profile locked. Anyone holding the lease can use the sites signed in there.
- **Tested live** on Windows 11 Pro build 26200 with emulator 36.2.12: `Pixel_9_Pro` (API 36, Google
  Play) booted in the seat from its quick-boot snapshot in 12.2 s on the graphics card, adb reported
  its 1280x2856 screen, a screenshot came back at that size, `adb kill-server` was refused, and it shut
  down on `emu kill`. Android Studio opened at its Welcome screen on its own profile, with no setup
  wizard, and Chrome opened a page in the seat on the seat profile, while `run` refused Chrome and a
  link as long as Chrome ran on the desktop.
- [Android](docs/ANDROID.md#when-an-emulator-does-not-finish-booting) explains an emulator that never
  finishes booting: a quick-boot snapshot that resumes with adb offline, and an AVD that restarts
  during every boot because of a fault in its own disk image, which the kernel log the emulator keeps
  names.
- **Agents can test other displays.** The new `seat_display` tool and `anode display` command change
  the running seat's resolution and Windows scaling while its apps keep running: 640x480 to 8192x8192,
  portrait included, at 100-500%. Anode asks Windows for the change live through Remote Desktop's
  display-control channel and measures the seat's screen until it shows it; when Windows does not
  change it live, Anode reconnects its viewer at the new size, which keeps the session and its apps.
  Results report the display Windows actually applied. Changing the display used to mean quitting
  Anode, which closed every app in the seat, and MCP agents could not do it at all. A seat that signed
  in through the Windows credential dialog is only changed live: reconnecting would need the password,
  and Anode never opens that dialog for an agent.
- A display change lasts while its agent holds the desktop lease; release or expiry restores the
  display the seat started with before the next agent acts. `reset` restores it at once.
- The `display_test` MCP prompt runs an app through a set of displays, from 1024x768 to 4K at 200% and
  portrait, and asks for a report of what breaks at each.
- Screenshots, input and control bounds now use physical pixels at every scaling. The seat host and
  its inspection worker were not DPI aware, so in a seat started with `--scale` above 100 Windows gave
  them a smaller, DPI-scaled screen, and screenshots were not at the display's real resolution.
- `anode status`, `seat_status`, `seat_capabilities` and the seat host's `ping` report the display's
  scaling, and status reports `startupDisplay`. `anode start` with display options says to use
  `anode display` when Anode is already running, instead of ignoring them silently. `--scale 100`
  now asks for 100% instead of leaving the scale to Remote Desktop's default.
- **Tested live** in a seat that signed in through the Windows credential dialog: Windows applied
  every change live, in 156-173 ms, through 1024x768, 1920x1080 at 150%, 1080x1920 portrait and
  2560x1440 at 125%, with screenshots at each display's own size, and `reset` restored 1280x720 at
  100%. The desktop suite passed at 1920x1080 and 150%, with the pointer at physical coordinates. The
  reconnect fallback has not run live, because nothing needed it.

- Agents can listen to browser/game audio as WAV clips and play bounded PCM WAV files through
  new audio MCP tools and `anode audio` commands. Audio uses the verified child session's Remote
  Audio endpoint, requires `--audio` at startup (also audible on the user's speakers), and never
  falls back to a physical capture device. Agent playback stops when its desktop lease ends.
- **Audio is not tested live yet.** Builds, quick self-tests and documentation checks pass, but
  playback, recording and browser/game audio have not run in a seat: the 0.11.0 validation seat
  started without `--audio`.

## 0.10.0 — 2026-09-25

- **Virtual controllers stay in the seat.** A ViGEm pad is a device on the machine, so a game on your
  desktop read the input an agent sent to a game in the seat: an agent flying Liftoff steered No Man's
  Sky. With [HidHide](https://github.com/nefarius/HidHide/releases) installed, the seat lists every
  virtual pad plugged in while it runs with HidHide, jailed to the seat's session. Programs in the seat
  open it as usual; games, Steam and the Xbox Game Bar on your desktop are refused, so you can play
  while agents test games. This covers pads a program in the seat plugs in on its own. While a
  program outside the seat uses ViGEm, such as DS4Windows, only Anode's own pads are kept in the seat.
- The names a pad takes are listed before it plugs in, because HidHide checks each open, not handles
  already open. After plugging a controller in, the seat asks the daemon to open it from your session;
  if it can, the controller is unplugged again and `gamepad_attach` fails with `not_isolated`, as it
  does when HidHide is switched off with other devices listed or its application list is inverted.
- `gamepad_attach` reports `seatOnly` and the pad's device; `anode gamepad state` reports each pad and
  HidHide's state. Anode changes only its own HidHide entries, removes them when a seat ends or at the
  next start, and switches HidHide on only when nothing else is listed. `anode doctor` checks for
  HidHide. Without it, controllers are machine-wide as before, and each attach says so.
- The seat log records each controller plugged in or unplugged.
- **The viewer opens fitted to the seat.** Its size was estimated, so the seat was scaled slightly and
  white strips showed at its sides. The viewer now measures its frame, toolbar and status bar and
  opens with the seat at its own size (1:1 at 100% scaling), or the largest that fits the screen. A
  resized, maximized or full-screen viewer keeps the seat's shape, centred on the viewer's dark
  background instead of the Remote Desktop control's white bars.

## 0.9.0 — 2026-09-24

- **.NET 10.** Anode moves to .NET 10, the current long-term support release, before .NET 8 support
  ends on 10 November 2026. Release builds bundle runtime 10.0.12 and still need no .NET
  installation; building from source needs the .NET 10 SDK. The viewer renders as it did on .NET 8.
- **Steam stays on your desktop.** `anode steam <appid>` and `steam_launch` start the game itself in
  the seat and connect it to the Steam client already running on your desktop, instead of starting
  a Steam client in the seat that took Steam over from you. When Steam is not running, it starts on
  your desktop, minimized. Before starting the game Anode asks Steam, the way a game does, whether an
  account is signed in and connected, because Steam's own records claim one too early. The program
  comes from Steam's launch configuration; `--exe` (MCP: `exe`) names another. Such games run without
  the Steam overlay or Steam Input. `--force` keeps the old launch through a client in the seat, and a
  client already in the seat is used as before.
- `steam status` and `steam_status` report which session the Steam client runs in and whether it is
  signed in (`clientSession`, `signedIn`). Quick checks cover launch configurations, the launch
  paths and the namespace links without starting Steam.
- **Agents can tell who has the desktop.** Every session of one client used to share its name, so
  an agent holding the desktop read "Desktop in use by Claude Code" and took it for another Claude
  Code session. MCP now names an agent after its client and project folder, such as "Claude Code in
  WebShop", `seat_status` tells the owner "You hold the desktop lease", and the seat's log
  records each time the desktop is taken, released or expires. `ANODE_AGENT_NAME` still overrides.
- **A separate dev Anode.** Debug builds are the `dev` channel, and any build joins a channel with
  `ANODE_CHANNEL` or `--channel NAME` before the command. A channel has its own daemon, pipes, logs
  (`%LOCALAPPDATA%\Anode-dev`) and a viewer and tray icon labelled "(dev)", so a development build
  cannot reach, stop or quit the installed Anode. The installed Anode keeps every name it had.
- Windows gives a Windows session one child session, so one channel at a time runs a seat. A dev
  Anode will not start a seat while the installed Anode's runs, including Anode 0.8.0 and earlier,
  and the installed Anode will not start one while a dev seat runs; `start`, `lease acquire`,
  `seat_start` and the Start menu say which Anode has the seat instead of taking it over.
- `anode status` from a dev build names its channel and says when another Anode has the seat; the
  daemon's status reports `channel`. `anode configure` refuses on a dev channel, since it would
  replace the clients' `anode` entry.
- Quick checks cover channel names and the seat hand-off with a private mutex and made-up pipe
  lists, never the real seat.
- The security and troubleshooting guides and the `anode-desktop` skill warn that apps which restore
  a session, such as Windows 11 Notepad, reopen your own documents in the seat, unsaved ones included.

## 0.8.0 — 2026-09-22

- **Agents take turns without bookkeeping.** When another agent has the desktop, `seat_lease`
  acquire waits in a first-come line (`waitSeconds`, 0-300, default 30 over MCP; `anode lease
  acquire --wait`) instead of failing at once. A place is kept only while its agent keeps asking,
  so the desktop never goes to an agent that gave up or went away.
- Each desktop action extends its lease to a full lifetime from when it starts, so a working agent
  no longer renews; `renew` covers long pauses. An expired lease is still never revived.
- MCP desktop tools take the lease themselves when the desktop is free, without ever starting a
  seat. Pointer, keyboard and gamepad input that arrives without a lease is refused once with a
  request to observe first, because it was aimed at a screen another agent may have changed.
- Ending an MCP session whose identity Anode generated releases its lease at once instead of
  leaving others to wait for expiry; a stable `ANODE_AGENT_ID` still keeps it for recovery.
- Lease status, `seat_status`, `anode status` and the viewer's footer name the owner, from the MCP
  client (such as Claude Code or Codex) or `ANODE_AGENT_NAME`, and list the agents waiting. While
  others wait, desktop results say so, so the owner can hand the desktop on.

## 0.7.0 — 2026-09-22

- The installer adds an **Anode** shortcut to the Start menu, so Windows Search finds Anode.
  `-NoShortcut` skips it; updates refresh it, and installer checks never touch the real Start menu.
  When the installer runs inside a packaged app, such as an agent's desktop app, and Windows keeps
  the shortcut or installation private to that app, it says so instead of reporting success.
- Anode appears in **Settings → Apps → Installed apps**, and **Uninstall** there runs the new
  `uninstall.ps1`: it offers to quit a running Anode, removes the installed files (keeping files you
  added), the PATH entry, Start menu shortcut and Installed apps entry, and Codex and Claude Code
  registrations that run this installation, with their unmodified skill. Undoing machine setup is
  offered only while no Anode runs. `connect-agents.ps1 -Remove` performs the unregistration alone.
- Opening Anode from the Start menu or double-clicking `anode.exe` now brings the viewer to the
  front, starting Anode or a stopped seat first, instead of explaining how to use a terminal. When
  machine setup is missing, a dialog offers to run it with one administrator prompt; problems setup
  cannot fix, such as Windows Home, link to the requirements.
- A calmer, more modern viewer. The title bar, header, details and footer are one dark surface:
  the title bar is dark and, on Windows 11, matches the header, with no divider lines, separators or
  sizing grip. Hover, pressed and checked states are rounded fills instead of orange outlines,
  **Stop seat** is always a tinted button, the seat state carries a colored dot that stays visible
  at the minimum width, and details show a scroll bar only when they overflow. The tray menu is dark
  with rounded rows and no icon margin. Labels, control names, shortcuts and full-screen safety
  controls are unchanged, and high-contrast mode keeps the system look.
- Header buttons carry icons (Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on Windows 10)
  that follow each button's state, and the overflow menu opens from a "more" icon.
- While Remote Desktop is not connected, the viewer shows a dark screen with the seat's state, its
  message and a progress indicator instead of the control's blank window. It gives way the moment
  the control connects, so a live seat, including a Windows sign-in screen, is never covered.
- Contributors can render the viewer and tray menu to PNGs with `anode __viewer-preview`, without
  a seat or a visible window.

## 0.6.0 — 2026-09-22

- Reject duplicate JSON fields and invalid Unicode escapes before any action, including nested
  tool arguments, and keep MCP and named-pipe connections usable after malformed requests.
- Execution requests cancelled before dispatch no longer start or cancel jobs. Already started
  jobs remain recoverable after a client cancellation or disconnect.
- Command output always decodes as UTF-8 and preserves whole Unicode characters through stream
  buffering, pagination and history truncation. `maxChars` counts Unicode code points.
- Rebuilt the mark as an amber app tile with a symmetric diagonal cursor and generate all icon sizes from the source SVG, with a
  light/dark size proof for asset review. Small icons preserve a complete frame at tray sizes,
  and the release package includes the SVG referenced by its README.
- Viewer polish: consistent dark hover/checked states, Windows high-contrast colors, an explicit
  input-mode label, readable connection states and expandable, copyable status details. Emergency
  Stop, control release and Exit full screen remain visible in full screen and outside overflow.
  Details report when another application owns the emergency shortcut.
- The installer detects Windows through the runtime, so installation works from agent runners
  that omit the optional `OS` environment variable.
- Viewer connections and reconnects now refuse to proceed if pointer isolation cannot be installed.
  A partially written guard no longer reports itself as installed.
- Self-contained builds explicitly use .NET 8.0.31 instead of inheriting an older runtime from
  the developer's installed SDK. Release checks reject a nonempty Unreleased changelog section.
- MCP server instructions and the `anode-desktop` skill now lead with the lease workflow:
  `seat_status`, `seat_lease` acquisition, `seat_capabilities`, the work, cleanup, release.
- **Breaking:** only `seat_start` and `seat_lease` acquisition start a seat over MCP.
  `seat_capabilities`, `seat_processes` and `steam_status` report a stopped seat instead of
  starting one, and a stale lease token no longer relaunches a daemon the user quit. When a person
  stops the seat or quits Anode, diagnostics report a stopped seat and desktop tools ask for a new
  lease instead of returning pipe errors. `steam_status` adds `seatSession` and `runningOutsideSeat`.
- Observation tools are annotated read-only and `seat_start`/`seat_hide` additive, so clients that
  honor annotations need not ask for approval on every observation. Claude Code asks before every
  `seat_stop`, even when Anode's tools are allowlisted. Every tool has an explicit title, and input
  schemas list enum values and ranges that match validation; unlisted values such as screenshot
  format `jpg` are now rejected instead of passing through.
- The MCP `initialize` result carries a description, and a blank `ANODE_AGENT_ID` counts as unset.
- Results with an image block no longer repeat the control tree in `structuredContent`, which made
  Codex drop `seat_observe` screenshots and Claude Code receive every tree twice. Text summaries
  now carry automation IDs and bounds.
- Added the MCP prompts `desktop_test` and `desktop_guide`, which clients such as Claude Code and
  VS Code list as slash commands.
- **Breaking:** the CLI rejects unknown options and malformed input with exit code 2 before
  anything runs. `<command> --help` never runs the command, and `anode help <command>` describes
  one command. `doctor` names the next step and accepts `--json`; `status --json` prints a stopped
  result when Anode is not running.
  Double-clicking `anode.exe` explains how to run it from a terminal instead of doing nothing, and
  `anode quit` returns once Anode has exited, so a following `anode start` applies its options.
- Anode has an icon (`assets/anode.svg`, `anode.ico`), used by the executable, viewer and tray, and
  a repository social preview image. The executable's file properties describe Anode.
- Viewer and tray: **Sign in…** and **Help** in the tray menu, and startup errors that name their
  remedy and troubleshooting section.
- The installer hides the slow Windows PowerShell progress bar, reports download sizes and prints
  next steps; `anode configure` validates the Claude Code settings before changing anything and
  says how to verify the registration.
- Release archives use `/` entry names and LF checksums, releases carry build-provenance
  attestations, and only the highest version is marked Latest. `build.ps1` refuses to overwrite an
  `anode.exe` that is in use. `scripts/test-distribution.ps1` and `scripts/check-docs.ps1` check
  versions, checksums, manifests, tool counts and documentation links in CI.
- Distribution: a Claude Code plugin marketplace (`/plugin marketplace add skulitom/Anode`, then
  `/plugin install anode@anode`) and a Scoop bucket
  (`scoop bucket add anode https://github.com/skulitom/Anode`, then `scoop install anode/anode`).
  MCP Registry, winget and MCP Bundle metadata are prepared but not yet published.
- Documentation: Claude Desktop, VS Code and Cursor setup, a CLI command reference, desktop lease
  troubleshooting and a privacy statement.

## 0.5.0 — 2026-09-21

- Added **Sign in…** beside **Reconnect** in the viewer header to request Windows credentials
  from a running Anode instance, without signing out the seat or closing its programs.
- Fixed the viewer moving the real mouse pointer. When a program in the seat called `SetCursorPos`
  (SDL games do on every switch between relative and absolute mouse mode), the Remote Desktop control
  applied the server's pointer-position update to the user's desktop whenever the real pointer was
  over the viewer's rectangle, even with the viewer view-only, unfocused or hidden. Measured: 5 of 5
  seat cursor moves teleported the real pointer within 2 ms. The daemon now gates `mstscax.dll`'s
  `SetCursorPos` import inside its own process: moves reach the real pointer only while the viewer
  is visible, focused and control is taken. `anode status` reports `pointerGuard`; a quick check
  exercises the patched import and the opt-in `scripts/test-pointer-isolation.ps1` proves it against
  a live seat. Restart an existing daemon to load the guard. See the
  [investigation record](https://github.com/skulitom/Anode/blob/main/bugreports/2026-09-18-viewer-moves-the-real-pointer.md).
- Added `seat_lease` / `anode lease` for exclusive desktop acquisition, renewal and release.
  Leases expire without renewal and reject stale queued actions; in-flight operations finish
  before ownership can transfer. Stop remains immediate and global.
- Added per-agent MCP identities, stable-ID recovery, owner-scoped command jobs and optional
  job cancellation on release. Release/expiry clear desktop references and held input/controllers.
- **Breaking:** desktop tools now require a lease. CLI scripts must run `anode lease acquire`
  and pass `ANODE_AGENT_ID`/`ANODE_LEASE_TOKEN`; MCP supplies them automatically after `seat_lease`
  acquisition. Updated guides and private-pipe regression checks. Quit Anode before updating so
  the daemon and seat host load the new protocol.
- Explicitly publish the connector script and portable skill beside the executable so clean
  and incremental package builds include the files required by installation/configuration.

## 0.4.0 — 2026-09-15

- Added a discoverable `anode-desktop` Agent Skill, installed with client configuration,
  to prefer Anode for native GUI work and headed testing while preserving direct tools
  for tasks that do not need a desktop. Added an MCP-only opt-out and protected skill edits.
- Added `anode_guide` and `anode guide [--json]`, sharing an embedded workflow that works
  before setup and remains responsive during long tools.
- Made MCP `seat_status` a read-only check that never creates a daemon or seat. Call
  `seat_start` when desktop work is needed. Added tool titles, conservative effect
  annotations, explicit auto-start descriptions and scoped cleanup guidance.
- Added an agent-facing guide and `llms.txt` index, with discovery and skill installation
  checks in the quick test and release installation suites.

## 0.3.1 — 2026-09-15

- Added downloadable Windows x64 release bundles with docs, installer and SHA-256 sums.
- Added a per-user PowerShell installer with offline/version selection, optional client
  registration, PATH setup, locked-file checks and rollback of failed file updates.
- Added `anode configure` with automatic Codex/Claude Code CLI detection and preflight
  checks, using the existing backed-up configuration and tool timeout handling.
- Added release automation and disposable installation/configuration checks in Windows CI.
- Reorganized the README around downloads and first use; added installation, update,
  removal and contribution guides plus structured issue forms.

## 0.3.0 — 2026-09-14

- Added command jobs with separate stdout/stderr, exit codes, incremental cursors,
  cancellation, hard lifetimes and cleanup of owned descendants.
- Added condition waits with fresh actionable observations, measured capture/input
  diagnostics and 30 MCP tools. Added a window raise action and reliable focus from
  disposable workers, with explicit errors when Windows refuses focus.
- Removed the initial viewer flash from hidden startup. Verified sustained hidden
  capture after activating the per-user rendering preference.
- Identified a SYSTEM GameInput helper blocking focus and synthetic input. Added a
  precise diagnostic, refusal of ineffective input and an opt-in administrator
  repair that stops only the affected child-session helper.
- Added repeatable Codex/Claude CLI registration with config backups and timeouts,
  a development/testing guide and Claude repository instructions.
- Expanded verification to 38 quick checks, 15 native fixture checks, and a browser/
  command suite covering headed Chrome, form/HTTP behavior, mobile layout, capture,
  actual Anode mouse/keyboard input, working directories, environment and exit codes.

Live checks preserved the hidden viewer, main Steam client, boxed Steam client and
Liftoff. The one-time GameInput repair restored input; the Windows service may recreate
its helper, so this is not a permanent service configuration change. Gamepad gameplay,
the vision pilot and application types beyond the recorded fixtures remain unverified.

## 0.2.0 — 2026-09-14

- Added window discovery, UI Automation control trees, bounded text extraction and
  direct window/control actions through CLI and MCP (26 tools in total).
- Added compact text summaries, structured MCP results and searchable standalone
  HTML inspection reports with optional screenshots and control bounds.
- Kept accessibility in verified child-session workers with deadlines, expiring
  references, password-value omission and no replay of uncertain actions.
- Made automatic CLI/MCP daemon startup hide the viewer. Added a reversible
  per-user RDP rendering preference and hide-on-minimize behavior. Hidden capture
  still requires validation on the reported machine after a daemon restart.
- Fixed listener readiness, service restart when setup requires it, detached-daemon
  log paths, actionable startup errors, RDP interop and child-session verification.
- Added prompt-free unattended failure handling and explicit `--sign-in` support.
- Hardened pipe deadlines, cancellation, access control and MCP scheduling so Stop
  remains available while ordinary tool work is busy.
- Guarded direct Steam launches when a client is running outside the seat.
- Added 33 quick checks, a 13-check opt-in desktop fixture, Windows CI, investigation
  records and expanded setup, troubleshooting and agent documentation.

Live validation covers control automation with a hidden viewer. Liftoff launch in
an isolated Steam client was observed; gameplay and the vision pilot remain unverified.
