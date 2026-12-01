# H-Terminal Architecture

## UI Framework Selection: WPF (.NET 8 LTS) vs WinUI 3
H-Terminal uses **WPF on .NET 8.0 LTS (`net8.0-windows10.0.19041.0`)** with DirectWrite rendering (`FormattedText` / `DrawingContext`) and native Win32 `DwmSetWindowAttribute` interop:
1. **True Single-File Portable EXE**: `dotnet publish --self-contained true -p:PublishSingleFile=true` produces a standalone `H-Terminal.exe` without requiring external Windows App SDK runtime packages.
2. **Broad Windows 11 Build Compatibility**: Works across Windows 11 21H2–24H2 (and Windows 10 19041+) with runtime `RtlGetVersion` and `NativeLibrary.TryGetExport` checks.
3. **Direct IME & Custom Viewport Control**: Low-overhead 60fps dirty-frame rendering with per-line layout caching.

## Solution Layers
- `HTerminal.Core`: Zero-dependency domain models (`TerminalCell`, `TerminalColor`, `TerminalProfile`, `TerminalTheme`, `AppSettings`).
- `HTerminal.Platform.Windows`: `ConPtyProcess` (P/Invoke ConPTY + Job Objects), `WindowsVersionCompatibility`, `DwmBackdropHelper`, `ShellDiscovery`.
- `HTerminal.Arabic`: `ArabicUnicode`, `ArabicJoiningTable`, `ArabicShaper`, `BidiEngine`, `ArabicTextLayoutEngine`.
- `HTerminal.Engine`: `VtParser` (Paul Williams state machine), `TerminalBuffer` (bounded ring scrollback), `TerminalState`, `InputEncoder`, `TerminalSession`.
- `HTerminal.Configuration`: Atomic JSON `SettingsService`, `ThemeCatalog`, `HistoryService`, `SessionRestoreService`.
- `HTerminal.Services`: `SecurityGuard`, `UrlDetector`, `ExportService`, `ProfileService`.
- `HTerminal.Rendering`: `TerminalViewportControl` (WPF DirectWrite viewport).
- `HTerminal.App`: Fluent `MainWindow`, recursive `PaneNode` / `SplitPaneHost`, `SettingsWindow`.
