# Harry relay (dev branch, not original)

A small TCP server for multiplayer ghosts. Every HPEngine window that is connected sends its player's drawn pose about 20
times a second. The server keeps each client's latest pose and forwards it to the other clients. Each client draws the
other players who are on the same map as extra copies of its own Harry. The ghosts are drawn by the frontend only: they
do not collide, trigger anything, or change the game.

    dotnet run --project relay/HarryRelay.csproj -c Release -- [--port 7777] [--bind 0.0.0.0]

Every 5 seconds the server prints each connected client's map and position.

The game connects at start-up and keeps retrying, so the server can be started before or after the game. The default
server is `192.168.121.42:7777`. Use `--relay <host[:port]>` to pick another server (for an iPad, the Mac's address in the
Xcode scheme's arguments) and `--no-relay` to turn the feature off. Snapshots (`--shot`, `--video`), window scripts and
offscreen judge windows never connect.

What a peer sees:
- a ghost appears only while both players are on the same map and the viewer can draw its mesh: the viewer's own player
  mesh, or Hermione when that player swapped with H (read from the viewer's HP2 install);
- it uses the viewer's own Harry for skins, opacity, zone ambient and draw order. If the viewer's Harry is not drawn
  this frame (for example in a cut-scene), no ghosts are drawn either;
- its lights are picked at its own position with the game's distance, score and cap rules
  (`hpengine/Net/GhostLights.cs`), but without the game's line-of-sight test and fade-in, so a light behind a wall can
  light a ghost and lights switch on at once;
- ghosts get no vertex fog and no per-triangle sort;
- a peer that has sent nothing for 3 s (in a menu, loading) is hidden. A peer that disconnects disappears at once.

Bandwidth is about 6 bytes per mesh vertex per update, which is fine on a LAN. The wire format is described in
`hpengine/Net/HarryRelayClient.cs`. The check is `hpengine/tests/RelayTests`, which runs a server and two clients on
loopback.
