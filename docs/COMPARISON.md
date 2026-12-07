# When to use Anode, and when to use something else

Anode gives an agent a second Windows session on your own PC: a desktop with its own screen, pointer
and keyboard focus, so the agent works there while you keep using yours. Other tools solve nearby
problems in other ways, and some of them suit a job better. This page says which, as fairly as we
can.

Facts about the other tools come from their own pages and repositories, **read on 8 October 2026**
(Windows-MCP's stars and supported Windows versions re-read on 16 October 2026; MXC's docs and Microsoft's update pages
read on 29 and 30 November 2026; Slipwing's and Sidehand's READMEs read on 2 December 2026).
They change often, so follow the links before you decide. Corrections are welcome as an
[issue](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml).

For BgDesk, Windows-MCP, Desktop Touch MCP, windows-computer-use-mcp and Terminator side by side (checked
24 October 2026), including which of them use a separate Windows session and which of their tools move your real
pointer, see
[Windows desktop automation for AI agents, compared](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/).
Slipwing and Sidehand were added there, and [below](#slipwing-and-sidehand), on 2 December 2026.

## The short answer

| You want… | Use |
| --- | --- |
| An agent that drives Windows apps and headed browsers while you keep working on the same PC, with nothing moving under your mouse | **Anode**, or BgDesk (the same child-session approach, with several agents at once; see [the comparison page](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/#bgdesk)) |
| The same without a second session, on macOS or Linux as well, and you can accept that some targets refuse background input | [Cua Driver](#cua-driver) |
| The same without a second session, on Windows only, in the apps on your own desktop; steps that need the real mouse and keyboard or the foreground need your permission first | [Slipwing or Sidehand](#slipwing-and-sidehand) |
| An agent that drives your own desktop while you watch, on Windows 10 or 11, Home too (its README names no edition limit) | [Windows-MCP](#windows-mcp) |
| Files, terminal commands and processes, with no GUI at all | [Desktop Commander](#desktop-commander) |
| A whole Windows PC for the agent that isn't yours: managed in the cloud, signed in with your organization's identities | [Windows 365 for Agents](#windows-365-for-agents) |
| A security boundary for untrusted code | A virtual machine or sandbox. None of the local tools here is one, Anode included. |

## Side by side

| | Anode | Windows-MCP | Cua Driver | Desktop Commander | Windows 365 for Agents |
| --- | --- | --- | --- | --- | --- |
| Where the agent works | A second Windows session for your account, on your PC | Your own session | Your own session | Your own session (files and shell only) | A Cloud PC in Microsoft's cloud |
| Your pointer and focus | Untouched: the seat has its own | Moved by the agent; you take control back by moving the mouse | Untouched in its default background mode; its foreground mode briefly brings the target forward | Not used | Not on your PC |
| GUI apps | Yes | Yes | Yes | No | Yes |
| Screenshots and accessibility tree | Yes (seat only) | Yes | Yes | No | Yes (accessibility tree of the foreground window) |
| Browsers | Headed Chrome or Edge in the seat, on a profile you sign in to once | DOM mode for Chrome, Edge and Firefox | Chrome and Edge through the DevTools protocol | No | DOM tools on Edge only |
| Android emulators | Yes, booted in the seat | Not mentioned | Not mentioned | No | Not mentioned |
| Windows editions | 10/11 Pro, Enterprise, Education, Server; not Home | Windows 10 and 11 in its README | Windows 10/11, plus macOS and Linux | Windows, macOS, Linux | Cloud PCs; nothing to install locally |
| Price | Free, MIT | Free, MIT | Free, MIT (cloud machines billed separately) | Free locally, MIT; a hosted remote tier | $0.40 an hour in the US, plus $5 a month for an always-available PC |

## Anode's difference, and its limits

**The difference.** The seat is a Windows *child session*: Windows' own second session for your
account, with its own desktop, focus and screen ([how it works](ARCHITECTURE.md)). An agent can
click, type into any app, use Chromium pages that ignore background messages, run games with a
virtual controller and boot Android emulators there, without bringing anything to the front of your
desktop. Tools that work inside your session have to share your focus and pointer, or avoid them
target by target; the seat has its own.

**The limits.** Be sure these fit before you choose it:
- Windows 10/11 **Pro, Enterprise or Education**, or Windows Server, on x64. Windows Home has no
  child sessions. `anode setup` needs administrator rights once
  ([what it changes](SECURITY.md#what-anode-setup-changes)).
- One seat per PC at a time (Windows allows one connected child session per system), shared by
  your agents in turn ([leases](MULTI-AGENT.md)).
- The seat runs as you and shares your files, accounts and network. **Desktop isolation, not a
  security sandbox** ([security](SECURITY.md)).
- Single-instance apps may already belong to your main session; use separate browser profiles.
- Builds are unsigned, so SmartScreen may warn. Anode is young and has few users so far.

## Windows-MCP

[CursorTouch/Windows-MCP](https://github.com/CursorTouch/Windows-MCP) is a Python MCP server with
about 9,250 GitHub stars, installed with `uvx windows-mcp serve`. It has `Screenshot` and `Snapshot`
(UI Automation) tools, and a DOM mode for Chrome, Edge and Firefox
([README](https://github.com/CursorTouch/Windows-MCP)).

- It works in your own session and moves the real pointer. Its README says moving the physical
  mouse "returns control to the user until 10 seconds of inactivity", and calls that takeover
  "best-effort, not a security boundary"
  ([README, ControlStatus](https://github.com/CursorTouch/Windows-MCP)).
- Its security notes say it is not sandboxed and suggest Windows Sandbox or a VM for isolation
  ([SECURITY.md](https://github.com/CursorTouch/Windows-MCP/blob/main/SECURITY.md)).
- Anonymous telemetry is on by default; `ANONYMIZED_TELEMETRY=false` turns it off
  ([README, Telemetry](https://github.com/CursorTouch/Windows-MCP)).

**Choose it** when you watch the agent work on your own desktop, are on Windows Home (where Anode
can't run; Windows-MCP's README names Windows 10 and 11 but no editions), or want a mature project with many users. **Choose Anode** when you want to keep using
your mouse and keyboard during the agent's work. **Or use both:** [run Windows-MCP inside Anode's seat](WINDOWS-MCP.md),
where its control gate should see only the seat's input.

## Cua Driver

[Cua Driver](https://cua.ai/docs/cua-driver/quickstart) is part of
[trycua/cua](https://github.com/trycua/cua) (about 28,900 stars across the project), with a CLI,
an MCP server and SDKs for macOS, Windows and Linux. Its driver releases, for every platform, are
marked pre-release on GitHub ([releases](https://github.com/trycua/cua/releases)).

- It runs in your own interactive session. Its default **background** mode never moves your pointer
  or raises the target: it uses UI Automation, pen or touch injection on a visible window, and
  window messages
  ([Windows notes](https://github.com/trycua/cua/blob/main/libs/cua-driver/rust/Skills/cua-driver/WINDOWS.md)).
- On its native input route, when the target is covered by another window or the event is one it
  knows gets dropped (Chromium mouse events and key combinations, GTK buttons, LibreOffice shortcuts,
  some terminal and WPF text), it returns `background_unavailable` and recommends its **foreground**
  mode, which brings the target forward briefly and then restores it (same page).
- Chrome and Edge pages are driven through the DevTools protocol instead, where it reports validated
  background delivery on Windows
  ([browser notes](https://github.com/trycua/cua/blob/main/libs/cua-driver/rust/Skills/cua-driver/BROWSER.md),
  [platform support](https://cua.ai/docs/cua-driver/concepts/platform-support)). Its pages don't
  mention Android emulators.

**Choose it** when you need macOS or Linux too, are on Windows Home, or your targets accept
background input. **Choose Anode** when the agent must reach covered windows, Electron and other
Chromium windows without DevTools, games or emulators without anything coming to the front of your
desktop.

## Slipwing and Sidehand

[Slipwing](https://github.com/narmi924/slipwing) and [Sidehand](https://github.com/Blue-B/sidehand)
were added here on 2 December 2026. Both work in the apps on your own desktop, behind the window you
are using, and neither README describes a second Windows session of its own. Each row is from that
project's README only, at the release named, read on 2 December 2026. We did not read their other
docs or their source and did not run them, so a row can miss what only those say. Anode's row is
from its own docs.

|  | Where it works | A window with no readable controls (a game, a canvas) | Input that needs real focus or the pointer | Needs | Licence |
| --- | --- | --- | --- | --- | --- |
| [Slipwing 0.5.0](https://github.com/narmi924/slipwing/blob/v0.5.0/README.md) (2 December 2026) | The apps on your own desktop, and your browser. It reads a window's controls through UI Automation and can fill in, press and select in windows behind the one you are using. A minimized window is restored behind your other windows for the work and minimized again afterwards, and an app closed to the tray must be opened from the tray before it can work on it (its table, tested on Windows 11). By default web pages run in a clean browser with no window on your screen; it can also use your own signed-in Chrome, where it gets its own tab and stays in the background, or a profile that the agent signs in to once. | It reads such a window from its picture and tries clicks in the background first; typing arrives where the app accepts it. | It uses the real mouse and keyboard only once you have agreed, or when you ask for that way of working; agents then take turns on them. It checks whether a click landed before it sends another, and stops the work when Windows keeps another window in front. Its own test of background work: across three runs, nothing typed into a note in the front window was lost (58 of 58, 55 of 55 and 51 of 51 characters). Its table of what works out of sight lists reading, clicking and filling in; it doesn't say whether right-click, drag or shortcuts work there (its own comparison table says upstream agent-desktop needs the screen for typing, drag and right-click on Windows). | Windows 10 or 11 (x64) and Node.js 22.13 or later; `npm install -g slipwing --allow-scripts=slipwing`. Its README names no edition limit and no administrator step. To use your own Chrome you turn on remote debugging once, and Chrome asks you to allow the first connection after each restart. | Apache-2.0 |
| [Sidehand 0.6.0](https://github.com/Blue-B/sidehand/blob/v0.6.0/README.md) (24 November 2026) | Windows apps on your desktop, including windows covered by the one you are using. By its README it types, clicks and selects there, and reads windows as text, while your mouse and keyboard stay with you. An experimental `--isolated` option starts an app on a separate hidden desktop. | For custom-drawn windows such as games, Qt apps and canvases it reads text with Windows OCR and can click what it finds; it can also click, drag or scroll at any pixel of a window capture. Games that read raw mouse input ignore its posted clicks, though capture and OCR still work. | Its table of what works in the background marks every listed action in Win32 and WinForms apps. WPF: no right-click, hover or drag, and of keys only Enter on a button or link. Chrome and Edge: no `<select>`, and of keys those in text fields and Enter on a button or link. VS Code: clicks. Other keys and shortcuts need `--allow-foreground`, which it calls your permission to take the foreground. An app that runs as administrator needs the agent to run as administrator too. | Windows 10 or 11 and Node 18.3 or later; one MCP entry that runs `npx -y sidehand mcp` (`cmd /c npx` for Claude Desktop, Cursor and Codex on native Windows). Its README names no edition limit. It uses PowerShell; where Group Policy disables scripts, only an administrator can change that. | PolyForm Shield 1.0.0, which its README sums up as free for any use, at work too, except making or offering a product, free or paid, that competes with Sidehand or with Blue-B's products that use it. |
| **Anode** (ours) | A second Windows session, signed in as you. The apps the agent uses run there, not among your own windows. | Screenshots, the seat's pointer and its keys. No OCR. | The seat has its own pointer, focus and input queue, and its mouse and keyboard tools send real input there; agents take turns in the one seat. Not for UAC prompts, secure sign-in screens or elevated windows. | Windows 10/11 Pro, Enterprise or Education, or Windows Server; not Home; x64. One administrator step (`anode setup`, which turns on Remote Desktop and child sessions). If Windows won't sign the seat in by itself, you type your Windows password in its dialog (a PIN may not work). | MIT |

[Slipwing](https://github.com/narmi924/slipwing) (release 0.5.0 of 2 December 2026) is an
independent Windows build of Vercel Labs' agent-desktop and agent-browser, with a `slipwing`
command, a skill for agents that run commands and an MCP server for the rest. By its README it adds
one script that mixes web and desktop steps, saved tasks it calls routines, watches that wait for a
window, a file, a notification or a line of text, and a hold on steps that send, submit, pay or
delete until you say yes in the chat. Several agents can do background work at the same time. Its
own comparison table describes Anode as "a second Windows session for the agent, with its own
pointer and focus" and lists, as what Anode lacks, that it needs Pro, Enterprise or Education and
won't run on Home. Both are correct.

**Choose it** when you are on Windows Home or can't run an administrator step (its README names
neither limit; Anode has both); when the work is in an app that is already open on your desktop or
in your own signed-in Chrome (Anode's tools reach only the seat: an app runs there as a separate
copy, though one that allows only one copy may already be open on your desktop instead, and the
browser uses a profile of its own that you sign in to once); when one task should run its web and
desktop steps as one script in one call, or be saved and run again; or when several agents should
work at the same time (Anode has one seat, which agents use in turn). **Choose Anode** when steps
need real mouse or keyboard input, or the foreground. By its README Slipwing does such steps with
the real mouse and keyboard, after you agree, so they happen on your own desktop. In Anode's seat
the mouse and keyboard tools send real input to the seat's own pointer and focus, and the foreground
on your desktop stays yours; agents take turns in the seat for all their desktop work. We have
confirmed that input in headed Chrome inside the seat, with the viewer visible, in the
[release checks](RELEASE-READINESS.md) of 0.11.3, 0.11.4 and 0.11.5 (the last on 2 December 2026),
not in every kind of app.

[Sidehand](https://github.com/Blue-B/sidehand) (release 0.6.0 of 24 November 2026) is an MCP server
and a command line, and installs in the pi client as well. Its README's demo shows three agents
filling in three covered apps at the same time while you type. By its README, the first time the
agent goes to an app you decide whether to allow it (once or always) or block it, and buttons such
as Delete, Send and Pay, and closing a window, ask again, in MCP clients that support elicitation
and in pi; a small strip at the corner of the screen shows the current action, and its Stop button
halts every agent until you resume; actions are logged locally without the typed text; `ui_undo`
reverses the agent's latest change to a text, checkbox or selection; text it reads that looks like
instructions to the agent is marked (common phrasings, it says, not every attack), and
`SIDEHAND_ALLOW` limits which windows it sees; and it can hide regions of a screenshot by blacking
out, pixelating or blurring them. Its README reports its own benchmark task done in 2.0 s for 277
tokens, with no window brought forward and the cursor left where it was. We have no like-for-like
number for Anode.

**Choose it** when you are on Windows Home (its README names no edition limit; Anode can't run
there); when the app is already open on your desktop and the work is typing, clicking, checking and
selecting, which its table marks as working in the background in Win32, WinForms, WPF, Chrome and
Edge (a web page's `<select>` excepted), with clicks in VS Code (in Win32 and WinForms apps, every
listed action); when several agents should work at the same time (Anode has one seat, which agents
use in turn); when you want to approve each app, see a status strip and undo the last change; or
when you want custom-drawn windows read as text (Anode gives screenshots there, and has no OCR).
**Choose Anode** when the work is where Sidehand's README asks for the foreground or marks an action
as not working in the background: the keys and shortcuts it marks "with consent" in WPF apps,
Chrome, Edge and VS Code, right-click, hover or drag in WPF, a `<select>` on a web page, or a game
that reads raw mouse input, which it says ignores posted clicks. In Anode's seat the mouse and
keyboard tools send real input to the seat's own pointer and focus. We have confirmed that in headed
Chrome inside the seat, with the viewer visible, in the [release checks](RELEASE-READINESS.md) of
0.11.3, 0.11.4 and 0.11.5 (the last on 2 December 2026), not in every kind of app on that list; no
Anode release check has run a game.

## Desktop Commander

[Desktop Commander](https://github.com/wonderwhy-er/DesktopCommanderMCP) (about 9,960 stars) gives
an agent files, search, editing, terminal commands and processes. It has no screenshot, click or
accessibility tools, so it doesn't drive GUI apps. The local server is free; a hosted remote tier
is free up to 10,000 tool calls a month or $20 a month
([pricing](https://desktopcommander.app/pricing)).

**Choose it** for file and shell work across operating systems. It and Anode do different jobs and
work well side by side: Anode's own `seat_exec` is for builds and servers that a desktop test needs,
not a general shell.

## Windows 365 for Agents

[Windows 365 for Agents](https://learn.microsoft.com/en-us/windows-365/agents/introduction-windows-365-for-agents)
gives agents Cloud PCs that they check out and back in, managed with Microsoft Entra and Intune. It
has been generally available since the week of 1 June 2026
([what's new](https://learn.microsoft.com/en-us/windows-365/agents/whats-new)).

- Agents reach it through an MCP server: they check a Cloud PC out with a tool call, then use mouse
  and keyboard, screenshots, the accessibility tree of the foreground window, an allow-listed shell,
  and DOM-level browser tools that work on Edge only
  ([tool reference](https://learn.microsoft.com/en-us/microsoft-copilot-studio/mcp-windows-365-agents)).
- In the US it costs $0.40 an hour, rounded up to the next full hour; an always-available Cloud PC
  adds $5 a month on top ([pricing](https://learn.microsoft.com/en-us/windows-365/agents/pricing-paygo-always-available)).
  It is billed through an Azure subscription ([billing](https://learn.microsoft.com/en-us/windows-365/agents/billing-w365a)).

**Choose it** for organizations that want agents on managed machines away from people's PCs, or
many machines at once. **Choose Anode** to test what is installed on your own PC (your builds, your
emulators, your signed-in tools) for free, with nothing to provision.

## Coming from Microsoft

Microsoft announced process and session isolation for agents in June 2026, as an early preview that
starts with non-interactive sessions
([Windows Developer Blog](https://blogs.windows.com/windowsdeveloper/2026/06/02/windows-platform-security-for-ai-agents/)).
Its [MXC SDK](https://github.com/microsoft/mxc) reached 1.0 on 7 October 2026, and its
[OS-support page](https://github.com/microsoft/mxc/blob/v1.1.0/docs/backends/process-container/os-version-support.md)
lists session isolation from builds 26100.9550 (Windows 11 24H2), 26200.9550 (25H2),
26300.9550 (26H2) and 28000.3086 (26H1), the preview updates of 22 September 2026, though
[a later page](https://github.com/microsoft/mxc/blob/df29980a3202f0c4c14cc75c0e188b5965d284fd/docs/backends/isolation-session/availability.md)
says Windows can still leave it off. By the docs of 1.1.0 (read 29 November 2026), a program in its session container
can open windows, but they are "unreachable and invisible" from your session, and input injection is blocked: `SendInput`
returns `ERROR_ACCESS_DENIED`
([lifecycle design](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/state-aware-rust.md)).
Its one-shot runner lists GUI applications as not supported and captures only standard output and error
([one-shot design](https://github.com/microsoft/mxc/blob/v1.1.0/docs/development/architecture/backends/isolation-session/oneshot.md)).
That makes it a sandbox for commands, with no documented way for an agent to see or drive its windows, for now. We
will update this page as it changes.
