using System.Diagnostics;
using System.Text.Json.Nodes;
using Anode.Core.Bridge;

namespace Anode.Core.Desktop;

internal static class DesktopWait
{
    public static async Task<JsonObject> RunAsync(JsonObject args,
        Func<JsonObject, CancellationToken, Task<JsonObject>> observe, CancellationToken cancel)
    {
        int milliseconds = args.Int("waitMs") ?? 10000;
        var watch = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        // Zero requests a single observation, with the normal worker deadline.
        if (milliseconds > 0) deadline.CancelAfter(milliseconds);
        JsonObject? result = null;
        bool matched = false;
        try
        {
            do
            {
                var envelope = await observe(new JsonObject { ["windowId"] = args.Str("windowId"),
                    ["includeScreenshot"] = false, ["maxElements"] = 500, ["maxDepth"] = 20 }, deadline.Token).ConfigureAwait(false);
                if (envelope.Bool("ok") != true) return envelope;
                result = (JsonObject)envelope.Obj("result")!.DeepClone();
                matched = Matches(result, args);
                if (matched || milliseconds == 0) break;
                await Task.Delay(250, deadline.Token).ConfigureAwait(false);
            } while (watch.ElapsedMilliseconds < milliseconds);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { }
        result ??= new JsonObject();
        bool brief = args.Str("reply") == "match";
        if (brief) KeepMatches(result, args, matched);
        result["matched"] = matched;
        result["waitElapsedMs"] = watch.ElapsedMilliseconds;
        // A timed-out observation is evidence, but not a fresh actionable reference.
        if (!matched)
        {
            result.Remove("snapshotId"); result.Remove("expiresInSeconds");
        }
        if ((brief || !matched) && result["elements"] is JsonArray) result["summary"] = DesktopPresentation.Summary(result);
        result["summary"] = (matched ? "Condition matched. " : "Condition did not match before the wait ended. ")
            + (result.Str("summary") ?? "No complete observation was available.");
        return JsonLine.Ok(result);
    }

    private const int MaxMatches = 20, MaxMatchText = 400;

    /// <summary>
    /// Leaves only the controls that met the condition (none when it wasn't met), so a wait in a browser window doesn't
    /// return its toolbar and page. Their IDs stay valid with the snapshot, which still covers the whole window.
    /// </summary>
    private static void KeepMatches(JsonObject result, JsonObject args, bool matched)
    {
        if (result["elements"] is not JsonArray all) return;
        var met = !matched ? Array.Empty<JsonObject>() : (args.Str("state") ?? "exists") switch
        {
            "enabled" => Selected(result, args).Where(e => e.Bool("enabled") == true).ToArray(),
            "disabled" => Selected(result, args).Where(e => e.Bool("enabled") == false).ToArray(),
            _ => Selected(result, args)
        };
        var kept = met.Take(MaxMatches).Select(e => (JsonObject)e.DeepClone()).ToArray();
        // A page's Document carries the text of the whole page.
        foreach (var element in kept)
            foreach (string field in new[] { "text", "selectedText" })
                if (element.Str(field) is { Length: > MaxMatchText } text) element[field] = Excerpt(text, args.Str("textContains"));
        result["omittedElements"] = all.Count - kept.Length;
        if (met.Length > kept.Length) result["omittedMatches"] = met.Length - kept.Length;
        result["elements"] = new JsonArray(kept);
    }

    private static string Excerpt(string text, string? around)
    {
        int found = around is null ? 0 : Math.Max(0, text.IndexOf(around, StringComparison.OrdinalIgnoreCase));
        int start = Math.Clamp(found - (MaxMatchText - Math.Min(around?.Length ?? 0, MaxMatchText)) / 2, 0, text.Length - MaxMatchText);
        int end = start + MaxMatchText;
        // Never cut a character in half.
        if (start > 0 && char.IsLowSurrogate(text[start])) start++;
        if (end < text.Length && char.IsLowSurrogate(text[end])) end--;
        return (start > 0 ? "…" : "") + text[start..end] + (end < text.Length ? "…" : "");
    }

    private static JsonObject[] Selected(JsonObject result, JsonObject args)
    {
        bool Select(JsonObject item)
        {
            foreach (string field in new[] { "automationId", "name", "role" })
                if (args.Str(field) is { } expected && item.Str(field) != expected) return false;
            if (args.Str("textContains") is { } text && !new[] { "name", "text" }.Any(f => (item.Str(f) ?? "").Contains(text, StringComparison.OrdinalIgnoreCase))) return false;
            return true;
        }
        return (result["elements"] as JsonArray ?? new()).OfType<JsonObject>().Where(Select).ToArray();
    }

    internal static bool Matches(JsonObject result, JsonObject args)
    {
        var selected = Selected(result, args);
        return (args.Str("state") ?? "exists") switch
        {
            "missing" => selected.Length == 0 && result.Bool("truncated") == false
                && result["warnings"] is JsonArray { Count: 0 } && args.Str("textContains") is null,
            "enabled" => selected.Any(e => e.Bool("enabled") == true),
            "disabled" => selected.Any(e => e.Bool("enabled") == false),
            _ => selected.Length > 0
        };
    }
}
