using GPUInstancer;
using UnityEngine;

namespace EFTNewCamera;

// (GrassCamera.cs for the SPT 5.0.0 line.) GPU Instancer chooses the grass to draw, and records what its motion is worked
// out from, in its Update, by the camera as it stands then: with the fisheye that is the game's narrow field against the
// wide one drawn, and grass at the edges came and went as the view turned. For that Update the camera is what was last
// drawn with. Without the fisheye it is left as it is.
internal static class GrassView
{
    internal struct Kept
    {
        internal Camera? Camera;
        internal float Field;
        internal Vector3 Position;
        internal Quaternion Rotation;
    }

    internal static void Prefix(GPUInstancerManager __instance, out Kept __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.Grass] = true;
        __state = default;
        float field = Fisheye.LastField;
        if (field <= 0f || __instance.IsOptic || !NewCameraSwitch.LastPose(out Vector3 position, out Quaternion rotation))
            return;
        Camera? camera = __instance.Camera;
        if (camera == null || !Il2.Same(camera, NewCameraSwitch.GameCamera))
            return;
        Transform moved = camera.transform;
        __state = new Kept { Camera = camera, Field = camera.fieldOfView, Position = moved.position, Rotation = moved.rotation };
        camera.fieldOfView = field;
        moved.SetPositionAndRotation(position, rotation);
        Il2.Once("Fisheye: the grass is chosen by the field drawn.");
    }

    internal static void Postfix(Kept __state)
    {
        if (__state.Camera is not { } camera || camera == null)
            return;
        camera.fieldOfView = __state.Field;
        camera.transform.SetPositionAndRotation(__state.Position, __state.Rotation);
    }
}
