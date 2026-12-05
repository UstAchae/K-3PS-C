using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace EFTNewCamera;

// Another mod's Harmony patches, taken out of the game and put back as they were, for a mod with no switch of its
// own (SPTRecoilReworkLegacy, shwng's Auto Stances): every patch whose method is in that mod's assembly.
internal sealed class OtherModPatches
{
    private readonly Assembly _mod;
    private readonly List<Removed> _taken = new();

    private readonly struct Removed
    {
        internal readonly MethodBase Original;
        internal readonly HarmonyPatchType Kind;
        internal readonly Patch Patch;

        internal Removed(MethodBase original, HarmonyPatchType kind, Patch patch)
        {
            Original = original;
            Kind = kind;
            Patch = patch;
        }
    }

    internal OtherModPatches(Assembly mod) => _mod = mod;

    internal void TakeOut()
    {
        _taken.Clear();
        foreach (MethodBase original in Harmony.GetAllPatchedMethods())
        {
            HarmonyLib.Patches? info = Harmony.GetPatchInfo(original);
            if (info == null)
                continue;
            Collect(original, HarmonyPatchType.Prefix, info.Prefixes);
            Collect(original, HarmonyPatchType.Postfix, info.Postfixes);
            Collect(original, HarmonyPatchType.Transpiler, info.Transpilers);
            Collect(original, HarmonyPatchType.Finalizer, info.Finalizers);
        }
        foreach (Removed removed in _taken)
            new Harmony(removed.Patch.owner).Unpatch(removed.Original, removed.Patch.PatchMethod);
    }

    private void Collect(MethodBase original, HarmonyPatchType kind, IEnumerable<Patch> patches)
    {
        foreach (Patch patch in patches)
        {
            if (patch.PatchMethod?.DeclaringType?.Assembly == _mod)
                _taken.Add(new Removed(original, kind, patch));
        }
    }

    internal void PutBack()
    {
        foreach (Removed removed in _taken)
        {
            Patch patch = removed.Patch;
            HarmonyMethod method = new HarmonyMethod(patch.PatchMethod, patch.priority, patch.before, patch.after);
            Harmony harmony = new Harmony(patch.owner);
            switch (removed.Kind)
            {
                case HarmonyPatchType.Prefix:
                    harmony.Patch(removed.Original, prefix: method);
                    break;
                case HarmonyPatchType.Postfix:
                    harmony.Patch(removed.Original, postfix: method);
                    break;
                case HarmonyPatchType.Transpiler:
                    harmony.Patch(removed.Original, transpiler: method);
                    break;
                case HarmonyPatchType.Finalizer:
                    harmony.Patch(removed.Original, finalizer: method);
                    break;
            }
        }
        _taken.Clear();
    }
}
