# Terminal Engine & PTY Architecture — محرك المحاكاة الطرفية وPTY

**Author:** Hayder Fuad | **Copyright © 2026 Hayder Fuad**

---

## 1. VT / ANSI Emulation (`HTerminal.Engine`)

- **Parser (`VtParser`):** Streaming stateful VT100/VT220/xterm parser supporting incremental UTF-8 multi-byte decoding (even across buffer read chunk boundaries for Arabic & Emoji!), SGR attributes (`Bold`, `Dim`, `Italic`, `Underline`, `DoubleUnderline`, `Strikethrough`, `Reverse`, `Hidden`), 16/256-color and 24-bit TrueColor (`38;2;R;G;B`), DEC Private Modes (`?1` Application Cursor Keys, `?25` Cursor Visible, `?1000/?1006` SGR Mouse Tracking, `?1049` Alternate Screen Buffer for `vim`/`htop`/`less`/`nano`, `?2004` Bracketed Paste Mode), OSC 0/2 Window Title, OSC 7 CWD reporting, and OSC 8 Hyperlinks.
- **Buffer (`TerminalBuffer`):** Circular scrollback buffer (`ScrollbackLines` configurable up to 100,000 lines) + alternate screen buffer + line revision stamps (`Revision`) powering LRU glyph caching in both DirectWrite and HarfBuzz renderers.

## 2. Windows ConPTY Backend (`HTerminal.Platform.Windows`)

- Uses Win32 `CreatePseudoConsole`, `ResizePseudoConsole`, `ClosePseudoConsole`, `InitializeProcThreadAttributeList`, and `PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE`.
- Binds child process trees to a Win32 `Job Object` (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`) so closing tabs cleans up nested children deterministically.
- Falls back gracefully to redirected UTF-8 pipes when executed on pre-18362 Windows builds without ConPTY.

## 3. Linux POSIX PTY Backend (`HTerminal.Platform.Linux`)

- **Dynamic Symbol Resolution (`LinuxNativeMethods`):** Resolves `openpty` dynamically across both `libc.so.6` (`glibc >= 2.34`) and `libutil.so.1` (`glibc < 2.34`), with a portable POSIX-2008 `posix_openpt` + `grantpt` + `unlockpt` + `ptsname_r` fallback.
- **Zero-Allocation `fork()` -> `execve()` Safety:** Resolves executable `PATH`, marshals `argv`, `envp` (`TERM=xterm-256color`, `COLORTERM=truecolor`, `TERM_PROGRAM=H-Terminal`, UTF-8 `LANG`), and working directory **before** `fork()`, then executes strictly pre-prepared raw unmanaged function pointers (`close`, `setsid`, `ioctl(TIOCSCTTY)`, `dup2`, `chdir`, `execve`, `_exit`) in the forked child to eliminate multi-threaded CLR `malloc`/JIT lock hazards.
- **Termios & Async `poll()`:** Enables `IUTF8` (`0x4000`) on slave `termios.c_iflag` for clean multi-byte UTF-8 backspace erasing; reads/writes master FD asynchronously via non-blocking `poll()` paired with a self-pipe wakeup FD for instant deadlock-free disposal; resizes cleanly via `ioctl(TIOCSWINSZ)`.
- **Process Group Signaling:** Reads foreground process group via `tcgetpgrp` and delivers `SIGINT`/`SIGQUIT`/`SIGHUP`/`SIGTERM`/`SIGKILL` across `-pgid`.
