// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Collections;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Diagnostics;

namespace HTerminal.Platform.Linux;

/// <summary>
/// Native Linux POSIX PTY host (openpty/posix_openpt + fork/setsid/TIOCSCTTY/execve + poll).
/// </summary>
public sealed unsafe class LinuxPtyProcess : ITerminalPtyProcess
{
    private int _masterFd;
    private int _wakeReadFd;
    private int _wakeWriteFd;
    private readonly int _childPid;
    private int _disposedFlag;
    private int _hasExitedFlag;
    private int? _exitCode;
    private readonly object _fdLock = new();
    private readonly Thread _exitMonitorThread;

    public Stream InputStream { get; }
    public Stream OutputStream { get; }
    public int ProcessId => _childPid;
    public bool IsPtyMode => true;
    public bool HasExited => Volatile.Read(ref _hasExitedFlag) != 0;
    public int? ExitCode => _exitCode;

    public event EventHandler<int>? Exited;

    [SupportedOSPlatform("linux")]
    private LinuxPtyProcess(int masterFd, int wakeReadFd, int wakeWriteFd, int childPid)
    {
        _masterFd = masterFd;
        _wakeReadFd = wakeReadFd;
        _wakeWriteFd = wakeWriteFd;
        _childPid = childPid;

        InputStream = new LinuxPtyInputStream(this);
        OutputStream = new LinuxPtyOutputStream(this);

        _exitMonitorThread = new Thread(MonitorChildExit)
        {
            IsBackground = true,
            Name = $"HTerminal-WaitPid-{childPid}"
        };
        _exitMonitorThread.Start();
    }

    public static LinuxPtyProcess Start(PtyStartOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("LinuxPtyProcess can only run on Linux operating systems.");

        return StartLinux(options);
    }

    [SupportedOSPlatform("linux")]
    private static LinuxPtyProcess StartLinux(PtyStartOptions options)
    {
        List<string> args = ParseCommandArguments(options.CommandLine);
        if (args.Count == 0)
            args.Add("/bin/sh");

        string? resolvedExe = ResolveExecutable(
            args[0],
            Environment.GetEnvironmentVariable("PATH"),
            path => File.Exists(path));

        string execPath = resolvedExe ?? args[0];
        args[0] = Path.GetFileName(execPath);

        string workingDir = ResolveWorkingDirectory(options.WorkingDirectory);
        List<string> envList = BuildEnvironmentList(options.EnvironmentVariables);

        var initialSize = new LinuxNativeMethods.Winsize
        {
            ws_col = (ushort)Math.Clamp((int)options.Columns, 1, short.MaxValue),
            ws_row = (ushort)Math.Clamp((int)options.Rows, 1, short.MaxValue),
            ws_xpixel = 0,
            ws_ypixel = 0
        };

        if (!LinuxNativeMethods.OpenPty(out int masterFd, out int slaveFd, initialSize))
        {
            int errno = Marshal.GetLastPInvokeError();
            throw new IOException($"Failed to allocate Linux POSIX PTY via openpty/posix_openpt (errno={errno}).");
        }

        int* wakeFds = stackalloc int[2];
        wakeFds[0] = -1;
        wakeFds[1] = -1;
        if (LinuxNativeMethods.CreatePipe(wakeFds) != 0)
        {
            LinuxNativeMethods.Close(masterFd);
            LinuxNativeMethods.Close(slaveFd);
            throw new IOException("Failed to create POSIX wakeup pipe for Linux PTY.");
        }

        _ = LinuxNativeMethods.SetNonBlocking(masterFd);
        _ = LinuxNativeMethods.SetNonBlocking(wakeFds[0]);
        _ = LinuxNativeMethods.SetNonBlocking(wakeFds[1]);

        IntPtr workDirPtr = IntPtr.Zero;
        IntPtr execPathPtr = IntPtr.Zero;
        IntPtr argvMem = IntPtr.Zero;
        IntPtr envpMem = IntPtr.Zero;
        var allocatedStrings = new List<IntPtr>();

        try
        {
            workDirPtr = AllocUtf8(workingDir);
            execPathPtr = AllocUtf8(execPath);

            IntPtr* argvPtr = AllocNullTerminatedArray(args, allocatedStrings, out argvMem);
            IntPtr* envpPtr = AllocNullTerminatedArray(envList, allocatedStrings, out envpMem);

            int pid = LinuxNativeMethods.ForkAndExecPtyChild(
                masterFd,
                slaveFd,
                workDirPtr,
                execPathPtr,
                argvPtr,
                envpPtr);

            LinuxNativeMethods.Close(slaveFd);
            slaveFd = -1;

            if (pid < 0)
            {
                int errno = Marshal.GetLastPInvokeError();
                LinuxNativeMethods.Close(masterFd);
                LinuxNativeMethods.Close(wakeFds[0]);
                LinuxNativeMethods.Close(wakeFds[1]);
                throw new IOException($"fork() failed when spawning Linux shell '{execPath}' (errno={errno}).");
            }

            StructuredLogger.Default.LogInfo("LinuxPty", $"Spawned PTY session PID={pid} exec='{execPath}' size={options.Columns}x{options.Rows}");
            return new LinuxPtyProcess(masterFd, wakeFds[0], wakeFds[1], pid);
        }
        catch
        {
            if (slaveFd >= 0) LinuxNativeMethods.Close(slaveFd);
            if (masterFd >= 0) LinuxNativeMethods.Close(masterFd);
            if (wakeFds[0] >= 0) LinuxNativeMethods.Close(wakeFds[0]);
            if (wakeFds[1] >= 0) LinuxNativeMethods.Close(wakeFds[1]);
            throw;
        }
        finally
        {
            if (workDirPtr != IntPtr.Zero) Marshal.FreeHGlobal(workDirPtr);
            if (execPathPtr != IntPtr.Zero) Marshal.FreeHGlobal(execPathPtr);
            if (argvMem != IntPtr.Zero) Marshal.FreeHGlobal(argvMem);
            if (envpMem != IntPtr.Zero) Marshal.FreeHGlobal(envpMem);
            foreach (IntPtr ptr in allocatedStrings)
                Marshal.FreeHGlobal(ptr);
        }
    }

    public static List<string> ParseCommandArguments(string commandLine)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(commandLine))
            return result;

        var current = new StringBuilder();
        bool inDoubleQuote = false;
        bool inSingleQuote = false;
        bool hasToken = false;

        for (int i = 0; i < commandLine.Length; i++)
        {
            char c = commandLine[i];

            if (!inSingleQuote && c == '\\' && i + 1 < commandLine.Length)
            {
                char next = commandLine[i + 1];
                if (next is '"' or '\\' or ' ' or '\'')
                {
                    current.Append(next);
                    i++;
                    hasToken = true;
                    continue;
                }
            }

            if (c == '"' && !inSingleQuote)
            {
                inDoubleQuote = !inDoubleQuote;
                hasToken = true;
                continue;
            }

            if (c == '\'' && !inDoubleQuote)
            {
                inSingleQuote = !inSingleQuote;
                hasToken = true;
                continue;
            }

            if (char.IsWhiteSpace(c) && !inDoubleQuote && !inSingleQuote)
            {
                if (hasToken)
                {
                    result.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
                continue;
            }

            current.Append(c);
            hasToken = true;
        }

        if (hasToken)
            result.Add(current.ToString());

        return result;
    }

    public static string? ResolveExecutable(string command, string? pathEnv, Func<string, bool> existsCheck)
    {
        if (string.IsNullOrWhiteSpace(command))
            return null;

        if (command.Contains('/') || Path.IsPathRooted(command))
            return existsCheck(command) ? command : null;

        string[] dirs = string.IsNullOrEmpty(pathEnv)
            ? ["/usr/local/bin", "/usr/bin", "/bin"]
            : pathEnv.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (string dir in dirs)
        {
            string candidate = $"{dir.TrimEnd('/')}/{command}";
            if (existsCheck(candidate))
                return candidate;
        }

        return null;
    }

    public static int DecodeWaitExitCode(int status)
    {
        int termSig = status & 0x7F;
        return termSig == 0 ? (status >> 8) & 0xFF : 128 + termSig;
    }

    private static string ResolveWorkingDirectory(string? rawDir)
    {
        string home = AppPaths.GetDefaultHomeDirectory();
        if (string.IsNullOrWhiteSpace(rawDir))
            return Directory.Exists(home) ? home : "/tmp";

        string expanded = AppPaths.ExpandPathVariables(rawDir);
        return Directory.Exists(expanded) ? expanded : (Directory.Exists(home) ? home : "/tmp");
    }

    private static List<string> BuildEnvironmentList(IDictionary<string, string>? overrides)
    {
        var env = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string val && !string.IsNullOrEmpty(key))
                env[key] = val;
        }

        env["TERM"] = "xterm-256color";
        env["COLORTERM"] = "truecolor";
        env["TERM_PROGRAM"] = AppMetadata.ProductName;
        env["TERM_PROGRAM_VERSION"] = AppMetadata.GetVersionString();

        if (!env.TryGetValue("LANG", out string? lang) || string.IsNullOrWhiteSpace(lang) || lang == "C" || lang == "POSIX")
            env["LANG"] = "en_US.UTF-8";

        if (overrides is not null)
        {
            foreach (var kvp in overrides)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Key.Contains('=') || kvp.Key.Contains('\0'))
                    continue;
                env[kvp.Key.Trim()] = AppPaths.ExpandPathVariables(kvp.Value.Replace("\0", string.Empty));
            }
        }

        var result = new List<string>(env.Count);
        foreach (var kvp in env)
            result.Add($"{kvp.Key}={kvp.Value}");
        return result;
    }

    private static IntPtr AllocUtf8(string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value + "\0");
        IntPtr ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return ptr;
    }

    private static IntPtr* AllocNullTerminatedArray(List<string> items, List<IntPtr> tracker, out IntPtr blockPtr)
    {
        blockPtr = Marshal.AllocHGlobal(IntPtr.Size * (items.Count + 1));
        IntPtr* arr = (IntPtr*)blockPtr;
        for (int i = 0; i < items.Count; i++)
        {
            IntPtr itemPtr = AllocUtf8(items[i]);
            tracker.Add(itemPtr);
            arr[i] = itemPtr;
        }
        arr[items.Count] = IntPtr.Zero;
        return arr;
    }

    [SupportedOSPlatform("linux")]
    public void Resize(short columns, short rows)
    {
        if (Volatile.Read(ref _disposedFlag) != 0)
            return;

        var size = new LinuxNativeMethods.Winsize
        {
            ws_col = (ushort)Math.Clamp((int)columns, 1, short.MaxValue),
            ws_row = (ushort)Math.Clamp((int)rows, 1, short.MaxValue),
            ws_xpixel = 0,
            ws_ypixel = 0
        };

        lock (_fdLock)
        {
            if (_masterFd >= 0)
                _ = LinuxNativeMethods.IoctlWinsize(_masterFd, size);
        }
    }

    [SupportedOSPlatform("linux")]
    public void SendSignal(PtySignal signal)
    {
        if (Volatile.Read(ref _disposedFlag) != 0 || _childPid <= 0)
            return;

        switch (signal)
        {
            case PtySignal.Interrupt:
                SendSignalToForegroundGroup(LinuxNativeMethods.SIGINT, fallbackByte: 0x03);
                break;
            case PtySignal.Break:
                SendSignalToForegroundGroup(LinuxNativeMethods.SIGINT, fallbackByte: 0x03);
                break;
            case PtySignal.Quit:
                SendSignalToForegroundGroup(LinuxNativeMethods.SIGQUIT, fallbackByte: 0x1C);
                break;
            case PtySignal.Terminate:
                _ = LinuxNativeMethods.Kill(-_childPid, LinuxNativeMethods.SIGTERM);
                break;
            case PtySignal.Kill:
                _ = LinuxNativeMethods.Kill(-_childPid, LinuxNativeMethods.SIGKILL);
                break;
        }
    }

    [SupportedOSPlatform("linux")]
    private void SendSignalToForegroundGroup(int posixSignal, byte fallbackByte)
    {
        int pgrp = -1;
        lock (_fdLock)
        {
            if (_masterFd >= 0)
                pgrp = LinuxNativeMethods.TcGetPgrp(_masterFd);
        }

        if (pgrp > 0)
        {
            if (LinuxNativeMethods.Kill(-pgrp, posixSignal) == 0)
                return;
        }

        try
        {
            InputStream.WriteByte(fallbackByte);
            InputStream.Flush();
        }
        catch { }
    }

    [SupportedOSPlatform("linux")]
    public void Terminate()
    {
        if (_childPid <= 0 || HasExited)
            return;

        _ = LinuxNativeMethods.Kill(-_childPid, LinuxNativeMethods.SIGHUP);
        _ = LinuxNativeMethods.Kill(-_childPid, LinuxNativeMethods.SIGTERM);

        // Allow brief graceful cleanup before SIGKILL if shell ignores SIGTERM.
        for (int i = 0; i < 6 && !HasExited; i++)
            Thread.Sleep(25);

        if (!HasExited)
            _ = LinuxNativeMethods.Kill(-_childPid, LinuxNativeMethods.SIGKILL);
    }

    [SupportedOSPlatform("linux")]
    private void MonitorChildExit()
    {
        while (_childPid > 0)
        {
            int res = LinuxNativeMethods.WaitPid(_childPid, out int status, 0);
            if (res == _childPid)
            {
                int code = LinuxNativeMethods.DecodeWaitExitCode(status);
                _exitCode = code;
                Interlocked.Exchange(ref _hasExitedFlag, 1);
                if (Volatile.Read(ref _disposedFlag) == 0)
                    Exited?.Invoke(this, code);
                break;
            }

            if (res < 0)
            {
                int errno = Marshal.GetLastPInvokeError();
                if (errno == LinuxNativeMethods.EINTR)
                    continue;

                _exitCode ??= 0;
                Interlocked.Exchange(ref _hasExitedFlag, 1);
                break;
            }
        }
    }

    [SupportedOSPlatform("linux")]
    internal int ReadMaster(Span<byte> destination)
    {
        if (destination.Length == 0 || Volatile.Read(ref _disposedFlag) != 0)
            return 0;

        var fds = stackalloc LinuxNativeMethods.PollFd[2];
        while (Volatile.Read(ref _disposedFlag) == 0)
        {
            int masterFd;
            int wakeFd;
            lock (_fdLock)
            {
                masterFd = _masterFd;
                wakeFd = _wakeReadFd;
            }

            if (masterFd < 0 || wakeFd < 0)
                return 0;

            fds[0] = new LinuxNativeMethods.PollFd { fd = masterFd, events = LinuxNativeMethods.POLLIN };
            fds[1] = new LinuxNativeMethods.PollFd { fd = wakeFd, events = LinuxNativeMethods.POLLIN };

            int pollResult = LinuxNativeMethods.Poll(fds, 2, -1);
            if (pollResult < 0)
            {
                if (Marshal.GetLastPInvokeError() == LinuxNativeMethods.EINTR)
                    continue;
                return 0;
            }

            if ((fds[1].revents & LinuxNativeMethods.POLLIN) != 0 || Volatile.Read(ref _disposedFlag) != 0)
                return 0;

            if ((fds[0].revents & LinuxNativeMethods.POLLIN) != 0)
            {
                fixed (byte* bufPtr = destination)
                {
                    nint n = LinuxNativeMethods.Read(masterFd, bufPtr, destination.Length);
                    if (n > 0)
                        return (int)n;

                    if (n == 0)
                        return 0;

                    int errno = Marshal.GetLastPInvokeError();
                    if (errno is LinuxNativeMethods.EINTR or LinuxNativeMethods.EAGAIN)
                        continue;

                    // On Linux, master PTY returns EIO once the slave side closes.
                    return 0;
                }
            }

            if ((fds[0].revents & (LinuxNativeMethods.POLLHUP | LinuxNativeMethods.POLLERR | LinuxNativeMethods.POLLNVAL)) != 0)
                return 0;
        }

        return 0;
    }

    [SupportedOSPlatform("linux")]
    internal void WriteMaster(ReadOnlySpan<byte> source)
    {
        if (source.Length == 0 || Volatile.Read(ref _disposedFlag) != 0)
            return;

        var fds = stackalloc LinuxNativeMethods.PollFd[2];
        int offset = 0;
        while (offset < source.Length && Volatile.Read(ref _disposedFlag) == 0)
        {
            int masterFd;
            int wakeFd;
            lock (_fdLock)
            {
                masterFd = _masterFd;
                wakeFd = _wakeReadFd;
            }

            if (masterFd < 0)
                break;

            fixed (byte* srcPtr = source)
            {
                nint written = LinuxNativeMethods.Write(masterFd, srcPtr + offset, source.Length - offset);
                if (written > 0)
                {
                    offset += (int)written;
                    continue;
                }

                if (written == 0)
                    break;

                int errno = Marshal.GetLastPInvokeError();
                if (errno == LinuxNativeMethods.EINTR)
                    continue;

                if (errno == LinuxNativeMethods.EAGAIN && wakeFd >= 0)
                {
                    fds[0] = new LinuxNativeMethods.PollFd { fd = masterFd, events = LinuxNativeMethods.POLLOUT };
                    fds[1] = new LinuxNativeMethods.PollFd { fd = wakeFd, events = LinuxNativeMethods.POLLIN };
                    _ = LinuxNativeMethods.Poll(fds, 2, 100);
                    if ((fds[1].revents & LinuxNativeMethods.POLLIN) != 0)
                        break;
                    continue;
                }

                break;
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        if (!OperatingSystem.IsLinux())
            return;

        Terminate();

        lock (_fdLock)
        {
            if (_wakeWriteFd >= 0)
            {
                byte signalByte = 1;
                _ = LinuxNativeMethods.Write(_wakeWriteFd, &signalByte, 1);
                LinuxNativeMethods.Close(_wakeWriteFd);
                _wakeWriteFd = -1;
            }

            if (_masterFd >= 0)
            {
                LinuxNativeMethods.Close(_masterFd);
                _masterFd = -1;
            }

            if (_wakeReadFd >= 0)
            {
                LinuxNativeMethods.Close(_wakeReadFd);
                _wakeReadFd = -1;
            }
        }
    }

    [SupportedOSPlatform("linux")]
    private sealed class LinuxPtyInputStream(LinuxPtyProcess owner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            owner.WriteMaster(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer) => owner.WriteMaster(buffer);
    }

    [SupportedOSPlatform("linux")]
    private sealed class LinuxPtyOutputStream(LinuxPtyProcess owner) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return owner.ReadMaster(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer) => owner.ReadMaster(buffer);
    }
}
