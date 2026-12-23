using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Anode.Core.Bridge;
using Anode.Core.Agents;
using Anode.Core.Desktop;
using Anode.Mcp;

namespace Anode.Cli;

internal static class McpChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string Request(int id, string method, JsonNode? parameters = null) => new JsonObject
    {
        ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters ?? new JsonObject()
    }.ToJsonString();

    private static JsonObject Tool(string name, JsonNode? arguments) => new()
    {
        ["name"] = name, ["arguments"] = arguments
    };

    private static string PipeName() => $"anode-selftest-{Guid.NewGuid():N}";
    internal static string Text(JsonObject result) =>
        (result["content"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(c => c.Str("type") == "text")?.Str("text") ?? "";

    /// <summary>
    /// An MCP backend on a private pipe that refuses to start anything. McpServer rejects private
    /// pipes without injected startup hooks, so no check can reach Task Scheduler by omission.
    /// </summary>
    // The temporary folder names no project, so agents are named after their client alone.
    internal static McpServer Isolated(string pipe, string? agentId = null, string? workingDirectory = null) => new(pipe,
        () => throw new InvalidOperationException("a self-test tried to launch a daemon"),
        () => "self-test: daemon startup is disabled", agentId, workingDirectory ?? Path.GetTempPath());

    public static async Task<string> LeaseClientProcess()
    {
        string? configured = Environment.GetEnvironmentVariable("ANODE_AGENT_ID");
        using var process = Process.GetCurrentProcess();
        long started = process.StartTime.ToUniversalTime().ToFileTimeUtc();
        try
        {
            foreach (string identity in new[] { "generated", "environment", "constructor" })
            {
                Environment.SetEnvironmentVariable("ANODE_AGENT_ID", identity == "environment" ? "stable-env" : null);
                var seen = new ConcurrentQueue<JsonObject>();
                var lease = new DesktopLease();
                string pipe = PipeName();
                using var daemon = new JsonPipeServer(pipe, request =>
                {
                    seen.Enqueue((JsonObject)request.DeepClone());
                    return lease.HandleAsync(request, (_, _) => Task.FromResult(JsonLine.Ok()));
                });
                daemon.Start();
                using var backend = Isolated(pipe, identity == "constructor" ? "stable-argument" : null);
                foreach (string action in new[] { "acquire", "renew", "status", "release" })
                    Require((await backend.CallAsync("seat_lease", new JsonObject { ["action"] = action }, CancellationToken.None)).Bool("isError") != true,
                        $"{identity} {action} failed through the process envelope");
                Require((await backend.CallAsync("seat_windows", new JsonObject(), CancellationToken.None)).Bool("isError") != true,
                    "implicit process-tracked acquisition failed");
                await backend.ReleaseAsync();
                Require(seen.Count == 7, "explicit/implicit acquire or session cleanup request missing");
                foreach (var request in seen)
                {
                    bool tracked = identity == "generated" && request.Str("op") == "lease" && request.Str("action") is "acquire" or "renew";
                    Require(tracked
                        ? request.Int("clientPid") == process.Id && request["clientStarted"]?.GetValue<long>() == started
                        : !request.ContainsKey("clientPid") && !request.ContainsKey("clientStarted"),
                        $"{identity} {request.Str("op")} {request.Str("action")} sent incorrect process fields");
                }
            }
        }
        finally { Environment.SetEnvironmentVariable("ANODE_AGENT_ID", configured); }
        return "private-pipe explicit acquire/renew and implicit acquire name this process only for generated identities; release stays unchanged";
    }

    public static async Task<string> Discovery()
    {
        string surface = await Surface();
        string shape = await ResultShape();
        int launches = 0, readinessChecks = 0, daemonCalls = 0;
        string pipe = PipeName();
        bool guarded = false;
        try { new McpServer(pipe).Dispose(); }
        catch (ArgumentException) { guarded = true; }
        Require(guarded, "a private-pipe MCP backend accepted the real daemon launcher");
        // Nothing listens on this pipe until the ready phase, so a short connect wait is exact.
        using var backend = new McpServer(pipe,
            () => { launches++; throw new InvalidOperationException("Discovery attempted a daemon launch"); },
            () => { readinessChecks++; return "setup missing"; }) { ConnectTimeoutMs = 50 };
        var guide = await backend.CallAsync("anode_guide", new JsonObject(), CancellationToken.None);
        Require(guide.Bool("isError") != true && AgentGuide.Text.Length > 100, "embedded guide unavailable before setup");
        foreach (string diagnostic in new[] { "seat_status", "seat_capabilities", "seat_processes", "steam_status", "seat_audio_status", "android_status" })
        {
            var stopped = await backend.CallAsync(diagnostic, new JsonObject(), CancellationToken.None);
            Require(stopped.Bool("isError") != true && stopped.Obj("structuredContent") is { } state && state.Str("state") == "stopped"
                && state.Bool("daemonRunning") == false && state.ContainsKey("ownerAgentId") && state.Str("summary") == McpServer.NotRunning,
                $"no-daemon {diagnostic} must be a successful stopped observation");
        }
        var leaseStatus = await backend.CallAsync("seat_lease", new JsonObject(), CancellationToken.None);
        Require(leaseStatus.Obj("structuredContent")?.Str("state") == "stopped", "no-daemon lease status must be a stopped observation");
        foreach (string viewer in new[] { "seat_show", "seat_hide", "seat_job" })
        {
            var args = viewer == "seat_job" ? new JsonObject { ["jobId"] = "job-1" } : new JsonObject();
            Require(Text(await backend.CallAsync(viewer, args, CancellationToken.None)) == McpServer.NotRunning, $"no-daemon {viewer} did not say how to start");
        }
        Require(launches == 0 && readinessChecks == 0, "discovery or diagnostics triggered setup checks or startup");
        foreach (var (tool, args) in new[] { ("seat_start", new JsonObject()), ("seat_lease", new JsonObject { ["action"] = "acquire" }) })
        {
            var blocked = await backend.CallAsync(tool, args, CancellationToken.None);
            Require(blocked.Bool("isError") == true && Text(blocked).Contains("anode setup"), $"{tool} hid the setup blocker");
        }
        Require(launches == 0 && readinessChecks == 2, "only seat_start and lease acquisition may consider starting a seat");

        using var daemon = new JsonPipeServer(pipe, request =>
        {
            daemonCalls++;
            Require(request.Str("op") == "status", "status sent an action to the daemon");
            return Task.FromResult(JsonLine.Ok(new JsonObject { ["state"] = "ready" }));
        });
        daemon.Start();
        using var reader = Isolated(pipe);
        var ready = await reader.CallAsync("seat_status", new JsonObject(), CancellationToken.None);
        Require(ready.Bool("isError") != true && daemonCalls == 1 && launches == 0,
            "status did not read the existing daemon");

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var session = new McpSession(async (_, _, token) =>
        {
            calls++;
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return McpSession.TextResult("unreachable");
        });
        using var input = new Input();
        using var output = new Output();
        Task running = session.RunAsync(input, output);
        try
        {
            input.Send(Request(1, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "busy" })));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            input.Send(Request(2, "tools/call", Tool("anode_guide", new JsonObject())));
            var response = await output.Next();
            Require(response.Int("id") == 2 && response.Obj("result")?.Bool("isError") != true && calls == 1,
                "guide waited behind or dispatched through an action handler");
            input.Send(Request(3, "tools/call", Tool("anode_guide", new JsonObject { ["start"] = true })));
            Require((await output.Next()).Obj("result")?.Bool("isError") == true && calls == 1,
                "guide accepted unsupported arguments");

            // Prompts are slash commands: they must answer before setup and while a tool is busy.
            input.Send(Request(4, "prompts/list"));
            var listed = await output.Next();
            Require(listed.Int("id") == 4 && (listed.Obj("result")?["prompts"] as JsonArray)?.OfType<JsonObject>().Select(p => p.Str("name"))
                .SequenceEqual(new[] { "desktop_test", "desktop_guide", "display_test", "android_test" }) == true, "prompts were not listed while a tool was busy");
            input.Send(Request(5, "prompts/get", new JsonObject { ["name"] = "desktop_test" }));
            var message = (await output.Next()).Obj("result")?["messages"]?[0] as JsonObject;
            Require(message?.Str("role") == "user" && message.Obj("content")?.Str("text") is { } workflow
                && workflow.Contains("seat_lease with action=acquire") && workflow.Contains("action=release"), "desktop_test prompt lost the lease workflow");
            input.Send(Request(6, "prompts/get", new JsonObject { ["name"] = "desktop_guide", ["arguments"] = new JsonObject() }));
            Require(((await output.Next()).Obj("result")?["messages"]?[0]?["content"] as JsonObject)?.Str("text") == AgentGuide.Text,
                "desktop_guide prompt differs from the embedded guide");
            input.Send(Request(7, "prompts/get", new JsonObject { ["name"] = "unknown_prompt" }));
            Require((await output.Next()).Obj("error")?.Int("code") == -32602 && calls == 1, "unknown prompt was not an invalid-params error");
        }
        finally { input.Complete(); await running.WaitAsync(TimeSpan.FromSeconds(3)); }
        return $"guide and prompts answer during busy tools; only start/acquire consider startup; {surface}; {shape}";
    }

    /// <summary>The agent-facing surface: text limits, names, titles, annotations, schemas and the skill.</summary>
    private static async Task<string> Surface()
    {
        Require(Encoding.UTF8.GetByteCount(AgentGuide.Instructions) <= 2048 && AgentGuide.Instructions.Contains("seat_lease"),
            "server instructions exceed 2 KB or omit the lease workflow");
        var definitions = Tools.Definitions().OfType<JsonObject>().ToArray();
        var texts = new List<string>
        {
            AgentGuide.Instructions, AgentGuide.Text, McpServer.NotRunning, McpServer.LeaseEnded,
            McpServer.SeatStopped, McpServer.SeatStoppedLease
        };
        foreach (var prompt in AgentGuide.Prompts().OfType<JsonObject>())
            texts.Add(AgentGuide.Prompt(prompt.Str("name")!)!["messages"]![0]!["content"]!["text"]!.GetValue<string>());
        texts.AddRange(definitions.Select(d => d.Str("description")!));
        // Prompt names, such as android_test, share tool prefixes.
        var prompts = AgentGuide.Prompts().OfType<JsonObject>().Select(prompt => prompt.Str("name")).ToHashSet();
        foreach (Match token in texts.SelectMany(text => ToolToken.Matches(text)))
            Require(Tools.TryResolve(token.Value, out _, out _) || prompts.Contains(token.Value), $"guidance names unknown tool {token.Value}");

        string[] readOnly = { "anode_guide", "seat_status", "seat_windows", "seat_observe", "seat_screenshot", "seat_wait", "seat_capabilities", "seat_processes", "steam_status", "seat_audio_status", "seat_audio_listen", "android_status" };
        string[] additive = { "seat_start", "seat_hide" };
        string[] seatContent = { "seat_windows", "seat_observe", "seat_screenshot", "seat_wait", "seat_audio_listen" };
        var titles = new HashSet<string>();
        foreach (var definition in definitions)
        {
            string name = definition.Str("name")!, title = definition.Str("title") ?? "";
            Require(Encoding.UTF8.GetByteCount(definition.Str("description")!) <= 2048, $"{name} description exceeds 2 KB");
            Require(title.StartsWith("Anode: ", StringComparison.Ordinal) && title != "Anode: " + name.Replace('_', ' ') && titles.Add(title),
                $"{name} has a missing, generic or duplicate title");
            bool isReadOnly = readOnly.Contains(name), isAdditive = additive.Contains(name), isAction = !isReadOnly && !isAdditive;
            var expected = new JsonObject
            {
                ["title"] = title, ["readOnlyHint"] = isReadOnly, ["destructiveHint"] = isAction,
                ["idempotentHint"] = !isAction, ["openWorldHint"] = isAction || seatContent.Contains(name)
            };
            Require(JsonNode.DeepEquals(definition["annotations"], expected), $"{name} annotations differ from the published table");
            Tools.TryResolve(name, out _, out bool startsDaemon);
            Require(startsDaemon == (name == "seat_start"), $"{name} may start a seat; only seat_start and lease acquisition can");
            Require((definition.Obj("_meta")?.Bool("anthropic/requiresUserInteraction") == true) == (name == "seat_stop"),
                $"{name} has the wrong per-call confirmation marker");
            CheckBounds(name, definition.Obj("inputSchema")!);
        }

        var session = new McpSession((_, _, _) => throw new InvalidOperationException("initialize dispatched a tool"));
        using var output = new StringWriter();
        await session.RunAsync(new StringReader(Request(1, "initialize", new JsonObject
        {
            ["protocolVersion"] = "2025-11-25", ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "selftest", ["version"] = "1" }
        })), output);
        var initialized = JsonLine.Parse(output.ToString().Trim())?.Obj("result") ?? new JsonObject();
        var info = initialized.Obj("serverInfo") ?? new JsonObject();
        Require(new[] { "name", "title", "version", "description", "websiteUrl" }.All(key => !string.IsNullOrWhiteSpace(info.Str(key)))
            && info.Str("name") == "anode" && info.Str("description") == AgentGuide.Description
            && initialized.Obj("capabilities")?.Obj("prompts") is not null && initialized.Str("instructions") == AgentGuide.Instructions,
            "initialize lost serverInfo fields, the prompts capability or the instructions");

        var problems = SkillProblems(AgentGuide.Source).ToArray();
        Require(problems.Length == 0, "SKILL.md frontmatter: " + string.Join("; ", problems));
        string openAi = Path.Combine(AppContext.BaseDirectory, "skills", "anode-desktop", "agents", "openai.yaml");
        if (File.Exists(openAi))
            Require(File.ReadLines(openAi).Any(line => line.TrimStart().StartsWith("default_prompt:", StringComparison.Ordinal) && line.Contains("$anode-desktop")),
                "agents/openai.yaml has no default_prompt that invokes $anode-desktop");
        return $"{definitions.Length} titled tools, annotation table, schema bounds, {Encoding.UTF8.GetByteCount(AgentGuide.Instructions)}-byte instructions and skill frontmatter";
    }

    private static readonly Regex ToolToken = new(@"\b(seat|anode|steam|gamepad|android)_[a-z]+(?:_[a-z]+)*", RegexOptions.CultureInvariant);

    /// <summary>Every integer bound is accepted at its limit and rejected one past it; every enum value passes.</summary>
    private static void CheckBounds(string tool, JsonObject schema)
    {
        foreach (var (field, node) in schema.Obj("properties") ?? new JsonObject())
        {
            if (node is not JsonObject property) continue;
            if (property["maximum"] is { } maximum)
            {
                // Parse numbers as a client sends them, so int.MaxValue + 1 arrives as an out-of-range JSON number.
                JsonNode Number(long value) => JsonNode.Parse(value.ToString(CultureInfo.InvariantCulture))!;
                long max = maximum.GetValue<int>(), min = property["minimum"]!.GetValue<int>();
                Require(Tools.ValidateArguments(tool, Sample(tool, field, Number(max))) is null
                    && Tools.ValidateArguments(tool, Sample(tool, field, Number(min))) is null, $"{tool}.{field} rejected its own limits");
                Require(Tools.ValidateArguments(tool, Sample(tool, field, Number(max + 1))) is not null
                    && Tools.ValidateArguments(tool, Sample(tool, field, Number(min - 1))) is not null, $"{tool}.{field} accepted a value outside its range");
            }
            if (property["enum"] is JsonArray values)
            {
                // Parsed like client input, so enum matching does not depend on how a value was built.
                foreach (var value in values)
                    Require(Tools.ValidateArguments(tool, Sample(tool, field, JsonNode.Parse(value!.ToJsonString())!)) is null, $"{tool}.{field} rejected published value {value}");
                Require(Tools.ValidateArguments(tool, Sample(tool, field, JsonValue.Create("not-a-choice"))) is not null, $"{tool}.{field} accepted an unpublished value");
            }
        }
    }

    /// <summary>Minimal valid arguments for a tool, with one field set and its dependent fields adjusted.</summary>
    private static JsonObject Sample(string tool, string field, JsonNode value)
    {
        var args = tool switch
        {
            "seat_lease" => new JsonObject { ["action"] = "acquire" },
            "seat_job" => new JsonObject { ["jobId"] = "job-1" },
            "seat_exec" => new JsonObject { ["path"] = "cmd.exe" },
            "seat_wait" => new JsonObject { ["windowId"] = "w1", ["name"] = "OK" },
            "seat_observe" => new JsonObject { ["windowId"] = "w1" },
            "seat_window" => new JsonObject { ["windowId"] = "w1", ["action"] = "move", ["x"] = 0, ["y"] = 0, ["width"] = 800, ["height"] = 600 },
            "seat_element" => new JsonObject { ["snapshotId"] = "s1", ["elementId"] = "e1", ["action"] = "scroll", ["direction"] = "down" },
            "seat_run" => new JsonObject { ["path"] = "notepad.exe" },
            "seat_key" => new JsonObject { ["keys"] = "enter" },
            "seat_type" => new JsonObject { ["text"] = "a" },
            "seat_display" => new JsonObject { ["width"] = 1280, ["height"] = 720 },
            "android_emulator" => field switch
            {
                "timeoutSeconds" => new JsonObject { ["action"] = "adb", ["serial"] = "emulator-5554", ["args"] = new JsonArray("shell", "true") },
                "maxWidth" or "format" => new JsonObject { ["action"] = "screenshot", ["serial"] = "emulator-5554" },
                _ => new JsonObject { ["action"] = "start", ["avd"] = "Pixel_9_Pro" }
            },
            "steam_launch" => new JsonObject { ["appId"] = 1 },
            "gamepad_tap" => new JsonObject { ["button"] = "a" },
            _ => new JsonObject()
        };
        args[field] = value;
        string? choice = value is JsonValue text && text.TryGetValue<string>(out var s) ? s : null;
        if (tool == "seat_job" && field == "action" && choice == "list") args = new JsonObject { ["action"] = "list" };
        if (tool == "seat_display" && field == "maxWidth") args["screenshot"] = true;
        if (tool == "android_emulator" && field == "action" && choice is not null && choice != "start")
            args = choice == "adb" ? new JsonObject { ["action"] = "adb", ["serial"] = "emulator-5554", ["args"] = new JsonArray("shell", "true") }
                : new JsonObject { ["action"] = choice, ["serial"] = "emulator-5554" };
        if (tool == "seat_window" && field == "action" && choice != "move")
            foreach (string key in new[] { "x", "y", "width", "height" }) args.Remove(key);
        if (tool == "seat_element" && field == "action")
        {
            args.Remove("direction");
            if (choice == "scroll") args["direction"] = "down";
            if (choice == "set_value") args["value"] = "text";
            if (choice == "set_range") args["number"] = 1.5;
        }
        return args;
    }

    /// <summary>Minimal line-based Agent Skills frontmatter validator (.NET has no YAML parser).</summary>
    private static IEnumerable<string> SkillProblems(string source)
    {
        string text = source.Replace("\r\n", "\n");
        int end = text.StartsWith("---\n", StringComparison.Ordinal) ? text.IndexOf("\n---\n", 3, StringComparison.Ordinal) : -1;
        if (end < 0)
        {
            yield return "missing --- delimiters";
            yield break;
        }
        string[] allowed = { "name", "description", "license", "compatibility", "metadata", "allowed-tools" };
        var values = new Dictionary<string, string>();
        string? key = null;
        foreach (string line in (end >= 4 ? text[4..end] : "").Split('\n'))
        {
            if (line.Length == 0) continue;
            if (line[0] is ' ' or '\t')
            {
                if (key != "metadata") yield return $"unexpected indented line under {key}";
                continue;
            }
            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                yield return $"'{line}' is not a key: value line";
                continue;
            }
            key = line[..colon];
            string value = line[(colon + 1)..].Trim();
            if (!allowed.Contains(key)) yield return $"unsupported key '{key}'";
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
                if (value.Contains('"') || value.Contains('\\')) yield return $"{key} uses escapes; reword it";
            }
            else if (value.Contains(": ") || value.Contains(" #") || value.Length > 0 && "\"'[]{}>|*&!%@`#,?-".Contains(value[0]))
                yield return $"{key} must be double-quoted";
            if (!values.TryAdd(key, value)) yield return $"duplicate key '{key}'";
        }
        if (!values.TryGetValue("name", out var name) || name != "anode-desktop" || !Regex.IsMatch(name, "^[a-z0-9]+(-[a-z0-9]+)*$"))
            yield return "name must be anode-desktop";
        if (!values.TryGetValue("description", out var description) || description.Length is 0 or > 1024)
            yield return "description must have 1-1024 characters";
        if (values.TryGetValue("compatibility", out var compatibility) && compatibility.Length is 0 or > 500)
            yield return "compatibility must have 1-500 characters";
    }

    /// <summary>What clients receive: images without structuredContent, and no duplicated summaries.</summary>
    private static async Task<string> ResultShape()
    {
        var observation = new JsonObject
        {
            ["window"] = new JsonObject { ["title"] = "Fixture" }, ["windowId"] = "w1", ["snapshotId"] = "s1",
            ["elements"] = new JsonArray(new JsonObject
            {
                ["id"] = "e0", ["role"] = "Button", ["name"] = "Save", ["automationId"] = "SaveButton",
                ["bounds"] = new JsonObject { ["x"] = 10, ["y"] = 20, ["width"] = 30, ["height"] = 40 }, ["actions"] = new JsonArray("invoke")
            }),
            ["screenshot"] = new JsonObject
            {
                ["data"] = "iVBORw0KGgo=", ["mimeType"] = "image/png", ["width"] = 640, ["height"] = 360, ["sourceWidth"] = 1280, ["sourceHeight"] = 720
            }
        };
        observation["summary"] = DesktopPresentation.Summary(observation);
        // A daemon from an older release summarizes observations without geometry or automation IDs.
        var legacy = (JsonObject)observation.DeepClone();
        legacy["summary"] = "Fixture — w1\nSnapshot s1; expires in 90 seconds and is consumed by an action.\n[e0] Button \"Save\" {invoke}";
        var job = new JsonObject { ["jobId"] = "job-1", ["state"] = "exited", ["stdout"] = "built", ["summary"] = "job-1: exited, exit code 0.\nstdout:\nbuilt" };
        string pipe = PipeName();
        using var daemon = new JsonPipeServer(pipe, request => Task.FromResult(request.Str("op") switch
        {
            "lease" => JsonLine.Ok(new JsonObject { ["leaseToken"] = "shape-token", ["summary"] = "Desktop owned by shape." }),
            "desktop.observe" => JsonLine.Ok((JsonObject)(request.Str("windowId") == "legacy" ? legacy : observation).DeepClone()),
            "exec.read" => JsonLine.Ok((JsonObject)job.DeepClone()),
            _ => JsonLine.Fail("unexpected operation")
        }));
        daemon.Start();
        using var backend = Isolated(pipe, "shape");
        var lease = await backend.CallAsync("seat_lease", new JsonObject { ["action"] = "acquire" }, CancellationToken.None);
        Require(lease.Obj("structuredContent") is { } owned && owned.Str("leaseToken") == "shape-token" && !owned.ContainsKey("summary"),
            "lease result lost its token or duplicated its summary");
        var observed = await backend.CallAsync("seat_observe", new JsonObject { ["windowId"] = "w1" }, CancellationToken.None);
        Require(observed["structuredContent"] is null && (observed["content"] as JsonArray)?.OfType<JsonObject>()
            .Any(c => c.Str("type") == "image" && c.Str("data") == "iVBORw0KGgo=") == true,
            "an image result carried structuredContent, which some clients read instead of the image");
        string text = Text(observed);
        Require(text.Contains("(captured at 1280x720)") && text.Contains("#SaveButton") && text.Contains("@10,20,30,40"),
            "image result text lost capture geometry, automation IDs or bounds");
        string rebuilt = Text(await backend.CallAsync("seat_observe", new JsonObject { ["windowId"] = "legacy" }, CancellationToken.None));
        Require(rebuilt.Contains("(captured at 1280x720)") && rebuilt.Contains("#SaveButton") && rebuilt.Contains("@10,20,30,40"),
            "an older daemon's image result lost capture geometry, automation IDs or bounds");
        var read = await backend.CallAsync("seat_job", new JsonObject { ["jobId"] = "job-1" }, CancellationToken.None);
        Require(read.Obj("structuredContent") is { } structured && !structured.ContainsKey("summary") && structured.Str("stdout") == "built"
            && Text(read).Contains("built"), "job result lost its output or duplicated its summary");
        return "image results omit structuredContent; summaries are not duplicated";
    }

    /// <summary>
    /// seat_screenshot's saveAs: the image is saved as a new file in Anode's screenshots folder and the
    /// reply names it with its SHA-256; names that aren't plain file names, device names, the wrong
    /// extension and existing files are refused before the daemon, and nothing is replaced.
    /// </summary>
    public static async Task<string> ScreenshotFile()
    {
        byte[] image = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };
        string base64 = Convert.ToBase64String(image);
        var shots = new ConcurrentQueue<JsonObject>();
        bool blank = false;
        string pipe = PipeName();
        using var daemon = new JsonPipeServer(pipe, request =>
        {
            if (request.Str("op") == "lease") return Task.FromResult(JsonLine.Ok(new JsonObject { ["leaseToken"] = "shot-token" }));
            shots.Enqueue((JsonObject)request.DeepClone());
            var shot = new JsonObject { ["mimeType"] = "image/png", ["width"] = 4, ["height"] = 3, ["sourceWidth"] = 8, ["sourceHeight"] = 6 };
            if (!blank) shot["data"] = base64;
            return Task.FromResult(request.Str("op") == "screenshot" ? JsonLine.Ok(shot) : JsonLine.Fail("unexpected operation"));
        });
        daemon.Start();
        string parent = Path.Combine(Path.GetTempPath(), "anode-selftest-shot-" + Guid.NewGuid().ToString("N"));
        // The folder does not exist yet: the first save makes it.
        string folder = Path.Combine(parent, "screenshots");
        try
        {
            using var backend = Isolated(pipe, "shot");
            backend.ScreenshotFolderOverride = folder;
            Task<JsonObject> Shot(JsonObject arguments) => backend.CallAsync("seat_screenshot", arguments, CancellationToken.None);
            string target = Path.Combine(folder, "step-1.png");
            var saved = await Shot(new JsonObject { ["saveAs"] = "step-1.png" });
            string hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(image));
            Require(saved.Bool("isError") != true && File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(image),
                "seat_screenshot did not save the image it returned under saveAs");
            // The reply names where Windows really wrote the file (a packaged client's AppData is redirected).
            string named = System.Text.RegularExpressions.Regex.Match(Text(saved), @"Saved to (.+) \(\d+ bytes").Groups[1].Value;
            Require(named.Length > 0 && Path.GetFileName(named) == "step-1.png" && File.Exists(named) && File.ReadAllBytes(named).AsSpan().SequenceEqual(image)
                && Text(saved).Contains("SHA-256 " + hash, StringComparison.Ordinal)
                && (saved["content"] as JsonArray)?.OfType<JsonObject>().Any(c => c.Str("type") == "image" && c.Str("data") == base64) == true,
                "the reply lost the image or does not name the saved file and its SHA-256");
            Require(shots.Count == 1 && shots.All(s => !s.ContainsKey("saveAs")), "saveAs reached the daemon, which an older release refuses");
            Require(Tools.ValidateArguments("seat_screenshot", new JsonObject { ["saveAs"] = "step-2.JPEG", ["format"] = "jpeg" }) is null
                && Tools.ValidateArguments("seat_screenshot", new JsonObject { ["saveAs"] = "Step_2.v1.PNG" }) is null,
                "a plain name with the format's extension was refused");

            // Each is refused before the daemon: an existing file, a path in any spelling, a stream, a device name,
            // a trailing dot or space, and an extension that isn't the format's.
            File.WriteAllBytes(Path.Combine(folder, "kept.png"), new byte[] { 7 });
            Directory.CreateDirectory(Path.Combine(folder, "taken.png"));
            string[] names =
            {
                "step-1.png", "kept.png", @"C:\evidence\step-2.png", "//server/share/step-2.png", @"\\server\share\step-2.png",
                @"..\step-2.png", "../step-2.png", "sub/step-2.png", "x:step-2.png", "NUL.png", "con.png", "COM1.png", "lpt9.x.png",
                "step-2.png.", "step-2.png ", "step-2.png\n", "taken.png", ".png", "step-2.jpg", "step-2", new string('a', 101) + ".png"
            };
            foreach (string name in names)
                Require((await Shot(new JsonObject { ["saveAs"] = name })).Bool("isError") == true, $"seat_screenshot accepted saveAs {name}");
            Require((await Shot(new JsonObject { ["saveAs"] = "step-2.png", ["format"] = "jpeg" })).Bool("isError") == true, "a .png name was accepted for jpeg");
            Require(shots.Count == 1 && File.ReadAllBytes(target).AsSpan().SequenceEqual(image) && File.ReadAllBytes(Path.Combine(folder, "kept.png")).Length == 1
                && Directory.GetFiles(folder).Length == 2 && Directory.GetDirectories(folder).Length == 1 && Directory.GetFileSystemEntries(parent).Length == 1,
                "a refused name reached the daemon, replaced a file or wrote outside the screenshots folder");

            // A file that appears between the check and the write is still not replaced, and a failed save says so.
            var (raced, failed) = McpServer.SaveScreenshot(folder, "kept.png", base64);
            Require(failed && raced.Contains("not saved", StringComparison.Ordinal) && File.ReadAllBytes(Path.Combine(folder, "kept.png")).Length == 1,
                "a save replaced a file that appeared after the check");
            // A reply without an image saves nothing and says so.
            blank = true;
            var empty = await Shot(new JsonObject { ["saveAs"] = "step-3.png" });
            Require(empty.Bool("isError") == true && Text(empty).Contains("nothing was saved", StringComparison.Ordinal) && !File.Exists(Path.Combine(folder, "step-3.png")),
                "a reply without an image claimed a save or wrote a file");
            blank = false;
            var unsaved = await Shot(new JsonObject());
            Require(unsaved.Bool("isError") != true && !Text(unsaved).Contains("Saved to", StringComparison.Ordinal) && Directory.GetFiles(folder).Length == 2,
                "a screenshot without saveAs wrote a file");
        }
        finally { try { Directory.Delete(parent, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        return "saveAs saves the returned image as a new file in the screenshots folder, named in the reply with its SHA-256; paths, streams, device names, trailing dots, wrong extensions and existing files are refused before the daemon";
    }

    public static async Task<string> Validation()
    {
        int calls = 0;
        string? negotiated = null;
        var session = new McpSession((_, _, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(McpSession.TextResult("unexpected action"));
        }, (_, protocol) => negotiated = protocol);
        string[] requests =
        {
            Request(1, "initialize", new JsonObject
            {
                ["protocolVersion"] = "2099-01-01", ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "selftest", ["version"] = "1" }
            }),
            "{",
            "[]",
            "{\"jsonrpc\":\"1.0\",\"id\":2,\"method\":\"ping\"}",
            Request(3, "tools/call", new JsonArray()),
            Request(4, "tools/call", Tool("seat_click", null)),
            Request(5, "tools/call", Tool("seat_click", new JsonObject { ["x"] = "bad", ["y"] = 10 })),
            Request(6, "tools/call", Tool("seat_run", new JsonObject())),
            Request(7, "tools/call", Tool("seat_click", new JsonObject { ["x"] = 10 })),
            Request(8, "tools/call", Tool("seat_move", new JsonObject())),
            Request(9, "tools/call", Tool("seat_key", new JsonObject { ["keys"] = "a", ["holdMs"] = -1 })),
            Request(10, "tools/call", Tool("seat_run", new JsonObject { ["path"] = "test", ["args"] = new JsonArray(42) })),
            Request(11, "tools/call", Tool("seat_click", new JsonObject { ["X"] = 10, ["Y"] = 10 })),
            "{\"jsonrpc\":\"2.0\",\"method\":\"tools/call\",\"params\":{\"name\":\"seat_stop\",\"arguments\":{}}}",
            "{\"jsonrpc\":\"2.0\",\"method\":\"ping\"}",
            """{"jsonrpc":"2.0","id":20,"method":"ping","method":"tools/call"}""",
            """{"jsonrpc":"2.0","id":21,"method":"tools/call","params":{"name":"seat_stop","arguments":{},"arguments":{}}}""",
            """{"jsonrpc":"2.0","id":22,"method":"tools/call","params":{"name":"seat_type","arguments":{"text":"first","text":"second"}}}""",
            """{"jsonrpc":"2.0","id":23,"method":"tools/call","params":{"name":"seat_exec","arguments":{"path":"unused-test-command","env":{"A":"1","\u0041":"2"}}}}""",
            """{"jsonrpc":"2.0","id":24,"method":"ping","unused":[{"x":1,"x":2}]}""",
            """{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":1,"requestId":2}}""",
            """{"jsonrpc":"2.0","id":25,"method":"\uD800"}""",
            """{"jsonrpc":"2.0","id":26,"method":"tools/call","params":{"name":"seat_type","arguments":{"text":"\uDC00"}}}""",
            """{"jsonrpc":"2.0","id":27,"method":"ping","params":{"\uD800":0}}""",
            Request(12, "ping")
        };
        using var output = new StringWriter();
        await session.RunAsync(new StringReader(string.Join('\n', requests)), output);
        var replies = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonLine.Parse(line)!).ToArray();
        Require(calls == 0, "invalid request or notification dispatched an action");
        Require(replies.Length == 23, "invalid requests or notifications produced the wrong number of replies");
        // The server presents results for the version it answered, not the one requested.
        Require(replies[0].Obj("result")?.Str("protocolVersion") == "2025-11-25" && negotiated == "2025-11-25",
            "unsupported protocol was echoed back or passed on as the negotiated version");
        Require(replies[1].Obj("error")?.Int("code") == -32700, "malformed JSON was not a parse error");
        Require(replies[2].Obj("error")?.Int("code") == -32600 && replies[3].Obj("error")?.Int("code") == -32600,
            "invalid envelopes were accepted");
        foreach (int id in new[] { 3, 4 })
            Require(replies.Single(r => r.Int("id") == id).Obj("error")?.Int("code") == -32602, "invalid params were accepted");
        for (int id = 5; id <= 11; id++)
            Require(replies.Single(r => r.Int("id") == id).Obj("result")?.Bool("isError") == true, $"invalid arguments for request {id} were accepted");
        Require(replies[^1].Obj("result") is { Count: 0 }, "server did not recover after invalid requests");
        Require(replies.Count(r => r.Obj("error")?.Int("code") == -32700) == 10, "ambiguous or invalid Unicode JSON was not rejected before dispatch");
        return "protocol negotiation, duplicate fields, invalid Unicode, envelopes, notifications and arguments validated before actions";
    }

    private const string ModernVersion = "2026-07-28", MetaPrefix = "io.modelcontextprotocol/";
    private const string ProtocolKey = MetaPrefix + "protocolVersion", CapabilitiesKey = MetaPrefix + "clientCapabilities",
        ClientKey = MetaPrefix + "clientInfo", LevelKey = MetaPrefix + "logLevel", ServerKey = MetaPrefix + "serverInfo";
    private static readonly string[] Protocols = ["2024-11-05", "2025-03-26", "2025-06-18", "2025-11-25", ModernVersion];

    private static JsonObject Meta() => new() { [ProtocolKey] = ModernVersion, [CapabilitiesKey] = new JsonObject() };
    private static JsonObject ErrorBody(int code, string message) => new() { ["code"] = code, ["message"] = message };
    private static JsonArray ExpectedVersions() => new(Protocols.Select(v => (JsonNode?)v).ToArray());
    private static JsonObject ExpectedServer(bool full = false)
    {
        var server = new JsonObject { ["name"] = "anode", ["version"] = typeof(McpChecks).Assembly.GetName().Version!.ToString(3) };
        if (full)
        {
            server["title"] = "Anode background Windows desktop";
            server["description"] = AgentGuide.Description;
            server["websiteUrl"] = Core.Util.Links.Repository;
        }
        return server;
    }

    private static void CheckComplete(string label, JsonObject? result, JsonObject expected, bool cacheable = false, bool discover = false)
    {
        Require(result?["resultType"]?.GetValue<string>() == "complete", $"{label}: resultType");
        var body = (JsonObject)expected.DeepClone();
        body["resultType"] = "complete";
        if (cacheable)
        {
            Require(JsonNode.DeepEquals(result!["ttlMs"], 0), $"{label}: ttlMs");
            Require(JsonNode.DeepEquals(result["cacheScope"], "private"), $"{label}: cacheScope");
            body["ttlMs"] = 0;
            body["cacheScope"] = "private";
        }
        if (body["_meta"] is null) body["_meta"] = new JsonObject();
        body["_meta"]![ServerKey] = ExpectedServer(discover);
        Require(JsonNode.DeepEquals(result, body), $"{label}: result body or serverInfo");
    }

    public static async Task<string> Protocol2026()
    {
        await EnvelopeFields();
        await ModernMethods();
        await ModernCancellation();
        return "stateless discovery, envelope fields, both wire formats, identity, queued calls and cancellation";
    }

    private static async Task EnvelopeFields()
    {
        using var input = new Input();
        using var output = new Output();
        int actions = 0, identities = 0;
        Task running = new McpSession((_, _, _) =>
        {
            actions++;
            return Task.FromResult(new JsonObject());
        }, (_, _) => identities++).RunAsync(input, output);
        const string malformed = "request _meta is missing or has malformed required fields: ";
        async Task Check(string label, string line, JsonObject? error = null, bool modern = false)
        {
            input.Send(line);
            var reply = await output.Next();
            if (error is not null)
            {
                JsonNode? id = error.Int("code") is -32600 or -32700 ? null : JsonValue.Create(1);
                var expected = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = error };
                Require(JsonNode.DeepEquals(expected, reply), $"{label}: expected {error.ToJsonString()}");
            }
            else if (modern) CheckComplete(label, reply.Obj("result"), new JsonObject());
            else Require(reply.ToJsonString() == """{"jsonrpc":"2.0","id":1,"result":{}}""", $"{label}: legacy ping bytes");
        }
        Task Ping(string label, JsonNode? meta, bool modern = false) => Check(label,
            Request(1, "ping", new JsonObject { ["_meta"] = meta }), modern: modern);
        Task Invalid(string label, JsonObject meta, params string[] fields)
        {
            var tool = Tool("seat_status", new JsonObject());
            tool["_meta"] = meta;
            return Check(label, Request(1, "tools/call", tool), ErrorBody(-32602, malformed + string.Join(", ", fields)));
        }
        try
        {
            foreach (string raw in new[] { "{}", "null", "[]", "false", """{"progressToken":{}}""", """{"extension":1}""" })
                await Ping($"unmarked _meta {raw}", JsonNode.Parse(raw));
            var missingVersion = Meta();
            missingVersion.Remove(ProtocolKey);
            await Invalid("missing protocolVersion", missingVersion, ProtocolKey);
            var missingCaps = Meta();
            missingCaps.Remove(CapabilitiesKey);
            await Invalid("missing clientCapabilities", missingCaps, CapabilitiesKey);
            foreach (string raw in new[] { "{}", """{"_meta":null}""", """{"_meta":42}""", """{"_meta":{"progressToken":0}}""" })
                await Check("discovery requires _meta", Request(1, "server/discover", JsonNode.Parse(raw)),
                    ErrorBody(-32602, malformed + ProtocolKey + ", " + CapabilitiesKey));
            foreach (var (key, values) in new (string, string[])[]
            {
                (ProtocolKey, ["null", "7", "{}"]),
                (CapabilitiesKey, ["null", "false", "[]", "\"\"", """{"experimental":null}""", """{"experimental":{"x":1}}""",
                    """{"extensions":[]}""", """{"extensions":{"x":null}}""", """{"roots":42}""", """{"roots":{"listChanged":0}}""",
                    """{"sampling":null}""", """{"sampling":{"context":[]}}""", """{"sampling":{"tools":false}}""",
                    """{"elicitation":[]}""", """{"elicitation":{"form":null}}""", """{"elicitation":{"form":{"applyDefaults":1}}}""",
                    """{"elicitation":{"url":null}}"""]),
                (ClientKey, ["null", "[]", "{}", "\"\"", """{"name":"a"}""", """{"version":"1"}""", """{"name":1,"version":"1"}""",
                    """{"name":"a","version":null}"""]),
                (LevelKey, ["null", "1", "\"\"", "\"INFO\""]),
                ("progressToken", ["null", "{}", "true", "1e9999"])
            })
                foreach (string raw in values)
                {
                    var meta = Meta();
                    meta[key] = JsonNode.Parse(raw);
                    await Invalid($"{key} = {raw}", meta, key);
                }
            foreach (string fields in new[] { """{"title":null}""", """{"websiteUrl":false}""", """{"description":1}""",
                """{"icons":{}}""", """{"icons":[null]}""", """{"icons":[{}]}""", """{"icons":[{"src":0}]}""",
                """{"icons":[{"src":"","mimeType":false}]}""", """{"icons":[{"src":"","sizes":{}}]}""",
                """{"icons":[{"src":"","sizes":[1]}]}""", """{"icons":[{"src":"","theme":"auto"}]}""" })
            {
                var client = JsonNode.Parse(fields)!.AsObject();
                client["name"] = "test";
                client["version"] = "1";
                var meta = Meta();
                meta[ClientKey] = client;
                await Invalid($"clientInfo {fields}", meta, ClientKey);
            }
            var allNull = new JsonObject { ["progressToken"] = null, [LevelKey] = null, [ClientKey] = null,
                [CapabilitiesKey] = null, [ProtocolKey] = null };
            await Invalid("malformed field order", allNull, ProtocolKey, CapabilitiesKey, ClientKey, LevelKey, "progressToken");
            foreach (string version in new[] { "", "2099-01-01", "quoted \"\\\n\0\u2028\U0001F680" })
            {
                allNull[ProtocolKey] = version;
                var error = ErrorBody(-32022, $"Unsupported protocol version: {version}");
                error["data"] = new JsonObject { ["supported"] = ExpectedVersions(), ["requested"] = version };
                await Check($"unsupported version '{version}'", Request(1, "unknown", new JsonObject { ["_meta"] = allNull.DeepClone() }), error);
            }
            foreach (string version in Protocols[..^1])
            {
                allNull[ProtocolKey] = version;
                await Ping($"older version {version}", allNull.DeepClone());
                await Check($"older discovery {version} validates", Request(1, "server/discover", new JsonObject { ["_meta"] = allNull.DeepClone() }),
                    ErrorBody(-32602, malformed + string.Join(", ", CapabilitiesKey, ClientKey, LevelKey, "progressToken")));
            }
            foreach (string line in new[] { "[]", "[{}]", "null", "1", Request(1, "ping").Replace("\"id\":1", "\"id\":[]") })
                await Check("invalid request", line, ErrorBody(-32600, "Invalid request"));
            await Check("params before discovery", Request(1, "server/discover", new JsonArray()), ErrorBody(-32602, "params must be an object"));
            foreach (string raw in new[] { """{"progressToken":1,"progressToken":2}""", """{"io.modelcontextprotocol/protocolVersion":"\uD800"}""" })
                await Check("parse before envelope", """{"jsonrpc":"2.0","id":1,"method":"server/discover","params":{"_meta":""" + raw + "}}",
                    ErrorBody(-32700, "Parse error"));
            Require(actions == 0 && identities == 0, "invalid or legacy envelopes dispatched or identified a client");

            var rich = Meta();
            rich[CapabilitiesKey] = JsonNode.Parse("""{"experimental":{"x":{}},"extensions":{"ui":{"mimeTypes":7}},"roots":{"listChanged":false},"sampling":{"context":{},"tools":{}},"elicitation":{"form":{"applyDefaults":true},"url":{}},"unknown":0}""");
            rich[ClientKey] = JsonNode.Parse("""{"name":"","version":"","title":"","websiteUrl":"","description":"","icons":[{"src":"","mimeType":"","theme":"light","sizes":[""]},{"src":"","theme":"dark"}]}""");
            foreach (string level in new[] { "debug", "info", "notice", "warning", "error", "critical", "alert", "emergency" })
            {
                rich[LevelKey] = level;
                await Ping($"valid logLevel {level}", rich.DeepClone(), modern: true);
            }
            foreach (string token in new[] { "\"\"", "\"abc\"", "-1.25e3", "0", "1.79e308" })
            {
                rich["progressToken"] = JsonNode.Parse(token);
                await Ping($"valid progressToken {token}", rich.DeepClone(), modern: true);
            }
        }
        finally { input.Complete(); await running; }
    }

    private static async Task ModernMethods()
    {
        using var input = new Input();
        using var output = new Output();
        var identities = new List<(string?, string)>();
        var shared = McpSession.TextResult("typed");
        shared["_meta"] = new JsonObject { ["extension"] = 42, [ServerKey] = new JsonObject { ["name"] = "handler" } };
        var original = (JsonObject)shared.DeepClone();
        int actions = 0;
        Task running = new McpSession((name, args, _) =>
        {
            if (name == "seat_type" && args.Str("text") == "throw") throw new InvalidOperationException("injected failure");
            Require(name == "seat_type" && JsonNode.DeepEquals(args, JsonNode.Parse("""{"text":"ok"}""")), "handler arguments include envelope data");
            actions++;
            return Task.FromResult(shared);
        }, (name, version) => identities.Add((name, version))).RunAsync(input, output);
        int id = 0;
        async Task<string> Send(string method, JsonObject parameters)
        {
            input.Send(Request(++id, method, parameters));
            return await output.NextLine();
        }
        static JsonObject Named(string name)
        {
            var meta = Meta();
            meta[ClientKey] = new JsonObject { ["name"] = name, ["version"] = "1" };
            return meta;
        }
        try
        {
            foreach (string method in new[] { "tools/call", "server/discover", "notifications/initialized" })
                foreach (var meta in new[] { Named("ignored"), new JsonObject { [ProtocolKey] = false } })
                {
                    var parameters = Tool("seat_status", new JsonObject());
                    parameters["_meta"] = meta;
                    input.Send(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters }.ToJsonString());
                }
            var caps = new JsonObject { ["tools"] = new JsonObject(), ["prompts"] = new JsonObject() };
            var discover = new JsonObject { ["supportedVersions"] = ExpectedVersions(), ["capabilities"] = caps.DeepClone(),
                ["instructions"] = AgentGuide.Instructions };
            (string, string, JsonObject, JsonObject, bool)[] cases =
            {
                ("ping", "ping", new(), new(), false),
                ("tools/list", "tools/list", new(), new() { ["tools"] = Tools.Definitions() }, false),
                ("prompts/list", "prompts/list", new(), new() { ["prompts"] = AgentGuide.Prompts() }, false),
                ("prompts/get", "prompts/get", new() { ["name"] = "desktop_test" }, AgentGuide.Prompt("desktop_test")!, false),
                ("guide", "tools/call", Tool("anode_guide", new JsonObject()), McpSession.TextResult(AgentGuide.Text), false),
                ("queued call", "tools/call", Tool("seat_type", new JsonObject { ["text"] = "ok" }), original, false),
                ("handler exception", "tools/call", Tool("seat_type", new JsonObject { ["text"] = "throw" }), McpSession.TextResult("injected failure", true), false),
                ("invalid arguments", "tools/call", Tool("seat_type", new JsonObject()), McpSession.TextResult("arguments.text is required.", true), false),
                ("unknown tool", "tools/call", Tool("unknown", new JsonObject()), ErrorBody(-32602, "Unknown tool 'unknown'."), true),
                ("unknown method", "unknown", new(), ErrorBody(-32601, "Method 'unknown' is not implemented."), true),
                ("unknown prompt", "prompts/get", new() { ["name"] = "unknown" },
                    ErrorBody(-32602, "Unknown prompt 'unknown'. Use desktop_test or desktop_guide."), true)
            };
            // Exercise the same legacy lines on a fresh connection and after the modern client.
            foreach (bool modern in new[] { false, true, false })
            {
                if (modern)
                {
                    foreach (string version in Protocols.Reverse())
                    {
                        var meta = Meta();
                        meta[ProtocolKey] = version;
                        var reply = JsonLine.Parse(await Send("server/discover", new JsonObject { ["_meta"] = meta }))!;
                        Require(reply.Int("id") == id && reply.Count == 3, "discovery response id or notification reply");
                        CheckComplete("discovery", reply.Obj("result"), discover, cacheable: true, discover: true);
                        Require(identities.SequenceEqual([(null, ModernVersion)]), "first unnamed client identity or repeated pair");
                    }
                }
                foreach (var (label, method, parameters, body, error) in cases)
                {
                    var args = (JsonObject)parameters.DeepClone();
                    if (modern) args["_meta"] = Named("first");
                    string line = await Send(method, args);
                    if (modern && !error)
                    {
                        var reply = JsonLine.Parse(line)!;
                        Require(reply.Int("id") == id && reply.Count == 3 && reply.Str("jsonrpc") == "2.0", $"{label}: response envelope");
                        CheckComplete(label, reply.Obj("result"), body, method is "tools/list" or "prompts/list");
                    }
                    else
                    {
                        var expected = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, [error ? "error" : "result"] = body.DeepClone() };
                        Require(line == JsonLine.Serialize(expected), $"{label}: legacy or protocol error bytes");
                    }
                }
            }
            Require(actions == 3 && shared.Parent is null && JsonNode.DeepEquals(shared, original), "handler-owned result changed or unexpected tool dispatched");
            var sameClient = Named("first");
            sameClient[ClientKey]!["version"] = "2";
            await Send("ping", new JsonObject { ["_meta"] = sameClient });
            await Send("ping", new JsonObject { ["_meta"] = Named("second") });
            var init = new JsonObject { ["protocolVersion"] = "2025-03-26", ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "legacy" }, ["_meta"] = new JsonObject { [ProtocolKey] = "bad" } };
            var initialized = JsonLine.Parse(await Send("initialize", init))!;
            Require(JsonNode.DeepEquals(initialized["result"], new JsonObject { ["protocolVersion"] = "2025-03-26",
                ["capabilities"] = caps, ["serverInfo"] = ExpectedServer(true), ["instructions"] = AgentGuide.Instructions }), "initialize after modern discovery");
            await Send("ping", new JsonObject { ["_meta"] = Named("second") });
            Require(identities.SequenceEqual([(null, ModernVersion), ("first", ModernVersion), ("second", ModernVersion),
                ("legacy", "2025-03-26"), ("second", ModernVersion)]), "changed client identity or initialize callback");
        }
        finally { input.Complete(); await running; }
        Require(output.Lines.Count == id, "notification produced an extra reply");
    }

    private static async Task ModernCancellation()
    {
        using var input = new Input();
        using var output = new Output();
        var started = Channel.CreateUnbounded<string>();
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        (string?, string)? identity = null;
        Task running = new McpSession(async (name, args, token) =>
        {
            Require(identity == ("worker", ModernVersion), "tool queued before identity callback");
            string text = args.Str("text") ?? name;
            started.Writer.TryWrite(text);
            if (name == "seat_stop") { await releaseStop.Task.WaitAsync(token); return McpSession.TextResult("stopped"); }
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { if (text == "silent") cancelled.TrySetResult(); }
            return new JsonObject();
        }, (name, version) => identity = (name, version)).RunAsync(input, output);
        var meta = Meta();
        meta[ClientKey] = new JsonObject { ["name"] = "worker", ["version"] = "1" };
        void Send(int id, string method, JsonObject parameters)
        {
            parameters["_meta"] = meta.DeepClone();
            input.Send(Request(id, method, parameters));
        }
        void Type(int id, string text) => Send(id, "tools/call", Tool("seat_type", new JsonObject { ["text"] = text }));
        async Task Started(string text) => Require(await started.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)) == text,
            $"{text}: tool dispatch order or identity");
        try
        {
            Type(1, "silent");
            await Started("silent");
            input.Send(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/cancelled",
                ["params"] = new JsonObject { ["requestId"] = 1, ["_meta"] = new JsonObject { [ProtocolKey] = null } } }.ToJsonString());
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Type(2, "active");
            await Started("active");
            Type(2, "duplicate");
            var duplicate = await output.Next();
            Require(duplicate.Int("id") == 2 && JsonNode.DeepEquals(duplicate["error"], ErrorBody(-32600, "Request id is already in progress")),
                "duplicate id in progress");
            Type(3, "queued");
            input.Send(Request(7, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "legacy queued" })));
            Send(4, "ping", new());
            var ping = await output.Next();
            Require(ping.Int("id") == 4, "ping waited behind 2026 call");
            CheckComplete("busy ping", ping.Obj("result"), new());
            Send(5, "tools/call", Tool("seat_stop", new JsonObject()));
            await Started("seat_stop");
            Type(6, "during stop");
            var waiting = new HashSet<int> { 2, 3, 6, 7 };
            while (waiting.Count > 0)
            {
                var reply = await output.Next();
                int id = reply.Int("id") ?? 0;
                Require(waiting.Remove(id), "unexpected cancellation reply");
                string message = id == 6 ? "The seat is stopping. Wait for seat_stop to finish before issuing another command."
                    : "Request cancelled by seat_stop. Actions already sent may have executed.";
                var expected = McpSession.TextResult(message, true);
                if (id == 7) Require(JsonNode.DeepEquals(reply["result"], expected), "legacy cancellation after a modern stop");
                else CheckComplete(id == 6 ? "call during stop" : "stop cancellation", reply.Obj("result"), expected);
            }
            releaseStop.TrySetResult();
            var stop = await output.Next();
            Require(stop.Int("id") == 5, "stop response id");
            CheckComplete("seat_stop", stop.Obj("result"), McpSession.TextResult("stopped"));
        }
        finally { releaseStop.TrySetResult(); input.Complete(); await running.WaitAsync(TimeSpan.FromSeconds(3)); }
        Require(!started.Reader.TryRead(out _) && output.Lines.Count == 7, "cancelled notification replied or cancelled tool ran");
    }

    public static async Task<string> StopAndCancellation()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int actions = 0;
        var session = new McpSession(async (name, _, cancel) =>
        {
            if (name == "seat_stop") return McpSession.TextResult("stopped");
            Interlocked.Increment(ref actions);
            started.TrySetResult();
            try { await Task.Delay(Timeout.Infinite, cancel); }
            finally { cancelled.TrySetResult(); }
            return McpSession.TextResult("finished");
        });
        using var input = new Input();
        using var output = new Output();
        Task running = session.RunAsync(input, output);
        try
        {
            input.Send(Request(1, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "first" })));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            input.Send(Request(2, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "queued" })));
            input.Send(Request(3, "ping"));
            Require((await output.Next()).Int("id") == 3, "ping waited behind an active tool");
            input.Send("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\",\"params\":{\"requestId\":2}}");
            input.Send(Request(4, "tools/call", Tool("seat_stop", new JsonObject())));
            JsonObject reply;
            do { reply = await output.Next(); } while (reply.Int("id") != 4);
            Require(reply.Obj("result")?.Bool("isError") != true, "stop failed while another command was active");
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally
        {
            input.Complete();
            await running.WaitAsync(TimeSpan.FromSeconds(3));
        }
        Require(actions == 1, "a queued command was executed after cancellation or stop");
        Require(output.Lines.All(line => JsonLine.Parse(line)?.Int("id") != 2), "cancelled request received a response");
        return "ping and Stop bypass busy tools; cancelled queued commands never execute";
    }

    public static async Task<string> Disconnect()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cancelled = false;
        var session = new McpSession(async (_, _, token) =>
        {
            started.TrySetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { cancelled = token.IsCancellationRequested; }
            return McpSession.TextResult("finished");
        });
        using var input = new Input();
        using var output = new Output();
        Task running = session.RunAsync(input, output);
        input.Send(Request(1, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "first" })));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        input.Complete();
        await running.WaitAsync(TimeSpan.FromSeconds(3));
        Require(cancelled && output.Lines.IsEmpty, "disconnect failed to cancel pending work silently");
        return "closing stdin cancels outstanding requests and exits promptly";
    }

    public static async Task<string> BusyDaemon()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string pipeName = $"anode-selftest-{Guid.NewGuid():N}";
        using var daemon = new JsonPipeServer(pipeName, async request =>
        {
            if (request.Str("op") == "lease") return JsonLine.Ok(new JsonObject { ["leaseToken"] = "busy-test-token" });
            if (request.Str("op") == "input.text")
            {
                entered.TrySetResult();
                await release.Task;
            }
            return JsonLine.Ok(new JsonObject { ["op"] = request.Str("op") });
        });
        daemon.Start();
        using var backend = Isolated(pipeName);
        await backend.CallAsync("seat_lease", new JsonObject { ["action"] = "acquire" }, CancellationToken.None);
        var session = new McpSession(backend.CallAsync);
        using var input = new Input();
        using var output = new Output();
        Task running = session.RunAsync(input, output);
        try
        {
            input.Send(Request(1, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "blocked" })));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            input.Send(Request(2, "tools/call", Tool("seat_stop", new JsonObject())));
            JsonObject reply;
            do { reply = await output.Next(); } while (reply.Int("id") != 2);
            Require(reply.Obj("result")?.Bool("isError") != true, "stop could not reach a busy daemon");
            Require(!release.Task.IsCompleted, "stop waited for the blocked daemon handler");
            var recovered = await backend.CallAsync("seat_show", new JsonObject(), CancellationToken.None);
            Require(recovered.Bool("isError") != true, "MCP did not reconnect after its previous request was cancelled: " + Text(recovered));
        }
        finally
        {
            release.TrySetResult();
            input.Complete();
            await running.WaitAsync(TimeSpan.FromSeconds(3));
        }
        return "Stop reaches a busy daemon on a separate pipe; subsequent tools reconnect";
    }

    /// <summary>
    /// A cancelled call closes the connection it shares with a call that already waits behind it. That one was never
    /// sent, so it goes out on a new connection, once; the cancelled one is never sent again.
    /// </summary>
    public static async Task<string> CancelledConnection()
    {
        var received = new ConcurrentQueue<string>();
        var entered = new SemaphoreSlim(0);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string pipeName = $"anode-selftest-{Guid.NewGuid():N}";
        using var daemon = new JsonPipeServer(pipeName, async request =>
        {
            string op = request.Str("op")!;
            received.Enqueue(op == "lease" ? "lease " + request.Str("action") : op);
            if (op == "input.text") { entered.Release(); await release.Task; }
            return JsonLine.Ok(op == "lease" ? new JsonObject { ["leaseToken"] = "cancelled-test-token" } : new JsonObject { ["op"] = op });
        });
        daemon.Start();
        using var backend = Isolated(pipeName);
        try
        {
            foreach (var (tool, arguments) in new[]
            {
                ("seat_show", new JsonObject()), ("seat_exec", new JsonObject { ["path"] = "tool.exe" }), ("seat_lease", new JsonObject { ["action"] = "acquire" })
            })
            {
                await backend.CallAsync("seat_lease", new JsonObject { ["action"] = "acquire" }, CancellationToken.None);
                await backend.CallAsync("seat_screenshot", new JsonObject(), CancellationToken.None);
                received.Clear();
                using var cancel = new CancellationTokenSource();
                var first = backend.CallAsync("seat_type", new JsonObject { ["text"] = "blocked" }, cancel.Token);
                Require(await entered.WaitAsync(TimeSpan.FromSeconds(30)), "the first call never reached the daemon");
                // The connection is up, so this call has picked it up and waits its turn by the time it returns a task.
                var second = backend.CallAsync(tool, arguments, CancellationToken.None);
                cancel.Cancel();
                try { await first; throw new InvalidOperationException("the first call ignored cancellation"); } catch (OperationCanceledException) { }
                var reply = await second.WaitAsync(TimeSpan.FromSeconds(30));
                Require(reply.Bool("isError") != true, $"{tool} failed because the call before it was cancelled: {Text(reply)}");
                Tools.TryResolve(tool, out string op, out _);
                Require(received.SequenceEqual(new[] { "input.text", op == "lease" ? "lease acquire" : op }), $"{tool} after a cancelled call sent {string.Join(", ", received)}");
            }
        }
        finally { release.TrySetResult(); }
        return "calls that waited behind a cancelled one go out once on a new connection; the cancelled one is not repeated";
    }

    public static async Task<string> OrderedCommands()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var seen = new ConcurrentQueue<string>();
        var session = new McpSession(async (_, args, token) =>
        {
            string text = args.Str("text")!;
            seen.Enqueue(text);
            if (text == "first") { entered.TrySetResult(); await release.Task.WaitAsync(token); }
            return McpSession.TextResult(text);
        });
        using var input = new Input();
        using var output = new Output();
        Task running = session.RunAsync(input, output);
        try
        {
            input.Send(Request(1, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "first" })));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            input.Send(Request(2, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "second" })));
            input.Send(Request(3, "tools/call", Tool("seat_type", new JsonObject { ["text"] = "third" })));
            input.Send(Request(4, "ping"));
            Require((await output.Next()).Int("id") == 4 && seen.Count == 1, "normal tools ran concurrently");
            release.TrySetResult();
            for (int id = 1; id <= 3; id++) Require((await output.Next()).Int("id") == id, "tool results lost their order");
        }
        finally
        {
            release.TrySetResult();
            input.Complete();
            await running.WaitAsync(TimeSpan.FromSeconds(3));
        }
        Require(seen.SequenceEqual(new[] { "first", "second", "third" }), "input commands executed out of order");
        return "normal tools preserve arrival order while protocol messages stay responsive";
    }

    private sealed class Input : TextReader
    {
        private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();
        public void Send(string line) => _lines.Writer.TryWrite(line);
        public void Complete() => _lines.Writer.TryComplete();
        public override async Task<string?> ReadLineAsync()
        {
            try { return await _lines.Reader.ReadAsync(); }
            catch (ChannelClosedException) { return null; }
        }
    }

    private sealed class Output : StringWriter
    {
        private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();
        public ConcurrentQueue<string> Lines { get; } = new();
        public override Task WriteLineAsync(string? value)
        {
            Lines.Enqueue(value!);
            _lines.Writer.TryWrite(value!);
            return Task.CompletedTask;
        }
        public Task<string> NextLine() => _lines.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        public async Task<JsonObject> Next() => JsonLine.Parse(await NextLine())!;
    }
}
