using System.Diagnostics;

namespace Anode.Daemon;

internal enum StartupStage { Connect, SignIn, Gate, Child, Probe, Launch, Pipe, Ping }
internal enum StartupOutcome { Ready, Failed, Cancelled }

/// <summary>One startup attempt. Only fixed labels and elapsed milliseconds go into the timing line.</summary>
internal sealed class StartupTiming(StartupStage stage, Func<long>? elapsedMs = null)
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly long?[] _times = new long?[(int)StartupStage.Ping + 1];
    private long _last;

    private void Measure()
    {
        long now = elapsedMs?.Invoke() ?? _clock.ElapsedMilliseconds;
        _times[(int)stage] = now - _last;
        _last = now;
    }

    public void Enter(StartupStage next)
    {
        if (stage == next) return;
        Measure();
        stage = next;
    }

    public string Finish(StartupOutcome outcome)
    {
        Measure();
        string Ms(StartupStage step) => _times[(int)step]?.ToString() ?? "-";
        return $"startup timing outcome={outcome} stage={stage} totalMs={_last}"
            + $" connectMs={Ms(StartupStage.Connect)} signInMs={Ms(StartupStage.SignIn)} gateMs={Ms(StartupStage.Gate)}"
            + $" childMs={Ms(StartupStage.Child)} probeMs={Ms(StartupStage.Probe)} launchMs={Ms(StartupStage.Launch)}"
            + $" pipeMs={Ms(StartupStage.Pipe)} pingMs={Ms(StartupStage.Ping)}";
    }
}
