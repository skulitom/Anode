using System.Text.Json.Nodes;
using Anode.Core.Bridge;

namespace Anode.Core.Desktop;

/// <summary>
/// The worker process's own side. It verifies its seat once, says it is ready, then serves one request at a time from
/// <see cref="DesktopWorkerClient"/> until its input closes. Each request is announced before it runs, so the client's
/// time limit covers the work and not the wait for a busy PC to run this process.
/// </summary>
internal static class DesktopWorker
{
    /// <summary>How long a worker keeps asking a daemon that doesn't answer: under the 30 seconds it has to start, so that its own error gets through.</summary>
    internal static readonly TimeSpan VerifyLimit = TimeSpan.FromSeconds(25);

    /// <summary>Set when something a request started still runs, held up by an app. The worker then ends with that request.</summary>
    internal static volatile bool HeldUp;

    public static int Run() => Run(() => Seat.SeatHost.VerifyCurrentSession(VerifyLimit), Execute);

    internal static int Run(Action verify, Func<JsonObject, JsonObject> execute)
    {
        // Window and control bounds in the seat's physical pixels, the space its screenshots and input use at every scale.
        Display.SeatDisplay.UsePhysicalPixels();
        using var input = new StreamReader(Console.OpenStandardInput(), JsonLine.Utf8);
        using var output = new StreamWriter(Console.OpenStandardOutput(), JsonLine.Utf8) { AutoFlush = true };
        // UI Automation must not run on the WinForms STA entry thread, which waits here and does nothing else.
        return Task.Run(() => Serve(input, output, verify, execute)).GetAwaiter().GetResult();
    }

    /// <param name="verify">Throws unless this process may touch its desktop; no request is read before it returns.</param>
    internal static int Serve(TextReader input, TextWriter output, Action verify, Func<JsonObject, JsonObject> execute)
    {
        try { verify(); }
        catch (Exception ex)
        {
            output.WriteLine(JsonLine.Fail(ex.Message).ToJsonString());
            return 1;
        }
        output.WriteLine(JsonLine.Ok().ToJsonString());
        // The input ends when the seat host retires this worker or goes away.
        while (input.ReadLine() is { } line)
        {
            var message = JsonLine.Parse(line);
            int? id = message?.Int("id");
            output.WriteLine(new JsonObject { ["taken"] = id }.ToJsonString());
            JsonObject reply;
            try { reply = JsonLine.Ok(execute(message?.Obj("request") ?? throw new ArgumentException("Invalid worker request."))); }
            catch (Exception ex) { reply = JsonLine.Fail(ex.Message); }
            reply["id"] = id;
            if (HeldUp) reply["last"] = true;
            output.WriteLine(reply.ToJsonString());
        }
        return 0;
    }

    internal static JsonObject Execute(JsonObject request)
    {
        string op = request.Str("op") ?? "";
        if (op == "windows") return new JsonObject { ["windows"] = WindowAccess.List() };
        if (op == "capabilities") return SeatCapabilities.Read(request.Bool("probeCapture") ?? true);
        var target = WindowTarget.FromJson(request.Obj("target") ?? throw new ArgumentException("Missing worker target."));
        return op switch
        {
            "observe" => AccessibilityReader.Observe(target, request),
            "element" => AccessibilityReader.Act(target, request.Obj("element") ?? throw new ArgumentException("Missing element."), request),
            "window" => WindowAccess.Act(target, request.Str("action") ?? "", request),
            _ => throw new ArgumentException("Unknown desktop worker operation.")
        };
    }

    internal static JsonObject ParseResult(JsonObject envelope)
    {
        if (envelope.Bool("ok") != true) throw new InvalidOperationException(envelope.Str("error") ?? "Seat inspection failed.");
        return envelope.Obj("result")?.DeepClone().AsObject() ?? new JsonObject();
    }
}
