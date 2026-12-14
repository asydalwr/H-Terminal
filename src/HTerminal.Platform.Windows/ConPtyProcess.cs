// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using HTerminal.Core.Abstractions;
using Microsoft.Win32.SafeHandles;

namespace HTerminal.Platform.Windows;

public sealed class ConPtyStartOptions
{
    public required string CommandLine { get; init; }
    public string? WorkingDirectory { get; init; }
    public IDictionary<string, string>? EnvironmentVariables { get; init; }
    public short Columns { get; init; } = 120;
    public short Rows { get; init; } = 32;
}

/// <summary>
/// Real Windows Pseudo Console (ConPTY) process host with Job Object teardown,
/// UTF-8 pipe streams, resize support, and graceful fallback to redirected
/// standard I/O pipes if ConPTY is unavailable on an older OS build.
/// </summary>
public sealed class ConPtyProcess : ITerminalPtyProcess
{
    private IntPtr _hPC;
    private SafeProcessHandle? _processHandle;
    private IntPtr _hJob;
    private SafeFileHandle? _inPipeWrite;
    private SafeFileHandle? _outPipeRead;
    private readonly ManualResetEvent _disposeEvent = new(false);
    private Process? _fallbackProcess;
    private int _disposedFlag;

    public Stream InputStream { get; }
    public Stream OutputStream { get; }
    public int ProcessId { get; }
    public bool IsConPtyMode { get; }
    public bool IsPtyMode => IsConPtyMode;
    public bool HasExited { get; private set; }
    public int? ExitCode { get; private set; }

    public event EventHandler<int>? Exited;

    private sealed class UnownedProcessWaitHandle : WaitHandle
    {
        public UnownedProcessWaitHandle(IntPtr processHandle)
        {
            SafeWaitHandle = new SafeWaitHandle(processHandle, ownsHandle: false);
        }
    }

    private ConPtyProcess(
        IntPtr hPC,
        SafeProcessHandle processHandle,
        IntPtr hJob,
        SafeFileHandle inPipeWrite,
        SafeFileHandle outPipeRead,
        int processId)
    {
        _hPC = hPC;
        _processHandle = processHandle;
        _hJob = hJob;
        _inPipeWrite = inPipeWrite;
        _outPipeRead = outPipeRead;
        ProcessId = processId;
        IsConPtyMode = true;

        InputStream = new FileStream(inPipeWrite, FileAccess.Write, 4096, isAsync: false);
        OutputStream = new FileStream(outPipeRead, FileAccess.Read, 16384, isAsync: false);

        _ = Task.Run(MonitorProcessExit);
    }

    private ConPtyProcess(Process fallbackProcess)
    {
        _fallbackProcess = fallbackProcess;
        ProcessId = fallbackProcess.Id;
        IsConPtyMode = false;
        InputStream = fallbackProcess.StandardInput.BaseStream;
        var pipe = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.In);
        var sink = new System.IO.Pipes.AnonymousPipeClientStream(System.IO.Pipes.PipeDirection.Out,
            pipe.ClientSafePipeHandle);
        OutputStream = pipe;
        _ = MergeOutputAsync(fallbackProcess, sink);

        fallbackProcess.EnableRaisingEvents = true;
        fallbackProcess.Exited += (_, _) =>
        {
            HasExited = true;
            try { ExitCode = fallbackProcess.ExitCode; } catch { ExitCode = -1; }
            Exited?.Invoke(this, ExitCode ?? -1);
        };
    }

    private static async Task MergeOutputAsync(Process process, Stream sink)
    {
        using (sink)
        using (var gate = new SemaphoreSlim(1))
        {
            async Task Copy(Stream source)
            {
                byte[] block = new byte[8192];
                try
                {
                    int n;
                    while ((n = await source.ReadAsync(block).ConfigureAwait(false)) > 0)
                    {
                        await gate.WaitAsync().ConfigureAwait(false);
                        try { await sink.WriteAsync(block.AsMemory(0, n)).ConfigureAwait(false); }
                        finally { gate.Release(); }
                    }
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            }
            await Task.WhenAll(Copy(process.StandardOutput.BaseStream), Copy(process.StandardError.BaseStream));
        }
    }

    public static ConPtyProcess Start(PtyStartOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Start(new ConPtyStartOptions
        {
            CommandLine = options.CommandLine,
            WorkingDirectory = options.WorkingDirectory,
            EnvironmentVariables = options.EnvironmentVariables,
            Columns = options.Columns,
            Rows = options.Rows
        });
    }

    public static ConPtyProcess Start(ConPtyStartOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.CommandLine))
            throw new ArgumentException("CommandLine cannot be empty.", nameof(options));

        if (!WindowsVersionCompatibility.Current.SupportsConPty)
            return StartFallbackPipeProcess(options);

        return StartConPtyCore(options);
    }

    private static ConPtyProcess StartConPtyCore(ConPtyStartOptions options)
    {
        var sa = new NativeMethods.SECURITY_ATTRIBUTES
        {
            nLength = Marshal.SizeOf<NativeMethods.SECURITY_ATTRIBUTES>(),
            bInheritHandle = false
        };

        if (!NativeMethods.CreatePipe(out var inPipeRead, out var inPipeWrite, ref sa, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to create ConPTY input pipe.");

        if (!NativeMethods.CreatePipe(out var outPipeRead, out var outPipeWrite, ref sa, 0))
        {
            inPipeRead.Dispose();
            inPipeWrite.Dispose();
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to create ConPTY output pipe.");
        }

        var size = new NativeMethods.COORD
        {
            X = Math.Max((short)2, options.Columns),
            Y = Math.Max((short)2, options.Rows)
        };

        int hr = NativeMethods.CreatePseudoConsole(size, inPipeRead, outPipeWrite, 0, out var hPC);
        // ConPTY duplicates the console-side pipe handles; close our copies immediately.
        inPipeRead.Dispose();
        outPipeWrite.Dispose();

        if (hr != 0 || hPC == IntPtr.Zero)
        {
            inPipeWrite.Dispose();
            outPipeRead.Dispose();
            throw new Win32Exception(hr, $"CreatePseudoConsole failed with HRESULT 0x{hr:X8}.");
        }

        IntPtr attrList = IntPtr.Zero;
        IntPtr envBlock = IntPtr.Zero;
        try
        {
            IntPtr listSize = IntPtr.Zero;
            NativeMethods.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref listSize);
            attrList = Marshal.AllocHGlobal(listSize);

            if (!NativeMethods.InitializeProcThreadAttributeList(attrList, 1, 0, ref listSize))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList failed.");

            if (!NativeMethods.UpdateProcThreadAttribute(
                attrList,
                0,
                (IntPtr)NativeMethods.PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE,
                hPC,
                (IntPtr)IntPtr.Size,
                IntPtr.Zero,
                IntPtr.Zero))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute(PSEUDOCONSOLE) failed.");
            }

            // STARTF_USESTDHANDLES with zeroed hStd* handles prevents the child from inheriting
            // the parent's console/redirected handles and forces attachment to the PseudoConsole.
            var startupInfo = new NativeMethods.STARTUPINFOEX
            {
                StartupInfo = new NativeMethods.STARTUPINFO
                {
                    cb = Marshal.SizeOf<NativeMethods.STARTUPINFOEX>(),
                    dwFlags = NativeMethods.STARTF_USESTDHANDLES,
                    hStdInput = IntPtr.Zero,
                    hStdOutput = IntPtr.Zero,
                    hStdError = IntPtr.Zero
                },
                lpAttributeList = attrList
            };

            string? workingDir = ResolveWorkingDirectory(options.WorkingDirectory);
            envBlock = BuildUnicodeEnvironmentBlock(options.EnvironmentVariables);
            char[] mutableCmdLine = (options.CommandLine + '\0').ToCharArray();

            uint flags = NativeMethods.EXTENDED_STARTUPINFO_PRESENT | NativeMethods.CREATE_UNICODE_ENVIRONMENT;
            bool created = NativeMethods.CreateProcessW(
                lpApplicationName: null,
                lpCommandLine: mutableCmdLine,
                lpProcessAttributes: IntPtr.Zero,
                lpThreadAttributes: IntPtr.Zero,
                bInheritHandles: false,
                dwCreationFlags: flags,
                lpEnvironment: envBlock,
                lpCurrentDirectory: workingDir,
                lpStartupInfo: ref startupInfo,
                lpProcessInformation: out var procInfo);

            if (!created)
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"CreateProcessW failed for '{options.CommandLine}'.");

            var processHandle = new SafeProcessHandle(procInfo.hProcess, ownsHandle: true);
            if (procInfo.hThread != IntPtr.Zero)
                NativeMethods.CloseHandle(procInfo.hThread);

            // Bind child process tree to a Job Object so closing H-Terminal never leaves orphan shells.
            IntPtr hJob = CreateKillOnCloseJob(procInfo.hProcess);

            return new ConPtyProcess(
                hPC,
                processHandle,
                hJob,
                inPipeWrite,
                outPipeRead,
                procInfo.dwProcessId);
        }
        catch
        {
            NativeMethods.ClosePseudoConsole(hPC);
            inPipeWrite.Dispose();
            outPipeRead.Dispose();
            throw;
        }
        finally
        {
            if (attrList != IntPtr.Zero)
            {
                NativeMethods.DeleteProcThreadAttributeList(attrList);
                Marshal.FreeHGlobal(attrList);
            }
            if (envBlock != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(envBlock);
            }
        }
    }

    private static IntPtr CreateKillOnCloseJob(IntPtr hProcess)
    {
        IntPtr hJob = NativeMethods.CreateJobObjectW(IntPtr.Zero, null);
        if (hJob == IntPtr.Zero)
            return IntPtr.Zero;

        var info = new NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = NativeMethods.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;

        if (NativeMethods.SetInformationJobObject(
            hJob,
            NativeMethods.JobObjectExtendedLimitInformation,
            ref info,
            (uint)Marshal.SizeOf<NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
        {
            NativeMethods.AssignProcessToJobObject(hJob, hProcess);
        }

        return hJob;
    }

    private static ConPtyProcess StartFallbackPipeProcess(ConPtyStartOptions options)
    {
        var (fileName, args) = SplitCommandLine(options.CommandLine);
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = args,
            WorkingDirectory = ResolveWorkingDirectory(options.WorkingDirectory) ?? Environment.CurrentDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false)
        };

        if (options.EnvironmentVariables is not null)
        {
            foreach (var kvp in options.EnvironmentVariables)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                    psi.Environment[kvp.Key] = kvp.Value;
            }
        }

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start fallback shell process.");
        return new ConPtyProcess(proc);
    }

    public void Resize(short columns, short rows)
    {
        if (Volatile.Read(ref _disposedFlag) != 0 || !IsConPtyMode || _hPC == IntPtr.Zero)
            return;

        var size = new NativeMethods.COORD
        {
            X = Math.Max((short)2, columns),
            Y = Math.Max((short)2, rows)
        };
        _ = NativeMethods.ResizePseudoConsole(_hPC, size);
    }

    public void ClosePseudoConsoleHandle()
    {
        var hpc = Interlocked.Exchange(ref _hPC, IntPtr.Zero);
        if (hpc != IntPtr.Zero)
        {
            NativeMethods.ClosePseudoConsole(hpc);
        }
    }

    public void SendSignal(PtySignal signal)
    {
        if (Volatile.Read(ref _disposedFlag) != 0)
            return;

        switch (signal)
        {
            case PtySignal.Interrupt:
            case PtySignal.Break:
                try
                {
                    InputStream.WriteByte(0x03);
                    InputStream.Flush();
                }
                catch { }
                break;
            case PtySignal.Quit:
            case PtySignal.Terminate:
            case PtySignal.Kill:
                Terminate();
                break;
        }
    }

    public void Terminate()
    {
        if (IsConPtyMode)
        {
            if (_hJob != IntPtr.Zero && NativeMethods.TerminateJobObject(_hJob, 1))
                return;

            if (_processHandle is not null && !_processHandle.IsInvalid && !_processHandle.IsClosed)
            {
                bool refAdded = false;
                try
                {
                    _processHandle.DangerousAddRef(ref refAdded);
                    _ = NativeMethods.TerminateProcess(_processHandle.DangerousGetHandle(), 1);
                }
                catch { }
                finally
                {
                    if (refAdded) _processHandle.DangerousRelease();
                }
            }
        }
        else if (_fallbackProcess is not null && !_fallbackProcess.HasExited)
        {
            try { _fallbackProcess.Kill(entireProcessTree: true); } catch { }
        }
    }

    private void MonitorProcessExit()
    {
        if (_processHandle is null || _processHandle.IsInvalid)
            return;

        bool refAdded = false;
        try
        {
            _processHandle.DangerousAddRef(ref refAdded);
            IntPtr rawHandle = _processHandle.DangerousGetHandle();
            using var procWait = new UnownedProcessWaitHandle(rawHandle);
            int idx = WaitHandle.WaitAny([procWait, _disposeEvent]);
            if (idx == 0 && Volatile.Read(ref _disposedFlag) == 0)
            {
                int code = 0;
                if (NativeMethods.GetExitCodeProcess(rawHandle, out uint rawCode))
                    code = unchecked((int)rawCode);

                HasExited = true;
                ExitCode = code;
                Exited?.Invoke(this, code);
            }
        }
        catch { }
        finally
        {
            if (refAdded)
                _processHandle.DangerousRelease();
        }
    }

    private static string? ResolveWorkingDirectory(string? rawDir)
    {
        if (string.IsNullOrWhiteSpace(rawDir))
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        string expanded = Environment.ExpandEnvironmentVariables(rawDir);
        return Directory.Exists(expanded)
            ? expanded
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private static IntPtr BuildUnicodeEnvironmentBlock(IDictionary<string, string>? overrides)
    {
        var merged = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string k && entry.Value is string v && !string.IsNullOrEmpty(k))
                merged[k] = v;
        }

        // Standard terminal identity variables
        merged["TERM"] = "xterm-256color";
        merged["COLORTERM"] = "truecolor";
        merged["TERM_PROGRAM"] = "H-Terminal";
        merged["WT_SESSION"] = Guid.NewGuid().ToString();

        if (overrides is not null)
        {
            foreach (var kvp in overrides)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Key.Contains('=') || kvp.Key.Contains('\0'))
                    continue;
                merged[kvp.Key.Trim()] = Environment.ExpandEnvironmentVariables(kvp.Value.Replace("\0", string.Empty));
            }
        }

        var sb = new StringBuilder();
        foreach (var kvp in merged)
        {
            sb.Append(kvp.Key).Append('=').Append(kvp.Value).Append('\0');
        }
        sb.Append('\0');

        byte[] bytes = Encoding.Unicode.GetBytes(sb.ToString());
        IntPtr ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return ptr;
    }

    private static (string FileName, string Arguments) SplitCommandLine(string commandLine)
    {
        string trimmed = commandLine.Trim();
        if (trimmed.StartsWith('"'))
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
                return (trimmed[1..endQuote], trimmed[(endQuote + 1)..].Trim());
        }

        int space = trimmed.IndexOf(' ');
        return space > 0 ? (trimmed[..space], trimmed[(space + 1)..].Trim()) : (trimmed, string.Empty);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _disposeEvent.Set();

        // Terminate child process tree first if still running so pipes don't block shutdown.
        if (!HasExited)
            Terminate();

        try { InputStream.Dispose(); } catch { }

        // ClosePseudoConsole while output pipe is still valid or drainable, then cancel pending I/O.
        if (_outPipeRead is not null && !_outPipeRead.IsInvalid && !_outPipeRead.IsClosed)
        {
            try { NativeMethods.CancelIoEx(_outPipeRead, IntPtr.Zero); } catch { }
        }

        ClosePseudoConsoleHandle();

        try { OutputStream.Dispose(); } catch { }

        if (_hJob != IntPtr.Zero)
        {
            NativeMethods.CloseHandle(_hJob);
            _hJob = IntPtr.Zero;
        }

        _processHandle?.Dispose();
        _inPipeWrite?.Dispose();
        _outPipeRead?.Dispose();
        _fallbackProcess?.Dispose();
        _disposeEvent.Dispose();
    }
}
