using EFT;
using EFT.Animations;
using EFT.CameraControl;
using RenderStackStructure.ScopeMaskRenderingStructure;
using UnityEngine;

namespace EFTNewCamera;

// The pictures in the magnified sights and the marks of the red dots, for the player seen in third person.
//
// The magnified sights: the game turns a sight's own camera on only in first person: ProceduralWeaponAnimation.UpdateOptics
// is asked for on an aim only then, and it and CameraManagerRs.RefreshCurrentOpticSight each look at the point of view
// again (read from 1.3.5's machine code). For our player they are asked, and read it as first person while they run, so the
// game's own choice of the sight, its screens and its lenses holds. In the chest stance they are not: nothing is looked
// through, and no sight renders the scene again. (2.x turned the sights on and off itself.) The list of the gun's magnified
// sights they go through (_optics) the game fills in first person only too (UpdateSightsAfterNewCollection): empty, nothing
// was ever turned on (3.0.0-dev.3). It is filled here, by the game's own rule.
//
// The red dots: the game draws the marks of those on a list, and a sight goes on it only at the moment it is enabled, if the
// camera is listening by then. A gun made ready before the camera is never put on it, and its glass stays empty until it is
// taken out anew. The sights of the gun in hand are put on it here (the list holds each once).
internal static class OpticPicture
{
    private static int _readFrame = -1;
    private static OpticCameraManagerRs? _manager;
    private static Camera? _camera;

    private static bool _stance, _aiming;
    private static int _aimIndex = -1;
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

    internal static void RefreshPrefix(CameraManagerRs __instance, out bool __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.OpticRefresh] = true;
        __state = AsFirstPerson(__instance._opticSightSource);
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
    internal static void SightsChanged() => _changed = true;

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
        if (_changed || aiming != _aiming || index != _aimIndex || aiming && Time.time - _listedAt > ListAgainSeconds)
        {
            _changed = false;
            _aiming = aiming;
            _aimIndex = index;
            _listedAt = Time.time;
            try
            {
                // The camera takes the sight looked through from the player it was given.
                if (CameraManager.Exist && CameraManager.Instance?.TryCast<CameraManagerRs>() is { } cameras && !Il2.Same(cameras._opticSightSource, animation))
                {
                    Il2.Once("The camera did not follow the player's sights: given the player.");
                    cameras.SetPlayer(player);
                }
                ListMarks(animation);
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

    private static int Listed(ScopeOverlay overlay) => overlay._collimatorSights?.Count ?? 0;

    // The gun, the head and the camera are placed for the frame: the sight's camera, which the game put on the gun as it
    // was posed, goes with the gun, and the picture is laid where it stands at infinity.
    internal static void Placed(Vector3 eye)
    {
        Read();
        if (_camera == null || !_camera.isActiveAndEnabled)
        {
            OpticInfinity.Release();
            SightReport.NoPicture(_manager);
            return;
        }
        AimArms.CarryOptic(_camera);
        OpticSight? sight = _manager?.CurrentOpticSight;
        OpticInfinity.Place(sight, _camera, _manager!._isScreenMode, eye);
        SightReport.Picture(sight, _camera, _manager);
    }

    internal static void Release()
    {
        OpticInfinity.Release();
        _stance = _aiming = false;
        _aimIndex = -1;
        _changed = true;
        _readFrame = -1;
    }
}
