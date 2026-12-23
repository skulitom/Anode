using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Anode.Core.Agents;
using Anode.Core.Bridge;
using Anode.Core.Session;
using Anode.Core.Util;

namespace Anode.Cli;

/// <summary>
/// Command-line routing and wording, tested without a desktop. Nothing here connects to
/// a real daemon or elevates. Subprocesses run only `anode mcp --help` with its input closed
/// and `type hi` on a unique, unserved channel. Command checks replace the connection boundary.
/// </summary>
internal static class CliChecks
{
    // Every public name the dispatcher in Cli.Run accepts, except the help spellings.
    private static readonly string[] Dispatched =
    {
        "version", "--version", "-v", "doctor", "configure", "guide", "rendering", "selftest", "self-test", "setup", "up",
        "start", "status", "lease", "kill", "stop", "quit", "show", "hide", "control", "run", "steam", "shot", "screenshot",
        "click", "move", "scroll", "key", "type", "ps", "gamepad", "pad", "windows", "inspect", "window", "element",
        "capabilities", "exec", "job", "jobs", "wait", "audio", "display", "browser", "android", "mcp"
    };

    private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }

    public static string HelpRouting()
    {
        (string Command, string[] Arguments, bool Help)[] cases =
        {
            ("kill", new[] { "--help" }, true), ("stop", new[] { "-h" }, true), ("quit", new[] { "/?" }, true),
            ("setup", new[] { "--fps", "60", "--help" }, true), ("start", new[] { "--hidden", "-H" }, true),
            ("selftest", new[] { "--HELP" }, true), ("show", new[] { "-?" }, true), ("mcp", new[] { "--help" }, true),
            ("control", new[] { "take", "--help" }, true), ("click", new[] { "10", "20", "--help" }, true),
            ("run", new[] { "--help" }, true), ("run", new[] { "notepad", "--help" }, false),
            ("type", new[] { "-h" }, true), ("type", new[] { "hello", "--help" }, false), ("key", new[] { "/?" }, true),
            ("exec", new[] { "--", "x", "--help" }, false), ("exec", new[] { "--cwd", @"C:\x", "--help" }, true),
            ("exec", new[] { "--env", "--help", "--", "x" }, false),
            ("element", new[] { "s", "e", "set_value", "--value", "--help" }, false),
            ("windows", new[] { "--query", "-h" }, false), ("wait", new[] { "w", "--name", "--help" }, false),
            ("wait", new[] { "w", "--text", "/?" }, false), ("status", Array.Empty<string>(), false), ("mcp", Array.Empty<string>(), false),
            ("configure", new[] { "--help" }, true), ("configure", new[] { "codex", "-h" }, true), ("version", new[] { "--help" }, true)
        };
        foreach (var (command, rest, help) in cases)
            Require(Cli.AsksHelp(command, rest) == help,
                $"'{command} {string.Join(' ', rest)}' {(help ? "did not ask" : "asked")} for help");
        return $"{cases.Length} command lines; help never runs the command, and free text stays data";
    }

    /// <summary>
    /// MCP stdout carries only protocol messages, so `mcp --help` must answer on stderr. Input is
    /// closed at once: a regression that started the server would read end of input and exit.
    /// </summary>
    public static string McpHelp()
    {
        var info = new ProcessStartInfo(Env.ExecutablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.ArgumentList.Add("mcp");
        info.ArgumentList.Add("--help");
        using var process = Process.Start(info) ?? throw new InvalidOperationException("could not start `anode mcp --help`");
        try
        {
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            process.StandardInput.Close();
            Require(process.WaitForExit(15_000), "mcp --help did not exit");
            Require(process.ExitCode == 0 && stdout.Result.Length == 0, $"mcp --help exited {process.ExitCode} or wrote to stdout");
            Require(stderr.Result.Contains("anode mcp", StringComparison.Ordinal), "mcp --help printed no help on stderr");
            return "help on stderr, nothing on stdout, exit 0";
        }
        finally
        {
            if (!process.HasExited) { process.Kill(); process.WaitForExit(); }
        }
    }

    public static string AgentBeforeConnect()
    {
        // Exercise the actual command routes with a disconnected stand-in, including branches and aliases.
        // No request is sent, even with credentials; audio listen reserves and removes only this temp file.
        string recording = Path.Combine(Path.GetTempPath(), $"anode-cli-{Guid.NewGuid():N}.wav");
        string[][] leased =
        {
            new[] { "click" }, new[] { "click", "10", "20" }, new[] { "move", "1", "2" },
            new[] { "scroll" }, new[] { "key", "ctrl+c" }, new[] { "type", "hi" },
            new[] { "run", "notepad" }, new[] { "shot" }, new[] { "screenshot", "out.png" },
            new[] { "ps", "kill", "42" }, new[] { "ps", "kill", "notepad" }, new[] { "steam", "220" },
            new[] { "gamepad", "attach" }, new[] { "gamepad", "detach" }, new[] { "gamepad", "reset" },
            new[] { "gamepad", "tap", "a" }, new[] { "gamepad", "stick", "left", "0.5", "0" },
            new[] { "gamepad", "hold", "a" }, new[] { "pad", "release", "a" },
            new[] { "windows" }, new[] { "inspect", "w_1" }, new[] { "window", "w_1", "focus" },
            new[] { "element", "s_1", "e_1", "invoke" }, new[] { "wait", "w_1", "--name", "Ready" },
            new[] { "exec", "--cwd", Path.GetTempPath(), "--", "cmd.exe", "/c", "echo hi" },
            new[] { "display", "1920x1080" }, new[] { "display", "--scale", "125" }, new[] { "display", "reset" },
            new[] { "display", "1920x1080", "--shot", "out.png" }, new[] { "browser" },
            new[] { "browser", "https://example.com", "--edge" }, new[] { "android", "start", "Pixel_9_Pro" },
            new[] { "android", "stop", "emulator-5554" }, new[] { "android", "shot", "emulator-5554" },
            new[] { "android", "screenshot", "emulator-5554" },
            new[] { "android", "adb", "emulator-5554", "--", "shell", "echo", "hi" }, new[] { "android", "studio" },
            new[] { "audio", "listen", recording }, new[] { "audio", "play", recording }, new[] { "audio", "stop" }
        };
        string[][] identityOnly = { new[] { "job", "j_1" }, new[] { "job", "j_1", "--cancel" }, new[] { "jobs" } };
        string[][] unowned =
        {
            new[] { "status", "--json" }, new[] { "show" }, new[] { "hide" }, new[] { "kill" }, new[] { "stop" }, new[] { "quit" },
            new[] { "control" }, new[] { "control", "take" }, new[] { "control", "give" },
            new[] { "ps" }, new[] { "ps", "--all" }, new[] { "steam" }, new[] { "steam", "status" },
            new[] { "gamepad" }, new[] { "pad", "state" }, new[] { "display" }, new[] { "display", "--json" },
            new[] { "android" }, new[] { "android", "status" }, new[] { "audio" }, new[] { "audio", "status" },
            new[] { "capabilities" }, new[] { "capabilities", "--no-capture" }
        };
        // Doctor's help path is local too; don't add machine prerequisite probes to this routing check.
        string[][] local = { new[] { "doctor", "--help" }, new[] { "version" }, new[] { "help" }, new[] { "type", "--help" } };
        var failures = new List<string>();
        int checkedLines = 0;
        foreach (var (agent, token) in new (string?, string?)[] { (null, null), ("test-agent", null), ("test-agent", "test-token"), (null, "test-token") })
        {
            string? Expected(string op) => AgentAccess.Validate(AgentAccess.Attach(new JsonObject { ["op"] = op }, agent, token));
            void Check(string[] line, string? expected, bool connects = true)
            {
                var (code, connected, error) = Cli.CheckWithoutDaemon(line, agent, token);
                bool ok = expected is null ? code != 2 && connected == connects
                    : code == 2 && !connected && error.Contains(expected, StringComparison.Ordinal) && !error.Contains("Anode is not running", StringComparison.Ordinal);
                if (!ok) failures.Add($"'{string.Join(' ', line)}' ({agent ?? "no id"}, {token ?? "no token"}): exit {code}, connected={connected}, {error.Trim()}");
                checkedLines++;
            }
            foreach (var line in leased) Check(line, Expected("input.text"));
            foreach (var line in identityOnly) Check(line, Expected("exec.read"));
            foreach (var line in unowned) Check(line, null);
            foreach (var line in local) Check(line, null, connects: false);
        }
        // Prefix flags also supply the credentials before connecting.
        var prefix = Cli.CheckWithoutDaemon(new[] { "--agent", "flag-agent", "--lease", "flag-token", "type", "hi" }, null, null);
        Require(prefix.Code == 1 && prefix.Connected, "prefix credentials were not attached before connecting");
        Require(!File.Exists(recording), "audio routing check left its reserved file behind");
        Require(failures.Count == 0, $"{failures.Count}/{checkedLines} routing cases failed: " + string.Join("; ", failures.Take(6)));
        return $"{checkedLines} command/credential cases plus prefix flags; no daemon reached or started";
    }

    public static string MissingAgentProcess()
    {
        // SetChannel only chooses names. This command neither resolves a state directory nor logs,
        // including on the old NotRunning path, so a unique 32-character channel leaves no files.
        string channel = "cli-" + Guid.NewGuid().ToString("N")[..28];
        var info = new ProcessStartInfo(Env.ExecutablePath)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string argument in new[] { "--channel", channel, "type", "hi" }) info.ArgumentList.Add(argument);
        foreach (string variable in new[] { "ANODE_AGENT_ID", "ANODE_LEASE_TOKEN", "ANODE_AGENT_NAME" }) info.Environment.Remove(variable);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("could not start private-channel type check");
        try
        {
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            process.StandardInput.Close();
            Require(process.WaitForExit(5000), "private-channel type did not exit");
            string output = stdout.GetAwaiter().GetResult(), error = stderr.GetAwaiter().GetResult();
            Require(process.ExitCode == 2 && error.Contains("An agentId is required.", StringComparison.Ordinal)
                && !error.Contains("Anode is not running", StringComparison.Ordinal) && output.Length == 0,
                $"private-channel type: exit {process.ExitCode}, stdout '{output.Trim()}', stderr '{error.Trim()}'");
            Require(!Directory.Exists(Path.Combine(Env.LocalAppData, "Anode-" + channel)), "private-channel type created a state directory");
            return "unserved private channel: agent-id message on stderr, no NotRunning, exit 2";
        }
        finally
        {
            if (!process.HasExited) { process.Kill(); process.WaitForExit(); }
        }
    }

    public static string Arguments()
    {
        string[][] accepted =
        {
            new[] { "setup" }, new[] { "setup", "--fps", "60", "--gpu" }, new[] { "setup", "--fps=60" }, new[] { "setup", "--undo" },
            new[] { "start", "--hidden", "--width", "1920", "--height", "1080", "--audio" },
            new[] { "up", "--state-dir", @"C:\Anode logs", "--hidden", "--state-dir", @"C:\x" }, new[] { "start", "-hidden" },
            new[] { "selftest", "--quick" }, new[] { "self-test", "--no-gamepad", "--no-scheduler" }, new[] { "kill" }, new[] { "stop" },
            new[] { "control" }, new[] { "control", "take" }, new[] { "doctor", "--json" }, new[] { "status", "--json" },
            new[] { "rendering", "--restore" }, new[] { "version" }, new[] { "click" }, new[] { "click", "10", "20", "--double", "--right" },
            new[] { "click", "-5", "10" }, new[] { "move", "1", "2" }, new[] { "scroll" }, new[] { "scroll", "-3" },
            new[] { "key", "ctrl+shift+esc" }, new[] { "type", "--literal", "text" }, new[] { "run", "notepad", "--anything" },
            new[] { "ps" }, new[] { "ps", "--all" }, new[] { "ps", "kill", "notepad" }, new[] { "steam" }, new[] { "steam", "status" },
            new[] { "steam", "--force", "220" }, new[] { "steam", "220", "--exe", @"bin\hl2.exe" },
            new[] { "steam", @"--exe=C:\Games\x.exe", "220" }, new[] { "gamepad" }, new[] { "pad", "attach", "--slot", "1" },
            new[] { "gamepad", "stick", "left", "0.5", "-0.25" }, new[] { "gamepad", "tap", "a", "--ms", "80" },
            new[] { "gamepad", "tap", "lt" }, new[] { "gamepad", "hold", "dpadup" }, new[] { "pad", "release", "A", "--slot", "2" },
            new[] { "type", new string('a', 3000) }, new[] { "type", "--per-char-ms", "30", "hi" }, new[] { "type", "--perCharMs=0", new string('a', 3002) },
            new[] { "windows", "--query", "--help", "--json" }, new[] { "inspect", "--json", "w_1", "--max-depth", "20", "--offscreen" },
            new[] { "window", "w_1", "move", "--x", "-10", "--y=0", "--width", "800", "--height", "600" },
            new[] { "element", "s", "e", "set_value", "--value", "--help" }, new[] { "shot", "out.png", "--width", "1000", "--jpeg" },
            new[] { "display" }, new[] { "display", "--json" }, new[] { "display", "1920x1080" }, new[] { "display", "reset", "--json" },
            new[] { "display", "1080X1920", "--scale", "150", "--shot", "out.png" }, new[] { "display", "--scale=125" },
            new[] { "display", "reset", "--shot", "back.png" }, new[] { "display", "640x480" }, new[] { "display", "8192x8192", "--scale", "500" },
            new[] { "browser" }, new[] { "browser", "https://play.google.com/console" }, new[] { "browser", "--edge", "--json" },
            new[] { "browser", "--sign-in" }, new[] { "browser", "--sign-in", "https://play.google.com/console", "https://apps.admob.com", "--edge" },
            new[] { "browser", "--sign-in" }.Concat(Enumerable.Repeat("https://example.com", 8)).ToArray(),
            new[] { "android" }, new[] { "android", "status", "--json" }, new[] { "android", "start", "Pixel_9_Pro" },
            new[] { "android", "start", "Pixel_9_Pro", "--gpu", "software", "--writable", "--cold", "--audio", "--wait", "0", "--json" },
            new[] { "android", "stop", "emulator-5554" }, new[] { "android", "shot", "emulator-5554", "out.png", "--width", "540", "--jpeg" },
            new[] { "android", "screenshot", "emulator-5554" }, new[] { "android", "adb", "emulator-5554", "--", "shell", "input", "tap", "1", "2" },
            new[] { "android", "adb", "emulator-5554", "--timeout", "150", "--", "install", "-r", "app.apk" }, new[] { "android", "studio" },
            new[] { "exec", "--whatever" }, new[] { "nosuch", "--anything" }
        };
        foreach (var line in accepted)
        {
            try { Cli.CheckArguments(line[0], line[1..]); }
            catch (UsageException ex) { throw new InvalidOperationException($"'{string.Join(' ', line)}' was rejected: {ex.Message}"); }
        }

        string[][] rejected =
        {
            new[] { "setup", "--dry-run" }, new[] { "setup", "undo" }, new[] { "setup", "--fps", "30" }, new[] { "setup", "--state-dir", @"C:\x" },
            new[] { "start", "--headless" }, new[] { "start", "--width", "wide" }, new[] { "start", "--hidden=yes" },
            new[] { "start", "-width", "5" }, new[] { "up", "--state-dir" }, new[] { "start", "--sign-in", "--hidden" },
            new[] { "selftest", "--full" }, new[] { "kill", "now" }, new[] { "stop", "--force" }, new[] { "quit", "-y" },
            new[] { "show", "viewer" }, new[] { "hide", "--all" }, new[] { "control", "maybe" }, new[] { "control", "take", "give" },
            new[] { "click", "500", "--double" }, new[] { "click", "1", "2", "3" }, new[] { "click", "a", "b" },
            new[] { "click", "1", "2", "--right", "--middle" }, new[] { "click", "1", "2", "--doubel" }, new[] { "move", "1" },
            new[] { "move", "1", "y" }, new[] { "scroll", "down" }, new[] { "scroll", "3x" }, new[] { "scroll", "1", "2" },
            new[] { "key" }, new[] { "key", "ctrl", "+", "c" }, new[] { "type" }, new[] { "run" }, new[] { "ps", "kill" },
            new[] { "ps", "list" }, new[] { "ps", "kill", "0" }, new[] { "steam", "abc" }, new[] { "steam", "status", "--force" }, new[] { "gamepad", "bogus" },
            new[] { "steam", "status", "--exe", "x.exe" }, new[] { "steam", "220", "--exe" },
            new[] { "gamepad", "stick", "left", "x", "0" }, new[] { "gamepad", "stick", "up", "0", "0" }, new[] { "gamepad", "stick", "left", "2", "0" },
            new[] { "gamepad", "tap" }, new[] { "gamepad", "attach", "--slot", "9" }, new[] { "gamepad", "attach", "--ms", "80" },
            // B-046: refused from the arguments, so a stopped Anode can't hide these behind "Anode is not running".
            new[] { "type", new string('a', 3002) }, new[] { "type", "--per-char-ms", "30" }, new[] { "type", "--per-char-ms", "slow", "hi" },
            new[] { "type", "--per-char-ms" }, new[] { "type", "--per-char-ms", "-1", "hi" }, new[] { "type", "--per-char-ms", "1001", "hi" },
            new[] { "type", "--per-char-ms=30", new string('a', 1502) }, new[] { "steam", "220", "--exe=" }, new[] { "steam", "220", "--exe", new string('x', 1025) },
            new[] { "gamepad", "tap", "jump" }, new[] { "gamepad", "hold", "lt" }, new[] { "pad", "release", "jump" },
            new[] { "gamepad", "tap", "a", "--ms", "70000" },
            new[] { "inspect", "w", "--max-depth" }, new[] { "inspect", "w", "extra" }, new[] { "windows", "--pid", "abc" },
            new[] { "doctor", "--verbose" }, new[] { "status", "--jsn" }, new[] { "version", "--json" }, new[] { "shot", "a.png", "b.png" },
            new[] { "display", "1921x1080" }, new[] { "display", "1920" }, new[] { "display", "600x400" }, new[] { "display", "wide" },
            new[] { "display", "reset", "--scale", "150" }, new[] { "display", "--scale", "130" }, new[] { "display", "1920x1080", "extra" },
            new[] { "display", "--shot", "a.png" }, new[] { "display", "1920x1080", "--scale", "big" }, new[] { "display", "8194x1080" },
            new[] { "display", "-1920x1080" }, new[] { "browser", "file:///C:/x" }, new[] { "browser", "a", "b" }, new[] { "browser", "--firefox" },
            new[] { "browser", "https://play.google.com/console", "https://apps.admob.com" },
            new[] { "browser", "--sign-in", "https://play.google.com/console", "apps.admob.com" },
            new[] { "browser", "--sign-in" }.Concat(Enumerable.Repeat("https://example.com", 9)).ToArray(),
            new[] { "browser", "--sign-in" }.Concat(Enumerable.Repeat("https://example.com/" + new string('a', 4000), 8)).ToArray(),
            new[] { "android", "boot" }, new[] { "android", "start" }, new[] { "android", "start", "bad name" }, new[] { "android", "start", "A", "--gpu", "vulkan" },
            new[] { "android", "stop", "R58M12345" }, new[] { "android", "adb", "emulator-5554" }, new[] { "android", "adb", "emulator-5554", "--", "kill-server" },
            new[] { "android", "adb", "emulator-5554", "--", "-e", "shell" }, new[] { "android", "stop", "emulator-5554", "--", "x" },
            new[] { "android", "start", "A", "--wait", "200" }, new[] { "android", "status", "extra" }, new[] { "android", "studio", "C:\\no\\such\\project" }
        };
        foreach (var line in rejected)
        {
            bool refused = false;
            try { Cli.CheckArguments(line[0], line[1..]); }
            catch (UsageException) { refused = true; }
            Require(refused, $"'{string.Join(' ', line)}' was accepted");
        }

        // scripts/test-install.ps1 expects an unknown client to fail before any registration.
        Require(Cli.ConfigureArguments(Array.Empty<string>()) == ("auto", false)
            && Cli.ConfigureArguments(new[] { "codex", "--no-skill" }) == ("codex", true), "configure lost its client or skill choice");
        foreach (var line in new[] { new[] { "invalid-client" }, new[] { "codex", "claude" }, new[] { "--no-skill", "--no-skill" } })
        {
            bool refused = false;
            try { Cli.ConfigureArguments(line); }
            catch (UsageException) { refused = true; }
            Require(refused, $"'configure {string.Join(' ', line)}' was accepted");
        }

        string? modulePath = Environment.GetEnvironmentVariable("PSModulePath");
        try
        {
            Environment.SetEnvironmentVariable("PSModulePath", @"C:\Program Files\PowerShell\7\Modules");
            foreach (bool noSkill in new[] { false, true })
            {
                var start = Cli.ConnectorStart(@"C:\Anode\connect-agents.ps1", "claude", noSkill, @"C:\Anode\anode.exe");
                Require(!start.Environment.ContainsKey("PSModulePath"), "connector inherited PowerShell 7's module path");
                Require(start.Environment.TryGetValue("PATH", out string? path) && path == Environment.GetEnvironmentVariable("PATH"),
                    "connector lost the inherited PATH");
                Require(start.FileName.EndsWith(@"WindowsPowerShell\v1.0\powershell.exe", StringComparison.OrdinalIgnoreCase),
                    "connector no longer starts Windows PowerShell 5.1");
                Require(start.ArgumentList.Contains("-NoSkill") == noSkill, "connector lost its skill choice");
            }
        }
        finally { Environment.SetEnvironmentVariable("PSModulePath", modulePath); }

        Require(Cli.CliError("arguments.waitMs must be at most 10000.") == "--wait must be at most 10000."
            && Cli.CliError("arguments.windowId is required.") == "<windowId> is required."
            && Cli.CliError("arguments.cancelJobs is only allowed for release.") == "--cancel-jobs is only allowed for release."
            && Cli.CliError("arguments.waitSeconds is only allowed for acquire.") == "--wait is only allowed for acquire."
            && Cli.CliError("arguments.durationMs must be at least 100.") == "--ms must be at least 100."
            && Cli.CliError("arguments.timeoutSeconds must be at most 150.") == "--timeout must be at most 150."
            && Cli.CliError("arguments.maxWidth must be at least 1.") == "--width must be at least 1."
            && Cli.CliError("Provide both x and y.") == "Provide both x and y.", "tool validation kept MCP argument names");
        // shot and the android commands build and validate their request here, so these refusals come from the tool's
        // own bounds, before any daemon is reached.
        foreach (var (line, flag) in new[]
        {
            (new[] { "shot", "out.png", "--width", "0" }, "--width"),
            (new[] { "android", "adb", "emulator-5554", "--timeout", "200", "--", "shell", "input", "tap", "1", "2" }, "--timeout"),
            (new[] { "android", "shot", "emulator-5554", "--width", "0" }, "--width"),
            (new[] { "android", "start", "Pixel_9_Pro", "--wait", "200" }, "--wait"),
            (new[] { "gamepad", "tap", "a", "--ms", "70000" }, "--ms"),
            (new[] { "steam", "220", "--exe=" }, "--exe")
        })
        {
            string? message = null;
            try { Cli.CheckArguments(line[0], line[1..]); }
            catch (UsageException ex) { message = ex.Message; }
            Require(message is not null && message.StartsWith(flag + " ", StringComparison.Ordinal) && !message.Contains("arguments.")
                && !message.Contains("Seconds") && !message.Contains("maxWidth"),
                $"'{string.Join(' ', line)}' named a flag the CLI doesn't have: {message ?? "accepted"}");
        }
        // A refused type names the CLI's own option or its default pace, not the MCP argument.
        static string? Typing(params string[] args)
        {
            try { Cli.CheckArguments("type", args); return null; }
            catch (UsageException ex) { return ex.Message; }
        }
        foreach (var (typing, says) in new[]
        {
            (Typing(new string('a', 3002)), "3001 characters at the CLI's default pace, 15 ("),
            (Typing("--perCharMs", "30", new string('a', 1502)), "1501 characters at --per-char-ms 30 "),
            (Typing("--per-char-ms", "1001", "hi"), "--per-char-ms must be at most 1000"),
            (Typing("--per-char-ms", "hi"), "--per-char-ms needs a whole number")
        })
            Require(typing?.Contains(says, StringComparison.Ordinal) == true && !typing.Contains("perCharMs"), $"a refused type didn't say '{says}': {typing ?? "accepted"}");
        // Only a pace in first place is an option; every other word is typed as it is.
        foreach (var (line, text, pace) in new (string[], string, int?)[]
        {
            (new[] { "--per-char-ms", "30", "hello", "--per-char-ms", "5" }, "hello --per-char-ms 5", 30), (new[] { "--PerCharMs=0", "hi" }, "hi", 0),
            (new[] { "hello", "--per-char-ms", "30" }, "hello --per-char-ms 30", null), (new[] { "--per-char-ms 30" }, "--per-char-ms 30", null),
            (new[] { "--literal", "text" }, "--literal text", null), (new[] { "--", "hi" }, "-- hi", null)
        })
        {
            var request = Cli.TypeRequest(line);
            Require(request.Str("text") == text && request.Int("perCharMs") == pace, $"'type {string.Join(' ', line)}' would send {request.ToJsonString()}");
        }
        // A request that skipped those checks is still refused before sending, in the CLI's words; no pipe is touched.
        var tap = new JsonObject { ["agentId"] = "test-agent", ["leaseToken"] = "test-token", ["button"] = "a", ["ms"] = 70000 };
        string? tapError = Cli.RequestAsync(null!, "gamepad.tap", tap).GetAwaiter().GetResult().Str("error");
        Require(tapError?.StartsWith("--ms ", StringComparison.Ordinal) == true, "a refused gamepad tap named an MCP argument: " + tapError);
        return $"{accepted.Length} accepted and {rejected.Length} rejected before any side effect";
    }

    /// <summary>
    /// anode.com's marker: anode.exe writes to its parent's console when anode.com started it with no
    /// handles, uses pipes and files as they are, and clears the marker so nothing it starts inherits it.
    /// </summary>
    public static string ConsoleLauncher()
    {
        // (output redirected, error redirected, output handle, error handle, started by anode.com) -> attach?
        (bool Out, bool Err, bool OutHandle, bool ErrHandle, bool Launcher, bool Attach)[] cases =
        {
            (true, true, false, false, true, true),    // a real console through anode.com: no handles, the launcher waits
            (true, true, false, false, false, false),  // a real console, anode.exe typed directly: the prompt is already back
            (true, true, true, true, true, false),     // `$o = anode --version 2>&1` through anode.com: pipes only
            (true, true, false, true, true, true),     // `anode --version 2>NUL` through anode.com: output to the console
            (true, true, true, false, true, true),     // `anode help x 1>NUL` through anode.com: errors to the console
            (true, true, true, true, false, false),    // piped or redirected anode.exe, as today
            (true, true, false, true, false, false),   // anode.exe typed directly with 2>NUL, as today
            (false, false, true, true, false, true),   // console handles that .NET sees, as today
            (false, true, true, true, true, true), (true, false, true, true, false, true)
        };
        foreach (var c in cases)
            Require(ConsoleBridge.ShouldAttach(c.Out, c.Err, c.OutHandle, c.ErrHandle, c.Launcher) == c.Attach,
                $"console attach for out={c.Out} err={c.Err} handles={c.OutHandle}/{c.ErrHandle} launcher={c.Launcher} should be {c.Attach}");
        string? before = Environment.GetEnvironmentVariable(ConsoleBridge.LauncherVariable);
        try
        {
            Environment.SetEnvironmentVariable(ConsoleBridge.LauncherVariable, "1");
            ConsoleBridge.TakeLauncherMarker();
            Require(Environment.GetEnvironmentVariable(ConsoleBridge.LauncherVariable) is null, "anode.com's marker would pass to the daemon and jobs");
        }
        finally { Environment.SetEnvironmentVariable(ConsoleBridge.LauncherVariable, before); }
        return "through anode.com a stream without a handle goes to its console, one with a handle stays redirected; anode.exe alone as before; the marker is cleared before any role starts";
    }

    public static string HelpText()
    {
        string full = Cli.FullHelp();
        Require(full.StartsWith("anode - a background Windows desktop for AI agents\n", StringComparison.Ordinal), "help lost its header");
        // Wrapping may break a phrase across lines.
        string flat = Regex.Replace(full, @"\s+", " ");
        foreach (string text in new[] { "not a security sandbox", "anode start --hidden", "anode doctor", "anode configure",
            "report seat capture and known input blockers", "anode selftest --quick", "ignores leases", "anode help <command>",
            "Agents: anode guide", "| Out-Host", "Exit codes:", "1223", "seat_drag is MCP-only", "seat_observe = inspect",
            "ANODE_CHANNEL", "one seat per PC at a time",
            Links.Readme, Links.Troubleshooting, @"C:\project " })
            Require(flat.Contains(text, StringComparison.Ordinal), $"full help lacks '{text.Trim()}'");
        Require(full.Contains("\n  Start here\n", StringComparison.Ordinal) && full.Contains("\n  Diagnose\n", StringComparison.Ordinal),
            "full help lacks its Start here or Diagnose group");
        Require(!full.Contains(@"C:\\", StringComparison.Ordinal), "full help prints a doubled backslash");
        Require(!full.Contains('\t') && full.Split('\n').All(line => line.Length <= 100), "a help line is wider than 100 columns");
        Require(full.IndexOf("anode doctor", StringComparison.Ordinal) < full.IndexOf("  Diagnose", StringComparison.Ordinal)
            && full.IndexOf("anode start --hidden", StringComparison.Ordinal) < full.IndexOf("  Diagnose", StringComparison.Ordinal),
            "Start here does not come first");

        foreach (string command in Dispatched)
        {
            Require(Cli.TopicHelp(command) is { Length: > 0 } topic && topic.Split('\n').All(line => line.Length <= 100), $"'{command}' has no help");
            Require(Cli.Usage(command) is { } usage && usage.StartsWith("usage: anode ", StringComparison.Ordinal), $"'{command}' has no usage");
            string name = command.TrimStart('-');
            Require(name.Length == 1 || full.Contains(name, StringComparison.Ordinal), $"full help never mentions '{command}'");
        }
        Require(Cli.TopicHelp("nosuch") is null && Cli.Usage("nosuch") is null, "an unknown topic had help");
        Require(Cli.TopicHelp("start")!.Contains("--no-background-rendering", StringComparison.Ordinal), "start help lacks its options");
        foreach (string option in "hidden width height scale no-scaling audio clipboard winkeys control sign-in no-background-rendering state-dir keep".Split(' '))
            Require(Cli.TopicHelp("up")!.Contains("--" + option, StringComparison.Ordinal), $"up help lacks --{option}");
        Require(Regex.IsMatch(Cli.VersionLine(), @"^anode \d+\.\d+\.\d+$"), "version is not one 'anode x.y.z' line");

        (string Name, string? Expected)[] suggestions =
        {
            ("observe", "inspect"), ("seat_observe", "inspect"), ("seat_screenshot", "screenshot"), ("seat_processes", "ps"),
            ("seat_kill_process", "ps kill"), ("seat_stop", "stop"), ("seat_hide", "hide"), ("steam_launch", "steam"),
            ("gamepad_tap", "gamepad tap"), ("anode_guide", "guide"), ("seat_job", "job"), ("stauts", "status"),
            ("docter", "doctor"), ("zzzzzz", null)
        };
        foreach (var (name, expected) in suggestions)
            Require(Cli.Suggestion(name) == expected, $"'{name}' suggested '{Cli.Suggestion(name)}', expected '{expected}'");

        var stopped = Cli.StoppedStatus("agent-1");
        Require(stopped.Str("state") == "stopped" && stopped.Bool("daemonRunning") == false && stopped.Str("agentId") == "agent-1"
            && stopped.ContainsKey("ownerAgentId") && stopped["ownerAgentId"] is null && stopped.Str("summary") == Cli.NotRunningText
            && stopped.Count == 5, "stopped status differs from the MCP shape");

        var ready = Cli.DoctorJson(new[] { new Check("a", CheckLevel.Pass, "x"), new Check("b", CheckLevel.Warn, "y", "fix") });
        var blocked = Cli.DoctorJson(new[] { new Check("a", CheckLevel.Fail, "x", "Run `anode setup`.") });
        Require(ready.Bool("ready") == true && ready.Str("version") == Cli.VersionText() && ready["checks"] is JsonArray { Count: 2 }
            && blocked.Bool("ready") == false && blocked["checks"]?[0]?["state"]?.GetValue<string>() == "fail", "doctor JSON is incomplete");
        return $"one table covers {Dispatched.Length} command names; wording, suggestions and JSON shapes hold";
    }
}

internal static partial class Cli
{
    /// <summary>Run the real CLI parser and command body, stopping at an injected connection boundary.</summary>
    internal static (int Code, bool Connected, string Error) CheckWithoutDaemon(string[] args, string? agent, string? token)
    {
        var identity = (_agentId, _leaseToken, _agentName);
        string[] variables = { "ANODE_AGENT_ID", "ANODE_LEASE_TOKEN", "ANODE_AGENT_NAME", "ANODE_CHANNEL" };
        var previous = variables.Select(Environment.GetEnvironmentVariable).ToArray();
        var output = Console.Out;
        var error = Console.Error;
        var connect = ConnectForCheck;
        using var captured = new StringWriter();
        bool connected = false;
        try
        {
            Environment.SetEnvironmentVariable("ANODE_AGENT_ID", agent);
            Environment.SetEnvironmentVariable("ANODE_LEASE_TOKEN", token);
            Environment.SetEnvironmentVariable("ANODE_AGENT_NAME", null);
            Environment.SetEnvironmentVariable("ANODE_CHANNEL", null);
            Console.SetOut(TextWriter.Null);
            Console.SetError(captured);
            ConnectForCheck = _ => { connected = true; return Task.FromResult<JsonPipeClient?>(null); };
            int code = Run(args);
            return (code, connected, captured.ToString());
        }
        finally
        {
            ConnectForCheck = connect;
            Console.SetOut(output);
            Console.SetError(error);
            (_agentId, _leaseToken, _agentName) = identity;
            for (int i = 0; i < variables.Length; i++) Environment.SetEnvironmentVariable(variables[i], previous[i]);
        }
    }
}
