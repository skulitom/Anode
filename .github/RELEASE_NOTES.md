## What's new in 0.11.5

This patch updates the .NET runtime that release builds include, fixes one bug and adds MCP's
2026-07-28 revision beside the older ones, and its listings now say what Anode is for. Anode's
tools and commands are unchanged; there are still 41 tools.

- **`seat_run` no longer freezes the seat behind a Windows prompt.** Starting a file Windows marks
  as downloaded (a script, or a shortcut to one) showed "Open File - Security Warning" inside the
  seat host, which waited there: every later desktop tool timed out until the host was ended. If
  Windows hasn't started the program after 10 seconds, `seat_run` now answers `"pending": true`
  with a summary that says to look at the seat and answer the prompt; the program starts once it
  is answered.
- **.NET 10.0.14.** Release builds include .NET 10.0.14, Microsoft's security update of
  25 October 2026 (CVE-2026-111497, CVE-2026-70197, CVE-2026-102870 and CVE-2026-114148). 0.11.4
  included 10.0.13. Upgrade to stay on a patched runtime; nothing else in Anode changes.
- **Dependencies.** Seat audio uses NAudio.Wasapi 3.3.0 (was 3.2.0), and `anode setup`'s Remote
  Desktop service handling uses System.ServiceProcess.ServiceController 10.0.14 (was 10.0.13).
- **Quoted `--` in the by-hand setup lines.** The docs' `claude mcp add` and `codex mcp add` lines
  write `"--"`, because PowerShell drops a bare one when the client is an npm `.ps1` script.
- **Says what it is for.** The one-line description in the server and its listings now reads
  "Background computer use on Windows for AI agents: GUI automation, screenshots and app testing.",
  and the skill's description opens with "Background computer use on Windows". Anode works as
  before.
- **An Agent Plugins 1.0.0 package.** The repository's root `plugin.json` and `mcp.json` let
  clients that read that standard, such as Codex and GitHub Copilot CLI, install Anode as a
  plugin. The Claude Code plugin is unchanged. The format has no tool timeout: start the seat
  with `anode start --hidden` before the first call, or register Anode with
  `anode configure codex` instead of the plugin, which sets 420 seconds.
- **MCP 2026-07-28.** The server also answers the 2026-07-28 revision: `server/discover`, and
  requests that carry their version and capabilities with them instead of an `initialize` handshake.
  Clients that use an older revision get exactly the replies they got before.
- **MCP discovery on Linux.** Directories that check servers on Linux can build Anode's MCP host
  from source (the repository's `Dockerfile`, or `src/Anode.Mcp`) and list its tools. Anode still
  runs only on Windows: every tool call on Linux answers that Anode needs Windows 10 or 11. On Windows
  Anode works as before.

**Known issues.** A Chrome window's first observation can come back without the page, and the
page's controls sit deeper than the default `maxDepth` of 8: observe again with `maxDepth` 16. On
Windows' "Open File - Security Warning" dialog, `invoke` reports success without running anything:
focus the dialog with `seat_window`, then click. `anode type` has no option for a slower pace; use
`seat_type` with a larger `perCharMs`. `anode.log` grows until you delete it. Fixes are planned for
a later release.

**Validation.** The quick checks, the documentation check and Windows CI (build, packaging,
installation, distribution, and the environment self-test on a GitHub-hosted Windows runner) passed
on the release commit. The owner's live check, `scripts\release-check.ps1` (native controls, Chrome
forms, real input, File Explorer and display changes on Windows 11), runs on the release commit
before it is tagged; its summary and coverage limits are in the
[validation record](https://github.com/skulitom/Anode/blob/main/docs/RELEASE-READINESS.md#0115-release-validation).
See the [changelog](https://github.com/skulitom/Anode/blob/v0.11.5/CHANGELOG.md#0115--2026-11-01) for every
change.

## Install or upgrade

Download **anode-windows-x64.zip** for the portable executable, agent connector and docs. Release
builds include .NET 10.0.14; no SDK or runtime installation is needed.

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
agent sessions using Anode. Install 0.11.5, start Anode again and restart those agent sessions.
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
