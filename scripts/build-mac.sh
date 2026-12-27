#!/bin/bash
set -euo pipefail
BASE="$(cd "$(dirname "$0")/.." && pwd)"
cd "$BASE"
OUT="$BASE/dist"
TEMP="$(mktemp -d "${TMPDIR:-/tmp}/mv3-macos.XXXXXXXX")"
APP="$TEMP/MV3 Live.app"
CONTENTS="$APP/Contents"
mkdir -p "$CONTENTS/MacOS" "$CONTENTS/Resources/Wallpapers" "$CONTENTS/Resources/Covers" "$OUT"
for name in day night suzuka studio rb22; do
    cp -X "assets/Wallpapers/$name.mp4" "$CONTENTS/Resources/Wallpapers/"
    cp -X "assets/Covers/$name.jpg" "$CONTENTS/Resources/Covers/"
done
cp -X assets/MV3.icns "$CONTENTS/Resources/"
cp -X macOS/Info.plist "$CONTENTS/"
plutil -lint "$CONTENTS/Info.plist"
# Universal binary with a minimum deployment target of macOS 14.
archs="${MV3_ARCHS:-arm64 x86_64}"
compiled=()
for arch in $archs; do
    xcrun swiftc -swift-version 5 -O -target "$arch-apple-macosx14.0" -module-name MV3Live macOS/*.swift -o "$TEMP/MV3Live-$arch"
    compiled+=("$TEMP/MV3Live-$arch")
done
xcrun lipo -create "${compiled[@]}" -output "$CONTENTS/MacOS/MV3Live"
codesign --force --sign - --timestamp=none "$APP"
codesign --verify --strict --deep --verbose=2 "$APP"
if [[ "${MV3_SELF_TEST:-0}" == 1 ]]; then "$CONTENTS/MacOS/MV3Live" --self-test; fi
(cd "$TEMP" && /usr/bin/zip -qrX -0 'MV3-Live-macOS.zip' 'MV3 Live.app')
mv "$TEMP/MV3-Live-macOS.zip" "$OUT/"
if [[ -e "$OUT/MV3 Live.app" ]]; then
    mv "$OUT/MV3 Live.app" "$TEMP/previous-build.app"
fi
mv "$APP" "$OUT/"
printf 'Built %s\n' "$OUT/MV3 Live.app" "$OUT/MV3-Live-macOS.zip"
