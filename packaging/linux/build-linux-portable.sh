#!/usr/bin/env bash
set -euo pipefail

# Build, test, and package H-Terminal on Linux for x86_64 (linux-x64) or ARM64 (linux-arm64).
# Usage: ./packaging/linux/build-linux-portable.sh [linux-x64|linux-arm64] [2.0.0]

RID="${1:-linux-x64}"
VERSION="${2:-2.0.0}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
APP_PROJ="$REPO_ROOT/src/HTerminal.Linux.App/HTerminal.Linux.App.csproj"

echo "==> Running Linux cross-platform tests..."
dotnet test "$REPO_ROOT/tests/HTerminal.ArabicTests/HTerminal.ArabicTests.csproj" -c Release --nologo
dotnet test "$REPO_ROOT/tests/HTerminal.LinuxPlatformTests/HTerminal.LinuxPlatformTests.csproj" -c Release --nologo
dotnet test "$REPO_ROOT/tests/HTerminal.AvaloniaTests/HTerminal.AvaloniaTests.csproj" -c Release --nologo

OUT_DIR="$REPO_ROOT/release/linux/portable/$RID"
rm -rf "$OUT_DIR"
mkdir -p "$OUT_DIR"

echo "==> Publishing H-Terminal ELF binary ($RID, self-contained)..."
dotnet publish "$APP_PROJ" \
  -c Release \
  -r "$RID" \
  --self-contained true \
  -p:PublishSingleFile=false \
  -p:DebugType=None \
  -o "$OUT_DIR"

cp "$REPO_ROOT/LICENSE" "$REPO_ROOT/COPYRIGHT.md" "$REPO_ROOT/THIRD_PARTY_NOTICES.md" "$OUT_DIR/"
chmod 0755 "$OUT_DIR/h-terminal"

TAR_NAME="h-terminal-${VERSION}-${RID}.tar.gz"
tar -czf "$REPO_ROOT/release/linux/portable/${TAR_NAME}" -C "$OUT_DIR" .
echo "==> Created portable archive: release/linux/portable/${TAR_NAME}"

if command -v dpkg-deb >/dev/null 2>&1; then
  DEB_ARCH="amd64"
  [[ "$RID" == "linux-arm64" ]] && DEB_ARCH="arm64"
  bash "$SCRIPT_DIR/deb/build-deb.sh" "$OUT_DIR" "$VERSION" "$DEB_ARCH" "$REPO_ROOT/release/linux/deb"
fi

if command -v rpmbuild >/dev/null 2>&1; then
  RPM_ARCH="x86_64"
  [[ "$RID" == "linux-arm64" ]] && RPM_ARCH="aarch64"
  bash "$SCRIPT_DIR/rpm/build-rpm.sh" "$OUT_DIR" "$VERSION" "$RPM_ARCH" "$REPO_ROOT/release/linux/rpm"
fi

if command -v appimagetool >/dev/null 2>&1; then
  APP_ARCH="x86_64"
  [[ "$RID" == "linux-arm64" ]] && APP_ARCH="aarch64"
  bash "$SCRIPT_DIR/appimage/build-appimage.sh" "$OUT_DIR" "$VERSION" "$APP_ARCH" "$REPO_ROOT/release/linux/appimage"
fi
