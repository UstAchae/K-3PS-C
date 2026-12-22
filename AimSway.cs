namespace EFTNewCamera;

// A public way for another mod to read the aim sway amounts the player set in F12 (瞄准摆动-平时 / 屏息 / 没体力),
// mixed for the moment as this mod mixes them for its own aim (held breath, tired arms, eased over StateBlendSeconds).
// For a weapon this mod does not place itself (a bow, which aims with its own animation), so it sways as guns do.
//
// Sway: the quick motion's share (0 pinned, 1 as the body moves it); HeadFollow: how far the aim follows the head's
// sway; Breath: the slow motion's share. Updated every frame the camera is placed.
public static class AimSway
{
    public static float Sway => AimArms.NowSway;
    public static float HeadFollow => AimArms.NowHeadFollow;
    public static float Breath => AimArms.NowBreath;
}
