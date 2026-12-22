using System.Diagnostics;
using System.Text.Json.Nodes;
using Anode.Core.Agents;
using Anode.Core.Bridge;
using Anode.Mcp;

namespace Anode.Cli;

internal static class AgentChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static JsonObject Lease(string agent, string action, string? token = null) => new JsonObject
    {
        ["op"] = "lease", ["agentId"] = agent, ["action"] = action
    }.WithToken(token);

    private static JsonObject WithToken(this JsonObject request, string? token)
    {
        if (token is not null) request["leaseToken"] = token;
        return request;
    }

    private static JsonObject Input(string agent, string token, string text = "test") => new()
    {
        ["op"] = "input.text", ["agentId"] = agent, ["leaseToken"] = token, ["text"] = text
    };

    public static async Task<string> Ownership()
    {
        long now = 0;
        int invalidations = 0, actions = 0;
        string? cancelledOwner = null;
        var lease = new DesktopLease(() => invalidations++, owner => { cancelledOwner = owner; return 2; }, () => now);
        Task<JsonObject> Dispatch(JsonObject _, CancellationToken token) { actions++; return Task.FromResult(JsonLine.Ok()); }
        Task<JsonObject> Call(JsonObject request) => lease.HandleAsync(request, Dispatch);
        string Token(JsonObject result) => result.Obj("result")!.Str("leaseToken")!;

        var malformed = Lease("A", "acquire"); malformed["ttlSeconds"] = 1;
        Require((await Call(malformed)).Bool("ok") == false, "invalid lease lifetime was accepted");
        var first = await Call(Lease("A", "acquire"));
        string token = Token(first);
        Require(first.Bool("ok") == true && token.Length > 20, "acquire returned no fencing token");
        Require(Token(await Call(Lease("A", "acquire"))) == token, "uncertain acquire could not be recovered");
        Require((await Call(Lease("B", "status"))).Obj("result")?.Str("leaseToken") is null, "status exposed another agent's token");
        Require((await Call(Lease("B", "acquire"))).Str("errorCode") == "seat_busy", "second agent acquired an owned desktop");
        Require((await Call(Input("B", token))).Bool("ok") == false && actions == 0, "another agent's input executed");
        Require((await Call(Input("A", token))).Bool("ok") == true && actions == 1, "owner could not act");
        now = 100000;
        var renewal = Lease("A", "renew", token); renewal["ttlSeconds"] = 10;
        Require((await Call(renewal)).Bool("ok") == true, "owner could not renew");
        now = 110000;
        lease.ExpireIdle();
        Require(invalidations == 1, "idle expiry did not clean up references/input");
        Require((await Call(renewal)).Str("errorCode") == "lease_expired", "renew resurrected an expired lease");
        string next = Token(await Call(Lease("A", "acquire")));
        Require(next != token && (await Call(Input("A", token))).Str("errorCode") == "stale_lease", "reacquisition revived an old request");
        var release = Lease("A", "release", next); release["cancelJobs"] = true;
        Require((await Call(release)).Obj("result")?.Int("cancelledJobs") == 2 && cancelledOwner == "A", "cleanup was not scoped to the releasing agent");
        Require(invalidations == 2 && (await Call(Input("A", next))).Bool("ok") == false, "released observations or token remained usable");
        Require((await Call(Lease("B", "acquire"))).Bool("ok") == true, "handoff failed");

        bool cleanupBlocked = true;
        var failureLease = new DesktopLease(() => { if (cleanupBlocked) throw new InvalidOperationException("simulated held-input cleanup failure"); }, milliseconds: () => now);
        await failureLease.HandleAsync(Lease("A", "acquire"), Dispatch);
        now += 120001;
        bool refused = false;
        try { await failureLease.HandleAsync(Lease("B", "acquire"), Dispatch); }
        catch (InvalidOperationException) { refused = true; }
        Require(refused, "failed held-input cleanup allowed ownership transfer");
        cleanupBlocked = false;
        Require((await failureLease.HandleAsync(Lease("B", "acquire"), Dispatch)).Bool("ok") == true, "cleanup recovery could not transfer ownership");

        bool clientAlive = true;
        var activeFailure = new DesktopLease(() => { if (cleanupBlocked) throw new InvalidOperationException("simulated cleanup failure after an action"); },
            milliseconds: () => now, clientAlive: (_, _) => clientAlive);
        var tracked = Lease("A", "acquire"); tracked["clientPid"] = 10; tracked["clientStarted"] = 100L;
        string activeToken = Token(await activeFailure.HandleAsync(tracked, Dispatch));
        cleanupBlocked = true;
        try
        {
            // The client exits while its action runs, so the lease ends, and its cleanup fails, as the action finishes.
            await activeFailure.HandleAsync(Input("A", activeToken), (_, _) => { clientAlive = false; return Task.FromResult(JsonLine.Ok()); });
            throw new InvalidOperationException("cleanup failure was ignored");
        }
        catch (InvalidOperationException ex) when (ex.Message == "simulated cleanup failure after an action") { }
        cleanupBlocked = false;
        activeToken = Token(await activeFailure.HandleAsync(Lease("B", "acquire"), Dispatch));
        Require((await activeFailure.HandleAsync(Input("B", activeToken), Dispatch).WaitAsync(TimeSpan.FromSeconds(1))).Bool("ok") == true,
            "failed cleanup leaked the interaction gate");
        return "exclusive ownership, recoverable acquire, bounded renewal, idle expiry, stale-token refusal and scoped release";
    }

    public static async Task<string> ClientLifetime()
    {
        long now = 0;
        bool alive = true;
        int invalidations = 0, probes = 0;
        (int, long) seen = default;
        var record = new List<string>();
        var lease = new DesktopLease(() => invalidations++, milliseconds: () => now, record: record.Add,
            clientAlive: (pid, started) => { probes++; seen = (pid, started); return alive; });
        Task<JsonObject> Call(JsonObject request) => lease.HandleAsync(request, (_, _) => Task.FromResult(JsonLine.Ok()));
        JsonObject Tracked(string action, int pid, long started, string? token = null)
        {
            var request = Lease("A", action, token);
            request["clientPid"] = pid; request["clientStarted"] = started; request["ttlSeconds"] = 600;
            return request;
        }
        await Call(Tracked("acquire", 10, 100));
        lease.ExpireIdle();
        now = 120001;
        lease.ExpireIdle();
        Require(invalidations == 0, "a live client lost its lease before its TTL");
        alive = false;
        lease.ExpireIdle();
        Require(invalidations == 1 && record[^1] == "desktop lease of A ended: its client process exited",
            "dead client kept its lease or its exit was not recorded");
        Require((await Call(Lease("B", "acquire"))).Bool("ok") == true, "dead client prevented immediate handoff");
        int previousProbes = probes;
        now += DesktopLease.PlaceHoldMs + 1;
        lease.ExpireIdle();
        Require(invalidations == 1 && probes == previousProbes, "an untracked owner inherited process tracking");
        now += 120000;
        lease.ExpireIdle();
        Require(invalidations == 2 && record[^1] == "desktop lease of B expired", "untracked idle lease ignored its TTL");

        alive = true;
        string token = (await Call(Tracked("acquire", 10, 100))).Obj("result")!.Str("leaseToken")!;
        Require((await Call(Tracked("renew", 20, 200, token))).Bool("ok") == true, "tracked renewal failed");
        lease.ExpireIdle();
        Require(seen == (20, 200L), "renew did not replace the client process");
        now += 1000;
        var recovered = (await Call(Tracked("acquire", 30, 300))).Obj("result")!;
        lease.ExpireIdle();
        Require(seen == (30, 300L) && recovered.Str("leaseToken") == token && recovered.Int("expiresInMs") == 599000,
            "recovery did not replace the process while preserving token and expiry");
        var finish = Signal();
        Task<JsonObject> active = lease.HandleAsync(Input("A", token), async (_, _) => { await finish.Task; return JsonLine.Ok(); });
        try
        {
            Require(!active.IsCompleted, "operation was not admitted");
            alive = false; previousProbes = probes;
            lease.ExpireIdle();
            Require(invalidations == 2 && probes == previousProbes, "client exit ended an active lease");
        }
        finally { finish.TrySetResult(); await active.WaitAsync(TimeSpan.FromSeconds(2)); }
        Require(invalidations == 3 && record[^1].Contains("client process exited"), "client exit was not checked when the operation finished");
        alive = true;
        await Call(Tracked("acquire", 40, 400));
        now += 600000; lease.ExpireIdle();
        Require(invalidations == 4 && record[^1] == "desktop lease of A expired", "live client prevented idle TTL expiry");
        return "dead clients hand off without clock advance; live/untracked owners, TTL, replacement and admitted work retain their rules";
    }

    public static string ClientProbe()
    {
        using var process = Process.GetCurrentProcess();
        long started = process.StartTime.ToUniversalTime().ToFileTimeUtc();
        Require(DesktopLease.ClientAlive(process.Id, started), "current process was not alive");
        Require(!DesktopLease.ClientAlive(process.Id, started + 1), "reused pid was considered alive");
        Require(!DesktopLease.ClientAlive(int.MaxValue, started), "absent pid was considered alive");
        foreach (var failure in new Exception[] { new System.ComponentModel.Win32Exception(5), new InvalidOperationException() })
            Require(DesktopLease.ClientAlive(process.Id, started, _ => throw failure), "unreadable process was considered gone");
        // A real client that gets killed, as when an agent's whole process tree is: gone while this process still holds
        // its handle (the exited process still answers for its start time), and gone once the handle is closed too.
        var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe", "/c pause")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        using var client = Process.Start(info) ?? throw new InvalidOperationException("The stand-in client did not start.");
        int clientId = client.Id;
        try
        {
            long clientStarted = client.StartTime.ToUniversalTime().ToFileTimeUtc();
            Require(DesktopLease.ClientAlive(clientId, clientStarted), "a running client was considered gone");
            client.Kill(entireProcessTree: true);
            client.WaitForExit();
            Require(!DesktopLease.ClientAlive(clientId, clientStarted), "a killed client was considered alive while its handle was open");
            client.Dispose();
            Require(!DesktopLease.ClientAlive(clientId, clientStarted), "a killed client was considered alive after its handle closed");
        }
        finally { try { if (!client.HasExited) client.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
        return "real current, reused, absent and killed client pids; access denied and other unreadable processes remain alive";
    }

    public static string ClientValidation()
    {
        foreach (string action in new[] { "acquire", "renew" })
        {
            var request = Lease("A", action, "token");
            Require(AgentAccess.Validate(request) is null, "process fields became mandatory");
            request["clientPid"] = int.MaxValue; request["clientStarted"] = long.MaxValue;
            Require(AgentAccess.Validate(request) is null && Tools.ValidateOperation("lease", AgentAccess.Arguments(request)) is null,
                "valid process envelope was rejected or leaked into tool arguments");
            foreach (string field in new[] { "clientPid", "clientStarted" })
            {
                var missing = (JsonObject)request.DeepClone(); missing.Remove(field);
                Require(AgentAccess.Validate(missing)?.Contains("together") == true, "partial process identity accepted");
                foreach (string value in new[] { "null", "true", "\"1\"", "{}", "[]", "0", "-1", "1.5", field == "clientPid" ? "2147483648" : "9223372036854775808" })
                {
                    var bad = (JsonObject)request.DeepClone(); bad[field] = JsonNode.Parse(value);
                    Require(AgentAccess.Validate(bad)?.Contains(field) == true, $"invalid {field}={value} accepted");
                }
            }
            foreach (string op in new[] { "status", "input.text" })
            {
                var bad = (JsonObject)request.DeepClone(); bad["op"] = op;
                Require(AgentAccess.Validate(bad)?.Contains("only allowed") == true, "process fields accepted on the wrong operation/action");
            }
        }
        // Another lease action replaces acquire or renew outright, so each needs checking only once.
        foreach (string? otherAction in new[] { "status", "release", "unknown", null })
        {
            var bad = Lease("A", "acquire", "token"); bad["clientPid"] = int.MaxValue; bad["clientStarted"] = long.MaxValue; bad["action"] = otherAction;
            Require(AgentAccess.Validate(bad)?.Contains("only allowed") == true, "process fields accepted on the wrong operation/action");
        }
        return "optional paired positive int32/int64 process fields, malformed values, action restrictions and envelope stripping";
    }

    public static async Task<string> QueueAndDisconnect()
    {
        long now = 0;
        int actions = 0;
        var entered = Signal(); var finish = Signal();
        bool clientAlive = true;
        var lease = new DesktopLease(milliseconds: () => Interlocked.Read(ref now), clientAlive: (_, _) => Volatile.Read(ref clientAlive));
        using var stopping = new CancellationTokenSource();
        async Task<JsonObject> Dispatch(JsonObject request, CancellationToken cancel)
        {
            if (request.Str("op") == "input.text")
            {
                Interlocked.Increment(ref actions);
                entered.TrySetResult();
                await finish.Task.WaitAsync(cancel);
            }
            return JsonLine.Ok();
        }
        string pipe = "anode-selftest-" + Guid.NewGuid().ToString("N");
        using var server = new JsonPipeServer(pipe, request => request.Str("op") == "seat.stop"
            ? Stop() : lease.HandleAsync(request, Dispatch, stopping.Token));
        Task<JsonObject> Stop() { stopping.Cancel(); return Task.FromResult(JsonLine.Ok()); }
        server.Start();
        using var a = await JsonPipeClient.TryConnectAsync(pipe, 2000) ?? throw new InvalidOperationException("private pipe unavailable");
        using var b = await JsonPipeClient.TryConnectAsync(pipe, 2000) ?? throw new InvalidOperationException("private pipe unavailable");
        var tracked = new JsonObject { ["agentId"] = "A", ["action"] = "acquire", ["clientPid"] = 10, ["clientStarted"] = 100L };
        string token = (await a.RequestAsync("lease", tracked)).Obj("result")!.Str("leaseToken")!;
        Task<JsonObject> active = a.RequestAsync("input.text", Input("A", token));
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            // HandleAsync runs synchronously up to its occupied gate, so this request is known to be queued.
            Task<JsonObject> queued = lease.HandleAsync(Input("A", token), Dispatch, stopping.Token);
            Interlocked.Exchange(ref now, 120001);
            Require((await b.RequestAsync("lease", new JsonObject { ["agentId"] = "B", ["action"] = "acquire" })).Str("errorCode") == "seat_busy", "lease transferred during an admitted action");
            finish.TrySetResult();
            Require((await active.WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == true, "admitted action did not finish");
            // The owner was working all along (B-048), so its input queued behind an action that outlasted the lifetime runs.
            Require((await queued.WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == true && actions == 2, "a working owner's queued input was refused after a long action");

            // Once the lease has ended, here because the owner's client exited mid-action, queued input is fenced.
            entered = Signal(); finish = Signal();
            active = a.RequestAsync("input.text", Input("A", token));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            queued = lease.HandleAsync(Input("A", token), Dispatch, stopping.Token);
            Volatile.Write(ref clientAlive, false);
            finish.TrySetResult();
            Require((await active.WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == true, "admitted action did not finish");
            Require((await queued.WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == false && actions == 3, "queued input ran after its lease ended");

            string second = (await a.RequestAsync("lease", new JsonObject { ["agentId"] = "A", ["action"] = "acquire" })).Obj("result")!.Str("leaseToken")!;
            a.Dispose();
            Require((await b.RequestAsync("lease", new JsonObject { ["agentId"] = "B", ["action"] = "acquire" })).Str("errorCode") == "seat_busy", "connection loss silently released workflow ownership");
            Interlocked.Exchange(ref now, 240002);
            string third = (await b.RequestAsync("lease", new JsonObject { ["agentId"] = "B", ["action"] = "acquire" })).Obj("result")!.Str("leaseToken")!;
            Require(second != third, "disconnect expiry reused a token");

            entered = Signal(); finish = Signal();
            active = b.RequestAsync("input.text", Input("B", third));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            queued = lease.HandleAsync(Input("B", third), Dispatch, stopping.Token);
            using var stop = await JsonPipeClient.TryConnectAsync(pipe, 2000) ?? throw new InvalidOperationException("private pipe unavailable");
            Require((await stop.RequestAsync("seat.stop", timeoutMs: 1000)).Bool("ok") == true, "Stop waited for the owner");
            await active.WaitAsync(TimeSpan.FromSeconds(2));
            try { await queued; throw new InvalidOperationException("Stop admitted queued input"); }
            catch (OperationCanceledException) { }
            Require(actions == 4, "queued input survived Stop");
        }
        finally { stopping.Cancel(); finish.TrySetResult(); }
        return "private clients contend, a working owner's queued input runs after a long action, ended leases fence queued input, disconnect recovers by expiry, and Stop bypasses ownership";
    }

    public static async Task<string> QueueTime()
    {
        long now = 0;
        var entered = Signal(); var finish = Signal();
        var lease = new DesktopLease(milliseconds: () => Interlocked.Read(ref now));
        var given = new System.Collections.Concurrent.ConcurrentDictionary<string, int?>();
        async Task<JsonObject> Dispatch(JsonObject request, CancellationToken cancel)
        {
            given[request.Str("text")!] = request.Int("timeoutMs");
            if (request.Str("text") == "first")
            {
                entered.TrySetResult();
                await finish.Task.WaitAsync(cancel);
            }
            return JsonLine.Ok();
        }
        string token = (await lease.HandleAsync(Lease("A", "acquire"), Dispatch)).Obj("result")!.Str("leaseToken")!;
        Task<JsonObject> active = lease.HandleAsync(Input("A", token, "first"), Dispatch);
        Task<JsonObject> plain, own;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            // HandleAsync runs synchronously up to its occupied gate, so these two are known to be queued.
            plain = lease.HandleAsync(Input("A", token, "plain"), Dispatch);
            var deadline = Input("A", token, "own deadline");
            deadline["timeoutMs"] = 20_000;
            own = lease.HandleAsync(deadline, Dispatch);
            Interlocked.Exchange(ref now, 7_000);
        }
        finally { finish.TrySetResult(); }
        foreach (var call in new[] { active, plain, own })
            Require((await call.WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == true, "a queued action failed");
        Require(given["first"] is null && given["plain"] == 53_000 && given["own deadline"] == 13_000,
            $"queued actions were not given the time left: {given["first"]}, {given["plain"]} and {given["own deadline"]} ms, "
            + "expected none, 53000 and 13000");

        // Waits under 100 ms are the cost of passing a request on, and don't shrink limits such as typing's.
        var tick = new JsonObject { ["timeoutMs"] = 5000 };
        AgentAccess.Spend(tick, 99);
        var counted = new JsonObject();
        AgentAccess.Spend(counted, 100);
        var over = new JsonObject { ["timeoutMs"] = 5000 };
        AgentAccess.Spend(over, 9000);
        Require(tick.Int("timeoutMs") == 5000 && counted.Int("timeoutMs") == 59_900 && over.Int("timeoutMs") == 1,
            $"waits were counted wrongly: 99 ms left {tick.Int("timeoutMs")}, 100 ms left {counted.Int("timeoutMs")}, too long left {over.Int("timeoutMs")}");
        return "an action queued behind another of its agent's runs in the time its caller has left";
    }

    /// <summary>
    /// A desktop action its deadline cuts short answers <c>timed_out</c> with the time it had and whether it started,
    /// not a bare "A task was canceled.": one still queued did nothing. It is stopped before its caller gives up. A
    /// stopping seat still cancels.
    /// </summary>
    public static async Task<string> DeadlineReplies()
    {
        var entered = Signal(); var finish = Signal();
        var record = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var lease = new DesktopLease(record: record.Enqueue);
        int dispatched = 0;
        async Task<JsonObject> Dispatch(JsonObject request, CancellationToken cancel)
        {
            Interlocked.Increment(ref dispatched);
            if (request.Str("text") == "first")
            {
                entered.TrySetResult();
                await finish.Task;
                return JsonLine.Ok();
            }
            await Task.Delay(Timeout.Infinite, cancel); // An action that doesn't size its work by its time.
            return JsonLine.Ok();
        }
        string token = (await lease.HandleAsync(Lease("A", "acquire"), Dispatch)).Obj("result")!.Str("leaseToken")!;

        // An action is stopped before its caller gives up, so its reply, even a cancellation, arrives in time.
        Require(DesktopLease.StopAfterMs(60_000) == 59_000 && DesktopLease.StopAfterMs(8000) == 7000
            && DesktopLease.StopAfterMs(1000) == 875 && DesktopLease.StopAfterMs(1) == 1, "the stop before the caller's deadline is miscounted");
        // The two longest actions wait out their deadlines on leases of their own, beside the shorter waits below.
        async Task<(JsonObject Reply, long Ms, DesktopLease Lease, string Token)> HoldAsync(int timeoutMs, Func<JsonObject, CancellationToken, Task<JsonObject>> hold)
        {
            var own = new DesktopLease(record: record.Enqueue);
            var request = Input("A", (await own.HandleAsync(Lease("A", "acquire"), hold)).Obj("result")!.Str("leaseToken")!, "held");
            request["timeoutMs"] = timeoutMs;
            var clock = Stopwatch.StartNew();
            var reply = await own.HandleAsync(request, hold).WaitAsync(TimeSpan.FromSeconds(5));
            return (reply, clock.ElapsedMilliseconds, own, request.Str("leaseToken")!);
        }
        var partway = HoldAsync(1500, async (_, cancel) => { await Task.Delay(Timeout.Infinite, cancel); return JsonLine.Ok(); });
        var noticed = Signal();
        var answering = HoldAsync(2000, async (_, cancel) =>
        {
            try { await Task.Delay(Timeout.Infinite, cancel); }
            catch (OperationCanceledException) { noticed.TrySetResult(); }
            return JsonLine.Ok();
        });

        Task<JsonObject> first = lease.HandleAsync(Input("A", token, "first"), Dispatch);
        JsonObject queued;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            var waiting = Input("A", token, "queued");
            waiting["timeoutMs"] = 800;
            queued = await lease.HandleAsync(waiting, Dispatch).WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { finish.TrySetResult(); }
        Require((await first.WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == true, "the action in front failed");
        Require(dispatched == 1, $"a request that never got the desktop was dispatched ({dispatched} dispatches)");
        Require(queued.Bool("ok") == false && queued.Str("errorCode") == "timed_out" && queued.Bool("started") == false
            && queued.Str("error") is { } never && never.Contains("800 ms") && never.Contains("Nothing was done"),
            "a request that ran out of time in the queue did not say so: " + queued.ToJsonString());

        var look = new JsonObject { ["op"] = "desktop.wait", ["agentId"] = "A", ["leaseToken"] = token, ["windowId"] = "w_1", ["textContains"] = "never", ["timeoutMs"] = 300 };
        var read = await lease.HandleAsync(look, Dispatch).WaitAsync(TimeSpan.FromSeconds(5));
        Require(read.Str("errorCode") == "timed_out" && read.Bool("started") == true && read.Str("error") is { } safe
            && safe.Contains("nothing changed") && !safe.Contains("may have run"), "a read-only action stopped partway was said to have acted: " + read.ToJsonString());
        // Capabilities need no lease, but they use the desktop worker: they are stopped and answered in time as well.
        var capabilities = new JsonObject { ["op"] = "desktop.capabilities", ["timeoutMs"] = 300 };
        var able = await lease.HandleAsync(capabilities, Dispatch).WaitAsync(TimeSpan.FromSeconds(5));
        Require(able.Str("errorCode") == "timed_out" && able.Str("error") is { } reads && reads.Contains("300 ms") && reads.Contains("nothing changed"),
            "capabilities that ran out of time did not say so: " + able.ToJsonString());
        var start = new JsonObject { ["op"] = "exec.start", ["agentId"] = "A", ["leaseToken"] = token, ["path"] = "unused-test-command", ["timeoutMs"] = 300 };
        var started = await lease.HandleAsync(start, Dispatch).WaitAsync(TimeSpan.FromSeconds(5));
        Require(started.Str("errorCode") == "timed_out" && started.Bool("started") == true && started.Str("error") is { } job
            && job.Contains("seat_job action=list"), "a command start cut short didn't point at the job list: " + started.ToJsonString());

        var (stopped, _, holder, holderToken) = await partway;
        Require(stopped.Bool("ok") == false && stopped.Str("errorCode") == "timed_out" && stopped.Bool("started") == true
            && stopped.Str("error") is { } text && text.Contains("1.5 s") && text.Contains("may have run"),
            "an action stopped partway did not say so: " + stopped.ToJsonString());
        Require((await holder.HandleAsync(Input("A", holderToken), (_, _) => Task.FromResult(JsonLine.Ok())).WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == true,
            "an action stopped partway kept the desktop from the next one");
        long ms = (await answering).Ms;
        Require(noticed.Task.IsCompleted && ms >= 1500 && ms < 1990, $"an action with 2000 ms was stopped after {ms} ms, not before its caller gave up");

        Require(record.Any(line => line == "'input.text' ran out of its 800 ms before it got the desktop")
            && record.Any(line => line == "'input.text' ran out of its 1.5 s and was stopped"), "a timeout left no log line: " + string.Join(" | ", record));
        Require((await lease.HandleAsync(Input("A", token, "first"), Dispatch).WaitAsync(TimeSpan.FromSeconds(2))).Bool("ok") == true,
            "a timed-out action kept the desktop from the next one");

        using var stopping = new CancellationTokenSource();
        Task<JsonObject> during = lease.HandleAsync(Input("A", token, "held"), Dispatch, stopping.Token);
        stopping.Cancel();
        try
        {
            var reply = await during.WaitAsync(TimeSpan.FromSeconds(2));
            throw new InvalidOperationException("a stopping seat's cancellation was answered as a timeout: " + reply.ToJsonString());
        }
        catch (OperationCanceledException) { }
        return "an action stops before its caller gives up, and one cut short answers timed_out with its time and how far it got: "
            + "nothing done, nothing changed, a job to find, or input that may have run";
    }

    public static async Task<string> Line()
    {
        long now = 0;
        var lease = new DesktopLease(milliseconds: () => now);
        Task<JsonObject> Call(JsonObject request) => lease.HandleAsync(request, (_, _) => Task.FromResult(JsonLine.Ok()));
        string Token(JsonObject result) => result.Obj("result")!.Str("leaseToken")!;
        int? Place(JsonObject result) => result.Obj("result")?.Int("queuePosition");
        JsonObject Waiting(string agent, string? name = null)
        {
            var request = Lease(agent, "acquire");
            request["waitSeconds"] = 30;
            if (name is not null) request["agentName"] = name;
            return request;
        }

        var named = Lease("A", "acquire"); named["agentName"] = "Claude Code";
        string a = Token(await Call(named));
        var second = await Call(Waiting("B", "Codex"));
        var third = await Call(Waiting("C"));
        Require(second.Str("errorCode") == "seat_busy" && Place(second) == 1 && Place(third) == 2 && second.Str("error")!.Contains("Claude Code"),
            "waiting agents did not line up in arrival order behind a named owner");
        var status = (await Call(Lease("D", "status"))).Obj("result")!;
        Require(status.Str("ownerName") == "Claude Code" && status["waiting"] is JsonArray { Count: 2 } line && line[0]!.AsObject().Str("agentName") == "Codex",
            "status did not name the owner and the line");
        Require((await Call(Input("A", a))).Int("waitingAgents") == 2, "the owner was not told that agents are waiting");
        var unqueued = await Call(Lease("D", "acquire"));
        Require(unqueued.Str("errorCode") == "seat_busy" && Place(await Call(Lease("D", "status"))) is null,
            "an acquire without waitSeconds joined or jumped the line");
        // MCP agents are told to pass waitSeconds; a CLI user is told the option they can type.
        Require(unqueued.Str("error")!.Contains("Acquire with waitSeconds to wait in line.")
            && Cli.CliLeaseError(unqueued.DeepClone().AsObject()).Str("error") is { } cli
            && cli.Contains("Acquire with --wait SECONDS to wait in line.") && !cli.Contains("waitSeconds"),
            "a CLI user refused a busy desktop was told to pass waitSeconds");

        // The first agent still asking gets the released desktop; the rest keep their order.
        now = 1000;
        await Call(Waiting("B")); await Call(Waiting("C"));
        await Call(Lease("A", "release", a));
        var handover = await Call(Lease("D", "acquire"));
        Require(handover.Str("errorCode") == "seat_busy" && handover.Str("error")!.StartsWith("The desktop is being handed to the next agent in line.")
            && Place(await Call(Lease("D", "status"))) is null, "an acquire without waitSeconds took a free desktop from the agents in line");
        Require((await Call(Waiting("C"))).Str("errorCode") == "seat_busy", "a later agent jumped the line");
        var granted = await Call(Waiting("B"));
        Require(granted.Bool("ok") == true && granted.Obj("result")?.Str("ownerName") == "Codex" && Place(await Call(Lease("C", "status"))) == 1,
            "the first agent in line did not get the desktop, or the line did not move up");
        string b = Token(granted);

        // A place lasts only while its agent keeps asking, so a departed agent never gets the desktop.
        now += DesktopLease.PlaceHoldMs + 1;
        lease.ExpireIdle();
        Require(Place(await Call(Lease("C", "status"))) is null, "an agent that stopped asking kept its place");

        // Working keeps the lease for a full lifetime from each action; only idleness lets it lapse.
        now += 100_000;
        Require((await Call(Input("B", b))).Bool("ok") == true, "the owner could not act");
        now += 100_000;
        Require((await Call(Input("B", b))).Bool("ok") == true, "a working owner's lease lapsed after its first lifetime");
        now += 120_001;
        lease.ExpireIdle();
        Require((await Call(Input("B", b))).Str("errorCode") == "lease_expired", "an idle owner kept the desktop");
        return "first-come line, places kept only while asking, no-wait acquires refused while agents wait (CLI told --wait), owner names, waiting counts and leases extended by work";
    }

    /// <summary>
    /// B-048: an action longer than the lease's lifetime, such as a Steam launch (up to 175 s) under the default 120 s,
    /// keeps its owner's lease while it runs and leaves a full lifetime from when it ends.
    /// </summary>
    public static async Task<string> LongAction()
    {
        long now = 0;
        var lease = new DesktopLease(milliseconds: () => Interlocked.Read(ref now));
        Task<JsonObject> Call(JsonObject request) => lease.HandleAsync(request, (_, _) => Task.FromResult(JsonLine.Ok()));
        string token = (await Call(Lease("A", "acquire"))).Obj("result")!.Str("leaseToken")!;

        var done = await lease.HandleAsync(Input("A", token), (_, _) => { Interlocked.Add(ref now, 175_000); return Task.FromResult(JsonLine.Ok()); });
        var status = (await Call(Lease("A", "status"))).Obj("result")!;
        Require(done.Bool("ok") == true && status.Str("ownerAgentId") == "A" && status.Int("expiresInMs") == 120_000,
            "an action longer than the lifetime ended with its owner's lease expired, not a full lifetime left");
        Require((await Call(Lease("B", "acquire"))).Str("errorCode") == "seat_busy", "another agent took the desktop as a long action ended");
        Require((await Call(Input("A", token))).Bool("ok") == true, "the owner had to acquire again after its long action");

        // While the action runs past the lifetime, its owner still holds the lease: a recovering acquire gets the same
        // token, renew works, and nobody else gets the desktop.
        var finish = Signal();
        Task<JsonObject> running = lease.HandleAsync(Input("A", token), async (_, _) => { await finish.Task; return JsonLine.Ok(); });
        try
        {
            Require(!running.IsCompleted, "the long action was not admitted");
            Interlocked.Add(ref now, 300_000);
            lease.ExpireIdle();
            Require((await Call(Lease("A", "acquire"))).Obj("result")?.Str("leaseToken") == token,
                "the owner's recovering acquire during its own long action was refused or given a new token");
            Require((await Call(Lease("B", "acquire"))).Str("errorCode") == "seat_busy", "another agent took the desktop during a long action");
            Require((await Call(Lease("A", "renew", token))).Bool("ok") == true, "the owner could not renew during its own long action");
        }
        finally { finish.TrySetResult(); await running.WaitAsync(TimeSpan.FromSeconds(2)); }
        Interlocked.Add(ref now, 120_001);
        lease.ExpireIdle();
        Require((await Call(Input("A", token))).Str("errorCode") == "lease_expired", "an idle owner kept the desktop after a long action");
        return "an action longer than the lifetime keeps the lease while it runs and leaves its owner a full lifetime from its end";
    }

    /// <summary>
    /// Every session of one client shares its name, so an agent is named after its client and project
    /// folder; an agent reading status learns when the desktop is its own; the log records hand-overs.
    /// </summary>
    public static async Task<string> Names()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var (folder, expected) in new (string?, string?)[]
                 {
                     (@"C:\Projects\WebShop", "WebShop"), (@"C:\Projects\DroneSim\", "DroneSim"), (@"D:\", null), (profile, null),
                     (Path.Combine(profile, "Projects", "Game"), "Game"), (Path.Combine(local, "OpenAI", "Codex", "bin"), null),
                     (Path.GetTempPath(), null), (Environment.SystemDirectory, null), (AppContext.BaseDirectory, null), ("", null), (null, null)
                 })
            Require(McpServer.Workspace(folder) == expected, $"the workspace of '{folder}' was '{McpServer.Workspace(folder)}', not '{expected}'");

        string pipe = "anode-selftest-" + Guid.NewGuid().ToString("N");
        using var claude = McpChecks.Isolated(pipe, "A", @"C:\Projects\WebShop");
        using var codex = McpChecks.Isolated(pipe, "B", @"C:\Projects\DroneSim");
        using var other = McpChecks.Isolated(pipe, "C", @"C:\DEV\" + new string('x', 80));
        using var bare = McpChecks.Isolated(pipe, "D");
        claude.Identify("claude-code");
        codex.Identify("codex-mcp-client");
        other.Identify("harness");
        bare.Identify("claude-code");
        Require(claude.AgentName == "Claude Code in WebShop" && codex.AgentName == "Codex in DroneSim" && bare.AgentName == "Claude Code"
            && other.AgentName is { Length: 64 } truncated && truncated.StartsWith("harness in xxx", StringComparison.Ordinal),
            $"agents were named '{claude.AgentName}', '{codex.AgentName}', '{other.AgentName}' and '{bare.AgentName}'");

        long now = 0;
        var record = new List<string>();
        var lease = new DesktopLease(milliseconds: () => now, record: record.Add);
        Task<JsonObject> Call(JsonObject request) => lease.HandleAsync(request, (_, _) => Task.FromResult(JsonLine.Ok()));
        var take = Lease("A", "acquire"); take["agentName"] = claude.AgentName;
        string token = (await Call(take)).Obj("result")!.Str("leaseToken")!;
        Require((await Call(Lease("A", "status"))).Obj("result")!.Str("summary")!.StartsWith("You hold the desktop lease", StringComparison.Ordinal)
            && (await Call(Lease("B", "status"))).Obj("result")!.Str("summary")!.Contains("Desktop in use by Claude Code in WebShop (A)"),
            "status did not tell the owner the desktop is its own, or did not name it to others");
        await Call(Lease("A", "release", token));
        var again = Lease("B", "acquire"); again["agentName"] = codex.AgentName;
        await Call(again);
        now += 600_001;
        lease.ExpireIdle();
        Require(record.SequenceEqual(new[]
            {
                "desktop lease taken by Claude Code in WebShop (A)", "desktop lease released by Claude Code in WebShop (A)",
                "desktop lease taken by Codex in DroneSim (B)", "desktop lease of Codex in DroneSim (B) expired"
            }), "desktop hand-overs were not recorded: " + string.Join(" | ", record));
        return "agents are named after their client and project folder; status says when the desktop is yours; hand-overs are logged";
    }

    /// <summary>An agent that paused past its lease's lifetime carries on when the desktop is free, without a failed call.</summary>
    public static async Task<string> McpExpiredLease()
    {
        long now = 0;
        var ran = new List<string>();
        var lease = new DesktopLease(milliseconds: () => Interlocked.Read(ref now));
        string pipe = "anode-selftest-" + Guid.NewGuid().ToString("N");
        using var daemon = new JsonPipeServer(pipe, request => lease.HandleAsync(request, (admitted, _) =>
        {
            lock (ran) ran.Add(admitted.Str("op")!);
            return Task.FromResult(JsonLine.Ok(new JsonObject { ["summary"] = "Done." }));
        }));
        daemon.Start();
        using var first = McpChecks.Isolated(pipe, "first");
        using var second = McpChecks.Isolated(pipe, "second");
        Task<JsonObject> Call(McpServer client, string tool, string json = "{}") => client.CallAsync(tool, JsonNode.Parse(json)!.AsObject(), CancellationToken.None);
        async Task<string?> Owner() => (await lease.HandleAsync(Lease("watcher", "status"), (_, _) => Task.FromResult(JsonLine.Ok()))).Obj("result")?.Str("ownerAgentId");
        void Idle(int seconds) => Interlocked.Add(ref now, seconds * 1000L);
        const string exec = "{\"path\":\"dotnet\"}", click = "{\"x\":1,\"y\":1}";

        await Call(first, "seat_lease", "{\"action\":\"acquire\",\"ttlSeconds\":600}");
        Idle(601);
        var resumed = await Call(first, "seat_exec", exec);
        Require(resumed.Bool("isError") != true && McpChecks.Text(resumed).Contains(McpServer.RetookLease) && first.HoldsLease && ran.Count == 1,
            "a command after an idle pause did not run exactly once under a new lease: " + McpChecks.Text(resumed));
        Idle(500);
        Require(await Owner() == "first", "the new lease did not keep the lifetime the agent had asked for");

        // Acquiring a lease it still holds leaves that lease's lifetime alone, so the next one keeps it too; a renew sets a new one.
        await Call(first, "seat_lease", "{\"action\":\"acquire\"}");
        Idle(601);
        await Call(first, "seat_windows");
        Idle(500);
        Require(await Owner() == "first", "acquiring a lease the agent still held shortened its next one");
        await Call(first, "seat_lease", "{\"action\":\"renew\"}");
        Idle(121);
        await Call(first, "seat_windows");
        Idle(121);
        Require(await Owner() is null, "a renew to the default lifetime was not kept for the next lease");
        await Call(first, "seat_lease", "{\"action\":\"acquire\",\"ttlSeconds\":600}");
        await Call(first, "seat_windows");
        lock (ran) ran.RemoveRange(1, ran.Count - 1);

        // Input still waits for a look: one refusal, and nothing reaches the seat.
        Idle(601);
        var blind = await Call(first, "seat_click", click);
        Require(blind.Bool("isError") == true && McpChecks.Text(blind) == McpServer.LookFirst && first.HoldsLease && ran.Count == 1,
            "input after an idle pause ran blind, or did not take the desktop back");
        await Call(first, "seat_windows");
        Require((await Call(first, "seat_click", click)).Bool("isError") != true && ran.Count == 3, "input after a fresh look did not run");

        // A desktop another agent took meanwhile stays theirs.
        Idle(601);
        await Call(second, "seat_lease", "{\"action\":\"acquire\"}");
        var busy = await Call(first, "seat_exec", exec);
        Require(busy.Bool("isError") == true && McpChecks.Text(busy).Contains("busy with second") && await Owner() == "second" && ran.Count == 3,
            "an agent whose lease ended took the desktop from its new owner, or its command ran: " + McpChecks.Text(busy));
        await Call(second, "seat_lease", "{\"action\":\"release\"}");
        Require((await Call(first, "seat_exec", exec)).Bool("isError") != true && await Owner() == "first" && ran.Count == 4
            && McpChecks.Text(await Call(first, "seat_click", click)) == McpServer.LookFirst && ran.Count == 4,
            "a desktop handed back was not retaken, or input ran blind after another agent had used it");
        await Call(first, "seat_lease", "{\"action\":\"release\"}");

        // Releasing a lease that already ended is done; cancelling its jobs too is not.
        await Call(first, "seat_lease", "{\"action\":\"acquire\"}");
        Idle(121);
        var released = await Call(first, "seat_lease", "{\"action\":\"release\"}");
        Require(released.Bool("isError") != true && McpChecks.Text(released) == McpServer.LeaseAlreadyEnded && !first.HoldsLease && await Owner() is null,
            "releasing a lease that had already ended failed");
        await Call(first, "seat_lease", "{\"action\":\"acquire\"}");
        Idle(121);
        Require((await Call(first, "seat_lease", "{\"action\":\"release\",\"cancelJobs\":true}")).Bool("isError") == true,
            "a release that could not cancel the agent's jobs reported success");
        return "after an idle pause a command runs once under a new lease of the same lifetime, input waits for a look, another agent's desktop stays theirs, and a late release succeeds";
    }

    public static async Task<string> McpLeaseHelper()
    {
        int actions = 0;
        bool waitMatches = false;
        var lease = new DesktopLease();
        string pipe = "anode-selftest-" + Guid.NewGuid().ToString("N");
        using var daemon = new JsonPipeServer(pipe, request => lease.HandleAsync(request, (admitted, _) =>
        {
            Interlocked.Increment(ref actions);
            var result = new JsonObject { ["summary"] = "Observed." };
            if (admitted.Str("op") == "desktop.wait") result["matched"] = waitMatches;
            return Task.FromResult(JsonLine.Ok(result));
        }));
        daemon.Start();
        using var first = McpChecks.Isolated(pipe, "first");
        using var second = McpChecks.Isolated(pipe, "second");
        first.Identify("claude-code");
        second.Identify("codex-mcp-client");
        Task<JsonObject> Call(McpServer client, string tool, JsonObject? args = null) => client.CallAsync(tool, args ?? new JsonObject(), CancellationToken.None);

        // A desktop tool takes the free desktop, so an agent working alone never calls seat_lease.
        var observed = await Call(first, "seat_windows");
        Require(observed.Bool("isError") != true && first.HoldsLease && McpChecks.Text(observed).Contains(McpServer.TookLease) && actions == 1,
            "a desktop tool did not take the free desktop for its agent");
        Require(first.AgentName == "Claude Code" && second.AgentName == "Codex", "MCP clients were not named");
        var busy = await Call(second, "seat_click", new JsonObject { ["x"] = 1, ["y"] = 1 });
        Require(busy.Bool("isError") == true && McpChecks.Text(busy).Contains("Claude Code") && !second.HoldsLease && actions == 1,
            "input from an agent without the desktop ran or did not name the owner");

        // Waiting in line: the owner hears someone is waiting, and the waiter gets the desktop on release.
        var waiting = Call(second, "seat_lease", new JsonObject { ["action"] = "acquire", ["waitSeconds"] = 10 });
        var asked = Stopwatch.StartNew(); // Its first ask puts it in line.
        while ((await lease.HandleAsync(Lease("watcher", "status"), (_, _) => Task.FromResult(JsonLine.Ok()))).Obj("result")?["waiting"] is not JsonArray { Count: 1 }
               && asked.ElapsedMilliseconds < 5000)
            await Task.Delay(10);
        Require(McpChecks.Text(await Call(first, "seat_windows")).Contains("Another agent is waiting"), "the owner was not told another agent is waiting");
        await Call(first, "seat_lease", new JsonObject { ["action"] = "release" });
        var granted = await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        Require(granted.Bool("isError") != true && second.HoldsLease, "the waiting agent did not get the released desktop");

        // After a handoff, input aimed by an earlier look waits for a fresh observation, and so does
        // input the client sent behind it.
        await Call(second, "seat_lease", new JsonObject { ["action"] = "release" });
        int before = actions;
        var blind = await Call(first, "seat_type", new JsonObject { ["text"] = "blind" });
        Require(blind.Bool("isError") == true && McpChecks.Text(blind) == McpServer.LookFirst && first.HoldsLease && actions == before,
            "input acted blind after Anode took the lease");
        var queued = await Call(first, "seat_key", new JsonObject { ["keys"] = "ctrl+a" });
        Require(queued.Bool("isError") == true && McpChecks.Text(queued) == McpServer.LookFirst && actions == before,
            "input sent behind a refused blind action ran before the agent looked");
        Require((await Call(first, "seat_windows")).Bool("isError") != true
            && (await Call(first, "seat_type", new JsonObject { ["text"] = "seen" })).Bool("isError") != true && actions == before + 2,
            "input after a fresh look did not run");

        // A launch that takes the lease runs at once and says input waits; a wait that did not match is no look.
        await Call(first, "seat_lease", new JsonObject { ["action"] = "release" });
        before = actions;
        var click = new JsonObject { ["x"] = 1, ["y"] = 1 };
        var wait = new JsonObject { ["windowId"] = "w1", ["name"] = "OK", ["waitMs"] = 0 };
        var launched = await Call(first, "seat_run", new JsonObject { ["path"] = @"C:\Windows\notepad.exe" });
        Require(launched.Bool("isError") != true && McpChecks.Text(launched).Contains(McpServer.LookBeforeInput) && actions == before + 1,
            "a launch that took the lease did not run, or did not say input waits for a look");
        Require(McpChecks.Text(await Call(first, "seat_click", click)) == McpServer.LookFirst && actions == before + 1,
            "a click ran blind after a launch took the lease");
        await Call(first, "seat_wait", wait);
        Require(McpChecks.Text(await Call(first, "seat_click", click)) == McpServer.LookFirst && actions == before + 2,
            "a wait that did not match counted as a look");
        waitMatches = true;
        await Call(first, "seat_wait", wait);
        Require((await Call(first, "seat_click", click)).Bool("isError") != true && actions == before + 4,
            "a matched wait, which returns a fresh observation, did not count as a look");

        // A released lease acquired again waits for a look too; a filtered window list is no look.
        await Call(first, "seat_lease", new JsonObject { ["action"] = "release" });
        await Call(first, "seat_lease", new JsonObject { ["action"] = "acquire" });
        await Call(first, "seat_windows", new JsonObject { ["query"] = "notepad" });
        Require(McpChecks.Text(await Call(first, "seat_click", click)) == McpServer.LookFirst && actions == before + 5,
            "input ran blind after a released lease was acquired again, or a filtered window list counted as a look");
        var none = new JsonObject();
        Require(Tools.Looks("screenshot", none, null) && Tools.Looks("desktop.observe", none, null) && Tools.Looks("desktop.windows", none, null)
            && !Tools.Looks("desktop.windows", new JsonObject { ["pid"] = 4 }, null) && !Tools.Looks("run", none, null)
            && !Tools.Looks("desktop.wait", new JsonObject { ["reply"] = "match" }, new JsonObject { ["matched"] = true })
            && !Tools.Looks("desktop.element", none, null) && !Tools.Looks("lease", none, null), "the looks that clear held input are wrong");
        // A renew keeps the same lease, so it holds nothing back.
        await Call(first, "seat_windows");
        await Call(first, "seat_lease", new JsonObject { ["action"] = "renew" });
        Require((await Call(first, "seat_click", click)).Bool("isError") != true && actions == before + 7, "a renew of the same lease held input back");

        // A session that ends hands the desktop on at once rather than after expiry.
        await first.ReleaseAsync();
        Require(!first.HoldsLease && (await Call(second, "seat_lease", new JsonObject { ["action"] = "acquire", ["waitSeconds"] = 0 })).Bool("isError") != true,
            "an ended session kept the desktop until expiry");
        return "desktop tools take a free desktop, busy desktops name their owner, waiting agents get it on release, input waits for a look after Anode takes the lease, ended sessions hand it on";
    }

    public static async Task<string> McpOwnership()
    {
        int actions = 0, launches = 0;
        var lease = new DesktopLease();
        string pipe = "anode-selftest-" + Guid.NewGuid().ToString("N");
        using var daemon = new JsonPipeServer(pipe, request => lease.HandleAsync(request, (_, _) =>
        {
            actions++;
            return Task.FromResult(JsonLine.Ok());
        }));
        daemon.Start();
        // Readiness passes, so an unexpected start attempt reaches (and fails in) the counting launcher.
        void Launch() { launches++; throw new InvalidOperationException("an MCP ownership check tried to launch a daemon"); }
        using var a = new McpServer(pipe, Launch, () => null, agentId: "A");
        using var b = new McpServer(pipe, Launch, () => null, agentId: "B");
        Task<JsonObject> Call(McpServer client, string tool, JsonObject args) => client.CallAsync(tool, args, CancellationToken.None);
        var acquire = new JsonObject { ["action"] = "acquire" };
        Require((await Call(a, "seat_type", new JsonObject { ["text"] = "missing lease" })).Bool("isError") == true && actions == 0 && launches == 0,
            "unowned input reached the daemon or started it");
        string token = (await Call(a, "seat_lease", acquire)).Obj("structuredContent")!.Str("leaseToken")!;
        // The refused input took the lease for A, so A's input waits for a look, which an acquire is not.
        Require(McpChecks.Text(await Call(a, "seat_type", new JsonObject { ["text"] = "unseen" })) == McpServer.LookFirst && actions == 0,
            "an explicit acquire counted as a look at the desktop");
        Require((await Call(a, "seat_screenshot", new JsonObject())).Bool("isError") != true
            && (await Call(a, "seat_type", new JsonObject { ["text"] = "owned" })).Bool("isError") != true && actions == 2,
            "MCP did not attach its cached identity and token");
        Require((await Call(b, "seat_lease", new JsonObject { ["action"] = "acquire", ["waitSeconds"] = 0 })).Obj("structuredContent")?.Str("errorCode") == "seat_busy",
            "MCP hid ownership contention");
        using var resumed = McpChecks.Isolated(pipe, "A");
        Require((await Call(resumed, "seat_lease", acquire)).Obj("structuredContent")?.Str("leaseToken") == token, "stable MCP identity could not resume ownership");
        await Call(resumed, "seat_lease", new JsonObject { ["action"] = "release" });
        await Call(b, "seat_lease", acquire);
        Require((await Call(a, "seat_type", new JsonObject { ["text"] = "stale" })).Bool("isError") == true && actions == 2, "old MCP connection acted after handoff");
        Require((await Call(b, "seat_type", new JsonObject { ["text"] = "new owner" })).Bool("isError") != true && actions == 3, "new MCP owner could not act");
        // A lost its lease, so after it acquires again its input waits for a look.
        await Call(b, "seat_lease", new JsonObject { ["action"] = "release" });
        await Call(a, "seat_lease", acquire);
        Require(McpChecks.Text(await Call(a, "seat_type", new JsonObject { ["text"] = "after losing it" })) == McpServer.LookFirst && actions == 3,
            "input ran blind after a lost lease was acquired again");
        Require((await Call(a, "seat_observe", new JsonObject { ["windowId"] = "w1" })).Bool("isError") != true
            && (await Call(a, "seat_type", new JsonObject { ["text"] = "seen again" })).Bool("isError") != true && actions == 5,
            "input after observing the reacquired desktop did not run");
        // The daemon refuses a lease A no longer holds; once A acquires again, its input waits for a look.
        await Call(resumed, "seat_lease", acquire);
        await Call(resumed, "seat_lease", new JsonObject { ["action"] = "release" });
        await Call(resumed, "seat_lease", acquire);
        Require((await Call(a, "seat_type", new JsonObject { ["text"] = "old token" })).Obj("structuredContent")?.Str("errorCode") == "stale_lease" && actions == 5,
            "a stale token was not refused");
        await Call(a, "seat_lease", acquire);
        Require(McpChecks.Text(await Call(a, "seat_type", new JsonObject { ["text"] = "after a stale lease" })) == McpServer.LookFirst && actions == 5,
            "input ran blind after the daemon refused a lost lease and the agent acquired again");
        Require(launches == 0, "MCP ownership started a daemon");

        // The user quits Anode while an agent still caches its token: desktop calls must not relaunch it.
        int staleLaunches = 0, staleReadiness = 0;
        string stalePipe = "anode-selftest-" + Guid.NewGuid().ToString("N");
        var staleLease = new DesktopLease();
        using var staleDaemon = new JsonPipeServer(stalePipe, request => staleLease.HandleAsync(request, (_, _) => Task.FromResult(JsonLine.Ok())));
        staleDaemon.Start();
        // A short connect wait makes each call after the quit fail fast, once the stand-in's pipe is there to connect to.
        var listening = Stopwatch.StartNew();
        while (!Core.Launch.SeatSlot.Pipes().Contains(stalePipe, StringComparer.OrdinalIgnoreCase) && listening.ElapsedMilliseconds < 5000)
            await Task.Delay(10);
        using var stale = new McpServer(stalePipe,
            () => { staleLaunches++; throw new InvalidOperationException("a cached lease token launched a daemon"); },
            () => { staleReadiness++; return null; }, "C") { ConnectTimeoutMs = 50 };
        Require((await Call(stale, "seat_lease", acquire)).Bool("isError") != true && stale.HoldsLease, "stale-token fixture could not acquire");
        staleDaemon.Dispose();
        // The first call discovers the closed connection and reports the quit; it is never replayed.
        var quit = await Call(stale, "seat_screenshot", new JsonObject());
        Require(quit.Bool("isError") == true && McpChecks.Text(quit) == McpServer.LeaseEnded && !stale.HoldsLease,
            "a lease-gated call after quit kept its token or hid the acquire hint");
        var next = await Call(stale, "seat_type", new JsonObject { ["text"] = "after quit" });
        Require(next.Bool("isError") == true && McpChecks.Text(next).Contains("seat_lease action=acquire"), "a call after quit did not ask for a new lease");
        Require(staleLaunches == 0 && staleReadiness == 0, "a stale lease token started or prepared to start a daemon");

        // A person stops the seat while Anode keeps running: desktop calls drop the token and ask
        // for a new lease, and diagnostics report the stopped seat instead of failing.
        bool seatStopped = false;
        string stoppedPipe = "anode-selftest-" + Guid.NewGuid().ToString("N");
        var stoppedLease = new DesktopLease();
        using var stoppedDaemon = new JsonPipeServer(stoppedPipe, request =>
        {
            if (!seatStopped) return stoppedLease.HandleAsync(request, (_, _) => Task.FromResult(JsonLine.Ok()));
            var refused = JsonLine.Fail("The seat is stopped.");
            refused["errorCode"] = "seat_stopped";
            refused["state"] = "stopped";
            return Task.FromResult(refused);
        });
        stoppedDaemon.Start();
        using var stopped = McpChecks.Isolated(stoppedPipe, "D");
        Require((await Call(stopped, "seat_lease", acquire)).Bool("isError") != true && stopped.HoldsLease, "stopped-seat fixture could not acquire");
        seatStopped = true;
        var gated = await Call(stopped, "seat_screenshot", new JsonObject());
        Require(gated.Bool("isError") == true && McpChecks.Text(gated) == McpServer.SeatStoppedLease && !stopped.HoldsLease,
            "a lease-gated call on a stopped seat kept its token or hid the acquire hint");
        var diagnostics = (await Call(stopped, "seat_capabilities", new JsonObject())).Obj("structuredContent");
        Require(diagnostics?.Str("state") == "stopped" && diagnostics.Bool("daemonRunning") == true && diagnostics.Str("summary") == McpServer.SeatStopped,
            "diagnostics on a stopped seat failed instead of reporting it");
        return "MCP identities, cached tokens, errors, stable restart recovery, stale-connection refusal, no relaunch after quit and stopped-seat reporting";
    }

    public static async Task<string> StartupAndStop()
    {
        int prerequisites = 0, starts = 0;
        using var daemon = new Daemon.AnodeDaemon(new Daemon.SeatOptions(), findChild: () => null,
            blockingSummary: () => { prerequisites++; return "injected unavailable prerequisites"; },
            startHost: () => { starts++; return Task.CompletedTask; }, logoff: _ => null, disconnectViewer: () => { });
        var invalid = Lease("A", "acquire"); invalid["ttlSeconds"] = 601;
        Require((await daemon.HandleControlAsync(invalid)).Bool("ok") == false, "invalid acquisition reached startup");
        invalid = Lease("A", "acquire"); invalid["agentId"] = "invalid agent";
        Require((await daemon.HandleControlAsync(invalid)).Bool("ok") == false, "invalid identity reached startup");
        Require(prerequisites == 0 && starts == 0, "ownership validation ran after prerequisites/startup");
        await daemon.StopSeatAsync("injected ownership test; no live seat");
        Require((await daemon.StartSeatAsync(expectedStopVersion: 0)).Bool("ok") == false && prerequisites == 0,
            "an acquisition queued before Stop restarted the seat");
        Require((await daemon.HandleControlAsync(Lease("A", "status"))).Bool("ok") == false && prerequisites == 0,
            "ownership status tried to start a stopped seat");
        var onBehalf = Lease("A", "acquire"); onBehalf["startSeat"] = false;
        Require((await daemon.HandleControlAsync(onBehalf)).Bool("ok") == false && prerequisites == 0 && starts == 0,
            "an acquisition made on an agent's behalf started a stopped seat");
        Require((await daemon.HandleControlAsync(Lease("A", "acquire"))).Bool("ok") == false && prerequisites == 1 && starts == 0,
            "explicit acquisition after Stop did not check the injected prerequisites");
        return "daemon validates before startup, pending acquisition cannot undo Stop, and neither lease status nor helper acquisition starts a seat";
    }
}
