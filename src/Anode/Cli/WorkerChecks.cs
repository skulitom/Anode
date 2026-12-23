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
    /// <summary>How long a check may take on the slowest PC; nothing waits this long when it passes.</summary>
    private static readonly TimeSpan Room = TimeSpan.FromMinutes(2);
    /// <summary>When a stand-in host ends by itself, should the self-test be killed. Workers end with their host's job.</summary>
    internal static readonly TimeSpan StandInLife = TimeSpan.FromMinutes(2);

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
        if (options.Flag("host")) return StandInHost(options.Value("record")!);
        if (options.Value("place") is { } place) return SeatHostChecks.StandIn(place, options.Value("log")!, options.Flag("asking"));
        void Verify()
        {
            Await(options.Value("start-on"));
            if (options.Flag("refuse")) throw new InvalidOperationException("Refusing desktop access in this check.");
        }
        JsonObject Work(JsonObject request)
        {
            string value = request.Str("value") ?? "";
            if (options.Value("record") is { } record) File.AppendAllText(record, $"{value} {Environment.ProcessId}\n");
            if (value == "hang") Thread.Sleep(Timeout.Infinite);
            if (value == "end") Environment.Exit(3);
            if (value == "held up") DesktopWorker.HeldUp = true;
            if (value == "fail") throw new InvalidOperationException("The stand-in refused this request.");
            return new JsonObject
            {
                ["value"] = value, ["pid"] = Environment.ProcessId, ["apartment"] = Thread.CurrentThread.GetApartmentState().ToString(),
                ["dpiAwareness"] = GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext())
            };
        }
        if (!options.Flag("repeat") && options.Value("take-on") is null) return DesktopWorker.Run(Verify, Work);
        using var output = new StreamWriter(Console.OpenStandardOutput(), JsonLine.Utf8) { AutoFlush = true };
        using var input = new StreamReader(Console.OpenStandardInput(), JsonLine.Utf8);
        if (!options.Flag("repeat")) return DesktopWorker.Serve(new LateReader(input, options.Value("take-on")!), output, Verify, Work);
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

    /// <summary>Waits for the check's signal of this name, if there is one.</summary>
    private static void Await(string? signal)
    {
        if (signal is null) return;
        using var given = EventWaitHandle.OpenExisting(signal);
        given.WaitOne();
    }

    /// <summary>A worker the PC gives no time to: it takes no request before the check's signal.</summary>
    private sealed class LateReader(TextReader input, string signal) : TextReader
    {
        public override string? ReadLine()
        {
            Await(signal);
            return input.ReadLine();
        }
    }

    private static int StandInHost(string record)
    {
        // Its worker stays stuck for as long as this host lives.
        var client = new DesktopWorkerClient(Worker("--record", record), Patient with { Work = TimeSpan.FromHours(1) }, () => Display);
        int pid = Pid(client.CallAsync(Request("windows", "first"), default).GetAwaiter().GetResult());
        var stuck = client.CallAsync(Request("observe", "hang"), default);
        Running(record, "hang").GetAwaiter().GetResult();
        using var output = new StreamWriter(Console.OpenStandardOutput(), JsonLine.Utf8) { AutoFlush = true };
        output.WriteLine(pid);
        stuck.Wait(StandInLife);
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
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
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

    private static string Record() => Path.Combine(Path.GetTempPath(), $"anode-selftest-{Guid.NewGuid():N}.txt");
    private static EventWaitHandle Signal(out string name) => new(false, EventResetMode.ManualReset, name = $@"Local\anode-selftest-{Guid.NewGuid():N}");

    /// <summary>What the stand-in workers have begun, in order: a request's value and the worker's process ID.</summary>
    private static (string Value, int Pid)[] Ran(string record)
    {
        if (!File.Exists(record)) return [];
        // A worker may be writing: neither side may keep the other out.
        using var reader = new StreamReader(new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.LastIndexOf(' ') is var at
            && int.TryParse(line[(at + 1)..], out int pid) ? (line[..at], pid) : (line, 0)).ToArray();
    }

    /// <summary>Waits until a worker has begun this request, however long the PC takes to get there.</summary>
    private static async Task Running(string record, string value)
    {
        for (var waited = Stopwatch.StartNew(); !Ran(record).Any(request => request.Value == value); await Task.Delay(10))
            Require(waited.Elapsed < TimeSpan.FromSeconds(60), $"no worker began '{value}'");
    }

    /// <summary>
    /// A clock that stands still until a check lets a limit run out, and it does so only when the client is waiting for that
    /// limit. So the checks use the product's own limits, wait for none of them, and can't fail because the PC is slow.
    /// </summary>
    private sealed class HeldClock : TimeProvider
    {
        private readonly List<Timer> _timers = new();
        private TimeSpan _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() { lock (_timers) return _now.Ticks; }
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, () => callback(state));
            timer.Change(dueTime, period);
            return timer;
        }

        /// <summary>Returns once something waits for exactly this long from now.</summary>
        public Task Waiting(TimeSpan limit) => Until(limit, waiting: true);

        /// <summary>
        /// Returns once nothing does. An answered request drops its limit only just after its answer, and while time stands
        /// still that limit can't be told from the next request's.
        /// </summary>
        public Task Dropped(TimeSpan limit) => Until(limit, waiting: false);

        private async Task Until(TimeSpan limit, bool waiting)
        {
            for (var waited = Stopwatch.StartNew(); ; await Task.Delay(10))
            {
                lock (_timers) if (_timers.Any(timer => timer.Due == _now + limit) == waiting) return;
                Require(waited.Elapsed < TimeSpan.FromSeconds(60), $"{(waiting ? "nothing waited" : "something still waited")} for a limit of {limit.TotalSeconds} seconds");
            }
        }

        public void Pass(TimeSpan time)
        {
            Timer[] due;
            lock (_timers)
            {
                _now += time;
                due = _timers.Where(timer => timer.Due <= _now).OrderBy(timer => timer.Due).ToArray();
                foreach (var timer in due) _timers.Remove(timer);
            }
            foreach (var timer in due) timer.Fire();
        }

        public async Task RunOut(TimeSpan limit)
        {
            await Waiting(limit);
            Pass(limit);
        }

        private sealed class Timer(HeldClock clock, Action fire) : ITimer
        {
            public TimeSpan Due { get; private set; }
            public void Fire() => fire();
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (clock._timers)
                {
                    clock._timers.Remove(this);
                    if (dueTime == Timeout.InfiniteTimeSpan) return true;
                    Due = clock._now + dueTime;
                    clock._timers.Add(this);
                }
                return true;
            }
            public void Dispose() => Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            public ValueTask DisposeAsync() { Dispose(); return default; }
        }
    }

    // ------------------------------------------------------------------ the checks

    public static async Task<string> Reuse()
    {
        await Task.WhenAll(Kept(), Idle(), IdleBehindWindowAction(), Refused()).WaitAsync(Room);
        return "one verified worker serves request after request on an MTA thread in physical pixels, a window action has its own, and an idle, "
            + "used-up, old-display or held-up worker is replaced";

        static async Task Kept()
        {
            var display = Display;
            using var client = new DesktopWorkerClient(Worker(), Patient with { Requests = 5, Time = new HeldClock() }, () => display);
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
            int held = await Ask(client, "element", "held up");
            Require(await Ask(client, "windows", "seven") != held, "a worker that an app still held up answered again");
        }

        static async Task Idle()
        {
            var clock = new HeldClock();
            using var client = new DesktopWorkerClient(Worker(), Patient with { Time = clock }, () => Display);
            int pid = await Ask(client, "windows", "before");
            await clock.RunOut(Patient.Idle);
            await Gone(pid, "while nothing asked for it");
            Require(await Ask(client, "windows", "after") != pid, "an idle worker was not replaced");
        }

        // The idle time passes while a window action, which has a worker of its own, holds the gate.
        static async Task IdleBehindWindowAction()
        {
            var clock = new HeldClock();
            TimeSpan idle = TimeSpan.FromSeconds(8), rest = Patient.Work - idle;
            using var client = new DesktopWorkerClient(Worker(), Patient with { Idle = idle, Take = Patient.Take * 2, Time = clock }, () => Display);
            int pid = await Ask(client, "windows", "before");
            await clock.Waiting(idle);
            await clock.Dropped(Patient.Work);
            var hung = client.CallAsync(Request("window", "hang"), default);
            await clock.Waiting(Patient.Work);
            clock.Pass(idle);
            clock.Pass(rest);
            await Fails<TimeoutException>(hung, "a hung window action");
            await clock.RunOut(idle);
            await Gone(pid, "after its idle time passed during a window action");
        }

        static async Task Refused()
        {
            string record = Record();
            using var client = new DesktopWorkerClient(Worker("--refuse", "--record", record), Patient with { Time = new HeldClock() }, () => Display);
            var error = await Fails<InvalidOperationException>(client.CallAsync(Request("windows", "never"), default), "an unverified worker");
            Require(error.Message == "Refusing desktop access in this check." && !File.Exists(record), "an unverified worker was given a request");
        }
    }

    public static async Task<string> Deadline()
    {
        await Task.WhenAll(
            Hung("observe", "accessibility provider", null),
            Hung("windows", "Listing the seat's windows", "accessibility"),
            Hung("capabilities", "Reading what the seat can do", "accessibility"),
            Hung("element", "may already", "accessibility"),
            Hung("window", "may already", "accessibility"),
            GivenUp(), GivenUpBeforeSending(), Died(), Repeated()).WaitAsync(Room);
        return "a hung request ends its worker, names what ran out and a busy PC, and is not sent again; the next request gets its own answer from "
            + "a new worker, also after a caller gave up, a worker died or an earlier reply came back";

        static async Task Hung(string op, string says, string? never)
        {
            string record = Record();
            try
            {
                var clock = new HeldClock();
                // Taking has another limit here, so that the one that runs out is known to be the work's.
                using var client = new DesktopWorkerClient(Worker("--record", record), Patient with { Take = Patient.Take * 2, Time = clock }, () => Display);
                int before = await Ask(client, "windows", "before");
                await clock.Dropped(Patient.Work);
                var hung = client.CallAsync(Request(op, "hang"), default);
                await Running(record, "hang");
                await clock.RunOut(Patient.Work);
                var error = await Fails<TimeoutException>(hung, $"a hung {op} request");
                Require(error.Message.Contains(says) && error.Message.Contains("10 seconds") && error.Message.Contains("PC whose CPU")
                    && (never is null || !error.Message.Contains(never)), $"a hung {op} request says: {error.Message}");
                int after = await Ask(client, "observe", "after");
                var ran = Ran(record);
                Require(ran.Select(request => request.Value).SequenceEqual(["before", "hang", "after"]),
                    $"around a hung {op} request the workers ran: {string.Join(", ", ran.Select(request => request.Value))}");
                await Gone(ran[1].Pid, $"after a hung {op} request");
                // Only a window action hangs in a worker of its own.
                Require((ran[1].Pid != before) == (op == "window") && (after == before) == (op == "window"), $"the wrong worker served or followed a hung {op} request");
            }
            finally { File.Delete(record); }
        }

        static async Task GivenUp()
        {
            string record = Record();
            try
            {
                using var client = new DesktopWorkerClient(Worker("--record", record), Patient with { Time = new HeldClock() }, () => Display);
                using var worker = Process.GetProcessById(await Ask(client, "windows", "before"));
                using var cancel = new CancellationTokenSource();
                var hung = client.CallAsync(Request("observe", "hang"), cancel.Token);
                await Running(record, "hang");
                cancel.Cancel();
                await Fails<OperationCanceledException>(hung, "a cancelled request");
                await Ended(worker, "after its caller gave up");
                await Ask(client, "observe", "after");
            }
            finally { File.Delete(record); }
        }

        // The display is looked at between getting the gate and sending, so the caller gives up exactly there.
        static async Task GivenUpBeforeSending()
        {
            string record = Record();
            try
            {
                using var cancel = new CancellationTokenSource();
                bool giveUp = false;
                using var client = new DesktopWorkerClient(Worker("--record", record), Patient with { Time = new HeldClock() }, () => { if (giveUp) cancel.Cancel(); return Display; });
                int pid = await Ask(client, "windows", "before");
                giveUp = true;
                await Fails<OperationCanceledException>(client.CallAsync(Request("element", "given up"), cancel.Token), "a cancelled action");
                Require(await Ask(client, "observe", "after") == pid, "a caller that gave up before its request was sent cost the worker");
                var ran = Ran(record);
                Require(ran.Length == 2, "an action was sent after its caller gave up: " + string.Join(", ", ran));
            }
            finally { File.Delete(record); }
        }

        static async Task Died()
        {
            using var client = new DesktopWorkerClient(Worker(), Patient with { Time = new HeldClock() }, () => Display);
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
            using var client = new DesktopWorkerClient(Worker("--repeat"), Patient with { Time = new HeldClock() }, () => Display);
            int pid = await Ask(client, "windows", "first");
            await Fails<InvalidOperationException>(client.CallAsync(Request("windows", "second"), default), "a request, with an earlier request's reply,");
            Require(await Ask(client, "windows", "third") != pid, "a worker that answered out of turn was asked again");
        }
    }

    public static async Task<string> Start()
    {
        await Task.WhenAll(Slow(), SeparateClocks(), NeverTaken(), Joined()).WaitAsync(Room);
        return "starting, taking the request and working have a limit and an error each; a start outlives the caller that gave up on it";

        static async Task Slow()
        {
            string record = Record();
            using var never = Signal(out string signal);
            var clock = new HeldClock();
            using var client = new DesktopWorkerClient(Worker("--start-on", signal, "--record", record), Patient with { Time = clock }, () => Display);
            var asked = client.CallAsync(Request("element", "never"), default);
            await clock.RunOut(Patient.Start);
            var error = await Fails<TimeoutException>(asked, "a worker that never became ready");
            Require(error.Message.Contains("did not start within 30 seconds, so nothing was sent") && error.Message.Contains("PC whose CPU")
                && !error.Message.Contains("may already") && !File.Exists(record), "a slow start says: " + error.Message);
        }

        // A start and a take that use all but a second of their limits leave the work the whole of its own, which is shorter.
        static async Task SeparateClocks()
        {
            TimeSpan take = Patient.Take * 2, second = TimeSpan.FromSeconds(1);
            using var starts = Signal(out string start);
            using var takes = Signal(out string takeOn);
            var clock = new HeldClock();
            using var client = new DesktopWorkerClient(Worker("--start-on", start, "--take-on", takeOn), Patient with { Take = take, Time = clock }, () => Display);
            var asked = client.CallAsync(Request("observe", "late"), default);
            await clock.Waiting(Patient.Start);
            clock.Pass(Patient.Start - second);
            starts.Set();
            await clock.Waiting(take);
            clock.Pass(take - second);
            takes.Set();
            Require((await asked).Str("value") == "late", "a request that was started and taken late was not answered");
        }

        static async Task NeverTaken()
        {
            using var never = Signal(out string signal);
            var clock = new HeldClock();
            using var client = new DesktopWorkerClient(Worker("--take-on", signal), Patient with { Work = Patient.Work * 2, Time = clock }, () => Display);
            var look = client.CallAsync(Request("observe", "never"), default);
            await clock.RunOut(Patient.Take);
            var unseen = await Fails<TimeoutException>(look, "a request nobody took");
            Require(unseen.Message.Contains("did not take the request within 10 seconds") && unseen.Message.Contains("PC whose CPU")
                && !unseen.Message.Contains("accessibility"), "a request nobody took says: " + unseen.Message);
            var action = client.CallAsync(Request("element", "never"), default);
            await clock.RunOut(Patient.Take);
            var uncertain = await Fails<TimeoutException>(action, "an action nobody took");
            Require(uncertain.Message.Contains("may already"), "an action that was sent was reported as not done: " + uncertain.Message);
        }

        static async Task Joined()
        {
            int starts = 0;
            using var ready = Signal(out string signal);
            var worker = Worker("--start-on", signal);
            var clock = new HeldClock();
            using var client = new DesktopWorkerClient(() => { Interlocked.Increment(ref starts); return worker(); }, Patient with { Time = clock }, () => Display);
            using var cancel = new CancellationTokenSource();
            var first = client.CallAsync(Request("observe", "given up"), cancel.Token);
            await clock.Waiting(Patient.Start);
            cancel.Cancel();
            await Fails<OperationCanceledException>(first, "a request given up during the start");
            ready.Set();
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
        string record = Record();
        var info = Worker("--host", "--record", record)();
        info.UseShellExecute = false; info.CreateNoWindow = true;
        info.RedirectStandardOutput = info.RedirectStandardInput = true;
        using var host = Process.Start(info) ?? throw new InvalidOperationException("the stand-in host did not start");
        Process? worker = null;
        try
        {
            // It names its worker once that is stuck in its second request.
            string line = await host.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)) ?? "";
            worker = Process.GetProcessById(int.Parse(line, System.Globalization.CultureInfo.InvariantCulture));
            _ = worker.Handle;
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
            File.Delete(record);
        }
    }
}
