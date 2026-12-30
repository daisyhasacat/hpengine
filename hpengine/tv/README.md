# On an Apple TV

macOS only, off unless `HPENGINE_TV=1`. The window, the sound and the gamepad move to nxnative's TV app over the local
network; the sender is nxnative's `libnxtv` (its `dm/tvlib`, `docs/tv-streaming.md`). NOT ORIGINAL, presentation and input
device only: Core sees a focused window of the TV's size and a gamepad.

- `hptv.m`: the native half. SDL's GPU API gives out no Metal objects, so the frame is copied where SDL presents it
  (`presentDrawable:`), in the same command buffer. While a TV has the game, the window is transparent and silent, the
  layer has the TV's size and nothing is presented on the Mac.
- `../TvStream.cs`: the managed half. The window loop follows the TV's refresh instead of the display's (`FramePacer.Early`);
  the Mac's focus, pointer and mouse are ignored, and the pointer is not captured.
- `build.sh`, `app.sh`: `NXTV_ROOT=<nxnative>/dm/tvlib sh hpengine/tv/app.sh <output folder>` builds `HP1 TV.app` and
  `HP2 TV.app`, the engine without game files. Two apps, because the launcher knows a running game by its command and macOS
  asks for the local network once per app.

Start: `HPEngine --root <game>`; HP2 also needs `--hp2-savedir <dir> --hp2-cmdline " -LOADGAME=0  -SAVESLOT=<n>"`, as the
launcher passes them (its New Game and slot pages have no counterpart on the TV). With `DM_TV_LAUNCHED=1` the start waits
up to 6 s for the TV, so that HP2, which fixes its menu scale at the first frame, takes the TV's size.

Measured over loopback with the TV app's receiver, 4K: 60 fps, 18-22 ms from the drawn frame to the decoded one, no frame lost.
