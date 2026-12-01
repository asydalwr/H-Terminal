# Changelog — سجل التغييرات

## [2.0.0] - 2026-12-01 — Cross-Platform Linux & Upgraded Windows Release

### Added (Linux Edition & Cross-Platform Core)
- **Abstracted PTY & Platform Architecture (`HTerminal.Core`):** Introduced `ITerminalPtyProcess`, `IShellDiscoveryProvider`, `IPlatformCapabilityProvider`, `PtyBackendRegistry`, `AppPaths` (XDG on Linux, AppData on Windows), and centralized `AppMetadata`.
- **Native Linux POSIX PTY Backend (`HTerminal.Platform.Linux`):** Implemented `openpty`/`posix_openpt` allocation, zero-allocation pre-resolved `fork()` + `setsid()` + `TIOCSCTTY` + `execve()`, `termios` `IUTF8` enablement, `poll`-driven async streams with wakeup self-pipe, `TIOCSWINSZ` resize, process-group signal dispatch, `/etc/os-release` detection for 15 distributions, and `/etc/shells` discovery (`bash`, `zsh`, `fish`, `dash`, `sh`, `nu`, `pwsh`).
- **Linux Desktop Frontend (`HTerminal.Linux.App`):** Built with Avalonia UI 12.2.0, `SkiaSharp` GPU canvas rendering, and `HarfBuzzSharp` OpenType Arabic shaping + UAX #9 Bidi (`HarfBuzzArabicRenderer`), featuring Tabs (drag reorder, pin, rename, context menu), Split Panes, Multiple Windows (`Ctrl+Shift+N`), Customizable Toolbar (`VisibleToolbarItems`), Search (`Ctrl+F`), Command Palette (`Ctrl+Shift+P`), Settings Window (5 tabs), Session Restore, File Drag & Drop, and About Window.
- **Plugins & Diagnostics:** Added `HTerminal.Plugins` (`IHTerminalPlugin`, `PluginManager` with built-in diagnostics & timestamp commands) and `HTerminal.Diagnostics` (local JSONL `StructuredLogger`).
- **Packaging & CI:** Added Linux packaging recipes (`.deb`, `.rpm`, `AppImage`, `Flatpak`, `PKGBUILD`, `.desktop`, AppStream `metainfo.xml`, `man h-terminal`), SVG/PNG icons, and `.github/workflows/ci-release.yml`.
- **Automated Linux Test Suites:** Added `HTerminal.LinuxPlatformTests` and `HTerminal.AvaloniaTests` (with `Avalonia.Headless.XUnit` & HarfBuzz Arabic/Mixed/Emoji validation).

### Changed (Windows Edition Upgrades)
- Added `AboutWindow`, Multi-Window (`Ctrl+Shift+N`), Customizable Toolbar buttons (`SettingsWindow` + `MainWindow`), `HTerminal.Plugins` palette integration, and `StructuredLogger` crash reporting to `HTerminal.App`.
- Decoupled `HTerminal.Engine` and `HTerminal.Services` onto platform-neutral `net8.0`.
- Updated `installer/H-Terminal.iss` to v2.0.0 with `Hayder Fuad` publisher & legal metadata.

---

## [1.1.0] - Baseline Hardened Windows Release
- Fixed DirectWrite line formatting & Arabic cluster-aligned copy/paste.
- Full ConPTY & Job Object lifecycle hardening, Search & Palette Polish, Settings Manager & UI Automation test verification (`verify-release.ps1`).
