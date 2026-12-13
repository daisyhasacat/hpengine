// Ghost light list (hpengine/Net/GhostLights.cs). The defect it fixes: a ghost lit with the LOCAL player's list gets lights
// whose radius does not reach it; VertexLight's negative attenuation drives a channel below 0 and the original's clamp
// turns it into a full 1.0 (the flat pink/yellow ghost). No game files: synthetic level lights.
using HP1.UEScript;
using HPEngine.Net;

namespace RelayTests
{
    static class GhostLightTests
    {
        static UEActorLighting.Source Light(int id, float x, float y, float z, float radius, float r, float g, float b, bool isStatic = true, bool special = false)
            => new() { Position = new UEVector(x, y, z), Radius = radius, RadiusInner = 0f, R = r, G = g, B = b, ObjectId = id, ExportIndex = id,
                       Brightness = 64, Static = isStatic, SpecialLit = special };

        public static void Run(Action<bool, string> check)
        {
            Console.WriteLine("branch: ghost light selection (GhostLights.Select) ran");
            var player = new UEVector(0f, 0f, 0f);
            var ghost = new UEVector(600f, 0f, 0f);
            var lights = new List<UEActorLighting.Source>
            {
                Light(1, -50f, 0f, 50f, 300f, 0.2f, 0.9f, 0.1f),     // reaches the player only
                Light(2, 650f, 0f, 50f, 300f, 0.3f, 0.25f, 0.2f),     // reaches the ghost only
                Light(3, 600f, 50f, 50f, 300f, 0.5f, 0.5f, 0.5f, special: true),   // bSpecialLit: not for a normal actor
            };
            var into = new UEActorLighting.Exported[UEActorLighting.ExportCap];

            int nPlayer = GhostLights.Select(lights, player, false, 99, into);
            check(nPlayer == 1 && into[0].ObjectId == 1, $"at the player: light 1 only (got {nPlayer})");
            var playerList = into.Take(nPlayer).ToArray();

            int nGhost = GhostLights.Select(lights, ghost, false, 99, into);
            check(nGhost == 1 && into[0].ObjectId == 2, $"at the ghost: light 2 only (got {nGhost}, first {(nGhost > 0 ? into[0].ObjectId : -1)})");
            check(GhostLights.Select(lights, ghost, true, 99, into) == 1 && into[0].ObjectId == 3, "bSpecialLit actor: the special light only");
            check(GhostLights.Select(lights, ghost, false, 2, into) == 0, "the actor's own light is not a record");

            // The symptom: a ghost vertex facing the player's light, lit with the player's list, saturates a channel from below 0.
            var p = new UEVector(600f, 0f, 50f); var n = new UEVector(-1f, 0f, 0f); var eye = new UEVector(600f, -300f, 100f);
            var amb = (0.05f, 0.05f, 0.05f);
            var (r0, g0, b0) = UEActorLighting.VertexLight(p, n, eye, playerList, playerList.Length, amb, 1f, 0f, 0f, 0f, false);
            Console.WriteLine($"  ghost vertex with the player's list: ({r0:G3}, {g0:G3}, {b0:G3})");
            check(r0 == 1f && g0 == 1f && b0 == 1f, "with the player's list the ghost vertex is clamped to full white (the defect reproduced)");
            GhostLights.Select(lights, ghost, false, 99, into);
            var ghostList = into.Take(1).ToArray();
            var (r1, g1, b1) = UEActorLighting.VertexLight(p, new UEVector(1f, 0f, 0f), eye, ghostList, 1, amb, 1f, 0f, 0f, 0f, false);
            Console.WriteLine($"  ghost vertex with its own list: ({r1:G3}, {g1:G3}, {b1:G3})");
            check(r1 < 1f && g1 < 1f && b1 < 1f && r1 > 0.05f, "with its own list the ghost vertex gets a normal, unclamped colour");

            // Cap (Gather: a static light is rejected once 3 statics are attached).
            var many = Enumerable.Range(10, 5).Select(i => Light(i, 600f + i, 0f, 0f, 300f, 0.1f, 0.1f, 0.1f)).ToList();
            check(GhostLights.Select(many, ghost, false, 99, into) == 3, "at most 3 static lights");
        }
    }
}
