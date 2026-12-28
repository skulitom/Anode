using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using Anode.Core.Bridge;
using Anode.Core.Desktop;
using Anode.Mcp;

namespace Anode.Cli;

internal static class DesktopChecks
{
    private static void Require(bool test, string message) { if (!test) throw new InvalidOperationException(message); }
    private static void Rejected(Action action)
    {
        try { action(); } catch (InvalidOperationException) { return; } catch (ArgumentException) { return; }
        throw new InvalidOperationException("A stale or unknown reference was accepted.");
    }

    public static string References()
    {
        DateTime now = DateTime.UtcNow;
        var references = new DesktopReferences(() => now);
        var first = new WindowTarget(100, 50, 123);
        var reused = new WindowTarget(100, 51, 456);
        string one = references.RememberWindow(first), two = references.RememberWindow(reused);
        Require(one != two && references.Window(one) == first && references.Window(two) == reused, "Reused window handles shared an identity.");
        var elements = new JsonArray(new JsonObject { ["id"] = "e0", ["name"] = "Save" });
        string snapshot = references.RememberObservation(first, elements);
        Require(references.TakeElement(snapshot, "e0").Window == first, "Observation lost its window identity.");
        Rejected(() => references.TakeElement(snapshot, "e0"));
        snapshot = references.RememberObservation(first, elements);
        Rejected(() => references.TakeElement(snapshot, "e1"));
        Rejected(() => references.TakeElement(snapshot, "e0"));
        snapshot = references.RememberObservation(first, elements);
        now = now.AddSeconds(91);
        Rejected(() => references.TakeElement(snapshot, "e0"));
        now = now.AddMinutes(11);
        Rejected(() => references.Window(one));
        Require(Tools.ValidateArguments("seat_observe", new JsonObject { ["windowId"] = one, ["maxElements"] = 10000 }) is not null, "Unbounded inspection was accepted.");
        Require(Tools.ValidateArguments("seat_window", new JsonObject { ["windowId"] = one, ["action"] = "move" }) is not null, "Incomplete window move was accepted.");
        Require(Tools.ValidateArguments("seat_element", new JsonObject { ["snapshotId"] = "s", ["elementId"] = "e0", ["action"] = "invoke", ["value"] = "bad" }) is not null, "Irrelevant action arguments were accepted.");
        Require(Tools.ValidateArguments("seat_element", new JsonObject { ["snapshotId"] = "s", ["elementId"] = "e0", ["action"] = "set_value", ["value"] = "" }) is null, "Clearing a value was rejected.");
        return "window reuse, expired/consumed references, observation limits and action arguments checked without desktop access";
    }

    public static async Task<string> Dispatch()
    {
        int actions = 0, workers = 0;
        var desktop = new DesktopTools((request, _) =>
        {
            workers++;
            return request.Str("op") switch
            {
                "windows" => Task.FromResult(new JsonObject { ["windows"] = new JsonArray(new JsonObject
                    { ["target"] = new WindowTarget(100, 50, 123).ToJson(), ["pid"] = 50, ["process"] = "fixture", ["title"] = "Fixture" }) }),
                "observe" => Task.FromResult(new JsonObject { ["elements"] = new JsonArray(new JsonObject
                    { ["id"] = "e0", ["name"] = "Save", ["path"] = new JsonArray(0), ["runtimeId"] = new JsonArray(1, 2), ["processId"] = 50 }) }),
                "element" => FailedAction(),
                _ => throw new InvalidOperationException("Unexpected worker call")
            };
            Task<JsonObject> FailedAction() { actions++; throw new TimeoutException("Action outcome unknown"); }
        });
        var invalid = await desktop.HandleAsync("desktop.observe", new JsonObject { ["windowId"] = "unknown", ["maxDepth"] = -1 });
        Require(invalid.Bool("ok") == false && workers == 0, "Invalid inspection started a worker.");
        var windows = (await desktop.HandleAsync("desktop.windows", new())).Obj("result")!["windows"]!.AsArray();
        string id = windows[0]!["windowId"]!.GetValue<string>();
        Require(windows[0]!["target"] is null, "Private HWND metadata escaped into the public result.");
        var observation = (await desktop.HandleAsync("desktop.observe", new() { ["windowId"] = id, ["includeScreenshot"] = false })).Obj("result")!;
        Require(observation["elements"]![0]!["path"] is null && observation["elements"]![0]!["runtimeId"] is null, "Private UIA references escaped into the public result.");
        var action = new JsonObject { ["snapshotId"] = observation.Str("snapshotId"), ["elementId"] = "e0", ["action"] = "invoke" };
        try { await desktop.HandleAsync("desktop.element", action); } catch (TimeoutException) { }
        try { await desktop.HandleAsync("desktop.element", action); } catch (InvalidOperationException) { }
        Require(actions == 1, "Timed-out input was replayed.");
        return "validation precedes workers, private references stay private, timed-out actions consume their observation";
    }

    public static string RaiseCoverage()
    {
        var target = new Rectangle(10, 10, 100, 100);
        var cover = new WindowAccess.ZOrderEntry(true, false, false, false, false, false, new Rectangle(20, 20, 100, 100));
        Require(WindowAccess.FirstCovering(target, false, [cover]) == 0, "An overlapping normal window was not reported.");
        var skipped = new List<WindowAccess.ZOrderEntry>
        {
            cover with { Visible = false }, cover with { Cloaked = true }, cover with { Minimized = true },
            cover with { OwnedByTarget = true }, cover with { ClickThrough = true },
            cover with { Frame = new Rectangle(200, 10, 100, 100) },
            cover with { Frame = new Rectangle(110, 10, 100, 100) }
        };
        Require(WindowAccess.FirstCovering(target, false, skipped) is null, "An excluded window or shared edge counted as coverage.");
        skipped.Add(cover);
        Require(WindowAccess.FirstCovering(target, false, skipped) == 7, "Skipped windows stopped the z-order walk.");
        skipped.Add(cover);
        Require(WindowAccess.FirstCovering(target, false, skipped) == 7, "The nearest covering window did not win.");
        Require(WindowAccess.FirstCovering(target, false, [cover with { Topmost = true }]) is null,
            "A normal raise was expected to pass the topmost band.");
        Require(WindowAccess.FirstCovering(target, true, [cover with { Topmost = true }]) == 0
            && WindowAccess.FirstCovering(target, true, [cover]) == 0, "A window above a topmost target was skipped.");
        // An always-on-top window no raise can pass is reported apart, so raised: true never hides it.
        var onTop = cover with { Topmost = true };
        Require(WindowAccess.FirstTopmostCovering(target, false, [onTop, cover]) == 0
            && WindowAccess.FirstCovering(target, false, [onTop, cover]) == 1, "An always-on-top cover was mixed up with a normal one.");
        Require(WindowAccess.FirstTopmostCovering(target, false, [cover, onTop with { Cloaked = true }, onTop with { Frame = new Rectangle(110, 10, 100, 100) }]) is null,
            "A normal, cloaked or edge-sharing window counted as an always-on-top cover.");
        Require(WindowAccess.FirstTopmostCovering(target, true, [onTop]) is null, "A topmost target reported a separate always-on-top cover.");
        Require(WindowAccess.FirstCovering(new Rectangle(10, 10, 0, 100), false, [cover]) is null
            && WindowAccess.FirstCovering(new Rectangle(10, 10, 100, 0), false, [cover]) is null
            && WindowAccess.FirstCovering(target, false, []) is null, "An empty frame or z-order reported coverage.");
        return "nearest overlapping window, visibility, cloaking, owners, overlays, stacking bands, always-on-top covers and frame edges checked without windows";
    }

    public static async Task<string> RaiseReply()
    {
        var target = new WindowTarget(100, 50, 123);
        var covering = new WindowTarget(200, 60, 456);
        var overlay = new WindowTarget(300, 70, 789);
        const string note = "Windows kept this window behind Fixture. Use action \"focus\" to bring it forward.";
        var plain = new JsonObject { ["requested"] = "raise", ["raised"] = true, ["note"] = "Raised; inspect again." };
        int actions = 0;
        var desktop = new DesktopTools((request, _) =>
        {
            if (request.Str("op") == "windows")
                return Task.FromResult(new JsonObject { ["windows"] = new JsonArray(new JsonObject { ["target"] = target.ToJson() }) });
            Require(request.Str("op") == "window", "Unexpected worker operation.");
            actions++;
            Require(WindowTarget.FromJson(request.Obj("target")!) == (actions == 2 ? covering : target),
                "The covering window ID did not resolve to its private target.");
            if (actions == 3)
                return Task.FromResult(new JsonObject
                {
                    ["requested"] = "raise", ["raised"] = true, ["note"] = "Raised, but an always-on-top window overlaps it.",
                    ["topmostAbove"] = new JsonObject { ["target"] = overlay.ToJson(), ["title"] = "Overlay", ["process"] = "overlay" }
                });
            return Task.FromResult(actions == 1 ? new JsonObject
            {
                ["requested"] = "raise", ["raised"] = false, ["note"] = note,
                ["coveredBy"] = new JsonObject
                {
                    ["target"] = covering.ToJson(), ["title"] = "Fixture", ["process"] = "fixture",
                    ["className"] = "X", ["foreground"] = true
                }
            } : (JsonObject)plain.DeepClone());
        });
        var windows = (await desktop.HandleAsync("desktop.windows", new())).Obj("result")!["windows"]!.AsArray();
        string id = windows[0]!["windowId"]!.GetValue<string>();
        var reply = (await desktop.HandleAsync("desktop.window", new() { ["windowId"] = id, ["action"] = "raise" })).Obj("result")!;
        var coveredBy = reply.Obj("coveredBy")!;
        string coveringId = coveredBy.Str("windowId") ?? throw new InvalidOperationException("Covering window has no public ID.");
        Require(!coveredBy.ContainsKey("target") && coveringId != id, "The covering window leaked or reused the wrong reference.");
        Require(reply.Str("requested") == "raise" && reply.Bool("raised") == false && reply.Str("summary") == note
            && reply.Str("note") == note, "The raise outcome or summary note was lost.");
        Require(coveredBy.Str("title") == "Fixture" && coveredBy.Str("process") == "fixture"
            && coveredBy.Str("className") == "X" && coveredBy.Bool("foreground") == true, "Covering window details were lost.");
        var uncovered = (await desktop.HandleAsync("desktop.window", new() { ["windowId"] = coveringId, ["action"] = "raise" })).Obj("result")!;
        Require(actions == 2 && uncovered.Str("summary") == plain.Str("note"), "The covering window ID or plain summary was not dispatched.");
        uncovered.Remove("summary");
        Require(JsonNode.DeepEquals(uncovered, plain), "A raise reply without coveredBy changed.");
        var under = (await desktop.HandleAsync("desktop.window", new() { ["windowId"] = id, ["action"] = "raise" })).Obj("result")!;
        var topmostAbove = under.Obj("topmostAbove")!;
        Require(actions == 3 && under.Bool("raised") == true && !topmostAbove.ContainsKey("target")
            && topmostAbove.Str("windowId") is { } overlayId && overlayId != id && overlayId != coveringId && topmostAbove.Str("title") == "Overlay",
            "An always-on-top cover leaked its private reference or lost its window ID.");
        return "covering and always-on-top targets become reusable public window IDs, details and summary notes survive, uncovered replies stay unchanged";
    }

    public static string Presentation()
    {
        var parsed = DesktopWorker.ParseResult(JsonLine.Parse("{\"ok\":true,\"result\":{\"windows\":[]}}")!);
        Require(JsonLine.Ok(parsed).Obj("result") is not null, "Worker result could not be wrapped in the seat response.");
        var result = new JsonObject
        {
            ["window"] = new JsonObject { ["title"] = "<script>alert('title')</script>" },
            ["elements"] = new JsonArray(new JsonObject { ["id"] = "e0", ["role"] = "Edit", ["name"] = "<img onerror=bad>", ["text"] = "</script><script>bad()</script>", ["actions"] = new JsonArray("set_value") })
        };
        string html = DesktopPresentation.Html(result);
        Require(!html.Contains("<img onerror=bad>") && !html.Contains("<script>bad()") && html.Contains("&lt;img"), "Report failed to escape untrusted app text.");
        result["window"]!["title"] = "Unsafe\u001b[2J title";
        result["elements"]![0]!["toggleState"] = "On";
        result["elements"]![0]!["automationId"] = "Name" + (char)27 + "Box";
        result["elements"]![0]!["bounds"] = new JsonObject { ["x"] = -5, ["y"] = 20, ["width"] = 300, ["height"] = 24 };
        result["screenshot"] = new JsonObject { ["width"] = 640, ["height"] = 360, ["sourceWidth"] = 1920, ["sourceHeight"] = 1080 };
        string summary = DesktopPresentation.Summary(result);
        Require(!summary.Contains('\u001b') && summary.Contains("toggle: On"), "Summary lost control state or exposed terminal escape codes.");
        // Clients that receive only text still need wait selectors, pixel fallback and the capture scale.
        Require(summary.Contains("#Name Box @-5,20,300,24") && summary.Contains("Screenshot 640x360 (captured at 1920x1080)"),
            "Summary lost automation IDs, bounds or capture geometry.");
        return "HTML report escapes untrusted app text; text summary keeps automation IDs, bounds and capture geometry";
    }

    /// <summary>A hidden window, never shown, that answers UI Automation with its own provider.</summary>
    private abstract class HiddenWindow : NativeWindow, IRawElementProviderSimple
    {
        private const int WmGetObject = 0x003D, UiaRootObjectId = -25;
        public const int Quit = 0x8002; // WM_APP + 2

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmGetObject && (int)(long)m.LParam == UiaRootObjectId)
            {
                m.Result = AutomationInteropProvider.ReturnRawElementProvider(Handle, m.WParam, m.LParam, this);
                return;
            }
            if (m.Msg == Quit) { Application.ExitThread(); return; }
            base.WndProc(ref m);
        }

        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider;
        public abstract object? GetPatternProvider(int patternId);
        public abstract object? GetPropertyValue(int propertyId);
        public IRawElementProviderSimple HostRawElementProvider => AutomationInteropProvider.HostProviderFromHandle(Handle);
    }

    /// <summary>A control that says it is an AppBar (UIA control type 50040), as File Explorer's command bar does.</summary>
    private sealed class AppBarWindow : HiddenWindow
    {
        private const int AppBarControlTypeId = 50040;
        public override object? GetPatternProvider(int patternId) => null;
        public override object? GetPropertyValue(int propertyId) =>
            propertyId == AutomationElement.ControlTypeProperty.Id ? AppBarControlTypeId
            : propertyId == AutomationElement.NameProperty.Id ? "Command bar" : null;
    }

    /// <summary>
    /// A drop-down list, or a text field, that takes set_value the way it is told to: applies it, ignores it as Chrome's
    /// &lt;select&gt; does, applies it a moment later as Chrome's text fields do, reformats it, or goes away.
    /// </summary>
    private sealed class ValueWindow : HiddenWindow, IValueProvider
    {
        private volatile string _mode = "apply", _value = "Free";
        private volatile bool _sent, _field;
        public void Use(string mode, bool field = false) { _mode = mode; _field = field; _value = "Free"; _sent = false; }
        public override object? GetPatternProvider(int patternId) => patternId == ValuePattern.Pattern.Id ? this : null;
        public override object? GetPropertyValue(int propertyId) =>
            propertyId == AutomationElement.ControlTypeProperty.Id ? (_field ? ControlType.Edit.Id : ControlType.ComboBox.Id)
            : propertyId == AutomationElement.NameProperty.Id ? "Plan" : null;
        public bool IsReadOnly => false;
        public string Value => _mode == "vanish" && _sent ? throw new ElementNotAvailableException() : _value;
        public void SetValue(string value)
        {
            _sent = true;
            switch (_mode)
            {
                case "ignore": break;
                case "late": _ = Task.Delay(300).ContinueWith(_ => _value = value, TaskScheduler.Default); break;
                case "reformat": _value = value.ToUpperInvariant(); break;
                default: _value = value; break;
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Runs a check against a hidden window of this process on its own STA thread. The window is this process's, so it
    /// passes the seat's session checks; the check runs off that thread, since UI Automation must not run on an STA
    /// thread, as in the seat's worker.
    /// </summary>
    private static string Hosted(HiddenWindow window, string caption, Func<WindowTarget, string> check)
    {
        using var created = new ManualResetEventSlim();
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try { window.CreateHandle(new CreateParams { Caption = caption, Style = unchecked((int)0x80000000) }); } // WS_POPUP, never visible
            catch (Exception ex) { failed = ex; created.Set(); return; }
            created.Set();
            Application.Run();
            window.DestroyHandle();
        }) { IsBackground = true, Name = caption };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Require(created.Wait(5000) && failed is null, "the check's hidden window was not created: " + failed?.Message);
        try
        {
            var target = WindowAccess.Identify(window.Handle);
            return Task.Run(() => check(target)).WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
        }
        finally
        {
            PostMessage(window.Handle, HiddenWindow.Quit, IntPtr.Zero, IntPtr.Zero);
            thread.Join(5000);
        }
    }

    private static JsonObject Root(JsonObject observation) => observation["elements"]?.AsArray().FirstOrDefault()?.AsObject()
        ?? throw new InvalidOperationException("the observation has no elements: " + observation.ToJsonString());

    public static string UnknownControlTypes()
    {
        Require(AccessibilityReader.Role(ControlType.Button) == "Button", "a known control type lost its name");
        return Hosted(new AppBarWindow(), "Anode unknown control type check", target =>
        {
            var root = Root(AccessibilityReader.Observe(target, new JsonObject { ["maxDepth"] = 1 }));
            string expected = AccessibilityReader.Role(ControlType.LookupById(50040));
            Require(root.Str("role") == expected && root.Str("name") == "Command bar",
                $"an AppBar control was described as {root.Str("role")} \"{root.Str("name")}\", not {expected} \"Command bar\"");
            // Acting on it compares the role again; an action it doesn't offer must be refused after that comparison.
            try
            {
                AccessibilityReader.Act(target, root, new JsonObject { ["action"] = "invoke" });
                throw new InvalidOperationException("an action the control does not offer was performed");
            }
            catch (InvalidOperationException error) when (error.Message.Contains("not offered", StringComparison.Ordinal)) { }
            return $"a control type .NET's client can't name (AppBar, as in File Explorer) is observed as {expected}, and actions on it reach their checks";
        });
    }

    public static string IgnoredValues()
    {
        var window = new ValueWindow();
        return Hosted(window, "Anode set_value check", target =>
        {
            var list = Root(AccessibilityReader.Observe(target, new JsonObject { ["maxDepth"] = 0 }));
            Require(list["actions"]!.AsArray().Any(action => action?.GetValue<string>() == "set_value"), "the list does not offer set_value");
            JsonObject Set(string mode, JsonObject? control = null, int? settleMs = null)
            {
                window.Use(mode, field: control is not null);
                var request = new JsonObject { ["action"] = "set_value", ["value"] = "Team" };
                // Without a time, the call takes Act's own default, as the seat's worker does.
                return settleMs is int shorter ? AccessibilityReader.Act(target, control ?? list, request, shorter)
                    : AccessibilityReader.Act(target, control ?? list, request);
            }
            foreach (string mode in new[] { "apply", "late" })
            {
                var done = Set(mode);
                Require(done.Str("performed") == "set_value" && done["value"] is null && window.Value == "Team",
                    $"a value the control {(mode == "late" ? "applied a moment later" : "applied")} was reported as {done.ToJsonString()}");
            }
            var reformatted = Set("reformat");
            Require(reformatted.Str("performed") == "set_value" && reformatted.Str("value") == "TEAM"
                && DesktopPresentation.Summary(reformatted).EndsWith("It now reads: \"TEAM\"", StringComparison.Ordinal),
                "a value the control reformatted was not reported as it now reads: " + reformatted.ToJsonString());
            var watch = Stopwatch.StartNew();
            try
            {
                var ignored = Set("ignore");
                throw new InvalidOperationException("a value the control ignored was reported as " + ignored.ToJsonString());
            }
            catch (InvalidOperationException error) when (error.Message.Contains("still showed its old value", StringComparison.Ordinal))
            {
                // Errors are logged, so the message must not quote the control's text; a list gets the way to choose.
                Require(!error.Message.Contains("Free", StringComparison.Ordinal) && error.Message.Contains("expand the list", StringComparison.Ordinal),
                    "the failure quoted the control's text or left out the drop-down advice: " + error.Message);
            }
            Require(watch.ElapsedMilliseconds >= AccessibilityReader.SetValueSettleMs - 100,
                "an ignored value was refused before the control had time to apply it");
            // The value went out before the control went away, so that must not read as "nothing happened".
            var unread = Set("vanish");
            Require(unread.Str("performed") == "set_value" && unread.Str("note")!.Contains("could not be read back", StringComparison.Ordinal),
                "a control that went away after set_value was reported as " + unread.ToJsonString());
            window.Use("ignore", field: true);
            var field = Root(AccessibilityReader.Observe(target, new JsonObject { ["maxDepth"] = 0 }));
            try
            {
                // A short wait keeps this quick; the list above waited the shipped time.
                var ignored = Set("ignore", field, settleMs: 100);
                throw new InvalidOperationException("a value the text field ignored was reported as " + ignored.ToJsonString());
            }
            catch (InvalidOperationException error) when (error.Message.Contains("still showed its old value", StringComparison.Ordinal))
            {
                Require(!error.Message.Contains("expand the list", StringComparison.Ordinal) && error.Message.Contains("100 ms later", StringComparison.Ordinal),
                    "a text field was told to expand a list, or the failure did not say how long it waited: " + error.Message);
            }
            return "set_value reads the control back: an ignored value (as Chrome's <select>) fails instead of reporting performed; applied, late and reformatted values pass";
        });
    }

    /// <summary>
    /// A window whose tree repeats controls. The window lists A and D; A lists B and C; C lists A, its own parent, so
    /// its children are A and D again (a loop, as Chrome's window appeared below itself while a &lt;select&gt; list
    /// was open); D lists a second provider with B's runtime ID, then E, which says E is its own next sibling.
    /// </summary>
    private sealed class LoopWindow : HiddenWindow, IRawElementProviderFragmentRoot
    {
        public readonly LoopNode A, B, C, D, B2, E;
        public LoopWindow()
        {
            A = new(this, 1, "A"); B = new(this, 2, "B"); C = new(this, 3, "C"); D = new(this, 4, "D");
            B2 = new(this, 2, "B"); E = new(this, 5, "E");
            (A.Parent, A.Next, A.FirstChild, A.LastChild) = (this, D, B, C);
            (D.Parent, D.Previous, D.FirstChild, D.LastChild) = (this, A, B2, E);
            (B.Parent, B.Next) = (A, C);
            (C.Parent, C.Previous, C.FirstChild, C.LastChild) = (A, B, A, A);
            (B2.Parent, B2.Next) = (D, E);
            (E.Parent, E.Previous, E.Next) = (D, B2, E);
        }
        public override object? GetPatternProvider(int patternId) => null;
        public override object? GetPropertyValue(int propertyId) => null;
        public System.Windows.Rect BoundingRectangle => System.Windows.Rect.Empty;
        public IRawElementProviderFragmentRoot FragmentRoot => this;
        public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
        public int[]? GetRuntimeId() => null; // the window's own, from its handle
        public IRawElementProviderFragment? Navigate(NavigateDirection direction) =>
            direction == NavigateDirection.FirstChild ? A : direction == NavigateDirection.LastChild ? D : null;
        public void SetFocus() { }
        public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y) => null;
        public IRawElementProviderFragment? GetFocus() => null;
    }

    private sealed class LoopNode(LoopWindow window, int id, string name) : IRawElementProviderFragment, IInvokeProvider
    {
        public IRawElementProviderFragment? Parent, FirstChild, LastChild, Next, Previous;
        public int Invoked;
        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider;
        public object? GetPatternProvider(int patternId) => patternId == InvokePattern.Pattern.Id ? this : null;
        public object? GetPropertyValue(int propertyId) =>
            propertyId == AutomationElement.ControlTypeProperty.Id ? ControlType.Button.Id
            : propertyId == AutomationElement.NameProperty.Id ? name
            : propertyId == AutomationElement.IsEnabledProperty.Id ? true : null;
        public IRawElementProviderSimple? HostRawElementProvider => null;
        public System.Windows.Rect BoundingRectangle => System.Windows.Rect.Empty;
        public IRawElementProviderFragmentRoot FragmentRoot => window;
        public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
        public int[] GetRuntimeId() => new[] { AutomationInteropProvider.AppendRuntimeId, id };
        public IRawElementProviderFragment? Navigate(NavigateDirection direction) => direction switch
        {
            NavigateDirection.Parent => Parent, NavigateDirection.FirstChild => FirstChild, NavigateDirection.LastChild => LastChild,
            NavigateDirection.NextSibling => Next, NavigateDirection.PreviousSibling => Previous, _ => null
        };
        public void SetFocus() { }
        public void Invoke() => Interlocked.Increment(ref Invoked);
    }

    public static string RepeatedElements()
    {
        var window = new LoopWindow();
        return Hosted(window, "Anode repeated elements check", target =>
        {
            // Six controls, and a budget of seven: repeats must not use it up.
            var observation = AccessibilityReader.Observe(target, new JsonObject { ["maxDepth"] = 6, ["maxElements"] = 7, ["includeOffscreen"] = true });
            var elements = observation["elements"]!.AsArray().OfType<JsonObject>().ToList();
            string names = string.Join(",", elements.Skip(1).Select(element => element.Str("name")));
            Require(names == "A,D,B,C,E" && observation.Bool("truncated") == false,
                $"a tree that repeats controls was observed as {names} (truncated: {observation.Bool("truncated")}), not A,D,B,C,E once each");
            Require(observation.Int("skippedRepeats") == 3 && DesktopPresentation.Summary(observation).Contains("Skipped 3 control(s)", StringComparison.Ordinal),
                "the observation did not report the 3 repeats it skipped: " + observation.ToJsonString());
            // Nothing was hidden, so a wait for a control to go away still matches.
            Require(observation["warnings"]!.AsArray().Count == 0
                && DesktopWait.Matches(observation, new JsonObject { ["name"] = "Spinner", ["state"] = "missing" }),
                "skipped repeats stopped a wait for a missing control from matching");
            // E's path counts the repeat before it, so an action still reaches the control that was observed.
            var e = elements.Single(element => element.Str("name") == "E");
            AccessibilityReader.Act(target, e, new JsonObject { ["action"] = "invoke" });
            Require(window.E.Invoked == 1 && new[] { window.A, window.B, window.B2, window.C, window.D }.All(node => node.Invoked == 0),
                "an action reached the wrong control");
            return "a control the app lists again, below itself (Chrome with a <select> open) or under a second parent, is observed once, without using the budget; waits and actions still work";
        });
    }

    /// <summary>
    /// A browser window as Chrome lists one: the bookmarks come first, and the pages sit below several panes. Docked
    /// DevTools is a page of its own, before the one it inspects; the inspected page has a frame, a Document inside it.
    /// </summary>
    private sealed class BrowserWindow : HiddenWindow, IRawElementProviderFragmentRoot
    {
        public readonly BrowserNode Buy, Web, Shop;
        private readonly BrowserNode[] _top;
        private volatile string _className = "", _page = "";
        private volatile Stopwatch? _looked;
        public BrowserWindow()
        {
            int id = 0;
            BrowserNode Node(ControlType type, string name, params BrowserNode[] children) => new(this, ++id, type, name, children);
            Buy = Node(ControlType.Button, "Buy");
            Shop = Node(ControlType.Document, "Shop", Node(ControlType.Group, "Form", Buy,
                Node(ControlType.Document, "Ad", Node(ControlType.Group, "Deep", Node(ControlType.Button, "Deepest")))));
            Web = Node(ControlType.Pane, "Web", Node(ControlType.Document, "DevTools", Node(ControlType.Button, "Console")), Shop);
            _top = new[]
            {
                Node(ControlType.ToolBar, "Bookmarks", Enumerable.Range(0, 10).Select(n => Node(ControlType.Button, "Bookmark " + n)).ToArray()),
                Node(ControlType.Pane, "View", Node(ControlType.Pane, "Frame", Web))
            };
        }
        /// <param name="page">"ready", "late" for an empty Document, "delayed" for a missing Document, or "none".</param>
        public void Use(string page, string className = AccessibilityReader.ChromiumClass)
        {
            (_page, _className, _looked) = (page, className, null);
        }
        public BrowserNode[] Children(BrowserNode? node)
        {
            if (node is null) return _top;
            if (node == Web && _page == "none") return Array.Empty<BrowserNode>();
            if (node == Web && _page == "delayed")
            {
                _looked ??= Stopwatch.StartNew();
                return _looked.ElapsedMilliseconds < 1150 ? Array.Empty<BrowserNode>() : new[] { Shop };
            }
            if (node == Web && _page == "late") { _looked ??= Stopwatch.StartNew(); return new[] { Shop }; }
            if (node == Shop && _page == "late" && !(_looked?.ElapsedMilliseconds >= 150)) return Array.Empty<BrowserNode>();
            return node.Children;
        }
        public override object? GetPatternProvider(int patternId) => null;
        public override object? GetPropertyValue(int propertyId) => propertyId == AutomationElement.ClassNameProperty.Id ? _className : null;
        public System.Windows.Rect BoundingRectangle => System.Windows.Rect.Empty;
        public IRawElementProviderFragmentRoot FragmentRoot => this;
        public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
        public int[]? GetRuntimeId() => null; // the window's own, from its handle
        public IRawElementProviderFragment? Navigate(NavigateDirection direction) =>
            direction == NavigateDirection.FirstChild ? _top[0] : direction == NavigateDirection.LastChild ? _top[^1] : null;
        public void SetFocus() { }
        public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y) => null;
        public IRawElementProviderFragment? GetFocus() => null;
    }

    private sealed class BrowserNode : IRawElementProviderFragment, IInvokeProvider
    {
        private readonly BrowserWindow _window;
        private readonly int _id;
        private readonly ControlType _type;
        private readonly string _name;
        private BrowserNode? _parent;
        public readonly BrowserNode[] Children;
        public int Invoked;
        public BrowserNode(BrowserWindow window, int id, ControlType type, string name, BrowserNode[] children)
        {
            (_window, _id, _type, _name, Children) = (window, id, type, name, children);
            foreach (var child in children) child._parent = this;
        }
        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider;
        public object? GetPatternProvider(int patternId) => _type == ControlType.Button && patternId == InvokePattern.Pattern.Id ? this : null;
        public object? GetPropertyValue(int propertyId) =>
            propertyId == AutomationElement.ControlTypeProperty.Id ? _type.Id
            : propertyId == AutomationElement.NameProperty.Id ? _name
            : propertyId == AutomationElement.IsEnabledProperty.Id ? true : null;
        public IRawElementProviderSimple? HostRawElementProvider => null;
        public System.Windows.Rect BoundingRectangle => System.Windows.Rect.Empty;
        public IRawElementProviderFragmentRoot FragmentRoot => _window;
        public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
        public int[] GetRuntimeId() => new[] { AutomationInteropProvider.AppendRuntimeId, _id };
        public IRawElementProviderFragment? Navigate(NavigateDirection direction)
        {
            if (direction == NavigateDirection.Parent) return _parent is null ? _window : _parent;
            var family = _window.Children(direction is NavigateDirection.FirstChild or NavigateDirection.LastChild ? this : _parent);
            int at = direction switch
            {
                NavigateDirection.FirstChild => 0, NavigateDirection.LastChild => family.Length - 1,
                NavigateDirection.NextSibling => Array.IndexOf(family, this) + 1, _ => Array.IndexOf(family, this) - 1
            };
            return at >= 0 && at < family.Length ? family[at] : null;
        }
        public void SetFocus() { }
        public void Invoke() => Interlocked.Increment(ref Invoked);
    }

    public static string WebPageFirst()
    {
        var window = new BrowserWindow();
        return Hosted(window, "Anode web page check", target =>
        {
            JsonObject Look(int elements, int depth, int? pageWaitMs = null)
            {
                var request = new JsonObject { ["maxElements"] = elements, ["maxDepth"] = depth, ["includeOffscreen"] = true };
                // Without a time, the call takes Observe's own default, as the seat's worker does.
                return pageWaitMs is int shorter ? AccessibilityReader.Observe(target, request, shorter) : AccessibilityReader.Observe(target, request);
            }
            string Names(JsonObject seen) => string.Join(",", seen["elements"]!.AsArray().OfType<JsonObject>().Skip(1).Select(e => e.Str("name")));
            JsonObject Named(JsonObject seen, string name) => seen["elements"]!.AsArray().OfType<JsonObject>().Single(e => e.Str("name") == name);
            void Expect(JsonObject seen, string names, bool truncated, string what) =>
                Require(Names(seen) == names && seen.Bool("truncated") == truncated && seen["warnings"]!.AsArray().Count == 0 && seen["skippedRepeats"] is null,
                    $"{what} was observed as {Names(seen)}, not {names} (truncated: {seen.Bool("truncated")}, skipped repeats: {seen.Int("skippedRepeats") ?? 0}, warnings: {seen["warnings"]!.ToJsonString()})");
            string bookmarks = string.Join(",", Enumerable.Range(0, 10).Select(n => "Bookmark " + n));

            // Seven controls: enough for the pages' own, which the bookmarks used up when they were walked first.
            window.Use("ready");
            Expect(Look(7, 8), "DevTools,Shop,Console,Form,Buy,Ad", true, "a browser window with a small budget");
            // Depth counts from the page: Deepest is 4 below it and 8 below the window.
            var all = Look(200, 5);
            Expect(all, "DevTools,Shop,Console,Form,Buy,Ad,Deep,Deepest,Bookmarks,View," + bookmarks + ",Frame,Web", false, "a whole browser window");
            Require(Named(all, "Shop").Str("parent") == "e0" && Named(all, "Shop").Int("depth") == 1 && Named(all, "Deepest").Int("depth") == 5
                && Named(all, "Web").Int("depth") == 3, "a page was not listed right below its window, with its controls' depths counted from there");
            Expect(Look(200, 2), "DevTools,Shop,Console,Form,Buy,Ad,Bookmarks,View," + bookmarks + ",Frame", true, "a browser window two levels deep");
            Expect(Look(200, 0), "", true, "a browser window without its controls");
            // The page is listed out of its place, but its controls' paths still lead there.
            AccessibilityReader.Act(target, Named(all, "Buy"), new JsonObject { ["action"] = "invoke" });
            Require(window.Buy.Invoked == 1, "an action on a page's control did not reach it");

            // Chrome fills a page in a moment after something first looks for it.
            window.Use("late");
            Expect(Look(6, 8), "Shop,Form,Buy,Ad,Deep", true, "a browser window whose page came late");
            window.Use("delayed");
            Expect(Look(6, 8), "Shop,Form,Buy,Ad,Deep", true, "a browser window with no Document for over a second");
            window.Use("none");
            var watch = Stopwatch.StartNew();
            Expect(Look(200, 8, pageWaitMs: 100), "Bookmarks,View," + bookmarks + ",Frame,Web", false, "a browser window without a page");
            Require(watch.ElapsedMilliseconds >= 100, "a browser window without a page was not given time to list one");
            // Any other window keeps its own order, whatever it contains.
            window.Use("ready", "Notepad");
            Expect(Look(7, 8), "Bookmarks,View,Bookmark 0,Bookmark 1,Bookmark 2,Bookmark 3", true, "a window that isn't a browser's");
            return "a browser window's pages come before its toolbars, with depth counted from the page, also when the page appears late; other windows keep their order";
        });
    }

    /// <summary>
    /// Presses buttons in real Windows dialogs: "Open File - Security Warning" for a file marked as downloaded, and a message
    /// box. It needs a desktop with nobody at it, because the dialogs open there and take the focus.
    /// </summary>
    public static string DialogButtons()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"anode-dialog-check-{Environment.ProcessId}");
        string file = Path.Combine(folder, "downloaded.cmd"), marker = Path.Combine(folder, "ran.txt"), caption = "Anode dialog check " + Environment.ProcessId;
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, "@echo ran> \"%~dp0ran.txt\"\r\n");
        File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        Process? opener = null, fixture = null;
        // Whatever hangs, closing the dialogs' processes ends it, and the check then fails.
        using var limit = new System.Threading.Timer(_ => { foreach (var process in new[] { opener, fixture }) try { process?.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } },
            null, 90_000, Timeout.Infinite);
        try
        {
            // Another process opens the file, as File Explorer or a seat host does, so the dialog isn't this process's own.
            var warning = OpenWarning();
            fixture = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, new[] { "__dialog-fixture", caption }) { UseShellExecute = false })!;
            var box = Opened(window => window.Str("className") == "#32770" && window.Str("title") == caption, "the message box");
            WindowAccess.Act(box, "focus", new JsonObject());
            Require(!Front(warning), "the message box did not come in front of the security warning");
            // Behind another window, the warning has to come forward and stay there a moment before it takes the press.
            Runs(warning, "behind another window");

            // Help leaves a message box open, and OK closes it.
            var help = Press(box, 1);
            Require(Front(box) && help.Bool("dialogOpen") == true && help.Str("note")!.Contains("still open", StringComparison.Ordinal),
                "a button that left its dialog open was reported as " + help.ToJsonString());
            var ok = Press(box);
            Require(ok["dialogOpen"] is null, "a button that closed its dialog was reported as " + ok.ToJsonString());
            var plain = Opened(window => window.Str("className") != "#32770" && window.Str("title") == caption, "the window with a checkbox");

            warning = OpenWarning();
            WindowAccess.Act(warning, "focus", new JsonObject());
            Require(!Front(plain), "the security warning did not come in front of the window with a checkbox");
            Press(plain, action: "toggle");
            string? state = Control(plain, 0).Str("toggleState");
            Require(Front(plain) && state == "On", $"a checkbox pressed behind another window left its window {(Front(plain) ? "in front" : "inactive")} and the box {state}");

            // It ignores a press this soon after coming to the front, so the press has to wait.
            WindowAccess.Act(warning, "focus", new JsonObject());
            Runs(warning, "as soon as it was in front");

            // An agent that takes its time: the dialog has been in front since it was observed, with the focus on another button.
            warning = OpenWarning();
            WindowAccess.Act(warning, "focus", new JsonObject());
            var run = Control(warning, 0);
            Thread.Sleep(2000);
            Runs(warning, "two seconds after it was observed", run);
            return "Run in Windows' Open File security warning starts the program, behind another window, just brought to the front and in front for a while; a checkbox behind another window is pressed, and a dialog left open is reported";
        }
        finally
        {
            Close();
            if (fixture is { HasExited: false }) fixture.Kill();
            fixture?.Dispose();
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* left in the temporary folder */ }
        }

        WindowTarget OpenWarning()
        {
            Close();
            File.Delete(marker);
            var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[] { "-NoProfile", "-Command", $"Start-Process -FilePath '{file.Replace("'", "''")}'" }) start.ArgumentList.Add(argument);
            opener = Process.Start(start)!;
            return Opened(window => window.Str("className") == "#32770" && window.Int("pid") == opener.Id, "Windows' Open File security warning");
        }
        void Close()
        {
            using var process = opener;
            opener = null;
            if (process is { HasExited: false }) process.Kill();
        }
        static bool Front(WindowTarget window) => WindowAccess.Describe(window).Bool("foreground") == true;
        static WindowTarget Opened(Func<JsonObject, bool> wanted, string what)
        {
            for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < 20000; Thread.Sleep(100))
                if (WindowAccess.List().OfType<JsonObject>().FirstOrDefault(wanted) is { } found)
                    return WindowTarget.FromJson(found.Obj("target")!);
            throw new InvalidOperationException(what + " did not open");
        }
        static JsonObject Press(WindowTarget window, int button = 0, string action = "invoke") =>
            AccessibilityReader.Act(window, Control(window, button), new JsonObject { ["action"] = action });
        // By place, not name: Run comes before Cancel and OK before Help, and all are named in Windows' language.
        static JsonObject Control(WindowTarget window, int button)
        {
            string seen = "nothing";
            // A dialog that has just opened can take a moment to list its controls.
            for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < 5000; Thread.Sleep(100))
            {
                var controls = AccessibilityReader.Observe(window, new JsonObject())["elements"]!.AsArray().OfType<JsonObject>().ToArray();
                seen = string.Join(", ", controls.Select(control => $"{control.Str("role")} \"{control.Str("name")}\" ({control.Str("className")})"));
                if (controls.Where(control => control.Str("className") == "Button").ElementAtOrDefault(button) is { } found) return found;
            }
            throw new InvalidOperationException($"the window did not list button {button + 1}, only {seen}");
        }
        void Runs(WindowTarget window, string where, JsonObject? observed = null)
        {
            var pressed = observed is null ? Press(window) : AccessibilityReader.Act(window, observed, new JsonObject { ["action"] = "invoke" });
            for (var watch = Stopwatch.StartNew(); !File.Exists(marker) && watch.ElapsedMilliseconds < 5000;) Thread.Sleep(50);
            Require(File.Exists(marker) && pressed["dialogOpen"] is null, $"Run, pressed {where}, answered {pressed.ToJsonString()} and the program "
                + (File.Exists(marker) ? "ran" : "did not run"));
        }
    }
}
