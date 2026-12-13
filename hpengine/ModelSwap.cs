// NOT ORIGINAL (dev branch): H swaps the drawn player model for Hermione from the second game (HP2's
// HPModels.skhermioneMesh), also while HP1 runs. Drawing only: the player actor, its Mesh, collision and animation in
// Core are unchanged; the swapped mesh takes the player's current pose through Core's read-only
// UELevelRuntime.RetargetedPosePoints (bones by name). Her mesh and skins are read from an HP2 install (default: the
// launcher's layout, <HP1 game folder>/../HP2Data/game; --hp2-root <folder> picks another) and are named here with the
// "HP2/" prefix, which only this source resolves: no HP1 lookup can reach an HP2 file.
using HP1.UEScript;

namespace HPEngine
{
    public static class ModelSwap
    {
        public const string Prefix = "HP2/";
        const string MeshName = "skhermioneMesh";

        public static bool On;
        public static string Hp2Root;     // set by Program before the window loop; null: off
        public static string MeshPath => Prefix + _meshPath;

        static bool _tried;
        static string _meshPath;
        static UETextureSource _textures;
        static Hp1SkeletalMesh _mesh;
        static Hp1MeshHashFields _fields;
        static UERawSkeletalMesh _raw;
        static string[] _slots;
        static readonly Dictionary<string, int[]> _maps = new(StringComparer.OrdinalIgnoreCase);

        // The swap mesh, loaded on first use; null when the HP2 install or the mesh is missing (logged once).
        public static (Hp1SkeletalMesh Mesh, Hp1MeshHashFields Fields, UERawSkeletalMesh Raw, string[] Slots)? Target()
        {
            if (!_tried)
            {
                _tried = true;
                try
                {
                    if (Hp2Root is null || !Directory.Exists(Path.Combine(Hp2Root, "System")))
                        throw new DirectoryNotFoundException($"no HP2 install at {Hp2Root ?? "(none)"} (--hp2-root)");
                    var catalog = new Hp1SkeletalMeshCatalog(Path.Combine(Hp2Root, "System"));
                    var source = new UEMeshSource(catalog);
                    UEMeshSource.Entry e = source.All.FirstOrDefault(x => x.Leaf.Equals(MeshName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException($"{MeshName} is not in {Hp2Root}");
                    _meshPath = e.Path;
                    _raw = source.Skeletal(e.Path) ?? throw new InvalidDataException($"{e.Path} is not a skeletal mesh");
                    _slots = source.SlotTextures(e.Path).Select(t => string.IsNullOrEmpty(t) ? t : Prefix + t).ToArray();
                    _mesh = catalog.Get(MeshName);
                    _fields = catalog.GetHashFields(MeshName);
                    _textures = new UETextureSource(Hp2Root);
                    Console.WriteLine($"[Swap] {e.Path} from {Hp2Root}: {_raw.numPoints} points, {_mesh.Bones.Length} bones");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Swap] unavailable: {ex.Message}");
                    _mesh = null;
                }
            }
            return _mesh is null ? null : (_mesh, _fields, _raw, _slots);
        }

        // The swap mesh's points in the player's current pose (Core, read only); null when there is no pose to copy.
        public static UEVector[] Pose(UELevelRuntime rt, int actorId, string actorMesh)
        {
            if (Target() is not { } t || rt.FindActorById(actorId) is not { } actor) return null;
            if (actor.GetProp(PK.Mesh) is not UEResourceRef meshRef || rt.MeshCatalog is null) return null;
            Hp1SkeletalMesh source;
            try { source = rt.MeshCatalog.Get(meshRef); } catch (Exception) { return null; }
            if (source is null) return null;
            if (!_maps.TryGetValue(actorMesh, out int[] map))
            {
                _maps[actorMesh] = map = UELevelRuntime.RetargetBoneMap(source, t.Mesh);
                Console.WriteLine($"[Swap] {actorMesh}: {map.Count(j => j >= 0)} of {map.Length} bones follow the player");
            }
            return rt.RetargetedPosePoints(actor, source, t.Mesh, t.Fields, map);
        }

        // Texture data for an "HP2/" path; null for any other path.
        public static UETextureSource.TextureData Texture(string path)
            => path is not null && path.StartsWith(Prefix, StringComparison.Ordinal) && Target() is not null ? _textures.Get(path[Prefix.Length..]) : null;

        public static bool IsSwapPath(string path) => path is not null && path.StartsWith(Prefix, StringComparison.Ordinal);
    }
}
