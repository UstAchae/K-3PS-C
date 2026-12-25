using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using EFT.Visual;
using UnityEngine;

namespace EFTNewCamera;

// The player's goggles on the models of the player shown elsewhere (the overview, the inventory, the loading screen): their
// mount set as it is worn, by the settings kept for its item, and their eyepieces' light on the face. A model is given both
// when the game puts a slot's model on it, and both are taken off before that model goes back to the game's pool; the worn
// mount too. Nothing searched per frame.
// (From NightVisionPreviewMounts.cs for the SPT 5.0.0 line. Their pods: EyepiecePods.cs.)
internal static partial class NightVisionEyepieces
{
    private sealed class Preview
    {
        internal GameObject Model = null!;
        internal Transform Device = null!;
        internal PlayerBody Body = null!;
        internal MountRig? Rig;                 // none: its mount has no settings kept, or is none that can be set
        internal readonly List<LODGroup> Levels = new();        // switched off meanwhile, and what is of their coarser levels alone
        internal readonly List<Renderer> Coarser = new();
        internal bool Tried;
        internal NightVisionDevice? Switch;
        internal PodNodes? Pods;                // none: its eyepieces do not swing up
        internal string? PodsItem;
        internal int PodsVersion = -1;
    }

    private static readonly List<Preview> _previews = new();
    private static int _previewSettingsRead;

    // The gear on every head as the game put it there, the mod on or off: what hangs on one is let go as the master switch goes off,
    // and given to it again as it comes on (the user's word, 2026-12-24: until dev.48 a model dressed meanwhile stayed as the game
    // has it until it was dressed anew).
    private static readonly List<(PlayerBody.SlotView View, GameObject Model)> _dressed = new();
    private static bool _shownOn;

    private static void Dressed(PlayerBody.SlotView view, GameObject? model)
    {
        for (int i = _dressed.Count - 1; i >= 0; i--)
        {
            if (_dressed[i].Model == null || Il2.Same(_dressed[i].View, view) || Il2.Same(_dressed[i].Model, model))
                _dressed.RemoveAt(i);
        }
        if (model != null)
            _dressed.Add((view, model));
    }

    // The master switch just come on.
    private static void DressAgain()
    {
        int again = 0;
        foreach ((PlayerBody.SlotView view, GameObject model) in _dressed.ToArray())
        {
            if (model == null || !Il2.Same(view.Model, model))
                continue;
            SlotModelPostfix(view, model);
            again++;
        }
        if (again > 0)
            Plugin.Log?.LogInfo($"Goggles on models of the player: the mod switched on, {again} pieces of headgear set again, {_previews.Count} of them goggles on a model shown apart.");
    }

    internal static void SlotModelPostfix(PlayerBody.SlotView __instance, GameObject model)
    {
        try
        {
            PlayerBody? body = __instance._playerBody;
            if (body == null || model == null || Array.IndexOf(FaceSlots, __instance.EquipmentSlot) < 0)
                return;
            Dressed(__instance, model);
            if (!NewCameraSwitch.Enabled)
                return;
            Forget(model);
            Player? wearer = Above<Player>(body.transform);
            if (wearer != null && wearer.IsYourPlayer)
            {
                KeepOwnPods(model);             // (the worn ones else: EyepieceWorn.cs)
                return;
            }
            if (wearer == null && __instance.EquipmentSlot == EquipmentSlot.Headwear)
                HeadwearTilt.Show(body, model.transform, __instance.ContainedItem?.Value);
            if (DeviceOn(model, out Device kind, out NightVisionDevice? device, out Item? _) is not { } node)
                return;
            if (device != null)
                ShowGlow(model, node, kind, device, others: wearer != null);
            if (wearer == null)
                _previews.Add(new Preview { Model = model, Device = node, Body = body, Switch = device, Pods = ShownPods(kind, device) });
        }
        catch (Exception e)
        {
            Il2.Once($"Goggles on a model of the player not set (said once): {e}");
        }
    }

    internal static void SlotModelGoingPrefix(PlayerBody.SlotView __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.SlotGoing] = true;
        try
        {
            GameObject? model = __instance.Model;
            if (model == null)
                return;
            if (Array.IndexOf(FaceSlots, __instance.EquipmentSlot) >= 0)
                Dressed(__instance, null);
            Forget(model);
            if (_mountOf != null && _mountOf.IsChildOf(model.transform))
                ReleaseMount();
            LetOwnPodsGo(model.transform);
            GunBounds.GiveBack(model.transform);
            BodyVisibility.DropGone(__instance);
        }
        catch (Exception e)
        {
            Il2.Once($"Goggles on a model going not let go of (said once): {e}");
        }
    }

    private static void Forget(GameObject model)
    {
        ForgetGlow(model);
        HeadwearTilt.Forget(model.transform);
        for (int i = _previews.Count - 1; i >= 0; i--)
        {
            if (!Il2.Same(_previews[i].Model, model))
                continue;
            Whole(_previews[i]);
            _previews.RemoveAt(i);
        }
    }

    private static void Whole(Preview shown)
    {
        shown.Rig?.Release();
        shown.Rig = null;
        if (shown.Pods != null && shown.Pods.Root != null)
            shown.Pods.Turn(0);
        shown.Pods = null;
        foreach (LODGroup group in shown.Levels)
        {
            if (group != null)
                group.enabled = true;
        }
        foreach (Renderer renderer in shown.Coarser)
        {
            if (renderer != null)
                renderer.forceRenderingOff = false;
        }
        shown.Levels.Clear();
        shown.Coarser.Clear();
    }

    // The goggles with all they hang from: the outermost of the slots for them on a player's head; an item's model whole.
    private static Transform TopOf(Preview shown)
    {
        if (shown.Body == null)
            return shown.Model.transform;
        Transform? top = null;
        for (Transform? t = shown.Device; t != null && !Il2.Same(t, shown.Model.transform); t = t.parent)
        {
            if (t.name.StartsWith("mod_nvg", StringComparison.Ordinal))
                top = t;
        }
        return top ?? shown.Device;
    }

    // Only the finest level of what hangs under `top` drawn, however far off. (LODGroup.ForceLOD is not to be had in this build.)
    private static void KeepFinest(Preview shown, Transform top)
    {
        foreach (LODGroup group in top.GetComponentsInChildren<LODGroup>(true))
        {
            if (!group.enabled)
                continue;
            group.enabled = false;
            shown.Levels.Add(group);
        }
        foreach (Renderer renderer in top.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.forceRenderingOff || FinestLevel(renderer))
                continue;
            renderer.forceRenderingOff = true;
            shown.Coarser.Add(renderer);
        }
    }

    // The goggles in a slot's model, by their node's name.
    private static Transform? DeviceOn(GameObject model, out Device kind, out NightVisionDevice? device, out Item? item)
    {
        device = null;
        foreach (NightVisionDevice found in model.GetComponentsInChildren<NightVisionDevice>(true))
        {
            if (KnownShown(found, out kind) is not { } node)
                continue;
            device = found;
            item = found._nightVision?.Item;
            return node;
        }
        // (The T-7 knows no item of its own; the mount it hangs from does.)
        if (HeatOn(model, false, out kind) is { } screen)
        {
            item = Above<NightVisionMount>(screen)?._mount;
            return screen;
        }
        kind = Devices[0];
        item = null;
        return null;
    }

    private static Transform? KnownShown(Component device, out Device kind)
    {
        foreach (Transform node in device.GetComponentsInChildren<Transform>(true))
        {
            string name = node.name;
            foreach (Device known in Devices)
            {
                if (name != known.Node || known.CupNode.Length > 0 && HasCups(node, known) == known.CupOff)
                    continue;
                kind = known;
                return FrameOf(node, known, device.transform);
            }
        }
        kind = Devices[0];
        return null;
    }

    // Each frame, in the menus too: the models' mounts set (the goggles flipping moves what they hang from).
    internal static void UpdateShown()
    {
        bool ready = LoadShaders();
        if (_shownOn != NewCameraSwitch.Enabled)
        {
            _shownOn = NewCameraSwitch.Enabled;
            if (_shownOn)
                DressAgain();
        }
        HeadwearTilt.UpdateShown();
        UpdateShownGlows();
        UpdateItemsShown();
        UpdateOwnPods();
        if (_previews.Count == 0 || !ready)
            return;                             // (a mount's meshes are read by one of the shaders)
        bool saved = _previewSettingsRead != MountSettingsVersion;
        _previewSettingsRead = MountSettingsVersion;
        for (int i = _previews.Count - 1; i >= 0; i--)
        {
            Preview shown = _previews[i];
            if (shown.Model == null || shown.Device == null || shown.Body == null || !NewCameraSwitch.Enabled)
            {
                Whole(shown);
                _previews.RemoveAt(i);
                continue;
            }
            LayShownPods(shown);
            if (!shown.Device.gameObject.activeInHierarchy)
                continue;
            if (saved)
                shown.Rig?.Reload();
            if (shown.Rig == null && (!shown.Tried || saved))
            {
                shown.Tried = true;
                shown.Rig = MountRig.Make(shown.Device, shown.Body.Equipment, shown.Body.transform, worn: false, onlyIfSet: true);
                if (shown.Rig != null)
                {
                    // The mount's pieces are the finest level's alone: that one is kept to.
                    KeepFinest(shown, TopOf(shown));
                    Plugin.Log?.LogInfo("Eyepieces: on a model of the player shown apart, " + shown.Rig.Said());
                }
            }
            if (shown.Rig == null)
                continue;
            shown.Rig.SyncPieces();
            shown.Rig.Adjust();
        }
    }
}
