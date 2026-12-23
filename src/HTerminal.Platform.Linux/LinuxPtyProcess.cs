// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Collections;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Diagnostics;

namespace HTerminal.Platform.Linux;

/// <summary>
/// Native Linux POSIX PTY host (posix_openpt + hterminal-pty-helper via .NET native Process.Start + poll).
/// Eliminates fork()-in-CLR SIGSEGV crashes, FD leaks, stale errno reads, and Dispose() FD-reuse races.
/// </summary>
public sealed unsafe class LinuxPtyProcess : ITerminalPtyProcess
{
    private int _masterFd;
    private int _wakeReadFd;
    private int _wakeWriteFd;
    private readonly Process _helperProcess;
    private readonly int _childPid;
    private int _disposedFlag;
    private int _hasExitedFlag;
    private int? _exitCode;
    private int _activeIoCount;
    private readonly ManualResetEventSlim _ioIdleEvent = new(true);
    private readonly object _fdLock = new();
    private readonly object _exitLock = new();

    public Stream InputStream { get; }
    public Stream OutputStream { get; }
    public int ProcessId => _childPid;
    public bool IsPtyMode => true;
    public bool HasExited => Volatile.Read(ref _hasExitedFlag) != 0;
    public int? ExitCode => _exitCode;

    public event EventHandler<int>? Exited;

    [SupportedOSPlatform("linux")]
    private LinuxPtyProcess(int masterFd, int wakeReadFd, int wakeWriteFd, Process helperProcess)
    {
        _masterFd = masterFd;
        _wakeReadFd = wakeReadFd;
        _wakeWriteFd = wakeWriteFd;
        _helperProcess = helperProcess;
        _childPid = helperProcess.Id;

        InputStream = new LinuxPtyInputStream(this);
        OutputStream = new LinuxPtyOutputStream(this);

        helperProcess.EnableRaisingEvents = true;
        helperProcess.Exited += OnHelperProcessExited;
        if (helperProcess.HasExited)
            OnHelperProcessExited(helperProcess, EventArgs.Empty);
    }

    private void OnHelperProcessExited(object? sender, EventArgs e)
    {
        int code = 0;
        lock (_exitLock)
        {
            if (Volatile.Read(ref _hasExitedFlag) != 0)
                return;

            try { code = _helperProcess.ExitCode; } catch { code = 0; }
            _exitCode = code;
            Interlocked.Exchange(ref _hasExitedFlag, 1);
        }

        if (Volatile.Read(ref _disposedFlag) == 0)
            Exited?.Invoke(this, code);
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

        string rawArg0 = args[0];
        bool isLoginFlagArg0 = rawArg0.StartsWith('-') && rawArg0.Length > 1;
        string lookupCmd = isLoginFlagArg0 ? rawArg0[1..] : rawArg0;

        string? resolvedExe = ResolveExecutable(
            lookupCmd,
            Environment.GetEnvironmentVariable("PATH"),
            LinuxNativeMethods.IsExecutableFile);

        string execPath = resolvedExe ?? lookupCmd;
        string argv0 = isLoginFlagArg0 ? $"-{Path.GetFileName(execPath)}" : Path.GetFileName(execPath);
        args[0] = argv0;

        string workingDir = ResolveWorkingDirectory(options.WorkingDirectory);
        string helperPath = LocatePtyHelper();

        short cols = (short)Math.Clamp((int)options.Columns, 1, short.MaxValue);
        short rows = (short)Math.Clamp((int)options.Rows, 1, short.MaxValue);

        var initialSize = new LinuxNativeMethods.Winsize
        {
            ws_col = (ushort)cols,
            ws_row = (ushort)rows,
            ws_xpixel = 0,
            ws_ypixel = 0
        };

        if (!LinuxNativeMethods.OpenMasterPty(out int masterFd, out string slavePtsPath, initialSize, out int openErr))
            throw new IOException($"Failed to allocate Linux POSIX PTY via posix_openpt (errno={openErr}).");

        int* wakeFds = stackalloc int[2];
        wakeFds[0] = -1;
        wakeFds[1] = -1;
        if (LinuxNativeMethods.CreateWakePipe(wakeFds) != 0)
        {
            int pipeErr = LinuxNativeMethods.GetErrno();
            LinuxNativeMethods.Close(masterFd);
            throw new IOException($"Failed to create POSIX wakeup pipe for Linux PTY (errno={pipeErr}).");
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = helperPath,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                RedirectStandardInput = false,
                RedirectStandardOutput = false,
                RedirectStandardError = false,
                CreateNoWindow = true
            };

            psi.ArgumentList.Add(slavePtsPath);
            psi.ArgumentList.Add(cols.ToString());
            psi.ArgumentList.Add(rows.ToString());
            psi.ArgumentList.Add(execPath);
            foreach (string arg in args)
                psi.ArgumentList.Add(arg);

            PopulateEnvironment(psi, options.EnvironmentVariables);

            Process? proc = Process.Start(psi)
                ?? throw new IOException($"Failed to start PTY helper '{helperPath}' for shell '{execPath}'.");

            StructuredLogger.Default.LogInfo("LinuxPty", $"Spawned PTY session PID={proc.Id} exec='{execPath}' size={cols}x{rows}");
            return new LinuxPtyProcess(masterFd, wakeFds[0], wakeFds[1], proc);
        }
        catch
        {
            if (masterFd >= 0) LinuxNativeMethods.Close(masterFd);
            if (wakeFds[0] >= 0) LinuxNativeMethods.Close(wakeFds[0]);
            if (wakeFds[1] >= 0) LinuxNativeMethods.Close(wakeFds[1]);
            throw;
        }
    }

    private static string LocatePtyHelper()
    {
        const string helperName = "hterminal-pty-helper";
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, helperName),
            Path.Combine(Path.GetDirectoryName(typeof(LinuxPtyProcess).Assembly.Location) ?? string.Empty, helperName),
            "/usr/lib/h-terminal/" + helperName,
            "/opt/h-terminal/" + helperName
        ];

        foreach (string candidate in candidates)
        {
            if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            $"Native Linux PTY helper '{helperName}' was not found next to '{AppContext.BaseDirectory}'. Rebuild HTerminal.Platform.Linux on Linux with a C compiler (gcc/cc).");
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

    private static void PopulateEnvironment(ProcessStartInfo psi, IDictionary<string, string>? overrides)
    {
        // Restore original LD_LIBRARY_PATH if launched from AppImage so bundled libs never hijack child shells.
        string? originalLd = Environment.GetEnvironmentVariable("HTERMINAL_ORIGINAL_LD_LIBRARY_PATH");
        if (originalLd is not null)
        {
            if (originalLd.Length == 0)
                psi.Environment.Remove("LD_LIBRARY_PATH");
            else
                psi.Environment["LD_LIBRARY_PATH"] = originalLd;
            psi.Environment.Remove("HTERMINAL_ORIGINAL_LD_LIBRARY_PATH");
        }

        psi.Environment["TERM"] = "xterm-256color";
        psi.Environment["COLORTERM"] = "truecolor";
        psi.Environment["TERM_PROGRAM"] = AppMetadata.ProductName;
        psi.Environment["TERM_PROGRAM_VERSION"] = AppMetadata.GetVersionString();

        if (!psi.Environment.TryGetValue("LANG", out string? lang) || string.IsNullOrWhiteSpace(lang) || lang == "C" || lang == "POSIX")
            psi.Environment["LANG"] = "C.UTF-8";

        if (overrides is not null)
        {
            foreach (var kvp in overrides)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Key.Contains('=') || kvp.Key.Contains('\0'))
                    continue;
                // Do not expand $VAR/%VAR% inside arbitrary env var override values (preserves literals/secrets).
                psi.Environment[kvp.Key.Trim()] = kvp.Value.Replace("\0", string.Empty);
            }
        }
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
        if (Volatile.Read(ref _disposedFlag) != 0 || _childPid <= 0 || HasExited)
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
                SendSignalToProcessGroup(LinuxNativeMethods.SIGTERM);
                break;
            case PtySignal.Kill:
                SendSignalToProcessGroup(LinuxNativeMethods.SIGKILL);
                break;
        }
    }

    [SupportedOSPlatform("linux")]
    private void SendSignalToProcessGroup(int posixSignal)
    {
        lock (_exitLock)
        {
            if (Volatile.Read(ref _hasExitedFlag) != 0)
                return;
            _ = LinuxNativeMethods.Kill(-_childPid, posixSignal);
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
            lock (_exitLock)
            {
                if (Volatile.Read(ref _hasExitedFlag) == 0 && LinuxNativeMethods.Kill(-pgrp, posixSignal) == 0)
                    return;
            }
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

        SendSignalToProcessGroup(LinuxNativeMethods.SIGHUP);
        SendSignalToProcessGroup(LinuxNativeMethods.SIGTERM);

        for (int i = 0; i < 6 && !HasExited; i++)
            Thread.Sleep(25);

        if (!HasExited)
            SendSignalToProcessGroup(LinuxNativeMethods.SIGKILL);
    }

    private bool EnterIo()
    {
        lock (_fdLock)
        {
            if (Volatile.Read(ref _disposedFlag) != 0 || _masterFd < 0 || _wakeReadFd < 0)
                return false;
            int count = Interlocked.Increment(ref _activeIoCount);
            if (count == 1)
                _ioIdleEvent.Reset();
            return true;
        }
    }

    private void ExitIo()
    {
        if (Interlocked.Decrement(ref _activeIoCount) == 0)
            _ioIdleEvent.Set();
    }

    [SupportedOSPlatform("linux")]
    internal int ReadMaster(Span<byte> destination)
    {
        if (destination.Length == 0 || !EnterIo())
            return 0;

        try
        {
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
                    if (LinuxNativeMethods.GetErrno() == LinuxNativeMethods.EINTR)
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

                        int errno = LinuxNativeMethods.GetErrno();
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
        finally
        {
            ExitIo();
        }
    }

    [SupportedOSPlatform("linux")]
    internal void WriteMaster(ReadOnlySpan<byte> source)
    {
        if (source.Length == 0 || !EnterIo())
            return;

        try
        {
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

                    int errno = LinuxNativeMethods.GetErrno();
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
        finally
        {
            ExitIo();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        if (!OperatingSystem.IsLinux())
            return;

        // Wake any blocked ReadMaster/WriteMaster BEFORE terminating and closing descriptors.
        int wakeWrite;
        lock (_fdLock)
        {
            wakeWrite = _wakeWriteFd;
        }
        if (wakeWrite >= 0)
        {
            byte signalByte = 1;
            _ = LinuxNativeMethods.Write(wakeWrite, &signalByte, 1);
        }

        Terminate();

        // Wait briefly for in-flight poll/read/write calls to exit so FDs are never recycled mid-syscall.
        _ioIdleEvent.Wait(TimeSpan.FromMilliseconds(500));

        lock (_fdLock)
        {
            if (_wakeWriteFd >= 0)
            {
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

        _helperProcess.Exited -= OnHelperProcessExited;
        try { _helperProcess.WaitForExit(200); } catch { }
        _helperProcess.Dispose();
        _ioIdleEvent.Dispose();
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
