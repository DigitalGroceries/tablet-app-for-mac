#!/bin/bash
# Finish a signed pack-macos-linux.sh DMG stage on macOS. Never re-sign or
# modify the app here. HFS+ is explicit so Finder can use the root .DS_Store
# (128px icons, 16pt labels, dark background, app left, Applications right).
# Usage: scripts/pack-macos-dmg.sh <dmgstage-arm64> <output.dmg>
#
# 8 Dec 2026 (TASKS #313, team rule 7.16 "do it on the Mac"): the image is built without `hdiutil create -srcfolder`,
# because that mounts a temporary image under /Volumes, which the team Mac's check sandbox does not allow (probe run
# 47442980978, 4 Dec). Instead: an empty HFS+ image, attached at a folder of our own, filled with ditto, detached and
# compressed. The result is the same kind of image (HFS+, UDZO, zlib level 9, the same volume name).
set -euo pipefail
STAGE=${1:?signed app + Applications link + .DS_Store stage}
OUT=${2:?output .dmg}
VOLNAME="Tablet App for Mac"
[ "$(uname -s)" = Darwin ] || { echo "Run this imaging step on macOS" >&2; exit 1; }
[ -s "$STAGE/.DS_Store" ] || { echo "Missing staged Finder layout" >&2; exit 1; }
[ -L "$STAGE/Applications" ] && [ "$(readlink "$STAGE/Applications")" = /Applications ] || {
  echo "Missing Applications symlink" >&2; exit 1;
}
codesign --verify --deep --strict "$STAGE/Tablet App for Mac.app"

WORK=$(mktemp -d "${TMPDIR:-/tmp}/tabletdmg.XXXXXX")
MNT="$WORK/mnt"
mkdir -p "$MNT"
cleanup() {
  hdiutil detach "$MNT" -quiet 2>/dev/null || hdiutil detach "$MNT" -force -quiet 2>/dev/null || true
  rm -rf "$WORK"
}
trap cleanup EXIT

# Room for the files plus HFS+ overhead: the stage's size + 20% + 20 MB.
MB=$(du -sm "$STAGE" | awk '{print $1}')
SIZE=$(( MB + MB / 5 + 20 ))
hdiutil create -quiet -size "${SIZE}m" -fs HFS+ -volname "$VOLNAME" -type UDIF "$WORK/rw.dmg"
hdiutil attach -quiet -nobrowse -noautoopen -noverify -mountpoint "$MNT" "$WORK/rw.dmg"
ditto "$STAGE" "$MNT"
# The copy must be the signed app, unchanged.
codesign --verify --deep --strict "$MNT/Tablet App for Mac.app"
[ -L "$MNT/Applications" ] && [ -s "$MNT/.DS_Store" ] || { echo "The image is missing the layout or the Applications link" >&2; exit 1; }
sync
hdiutil detach -quiet "$MNT"
rm -f "$OUT"
hdiutil convert -quiet "$WORK/rw.dmg" -format UDZO -imagekey zlib-level=9 -o "$OUT"
hdiutil verify "$OUT"
