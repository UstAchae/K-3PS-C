using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Visual;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The own body as the camera on its head sees it: the head only as a shadow, the helmet, face cover and glasses as chosen
// in F12. What the game had is kept and handed back. (SPT 5.0.0: the renderers of a slot are read once per model and kept in
// managed arrays, read again when the game puts a model on or refreshes the body; keys are the objects' own pointers, held
// by the wrapper kept with them.)
internal static class BodyVisibility
{
    internal static bool ShowHead;
    internal static bool ShowHeadwear = true;
    internal static bool ShowFaceCover = true;
    internal static bool ShowEyewear = true;

    private readonly struct RendererState
    {
        internal readonly Renderer Renderer;
        internal readonly bool Enabled;
        internal readonly ShadowCastingMode Shadows;

        internal RendererState(Renderer renderer)
        {
            Renderer = renderer;
            Enabled = renderer.enabled;
            Shadows = renderer.shadowCastingMode;
        }
    }

    private static readonly Dictionary<IntPtr, RendererState> OriginalRenderers = new();
    // The head skin as the game had it before it was shown: active, and each renderer's layer and off-screen update.
    private static LoddedSkin? _headSkin;
    private static bool _headActive;
    private static int _headLayer;
    private static Renderer[] _headAll = Array.Empty<Renderer>();
    private static readonly List<(Renderer Renderer, SkinnedMeshRenderer? Skinned, int Layer, bool Offscreen)> HeadRenderers = new();
    // By slot: the model its renderers were read from, and them.
    private static readonly Dictionary<EquipmentSlot, (GameObject Model, Renderer[] Renderers)> SlotCache = new();
    private static readonly Dictionary<IntPtr, bool> HeadDevices = new();   // by renderer: on a helmet's night-vision or thermal device
    private static readonly EquipmentSlot[] HeadSlots = { EquipmentSlot.Headwear, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear };
    private static Player? _trackedPlayer;
    private static int _nextCachePruneFrame;

    internal static void Apply(Player player)
    {
        if (!NewCameraSwitch.Enabled)
            return;

        PlayerBody? body = player.PlayerBody;
        if (body == null || !player.IsYourPlayer)
            return;

        if (!Il2.Same(_trackedPlayer, player))
        {
            Restore();
            _trackedPlayer = player;
        }

        Prune();
        SetHead(body, ShowHead);
        foreach (EquipmentSlot slot in HeadSlots)
        {
            if (body.SlotViews.TryGetByKey(slot, out PlayerBody.SlotView? view) && view != null)
                ApplySlot(slot, view);
        }
    }

    internal static void Restore()
    {
        RestoreHead();
        GunBounds.ReleaseHead();
        foreach (RendererState state in OriginalRenderers.Values)
        {
            if (state.Renderer == null)
                continue;

            state.Renderer.enabled = state.Enabled;
            state.Renderer.shadowCastingMode = state.Shadows;
        }

        OriginalRenderers.Clear();
        SlotCache.Clear();
        HeadDevices.Clear();
        _trackedPlayer = null;
        _nextCachePruneFrame = 0;
    }

    // After PlayerBody.UpdatePlayerRenders.
    internal static void UpdatePlayerRendersPostfix(PlayerBody __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.BodyRenders] = true;
        if (!NewCameraSwitch.Enabled)
            return;

        Player? player = NewCameraSwitch.MainPlayer;
        if (player == null || !Il2.Same(player.PlayerBody, __instance))
            return;

        SlotCache.Clear();
        _headAll = Array.Empty<Renderer>();
        Apply(player);
    }

    // After PlayerBody.SlotView.CreateAndParent.
    internal static void ParentEquipmentModelPostfix(PlayerBody.SlotView __instance, GameObject model)
    {
        GamePatches.Ran[(int)GamePatches.Id.SlotModel] = true;
        NightVisionEyepieces.SlotModelPostfix(__instance, model);
        if (!NewCameraSwitch.Enabled)
            return;

        Player? player = NewCameraSwitch.MainPlayer;
        if (player == null || !Il2.Same(player.PlayerBody, __instance._playerBody))
            return;

        EquipmentSlot slot = __instance.EquipmentSlot;
        SlotCache.Remove(slot);
        if (Array.IndexOf(HeadSlots, slot) >= 0)
            ApplySlot(slot, __instance);
    }

    private static void SetHead(PlayerBody body, bool visible)
    {
        if (!body.BodySkins.TryGetValue(EBodyModelPart.Head, out LoddedSkin? skin) || skin == null)
            return;

        if (!Il2.Same(_headSkin, skin) || _headAll.Length == 0 || Destroyed(_headAll))
        {
            RestoreHead();
            _headSkin = skin;
            _headActive = skin.gameObject.activeSelf;
            _headLayer = skin.gameObject.layer;
            _headAll = skin.GetComponentsInChildren<Renderer>(true);
            Snapshot(_headAll);
            foreach (Renderer renderer in _headAll)
            {
                if (renderer == null)
                    continue;
                SkinnedMeshRenderer? skinned = renderer.TryCast<SkinnedMeshRenderer>();
                HeadRenderers.Add((renderer, skinned, renderer.gameObject.layer, skinned != null && skinned.updateWhenOffscreen));
            }
        }
        if (!skin.gameObject.activeSelf)
            skin.gameObject.SetActive(true);

        skin.EnableRenderers(true);
        skin.SetShadowCastingMode(visible ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly);
        if (visible)
        {
            foreach ((_, SkinnedMeshRenderer? skinned, _, _) in HeadRenderers)
            {
                if (skinned != null)
                    skinned.updateWhenOffscreen = true;
            }
        }

        if (_playerLayer == int.MinValue)
            _playerLayer = LayerMask.NameToLayer("Player");
        Camera? camera = NewCameraSwitch.GameCamera;
        bool cameraSeesPlayer = _playerLayer < 0 || camera == null || (camera.cullingMask & (1 << _playerLayer)) != 0;
        if (visible && !cameraSeesPlayer)
            skin.SetLayer(0);
        else if (!visible && _playerLayer >= 0)
            skin.SetLayer(_playerLayer);
    }

    private static int _playerLayer = int.MinValue;

    // The game's own list of a slot's renderers without those that are gone. It takes in what this mod hangs on a mount to
    // move it by, if it is made while they are there, and keeps them once they have gone; taking the model off, it stops
    // at the first of them with the model not put away (seen in the log as the hideout was left, 2026-12-25).
    internal static void DropGone(PlayerBody.SlotView view)
    {
        Renderer[] listed = Il2.Copy(view._renderers);
        if (!Destroyed(listed))
            return;
        Renderer[] left = listed.Where(renderer => renderer != null).ToArray();
        view._renderers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Renderer>(left);
        Il2.Once($"What is worn ({view.EquipmentSlot}): renderers that had gone taken off the game's list.");
    }

    private static void ApplySlot(EquipmentSlot slot, PlayerBody.SlotView view)
    {
        GameObject? model = view.Model;
        if (model == null)
            return;
        if (!SlotCache.TryGetValue(slot, out (GameObject Model, Renderer[] Renderers) kept) || !Il2.Same(kept.Model, model) || Destroyed(kept.Renderers))
        {
            Renderer[] inModel = model.GetComponentsInChildren<Renderer>(true);
            DropGone(view);
            // The game's own list too: a slot's renderers need not all hang under its model.
            Renderer[] listed = Il2.Copy(view.Renderers);
            HashSet<IntPtr> seen = new();
            List<Renderer> all = new(inModel.Length + listed.Length);
            foreach (Renderer[] some in new[] { inModel, listed })
                foreach (Renderer renderer in some)
                    if (renderer != null && seen.Add(renderer.Pointer))
                        all.Add(renderer);
            kept = (model, all.ToArray());
            SlotCache[slot] = kept;
            Snapshot(kept.Renderers);
            if (slot == EquipmentSlot.Headwear)
                GunBounds.HeadChanged(kept.Renderers);
        }

        if (ShownSlot(slot))
        {
            foreach (Renderer renderer in kept.Renderers)
                Show(renderer);
            return;
        }
        // A helmet hidden leaves the night vision or thermal goggles on it, with the mount they hang from: the
        // player looks through them.
        Hide(kept.Renderers, slot == EquipmentSlot.Headwear ? model.transform : null);
    }

    // Under the helmet's night-vision slot (its mount and the device on it), or part of a night-vision or thermal device.
    private static bool OnHeadDevice(Transform t, Transform? model)
    {
        for (Transform? at = t; at != null && at != model; at = at.parent)
        {
            if (at.name.StartsWith("mod_nvg", StringComparison.Ordinal)
                || at.GetComponent<NightVisionDevice>() != null || at.GetComponent<ThermalVisionDevice>() != null)
                return true;
        }
        return false;
    }

    private static bool ShownSlot(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.Headwear => ShowHeadwear,
        EquipmentSlot.FaceCover => ShowFaceCover,
        EquipmentSlot.Eyewear => ShowEyewear,
        _ => true,
    };

    private static void Prune()
    {
        if (Time.frameCount < _nextCachePruneFrame)
            return;

        _nextCachePruneFrame = Time.frameCount + 600;
        List<IntPtr>? dead = null;
        foreach (KeyValuePair<IntPtr, RendererState> pair in OriginalRenderers)
        {
            if (pair.Value.Renderer == null)
                (dead ??= new List<IntPtr>()).Add(pair.Key);
        }
        if (dead == null)
            return;
        foreach (IntPtr key in dead)
        {
            OriginalRenderers.Remove(key);
            HeadDevices.Remove(key);
        }
    }

    private static bool Destroyed(Renderer[] renderers)
    {
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null)
                return true;
        }
        return false;
    }

    private static void RestoreHead()
    {
        foreach ((Renderer renderer, SkinnedMeshRenderer? skinned, int layer, bool offscreen) in HeadRenderers)
        {
            if (renderer == null)
                continue;
            renderer.gameObject.layer = layer;
            if (skinned != null)
                skinned.updateWhenOffscreen = offscreen;
        }
        HeadRenderers.Clear();
        if (_headSkin != null)
        {
            _headSkin.gameObject.layer = _headLayer;
            if (_headSkin.gameObject.activeSelf != _headActive)
                _headSkin.gameObject.SetActive(_headActive);
        }
        _headSkin = null;
        _headAll = Array.Empty<Renderer>();
    }

    private static void Snapshot(Renderer[] renderers)
    {
        foreach (Renderer renderer in renderers)
        {
            if (renderer != null && !OriginalRenderers.ContainsKey(renderer.Pointer))
                OriginalRenderers.Add(renderer.Pointer, new RendererState(renderer));
        }
    }

    private static void Show(Renderer renderer)
    {
        renderer.enabled = true;
        if (renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
            renderer.shadowCastingMode = ShadowCastingMode.On;
    }

    // keep: the helmet whose head-mounted devices stay shown.
    private static void Hide(Renderer[] renderers, Transform? keep)
    {
        foreach (Renderer renderer in renderers)
        {
            bool device = false;
            if (keep != null && !HeadDevices.TryGetValue(renderer.Pointer, out device))
                HeadDevices[renderer.Pointer] = device = OnHeadDevice(renderer.transform, keep);
            if (device)
            {
                Show(renderer);
                continue;
            }
            renderer.enabled = true;
            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
    }
}
