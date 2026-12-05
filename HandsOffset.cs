using EFT;
using EFT.Animations;
using UnityEngine;

namespace EFTNewCamera;

// A public way for another mod to move the gun in the main player's hands as the game's own hand springs move it
// (PlayerSpring.HandsPosition / HandsRotation), when the first-person skeleton carries the gun.
//
// The game applies those springs to the gun before this mod places it on the view; aimed, the sight is then laid on
// the eye and anything the springs added is undone or fought (a stance's kick into the aim came out as the hands
// reaching past and back). A mod that gives its offset here instead has it applied after the gun is placed, in the
// game's own way (ProceduralWeaponAnimation.ApplyPosition / ApplyComplexRotation): the position in the frame the gun
// hangs from, then the turn (pitch and roll after yaw) about the hands' rotation centre.
//
// Use: while Active, call Set every frame with the offset and add nothing to the game's springs; when Active is
// false (the mod switched off, another camera), add to the springs as usual. Nothing set for two frames: no offset.
//
// Two more things a stance mod may ask for, each every frame it wants it (not asked for two frames: off):
// - SetHeld(true): from the hip, the gun held as this mod's own stock-at-the-chest stance holds it (where its settings
//   put the stock, the bore along the view, the aim's sway amounts; into it and out of it the same way), without that
//   stance's cant: the asking mod's own pose (Set) is put on top.
// - TakeStances(): that mod decides the stances; this mod's own stock-at-the-chest stance is not used (the aim key
//   works as the game's).
public static class HandsOffset
{
    private static int _alignedFrame = -10;
    private static int _setFrame = -10;
    private static Vector3 _position;
    private static Vector3 _rotation;

    // This mod is placing the main player's gun now.
    public static bool Active => Time.frameCount - _alignedFrame <= 2;

    // position: metres, in the frame the gun hangs from (the parent of Weapon_Root_Anim), as HandsPosition.
    // rotation: degrees (pitch, yaw, roll), as HandsRotation.
    public static void Set(Vector3 position, Vector3 rotation)
    {
        _position = position;
        _rotation = rotation;
        _setFrame = Time.frameCount;
    }

    public static void SetHeld(bool held)
    {
        _held = held;
        _heldFrame = Time.frameCount;
    }

    public static void TakeStances() => _takenFrame = Time.frameCount;

    private static int _heldFrame = -10;
    private static int _takenFrame = -10;
    private static bool _held;

    internal static bool StancesTaken => Time.frameCount - _takenFrame <= 2;
    internal static bool HeldAsked => _held && Time.frameCount - _heldFrame <= 2;

    internal static void Aligned() => _alignedFrame = Time.frameCount;

    internal static bool Pending => Time.frameCount - _setFrame <= 2
        && (_position.sqrMagnitude > 1e-10f || _rotation.sqrMagnitude > 1e-8f);

    // The offset put on the carry (gun point p -> pivot + displacement + turn * (p - pivot)), as the game puts its
    // springs on the gun: the shift in the gun's parent frame, then the turn about RotationCenter.
    internal static void Compose(Player player, Transform weapon, ref Vector3 pivot, ref Vector3 displacement, ref Quaternion turn)
    {
        if (!Pending || weapon.parent == null)
            return;
        PlayerSpring? hands = player.ProceduralWeaponAnimation?.HandsContainer;
        Quaternion parent = turn * weapon.parent.rotation;
        Vector3 shift = parent * _position;
        Vector3 rootPosition = pivot + displacement + turn * (weapon.position - pivot) + shift;
        Quaternion rootRotation = turn * weapon.rotation;
        Vector3 centre = hands != null ? hands.RotationCenter : Vector3.zero;
        Vector3 worldPivot = rootPosition + rootRotation * Vector3.Scale(weapon.lossyScale, centre);
        Quaternion local = Quaternion.Euler(_rotation.x, 0f, _rotation.z) * Quaternion.Euler(0f, _rotation.y, 0f);
        Quaternion delta = parent * local * Quaternion.Inverse(parent);
        displacement = worldPivot + delta * (pivot + displacement + shift - worldPivot) - pivot;
        turn = delta * turn;
    }
}
