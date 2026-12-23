#!/usr/bin/env bash
set -euo pipefail

# Build RPM package for Fedora / RHEL / Rocky Linux / AlmaLinux / openSUSE.
# Usage: ./packaging/linux/rpm/build-rpm.sh <publish-dir> <version> <target-arch: x86_64|aarch64> <out-dir>

PUBLISH_DIR="$(cd "${1:?Publish dir required}" && pwd)"
VERSION="${2:-2.0.0}"
RPM_ARCH="${3:-x86_64}"
OUT_DIR="$(mkdir -p "${4:-release/linux/rpm}" && cd "${4:-release/linux/rpm}" && pwd)"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../../.." && pwd)"

TOPDIR="$(mktemp -d)"
trap 'rm -rf "$TOPDIR"' EXIT
mkdir -p "$TOPDIR"/{BUILD,RPMS,SOURCES,SPECS,SRPMS}

cp "$REPO_ROOT/LICENSE" "$REPO_ROOT/COPYRIGHT.md" "$REPO_ROOT/THIRD_PARTY_NOTICES.md" "$TOPDIR/BUILD/"

rpmbuild -bb \
  --target "$RPM_ARCH" \
  --define "_topdir $TOPDIR" \
  --define "_builddir $TOPDIR/BUILD" \
  --define "_version $VERSION" \
  --define "_publish_dir $PUBLISH_DIR" \
  --define "_repo_root $REPO_ROOT" \
  "$SCRIPT_DIR/h-terminal.spec"

find "$TOPDIR/RPMS" -name "*.rpm" -exec cp {} "$OUT_DIR/" \;
echo "RPM package(s) generated in $OUT_DIR"
