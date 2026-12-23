using EFT;
using EFT.Hideout;
using EFT.UI;

namespace EFTNewCamera;

// An area's screen opened while walking about in the hideout (an interaction's option), over the view as it is, as the
// stash's screen opens. The game would go to its overview: the free camera, flown to from the player's place, with the
// player put out of sight until the screen closes. Here only what the screen itself needs is done: the battle screen
// closed, and the player's input ignored. The overview from the hideout's start, with no walking to go back to, is as it was.
internal static class HideoutAreaView
{
    private static bool _fromWalking;
    private static HideoutPlayerOwner? _holding;

    // Over the walking view now: Escape is the screen's, as in the game's overview.
    internal static bool Holding => _holding != null;

    internal static void EnterPrefix(bool firstPerson, bool returnToFirstPerson)
    {
        GamePatches.Ran[(int)GamePatches.Id.HideoutArea] = true;
        _fromWalking = !firstPerson && returnToFirstPerson && NewCameraSwitch.Enabled;
    }

    internal static bool ViewPrefix(HideoutPlayerOwner __instance, bool firstPerson)
    {
        GamePatches.Ran[(int)GamePatches.Id.HideoutView] = true;
        if (_holding != null && !Il2.Same(_holding, __instance))
            _holding = null;
        if (_holding != null)
        {
            if (!firstPerson)
                return false;
            _holding = null;
            __instance.FirstPersonMode = true;
            __instance.BattleUIScreenController.ShowScreen(EFT.UI.Screens.EScreenState.Queued);
            GamePlayerOwner.SetIgnoreInput(false);
            return false;
        }
        if (firstPerson || !_fromWalking || !__instance.FirstPersonMode)
            return true;
        _fromWalking = false;
        _holding = __instance;
        __instance.FirstPersonMode = false;
        if (!__instance.BattleUIScreenController.Closed)
            __instance.BattleUIScreenController.CloseScreen();
        GamePlayerOwner.SetIgnoreInput(true);
        return false;
    }

    // The game waits out its flight back before it gives the player back; there is none.
    internal static void LeavePostfix(HideoutScreenOverlay __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.HideoutBack] = true;
        if (_holding != null)
            __instance._hideoutRear.SetPointOfView(firstPerson: true);
    }
}
