// NOT ORIGINAL (dev branch, H: player model swap; hpengine/ModelSwap.cs): another skeletal mesh posed like an actor.
//
// The original only poses a mesh with its own (or its SkelAnim's) animation. Here a second mesh, possibly from another
// game's install, takes the actor's CURRENT pose: after Core's GetFrame has filled the actor's skeleton cache (ApplyAnim:
// animation, tween, channels), each target bone copies the local rotation of the source bone with the same name, keeps
// its own reference position (its own bone lengths), and the root also takes the source root's offset from its
// reference position (walk bob, crouch). The vertices then come from the GetFrame body (PosePoints) with the TARGET's
// mesh coords (MeshCoordsOf with its Origin, Scale, RotOrigin and bounds: bAlignBottom puts its feet where the actor's
// collision cylinder ends).
//
// Bone names are matched exactly, case-insensitively: the same name, else the target name with its root bone's name as
// the first word replaced by the source root's name (HP2 `bip01 L Thigh` <- HP1 `Harry L Thigh`). A target bone with no
// match keeps its reference pose (it still follows its parent).
//
// Read only: reads the actor's properties and its skeleton cache, writes nothing (no cache, no memo, no property).
using System;
using System.Collections.Generic;
using Vector3 = HP1.UEScript.UEVector;

namespace HP1.UEScript
{
    public sealed partial class UELevelRuntime
    {
        // Per target bone, the source bone it copies (-1: none).
        public static int[] RetargetBoneMap(Hp1SkeletalMesh source, Hp1SkeletalMesh target)
        {
            var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < source.Bones.Length; i++) byName.TryAdd(source.Bones[i].Name, i);
            string srcRoot = source.Bones.Length > 0 ? source.Bones[0].Name : null;
            string dstRoot = target.Bones.Length > 0 ? target.Bones[0].Name : null;
            var map = new int[target.Bones.Length];
            for (int i = 0; i < map.Length; i++)
            {
                string n = target.Bones[i].Name;
                if (byName.TryGetValue(n, out int j)) { map[i] = j; continue; }
                map[i] = -1;
                if (srcRoot is null || dstRoot is null) continue;
                if (string.Equals(n, dstRoot, StringComparison.OrdinalIgnoreCase)) map[i] = byName.GetValueOrDefault(srcRoot, -1);
                else if (n.Length > dstRoot.Length && n[dstRoot.Length] == ' ' && n.StartsWith(dstRoot, StringComparison.OrdinalIgnoreCase)
                    && byName.TryGetValue(srcRoot + n[dstRoot.Length..], out j)) map[i] = j;
            }
            return map;
        }

        // World vertices of `target` in the actor's current pose; null when the actor has no posed skeleton this frame (no
        // skeletal Mesh, no GetFrame yet, or its mesh is not `source`).
        public Vector3[] RetargetedPosePoints(UEObject actor, Hp1SkeletalMesh source, Hp1SkeletalMesh target,
            Hp1MeshHashFields targetFields, int[] map)
        {
            if (actor is null || !_skelCache.TryGetValue(AnimSourceOf(actor), out SkelCache cache) || !cache.HasPose) return null;
            BonePlace[] src = cache.Places;
            if (src is null || src.Length != source.Bones.Length || map.Length != target.Bones.Length) return null;
            var places = new BonePlace[target.Bones.Length];
            for (int i = 0; i < places.Length; i++)
            {
                BonePlace p = RefPlace(target.Bones[i]);
                int j = map[i];
                if (j >= 0)
                {
                    BonePlace s = src[j];
                    p.QX = s.QX; p.QY = s.QY; p.QZ = s.QZ; p.QW = s.QW;
                    if (i == 0)
                    {
                        Vector3 r = source.Bones[j].Position;
                        p.Pos = new Vector3(p.Pos.x + (s.Pos.x - r.x), p.Pos.y + (s.Pos.y - r.y), p.Pos.z + (s.Pos.z - r.z));
                    }
                }
                places[i] = p;
            }
            return PosePoints(target, MeshCoordsOf(actor, targetFields), places);
        }
    }
}
