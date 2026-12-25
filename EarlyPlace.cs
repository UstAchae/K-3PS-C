using RenderStackStructure.Core;
using UnityEngine;

namespace EFTNewCamera;

// The camera near its place for the frame before anything chooses what to draw. This mod places it for good in
// Camera.onPreCull; until then the camera stood where the game's first-person state had put it, which knows nothing of
// the free look (middle button): what is out of that view was left out of the picture, the roof with the head thrown back,
// the floor and walls to the side, and the goggles just over the eyes (the user's, 2026-12-24). So it is put, at the end of
// the frame's updates (RenderStack.LateUpdate, called once a frame before the game's own culling), where the last frame's
// drawn view was from the head, on the head as it is now. The place for good is still worked out and set after.
internal static class EarlyPlace
{
    private static Vector3 _headPosition, _fromHead;
    private static Quaternion _headRotation, _turnFromHead;
    private static int _headFrame = -1, _drawnFrame = -1;

    internal static void Prefix()
    {
        GamePatches.Ran[(int)GamePatches.Id.EarlyPlace] = true;
        Fisheye.Widen();
        if (_headFrame == Time.frameCount || !NewCameraSwitch.Applied || NewCameraSwitch.GameCamera is not { } camera || camera == null
            || NewCameraSwitch.MainPlayer?.PlayerBones?.Head?.Original is not { } head || head == null)
            return;
        _headFrame = Time.frameCount;
        _headPosition = head.position;
        _headRotation = head.rotation;
        if (_drawnFrame == Time.frameCount - 1)
            camera.transform.SetPositionAndRotation(_headPosition + _headRotation * _fromHead, _headRotation * _turnFromHead);
    }

    // The view as it is drawn this frame.
    internal static void Drawn(Vector3 position, Quaternion rotation)
    {
        if (_headFrame != Time.frameCount)
            return;
        Quaternion back = Quaternion.Inverse(_headRotation);
        _fromHead = back * (position - _headPosition);
        _turnFromHead = back * rotation;
        _drawnFrame = Time.frameCount;
    }
}
