#!/bin/sh
# Usage: savespace-login.sh <Apple TV name or UDID> <bundle id> <server URL> <user>
# Logs the installed app in to SaveSpace: asks here, on the Mac, for a SaveSpace device key, checks it with the server and
# copies the login into the app. Nothing is kept on the Mac, whose own login is not touched.
set -eu
[ $# = 4 ] || { sed -n '2,4s/^# //p' "$0" >&2; exit 2; }
savespace=${SAVESPACE:-"$HOME/.local/bin/savespace"}
# Before logging in: each login adds a device to the account, so do not make one that cannot be delivered.
xcrun --find devicectl >/dev/null 2>&1 || {
    echo "error: this Mac ($(scutil --get ComputerName)) has no devicectl. Run this on the Mac with Xcode that is paired with the Apple TV." >&2
    exit 1
}
xcrun devicectl device info apps --device "$1" --bundle-id "$2" 2>/dev/null | grep -qF "$2" || {
    echo "error: cannot find $2 on \"$1\". Is the Apple TV awake, and the app installed?" >&2
    exit 1
}
home=$(mktemp -d)
trap 'stty echo 2>/dev/null || :; rm -rf "$home"' EXIT
printf 'SaveSpace device key (not shown): '
stty -echo 2>/dev/null || :
IFS= read -r key
stty echo 2>/dev/null || :
echo
printf '%s\n' "$key" | "$savespace" login --home "$home" --user "$4" --device "$1" --token-stdin "$3"
xcrun devicectl device copy to --device "$1" --domain-type appDataContainer --domain-identifier "$2" \
    --source "$home/config.toml" --destination "Library/Caches/HP1/SaveSpace/config.toml" >/dev/null
echo "Logged in. Close the game on the Apple TV and open it again to sync."
