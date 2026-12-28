# Inspect and control the background desktop

Anode can enumerate windows, read accessible controls and text, and act on those
controls inside the verified child session. This works through the CLI and MCP
without a computer-use overlay on your main desktop.

> **Before you start:** hold a [desktop lease](MULTI-AGENT.md); each desktop command extends it.
> CLI examples need `ANODE_AGENT_ID` and `ANODE_LEASE_TOKEN`; MCP supplies both after `seat_lease`
> acquisition. Opt-in live scripts renew an existing lease but never acquire one, except
> `test-agent-calls.ps1`, which lets it end and takes a new one. Release after cleanup.

## A typical workflow

Start a seat with `anode start --hidden` and [acquire a lease](MULTI-AGENT.md#cli-workflow), then
use:

```powershell
anode windows --query notepad
anode inspect <windowId>
anode inspect <windowId> --html inspection.html
anode element <snapshotId> <elementId> set_value --value "Hello from Anode"
anode inspect <windowId>
```

Use the identifiers returned by the preceding command. `inspect` prints a compact
control tree with names, roles, text, states and available actions. `--json` returns
structured data. `--html` writes a standalone report with searchable controls and,
when capture is available, a screenshot with control bounds highlighted on hover.
`--image screen.png` also saves the screenshot. Reports are observations, not live
control panels: act through Anode using a fresh inspection.

The CLI reads the tree without capturing an image unless `--html` or `--image` is
requested. MCP `seat_observe` includes a screenshot by default; set
`includeScreenshot: false` for a smaller response or when capture is unavailable.
MCP returns a readable summary, structured control data and an image block when
available. Connecting Anode does not redirect other computer-use tools into the
seat: select the `seat_*` tools explicitly.

## Available actions

| Tool | What it does |
| --- | --- |
| `seat_windows` | Lists visible seat windows, including minimized ones; filters by title/process `query` or `pid`. Returns window IDs, process names, bounds and window state. |
| `seat_observe` | Reads one window's control tree, text and state, plus an optional seat screenshot. |
| `seat_window` | Requests `focus`, `raise`, `restore`, `maximize`, `minimize`, `close`, or `move`. Raise tries to change stacking without requesting focus; if Windows keeps it behind another window, it reports `raised: false` and `coveredBy` with that window's `windowId`; use `focus` to bring it forward with keyboard focus. An always-on-top window still over it is named in `topmostAbove`. Moving requires `x`, `y`, `width`, `height`. Focus stays inside the seat. |
| `seat_element` | Acts on an observed control using `snapshotId`, `elementId` and one of its offered actions. |

| Control action | Extra arguments | Typical control |
| --- | --- | --- |
| `invoke` | None | Button or menu item |
| `set_value` | `value`, including an empty string | Editable text field |
| `toggle` | None | Checkbox |
| `select` | None | List item or tab |
| `expand`, `collapse` | None | Tree item or menu |
| `scroll_into_view` | None | Offscreen list item |
| `scroll` | `direction`: up/down/left/right; optional `amount`: small/large | Scrollable container |
| `set_range` | Finite `number` | Slider or numeric control; inspect its `range` first |
| `focus` | None | Focusable control |

CLI equivalents use `anode window <windowId> <action>` or
`anode element <snapshotId> <elementId> <action>`, with extra arguments prefixed
by `--`, for example `--direction down --amount large` or `--number 50`.

Only use actions listed on that control. Read-only fields do not offer value
changes. Password controls omit their values and offer no element actions.
`set_value` reads the control back. If it still shows its old value 1.5 seconds
later, the action fails instead of reporting success: some controls accept the
change and ignore it. Chrome's drop-down lists (`<select>`) do, so expand the list
and select the option, or click it. A field that takes the text and clears itself,
such as a tag field, fails the same way although it took the text, so inspect
before you retry. A control that reformats the value succeeds, and its result's
`value` is what the control now reads.
Pressing a button in a standard Windows dialog brings the dialog to the front first. If it is still open half a
second after `invoke`, the result has `dialogOpen: true`: that is normal for a button such as Help, but if the
button should have closed it, the press may have had no effect. In 0.11.5 and earlier, `invoke` on Run in
Windows' "Open File - Security Warning" reports success without running anything: use `seat_window` with
`focus` on the dialog, wait two seconds, then click Run.
Successful action submission is not proof that an application completed its work;
inspect again to confirm the result, including possible modal dialogs.

## References, limits and timeouts

Window IDs expire after ten minutes; listing a window refreshes its reference.
Snapshots expire after 90 seconds and are consumed by one attempted element
action. Window actions and other input invalidate existing snapshots. A timed-out
action may already have happened: inspect again instead of replaying it.

Observations default to 200 controls, depth 8 and 6,000 text characters. MCP accepts
`maxElements` (1–500), `maxDepth` (0–20), `maxTextChars` (0–20,000), and
`includeOffscreen`. CLI uses `--max-elements`, `--max-depth`, `--max-text` and
`--offscreen`. The tree reports truncation and provider warnings. A control the app
lists more than once (the same UI Automation runtime ID), even inside itself as
Chrome appeared to while a drop-down list was open, appears once; `skippedRepeats`
says how many copies were skipped. Accessibility
work runs in a child-session process that is ended when a request takes longer than ten
seconds, so an unresponsive app provider does not hold the seat indefinitely. The error
names what ran out: the app's accessibility provider (observations only), the app's
action, the window list, the reading of what the seat can do (`seat_capabilities`), or Anode's own worker, which gets 30 seconds to start and ten
to take a request. A PC whose CPU is near its limit can cause each of them.

In a Chrome, Edge or Electron window the web page comes first, right below the window,
and the browser's own tabs, toolbars and bookmarks follow. `maxDepth` counts from the page
there, so the default reaches eight levels into it. Docked DevTools is a page too, and shares
the limits with the page it inspects. Chrome adds a page to its tree only once something asks,
so Anode gives a window with a missing or empty page up to two seconds to list it. Allow at
least 3,000 ms for `seat_wait` there, since a shorter wait can end before the window is read. A long page
can use all the limits up: the result is then `truncated`, and the address bar may be missing
from it. Raise `maxElements`, or press Ctrl+L with `seat_key` to reach the address bar.
In 0.11.5 and earlier the browser's own controls come first: observe such a window twice, with
`maxDepth` 16.

The screenshot covers the seat desktop, not just the selected window. Bounds and
click coordinates use the original screen dimensions, regardless of image scaling.
Window handles and UI Automation runtime references stay private to the host.

## Limits to expect

Applications decide how much accessibility information they expose. Native Windows
controls often expose useful text and actions; games and custom canvases may expose
only an outer window. Existing Anode screenshot, mouse and keyboard tools remain
available for those interfaces. This is not a browser DOM API, OCR service, or a
way to interact with UAC and secure sign-in screens.

If screen capture fails, `seat_observe` still returns available controls and an
explicit `screenshotError`. It never opens the parent viewer or captures your main
desktop as a fallback. Do not guess coordinates from a missing or stale image.
See [capture troubleshooting](TROUBLESHOOTING.md#hidden-viewer-capture-fails).

Anode shares your user profile and installed apps. Some applications reuse an
existing instance in another session. Steam games launched with `steam_launch` run in the seat
and use the Steam client on your desktop, which stays there; see [Launch a Steam game](USAGE.md#launch-a-steam-game-with-a-joystick)
and [Steam troubleshooting](TROUBLESHOOTING.md#a-steam-game-will-not-start-in-the-seat).
Virtual gamepads stay inside the seat only when HidHide is installed; otherwise they are visible
across Windows sessions. See [the virtual controller](SECURITY.md#the-virtual-controller).

## Verification

`anode selftest --quick` checks argument validation, reference expiry, no replay,
worker timeouts, presentation escaping and MCP discovery without accessing a
desktop. From a source checkout, run the opt-in integration test against an already
ready seat while holding a lease:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/test-desktop.ps1 -Anode .\dist\anode.exe
```

The test launches a disposable fixture inside the verified seat, exercises its
controls, checks password omission and the parent viewer's unchanged state, saves
a report under `artifacts/desktop-test/`, then closes only its fixture.
