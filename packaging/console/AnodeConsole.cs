// anode.com: lets a command prompt wait for anode.exe.
//
// anode.exe is a GUI-subsystem program so that bringing a seat up never flashes a console window.
// PowerShell and cmd start such a program without waiting for it, and in a real console it gets no
// standard handles, so `anode --version` typed at a prompt printed nothing and set no exit code.
// Typed as `anode`, this console program is found first: shells look for .COM before .EXE in the
// same folder. It runs the anode.exe beside it with the same arguments and handles, waits for it, and
// returns its exit code. ANODE_CONSOLE_PARENT tells anode.exe to write to this process's console when
// it was given no handles; anode.exe clears the variable at once, so nothing it starts inherits it.
//
// scripts\build.ps1 compiles this file with the C# compiler of the .NET Framework that ships with
// Windows (C# 5), so the launcher is a few kilobytes and bundles no runtime.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

internal static class AnodeConsole
{
    private const string ConsoleParent = "ANODE_CONSOLE_PARENT";
    private delegate bool ControlHandler(uint controlType);

    private static IntPtr _child;
    private static uint _childId;

    // Ctrl+C reaches anode.exe through the console when it writes there, and this process keeps waiting
    // for it. With both outputs redirected anode.exe never joins the console, so nothing would tell it:
    // stop it then, as Ctrl+C stops a console program. A handler that answers TRUE, not
    // SetConsoleCtrlHandler(NULL, TRUE), whose setting children inherit.
    private static readonly ControlHandler KeepWaiting = delegate (uint controlType)
    {
        IntPtr child = _child;
        if (controlType <= 1 && child != IntPtr.Zero && !OnConsole(_childId)) TerminateProcess(child, 0xC000013A);
        return true;
    };

    private static bool OnConsole(uint processId)
    {
        var ids = new uint[64];
        uint count = GetConsoleProcessList(ids, (uint)ids.Length);
        if (count > ids.Length)
        {
            ids = new uint[count + 16];
            count = GetConsoleProcessList(ids, (uint)ids.Length);
        }
        for (int i = 0; i < count && i < ids.Length; i++) if (ids[i] == processId) return true;
        return false;
    }

    private static int Main()
    {
        string self = ModulePath();
        string target = self.Substring(0, self.Length - System.IO.Path.GetExtension(self).Length) + ".exe";
        if (!System.IO.File.Exists(target))
        {
            Console.Error.WriteLine("anode: " + target + " is missing. Reinstall Anode.");
            return 1;
        }
        SetConsoleCtrlHandler(KeepWaiting, true);
        Environment.SetEnvironmentVariable(ConsoleParent, "1");

        var startup = new StartupInfo();
        startup.cb = Marshal.SizeOf(typeof(StartupInfo));
        startup.dwFlags = 0x100; // STARTF_USESTDHANDLES
        startup.hStdInput = GetStdHandle(-10);
        startup.hStdOutput = GetStdHandle(-11);
        startup.hStdError = GetStdHandle(-12);
        ProcessInformation info;
        string commandLine = "\"" + target + "\"" + ArgumentTail(Marshal.PtrToStringUni(GetCommandLineW()));
        // Started suspended so it joins the job before it can start anything.
        if (!CreateProcessW(target, new StringBuilder(commandLine, 32768), IntPtr.Zero, IntPtr.Zero, true, 0x4, IntPtr.Zero, null, ref startup, out info))
        {
            Console.Error.WriteLine("anode: could not start " + target + ": " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            return 1;
        }
        // anode.exe lives only as long as this process, however this process ends (an MCP client may kill it),
        // so an orphan never keeps a lease. Silent breakaway keeps what anode.exe starts, such as a daemon, out of the job.
        IntPtr job = BoundJob();
        if (job != IntPtr.Zero) AssignProcessToJobObject(job, info.hProcess);
        ResumeThread(info.hThread);
        CloseHandle(info.hThread);
        _childId = (uint)info.dwProcessId;
        _child = info.hProcess;
        WaitForSingleObject(info.hProcess, 0xFFFFFFFF);
        uint code;
        if (!GetExitCodeProcess(info.hProcess, out code)) code = 1;
        _child = IntPtr.Zero;
        CloseHandle(info.hProcess);
        GC.KeepAlive(KeepWaiting);
        return unchecked((int)code);
    }

    /// <summary>
    /// Everything after argv[0], exactly as typed. argv[0] ends at the first space or tab outside quotes,
    /// quotes anywhere in it toggling, as the C runtime and .NET read a program name.
    /// </summary>
    internal static string ArgumentTail(string line)
    {
        int i = 0;
        bool quoted = false;
        for (; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (!quoted && (line[i] == ' ' || line[i] == '\t')) break;
        }
        return line.Substring(i);
    }

    /// <summary>A job that ends its process when this one ends, letting that process's own children break away.</summary>
    private static IntPtr BoundJob()
    {
        IntPtr job = CreateJobObjectW(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;
        var limits = new ExtendedLimits();
        limits.LimitFlags = 0x2000 | 0x1000; // KILL_ON_JOB_CLOSE | SILENT_BREAKAWAY_OK
        if (SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf(typeof(ExtendedLimits)))) return job;
        CloseHandle(job);
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    private static string ModulePath()
    {
        var buffer = new StringBuilder(32768);
        int length = GetModuleFileNameW(IntPtr.Zero, buffer, buffer.Capacity);
        if (length <= 0 || length >= buffer.Capacity) throw new Win32Exception(Marshal.GetLastWin32Error());
        return buffer.ToString(0, length);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GetCommandLineW();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetModuleFileNameW(IntPtr module, StringBuilder name, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] private static extern bool SetConsoleCtrlHandler(ControlHandler handler, bool add);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInformation information);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint exitCode);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObjectW(IntPtr attributes, string name);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint length);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] private static extern uint GetConsoleProcessList(uint[] processIds, uint count);
}
