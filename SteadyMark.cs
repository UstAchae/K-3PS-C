using EFT.CameraControl;

namespace EFTNewCamera;

// The marks of the sights drawn without the frame's jitter. TAA and the upscalers move the whole picture by a part of a pixel
// each frame, and the marks are drawn over it afterwards; the game has them drawn steady only while its "aim" feature is on, and
// turns that on for a player aiming in first person only (CameraManagerRs.UpdateAim, read from 1.3.5's machine code). In third
// person they trembled by up to 0.7 of the video's pixels every other frame. It is turned on for our player as in first person.
internal static class SteadyMark
{
    internal static void UpdateAimPostfix(CameraManagerRs __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.AimSteady] = true;
        if (!NewCameraSwitch.Applied || ChestStance.Active || !__instance._usesTemporalJitter
            || NewCameraSwitch.MainPlayer is not { } player || !Il2.Same(__instance._player, player)
            || player.ProceduralWeaponAnimation is not { IsAiming: true } || __instance._aimController is not { } aim)
            return;
        aim.SetEnabled(true);
        Il2.Once("The sights' marks are drawn without the frame's jitter while aiming, as in first person.");
    }
}
