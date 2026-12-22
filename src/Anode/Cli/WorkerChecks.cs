using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Anode.Core.Bridge;
using Anode.Core.Desktop;
using Anode.Core.Display;
using Anode.Core.Util;

namespace Anode.Cli;

/// <summary>
/// How the seat host keeps its desktop worker, against stand-in workers: this program again, in the <c>__worker-probe</c>
/// role, which runs the real worker's loop over stand-in work. No seat, daemon, window list, app or input is involved.
/// Also what identifying a window costs that worker, on a hidden window of the check's own.
/// </summary>
internal static class WorkerChecks
{
    private static readonly DesktopWorkerClient.Limits Patient = DesktopWorkerClient.Limits.Default;
    private static readonly DisplayMode Display = new(1920, 1080, 100);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    // ---------------------------------------------------------------- the stand-in

    [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);

    /// <summary>The stand-in worker, or with <c>--host</c> a stand-in seat host whose worker is stuck in a request.</summary>
    internal static int Probe(string[] args)
    {
        var options = new Args(args);
        if (options.Flag("host")) return StandInHost();
        if (options.Value("place") is { } place) return SeatHostChecks.StandIn(place, options.Value("log")!, options.Flag("asking"));
        void Verify()
        {
            Thread.Sleep(options.Int("start-ms") ?? 0);
            if (options.Flag("refuse")) throw new InvalidOperationException("Refusing desktop access in this check.");
        }
        JsonObject Work(JsonObject request)
        {
            string value = request.Str("value") ?? "";
            if (options.Value("record") is { } record) File.AppendAllText(record, $"{value} {Environment.ProcessId}\n");
            if (value == "hang") Thread.Sleep(Timeout.Infinite);
            if (value == "end") Environment.Exit(3);
            if (value == "fail") throw new InvalidOperationException("The stand-in refused this request.");
            return new JsonObject
            {
                ["value"] = value, ["pid"] = Environment.ProcessId, ["apartment"] = Thread.CurrentThread.GetApartmentState().ToString(),
                ["dpiAwareness"] = GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext())
            };
        }
        if (!options.Flag("repeat") && options.Int("take-ms") is null) return DesktopWorker.Run(Verify, Work);
        using var output = new StreamWriter(Console.OpenStandardOutput(), JsonLine.Utf8) { AutoFlush = true };
        using var input = new StreamReader(Console.OpenStandardInput(), JsonLine.Utf8);
        if (!options.Flag("repeat")) return DesktopWorker.Serve(new LateReader(input, options.Int("take-ms")!.Value), output, Verify, Work);
        // A worker that answers its second request with its first reply again.
        output.WriteLine(JsonLine.Ok().ToJsonString());
        JsonObject? first = null;
        while (input.ReadLine() is { } line)
        {
            var message = JsonLine.Parse(line)!;
            output.WriteLine(new JsonObject { ["taken"] = message.Int("id") }.ToJsonString());
            if (first is null)
            {
                first = JsonLine.Ok(Work(message.Obj("request")!));
                first["id"] = message.Int("id");
            }
            output.WriteLine(first.ToJsonString());
        }
        return 0;
    }

    /// <summary>A worker the PC gives no time to: it takes each request late.</summary>
    private sealed class LateReader(TextReader input, int milliseconds) : TextReader
    {
        public override string? ReadLine()
        {
            Thread.Sleep(milliseconds);
            return input.ReadLine();
        }
    }

    private static int StandInHost()
    {
        var client = new DesktopWorkerClient(Worker(), Patient, () => Display);
        int pid = Pid(client.CallAsync(Request("windows", "first"), default).GetAwaiter().GetResult());
        using var output = new StreamWriter(Console.OpenStandardOutput(), JsonLine.Utf8) { AutoFlush = true };
        output.WriteLine(pid);
        client.CallAsync(Request("observe", "hang"), default).GetAwaiter().GetResult();
        return 0;
    }

    private static Func<ProcessStartInfo> Worker(params string[] options) => () =>
    {
        var info = new ProcessStartInfo(Env.ExecutablePath) { ArgumentList = { "__worker-probe" } };
        foreach (string option in options) info.ArgumentList.Add(option);
        return info;
    };

    private static JsonObject Request(string op, string value) => new() { ["op"] = op, ["value"] = value };
    private static int Pid(JsonObject reply) => reply.Int("pid") ?? throw new InvalidOperationException("the stand-in gave no process ID");

    /// <summary>Asks and requires the answer to be this request's own.</summary>
    private static async Task<int> Ask(DesktopWorkerClient client, string op, string value)
    {
        var reply = await client.CallAsync(Request(op, value), default);
        Require(reply.Str("value") == value, $"'{value}' was answered with '{reply.Str("value")}'");
        return Pid(reply);
    }

    private static async Task<T> Fails<T>(Task<JsonObject> call, string what) where T : Exception
    {
        try { await call; }
        catch (T error) { return error; }
        throw new InvalidOperationException(what + " was answered");
    }

    private static async Task Ended(Process worker, string when)
    {
        using var limit = new CancellationTokenSource(5000);
        try { await worker.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException) { throw new InvalidOperationException("the worker was left running " + when); }
    }

    /// <summary>The same for a worker known by its ID only, which may have ended already.</summary>
    private static async Task Gone(int pid, string when)
    {
        Process worker;
        try { worker = Process.GetProcessById(pid); }
        catch (ArgumentException) { return; }
        using (worker) await Ended(worker, when);
    }

    // ------------------------------------------------------------------ the checks

    public static async Task<string> Reuse()
    {
        await Task.WhenAll(Kept(), Idle(), IdleBehindWindowAction(), Refused());
        return "one verified worker serves request after request on an MTA thread in physical pixels, a window action has its own, and an idle, "
            + "used-up or old-display worker is replaced";

        static async Task Kept()
        {
            var display = Display;
            using var client = new DesktopWorkerClient(Worker(), Patient with { Requests = 5 }, () => display);
            var reply = await client.CallAsync(Request("windows", "one"), default);
            Require(reply.Str("apartment") == "MTA" && reply.Int("dpiAwareness") == 2,
                $"requests ran on a {reply.Str("apartment")} thread with DPI awareness {reply.Int("dpiAwareness")}, not MTA and per monitor (2)");
            int pid = Pid(reply);
            using var worker = Process.GetProcessById(pid);
            Require(await Ask(client, "observe", "two") == pid, "a second request paid for another worker");
            var refusal = await Fails<InvalidOperationException>(client.CallAsync(Request("element", "fail"), default), "a refused action");
            Require(refusal.Message == "The stand-in refused this request.", "the worker's own error was lost: " + refusal.Message);
            int once = await Ask(client, "window", "raise");
            Require(once != pid, "a window action ran in the shared worker");
            await Gone(once, "after its window action");
            Require(await Ask(client, "capabilities", "three") == pid && await Ask(client, "observe", "four") == pid,
                "a refused request or a window action cost the shared worker");
            // That was its fifth request.
            await Ended(worker, "after the last request it may serve");
            int next = await Ask(client, "windows", "five");
            Require(next != pid, "a used-up worker answered");
            using var old = Process.GetProcessById(next);
            display = Display with { Scale = 150 };
            Require(await Ask(client, "windows", "six") != next, "a worker from before a display change answered");
            await Ended(old, "after a display change");
        }

        static async Task Idle()
        {
            using var client = new DesktopWorkerClient(Worker(), Patient with { Idle = TimeSpan.FromMilliseconds(200) }, () => Display);
            int pid = await Ask(client, "windows", "before");
            await Gone(pid, "while nothing asked for it");
            Require(await Ask(client, "windows", "after") != pid, "an idle worker was not replaced");
        }

        // The idle time passes while a window action, which has a worker of its own, holds the gate.
        static async Task IdleBehindWindowAction()
        {
            var limits = Patient with { Idle = TimeSpan.FromMilliseconds(300), Work = TimeSpan.FromSeconds(1.5) };
            using var client = new DesktopWorkerClient(Worker(), limits, () => Display);
            int pid = await Ask(client, "windows", "before");
            await Fails<TimeoutException>(client.CallAsync(Request("window", "hang"), default), "a hung window action");
            await Gone(pid, "after its idle time passed during a window action");
        }

        static async Task Refused()
        {
            string record = Path.Combine(Path.GetTempPath(), $"anode-selftest-{Guid.NewGuid():N}.txt");
            using var client = new DesktopWorkerClient(Worker("--refuse", "--record", record), Patient, () => Display);
            var error = await Fails<InvalidOperationException>(client.CallAsync(Request("windows", "never"), default), "an unverified worker");
            Require(error.Message == "Refusing desktop access in this check." && !File.Exists(record), "an unverified worker was given a request");
        }
    }

    public static async Task<string> Deadline()
    {
        var limits = Patient with { Work = TimeSpan.FromSeconds(1.5) };
        await Task.WhenAll(
            Hung("observe", "accessibility provider", null),
            Hung("windows", "Listing the seat's windows", "accessibility"),
            Hung("capabilities", "Reading what the seat can do", "accessibility"),
            Hung("element", "may already", "accessibility"),
            Hung("window", "may already", "accessibility"),
            GivenUp(), GivenUpBeforeSending(), Died(), Repeated());
        return "a hung request ends its worker, names what ran out and a busy PC, and is not sent again; the next request gets its own answer from "
            + "a new worker, also after a caller gave up, a worker died or an earlier reply came back";

        async Task Hung(string op, string says, string? never)
        {
            string record = Path.Combine(Path.GetTempPath(), $"anode-selftest-{Guid.NewGuid():N}.txt");
            try
            {
                using var client = new DesktopWorkerClient(Worker("--record", record), limits, () => Display);
                int before = await Ask(client, "windows", "before");
                var error = await Fails<TimeoutException>(client.CallAsync(Request(op, "hang"), default), $"a hung {op} request");
                Require(error.Message.Contains(says) && error.Message.Contains("1.5 seconds") && error.Message.Contains("PC whose CPU")
                    && (never is null || !error.Message.Contains(never)), $"a hung {op} request says: {error.Message}");
                int after = await Ask(client, "observe", "after");
                var ran = (await File.ReadAllLinesAsync(record)).Select(line => line.Split(' ')).Select(line => (Value: line[0], Pid: int.Parse(line[1]))).ToArray();
                Require(ran.Select(request => request.Value).SequenceEqual(["before", "hang", "after"]),
                    $"around a hung {op} request the workers ran: {string.Join(", ", ran.Select(request => request.Value))}");
                await Gone(ran[1].Pid, $"after a hung {op} request");
                // Only a window action hangs in a worker of its own.
                Require((ran[1].Pid != before) == (op == "window") && (after == before) == (op == "window"), $"the wrong worker served or followed a hung {op} request");
            }
            finally { File.Delete(record); }
        }

        async Task GivenUp()
        {
            using var client = new DesktopWorkerClient(Worker(), Patient, () => Display);
            using var worker = Process.GetProcessById(await Ask(client, "windows", "before"));
            using var cancel = new CancellationTokenSource(300);
            await Fails<OperationCanceledException>(client.CallAsync(Request("observe", "hang"), cancel.Token), "a cancelled request");
            await Ended(worker, "after its caller gave up");
            await Ask(client, "observe", "after");
        }

        // The display is looked at between getting the gate and sending, so the caller gives up exactly there.
        static async Task GivenUpBeforeSending()
        {
            string record = Path.Combine(Path.GetTempPath(), $"anode-selftest-{Guid.NewGuid():N}.txt");
            try
            {
                using var cancel = new CancellationTokenSource();
                bool giveUp = false;
                using var client = new DesktopWorkerClient(Worker("--record", record), Patient, () => { if (giveUp) cancel.Cancel(); return Display; });
                int pid = await Ask(client, "windows", "before");
                giveUp = true;
                await Fails<OperationCanceledException>(client.CallAsync(Request("element", "given up"), cancel.Token), "a cancelled action");
                Require(await Ask(client, "observe", "after") == pid, "a caller that gave up before its request was sent cost the worker");
                string[] ran = await File.ReadAllLinesAsync(record);
                Require(ran.Length == 2, "an action was sent after its caller gave up: " + string.Join(", ", ran));
            }
            finally { File.Delete(record); }
        }

        static async Task Died()
        {
            using var client = new DesktopWorkerClient(Worker(), Patient, () => Display);
            var action = await Fails<InvalidOperationException>(client.CallAsync(Request("element", "end"), default), "an action whose worker ended");
            Require(action.Message.Contains("may already"), "an action whose worker ended was reported as not done: " + action.Message);
            var look = await Fails<InvalidOperationException>(client.CallAsync(Request("windows", "end"), default), "a look whose worker ended");
            Require(look.Message.Contains("Try again") && !look.Message.Contains("may already"), "a look whose worker ended says: " + look.Message);
            // One that ends between requests costs nothing.
            using (var idle = Process.GetProcessById(await Ask(client, "windows", "before")))
            {
                idle.Kill();
                await Ended(idle, "after it was killed");
            }
            await Ask(client, "element", "after");
        }

        static async Task Repeated()
        {
            using var client = new DesktopWorkerClient(Worker("--repeat"), Patient, () => Display);
            int pid = await Ask(client, "windows", "first");
            await Fails<InvalidOperationException>(client.CallAsync(Request("windows", "second"), default), "a request, with an earlier request's reply,");
            Require(await Ask(client, "windows", "third") != pid, "a worker that answered out of turn was asked again");
        }
    }

    public static async Task<string> Start()
    {
        await Task.WhenAll(Slow(), SeparateClocks(), NeverTaken(), Joined());
        return "starting, taking the request and working have a limit and an error each; a start outlives the caller that gave up on it";

        static async Task Slow()
        {
            string record = Path.Combine(Path.GetTempPath(), $"anode-selftest-{Guid.NewGuid():N}.txt");
            using var client = new DesktopWorkerClient(Worker("--start-ms", "60000", "--record", record), Patient with { Start = TimeSpan.FromMilliseconds(500) }, () => Display);
            var error = await Fails<TimeoutException>(client.CallAsync(Request("element", "never"), default), "a worker that never became ready");
            Require(error.Message.Contains("did not start within 0.5 seconds, so nothing was sent") && error.Message.Contains("PC whose CPU")
                && !error.Message.Contains("may already") && !File.Exists(record), "a slow start says: " + error.Message);
        }

        // 1.2 s to start and 1.2 s to take the request, neither on the clock of the work, which has 1 s.
        static async Task SeparateClocks()
        {
            using var client = new DesktopWorkerClient(Worker("--start-ms", "1200", "--take-ms", "1200"), Patient with { Work = TimeSpan.FromSeconds(1) }, () => Display);
            await Ask(client, "observe", "late");
        }

        static async Task NeverTaken()
        {
            using var client = new DesktopWorkerClient(Worker("--take-ms", "60000"), Patient with { Take = TimeSpan.FromMilliseconds(500) }, () => Display);
            var look = await Fails<TimeoutException>(client.CallAsync(Request("observe", "never"), default), "a request nobody took");
            Require(look.Message.Contains("did not take the request within 0.5 seconds") && look.Message.Contains("PC whose CPU")
                && !look.Message.Contains("accessibility"), "a request nobody took says: " + look.Message);
            var action = await Fails<TimeoutException>(client.CallAsync(Request("element", "never"), default), "an action nobody took");
            Require(action.Message.Contains("may already"), "an action that was sent was reported as not done: " + action.Message);
        }

        static async Task Joined()
        {
            int starts = 0;
            var worker = Worker("--start-ms", "1000");
            using var client = new DesktopWorkerClient(() => { Interlocked.Increment(ref starts); return worker(); }, Patient, () => Display);
            using var cancel = new CancellationTokenSource(300);
            await Fails<OperationCanceledException>(client.CallAsync(Request("observe", "given up"), cancel.Token), "a request given up during the start");
            await Ask(client, "observe", "next");
            Require(starts == 1, $"a start its caller gave up on was thrown away: {starts} starts");
        }
    }

    /// <summary>
    /// A window list identifies each window three times, so it must not list every process on the PC for each, as
    /// Process.SessionId does: that took a list of 33 windows to 1.9 seconds. Compared with that call, not with a clock,
    /// because both slow down on a busy PC. The window is this process's own and never shown.
    /// </summary>
    public static string IdentityCost()
    {
        var window = new NativeWindow();
        window.CreateHandle(new CreateParams { Caption = "Anode window identity check", Style = unchecked((int)0x80000000) }); // WS_POPUP
        try
        {
            var target = WindowAccess.Identify(window.Handle);
            Require(target.Pid == Environment.ProcessId && target.Handle == window.Handle.ToInt64(), "this process's own window was identified as another's");
            double identify = Fastest(() => WindowAccess.Identify(window.Handle));
            double listing = Fastest(() => { using var process = Process.GetProcessById(Environment.ProcessId); _ = process.SessionId; });
            Require(identify < listing / 2, $"identifying one window takes {identify:0.00} ms, as long as listing every process ({listing:0.00} ms)");
            return $"identifying a window reads its own process only ({identify:0.00} ms; listing every process takes {listing:0.00} ms)";
        }
        finally { window.DestroyHandle(); }

        static double Fastest(Action step) => Enumerable.Range(0, 20).Min(_ =>
        {
            long started = Stopwatch.GetTimestamp();
            step();
            return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        });
    }

    /// <summary>A stand-in host is killed while its worker is stuck in a request and so can't notice its input closing.</summary>
    public static async Task<string> EndsWithHost()
    {
        var info = Worker("--host")();
        info.UseShellExecute = false; info.CreateNoWindow = true;
        info.RedirectStandardOutput = info.RedirectStandardInput = true;
        using var host = Process.Start(info) ?? throw new InvalidOperationException("the stand-in host did not start");
        Process? worker = null;
        try
        {
            string line = await host.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)) ?? "";
            worker = Process.GetProcessById(int.Parse(line, System.Globalization.CultureInfo.InvariantCulture));
            _ = worker.Handle;
            await Task.Delay(300); // Into its second request, which never ends.
            Require(!worker.HasExited, "the worker ended before its host, so the check proves nothing");
            host.Kill();
            await Ended(worker, "after its host was killed");
            return "a worker stuck in an app ends when its seat host is killed";
        }
        finally
        {
            foreach (var process in new[] { host, worker })
                try { process?.Kill(); } catch { }
            worker?.Dispose();
        }
    }
}
