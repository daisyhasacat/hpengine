#!/bin/sh
# Usage: build.sh [simulator|device]      The Apple TV app with the HP1 game data inside; see README.md.
#   HP1_DATA                an installed copy of the game (System/, Maps/, ...). Default: the launcher's copy.
#   DEVELOPMENT_TEAM        device: your Apple developer team
#   SAVESPACE_ROOT          a SaveSpace checkout: builds cloud saves in (Rust with the aarch64-apple-tvos[-sim] target)
#   BUNDLE_ID               default org.hpengine.tvos
#   HPENGINE_TVOS_BOOTSTRAP=1  lets it download the .NET SDK, its tvOS workload (NuGet) and SDL into .artifacts/tvos
set -eu
case "${1:-simulator}" in
    simulator) rid=tvossimulator-arm64; sdk=appletvsimulator; rust=aarch64-apple-tvos-sim ;;
    device) rid=tvos-arm64; sdk=appletvos; rust=aarch64-apple-tvos; : "${DEVELOPMENT_TEAM:?set DEVELOPMENT_TEAM to your Apple developer team}" ;;
    *) echo "usage: build.sh [simulator|device]" >&2; exit 2 ;;
esac
here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
repo=$(CDPATH= cd -- "$here/../.." && pwd)
work="$repo/.artifacts/tvos"
data=${HP1_DATA:-"$HOME/Library/Application Support/HPEngine/game"}
bundle_id=${BUNDLE_ID:-org.hpengine.tvos}
bootstrap=${HPENGINE_TVOS_BOOTSTRAP:-}
mkdir -p "$work"
[ -d "$data/System" ] && [ -d "$data/Maps" ] || { echo "error: no HP1 install at $data (set HP1_DATA)" >&2; exit 1; }

# Toolchain, all inside .artifacts/tvos.
dotnet="$work/dotnet/dotnet"
need() { [ "$bootstrap" = 1 ] || { echo "error: $1 is missing; rerun with HPENGINE_TVOS_BOOTSTRAP=1 to download it" >&2; exit 1; }; }
if [ ! -d "$work/dotnet/sdk/11.0.100" ]; then
    need ".NET SDK 11.0.100"
    curl -fsSL --retry 2 https://dot.net/v1/dotnet-install.sh -o "$work/dotnet-install.sh"
    bash "$work/dotnet-install.sh" --version 11.0.100 --architecture arm64 --install-dir "$work/dotnet"
fi
printf '%s\n' '{"sdk":{"version":"11.0.100","rollForward":"disable"}}' > "$work/global.json"
cd "$work"
export DOTNET_CLI_HOME="$work/cli" NUGET_PACKAGES="$work/nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
if ! "$dotnet" workload list | grep -q '^tvos '; then
    need "the tvOS workload"
    "$dotnet" workload install tvos --version 11.0.100.1
fi
sdl="$work/SDL3.xcframework"
if [ ! -f "$sdl/Info.plist" ]; then
    need "SDL 3.4.16"
    dmg="$work/SDL3-3.4.16.dmg"
    curl -fsSL --retry 2 https://github.com/libsdl-org/SDL/releases/download/release-3.4.16/SDL3-3.4.16.dmg -o "$dmg"
    printf '%s  %s\n' 675660a9e457239af615f9e41f788612168d1639b9d2eda2957e8dace26687fd "$dmg" | shasum -a 256 -c
    mount=$(mktemp -d "$work/sdl-mount.XXXXXX")
    trap 'hdiutil detach "$mount" -quiet 2>/dev/null || :; rmdir "$mount" 2>/dev/null || :' EXIT
    hdiutil attach "$dmg" -mountpoint "$mount" -nobrowse -readonly -quiet
    ditto "$(find "$mount" -name SDL3.xcframework -type d -print -quit)" "$sdl"
fi

# Cloud saves. rustup's Rust first: another one on PATH (Homebrew's) has no tvOS libraries.
savespace=
if [ -n "${SAVESPACE_ROOT:-}" ]; then
    (cd "$SAVESPACE_ROOT" && PATH="$HOME/.cargo/bin:$PATH" TVOS_DEPLOYMENT_TARGET=17.0 cargo build -q --locked --release \
        -p savespace-ffi --target "$rust" --target-dir "$work/savespace")
    savespace="$work/savespace/$rust/release/libsavespace.a"
fi

# The engine.
"$dotnet" build "$repo/hpengine/HPEngine.csproj" -c Release -r "$rid" -p:BuildForTvos=true -p:SdlFramework="$sdl" \
    -p:EnableCodeSigning=false -p:ValidateXcodeVersion=false -p:ApplicationId="$bundle_id" \
    -p:SaveSpaceLib="$savespace" -o "$work/out-$rid"

# An empty app built by Xcode: it gives the compiled icon and, for a device, the provisioning profile and entitlements.
shell="$work/shell"
rm -rf "$shell"; mkdir -p "$shell"
xcrun swift "$repo/launcher/icon.swift" "$shell/shield.iconset"
xcrun swift "$here/icon.swift" "$shell/shield.iconset/icon_512x512@2x.png" "$shell/Assets.xcassets"
printf 'import UIKit\n@main class App: UIResponder, UIApplicationDelegate {}\n' > "$shell/App.swift"
cat > "$shell/project.yml" <<Y
name: Shell
options: { deploymentTarget: { tvOS: "17.0" } }
targets:
  Shell:
    type: application
    platform: tvOS
    sources: [App.swift, Assets.xcassets]
    settings:
      GENERATE_INFOPLIST_FILE: YES
      PRODUCT_BUNDLE_IDENTIFIER: $bundle_id
      DEVELOPMENT_TEAM: "${DEVELOPMENT_TEAM:-}"
      CODE_SIGN_STYLE: Automatic
      ASSETCATALOG_COMPILER_APPICON_NAME: Icon
Y
(cd "$shell" && xcodegen generate --quiet)
if [ "$sdk" = appletvos ]; then signing=-allowProvisioningUpdates; else signing=CODE_SIGNING_ALLOWED=NO; fi
xcodebuild -quiet -project "$shell/Shell.xcodeproj" -scheme Shell -configuration Release -sdk "$sdk" \
    -destination "generic/platform=$([ "$sdk" = appletvos ] && echo tvOS || echo 'tvOS Simulator')" \
    -derivedDataPath "$shell/dd" "$signing" build
empty="$shell/dd/Build/Products/Release-$sdk/Shell.app"

# Put together: engine, icon, game data (stock folders and the installer's slot pictures; no saves, settings or mods).
app="$work/$sdk/HP1.app"
rm -rf "$app"; mkdir -p "$work/$sdk"
ditto --noextattr --noqtn "$work/out-$rid/HPEngine.app" "$app"
cp "$empty/Assets.car" "$app/"
for key in CFBundleIcons TVTopShelfImage; do
    plutil -extract "$key" xml1 -o "$shell/$key.plist" "$empty/Info.plist"
    /usr/libexec/PlistBuddy -c "Delete :$key" "$app/Info.plist" 2>/dev/null || :
    /usr/libexec/PlistBuddy -c "Add :$key dict" -c "Merge $shell/$key.plist :$key" "$app/Info.plist"
done
for dir in System Maps Textures Sounds Music Help; do
    if [ -d "$data/$dir" ]; then ditto --noextattr --noqtn "$data/$dir" "$app/game/$dir"; fi
done
mkdir -p "$app/game/Save"
find "$data/Save" -maxdepth 1 -name '*.bmp' ! -name 'save[0-9]*' -exec cp {} "$app/game/Save/" \; 2>/dev/null || :
find "$app" -name .DS_Store -delete
chmod -R u+w "$app"; xattr -cr "$app"

# Sign: nested code first.
identity=-
if [ "$sdk" = appletvos ]; then
    cp "$empty/embedded.mobileprovision" "$app/"
    codesign -d --entitlements "$shell/app.entitlements" --xml "$empty" 2>/dev/null
    identity=$(codesign -dvv "$empty" 2>&1 | sed -n 's/^Authority=//p' | head -1)
fi
find "$app" \( -name '*.dylib' -o -name '*.framework' \) -prune -exec codesign --force --sign "$identity" --timestamp=none {} \;
if [ "$sdk" = appletvos ]; then
    codesign --force --sign "$identity" --timestamp=none --generate-entitlement-der --entitlements "$shell/app.entitlements" "$app"
else
    codesign --force --sign - --timestamp=none "$app"
fi
codesign --verify --deep --strict "$app"
printf 'built %s (%s)\n' "$app" "$(du -sh "$app" | cut -f1)"
