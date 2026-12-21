using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Visual;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// The player's mounts as they are set, on the player's models shown elsewhere: the inventory's overview, the loading
// screen's. A mount is set as it is worn (NightVisionMount: its carriage, arm and slide, split from the model), by
// the settings kept for its item; a model is given one when the game puts a slot's model on it (a model of the gear
// with a mount whose item has settings: not another's, nor one never set) and lets it go before the model goes back to
// the game's pool. The worn mount's own model, the player's in a raid or the hideout, is the worn mount's alone.
// Set every frame as the worn one is (the device flipping moves what it hangs from); nothing searched per frame. The
// helmet on such a model is tilted as kept for it too (HeadwearTilt).
internal static partial class NightVisionEyepieces
{
    private static readonly List<MountRig> _previewMounts = new List<MountRig>();
    private static readonly Dictionary<GameObject, MountRig> _previewMountOf = new Dictionary<GameObject, MountRig>();
    private static bool _previewInstalled;
    // A model with a mount whose item had no settings yet when it was made: given one once some are saved for it.
    private static readonly Dictionary<GameObject, (Transform device, PlayerBody body)> _previewWaiting = new Dictionary<GameObject, (Transform, PlayerBody)>();
    private static int _previewSettingsRead;

    private static void InstallPreviewMounts(Harmony harmony)
    {
        if (_previewInstalled)
            return;
        _previewInstalled = true;
        MethodInfo? create = AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.CreateAndParent));
        MethodInfo? destroy = AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.DestroyCurrentModel));
        if (create == null || destroy == null)
        {
            NewCameraPlugin.Log?.LogWarning("Mounts on the player's other models: the slot views' model methods not found; those models show the mount as the game has it");
            return;
        }
        harmony.Patch(create, postfix: new HarmonyMethod(AccessTools.Method(typeof(NightVisionEyepieces), nameof(SlotModelPostfix))));
        harmony.Patch(destroy, prefix: new HarmonyMethod(AccessTools.Method(typeof(NightVisionEyepieces), nameof(SlotModelGoingPrefix))));
    }

    private static void SlotModelPostfix(PlayerBody.SlotView __instance, PlayerBody playerBody, GameObject model)
    {
        try
        {
            if (!NewCameraSwitch.Enabled || playerBody == null || model == null || _previewMountOf.ContainsKey(model))
                return;
            // Only a model of the player shown apart: not anyone's in a raid (the worn one's is its own).
            if (playerBody.GetComponentInParent<Player>() is Player wearer)
            {
                // (Your own headwear made anew, an eyecup fitted or another helmet: the worn pods' nodes looked for again.)
                if (wearer.IsYourPlayer && __instance.EquipmentSlot == EquipmentSlot.Headwear)
                    WornPodsStale();
                // Anyone else's goggle throws the eyepieces' light on their face as yours does, in place of the game's
                // own: a green point at the eye, 5 cm all round, whatever the tube's phosphor, that lit the goggle too
                // (the user's, 2026-12-21: "人机带夜视仪的时候，照在脸上的光的表现和我们自己做的不一样"). Their mounts stay the game's.
                if (!wearer.IsYourPlayer)
                {
                    Transform? worn = DeviceNode(model, out Device? theirs);
                    if (worn != null && theirs != null)
                        ShowGlow(model.transform, worn, theirs, others: true);
                }
                return;
            }
            if (__instance.EquipmentSlot == EquipmentSlot.Headwear)
                HeadwearTilt.Show(playerBody, model.transform, __instance.ContainedItem.Value);
            Transform? device = DeviceNode(model, out Device? kind);
            if (device == null || kind == null)
                return;
            ShowGlow(model.transform, device, kind);
            if (!MakePreviewMount(model, device, playerBody))
                _previewWaiting[model] = (device, playerBody);
        }
        catch (System.Exception e)
        {
            NewCameraPlugin.Log?.LogWarning("Mount on a model of the player not set: " + e.Message);
        }
    }

    // A slot's model going (to the pool, or another in its place): its mount whole again first, the worn one too.
    private static void SlotModelGoingPrefix(PlayerBody.SlotView __instance)
    {
        GameObject? model = __instance._model;
        if (model == null)
            return;
        DropDestroyedRenderers(__instance, model);
        HeadwearTilt.Forget(model.transform);
        ForgetPods(model.transform);
        ForgetGlow(model.transform);
        _previewWaiting.Remove(model);
        if (_previewMountOf.TryGetValue(model, out MountRig rig))
        {
            rig.Release();
            _previewMountOf.Remove(model);
            _previewMounts.Remove(rig);
        }
        if (_mountOf != null && _mountOf.IsChildOf(model.transform))
            ReleaseMount();
    }

    // The game keeps the renderers a slot's model had when it was hung on the body (CreateAndParent), and switches each
    // of them on again as the model goes, your own player's: one of them destroyed since, that throws, the model is
    // never given back to the pool and the move of the item is left half done (the user's, 2026-11-23, a goggle changed
    // in a raid: "原先的夜视仪换下后建模还在头上", then the item flickering in the rig; Player.log: NullReferenceException
    // in Renderer.set_enabled under SlotView.DestroyCurrentModel). Renderers made under a model and destroyed again are
    // this mod's own (the mount's pieces, the lenses) and other mods'; whoever's, the destroyed ones are taken out of
    // the game's list before it goes through it. (A new array only then: when a model goes and has one.)
    private static void DropDestroyedRenderers(PlayerBody.SlotView view, GameObject model)
    {
        Renderer[] renderers = view._renderers;
        if (renderers == null)
            return;
        int gone = 0;
        foreach (Renderer r in renderers)
        {
            if (r == null)
                gone++;
        }
        if (gone == 0)
            return;
        var kept = new Renderer[renderers.Length - gone];
        int at = 0;
        foreach (Renderer r in renderers)
        {
            if (r != null)
                kept[at++] = r;
        }
        view._renderers = kept;
        NewCameraPlugin.Log?.LogInfo($"Slot model going ({model.name}): {gone} destroyed renderer(s) of {renderers.Length} taken out of the game's list, which would have stopped it there.");
    }

    private static bool MakePreviewMount(GameObject model, Transform device, PlayerBody playerBody)
    {
        MountRig? rig = MountRig.Make(device, playerBody.Equipment, playerBody.transform, worn: false, onlyIfSet: true);
        if (rig == null)
            return false;
        _previewMounts.Add(rig);
        _previewMountOf[model] = rig;
        rig.Adjust();
        return true;
    }

    // The mounts' settings saved since (the worn one adjusted): the models' mounts set by them from now on, and those
    // made before their item had any given a mount now. Only when something was saved: nothing searched per frame.
    private static void ReadPreviewSettingsAgain()
    {
        if (_previewSettingsRead == MountSettingsVersion)
            return;
        _previewSettingsRead = MountSettingsVersion;
        if (!NewCameraSwitch.Enabled)
            return;
        foreach (MountRig rig in _previewMounts)
            rig.Reload();
        int made = 0;
        if (_previewWaiting.Count > 0)
        {
            List<GameObject>? done = null;
            foreach (KeyValuePair<GameObject, (Transform device, PlayerBody body)> e in _previewWaiting)
            {
                if (e.Key == null || e.Value.device == null || e.Value.body == null)
                    (done ??= new List<GameObject>()).Add(e.Key!);
                else if (!_previewMountOf.ContainsKey(e.Key) && MakePreviewMount(e.Key, e.Value.device, e.Value.body))
                {
                    (done ??= new List<GameObject>()).Add(e.Key);
                    made++;
                }
            }
            if (done != null)
                foreach (GameObject g in done)
                    _previewWaiting.Remove(g);
        }
        NewCameraPlugin.Log?.LogInfo($"Mount settings saved: {_previewMounts.Count - made} model(s) of the player set again, {made} given a mount now.");
    }

    // Each frame, the models' mounts set again; all whole again with this mod off.
    internal static void UpdatePreviewMounts()
    {
        UpdateShownPods();
        UpdateShownGlows();
        ReadPreviewSettingsAgain();
        for (int i = _previewMounts.Count - 1; i >= 0; i--)
        {
            MountRig rig = _previewMounts[i];
            if (rig.Device == null || !NewCameraSwitch.Enabled)
            {
                if (rig.Device != null)
                    rig.Release();
                _previewMounts.RemoveAt(i);
                continue;
            }
            if (rig.Device.gameObject.activeInHierarchy)
                rig.Adjust();
        }
        if (_previewMounts.Count == 0 && _previewMountOf.Count > 0)
            _previewMountOf.Clear();
        else if (_previewMountOf.Count != _previewMounts.Count)
        {
            // A model gone without being let go (destroyed with its scene): forgotten.
            List<GameObject>? gone = null;
            foreach (KeyValuePair<GameObject, MountRig> e in _previewMountOf)
            {
                if (e.Key == null || !_previewMounts.Contains(e.Value))
                    (gone ??= new List<GameObject>()).Add(e.Key!);
            }
            if (gone != null)
                foreach (GameObject g in gone)
                    _previewMountOf.Remove(g);
        }
    }

    // The goggle in a slot's model, as the worn one is found (FindDevice), without taking it for the worn one.
    private static Transform? DeviceNode(GameObject model, out Device? kind)
    {
        kind = null;
        foreach (NightVisionDevice device in model.GetComponentsInChildren<NightVisionDevice>(true))
        {
            foreach (Transform node in device.GetComponentsInChildren<Transform>(true))
            {
                foreach (Device known in Devices)
                {
                    if (node.name != known.Node)
                        continue;
                    kind = known;
                    return FrameOf(node, known, device.transform);
                }
            }
        }
        foreach (Transform node in model.GetComponentsInChildren<Transform>(true))
        {
            foreach (Device known in Devices)
            {
                if (!known.Thermal || node.name != known.Node)
                    continue;
                kind = known;
                return node;
            }
        }
        return null;
    }

    // The eyepieces' light on the face of such a model, as on the player's own (NightVisionFaceLight): a spot light
    // behind each lens of its own, its cookie the lens's disc spread by the field, lit while the goggle is switched on;
    // in the phosphor's colour of the picture chosen: BRNVG's, as set for that very item, else the goggle's own, which the
    // game's filter takes. (Until 2.0.52 the colour last seen through the goggle: none after a start, and green in the
    // overview where BRNVG shows it white; the user's, 2026-12-21.)
    // (Restored as 1.8.2 had it, 1.9.21.)
    private sealed class ShownGlow
    {
        internal Transform Model = null!, Body = null!;
        internal NightVisionDevice? Switch;
        internal string? Item;
        internal Device Kind = null!;
        internal Color Colour = Color.white;
        internal float ColourUntil;   // looked up again then (the picture chosen, BRNVG's settings)
        internal bool Others;   // another player's in the raid: lit near the camera only
        // (pod: the pod its lens is on, 0 the left or 1 the right, by where the lens stands across the device.)
        internal readonly List<(Light light, float behind, int pod)> Lights = new List<(Light, float, int)>();
    }

    private static readonly List<ShownGlow> _shownGlows = new List<ShownGlow>();
    private static readonly Dictionary<string, Color> _phosphorOf = new Dictionary<string, Color>();

    private const float OthersFaceLightReach = 25f;   // m: beyond it a face is some pixels wide, its light left out

    private static void ShowGlow(Transform model, Transform body, Device kind, bool others = false)
    {
        if (kind.Thermal)
            return;
        ForgetGlow(model);
        var glow = new ShownGlow { Model = model, Body = body, Kind = kind, Others = others, Switch = body.GetComponentInParent<NightVisionDevice>(true) };
        float half = FaceField * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i < kind.Tubes.Length; i++)
        {
            bool repeated = false;
            for (int j = 0; j < i; j++)
                repeated |= kind.Tubes[j].Centre == kind.Tubes[i].Centre;
            if (repeated)
                continue;
            Tube tube = kind.Tubes[i];
            Vector3 normal = tube.Normal.normalized;
            Quaternion lensTurn = Quaternion.LookRotation(normal, Vector3.forward);
            Vector3 floor = tube.LensRadius > 0f ? tube.Lens : tube.Centre - normal * kind.FloorDepth;
            Vector3 local = Quaternion.Inverse(lensTurn) * (floor - tube.Centre);
            float radius = tube.LensRadius > 0f ? tube.LensRadius : kind.LensRadius;
            float spread = EyeRelief * Mathf.Tan(half), behind = radius / Mathf.Tan(half);
            var holder = new GameObject("Justachae NVG face light") { layer = body.gameObject.layer };
            holder.transform.SetParent(body, false);
            holder.transform.SetLocalPositionAndRotation(tube.Centre + lensTurn * new Vector3(local.x, local.y, local.z - behind), lensTurn);
            Light light = holder.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 2f * Mathf.Atan((radius + spread) / (behind + EyeRelief)) * Mathf.Rad2Deg;
            light.cookie = FaceCookie(radius, spread);
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            light.enabled = false;
            glow.Lights.Add((light, behind, tube.Centre.x < 0f ? 0 : 1));
        }
        _shownGlows.Add(glow);
    }

    private static Color ShownPhosphor(Device kind, NightVisionComponent component)
    {
        Color color = component.Template.Color;
        if (Picture == PictureBrnvg && !kind.Fusion && BodyVisibility.NightRendererType != null)
        {
            if (BrnvgPhosphor(component.Item.TemplateId.ToString()) is Color set)
                color = set;
            else if (_phosphorOf.TryGetValue(kind.Node, out Color seen))
                color = seen;   // (an item BRNVG has no settings of its own for: as last seen)
        }
        float brightest = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        return brightest > 1e-4f ? color / brightest : Color.white;
    }

    private static bool _brnvgSettingsResolved;
    private static FieldInfo? _brnvgData, _brnvgConfig;
    private static PropertyInfo? _brnvgValues, _brnvgRed, _brnvgGreen, _brnvgBlue;

    // The phosphor BRNVG has set for an item (AssetHelper.NvgData, read only); null where it has none.
    private static Color? BrnvgPhosphor(string template)
    {
        if (!_brnvgSettingsResolved)
        {
            _brnvgSettingsResolved = true;
            Assembly? brnvg = BodyVisibility.NightRendererType?.Assembly;
            _brnvgData = brnvg?.GetType("BorkelRNVG.Helpers.AssetHelper")?.GetField("NvgData", BindingFlags.Public | BindingFlags.Static);
            _brnvgConfig = brnvg?.GetType("BorkelRNVG.Models.NvgData")?.GetField("NightVisionConfig");
            _brnvgValues = _brnvgConfig?.FieldType.GetProperty("Values");
            _brnvgRed = _brnvgValues?.PropertyType.GetProperty("PhosphorRed");
            _brnvgGreen = _brnvgValues?.PropertyType.GetProperty("PhosphorGreen");
            _brnvgBlue = _brnvgValues?.PropertyType.GetProperty("PhosphorBlue");
            bool found = _brnvgData != null && _brnvgRed != null && _brnvgGreen != null && _brnvgBlue != null;
            NewCameraPlugin.Log?.LogInfo("Face light: " + (found ? "the phosphor as BRNVG has it set for each goggle" : "BRNVG's phosphor settings not found: the goggles' own colour"));
        }
        if (_brnvgRed == null || _brnvgGreen == null || _brnvgBlue == null)
            return null;
        object? entry = _brnvgData?.GetValue(null) is System.Collections.IDictionary all && all.Contains(template) ? all[template] : null;
        object? config = entry != null ? _brnvgConfig!.GetValue(entry) : null;
        object? values = config != null ? _brnvgValues!.GetValue(config) : null;
        if (values == null)
            return null;
        return new Color((float)_brnvgRed.GetValue(values), (float)_brnvgGreen.GetValue(values), (float)_brnvgBlue.GetValue(values));
    }

    private static void ForgetGlow(Transform model)
    {
        for (int i = _shownGlows.Count - 1; i >= 0; i--)
        {
            if (_shownGlows[i].Model != model)
                continue;
            DropGlow(i);
        }
    }

    private static void DropGlow(int i)
    {
        // The game's own glow back as the game has it (lit while switched on).
        NightVisionDevice? device = _shownGlows[i].Switch;
        if (device != null && device._light != null && DeviceComponent?.GetValue(device) != null)
            device.CG_Init();
        foreach ((Light light, float _, int _) in _shownGlows[i].Lights)
        {
            if (light != null)
                Object.Destroy(light.gameObject);
        }
        _shownGlows.RemoveAt(i);
    }

    private static void UpdateShownGlows()
    {
        if (_shownGlows.Count == 0)
            return;
        Camera? eye = BodyVisibility.Cameras?.Camera;
        Vector3 from = eye != null ? eye.transform.position : Vector3.zero;
        for (int i = _shownGlows.Count - 1; i >= 0; i--)
        {
            ShownGlow glow = _shownGlows[i];
            if (glow.Model == null || glow.Body == null || !NewCameraSwitch.Enabled)
            {
                DropGlow(i);
                continue;
            }
            NightVisionComponent? component = glow.Switch != null ? DeviceComponent?.GetValue(glow.Switch) as NightVisionComponent : null;
            bool lit = component != null && component.Togglable != null && component.Togglable.On && glow.Body.gameObject.activeInHierarchy;
            if (lit && glow.Others)
                lit = eye != null && (glow.Body.position - from).sqrMagnitude < OthersFaceLightReach * OthersFaceLightReach;
            if (lit && Time.unscaledTime >= glow.ColourUntil)
            {
                glow.ColourUntil = Time.unscaledTime + 2f;
                glow.Colour = ShownPhosphor(glow.Kind, component!);
            }
            Color color = glow.Colour;
            // The game's own green glow off: the eyepieces' light is ours (as on the worn goggle: KeepGlow).
            if (glow.Switch != null && glow.Switch._light != null && glow.Switch._light.enabled)
                glow.Switch._light.enabled = false;
            float scale = glow.Body.lossyScale.x;
            // A pod swung up: its tube is off, and throws no light on the face (1.9.50; the user's, 2026-11-27: "水平翻上
            // 以后，脸上的光也没跟着动").
            if (lit && glow.Item == null)
                glow.Item = component!.Item.Id.ToString();   // (once: no text made each frame)
            int up = lit && PodsTurned(glow.Kind) ? PodState(glow.Item) : 0;
            foreach ((Light light, float behind, int pod) in glow.Lights)
            {
                if (light == null)
                    continue;
                bool shines = lit && (up & (1 << pod)) == 0;
                light.enabled = shines;
                if (!shines)
                    continue;
                light.color = color;
                light.intensity = FaceLightIntensity;
                light.range = (behind + FaceLightRange) * scale;
            }
        }
    }
}
