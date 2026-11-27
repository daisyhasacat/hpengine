#!/bin/sh
# Spell-lesson tracing on a gamepad (HP1.Core UEInput.Gamepad.cs, DefaultCastLookSpeed): with Cast held, the right stick
# at full tilt must move the lesson wand at half the arrow keys' tracing speed, 1/128 of the field per tick, not at camera speed
# (0.0405 per tick before the change). Needs an installed HP1 game folder; it is copied, never written.
#
#   sh hpengine/tests/gamepad_trace_check.sh <HP1 game folder> [HPEngine.dll]
#
# Exit 0 pass, 1 fail, 2 usage, 3 no verdict (the lesson did not reach its Draw state, so nothing was compared).
set -eu
[ $# -ge 1 ] || { sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }
repo=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
dll=${2:-$repo/hpengine/bin/Release/net9.0/HPEngine.dll}
[ -f "$dll" ] || { echo "no $dll: dotnet build hpengine/HPEngine.csproj -c Release" >&2; exit 2; }
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
# The engine writes settings and logs into its game folder: run on a copy (a clone where the file system has them).
cp -c -R "$1" "$work/game" 2>/dev/null || cp -R "$1" "$work/game"

# Lev_Tut1: trigger the Flipendo lesson, hold Cast (X) once it draws, then the right stick full right for 10 ticks.
cat > "$work/script.txt" <<'EOF'
300 exec trigger SpellLearnTrigger0
1040 pad 0 0 0 0 0 0 4
1050 pad 0 0 32767 0 0 0 4
1052 exec peek SpellLearnTrigger0 WandX
1062 exec peek SpellLearnTrigger0 WandX
1062 pad 0 0 0 0 0 0 4
1063 quit
EOF
DOTNET_ROLL_FORWARD=Major dotnet "$dll" --root "$work/game" --map Lev_Tut1 --offscreen-window \
    --window-script "$work/script.txt" > "$work/run.txt" 2>&1 || true

peek() { sed -n "s/.*tick $1 exec 'peek SpellLearnTrigger0 WandX' -> 'SpellLearnTrigger0.WandX=\([^ ]*\) state=\([A-Za-z]*\)'.*/\1 \2/p" "$work/run.txt"; }
a=$(peek 1052); b=$(peek 1062)
echo "compared: SpellLearnTrigger0 (Lev_Tut1 Flipendo lesson), WandX at ticks 1052 and 1062 with Cast held and the right stick at full tilt: '$a' -> '$b'"
case "$a $b" in
    *" Draw "*" Draw") ;;
    *) echo "NOVERDICT: the lesson was not in its Draw state at both samples"; exit 3 ;;
esac
awk -v a="${a% *}" -v b="${b% *}" 'BEGIN {
    rate = (b - a) / 10; want = 1 / 128
    printf "wand speed %.6f of the field per tick, want %.6f (half the arrow keys)\n", rate, want
    if (rate > want * 0.9 && rate < want * 1.1) { print "PASS"; exit 0 }
    print "FAIL"; exit 1
}'
