# Linux Installation Guide — دليل التثبيت على أنظمة Linux

**H-Terminal v2.0.0** — Developer: **Hayder Fuad** (`+967776797221`)

---

## 1. Recommended System Dependencies (Fonts & Display Libraries)

For full Arabic script shaping and crisp Emoji rendering across GNOME, KDE Plasma, and XFCE, install Noto Arabic & Emoji fonts:

- **Ubuntu / Debian / Linux Mint / Pop!_OS / Zorin OS / elementary OS / Kali:**
  ```bash
  sudo apt update
  sudo apt install -y fonts-noto-core fonts-noto-color-emoji fontconfig libfontconfig1 libfreetype6 libx11-6 libice6 libsm6 xdg-utils
  ```
- **Fedora / RHEL 9 / Rocky Linux 9 / AlmaLinux 9:**
  ```bash
  sudo dnf install -y google-noto-sans-arabic-fonts google-noto-emoji-color-fonts fontconfig freetype libX11 libICE libSM libicu
  ```
- **Arch Linux / Manjaro:**
  ```bash
  sudo pacman -S --needed noto-fonts noto-fonts-emoji fontconfig freetype2 libx11 libice libsm icu
  ```
- **openSUSE Leap / Tumbleweed:**
  ```bash
  sudo zypper install noto-sans-arabic-fonts noto-coloremoji-fonts fontconfig libX11-6 libICE6 libSM6 libicu
  ```

---

## 2. Installing H-Terminal

### Option A: Portable Archive (`.tar.gz` — `x86_64` or `ARM64`)

Works cleanly on any modern glibc-based Linux distro without building from source:

```bash
mkdir -p ~/.local/opt/h-terminal ~/.local/bin
tar -xzf h-terminal-2.0.0-linux-x64.tar.gz -C ~/.local/opt/h-terminal
# Or for ARM64 / Raspberry Pi 4-5 / ARM servers:
# tar -xzf h-terminal-2.0.0-linux-arm64.tar.gz -C ~/.local/opt/h-terminal

chmod +x ~/.local/opt/h-terminal/h-terminal
ln -sf ~/.local/opt/h-terminal/h-terminal ~/.local/bin/h-terminal
~/.local/bin/h-terminal
```

### Option B: Debian / Ubuntu `.deb` Package (Build on Linux or from CI Release)

```bash
./packaging/linux/build-linux-portable.sh linux-x64 2.0.0
sudo apt install ./release/linux/deb/h-terminal_2.0.0_amd64.deb
h-terminal
```

### Option C: Fedora / RHEL / Rocky / AlmaLinux / openSUSE `.rpm` Package

```bash
./packaging/linux/rpm/build-rpm.sh release/linux/portable/linux-x64 2.0.0 x86_64 release/linux/rpm
sudo dnf install ./release/linux/rpm/h-terminal-2.0.0-1.*.rpm
```

### Option D: Arch Linux / Manjaro (`PKGBUILD`)

```bash
cd packaging/linux/arch
makepkg -si
```

### Option E: Portable AppImage (Distro-Agnostic)

```bash
./packaging/linux/appimage/build-appimage.sh release/linux/portable/linux-x64 2.0.0 x86_64 release/linux/appimage
chmod +x release/linux/appimage/H-Terminal-2.0.0-x86_64.AppImage
./release/linux/appimage/H-Terminal-2.0.0-x86_64.AppImage
```

### Option F: Flatpak

```bash
./packaging/linux/build-linux-portable.sh linux-x64 2.0.0
flatpak-builder --user --install --force-clean build-dir packaging/linux/flatpak/io.github.hayderfuad.HTerminal.yml
flatpak run io.github.hayderfuad.HTerminal
```

---

## 3. Configuration & Log Locations (XDG Base Directory Spec)

- **Settings & Profiles:** `~/.config/hterminal/` (`$XDG_CONFIG_HOME/hterminal`)
- **History, Session Restore & Plugins:** `~/.local/share/hterminal/` (`$XDG_DATA_HOME/hterminal`)
- **Diagnostic JSONL Logs:** `~/.local/share/hterminal/logs/` (`$XDG_DATA_HOME/hterminal/logs`)
