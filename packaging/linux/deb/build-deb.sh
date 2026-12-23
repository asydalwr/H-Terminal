#!/usr/bin/env bash
set -euo pipefail

# Build a Debian/Ubuntu .deb package for H-Terminal (amd64 or arm64).
# Supported distros: Ubuntu, Debian, Linux Mint, Pop!_OS, Zorin OS, elementary OS, Kali Linux.
# Usage: ./packaging/linux/deb/build-deb.sh <publish-dir> <version> <arch: amd64|arm64> <out-dir>

PUBLISH_DIR="${1:?Publish directory required}"
VERSION="${2:-2.0.0}"
DEB_ARCH="${3:-amd64}"
OUT_DIR="${4:-release/linux/deb}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"

PKG_NAME="h-terminal_${VERSION}_${DEB_ARCH}"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT

mkdir -p "$STAGE/DEBIAN" \
         "$STAGE/opt/h-terminal" \
         "$STAGE/usr/bin" \
         "$STAGE/usr/share/applications" \
         "$STAGE/usr/share/metainfo" \
         "$STAGE/usr/share/icons/hicolor/scalable/apps" \
         "$STAGE/usr/share/man/man1" \
         "$STAGE/usr/share/doc/h-terminal" \
         "$OUT_DIR"

cp -a "$PUBLISH_DIR"/. "$STAGE/opt/h-terminal/"
chmod 0755 "$STAGE/opt/h-terminal/h-terminal"
ln -s "/opt/h-terminal/h-terminal" "$STAGE/usr/bin/h-terminal"

cp "$REPO_ROOT/assets/linux/h-terminal.desktop" "$STAGE/usr/share/applications/h-terminal.desktop"
cp "$REPO_ROOT/assets/linux/io.github.hayderfuad.HTerminal.metainfo.xml" "$STAGE/usr/share/metainfo/"
cp "$REPO_ROOT/assets/branding/linux/hicolor/scalable/apps/h-terminal.svg" "$STAGE/usr/share/icons/hicolor/scalable/apps/h-terminal.svg"
for sz in 16 24 32 48 64 128 256 512; do
  if [[ -f "$REPO_ROOT/assets/branding/linux/hicolor/${sz}x${sz}/apps/h-terminal.png" ]]; then
    mkdir -p "$STAGE/usr/share/icons/hicolor/${sz}x${sz}/apps"
    cp "$REPO_ROOT/assets/branding/linux/hicolor/${sz}x${sz}/apps/h-terminal.png" \
       "$STAGE/usr/share/icons/hicolor/${sz}x${sz}/apps/h-terminal.png"
  fi
done

gzip -cn "$REPO_ROOT/packaging/linux/man/h-terminal.1" > "$STAGE/usr/share/man/man1/h-terminal.1.gz"
cp "$REPO_ROOT/LICENSE" "$STAGE/usr/share/doc/h-terminal/copyright"
cp "$REPO_ROOT/THIRD_PARTY_NOTICES.md" "$STAGE/usr/share/doc/h-terminal/"

INSTALLED_KB=$(du -sk --exclude="$STAGE/DEBIAN" "$STAGE" | awk '{print $1}')

cat > "$STAGE/DEBIAN/control" <<EOF
Package: h-terminal
Version: ${VERSION}
Section: x11
Priority: optional
Architecture: ${DEB_ARCH}
Maintainer: Hayder Fuad <hayderfuad@hterminal.local>
Homepage: https://github.com/asydalwr/H-Terminal
Installed-Size: ${INSTALLED_KB}
Depends: libc6 (>= 2.31), libstdc++6, libfontconfig1, libfreetype6, libx11-6, libice6, libsm6, zlib1g, libicu76 | libicu75 | libicu74 | libicu72 | libicu71 | libicu70 | libicu67
Recommends: fonts-noto-core, fonts-dejavu-core, xdg-utils
Description: A Modern Cross-Platform Terminal Emulator with Native Arabic RTL Support
 H-Terminal is a GPU-accelerated terminal emulator engineered by Hayder Fuad
 featuring native POSIX PTY session management, HarfBuzz OpenType Arabic shaping,
 UAX #9 bidirectional text layout, tabs, split panes, command palette, and plugins.
EOF

cat > "$STAGE/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database -q /usr/share/applications || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
exit 0
EOF
chmod 0755 "$STAGE/DEBIAN/postinst"

cat > "$STAGE/DEBIAN/postrm" <<'EOF'
#!/bin/sh
set -e
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database -q /usr/share/applications || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
exit 0
EOF
chmod 0755 "$STAGE/DEBIAN/postrm"

dpkg-deb --root-owner-group --build "$STAGE" "$OUT_DIR/${PKG_NAME}.deb"
echo "Built Debian package: $OUT_DIR/${PKG_NAME}.deb"
