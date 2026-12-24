using EFT.UI;
using UnityEngine.UI;

namespace EFTNewCamera;

// The white dot in the middle of the screen (the game's sign that something near can be used, ActionPanel's pointer) not
// shown while aiming, at the eye or with the stock at the chest (the user's, 2026-12-24). The game itself only puts its
// whole panel 200 units lower as one aims, the dot with it; the list of what can be done still goes there.
internal static class AimDot
{
    private static Image? _hidden;

    // (Also asked as something to use comes into reach or goes, aimed or not.)
    internal static void MovedPostfix(ActionPanel __instance, bool __0)
    {
        GamePatches.Ran[(int)GamePatches.Id.AimDot] = true;
        Image? dot = __instance._pointer?.Image;
        bool hide = !__0 && dot != null && NewCameraSwitch.Enabled;
        if (_hidden is not null && (!hide || !Il2.Same(_hidden, dot)))
        {
            if (_hidden != null)
                _hidden.enabled = true;
            _hidden = null;
        }
        if (!hide || _hidden is not null)
            return;
        dot!.enabled = false;
        _hidden = dot;
        Il2.Once("Aiming: the dot in the middle of the screen is not shown.");
    }
}
