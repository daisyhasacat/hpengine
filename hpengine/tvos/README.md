# HP1 on Apple TV

The engine itself runs on the Apple TV (tvOS 17 or later) with the game data inside the app. No Mac, server or network is
used while playing. (The `tv-stream` branch is the other approach: the game runs on a Mac and is streamed.)

    HPENGINE_TVOS_BOOTSTRAP=1 sh hpengine/tvos/build.sh simulator
    DEVELOPMENT_TEAM=ABCDE12345 BUNDLE_ID=com.example.hp1tv sh hpengine/tvos/build.sh device
    xcrun devicectl device install app --device "<Apple TV name>" .artifacts/tvos/appletvos/HP1.app

`HP1_DATA` names the installed game to include (default: the launcher's copy). Needs Xcode with the tvOS platform and
`xcodegen`. The app contains game files: it is for your own Apple TV, never for distribution.

- **Saves.** tvOS lets an app write only to `Library/Caches`, which it may clear when space is low. Saves and settings are
  also kept compressed in the app's preferences, which tvOS does not clear, and are restored at start
  (`TvosSaves.cs`). The limit is 480 KB: settings first, then the newest saves; the run log names any that did not fit.
  Deleting the app deletes its saves.
- **Cloud saves (optional).** With `SAVESPACE_ROOT` set to a SaveSpace checkout the build syncs saves as SaveSpace game
  `hp1`, as the iOS app does (`CloudSaves.cs`): before the game starts, while playing, and on leaving the app. If the
  Apple TV and the cloud both changed a save, a dialog asks which to keep. Log the app in once, after installing it:
  `sh hpengine/tvos/savespace-login.sh "<Apple TV name>" <bundle id> <server URL> <user>`
  (it asks for a SaveSpace device key; run it on the Mac with Xcode). The game plays without the
  server; saves then stay on the Apple TV until it is reachable.
- **Controls.** A game controller, as on the desktop; the d-pad also moves Harry, like the left stick, unless its
  directions are rebound on the Controls page. Without one the Siri Remote works the menus and basic movement
  (`Input/TvRemote.cs`).
- **Picture.** Drawn at 1920x1080. `HPENGINE_TVOS_4K=1` in the environment draws at the TV's own size.
- **Not included:** mods, HP2, the launcher.
