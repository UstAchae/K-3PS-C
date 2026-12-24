using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using EFT.Visual;
using UnityEngine;

namespace EFTNewCamera;

// The goggles as items: their picture in the inventory (the worn helmet's and their own) and the model turning in an item's
// own window show the mount as it is set. The game draws a picture once from a model and keeps it, on disk too, by a number
// worked out from the item and what is fitted to it: a mount's setting goes into that number, so another setting is another
// picture. Both models are set as the game puts them before their camera, and put back as they return to its pool.
// A picture is drawn from a COPY of the item, with ids of its own; the copy is told which item it is one of as it is made:
// the item factory takes what an item differs by (GetDiff) and makes an item by it (CreateItem), one right after the other.
// (From NightVisionPods.cs for the SPT 5.0.0 line. The pods swung up go the same way, EyepiecePods.cs.)
internal static partial class NightVisionEyepieces
{
    private static readonly List<Preview> _itemsShown = new();
    private static readonly Dictionary<string, string> _copies = new();
    private static IntPtr _diffTaken;
    private static string? _diffOf;
    private const int CopiesKept = 4096;

    private static string Original(string id) => _copies.TryGetValue(id, out string? of) ? of : id;

    internal static void ItemDiffPostfix(Item item, UnparsedData __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.ItemDiff] = true;
        _diffOf = null;
        if (item == null || __result == null || !NewCameraSwitch.Enabled)
            return;
        ReadMountSettings();
        if (_mountSettings!.Count == 0 && PodStates().Count == 0)
            return;
        string id = Original(item.Id.ToString());
        if (!_mountSettings.ContainsKey(id) && PodState(id) == 0)
            return;
        _diffTaken = __result.Pointer;
        _diffOf = id;
    }

    internal static void ItemMadePostfix(UnparsedData itemDiff, Item __result)
    {
        string? of = _diffOf;
        if (of == null)
            return;
        _diffOf = null;
        if (itemDiff == null || __result == null || itemDiff.Pointer != _diffTaken)
            return;
        string id = __result.Id.ToString();
        if (id == of)
            return;
        if (_copies.Count >= CopiesKept)
            _copies.Clear();
        _copies[id] = of;
    }

    // (Only with the shaders there, by which a mount's meshes are read: a picture drawn without would be kept as this setting's.)
    internal static void IconHashPostfix(Item item, ref int __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.IconHash] = true;
        try
        {
            if (item == null || !NewCameraSwitch.Enabled)
                return;
            ReadMountSettings();
            bool mounts = _binocular != null && !_mountBroken && _mountSettings!.Count > 0;
            if (!mounts && PodStates().Count == 0 || item.TryCast<Weapon>() != null)
                return;
            foreach (Item part in ItemsOf(item))
            {
                string id = Original(part.Id.ToString());
                if (PodState(id) is int pods and > 0)
                    __result ^= unchecked((pods + 1) * (int)0xC2B2AE35);
                if (!mounts)
                    continue;
                Vector3 set = SavedMountSettings(id);
                int height = Mathf.RoundToInt(set.x * 1e4f), tilt = Mathf.RoundToInt(set.y * 10f), slide = Mathf.RoundToInt(set.z * 1e4f);
                if (height != 0 || tilt != 0 || slide != 0)
                    __result ^= unchecked((int)0x9E3779B9 + height * 73856093 + tilt * 19349663 + slide * 83492791);
            }
        }
        catch (Exception e)
        {
            Il2.Once($"An item's picture not told of its mount (said once): {e}");
        }
    }

    internal static void IconModelPrefix(GameObject model)
    {
        GamePatches.Ran[(int)GamePatches.Id.IconPivot] = true;
        if (model != null)
            GunBounds.GiveBack(model.transform);
        SetItemModel(model, "picture");
    }

    internal static void WindowModelPrefix(GameObject itemGameObject)
    {
        GamePatches.Ran[(int)GamePatches.Id.ItemWindow] = true;
        int given = itemGameObject != null ? GunBounds.GiveBack(itemGameObject.transform) : 0;
        SetItemModel(itemGameObject!, "window");
        GunBounds.Window(itemGameObject!, given);
    }

    private static void SetItemModel(GameObject model, string where)
    {
        try
        {
            if (model == null || !NewCameraSwitch.Enabled)
                return;
            if (_itemsShown.Exists(s => Il2.Same(s.Model, model)))
                return;
            if (DeviceOn(model, out Device kind, out NightVisionDevice? device, out Item? item) is not { } node)
                return;
            if (item == null)
            {
                Il2.Once($"Eyepieces: {kind.Node} in an item's {where} knows no item of its own; its mount is left as the model has it.");
                return;
            }
            Preview shown = new() { Model = model, Device = node, Switch = device, Pods = ShownPods(kind, device), PodsItem = Original(item.Id.ToString()) };
            LayShownPods(shown);
            MountRig? rig = _mountBroken || !LoadShaders() ? null : MountRig.Make(node, null, null, worn: false, onlyIfSet: true, hung: item, ahead: AheadOnceDown(node, kind));
            if (rig == null)
            {
                if (shown.Pods != null)
                    _itemsShown.Add(shown);
                return;
            }
            shown.Rig = rig;
            KeepFinest(shown, TopOf(shown));
            rig.SyncPieces();
            rig.Adjust();
            _itemsShown.Add(shown);
            Il2.Once($"Eyepieces: in an item's {where}, {rig.Said()}");
        }
        catch (Exception e)
        {
            Il2.Once($"The goggles in an item's {where} not set (said once): {e}");
        }
    }

    // Which way the goggles look with them down before the eyes, whether or not this model has them so.
    private static Vector3 AheadOnceDown(Transform node, Device kind)
    {
        Vector3 eyes = Vector3.zero;
        foreach (Tube tube in kind.Tubes)
            eyes += tube.Normal.normalized;
        Vector3 ahead = -node.TransformDirection(eyes).normalized;
        CurveRotator? rotator = Above<CurveRotator>(node);
        Transform? turned = rotator?.RotatedTransform;
        if (turned == null || turned.parent == null)
            return ahead;
        Quaternion from = turned.parent.rotation;
        return from * rotator!.OnRotation * Quaternion.Inverse(from * turned.localRotation) * ahead;
    }

    internal static void ToPoolPrefix(GameObject gameObject)
    {
        if (gameObject == null)
            return;
        if (_itemsShown.Count > 0)
            ReleaseItemModel(gameObject);
        GunBounds.GiveBack(gameObject.transform);
    }

    private static void ReleaseItemModel(GameObject going)
    {
        for (int i = _itemsShown.Count - 1; i >= 0; i--)
        {
            Preview shown = _itemsShown[i];
            if (shown.Model != null && !shown.Model.transform.IsChildOf(going.transform))
                continue;
            _itemsShown.RemoveAt(i);
            try
            {
                Whole(shown);
            }
            catch (Exception e)
            {
                Il2.Once($"An item's goggles not put back (said once): {e}");
            }
        }
    }

    // (The goggles are flipped up and down in the item's window.)
    private static void UpdateItemsShown()
    {
        for (int i = _itemsShown.Count - 1; i >= 0; i--)
        {
            Preview shown = _itemsShown[i];
            if (shown.Model == null || shown.Device == null)
            {
                Whole(shown);
                _itemsShown.RemoveAt(i);
                continue;
            }
            LayShownPods(shown);
            if (shown.Rig == null)
                continue;
            shown.Rig.SyncPieces();
            shown.Rig.Adjust();
        }
    }
}
