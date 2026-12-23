using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Windows.Automation;
using Anode.Core.Bridge;

namespace Anode.Core.Desktop;

/// <summary>Runs only in a disposable MTA worker inside the verified child session.</summary>
internal static class AccessibilityReader
{
    private static readonly TreeWalker Walker = TreeWalker.ControlViewWalker;
    private static readonly (AutomationPattern Pattern, string[] Actions)[] Patterns =
    {
        (InvokePattern.Pattern, new[] { "invoke" }), (ValuePattern.Pattern, new[] { "set_value" }),
        (TogglePattern.Pattern, new[] { "toggle" }), (SelectionItemPattern.Pattern, new[] { "select" }),
        (ExpandCollapsePattern.Pattern, new[] { "expand", "collapse" }),
        (ScrollItemPattern.Pattern, new[] { "scroll_into_view" }),
        (ScrollPattern.Pattern, new[] { "scroll" }), (RangeValuePattern.Pattern, new[] { "set_range" })
    };

    /// <summary>The window class of Chrome, Edge and Electron apps.</summary>
    internal const string ChromiumClass = "Chrome_WidgetWin_1";

    /// <summary>How long an observation waits for the page of a Chromium window that lists none yet.</summary>
    internal const int PageWaitMs = 1000;

    /// <param name="pageWaitMs">How long a Chromium window may take to list its page; only the self-test passes a shorter time.</param>
    public static JsonObject Observe(WindowTarget target, JsonObject request, int pageWaitMs = PageWaitMs)
    {
        var handle = WindowAccess.Verify(target);
        WindowAccess.NoteFront(handle);
        var root = AutomationElement.FromHandle(handle);
        int maximum = request.Int("maxElements") ?? 200;
        int depthLimit = request.Int("maxDepth") ?? 8;
        int textBudget = request.Int("maxTextChars") ?? 6000;
        bool offscreen = request.Bool("includeOffscreen") ?? false;
        var elements = new JsonArray();
        var warnings = new JsonArray();
        var watch = Stopwatch.StartNew();
        // An app can list the same control twice in its tree, even below itself (Chrome appeared to while a <select> list
        // was open). Walking it again would repeat its whole subtree until the budget ran out, so a control with a runtime
        // ID already queued is skipped. Its index still counts, so the paths seat_element follows stay right.
        var seen = new HashSet<string>();
        int repeated = 0;
        // A browser's tabs, toolbars and bookmarks come before its page and above it, and used the budget up on their own.
        // So a Chromium window's pages have a queue of their own, walked before the rest of the window.
        var window = new Queue<(AutomationElement Element, int[]? RuntimeId, int[] Path, int Depth, string? Parent)>();
        var pages = new Queue<(AutomationElement Element, int[]? RuntimeId, int[] Path, int Depth, string? Parent)>();
        var pageKeys = new HashSet<string>();
        int[]? rootId = RuntimeId(root);
        if (rootId is { Length: > 0 }) seen.Add(Key(rootId));
        window.Enqueue((root, rootId, Array.Empty<int>(), 0, null));
        bool truncated = false;
        int visited = 0;
        while (pages.Count + window.Count > 0 && visited < maximum && watch.ElapsedMilliseconds < 4000)
        {
            var queue = pages.Count > 0 ? pages : window;
            var current = queue.Dequeue();
            visited++;
            JsonObject? node = null;
            string? key = current.RuntimeId is { Length: > 0 } queued ? Key(queued) : null;
            try
            {
                // A runtime ID that couldn't be read when queued is read again here, and its failure reported.
                int[] runtimeId = current.RuntimeId ?? current.Element.GetRuntimeId() ?? Array.Empty<int>();
                if (current.RuntimeId is null && runtimeId.Length > 0 && !seen.Add(Key(runtimeId)))
                {
                    visited--;
                    repeated++;
                    continue;
                }
                if (runtimeId.Length > 0) key = Key(runtimeId);
                node = Describe(current.Element, runtimeId, current.Path, current.Depth, current.Parent, ref textBudget);
                string? parent = current.Parent;
                if (offscreen || node.Bool("offscreen") != true || current.Path.Length == 0)
                {
                    node["id"] = "e" + elements.Count;
                    parent = node.Str("id");
                    elements.Add(node);
                }
                // A page is listed right below the window, at depth 1, and the depth limit counts from the page.
                if (current.Depth >= (queue == pages ? depthLimit + 1 : depthLimit)) { truncated = true; continue; }
                if (current.Path.Length == 0 && node.Str("className") == ChromiumClass)
                    foreach (var page in FindPages(root, watch, pageWaitMs))
                        if (seen.Add(Key(page.RuntimeId)))
                        {
                            pageKeys.Add(Key(page.RuntimeId));
                            pages.Enqueue((page.Element, page.RuntimeId, page.Path, 1, parent));
                        }
                foreach (var child in Children(current.Element))
                {
                    if (queue.Count + visited >= maximum || watch.ElapsedMilliseconds >= 4000) { truncated = true; break; }
                    // A page met again at its own place in the window is not a repeat.
                    if (child.Key is not null && !seen.Add(child.Key)) { if (!pageKeys.Remove(child.Key)) repeated++; }
                    else queue.Enqueue((child.Element, child.RuntimeId, current.Path.Append(child.Index).ToArray(), current.Depth + 1, parent));
                }
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                // A control that couldn't be described lets a copy of it listed later be described instead.
                if (node is null && key is not null) seen.Remove(key);
                if (warnings.Count < 3) warnings.Add("A control changed or did not expose readable accessibility information.");
            }
        }
        truncated |= pages.Count + window.Count > 0;
        var result = new JsonObject
        {
            ["window"] = WindowAccess.Describe(target), ["elements"] = elements,
            ["truncated"] = truncated, ["warnings"] = warnings,
            ["observedAt"] = DateTime.UtcNow.ToString("o"), ["elapsedMs"] = watch.ElapsedMilliseconds
        };
        // Not a warning: nothing was hidden, and seat_wait's "missing" needs a tree without warnings.
        if (repeated > 0) result["skippedRepeats"] = repeated;
        return result;
    }

    /// <summary>
    /// The web pages of a Chromium window, with their paths from it: every Document that isn't inside another one. There
    /// can be several (docked DevTools comes before the page it inspects and is the larger one), so none is singled out.
    /// Chrome adds a page to its tree only after a client has looked where it belongs, and holds its place with an empty
    /// Document at times, so while no page has a control in it, this looks again until <paramref name="waitMs"/> have
    /// passed. A window it can't read has no pages; the walk then reports why.
    /// </summary>
    private static List<(AutomationElement Element, int[] RuntimeId, int[] Path)> FindPages(AutomationElement root, Stopwatch watch, int waitMs)
    {
        var cache = new CacheRequest { TreeScope = TreeScope.Element };
        cache.Add(AutomationElement.ControlTypeProperty);
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var found = new List<(AutomationElement, int[], int[])>();
            bool ready = false;
            var seen = new HashSet<string>();
            var queue = new Queue<(AutomationElement Element, int[] Path)>();
            queue.Enqueue((root, Array.Empty<int>()));
            // Half the walk's time at most, so that a slow window still leaves some to describe what was found. A long row
            // of slow controls counts too: without that, it could outlast the worker's own limit and lose the whole answer.
            bool TimeLeft() => watch.ElapsedMilliseconds < 2000;
            while (queue.Count > 0 && TimeLeft())
            {
                var current = queue.Dequeue();
                try
                {
                    foreach (var child in Children(current.Element, cache))
                    {
                        if (!TimeLeft()) break;
                        if (child.Key is null || !seen.Add(child.Key)) continue;
                        int[] path = current.Path.Append(child.Index).ToArray();
                        if (child.Element.Cached.ControlType != ControlType.Document) { queue.Enqueue((child.Element, path)); continue; }
                        found.Add((child.Element, child.RuntimeId!, path));
                        ready |= Walker.GetFirstChild(child.Element) is not null;
                    }
                }
                catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            }
            if (ready || waited.ElapsedMilliseconds >= waitMs) return found;
            Thread.Sleep(50);
        }
    }

    /// <summary>
    /// A control's children, each with the index that paths count. A list of children that comes back to one it already
    /// gave has no more to give, and ends there.
    /// </summary>
    private static IEnumerable<(AutomationElement Element, int[]? RuntimeId, string? Key, int Index)> Children(
        AutomationElement parent, CacheRequest? cache = null)
    {
        cache ??= CacheRequest.Current;
        var siblings = new HashSet<string>();
        int index = 0;
        for (var child = Walker.GetFirstChild(parent, cache); child is not null; child = Walker.GetNextSibling(child, cache))
        {
            int[]? id = RuntimeId(child);
            string? key = id is { Length: > 0 } ? Key(id) : null;
            if (key is not null && !siblings.Add(key)) yield break;
            yield return (child, id, key, index++);
        }
    }

    /// <summary>Null when the control can't say yet; the walk then reads it again, and reports its failure, when it describes it.</summary>
    private static int[]? RuntimeId(AutomationElement element)
    {
        try { return element.GetRuntimeId(); }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
    private static string Key(int[] id) => string.Join(".", id);

    private static JsonObject Describe(AutomationElement element, int[] runtimeId, int[] path, int depth, string? parent, ref int textBudget)
    {
        var cache = new CacheRequest { TreeScope = TreeScope.Element };
        foreach (var property in new[]
        {
            AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.AutomationIdProperty,
            AutomationElement.ClassNameProperty, AutomationElement.IsEnabledProperty, AutomationElement.IsOffscreenProperty,
            AutomationElement.IsKeyboardFocusableProperty, AutomationElement.HasKeyboardFocusProperty,
            AutomationElement.IsPasswordProperty, AutomationElement.BoundingRectangleProperty, AutomationElement.ProcessIdProperty
        }) cache.Add(property);
        var data = element.GetUpdatedCache(cache).Cached;
        VerifyElementSession(data.ProcessId);
        bool password = data.IsPassword;
        var supported = element.GetSupportedPatterns();
        var actions = new List<string>();
        if (!password)
            foreach (var pattern in Patterns)
                if (supported.Contains(pattern.Pattern)) actions.AddRange(pattern.Actions);
        if (data.IsKeyboardFocusable && !password) actions.Add("focus");
        var bounds = data.BoundingRectangle;
        var node = new JsonObject
        {
            ["parent"] = parent, ["depth"] = depth,
            ["role"] = Role(data.ControlType),
            ["name"] = Clip(data.Name, 500), ["automationId"] = Clip(data.AutomationId, 256),
            ["className"] = Clip(data.ClassName, 128), ["enabled"] = data.IsEnabled,
            ["offscreen"] = data.IsOffscreen, ["focused"] = data.HasKeyboardFocus, ["password"] = password,
            ["bounds"] = bounds.IsEmpty ? null : WindowAccess.RectangleJson(new Rectangle(
                (int)bounds.X, (int)bounds.Y, Math.Max(0, (int)bounds.Width), Math.Max(0, (int)bounds.Height))),
            ["actions"] = new JsonArray(actions.Select(value => (JsonNode)value).ToArray()),
            // Private references are retained by the host and removed from public results.
            ["path"] = new JsonArray(path.Select(value => (JsonNode)value).ToArray()),
            ["runtimeId"] = new JsonArray(runtimeId.Select(value => (JsonNode)value).ToArray()),
            ["processId"] = data.ProcessId
        };
        if (!password)
        {
            string? text = null;
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var value))
            {
                var pattern = (ValuePattern)value;
                node["readOnly"] = pattern.Current.IsReadOnly;
                if (textBudget > 0) text = pattern.Current.Value;
                if (pattern.Current.IsReadOnly) actions.Remove("set_value");
            }
            else if (textBudget > 0 && element.TryGetCurrentPattern(TextPattern.Pattern, out var document))
            {
                var pattern = (TextPattern)document;
                // The client hands back null for a range or a selection the app didn't provide.
                text = pattern.DocumentRange?.GetText(Math.Min(textBudget, 3000));
                var selected = pattern.GetSelection()?.FirstOrDefault()?.GetText(Math.Min(textBudget, 1000));
                if (!string.IsNullOrEmpty(selected))
                {
                    node["selectedText"] = Clip(selected, textBudget);
                    textBudget -= node.Str("selectedText")!.Length;
                }
            }
            if (!string.IsNullOrEmpty(text))
            {
                string limited = Clip(text, Math.Min(textBudget, 3000));
                node["text"] = limited;
                textBudget -= limited.Length;
            }
        }
        if (!password && element.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
            node["toggleState"] = ((TogglePattern)toggle).Current.ToggleState.ToString();
        if (!password && element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selection))
            node["selected"] = ((SelectionItemPattern)selection).Current.IsSelected;
        if (!password && element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expand))
            node["expandState"] = ((ExpandCollapsePattern)expand).Current.ExpandCollapseState.ToString();
        if (!password && element.TryGetCurrentPattern(RangeValuePattern.Pattern, out var range))
        {
            var state = ((RangeValuePattern)range).Current;
            node["range"] = new JsonObject
            {
                ["value"] = Finite(state.Value), ["minimum"] = Finite(state.Minimum), ["maximum"] = Finite(state.Maximum),
                ["smallChange"] = Finite(state.SmallChange), ["largeChange"] = Finite(state.LargeChange), ["readOnly"] = state.IsReadOnly
            };
            if (state.IsReadOnly) actions.Remove("set_range");
        }
        if (!password && element.TryGetCurrentPattern(ScrollPattern.Pattern, out var scrolling))
        {
            var state = ((ScrollPattern)scrolling).Current;
            node["scroll"] = new JsonObject
            {
                ["horizontal"] = state.HorizontallyScrollable, ["vertical"] = state.VerticallyScrollable,
                ["horizontalPercent"] = Finite(state.HorizontalScrollPercent), ["verticalPercent"] = Finite(state.VerticalScrollPercent)
            };
        }
        node["actions"] = new JsonArray(actions.Select(value => (JsonNode)value).ToArray());
        return node;
    }

    /// <param name="setValueSettleMs">How long set_value watches for the new value; only the self-test passes a shorter time.</param>
    public static JsonObject Act(WindowTarget target, JsonObject reference, JsonObject request, int setValueSettleMs = SetValueSettleMs)
    {
        var root = AutomationElement.FromHandle(WindowAccess.Verify(target));
        var element = root;
        foreach (int index in reference["path"]!.AsArray().Select(value => value!.GetValue<int>()))
        {
            element = Walker.GetFirstChild(element);
            for (int i = 0; i < index && element is not null; i++) element = Walker.GetNextSibling(element);
            if (element is null) throw Stale();
        }
        int[] runtimeId = reference["runtimeId"]!.AsArray().Select(value => value!.GetValue<int>()).ToArray();
        if (!(element.GetRuntimeId() ?? Array.Empty<int>()).SequenceEqual(runtimeId)) throw Stale();
        AutomationElement.AutomationElementInformation Verified()
        {
            var now = element.Current;
            VerifyElementSession(now.ProcessId);
            if (now.ProcessId != reference.Int("processId") || Clip(now.Name, 500) != reference.Str("name")
                || Role(now.ControlType) != reference.Str("role")
                || Clip(now.AutomationId, 256) != reference.Str("automationId")) throw Stale();
            if (now.IsPassword) throw new InvalidOperationException("Password controls require the user's direct interaction.");
            if (!now.IsEnabled) throw new InvalidOperationException("The control is disabled. Inspect again.");
            WindowAccess.Verify(target);
            return now;
        }
        var state = Verified();
        string action = request.Str("action") ?? throw new ArgumentException("An element action is required.");
        if (reference["actions"] is not JsonArray actions || !actions.Any(value => value?.GetValue<string>() == action))
            throw new InvalidOperationException("That action was not offered by the observed control. Inspect again.");
        T Pattern<T>(AutomationPattern id) where T : class => element.TryGetCurrentPattern(id, out var value)
            ? (T)value : throw Stale();
        // .NET's client presses a Win32 button for each of these three.
        var dialog = IntPtr.Zero;
        if (action is "invoke" or "toggle" or "select")
        {
            dialog = WindowAccess.PrepareButton(new IntPtr(state.NativeWindowHandle));
            state = Verified(); // that can take seconds, and the app may have changed the button since
        }
        switch (action)
        {
            case "invoke":
                Pattern<InvokePattern>(InvokePattern.Pattern).Invoke();
                if (dialog != IntPtr.Zero && WindowAccess.StaysOpen(dialog, DialogCloseMs))
                {
                    var open = Performed(action);
                    open["dialogOpen"] = true;
                    open["note"] = "The button was pressed, but its dialog is still open. If the button should have closed it, the press may have had no effect. "
                        + "Observation consumed. Inspect again before the next action.";
                    return open;
                }
                break;
            case "focus": element.SetFocus(); break;
            case "set_value": return SetValue(Pattern<ValuePattern>(ValuePattern.Pattern), request.Str("value")!, state.ControlType == ControlType.ComboBox, setValueSettleMs);
            case "toggle": Pattern<TogglePattern>(TogglePattern.Pattern).Toggle(); break;
            case "select": Pattern<SelectionItemPattern>(SelectionItemPattern.Pattern).Select(); break;
            case "expand": Pattern<ExpandCollapsePattern>(ExpandCollapsePattern.Pattern).Expand(); break;
            case "collapse": Pattern<ExpandCollapsePattern>(ExpandCollapsePattern.Pattern).Collapse(); break;
            case "scroll_into_view": Pattern<ScrollItemPattern>(ScrollItemPattern.Pattern).ScrollIntoView(); break;
            case "scroll":
                var amount = request.Str("amount") == "large" ? ScrollAmount.LargeIncrement : ScrollAmount.SmallIncrement;
                if (request.Str("direction") is "up" or "left") amount = request.Str("amount") == "large" ? ScrollAmount.LargeDecrement : ScrollAmount.SmallDecrement;
                Pattern<ScrollPattern>(ScrollPattern.Pattern).Scroll(
                    request.Str("direction") is "left" or "right" ? amount : ScrollAmount.NoAmount,
                    request.Str("direction") is "up" or "down" ? amount : ScrollAmount.NoAmount);
                break;
            case "set_range": Pattern<RangeValuePattern>(RangeValuePattern.Pattern).SetValue(request["number"]!.GetValue<double>()); break;
            default: throw new ArgumentException("Unknown element action.");
        }
        return Performed(action);
    }

    /// <summary>How long invoke watches for a dialog to close. Windows' own closed within 30 ms of the press.</summary>
    private const int DialogCloseMs = 500;

    private static JsonObject Performed(string action) =>
        new() { ["performed"] = action, ["note"] = "Observation consumed. Inspect again before the next action." };

    /// <summary>How long set_value watches for the control to take its new value. Chrome shows a change a moment later.</summary>
    internal const int SetValueSettleMs = 1500;

    /// <summary>
    /// Sets a value and reads it back. Some controls accept the call and ignore it, as Chrome's drop-down lists
    /// (&lt;select&gt;) do, and "performed" would then let an agent submit a form with the old choice. The failure never
    /// quotes the control's text: the pipe server logs errors, and a field can hold anything.
    /// </summary>
    private static JsonObject SetValue(ValuePattern pattern, string value, bool list, int settleMs)
    {
        string before = pattern.Current.Value ?? "";
        pattern.SetValue(value);
        string now;
        var watch = Stopwatch.StartNew();
        try
        {
            now = pattern.Current.Value ?? "";
            while (now == before && now != value && watch.ElapsedMilliseconds < settleMs)
            {
                Thread.Sleep(50);
                now = pattern.Current.Value ?? "";
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or TimeoutException
            or System.Runtime.InteropServices.COMException)
        {
            // The value was already sent, so this must not read as "nothing happened".
            var unread = Performed("set_value");
            unread["note"] = "The value was sent, but the control could not be read back (it may have gone away). Inspect again before the next action.";
            return unread;
        }
        if (now == value) return Performed("set_value");
        if (now != before)
        {
            // An app may reformat what it was given, for example a number field that adds its separators.
            var changed = Performed("set_value");
            changed["value"] = Clip(now, 500);
            changed["note"] = "The control changed the value it was given. Observation consumed. Inspect again before the next action.";
            return changed;
        }
        throw new InvalidOperationException(
            $"The control accepted set_value but still showed its old value {settleMs} ms later. It ignored the change, or "
            + "took it and kept its old text (a tag field that adds a tag, a value it rewrites, a change still pending). "
            + (list ? "Drop-down lists such as Chrome's ignore set_value: expand the list and select the option, or click it. " : "")
            + "Inspect again before you retry.");
    }

    /// <summary>The role of a control whose type .NET's UI Automation client can't name.</summary>
    internal const string UnknownRole = "Unknown";

    /// <summary>
    /// The control type's programmatic name without its prefix, such as Button. .NET's client names only the types up to
    /// Separator and returns no type at all for later ones, SemanticZoom and AppBar, which File Explorer's command bar is.
    /// </summary>
    internal static string Role(ControlType? type) => type?.ProgrammaticName.Replace("ControlType.", "") ?? UnknownRole;

    private static InvalidOperationException Stale() => new("The control changed since observation. Inspect again; the action was not replayed.");
    private static void VerifyElementSession(int pid)
    {
        if (!WindowAccess.InSeat(pid)) throw new InvalidOperationException("Refusing an accessibility element outside the seat session.");
    }
    private static string Clip(string? value, int maximum) => string.IsNullOrEmpty(value) || maximum <= 0 ? "" : value[..Math.Min(value.Length, maximum)];
    private static JsonNode? Finite(double value) => double.IsFinite(value) ? JsonValue.Create(value) : null;
}
