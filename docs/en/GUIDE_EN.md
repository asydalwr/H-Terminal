# H-Terminal User & Developer Guide (English Edition)

**Developer:** Hayder Fuad | **Contact:** `+967776797221` | **Version:** `2.0.0`

---

## Quick Start

- **Windows:** Install via `H-Terminal-Setup-x64.exe` or run `H-Terminal.exe` from `H-Terminal-Portable.zip`.
- **Linux:** Extract `h-terminal-2.0.0-linux-x64.tar.gz` (or `-linux-arm64.tar.gz`) and launch `./h-terminal`, or build native `.deb`/`.rpm`/`AppImage`/`Flatpak`/`PKGBUILD` using scripts in `packaging/linux/`.

## Key Features Across Both Platforms

1. Real native terminal backends (`ConPTY` on Windows, `POSIX PTY` on Linux).
2. Bilingual Arabic + English rendering (`DirectWrite` on Windows, `HarfBuzzSharp + SkiaSharp` on Linux) preserving strict logical text selection & copy/paste.
3. Multiple independent windows (`Ctrl+Shift+N`), draggable & pinnable tabs, split panes (`Alt+Shift+D`/`E`), Command Palette (`Ctrl+Shift+P`), Buffer Search (`Ctrl+F`), History suggestions, Security paste warnings, Customizable Toolbar buttons, Extensible Plugin API, and integrated About Window.
