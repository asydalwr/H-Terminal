# H-Terminal Cross-Platform Architecture — البنية المعمارية

**Author:** Hayder Fuad | **Copyright © 2026 Hayder Fuad**

---

## Layered Design Diagram

```mermaid
flowchart TB
    subgraph UI["UI Layer"]
        WinUI["HTerminal.App (WPF / net8.0-windows)"]
        LinuxUI["HTerminal.Linux.App (Avalonia 12 / net8.0)"]
    end

    subgraph Render["Text & Arabic Rendering"]
        WinRender["HTerminal.Rendering (DirectWrite)"]
        LinuxRender["HarfBuzzArabicRenderer (SkiaSharp + HarfBuzzSharp)"]
    end

    subgraph Shared["Platform-Independent Core (net8.0)"]
        Engine["HTerminal.Engine (VTParser / Buffer / TerminalSession)"]
        Arabic["HTerminal.Arabic (UAX #9 Bidi / ArabicUnicode / Clusters)"]
        Config["HTerminal.Configuration (Settings / Themes / SessionRestore)"]
        Services["HTerminal.Services (Profiles / SecurityGuard / UrlDetector / Export)"]
        Plugins["HTerminal.Plugins (PluginManager / IHTerminalPlugin)"]
        Diag["HTerminal.Diagnostics (StructuredLogger / Crash Recovery)"]
        Core["HTerminal.Core (ITerminalPtyProcess / PtyBackendRegistry / AppPaths)"]
    end

    subgraph Backends["OS Backends"]
        WinPty["HTerminal.Platform.Windows (ConPTY / Job Object / Win32)"]
        LinuxPty["HTerminal.Platform.Linux (POSIX openpty / fork / termios / poll)"]
    end

    WinUI --> WinRender
    LinuxUI --> LinuxRender
    WinRender --> Arabic
    LinuxRender --> Arabic
    WinRender --> Engine
    LinuxRender --> Engine
    WinUI --> Shared
    LinuxUI --> Shared
    Engine --> Core
    Services --> Core
    WinUI --> WinPty
    LinuxUI --> LinuxPty
    WinPty --> Core
    LinuxPty --> Core
```

---

## Layer Responsibilities

1. **Core Engine (`HTerminal.Core`):** Shared models (`TerminalCell`, `TerminalColor`, `TerminalProfile`, `TerminalTheme`, `AppSettings`), abstraction interfaces (`ITerminalPtyProcess`, `IShellDiscoveryProvider`, `IPlatformCapabilityProvider`, `PtyBackendRegistry`), metadata (`AppMetadata`), and OS-aware XDG/Windows `AppPaths`.
2. **Terminal Emulator Engine (`HTerminal.Engine`):** VT100/ANSI/xterm-256color/truecolor parser (`VtParser`), scrollback & alternate screen `TerminalBuffer`, DEC/SGR mouse state (`TerminalState`), VT keyboard/paste encoder (`InputEncoder`), and threaded async `TerminalSession`.
3. **Arabic RTL & Bidi Engine (`HTerminal.Arabic`):** Strictly preserves logical characters in buffer cells while resolving visual run order (`BidiEngine`), contextual forms (`ArabicShaper`), and grapheme-cluster-aligned logical range extraction (`VisualLineLayout`).
4. **OS PTY Backends:**
   - **Windows (`HTerminal.Platform.Windows`):** Pseudo Console (`CreatePseudoConsole` / `ResizePseudoConsole`), child process tree teardown via Job Objects, DWM backdrop detection, Windows Registry/PATH shell discovery.
   - **Linux (`HTerminal.Platform.Linux`):** `openpty` (with `libc.so.6`/`libutil.so.1` dynamic load and `posix_openpt` fallback), pre-resolved function-pointer `fork()`/`setsid()`/`ioctl(TIOCSCTTY)`/`execve()`, `termios` `IUTF8`, wakeup self-pipe `poll()`, process-group signaling (`kill(-pgid, sig)`), `/etc/os-release` & `/etc/shells` discovery.
5. **Configuration, Services, Diagnostics, Plugins:** Atomic JSON config persistence, built-in & custom themes, clipboard paste security evaluation, URL sanitization, local JSON-lines diagnostic logger, and `AssemblyLoadContext` extensible plugins.
6. **UI Layers:** Native WPF UI on Windows (`HTerminal.App`) and native Avalonia 12 + SkiaSharp + HarfBuzzSharp UI on Linux (`HTerminal.Linux.App`).
