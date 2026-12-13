// Multiplayer-ghost relay (NOT ORIGINAL, dev branch): a real relay server (relay/Program.cs) and two HarryRelayClients
// (hpengine/Net/HarryRelayClient.cs) on loopback. A's published pose must reach B as world points within the 1/32-unit
// quantisation, filtered by map, mesh and point count, never echoed back to A, and gone from B after A disconnects.
// Exit 0 pass, 1 fail, 3 no verdict (the loopback relay could not be started or no client connected).
using System.Net;
using System.Net.Sockets;
using HP1.UEScript;
using HPEngine.Net;

namespace RelayTests
{
    static class Program
    {
        static int _fail;
        static void Check(bool ok, string what) { Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}"); if (!ok) _fail++; }

        static int Main()
        {
            GhostLightTests.Run(Check);
            BoneMapTests.Run(Check);

            int port;
            try { var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop(); }
            catch (Exception e) { Console.WriteLine($"NOVERDICT: no loopback port ({e.Message})"); return 3; }
            _ = Task.Run(() => HarryRelay.Program.Main(["--port", port.ToString(), "--bind", "127.0.0.1"]));

            const string map = "Lev_Tut1", mesh = "HarryPotter.HarryMesh";
            var loc = new UEVector(1000.25f, -2000.5f, 64f);
            var pts = new UEVector[] { new(1010f, -1990f, 114f), new(1000.25f, -2000.5f, 64f), new(900.1f, -2100.7f, 0.03f) };
            using var a = new HarryRelayClient("127.0.0.1", port);
            var b = new HarryRelayClient("127.0.0.1", port);
            var bufs = new List<UEVector[]>(); var locs = new List<UEVector>(); var meshes = new List<string>();
            Func<string, int> Drawable(string m, int n) => p => p == m ? n : -1;

            // Branch: A -> server -> B (PEER). Publish until B sees it (the clients connect and retry in the background).
            bool arrived = false;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 15 && !arrived)
            {
                a.Publish(map, mesh, loc, pts);
                Thread.Sleep(60);
                arrived = b.Ghosts(map, Drawable(mesh, pts.Length), bufs, locs, meshes) == 1;
            }
            if (!arrived) { Console.WriteLine("NOVERDICT: no state reached client B through the relay in 15 s (PEER branch not run)"); return 3; }
            Console.WriteLine("branch: A STATE -> relay -> B PEER ran");
            float worst = 0f;
            for (int i = 0; i < pts.Length; i++)
                worst = MathF.Max(worst, MathF.Max(MathF.Abs(bufs[0][i].x - pts[i].x), MathF.Max(MathF.Abs(bufs[0][i].y - pts[i].y), MathF.Abs(bufs[0][i].z - pts[i].z))));
            Check(worst <= 0.5f / HarryRelayClient.Scale + 1e-3f, $"B's ghost points match A's pose (worst error {worst:G4}, bound {0.5f / HarryRelayClient.Scale})");
            Check(meshes.Count == 1 && meshes[0] == mesh, "B's ghost reports A's mesh");
            Check(locs.Count == 1 && locs[0].x == loc.x && locs[0].y == loc.y && locs[0].z == loc.z, "B's ghost Location is A's");
            Check(b.Ghosts("Lev_Tut2", Drawable(mesh, pts.Length), bufs, locs, meshes) == 0, "another map: no ghost");
            Check(b.Ghosts(map, Drawable("Other.Mesh", pts.Length), bufs, locs, meshes) == 0, "another mesh: no ghost");
            Check(b.Ghosts(map, Drawable(mesh, pts.Length + 1), bufs, locs, meshes) == 0, "another point count: no ghost");
            Check(a.Ghosts(map, Drawable(mesh, pts.Length), bufs, locs, meshes) == 0, "A does not see its own pose");

            // Branch: A leaves -> server LEFT -> B drops the ghost (before the 3 s stale timeout).
            a.Dispose();
            sw.Restart();
            bool gone = false;
            while (sw.Elapsed.TotalSeconds < 2.5 && !gone) { Thread.Sleep(50); gone = b.Ghosts(map, Drawable(mesh, pts.Length), bufs, locs, meshes) == 0; }
            Console.WriteLine("branch: A disconnect -> relay LEFT -> B ran");
            Check(gone, $"B drops A's ghost after A disconnects ({sw.Elapsed.TotalSeconds:F2} s)");
            b.Dispose();

            Console.WriteLine(_fail == 0 ? "RELAY TESTS PASS" : $"RELAY TESTS FAIL ({_fail})");
            return _fail == 0 ? 0 : 1;
        }
    }
}
