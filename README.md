<p align="center">
  <img src="./assets/branding/logo/h-terminal-logo-horizontal-transparent.png" alt="H-Terminal Logo" width="560" />
</p>

# H-Terminal

**A Modern Cross-Platform Terminal Emulator** — [النسخة العربية (README_AR.md)](./README_AR.md) · [Brand Identity (assets/branding/README.md)](./assets/branding/README.md)

**H-Terminal** is a GPU-accelerated, bilingual-first terminal emulator written in C# / .NET 8 by **Hayder Fuad**, engineered to deliver genuine native terminal performance and authentic Arabic (RTL, OpenType contextual shaping, GPOS diacritics, mixed RTL/LTR, emoji) alongside English across **Windows** and **Linux** (`x86_64` & `ARM64`).

> **Developer & Copyright Owner:** Hayder Fuad | Phone: `+967776797221`  
> **Copyright:** © 2026 Hayder Fuad. All Rights Reserved. Licensed under [MIT](./LICENSE).

---

## Core Architecture

- **Windows Edition (`HTerminal.App`):** Native WPF Fluent interface + **ConPTY** + Job Object cleanup + **DirectWrite** `TextFormatter` rendering + Mica/Acrylic DWM backdrop + Inno Setup 6 installer (`win-x64` / `win-arm64`).
- **Linux Edition (`HTerminal.Linux.App`):** Native **Avalonia UI (12.2.0)** + **POSIX PTY** (`openpty`/`posix_openpt` + zero-allocation `fork`/`execve` + `termios IUTF8` + `poll`) + **SkiaSharp + HarfBuzzSharp** OpenType Arabic shaping + X11/Wayland support (`linux-x64` / `linux-arm64`).
- **Shared Cross-Platform Engine:** Unified VT100/ANSI/xterm-256color/truecolor/OSC-8 engine (`HTerminal.Engine`), UAX #9 Bidirectional & cluster engine (`HTerminal.Arabic`), plugin host (`HTerminal.Plugins`), local structured JSONL diagnostics (`HTerminal.Diagnostics`), themes, profiles, session restore, and security guardrails.

## Key Capabilities

- **True Arabic RTL Terminal Experience:** Strict separation between logical buffer storage (so commands, pipelines, `git`, and copy/paste never reverse) and visual OpenType shaped rendering.
- **Workspaces & Navigation:** Multiple independent windows (`Ctrl+Shift+N`), draggable & pinnable tabs, horizontal & vertical split panes with resizable splitters, Command Palette (`Ctrl+Shift+P`), incremental buffer search (`Ctrl+Shift+F`), and command history suggestions.
- **Security by Design:** Never auto-elevates (`asInvoker` on Windows, current UID on Linux); confirms dangerous multi-line or oversized clipboard pastes (`SecurityGuard`); sanitizes external URL clicks (`http`/`https` only); zero telemetry.

## Documentation Index

| Document | Topic |
|---|---|
| [README_AR.md](./README_AR.md) | الدليل الشامل بالعربية |
| [ARCHITECTURE.md](./ARCHITECTURE.md) | Layered Cross-Platform Design |
| [SUPPORTED_PLATFORMS.md](./SUPPORTED_PLATFORMS.md) | Windows & Linux Distros Compatibility & Verification Scope |
| [INSTALLATION_LINUX.md](./INSTALLATION_LINUX.md) | Installing `.deb`, `.rpm`, `AppImage`, `Flatpak`, `PKGBUILD`, and Portable Tarballs |
| [INSTALLATION_WINDOWS.md](./INSTALLATION_WINDOWS.md) | Installing Windows Installer (`Setup`) & Portable Builds |
| [BUILD_GUIDE.md](./BUILD_GUIDE.md) | Building from Source (`win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`) |
| [ARABIC_RENDERING.md](./ARABIC_RENDERING.md) | DirectWrite (Windows) & HarfBuzz+SkiaSharp (Linux) Pipeline |
| [TERMINAL_ENGINE.md](./TERMINAL_ENGINE.md) | VT/ANSI Parser, ConPTY & POSIX PTY Internals |
| [SECURITY.md](./SECURITY.md) | Security Model & Privacy Policy |
| [CONTRIBUTING.md](./CONTRIBUTING.md) | Contributing & Testing Guidelines |
| [CHANGELOG.md](./CHANGELOG.md) | Version History (`v1.0.0` – `v2.0.0`) |
| [COPYRIGHT.md](./COPYRIGHT.md) & [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md) | Ownership & Open-Source Attributions |
