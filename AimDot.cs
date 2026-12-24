using EFT.UI;
using UnityEngine;

namespace EFTNewCamera;

// The white dot in the middle of the screen (the game's sign that something near can be used, ActionPanel's pointer) kept
// there while aiming. The game puts its whole panel 200 units lower as one aims, so that the list of what can be done is
// clear of the sights, and the dot goes with it (vanilla, on 4.1.6 too); what is used is still told from the middle of
// the view. The list goes down as the game has it; the dot is put back by as much.
internal static class AimDot
{
    private static Transform? _dot;
    private static Vector3 _rest;

    internal static void MovedPostfix(ActionPanel __instance, bool __0)
    {
        GamePatches.Ran[(int)GamePatches.Id.AimDot] = true;
        Transform? dot = __instance._pointer?.Image?.transform;
        if (_dot is not null && (__0 || !Il2.Same(_dot, dot)))
        {
            if (_dot != null)
                _dot.localPosition = _rest;
            _dot = null;
        }
        if (__0 || dot == null || _dot is not null || !NewCameraSwitch.Enabled)
            return;
        Transform panel = __instance.transform;
        if (panel.parent == null || !dot.IsChildOf(panel) || Il2.Same(dot, panel))
            return;
        Vector2 shift = __instance._aimingShift;
        _dot = dot;
        _rest = dot.localPosition;
        dot.position -= panel.parent.TransformVector(new Vector3(shift.x, shift.y, 0f));
        Il2.Once($"Aiming: the dot in the middle of the screen stays there (the game moves it by {shift.x:0}, {shift.y:0}).");
    }
}
