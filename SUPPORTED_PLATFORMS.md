# Supported Platforms & Verification Scope — الأنظمة المدعومة ونطاق التحقق الفعلي

**Project:** H-Terminal v2.0.0 — **Developer:** Hayder Fuad (`+967776797221`)

---

## Verification Transparency Policy

In strict alignment with engineering accuracy standards, H-Terminal separates **live runtime testing executed on the current build machine** from **code-level / cross-compiled / CI-targeted support**:

## 1. Windows Edition (`HTerminal.App`)

| Target | Architecture | Status | Verification Scope |
|---|---|---|---|
| Windows 11 (21H2 – 24H2) | x86_64 (`win-x64`) | **Verified & Built** | Full solution build, ConPTY, DirectWrite, WPF UI Automation (`verify-release.ps1`), Inno Setup install/uninstall |
| Windows 10 (19041+) / Server 2022 | x86_64 (`win-x64`) | **Live Tested on Server 2022** | Executed 27 Unit + 20 Arabic + 7 ConPTY + 4 Performance tests + live GUI UIA |
| Windows on ARM | ARM64 (`win-arm64`) | **Cross-Compiled Portable** | Self-contained `win-arm64` build generated; native ARM64 Windows hardware execution requires ARM64 device |

## 2. Linux Edition (`HTerminal.Linux.App`)

| Distribution & Version | Packaging Target | Architectures | Code/Compile Status | Native Runtime Test Status |
|---|---|---|---|---|
| **Ubuntu** (22.04 / 24.04 LTS) | `.deb`, `AppImage`, `Flatpak`, `.tar.gz` | `x86_64`, `ARM64` | Compiled & `/etc/os-release` unit-tested | Executed in GitHub Actions Linux CI (not executed locally on Windows Server host) |
| **Debian** (12 Bookworm / 13) | `.deb`, `AppImage`, `Flatpak`, `.tar.gz` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires Linux runner / target machine |
| **Linux Mint** (21 / 22) | `.deb`, `AppImage`, `Flatpak` | `x86_64` | Compiled & parser unit-tested | Requires Linux desktop machine |
| **Pop!_OS** (22.04 / 24.04 COSMIC) | `.deb`, `AppImage`, `Flatpak` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires Linux desktop machine |
| **Zorin OS** (17) | `.deb`, `AppImage`, `Flatpak` | `x86_64` | Compiled & parser unit-tested | Requires Linux desktop machine |
| **elementary OS** (7 / 8 Pantheon) | `.deb`, `Flatpak`, `AppImage` | `x86_64` | Compiled & parser unit-tested | Requires Linux desktop machine |
| **Kali Linux** (Rolling) | `.deb`, `AppImage` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires Linux desktop machine |
| **Fedora** (40 / 41+) | `.rpm`, `Flatpak`, `AppImage` | `x86_64`, `ARM64` | Compiled & parser unit-tested | `.rpm` CI container defined in `.github/workflows/ci-release.yml` |
| **RHEL** (9.x) | `.rpm`, `AppImage`, `.tar.gz` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires RHEL 9 runtime |
| **Rocky Linux** (9.x) | `.rpm`, `AppImage`, `.tar.gz` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires Rocky 9 runtime |
| **AlmaLinux** (9.x) | `.rpm`, `AppImage`, `.tar.gz` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires AlmaLinux 9 runtime |
| **Arch Linux** | `PKGBUILD`, `AppImage`, `.tar.gz` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires Arch Linux runtime |
| **Manjaro** | `PKGBUILD`, `Flatpak`, `AppImage` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires Manjaro runtime |
| **openSUSE Leap** (15.6) | `.rpm`, `AppImage`, `.tar.gz` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires openSUSE Leap runtime |
| **openSUSE Tumbleweed** | `.rpm`, `Flatpak`, `AppImage` | `x86_64`, `ARM64` | Compiled & parser unit-tested | Requires openSUSE Tumbleweed runtime |

## Desktop Environments & Display Servers (Linux)

- **UI Framework:** Avalonia UI `12.2.0` (`Avalonia.Desktop` + `Avalonia.X11` / Wayland / Skia EGL/Vulkan/Software fallback).
- **Supported Desktops:** GNOME, KDE Plasma, XFCE, Cinnamon, Pantheon, MATE, COSMIC.
- **Headless / Unit Verified Locally:** Avalonia UI headless tree + `HarfBuzzSharp`/`SkiaSharp` Arabic OpenType shaping passed `9/9` tests (`HTerminal.AvaloniaTests`); `HTerminal.LinuxPlatformTests` passed `20/20` host logic tests (with `2` `[LinuxOnlyFact]` POSIX PTY tests cleanly skipped on Windows).
