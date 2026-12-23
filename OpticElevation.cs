using System.Collections.Generic;
using EFT;
using EFT.Animations;
using EFT.CameraControl;
using EFT.InputSystem;
using EFT.InventoryLogic;
using RenderStackStructure.Core;
using RenderStackStructure.CrosshairFeatureStructure;
using UnityEngine;

namespace EFTNewCamera;

// The elevation of the magnified sights by PageUp and PageDown (2.x): the picture moves behind the mark, or, on the old
// Russian scopes, the mark over the picture, by the turret's real click.
//
// How it is done on 1.3.5 (read from its machine code): RenderStack resets the sight camera's projection at every pre-cull
// and works everything of the frame out from it, so a matrix written over it is lost. The camera's lens shift is part of
// what the reset gives, and is used instead: an off-axis view, nothing turned. The mark is drawn by the same camera, with
// the projection asked for as it is drawn (CrosshairFeatureRenderer.Render; under the thermal sights
// CrosshairEffect.SetAdjustableProjectionMatrices), so it would go along: for that moment it is given its own.
// (No mark is drawn in the lens itself any more; 2.x's LegacyReticle has nothing to do here.)
internal static class OpticElevation
{
    // Explicit B list, plus C/D as requested. Unconfirmed optics and A remain native.
    private static readonly HashSet<string> Supported = new()
    {
        "56ea70acd2720b844b8b4594", "57c5ac0824597754771e88a9",
        "5a37cb10c4a282329a73b4e7", "5aa66be6e5b5b0214e506e97",
        "617151c1d92c473c770214ab", "61714eec290d254f5e6b2ffc", "62850c28da09541f43158cca",
        "676175789dcee773150c6925", "5b2388675acfc4771e1be0be", "5b3b99475acfc432ff4dcbee",
        "618ba27d9008e4636a67f61d", "6567e7681265c8a131069b0f", "5dfe6104585a0c3e995c7b82",
        "544a3d0a4bdc2d1b388b4567", "68caad7f933990601c07f47c", "6a3ceaff7047a606b90f5321",
        "67999c756e3bd6cbe36d2ba2", "67999c8251c50313d9e21910", "67999c87c061e3d7f3b0ab61",
        "57ac965c24597706be5f975c", "57aca93d2459771f2c7e26db",
        "5a1eaa87fcdbcb001865f75e", "5d1b5e94d7ad1a2b865a96b0", "63fc44e2429a8a166c7f61e6",
        "6478641c19d732620e045e17", "67641b461c2eb66ade05dba6", "609bab8b455afd752b2e6138",
        "606f2696f2cb2e02a42aceb1",
        "5d0a3a58d7ad1a669c15ca14", // KMZ 1P59 3-10x (user-selected B behaviour)
        "5d0a3e8cd7ad1a6f6a3d35bd"  // KMZ 1P69 3-10x (user-selected B behaviour)
    };
    private static readonly HashSet<string> ReticleMoving = new()
    {
        "5b3f7c1c5acfc40dc5296b1d", // PU 3.5x
        "5c82342f2e221644f31c060e", // PSO-1
        "5c82343a2e221644f31c0611", // PSO-1M2
        "576fd4ec2459777f0b518431"  // PSO-1M2-1
    };
    // Not offered as settings. One step is the real turret click where a published value was found, in mrad
    // (1/4 MOA = 0.0727, 1/2 MOA = 0.1454). Where the game's reticle shows which of a scope's MOA / MIL versions
    // it is, that version's click is used. Everything else (no reliable value, version unknown, digital thermal
    // zeroing, the range-drum Russian scopes) keeps the uniform 0.05 mrad.
    private const float DefaultStepMrad = 0.05f;
    private const float QuarterMoa = 0.0727f;
    private const float HalfMoa = 0.1454f;
    private static readonly Dictionary<string, float> StepMrad = new()
    {
        ["56ea70acd2720b844b8b4594"] = 0.1f,       // Hensoldt FF 4-16x56: 1 cm / 100 m
        ["57c5ac0824597754771e88a9"] = 0.1f,       // March Tactical 3-24x42 FFP: 0.1 mil
        ["6a3ceaff7047a606b90f5321"] = 0.1f,       // DEON March-F 1-8x24 Shorty (WTT): 0.1 mil
        ["5a37cb10c4a282329a73b4e7"] = QuarterMoa, // Leupold Mark 4 LR/T 6.5-20x50 M1: 1/4 MOA
        ["5aa66be6e5b5b0214e506e97"] = QuarterMoa, // Nightforce ATACR 7-35x56: in-game reticle is marked MOA (10/20/30/40), 1/4 MOA
        ["676175789dcee773150c6925"] = 0.1f,       // Leupold Mark 5HD 5-25x56 FDE: in-game reticle is in mil (1-7), M5C3 0.1 mil
        ["61714eec290d254f5e6b2ffc"] = 0.1f,       // S&B PM II 3-20x50: 0.1 mrad
        ["62850c28da09541f43158cca"] = 0.1f,       // S&B PM II 5-25x56: 0.1 mrad
        ["67999c8251c50313d9e21910"] = 0.1f,       // S&B PM II 3-20x50 Black (WA2000): 0.1 mrad
        ["67999c87c061e3d7f3b0ab61"] = 0.1f,       // S&B PM II 5-25x56 Black (WA2000): 0.1 mrad
        ["5b2388675acfc4771e1be0be"] = HalfMoa,    // Burris FullField TAC30 1-4x24: 1/2 MOA
        ["5b3b99475acfc432ff4dcbee"] = 0.2f,       // EOTech Vudu 1-6x24: SR-1 MRAD reticle, 0.2 mrad
        ["618ba27d9008e4636a67f61d"] = HalfMoa,    // Vortex Razor HD Gen II 1-6x24 (JM-1): 1/2 MOA
        ["6567e7681265c8a131069b0f"] = 0.2f,       // SIG TANGO6T 1-6x24: 0.2 mrad
        ["5dfe6104585a0c3e995c7b82"] = HalfMoa,    // NcSTAR ADO P4 Sniper 3-9x42: 1/2 MOA
        ["544a3d0a4bdc2d1b388b4567"] = QuarterMoa, // Nightforce NXS 2.5-10x24: MOA reticle (Burris BDC), 1/4 MOA
        ["57ac965c24597706be5f975c"] = HalfMoa,    // ELCAN SpecterDR 1x/4x: 1/2 MOA
        ["57aca93d2459771f2c7e26db"] = HalfMoa,    // ELCAN SpecterDR 1x/4x FDE: 1/2 MOA
    };

    private const float RepeatPerSecond = 60f, RepeatAfterSeconds = 0.15f;
    private const float SmoothSeconds = 0.04f;
    private const string UltimaScreen = "606f2696f2cb2e02a42aceb1";

    private sealed class Setting
    {
        internal float Wanted, Shown, Step;
        internal bool MovesMark, Said;
        internal string Name = "";
    }

    // By the sight's item and which of its scopes: kept while the game runs, as in 2.x.
    private static readonly Dictionary<string, Setting> Settings = new();
    private static SightComponent? _sight;   // the one looked at last, so that its names are read once
    private static Setting? _sightSetting;
    private static int _sightScope;

    private static Setting? _held;
    private static int _heldSign;
    private static float _repeatAt;
    private static int _heldFrame = -1, _smoothFrame = -1;

    private static Camera? _camera;      // the one shifted
    private static bool _ownPhysical;
    private static float _direction;     // of the lens shift against the projection's, found out once
    private static float _picture, _mark;   // what is added to the projection's m12: the picture's, and the mark's when drawn
    private static Setting? _shown;

    // The range keys taken from the game before it changes the sight's own zeroing.
    internal static bool TranslatePrefix(ECommand command, ref InputNode.ETranslateResult __result)
    {
        if (command != ECommand.OpticCalibrationSwitchUp && command != ECommand.OpticCalibrationSwitchDown)
            return true;
        Setting? setting = Target();
        if (setting == null)
        {
            SayNotTaken();
            return true;
        }
        if (Input.GetKey(KeyCode.PageUp) || Input.GetKey(KeyCode.PageDown))
            Held(setting);
        else
            Change(setting, command == ECommand.OpticCalibrationSwitchUp ? 1f : -1f);
        __result = InputNode.ETranslateResult.Block;
        return false;
    }

    // Once a frame.
    internal static void Update()
    {
        if (_heldSign == 0 && !Input.GetKey(KeyCode.PageUp) && !Input.GetKey(KeyCode.PageDown))
            return;
        Held(Target());
    }

    private static void Held(Setting? setting)
    {
        if (_heldFrame == Time.frameCount)
            return;
        _heldFrame = Time.frameCount;
        int sign = (Input.GetKey(KeyCode.PageUp) ? 1 : 0) - (Input.GetKey(KeyCode.PageDown) ? 1 : 0);
        if (sign == 0 || setting == null)
        {
            _heldSign = 0;
            _held = null;
            return;
        }
        float now = Time.unscaledTime;
        if (_heldSign != sign || _held != setting)
        {
            _heldSign = sign;
            _held = setting;
            Change(setting, sign);
            _repeatAt = now + RepeatAfterSeconds;
        }
        else if (now >= _repeatAt)
        {
            int steps = 1 + Mathf.FloorToInt((now - _repeatAt) * RepeatPerSecond);
            _repeatAt += steps / RepeatPerSecond;
            Change(setting, sign * steps);
        }
    }

    private static void Change(Setting setting, float steps) =>
        setting.Wanted = OpticAdjustmentMath.Next(setting.Wanted, steps, setting.Step);

    // The setting of the magnified sight aimed through, or null when there is none of those adjusted here.
    private static Setting? Target()
    {
        Player? player = NewCameraSwitch.MainPlayer;
        if (!NewCameraSwitch.Applied || ChestStance.Active || player == null || !player.IsYourPlayer)
            return null;
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        if (animation == null || !animation.IsAiming)
            return null;
        if (Scopes.Current(animation) is { } aimed && Of(aimed) is { } setting)
            return setting;
        // The Ultima screen is rendered separately from its iron-sight aiming channel.
        if (!_screenLooked)
        {
            _screenLooked = true;
            _screen = null;
            var sights = animation.ScopeAimTransforms;
            for (int i = 0; sights != null && i < sights.Count; i++)
                if (sights[i] is { Mod: { } mod } screen && mod.Item.TemplateId.ToString() == UltimaScreen)
                    _screen = screen;
        }
        return _screen != null ? Of(_screen) : null;
    }

    // The gun's sights were listed anew: whether it carries the Ultima is looked up once for each list.
    internal static void SightsChanged() => _screenLooked = false;

    private static bool _screenLooked;
    private static ProceduralWeaponAnimation.SightNBone? _screen;

    private static Setting? Of(ProceduralWeaponAnimation.SightNBone scope)
    {
        SightComponent? mod = scope.Mod;
        if (mod == null)
            return null;
        int selected = mod.SelectedScope;
        if (!Il2.Same(mod, _sight) || selected != _sightScope)
        {
            _sight = mod;
            _sightScope = selected;
            _sightSetting = null;
            string template = mod.Item.TemplateId.ToString();
            bool movesMark = ReticleMoving.Contains(template);
            if (selected == 0 && (movesMark || Supported.Contains(template)))
            {
                string key = mod.Item.Id + ":" + selected;
                if (!Settings.TryGetValue(key, out _sightSetting))
                    Settings[key] = _sightSetting = new Setting
                    {
                        Step = StepMrad.TryGetValue(template, out float step) ? step : DefaultStepMrad,
                        MovesMark = movesMark,
                        Name = scope.ScopePrefabCache != null ? scope.ScopePrefabCache.name : template
                    };
            }
        }
        // (A sight with a magnified and a plain mode: only the magnified one.)
        return _sightSetting != null && (scope.IsOptic || scope.ScopePrefabCache is { } cache && cache != null && cache.HasOptics) ? _sightSetting : null;
    }

    private static void SayNotTaken()
    {
        ProceduralWeaponAnimation? animation = NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation;
        if (animation != null && animation.IsAiming && Scopes.Current(animation) is { Mod: { } mod } scope)
            Il2.Once($"Elevation keys left to the game: {(scope.ScopePrefabCache != null ? scope.ScopePrefabCache.name : "sight")} ({mod.Item.TemplateId}), scope {mod.SelectedScope}, optic {scope.IsOptic}.");
    }

    // The frame's shift laid on the sight's camera, before it is culled.
    internal static void Apply(Camera camera)
    {
        Setting? setting = Target();
        _shown = setting;
        _picture = _mark = 0f;
        float shift = 0f;
        if (setting != null)
        {
            if (_smoothFrame != Time.frameCount)
            {
                _smoothFrame = Time.frameCount;
                setting.Shown = Mathf.Lerp(setting.Shown, setting.Wanted, 1f - Mathf.Exp(-Time.unscaledDeltaTime / SmoothSeconds));
                if (Mathf.Abs(setting.Shown - setting.Wanted) < 0.00001f)
                    setting.Shown = setting.Wanted;
            }
            shift = Mathf.Tan(setting.Shown / 1000f) / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        }
        if (setting is { MovesMark: true })
        {
            _mark = shift;
            shift = 0f;
        }
        else
        {
            _picture = shift;
            _mark = -shift;
        }
        if (_camera != null && !Il2.Same(_camera, camera))
            Release();
        if (_camera == null)
        {
            if (shift == 0f)
                return;
            Take(camera);
        }
        camera.lensShift = new Vector2(0f, shift * 0.5f * _direction);
    }

    // The lens shift counts only on a "physical" camera; its field of view stays the game's.
    private static void Take(Camera camera)
    {
        _camera = camera;
        float view = camera.fieldOfView;
        _ownPhysical = !camera.usePhysicalProperties;
        if (_ownPhysical)
        {
            camera.usePhysicalProperties = true;
            camera.gateFit = Camera.GateFitMode.Vertical;
            camera.fieldOfView = view;
        }
        if (_direction != 0f)
            return;
        camera.lensShift = Vector2.zero;
        camera.ResetProjectionMatrix();
        Matrix4x4 plain = camera.projectionMatrix;
        camera.lensShift = new Vector2(0f, 0.1f);
        camera.ResetProjectionMatrix();
        float moved = camera.projectionMatrix.m12 - plain.m12;
        _direction = moved < 0f ? -1f : 1f;
        Plugin.Log?.LogInfo($"Elevation by the lens shift: a tenth of it moves the projection by {moved:0.000} (0.2 wanted); field of view {view:0.00} kept as {camera.fieldOfView:0.00}, scale {plain.m11:0.00} ({1f / Mathf.Tan(view * Mathf.Deg2Rad * 0.5f):0.00} wanted).");
    }

    // The mark as it is drawn: the projection it asks the camera for, without the picture's shift (or with its own).
    internal struct Kept
    {
        internal Camera? Camera;
        internal Matrix4x4 Projection, Steady;
    }

    internal static void MarkPrefix(CrosshairFeatureRenderer __instance, out Kept __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.Mark] = true;
        __state = default;
        if (_mark != 0f)
            Lend(__instance._context?.Camera, ref __state);
    }

    internal static void ThermalMarkPrefix(ImageEffectContext __0, out Kept __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.ThermalMark] = true;
        __state = default;
        if (_mark != 0f)
            Lend(__0?.Camera, ref __state);
    }

    private static void Lend(Camera? camera, ref Kept kept)
    {
        if (camera == null || !OpticPicture.IsCamera(camera))
            return;
        kept.Projection = camera.projectionMatrix;
        kept.Steady = camera.nonJitteredProjectionMatrix;
        kept.Camera = camera;
        if (_shown is { Said: false } setting && setting.Shown == setting.Wanted)
        {
            setting.Said = true;
            Plugin.Log?.LogInfo($"Elevation of {setting.Name}: {setting.Shown:0.000} mrad set, {setting.Step:0.0000} a click; the picture is drawn {kept.Steady.m12:0.0000} off the middle ({_picture:0.0000} wanted), the mark {kept.Steady.m12 + _mark:0.0000}.");
        }
        Matrix4x4 own = kept.Projection;
        own.m12 += _mark;
        Matrix4x4 steady = kept.Steady;
        steady.m12 += _mark;
        camera.projectionMatrix = own;
        camera.nonJitteredProjectionMatrix = steady;
    }

    internal static void MarkFinalizer(Kept __state)
    {
        if (__state.Camera == null)
            return;
        __state.Camera.projectionMatrix = __state.Projection;
        __state.Camera.nonJitteredProjectionMatrix = __state.Steady;
    }

    // The sight's camera as the game had it.
    internal static void Release()
    {
        _picture = _mark = 0f;
        _shown = null;
        if (_camera != null)
        {
            _camera.lensShift = Vector2.zero;
            if (_ownPhysical)
            {
                float view = _camera.fieldOfView;
                _camera.usePhysicalProperties = false;
                _camera.fieldOfView = view;
            }
        }
        _camera = null;
    }
}
