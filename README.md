# H-Terminal — Advanced Arabic-First Windows Terminal Emulator

**H-Terminal** is a native Windows terminal emulator built with **C# / .NET 8 LTS**, **WPF + DirectWrite (`dwrite.dll` / `TextFormatter`)**, and **Windows Pseudo Console (ConPTY)**, engineered with a dedicated 5-stage **Arabic Bidirectional & Contextual Shaping Engine**.

## Key Features
- **Real ConPTY Engine**: Launches native Windows shells (PowerShell 7+, Windows PowerShell 5.1, CMD, Git Bash, WSL distros) with automatic shell discovery, `STARTF_USESTDHANDLES` isolation, Job Object process-tree teardown, `Ctrl+C`/`Ctrl+Break`, and pipe fallback.
- **Arabic-First Rendering & DirectWrite**: Strict separation of Logical Text, Cell Storage, UAX #9 Bidi Layout (including W2, N0 paired brackets, cluster-safe L2, path/URL isolation), Contextual Shaping, and DirectWrite GSUB/GPOS OpenType rendering. Copy/paste always preserves exact logical text.
- **Modular VT500 State Machine**: Streaming, fragmentation-safe parser supporting 16/256/True Color (including ISO colon SGR), Alternate Screen Buffer, Scroll Regions, ICH/DCH/ECH/IL/DL/REP/DSR/DA, DEC Line Drawing, OSC 0/2/7/8/9;9, Application Cursor Keys, SGR Mouse, and Bracketed Paste.
- **Modern Fluent UI**: Dynamic theme engine (Dark, Light, OLED Black, Arabic Midnight Gold + Custom Theme Creator), DWM Mica/MicaAlt/Acrylic with runtime detection, scrollable drag-to-reorder tabs, split panes with preserved ratios, Command Palette, Case-Sensitive Search, Profile Manager, Keyboard Shortcuts Manager, and Split-Pane Session Restore.
- **Security by Default**: Runs as `asInvoker` (non-admin), zero telemetry, multi-line & large paste safety warnings, path/executable/CSS export sanitization, sensitive command exclusion from local history, and process-tree termination.

## Arabic Documentation
- [PROJECT_AUDIT_AR.md](PROJECT_AUDIT_AR.md)
- [ARCHITECTURE_AR.md](ARCHITECTURE_AR.md)
- [ARABIC_ENGINE_AR.md](ARABIC_ENGINE_AR.md)
- [BUILD_GUIDE_AR.md](BUILD_GUIDE_AR.md)
- [TEST_REPORT_AR.md](TEST_REPORT_AR.md)
- [CHANGELOG_AR.md](CHANGELOG_AR.md)
