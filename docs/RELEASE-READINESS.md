# Release readiness

## The next release: the owner's live check

CI covers everything that needs no seat (see the build and package validation below). The checks
that need a real seat run in one command, `scripts\release-check.ps1`, on the release candidate:
`main`'s newest commit, once its Windows build workflow is green. (The commit that set the version
can be older and lack the fixes merged after it.) It needs a free seat with nothing open you need,
no game running in it, and the .NET 10 SDK, Node.js and Chrome installed. It takes the desktop
lease, changes the seat's display (unless `-SkipDisplay`) and, on first use, installs Playwright
under `artifacts` (a download).

1. **Build the candidate** (about 5 minutes):

   ```powershell
   git clone https://github.com/skulitom/Anode anode-X.Y.Z
   cd anode-X.Y.Z
   ```

   ```powershell
   $fetched = $false; git fetch --quiet --tags origin main; $fetched = $LASTEXITCODE -eq 0
   $candidate = git rev-parse origin/main
   git checkout --quiet --detach $candidate
   $runs = $null
   $runs = Invoke-RestMethod "https://api.github.com/repos/skulitom/Anode/actions/workflows/build.yml/runs?head_sha=$candidate&event=push&status=success"
   if ($fetched -and $runs.total_count -gt 0 -and (git rev-parse HEAD) -eq $candidate -and -not (git status --porcelain)) {
       "Candidate $candidate"
       git --no-pager log --oneline "$(git describe --tags --match 'v*' --abbrev=0)..HEAD"
       Select-String '<Version>' src\Anode\Anode.csproj
       powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -OutputDirectory artifacts\pkg-build -ArchiveDirectory artifacts\pkg-release -QuickTest -Package
   } else { Write-Warning "No candidate: $candidate was not fetched or checked out, the folder has changes, or it has no green Windows build yet." }
   ```

   After the warning it has built nothing, so don't go on to step 2: wait for the Windows build, or
   get it green, and run the second block again in the same folder. Before the build it prints the
   candidate, the commits since the last release and the version. The version must be X.Y.Z, and
   every commit belongs in the Scope of the release's section below: add a missing one in a pull
   request, which lists itself too, merge it, and run the second block again.

2. **Install it.** Close the agent apps and sessions that use Anode first; the installer stops
   rather than replace a running copy. `anode quit` closes every program in the seat.

   ```powershell
   anode quit | Out-Host
   powershell -NoProfile -ExecutionPolicy Bypass -File artifacts\pkg-release\install.ps1 -PackagePath artifacts\pkg-release\anode-windows-x64.zip -ChecksumPath artifacts\pkg-release\SHA256SUMS
   ```

   In a new terminal, in the same folder, start the seat (`anode start --hidden`). Windows may ask
   you to sign in to it once.

3. **Run the live check** (about 15 minutes), in that terminal:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release-check.ps1
   ```

   It refuses a checkout with uncommitted changes, an Anode whose version or build commit isn't the
   checkout's, and a running seat of another version. It then takes the lease and runs, stopping at
   the first failure:

   | Check | Passes when |
   | --- | --- |
   | `test-desktop.ps1`: native controls, UI Automation, waits, `set_value` read-back | it reports `"passed": true` |
   | `test-chrome-form.ps1`: the page's controls in the first observation of a Chrome window, a form's text field and drop-down list | it reports `"passed": true`; a warning is recorded, not a failure |
   | `test-development.ps1 -InstallBrowserTools -VerifyInput`: command jobs, headed Chrome, real mouse, key and text input | it reports `"passed": true` |
   | File Explorer: `inspect` on a new Explorer window, which it then closes | the window lists its controls |
   | `test-agent-calls.ps1`: a lease that ends during a pause and is taken again, a short `seat_wait`, a saved screenshot, the pace of `anode type`, a program closed twice, and Run in Windows' "Open File - Security Warning" | it reports `"passed": true`; a warning is recorded, not a failure |
   | `test-display.ps1`: four display sizes and scales, then the startup display again | it reports `"passed": true` |

   Leave the seat to it: another agent that takes the desktop while the lease is meant to have ended makes
   the fifth check fail. It releases the lease even when a check fails. `-SkipDisplay` leaves the display check out. To
   check a build without installing it, run it as the dev channel after quitting the main Anode
   (**Quit Anode** in its tray menu; **Stop the seat** is not enough):
   `-Anode artifacts\pkg-build\anode.exe -Channel dev`
   ([a separate dev Anode](DEVELOPMENT-TESTING.md#a-separate-dev-anode)).

4. **Record and tag.** The evidence goes to `artifacts\release-check\<commit>\`: `summary.json`, each
   check's log and output, and `summary.txt`, the block it prints at the end. That block names the
   commit, the Anode version and each check's result; it goes into this record with the release.
   The candidate is usually not the commit that set the version (`summary.json`'s `candidateCommit`
   and `headIsCandidate` refer to that commit), so the block says so and notes that a tag here releases
   the commits after that one too. Both are expected when its `Commit` is the candidate step 1 printed.
   When no check failed (a check skipped on purpose, such as with `-SkipDisplay`, still counts),
   its last line is the tag command for exactly the tested commit
   ([release process](../CONTRIBUTING.md#release-process), step 6).

`scripts\test-release-check.ps1` tests the script's dry run (`-DryRun`, which starts no Anode and no
live check) in CI and on any PC.

## 0.11.6 release validation

**Scope:** everything merged since 0.11.5 (the tag `v0.11.5` is on `9580cf5`):
- one feature: `seat_screenshot` takes an optional `saveAs` file name and saves the returned image
  as a new file in Anode's `screenshots` folder, naming the file's full path and SHA-256 in the
  reply (#132, Compass B-072, from an outside user's written gap, LEDGER C-222). The MCP server writes the
  file; `saveAs` never reaches the daemon, so a 0.11.5 daemon still answers. Its quick check, "MCP
  screenshot saved as a file", runs on a stand-in daemon;
- a second fix: at a PowerShell or cmd prompt, `anode --version` and other short commands printed
  nothing and set no exit code (a GUI program gets no handles in a real console, and shells don't wait
  for one; #133, Compass B-074, met by a winget moderator). The package adds `anode.com`, a console
  launcher built by `build.ps1` with the .NET Framework's C# compiler, which runs `anode.exe` with an
  `ANODE_CONSOLE_PARENT` marker and waits; `anode.exe` writes to that console only a stream it got no
  handle for (so `2>NUL` and `1>NUL` keep working), and clears the marker before any role starts. Quick check "CLI console launcher" (the
  decision and the marker), `build.ps1 -QuickTest`'s launcher step (version and exit code through
  pipes), and, by hand in a pseudoconsole, pwsh 7, Windows PowerShell 5.1 and cmd;
- one fix: in Chrome, Edge and Electron windows, `seat_observe`, `anode inspect` and `seat_wait` read
  the web page before the browser's own controls, count `maxDepth` from the page, and give a window
  without a page up to two seconds to list one (#163, Compass B-014, open since 4 October). The
  live check on `dbb7f47` sometimes found no Document after one second in Chrome 159. Page discovery
  now uses the full two seconds already budgeted within the four-second walk. Every observation
  also checks each control's session the way the window list now does (`WindowAccess.InSeat`, below)
  instead of through .NET's process list, which had cost 20 to 50 ms a control and most of the four
  seconds; a control outside the seat is still refused. Its quick check, "desktop web page first",
  uses an in-process window; `scripts/test-chrome-form.ps1` now checks the first default observation
  in real Chrome windows;
- one fix: `anode ps kill` and `seat_kill_process` on a program that had already exited answer
  `"alreadyExited": true` instead of failing, and the seat host no longer logs an error for it; a
  process outside the seat is still refused (#125, Compass B-065). Its quick check, "process kill
  after exit", kills only children it started;
- The CLI warns about TeamViewer and Raycast before sign-in (#150, following #151). MCP agents
  can check `seat_status` before starting. A person opening Anode from Windows can cancel.
  "desktop app conflicts" and "desktop app preflight" use simulated detections and private pipes.
  Neither app nor the interactive dialog was exercised in these checks.
- one fix from agents' transcripts: the MCP server retakes a free desktop when its agent's lease ended
  during a pause (`lease_expired`, the most common failure in two months of this PC's MCP calls) and
  sends the refused call once more (#157). The seat host checks the lease before it starts an action, so
  that call never ran; no other failure is resent. Its quick check, "MCP expired lease", covers the
  single run, held input, a desktop another agent took, and a late release;
- one optional argument: `seat_wait`'s `reply: "match"` (`anode wait --match`) returns only the matching
  controls (#157, Compass B-034). The "UI condition waits" quick check covers it;
- one fix for Windows' "Open File - Security Warning" (#166, Compass B-019): before `invoke`, `toggle` or `select` on a Win32
  button, `WindowAccess.PrepareButton` brings its window to the front and puts the focus on the button, and gives
  a dialog that has just come to the front 1.5 seconds. Without it, .NET's UI Automation client makes the button
  itself the foreground window, and the inactive warning ignores Run. `invoke` also reports a dialog that is still open
  half a second later. The check "desktop dialog buttons" presses Run in the real warning on CI's hosted runner
  (`anode selftest --dialogs`);
- one CLI option: `anode type --per-char-ms N`, before the text, sets the pace that `seat_type` takes as `perCharMs`
  (#165, Compass B-022). Everything after it is typed, as before. The "CLI argument checks" and "CLI help and messages"
  quick checks cover it, and the live check times it in `test-agent-calls.ps1`;
- one limit and one fix for `anode.log`: at 10 MB it is renamed to `anode.1.log`, replacing the one before it (#162, Compass
  B-011), and every role now opens it to append beside the others instead of keeping them out, so a role that stalls
  over its line no longer costs the others theirs. That is the likely cause of the "log diagnostics" quick check's rare
  failure (Compass B-054: once on CI in October, once on this PC on 22 December, seven of eight writers at once). Quick checks "log size limit" and "log
  diagnostics";
- one speed fix for the same report as the next item (#159, from issue #158, Compass B-086): `WindowAccess.InSeat` asks Windows for
  the session of the window's process (`ProcessIdToSessionId`) instead of `Process.SessionId`, which lists every process on
  the PC on each call; the session check itself is unchanged. The window list of the PC this was built on (33
  windows, about 770 processes) went from 1.9 s to 5 ms, medians of 7 in three interleaved runs. This was the larger
  part of a `seat_windows` call there. Quick check "desktop window identity cost";
- one change for a busy PC (#159, from issue #158, Compass B-086): the seat host keeps one desktop worker process for the
  window list, capabilities, observations and control actions instead of starting one per call, with limits of
  their own for its start (30 s), for taking a request (10 s) and for the work (10 s), and errors that name the
  one that ran out. Window actions keep a worker per call. A start of `anode.exe` took 110 ms (median of 30) on
  the PC this was built on and 208 ms with the processors it could use kept busy, so most calls no
  longer pay for a start (one does after two idle minutes, 200 requests, a display change or a request cut short); the reported ten-second failures were **not reproduced**, so it is not shown to end them.
  Quick checks "desktop worker deadline" (rewritten), "desktop worker reuse", "desktop worker start" and "desktop
  worker ends with its host" run the worker's real loop over stand-in work; the client's limits run on a clock those
  checks hold still, so they use the real limits, wait for none and don't depend on how fast the PC is. `seat_capabilities` waits for that worker
  without a lease, so the seat host now stops it before its caller gives up and answers `timed_out`, as it does the
  operations with one ("agent deadline replies");
- one fix for the same report: the daemon sends a new seat host's first ping again, on a new connection, for about
  30 seconds (#159); it used to give the seat up after one. Quick check "startup first ping";
- CLI and MCP startup poll the daemon's own state with `ping` (#158). A private-pipe test with
  three two-second probes reproduced a five-second `status` timeout on a ready seat. The quick check
  "startup status polling" holds back diagnostics and covers older daemons and failed starts.
  The original report involved different timeouts, so it still needs a retest under load.
- one fix for the same report, found by reading the code (#160): a seat host, or a desktop worker, that gets no answer to
  `seat.identity` asks again, for 60 and 25 seconds in all; it took silence for a refusal and ended. Any answer still
  stands, a missing or different session included, and other callers ask once. Silence has an error and a log line of its
  own, and so has a question that fails in any other way, such as access refused by an Anode that runs as administrator; that
  used to end the host without a word. A session-local mutex per channel (`Local\Anode.SeatHost`) lets one seat host verify and serve at a time: a host that
  is still asking has no pipe, so a daemon that gave up on it started a second, and both would have served one pipe
  with separate leases. Quick checks "seat verification" and "one seat host per session";
- one wording fix: the refusal when another channel's Anode has the seat says that stopping that
  seat is not enough (#157, Compass B-069);
- one wording fix: when another channel's Anode has the seat, the refusal (`SeatSlot.Taken`) and
  `anode help` say Windows allows one seat per PC at a time, as the docs say since #137; they said
  "one seat per session", narrower than the per-system limit Microsoft documents (#140, Compass B-076).
  `AGENTS.md` and `docs/TROUBLESHOOTING.md`'s "Another Anode has the seat" say the same. The
  quick check "one seat per session" is renamed "one seat per PC" and asserts the new words, as
  the help check does; no check added or removed;
- one fix: `anode configure` from PowerShell 7 no longer fails installing the agent skill with
  `Get-FileHash` missing (#147, Compass B-082). The Windows PowerShell 5.1 connector child builds its own
  module path instead of inheriting `PSModulePath`; `scripts/test-install.ps1` does the same for
  its connector checks. The existing "CLI argument checks" quick check covers the child start;
- the self-contained runtime, from .NET 10.0.14 to **10.0.16** (#167), with Microsoft's security updates of 10 November and
  8 December 2026, its latest 10.0 patch (checked against
  [Microsoft's release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)
  on 23 December 2026);
- dependencies: #124 (System.ServiceProcess.ServiceController 10.0.14 to 11.0.0 for `anode
  setup`'s Remote Desktop service handling, from Dependabot #106; it brings
  System.Diagnostics.EventLog in place of the runtime's own copy), then both to **11.0.1** (from
  Dependabot #148) and NAudio.Wasapi 3.3.0 to **3.4.0** for seat audio, with NAudio.Core 3.4.0 (from
  Dependabot #155; both in #156);
- packaging: #123 (Scoop, winget and the skill's installer pinned to 0.11.5, step 7 of the
  [release process](../CONTRIBUTING.md#release-process));
- live check: a sixth check, `scripts/test-agent-calls.ps1`, uses the installed Anode as an agent does, over its own
  `anode mcp` (#168, and #170 for its lease on a slow PC; the table above lists what it does). All of `release-check.ps1` but the display check passed on CI's
  hosted runner before it was merged, with the real seat host on that machine's own desktop behind a stand-in daemon;
- tests: #164 ("MCP busy daemon" and "UI condition waits" could fail on a busy PC with nothing wrong; the message of its
  commit `7f89ca6` names a change to Anode itself that it does not contain). #126 ("text typing waits" now waits for three 5 ms waits in a row under 10 ms, instead of
  judging one batch's median, which failed on a busy PC with the timer working; Compass B-066). It
  adds no check and removes none. #129: the same check fails when the high-resolution timer can't be
  created on a Windows that has it (build 17134, Windows 10 1803, or later), where it used to skip its
  speed test and pass on the fallback sleep (Compass B-070). #130: "desktop ignored set_value" gives
  its text-field case a 100 ms settle time through a new optional parameter of
  `AccessibilityReader.Act`; the seat's worker never passes it, so `set_value` still waits 1.5 s, and
  the list case still checks that wait (1.3 s off the quick suite, no check added or removed). #138:
  `scripts/check-docs.ps1` makes its inline-code callback once per document instead of once per line
  (its run about 3.6 s to 1.3 s in Windows PowerShell 5.1; the same problems reported on planted
  faults, no check added or removed). #142: `scripts/test-install.ps1` stands in `Start-Sleep` for
  `install.ps1`'s five-second wait on a locked file, which now counts its own 200 ms sleeps instead
  of reading the clock (still five seconds for users). The check now asserts that the wait lasts five
  seconds and that the refusal names the locked `anode.exe`; before, it just waited the five seconds
  out (about 5 s off the install check, no check removed). #145: `scripts/test-release-check.ps1`
  starts its 16 child dry runs together, as many at once as there are processors, and checks them in
  the same order (its run about 10 s to 6 s on four processors; no check added or removed). #152:
  `scripts/test-install.ps1` runs its connector checks on the copy its download case installs, while
  the update, refusal and rollback cases run, instead of afterwards on the rolled-back installation;
  a new check says what they showed by running that installation: its files match the downloaded
  copy's byte for byte (all but `README.md`, which the rollback case writes, and `anode.exe`, which
  it runs instead) (its run about 10 s to 8 s on four processors; no check removed);
- docs: #120 (0.11.5's live validation record), #121 (the README and `docs/COMPARISON.md`: Slipwing
  and Sidehand in "When to use which"), #127 (`README.zh-CN.md`, a Chinese README that
  `scripts/check-docs.ps1` checks too, and the README's first screen says when the seat is hidden;
  Compass B-067), #128 (this record, and the README's comparison row names Anode 0.11.5), #135
  (`docs/SHARING-A-SEAT.md` and its Chinese twin: several agent sessions on one seat, what ends a
  lease, screenshots as files and the smallest display, linked from both READMEs and
  `docs/MULTI-AGENT.md`; Compass B-071 to B-073). #169 says in both that `saveAs` came with
  0.11.6. #136
  (`docs/PRIVACY.md`, winget's PrivacyUrl: the installer's GitHub API lookup, the help links that
  open a docs page in the browser, seat audio recordings and the `screenshots` folder `saveAs`
  fills; Compass B-075), #137 (winget in the READMEs, `docs/INSTALL.md`, the PATH notes and
  `docs/PUBLISHING.md`, from LEDGER C-220; the seat limit per system, as Microsoft words it, in
  `docs/COMPARISON.md`, `docs/DEVELOPMENT-TESTING.md` and `docs/ARCHITECTURE.md`, Compass B-076;
  the three tools that can reach your desktop in `docs/CONNECTING-AGENTS.md`, Compass B-077), #139
  (`docs/WINDOWS-MCP.md`: Windows-MCP #465 and #478 closed, the three security advisories that cover
  the pinned 0.8.8, and the gate policies released since, Compass B-079; `llms.txt`'s Windows-MCP
  line; `CHANGELOG.md`'s dates for 0.11.3 to 0.11.5, and how steps 1 and 7 of the release process
  set and correct that date, Compass B-080), #143 (`saveAs` marked for releases after 0.11.5 in
  `docs/CONNECTING-AGENTS.md` section 5, `docs/FOR-AGENTS.md` and `docs/PROTOCOL.md`, Compass B-081;
  which setup Claude Desktop's Code tab and the ChatGPT desktop app need, in
  `docs/CONNECTING-AGENTS.md`, Compass B-078), #146 (`docs/CONNECTING-AGENTS.md`'s Cursor section
  links Grok Build's MCP page, where Cursor's now redirects, and the Codex-plugin paragraph says
  `anode` must be on PATH; Compass B-068) and #149 (`docs/INSTALL.md` says where winget installs
  Anode by default and how to print the `anode.exe` path, and `docs/CONNECTING-AGENTS.md`'s Claude
  Desktop steps say which path a winget user enters, with section 0 and the Cursor section no longer
  giving install.ps1's folder as everyone's; Compass B-078), and #154 (`docs/CONNECTING-AGENTS.md` and the README
  cover Orca, and Computer Use and Skydive on Windows).

No tools or commands were added; the tool count stays 41. `seat_screenshot` gains one optional
argument, `saveAs`, and `seat_wait` one, `reply`. The commit that adds this sentence sets the version (#169, steps 1 to 4
of the release process) and updates the pages that said `saveAs` was not released yet.

### Live validation

The 28 December 2026 live check tested `15da995`. The daemon and seat host both ran
from the candidate's packaged executable on the dev channel alongside the installed 0.11.5.
Windows declined automatic sign-in (2055). After manual sign-in the viewer was hidden for the
complete run. The test acquired and released the desktop lease. No checks were skipped.

On the earlier candidate `dbb7f47`, the viewer changed from visible to hidden during testing and
the viewer-state assertion stopped the run. With the viewer stable, Chrome 159 sometimes
returned only browser controls on the first observation. With #173, the packaged worker
found all four form controls on the first call in 12 fresh Chrome profiles. The first live
check after sign-in on the final commit still missed the form once (37 browser controls and
no matching fields). Four diagnostic runs with disposable profiles passed in regular and app
windows. All six checks then passed together in the run recorded below.

An extra run passed the desktop, Chrome, input and Explorer checks, then stopped before
the lease-expiry test because two agents were waiting. It did not reach the display check.

The [post-merge Windows job](https://github.com/skulitom/Anode/actions/runs/52337531269)
initially failed when the security warning remained open behind another window. Rerunning that
job on the same commit passed all three dialog positions. The live agent-calls test also
confirmed that Run started the disposable program.

The local ZIP had SHA-256 `44b1f959e1e5e2e860a6122f5f39992ead4f63b784211e5b7e6f341b0c023b05`.
The [release workflow](https://github.com/skulitom/Anode/actions/runs/52346070136) built the
[published ZIP](https://github.com/skulitom/Anode/releases/tag/v0.11.6) from the same commit
with SHA-256 `c6cf7ad2f82b3d38b7f283d6231411359b945569e6c2ec6f55d5d07cc22b5f38`.

```text
Anode release check: PASSED
Commit 15da9955ef20d244c6fac1515793b2afa606c025 (the commit that set 0.11.6: no, that is 5a77bea)
Anode 0.11.6, C:\DEV\Anode-0116-final\artifacts\pkg-build\anode.exe, channel dev, Windows 10.0.26200, seat session 6
2026-12-28 17:09:39Z to 17:10:53Z
desktop       passed   10 s   15 checks
chrome-form   passed   11 s   Chrome 159.0.8154.113, no warnings
development   passed   13 s   input delivery confirmed
explorer      passed    1 s   1 controls
agent-calls   passed   32 s   6 checks
display       passed    7 s   4 displays, reset to 1280x720 at 100%
Note: HEAD is not the commit that set 0.11.6 (5a77bea); a tag here releases the commits after it too.
Tag: git tag v0.11.6 15da9955ef20d244c6fac1515793b2afa606c025  then  git push origin v0.11.6
```

### Build and package validation

- The tested commit includes the startup polling change (#171), sign-in warnings (#172)
  and Chrome page discovery fix (#173). The packaged and debug quick suites passed all
  137 checks. The documentation check covered 46 documents and 41 tools. Packaging, registry
  entry generation, installation and distribution checks passed with the pinned 10.0.16 runtime.
- `scripts\release-check.ps1 -DryRun` and `scripts\test-release-check.ps1` passed without starting Anode or a seat.
- Windows CI on the candidate passed the build, packaging, quick suite, installation, distribution and documentation
  checks, the environment self-test on a GitHub-hosted Windows runner and the Linux MCP host job.

### Coverage limits and known issues

- The `configure` quick check covers the child's environment. The PowerShell 7 end-to-end run
  was done by hand with a fake Claude CLI and fake client homes, not by CI; CI runs Windows
  PowerShell 5.1.
- `anode.com` is checked through pipes on every `build.ps1 -QuickTest`; the real console was checked
  by hand on Windows 11 in a pseudoconsole (as Windows Terminal hosts shells), not in the classic
  console window. A Node-based MCP client configured with the bare command `anode` also finds
  `anode.com` first (stdio passes through; an Electron client hides its window); naming `anode.exe`
  in `mcp.json` and the plugin manifests is a later change, since the Linux host's file is `anode`.
- `seat_screenshot`'s `saveAs` is covered by its quick check against a stand-in daemon and a
  temporary folder (the file's bytes and SHA-256, 22 refused names, a reply without an image). The
  live check saves one and compares the file with the reply.
- The retaken lease and `seat_wait`'s `reply: "match"` are covered by quick checks against stand-ins for
  the seat, and in the live check by `test-agent-calls.ps1`, which lets a lease run out, starts a program with
  the next call and counts its runs. It tests no held input and no desktop that another agent took.
- The kept desktop worker is covered by quick checks on stand-ins: no check runs the real worker's window list or
  UI Automation twice in one worker process inside a seat. The live check does, in `test-desktop.ps1`,
  `test-chrome-form.ps1` and the File Explorer check; it makes no app hang, loads no CPU and compares no
  control bounds after a display change. The repeated first ping needs a host that misses one, so only the
  quick check covers it.
- The seat host's question to the daemon and the one-host rule are covered on private pipes, a private mutex and stand-in
  processes. A live seat shows only that a host still starts and serves: it doesn't make the daemon silent or start a second
  host. A host of 0.11.5 or earlier that a daemon kept (`--keep`) across the update doesn't take the mutex.
- The log's limit and shared writing are covered on temporary files. While an Anode before 0.11.6 still runs beside this one,
  or another program keeps the log open for itself, a line can still wait up to a second and then be lost, and the rename waits for a later line.
- A new Chrome page can take longer than the two-second discovery budget to appear.
  If only the browser controls appear, inspect again or wait for a page field before acting.
  The live seat check used Chrome. Edge and Electron were checked separately on a hidden
  desktop without the daemon, seat host or lease.
- The dialog button fix has no quick check, because the dialogs take the focus of the desktop they open on. It was run in
  real Windows dialogs on CI's hosted runner, and the live check presses Run in the real warning in the seat. It covers buttons of the window class
  `Button`; other toolkits' buttons are pressed as before.
- The `ps kill` fix is covered by its quick check, which starts children of its own and kills
  exited, absent and live ones. The live check kills one program of its own and asks again once it has gone.
- ServiceController 11.0.1 runs only in `anode setup`'s Remote Desktop service steps, which need
  administrator rights and are not part of the live check. EventLog 11.0.1 is read only when a seat
  fails to connect (the RDP client's event 226); the quick checks cover how a failure is described
  from given event data, not the read itself, and the live check does not make a seat fail.
- The runtime update changes no Anode code. The quick checks and the environment self-test run on the 10.0.16 runtime; the
  live check repeats the seat paths on it.
- NAudio 3.4.0 is covered by the quick checks' WAV clips and the audio protocol with an injected
  renderer. Its `WasapiPlayer.Dispose()` now waits for the playback thread after a clip ends on its
  own; real seat audio (`seat_audio_listen`, `seat_audio_play`) is not part of the live check.
- The skill inside 0.11.6 (`anode_guide`, and the copy `anode configure` installs) names 0.11.5's
  installer, as #123 pinned it. Its install steps matter only on a PC without Anode. The
  repository's skill moves to 0.11.6 after the release (step 7).
- The environment self-test runs on CI's hosted runner, not inside a seat. Audio, the virtual
  gamepad, Android, the foreground pointer phases and the Claude Desktop bundle test are not part
  of the live check.
- Known issues: a long web page can use an observation's limits up, so the browser's address bar and
  tabs may be missing from it.

## 0.11.5 release validation

**Scope:** everything merged since 0.11.4:
- the self-contained runtime, from .NET 10.0.13 to **10.0.14**, Microsoft's security update of
  25 October 2026 (CVE-2026-111497, CVE-2026-70197, CVE-2026-102870 and CVE-2026-114148), still
  Microsoft's latest 10.0 patch (checked against
  [Microsoft's release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)
  on 1 November 2026), set in this record's commit;
- dependencies: #95 (NAudio.Wasapi 3.2.0 to **3.3.0** for seat audio, and
  System.ServiceProcess.ServiceController 10.0.13 to **10.0.14** for `anode setup`'s Remote
  Desktop service handling);
- packaging and CI: #96 (Scoop, winget and the skill's installer pinned to 0.11.4) and #101
  (`actions/setup-dotnet` 6.1.0 in the build and release workflows);
- code cleanup: #93 (an unused default parameter on the CLI's validating `Connect` overload) and
  #118 (13 parameter defaults that every caller supplies); no change in behaviour;
- tests: #116 (the quick self-test takes less time: "execution jobs" reads until its line arrives
  instead of waiting a fixed 2 seconds, and the two longest deadline waits of "agent queue time"
  and "agent deadline replies" run side by side on leases of their own; every assertion is kept
  and one is added, so the count stays 122);
- docs: #89 (the README, `llms.txt` and `docs/COMPARISON.md`: the refreshed Windows desktop
  automation comparison), #94 (0.11.4's live validation record), #97 (this record), #99 and #105
  (the README and `llms.txt` point at the Windows computer-use comparison and the Claude Code
  guide), #108 (the README points at the Codex and Orca guide), #111 (the README and
  `docs/COMPARISON.md`: what a separate Windows session adds), #112 (the by-hand `claude mcp add`
  and `codex mcp add` lines quote `--`, and this file's live check takes `main`'s newest commit once
  it is green; Compass B-062 and B-063), #114 (the README and `docs/COMPARISON.md` name the Windows
  builds that MXC's support page lists session isolation from), #115 (this list: #114 and itself), #119 (this list: #116, #118 and itself) and
  #103, the listing text (the one-line description in the server's `serverInfo`, `server.json`, the plugin,
  the MCPB manifest, Scoop and winget now reads "Background computer use on Windows for AI agents:
  GUI automation, screenshots and app testing."; the README's top, `llms.txt` and the skill's
  description use the same words, and `docs/CONNECTING-AGENTS.md` gains a paragraph on headless Claude Code runs; no
  change in behaviour), and the Agent Plugins 1.0.0 package (a root `plugin.json` and `mcp.json`
  that run `anode mcp` over stdio, with checks in `scripts/test-distribution.ps1`; #109; no
  change in Anode's behaviour);
- one fix: `seat_run` starts programs on a thread of its own and answers `"pending": true` after
  10 seconds (or at the request's deadline) when Windows hasn't started the program, for example
  behind "Open File - Security Warning" for a downloaded file, instead of holding the seat host and
  every later desktop tool until the host was ended (#102, Compass B-059, seen 2026-11-14);
- directory checks: `src/Anode.Mcp` and a `Dockerfile` build the MCP host for Linux, where it lists
  the tools and answers every tool call with "Anode needs Windows 10 or 11" (#110, Compass B-049).
  In the Windows build this is code motion only: the MCP argument checks moved from `Mcp/Tools.cs`
  to `Mcp/Tools.Validation.cs`, and `DisplayMode`'s limits to a file of their own;
- MCP's 2026-07-28 revision beside the older ones (#117, Compass B-058): `server/discover`, and
  requests that carry their version and capabilities in `params._meta`. The rules are in
  `Mcp/McpEnvelope.cs`. A request that names neither field gets the replies it got before; two
  answers change for requests no older client sends: `server/discover` without the envelope is
  `-32602` (was `-32601`), and an envelope with an unknown version or only capabilities is an error.

No tools or commands were added; the tool count stays 41. The one protocol addition is MCP
2026-07-28; the rest of 0.11.5 is the runtime's security update, the `seat_run` fix, the new
listing text, the Agent Plugins package and the Linux MCP host that directories can list tools from.

### Live validation

Recorded here on `main` after the owner's `scripts\release-check.ps1` run on the release commit
(its `summary.txt`). The tag stays on the tested commit, so the copy of this file inside the
release does not include it.

The owner's check was run on 2 December 2026 by compass-advisor, on Artem's word and with his seat
sign-in, on `9580cf5`, the tagged commit. The build of `9580cf5` made for the check
(`build.ps1 -QuickTest -Package`: 122 quick self-tests, zip SHA-256
`577b358465870652ae4dc442061ed0253ba021efadffb6889050dd07925fc6ac`) was not installed: it ran as the
dev channel (`-Anode artifacts\pkg-build\anode.exe -Channel dev`) beside the installed 0.11.4, after
Artem quit the main Anode from its tray menu. Stopping the main seat was not enough: a daemon holds
the session's one seat for as long as it runs. Windows refused automatic seat sign-in (disconnect
reason 2055), so Artem signed the seat in with **Sign in…** from the dev tray icon; the check then
ran in seat session 3, with the viewer visible. The release workflow built its own package from the
same commit (zip SHA-256 `67a7e9ced06d1b316f5fa53df324bec293b3fb7642fab1ef848416ccedf896a4`).

```text
Anode release check: PASSED
Commit 9580cf53371b78c3950ae34f53c18784ed495877 (the commit that set 0.11.5: no, that is 37355d8)
Anode 0.11.5, C:\DEV\Compass\scratch\compass-advisor\Anode\artifacts\pkg-build\anode.exe, channel dev, Windows 10.0.26200, seat session 3
2026-12-02 12:29:57Z to 12:31:30Z
desktop       passed   32 s   15 checks
chrome-form   passed   24 s   Chrome 158.0.8127.37, no warnings
development   passed   13 s   input delivery confirmed
explorer      passed    8 s   90 controls
display       passed   10 s   4 displays, reset to 1280x720 at 100%
Note: HEAD is not the commit that set 0.11.5 (37355d8); a tag here releases the commits after it too.
Tag: git tag v0.11.5 9580cf53371b78c3950ae34f53c18784ed495877  then  git push origin v0.11.5
```

A look at MCP 2026-07-28 against that seat, after the check and before the tag (12:31Z): requests
shaped as Claude Code 2.1.333 sends them (no `initialize`; the version and capabilities in
`params._meta`), over stdio to the candidate's `anode --channel dev mcp`. `server/discover` listed the
five supported versions, `tools/list` 41 tools, and `seat_status` answered `ready` for seat session 3.
`seat_windows` was refused with the lease holder's name, because another agent had taken the desktop
by then. So the new revision has reached a running daemon and its seat's status, and no desktop
action has run over it yet.

### Build and package validation

- `scripts\build.ps1 -QuickTest` on the candidate: **122 quick self-tests** passed (120 at 0.11.4;
  the new "run behind a Windows prompt" check holds a start with an injected launcher, as a prompt
  would, and fails on 0.11.4's code; the new "MCP 2026-07-28" check drives the server with injected
  handlers), and the documentation check passed (43 documents against 41 tools). `anode version`
  reports 0.11.5, and the published `anode.exe` carries the 10.0.14 runtime.
- `scripts\release-check.ps1 -DryRun` and `scripts\test-release-check.ps1` passed (no Anode or
  seat started).
- The release workflow's own package steps (`build.ps1 -QuickTest -Package -Mcpb`,
  `registry-entry.ps1`, `test-distribution.ps1 -Release`) passed.
- Windows CI on the candidate repeats the build, packaging, quick suite, installation,
  distribution and documentation checks, and runs the environment self-test on a GitHub-hosted
  Windows runner. Its Linux job publishes `src/Anode.Mcp` for linux-x64, compares its `initialize`,
  `tools/list` and prompt answers with the Windows build's byte for byte, and expects the refusal
  from all 41 tools, both directly and in the image the `Dockerfile` builds.

### Coverage limits and known issues

- MCP 2026-07-28 was checked with injected handlers, and with Claude Code and the MCP TypeScript SDK
  against the Linux host's build, which refuses every call. No client has driven a seat over it yet.
  Claude Code 2.1.333 asks for this revision first, so with 0.11.5 its calls to Anode take this path.
- The runtime update and the two dependency bumps change no Anode code. The quick checks and the
  environment self-test run on the 10.0.14 runtime; the live check repeats the seat paths on it.
- The `seat_run` fix is covered by a quick check with an injected launcher that blocks, as Windows'
  prompt does. The live check doesn't start a file marked as downloaded, so the real prompt, and a
  pending start finishing after it is answered in the seat, are not part of it.
- NAudio 3.3.0 is covered by the quick checks' WAV clips and the audio protocol with an injected
  renderer. Real seat audio (`seat_audio_listen`, `seat_audio_play`) is not part of the live check.
  ServiceController 10.0.14 runs only in `anode setup`'s Remote Desktop service steps, which need
  administrator rights and are not part of the live check.
- The skill inside 0.11.5 (`anode_guide`, and the copy `anode configure` installs) names 0.11.4's
  installer, as #96 pinned it. Its install steps matter only on a PC without Anode. The
  repository's skill moves to 0.11.5 after the release
  ([release process](../CONTRIBUTING.md#release-process), step 7).
- The environment self-test ran on CI's hosted runner, not inside a seat. Audio, the virtual
  gamepad, Android, the foreground pointer phases and the Claude Desktop bundle test are not part
  of the live check.
- Known issues: a Chrome window's first observation can omit the page (observe again with
  `maxDepth` 16); `invoke` on Windows' Open File security dialog reports success without running
  anything; `anode type` has no pace option; `anode.log` is not rotated.

## 0.11.4 release validation

**Scope:** everything merged since 0.11.3:
- fixes: #60 (doctor and seat sign-in when Windows signs local accounts in as Guest, reported by an
  outside user in #57), #61 (`anode display`'s silent status failure), #71 (`anode type`, `steam`
  and `gamepad` check their arguments before connecting), #72 (the fallback daemon and the
  sign-in browser inherit no handles), #78 (a log line waits up to a second for other writers,
  after CI's self-test lost one once), #81 (a desktop action that runs past the lease's lifetime
  keeps the lease, B-048), #82 (desktop commands name a missing agent ID or lease token before
  connecting, B-053) and #87 (`seat_scroll` and the PageUp, PageDown, Home and End keys wait up to
  about 2.5 s for the screen to settle before replying, B-055);
- the skill: #75 (the `anode-desktop` skill and `anode_guide` pin the installer to a release, check
  its SHA-256 and wait for the user's yes);
- security policy: #63 and #65 (`SECURITY.md`: private vulnerability reports);
- packaging, CI and dependencies: #64 (the Windows scripts and the solution stored as CRLF, `-text`),
  #65 (actions pinned to commits, Dependabot) and #76 (the build workflow on `actions/checkout`
  7.0.1, `actions/setup-dotnet` 6.0.0 and `actions/upload-artifact` 7.0.2; NAudio.Wasapi 3.1.0 to
  **3.2.0** for seat audio);
- tests and evals: #62 and #74 (the plugin eval suite and its mock) and #73 (a shorter control wait
  in "detached start handles");
- docs: #83 and #85 (a guide to running CursorTouch's Windows-MCP inside the seat) and #86
  (TROUBLESHOOTING: the idle `anode.exe mcp` processes under the Codex app, B-028).

#70 (the Scoop and winget manifests for 0.11.3) changed only package listings, and #79 removed
unused code from the sign-in browser with no change in behaviour; #66 to #68 moved
the release and registry workflows to the same action versions as #76, so 0.11.4 is the first
release run on them. The self-contained
runtime stays .NET 10.0.13, still Microsoft's latest 10.0 patch (checked against
[Microsoft's release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)
on 20 October 2026). No tools or commands were added; the tool count stays 41.

### Live validation

Recorded here on `main` after the owner's `scripts\release-check.ps1` run on the release commit
(its `summary.txt`). The tag stays on the tested commit, so the copy of this file inside the
release does not include it.

The owner's check was run on 31 October 2026 by compass-advisor, with Artem's seat sign-in, on
`1ad6eae`, the tagged commit. The package built from `1ad6eae` for this record (zip SHA-256
`7a7313963963788215cb43ce6060bce024858222b5c9bec0b2dc039455f95fd2`) was installed over 0.11.3
(SHA-256 verified by the installer) and checked on the main channel. Windows refused automatic seat
sign-in (disconnect reason 2055), so Artem signed the seat in with **Sign in…** from the tray icon;
the check then ran in seat session 4, with the viewer visible.

```text
Anode release check: PASSED
Commit 1ad6eae42c023654fd8de463a9d7a6e9ff787e1a (the commit that set 0.11.4: no, that is 3a4d0dd)
Anode 0.11.4, C:\Users\artem\AppData\Local\Programs\Anode\anode.exe, channel main, Windows 10.0.26200, seat session 4
2026-10-31 14:06:28Z to 14:07:41Z
desktop       passed   26 s   15 checks
chrome-form   passed   16 s   Chrome 156.0.8078.48, no warnings
development   passed   14 s   input delivery confirmed
explorer      passed    9 s   106 controls
display       passed    7 s   4 displays, reset to 1280x720 at 100%
Note: HEAD is not the commit that set 0.11.4 (3a4d0dd); a tag here releases the commits after it too.
Tag: git tag v0.11.4 1ad6eae42c023654fd8de463a9d7a6e9ff787e1a  then  git push origin v0.11.4
```

#87's scroll look, in the same seat after the check and before the tag (about 14:08Z): in the seat's
browser, after a click on a long
page (gnu.org's GPL v3 text), `anode scroll -5` answered `settled` after 275 ms and again after
288 ms, and a screenshot taken straight after the first showed the page already scrolled past its
header. On a short page (a 429 error page), the first call answered `settled` after 286 ms and a
second `unchanged` after 530 ms.

### Build and package validation

- `scripts\build.ps1 -QuickTest` on the candidate: **120 quick self-tests** passed (112 at 0.11.3's
  last record and 116 at this record's first candidate; #81, #82 and #87 add the other four, and
  #78 extends "log diagnostics"), and the documentation check passed (42 documents against 41 tools).
  `anode version` reports 0.11.4.
- `scripts\release-check.ps1 -DryRun` and `scripts\test-release-check.ps1` passed (no Anode or
  seat started).
- The release workflow's own package steps (`build.ps1 -QuickTest -Package -Mcpb`,
  `registry-entry.ps1`, `test-distribution.ps1 -Release`) passed.
- Windows CI on the candidate repeats the build, packaging, quick suite, installation,
  distribution and documentation checks, and runs the environment self-test on a GitHub-hosted
  Windows runner.

### Coverage limits and known issues

- The live check doesn't exercise these fixes, which rest on their regression checks with
  stand-ins: doctor's **Local account sign-in** row and the sign-in error under `ForceGuest = 1`
  (#60; no PC with that setting was available), `anode display`'s failed status request (#61), the
  argument refusals with Anode stopped (#71), a daemon started without the Task Scheduler (#72;
  the check starts a stand-in program the same way), a log line waiting out another writer
  (#78; the check holds a log file for 300 ms and runs eight writers at once), a desktop action
  longer than the lease (#81; a stand-in clock moves 175 s during an action under the default
  120 s lease), the missing agent ID with
  Anode stopped (#82) and the scroll's screen settle (#87; in-memory frames, no capture).
- #87 adds up to about 2.5 s to a scroll on a screen that keeps changing. Before the tag, one live
  look in the seat: `seat_browser` a long page, `seat_scroll -5`, then `seat_screenshot` at once;
  the reply should say `settled` and the screenshot show the scrolled page.
- NAudio 3.2.0 is covered by the quick checks' WAV clips and the audio protocol with an injected
  renderer. Real seat audio (`seat_audio_listen`, `seat_audio_play`) is not part of the live check.
- The skill inside 0.11.4 (`anode_guide`, and the copy `anode configure` installs) names the 0.11.3
  installer and its SHA-256, the latest release when it was built, so its install steps, which
  matter only on a PC without Anode, install 0.11.3. The repository's skill moves to 0.11.4 after
  the release ([release process](../CONTRIBUTING.md#release-process), step 7).
- The environment self-test ran on CI's hosted runner, not inside a seat. Audio, the virtual
  gamepad, Android, the foreground pointer phases and the Claude Desktop bundle test are not part
  of the live check.
- Known issues: a Chrome window's first observation can omit the page (observe again with
  `maxDepth` 16); `invoke` on Windows' Open File security dialog reports success without running
  anything; `anode type` has no pace option; `anode.log` is not rotated.

## 0.11.3 release validation

**Scope:** everything merged since 0.11.2:
- fixes: #34, #36 to #39, #41, #42, #44, #48, #49, #52, #55 and #56;
- documentation: #45 (TROUBLESHOOTING's typing advice);
- licensing: #19 (the Anode Business licence terms, first released here; Anode stays MIT) and #40
  (the README's Business link);
- tooling and tests: #43 (`scripts\release-check.ps1`), #35 (the CI environment self-test), #46
  (faster quick checks), #51 (the viewer checks' deadlines, after a slow runner failed CI once) and
  #58 (the live check reads `anode.exe`'s output on Windows PowerShell 5.1; before it, every real
  run stopped at "the Anode under test is unknown");
- the self-contained runtime, from .NET 10.0.12 to **10.0.13**, Microsoft's security update of
  13 October 2026 (checked against
  [Microsoft's release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)
  on 15 October 2026).

No tools or commands were added; the tool count stays 41.

### Live validation

Recorded here on `main` after the owner's `scripts\release-check.ps1` run on the release commit
(its `summary.txt`). The tag stays on the tested commit, so the copy of this file inside the
release does not include it.

The owner's check was run on 18 October 2026 by compass-advisor, with Artem's seat sign-in, on
`0836c78`, the tagged commit. A package built locally from `0836c78` was installed over 0.11.2
(SHA-256 verified by the installer) and checked on the main channel. Windows refused automatic seat
sign-in (disconnect reason 2055), so Artem signed the seat in with **Sign in…** from the tray icon;
the check then ran in seat session 4, with the viewer visible. Earlier attempts that day stopped
before any check: on `764beaa` the script couldn't read the version of a GUI-subsystem `anode.exe`
(#58, fixed in `0836c78`), and a dev-channel attempt couldn't sign its seat in.

```text
Anode release check: PASSED
Commit 0836c780c75eb68afcd15b825c9d62d61fd32b0b (the commit that set 0.11.3: no, that is fe46d69)
Anode 0.11.3, C:\Users\artem\AppData\Local\Programs\Anode\anode.exe, channel main, Windows 10.0.26200, seat session 4
2026-10-18 15:19:36Z to 15:20:40Z
desktop       passed   24 s   15 checks
chrome-form   passed   13 s   Chrome 155.0.8059.80, no warnings
development   passed   11 s   input delivery confirmed
explorer      passed    8 s   148 controls
display       passed    7 s   4 displays, reset to 1280x720 at 100%
Note: HEAD is not the commit that set 0.11.3 (fe46d69); a tag here releases the commits after it too.
Tag: git tag v0.11.3 0836c780c75eb68afcd15b825c9d62d61fd32b0b  then  git push origin v0.11.3
```

### Build and package validation

- `scripts\build.ps1 -QuickTest` on the candidate: **108 quick self-tests** passed, and the
  documentation check passed (41 documents against 41 tools). `anode version` reports 0.11.3.
- `scripts\release-check.ps1 -DryRun` and `scripts\test-release-check.ps1` passed (no Anode or
  seat started).
- The release workflow's own package steps (`build.ps1 -QuickTest -Package -Mcpb`,
  `registry-entry.ps1`, `test-distribution.ps1 -Release`) passed. Claude Code ran the bundle's
  `anode mcp` on a separate channel: it listed 41 tools and answered `seat_status`.
- Windows CI on the candidate repeats the build, packaging, quick suite, installation,
  distribution and documentation checks, and runs the environment self-test on a GitHub-hosted
  Windows runner.
- Fixes merged after the candidate was first recorded (#48, #49, #51, #52, #55, #56):
  `scripts\build.ps1 -QuickTest` passed with each (**112 quick self-tests** after all six), with the
  documentation check, and so did Windows CI. The package steps above were not repeated by hand.

### Coverage limits and known issues

- The live check doesn't exercise these fixes, which rest on their regression checks with
  stand-ins: Reconnect after a password sign-in (#42), `quit` with the sign-in dialog open (#34),
  a seat stopped during a display change (#44), a Reconnect refused while a seat runs (#48), a
  `gamepad_set` refused partway (#49), MCP input waiting for a look after a lease is taken (#38),
  `raise` on a real UWP window (#37), non-English Windows date formats (#41) and a key hold or
  gamepad tap cut short by its request's deadline (#56).
- The environment self-test ran on CI's hosted runner, not inside a seat. Audio, the virtual
  gamepad, Android, the foreground pointer phases and the Claude Desktop bundle test are not part
  of the live check.
- Known issues: a Chrome window's first observation can omit the page (observe again with
  `maxDepth` 16); `invoke` on Windows' Open File security dialog reports success without running
  anything; `anode type` has no pace option; `anode.log` is not rotated.

## 0.11.2 release validation — 10 October 2026

**Scope:** the fixes merged since 0.11.1 through #32, the quick-test cleanup in #33, the version
and release metadata in #30, and the Windows PowerShell 5.1 registry-entry default-path fix.
The Business licence proposal (#19) and the experimental hosted-runner seat workflow are excluded.
No tools or commands were added; the tool count stays 41. Product code was tested at `7b229e9`;
subsequent release-record and package-listing changes do not change that code.

### Live validation

The installed self-contained 0.11.2 daemon and host ran on Windows 11 Pro 25H2 build 26200, main
channel, child session 2, with an initial display of 1280x720 at 100%. Windows refused automatic
sign-in (disconnect reason 2055); the user signed in through Windows, after which the verified
seat became ready. The viewer was hidden for all application checks. Capture was available and
no known input blocker was reported. The installed instance was upgraded from 0.11.0, and was
left running after owned fixtures were closed and the desktop lease released.

| Area | Evidence |
| --- | --- |
| Native desktop | `test-desktop.ps1` passed discovery, UI Automation, password omission, text replacement/read-back, consumed-snapshot refusal, invocation, delayed-state waits, checkbox and list actions, sliders, read-only filtering, window movement and HTML inspection. |
| Chrome controls | `test-chrome-form.ps1` passed with Chrome 154.0.8037.99. Text-field replacement read back in 584 ms. An ignored dropdown value was refused; the open list skipped three repeated controls, exposed its options and successfully selected one. No warnings. |
| Browser input and command jobs | `test-development.ps1 -VerifyInput` passed stdout/stderr, nonzero exit, working-directory/environment and process-session checks. Headed Chrome passed form submission, HTTP response, canvas capture, mobile layout and page-error checks. Actual Anode mouse, key and text delivery was confirmed in the page. |
| File Explorer | An owned Explorer window exposed 99 controls through `inspect`, without the null-reference failure fixed in #20, and was closed afterward. |
| Displays | `test-display.ps1` applied 1024x768 at 100%, 1920x1080 at 150%, 1080x1920 at 100% and 2560x1440 at 125% in 153–171 ms. Status and screenshot dimensions matched; reset restored 1280x720 at 100%. |
| Environment | `selftest --no-gamepad` ran as an Anode command job inside the seat: all 102 checks passed, including screen capture, geometry and a disposable scheduler probe in that same session. |
| Virtual controller | Xbox 360 attach returned `seatOnly=true` and `verifiedFromDesktop=true` before any input. Stick movement, button tap, reset and detach passed with HidHide. This verifies isolation and command handling, not support in every game. |
| Android | `test-android.ps1 -Avd Pixel_9_Pro` passed a read-only API 36 start with automatic GPU selection, adb boot confirmation, a correctly sized screenshot, seat placement and clean emulator shutdown. |

Local results, logs, screenshots and inspection reports are retained in the validation checkout
under `artifacts/validation` (ignored by Git). All tests preserved the hidden viewer and the seat
session. The remaining seat is available for normal use.

### Build and package validation

- Debug build: no warnings or errors. All **99 quick self-tests** passed in Debug and Release.
- Documentation: 40 documents checked against 41 tools; links, anchors and tool names consistent.
- Disposable installer checks passed installation, update, rollback, refusal paths, agent
  configuration and uninstall. Release-mode distribution checks passed for the ZIP, MCPB bundle,
  checksums and generated registry entry. Both registry metadata files passed the publisher's
  schema validation.
- The registry-entry default output path was exercised successfully in Windows PowerShell 5.1
  and PowerShell 7 after fixing its parameter-binding issue.
- [Windows CI at 7b229e9](https://github.com/skulitom/Anode/actions/runs/38050181889) passed the
  build, packaging, quick suite, installation, distribution and documentation checks. CI repeats
  these checks on the recorded release commit, and the tag's Release workflow tests its package
  before publishing.
- The self-contained runtime remains **.NET 10.0.12**, checked against
  [Microsoft's support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)
  on 10 October 2026.

### Coverage limits and known issues

- Audio was disabled on this seat, so live audio capture/playback was not repeated. The successful
  0.11.1 audio and legacy MCP audio runs remain recorded below; audio regression checks passed.
- The live pointer-isolation script, visible-viewer/control phases and machine-wide gamepad
  self-test were omitted to leave the user's foreground desktop available. The pointer-guard
  regression checks and the isolated seat-controller check passed.
- Chrome and Explorer results do not establish compatibility with every application. Steam games,
  DualShock 4, Android software rendering, writable AVDs and display reconnect fallback were not
  retested. Failed or uncertain operations remain covered by injected handlers/private pipes.
- The optional MCPB bundle remains a workflow artifact until its separate
  [Claude Desktop validation](../packaging/mcpb/README.md#claude-desktop-test-release-gate).
  Publishing the Windows release does not satisfy that gate or publish the installable registry entry.
- A Chrome window's first observation can omit the page; observe again with `maxDepth` 16.
  Windows' Open File security dialog may ignore `invoke`; focus it and click. `seat_window raise`
  may leave a UWP window behind another; use `focus`. `anode type` still lacks a pace option,
  and `anode.log` is not rotated.

## 0.11.1 release validation — 2 October 2026

**Scope: 0.11.1 release validation.** All open PRs were reviewed, corrected where necessary and
merged after their Windows CI passed. The patch includes legacy MCP audio compatibility, shared
adb server/forward protections, bounded emulator startup, confirmed display memory and recovery
of leases owned by killed MCP processes. Publication remains gated by Windows CI and the Release
workflow.

### Live validation — 2 October 2026

The self-contained 0.11.1 candidate daemon and seat host ran together on Windows 11 Pro build
26200 in the separate `dev` channel, child session 3, initially 1280x720 at 100%. The user made
the seat available and signed in once after Windows refused automatic sign-in. Audio redirection
was enabled. The viewer was then hidden throughout these checks. No application tests used the
parent desktop. The environment self-test separately exercised parent screen capture and a
disposable scheduler process, as documented for non-quick self-tests.

| Area | Evidence |
| --- | --- |
| Native desktop | `test-desktop.ps1` passed window discovery, UI Automation, password omission, text replacement, consumed-snapshot refusal, invocation, waits, toggles, lists, slider bounds, window movement and HTML inspection. |
| Chrome and command jobs | `test-development.ps1 -VerifyInput` passed command exit codes/streams, cwd/env and process-session checks; headed Chrome, form submission, HTTP response, canvas capture and mobile layout; and actual Anode mouse, key and text delivery confirmed in the page. No page errors. A GameInput helper warning appeared, but delivery to this test application was verified. |
| Displays | `test-display.ps1` applied 1024x768 at 100%, 1920x1080 at 150%, 1080x1920 at 100% and 2560x1440 at 125%, all live in 157–184 ms. Status and screenshot dimensions matched, reset restored 1280x720 at 100%, and the viewer and session stayed unchanged. |
| Audio | `test-audio.ps1` played an 880 Hz tone and captured three seconds of 48 kHz stereo PCM WAV from Remote Audio. The measured tone amplitude was 0.1197, with one reported discontinuity and no timestamp errors. Playback was stopped after the test. |
| Android | `test-android.ps1 -Avd Pixel_9_Pro` booted the read-only API 36 AVD in 15.8 seconds with `gpu auto`; adb reported boot complete, a 1280x2856 screenshot showed the home screen, status placed the emulator in the seat, and `emu kill` stopped it. |
| Hidden-viewer pointer isolation | `test-pointer-isolation.ps1 -PlacePointer` ran with the real pointer inside the viewer rectangle. All seven attempted updates were suppressed, none forwarded, and the watcher recorded no correlated real-pointer jumps. The viewer stayed hidden. |
| Virtual controller | The candidate attached an Xbox 360 controller with `seatOnly=true` and `verifiedFromDesktop=true`; the parent-session open probe was refused. Stick movement, a button tap, reset and detach succeeded. HidHide was active and no other ViGEm program or virtual controller was present. This verifies isolation and command delivery, not game-specific controller support. |
| MCP audio compatibility | Real stdio clients negotiated `2024-11-05` and `2025-03-26`. Both recorded a 300 ms WAV from the running seat; the older client received an embedded resource with a RIFF payload and no audio block, and the newer client received an audio block. |
| Killed-client recovery | A generated MCP client acquired a 600-second lease and changed the display to 1024x768. Killing that process cleared its lease in 406 ms. A second client acquired the desktop only after the startup display was restored. The seat session stayed the same and the viewer remained hidden. |

Local logs, JSON results, screenshots, audio and the MCP integration harness are retained under
`artifacts/validation-0.11.1` (ignored by Git). The separate PR review record is under
`artifacts/pr-review-2026-10-02`.

### Automated validation

- The candidate passed all **83 quick self-tests** and documentation checks. The environment
  self-test (`selftest --no-gamepad`) passed **86 checks**, adding screen capture, geometry and
  scheduler coverage. Machine-wide controller injection was omitted from that suite because the
  separate live seat-controller check above exercised HidHide isolation.
- Regression checks cover nested adb wait prefixes and forwarded-port ownership; a hung adb
  boot probe exhausting its deadline; killed ephemeral clients versus stable identities; display
  changes that Windows refuses or clamps; and lost replies, reconnect failures and late display
  restoration. Timed-out actions are never replayed.
- The final package is rebuilt after the release metadata and audio tool-description update.
  Required checks are Debug build/quick tests, Release quick tests, documentation, MCPB and
  registry-entry generation, disposable installation/update/rollback/uninstall, and distribution
  validation. CI repeats packaging and installation before publishing the tagged release.
- The .NET 10 runtime pin remains **10.0.12**, verified against Microsoft's release metadata on
  2 October 2026. The package includes that runtime.

### Remaining coverage limits

- The live display reconnect fallback was not needed: every requested display applied live.
  Credential-dialog seats refuse reconnects that would need the password again. Failed, clamped,
  late and uncertain replies are covered with injected handlers and private pipes.
- Visible-viewer and focused-control pointer phases were not run; the hidden-viewer isolation
  phase passed. High-DPI parent monitors and games that reset their rendering need separate checks.
- Android software rendering, writable starts, signed-in web consoles and a real emulator outside
  the seat were not exercised in this run. Server-command and device-ownership refusals are covered
  by regression tests. The previously damaged Pixel 3a AVD was left untouched.
- GameInput service behavior and application accessibility vary. A successful Chrome input test
  does not establish compatibility with every game, secure desktop or custom UI. Steam games and
  DualShock 4 controllers were not retested in this patch.
- The optional MCPB bundle needs its separate
  [Claude Desktop validation](../packaging/mcpb/README.md#claude-desktop-test-release-gate) before
  public upload and an installable registry entry. The existing 0.11.0 metadata listing remains
  available. Local packaging checks do not substitute for that client test.
- Distribution remains unsigned. Checksums and GitHub build attestations do not provide an
  Authenticode signature. No clean-machine Windows compatibility certification, long-running
  soak test or comprehensive security audit is claimed.

### Live validation — 28-29 September 2026

The earlier 0.11.0 evidence, including Android Studio, seat-browser profile checks and diagnosis of
the damaged Pixel 3a image, is preserved in the
[0.11.0 validation record](https://github.com/skulitom/Anode/blob/v0.11.0/docs/RELEASE-READINESS.md#live-validation--28-29-september-2026).
The open issues recorded there are addressed by this patch.

Follow the [release process](../CONTRIBUTING.md#release-process). Anode remains desktop isolation
for trusted agents running as the user, not a security sandbox; the [security model](SECURITY.md)
and application/Windows limitations still apply.
