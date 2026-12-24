using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// The player's own lasers from where the gun is drawn. The game's laser casts its ray and sets its beam in its LateUpdate,
// and RenderStack draws every beam later from what was set; this mod puts the gun on the view only just before the frame
// is culled. So the lasers on the player are held back in their LateUpdate and run once then, the gun in its place.
// (2.x drew them for each camera again; EFT 1.3.5 draws one beam for all of them.)
internal static class LaserReplay
{
    private static readonly List<LaserBeam> Held = new();
    private static int _heldFrame = -1;
    private static bool _running;

    internal static int Runs { get; private set; }

    internal static bool LateUpdatePrefix(LaserBeam __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.Laser] = true;
        if (!_running)
            NightVisionEyepieces.LaserLit(__instance);
        if (_running || !NewCameraSwitch.Enabled || !NewCameraSwitch.Applied)
            return true;
        // The free camera places nothing; the game's own beam stands.
        Player? player = NewCameraSwitch.MainPlayer;
        if (player == null || player.PointOfView == EPointOfView.FreeCamera)
            return true;
        Transform beam = __instance.transform;
        Transform? weapon = player.PlayerBones?.Weapon_Root_Anim;
        if (!(weapon != null && beam.IsChildOf(weapon)) && !beam.IsChildOf(player.transform))
            return true;
        if (_heldFrame != Time.frameCount)
        {
            _heldFrame = Time.frameCount;
            Held.Clear();
        }
        Held.Add(__instance);
        return false;
    }

    // Before the frame is culled, the gun placed (or left where it was, where this mod does not place it).
    internal static void Run()
    {
        if (Held.Count == 0)
            return;
        if (_heldFrame != Time.frameCount)
        {
            Held.Clear();
            return;
        }
        _running = true;
        try
        {
            foreach (LaserBeam laser in Held)
            {
                if (laser == null || !laser.isActiveAndEnabled)
                    continue;
                laser.LateUpdate();
                Runs++;
            }
        }
        finally
        {
            _running = false;
            Held.Clear();
        }
    }
}
