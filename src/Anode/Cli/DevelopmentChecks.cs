using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Anode.Core.Bridge;
using Anode.Core.Desktop;
using Anode.Core.Processes;
using Anode.Mcp;

namespace Anode.Cli;

internal static class DevelopmentChecks
{
    private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    public static string HiddenViewer() => OnViewerThread(created =>
    {
        using (var window = new Daemon.SeatWindow(new Daemon.SeatOptions()))
        {
            int shown = 0;
            window.Shown += (_, _) => shown++;
            window.CreateHiddenViewer();
            Application.DoEvents();
            created();
            Require(window.IsHandleCreated && window.Viewer.IsHandleCreated && !window.Visible && shown == 0, "hidden startup showed the viewer or omitted its native control");
            // The window opens with the seat filling its area; other shapes keep the seat's shape, centred on
            // the dark area, since the Remote Desktop control pads a mismatched shape with white bars.
            var area = (Panel)window.Controls.Find("SeatArea", false).Single();
            Require(SeatShaped(window.Viewer.Bounds, area.ClientSize, fills: true),
                $"the viewer opened with space beside the seat: area {area.ClientSize}, seat {window.Viewer.Bounds}");
            window.Width += 300;
            Require(SeatShaped(window.Viewer.Bounds, area.ClientSize, fills: false) && area.BackColor == Daemon.ViewerTheme.Background,
                $"a wider viewer stretched or padded the seat: area {area.ClientSize}, seat {window.Viewer.Bounds}");
            window.Width -= 300;
            var toolbar = window.Controls.OfType<ToolStrip>().Single(s => s.Name == "SeatToolbar");
            var status = window.Controls.OfType<StatusStrip>().Single();
            var details = (TextBox)window.Controls.Find("SeatDetails", true).Single();
            Require(window.ViewOnly && status.Items["InputMode"]?.Text == "View only", "initial input mode is unclear");
            window.ViewOnly = false;
            Require(status.Items["InputMode"]?.Text == "You have control"
                && toolbar.Items["ControlSeat"]?.AccessibleName == "Release control", "taking control did not update visible/accessible state");
            window.ViewOnly = true;
            string failure = "Windows could not sign in. " + new string('x', 1200) + " Run anode doctor.";
            window.SetStatus(failure);
            window.SetHeadline("logon-error");
            window.SetSeatInfo(42, false);
            Require(details.ReadOnly && details.Text.Contains(failure) && details.Text.Contains("Session 42")
                && details.Text.Contains("View only") && details.Text.Contains("Emergency"), "full status or recovery information was lost");
            Require(toolbar.Items["SeatState"]?.Text == "Sign-in failed", "viewer exposed a protocol state instead of a readable label");
            var placeholder = (Daemon.SeatPlaceholder)window.Controls.Find("SeatPlaceholder", false).Single();
            Require(!window.SeatPictureLive && placeholder.Heading == "Sign-in failed" && placeholder.AccessibleDescription == failure,
                "the connecting screen did not describe the seat's state");
            window.SetSeatPictureLive(true);
            Require(window.SeatPictureLive, "a connected seat stayed behind the connecting screen");
            window.SetSeatPictureLive(false);
            var originalBounds = window.Bounds;
            window.ToggleFullScreen();
            toolbar.PerformLayout();
            // WS_VISIBLE on the child itself is testable without showing its parent.
            Require((Core.Native.Native.GetWindowLong(toolbar.Handle, -16) & 0x10000000) != 0,
                "full screen hid emergency controls");
            Require(toolbar.Items["FullScreen"]?.Text == "Exit full screen", "full screen has no visible exit action");
            window.ToggleFullScreen();
            Require(window.Bounds == originalBounds && window.FormBorderStyle == FormBorderStyle.Sizable,
                "leaving full screen lost the window bounds or border");
            window.Width = window.MinimumSize.Width;
            toolbar.PerformLayout();
            foreach (string name in new[] { "StopSeat", "ControlSeat", "FullScreen" })
            {
                var button = toolbar.Items[name]!;
                Require(button.Placement == ToolStripItemPlacement.Main && button.Bounds.Right <= toolbar.Width,
                    name + " disappeared at minimum width");
            }
            int stops = 0;
            window.StopSeatRequested += () => stops++;
            toolbar.Items["StopSeat"]!.PerformClick();
            Require(stops == 1, "the Stop button did not dispatch immediately");
            Require(!window.Visible && shown == 0, "viewer checks showed a window");
        }
        return "hidden RDP initialization, a window fitted to the seat, input labels, connecting screen, full diagnostics, full-screen Stop/exit "
            + "and narrow layout; no connection or shown form";
    }, checks: TimeSpan.FromSeconds(5));

    /// <summary>
    /// The first Remote Desktop control a process creates loads mstscax.dll and its COM classes: about 0.3 s on a
    /// developer PC, up to 3 s on GitHub's hosted runners, and once more than 5 s there, which failed CI. A slow cold
    /// start is not a fault, so it gets this much; a control that never appears still fails.
    /// </summary>
    internal static readonly TimeSpan ViewerCreation = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs a viewer check on an STA thread of its own. The body calls its argument once the Remote Desktop control
    /// exists: creating it may take <paramref name="creation"/> (<see cref="ViewerCreation"/> by default), and the
    /// checks after it <paramref name="checks"/>, so a hang there still fails fast. A timeout says which part
    /// overran and how long the control took.
    /// </summary>
    internal static T OnViewerThread<T>(Func<Action, T> body, TimeSpan checks, TimeSpan? creation = null)
    {
        TimeSpan create = creation ?? ViewerCreation;
        var created = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { finished.TrySetResult(body(() => created.TrySetResult())); }
            catch (Exception ex) { finished.TrySetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        var clock = Stopwatch.StartNew();
        thread.Start();
        // WhenAny never faults, so these waits only time out; a failure before the control exists ends the first
        // one too, and the last line rethrows it as it was.
        if (!Task.WhenAny(created.Task, finished.Task).Wait(create))
            throw new TimeoutException($"the Remote Desktop control was not created within {create.TotalSeconds:0.#} s");
        long ready = clock.ElapsedMilliseconds;
        if (!Task.WhenAny(finished.Task).Wait(checks))
            throw new TimeoutException($"the checks after the Remote Desktop control (created in {ready} ms) did not finish within {checks.TotalSeconds:0.#} s");
        return finished.Task.GetAwaiter().GetResult();
    }

    /// <summary><see cref="OnViewerThread"/>'s two deadlines, with stand-in bodies instead of a Remote Desktop control.</summary>
    public static string ViewerDeadlines()
    {
        static string? TimedOut(Action call) { try { call(); return null; } catch (TimeoutException ex) { return ex.Message; } }
        var brief = TimeSpan.FromMilliseconds(150);
        // The checks' deadline starts when the control exists, so a slow cold start with quick checks after it passes.
        string slow = OnViewerThread(created =>
        {
            Require(Thread.CurrentThread.GetApartmentState() == ApartmentState.STA, "the viewer check ran outside an STA thread");
            Thread.Sleep(300);
            created();
            return "passed";
        }, checks: TimeSpan.FromMilliseconds(200), creation: TimeSpan.FromSeconds(10));
        Require(slow == "passed", "a slow Remote Desktop control failed the quick checks after it");
        using (var hold = new ManualResetEventSlim())
        {
            try
            {
                var clock = Stopwatch.StartNew();
                string? after = TimedOut(() => OnViewerThread(created => { created(); hold.Wait(); return ""; }, checks: brief, creation: TimeSpan.FromSeconds(10)));
                Require(after?.Contains("checks after the Remote Desktop control (created in ") == true && clock.ElapsedMilliseconds < 5000,
                    "a hang after the control waited for the creation deadline or wasn't named: " + after);
                string? before = TimedOut(() => OnViewerThread(_ => { hold.Wait(); return ""; }, checks: TimeSpan.FromSeconds(10), creation: brief));
                Require(before?.Contains("control was not created within") == true, "a control that never appeared wasn't named: " + before);
            }
            finally { hold.Set(); }
        }
        var failing = Stopwatch.StartNew();
        try
        {
            OnViewerThread<string>(_ => throw new InvalidOperationException("stand-in failure"), checks: TimeSpan.FromSeconds(10), creation: TimeSpan.FromSeconds(10));
            Require(false, "a failing viewer check passed");
        }
        catch (InvalidOperationException ex) when (ex.Message == "stand-in failure") { }
        Require(failing.ElapsedMilliseconds < 5000, "a failure before the control waited for a deadline");
        return "a slow control passes quick checks after it; a hang after or before the control fails at its own deadline, "
            + "named; a failure before it surfaces at once";
    }

    /// <summary>A 1280x720 seat within a pixel, centred in the area; <paramref name="fills"/> also requires no space beside it.</summary>
    private static bool SeatShaped(Rectangle seat, Size area, bool fills)
    {
        bool shaped = Math.Abs(seat.Width * 720 - seat.Height * 1280) <= 1280;
        bool centred = Math.Abs(seat.Left * 2 + seat.Width - area.Width) <= 1 && Math.Abs(seat.Top * 2 + seat.Height - area.Height) <= 1;
        bool filled = Math.Abs(seat.Width - area.Width) <= 1 && Math.Abs(seat.Height - area.Height) <= 1;
        return shaped && centred && (!fills || filled);
    }
    public static string Output()
    {
        var output = new ExecutionOutput(12);
        output.Append("stdout", "abcd"); output.Append("stderr", "ERROR");
        var first = output.Read(null, 6);
        Require(first.Str("stdout") == "abcd" && first.Str("stderr") == "ER" && first.Bool("hasMoreOutput") == true, "stream pagination lost output");
        var next = output.Read(first.Str("cursor"), 12);
        Require(next.Str("stderr") == "ROR" && next.Bool("hasMoreOutput") == false, "cursor duplicated output");
        output.Append("stdout", new string('x', 20));
        var truncated = output.Read(next.Str("cursor"), 12);
        Require(truncated.Bool("outputTruncated") == true && truncated.Str("stdout")?.Length == 12, "overflow was not bounded and explicit");
        try { output.Read("9999", 10); throw new InvalidOperationException("future cursor accepted"); } catch (ArgumentException) { }
        var unicode = new ExecutionOutput();
        unicode.Append("stdout", "a\U0001F680b");
        unicode.Append("stderr", "\U00010437z");
        var pages = new List<JsonObject>();
        string? cursor = null;
        foreach (int maximum in new[] { 2, 1, 1, 1 })
        {
            var page = JsonLine.Parse(JsonLine.Serialize(unicode.Read(cursor, maximum)))!;
            pages.Add(page);
            cursor = page.Str("cursor");
        }
        Require(pages[0].Str("stdout") == "a\U0001F680" && pages[1].Str("stdout") == "b"
            && pages[2].Str("stderr") == "\U00010437" && pages[3].Str("stderr") == "z" && pages[^1].Bool("hasMoreOutput") == false,
            "pagination split a Unicode character or stopped advancing at a one-character limit");
        var unicodeTail = new ExecutionOutput(3);
        unicodeTail.Append("stdout", "ab\U0001F680xy");
        var tail = JsonLine.Parse(JsonLine.Serialize(unicodeTail.Read(null, 3)))!;
        Require(tail.Str("stdout") == "xy" && tail.Bool("outputTruncated") == true, "retention kept half a Unicode character");
        return "separate streams, incremental cursors, Unicode-safe pages/retention, output limits and lost-data reporting";
    }
    public static async Task<string> Jobs()
    {
        string prefix = new('x', 4095);
        using (var reader = new StringReader(prefix + "\U0001F680tail"))
        {
            var buffered = new ExecutionOutput();
            await ExecutionJobs.DrainAsync(reader, "stdout", buffered);
            var page = JsonLine.Parse(JsonLine.Serialize(buffered.Read(null, 4096)))!;
            Require(page.Str("stdout") == prefix + "\U0001F680" && buffered.Read(page.Str("cursor"), 4).Str("stdout") == "tail",
                "stream buffer split a Unicode character across output chunks");
        }
        using (var jobs = new ExecutionJobs(() => Worker("[Console]::Out.Write('hello'); [Console]::Error.Write('problem'); exit 7")))
        {
            var done = await ReadUntilFinished(jobs, await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 10000 }, "test-agent"));
            Require(done.Bool("finished") == true && done.Int("exitCode") == 7 && done.Str("stdout") == "hello" && done.Str("stderr") == "problem", "exit code or streams missing: " + done);
            var listed = await jobs.ReadAsync(new JsonObject { ["action"] = "list" }, "test-agent");
            Require(listed["jobs"] is JsonArray { Count: 1 }, "interrupted-call job recovery unavailable");
        }
        // Simulate a non-UTF-8 Windows console; the execution protocol still promises UTF-8.
        using (var jobs = new ExecutionJobs(() =>
        {
            var info = Worker("$bytes = [System.Text.Encoding]::UTF8.GetBytes('caf\u00e9 \u6771\u4eac \U0001F680'); [Console]::OpenStandardOutput().Write($bytes, 0, $bytes.Length); [Console]::OpenStandardError().Write($bytes, 0, $bytes.Length)");
            info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.Latin1;
            return info;
        }))
        {
            var done = await ReadUntilFinished(jobs, await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 10000 }, "test-agent"));
            Require(done.Bool("finished") == true && done.Int("exitCode") == 0
                && done.Str("stdout") == "caf\u00e9 \u6771\u4eac \U0001F680" && done.Str("stderr") == "caf\u00e9 \u6771\u4eac \U0001F680",
                "UTF-8 output depends on the host console encoding: " + done);
        }
        using (var jobs = new ExecutionJobs(() => Worker("Start-Sleep -Seconds 30")))
        {
            var done = await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["executionTimeoutMs"] = 500, ["waitMs"] = 5000 }, "test-agent");
            Require(done.Str("state") == "timed_out" && done.Bool("finished") == true, "hard lifetime did not stop the worker");
        }
        using (var responseCancelled = new CancellationTokenSource())
        using (var jobs = new ExecutionJobs(() =>
        {
            responseCancelled.Cancel(); // The job is committed, but the client no longer waits for its reply.
            return Worker("[Console]::Out.Write('survived')");
        }))
        {
            bool rejected = false;
            try { await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 10000 }, "test-agent", responseCancelled.Token); }
            catch (OperationCanceledException) { rejected = true; }
            Require(rejected, "the cancelled client call still waited for its command");
            var listed = await jobs.ReadAsync(new JsonObject { ["action"] = "list" }, "test-agent");
            Require(listed["jobs"] is JsonArray { Count: 1 }, "interrupted start was not recoverable or created more than one job");
            var recovered = await ReadUntilFinished(jobs, await jobs.ReadAsync(new JsonObject { ["jobId"] = listed["jobs"]![0]!["jobId"]!.DeepClone(), ["waitMs"] = 10000 }, "test-agent"));
            Require(recovered.Bool("finished") == true && recovered.Str("state") == "completed" && recovered.Str("stdout") == "survived",
                "client cancellation killed an already started command");
        }
        using (var jobs = new ExecutionJobs(() => Worker("$p = Start-Process powershell.exe -ArgumentList '-NoProfile -NonInteractive -Command Start-Sleep -Seconds 30' -WindowStyle Hidden -PassThru; [Console]::Out.WriteLine($p.Id); Start-Sleep -Seconds 30")))
        {
            var started = await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 200 }, "test-agent");
            // The worker sleeps on once it has started the descendant, so this wait ends with the job running. PowerShell
            // can start slowly on a cold machine: read until its whole PID line has arrived, since a partial line would
            // name the wrong process.
            var output = started;
            for (var clock = Stopwatch.StartNew(); output.Str("stdout") is not { } line || !line.Contains('\n'); )
            {
                Require(clock.ElapsedMilliseconds < 30000 && output.Bool("finished") != true, "descendant did not start: " + output.Str("summary"));
                output = await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId"), ["waitMs"] = 200 }, "test-agent");
            }
            Require(int.TryParse(output.Str("stdout")!.Trim(), out int descendant), "descendant did not start: " + output.Str("summary"));
            try
            {
                await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId"), ["action"] = "cancel", ["after"] = "999999" }, "test-agent");
                throw new InvalidOperationException("invalid cancellation cursor accepted");
            }
            catch (ArgumentException) { }
            Require((await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId") }, "test-agent")).Str("state") == "running", "invalid request cancelled a live job");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            foreach (string action in new[] { "read", "cancel" })
            {
                bool rejected = false;
                try { await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId"), ["action"] = action }, "test-agent", cancelled.Token); }
                catch (OperationCanceledException) { rejected = true; }
                Require(rejected, "a cancelled " + action + " request was still executed");
                Require((await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId") }, "test-agent")).Str("state") == "running",
                    "a cancelled client request stopped an existing job");
            }
            var stopped = await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId"), ["action"] = "cancel", ["waitMs"] = 5000 }, "test-agent");
            Require(stopped.Str("state") == "cancelled" && stopped.Bool("finished") == true, "job cancellation did not finish");
            // The descendant may still be starting, which can delay its end on a busy machine; left alone, it would sleep for 30 s.
            try { using var child = Process.GetProcessById(descendant); Require(child.HasExited || child.WaitForExit(10000), "descendant survived job cancellation"); } catch (ArgumentException) { }
        }
        using (var jobs = new ExecutionJobs(() => Worker("Start-Sleep -Seconds 30")))
        {
            var a = await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 0 }, "A");
            var b = await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 0 }, "B");
            var listed = await jobs.ReadAsync(new JsonObject { ["action"] = "list" }, "A");
            Require(listed["jobs"] is JsonArray { Count: 1 } && listed["jobs"]![0]!["jobId"]!.GetValue<string>() == a.Str("jobId"), "job discovery leaked another agent's job");
            foreach (string action in new[] { "read", "cancel" })
            {
                bool refused = false;
                try { await jobs.ReadAsync(new JsonObject { ["jobId"] = b.Str("jobId"), ["action"] = action }, "A"); }
                catch (InvalidOperationException) { refused = true; }
                Require(refused, "another agent's job was readable or cancellable");
            }
            Require(jobs.CancelOwned("A") == 1, "owned cleanup missed a running job");
            Require((await jobs.ReadAsync(new JsonObject { ["jobId"] = a.Str("jobId"), ["waitMs"] = 5000 }, "A")).Str("state") == "cancelled", "owned job survived cleanup");
            Require((await jobs.ReadAsync(new JsonObject { ["jobId"] = b.Str("jobId") }, "B")).Str("state") == "running", "owned cleanup cancelled another agent's job");
            await jobs.ReadAsync(new JsonObject { ["jobId"] = b.Str("jobId"), ["action"] = "cancel", ["waitMs"] = 5000 }, "B");
        }
        return "UTF-8 streams/exit codes, recovery, hard timeouts, cancelled requests, owner-only discovery/read/cancel and cleanup of owned descendants";
    }
    private static ProcessStartInfo Worker(string code)
    {
        var info = new ProcessStartInfo("powershell.exe");
        foreach (string arg in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes("$null = [Console]::In.ReadLine(); " + code)) }) info.ArgumentList.Add(arg);
        return info;
    }
    // Windows PowerShell can take longer than one wait (10 s at most) to start on a cold machine, so read a job
    // that should finish until it does, for up to 30 s, before judging its result.
    private static async Task<JsonObject> ReadUntilFinished(ExecutionJobs jobs, JsonObject reply)
    {
        for (var clock = Stopwatch.StartNew(); reply.Bool("finished") != true && clock.ElapsedMilliseconds < 30000; )
            reply = await jobs.ReadAsync(new JsonObject { ["jobId"] = reply.Str("jobId"),
                ["waitMs"] = (int)Math.Clamp(30000 - clock.ElapsedMilliseconds, 1, 10000) }, reply.Str("agentId")!);
        return reply;
    }
    /// <summary>
    /// A read that says a job finished holds its output to the end, even when the job finishes while the read is
    /// between the job's status and its output; an agent stops reading at <c>finished: true</c>.
    /// </summary>
    public static async Task<string> JobTail()
    {
        using var jobs = new ExecutionJobs(() => Worker("[Console]::Out.Write('head'); [Threading.Thread]::Sleep(200); [Console]::Out.Write('tail')"));
        var started = await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 0 }, "test-agent");
        bool between = false;
        jobs.BetweenStatusAndOutput = async () =>
        {
            jobs.BetweenStatusAndOutput = null;
            between = true;
            var done = await ReadUntilFinished(jobs, started);
            Require(done.Bool("finished") == true, "the job did not finish: " + done.Str("summary"));
        };
        var reply = await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId") }, "test-agent");
        var rest = await jobs.ReadAsync(new JsonObject { ["jobId"] = started.Str("jobId"), ["after"] = reply.Str("cursor") }, "test-agent");
        Require(between, "the read never paused between the job's status and its output");
        Require(reply.Str("stdout") + rest.Str("stdout") == "headtail" && rest.Bool("finished") == true,
            $"output was lost: '{reply.Str("stdout")}' then '{rest.Str("stdout")}'");
        Require(reply.Bool("finished") != true || (reply.Bool("hasMoreOutput") == false && rest.Str("stdout") == "" && rest.Str("stderr") == ""),
            $"a reply said finished: true without the end of the output: it had '{reply.Str("stdout")}', and '{rest.Str("stdout")}' followed");
        return "a job that finishes during a read is reported finished only with its output to the end";
    }
    public static async Task<string> CancelledStart()
    {
        int starts = 0;
        using var jobs = new ExecutionJobs(() => { starts++; throw new InvalidOperationException("cancelled request reached the worker"); });
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        bool rejected = false;
        try { await jobs.StartAsync(new JsonObject { ["path"] = "unused-test-command", ["waitMs"] = 0 }, "test-agent", cancelled.Token); }
        catch (OperationCanceledException) { rejected = true; }
        Require(rejected && starts == 0, "an already cancelled execution request started a job");
        Require((await jobs.ReadAsync(new JsonObject { ["action"] = "list" }, "test-agent"))["jobs"] is JsonArray { Count: 0 },
            "a cancelled execution request left a job in history");
        return "already cancelled execution requests have no process or job-history side effects";
    }
    public static async Task<string> Waits()
    {
        int reads = 0;
        JsonObject Observation(bool enabled, bool truncated = false) => JsonLine.Ok(new JsonObject
        {
            ["truncated"] = truncated, ["warnings"] = new JsonArray(), ["snapshotId"] = "fresh",
            ["elements"] = new JsonArray(new JsonObject { ["automationId"] = "Save", ["enabled"] = enabled, ["name"] = "Ready" })
        });
        var args = new JsonObject { ["windowId"] = "test", ["automationId"] = "Save", ["state"] = "enabled", ["waitMs"] = 2000 };
        var result = await DesktopWait.RunAsync(args, (_, _) => Task.FromResult(Observation(++reads >= 2)), default);
        Require(result.Obj("result")?.Bool("matched") == true && reads == 2 && result.Obj("result")?.Str("snapshotId") == "fresh", "UI wait did not return the matching observation");
        args["automationId"] = "absent"; args["state"] = "missing"; args["waitMs"] = 0;
        result = await DesktopWait.RunAsync(args, (_, _) => Task.FromResult(Observation(true, true)), default);
        Require(result.Obj("result")?.Bool("matched") == false && result.Obj("result")?.Str("snapshotId") is null, "incomplete tree proved absence or returned an actionable timeout");
        Require(!result.Obj("result")!.Str("summary")!.Contains("Snapshot fresh"), "timeout summary advertised an actionable snapshot");

        // reply=match: only the controls that met the condition, still actionable, with a long page text cut around the match.
        string page = new string('a', 3000) + " Upload complete " + new string('b', 3000);
        JsonObject Page() => JsonLine.Ok(new JsonObject
        {
            ["windowId"] = "w_1", ["window"] = new JsonObject { ["title"] = "Console" },
            ["truncated"] = false, ["warnings"] = new JsonArray(), ["snapshotId"] = "s_page", ["expiresInSeconds"] = 90,
            ["elements"] = new JsonArray(Enumerable.Range(0, 200).Select(i => (JsonNode)new JsonObject
                { ["id"] = "e" + i, ["role"] = "Button", ["name"] = "Bookmark " + i, ["enabled"] = true })
                .Append(new JsonObject { ["id"] = "e200", ["role"] = "Document", ["name"] = "Console", ["text"] = page })
                .Append(new JsonObject { ["id"] = "e201", ["role"] = "Button", ["name"] = "Next", ["enabled"] = false })
                .Append(new JsonObject { ["id"] = "e202", ["role"] = "Button", ["name"] = "Next", ["enabled"] = true }).ToArray())
        });
        async Task<JsonObject> Brief(string json)
        {
            var request = JsonNode.Parse(json)!.AsObject();
            request["windowId"] = "w_1"; request["waitMs"] = 0; request["reply"] = "match";
            return (await DesktopWait.RunAsync(request, (_, _) => Task.FromResult(Page()), default)).Obj("result")!;
        }
        string Ids(JsonObject reply) => string.Join(",", reply["elements"]!.AsArray().Select(e => e!.AsObject().Str("id")));
        var brief = await Brief("{\"textContains\":\"upload complete\"}");
        string excerpt = brief["elements"]![0]!.AsObject().Str("text")!;
        Require(brief.Bool("matched") == true && Ids(brief) == "e200" && brief.Str("snapshotId") == "s_page" && brief.Int("omittedElements") == 202
            && excerpt.Contains("Upload complete") && excerpt.Length <= 402 && excerpt.StartsWith('…') && excerpt.EndsWith('…')
            && brief.Str("summary") is { Length: < 1000 } summary && summary.Contains("[e200]") && summary.Contains("Snapshot s_page")
            && summary.Contains("202 other(s)") && !summary.Contains("Bookmark"),
            "a match-only wait did not return just the matching control with its snapshot: " + brief.ToJsonString());
        Require(Ids(await Brief("{\"name\":\"Next\",\"state\":\"enabled\"}")) == "e202" && Ids(await Brief("{\"name\":\"Next\",\"state\":\"disabled\"}")) == "e201"
            && Ids(await Brief("{\"name\":\"Next\"}")) == "e201,e202", "a match-only wait returned controls that did not meet its state");
        var many = await Brief("{\"role\":\"Button\"}");
        Require(many["elements"]!.AsArray().Count == 20 && many.Int("omittedMatches") == 182 && many.Str("summary")!.Contains("182 more matching"),
            "a match-only wait with many matches was not bounded, or did not say so");
        var gone = await Brief("{\"name\":\"Absent\",\"state\":\"missing\"}");
        var unmet = await Brief("{\"name\":\"Absent\"}");
        Require(gone.Bool("matched") == true && Ids(gone) == "" && gone.Str("snapshotId") == "s_page"
            && unmet.Bool("matched") == false && Ids(unmet) == "" && unmet.Str("snapshotId") is null && !unmet.Str("summary")!.Contains("Bookmark"),
            "a match-only wait on an absent control listed other controls or offered an actionable timeout");
        var full = await DesktopWait.RunAsync(new JsonObject { ["windowId"] = "w_1", ["name"] = "Next", ["waitMs"] = 0 }, (_, _) => Task.FromResult(Page()), default);
        Require(full.Obj("result")!["elements"]!.AsArray().Count == 203 && full.Obj("result")!["omittedElements"] is null, "a wait without reply no longer returned the whole window");

        // The wait's own limit is far off, so on a busy PC it can't pass before the cancellation is noticed.
        args["waitMs"] = 30000;
        using var cancel = new CancellationTokenSource(30);
        try { await DesktopWait.RunAsync(args, async (_, token) => { await Task.Delay(10000, token); return Observation(true); }, cancel.Token); throw new InvalidOperationException("wait ignored cancellation"); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        return "fresh matching observations, match-only replies, honest timeouts, incomplete-tree refusal and cancellation";
    }
    public static string Validation()
    {
        foreach (var (tool, json) in new[] {
            ("seat_exec", "{\"path\":\"\"}"), ("seat_exec", "{\"path\":\"dotnet\",\"cwd\":\"relative\"}"),
            ("seat_exec", "{\"path\":\"dotnet\",\"waitMs\":10001}"), ("seat_exec", "{\"path\":\"dotnet\",\"env\":{\"bad=name\":\"x\"}}"),
            ("seat_job", "{}"), ("seat_job", "{\"action\":\"list\",\"jobId\":\"x\"}"), ("seat_job", "{\"jobId\":\"x\",\"after\":\"-1\"}"),
            ("seat_wait", "{\"windowId\":\"x\"}"), ("seat_wait", "{\"windowId\":\"x\",\"name\":\"OK\",\"reply\":\"short\"}"), ("seat_wait", "{\"windowId\":\"x\",\"textContains\":\"text\",\"state\":\"missing\"}") })
            Require(Tools.ValidateArguments(tool, JsonNode.Parse(json)!.AsObject()) is not null, "invalid " + tool + " accepted");
        return "execution arguments, environment, cursors and UI predicates validated before dispatch";
    }
}
