using System;
using EFT;
using RenderStackStructure.GlobalFogStructure;

namespace EFTNewCamera;

// The hideout's fog left out while night-vision goggles are on. The game veils what is beyond 6 m with the level's grey fog,
// about a third of it at 20 m, which a tube brightens with the rest; indoors there is none for a real tube to see (the
// user's word, 2026-12-25). Raids keep theirs, which is their weather; so do the thermal goggles, whose picture was accepted.
internal static partial class NightVisionEyepieces
{
    private static IntPtr _fogPlayer;
    private static bool _fogHideout;

    private static bool InHideout()
    {
        Player? player = NewCameraSwitch.MainPlayer;
        IntPtr pointer = player is null ? IntPtr.Zero : player.Pointer;
        if (pointer != _fogPlayer)
        {
            _fogPlayer = pointer;
            _fogHideout = pointer != IntPtr.Zero && player!.TryCast<HideoutPlayer>() != null;
        }
        return _fogHideout;
    }

    // Of every camera then: the scope's, seen through the goggles, has the same fog.
    internal static bool FogPrefix(GlobalFogRenderer __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.Fog] = true;
        if (!Active || _heat || !InHideout())
            return true;
        __instance._commandBuffer.Clear();   // (its own first step; what it drew last is not to stay)
        Il2.Once("Eyepieces: the hideout's fog is left out of the night vision.");
        return false;
    }
}
