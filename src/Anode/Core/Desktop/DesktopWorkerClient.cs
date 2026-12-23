using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Anode.Core.Bridge;
using Anode.Core.Display;
using Anode.Core.Processes;
using Anode.Core.Util;

namespace Anode.Core.Desktop;

/// <summary>
/// The seat host's side of the desktop worker. One worker process serves the window list, capabilities, observations
/// and control actions in turn, so each doesn't pay for a process of its own; a window action still gets one.
///
/// A worker that ran out of time, answered out of turn or lost its caller is ended, never asked again: a stuck UI
/// Automation call can't be cancelled, and a late reply must not reach a later request. No request is ever sent twice.
/// </summary>
internal sealed class DesktopWorkerClient : IDisposable
{
    /// <param name="Start">From starting the process until it has verified its seat.</param>
    /// <param name="Take">From sending a request until the worker says it has it.</param>
    /// <param name="Work">From then until its reply.</param>
    /// <param name="Idle">How long an unused worker stays. It holds references into the apps it has read.</param>
    /// <param name="Requests">How many requests one worker serves.</param>
    internal sealed record Limits(TimeSpan Start, TimeSpan Take, TimeSpan Work, TimeSpan Idle, int Requests)
    {
        // The first three together stay under the 59 seconds a desktop call has in the seat host.
        public static readonly Limits Default = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(2), 200);

        /// <summary>The clock they run on. The self-test holds it still, so that no check depends on how fast the PC is.</summary>
        public TimeProvider Time { get; init; } = TimeProvider.System;
    }

    private const int MaxRequestChars = 131_072, MaxReplyChars = 4_000_000;
    private const string Busy = "A PC whose CPU is near its limit can cause this";
    private const string Uncertain = "It may already have taken effect. Inspect again; do not replay it.";

    private readonly Func<ProcessStartInfo> _worker;
    private readonly Limits _limits;
    private readonly Func<DisplayMode> _display;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stopping = new();
    private readonly ITimer _idle;
    private Task<Worker>? _warm;

    /// <remarks>The parameters are for checks, which run stand-in workers.</remarks>
    public DesktopWorkerClient(Func<ProcessStartInfo>? worker = null, Limits? limits = null, Func<DisplayMode>? display = null)
    {
        _worker = worker ?? (() => new ProcessStartInfo(Env.ExecutablePath) { ArgumentList = { "__desktop-worker" } });
        _limits = limits ?? Limits.Default;
        _display = display ?? SeatDisplay.Measure;
        _idle = _limits.Time.CreateTimer(_ =>
        {
            // A request that holds the gate, of either kind, sets the timer again when it lets go.
            if (!_gate.Wait(0)) return;
            try { Retire(); } finally { _gate.Release(); }
        }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public async Task<JsonObject> CallAsync(JsonObject request, CancellationToken cancel)
    {
        await _gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_stopping.IsCancellationRequested, this);
            // A window action joins the input queues of the seat's foreground thread. Its process ends with it, so nothing
            // of that, nor of the foreground rights Windows gives a process, is left for a later request. Pressing a Win32
            // button joins them too, but on a thread that ends (WindowAccess.PrepareButton).
            if (request.Str("op") == "window")
            {
                using var once = await Task.Run(() => StartAsync(cancel), cancel).ConfigureAwait(false);
                return await once.AskAsync(request, _limits, cancel).ConfigureAwait(false);
            }
            var worker = await WarmAsync(cancel).ConfigureAwait(false);
            try { return await worker.AskAsync(request, _limits, cancel).ConfigureAwait(false); }
            finally { if (!Usable(worker)) Retire(); }
        }
        finally
        {
            _gate.Release();
            _idle.Change(_limits.Idle, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// The worker that serves next. A start belongs to no single request: when its caller gives up, as a short seat_wait
    /// does on a busy PC, the start goes on and the next request uses it.
    /// </summary>
    private async Task<Worker> WarmAsync(CancellationToken cancel)
    {
        // Dispose clears the field without the gate.
        var warm = _warm;
        if (warm is { IsCompleted: true } && !(warm.IsCompletedSuccessfully && Usable(warm.Result)))
        {
            Retire();
            warm = null;
        }
        if (warm is null) _warm = warm = Task.Run(() => StartAsync(_stopping.Token));
        return await warm.WaitAsync(cancel).ConfigureAwait(false);
    }

    /// <summary>A display change gets a new worker, which reads window and control bounds at the new scale from its start.</summary>
    private bool Usable(Worker worker) => worker.Alive && worker.Asked < _limits.Requests && worker.Display == _display();

    private void Retire() => Interlocked.Exchange(ref _warm, null)?.ContinueWith(
        started => { if (started.IsCompletedSuccessfully) started.Result.Dispose(); else _ = started.Exception; },
        CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private async Task<Worker> StartAsync(CancellationToken cancel)
    {
        long started = _limits.Time.GetTimestamp();
        var worker = new Worker(_worker(), _display());
        try
        {
            var left = _limits.Start - _limits.Time.GetElapsedTime(started);
            var ready = await InTime(worker.ReadAsync(), left > TimeSpan.Zero ? left : TimeSpan.Zero, _limits.Time, $"Anode's inspection worker did not start "
                + $"within {Seconds(_limits.Start)}, so nothing was sent to any app. {Busy}; inspect again when it is less busy.", cancel).ConfigureAwait(false);
            DesktopWorker.ParseResult(ready); // Fails when the daemon did not verify this seat, or did not answer.
            var took = _limits.Time.GetElapsedTime(started);
            if (took > TimeSpan.FromSeconds(2)) Log.Info($"desktop worker took {Seconds(took)} to start");
            return worker;
        }
        catch (Exception ex)
        {
            worker.Dispose();
            if (ex is IOException) throw new InvalidOperationException("The seat's inspection worker ended while it started, so nothing was sent to any app.");
            throw;
        }
    }

    /// <summary>Waits no longer than <paramref name="limit"/>. The step itself can't be cancelled; ending its worker ends it.</summary>
    private static async Task<JsonObject> InTime(Task<JsonObject> step, TimeSpan limit, TimeProvider time, string late, CancellationToken cancel)
    {
        try { return await step.WaitAsync(limit, time, cancel).ConfigureAwait(false); }
        catch (TimeoutException) { throw new TimeoutException(late); }
    }

    /// <summary>What ran out of time once the worker had the request. Only an observation waits for an app's accessibility provider.</summary>
    private static string Late(JsonObject request, TimeSpan limit) => request.Str("op") switch
    {
        "element" or "window" => $"The app did not finish the action within {Seconds(limit)}. {Uncertain} {Busy}.",
        "observe" => $"The app's accessibility provider did not respond within {Seconds(limit)}. The seat remains available; "
            + $"inspect another window or try a smaller tree. {Busy} too.",
        "windows" => $"Listing the seat's windows took longer than {Seconds(limit)}. {Busy}; try again when it is less busy.",
        _ => $"Reading what the seat can do took longer than {Seconds(limit)}. {Busy}; try again when it is less busy."
    };

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture) + " seconds";

    public void Dispose()
    {
        _stopping.Cancel();
        Retire();
    }

    /// <summary>One worker process. The seat host's job object owns it, so it ends with the host even while an app holds it.</summary>
    private sealed class Worker : IDisposable
    {
        private readonly ExecutionJobObject _owner = new();
        private readonly Process _process;
        private bool _inTurn = true;

        public DisplayMode Display { get; }
        public int Asked { get; private set; }
        public bool Alive => _inTurn && !_process.HasExited;

        public Worker(ProcessStartInfo info, DisplayMode display)
        {
            Display = display;
            info.UseShellExecute = false; info.CreateNoWindow = true; info.WindowStyle = ProcessWindowStyle.Hidden;
            info.RedirectStandardInput = info.RedirectStandardOutput = true;
            info.StandardInputEncoding = info.StandardOutputEncoding = JsonLine.Utf8;
            _process = Process.Start(info) ?? throw new InvalidOperationException("Could not start the seat inspection worker.");
            // It is asked nothing before this, and ends when its input closes, so a host that dies here leaves no worker.
            try { _owner.Assign(_process); }
            catch { Dispose(); throw; }
        }

        /// <summary>The worker's next line. An ended worker, or one that writes something else, throws <see cref="IOException"/>.</summary>
        public async Task<JsonObject> ReadAsync()
        {
            string line = await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false) ?? throw new IOException("The worker ended.");
            if (line.Length > MaxReplyChars) throw new InvalidOperationException("The accessibility result exceeded its size limit.");
            return JsonLine.Parse(line) ?? throw new IOException("The worker wrote something other than a reply.");
        }

        public async Task<JsonObject> AskAsync(JsonObject request, Limits limits, CancellationToken cancel)
        {
            int id = ++Asked;
            string text = new JsonObject { ["id"] = id, ["request"] = request.DeepClone() }.ToJsonString();
            if (text.Length > MaxRequestChars) throw new ArgumentException("Worker request is too large.");
            // Its caller can have given up while the worker started; until here nothing was sent.
            cancel.ThrowIfCancellationRequested();
            // An element or window action may have run, whatever goes wrong once it is sent.
            bool acts = request.Str("op") is "element" or "window";
            // Out of turn until its reply is in: whatever ends this request early ends the worker.
            _inTurn = false;
            try
            {
                var taken = await InTime(SendAsync(text), limits.Take, limits.Time, $"Anode's inspection worker did not take the request within {Seconds(limits.Take)}. "
                    + (acts ? $"{Uncertain} {Busy}." : $"{Busy}; try again when it is less busy."), cancel).ConfigureAwait(false);
                if (taken.Int("taken") != id) throw new IOException("The worker took another request.");
                var reply = await InTime(ReadAsync(), limits.Work, limits.Time, Late(request, limits.Work), cancel).ConfigureAwait(false);
                if (reply.Int("id") != id) throw new IOException("The worker answered another request.");
                _inTurn = reply.Bool("last") != true;
                return DesktopWorker.ParseResult(reply);
            }
            catch (IOException)
            {
                throw new InvalidOperationException("The seat's inspection worker stopped before it answered. " + (acts ? Uncertain : "Try again."));
            }
        }

        /// <summary>Sends one line and reads the worker's word that it has it. Never logged: it can hold document or form contents.</summary>
        private async Task<JsonObject> SendAsync(string text)
        {
            await _process.StandardInput.WriteLineAsync(text).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync().ConfigureAwait(false);
            return await ReadAsync().ConfigureAwait(false);
        }

        public void Dispose()
        {
            _inTurn = false;
            _owner.Dispose(); // Ends the process: Windows ends a job's processes when its only handle closes.
            try { _process.Kill(); } catch { } // For a worker the job never got.
            try { _process.StandardInput.Dispose(); } catch { } // A write it never took fails here.
            try { _process.StandardOutput.Dispose(); } catch { }
            _process.Dispose();
        }
    }
}
