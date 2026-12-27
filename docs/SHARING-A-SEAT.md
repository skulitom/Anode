# Sharing one seat between agent sessions

English · [简体中文](SHARING-A-SEAT.zh-CN.md)

Several agent sessions, test harnesses and terminals on one PC can all use Anode, but they share
**one seat**. A seat is a Windows child session, and "a system can only have one active and
connected child session at any given time"
([Microsoft](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)), so Anode
does not start a second one. Running two desktops at the same time takes a second machine or
virtual machine.

The sessions take turns through the desktop lease, and the lease already keeps a first-come line,
so you don't need a queue of your own. One rule comes first: **an agent ID is one agent.** Sessions
or runs that use the same ID share one lease and don't take turns, so give each one its own ID.
Over MCP, leave `ANODE_AGENT_ID` unset and Anode makes an ID for each session, unless you want a
restarted session to resume its lease; then give each independent agent its own value
([connecting agents](CONNECTING-AGENTS.md)). A value in the server entry `anode configure` writes is
shared by every session of that client.

This page covers the parts people building on Anode have asked about: waiting in line, what ends a
lease, what keeps the next session waiting, keeping a screenshot as a file, and the smallest
display a seat can have. The lease's full rules are in [multiple agents](MULTI-AGENT.md).

## Wait in line

Ask for the desktop before you start, and say how long you will wait:

```json
{"action": "acquire", "waitSeconds": 120}
```

That is a `seat_lease` call over MCP. In a terminal, with `ANODE_AGENT_ID` set,
`anode lease acquire --wait 120` does the same and prints the `leaseToken` that later commands need.

- **One call waits up to `waitSeconds`,** 0 to 300 seconds. Over MCP the default is 30. The CLI's
  default is 0, so without `--wait` a busy desktop makes the command print the reason and exit 1
  at once; over MCP, a wait that ends without the desktop returns `seat_busy`.
- **The line is first come, first served.** While anyone is waiting, the desktop goes only to the
  first agent in line.
- **A place lasts while you keep asking.** During a wait, the MCP server and the CLI ask again about
  once a second. A place is dropped 5 seconds after its agent last asked, so an agent that gave up
  or went away never gets the desktop. The last ask that keeps your place comes about a second
  before the call returns, so to wait longer than 300 seconds, call acquire again within about 4
  seconds of each call returning. A script can; an agent whose next tool call comes later goes to
  the back of the line.
- **Without a wait you don't join the line.** While another agent has the desktop, an MCP acquire
  with `waitSeconds: 0` and an MCP desktop tool both fail at once with `seat_busy` (the CLI prints
  the reason and exits 1), and the line stays as it was. Over MCP, desktop tools take the desktop
  for you only when nobody holds it and nobody else is waiting. The CLI never takes a lease by
  itself: run `anode lease acquire` first.
- **Your MCP client must wait as long as you do.** `anode configure` gives Claude Code and Codex a
  420-second tool timeout; Codex's own default is 60 seconds ([connecting agents](CONNECTING-AGENTS.md)).
  Keep `waitSeconds` below your client's timeout: a call the client stops waiting for, without
  cancelling it, can still be handed the desktop, which it then holds for up to `ttlSeconds` with
  nobody using it.
- **Anyone can see who has the desktop.** `seat_lease {"action":"status"}`, `seat_status` and
  `anode status` show the holder and the time left, and start nothing. Those two MCP tools and
  `anode status --json` also list who is waiting; `anode status` without `--json` gives their
  number. With an agent ID set, `anode lease status` shows the holder, the time left and the line
  too. Over MCP, the holder's desktop results also say when others are waiting; a CLI holder sees
  that only by asking for the status.

## What ends a lease

A lease lasts `ttlSeconds` (10 to 600; default 120) after the end of its holder's last desktop
action, such as input, a screenshot, looking at windows or controls, launching or closing a program,
starting a command job or changing the display. A desktop action still running keeps the lease,
even past that time. Starting a command job counts, but the job itself doesn't: reading its output
doesn't count, and a job that keeps running doesn't keep the lease, so renew it while you wait for
one. Status reads and
process lists don't count either. What else ends a lease depends on whether the agent has a stable
identity:

| | MCP without `ANODE_AGENT_ID` (Anode makes an ID for the session) | A stable ID: MCP with `ANODE_AGENT_ID`, and every CLI client |
| --- | --- | --- |
| Release (`seat_lease` `release`, `anode lease release`) | ends it | ends it |
| `ttlSeconds` pass with no desktop action | ends it | ends it |
| The MCP server's connection to its client closes (the client ends the session or exits) | ends it | keeps it, so a restarted session can resume |
| The MCP server's process is killed | ends it once the process is gone and any admitted action has finished | keeps it |
| A CLI command finishes or its connection closes | (not a CLI client) | keeps it |
| The seat stops (`seat_stop`, `anode kill`, Stop in the tray), or Anode quits (unless it was started with `--keep`) | ends it | ends it |

A blank `ANODE_AGENT_ID` counts as unset. An MCP server started as `anode --agent ID mcp` has a
stable identity too. No restarted session gets an ID Anode made, so Anode lets that lease go as
soon as the session is gone. The CLI always needs an agent ID, so a CLI lease ends only by release,
expiry or the seat stopping, which includes Anode quitting without `--keep`.

When a lease ends, Anode cleans up before the next agent gets the desktop: window and control
references stop working, held keys and buttons are let go, audio playback stops and virtual
controllers are unplugged ([details](MULTI-AGENT.md#disconnects-timeouts-and-cleanup)). If stopping
the audio or unplugging a controller fails, the desktop stays with the old owner until the cleanup
succeeds: meanwhile every lease and desktop request fails with that error, a wait ends at once
instead of keeping its place, and Anode's log says "lease cleanup failed; desktop transfer remains
blocked". A changed display goes back to the seat's startup display in the background, and the next
agent's first action waits for it (if that action's time runs out first, it fails with
`display_restoring`). If the restore fails, it is only logged, and the next agent gets the changed
display (`seat_status` shows `seat.screen` beside `startupDisplay`). Apps, windows,
command jobs and emulators the agent started keep running: close your own before you release.

## What keeps the next session waiting

A worked example, from a playtest harness that runs one test per session:

1. Each run sets `ANODE_AGENT_ID` to a new random value. Anode treats any `ANODE_AGENT_ID` as a
   stable identity, so it does not watch the session's process, and it does not release the lease
   when the session ends.
2. It asks for `ttlSeconds: 600`.
3. When a step after the acquire fails, the harness closes its session without releasing.

The lease then stays for 10 minutes after the last action. The next run waits 180 seconds, gives
up, and the test never runs. Nothing in Anode is stuck; the lease does what a stable identity asks
of it.

What avoids it:

- **Leave `ANODE_AGENT_ID` unset for an MCP session that won't be resumed.** Anode then makes an ID
  for the session (`seat_status` shows it), releases the lease when the session ends, and ends it
  if the server's process is killed. A new random `ANODE_AGENT_ID` each run gains nothing and turns
  both of those off.
- **With a stable ID, release in a `finally` block,** so a failed step still hands the desktop on. A
  harness that is itself the MCP client calls `seat_lease` with `{"action":"release"}` before it
  closes the session. One that runs an agent CLI, such as `claude -p` or `codex exec`, can release
  from the shell with the run's ID while the run still holds the lease: check `anode lease status`
  first, as the MCP-session sample below does; if the run is the holder, `anode lease acquire`
  returns its token for `anode lease release`.
- **A CLI harness always has an ID: give each run its own** if runs can overlap, as
  `ui-tests-$PID` does below (one PowerShell process per run), and release in `finally`. Two runs
  with one ID are one agent and don't take turns.
- **Keep `ttlSeconds` short,** such as the default 120, so a session that dies without releasing
  holds the desktop for minutes at most.
- **Release when you finish,** even when no one is waiting yet.

In a PowerShell harness:

```powershell
New-Item -ItemType Directory -Force evidence | Out-Null
$env:ANODE_AGENT_ID = "ui-tests-$PID"
$lease = anode lease acquire --ttl 120 --wait 300 | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'No desktop lease.' }
$env:ANODE_LEASE_TOKEN = $lease.leaseToken
try {
    anode run notepad.exe | Out-Host
    anode shot evidence\notepad.png | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Screenshot failed.' }
} finally {
    anode lease release --cancel-jobs | Out-Host
    Remove-Item Env:ANODE_LEASE_TOKEN
}
```

`--cancel-jobs` also cancels the command jobs started under this agent ID (`anode exec`,
`seat_exec`); leave it out to keep them running.

## Keep a screenshot as a file

To keep a picture, for example as a test record, pass `saveAs` (a new file name) to `seat_screenshot`: from
Anode 0.11.6 ([changelog](../CHANGELOG.md)) the picture is also saved in Anode's `screenshots` folder, and the
reply names the file and its SHA-256. In 0.11.5 and earlier `seat_screenshot` writes no file. The CLI saves one in
every version:

- `anode shot [file] [--width N] [--jpeg]` saves the seat's screen and prints the path and the
  picture's size. Without `--width` it is the seat's full size. Without a file name it writes
  `anode-<date>-<time>.png` (`.jpg` with `--jpeg`) in the current folder.
- `anode display <width>x<height> --shot <file>` changes the display and saves a full-size picture
  of the result. If the picture can't be taken, the change stands and the command still exits 0,
  so check that the file exists.
- Both need the lease, like any desktop command, and neither creates a folder: the file's folder
  must exist. Anode prints no hash; `Get-FileHash <file>` gives the file's SHA-256.

**From an MCP session.** A shell command can save a file under the MCP session's own lease, with
the session's agent ID: it is the `agentId` in `seat_status`'s result. While the session holds the
lease, `anode lease acquire` with that ID returns the session's token without extending the lease:

```powershell
$id = '<the agentId that seat_status returned>'
$state = anode --agent $id lease status | Out-String | ConvertFrom-Json
if ($state.ownerAgentId -ne $id) { throw 'This session does not hold the desktop.' }
$lease = anode --agent $id lease acquire | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'No lease token.' }
New-Item -ItemType Directory -Force evidence | Out-Null
anode --agent $id --lease $lease.leaseToken shot evidence\step-3.png | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Screenshot failed.' }
Get-FileHash evidence\step-3.png -Algorithm SHA256
```

The shell is the same agent as the session, not a second one. Leave the release to the session: a
release from the shell ends the session's lease too. One thing changes once the shell has run
`anode lease acquire` with that ID: until the session next acquires or renews, Anode no longer ends
the lease if the MCP server's process is killed (closing the session still releases it). Don't
put one shared `ANODE_AGENT_ID` in a client's settings to do this instead: every session of that
client uses the server entry `anode configure` writes, so they would all become one agent.

## The smallest seat display

`seat_display` (CLI: `anode display`) takes a width of 640 to 8192 pixels, which must be even, and a
height of 480 to 8192, so the smallest seat display is 640x480. A phone-sized 360x640 display in
physical pixels can't be set. The 640x480 floor is Anode's own, kept so that Windows' own interface
still fits; Remote Desktop's display-control channel goes down to 200 pixels a side.

What a web page or a DPI-unaware app lays out in is the effective size: the physical size divided
by the scale. If Windows applies the scale you ask for, a portrait display with a high scale gives a
phone-shaped effective size: 720x1280 at 200%, or 1080x1920 at 300%, is 360x640 effective. Anode has
not tested either. The result's `effectiveWidth` and `effectiveHeight` show the effective size
Windows applied. Windows can refuse a scale that leaves too little room; the call then fails
(`display_not_applied` over MCP; the CLI prints the reason and exits 1), and its result says what
the seat has now ([testing other displays](DISPLAYS.md)).

A display change lasts while your lease does. When the lease is released or expires, Anode puts the
seat back to its startup display before the next agent's first action (unless the restore fails;
see the cleanup above), so set your size again after each acquire. The startup display is what the
seat had when it started: 1280x720 at 100%, unless the command that started Anode asked for another
(`anode start --width N --height N --scale N`; with Anode already running, those options don't
apply).

## See also

- [Multiple agents](MULTI-AGENT.md): the lease's full rules, the protocol fields and job cleanup.
- [Connecting agents](CONNECTING-AGENTS.md): client settings, tool timeouts and `ANODE_AGENT_ID`.
- [Testing other displays](DISPLAYS.md): resolutions, scaling and what Windows applies.
