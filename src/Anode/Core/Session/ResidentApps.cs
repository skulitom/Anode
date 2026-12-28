using System.Diagnostics;
using Anode.Core.Util;
using Microsoft.Win32;

namespace Anode.Core.Session;

/// <summary>
/// Apps on the user's desktop that a seat's sign-in can disturb, as users have reported them (issue #150). A seat is the
/// same account signing in a second time, so per-session services and sign-in apps react to it: TeamViewer's service
/// makes the newest session its active one and signs the desktop's client out until the seat stops, and Raycast
/// starts again in the seat while the desktop's copy exits. Anode only reads; it never ends or reconfigures these apps.
/// </summary>
internal static class ResidentApps
{
    internal const string Name = "Apps on your desktop";
    internal const string Help = Links.Troubleshooting + "#starting-a-seat-signs-an-app-out-or-closes-it-on-your-desktop";
    private const string TeamViewerServiceKey = @"SYSTEM\CurrentControlSet\Services\TeamViewer";

    /// <summary>Which known cases this machine has: TeamViewer's service installed, Raycast running in one of the given sessions.</summary>
    internal sealed record Found(bool TeamViewer, bool Raycast)
    {
        public bool Any => TeamViewer || Raycast;
    }

    /// <summary>Reads the machine: TeamViewer's service key, and Raycast processes in any of <paramref name="sessionIds"/>.</summary>
    public static Found Probe(params int[] sessionIds)
    {
        bool teamViewer;
        using (var key = Registry.LocalMachine.OpenSubKey(TeamViewerServiceKey)) teamViewer = key is not null;

        bool raycast = false;
        foreach (var process in Process.GetProcessesByName("Raycast"))
        {
            try { raycast |= sessionIds.Contains(process.SessionId); }
            catch { }
            finally { process.Dispose(); }
        }
        return new Found(teamViewer, raycast);
    }

    /// <summary>Doctor's row for this machine, read from the user's own session.</summary>
    public static Check Check() => Row(() => Probe((int)ChildSession.CurrentSessionId()));

    /// <summary>The row for what <paramref name="probe"/> finds; a probe that fails is not a problem with the machine.</summary>
    internal static Check Row(Func<Found> probe)
    {
        try { return Check(probe()); }
        catch (Exception ex) { return new Check(Name, CheckLevel.Pass, $"could not look for known cases ({ex.Message})"); }
    }

    /// <summary>A warning, never a failure: a seat still works, and the apps recover when it stops.</summary>
    public static Check Check(Found found) => found.Any
        ? new Check(Name, CheckLevel.Warn, Detail(found), Fix(found))
        : new Check(Name, CheckLevel.Pass, "no known app that a seat's sign-in disturbs");

    public static string? CurrentWarning() => Warning(Check());

    /// <summary>Reuse the probe in the startup checks, while Raycast is still on the user's desktop.</summary>
    public static Check? Conflict(IEnumerable<Check> checks) => checks.FirstOrDefault(c => c.Name == Name && c.State == CheckLevel.Warn);

    internal static string? Warning(Check? check) => check?.State == CheckLevel.Warn ? $"{check.Detail}. {check.Fix}" : null;

    public static void Warn(Check? check)
    {
        // Keep stdout available for the lease JSON.
        if (Warning(check) is { } warning) Console.Error.WriteLine("Starting a seat can affect apps on your desktop. " + warning);
    }

    private static string Detail(Found found) => string.Join("; ", new[]
    {
        found.TeamViewer ? "TeamViewer's service moves to the newest session, so a seat signs TeamViewer out on your desktop until the seat stops" : null,
        found.Raycast ? "Raycast starts again in the seat when it opens at sign-in, and the copy on your desktop exits" : null
    }.OfType<string>());

    private static string Fix(Found found) => string.Join(" ", new[]
    {
        found.TeamViewer ? "Stop the seat (`anode stop`) to get TeamViewer back; closing it in the seat does not help." : null,
        found.Raycast ? "End Raycast and Raycast.StartupLauncher in the seat, then start Raycast again on your desktop." : null,
        "See " + Help
    }.OfType<string>());
}
