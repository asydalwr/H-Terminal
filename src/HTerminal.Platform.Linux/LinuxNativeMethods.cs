// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace HTerminal.Platform.Linux;

/// <summary>
/// Safe Linux POSIX P/Invoke and raw function-pointer bindings for x86_64 and ARM64.
/// Uses pre-resolved native function pointers so fork()-to-execve() performs zero CLR transitions.
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe class LinuxNativeMethods
{
    public const int O_RDWR = 0x0002;
    public const int O_NONBLOCK = 0x0800; // Note: 0x0800 on Linux x86_64 and aarch64
    public const int O_NOCTTY = 0x0100;   // Note: 0x0100 on Linux x86_64 and aarch64
    public const int F_GETFL = 3;
    public const int F_SETFL = 4;

    public const int STDIN_FILENO = 0;
    public const int STDOUT_FILENO = 1;
    public const int STDERR_FILENO = 2;

    public const ulong TIOCSCTTY = 0x540E;
    public const ulong TIOCGWINSZ = 0x5413;
    public const ulong TIOCSWINSZ = 0x5414;

    public const int TCSANOW = 0;
    public const uint IUTF8 = 0x00004000;

    public const short POLLIN = 0x0001;
    public const short POLLOUT = 0x0004;
    public const short POLLERR = 0x0008;
    public const short POLLHUP = 0x0010;
    public const short POLLNVAL = 0x0020;

    public const int EINTR = 4;
    public const int EIO = 5;
    public const int EAGAIN = 11;
    public const int ECHILD = 10;

    public const int SIGHUP = 1;
    public const int SIGINT = 2;
    public const int SIGQUIT = 3;
    public const int SIGKILL = 9;
    public const int SIGTERM = 15;
    public const int SIGWINCH = 28;

    public const int WNOHANG = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct Winsize
    {
        public ushort ws_row;
        public ushort ws_col;
        public ushort ws_xpixel;
        public ushort ws_ypixel;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd
    {
        public int fd;
        public short events;
        public short revents;
    }

    private static readonly object InitLock = new();
    private static bool _resolved;

    // Pre-resolved async-signal-safe function pointers for zero-allocation child setup after fork().
    private static delegate* unmanaged[Cdecl]<int*, int*, IntPtr, IntPtr, Winsize*, int> _openpty;
    private static delegate* unmanaged[Cdecl]<int, int> _posixOpenpt;
    private static delegate* unmanaged[Cdecl]<int, int> _grantpt;
    private static delegate* unmanaged[Cdecl]<int, int> _unlockpt;
    private static delegate* unmanaged[Cdecl]<int, byte*, nuint, int> _ptsnameR;
    private static delegate* unmanaged[Cdecl]<byte*, int, int> _open2;
    private static delegate* unmanaged[Cdecl]<int> _fork;
    private static delegate* unmanaged[Cdecl]<int> _setsid;
    private static delegate* unmanaged[Cdecl]<int, int, int> _dup2;
    private static delegate* unmanaged[Cdecl]<int, int> _close;
    private static delegate* unmanaged[Cdecl]<int, ulong, IntPtr, int> _ioctl;
    private static delegate* unmanaged[Cdecl]<IntPtr, int> _chdir;
    private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr*, IntPtr*, int> _execve;
    private static delegate* unmanaged[Cdecl]<int, void> __exit;
    private static delegate* unmanaged[Cdecl]<int*, int> _pipe;
    private static delegate* unmanaged[Cdecl]<int, int, int, int> _fcntl;
    private static delegate* unmanaged[Cdecl]<PollFd*, nuint, int, int> _poll;
    private static delegate* unmanaged[Cdecl]<int, byte*, nuint, nint> _read;
    private static delegate* unmanaged[Cdecl]<int, byte*, nuint, nint> _write;
    private static delegate* unmanaged[Cdecl]<int, int, int> _kill;
    private static delegate* unmanaged[Cdecl]<int, int*, int, int> _waitpid;
    private static delegate* unmanaged[Cdecl]<int, byte*, int> _tcgetattr;
    private static delegate* unmanaged[Cdecl]<int, int, byte*, int> _tcsetattr;
    private static delegate* unmanaged[Cdecl]<int, int> _tcgetpgrp;
    private static delegate* unmanaged[Cdecl]<uint> _geteuid;

    public static void EnsureInitialized()
    {
        if (_resolved)
            return;

        lock (InitLock)
        {
            if (_resolved)
                return;

            IntPtr libc = LoadFirstLibrary(["libc.so.6", "libc"]);
            if (libc == IntPtr.Zero)
                throw new PlatformNotSupportedException("Failed to load Linux C library (libc.so.6).");

            IntPtr libutil = LoadFirstLibrary(["libutil.so.1", "libutil"]);

            // On glibc >= 2.34 openpty is in libc.so.6; on older distros it lives in libutil.so.1.
            if (!NativeLibrary.TryGetExport(libc, "openpty", out IntPtr openptySym) && libutil != IntPtr.Zero)
                NativeLibrary.TryGetExport(libutil, "openpty", out openptySym);

            _openpty = (delegate* unmanaged[Cdecl]<int*, int*, IntPtr, IntPtr, Winsize*, int>)openptySym;
            _posixOpenpt = (delegate* unmanaged[Cdecl]<int, int>)TryExport(libc, "posix_openpt");
            _grantpt = (delegate* unmanaged[Cdecl]<int, int>)TryExport(libc, "grantpt");
            _unlockpt = (delegate* unmanaged[Cdecl]<int, int>)TryExport(libc, "unlockpt");
            _ptsnameR = (delegate* unmanaged[Cdecl]<int, byte*, nuint, int>)TryExport(libc, "ptsname_r");
            _open2 = (delegate* unmanaged[Cdecl]<byte*, int, int>)GetRequiredExport(libc, "open");
            _fork = (delegate* unmanaged[Cdecl]<int>)GetRequiredExport(libc, "fork");
            _setsid = (delegate* unmanaged[Cdecl]<int>)GetRequiredExport(libc, "setsid");
            _dup2 = (delegate* unmanaged[Cdecl]<int, int, int>)GetRequiredExport(libc, "dup2");
            _close = (delegate* unmanaged[Cdecl]<int, int>)GetRequiredExport(libc, "close");
            _ioctl = (delegate* unmanaged[Cdecl]<int, ulong, IntPtr, int>)GetRequiredExport(libc, "ioctl");
            _chdir = (delegate* unmanaged[Cdecl]<IntPtr, int>)GetRequiredExport(libc, "chdir");
            _execve = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr*, IntPtr*, int>)GetRequiredExport(libc, "execve");
            __exit = (delegate* unmanaged[Cdecl]<int, void>)GetRequiredExport(libc, "_exit");
            _pipe = (delegate* unmanaged[Cdecl]<int*, int>)GetRequiredExport(libc, "pipe");
            _fcntl = (delegate* unmanaged[Cdecl]<int, int, int, int>)GetRequiredExport(libc, "fcntl");
            _poll = (delegate* unmanaged[Cdecl]<PollFd*, nuint, int, int>)GetRequiredExport(libc, "poll");
            _read = (delegate* unmanaged[Cdecl]<int, byte*, nuint, nint>)GetRequiredExport(libc, "read");
            _write = (delegate* unmanaged[Cdecl]<int, byte*, nuint, nint>)GetRequiredExport(libc, "write");
            _kill = (delegate* unmanaged[Cdecl]<int, int, int>)GetRequiredExport(libc, "kill");
            _waitpid = (delegate* unmanaged[Cdecl]<int, int*, int, int>)GetRequiredExport(libc, "waitpid");
            _tcgetattr = (delegate* unmanaged[Cdecl]<int, byte*, int>)GetRequiredExport(libc, "tcgetattr");
            _tcsetattr = (delegate* unmanaged[Cdecl]<int, int, byte*, int>)GetRequiredExport(libc, "tcsetattr");
            _tcgetpgrp = (delegate* unmanaged[Cdecl]<int, int>)TryExport(libc, "tcgetpgrp");
            _geteuid = (delegate* unmanaged[Cdecl]<uint>)TryExport(libc, "geteuid");

            // Pre-JIT the post-fork async-signal-safe child routine before any fork occurs.
            var childMethod = typeof(LinuxNativeMethods).GetMethod(
                nameof(RunChildSetupAndExec),
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (childMethod is not null)
                RuntimeHelpers.PrepareMethod(childMethod.MethodHandle);

            _resolved = true;
        }
    }

    private static IntPtr LoadFirstLibrary(string[] candidates)
    {
        foreach (string name in candidates)
        {
            if (NativeLibrary.TryLoad(name, out IntPtr handle))
                return handle;
        }
        return IntPtr.Zero;
    }

    private static IntPtr TryExport(IntPtr handle, string name)
        => NativeLibrary.TryGetExport(handle, name, out IntPtr sym) ? sym : IntPtr.Zero;

    private static IntPtr GetRequiredExport(IntPtr handle, string name)
        => NativeLibrary.TryGetExport(handle, name, out IntPtr sym)
            ? sym
            : throw new EntryPointNotFoundException($"Required POSIX symbol '{name}' was not found in libc.");

    public static bool OpenPty(out int masterFd, out int slaveFd, Winsize initialSize)
    {
        EnsureInitialized();
        int master = -1;
        int slave = -1;

        if (_openpty != null)
        {
            if (_openpty(&master, &slave, IntPtr.Zero, IntPtr.Zero, &initialSize) == 0)
            {
                masterFd = master;
                slaveFd = slave;
                EnableUtf8InputFlag(slaveFd);
                return true;
            }
        }

        // Portable POSIX-2008 fallback (works even if openpty/libutil are absent).
        if (_posixOpenpt != null && _grantpt != null && _unlockpt != null && _ptsnameR != null)
        {
            master = _posixOpenpt(O_RDWR | O_NOCTTY);
            if (master >= 0)
            {
                if (_grantpt(master) == 0 && _unlockpt(master) == 0)
                {
                    byte* nameBuf = stackalloc byte[256];
                    if (_ptsnameR(master, nameBuf, 256) == 0)
                    {
                        slave = _open2(nameBuf, O_RDWR | O_NOCTTY);
                        if (slave >= 0)
                        {
                            _ioctl(slave, TIOCSWINSZ, (IntPtr)(&initialSize));
                            EnableUtf8InputFlag(slave);
                            masterFd = master;
                            slaveFd = slave;
                            return true;
                        }
                    }
                }
                _close(master);
            }
        }

        masterFd = -1;
        slaveFd = -1;
        return false;
    }

    private static void EnableUtf8InputFlag(int slaveFd)
    {
        if (_tcgetattr == null || _tcsetattr == null)
            return;

        // Allocate oversized 128-byte scratch buffer so glibc termios tail layout never overflows.
        byte* termiosBuf = stackalloc byte[128];
        new Span<byte>(termiosBuf, 128).Clear();
        if (_tcgetattr(slaveFd, termiosBuf) == 0)
        {
            uint* cIflag = (uint*)termiosBuf;
            *cIflag |= IUTF8;
            _tcsetattr(slaveFd, TCSANOW, termiosBuf);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    private static void RunChildSetupAndExec(
        int masterFd,
        int slaveFd,
        IntPtr workingDirUtf8,
        IntPtr execPathUtf8,
        IntPtr* argvPtr,
        IntPtr* envpPtr)
    {
        _close(masterFd);
        _setsid();
        _ioctl(slaveFd, TIOCSCTTY, IntPtr.Zero);
        _dup2(slaveFd, STDIN_FILENO);
        _dup2(slaveFd, STDOUT_FILENO);
        _dup2(slaveFd, STDERR_FILENO);

        if (slaveFd > STDERR_FILENO)
            _close(slaveFd);

        if (workingDirUtf8 != IntPtr.Zero)
            _ = _chdir(workingDirUtf8);

        _ = _execve(execPathUtf8, argvPtr, envpPtr);
        __exit(127);
    }

    public static int ForkAndExecPtyChild(
        int masterFd,
        int slaveFd,
        IntPtr workingDirUtf8,
        IntPtr execPathUtf8,
        IntPtr* argvPtr,
        IntPtr* envpPtr)
    {
        EnsureInitialized();
        int pid = _fork();
        if (pid == 0)
        {
            RunChildSetupAndExec(masterFd, slaveFd, workingDirUtf8, execPathUtf8, argvPtr, envpPtr);
        }
        return pid;
    }

    public static int Close(int fd)
    {
        EnsureInitialized();
        return _close(fd);
    }

    public static int CreatePipe(int* fds)
    {
        EnsureInitialized();
        return _pipe(fds);
    }

    public static int SetNonBlocking(int fd)
    {
        EnsureInitialized();
        int flags = _fcntl(fd, F_GETFL, 0);
        if (flags < 0)
            return -1;
        return _fcntl(fd, F_SETFL, flags | O_NONBLOCK);
    }

    public static int IoctlWinsize(int fd, Winsize size)
    {
        EnsureInitialized();
        return _ioctl(fd, TIOCSWINSZ, (IntPtr)(&size));
    }

    public static int Poll(PollFd* fds, int count, int timeoutMs)
    {
        EnsureInitialized();
        return _poll(fds, (nuint)count, timeoutMs);
    }

    public static nint Read(int fd, byte* buf, int count)
    {
        EnsureInitialized();
        return _read(fd, buf, (nuint)count);
    }

    public static nint Write(int fd, byte* buf, int count)
    {
        EnsureInitialized();
        return _write(fd, buf, (nuint)count);
    }

    public static int Kill(int pid, int sig)
    {
        EnsureInitialized();
        return _kill(pid, sig);
    }

    public static int WaitPid(int pid, out int status, int options)
    {
        EnsureInitialized();
        int st = 0;
        int res = _waitpid(pid, &st, options);
        status = st;
        return res;
    }

    public static int TcGetPgrp(int fd)
    {
        EnsureInitialized();
        return _tcgetpgrp != null ? _tcgetpgrp(fd) : -1;
    }

    public static uint GetEuid()
    {
        EnsureInitialized();
        return _geteuid != null ? _geteuid() : 1000u;
    }

    public static int DecodeWaitExitCode(int status)
    {
        // Linux wait status encoding (identical across x86_64 and arm64):
        // WTERMSIG = status & 0x7f; WIFEXITED = (WTERMSIG == 0); WEXITSTATUS = (status >> 8) & 0xff.
        int termSig = status & 0x7F;
        if (termSig == 0)
            return (status >> 8) & 0xFF;

        return 128 + termSig;
    }
}
