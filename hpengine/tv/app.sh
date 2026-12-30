#!/bin/sh
# The two apps the TV launcher starts: sh hpengine/tv/app.sh <output folder>. The engine only, no game files. README.md
# NXTV_ROOT: nxnative's dm/tvlib. ICON1, ICON2: optional .icns files
set -eu
REPO=$(cd "$(dirname "$0")/../.." && pwd); mkdir -p "$1"; OUT=$(cd "$1" && pwd)
sh "$REPO/hpengine/tv/build.sh" "$OUT/hptv"
sh "$REPO/hpengine/packaging/publish.sh" --out "$OUT/packages" osx-arm64
VER=$(git -C "$REPO" describe --tags 2>/dev/null | sed 's/^v//' || true)
app() {   # app <n> <title> <icon>
    NEW=$(mktemp -d "$OUT/new.XXXXXX"); A="$NEW/HP$1 TV.app"; mkdir -p "$A/Contents/Resources"
    cp -cR "$OUT/packages/HPEngine-osx-arm64" "$A/Contents/MacOS"
    cp "$OUT/hptv/hptv.dylib" "$A/Contents/MacOS/"
    [ -z "$3" ] || cp "$3" "$A/Contents/Resources/Game.icns"
    cat > "$A/Contents/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>$2</string>
<key>CFBundleIdentifier</key><string>io.github.hpengine.tv.hp$1</string>
<key>CFBundleExecutable</key><string>HPEngine</string>
<key>CFBundleIconFile</key><string>Game</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>${VER:-0}</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>NSHighResolutionCapable</key><true/>
<key>NSLocalNetworkUsageDescription</key><string>The game is shown on an Apple TV in this network.</string>
<key>NSBonjourServices</key><array><string>_nxnstream._udp</string><string>_nxnpair._tcp</string></array>
</dict></plist>
P
    codesign --force --deep -s - "$A"
    codesign --verify --deep "$A"
    if [ -d "$OUT/HP$1 TV.app" ]; then mv "$OUT/HP$1 TV.app" "$NEW/old.app"; fi   # an app that runs keeps its files
    mv "$A" "$OUT/HP$1 TV.app"
    echo "built $OUT/HP$1 TV.app"
}
app 1 "Harry Potter and the Sorcerer's Stone" "${ICON1:-}"
app 2 "Harry Potter and the Chamber of Secrets" "${ICON2:-}"
