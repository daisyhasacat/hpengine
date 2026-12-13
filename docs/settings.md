# Controls and settings

- **Keyboard and mouse**: exactly as the original — the default layout comes from the game's own `DefUser.ini` (arrows
  move, Ctrl jumps, Alt or the left mouse button casts, Enter toggles look mode, Escape opens the menu). Rebind keys in
  **Options → Controls**.
- **Alt+Enter** toggles fullscreen.
- **Backtick** (`` ` ``) cycles the game speed: normal, 4×, 12×, back to normal. On iPad, use a hardware keyboard.
- **Multiplayer ghosts** (dev branch, not original): on by default. Start the server with
  `dotnet run --project relay/HarryRelay.csproj -c Release`. Other players on the same map appear as copies of Harry.
  `--relay <host[:port]>` picks the server (default `192.168.121.42:7777`) and `--no-relay` turns it off. See
  [relay/README.md](../relay/README.md).
- **H** (dev branch, not original) switches the drawn player model between Harry and Hermione from Chamber of Secrets,
  in either game, while you control Harry (in the console and menus H types as usual). She takes Harry's animation;
  collision and gameplay are unchanged. Her files come from the HP2 install: by default `HP2Data/game` next to the HP1
  `game` folder (the launcher's layout), else `--hp2-root <folder>`. `--hermione` starts with her.
- **Options → Video → Display Mode** (in place of Color Depth; not original): Fullscreen or Windowed.
- **Gamepad** (not original: the 2001 game has no gamepad bindings). Any standard controller works, also plugged in
  while the game runs. Defaults:

  | control | action |
  |---|---|
  | left stick | move and turn (on the broom: steer) |
  | right stick | camera; in menus the cursor |
  | A (South) | jump; in menus select |
  | X (West), right trigger | cast |
  | Y (North) | look mode |
  | RB / LB | broom: speed up / slow down |
  | B (East) | skip, close; in menus back |
  | Start / Menu | the book (pause menu) |
  | d-pad | in menus: move between controls; free to bind in the game |

  Chamber of Secrets (HP2) differs: A also does the broom action; B skips a cut-scene; **Back / View** opens the map;
  the d-pad picks the duel spell (Left Rictusempra, Down Mimblewimble, Right Expelliarmus; Up drinks Wiggenweld and, in a duel, cycles the spell); the left
  stick also steers spell lessons.

  With a gamepad in use, **Options → Controls** shows the gamepad's buttons under their own names (Xbox, PlayStation
  or Nintendo) and binds gamepad buttons; with the keyboard it is the original page. A button you bind stops doing
  what it did before. B, Start and the right stick are fixed. Camera and menu cursor speed follow the mouse
  sensitivity slider in Options. In the Launcher, **Menu → Reset gamepad bindings** (under **This game**) brings the
  defaults back.
- **Launcher with a gamepad** (not original; both launchers): A selects, B goes back, LB/RB switch the game tab, Start
  opens the Menu, Y plays, the d-pad or the left stick moves between buttons and through open lists.
- **Options → Video → Interface Size** (in place of Object Detail; not original): **Smaller**, **Standard** or
  **Larger**. Menus, HUD and text are scaled by whole pixels so they stay sharp; only sizes that differ on your screen
  are offered (below 960 pixels of height, e.g. Steam Deck or 720p, Smaller would equal Standard and is not shown).
  Texture Detail works as in the original.

Optional keys in the `[HPEngine]` section of `<game folder>/HPEngineData/Default.ini`:

| key | default | meaning |
|---|---|---|
| `VisualMode` | `Enhanced` | `Original` turns the visual improvements below off and draws the 3D world as the 2001 renderer did |
| `UIScaleStep` | `0` | the Interface Size choice above (`-1`, `0`, `1`; saved by the menu) |
| `SmoothMotion` | `True` | `False`: no interpolated frames between game ticks, one frame per tick |
| `Anisotropy` | `16` | anisotropic texture filtering, `0` or `1` turns it off |
| `GamepadLookSpeed` | `24` (HP2 `72`) | right stick speed at full tilt, pixels per 1/60 s (camera; the menu cursor moves 8 at the default), before the Sensitivity slider |
| `GamepadCastLookSpeed` | `4.63` (HP1 only) | right stick speed at full tilt while Cast is held, same unit: the spell-lesson wand then moves at half the arrow keys' tracing speed |
| `GamepadCastLookCurve` | `1` (HP1 only) | while Cast is held the right stick works in every direction (a round dead zone), and its tilt is raised to this power: `1` linear like a mouse, higher is finer at small tilts and faster near full tilt |
| `GamepadDefaults` | `True` | `False`: no default gamepad bindings, only the ones you bind |

Linux: the game prefers X11 (XWayland) to native Wayland; set the environment variable `SDL_VIDEO_DRIVER=wayland` to
choose Wayland.

