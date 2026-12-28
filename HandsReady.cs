using EFT;

namespace EFTNewCamera;

// SPT 5.0.0's game takes the aim (a click, or the key held) in a coroutine that waits for the hands to be ready
// (FirearmController.IsHandsReadyToAim), and one of the things asked is how much the third-person animation has of the
// gun's root (Player.ThirdPersonWeaponRootAuthority, at most 0.1). In first person that is the WEAPON_ROOT_3RD curve
// times the FIRST_PERSON_CURVE_WEIGHT one; in third person the curve alone (Player.VisualPass), so the wait never
// ended and the gun never came up. While that is asked for our player, it is told the first person's value.
internal static class HandsReady
{
    private static bool _saidReady, _saidWaiting;

    internal static void Prefix(Player.FirearmController __instance, out float __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.HandsReady] = true;
        __state = -1f;
        if (!NewCameraSwitch.Applied || NewCameraSwitch.MainPlayer is not { } player || !Il2.Same(__instance._player, player))
            return;
        float third = player.ThirdPersonWeaponRootAuthority;
        player.ThirdPersonWeaponRootAuthority = third * player.GetCurveValue(PlayerAnimator.FIRST_PERSON_CURVE_WEIGHT);
        __state = third;
    }

    internal static void Postfix(bool __result, float __state)
    {
        if (__state < 0f || NewCameraSwitch.MainPlayer is not { } player)
            return;
        float asked = player.ThirdPersonWeaponRootAuthority;
        player.ThirdPersonWeaponRootAuthority = __state;
        if (__result ? _saidReady : _saidWaiting)
            return;
        if (__result)
            _saidReady = true;
        else
            _saidWaiting = true;
        Plugin.Log?.LogInfo($"Aim: the hands {(__result ? "ready" : "not ready yet")}; the gun's root {__state:0.00} in third person, {asked:0.00} as in first (0.10 at most).");
    }
}
