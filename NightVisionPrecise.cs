using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// Far out in a map a place in the world is kept only to a few tens of micrometres, each point rounded to that on its own: the
// lenses are placed from the camera by where they truly stand from it (from the head down the bones by their small local
// offsets, less where the camera was put from the head), never by the difference of two rounded places in the world.
internal static partial class NightVisionEyepieces
{
    private static readonly Dictionary<Transform, Matrix4x4> _rootsFromCamera = new Dictionary<Transform, Matrix4x4>();
    private static bool _precise;
    // The camera close to the goggle but not at the player's eyes (another mod's free camera, to look at it from outside):
    // the goggle is still taken out of the scene and drawn back round its lenses, as for the eyes, but as that camera itself
    // sees it, nothing brought together for two eyes. (Left in the scene, it stood in its own eyepieces' picture; the
    // user's, 2026-12-21, for showing the mod.)
    private static bool _awayView, _awayNoted;

    // The device as it stands from the camera this frame; false where the camera's place from the
    // head is not known. Away from the player's eyes, by the places in the world (FromCamera).
    private static bool PrepareRelative(Camera camera)
    {
        _precise = false;
        _awayView = false;
        _rootsFromCamera.Clear();
        Transform? head = NewCameraSwitch.PoseHead;
        if (head == null || _body == null)
            return false;
        if (!NewCameraSwitch.AtEyes(camera))
        {
            _awayView = !_device.Thermal || _seenFromOutside;
            if (_awayView && !_awayNoted)
            {
                _awayNoted = true;
                NewCameraPlugin.Log?.LogInfo($"NVG eyepieces: {_device.Node} looked at from outside ({(_body.position - camera.transform.position).magnitude * 100f:F0} cm off): left out of its own eyepieces' picture.");
            }
            return _awayView;
        }
        Transform root = DeviceSlot();
        Vector3? fromHead = FromHead(head, root);
        if (fromHead == null)
            return false;
        _rootsFromCamera[root] = Matrix4x4.TRS(fromHead.Value - NewCameraSwitch.PoseFromHead, root.rotation, root.lossyScale);
        _precise = true;
        return true;
    }

    // Where a transform under the device stands from the camera (turned with the world); for one elsewhere, from its place in the
    // world (as coarse as that is).
    private static Matrix4x4 FromCamera(Transform t, Vector3 cameraPlace)
    {
        foreach (KeyValuePair<Transform, Matrix4x4> root in _rootsFromCamera)
        {
            if (t.IsChildOf(root.Key))
                return root.Value * Chain(root.Key, t);
        }
        return Matrix4x4.Translate(-cameraPlace) * t.localToWorldMatrix;
    }
}
