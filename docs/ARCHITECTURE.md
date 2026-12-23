# Architecture

## The problem

An agent needs somewhere to click that is not where you are clicking. On Windows, "somewhere" is
usually taken to mean a virtual display, and a virtual display does not solve it. A Windows session
has exactly one input queue, one foreground window, one focus, one cursor and one clipboard, no
matter how many monitors are attached to it. Two actors in one session interleave; they do not
coexist.

The unit of isolation on Windows is the **session**, not the display. Anode uses a child session.

## Child sessions in one paragraph

A child session is a loopback Remote Desktop session tied to the signed-in user's session,
[documented since Windows 8](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions).
It is created by hosting the Remote Desktop ActiveX control, setting the `ConnectToChildSession`
extended property, and connecting to `localhost`. Windows attempts to reuse the current user's
credentials; when delegation fails, **Sign in…** in the viewer or `--sign-in` allows a native credential prompt without
signing out the parent. Windows gives the child no lock screen or screen saver and terminates it when
the parent session terminates. Exactly one may be connected at a time. Because it is a real session,
it has its own everything: desktop, input queue, focus, window list, processes.

## Processes

Anode uses one executable for its runtime roles. The daemon launches the seat host
from its own executable path; upgrading the file does not replace already running processes.

| Role | Command | Session | Job |
| --- | --- | --- | --- |
| Daemon | `anode up` | yours | Own the seat's lifecycle, host the viewer, serve the control pipe |
| Seat host | `anode __seat-host` | the seat | Input, capture, launching, gamepad, process control |
| Desktop worker | `anode __desktop-worker` | the seat | Bounded window inspection and UI Automation on an MTA thread, one request at a time |
| Command worker | `anode __exec-worker` | the seat | One `seat_exec` job, inside a Windows job object |
| CLI | `anode <cmd>` | yours | Thin client of the control pipe |
| MCP server | `anode mcp` | yours | Thin client of the control pipe, speaking JSON-RPC on stdio |
| Elevated setup | `anode __apply-setup` | yours, elevated | The only code that changes machine state |

```
                          your session                              the seat
   ┌──────────────┐   ┌──────────────────────────────┐   ┌──────────────────────────┐
   │  anode mcp   │──▶│                              │   │  anode __seat-host       │
   ├──────────────┤   │   anode up  (daemon)         │   │                          │
   │  anode CLI   │──▶│                              │   │   SendInput              │
   └──────────────┘   │   ┌────────────────────────┐ │   │   CopyFromScreen         │
    \\.\pipe\         │   │ SeatWindow             │ │   │   Process.Start          │
    anode-control     │   │  ┌──────────────────┐  │ │   │   ViGEm gamepad          │
                      │   │  │ RDP ActiveX      │──┼─┼──▶│   (all session-local)    │
                      │   │  │ ConnectToChild.. │  │ │   │                          │
                      │   │  └──────────────────┘  │ │   └────────────┬─────────────┘
                      │   │  [Stop seat] [Control] │ │                │
                      │   └────────────────────────┘ │   \\.\pipe\anode-seat
                      │              │               │◀───────────────┘
                      └──────────────┼───────────────┘
                                     │ WTSLogoffSession
                                     ▼
                              the whole seat, gone
```

The desktop runs only on Windows. A second project, `src/Anode.Mcp`, builds a stdio host for
directories that list tools on Linux. It shares the Windows host's MCP session, tool definitions
and prompts. Where the Windows host validates tool arguments, the Linux host answers every
well-formed call to a known tool with "Anode needs Windows 10 or 11", before any tool can run.

## Bring-up sequence

1. **Preconditions.** `anode up` refuses to start if Remote Desktop is off, child sessions are off,
   or the edition is Home, or the actual loopback RDP listener is unavailable. It prints diagnostic guidance.
2. **Viewer connects.** `RdpViewer.ConnectToChildSession` sets `Server = localhost`,
   `ConnectToChildSession = true`, CredSSP on, redirection of clipboard, drives, printers, ports and
   smart cards all **off** by default, then calls `Connect()`.
3. **Windows signs the seat in.** The control raises `OnConnecting`, `OnConnected`, `OnLoginComplete`.
4. **Session id appears.** `WTSGetChildSessionId` starts returning a real id a moment after connect,
   so the daemon polls it for up to 60 seconds.
5. **Seat host is placed.** `SeatLauncher` registers a hidden, temporary Task Scheduler task running
   as the current user with an interactive token, calls `RunEx(null, TASK_RUN_USE_SESSION_ID, id, null)`,
   and deletes the task. This is the documented way for a process in one session to start a process in
   another, and it needs no elevation because it is the same user.
6. **Handshake.** The seat host serves `\\.\pipe\anode-seat`; the daemon connects, retrying for 90
   seconds because a fresh session has to start Explorer first, then sends `ping`.
7. **Ready.** State goes to `ready` and the control pipe starts forwarding.

## Where the isolation actually comes from

Not from a policy or a sandbox. From *which process runs where*.

`SendInput` posts to the input queue of the calling process's session. Screen capture reads the
calling process's desktop. `Process.Start` creates a child in the calling process's session. Every
one of those calls lives in the seat host, and the seat host runs inside the child session. There is
no cross-session injection primitive anywhere in Anode, so there is nothing to get wrong at runtime.

The parent daemon resolves `WTSGetChildSessionId`, which is relative to its calling session.
The seat host and desktop workers request that identity over the control pipe and refuse
desktop access unless it matches their own session and differs from the parent's. An answer is final; a daemon
too busy to give one is asked again, for up to a minute by a seat host and 25 seconds by a desktop worker. A
mutex in the seat's session lets one seat host per channel ask and serve at a time. If the Task Scheduler hand-off ever misfired, the worst
case is a process that refuses to start, not one that types onto your screen.

The daemon, in your session, holds no input primitives at all. It can start a seat, forward a
request and kill a seat.

## Stopping

One path, four triggers: the toolbar button, the tray menu, `Ctrl+Alt+Shift+K`, and `anode kill`
(or the `seat_stop` MCP tool).

```
StopSeatAsync
  ├─ tell the seat host to shut down     (1.5 s budget, best effort)
  ├─ WTSLogoffSession(child session)     (force-terminates everything in the seat)
  │    └─ on failure: kill every process with that session id, by hand
  ├─ disconnect the viewer
  └─ report what was stopped
```

The short budget on the first step is deliberate. The reason someone is pressing stop is often that
something in the seat is wedged, and waiting politely on a wedged process defeats the purpose.

Closing the viewer window does **not** stop the seat; it hides to the tray. The seat is a thing you
end on purpose.

## Transport

Multiple clients share the seat through an exclusive desktop lease. The seat host validates
the agent and token before queueing and again immediately before desktop dispatch. Expiry cannot
transfer control while an admitted action is still running. Release/expiry invalidate references,
clear held input/controllers and restore the startup display. Lease management and owned job reads use independent daemon-to-host
connections so they do not wait behind long desktop actions. Stop keeps its separate lifecycle path.
See [multiple agents](MULTI-AGENT.md) for recovery, cleanup and the trust model.

Newline-delimited JSON over named pipes, request then response, on one connection. Two hops:
CLI or MCP to daemon over `anode-control`, daemon to seat host over `anode-seat`. A development
channel appends its name to both, and holds its own daemon mutex and state folder; every channel's
daemon also holds one shared seat mutex in its session, because Windows allows one connected child session per system (see
[a separate dev Anode](DEVELOPMENT-TESTING.md#a-separate-dev-anode)). Named pipes are
machine-global. Clients and servers use `PipeOptions.CurrentUserOnly`, restricting
connections to the same Windows identity and elevation level. Deadlines include
queue time; timed-out requests close their connection and are never replayed.

The daemon handles the handful of operations it owns (`ping`, `status`, `seat.identity`, `doctor`,
`seat.start`, `seat.stop` and its alias `kill`, `seat.show`, `seat.hide`, `seat.control`, `seat.display`,
`quit`, and `lease`, which starts the seat for an acquisition before forwarding it) and **forwards everything
else** to the seat host unchanged. Adding a capability to the seat therefore needs no daemon change,
and the CLI and MCP server never diverge because there is only one implementation. Full operation
list in [PROTOCOL.md](PROTOCOL.md).

## Design decisions worth defending

**The display changes where it comes from.** Windows gives a Remote Desktop session the display its
client asks for; programs inside the session cannot change it. So a display change, which
an agent requests of the seat host under its lease, goes to the daemon: its Remote Desktop control
asks for the new size and scaling live through the display-control channel, or reconnects at them,
which keeps the session. The seat host measures its own screen before calling the change done,
because Windows applies it asynchronously and may choose otherwise. The seat host and its workers are
per-monitor DPI aware, so screenshots, input and control bounds share one space of physical pixels at
every scaling. See [Test other displays](DISPLAYS.md).

Audio playback and WASAPI loopback capture also run in the verified seat host. They explicitly
select the session's Remote Audio render endpoint and refuse physical endpoints; physical
loopback can include other sessions' sound. Playback uses a fixed endpoint with no device
fallback and ends with the desktop lease. RDP audio remains opt-in (`--audio`) and redirects
sound to the user's speakers; microphone redirection is explicitly disabled. See [Audio](AUDIO.md).

**One executable for runtime roles.** The seat host is launched by path from the daemon. If they were
separate binaries, a partial upgrade would pair a new daemon with an old host across a pipe protocol.

**The viewer does not own the seat.** An agent should be able to work whether or not anyone is
watching, and a person should be able to close a window without destroying an agent's work. So the
window hides, and only an explicit stop ends the seat.

**View-only by default.** The seat is isolated from you by construction; the viewer is the one place
that isolation could leak, because it is a window on your desktop that forwards input. It starts
refusing your input (`EnableWindow(false)` on the control, which blocks input while the picture keeps
painting) and you opt in with **Take control**.

**The viewer may not move your pointer.** Disabling the control stops input going *to* the seat, not
pointer moves coming *from* it. When a program in the seat calls `SetCursorPos`, the RDP server sends
a pointer-position update and `mstscax.dll` applies it with `SetCursorPos` on your desktop whenever
your pointer is over the control's rectangle, whether the control is disabled, unfocused or hidden.
The control has no setting for this, so `Daemon/PointerGuard.cs` replaces that one entry in
`mstscax.dll`'s import table, in the daemon process only, with a gate. The gate is evaluated on each
call and forwards only while the viewer is visible, in the foreground and control is taken, which is
how any Remote Desktop client behaves; otherwise it returns success without moving anything. All six
call sites in the module go through that single import slot. Delay-load tables are walked as well and
slots are matched by name and by resolved address, so API-set redirection cannot hide the import.
`status.pointerGuard` reports whether the patch is installed and how many moves it suppressed or
forwarded. Every connection and reconnection requires a successfully installed guard. If a future
`mstscax.dll` stops importing `SetCursorPos` or a patch write fails, startup reports an error before
calling Connect. Partial installation never reports `installed: true`.

**No-activate on first show.** A seat coming up must not steal the keystroke you are in the middle of
typing. The window is created with `WS_EX_NOACTIVATE`, which is cleared once connected so that later
clicks behave normally.

**Redirection off by default.** Clipboard, drives, printers, ports and smart cards are all off. A seat
that cannot read your clipboard is a seat an agent cannot accidentally exfiltrate it from. `--clipboard`
turns sharing on when you want it.

**Late-bound COM, hand-written interfaces.** Extended settings, credential prompt settings and
the RDP event interface are declared by hand; other properties use `IDispatch`. That keeps the build free of
`tlbimp` and a Visual Studio dependency, and lets settings that differ between Windows builds fail
softly instead of failing the connection.

**A disposable accessibility worker.** Window and UI Automation operations run in a
child-session worker process, one at a time, because a call stuck in an app can't be
cancelled, only ended with its process. The worker is kept between requests: starting
one took about 0.1 seconds on a fast PC and several times that on a busy one, before any
work. The host ends it when a request runs out of time, its caller gives up or a reply is
out of turn, after 200 requests or two idle minutes, and when the display changes, and starts
another for the next request; it never sends a request twice. A Windows job object ends the
worker with the host. Starting a worker (30 seconds), its taking the request (ten) and the
work (ten) have limits of their own, so a busy PC isn't reported as an app that doesn't
answer. Window actions, which join the foreground thread's input queue, get a worker of
their own, so none of that is left for a later request; pressing a Win32 button joins it on
a thread that then ends, or that ends with its worker when an app holds it up. The host retains
bounded, expiring references; actions verify the window and control identities
again. Input and inspection serialize through one host gate, while status and Stop
remain independent. MCP returns readable summaries, structured data and optional
images. The CLI can also produce a standalone HTML report. See [Desktop tools](DESKTOP-TOOLS.md).

**Single-instance apps get a seat of their own.** Browsers lock their profile folder, and Android
Studio hands a second start on the same settings to the instance already running, in whichever session
that is. Started in the seat on the user's own profile, they fail or act on the user's desktop. So the
seat has its own: a persistent browser profile and an Android Studio profile under LOCALAPPDATA, and
`run` refuses the usual ones. Emulators start their AVD read-only for the same reason, and every
Android action checks that its emulator's process runs in the seat, because adb's server is shared.

**Steam stays where it runs.** Steam keeps one client per Windows user, and a client started in the
seat takes over from the one on the desktop. A game, however, needs only to find its client, which
it does through two named objects that Windows keeps per session. The seat host links a name of its
own in the seat's namespace to the desktop client's objects and starts the game with that name in
`steam_master_ipc_name_override`; everything after the handshake already crosses sessions. So a
Steam launch starts the game, never a client, and the user keeps Steam. See `Core/Steam`.
