using RenderStackStructure.Core;
using ShieldFilter = RenderStackStructure.ImageEffects.VisorEffectStructure.VisorEffect;
using UnityEngine;

namespace EFTNewCamera;

// The face shield's filter over the whole picture (its tint, scratches and blurred rim), left out unless wanted (F12): the
// shield itself is a model before the eye. On SPT 5.0.0 the game's RenderStack draws it.
internal static class VisorFilter
{
    internal static bool Show = true;
    private static GameObject? _hiddenPoint;

    internal static bool RenderPrefix(ShieldFilter __instance, ref RenderResult __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.Visor] = true;
        if (!NewCameraSwitch.Enabled || Show || !Il2.Same(__instance._camera, NewCameraSwitch.GameCamera))
        {
            if (_hiddenPoint is not null)
            {
                if (_hiddenPoint != null)
                    _hiddenPoint.SetActive(true);
                _hiddenPoint = null;
            }
            return true;
        }
        if (__instance._visorPoint is { } point && point != null && point.activeSelf)
        {
            point.SetActive(false);
            _hiddenPoint = point;
        }
        if (__instance.Visible && __instance.Intensity > 0f)
            Il2.Once("Face shield: its filter is left out of the picture (F12 has a switch for it).");
        __result = RenderResult.Skip;
        return false;
    }
}
