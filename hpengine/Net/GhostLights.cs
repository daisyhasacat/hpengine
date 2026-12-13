// NOT ORIGINAL (dev branch, multiplayer ghosts; Net/HarryRelayClient.cs): the light list of a relay ghost.
//
// A ghost is drawn with the local player's snapshot, but it stands somewhere else. The local player's list (Core's
// UEActorLighting.Gather at the PLAYER's Location) holds lights whose radius reaches the player, not the ghost. In
// VertexLight a light farther than its radius gives a negative attenuation, the channel sum goes negative, and the
// original's clamp (UEActorLighting.Saturate: unsigned compare) turns a negative channel into full 1.0, so the ghost
// showed flat pink and yellow patches. Here the list is chosen at the GHOST's Location with Gather's distance gate,
// score, threshold and cap, reading Core's level light list (UEActorLighting.Lights) only. Not done, because each
// writes Core state or needs it: the per-actor fade cache (lights enter at full strength), the leaf sublist pass order
// and the line-of-sight trace (a light behind a wall can light a ghost).
using HP1.UEScript;

namespace HPEngine.Net
{
    public static class GhostLights
    {
        // Fills `into` and returns the count. selfId: the drawn actor's ObjectId (its own light is never a record, Gather).
        public static int Select(IReadOnlyList<UEActorLighting.Source> lights, UEVector at, bool specialLit, int selfId,
            UEActorLighting.Exported[] into)
        {
            var cand = new List<(int Index, int Score)>();
            for (int i = 0; i < lights.Count; i++)
            {
                UEActorLighting.Source L = lights[i];
                if (L.SpecialLit != specialLit) continue;
                float dx = L.Position.x - at.x, dy = L.Position.y - at.y, dz = L.Position.z - at.z;
                float d2 = (dz * dz + dy * dy) + dx * dx;
                if (!(L.Radius * L.Radius > d2)) continue;
                float dist = FogMap.FastSqrt(d2);
                cand.Add((i, (int)MathF.Round((1f - dist / L.Radius) * L.Brightness * 1024f, MidpointRounding.ToEven)));
            }
            // Highest score first; equal scores keep list order.
            var sorted = cand.Select((c, k) => (c.Index, c.Score, k)).OrderByDescending(c => c.Score).ThenBy(c => c.k).ToList();
            int total = 0, statics = 0, threshold = -1, count = 0;
            foreach (var (index, score, _) in sorted)
            {
                UEActorLighting.Source L = lights[index];
                if (score < threshold || (L.Static ? statics : total) > 2) continue;
                if (threshold == -1) threshold = (score + ((score >> 31) & 7)) >> 3;
                total++;
                if (L.Static) statics++;
                if (L.ObjectId == selfId || count >= into.Length) continue;
                into[count++] = new UEActorLighting.Exported
                {
                    Position = L.Position,
                    Radius = L.Ambient ? -L.Radius : L.Radius,
                    RadiusInner = L.RadiusInner,
                    R = L.R,
                    G = L.G,
                    B = L.B,
                    ExportIndex = L.ExportIndex,
                    ObjectId = L.ObjectId,
                    Dark = L.Dark,
                };
            }
            return count;
        }
    }
}
