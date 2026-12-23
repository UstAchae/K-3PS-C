using EFT;
using UnityEngine;

namespace EFTNewCamera;

// What the player looks at to interact with (loot, doors, switches, tripwires): the game casts it from a point on the
// first-person rig (PlayerBones.LootRaycastOrigin) along its forward, where the game's own camera is. This mod puts the
// camera elsewhere (at the eyes of the third-person skeleton, at the aiming eye), and the screen's centre dot no longer
// marked what was picked. While this mod places the camera, the ray is the camera's: from it, through the centre of
// the screen, started as far behind as the game starts it (EFTHardSettings.BEHIND_CAST).
internal static class InteractionRay
{
    // Before Player.InteractionRay's getter.
    internal static bool Prefix(Player __instance, ref Ray __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.InteractionRay] = true;
        if (!NewCameraSwitch.Enabled || !NewCameraSwitch.CameraOf(__instance, out Vector3 position, out Quaternion rotation))
            return true;
        Vector3 forward = rotation * Vector3.forward;
        EFTHardSettings? settings = EFTHardSettings.Instance;
        float behind = settings != null ? settings.BEHIND_CAST : 0f;
        __result = new Ray(position - forward * behind, forward);
        return false;
    }
}
