// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace HTerminal.Platform.Linux;

/// <summary>
/// Safe Linux POSIX bindings for x86_64 and ARM64 using proper errno capture,
/// O_CLOEXEC descriptors, and volatile double-checked initialization.
/// Process spawning is delegated to .NET's native Process.Start + hterminal-pty-helper
/// so managed code never calls fork() inside a multithreaded CLR.
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe class LinuxNativeMethods
{
    public const int O_RDWR = 0x0002;
    public const int O_NONBLOCK = 0x0800; // Linux x86_64 and aarch64
    public const int O_NOCTTY = 0x0100;   // Linux x86_64 and aarch64
    public const int O_CLOEXEC = 0x80000; // Linux x86_64 and aarch64
    public const int F_GETFL = 3;
    public const int F_SETFL = 4;
    public const int F_GETFD = 1;
    public const int F_SETFD = 2;
    public const int FD_CLOEXEC = 1;

    public const int X_OK = 1;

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
    private static int _resolved; // accessed via Volatile.Read/Write for ARM64 safety

    private static delegate* unmanaged[Cdecl]<int*> _errnoLocation;
    private static delegate* unmanaged[Cdecl]<int, int> _posixOpenpt;
    private static delegate* unmanaged[Cdecl]<int, int> _grantpt;
    private static delegate* unmanaged[Cdecl]<int, int> _unlockpt;
    private static delegate* unmanaged[Cdecl]<int, byte*, nuint, int> _ptsnameR;
    private static delegate* unmanaged[Cdecl]<int, int> _close;
    private static delegate* unmanaged[Cdecl]<int, ulong, IntPtr, int> _ioctl;
    private static delegate* unmanaged[Cdecl]<int*, int, int> _pipe2;
    private static delegate* unmanaged[Cdecl]<int*, int> _pipe;
    private static delegate* unmanaged[Cdecl]<int, int, int, int> _fcntl;
    private static delegate* unmanaged[Cdecl]<PollFd*, nuint, int, int> _poll;
    private static delegate* unmanaged[Cdecl]<int, byte*, nuint, nint> _read;
    private static delegate* unmanaged[Cdecl]<int, byte*, nuint, nint> _write;
    private static delegate* unmanaged[Cdecl]<int, int, int> _kill;
    private static delegate* unmanaged[Cdecl]<int, int> _tcgetpgrp;
    private static delegate* unmanaged[Cdecl]<byte*, int, int> _access;
    private static delegate* unmanaged[Cdecl]<uint> _geteuid;

    public static void EnsureInitialized()
    {
        if (Volatile.Read(ref _resolved) != 0)
            return;

        lock (InitLock)
        {
            if (Volatile.Read(ref _resolved) != 0)
                return;

            IntPtr libc = LoadFirstLibrary(["libc.so.6", "libc.so", "libc"]);
            if (libc == IntPtr.Zero)
                throw new PlatformNotSupportedException("Failed to load Linux C library (libc.so.6 / libc.so).");

            _errnoLocation = (delegate* unmanaged[Cdecl]<int*>)TryExport(libc, "__errno_location");
            _posixOpenpt = (delegate* unmanaged[Cdecl]<int, int>)GetRequiredExport(libc, "posix_openpt");
            _grantpt = (delegate* unmanaged[Cdecl]<int, int>)GetRequiredExport(libc, "grantpt");
            _unlockpt = (delegate* unmanaged[Cdecl]<int, int>)GetRequiredExport(libc, "unlockpt");
            _ptsnameR = (delegate* unmanaged[Cdecl]<int, byte*, nuint, int>)GetRequiredExport(libc, "ptsname_r");
            _close = (delegate* unmanaged[Cdecl]<int, int>)GetRequiredExport(libc, "close");
            _ioctl = (delegate* unmanaged[Cdecl]<int, ulong, IntPtr, int>)GetRequiredExport(libc, "ioctl");
            _pipe2 = (delegate* unmanaged[Cdecl]<int*, int, int>)TryExport(libc, "pipe2");
            _pipe = (delegate* unmanaged[Cdecl]<int*, int>)GetRequiredExport(libc, "pipe");
            _fcntl = (delegate* unmanaged[Cdecl]<int, int, int, int>)GetRequiredExport(libc, "fcntl");
            _poll = (delegate* unmanaged[Cdecl]<PollFd*, nuint, int, int>)GetRequiredExport(libc, "poll");
            _read = (delegate* unmanaged[Cdecl]<int, byte*, nuint, nint>)GetRequiredExport(libc, "read");
            _write = (delegate* unmanaged[Cdecl]<int, byte*, nuint, nint>)GetRequiredExport(libc, "write");
            _kill = (delegate* unmanaged[Cdecl]<int, int, int>)GetRequiredExport(libc, "kill");
            _tcgetpgrp = (delegate* unmanaged[Cdecl]<int, int>)TryExport(libc, "tcgetpgrp");
            _access = (delegate* unmanaged[Cdecl]<byte*, int, int>)TryExport(libc, "access");
            _geteuid = (delegate* unmanaged[Cdecl]<uint>)TryExport(libc, "geteuid");

            Volatile.Write(ref _resolved, 1);
        }
    }

    public static int GetErrno()
    {
        if (Volatile.Read(ref _resolved) == 0 || _errnoLocation == null)
            return Marshal.GetLastPInvokeError();
        return *_errnoLocation();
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

    public static bool OpenMasterPty(out int masterFd, out string slavePtsPath, Winsize initialSize, out int errorCode)
    {
        EnsureInitialized();
        masterFd = -1;
        slavePtsPath = string.Empty;
        errorCode = 0;

        int master = _posixOpenpt(O_RDWR | O_NOCTTY | O_CLOEXEC);
        if (master < 0)
        {
            errorCode = GetErrno();
            return false;
        }

        // Belt-and-suspenders FD_CLOEXEC and O_NONBLOCK.
        _ = SetCloseOnExec(master);

        if (_grantpt(master) != 0 || _unlockpt(master) != 0)
        {
            errorCode = GetErrno();
            _close(master);
            return false;
        }

        byte* nameBuf = stackalloc byte[256];
        new Span<byte>(nameBuf, 256).Clear();
        if (_ptsnameR(master, nameBuf, 256) != 0)
        {
            errorCode = GetErrno();
            _close(master);
            return false;
        }

        int len = 0;
        while (len < 256 && nameBuf[len] != 0)
            len++;
        string path = Encoding.UTF8.GetString(nameBuf, len);
        if (string.IsNullOrEmpty(path))
        {
            errorCode = EIO;
            _close(master);
            return false;
        }

        _ = _ioctl(master, TIOCSWINSZ, (IntPtr)(&initialSize));
        _ = SetNonBlocking(master);

        masterFd = master;
        slavePtsPath = path;
        return true;
    }

    public static int CreateWakePipe(int* fds)
    {
        EnsureInitialized();
        if (_pipe2 != null)
            return _pipe2(fds, O_CLOEXEC | O_NONBLOCK);

        int res = _pipe(fds);
        if (res == 0)
        {
            _ = SetCloseOnExec(fds[0]);
            _ = SetCloseOnExec(fds[1]);
            _ = SetNonBlocking(fds[0]);
            _ = SetNonBlocking(fds[1]);
        }
        return res;
    }

    public static int SetCloseOnExec(int fd)
    {
        EnsureInitialized();
        int flags = _fcntl(fd, F_GETFD, 0);
        if (flags < 0)
            return -1;
        return _fcntl(fd, F_SETFD, flags | FD_CLOEXEC);
    }

    public static int SetNonBlocking(int fd)
    {
        EnsureInitialized();
        int flags = _fcntl(fd, F_GETFL, 0);
        if (flags < 0)
            return -1;
        return _fcntl(fd, F_SETFL, flags | O_NONBLOCK);
    }

    public static bool IsExecutableFile(string path)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(path) || Directory.Exists(path) || !File.Exists(path))
            return false;

        if (_access == null)
            return true;

        byte[] utf8 = Encoding.UTF8.GetBytes(path + "\0");
        fixed (byte* p = utf8)
            return _access(p, X_OK) == 0;
    }

    public static int Close(int fd)
    {
        EnsureInitialized();
        return _close(fd);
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
        int termSig = status & 0x7F;
        if (termSig == 0)
            return (status >> 8) & 0xFF;

        return 128 + termSig;
    }
}
