# <img src="assets/anode.svg" width="36" height="36" alt=""> Anode — background computer use on Windows for Claude Code and Codex

English · [简体中文](https://github.com/skulitom/Anode/blob/main/README.zh-CN.md) · [日本語](https://github.com/skulitom/Anode/blob/main/README.ja.md) · [한국어](https://github.com/skulitom/Anode/blob/main/README.ko.md) · [Español](https://github.com/skulitom/Anode/blob/main/README.es.md) · [Português (Brasil)](https://github.com/skulitom/Anode/blob/main/README.pt-BR.md)

<!-- mcp-name: io.github.skulitom/anode -->

**Computer-use agents that drive your Windows desktop can take over your mouse and keyboard; Anode gives them their own desktop instead.**
Anode is a Windows MCP server and CLI for background computer use, isolated GUI testing and UI automation. Claude Code,
Codex or another local (stdio) MCP client gets a separate interactive Windows session with its own screen, pointer and
keyboard focus, called the *seat*. Whether you see it is set when Anode itself starts: if your agent starts Anode over
MCP, or you start it with `anode start --hidden`, the seat is hidden; if you start it with `anode start` or `anode up`,
its viewer opens. `anode show` opens the viewer later. The agent drives native apps and headed browsers there with
Anode's own tools and takes screenshots while you keep working in yours.
Anode does not change Claude's or Codex's built-in computer use: the agent works through Anode's MCP tools instead.

**While the agent works in the hidden seat, no capture border appears on your screen, your app keeps the keyboard
focus, and your mouse stays yours:** its clicks, keys and screenshots all happen in the seat.

**Limits, up front:** Windows 10/11 Pro, Enterprise or Education, or Windows Server with a Remote Desktop host, on
x64; not Windows Home, macOS or Linux. The seat is a second Windows session signed in as you, with your files, account and
network, so it is not a sandbox. There is one seat per PC at a time, and agents take turns in it. If you sign in to
Windows only with a PIN or Windows Hello, the seat needs your Windows password: you type it yourself in a Windows
dialog, which an agent cannot do, and Windows asks for it again at every Reconnect and may ask when you create another
seat ([sign-in](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time)).

![An agent clicking through Calculator and ticking off a task in a sample web app, inside Anode's background seat](assets/demo.gif)

<sub>Recorded inside the seat with Anode 0.11.0, from real MCP tool calls. Idle time between calls is
cut, and the nine clicks, which took 0.4 s, are shown four times slower.</sub>

[![Release](https://img.shields.io/github/v/release/skulitom/Anode)](https://github.com/skulitom/Anode/releases/latest)
[![Windows build](https://github.com/skulitom/Anode/actions/workflows/build.yml/badge.svg)](https://github.com/skulitom/Anode/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

- **Who it's for:** developers on Windows who let an AI agent test their desktop apps, browser pages or Android apps,
  or do other work in real Windows programs, while they keep using the same PC; and anyone running several agents
  that take turns on one shared background desktop.
- **Use it when** an agent has to click, type, read controls and take screenshots in native apps or a headed browser,
  and it must not take over your mouse, keyboard or screen.
- **Don't use it when** you are on Windows Home or macOS, when you need a security sandbox (the seat runs as your user,
  with your files and network), or when the task needs no desktop at all: an API, a shell or a headless browser test is
  simpler. [When to use which](docs/COMPARISON.md) compares the alternatives.
- **Compared with** BgDesk, Windows-MCP, Desktop Touch MCP, windows-computer-use-mcp and Terminator, on whether the agent
  moves your real pointer, with Anode's measured results: [Windows desktop automation for AI agents, compared](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/)
  (checked 24 October 2026; Slipwing and Sidehand added 2 December 2026, from their READMEs).
- **Using Windows-MCP?** Since 0.8.8, its control gate pauses the agent while you use your own mouse or keyboard. Run
  it inside the seat, so your input stays in your own session: [Windows-MCP in the background](https://skulitom.github.io/Anode/compare/windows-mcp-in-the-background/)
  (tested 22 October 2026 with nobody at the PC: 13 tool calls, no pause, the PC's pointer never moved; not yet
  measured while someone works).
- **Using computer use from Codex, Claude, GitHub Copilot, agent-desktop or Cua Driver?** By their own docs, Codex
  takes over your pointer and foreground on Windows, Claude hides your other windows while it works there (its
  background mode is macOS-only), and Copilot's app, agent-desktop and Cua Driver work in the background where they
  can, in your own session. How that compares with Anode's seat: [AI computer use on Windows in the background](https://skulitom.github.io/Anode/compare/windows-computer-use-in-the-background/)
  (checked 6 November 2026; the others read from their docs, not run by us). A separate session beside agent-desktop,
  Asctrl, dsh-windows-parallel-mcp and Microsoft's session containers:
  [what a separate Windows session adds](#what-a-separate-windows-session-adds) (29 November 2026, from their docs and
  code, none run by us).
- **Using Claude Code?** By its docs, the CLI's own computer use isn't available on Windows. With Anode's MCP server,
  headless Claude Code built a Windows Forms app, started it in the seat, found a wrong total there, fixed the source,
  rebuilt and re-checked it in 5 of 6 runs, and the app never had a window or the foreground on the PC's own desktop:
  [Background computer use on Windows for Claude Code](https://skulitom.github.io/Anode/compare/claude-code-background-computer-use-windows/)
  (tested 15 November 2026 with Claude Code 2.1.325 and Anode 0.11.4; the run that stopped was refused a tool by our
  own permission list; one small app, six runs).
- **Using Codex or Orca, and told to use a VM?** By OpenAI's docs, Codex's computer use on Windows can't work in the
  background, and they suggest a Windows virtual machine; the design docs of Microsoft's MXC session containers say
  synthetic input is blocked in them, and Agent Workspace is still a private preview. How to register Anode with
  Codex instead, and when a VM, Windows Sandbox or MXC is still the better choice: [Background computer use on Windows without a VM](https://skulitom.github.io/Anode/compare/background-computer-use-windows-without-vm/)
  (checked 19 November 2026; Codex, Orca and MXC read from their docs, not run by us).
  Adding Anode to Orca: [steps from Orca's docs](docs/CONNECTING-AGENTS.md#orca) (21 December 2026, not tried by us).

## Install in 3 commands

**Before you start:** Anode needs Windows 10/11 Pro, Enterprise or Education (not Home) on x64, and
administrator rights once, for `anode setup`. On a managed work PC, a policy that blocks unsigned
programs or keeps Remote Desktop off will stop it; [see exactly what setup changes](docs/SECURITY.md#what-anode-setup-changes).

In PowerShell, run the first line, then open a **new terminal** for the next two:

```powershell
iwr -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
anode setup | Out-Host       # in a NEW terminal: one administrator prompt, once per machine
anode configure | Out-Host   # registers Anode with the Claude Code and/or Codex CLIs on your PATH
```

`anode setup` can restart Remote Desktop Services, which disconnects any Remote Desktop session to
this PC, so run it at the machine itself. If you sign in to Windows only with a PIN or Windows Hello,
the seat needs your Windows password to sign in, and Windows may ask for it again when you create
another seat: see [sign-in](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time).

Restart your agent session and ask it:

> Use Anode to open Notepad in the background seat, type "Hello from Anode", and show me a screenshot.
> Keep the viewer hidden and leave my main desktop available.

See [Install](#install) for custom locations and offline installs, or
[other ways to install](#other-ways-to-install) for winget, Scoop and the Claude Code plugin.

**Good to know:** the seat is a Windows child session running as your user: desktop isolation, not a security sandbox.
**Ctrl+Alt+Shift+K** stops it (if another program holds that shortcut, use **Stop seat** in the viewer or
`anode kill`). Unsigned builds may trigger SmartScreen. No telemetry.

## What can you do with it?

- **Develop and test apps:** run builds and local servers, collect command output, inspect native
  controls, test browser forms and capture screenshots in the background desktop.
- **Give an agent a desktop:** 41 MCP tools for guidance, screenshots, audio, mouse/keyboard input, accessibility,
  UI waits, display changes, Android emulators, application launches and cancellable command jobs.
- **Watch or stop it:** `anode show` opens the viewer and `anode hide` closes it. **Ctrl+Alt+Shift+K**
  or `anode kill` signs the seat out and closes every application in it, including unsaved work.
- **Automate games:** optional virtual Xbox 360 controller support through ViGEmBus, kept inside the
  seat with HidHide so you can play your own games meanwhile.
- **Coordinate several agents:** exclusive desktop leases and command jobs scoped to each agent.
  Agents share one seat and take turns; see [multiple agents](docs/MULTI-AGENT.md).
- **Listen and play sound:** with `--audio`, set when Anode starts, agents can record what plays in the
  seat, such as a browser or a game, and play short 16-bit PCM WAV clips. This also sends seat sound to your speakers. See [audio](docs/AUDIO.md).
- **Test other displays:** agents change the seat's resolution and Windows scaling while its apps
  keep running, from 640x480 to 8192x8192, portrait included, at Windows' scaling steps from 100% to
  500%; Anode restores the startup display when they finish and reports what Windows actually applied. See [test other displays](docs/DISPLAYS.md).
- **Test Android apps and use web consoles:** agents boot your AVDs read-only on an emulator in the
  seat, drive them through adb, open Android Studio there on its own profile, and open web consoles
  such as Google Play Console in a seat browser profile you sign in to (sites may ask you to sign in again). See
  [Android apps and web consoles](docs/ANDROID.md).

**In use:** [haltere](https://github.com/skulitom/haltere), the author's research project in which a fruit-fly
connectome flies an FPV drone in a racing simulator, runs the game, its capture and its virtual gamepad in Anode's
seat. With HidHide installed, Anode keeps the gamepad inside the seat (haltere checks `anode gamepad state`), so
flights continue while the user plays on the main desktop. See
[haltere's game setup](https://github.com/skulitom/haltere/blob/main/docs/liftoff_setup.md).

The seat is a Windows *child session*: a second session for your own account, created by Windows'
built-in loopback Remote Desktop feature. It has its own pointer and focus; adding a virtual
monitor to your current session does not. The seat runs as your Windows user and shares your
files, account and network. **This is desktop isolation, not a security sandbox.** Virtual
gamepads stay in the seat only with HidHide installed. See [security and isolation](docs/SECURITY.md).

### What a separate Windows session adds

You need a separate session (or another PC or a VM) when you want to keep working while an agent uses an app that has
no usable controls and takes no window messages, or does a step that needs real focus, keys or the pointer. Otherwise a
tool in your own session may be enough. The table is from each project's own docs and tool descriptions at the release
named, and from its code where it says so (read 29 November 2026). We make Anode and ran none of the others. Anode's row
is from its docs too; its measured runs are in the links at the top.

<details>
<summary>The table: Anode, agent-desktop, Asctrl, dsh-windows-parallel-mcp and MXC, from their docs and code</summary>

| | Where the app runs | A window with no readable controls (a game, a canvas) | Input that needs real focus or the pointer | Screenshots |
| --- | --- | --- | --- | --- |
| **Anode 0.11.5** (ours) | A second Windows session, signed in as you | Screenshots, the seat's pointer and its keys ([limits](docs/DESKTOP-TOOLS.md#limits-to-expect)) | The seat has its own pointer, focus and input queue. Not for UAC prompts, secure sign-in screens or elevated windows ([when input fails](docs/TROUBLESHOOTING.md#capture-works-but-focus-and-input-do-not)) | The seat's desktop, not [exclusive fullscreen or protected video](docs/TROUBLESHOOTING.md#the-game-shows-a-black-screen-in-the-viewer); [hidden capture can also fail](docs/TROUBLESHOOTING.md#hidden-viewer-capture-fails) |
| [agent-desktop 1.3.1](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/platforms/windows.mdx) | Your session | It ["cannot see a UI that publishes no accessibility tree"](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/index.mdx). With `--headed`, its pointer commands take screen coordinates. A Chromium or Electron app it starts can be driven over DevTools by [agent-browser](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/chromium-and-electron.mdx) | Clicks, values and scrolling on a control it can read take no focus and move no cursor. Pointer commands, right-clicks and typed keystrokes (`type`) need [`--headed`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/guides/headed-mode.mdx), which permits it to "take focus, move the real cursor, and synthesize keys and pointer events". [`focus-window`](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/commands/app-window.mdx), which takes your foreground, and key presses (`press`) to the window in front need no flag | An app's window or a display |
| [Asctrl 0.3.0](https://github.com/yalosaws/Asctrl/blob/v0.3.0/README.md) | Your session, or another PC's through a relay you host | OCR and coordinates: ["web pages, games, canvases and plain coordinates get a real mouse click"](https://github.com/yalosaws/Asctrl/blob/v0.3.0/src/console/mcp-server.ts#L367-L368), with the window brought forward first | The real mouse and keyboard, once yours have been still for a second ([by its code](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/mod.rs#L342-L380), by default it waits up to 20 s, then does nothing and says so). A plain click on an ordinary program's control goes through UI Automation instead: "the user's pointer stays put", and [by its code](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/pointer.rs#L88-L92) its window comes forward unless you are using the mouse or keyboard or the agent asks for `mode: direct`. Setting a value takes no focus where the field takes it directly, and pages in its own browser, in yours with its extension, and in Electron apps it starts need no mouse | The screen or one window; a window capture can bring that window forward ([by its code](https://github.com/yalosaws/Asctrl/blob/v0.3.0/agent-app/src-tauri/src/tools/look.rs#L95-L118)) |
| [dsh-windows-parallel-mcp 0.8.2](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md) | Your session | A window message where the window takes one. Otherwise refused with a code (["No OCR / Set-of-Marks / pixel fallback"](https://github.com/drscrewdriver/dsh-windows-parallel-mcp/blob/v0.8.2/README.md#what-it-does-not-do)), unless you allow typing into it (next column) | Window messages take no focus, but a covered point is refused. UI Automation can take focus for "one bounded flash that is reversed automatically". Keys are injected only in an opt-in mode that borrows your focus and pointer, and by default refuses if you touched the mouse or keyboard in the last 3 s. Mouse clicks are never injected | One window's rectangle of your screen, or the whole screen when asked |
| [MXC 1.1.0's session container](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/state-aware-rust.md) (Microsoft) | A separate session under a fresh Windows account; its windows are "unreachable and invisible" from yours | A program there can open windows ("window creation, GDI, and the session's own clipboard all work"; its [one-shot runner](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/oneshot.md) lists GUI applications as not supported). Its docs describe no tool that reads or clicks them | "only input injection is blocked": `SendInput` returns `ERROR_ACCESS_DENIED` | None described in its docs |

</details>

**When another one fits better.** agent-desktop, Asctrl and dsh-windows-parallel-mcp act on the windows you already have
open, need no second Windows session, and name no Windows edition limit. agent-desktop also runs on ARM64, macOS and
Linux, and its docs give an agent a desktop of its own in a macOS VM (on an Apple Silicon Mac), a Linux container or a
hosted Linux microVM, none of them a Windows desktop (["Linux and Windows have no local
provider"](https://github.com/vercel-labs/agent-desktop/blob/v1.3.1/apps/docs/content/docs/sandboxes/index.mdx)). Asctrl
can drive another PC. MXC is a sandbox for commands rather than a computer-use tool: its session container runs under
a fresh Windows account, while Anode's seat runs as you and is not a security sandbox. MXC's
[OS-support page](https://github.com/microsoft/mxc/blob/v1.1.0/docs/backends/process-container/os-version-support.md)
lists session isolation from builds 26100.9550 (Windows 11 24H2), 26200.9550 (25H2),
26300.9550 (26H2) and 28000.3086 (26H1), the preview updates of 22 September 2026, and
[a later page](https://github.com/microsoft/mxc/blob/df29980a3202f0c4c14cc75c0e188b5965d284fd/docs/backends/isolation-session/availability.md)
says Windows can still leave it off. Anode doesn't run on Windows Home, and agents take turns in one seat; BgDesk uses
the same kind of session with several agents at once ([when to use which](docs/COMPARISON.md)).

## Install

**Requires:** Windows 10/11 **Pro, Enterprise or Education**, or Windows Server with a Remote
Desktop host. The release targets **x64**; ARM64 is not validated. **Windows Home is unsupported.**
Release builds include .NET; you do not need an SDK or runtime. ViGEmBus is optional.

Run in an ordinary PowerShell terminal:

```powershell
Invoke-WebRequest -UseBasicParsing https://github.com/skulitom/Anode/releases/latest/download/install.ps1 -OutFile install.ps1
# You can inspect install.ps1 before running it.
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

The installer verifies the release archive's SHA-256 checksum, installs to
`%LOCALAPPDATA%\Programs\Anode`, adds that folder to your user PATH and adds **Anode** to the
Start menu, where opening it shows the viewer, and to Installed apps, where you can uninstall it.
**Open a new terminal** afterward. Machine setup and agent registration are separate steps below.

Prefer portable? [Download the ZIP](https://github.com/skulitom/Anode/releases/latest/download/anode-windows-x64.zip),
extract the entire folder, and use `.\anode.exe` in place of `anode`.
Builds are currently unsigned; Windows may show a SmartScreen warning.
[Custom locations, offline installation, updates and removal →](docs/INSTALL.md)

### Other ways to install

All four still need the one-time `anode setup` below; plugin users skip `anode configure` for
Claude Code.

- **winget:** `winget install skulitom.Anode`. Run `anode quit` and close MCP clients using Anode
  before `winget upgrade skulitom.Anode`.
- **Scoop:** `scoop bucket add anode https://github.com/skulitom/Anode`, then
  `scoop install anode/anode`. Run `anode quit` and close MCP clients using Anode before
  `scoop update anode`.
- **Claude Code plugin:** with `anode` already on your PATH (the installer above, winget or Scoop), run
  `/plugin marketplace add skulitom/Anode`, then `/plugin install anode@anode` inside Claude Code.
  It registers the MCP server and the `anode-desktop` skill but does not install `anode.exe`.
  Use it or `anode configure claude`, not both; see [Claude Code](docs/CONNECTING-AGENTS.md#1-claude-code).
- **The skill alone, for any agent that reads Agent Skills:** `npx skills add skulitom/Anode` adds the
  `anode-desktop` skill to a project. Checked 16 November 2026 with skills 1.8.1, as
  `npx skills add skulitom/Anode --skill anode-desktop --agent claude-code -y`: it wrote
  `.claude/skills/anode-desktop` and a `skills-lock.json` in the project folder. The skill tells the agent when
  Anode fits and how to install it with pinned, hash-checked commands after your yes. It does not install
  `anode.exe` or register the MCP server.
  `anode configure` already installs the same skill for Claude Code and Codex, so this line is for other agents
  and for a copy kept inside one project.

## Set up and connect

```powershell
anode doctor | Out-Host           # reports prerequisites; no changes
anode setup | Out-Host            # one administrator prompt, once per machine
anode configure | Out-Host        # detects installed Codex / Claude Code CLIs
```

`setup` enables Remote Desktop and child sessions. It adds no firewall rules, but can restart
Remote Desktop Services and disconnect existing RDP sessions.
[See exactly what changes](docs/SECURITY.md#what-anode-setup-changes).

`configure` backs up client settings, registers Anode by absolute path, sets a 420-second tool
timeout, and installs the discoverable `anode-desktop` skill. Use `anode configure codex` or
`anode configure claude` to choose one client, or add `--no-skill` for MCP registration alone.
Installed the Claude Code plugin? It already registers Anode and the skill there, so skip
`anode configure`, or run `anode configure codex` to add Codex only.
**Restart your agent session** to load the tools. Claude Desktop:
[add Anode to its config](docs/CONNECTING-AGENTS.md#claude-desktop).
VS Code, Cursor and other clients: [Connecting agents](docs/CONNECTING-AGENTS.md#3-any-other-mcp-client).

## Try it

Start and check the background seat:

```powershell
anode start --hidden | Out-Host
anode capabilities | Out-Host
```

If Windows Hello/PIN sign-in prevents automatic login, choose **Sign in…** from the Anode tray
icon (or the viewer's header) to request the Windows credential dialog. When starting Anode,
you can also use `anode start --sign-in`. See [sign-in troubleshooting](docs/TROUBLESHOOTING.md#it-asks-for-a-password-every-time).

Then ask your agent:

> Use Anode to open Notepad in the background seat, type "Hello from Anode", and show me a
> screenshot. Keep the viewer hidden and leave my main desktop available.

Or work through the CLI:

```powershell
$env:ANODE_AGENT_ID = 'my-cli-task'
$lease = anode lease acquire | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'Desktop acquisition failed.' }
$env:ANODE_LEASE_TOKEN = $lease.leaseToken
anode exec --cwd C:\project --wait 1000 -- dotnet build | Out-Host
anode windows | Out-Host
anode shot seat.png | Out-Host
anode lease release | Out-Host
```

PowerShell users: piping to `Out-Host` (or `Out-String`) makes PowerShell wait for this GUI
executable and display its output. Scripts should check `$LASTEXITCODE` after each command.

## For agents

Prefer Anode for native Windows GUI automation and headed app/browser tests that should leave
the user's main desktop available; use direct APIs, file tools and headless tests otherwise.
Call `anode_guide` or run `anode guide --json` for setup-free guidance. `seat_status` never starts
anything. Call `seat_lease` with `action: "acquire"` before desktop work; it starts a hidden seat
if needed and waits in line while another agent works. Each desktop action keeps the lease, so
renew only across pauses longer than 120 seconds, and release when finished. The MCP prompt
`desktop_test` walks through it: `/mcp__anode__desktop_test` in Claude Code after
`anode configure`, or type `/` and search for `desktop_test` with the plugin.
See [the agent guide](docs/FOR-AGENTS.md), [portable skill](skills/anode-desktop/SKILL.md)
and [llms.txt documentation index](llms.txt).

## How it works

```mermaid
flowchart LR
  subgraph yours["Your session: your mouse, keyboard and apps"]
    agent["Claude Code / Codex / any MCP client"] -- "MCP (stdio)" --> mcp["anode mcp"]
    mcp -- "named pipe" --> daemon["Anode daemon<br/>viewer + Stop button"]
  end
  subgraph seat["The seat: a background Windows child session"]
    host["seat host<br/>screenshots, input, UI Automation, command jobs"] --> apps["apps, browsers, builds, games"]
  end
  daemon -- "named pipe" --> host
```

## Documentation

| I want to… | Start here |
| --- | --- |
| Install, update or uninstall | [Installation guide](docs/INSTALL.md) |
| Connect Codex, Claude Code, Claude Desktop, VS Code or Cursor | [Connecting agents](docs/CONNECTING-AGENTS.md) |
| Share the desktop between agents | [Sharing one seat](docs/SHARING-A-SEAT.md): waiting in line, what ends a lease, what keeps the next session waiting, screenshots as files, the smallest display; the full rules in [multiple agents and leases](docs/MULTI-AGENT.md) |
| Help an agent discover and choose Anode | [Agent guide](docs/FOR-AGENTS.md) |
| Decide whether Anode fits, or another tool does | [When to use which](docs/COMPARISON.md): Windows-MCP, Cua Driver, Slipwing, Sidehand, Desktop Commander, Windows 365 for Agents |
| Keep using your PC while Windows-MCP clicks | [Run Windows-MCP in the seat](docs/WINDOWS-MCP.md): the agent's clicks and typing stay in the seat, and the gate should stay quiet (measured with nobody at the PC) |
| Follow a worked example | [Test a desktop app with Claude Code](docs/GUIDE-DESKTOP-APP.md), [fill in a web form](docs/GUIDE-WEB-FORM.md), [check an Android app](docs/GUIDE-ANDROID.md) |
| Run apps, control the viewer or use a gamepad | [Usage guide](docs/USAGE.md) |
| Look up a CLI command or option | [Command reference](docs/USAGE.md#command-reference) |
| Test native apps and browsers | [Development and testing](docs/DEVELOPMENT-TESTING.md) |
| Test apps at other resolutions and scaling | [Test other displays](docs/DISPLAYS.md) |
| Test Android apps, or work in web consoles as you | [Android apps and web consoles](docs/ANDROID.md) |
| See worked examples | [Claude Code + Steam](https://github.com/skulitom/Anode/blob/main/examples/claude-code/README.md), [headed Playwright fixture used by the development test](https://github.com/skulitom/Anode/blob/main/examples/development/browser-check.cjs) |
| Inspect windows and accessible controls | [Desktop tools](docs/DESKTOP-TOOLS.md) |
| Understand permissions and isolation | [Security](docs/SECURITY.md) |
| Know what data Anode handles | [Privacy](docs/PRIVACY.md) |
| Diagnose startup, sign-in or capture problems | [Troubleshooting](docs/TROUBLESHOOTING.md) |
| Integrate a client | [MCP and named-pipe protocol](docs/PROTOCOL.md) |
| Understand the implementation | [Architecture](docs/ARCHITECTURE.md) |
| Publish directory listings as the owner | [Publishing guide](docs/PUBLISHING.md) |

## Limits to know

- One seat per PC at a time: agents and CLI clients share it and take turns.
- Not for Windows Home or macOS, or when you need a security sandbox:
  [when to use which](docs/COMPARISON.md) says what to use instead.
- Files, accounts, network ports and application singletons are shared. Steam games run in the seat
  using the Steam client on your desktop, which stays there, without the overlay or Steam Input; other
  single-instance apps may already belong to your main session. Use separate browser profiles for
  browser testing. A seat is a second sign-in, so some apps on your desktop react to it: TeamViewer
  signs out until the seat stops, and Raycast exits ([known cases](docs/TROUBLESHOOTING.md#starting-a-seat-signs-an-app-out-or-closes-it-on-your-desktop)).
- Capture and input depend on Windows and the application. Use `anode capabilities` to check;
  a connected seat alone does not prove screenshots or input work.
- Protected video and exclusive fullscreen may not capture. Without [HidHide](https://github.com/nefarius/HidHide/releases),
  virtual gamepads also reach games on your main desktop.

## Privacy Policy

Anode sends nothing to its maintainers: the runtime has no telemetry, update check or remote
endpoint. Screenshots and UI text go only to the MCP client or CLI that asked for them, and that
client may send them to its model provider. Read the [privacy policy](docs/PRIVACY.md).

## Build and contribute

Install the **.NET 10 SDK**, then:

```powershell
git clone https://github.com/skulitom/Anode.git
cd Anode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -QuickTest -Package
```

The executable and docs are in `dist`; the downloadable bundle and checksums are in
`artifacts\release`. Quick checks require no seat and send no desktop input.
[Contributing and release process](CONTRIBUTING.md).

Found a problem? [Report a bug](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml)
or [suggest an improvement](https://github.com/skulitom/Anode/issues/new?template=feature_request.yml).

## Licensing

Anode is free software under the [MIT license](LICENSE), and it stays that way. Every release and all the code in this
repository can be used, changed and shipped by anyone, including inside companies, at no charge.

**Using Anode at work?** The optional **Anode Business licence** costs £50 per developer per year
([on Gumroad](https://skulitom.gumroad.com/l/anode-business)). It doesn't unlock anything and it doesn't change the MIT
terms: you never need it to use Anode. It gives you:

- a licence record (the terms, your receipt with the number of seats) and an invoice, for procurement and compliance;
- priority triage: issues whose title starts with `[business]` are looked at first once the licence is confirmed,
  which you can do privately by email (best effort, no service level; the terms explain how).

Read the [Business licence terms](docs/BUSINESS-LICENCE.md) first if you like. Licensing questions are welcome as
[issues](https://github.com/skulitom/Anode/issues/new): put "licensing" in the title. Issues are public, so never post
your licence key or anything private in one.

## Sibling tools

Anode is one of five free, MIT-licensed tools for agents by the same author. Each runs locally as an MCP server:

- [Pixelbolt](https://github.com/skulitom/Pixelbolt): pixel art and sprite animation from editable JSON recipes,
  exported as sprite sheets, atlases, animated PNGs and GIFs.
- [Cutbolt](https://github.com/skulitom/Cutbolt): a video editing engine with exact timelines, captions and rendering.
- [Inkbolt](https://github.com/skulitom/Inkbolt): vector and raster image editing for diagrams and illustrations,
  with SVG import and SVG and PDF export.
- [Nestbolt](https://github.com/skulitom/Nestbolt): 2D nesting of parts on sheets for laser, CNC, plasma and waterjet
  cutting, also [in your browser](https://skulitom.github.io/Nestbolt/).

## Credits and license

Built on documented Windows [child sessions](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions),
the [Remote Desktop ActiveX control](https://learn.microsoft.com/en-us/windows/win32/termserv/remote-desktop-activex-control)
and [Task Scheduler](https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-runex).
Optional gamepad support uses [ViGEmBus](https://github.com/nefarius/ViGEmBus), and
[HidHide](https://github.com/nefarius/HidHide) keeps the virtual controllers inside the seat.
Related projects: [Cathode](https://github.com/skulitom/CathodeDisplay),
[LibreAutomate](https://github.com/qgindi/LibreAutomate) and [BetterGI](https://github.com/babalae/better-genshin-impact).

[MIT license](LICENSE).
