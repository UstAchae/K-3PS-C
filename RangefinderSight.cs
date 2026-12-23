using EFT;
using EFT.CameraControl;
using UnityEngine;

namespace EFTNewCamera;

// The handheld rangefinder aimed like a gun's scope: its aim point is the lens itself, at the eye relief the item's own
// data gives, on the axis of its optic. The game's aim_camera bone is not on the device: the first-person camera only
// meets the eyepiece through the aim animation, and our camera does not go to that bone but brings the bone to itself.
// (Its reading, drawn by the optic camera, comes with the sights' pictures.)
internal static class RangefinderSight
{
    // A little further off the eye than the item's own relief.
    private const float ExtraRelief = 0.015f;

    private static Player.AbstractHandsController? _hands;
    private static PortableRangeFinderController? _controller;

    internal static bool TryGet(Player player, out Transform lens, out Transform device, out float relief)
    {
        lens = null!;
        device = null!;
        relief = 0f;
        Player.AbstractHandsController? hands = player.HandsController;
        if (hands == null)
            return false;
        if (!Il2.Same(_hands, hands))
        {
            _hands = hands;
            _controller = hands.TryCast<PortableRangeFinderController>();
        }
        OpticSight? optic = _controller?._opticSight;
        if (optic == null || optic.LensRenderer == null)
            return false;
        lens = optic.LensRenderer.transform;
        device = optic.transform;
        relief = optic.DistanceToCamera + ExtraRelief;
        return true;
    }

    // The device's forward: its optic camera looks along the item's -Y, with +X to its right.
    internal static Vector3 Forward(Transform device)
    {
        return -device.up;
    }

    // The turn, with the device's roll taken out, so that it lies level in the view whatever the hold pose has it at.
    internal static Quaternion Level(Quaternion turn, Transform device, Quaternion view)
    {
        Vector3 axis = view * Vector3.forward;
        Vector3 right = Vector3.ProjectOnPlane(turn * device.right, axis);
        if (right.sqrMagnitude < 0.000001f)
            return turn;
        return Quaternion.AngleAxis(Vector3.SignedAngle(right, view * Vector3.right, axis), axis) * turn;
    }
}
