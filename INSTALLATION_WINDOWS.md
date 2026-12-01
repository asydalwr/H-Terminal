# Windows Installation Guide — دليل التثبيت على نظام Windows

**H-Terminal v2.0.0** — Developer: **Hayder Fuad** (`+967776797221`)

---

## System Requirements

- Windows 10 Version 1903 (Build 18362+) or Windows 11 (`x64` or `ARM64`). *(Windows 10 build 18362+ provides full ConPTY support; older builds fall back gracefully to redirected pipes.)*
- No separate .NET runtime required for self-contained Installer and Portable builds.
- Standard non-admin user privileges supported (`asInvoker` / per-user `%LOCALAPPDATA%\Programs\H-Terminal`).

## Option 1: Windows Installer (`H-Terminal-Setup-x64.exe`)

1. Run `H-Terminal-Setup-x64.exe`.
2. Choose Arabic or English installer wizard language.
3. Installs cleanly into `%LOCALAPPDATA%\Programs\H-Terminal` without modifying or wiping existing user settings (`%LOCALAPPDATA%\HTerminal`).
4. Registers `H-Terminal.exe` in per-user `App Paths` so pressing `Win+R` → `H-Terminal` launches immediately.

## Option 2: Portable Edition (`H-Terminal-Portable.zip` / `win-arm64`)

1. Extract `H-Terminal-Portable.zip` (for x64) or `H-Terminal-win-arm64-Portable.zip` (for ARM64) into any folder.
2. Run `H-Terminal.exe`.

## Configuration & Logs Paths

- **Settings & History:** `%LOCALAPPDATA%\HTerminal\`
- **Plugins Folder:** `%LOCALAPPDATA%\HTerminal\plugins\`
- **Structured Logs:** `%LOCALAPPDATA%\HTerminal\logs\`
