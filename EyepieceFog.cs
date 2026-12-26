using RenderStackStructure.GlobalFogStructure;

namespace EFTNewCamera;

// The level's fog left out while night-vision goggles are on (the user's word, 2026-12-25; in raids too, 2026-12-26). The
// game veils what is beyond 6 m with a grey of the level's own, the same in any weather, which a tube brightens with the
// rest. The weather's mist is another step (the scattering), and stays. The thermal goggles never show this one: their
// heat is worked out from a copy of the surfaces' colours laid over the frame after it.
internal static partial class NightVisionEyepieces
{
    internal static bool FogLeftOut = true;   // (F12 夜视去雾)

    // Of every camera then: the scope's, seen through the goggles, has the same fog.
    internal static bool FogPrefix(GlobalFogRenderer __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.Fog] = true;
        if (!FogLeftOut || !Active || _heat)
            return true;
        __instance._commandBuffer.Clear();   // (its own first step; what it drew last is not to stay)
        Il2.Once("Eyepieces: the level's fog is left out of the night vision.");
        return false;
    }
}
