using EFT;

namespace EFTNewCamera;

// The hideout takes Escape (leave the shooting range, close an area's screen, the menu) only in the first-person view;
// in any other it swallows the key, meant for its overview's free camera. This mod keeps the player in the
// third-person view while walking about, so there Escape counts it as first person. The free camera stays as it was.
// (SPT 5.0.0: native code has no instructions to rewrite, so the view kept is set to first person while the game takes the
// key, without telling those who watch it, and put back after, unless the game itself set another meanwhile.)
internal static class HideoutEscape
{
    private static bool _checked;

    internal static void Prefix(HideoutPlayerOwner __instance, out bool __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.Escape] = true;
        __state = false;
        Player? player = __instance.HideoutPlayer;
        if (player == null || HideoutAreaView.Holding || !NewCameraSwitch.Enabled || !player.IsYourPlayer || player.PointOfView != EPointOfView.ThirdPerson)
            return;
        var view = player.PlayerBody?.PointOfView;
        if (view == null)
            return;
        view.CurrentState = EPointOfView.FirstPerson;
        __state = true;
        if (_checked)
            return;
        _checked = true;
        if (player.PointOfView == EPointOfView.FirstPerson)
            Il2.Once("Hideout Escape: the view reads as first person for the key.");
        else
            Plugin.Log?.LogWarning("Hideout Escape: the view set was not read back; Escape may do nothing in the hideout.");
    }

    internal static void Finalizer(HideoutPlayerOwner __instance, bool __state)
    {
        if (!__state)
            return;
        var view = __instance.HideoutPlayer?.PlayerBody?.PointOfView;
        if (view != null && view.CurrentState == EPointOfView.FirstPerson)
            view.CurrentState = EPointOfView.ThirdPerson;
    }
}
