using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Anode.Core.Bridge;

namespace Anode.Seat;

/// <summary>The daemon did not answer. That says the PC is busy or the daemon gone, not that this session is the wrong one.</summary>
internal sealed class DaemonSilentException(string message) : InvalidOperationException(message);

/// <summary>The daemon answered, and this session is not its seat.</summary>
internal sealed class SeatRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// Asks the parent daemon whether a session is its seat. The question changes nothing and nothing touches a desktop before
/// it is answered, so a daemon that is silent can be asked again; one that answered is believed the first time.
/// </summary>
internal static class SeatIdentity
{
    private const int StepMs = 5000, PauseMs = 250;

    /// <param name="limit">The whole time to keep asking a silent daemon; null asks it once.</param>
    /// <param name="record">Receives a line for the log when the daemon has to be asked again.</param>
    /// <param name="stepMs">What connecting and answering may each take; only the self-test passes a shorter time.</param>
    /// <returns>The daemon's answer, which names <paramref name="session"/> as its child.</returns>
    public static JsonObject Verify(string pipe, uint session, TimeSpan? limit = null, Action<string>? record = null, int stepMs = StepMs)
    {
        var identity = AskAsync(pipe, session, limit, record, stepMs).GetAwaiter().GetResult()
            ?? throw new DaemonSilentException($"The daemon did not answer {(limit is { } all ? "within " + Seconds(all) : "in time")} whether session {session} is its seat, "
                + "so nothing was done. A PC whose CPU is near its limit can cause this; try again when it is less busy.");
        return SeatHost.MatchesSeat(session, identity) ? identity
            : throw new SeatRefusedException($"Refusing desktop access: the parent daemon did not verify session {session} as its child.");
    }

    private static async Task<JsonObject?> AskAsync(string pipe, uint session, TimeSpan? limit, Action<string>? record, int stepMs)
    {
        var clock = Stopwatch.StartNew();
        // The limit is the total, so the last steps get what is left of it.
        int Step() => limit is { } all ? (int)Math.Clamp((all - clock.Elapsed).TotalMilliseconds, 0, stepMs) : stepMs;
        for (int asked = 1; ; asked++)
        {
            using (var daemon = await JsonPipeClient.TryConnectAsync(pipe, Step()).ConfigureAwait(false))
                if (daemon is not null)
                {
                    var reply = await daemon.RequestAsync("seat.identity", timeoutMs: Step()).ConfigureAwait(false);
                    if (IsAnswer(reply, daemon.IsConnected)) return reply;
                }
            if (limit is not { } total || clock.Elapsed + TimeSpan.FromMilliseconds(PauseMs) >= total) return null;
            if (asked == 1) record?.Invoke($"the daemon did not answer whether session {session} is its seat; asking again for up to {Seconds(total)}");
            await Task.Delay(PauseMs).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether the daemon said this, a refusal included, rather than the client for want of an answer: a question that got none
    /// has closed its connection, and one that never went out for lack of time says <c>timed_out</c>.
    /// </summary>
    internal static bool IsAnswer(JsonObject reply, bool connected) => reply.Bool("ok") == true || connected && reply.Str("errorCode") != "timed_out";

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture) + " seconds";
}
