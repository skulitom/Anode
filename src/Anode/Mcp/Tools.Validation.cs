using System.Text.Json.Nodes;
using System.Text.Json;
using Anode.Core.Bridge;

namespace Anode.Mcp;

internal static partial class Tools
{
    internal static string? ValidateArguments(string name, JsonObject arguments)
    {
        var tool = All.First(t => t.Name == name);
        if (ValidateValue(arguments, tool.Schema, "arguments") is { } error) return error;
        if (name == "seat_audio_play") return Core.Audio.AudioClip.ValidateSource(arguments);
        if (name == "seat_screenshot" && arguments.Str("saveAs") is { } shotName
            && ScreenshotNameProblem(shotName, arguments.Str("format") ?? "png") is { } badName) return badName;
        if (name == "seat_key") return Core.Input.KeyCodes.ChordProblem(arguments.Str("keys")!);
        bool Has(string field) => arguments.ContainsKey(field);
        if (name == "seat_lease")
        {
            string action = arguments.Str("action") ?? "status";
            if (Has("ttlSeconds") && action is not "acquire" and not "renew") return "arguments.ttlSeconds is only allowed for acquire/renew.";
            if (Has("waitSeconds") && action != "acquire") return "arguments.waitSeconds is only allowed for acquire.";
            if (Has("cancelJobs") && action != "release") return "arguments.cancelJobs is only allowed for release.";
        }
        if (name == "seat_exec")
        {
            if (string.IsNullOrWhiteSpace(arguments["path"]!.GetValue<string>()) || arguments.Str("path")!.Contains('\0')) return "path must name an executable without null characters.";
            if (arguments["cwd"] is { } cwd && (!Path.IsPathFullyQualified(cwd.GetValue<string>()) || !Directory.Exists(cwd.GetValue<string>()))) return "cwd must be an existing absolute directory.";
            if (arguments["args"] is JsonArray argv && (argv.Count > 256 || argv.Any(a => a!.GetValue<string>().Contains('\0'))
                || argv.Sum(a => Core.Launch.DaemonLauncher.Quote(a!.GetValue<string>()).Length + 1) + arguments.Str("path")!.Length > 30000)) return "args contain null characters or exceed the Windows command-line limit.";
            if (arguments["env"] is JsonObject variables && (variables.Count > 64 || variables.Any(v => string.IsNullOrWhiteSpace(v.Key) || v.Key.Contains('=') || v.Key.Contains('\0') || v.Value!.GetValue<string>().Contains('\0') || v.Value.GetValue<string>().Length > 16000))) return "env requires at most 64 valid variable names and bounded string values.";
            if (arguments.ToJsonString().Length > 262144) return "Execution request exceeds its size limit.";
        }
        if (name == "seat_job")
        {
            if (arguments.Str("action") == "list")
            {
                if (arguments.Count != 1) return "list takes no jobId, cursor or wait arguments.";
                return null;
            }
            if (arguments.Str("jobId") is not { Length: > 0 and <= 128 }) return "jobId must be a returned job identifier.";
            if (arguments.Str("after") is { } after && !long.TryParse(after, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)) return "after must be a returned output cursor.";
        }
        if (name == "seat_wait")
        {
            if (!new[] { "automationId", "name", "role", "textContains" }.Any(Has)) return "Provide at least one control selector.";
            foreach (string selector in new[] { "automationId", "name", "role", "textContains" })
                if (arguments.Str(selector) is { } value && value.Length is 0 or > 1000) return $"arguments.{selector} must have 1-1000 characters.";
            if (arguments.Str("state") == "missing" && Has("textContains")) return "arguments.state missing requires a stable control selector without arguments.textContains; bounded text cannot prove absence.";
        }
        if (name is "seat_click" or "seat_move")
        {
            if (Has("x") != Has("y")) return "Provide both x and y.";
            if (name == "seat_move" && (Has("dx") != Has("dy") || Has("x") == Has("dx")))
                return "Provide either x and y or dx and dy.";
        }
        if (name == "seat_kill_process" && Has("pid") == Has("name")) return "Provide exactly one of pid or name.";
        if (name == "seat_type" && Core.Input.TextTyping.Problem(arguments.Str("text")!, arguments.Int("perCharMs")) is { } typing) return typing;
        if (name is "gamepad_tap" or "gamepad_set" && Core.Gamepad.GamepadManager.NameProblem(arguments) is { } control) return control;
        if (name == "android_emulator" && EmulatorProblem(arguments) is { } emulator) return emulator;
        if (name == "android_studio" && arguments.Str("project") is { } project
            && (project.Contains('\0') || !Path.IsPathFullyQualified(project) || !Directory.Exists(project)))
            return "project must be the absolute path of an existing folder.";
        if (name == "seat_browser" && arguments.Str("url") is { } url
            && !(url == "about:blank" || url.Length <= 4096 && Uri.TryCreate(url, UriKind.Absolute, out var page) && (page.Scheme == Uri.UriSchemeHttp || page.Scheme == Uri.UriSchemeHttps)))
            return "url must be an http or https address.";
        if (name == "seat_display")
        {
            bool reset = arguments.Bool("reset") == true;
            if (Has("width") != Has("height")) return "Provide both width and height.";
            if (reset && (Has("width") || Has("scale"))) return "reset restores the startup display; it takes no width, height or scale.";
            if (!reset && !Has("width") && !Has("scale")) return "Provide width and height, scale, or reset=true. seat_status reports the current display.";
            if (arguments.Int("width") is int width && width % 2 != 0) return $"The width must be even, such as 1366 or 1920; Remote Desktop cannot show a display {width} pixels wide.";
            if (Has("maxWidth") && arguments.Bool("screenshot") != true) return "arguments.maxWidth applies only with screenshot=true.";
        }
        if (name == "steam_launch" && arguments.Str("exe") is { } exe
            && (exe.Length is 0 or > 1024 || exe.Contains('\0') || exe.IndexOfAny(Path.GetInvalidPathChars()) >= 0))
            return "arguments.exe must name a program with 1-1024 characters.";
        if (name.StartsWith("seat_", StringComparison.Ordinal))
            foreach (string key in new[] { "windowId", "snapshotId", "elementId", "query" })
                if (arguments[key] is { } text && (text.GetValue<string>().Length is 0 or > 256)) return $"{key} must contain 1-256 characters.";
        if (name == "seat_window")
        {
            string action = arguments["action"]!.GetValue<string>();
            foreach (string key in new[] { "x", "y", "width", "height" })
                if (Has(key) != (action == "move")) return "Move requires x, y, width and height; other window actions take no geometry.";
        }
        if (name == "seat_element")
        {
            string action = arguments["action"]!.GetValue<string>();
            if (Has("value") != (action == "set_value")) return "Only set_value requires value.";
            if (Has("number") != (action == "set_range")) return "Only set_range requires number.";
            if (Has("direction") != (action == "scroll") || Has("amount") && action != "scroll") return "Only scroll takes direction and amount; direction is required.";
            if (arguments["value"]?.GetValue<string>().Length > 16000) return "value is limited to 16000 characters.";
        }
        return null;
    }

    /// <summary>
    /// The file name seat_screenshot may save its image under, in Anode's own screenshots folder: a
    /// plain name for its format, never a path or a Windows device name. A string check only, since
    /// arguments are validated on the protocol loop; the save refuses a file that already exists.
    /// </summary>
    internal static string? ScreenshotNameProblem(string name, string format)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z"))
            return "saveAs must be a file name of letters, digits, '.', '-' and '_' (at most 100), such as step-1.png; it is saved in Anode's screenshots folder.";
        string extension = Path.GetExtension(name).ToLowerInvariant();
        if (format == "jpeg" ? extension is not ".jpg" and not ".jpeg" : extension != ".png")
            return format == "jpeg" ? "saveAs must end in .jpg or .jpeg for format jpeg." : "saveAs must end in .png for format png (or pass format jpeg with a .jpg name).";
        string stem = name.Split('.')[0].ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL"
            || stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsAsciiDigit(stem[3]))
            return $"saveAs cannot start with {stem}, a Windows device name.";
        return null;
    }

    /// <summary>Which arguments each android_emulator action takes.</summary>
    private static string? EmulatorProblem(JsonObject arguments)
    {
        string action = arguments.Str("action")!;
        string[] allowed = action switch
        {
            "start" => new[] { "avd", "gpu", "readOnly", "coldBoot", "audio", "waitSeconds" },
            "stop" => new[] { "serial" },
            "screenshot" => new[] { "serial", "maxWidth", "format" },
            _ => new[] { "serial", "args", "timeoutSeconds" }
        };
        if (arguments.Select(pair => pair.Key).FirstOrDefault(key => key != "action" && !allowed.Contains(key)) is { } extra)
            return $"arguments.{extra} does not apply to action {action}.";
        if (action == "start")
            return arguments.Str("avd") is { Length: > 0 and <= 128 } avd && avd.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')
                ? null : "start requires avd, an AVD name from android_status.";
        if (!(arguments.Str("serial") is { } serial && System.Text.RegularExpressions.Regex.IsMatch(serial, @"^emulator-\d{4}$")))
            return $"{action} requires serial, an emulator serial such as emulator-5554.";
        if (action == "adb")
        {
            if (arguments["args"] is not JsonArray list || list.Count is 0 or > 64
                || list.Any(item => item!.GetValue<string>() is var text && (text.Length > 4096 || text.Contains('\0'))))
                return "adb requires args: 1-64 arguments after -s SERIAL, such as [\"shell\", \"input\", \"tap\", \"540\", \"1200\"].";
            return Core.Android.SeatEmulators.AdbProblem(list.Select(item => item!.GetValue<string>()).ToArray());
        }
        return null;
    }

    internal static string? ValidateOperation(string op, JsonObject arguments)
    {
        var tool = All.FirstOrDefault(t => t.Op == op);
        return tool is null ? null : ValidateArguments(tool.Name, arguments);
    }

    private static string? ValidateValue(JsonNode? value, JsonObject schema, string path)
    {
        string type = schema["type"]!.GetValue<string>();
        bool matches = type switch
        {
            "object" => value is JsonObject,
            "array" => value is JsonArray,
            "string" => value?.GetValueKind() == JsonValueKind.String,
            "boolean" => value?.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
            "integer" => value is JsonValue integer && integer.TryGetValue<int>(out _),
            "number" => value is JsonValue number && number.TryGetValue<double>(out double n) && double.IsFinite(n),
            _ => false
        };
        if (!matches) return $"{path} must be {type}.";
        if (schema["enum"] is JsonArray allowed && !allowed.Any(option => JsonNode.DeepEquals(option, value)))
            return $"{path} must be {Choices(allowed.Select(option => option!.ToString()).ToArray())}.";
        if (type == "integer" && value is JsonValue integerValue)
        {
            int number = integerValue.GetValue<int>();
            if (schema["minimum"] is { } min && number < min.GetValue<int>()) return $"{path} must be at least {min}.";
            if (schema["maximum"] is { } max && number > max.GetValue<int>()) return $"{path} must be at most {max}.";
        }
        if (value is JsonObject obj)
        {
            if (schema["required"] is JsonArray required)
                foreach (var field in required)
                    if (!obj.ContainsKey(field!.GetValue<string>())) return $"{path}.{field} is required.";
            var properties = schema["properties"] as JsonObject;
            foreach (var (key, child) in obj)
            {
                var childSchema = properties?[key] as JsonObject ?? schema["additionalProperties"] as JsonObject;
                if (childSchema is not null)
                {
                    if (ValidateValue(child, childSchema, $"{path}.{key}") is { } error) return error;
                }
                else if (schema["additionalProperties"]?.ToString() == "false") return $"Unknown argument '{path}.{key}'.";
            }
        }
        if (value is JsonArray array && schema["items"] is JsonObject itemSchema)
            for (int i = 0; i < array.Count; i++)
                if (ValidateValue(array[i], itemSchema, $"{path}[{i}]") is { } error) return error;
        return null;
    }

    private static string Choices(string[] values) =>
        values.Length == 1 ? values[0] : string.Join(", ", values[..^1]) + " or " + values[^1];
}
