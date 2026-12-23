using Comfort.Common;
using EFT.CameraControl;
using EFT.Settings;
using UnityEngine;

namespace EFTNewCamera;

// The game narrows the view while aiming: the game's field of view less 15 degrees for iron sights and red dots, 35 for a
// magnified sight. In the third-person view it asks for that only as the free look is let go of while aiming (Player.Look;
// ProceduralWeaponAnimation asks in first person alone, read from 1.3.5's machine code). Asked for our player, the set
// field of view is given instead. (2.x changed the two numbers in the callers, which native code does not allow.)
internal static class AimFieldOfView
{
    private const float IronLess = 15f, Optic = 35f;

    // The field of view set in the game's options, or NaN when they are not there.
    private static float Set() => Singleton<SettingsManager>.Instantiated
        ? Singleton<SettingsManager>.Instance.Game.Settings.FieldOfView.Value
        : float.NaN;

    // Called once when the new camera takes over, in case a first-person aim or sprint FOV is still on.
    internal static void Reset()
    {
        float set = Set();
        if (!float.IsNaN(set) && CameraManager.Exist)
            CameraManager.Instance?.SetFov(set, 0.3f, true);
    }

    internal static void SetFovPrefix(ref float __0)
    {
        GamePatches.Ran[(int)GamePatches.Id.Fov] = true;
        if (!NewCameraSwitch.Enabled || !NewCameraSwitch.Applied || NewCameraSwitch.MainPlayer?.HandsController is not { IsAiming: true })
            return;
        float set = Set();
        if (Mathf.Abs(__0 - (set - IronLess)) < 0.01f || Mathf.Abs(__0 - Optic) < 0.01f)
            __0 = set;
    }
}
