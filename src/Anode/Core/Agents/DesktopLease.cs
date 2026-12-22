using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Anode.Core.Bridge;

namespace Anode.Core.Agents;

/// <summary>
/// Fences queued desktop work and prevents transfer while an admitted action is running.
/// Agents waiting for the desktop form a first-come line. A place is kept only while its agent
/// keeps asking, so the desktop is never granted to an agent that has gone away.
/// </summary>
internal sealed class DesktopLease
{
    /// <summary>How long a waiting agent keeps its place after it last asked for the desktop.</summary>
    internal const int PlaceHoldMs = 5000;
    private const int DefaultTtlMs = 120_000;

    private sealed class Waiter(string agent, string? name, long seen)
    {
        public string Agent { get; } = agent;
        public string? Name { get; set; } = name;
        public long Seen { get; set; } = seen;
    }

    private readonly object _state = new();
    private readonly SemaphoreSlim _interaction = new(1, 1);
    private readonly Func<long> _milliseconds;
    private readonly Action _invalidateReferences;
    private readonly Func<string, int> _cancelJobs;
    private readonly Action<string> _record;
    private readonly Func<int, long, bool> _clientAlive;
    private readonly List<Waiter> _line = new();
    private string? _owner, _ownerName, _token;
    private long _expires, _ttl = DefaultTtlMs;
    private int? _clientPid;
    private long _clientStarted;
    private bool _active;

    /// <param name="record">Receives a line for the log each time the desktop changes hands or an action runs out of time.</param>
    public DesktopLease(Action? invalidateReferences = null, Func<string, int>? cancelJobs = null, Func<long>? milliseconds = null,
        Action<string>? record = null, Func<int, long, bool>? clientAlive = null)
    {
        _invalidateReferences = invalidateReferences ?? (() => { });
        _cancelJobs = cancelJobs ?? (_ => 0);
        _milliseconds = milliseconds ?? (() => Environment.TickCount64);
        _record = record ?? (_ => { });
        _clientAlive = clientAlive ?? ((pid, started) => ClientAlive(pid, started));
    }

    internal static bool ClientAlive(int pid, long started, Func<int, long>? readStarted = null)
    {
        try { return (readStarted ?? ProcessStarted)(pid) == started; }
        catch (ArgumentException) { return false; } // GetProcessById: no such process.
        catch { return true; } // An unreadable process is not evidence of exit.
    }

    private static long ProcessStarted(int pid)
    {
        using var process = Process.GetProcessById(pid);
        return process.HasExited ? 0 : process.StartTime.ToUniversalTime().ToFileTimeUtc();
    }

    private void RememberClient(JsonObject request)
    {
        _clientPid = request.Int("clientPid");
        _clientStarted = request["clientStarted"]?.GetValue<long>() ?? 0;
    }

    private void Expire()
    {
        long now = _milliseconds();
        _line.RemoveAll(waiter => now - waiter.Seen > PlaceHoldMs);
        if (!_active && _owner is not null && _expires <= now)
        {
            _record($"desktop lease of {Label(_owner, _ownerName)} expired");
            EndLease();
        }
        else if (!_active && _owner is not null && _clientPid is int pid && !_clientAlive(pid, _clientStarted))
        {
            _record($"desktop lease of {Label(_owner, _ownerName)} ended: its client process exited");
            EndLease();
        }
    }

    private void EndLease()
    {
        // Called only with the state lock held and no admitted desktop operation.
        // If cleanup fails, keep the expired owner and refuse transfer until cleanup succeeds.
        _invalidateReferences();
        _owner = null; _ownerName = null; _token = null;
        _clientPid = null; _clientStarted = 0;
    }

    public void ExpireIdle() { lock (_state) Expire(); }

    private static string Label(string agent, string? name) =>
        name is null ? agent : $"{name} ({(agent.Length > 10 ? agent[..10] : agent)})";

    private JsonObject State(string? caller, bool includeToken = false)
    {
        long remaining = _owner is null ? 0 : Math.Max(0, _expires - _milliseconds());
        int position = caller is null ? 0 : _line.FindIndex(waiter => waiter.Agent == caller) + 1;
        var line = new JsonArray(_line.Select(waiter => (JsonNode)new JsonObject { ["agentId"] = waiter.Agent, ["agentName"] = waiter.Name }).ToArray());
        string waiting = _line.Count switch { 0 => "", 1 => " 1 agent is waiting.", int n => $" {n} agents are waiting." };
        string place = position > 0 ? $" You are number {position} in line; ask again within {PlaceHoldMs / 1000} s to keep your place." : waiting;
        string summary = _owner is null
            ? (_line.Count == 0 ? "The desktop is available." : "The desktop is being handed to the next agent in line." + place)
            : _owner == caller
                ? $"You hold the desktop lease; {remaining / 1000} s left, extended by each desktop action." + (_line.Count > 0 ? waiting + " Release it when you finish." : "")
                : $"Desktop in use by {Label(_owner, _ownerName)}; {remaining / 1000} s left." + place;
        return new JsonObject
        {
            ["agentId"] = caller, ["ownerAgentId"] = _owner, ["ownerName"] = _ownerName,
            ["expiresInMs"] = remaining,
            ["operationRunning"] = _active,
            ["waiting"] = line,
            ["queuePosition"] = position > 0 ? position : null,
            ["leaseToken"] = includeToken ? _token : null,
            ["summary"] = summary
        };
    }

    private JsonObject Fail(string code, string message, string? caller)
    {
        var failure = JsonLine.Fail(message);
        failure["errorCode"] = code;
        failure["result"] = State(caller);
        return failure;
    }

    private JsonObject? Check(JsonObject request)
    {
        Expire();
        // An action still running keeps its owner's lease, even past the lifetime; it ends only once the action has.
        if (_token is null || !_active && _expires <= _milliseconds())
            return Fail("lease_expired", "The desktop lease is absent or expired. Acquire again and observe the desktop before acting.", request.Str("agentId"));
        if (_owner != request.Str("agentId"))
            return Fail("seat_busy", $"The desktop is busy with {Label(_owner!, _ownerName)}. Wait until it releases the lease or the lease expires.", request.Str("agentId"));
        if (_token != request.Str("leaseToken"))
            return Fail("stale_lease", "This request belongs to an earlier lease. Acquire again and observe before issuing new actions; do not replay uncertain input.", request.Str("agentId"));
        return null;
    }

    private JsonObject Manage(JsonObject request)
    {
        lock (_state)
        {
            Expire();
            string agent = request.Str("agentId")!;
            string action = request.Str("action") ?? "status";
            if (action == "status") return JsonLine.Ok(State(agent));
            if (action == "acquire")
            {
                long now = _milliseconds();
                // An uncertain acquire can be recovered without silently extending its lifetime.
                if (_owner == agent && (_expires > now || _active))
                {
                    RememberClient(request);
                    return JsonLine.Ok(State(agent, includeToken: true));
                }
                int place = _line.FindIndex(waiter => waiter.Agent == agent);
                if (_owner is not null || place > 0 || (place < 0 && _line.Count > 0))
                {
                    // Waiting keeps (or takes) a place in line; the desktop goes to the first agent still asking.
                    if (request.Int("waitSeconds") is > 0)
                    {
                        if (place < 0) _line.Add(new Waiter(agent, request.Str("agentName"), now));
                        else { _line[place].Seen = now; _line[place].Name = request.Str("agentName") ?? _line[place].Name; }
                    }
                    var state = State(agent);
                    return Fail("seat_busy", state.Str("summary") + (state["queuePosition"] is null ? " Acquire with waitSeconds to wait in line." : ""), agent);
                }
                _owner = agent;
                _ownerName = request.Str("agentName") ?? (place == 0 ? _line[0].Name : null);
                _line.RemoveAll(waiter => waiter.Agent == agent);
                _token = "l_" + Guid.NewGuid().ToString("N");
                _ttl = (request.Int("ttlSeconds") ?? DefaultTtlMs / 1000) * 1000L;
                _expires = now + _ttl;
                RememberClient(request);
                _record($"desktop lease taken by {Label(agent, _ownerName)}");
                return JsonLine.Ok(State(agent, includeToken: true));
            }
            if (Check(request) is { } error) return error;
            if (action == "renew")
            {
                _ttl = (request.Int("ttlSeconds") ?? DefaultTtlMs / 1000) * 1000L;
                _expires = _milliseconds() + _ttl;
                RememberClient(request);
                return JsonLine.Ok(State(agent, includeToken: true));
            }
            if (_active) return Fail("seat_busy", "Wait for this agent's in-flight desktop operation to finish before releasing its lease.", agent);
            int cancelled = request.Bool("cancelJobs") == true ? _cancelJobs(agent) : 0;
            _expires = _milliseconds();
            _record($"desktop lease released by {Label(agent, _ownerName)}");
            EndLease();
            var result = State(agent);
            result["cancelledJobs"] = cancelled;
            return JsonLine.Ok(result);
        }
    }

    /// <summary>
    /// When an action is stopped: a second, or an eighth of a shorter time, before its caller gives up, so even an
    /// action cut short answers in time and the caller's connection survives.
    /// </summary>
    internal static int StopAfterMs(int timeoutMs) => Math.Max(1, timeoutMs - Math.Min(1000, timeoutMs / 8));

    /// <summary>
    /// The failure for a desktop action its deadline cut short. It names the time the request had and says whether
    /// the action had started: one still waiting for the desktop did nothing, one stopped partway may have done some,
    /// unless it only reads.
    /// </summary>
    private JsonObject TimedOut(string op, int timeoutMs, bool started)
    {
        string time = timeoutMs < 1000 ? $"{timeoutMs} ms" : (timeoutMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " s";
        string message = !started
            ? $"The request ran out of its {time} while it waited behind an earlier desktop action, so it never started. Nothing was done."
            : $"The desktop action ran out of its {time} and was stopped. " + (Mcp.Tools.ReadsOnly(op)
                ? "It only reads the desktop, so nothing changed, and it is safe to repeat."
                : op == "exec.start"
                    ? "The command may have started: look for it with seat_job action=list before starting it again."
                    : "Part of it may have run: observe the desktop before acting again, and don't repeat it unseen.");
        _record($"'{op}' ran out of its {time}" + (started ? " and was stopped" : " before it got the desktop"));
        var failure = JsonLine.Fail(message);
        failure["errorCode"] = "timed_out";
        failure["started"] = started;
        return failure;
    }

    public async Task<JsonObject> HandleAsync(JsonObject request,
        Func<JsonObject, CancellationToken, Task<JsonObject>> dispatch, CancellationToken cancel = default)
    {
        long arrived = _milliseconds();
        if (AgentAccess.Validate(request) is { } invalid) return JsonLine.Fail(invalid);
        string op = request.Str("op") ?? "";
        if (Mcp.Tools.ValidateOperation(op, AgentAccess.Arguments(request)) is { } badArgs) return JsonLine.Fail(badArgs);
        cancel.ThrowIfCancellationRequested();
        if (op == "lease") return Manage(request);
        bool leased = AgentAccess.RequiresLease(op);
        // Capabilities need no lease, but wait for the desktop worker like the operations that do, so they have a deadline too:
        // without one, a late reply would cost the daemon its connection to the seat for every agent.
        if (!leased && op != "desktop.capabilities") return await dispatch(request, cancel).ConfigureAwait(false);
        if (leased) lock (_state) { if (Check(request) is { } error) return error; }

        int timeoutMs = request.Int("timeoutMs") ?? 60000;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(StopAfterMs(timeoutMs));
        // Only the deadline's own cancellation is a timeout; a stopping seat still cancels as before.
        bool OutOfTime() => deadline.IsCancellationRequested && !cancel.IsCancellationRequested;
        if (!leased)
        {
            try { return await dispatch(request, deadline.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (OutOfTime()) { return TimedOut(op, timeoutMs, started: true); }
        }
        try { await _interaction.WaitAsync(deadline.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (OutOfTime()) { return TimedOut(op, timeoutMs, started: false); }
        bool admitted = false;
        try
        {
            deadline.Token.ThrowIfCancellationRequested();
            lock (_state)
            {
                // Check again after queueing. A released, replaced or expired token never gets input.
                if (Check(request) is { } error) return error;
                _active = admitted = true;
                // Working keeps the lease: each admitted action extends it to a full lifetime from its
                // start, so only an idle owner needs renew. It never revives an expired lease.
                _expires = Math.Max(_expires, _milliseconds() + _ttl);
            }
            // Waiting for an earlier action of this agent comes off the time this one has.
            AgentAccess.Spend(request, _milliseconds() - arrived);
            var response = await dispatch(request, deadline.Token).ConfigureAwait(false);
            // Tell the owner someone is waiting, so it can hand the desktop on when it finishes.
            lock (_state) { if (_line.Count > 0) response["waitingAgents"] = _line.Count; }
            return response;
        }
        catch (OperationCanceledException) when (OutOfTime()) { return TimedOut(op, timeoutMs, admitted); }
        finally
        {
            try
            {
                if (admitted) lock (_state)
                {
                    _active = false;
                    // And a full lifetime from its end, so an action longer than the lifetime, such as a Steam
                    // launch, leaves its owner the desktop rather than a lease that ran out while it worked.
                    _expires = Math.Max(_expires, _milliseconds() + _ttl);
                    Expire();
                }
            }
            finally { _interaction.Release(); }
        }
    }
}
