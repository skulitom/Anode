# When to use Anode, and when to use something else

Anode gives an agent a second Windows session on your own PC: a desktop with its own screen, pointer
and keyboard focus, so the agent works there while you keep using yours. Other tools solve nearby
problems in other ways, and some of them suit a job better. This page says which, as fairly as we
can.

Facts about the other tools come from their own pages and repositories, **read on 8 October 2026**
(Windows-MCP's stars and supported Windows versions re-read on 16 October 2026; MXC's docs and Microsoft's update pages
read on 29 and 30 November 2026).
They change often, so follow the links before you decide. Corrections are welcome as an
[issue](https://github.com/skulitom/Anode/issues/new?template=bug_report.yml).

For BgDesk, Windows-MCP, Desktop Touch MCP, windows-computer-use-mcp and Terminator side by side (checked
24 October 2026), including which of them use a separate Windows session and which of their tools move your real
pointer, see
[Windows desktop automation for AI agents, compared](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/).

## The short answer

| You want… | Use |
| --- | --- |
| An agent that drives Windows apps and headed browsers while you keep working on the same PC, with nothing moving under your mouse | **Anode**, or BgDesk (the same child-session approach, with several agents at once; see [the comparison page](https://skulitom.github.io/Anode/compare/windows-desktop-automation-for-ai-agents/#bgdesk)) |
| The same without a second session, on macOS or Linux as well, and you can accept that some targets refuse background input | [Cua Driver](#cua-driver) |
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
- One seat per Windows session, shared by your agents in turn ([leases](MULTI-AGENT.md)).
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
