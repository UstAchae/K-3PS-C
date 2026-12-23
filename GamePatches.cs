using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.Animations;
using EFT.Hideout;
using EFT.InventoryLogic;
using HarmonyLib;
using RenderStackStructure.Core;
using UnityEngine;

namespace EFTNewCamera;

// Every game method this line patches, in one place. In native code a patch can go in and never run (the method built into
// its callers), without an error: each hook here says that it ran, and what has not run is said once in the log (Report). One not
// found, or whose machine code other methods share, is left out and said, and the rest still go in.
internal static class GamePatches
{
    // One flag per patched method, set by the hook itself (cheap: some run for every body, every frame).
    internal enum Id { PreCull, VisualPass, Movement, Look, IsVisible, RotateHead, SetStrategy, BodyRenders, SlotModel, InteractionRay, Escape, HideoutView, HideoutArea, HideoutBack, HeldWeapon, Count }

    internal static readonly bool[] Ran = new bool[(int)Id.Count];
    private static readonly (string Name, bool Expected)?[] Patched = new (string, bool)?[(int)Id.Count];

    internal static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid);
        // The camera, before anything of the frame is worked out from it.
        Patch(harmony, Id.PreCull, typeof(RenderStack), "OnCameraPreCull", new[] { typeof(Camera) }, true, prefix: Hook(typeof(NewCameraSwitch), nameof(NewCameraSwitch.RenderStackPreCull)));
        // The body and the head.
        Patch(harmony, Id.VisualPass, typeof(Player), "VisualPass", Type.EmptyTypes, true, postfix: Hook(typeof(AimArms), nameof(AimArms.VisualPassPostfix), Priority.Last));
        // (Player.MovementUpdate, which only calls this one, is built into its caller.)
        Patch(harmony, Id.Movement, typeof(MovementContext), "ManualUpdate", new[] { typeof(float) }, true, postfix: Hook(typeof(AimArms), nameof(AimArms.MovementUpdatePostfix)));
        Patch(harmony, Id.Look, typeof(Player), "Look", null, true,
            prefix: Hook(typeof(AimArms), nameof(AimArms.LookPrefix)), postfix: Hook(typeof(AimArms), nameof(AimArms.LookPostfix)));
        // (EFT 1.3.5's VisualPass no longer asks this for the player's own body, read from its machine code; others, as the
        // shot effects, still do.)
        Patch(harmony, Id.IsVisible, AccessTools.PropertyGetter(typeof(Player), nameof(Player.IsVisible)), "Player.IsVisible", false, postfix: Hook(typeof(AimArms), nameof(AimArms.VisiblePostfix)));
        Patch(harmony, Id.RotateHead, typeof(PlayerBones), "RotateHead", null, true,
            prefix: Hook(typeof(AimArms), nameof(AimArms.RotateHeadPrefix)), postfix: Hook(typeof(AimArms), nameof(AimArms.RotateHeadPostfix), Priority.Last));
        Patch(harmony, Id.SetStrategy, typeof(ProceduralWeaponAnimation), "SetStrategy", new[] { typeof(EPointOfView) }, false, prefix: Hook(typeof(AimArms), nameof(AimArms.SetStrategyPrefix)));
        Patch(harmony, Id.BodyRenders, typeof(PlayerBody), "UpdatePlayerRenders", null, true, postfix: Hook(typeof(BodyVisibility), nameof(BodyVisibility.UpdatePlayerRendersPostfix), Priority.Last));
        Patch(harmony, Id.SlotModel, typeof(PlayerBody.SlotView), "CreateAndParent", new[] { typeof(PlayerBody), typeof(GameObject) }, false, postfix: Hook(typeof(BodyVisibility), nameof(BodyVisibility.ParentEquipmentModelPostfix), Priority.Last));
        // What is looked at.
        Patch(harmony, Id.InteractionRay, AccessTools.PropertyGetter(typeof(Player), nameof(Player.InteractionRay)), "Player.InteractionRay", true, prefix: Hook(typeof(InteractionRay), nameof(InteractionRay.Prefix)));
        // The hideout.
        Patch(harmony, Id.Escape, typeof(HideoutPlayerOwner), "TranslateExitScreenInput", null, false,
            prefix: Hook(typeof(HideoutEscape), nameof(HideoutEscape.Prefix)), finalizer: Hook(typeof(HideoutEscape), nameof(HideoutEscape.Finalizer)));
        Patch(harmony, Id.HideoutView, typeof(HideoutPlayerOwner), "SetPointOfView", null, false, prefix: Hook(typeof(HideoutAreaView), nameof(HideoutAreaView.ViewPrefix)));
        Patch(harmony, Id.HideoutArea, typeof(HideoutScreenRear), "EnterHideoutMode", null, false, prefix: Hook(typeof(HideoutAreaView), nameof(HideoutAreaView.EnterPrefix)));
        Patch(harmony, Id.HideoutBack, typeof(HideoutScreenOverlay), "EnterHideoutMode", null, false, postfix: Hook(typeof(HideoutAreaView), nameof(HideoutAreaView.LeavePostfix)));
        // The slot views' choice of what to show, the item worn or none while it is held: a compiler-made method, found by
        // what it takes and gives.
        List<MethodInfo> held = typeof(PlayerBody.SlotView).GetNestedTypes(AccessTools.all)
            .SelectMany(t => t.GetMethods(AccessTools.all | BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType == typeof(Item) && m.GetParameters() is { Length: 2 } p && p[0].ParameterType == typeof(Item) && p[1].ParameterType == typeof(Item)).ToList();
        Patch(harmony, Id.HeldWeapon, held.Count == 1 ? held[0] : null, "SlotView's held-weapon choice", false, postfix: Hook(typeof(HideoutGear), nameof(HideoutGear.HeldPostfix)));
        Plugin.Log?.LogInfo($"{Patched.Count(p => p != null)} of {Patched.Length} game methods patched.");
    }

    private static HarmonyMethod Hook(Type owner, string name, int priority = -1) => new(AccessTools.Method(owner, name)) { priority = priority };

    private static void Patch(Harmony harmony, Id id, Type type, string method, Type[]? parameters, bool expected, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? finalizer = null) =>
        Patch(harmony, id, AccessTools.DeclaredMethod(type, method, parameters), type.Name + "." + method, expected, prefix, postfix, finalizer);

    private static void Patch(Harmony harmony, Id id, MethodInfo? target, string name, bool expected, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? finalizer = null)
    {
        if (target == null)
        {
            Plugin.Log?.LogWarning($"Not patched ({name}): the game method was not found.");
            return;
        }
        if (target.CustomAttributes.Any(a => a.AttributeType.Name == "SharedBodyAttribute"))
        {
            Plugin.Log?.LogWarning($"Not patched ({name}): other game methods share its machine code.");
            return;
        }
        try
        {
            harmony.Patch(target, prefix: prefix, postfix: postfix, finalizer: finalizer);
            Patched[(int)id] = (name, expected);
        }
        catch (Exception e)
        {
            Plugin.Log?.LogError($"Patching {name} failed: {e}");
        }
    }

    // Said once the player has walked about for a while: which of the patched methods have run.
    internal static void Report()
    {
        string Names(bool ran, bool? expected) => string.Join(", ", Patched
            .Where((p, i) => p != null && Ran[i] == ran && (expected == null || p.Value.Expected == expected)).Select(p => p!.Value.Name));
        Plugin.Log?.LogInfo($"Patches run so far: {Names(true, null)}.");
        if (Names(false, true) is { Length: > 0 } never)
            Plugin.Log?.LogWarning($"Patched but never run (expected to by now): {never}.");
        if (Names(false, false) is { Length: > 0 } other)
            Plugin.Log?.LogInfo($"Not run yet (only at their own occasions): {other}.");
    }
}
