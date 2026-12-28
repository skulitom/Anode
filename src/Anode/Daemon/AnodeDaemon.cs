using System.Text.Json.Nodes;
using System.Diagnostics;
using Anode.Core.Bridge;
using Anode.Core.Display;
using Anode.Core.Launch;
using Anode.Core.Session;
using Anode.Core.Util;

namespace Anode.Daemon;

/// <summary>
/// Owns the seat for as long as it exists.
///
/// The daemon runs in the user's own session. It brings a child session up through the
/// viewer, drops the seat host into it, and then does very little: it forwards work to
/// the seat host and it can kill the seat. Keeping the lifecycle in one place is what
/// makes the stop button trustworthy, because there is exactly one thing to stop.
/// </summary>
internal sealed class AnodeDaemon : IDisposable
{
    private readonly SeatOptions _options;
    private readonly SemaphoreSlim _seatGate = new(1, 1);
    private readonly object _lifecycleGate = new();
    private BringUpCancellation _bringUpCancellation = new();
    private volatile bool _stopRequested;
    private int _stopVersion;
    private bool _reconnecting;
    private bool _promptForCredentials;
    private bool _seatSignedInWithPassword;
    private int _connectionAttempt;
    // Protected by _lifecycleGate until the host startup takes ownership after login.
    private StartupTiming? _viewerTiming;
    private TaskCompletionSource _stateChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Func<uint?> _findChild;
    private readonly Func<string?> _blockingSummary;
    private readonly Func<Task> _startHost;
    private readonly Func<bool, uint?> _logoff;
    private readonly Action _disconnectViewer;
    private readonly Func<DisplayMode, bool, CancellationToken, Task> _changeDisplay;
    private readonly Func<int?> _forceGuest;
    private readonly Action _endMessageLoop;
    private readonly Action<int> _exitProcess;
    private readonly TimeSpan _quitGrace;
    private int _quitting;
    private volatile bool _messageLoopEnded;

    private SeatWindow? _window;
    private JsonPipeServer? _control;
    private System.Threading.Timer? _deskWatch;
    private int _watchingDesk;
    private JsonPipeClient? _seat;
    private uint? _sessionId;
    private bool _hostReady;
    private string _state = "starting";
    private string _lastError = string.Empty;
    private DateTime _startedUtc = DateTime.UtcNow;
    /// <summary>The display the seat showed when it first became ready, which a reset and a lease's end restore.</summary>
    private DisplayMode? _startDisplay;
    /// <summary>The display an agent chose, or the one the seat showed instead, which every later viewer connection asks for until the seat stops.</summary>
    private DisplayMode? _display;
    private bool _changingDisplay;
    private TaskCompletionSource? _displayLogin;

    internal AnodeDaemon(SeatOptions options, Func<uint?>? findChild = null, Func<string?>? blockingSummary = null,
        Func<Task>? startHost = null, Func<bool, uint?>? logoff = null, Action? disconnectViewer = null,
        Func<DisplayMode, bool, CancellationToken, Task>? changeDisplay = null, Action? endMessageLoop = null,
        Action<int>? exitProcess = null, TimeSpan? quitGrace = null, Func<int?>? forceGuest = null)
    {
        _options = options;
        _promptForCredentials = options.PromptForCredentials;
        _findChild = findChild ?? ChildSession.TryGetId;
        _blockingSummary = blockingSummary ?? Preconditions.BlockingSummary;
        _startHost = startHost ?? BringUpSeatAsync;
        _logoff = logoff ?? ChildSession.Logoff;
        _disconnectViewer = disconnectViewer ?? (() => _window?.BeginInvoke(new Action(() => _window.Viewer.Disconnect())));
        _changeDisplay = changeDisplay ?? ChangeViewerDisplayAsync;
        _forceGuest = forceGuest ?? LocalAccountSignIn.ForceGuestOrNull;
        _endMessageLoop = endMessageLoop ?? EndMessageLoop;
        // Only Run ends the process; a daemon made for a check never ends the process running it.
        _exitProcess = exitProcess ?? (_ => { });
        _quitGrace = quitGrace ?? TimeSpan.FromSeconds(5);
    }

    public static int Run(SeatOptions options)
    {
        Log.SetRole("daemon");
        Log.Info($"starting in session {ChildSession.CurrentSessionId()}; log path: {Env.LogPath}");

        using var single = new Mutex(true, Env.DaemonMutex, out bool acquired);
        if (!acquired)
        {
            Console.Error.WriteLine("Anode is already running. Use `anode status`, or `anode kill` to stop the seat.");
            Log.Warn("another daemon already owns the seat");
            return 2;
        }

        using var seat = SeatSlot.Claim(out string? taken);
        if (seat is null)
        {
            Console.Error.WriteLine(taken);
            Log.Warn("not starting: " + taken);
            return 3;
        }
        // A seat that ended without its daemon, for example at a restart, left its entries behind.
        ClearEndedPads(null);

        var checks = Preconditions.Run();
        if (Preconditions.AnyFailed(checks))
        {
            Console.Error.WriteLine("Anode cannot bring a seat up yet:");
            foreach (var check in checks.Where(c => c.State == CheckLevel.Fail))
            {
                Console.Error.WriteLine($"  x {check.Name}: {check.Detail}");
                Log.Error($"startup blocked: {check.Name}: {check.Detail}. {check.Fix}");
                if (check.Fix is not null) Console.Error.WriteLine($"    {check.Fix}");
            }
            return 3;
        }

        ResidentApps.Warn(ResidentApps.Conflict(checks));
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var daemon = new AnodeDaemon(options, exitProcess: Environment.Exit);
        return daemon.Start();
    }

    private int Start()
    {
        // Must precede ActiveX creation. This affects the current user's RDP clients,
        // not machine security or the child-session authentication settings.
        try { if (_options.ConfigureBackgroundRendering) BackgroundRendering.Configure(); }
        catch (Exception ex) { Log.Warn("Background rendering could not be configured: " + ex.Message); }
        _window = new SeatWindow(_options);
        _window.StopSeatRequested += () => _ = StopSeatAsync("stopped from the viewer");
        _window.ReconnectRequested += () => _ = ReconnectAsync();
        _window.SignInRequested += () => _ = ReconnectAsync(promptForCredentials: true);
        _window.QuitRequested += Quit;
        _window.Viewer.Connected += OnViewerConnected;
        _window.Viewer.LoginComplete += OnViewerLoginComplete;
        _window.Viewer.Disconnected += OnViewerDisconnected;
        _window.Viewer.LogonError += OnViewerLogonError;
        _window.Viewer.FatalError += code => FailStartup("error", $"The Remote Desktop control failed (error {code}).");
        _window.Viewer.AuthenticationPrompt += () =>
            _window?.SetStatus("Windows needs your attention in its sign-in dialog. The seat is not ready until sign-in succeeds.");

        _control = new JsonPipeServer(Env.ControlPipe, HandleControlAsync);
        _control.Start();
        Log.Info($"control pipe listening on \\\\.\\pipe\\{Env.ControlPipe}");
        _deskWatch = new System.Threading.Timer(_ => _ = WatchDeskAsync(), null, 2000, 2000);

        if (_options.ShowWindow)
        {
            _window.Shown += (_, _) => BeginConnect();
            _window.Show();
        }
        else
        {
            _window.CreateHiddenViewer();
            _window.BeginInvoke(new Action(BeginConnect));
        }

        Application.Run();
        MessageLoopEnded();
        return 0;
    }

    /// <summary>The window's message loop has returned, so the process ends without the quit fallback.</summary>
    internal void MessageLoopEnded() => _messageLoopEnded = true;

    private void BeginConnect()
    {
        if (_stopRequested) return;
        try
        {
            SetState("connecting", _promptForCredentials
                ? "Sign in to the seat using the Windows credential dialog. Your current desktop stays signed in."
                : "Creating the seat...");
            if (_promptForCredentials) _window!.ClearNoActivate();
            DateTime started = DateTime.UtcNow;
            int attempt = Interlocked.Increment(ref _connectionAttempt);
            var options = ConnectOptions(_display) with { PromptForCredentials = _promptForCredentials };
            _window!.SetSeatSize(options.Width, options.Height);
            _window.Viewer.ConnectToChildSession(options);
            // During an explicit prompt Windows may retry after a failed credential
            // attempt. Its intermediate event-log failures are not terminal yet.
            if (!_promptForCredentials)
                _ = MonitorConnectionAsync(started, attempt, _bringUpCancellation.Token);
        }
        catch (Exception ex)
        {
            Log.Error("could not start the viewer connection", ex);
            SetState("error", $"Could not start the seat: {ex.Message}");
        }
    }

    private async Task MonitorConnectionAsync(DateTime started, int attempt, CancellationToken cancel)
    {
        try
        {
            while (DateTime.UtcNow - started < TimeSpan.FromSeconds(120))
            {
                await Task.Delay(500, cancel).ConfigureAwait(false);
                lock (_lifecycleGate)
                    if (attempt != _connectionAttempt || _state != "connecting" || cancel.IsCancellationRequested) return;
                string? failure = RdpStartupDiagnostics.FindFailure(started);
                if (failure is null) continue;
                lock (_lifecycleGate)
                {
                    if (attempt == _connectionAttempt && _state == "connecting" && !cancel.IsCancellationRequested)
                        FailStartup("error", WithSignInHint(failure));
                }
                return;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception ex) { Log.Warn($"could not inspect the RDP startup event log: {ex.Message}"); }
    }

    // ------------------------------------------------------------ viewer events

    internal void OnViewerConnected()
    {
        lock (_lifecycleGate)
        {
            // A reconnect for a new display keeps the seat ready; its login completes the change.
            if (_reconnecting || _changingDisplay) return;
            if (_stopRequested || _bringUpCancellation.IsCancellationRequested)
            {
                _window?.Viewer.Disconnect();
                return;
            }
            _window?.ClearNoActivate();
            SetState("signing-in", "The seat is connected. Waiting for Windows to finish signing it in...");
        }
    }

    internal void OnViewerLoginComplete()
    {
        lock (_lifecycleGate)
        {
            if (_changingDisplay)
            {
                // The seat host never went away, so there is no host to start.
                _displayLogin?.TrySetResult();
                return;
            }
            if (_stopRequested || _reconnecting || _bringUpCancellation.IsCancellationRequested) return;
            _seatSignedInWithPassword = _promptForCredentials;
        }
        // Connected only confirms the RDP transport. A reserved child-session ID
        // can exist before Windows has logged in and cannot host a process yet.
        _ = _startHost();
    }

    internal void OnViewerLogonError(int code)
    {
        lock (_lifecycleGate)
            if (_stopRequested || _reconnecting || _bringUpCancellation.IsCancellationRequested) return;
        // OnLogonError also reports continuing login and dialogs, not only failures:
        // https://learn.microsoft.com/windows/win32/termserv/imstscaxevents-onlogonerror
        if (code is -2 or -4 or -5 or 3)
        {
            Log.Info($"Windows sign-in notification {code}; waiting for completed login");
            return;
        }
        lock (_lifecycleGate)
        {
            if (_changingDisplay)
            {
                _displayLogin?.TrySetException(new InvalidOperationException($"Windows did not sign the viewer back in (error {code})."));
                return;
            }
        }
        if (_promptForCredentials && code is 0 or 1 or 2 or unchecked((int)0xC000006D) or unchecked((int)0xC0000224))
        {
            Log.Warn($"Windows requested another sign-in attempt (code {code})");
            _window?.SetStatus(WithSignInHint("Windows needs your attention in the sign-in dialog. The seat is not ready yet."));
            return;
        }
        // The daemon is still running, so `anode start --sign-in` would be refused here.
        // A known cause goes first: with it, the Sign in advice below can't help either.
        string cause = LocalAccountSignIn.FailureHint(_forceGuest()) is { } hint ? hint + " " : string.Empty;
        FailStartup("logon-error", $"The seat could not sign in (error {code}). {cause}With Windows Hello or a PIN, the user can open the viewer (`anode show` or the tray icon), click Sign in in its header and enter the account password. See {Links.Troubleshooting}#it-asks-for-a-password-every-time");
    }

    internal void OnViewerDisconnected(int reason)
    {
        string why = $"{_window?.Viewer.DescribeDisconnect(reason) ?? RdpDisconnect.Explain(reason)} (disconnect reason {reason})";
        lock (_lifecycleGate)
        {
            // Disconnect is also raised for our deliberate Stop/Reconnect actions.
            if (_stopRequested || _reconnecting) return;
            // And for a reconnect at a new display, which reports a failed connection itself. The viewer's own
            // disconnect can be reported after the new connection has begun; only an ended connection fails it.
            if (_changingDisplay)
            {
                if (_window?.Viewer.ConnectionState is null or 0) _displayLogin?.TrySetException(new InvalidOperationException(why));
                return;
            }
            uint? stillThere = _findChild();
            bool starting = _state is "starting" or "connecting" or "signing-in" or "starting-agent";
            bool failed = _state is "error" or "logon-error";
            if (starting || failed || stillThere is null)
            {
                _bringUpCancellation.Fail();
                _hostReady = false;
                _sessionId = stillThere;
                DisposeSeatClient();
                if (failed) Log.Info($"disconnect after startup failure: {why}");
                // Network Level Authentication runs while connecting, where a Guest-only sharing model fails it; once
                // the viewer is connected, it has passed.
                else if (starting) SetState("error", _state is "starting" or "connecting"
                    ? WithSignInHint($"The seat could not start. {why}") : $"The seat could not start. {why}");
                else
                {
                    _seatSignedInWithPassword = false;
                    _lastError = $"The seat is gone. {why}";
                    SetState("stopped", _lastError);
                }
            }
            else
            {
                SetState("detached", ViewerDetachedMessage(why));
            }
        }
        _window?.SetSeatInfo(_sessionId, _hostReady);
    }

    private string ViewerDetachedMessage(string why) =>
        $"The viewer disconnected but the seat is still running. {why} Until the viewer reconnects, Windows doesn't draw the seat: "
        + "screenshots fail, browser pages show no controls and the display can't change; programs and command jobs keep running. "
        + (_seatSignedInWithPassword || _options.PromptForCredentials
            ? "To reconnect, the user opens the viewer (`anode show` or the tray icon), presses Reconnect and enters their Windows password; an agent can't do this step."
            : "To reconnect, press Reconnect in the viewer (open it with `anode show` or the tray icon).");

    /// <summary>Adds the likely cause to a failed seat sign-in when Windows signs local accounts in as Guest.</summary>
    private string WithSignInHint(string message) =>
        LocalAccountSignIn.FailureHint(_forceGuest()) is { } hint ? $"{message} {hint}" : message;

    private void FailStartup(string state, string message)
    {
        lock (_lifecycleGate)
        {
            _displayLogin?.TrySetException(new InvalidOperationException(message));
            if (_stopRequested || _reconnecting) return;
            _bringUpCancellation.Fail();
            _hostReady = false;
            SetState(state, message);
        }
    }

    // -------------------------------------------------------------- seat bring-up

    // Record the reason before Cancel can run a continuation. A later Stop or start can change
    // the daemon's state while a cancelled host is still unwinding, but not this attempt's outcome.
    private sealed class BringUpCancellation : CancellationTokenSource
    {
        private volatile bool _failed;
        public StartupOutcome Outcome => _failed ? StartupOutcome.Failed : StartupOutcome.Cancelled;

        public void Fail()
        {
            if (!IsCancellationRequested) _failed = true;
            Cancel();
        }
    }

    private Task BringUpSeatAsync() => BringUpSeatAsync(Env.SeatPipe, ChildSession.WaitForIdAsync, id =>
        SeatLauncher.LaunchInSession(id, Env.ExecutablePath,
            $"--channel {Env.Channel} __seat-host --state-dir " + DaemonLauncher.Quote(Env.StateDirectory),
            AppContext.BaseDirectory));

    internal async Task BringUpSeatAsync(string pipe, Func<TimeSpan, CancellationToken, Task<uint?>> waitForId, Action<uint> launch)
    {
        BringUpCancellation attempt;
        CancellationToken cancel;
        StartupTiming timing;
        lock (_lifecycleGate)
        {
            attempt = _bringUpCancellation;
            cancel = attempt.Token;
            timing = _viewerTiming ?? new StartupTiming(StartupStage.Gate);
            _viewerTiming = null;
            timing.Enter(StartupStage.Gate);
        }
        string? summary = null;
        void Fail(string message)
        {
            summary = timing.Finish(StartupOutcome.Failed);
            SetState("error", message);
        }

        bool entered = false;
        try
        {
            await _seatGate.WaitAsync(cancel).ConfigureAwait(false);
            entered = true;
            if (_hostReady && _seat is { IsConnected: true }) return;
            timing.Enter(StartupStage.Child);
            uint? id = await waitForId(TimeSpan.FromSeconds(60), cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            lock (_lifecycleGate)
            {
                cancel.ThrowIfCancellationRequested();
                if (id is null)
                {
                    Fail($"Windows connected the viewer but never reported a child session. Run `anode doctor`. See {Links.Troubleshooting}#the-seat-will-not-come-up");
                    return;
                }
                _sessionId = id;
                _window?.SetSeatInfo(_sessionId, false);
                SetState("starting-agent", $"Seat is session {id}. Starting the seat host...");
                DisposeSeatClient();
            }

            var connected = _seat = await ConnectHostAsync(pipe, () => launch(id.Value), cancel, timing).ConfigureAwait(false);

            lock (_lifecycleGate)
            {
                cancel.ThrowIfCancellationRequested();
                if (connected is null)
                {
                    Fail($"The seat came up but its host never answered. A PC whose CPU is near its limit can cause this. Log: {Env.LogPath}. See {Links.Troubleshooting}#the-seat-came-up-but-its-host-never-answered");
                    return;
                }
            }

            timing.Enter(StartupStage.Ping);
            (_seat, var pong) = await GreetHostAsync(pipe, connected, TimeSpan.FromSeconds(30), 10_000, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            lock (_lifecycleGate)
            {
                cancel.ThrowIfCancellationRequested();
                if (pong.Bool("ok") != true)
                {
                    Fail(_seat is null
                        ? $"The seat host started but did not answer: {pong.Str("error")}. A PC whose CPU is near its limit can cause this; start the seat again when it is less busy. See {Links.Troubleshooting}#the-seat-came-up-but-its-host-never-answered"
                        : $"The seat host replied with an error: {pong.Str("error")}");
                    return;
                }
                if (pong.Obj("result")?.Int("session") != (int)id.Value)
                {
                    DisposeSeatClient();
                    Fail("The seat host answered from a different Windows session. Refusing to send input.");
                    return;
                }
                _hostReady = true;
                _window?.SetSeatInfo(_sessionId, true);
                var screen = DisplayMode.FromJson(pong.Obj("result")?.Obj("screen"));
                // Measured rather than taken from the options: this is what a reset restores.
                _startDisplay ??= screen;
                summary = timing.Finish(StartupOutcome.Ready);
                SetState("ready", $"Seat ready in session {id} at {screen?.ToString() ?? "an unknown size"}. Programs you start here stay out of your way.");
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            summary = timing.Finish(attempt.Outcome);
            if (entered) DisposeSeatClient();
        }
        catch (Exception ex)
        {
            summary = timing.Finish(StartupOutcome.Failed);
            Log.Error("bring-up failed", ex);
            lock (_lifecycleGate)
                if (!cancel.IsCancellationRequested) SetState("error", $"Bring-up failed: {ex.Message}");
        }
        finally
        {
            if (entered) _seatGate.Release();
            if (summary is not null) Log.Info(summary);
        }
    }

    internal static async Task<JsonPipeClient?> ConnectHostAsync(string pipe, Action launch, CancellationToken cancel, StartupTiming? timing = null)
    {
        // Keep the reuse window even on first login: Windows can still be preparing the session.
        timing?.Enter(StartupStage.Probe);
        var existing = await JsonPipeClient.TryConnectAsync(pipe, 500, cancel).ConfigureAwait(false);
        if (cancel.IsCancellationRequested)
        {
            existing?.Dispose();
            cancel.ThrowIfCancellationRequested();
        }
        if (existing is not null) return existing;
        timing?.Enter(StartupStage.Launch);
        launch();
        timing?.Enter(StartupStage.Pipe);
        return await ConnectSeatWithRetryAsync(pipe, TimeSpan.FromSeconds(90), cancel).ConfigureAwait(false);
    }

    private static async Task<JsonPipeClient?> ConnectSeatWithRetryAsync(string pipe, TimeSpan timeout, CancellationToken cancel)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var client = await JsonPipeClient.TryConnectAsync(pipe, 1000, cancel).ConfigureAwait(false);
            if (client is not null) return client;
            await Task.Delay(50, cancel).ConfigureAwait(false);
        }
        return null;
    }

    /// <summary>
    /// The first ping to a seat host that took the connection. A busy PC can leave it unanswered, and a ping changes nothing,
    /// so it is sent again on a new connection until <paramref name="limit"/> has passed; the last one may end
    /// <paramref name="pingMs"/> later. Any answer stands. A stop cancels it and nothing is sent after that.
    /// </summary>
    /// <returns>The connection that answered, or none with the last failure.</returns>
    internal static async Task<(JsonPipeClient? Seat, JsonObject Pong)> GreetHostAsync(string pipe, JsonPipeClient seat, TimeSpan limit, int pingMs, CancellationToken cancel)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                var pong = await seat.RequestAsync("ping", timeoutMs: pingMs, cancel: cancel).ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
                if (pong.Bool("ok") == true || seat.IsConnected) return (seat, pong);
                seat.Dispose();
                Log.Warn($"the seat host did not answer its first ping: {pong.Str("error")}");
                await Task.Delay(250, cancel).ConfigureAwait(false);
                if (await ConnectSeatWithRetryAsync(pipe, limit - clock.Elapsed, cancel).ConfigureAwait(false) is not { } next) return (null, pong);
                seat = next;
            }
            catch { seat.Dispose(); throw; }
        }
    }

    // Called from the toolbar; keep the UI context for all ActiveX operations.
    internal async Task ReconnectAsync(bool promptForCredentials = false)
    {
        bool Busy() => _reconnecting || _changingDisplay || _state == "stopping" || Volatile.Read(ref _quitting) == 1;
        lock (_lifecycleGate)
            if (Busy()) return;
        // Read before anything changes, so that a refused reconnect can leave a running seat as it was.
        string? blocked;
        try { blocked = _blockingSummary(); }
        catch (Exception ex)
        {
            Log.Error("could not read the seat's prerequisites for Reconnect", ex);
            blocked = $"Anode could not check this machine's seat prerequisites: {ex.Message}";
        }
        int stopVersion;
        lock (_lifecycleGate)
        {
            if (Busy()) return;
            if (blocked is not null && _hostReady)
            {
                // The seat's host still serves agents. An error state would make the next viewer disconnect drop the host as a
                // failed startup, and a cancelled bring-up would answer every display reconnect with "stopped".
                Log.Warn($"Reconnect refused while the seat runs: {blocked}");
                _window?.SetStatus($"{blocked} Reconnect needs this fixed first; the seat and its programs keep running meanwhile.");
                return;
            }
            stopVersion = _stopVersion;
            _reconnecting = true;
            // Let an old host startup release the seat gate before retrying.
            _bringUpCancellation.Cancel();
        }
        _window?.SetReconnectEnabled(false);
        CancellationToken cancel = default;
        try
        {
            await _seatGate.WaitAsync();
            try
            {
                lock (_lifecycleGate)
                {
                    if (stopVersion != Volatile.Read(ref _stopVersion)) return;
                    if (blocked is not null)
                    {
                        SetState("error", blocked);
                        return;
                    }
                    PrepareStart();
                    _reconnecting = true;
                    _promptForCredentials = promptForCredentials || _options.PromptForCredentials || _seatSignedInWithPassword;
                    cancel = _bringUpCancellation.Token;
                    _hostReady = false;
                    DisposeSeatClient();
                    _window?.SetSeatInfo(_sessionId, false);
                    SetState("connecting", "Reconnecting the viewer...");
                }
            }
            finally { _seatGate.Release(); }

            // Disconnect only the viewer, never log off the existing seat.
            _window?.Viewer.Disconnect();
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            while (_window?.Viewer.ConnectionState is > 0)
            {
                if (DateTime.UtcNow >= deadline)
                    throw new TimeoutException("The viewer did not disconnect. Try Sign in or Reconnect again.");
                await Task.Delay(50, cancel);
            }
            lock (_lifecycleGate)
            {
                cancel.ThrowIfCancellationRequested();
                if (stopVersion != Volatile.Read(ref _stopVersion)) return;
                _reconnecting = false;
            }
            if (_window is not null) BeginConnect();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Log.Error("could not reconnect the viewer", ex);
            lock (_lifecycleGate)
                if (stopVersion == Volatile.Read(ref _stopVersion))
                    SetState("error", $"Could not reconnect the seat: {ex.Message}");
        }
        finally
        {
            lock (_lifecycleGate) _reconnecting = false;
            _window?.SetReconnectEnabled(true);
        }
    }

    // ------------------------------------------------------------------ stopping

    internal async Task<JsonObject> StopSeatAsync(string why)
    {
        CancelBringUp(countStop: true);
        // Close pending Windows prompts even if logoff fails or the session ID was
        // only reserved. Posting this first also prevents a late login completing.
        try { _disconnectViewer(); }
        catch (Exception ex) { Log.Warn($"could not request viewer disconnect: {ex.Message}"); }
        await _seatGate.WaitAsync().ConfigureAwait(false);
        try
        {
            CancelBringUp();
            SetState("stopping", $"Stopping the seat ({why})...");

            if (_seat is not null)
            {
                // Best effort and short: the seat may be exactly the kind of wedged
                // that made someone press stop, and waiting on it would defeat the point.
                try { await _seat.RequestAsync("shutdown", timeoutMs: 1500).ConfigureAwait(false); } catch { }
                DisposeSeatClient();
            }

            uint? logged = null;
            try { logged = _logoff(true); }
            catch (Exception ex)
            {
                Log.Error("logoff failed", ex);
                _hostReady = false;
                SetState("error", $"Could not stop the seat: {ex.Message}");
                return JsonLine.Fail(_lastError);
            }

            _hostReady = false;
            uint? was = _sessionId ?? logged;
            _sessionId = null;
            // A new seat starts at the display Anode was started with.
            _display = null;
            _seatSignedInWithPassword = false;
            _startDisplay = null;
            _window?.SetSeatInfo(null, false);
            SetState("stopped", was is null
                ? "There was no seat to stop."
                : $"Seat {was} was signed out. Everything that was running in it is closed.");

            Log.Info($"seat stopped ({why}); session {was?.ToString() ?? "none"}");
            if (was is not null) ClearEndedPads(was);
            return JsonLine.Ok(new JsonObject { ["stopped"] = was is not null, ["session"] = was });
        }
        finally
        {
            _seatGate.Release();
        }
    }

    /// <summary>
    /// Removes the HidHide entries that kept an ended seat's virtual controllers inside it, and those of
    /// any other session that has ended. The seat host cannot: it ends with its session.
    /// </summary>
    private static void ClearEndedPads(uint? ended) => _ = Task.Run(() =>
    {
        try
        {
            int removed = Core.Gamepad.PadIsolation.ClearEnded(ended);
            if (removed > 0) Log.Info($"removed {removed} HidHide entries that kept an ended seat's virtual controllers inside it");
        }
        catch (Exception ex) { Log.Warn($"could not remove the HidHide entries of an ended seat: {ex.Message}"); }
    });

    internal async Task<JsonObject> StartSeatAsync(int? expectedStopVersion = null)
    {
        await _seatGate.WaitAsync().ConfigureAwait(false);
        int startupStopVersion = Volatile.Read(ref _stopVersion);
        try
        {
            // A seat started now would outlive the exit, signed in with no Anode to stop it.
            if (Volatile.Read(ref _quitting) == 1)
                return JsonLine.Fail("Anode is quitting. Start it again once it has exited: `anode start --hidden` (agents: seat_lease action=acquire).");
            if (expectedStopVersion is int version && version != Volatile.Read(ref _stopVersion))
                return JsonLine.Fail("The seat was stopped while this acquisition was pending. Request a new lease when desktop work should resume.");
            if (_hostReady && _seat is { IsConnected: true })
                return JsonLine.Ok(new JsonObject { ["session"] = _sessionId, ["note"] = "already running" });
            if (_blockingSummary() is { } blocked)
            {
                SetState("error", blocked);
                return JsonLine.Fail(blocked);
            }
            lock (_lifecycleGate)
            {
                if (!_reconnecting)
                {
                    if (_state is not ("connecting" or "signing-in" or "starting-agent"))
                        _promptForCredentials = _options.PromptForCredentials;
                    _hostReady = false;
                    PrepareStart();
                    SetState("connecting", "Creating the seat...");
                    _window?.BeginInvoke(new Action(() =>
                    {
                        if (_stopRequested || _reconnecting) return;
                        // A pipe timeout does not disconnect the viewer. Reconnect the
                        // host directly instead of waiting for an RDP event that won't fire.
                        if (_window.Viewer.ConnectionState == 1)
                        {
                            if (_window.Viewer.LoginCompleted) _ = _startHost();
                            else OnViewerConnected();
                        }
                        else BeginConnect();
                    }));
                }
            }
        }
        finally { _seatGate.Release(); }

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(120);
        while (DateTime.UtcNow < deadline)
        {
            Task changed;
            lock (_lifecycleGate)
            {
                if (_stopRequested || startupStopVersion != Volatile.Read(ref _stopVersion))
                    return JsonLine.Fail("The seat was stopped before startup completed.");
                if (_hostReady) return JsonLine.Ok(new JsonObject { ["session"] = _sessionId });
                if (_state is "error" or "logon-error" or "stopped" or "detached")
                    return JsonLine.Fail(string.IsNullOrEmpty(_lastError) ? $"Seat startup ended in state '{_state}'." : _lastError);
                changed = _stateChanged.Task;
            }
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) break;
            try { await changed.WaitAsync(remaining).ConfigureAwait(false); }
            catch (TimeoutException) { break; }
        }
        return JsonLine.Fail(_promptForCredentials && _state is "connecting" or "signing-in"
            ? "Windows has not finished signing in. Complete the credential dialog in Anode, then check `anode status`."
            : "The seat did not become ready in time. A PC whose CPU is near its limit can cause this; it may still be starting, and `anode status` shows how far it is.");
    }

    private void PrepareStart()
    {
        lock (_lifecycleGate)
        {
            if (_bringUpCancellation.IsCancellationRequested)
            {
                _bringUpCancellation.Dispose();
                _bringUpCancellation = new BringUpCancellation();
            }
            _stopRequested = false;
            _reconnecting = false;
            _lastError = string.Empty;
        }
    }

    private void CancelBringUp(bool countStop = false)
    {
        lock (_lifecycleGate)
        {
            // Counted with the flag, so work that checks under the gate sees a stop as soon as it begins.
            if (countStop) Interlocked.Increment(ref _stopVersion);
            _stopRequested = true;
            _bringUpCancellation.Cancel();
            NotifyStateChanged();
        }
    }

    private void Quit()
    {
        // A second quit, from the CLI or the tray, joins the one under way.
        if (Interlocked.Exchange(ref _quitting, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            if (!_options.KeepSeatOnExit) await StopSeatAsync("Anode is quitting").ConfigureAwait(false);
            _endMessageLoop();
            // The loop ends at once, and the process with it, unless a Windows dialog holds the window's thread.
            // The credential dialog of `--sign-in` does: its own modal loop takes the exit request and keeps the
            // thread until someone answers it, and the control cannot cancel its prompt (Disconnect fails).
            await Task.Delay(_quitGrace).ConfigureAwait(false);
            if (_messageLoopEnded) return;
            Log.Warn($"Anode's window was still busy {_quitGrace.TotalSeconds:0} seconds after quit, "
                + "probably in a Windows dialog such as the sign-in prompt; ending the process");
            await RemoveTrayIconAsync().ConfigureAwait(false);
            _exitProcess(0);
        });
    }

    private void EndMessageLoop()
    {
        try
        {
            _window?.BeginInvoke(new Action(() =>
            {
                _window!.AllowClose();
                Application.Exit();
            }));
        }
        catch { Application.Exit(); }
    }

    /// <summary>
    /// A dialog's loop still dispatches the window's messages, so the tray icon can go before the process does;
    /// otherwise Windows shows it until the pointer passes over it.
    /// </summary>
    private async Task RemoveTrayIconAsync()
    {
        if (_window is not { IsHandleCreated: true } window) return;
        var removed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            window.BeginInvoke(new Action(() =>
            {
                window.RemoveTrayIcon();
                removed.TrySetResult();
            }));
        }
        catch (Exception ex)
        {
            Log.Warn($"could not remove the tray icon: {ex.Message}");
            return;
        }
        await Task.WhenAny(removed.Task, Task.Delay(1000)).ConfigureAwait(false);
    }

    // ------------------------------------------------------------- control pipe

    internal async Task<JsonObject> HandleControlAsync(JsonObject request)
    {
        string op = request.Str("op") ?? string.Empty;
        int stopVersion = Volatile.Read(ref _stopVersion);
        if (Core.Agents.AgentAccess.Validate(request) is { } invalid) return JsonLine.Fail(invalid);
        if (Mcp.Tools.ValidateOperation(op, Core.Agents.AgentAccess.Arguments(request)) is { } badArgs) return JsonLine.Fail(badArgs);

        switch (op)
        {
            case "ping":
                // Startup needs only the daemon's own state. Never wait for a seat probe here.
                lock (_lifecycleGate)
                    return JsonLine.Ok(new JsonObject
                    {
                        ["daemon"] = true, ["state"] = _state, ["session"] = _sessionId,
                        ["signInPrompt"] = SignInPrompt, ["lastError"] = LastError
                    });

            case "status":
                // An agent asking learns whether the desktop is its own, not only who holds it.
                return JsonLine.Ok(await StatusAsync(request.Str("agentId")).ConfigureAwait(false));

            case "seat.identity":
                // Queried by the seat host before it starts accepting any input.
                return JsonLine.Ok(new JsonObject
                {
                    ["session"] = ChildSession.TryGetId(),
                    ["parentSession"] = ChildSession.CurrentSessionId()
                });

            case "seat.display":
                // Asked by the seat host, which holds the desktop lease for the agent changing the display.
                return await DisplayAsync(request).ConfigureAwait(false);

            case "seat.pad-visibility":
                // Asked by the seat host after it plugs in a controller: can this, the user's session, open it?
                return JsonLine.Ok(Core.Gamepad.PadIsolation.DesktopView(
                    (request["devices"] as JsonArray ?? new JsonArray()).Select(device => device?.ToString() ?? "")));

            case "doctor":
            {
                var array = new JsonArray();
                foreach (var check in Preconditions.Run()) array.Add(check.ToJson());
                return JsonLine.Ok(new JsonObject { ["checks"] = array });
            }

            case "seat.stop":
            case "kill":
                return await StopSeatAsync(request.Str("reason") ?? "requested").ConfigureAwait(false);

            case "seat.start":
                return await StartSeatAsync().ConfigureAwait(false);

            case "lease":
                if (_stopRequested && _state != "stopped")
                    return JsonLine.Fail("The seat is stopping or has failed to stop. Wait for Stop to finish before acquiring a desktop lease.");
                // A client helper acquiring on an agent's behalf passes startSeat=false: only an
                // explicit acquisition may bring a stopped seat back.
                if (request.Str("action") == "acquire" && !_hostReady && request.Bool("startSeat") != false)
                {
                    var started = await StartSeatAsync(stopVersion).ConfigureAwait(false);
                    if (started.Bool("ok") != true) return started;
                }
                return await ForwardToSeatAsync(op, request).ConfigureAwait(false);

            case "seat.show":
                _window?.ShowViewer();
                return JsonLine.Ok();

            case "seat.hide":
                _window?.HideViewer();
                return JsonLine.Ok();

            case "seat.control":
            {
                bool viewOnly = request.Bool("viewOnly") ?? true;
                _window?.BeginInvoke(new Action(() => _window!.ViewOnly = viewOnly));
                return JsonLine.Ok(new JsonObject { ["viewOnly"] = viewOnly });
            }

            case "quit":
                Quit();
                return JsonLine.Ok();

            default:
                return await ForwardToSeatAsync(op, request).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Anything the daemon does not own is the seat's business. Forwarding by default
    /// means the seat can grow new operations without the daemon learning about them.
    /// </summary>
    private async Task<JsonObject> ForwardToSeatAsync(string op, JsonObject request)
    {
        var seat = _seat;
        if (seat is null || !_hostReady || _stopRequested)
        {
            // CLI and MCP clients share this answer; the code lets MCP report a stopped seat.
            bool stopped = _state == "stopped";
            var notReady = JsonLine.Fail(stopped
                ? "The seat is stopped. Start it with `anode start` or `anode lease acquire` (agents: seat_lease action=acquire), then observe again."
                : $"The seat is not ready ({_state}), so '{op}' has nowhere to go. Check `anode status` (agents: seat_status).");
            notReady["errorCode"] = stopped ? "seat_stopped" : "seat_not_ready";
            notReady["state"] = _state;
            return notReady;
        }

        var forwarded = (JsonObject)request.DeepClone();
        forwarded.Remove("id");
        forwarded.Remove("op");

        int timeout = request.Int("timeoutMs") ?? 60_000;
        // Ownership renewal/status and owned job reads must not queue behind a desktop action.
        // The verified host enforces the same lease rules on every connection.
        if (op is "lease" or "exec.read")
        {
            var clock = Stopwatch.StartNew();
            using var independent = await JsonPipeClient.TryConnectAsync(Env.SeatPipe, Math.Min(1000, timeout)).ConfigureAwait(false);
            int remaining = timeout - (int)clock.ElapsedMilliseconds;
            if (independent is null || remaining <= 0) return JsonLine.Fail("Could not reach the seat host within the request deadline.");
            return await SendOnAsync(independent, op, forwarded, remaining).ConfigureAwait(false);
        }
        var response = await SendOnAsync(seat, op, forwarded, timeout).ConfigureAwait(false);

        if (response.Bool("ok") != true && !seat.IsConnected)
        {
            bool lost;
            lock (_lifecycleGate)
            {
                // Checked and set under the gate a stop takes first, so a stop can't begin in between and end up detached.
                // A seat that stopped, or was started again since, no longer has this host connection.
                lost = ReferenceEquals(_seat, seat) && !_stopRequested;
                if (lost)
                {
                    _hostReady = false;
                    SetState("detached", "Lost contact with the seat host.");
                }
            }
            if (lost) _window?.SetSeatInfo(_sessionId, false);
        }
        return response;
    }

    /// <summary>
    /// Sends a request on to the seat host with the time its caller has left. Time spent queued here, behind another
    /// agent's long operation such as typing, comes off what the seat host gives it, so it still answers before this
    /// deadline instead of losing its reply and the connection.
    /// </summary>
    internal static Task<JsonObject> SendOnAsync(JsonPipeClient seat, string op, JsonObject forwarded, int timeoutMs) =>
        seat.RequestAsync(op, forwarded, timeoutMs, sendTimeLeft: true);

    // ----------------------------------------------------------------- display

    /// <summary>The display a seat starts with: as measured once it is ready, or as Anode was asked for.</summary>
    private DisplayMode StartupDisplay() => _startDisplay ?? new DisplayMode(
        Math.Clamp(_options.Width, DisplayMode.MinWidth, DisplayMode.MaxSide), Math.Clamp(_options.Height, DisplayMode.MinHeight, DisplayMode.MaxSide),
        _options.ScaleFactor is int scale ? Math.Clamp(scale, 100, 500) : 100);

    private SeatOptions ConnectOptions(DisplayMode? display) => display is { } chosen
        ? _options with { Width = chosen.Width, Height = chosen.Height, ScaleFactor = chosen.Scale }
        : _options;

    /// <summary>
    /// The seat host's display requests: with no size, the startup display; otherwise a change made live
    /// (method live) or by reconnecting the viewer at the new size (method reconnect). The seat host confirms
    /// the result on the seat's own screen, and reports the display it found when that is not the one asked for
    /// (method record).
    /// </summary>
    internal async Task<JsonObject> DisplayAsync(JsonObject request)
    {
        if (!request.ContainsKey("width")) return JsonLine.Ok(new JsonObject { ["startup"] = StartupDisplay().ToJson() });
        int width = request.Int("width") ?? 0, height = request.Int("height") ?? 0, scale = request.Int("scale") ?? 0;
        if (request.Str("method") == "record") return Remember(new DisplayMode(width, height, scale));
        if (DisplayMode.Problem(width, height, scale) is { } problem) return JsonLine.Fail(problem);
        if (request.Str("method") is not ("live" or "reconnect")) return JsonLine.Fail("method must be live, reconnect or record.");
        var target = new DisplayMode(width, height, scale);
        bool reconnect = request.Str("method") == "reconnect";

        CancellationToken cancel;
        int stopVersion;
        lock (_lifecycleGate)
        {
            if (_stopRequested || !_hostReady) return JsonLine.Fail($"The seat is not ready ({_state}), so its display cannot change.");
            // A disconnected viewer can't change the display live. A reconnect is how an automatically signed-in seat comes
            // back, including the seat host's return to the old display after a failed one; a password seat needs the user.
            if (_state == "detached" && _window?.Viewer.ConnectionState is null or 0
                && (!reconnect || _promptForCredentials || _seatSignedInWithPassword))
                return JsonLine.Fail($"The seat's display can't change while its viewer is disconnected. {_lastError}");
            if (_reconnecting || _changingDisplay) return JsonLine.Fail("The viewer is already reconnecting. Change the display once it is back.");
            // Windows could not sign this seat in by itself, so a new connection would need the password again: from a
            // dialog on the user's desktop, in the middle of an agent's task. Never disconnect a viewer that cannot come back.
            if (reconnect && (_promptForCredentials || _seatSignedInWithPassword))
                return JsonLine.Fail("Reconnecting the viewer at the new size would need the Windows password, because this seat signed in "
                    + "through the credential dialog, so the viewer was left connected. To test this display, start a seat at it: "
                    + $"anode quit (which closes the seat's apps), then anode start --sign-in --width {width} --height {height} --scale {scale}.");
            _changingDisplay = true;
            cancel = _bringUpCancellation.Token;
            stopVersion = _stopVersion;
        }
        // A stop counts itself under the gate. Its seat is over even once a new start has cleared _stopRequested, so the
        // state checks below compare the count: a change that ends late must not report on the next seat.
        bool StoppedSince() => stopVersion != Volatile.Read(ref _stopVersion);
        static JsonObject Stopped() => JsonLine.Fail("The seat was stopped while its display was changing.");
        _window?.SetReconnectEnabled(false);
        _window?.SetStatus($"Changing the seat's display to {target}...");
        try
        {
            await _changeDisplay(target, reconnect, cancel).ConfigureAwait(false);
            string message = $"Seat ready in session {_sessionId}. An agent asked for its display to be {target}. Programs you start here stay out of your way.";
            bool recovered;
            lock (_lifecycleGate)
            {
                // Stop resets the display for the next seat; a change finishing alongside it must not undo that.
                if (StoppedSince()) return Stopped();
                _display = target;
                // A seat that lost its host meanwhile stays detached: there is nothing for agents to reach.
                recovered = _state == "detached" && reconnect && _hostReady;
                if (recovered) SetState("ready", message);
            }
            Log.Info($"asked for seat display {target} {(reconnect ? "by reconnecting the viewer" : "live")}");
            if (!recovered) _window?.SetStatus(message);
            return JsonLine.Ok(new JsonObject { ["method"] = reconnect ? "reconnect" : "live", ["display"] = target.ToJson() });
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return Stopped();
        }
        catch (Exception ex)
        {
            Log.Warn($"could not change the seat display to {target} ({(reconnect ? "reconnect" : "live")}): {ex.Message}");
            var failure = JsonLine.Fail(ex.Message);
            if (ex is ViewerDetachedException)
            {
                lock (_lifecycleGate)
                {
                    // The failed reconnect asked the viewer for its state first, and a stop may have begun meanwhile: it signs
                    // the seat out, so the seat isn't detached, and it may already have reported stopped.
                    if (StoppedSince()) return Stopped();
                    SetState("detached", ViewerDetachedMessage($"The viewer could not reconnect after a display change ({ex.InnerException?.Message ?? ex.Message})."));
                }
                // The seat host then asks for the viewer back at the display the seat had.
                failure["errorCode"] = "viewer_detached";
            }
            return failure;
        }
        finally
        {
            lock (_lifecycleGate) { _changingDisplay = false; _displayLogin = null; }
            _window?.SetReconnectEnabled(true);
        }
    }

    /// <summary>
    /// The display the seat host measured after a change that did not arrive as asked (method record). The viewer
    /// asks for it on later connections instead of the request, which the seat never showed. It is a measurement,
    /// such as a startup display at a custom scale, so it needs only to be a display the viewer can ask for.
    /// </summary>
    private JsonObject Remember(DisplayMode shown)
    {
        if (shown.Width is < 200 or > DisplayMode.MaxSide || shown.Height is < 200 or > DisplayMode.MaxSide || shown.Scale is < 100 or > 500)
            return JsonLine.Fail($"{shown} is not a display the viewer can ask for.");
        lock (_lifecycleGate)
        {
            if (_stopRequested || !_hostReady) return JsonLine.Fail($"The seat is not ready ({_state}), so there is no display to remember.");
            _display = shown;
        }
        Log.Info($"the seat shows {shown} after a display change that did not arrive as asked; later viewer connections ask for it");
        return JsonLine.Ok(new JsonObject { ["method"] = "record", ["display"] = shown.ToJson() });
    }

    /// <summary>
    /// Changes the display through the viewer. Live, the Remote Desktop control asks Windows for it as a monitor
    /// change. Otherwise the viewer disconnects and connects again at the new size, which keeps the session, its
    /// apps and the seat host's pipe. When that connection fails and leaves the viewer without one, it throws
    /// <see cref="ViewerDetachedException"/>: <see cref="DisplayAsync"/> reports the seat detached, unless it was
    /// stopped meanwhile, and the seat host, which measured the display the seat had, asks for a reconnect at it.
    /// </summary>
    private async Task ChangeViewerDisplayAsync(DisplayMode target, bool reconnect, CancellationToken cancel)
    {
        var window = _window ?? throw new InvalidOperationException("Anode has no viewer to change the display through.");
        if (!reconnect)
        {
            await OnViewerAsync(() => window.Viewer.UpdateDisplay(target)).ConfigureAwait(false);
            return;
        }
        try
        {
            await ConnectViewerAsync(window, target, cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancel.IsCancellationRequested)
        {
            string message = $"The viewer could not reconnect at {target}. {ex.Message}";
            if (await OnViewerAsync(() => window.Viewer.ConnectionState).ConfigureAwait(false) == 1) throw new InvalidOperationException(message, ex);
            throw new ViewerDetachedException(message, ex);
        }
    }

    /// <summary>A reconnect for a display change that failed and left the viewer without a connection; the inner exception says why.</summary>
    internal sealed class ViewerDetachedException(string message, Exception inner) : InvalidOperationException(message, inner);

    private async Task ConnectViewerAsync(SeatWindow window, DisplayMode display, CancellationToken cancel)
    {
        lock (_lifecycleGate) _displayLogin = null;
        await OnViewerAsync(() => window.Viewer.Disconnect()).ConfigureAwait(false);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (await OnViewerAsync(() => window.Viewer.ConnectionState).ConfigureAwait(false) > 0)
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException("The viewer did not disconnect.");
            await Task.Delay(50, cancel).ConfigureAwait(false);
        }
        var login = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lifecycleGate) _displayLogin = login;
        // An agent's display change never opens a credential dialog on the user's desktop.
        var options = ConnectOptions(display) with { PromptForCredentials = false };
        await OnViewerAsync(() =>
        {
            window.SetSeatSize(options.Width, options.Height);
            window.Viewer.ConnectToChildSession(options);
        }).ConfigureAwait(false);
        try { await login.Task.WaitAsync(TimeSpan.FromSeconds(45), cancel).ConfigureAwait(false); }
        catch (TimeoutException) { throw new TimeoutException("Windows did not sign the viewer back in within 45 seconds."); }
    }

    /// <summary>Runs on the viewer's thread, which owns the Remote Desktop control.</summary>
    private Task OnViewerAsync(Action action) => OnViewerAsync(() => { action(); return true; });

    private Task<T> OnViewerAsync<T>(Func<T> action)
    {
        var window = _window ?? throw new InvalidOperationException("Anode has no viewer.");
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        window.BeginInvoke(new Action(() =>
        {
            try { done.SetResult(action()); }
            catch (Exception ex) { done.SetException(ex); }
        }));
        return done.Task;
    }

    private bool SignInPrompt => _promptForCredentials && _state is "connecting" or "signing-in";
    private string? LastError => string.IsNullOrEmpty(_lastError) ? null : _lastError;

    internal async Task<JsonObject> StatusAsync(string? agentId = null)
    {
        var status = new JsonObject
        {
            ["state"] = _state,
            ["channel"] = Env.Channel,
            ["session"] = _sessionId,
            ["agentReady"] = _hostReady,
            ["viewerConnection"] = _window?.Viewer.ConnectionState ?? 0,
            ["loginComplete"] = _window?.Viewer.LoginCompleted ?? false,
            ["signInPrompt"] = SignInPrompt,
            ["viewerVisible"] = _window?.Visible ?? false,
            ["viewOnly"] = _window?.ViewOnly ?? true,
            ["pointerGuard"] = PointerGuard.Status(),
            ["backgroundRenderingConfigured"] = BackgroundRendering.Current() == 2,
            ["parentSession"] = ChildSession.CurrentSessionId(),
            ["startupDisplay"] = StartupDisplay().ToJson(),
            ["uptimeSeconds"] = Math.Round((DateTime.UtcNow - _startedUtc).TotalSeconds, 1),
            ["lastError"] = LastError,
            ["logPath"] = Env.LogPath,
            ["logError"] = Log.LastWriteError
        };

        if (_hostReady && !_stopRequested && _seat is not null)
        {
            // Diagnostics must not queue behind a long input operation or close its
            // connection if the diagnostic times out. Use a disposable probe pipe.
            using var probe = await JsonPipeClient.TryConnectAsync(Env.SeatPipe, 500).ConfigureAwait(false);
            if (probe is null) return status;
            var pong = await probe.RequestAsync("ping", timeoutMs: 5000).ConfigureAwait(false);
            if (pong.Obj("result")?.Int("session") != (int?)_sessionId) return status;
            if (pong.Bool("ok") == true) status["seat"] = pong.Obj("result")?.DeepClone();

            var steam = await probe.RequestAsync("steam.status", timeoutMs: 5000).ConfigureAwait(false);
            if (steam.Bool("ok") == true) status["steam"] = steam.Obj("result")?.DeepClone();

            if (await DeskAsync(probe, agentId).ConfigureAwait(false) is { } desk) status["lease"] = desk;
        }

        return status;
    }

    /// <summary>
    /// Who holds the desktop and who is waiting, as <paramref name="agentId"/> sees it (its own lease
    /// is "yours", its place in line is given) or as any agent would; never a token.
    /// </summary>
    private static async Task<JsonObject?> DeskAsync(JsonPipeClient probe, string? agentId = null)
    {
        var response = await probe.RequestAsync("lease", new JsonObject { ["agentId"] = agentId ?? "anode-status", ["action"] = "status" }, 5000).ConfigureAwait(false);
        if (response.Bool("ok") != true || response.Obj("result")?.DeepClone() is not JsonObject desk) return null;
        desk.Remove("agentId");
        desk.Remove("leaseToken");
        if (agentId is null) desk.Remove("queuePosition");
        return desk;
    }

    /// <summary>
    /// Keeps the viewer's footer saying who holds the desktop, while someone can see it. The lease
    /// lives in the seat host, where it also expires, so this asks rather than listening.
    /// </summary>
    private async Task WatchDeskAsync()
    {
        if (_window is not { Visible: true } window || !_hostReady || _stopRequested || Interlocked.Exchange(ref _watchingDesk, 1) == 1) return;
        try
        {
            using var probe = await JsonPipeClient.TryConnectAsync(Env.SeatPipe, 500).ConfigureAwait(false);
            var desk = probe is null ? null : await DeskAsync(probe).ConfigureAwait(false);
            window.SetDesk(desk?.Str("ownerAgentId") is { } owner ? desk.Str("ownerName") ?? owner : null,
                (desk?["waiting"] as JsonArray)?.Count ?? 0, known: desk is not null);
        }
        catch (Exception ex) { Log.Warn($"could not read the desktop lease for the viewer: {ex.Message}"); }
        finally { Volatile.Write(ref _watchingDesk, 0); }
    }

    private void SetState(string state, string message)
    {
        string? timing = null;
        lock (_lifecycleGate)
        {
            // A connection can fail or be stopped before Windows ever starts the host.
            if (_viewerTiming is not null && (state is "error" or "logon-error" or "stopping" || state == "connecting" && _reconnecting))
            {
                timing = _viewerTiming.Finish(state is "error" or "logon-error" ? StartupOutcome.Failed : StartupOutcome.Cancelled);
                _viewerTiming = null;
            }
            if (state == "connecting") _viewerTiming ??= new StartupTiming(StartupStage.Connect);
            if (state == "signing-in") _viewerTiming?.Enter(StartupStage.SignIn);
            if (state is "error" or "logon-error" or "detached") _lastError = message;
            // The detached message says the seat still runs and how to reconnect it, which a stop makes untrue.
            else if (state == "ready" || (state == "stopping" && _state == "detached")) _lastError = string.Empty;
            _state = state;
            NotifyStateChanged();
        }
        _window?.SetStatus(message);
        _window?.SetHeadline(state);
        Log.Info($"[{state}] {message}" + (timing is null ? "" : " | " + timing));
    }

    // Call while holding _lifecycleGate so a waiter cannot miss the transition it just inspected.
    private void NotifyStateChanged()
    {
        var changed = _stateChanged;
        _stateChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        changed.TrySetResult();
    }

    private void DisposeSeatClient()
    {
        try { _seat?.Dispose(); } catch { }
        _seat = null;
    }

    public void Dispose()
    {
        _deskWatch?.Dispose();
        _bringUpCancellation.Cancel();
        DisposeSeatClient();
        _control?.Dispose();
        _window?.Dispose();
        // In-flight handlers may still be unwinding and releasing the semaphore.
    }
}
