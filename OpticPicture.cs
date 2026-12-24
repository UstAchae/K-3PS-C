using EFT;
using EFT.Animations;
using EFT.CameraControl;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using RenderStackStructure.ScopeMaskRenderingStructure;
using UnityEngine;

namespace EFTNewCamera;

// The pictures in the magnified sights and the marks of the red dots, for the player seen in third person.
//
// The magnified sights: the game turns a sight's own camera on only in first person: ProceduralWeaponAnimation.UpdateOptics
// is asked for on an aim only then, and it and CameraManagerRs.RefreshCurrentOpticSight each look at the point of view
// again (read from 1.3.5's machine code). For our player they are asked, and read it as first person while they run, so the
// game's own choice of the sight, its screens and its lenses holds. In the chest stance they are not: nothing is looked
// through, and no sight renders the scene again, but for a bare screen (the MP-155 Ultima's), lit there as at the hip. (2.x turned the sights on and off itself.) The list of the gun's magnified
// sights they go through (_optics) the game fills in first person only too (UpdateSightsAfterNewCollection): empty, nothing
// was ever turned on (3.0.0-dev.3). It is filled here, by the game's own rule.
//
// The red dots: the game draws one mark over the frame, of the sight its CrosshairEffectController was last given. Only the
// turning of a red dot onto its range gives it one (CollimatorSight.LookAt), and that is asked for in first person, so in third
// person it had none and the glass stayed empty (read from 1.3.5's machine code; up to 3.0.0-dev.4). The sight in use is given
// to it here. (Where the glass is, for the mark to be cut to, comes from another list, which it is on once enabled; one made
// ready before the camera listened is put on it.)
internal static class OpticPicture
{
    private static int _readFrame = -1;
    private static OpticCameraManagerRs? _manager;
    private static Camera? _camera;

    private static bool _stance, _aiming;
    private static int _aimIndex = -1, _mode = -1;
    private static CollimatorSight? _dot;   // whose mark the game was given
    private static bool _changed = true;
    private static float _listedAt;
    private const float ListAgainSeconds = 1f;   // of aiming (the camera may have been made anew)

    private static void Read()
    {
        if (_readFrame == Time.frameCount)
            return;
        _readFrame = Time.frameCount;
        _manager = CameraManager.Exist ? CameraManager.Instance?.OpticCameraManager?.TryCast<OpticCameraManagerRs>() : null;
        _camera = _manager?.Camera;
    }

    internal static bool IsCamera(Camera camera)
    {
        Read();
        return Il2.Same(camera, _camera);
    }

    // The lens of the magnified sight at work.
    internal static Renderer? LensNow
    {
        get
        {
            Read();
            return _camera != null && _camera.isActiveAndEnabled && _manager?.CurrentOpticSight is { } sight && sight != null ? sight.LensRenderer : null;
        }
    }

    private const string Ultima = "606f2696f2cb2e02a42aceb1", Echo1 = "6478641c19d732620e045e17";
    private static System.IntPtr _screenAsked;
    private static bool _screenAimed;

    // Whether that lens is a bare screen, looked at where it is, and not an eyepiece with its picture at infinity: the MP-155
    // Ultima's (by the game's own word while it is not aimed through) and the SIG Echo1.
    internal static bool BareScreenNow
    {
        get
        {
            Read();
            if (_manager is { _isScreenMode: true })
                return true;
            if (Scopes.Current(NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation)?.Mod is not { } mod)
                return false;
            if (mod.Pointer != _screenAsked)
            {
                _screenAsked = mod.Pointer;
                _screenAimed = mod.Item.TemplateId.ToString() is Ultima or Echo1;
            }
            return _screenAimed;
        }
    }

    // That lens is a screen lit beside the sight in use: the mark the game draws is not its own but that sight's.
    internal static bool ScreenBeside
    {
        get
        {
            Read();
            return _manager is { _isScreenMode: true };
        }
    }

    // The field of its camera (degrees); 0 with none at work.
    internal static float FieldNow => _camera != null && _camera.isActiveAndEnabled ? _camera.fieldOfView : 0f;

    private static bool Ours(ProceduralWeaponAnimation? animation) =>
        NewCameraSwitch.Enabled && Il2.Same(NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation, animation);

    // Read as first person, if it is ours to; true when it was changed, and has to be put back.
    private static bool AsFirstPerson(ProceduralWeaponAnimation? animation)
    {
        if (animation == null || animation._pointOfView != EPointOfView.ThirdPerson || ChestStance.Active || !Ours(animation))
            return false;
        animation._pointOfView = EPointOfView.FirstPerson;
        return true;
    }

    internal static void UpdateOpticsPrefix(ProceduralWeaponAnimation __instance, out bool __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.Optics] = true;
        FillOptics(__instance);
        __state = AsFirstPerson(__instance);
    }

    // (UpdateOptics comes as the aim, the sight or the view changes, not every frame.)
    private static void FillOptics(ProceduralWeaponAnimation animation)
    {
        if (animation._pointOfView != EPointOfView.ThirdPerson || !Ours(animation))
            return;
        var optics = animation._optics;
        var sights = animation.ScopeAimTransforms;
        if (optics == null || sights == null)
            return;
        optics.Clear();
        for (int i = 0; i < sights.Count; i++)
        {
            var sight = sights[i];
            if (sight?.ScopePrefabCache is { } cache && cache != null && cache.HasOptics)
                optics.Add(sight);
        }
    }

    internal static void UpdateOpticsFinalizer(ProceduralWeaponAnimation __instance, bool __state)
    {
        if (__state)
            __instance._pointOfView = EPointOfView.ThirdPerson;
    }

    internal static bool RefreshPrefix(CameraManagerRs __instance, out bool __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.OpticRefresh] = true;
        ProceduralWeaponAnimation? animation = __instance._opticSightSource;
        __state = false;
        // In the chest stance the gun's screen stays lit: the game's own step for a gun not aimed through a magnified sight,
        // taken in its place (asked in third person it would turn the camera off).
        if (ChestStance.Active && animation != null && animation._pointOfView == EPointOfView.ThirdPerson && Ours(animation)
            && animation.ScreenOpticSight is { } screen && screen != null
            && __instance.OpticCameraManager?.TryCast<OpticCameraManagerRs>() is { } manager)
        {
            manager.SetOpticSight(screen, true);
            Il2.Once($"Chest stance: the screen {screen.name} stays lit.");
            return false;
        }
        __state = AsFirstPerson(animation);
        return true;
    }

    internal static void RefreshFinalizer(CameraManagerRs __instance, bool __state)
    {
        if (__state && __instance._opticSightSource is { } animation)
            animation._pointOfView = EPointOfView.ThirdPerson;
    }

    // An aim taken or let go, another sight or another of its modes: in first person the game asks for the sights itself.
    internal static void AimChangedPostfix(ProceduralWeaponAnimation __instance, bool __0)
    {
        GamePatches.Ran[(int)GamePatches.Id.AimChanged] = true;
        if (__instance._pointOfView == EPointOfView.ThirdPerson && Ours(__instance))
            __instance.UpdateOptics(__0);
    }

    // The game's list of the gun's sights was made again.
    internal static void SightsChanged()
    {
        _changed = true;
        OpticElevation.SightsChanged();
    }

    // Once a frame, after the stance is known.
    internal static void Update(Player player)
    {
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        if (animation == null)
            return;
        if (ChestStance.Active != _stance)
        {
            _stance = ChestStance.Active;
            animation.UpdateOptics(false);
        }
        bool aiming = animation.IsAiming;
        int index = animation.AimIndex;
        ScopePrefabCache? scope = Scopes.Current(animation)?.ScopePrefabCache;
        int mode = scope != null ? scope.CurrentModeId : -1;
        OpticElevation.Update();
        if (_changed || mode != _mode || aiming != _aiming || index != _aimIndex || aiming && Time.time - _listedAt > ListAgainSeconds)
        {
            bool changed = _changed;
            _changed = false;
            _aiming = aiming;
            _aimIndex = index;
            _mode = mode;
            _listedAt = Time.time;
            try
            {
                // The camera takes the sight looked through from the player it was given.
                if (CameraManager.Exist && CameraManager.Instance?.TryCast<CameraManagerRs>() is { } cameras && !Il2.Same(cameras._opticSightSource, animation))
                {
                    Il2.Once("The camera did not follow the player's sights: given the player.");
                    cameras.SetPlayer(player);
                }
                if (changed)
                    GunBounds.Changed(player);
                ListMarks(animation);
                GiveMark(scope);
                SightReport.Gun(animation);
            }
            catch (System.Exception e)
            {
                Il2.Once($"The red dots' marks were not listed (said once): {e}");
            }
        }
    }

    private static void ListMarks(ProceduralWeaponAnimation animation)
    {
        Read();
        var controller = _manager?._scopeOverlayController;
        ScopeOverlay? overlay = controller?._feature?.TryCast<ScopeOverlay>();
        var sights = animation.ScopeAimTransforms;
        if (controller == null || overlay == null || sights == null)
            return;
        for (int i = 0; i < sights.Count; i++)
        {
            var modes = sights[i]?.ScopePrefabCache?._scopeModeInfos;
            if (modes == null)
                continue;
            for (int j = 0; j < modes.Length; j++)
            {
                CollimatorSight? sight = modes[j]?.CollimatorSight;
                if (sight == null || !sight.isActiveAndEnabled)
                    continue;
                int before = Listed(overlay);
                controller.AddCollimator(sight.Cast<ICollimatorSight>());
                SightReport.Mark(sight, Listed(overlay) > before);
            }
        }
    }

    // The red dot of the sight in use, in the mode it is in, given to the game to draw its mark.
    private static void GiveMark(ScopePrefabCache? scope)
    {
        CameraManagerRs? cameras = CameraManager.Exist ? CameraManager.Instance?.TryCast<CameraManagerRs>() : null;
        if (cameras == null)
            return;
        GiveMagnified(cameras);
        if (scope == null || scope._scopeModeInfos is not { } modes)
            return;
        CollimatorSight? sight = null;
        for (int i = 0; i < modes.Length && sight == null; i++)
            if (modes[i]?.CollimatorSight is { } dot && dot != null && dot.isActiveAndEnabled)
                sight = dot;
        if (sight == null)
            return;
        CrosshairEffectController? marks = cameras._crosshairEffectController;
        bool had = Il2.Same(marks?._opticSight as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase, sight);
        if (had && Il2.Same(_dot, sight))
            return;
        _dot = sight;
        if (!had)
            cameras.OpticCameraManagerOnCollimatorUpdated(sight);
        SightReport.Given(sight, had, marks);
    }

    // The magnified sight aimed through: the game gives it itself, and looks only then whether the sight is on.
    private static void GiveMagnified(CameraManagerRs cameras)
    {
        if (!_aiming || _manager is not { _isScreenMode: false } manager || manager.CurrentOpticSight is not { } sight || sight == null || !sight.isActiveAndEnabled
            || cameras._crosshairEffectController is not { } marks)
            return;
        bool same = Il2.Same(marks._opticSight as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase, sight), on = marks._effect?.TryCast<CrosshairEffect>() is { IsEnabled: true };
        if (!same || !on)
            marks.SetOpticSight(sight.Cast<IOpticSight>());
        SightReport.Magnified(sight, same, on);
    }

    private static int Listed(ScopeOverlay overlay) => overlay._collimatorSights?.Count ?? 0;

    // The gun, the head and the camera are placed for the frame: the sight's camera, which the game put on the gun as it
    // was posed, goes with the gun, and the picture is laid where it stands at infinity.
    internal static void Placed(Vector3 eye)
    {
        Read();
        if (_camera == null || !_camera.isActiveAndEnabled)
        {
            ScreenMark.Clear();
            OpticInfinity.Release();
            OpticElevation.Release();
            SightReport.NoPicture(_manager);
            RangefinderSight.ClearReading();
            return;
        }
        AimArms.CarryOptic(_camera);
        try
        {
            RangefinderSight.DrawReading(_camera);
        }
        catch (System.Exception e)
        {
            Il2.Once($"The rangefinder's reading failed (said once): {e}");
        }
        OpticSight? sight = _manager?.CurrentOpticSight;
        try
        {
            OpticElevation.Apply(_camera, sight, _manager?._crosshairOpticController is { IsEnabled: true });
        }
        catch (System.Exception e)
        {
            Il2.Once($"The elevation failed (said once): {e}");   // (the picture is placed all the same)
        }
        OpticInfinity.Place(sight, _camera, _manager!._isScreenMode, eye);
        try
        {
            ScreenMark.Place(_manager, sight);
        }
        catch (System.Exception e)
        {
            Il2.Once($"The screen's mark failed (said once): {e}");
        }
        SightReport.Picture(sight, _camera, _manager);
        GunBounds.After(_camera);
    }

    internal static void Release()
    {
        RangefinderSight.ReleaseReading();
        ScreenMark.Release();
        OpticInfinity.Release();
        OpticElevation.Release();
        GunBounds.Release();
        _dot = null;
        _mode = -1;
        _stance = _aiming = false;
        _aimIndex = -1;
        _changed = true;
        _readFrame = -1;
    }
}
