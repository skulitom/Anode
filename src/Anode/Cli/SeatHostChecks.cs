using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Anode.Core.Bridge;
using Anode.Core.Desktop;
using Anode.Core.Launch;
using Anode.Core.Util;
using Anode.Seat;

namespace Anode.Cli;

/// <summary>
/// What a seat host settles before it serves: that the daemon names its session as the seat, asked on private pipes, and that
/// it is the session's only host, on a private mutex. No seat, daemon or seat host runs, and every log line goes to a file of the check's own.
/// </summary>
internal static class SeatHostChecks
{
    private const uint Session = 3;
    private const string Silent = "The daemon did not answer", Refusal = "Refusing desktop access: the parent daemon did not verify session 3 as its child.";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string Name() => "anode-selftest-" + Guid.NewGuid().ToString("N");
    private static JsonObject Identity(int? session) => JsonLine.Ok(new JsonObject { ["session"] = session, ["parentSession"] = 1 });

    // ------------------------------------------------------------- the question

    public static async Task<string> Verification()
    {
        using var never = new CancellationTokenSource();
        try
        {
            await Task.WhenAll(Answered(), Refused("another session", Identity(2)), Refused("no session", Identity(null)), Refused("an error", JsonLine.Fail("not now")),
                AnsweredLate(), StartedLate(), Restarted(), SilentWithin(limitMs: 1000, stepMs: 200), SilentWithin(limitMs: 700, stepMs: 30_000), AskedOnce(), NeverSent());
        }
        finally { never.Cancel(); }
        Require(DesktopWorker.VerifyLimit + TimeSpan.FromSeconds(5) <= DesktopWorkerClient.Limits.Default.Start,
            "a worker asks the daemon for as long as it has to start, so the seat host would report a slow start instead");
        return "a silent, absent or restarted daemon is asked again within one total limit, or once without one; any answer stands, and silence and refusal are told apart";

        // A stand-in daemon that counts the questions; one it has no answer for stays open until the check ends.
        JsonPipeServer Daemon(string pipe, Func<int, JsonObject?> answer, StrongBox<int> asked)
        {
            var server = new JsonPipeServer(pipe, async request =>
            {
                Require(request.Str("op") == "seat.identity", "the daemon was asked something else");
                if (answer(Interlocked.Increment(ref asked.Value)) is { } reply) return reply;
                await Task.Delay(Timeout.Infinite, never.Token);
                return JsonLine.Ok();
            });
            server.Start();
            return server;
        }

        static Task<(string? Error, bool Silent, long Ms, List<string> Log)> Ask(string pipe, TimeSpan? limit, int stepMs = 5000) => Task.Run(() =>
        {
            var log = new List<string>();
            var clock = Stopwatch.StartNew();
            try
            {
                var identity = SeatIdentity.Verify(pipe, Session, limit, log.Add, stepMs);
                Require(identity.Obj("result")?.Int("parentSession") == 1, "the daemon's answer was lost");
                return ((string?)null, false, clock.ElapsedMilliseconds, log);
            }
            catch (InvalidOperationException ex) { return (ex.Message, ex is DaemonSilentException, clock.ElapsedMilliseconds, log); }
        });

        async Task Answered()
        {
            string pipe = Name();
            var asked = new StrongBox<int>();
            using var daemon = Daemon(pipe, _ => Identity(3), asked);
            var (error, _, _, log) = await Ask(pipe, TimeSpan.FromSeconds(30));
            Require(error is null && asked.Value == 1 && log.Count == 0, $"a verified session: {error}, {asked.Value} questions");
        }

        async Task Refused(string what, JsonObject answer)
        {
            string pipe = Name();
            var asked = new StrongBox<int>();
            using var daemon = Daemon(pipe, _ => (JsonObject)answer.DeepClone(), asked);
            var (error, silent, _, log) = await Ask(pipe, TimeSpan.FromSeconds(30));
            Require(error == Refusal && !silent && asked.Value == 1 && log.Count == 0, $"an answer that names {what}: {error}, {asked.Value} questions");
        }

        async Task AnsweredLate()
        {
            string pipe = Name();
            var asked = new StrongBox<int>();
            using var daemon = Daemon(pipe, n => n == 1 ? null : Identity(3), asked);
            var (error, _, _, log) = await Ask(pipe, TimeSpan.FromSeconds(30), stepMs: 1000);
            Require(error is null && asked.Value > 1, $"a daemon silent once: {error}, {asked.Value} questions");
            Require(log.SequenceEqual(["the daemon did not answer whether session 3 is its seat; asking again for up to 30 seconds"]), "the log says: " + string.Join(" | ", log));
        }

        async Task StartedLate()
        {
            string pipe = Name();
            var asked = new StrongBox<int>();
            var asking = Ask(pipe, TimeSpan.FromSeconds(30), stepMs: 200);
            await Task.Delay(700);
            using var daemon = Daemon(pipe, _ => Identity(3), asked);
            var (error, _, _, _) = await asking;
            Require(error is null, "a daemon without a pipe at first: " + error);
        }

        // The connection ends under the question, as when the daemon is restarted.
        async Task Restarted()
        {
            string pipe = Name();
            var asked = new StrongBox<int>();
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = Daemon(pipe, _ => { reached.TrySetResult(); return null; }, asked);
            var asking = Ask(pipe, TimeSpan.FromSeconds(60), stepMs: 30_000);
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            first.Dispose();
            using var second = Daemon(pipe, _ => Identity(3), asked);
            var (error, _, ms, _) = await asking;
            Require(error is null && asked.Value == 2 && ms < 20_000, $"a daemon restarted under the question: {error}, {asked.Value} questions, {ms} ms");
        }

        // In the second case one attempt could take a minute, and gets only what is left of the limit.
        async Task SilentWithin(int limitMs, int stepMs)
        {
            string pipe = Name();
            var asked = new StrongBox<int>();
            using var daemon = Daemon(pipe, _ => null, asked);
            var (error, silent, ms, _) = await Ask(pipe, TimeSpan.FromMilliseconds(limitMs), stepMs);
            Require(silent && error!.StartsWith($"{Silent} within {(limitMs == 1000 ? "1" : "0.7")} seconds whether session 3 is its seat", StringComparison.Ordinal)
                && error.Contains("PC whose CPU") && !error.Contains("did not verify"), "a silent daemon was reported as: " + error);
            Require(ms < 15_000, $"a limit of {limitMs} ms took {ms} ms and {asked.Value} questions");
        }

        async Task AskedOnce()
        {
            string pipe = Name();
            var asked = new StrongBox<int>();
            using var daemon = Daemon(pipe, _ => null, asked);
            var (error, silent, _, log) = await Ask(pipe, limit: null, stepMs: 300);
            Require(silent && error!.StartsWith(Silent + " in time", StringComparison.Ordinal) && asked.Value == 1 && log.Count == 0,
                $"a caller without a limit: {error}, {asked.Value} questions");
        }

        // A question that ran out of time before it went out is no answer either, though its connection stays open.
        async Task NeverSent()
        {
            string pipe = Name();
            using var daemon = Daemon(pipe, _ => null, new StrongBox<int>());
            using var client = await JsonPipeClient.TryConnectAsync(pipe, 30_000) ?? throw new InvalidOperationException("could not connect to the test pipe");
            var ahead = client.RequestAsync("seat.identity");
            var unsent = await client.RequestAsync("seat.identity", timeoutMs: 100);
            Require(client.IsConnected && !ahead.IsCompleted && unsent.Bool("ok") == false && !SeatIdentity.IsAnswer(unsent, client.IsConnected),
                "a question that was never sent counts as the daemon's answer: " + unsent.ToJsonString());
        }
    }

    // ------------------------------------------------------------- one host

    /// <summary>A stand-in seat host for one session's place: it says when it asks the daemon and when it may serve, then stays.</summary>
    internal static int StandIn(string place, string log, bool asking)
    {
        using var output = new StreamWriter(Console.OpenStandardOutput(), JsonLine.Utf8) { AutoFlush = true };
        using (Log.Divert(log))
        {
            using var held = SeatHost.Admit(place, Session, () =>
            {
                output.WriteLine("asking");
                if (asking) Thread.Sleep(WorkerChecks.StandInLife);
            }, out _);
            if (held is null) return 3;
            output.WriteLine("serving");
            Thread.Sleep(WorkerChecks.StandInLife);
        }
        return 0;
    }

    public static async Task<string> OneHost()
    {
        string place = $@"Local\Anode.SeatHost.selftest-{Guid.NewGuid():N}", log = Path.Combine(Path.GetTempPath(), Name() + ".log");
        var hosts = new List<Process>();
        async Task<Process> Host(string says, bool asking = false)
        {
            var info = new ProcessStartInfo(Env.ExecutablePath)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                ArgumentList = { "__worker-probe", "--place", place, "--log", log }
            };
            if (asking) info.ArgumentList.Add("--asking");
            var host = Process.Start(info) ?? throw new InvalidOperationException("the stand-in host did not start");
            hosts.Add(host);
            string said = "";
            while (said != says && await host.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)) is { } line) said = line;
            Require(said == says, $"a stand-in host said '{said}', not '{says}'. Its log: " + (File.Exists(log) ? await File.ReadAllTextAsync(log) : "none"));
            return host;
        }
        // Waits for the process itself: WaitForExitAsync returns once there is an exit code, before Windows has closed the handles.
        static void Crash(Process host)
        {
            host.Kill();
            Require(host.WaitForExit(30_000), "a stand-in host outlived its end");
        }
        try
        {
            // The first host is still asking the daemon, so it has no pipe, when the daemon starts another.
            var first = await Host("asking", asking: true);
            var second = await Host("");
            await second.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            string said = await File.ReadAllTextAsync(log);
            Require(second.ExitCode == 3 && !first.HasExited && said.Contains("WARN") && said.Contains("seat host not started: another one already runs in session 3, or is still asking"),
                $"a second host for one session ended with {second.ExitCode}; its log: {said}");
            // A crashed host's place is free, both while something still holds the mutex, which is then abandoned, and once it is gone.
            using (Mutex.OpenExisting(place)) { Crash(first); Crash(await Host("serving")); }
            Require(!SeatSlot.Exists(place), "the place of a crashed host outlived it");
            var next = await Host("serving");
            // Another channel's host has a place of its own.
            string mine = place;
            place += ".dev";
            await Host("serving");
            place = mine;
            Require(!next.HasExited, "another channel's host cost this one its place");
        }
        finally
        {
            foreach (var host in hosts) { try { host.Kill(); } catch { } host.Dispose(); }
        }
        File.Delete(log);
        return Lines(log) + "; a session has one host per channel, before it has a pipe too, and a crashed host's place is free";
    }

    /// <summary>The lines a user is asked to look for in anode.log: silence and refusal each have their own, and each frees the place.</summary>
    private static string Lines(string log)
    {
        string place = $@"Local\Anode.SeatHost.selftest-{Guid.NewGuid():N}";
        string Line(Action verify)
        {
            using (Log.Divert(log)) Require(SeatHost.Admit(place, Session, verify, out string? refusal) is null && refusal is not null, "a host that is not verified was let in");
            string text = File.ReadAllText(log);
            File.Delete(log);
            return text;
        }
        string silent = Line(() => SeatIdentity.Verify(Name(), Session, TimeSpan.FromMilliseconds(100)));
        Require(silent.Contains("ERR ") && silent.Contains("seat host gives up. The daemon did not answer within 0.1 seconds whether session 3 is its seat") && !silent.Contains("refuses to run"),
            "a host whose daemon is silent logs: " + silent);
        string refused = Line(() => throw new SeatRefusedException(Refusal));
        Require(refused.Contains("ERR ") && refused.Contains("seat host refuses to run: the parent daemon did not identify session 3 as its child") && !refused.Contains("did not answer"),
            "a host in the wrong session logs: " + refused);
        // Anything else that goes wrong has a line too: a pipe this user may not open, as an administrator's Anode has, and a taken name.
        string pipe = Name();
        var nobody = new PipeSecurity();
        nobody.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        using (NamedPipeServerStreamAcl.Create(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, nobody))
        {
            string shut = Line(() => SeatIdentity.Verify(pipe, Session, TimeSpan.FromSeconds(30)));
            Require(shut.Contains("ERR ") && shut.Contains("seat host could not ask the daemon: UnauthorizedAccessException (0x80070005). Windows refused it access to Anode"),
                "a host that may not open the daemon's pipe logs: " + shut);
        }
        string failed = Line(() => throw new IOException(@"C:\Users\someone\file is in use"));
        Require(failed.Contains("seat host could not ask the daemon: IOException (0x") && !failed.Contains("someone"), "a host whose question failed logs: " + failed);
        using (new EventWaitHandle(false, EventResetMode.ManualReset, place))
            Require(Line(() => { }).Contains("seat host could not ask the daemon: WaitHandleCannotBeOpenedException"), "a host that can't take its place left no line");
        // On another thread: a mutex lets the thread that has it take it again.
        bool free = false;
        var other = new Thread(() => { using var held = SeatHost.Admit(place, Session, () => { }, out _); free = held is not null; });
        other.Start();
        other.Join();
        Require(free, "a host that was turned away kept the place");
        return "silence, refusal and any other failure have log lines of their own";
    }
}
