#!/usr/bin/env bash
set -euo pipefail

# Build portable AppImage for Linux x86_64 or aarch64.
# Usage: ./packaging/linux/appimage/build-appimage.sh <publish-dir> <version> <arch: x86_64|aarch64> <out-dir>

PUBLISH_DIR="$(cd "${1:?Publish dir required}" && pwd)"
VERSION="${2:-2.0.0}"
ARCH="${3:-x86_64}"
OUT_DIR="$(mkdir -p "${4:-release/linux/appimage}" && cd "${4:-release/linux/appimage}" && pwd)"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"

APPDIR="$(mktemp -d)/H-Terminal.AppDir"
trap 'rm -rf "$(dirname "$APPDIR")"' EXIT

mkdir -p "$APPDIR/opt/h-terminal" \
         "$APPDIR/usr/share/applications" \
         "$APPDIR/usr/share/metainfo" \
         "$APPDIR/usr/share/icons/hicolor/256x256/apps"

cp -a "$PUBLISH_DIR"/. "$APPDIR/opt/h-terminal/"
chmod 0755 "$APPDIR/opt/h-terminal/h-terminal"

cp "$SCRIPT_DIR/AppRun" "$APPDIR/AppRun"
chmod 0755 "$APPDIR/AppRun"

cp "$REPO_ROOT/assets/linux/h-terminal.desktop" "$APPDIR/h-terminal.desktop"
cp "$REPO_ROOT/assets/linux/h-terminal.desktop" "$APPDIR/usr/share/applications/"
cp "$REPO_ROOT/assets/linux/io.github.hayderfuad.HTerminal.metainfo.xml" "$APPDIR/usr/share/metainfo/"

cp "$REPO_ROOT/assets/branding/linux/appimage/h-terminal.png" "$APPDIR/h-terminal.png"
cp "$REPO_ROOT/assets/branding/linux/appimage/.DirIcon" "$APPDIR/.DirIcon"
cp "$REPO_ROOT/assets/branding/linux/appimage/h-terminal.png" "$APPDIR/usr/share/icons/hicolor/256x256/apps/h-terminal.png"
mkdir -p "$APPDIR/usr/share/icons/hicolor/scalable/apps"
cp "$REPO_ROOT/assets/branding/linux/appimage/h-terminal.svg" "$APPDIR/usr/share/icons/hicolor/scalable/apps/h-terminal.svg"

if ! command -v appimagetool >/dev/null 2>&1; then
  echo "appimagetool not found; install appimagetool for ${ARCH} or run inside Linux CI." >&2
  exit 1
fi

ARCH="$ARCH" APPIMAGE_EXTRACT_AND_RUN=1 appimagetool "$APPDIR" "$OUT_DIR/H-Terminal-${VERSION}-${ARCH}.AppImage"
echo "Built AppImage: $OUT_DIR/H-Terminal-${VERSION}-${ARCH}.AppImage"
