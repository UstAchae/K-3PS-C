using System;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using EFT.Visual;
using UnityEngine;

namespace EFTNewCamera;

// The goggles worn: found on the player's model, their lenses' places hung on it, how far they are flipped down and how
// bright their tubes are. The eyepieces show the night vision in the lenses alone; the game's own filter over the frame
// is left out meanwhile (EyepieceImage.cs), so what is seen past the goggles is the naked eye's.
// (From NightVisionEyepieces.cs for the SPT 5.0.0 line. The pods swung up one by one: EyepiecePods.cs. Not in
// yet: the shade of the sealed eyecups, the infrared lights and the other mods' pictures. The thermal ones: EyepieceThermal.cs.)
internal static partial class NightVisionEyepieces
{
    internal static bool EyepieceGlow;              // the lenses' light spread over the glass and eyecups (F12)
    internal static float EyeShift = 0.8f;          // how far each half of the device comes in, as a share of the way from its centre lens
    internal static bool Active { get; private set; }

    private const int CentreLensA = 0, CentreLensB = 2;   // each eyecup's first lens; which is left is decided against the camera
    private const int SearchFrames = 30, UnknownFrames = 300;
    private const float HoldFilterSeconds = 3f;
    private const float FlipSettleSeconds = 3f;
    private const float WarmUp = 0.15f;           // seconds from switch-on to full output
    private const float Strike = 0.45f;           // the output the tubes jump to the moment they are switched on
    private const float Afterglow = 0.025f;       // the phosphor's decay time once switched off (s)
    private const float Stagger = 0.12f;          // the longest a tube lags the switch (s)
    private const float LensBrightness = 1.15f;   // the lenses against the dark around them
    private const float GlowStrength = 0.55f;     // their light spread over the glass and eyecups
    private const float Distortion = 0.1f;        // pincushion: the share by which a line of sight at FieldEdge looks nearer the axis,
    private const float FieldEdge = 25f;          // degrees off a tube's axis, for an eye DistortionFar from the lenses

    private static readonly int PowerId = Shader.PropertyToID("_Power"), LampId = Shader.PropertyToID("_Lamp");
    private static readonly int TubePowerId = Shader.PropertyToID("_TubePower"), TubeMottleId = Shader.PropertyToID("_TubeMottle");

    private static Device _device = Devices[0];
    private static Transform? _body;                // the goggles' own node: the tubes are given in its frame
    private static NightVisionDevice? _worn;        // the game's component over it
    private static CurveRotator? _rotator;
    private static GameObject? _lenses;
    private static Transform[] _lensNodes = Array.Empty<Transform>();
    private static Transform[] _lensRest = Array.Empty<Transform>();   // the same, but where they stand with their pods down (EyepiecePods.cs)
    private static Vector4[] _lensFloors = Array.Empty<Vector4>();   // each lens's centre on the floor in its node's frame, w its radius
    private static float _split;                    // how far the goggles are down before the eyes
    private static int _searchedFrame = -1000;
    private static IntPtr _unknown;                 // the item worn whose model is none of ours: not looked for as often

    // How far the goggles are down, and how bright their picture is (0 dark, 1 full).
    private static float _tubeLight, _tubeSteady;
    internal static float Down => _split;
    // How much is seen of what the bare eye's gun is laid over: with the goggles down and their picture out it goes with the
    // picture, and is back as the eyepiece leaves the eye.
    internal static float GunLit => Mathf.Lerp(1f, _tubeLight > 0f ? Mathf.Clamp01(_tubeSteady) : 0f, Mathf.SmoothStep(0f, 1f, 2f * _split - 1f));

    private static bool BinocularOn => _split > 0.001f && _body != null;

    // The game's night-vision filter to be left out this frame.
    // With goggles this mod draws on the head it never lies over the frame, up or down, also while the game's switching and
    // theirs are a moment apart (it flashed over the whole view then; the user's, 2026-12-23).
    private static bool FilterOff => _overview || NightGoing || !_heat && (Active || BinocularOn || _ready || HoldFilter);

    // Goggles this mod drew just taken off the head, or changed for the other kind, while they were on: the game's own effect for
    // them goes on until its switching is through, and lay over the whole frame with its mask for that moment (the thermal's, the
    // user's, 2026-12-25). Held off until it is out.
    private static bool _nightOurs, _heatOurs;
    private static float _nightGoingUntil = -1f, _heatGoingUntil = -1f;
    private static bool NightGoing => Time.time < _nightGoingUntil;
    private static bool HeatGoing => Time.time < _heatGoingUntil;

    private static void KeepGoing(Goggles item)
    {
        if (_heatOurs && item.Heat == null)
        {
            _heatOurs = false;
            if (HeatFilter() is { On: true })
            {
                _heatGoingUntil = Time.time + HoldFilterSeconds;
                Il2.Once("Eyepieces: the game's thermal kept off the frame while it goes out, its goggles taken off.");
            }
        }
        else if (HeatGoing && (item.Heat != null || HeatFilter() is not { On: true }))
            _heatGoingUntil = -1f;
        if (_nightOurs && item.Night == null)
        {
            _nightOurs = false;
            if (Filter() is { On: true })
                _nightGoingUntil = Time.time + HoldFilterSeconds;
        }
        else if (NightGoing && (item.Night != null || Filter() is not { On: true }))
            _nightGoingUntil = -1f;
    }

    // The mod switched off or the player gone: nothing held.
    internal static void ForgetGoing()
    {
        _nightOurs = _heatOurs = false;
        _nightGoingUntil = _heatGoingUntil = -1f;
    }

    // The hideout seen from above, the goggles on the player down: the game laid its night vision over that view, which is no
    // one's through goggles (the user's, 2026-12-24).
    private static bool _overview;
    private static float _enteredAt = -1f, _foundAt;
    private static int _switchingFrames;

    internal static void KeepOverview(bool above, bool entering)
    {
        KeepHeatAbove(above, entering);
        NightVisionController? filter = above ? Filter() : null;
        above = filter is { On: true };
        if (above)
        {
            if (!_overview)
                Il2.Once("Eyepieces: the game's night vision kept off the hideout seen from above.");
            _overview = true;
            KeepSharp(filter, true);
            KeepAmbient(true);
            return;
        }
        if (!_overview)
            return;
        _overview = false;
        if (entering)
        {
            _holdFilterUntil = Time.time + HoldFilterSeconds;
            _enteredAt = Time.time;
            _foundAt = -1f;
            _switchingFrames = 0;
            return;
        }
        KeepSharp(Filter(), false);
        KeepAmbient(false);
    }

    // The goggles were already on as they were found on the head (walking into the hideout, a raid begun with them down): they
    // are before the eyes and lit from the first frame, whatever of its own switching the game goes through.
    private static bool _alreadyOn;

    private static NightVisionController? Filter()
    {
        if (!CameraManager.Exist)
            return null;
        return CameraManager.Instance?.EffectsController?.TryCast<EmptyEffectController>()?._nightVisionController;
    }

    internal static void Update(Player player)
    {
        if (_broken && Time.unscaledTime >= _tryAgainAt)
            _broken = false;
        if (!LoadShaders())
        {
            if (!_bundleFailed)
                _holdFilterUntil = Time.time + HoldFilterSeconds;   // (a moment yet)
            return;
        }
        Goggles item = new(player.NightVisionObserver?.Component, player.ThermalVisionObserver?.Component);
        KeepGoing(item);
        _heat = item.Heat != null || !item.There && _body is not null && _device.Thermal;
        if (_body == null && !item.There && !Active && !HoldFilter && !_filterWasOn && !HeatGoing && !NightGoing)
        {
            if (_heatHeld || _heatAbove)
                HoldHeat(HeatFilter(), _heatAbove);
            return;
        }
        if (CupsChanged())
        {
            Plugin.Log?.LogInfo($"Eyepieces: {_device.Node}'s eyecups {(_device.CupOff ? "put on" : "taken off")}.");
            Release();
        }
        // Looked for when there is none or the one had is gone, put away or no longer the one worn.
        bool gone = _body == null || !_body.gameObject.activeInHierarchy || !Il2.Same(_body.root, player.transform.root) || WornElsewhere(item);
        int every = !item.There ? int.MaxValue : Time.time < _holdFilterUntil ? 1 : item.Pointer == _unknown ? UnknownFrames : SearchFrames;
        if (gone && Time.frameCount - _searchedFrame >= every)
        {
            _searchedFrame = Time.frameCount;
            Transform? found = FindDevice(player, item, out Device kind, out NightVisionDevice? device, out bool unknown);
            if (!Il2.Same(found, _body))
            {
                if (_body is not null)
                    Release();
                _searchedFrame = Time.frameCount;
                if (found != null)
                    Attach(found, kind, device, item);
            }
            else if (found != null && item.Heat != null)
                _wornHeat = item.Pointer;
            // (No model at all is not an unknown one: it comes a little after the goggles are put on.)
            _unknown = found == null && unknown && item.There ? item.Pointer : IntPtr.Zero;
            if (unknown)
                _holdFilterUntil = -1f;
        }
        else if (gone && !item.There && _body is not null)
            Release();

        _heat = item.Heat != null;
        NightVisionController? night = Filter();
        ThermalVisionController? thermal = HeatFilter();
        GameEffect filter = _heat ? new(null, thermal) : new(night, null);
        KeepFilterHeld(item, filter);
        bool present = _body != null && _body.gameObject.activeInHierarchy;
        _ready = present && filter.There && ImageReady && (!_heat || _thermalScreen != null);
        if (_ready)
            (_nightOurs, _heatOurs) = (!_heat, _heat);
        bool switchedOn = _ready && item.Togglable is { On: true };
        if (present && !gone)
            UpdatePods();
        _split = present && _ready ? FlipProgress(switchedOn) : 0f;
        if (item.Togglable is not { On: true })
            _alreadyOn = false;
        KeepInStep(player, item, filter, switchedOn);
        bool filterOn = filter.On;
        // The picture comes on once the goggles are down and the game's own switching is through, as in the vanilla view.
        bool powered = switchedOn && !Dark && _split >= 0.999f && filterOn && (_alreadyOn || !filter.InProcessSwitching);
        if (_enteredAt >= 0f && filterOn && filter.InProcessSwitching)
            _switchingFrames++;
        float power = Power(powered);
        // (Both eyepieces swung off the eyes: nothing of theirs is seen, whatever their switch says.)
        bool on = _ready && !PodsBothAway && (powered || power > 0.01f && filterOn);
        if (on && !Active)
            Il2.Once($"Eyepieces: {_device.Node}'s tubes on.");
        if (on && _enteredAt >= 0f)
        {
            Plugin.Log?.LogInfo($"Eyepieces: their picture {(Time.time - _enteredAt) * 1000f:0} ms after walking into the hideout; the goggles found after {(_foundAt - _enteredAt) * 1000f:0} ms{(_alreadyOn ? ", already on" : "")}; the game's own switching went on for {_switchingFrames} frame(s) of it.");
            _enteredAt = -1f;
        }
        _tubeLight = on ? power : 0f;
        Active = on;
        _thermalNow = on && _heat && _device.Thermal && _split >= 0.999f;
        HoldHeat(thermal, HeatOff && !_thermalNow);
        KeepAirLightsOff(_thermalNow);
        KeepSharp(night, FilterOff);
        KeepGlow(present ? _worn : null);
        LightOwnFace(on);
        UpdateThermalKeys(_thermalNow);
        WarmMachines(_thermalNow);
        if (!present)
            return;
        UpdateMount(player);
        if (!_heat)
            Note(night);
    }

    // The goggles on the player's model that are not the ones worn: another pair put on.
    private static bool WornElsewhere(Goggles item) => item.There && (_worn != null && !Il2.Same(_worn._nightVision, item.Night) || _wornHeat != IntPtr.Zero && _wornHeat != item.Pointer);

    private static readonly EquipmentSlot[] FaceSlots = { EquipmentSlot.Headwear, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear };

    private static Transform? FindDevice(Player player, Goggles item, out Device kind, out NightVisionDevice? worn, out bool unknownModel)
    {
        unknownModel = false;
        kind = _device;
        worn = null;
        PlayerBody? body = player.PlayerBody;
        if (body == null || !item.There)
            return null;
        string unknown = "";
        Transform? other = null;
        foreach (EquipmentSlot slot in FaceSlots)
        {
            if (!body.SlotViews.TryGetByKey(slot, out PlayerBody.SlotView? view) || view == null || view.Model == null)
                continue;
            if (item.Heat != null)
            {
                if (HeatOn(view.Model, true, out kind) is { } screen)
                    return screen;
                continue;
            }
            foreach (NightVisionDevice device in view.Model.GetComponentsInChildren<NightVisionDevice>(true))
            {
                bool its = Il2.Same(device._nightVision, item.Night);
                if ((its || other == null) && KnownOn(device, out Device known) is { } node)
                {
                    kind = known;
                    worn = device;
                    if (its)
                        return node;
                    other = node;
                }
                unknown = device.name;
            }
        }
        // (A pair on the face whose model holds another item object than the one the player's goggles' observer follows.)
        if (other != null)
        {
            Il2.Once($"Eyepieces: {kind.Node} taken by its model; its item is another object than the one worn.");
            return other;
        }
        unknownModel = unknown.Length > 0;
        if (unknownModel)
            Il2.Once($"Eyepieces: the goggles worn ({unknown}) are none this mod knows; the game's own filter is left to them.");
        return null;
    }

    // Thermal goggles in a slot's model, by their node's name alone: the T-7's prefab has no component of the game's for them
    // (its mount turns it, by the item's own switch).
    private static Transform? HeatOn(GameObject model, bool shownOnly, out Device kind)
    {
        foreach (Transform node in model.GetComponentsInChildren<Transform>(true))
        {
            string name = node.name;
            foreach (Device known in Devices)
            {
                if (!known.Thermal || name != known.Node || shownOnly && !node.gameObject.activeInHierarchy)
                    continue;
                kind = known;
                return node;
            }
        }
        kind = Devices[0];
        return null;
    }

    // Justachae's fusion goggles without its addon for this mod (the user's, 2026-12-27): their housing before the eyes and the
    // lenses black. Read by Justachae too, by name, so that its thermal picture is not laid over the screen then.
    private const string AddonName = "UstAchae.Justachae.Eyepieces";
    private static bool _addonThere;
    private static bool Dark => _device.Fusion && !_addonThere;
    internal static bool FusionDark => NewCameraSwitch.Enabled && (_body is not null ? Dark : HoldFilter && !_addonThere);

    // The node of a device this mod knows, under the game's component over it.
    private static Transform? KnownOn(Component device, out Device kind)
    {
        foreach (Transform node in device.GetComponentsInChildren<Transform>(true))
        {
            string name = node.name;
            foreach (Device known in Devices)
            {
                if (name != known.Node || !node.gameObject.activeInHierarchy || known.CupNode.Length > 0 && HasCups(node, known) == known.CupOff)
                    continue;
                kind = known;
                return FrameOf(node, known, device.transform);
            }
        }
        kind = Devices[0];
        return null;
    }

    private static T? Above<T>(Transform from) where T : Component
    {
        for (Transform? at = from; at != null; at = at.parent)
        {
            T? found = at.GetComponent<T>();
            if (found != null)
                return found;
        }
        return null;
    }

    private static void Attach(Transform body, Device kind, NightVisionDevice? device, Goggles item)
    {
        _device = kind;
        _addonThere = _addonThere || Array.Exists(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == AddonName);
        _body = body;
        _worn = device;
        _wornHeat = item.Heat != null ? item.Pointer : IntPtr.Zero;
        _foundAt = Time.time;
        _alreadyOn = item.Heat != null ? item.Togglable is { On: true } : device?._nightVision?.Togglable is { On: true };
        _rotator = Above<CurveRotator>(body);
        int layer = body.gameObject.layer;
        _lenses = new GameObject("Justachae NVG eyepieces") { layer = layer };
        _lenses.transform.SetParent(body, false);
        _lensNodes = new Transform[kind.Tubes.Length];
        _lensFloors = new Vector4[kind.Tubes.Length];
        for (int i = 0; i < kind.Tubes.Length; i++)
        {
            Tube tube = kind.Tubes[i];
            GameObject lens = new GameObject("lens " + i) { layer = layer };
            Transform at = lens.transform;
            at.SetParent(_lenses.transform, false);
            Vector3 normal = tube.Normal.normalized;
            at.localPosition = tube.Centre;
            at.localRotation = Quaternion.LookRotation(normal, Vector3.forward);
            _lensNodes[i] = at;
            // The lens's centre on the floor, in this lens node's own frame (its forward along the axis), and its radius.
            Vector3 floor = tube.LensRadius > 0f ? tube.Lens : tube.Centre - normal * kind.FloorDepth;
            Vector3 local = Quaternion.Inverse(at.localRotation) * (floor - tube.Centre);
            _lensFloors[i] = new Vector4(local.x, local.y, local.z, tube.LensRadius > 0f ? tube.LensRadius : kind.LensRadius);
        }
        _lensRest = _lensNodes;
        MeasureObjective(body, DeviceNode(body, kind, device));
        HangLenses(body, kind, device, item);
        BindPlaces();
        // (Not a sealed screen's: none of its light comes past the eyecups.)
        _wornGlow = kind.Thermal ? null : MakeGlow(body, kind, device);
        Plugin.Log?.LogInfo($"Eyepieces: {kind.Node} found on the head, under {_slot!.name}; {(_rotator != null ? "it flips" : "it does not flip")}; {_parts.Count} parts.");
    }

    // The goggles gone from the face, or this mod let go of: all handed back.
    internal static void Release()
    {
        _ready = false;
        ShowDeviceAgain();
        ReleaseMount();
        if (_wornGlow != null)
            DropGlow(_wornGlow);
        _wornGlow = null;
        ReleasePods();
        ReleaseTritium();
        ReleaseThermal();
        KeepAmbient(false);
        ClearBuffers();
        _direct = false;
        Active = false;
        Array.Clear(_warm);
        Array.Clear(_power);
        _switched = false;
        KeepGlow(null);
        KeepSharp(Filter(), false);
        if (_lenses != null)
            UnityEngine.Object.Destroy(_lenses);
        _lenses = null;
        _lensNodes = _lensRest = Array.Empty<Transform>();
        _lensFloors = Array.Empty<Vector4>();
        ReleasePlaces();
        _body = null;
        _worn = null;
        _wornHeat = IntPtr.Zero;
        _rotator = null;
        _rotatorReversed = false;
        _flipTarget = -1f;
        _flipWasOn = false;
        _flipSeenMoving = false;
        _split = _tubeLight = 0f;
        _searchedFrame = -1000;
        ReleaseTargets();
        ReleaseLaid();
    }

    // How far the goggles are flipped down, by the game's own turning of them: 0 up, 1 before the eyes. Which end of the
    // turning is down is learnt from the way it goes when they are switched on.
    private static bool _rotatorReversed;
    private static float _flipTarget = -1f, _flipOnSince;
    private static bool _flipWasOn, _flipSeenMoving;

    private static float FlipProgress(bool on)
    {
        if (_rotator == null)
            return on ? 1f : 0f;
        if (on && _alreadyOn && !_flipSeenMoving && !_rotator._rotating)
            return 1f;
        float t = _rotator._t;
        AnimationCurve? curve = _rotator.AnimationCurve;
        float eased = Mathf.Clamp01(curve != null ? curve.Evaluate(t) : t);
        float target = _rotator._targetT;
        if (on != _flipWasOn)
        {
            _flipWasOn = on;
            _flipOnSince = Time.time;
        }
        if (target != _flipTarget)
        {
            if (_flipTarget >= 0f)
            {
                _rotatorReversed = on == target < 0.5f;
                _flipSeenMoving = true;
            }
            _flipTarget = target;
        }
        else if (on && !_flipSeenMoving && !_rotator._rotating && Time.time - _flipOnSince > FlipSettleSeconds)
            _rotatorReversed = eased < 0.5f;
        return _rotatorReversed ? 1f - eased : eased;
    }

    // The game's filter not let over the whole frame while the goggles are found (their model comes a little after they
    // are switched on or changed): held off a moment, and no longer.
    private static float _holdFilterUntil = -1f;
    private static bool _ready, _deviceThere, _filterWasOn;
    private static IntPtr _filterOf, _wornOf;
    private static int _filterShown;

    private static bool HoldFilter => Time.time < _holdFilterUntil && !_ready;

    private static void KeepFilterHeld(Goggles item, GameEffect filter)
    {
        bool there = _body != null && _body.gameObject.activeInHierarchy && !WornElsewhere(item);
        bool filterOn = filter.On;
        if (_deviceThere && !there || !there && !item.There && Time.time < _holdFilterUntil && filterOn)
            _holdFilterUntil = Time.time + HoldFilterSeconds;
        _deviceThere = there;
        IntPtr of = filter.Pointer, worn = item.Pointer;
        if (of != _filterOf)
            _ready = false;   // another scene: what was ready was for the last one
        if (filterOn && item.There && !_ready && worn != _unknown && (!_filterWasOn || of != _filterOf || worn != _wornOf))
            _holdFilterUntil = Time.time + HoldFilterSeconds;
        _filterWasOn = filterOn;
        _filterOf = of;
        _wornOf = worn;
        if (filterOn && item.There && worn != _unknown && !FilterOff && !HeatOff)
            _filterShown++;
        else if (_filterShown > 0)
        {
            Il2.Once($"Eyepieces: the game's filter lay over the whole frame for {_filterShown} frame(s) with goggles worn ({(_body != null ? _device.Node : "none found")}).");
            _filterShown = 0;
        }
    }

    // The game switches its night vision only as the goggles are switched. A pair already on as the hideout (or a raid) is
    // entered was switched before there was anything to hear it, and the lenses stayed dark until another was put on
    // (2026-12-23): when the two have not agreed for a moment, the game is told of the goggles once more, and, should that
    // do nothing, its night vision is switched here.
    private const float StepSeconds = 0.25f;
    private const int ToldFirst = 2, MostTries = 20;
    private static float _apartSince = -1f;
    private static int _tries;

    private static void KeepInStep(Player player, Goggles item, GameEffect filter, bool switchedOn)
    {
        if (!_ready || !item.There || !filter.There || filter.On == switchedOn)
        {
            if (_tries > 0 && filter.There)
                Plugin.Log?.LogInfo($"Eyepieces: the game's {(_heat ? "thermal" : "night vision")} is {(filter.On ? "on" : "off")} as the goggles are, after {_tries} tries.");
            _apartSince = -1f;
            _tries = 0;
            return;
        }
        if (filter.InProcessSwitching || _apartSince < 0f && !_alreadyOn)
        {
            _apartSince = Time.time;
            return;
        }
        if (Time.time - _apartSince < StepSeconds || _tries >= MostTries)
            return;
        _apartSince = Time.time;
        _tries++;
        if (_tries == 1)
            Plugin.Log?.LogInfo($"Eyepieces: the goggles are {(switchedOn ? "on" : "off")} and the game's {(_heat ? "thermal" : "night vision")} is not (enabled {filter.Enabled}); told again.");
        if (_tries <= ToldFirst)
        {
            if (_heat)
                player.ThermalVisionObserver?.OnSet();
            else
                player.NightVisionObserver?.OnSet();
        }
        else if (filter.Heat != null)
        {
            if (switchedOn && item.Heat?.Template != null)
                filter.Heat.ApplyTemplate(item.Heat.Template);
            filter.Heat.StartSwitch(switchedOn);
        }
        else if (filter.Night != null)
        {
            if (switchedOn && item.Night?.Template != null)
                filter.Night.ApplyTemplate(item.Night.Template.Cast<INightVisionComponentTemplate>());
            filter.Night.StartSwitch(switchedOn);
        }
    }

    // The game blurs what is near with the night vision on, after the lenses are laid in: the goggles' own blur ran over the
    // edge of the picture in them, a grey rim along it. Left to the player's own setting while this mod draws the lenses.
    private static bool _sharp;

    private static void KeepSharp(NightVisionController? filter, bool ours)
    {
        if (ours == _sharp)
            return;
        _sharp = ours;
        DepthOfFieldController? blur = filter?._depthOfField;
        if (blur == null)
            return;
        bool was = blur._effect?.IsEnabled == true;
        blur.Apply(!ours && filter!.On);   // (by BlurPrefix: off while it is ours)
        if (ours)
            Il2.Once($"Eyepieces: the game's near blur with the night vision on was {was}, now {blur._effect?.IsEnabled == true}.");
    }

    // The game puts that blur on as the switch begins and takes it off as it ends, either way: the goggles went soft for a
    // moment once down, and all the way up (the user's recording, 2026-12-23).
    internal static void BlurPrefix(DepthOfFieldController __instance, ref bool isOn)
    {
        GamePatches.Ran[(int)GamePatches.Id.NightBlur] = true;
        if (!isOn || !_sharp || !Il2.Same(__instance, Filter()?._depthOfField))
            return;
        isOn = false;
        Il2.Once("Eyepieces: the game's near blur kept off while the goggles are switched.");
    }

    // Each tube's output: struck a moment after the switch, each on its own, up over a moment, and gone like phosphor.
    private static readonly float[] _warm = new float[4], _power = new float[4], _lag = new float[4];
    private static bool _switched;
    private static float _sinceSwitch;

    private static float Power(bool on)
    {
        if (on != _switched)
        {
            _switched = on;
            _sinceSwitch = 0f;
            for (int i = 0; i < 4; i++)
                _lag[i] = UnityEngine.Random.value * Stagger;
        }
        if (on && _alreadyOn)
        {
            Array.Fill(_warm, 1f);
            Array.Clear(_lag);
        }
        _sinceSwitch += Time.deltaTime;
        Vector4 power = Vector4.zero, mottle = Vector4.zero;
        float brightest = 0f;
        for (int i = 0; i < 4; i++)
        {
            bool reached = _sinceSwitch >= _lag[i];   // this tube has followed the switch
            // (A tube whose eyepiece has swung off the eye goes out over the first stretch of the swing, and strikes again as
            // it comes back.)
            float gone = PodGone(i);
            if (on && reached && gone < 1f)
            {
                _warm[i] = Mathf.Min(_warm[i] + Time.deltaTime / WarmUp, 1f);
                _power[i] = _warm[i] < 1f ? (Strike + (1f - Strike) * _warm[i]) * (0.7f + 0.3f * UnityEngine.Random.value) : 1f;
                mottle[i] = 1f - _warm[i];
            }
            else if (on || reached)
            {
                _warm[i] = 0f;
                _power[i] *= Mathf.Exp(-Time.deltaTime / Afterglow);
            }
            power[i] = _power[i] * (1f - gone);
            brightest = Mathf.Max(brightest, power[i]);
        }
        // (Striking up, without its flicker.)
        float warmest = Mathf.Max(Mathf.Max(_warm[0], _warm[1]), Mathf.Max(_warm[2], _warm[3]));
        for (int i = 1; i < 4 && i < _device.Tubes.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (_device.Tubes[j].Centre != _device.Tubes[i].Centre)
                    continue;
                power[i] = power[j];   // the same lens listed again
                mottle[i] = mottle[j];
                break;
            }
        }
        Material composite = _binocular!;
        composite.SetVector(TubePowerId, power);
        composite.SetVector(TubeMottleId, mottle);
        composite.SetVector(PowerId, new Vector4(0f, 0f, Time.frameCount, 0f));
        composite.SetVector(LampId, new Vector4(_device.Thermal ? 1f : LensBrightness, EyepieceGlow ? GlowStrength : 0f, _device.Thermal ? 0f : Distortion, FieldEdge * Mathf.Deg2Rad));
        _tubeSteady = warmest > 0f ? Strike + (1f - Strike) * warmest : brightest;
        return brightest;
    }

    // The game's own light in the goggles, that lights the wearer's face green: off while this mod draws the lenses.
    private static NightVisionDevice? _darkened;

    private static void KeepGlow(NightVisionDevice? device)
    {
        if (_darkened is not null && !Il2.Same(_darkened, device) && _darkened != null)
        {
            Light? given = _darkened._light;
            if (given != null)
                given.enabled = _darkened._nightVision?.Togglable != null && _darkened._nightVision.Togglable.On;
        }
        _darkened = device;
        if (device == null)
            return;
        Light? light = device._light;
        if (light != null && light.enabled)
            light.enabled = false;
    }

    // Said once a level: what the game lights the night vision with here (the next step's to match in the lenses).
    private static IntPtr _notedLevel;

    private static void Note(NightVisionController? filter)
    {
        if (!Active || filter == null)
            return;
        LevelSettings? level = Comfort.Common.Singleton<LevelSettings>.Instance;
        if (level == null || level.Pointer == _notedLevel)
            return;
        _notedLevel = level.Pointer;
        static string C(Color c) => $"({c.r:0.000},{c.g:0.000},{c.b:0.000})";
        Plugin.Log?.LogInfo($"Eyepieces: this level's own light {C(level.SkyColor)} {C(level.EquatorColor)} {C(level.GroundColor)} x{level.AmbientIntensity:0.00} {level.AmbientMode}, "
            + $"with night vision {C(level.NightVisionSkyColor)} {C(level.NightVisionEquatorColor)} {C(level.NightVisionGroundColor)} x{level.NightVisionAmbientIntensity:0.00}; asked for {_ambientSeen}; "
            + $"the filter: colour {C(filter._nightVisionEffect.CurrentColor)}, intensity {filter._nightVisionEffect.Intensity:0.00}, noise {filter._nightVisionEffect.NoiseIntensity:0.00}.");
    }
}
