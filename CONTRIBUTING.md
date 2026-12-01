# Contributing to H-Terminal — دليل المساهمة

Thank you for contributing to **H-Terminal** (`© 2026 Hayder Fuad`).

## Project Layout

- `src/HTerminal.Core` — Shared models, `ITerminalPtyProcess` & `PtyBackendRegistry`, XDG/Windows `AppPaths`, `AppMetadata`.
- `src/HTerminal.Arabic` — Unicode categorization, UAX #9 Bidirectional engine, extended grapheme cluster boundaries.
- `src/HTerminal.Engine` — VT/ANSI sequence parser, `TerminalBuffer`, `TerminalState`, `TerminalSession`.
- `src/HTerminal.Platform.Windows` — Win32 P/Invoke, ConPTY, DWM Mica/Acrylic helpers, DirectWrite helpers.
- `src/HTerminal.Platform.Linux` — POSIX `openpty`/`posix_openpt`, safe pre-allocated `fork`/`execve`, `poll` streams, distro & shell discovery.
- `src/HTerminal.Configuration` & `src/HTerminal.Services` — JSON settings, themes, session restore, command history, export, security guard.
- `src/HTerminal.Diagnostics` & `src/HTerminal.Plugins` — Structured logger and extensible `IHTerminalPlugin` host.
- `src/HTerminal.App` & `src/HTerminal.Rendering` — Windows WPF + DirectWrite frontend.
- `src/HTerminal.Linux.App` — Cross-platform Linux Avalonia 12 + SkiaSharp + HarfBuzzSharp frontend.

## Before Opening a Pull Request

1. Ensure zero warnings and zero errors on Release builds:
   ```bash
   dotnet build H-Terminal.sln -c Release
   ```
2. Run all relevant test suites (`UnitTests`, `ArabicTests`, `PerformanceTests`, `IntegrationTests`, `LinuxPlatformTests`, `AvaloniaTests`):
   ```bash
   dotnet test H-Terminal.sln -c Release
   ```
3. Never commit secrets, temporary artifacts (`dist/`, `release/`, `bin/`, `obj/`), or unverified platform claims.
4. Keep existing copyright notices intact and maintain documentation accuracy.
