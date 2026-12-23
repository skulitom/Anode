using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;

namespace Anode.Core.Util;

/// <summary>Well-known paths, pipe names and a very small log.</summary>
internal static class Env
{
    /// <summary>The installed Anode's channel. It keeps the names every earlier version used.</summary>
    public const string MainChannel = "main";

#if DEBUG
    public const string BuildChannel = "dev";
#else
    public const string BuildChannel = MainChannel;
#endif

    /// <summary>
    /// Which Anode this process belongs to. Each channel has its own daemon, pipes, logs and viewer,
    /// so a development build cannot reach or stop the installed Anode. Debug builds are dev;
    /// ANODE_CHANNEL or --channel choose another.
    /// </summary>
    public static string Channel { get; private set; } = BuildChannel;

    public static bool IsMainChannel => Channel == MainChannel;

    /// <summary>" (dev)" after names people see, so two channels' windows and tray icons differ.</summary>
    public static string ChannelSuffix => IsMainChannel ? string.Empty : $" ({Channel})";

    /// <summary>Control pipe: the daemon serves it, the CLI and the MCP server talk to it.</summary>
    public static string ControlPipe => ChannelName("anode-control");

    /// <summary>Seat pipe: the seat host inside the child session serves it, the daemon talks to it.</summary>
    public static string SeatPipe => ChannelName("anode-seat");

    /// <summary>The main channel's daemon mutex, the only one Anode 0.8.0 and earlier take.</summary>
    public const string MainDaemonMutex = @"Local\Anode.Daemon";

    /// <summary>Mutex proving this channel's daemon is running.</summary>
    public static string DaemonMutex => IsMainChannel ? MainDaemonMutex : MainDaemonMutex + "." + Channel;

    /// <summary>Mutex of this channel's one seat host, in the seat's own session namespace.</summary>
    public static string SeatHostMutex => IsMainChannel ? @"Local\Anode.SeatHost" : @"Local\Anode.SeatHost." + Channel;

    private static string ChannelName(string name) => IsMainChannel ? name : name + "-" + Channel;

    public static bool IsChannelName(string name) => Regex.IsMatch(name, "^[a-z0-9][a-z0-9-]{0,31}$");

    public static void SetChannel(string name)
    {
        string channel = name.Trim().ToLowerInvariant();
        if (!IsChannelName(channel))
            throw new ArgumentException($"'{name}' is not a channel name. Use 1-32 letters, digits or hyphens, such as dev.");
        Channel = channel;
        if (!_stateDirectoryChosen)
        {
            StateDirectory = DefaultStateDirectory();
            _stateDirectoryResolved = false;
        }
        // Programs this process starts, such as its workers, resolve the same channel.
        System.Environment.SetEnvironmentVariable("ANODE_CHANNEL", channel == BuildChannel ? null : channel);
    }

    public static string StateDirectory { get; private set; } = DefaultStateDirectory();
    private static bool _stateDirectoryResolved, _stateDirectoryChosen;

    /// <summary>True when --state-dir named the state directory.</summary>
    public static bool StateDirectoryChosen => _stateDirectoryChosen;

    /// <summary>The state directory's name inside %LOCALAPPDATA%: Anode, or Anode-dev for the dev channel.</summary>
    public static string StateFolderName => IsMainChannel ? "Anode" : "Anode-" + Channel;

    public static string LocalAppData
    {
        get
        {
            string local = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
            return string.IsNullOrWhiteSpace(local)
                ? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "AppData", "Local")
                : local;
        }
    }

    private static string DefaultStateDirectory() => Path.GetFullPath(Path.Combine(LocalAppData, StateFolderName));

    public static void SetStateDirectory(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("--state-dir must be an absolute path.");
        StateDirectory = Path.GetFullPath(path);
        _stateDirectoryResolved = false;
        _stateDirectoryChosen = true;
    }

    public static string LogPath => Path.Combine(StateDirectory, "anode.log");

    /// <summary>
    /// Full path to anode.exe. The daemon relaunches this same file into the child
    /// session, so it has to be the apphost and not a managed assembly path (which is
    /// empty in a single-file build).
    /// </summary>
    public static string ExecutablePath =>
        System.Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "anode.exe");

    public static void EnsureStateDirectory()
    {
        Directory.CreateDirectory(StateDirectory);
    }

    public static void ResolveStateDirectory()
    {
        if (_stateDirectoryResolved) return;
        StateDirectory = ResolveDirectory(StateDirectory);
        _stateDirectoryResolved = true;
    }

    internal static string ResolveDirectory(string directory)
    {
        Directory.CreateDirectory(directory);
        // Packaged callers can see a redirected AppData folder. Task Scheduler
        // does not inherit that package identity, so forward the actual directory.
        // Resolve a writable file: MSIX can merge directory views while redirecting
        // only the files beneath them, so a directory handle is not sufficient.
        // A disposable marker also works when another process has locked the log.
        using var file = File.OpenHandle(Path.Combine(directory, $".path-{Guid.NewGuid():N}.tmp"),
            FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, FileOptions.DeleteOnClose);
        var path = new StringBuilder(32768);
        uint length = GetFinalPathNameByHandle(file, path, (uint)path.Capacity, 0);
        if (length == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (length >= path.Capacity) throw new PathTooLongException("The resolved Anode state directory is too long.");
        string resolved = path.ToString();
        resolved = resolved.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)
            ? @"\\" + resolved[8..]
            : resolved.StartsWith(@"\\?\", StringComparison.Ordinal) ? resolved[4..] : resolved;
        return Path.GetDirectoryName(resolved) ?? throw new IOException("The Anode state file has no parent directory.");
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);
}

/// <summary>
/// Append-only log shared by every role. Writes are best effort: a seat that cannot
/// log is still a seat, and losing a log line must never take the seat down.
/// </summary>
internal static class Log
{
    private static readonly object Gate = new();
    private static string _role = "anode";
    private static string? _lastWriteError;
    private static int _reportedFailure;
    private static string? _diverted;

    /// <summary>
    /// How long a line waits for a program that keeps the log for itself. Once a write has failed, later lines wait only
    /// <see cref="FailingShareWait"/> until one succeeds, so a log another program keeps locked costs one long wait,
    /// then the old 100 ms a line, not a second a line.
    /// </summary>
    internal static TimeSpan ShareWait { get; set; } = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan FailingShareWait = TimeSpan.FromMilliseconds(100);

    public static string? LastWriteError => Volatile.Read(ref _lastWriteError);

    /// <summary>The file this process's lines go to instead of the log, or null.</summary>
    internal static string? Diverted { get { lock (Gate) return _diverted; } }

    /// <summary>
    /// Sends this process's lines to another file until the result is disposed. The self-test's stand-ins
    /// log seats, launches and failures that never happened, which have no place in the user's log.
    /// </summary>
    internal static IDisposable Divert(string path)
    {
        lock (Gate)
        {
            var restore = new Diversion(_diverted);
            _diverted = path;
            return restore;
        }
    }

    private sealed class Diversion : IDisposable
    {
        private readonly string? _previous;
        public Diversion(string? previous) => _previous = previous;
        public void Dispose() { lock (Gate) _diverted = _previous; }
    }

    public static void SetRole(string role) => _role = role;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERR ", message);

    public static void Error(string message, Exception ex) =>
        Write("ERR ", $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        // One format in every culture: a Thai Windows would otherwise write year 2569, a Finnish one 23.34.16.
        string line = $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} {level} [{_role}] pid={System.Environment.ProcessId} {message}";
        string path = Env.LogPath;
        string? error = null;
        lock (Gate)
        {
            try
            {
                path = _diverted ?? Env.LogPath;
                Env.EnsureStateDirectory();
                Append(path, line, LastWriteError is null ? ShareWait : FailingShareWait);
                Volatile.Write(ref _lastWriteError, null);
            }
            catch (Exception ex)
            {
                // Set under the gate, so a failure can't overwrite a later line's success and shorten its wait.
                error = $"Cannot write Anode log '{path}': {ex.GetType().Name}: {ex.Message}";
                Volatile.Write(ref _lastWriteError, error);
            }
        }
        // A detached process may have no stderr. Status also exposes this error.
        if (error is not null && Interlocked.Exchange(ref _reportedFailure, 1) == 0)
            try { Console.Error.WriteLine(error); } catch { }
    }

    /// <summary>A log this long is renamed to <see cref="OlderPath"/>, replacing the one before it, so the two stay near 20 MB
    /// (a log from before 0.11.6 is renamed whole, whatever its length).</summary>
    internal const long MaxBytes = 10 * 1024 * 1024;

    /// <summary>Where the lines before the current log's are: <c>anode.1.log</c> beside <c>anode.log</c>.</summary>
    internal static string OlderPath(string path) => Path.ChangeExtension(path, ".1" + Path.GetExtension(path));

    internal static void Append(string path, string line, TimeSpan wait, long maxBytes = MaxBytes)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(line + System.Environment.NewLine);
        long deadline = System.Environment.TickCount64 + (long)wait.TotalMilliseconds;
        FileStream file = Open(path, deadline);
        try
        {
            if (file.Length >= maxBytes)
            {
                StartNewFile(path, maxBytes);
                // Keep the full log open until the new one is: if a program takes that one for itself, the line still has a place.
                try
                {
                    var next = Open(path, deadline);
                    file.Dispose();
                    file = next;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            // One write for the whole line, which Windows puts at the end of the file whatever others append meanwhile.
            file.Write(bytes);
        }
        finally { file.Dispose(); }
    }

    /// <summary>
    /// Opens the log only to append, beside every other role that has it open: a role that is slow over its line
    /// keeps no other waiting. Another program, or an Anode before 0.11.6, can still hold it for itself, so a
    /// sharing violation is retried here, before any byte is written, and a retry neither loses nor repeats a line.
    /// </summary>
    internal static FileStream Open(string path, long deadline)
    {
        const FileShare everyone = FileShare.ReadWrite | FileShare.Delete;
        while (true)
        {
            try
            {
                // Append access without write access is what makes Windows add each write at the end.
                return OperatingSystem.IsWindows()
                    ? new FileInfo(path).Create(FileMode.OpenOrCreate, FileSystemRights.AppendData | FileSystemRights.Synchronize, everyone, 1, FileOptions.None, null)
                    : new FileStream(path, FileMode.Append, FileAccess.Write, everyone, 1);
            }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33 && System.Environment.TickCount64 < deadline)
            {
                Thread.Sleep(Random.Shared.Next(5, 21));
            }
        }
    }

    /// <summary>
    /// Renames a full log. One role does it at a time and looks at the length again first, or a second one would
    /// replace the full log with the new, nearly empty one. When it can't be done now (another program has a log
    /// open), the lines go on in the full log and the next one tries again.
    /// </summary>
    internal static void StartNewFile(string path, long maxBytes)
    {
        try
        {
            using var turn = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            if (new FileInfo(path) is { Exists: true } log && log.Length >= maxBytes) File.Move(path, OlderPath(path), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
