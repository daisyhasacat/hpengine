#!/bin/sh
# hptv.dylib for hpengine/TvStream.cs (macOS): sh hpengine/tv/build.sh <output folder>
# NXTV_ROOT: nxnative's dm/tvlib. README.md
set -eu
: "${NXTV_ROOT:?set NXTV_ROOT to the dm/tvlib folder of an nxnative checkout}"
HERE=$(cd "$(dirname "$0")" && pwd); mkdir -p "$1"; OUT=$(cd "$1" && pwd)
make -s -C "$NXTV_ROOT" B="$OUT/nxtv"
clang -O2 -Wall -Wextra -fobjc-arc -mmacosx-version-min=13.0 -arch arm64 -dynamiclib -install_name @rpath/hptv.dylib -I"$NXTV_ROOT" -o "$OUT/hptv.dylib" \
    "$HERE/hptv.m" "$OUT/nxtv/libnxtv.a" -framework Cocoa -framework Metal -framework QuartzCore -framework Network -framework Security \
    -framework VideoToolbox -framework CoreMedia -framework CoreVideo -framework IOSurface
echo "built $OUT/hptv.dylib"
