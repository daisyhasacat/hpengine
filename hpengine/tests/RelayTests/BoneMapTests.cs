// H model swap (NOT ORIGINAL, dev branch): UELevelRuntime.RetargetBoneMap, the bone-name rule that lets HP2's Hermione take
// HP1 Harry's pose (names from the shipped skeletons: HP1 skharryMesh `Harry …`, HP2 skhermioneMesh `bip01 …`).
using HP1.UEScript;

namespace RelayTests
{
    static class BoneMapTests
    {
        static Hp1SkeletalMesh Mesh(params string[] bones)
            => new(bones[0], bones.Select((n, i) => new Hp1Bone(n, i == 0 ? 0 : 0, 0)).ToArray(),
                new Dictionary<string, Hp1AnimSequence>(), new UEVector(1, 1, 1), default, 0, 0, 0, default);

        public static void Run(Action<bool, string> check)
        {
            Console.WriteLine("branch: retarget bone map (UELevelRuntime.RetargetBoneMap) ran");
            var harry = Mesh("Harry", "Harry Pelvis", "Harry L Thigh", "LeftHand", "glasses", "Harryx Pelvis");
            var hermione = Mesh("bip01", "bip01 Pelvis", "BIP01 l thigh", "LeftHand", "face_root", "bip01x Pelvis", "~Cloak01 Pelvis", "bip01");
            int[] map = UELevelRuntime.RetargetBoneMap(harry, hermione);
            int[] want = { 0, 1, 2, 3, -1, -1, -1, 0 };
            check(map.SequenceEqual(want), $"bone map [{string.Join(",", map)}] == [{string.Join(",", want)}] (root, root-prefixed, case, same name, no match, no word boundary, other rig)");
            check(UELevelRuntime.RetargetBoneMap(hermione, hermione).Select((j, i) => j == i || hermione.Bones[i].Name == "bip01").All(x => x),
                "same skeleton: every bone maps to itself");
        }
    }
}
