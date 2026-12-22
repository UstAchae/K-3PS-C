using GPUInstancer;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// The grass flickered under the mouse while this mod has the camera, and no resolution helped. GPU Instancer culls the
// grass, records the matrices for its motion vectors and submits it in its Update, from the camera as it stands then: but
// this mod widens the field in LateUpdate and places the camera at pre-cull (a field of 50 degrees against the 92 drawn).
// For that Update the camera is what this mod last drew with: the field as it is, and the place and turn a frame old.
internal static class GrassCamera
{
    private struct Kept
    {
        internal Camera? Camera;
        internal float Field;
        internal Vector3 Position;
        internal Quaternion Rotation;
    }

    internal static void Install()
    {
        new Harmony(NewCameraPlugin.PluginGuid + ".grasscamera").Patch(
            AccessTools.Method(typeof(GPUInstancerManager), nameof(GPUInstancerManager.Update)),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(GrassCamera), nameof(Prefix))),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(GrassCamera), nameof(Postfix))));
    }

    private static void Prefix(GPUInstancerManager __instance, out Kept __state)
    {
        __state = default;
        if (!NewCameraSwitch.Enabled || __instance.IsOptic)
            return;
        ProbeBefore(__instance);
        // The camera as it was last rendered from: after everything that places it before the frame (this mod at
        // pre-cull; the free camera after it, F7; the T-7's turn and narrowed field). Placed by this mod's pose alone,
        // the grass was culled from the player's eyes while the free camera drew from elsewhere: a part of the field
        // without grass that grew as the view was turned up (the user's video, 2026-12-22 17:13).
        if (Time.frameCount - _renderFrame > 2)
        {
            _probeNoPose++;
            return;
        }
        Camera? camera = __instance.Camera;
        if (camera == null)
            return;
        Transform moved = camera.transform;
        __state = new Kept { Camera = camera, Field = camera.fieldOfView, Position = moved.position, Rotation = moved.rotation };
        camera.fieldOfView = _renderField;
        moved.SetPositionAndRotation(_renderPos, _renderRot);
        ProbeUsed(camera, __state);
    }

    private static void Postfix(GPUInstancerManager __instance, Kept __state)
    {
        if (NewCameraSwitch.Enabled && !__instance.IsOptic)
            ProbeAfter(__instance);
        if (__state.Camera == null)
            return;
        __state.Camera.fieldOfView = __state.Field;
        __state.Camera.transform.SetPositionAndRotation(__state.Position, __state.Rotation);
    }

    // Probe (2.1.0, the user's Woods tower 2026-12-22: one patch of grass gone with this mod on, back with it off):
    // what the grass is culled and its cells chosen from, against the camera as last drawn; and its cells coming and
    // going. One line every 5 s; no allocation per frame.
    private static readonly AccessTools.FieldRef<GPUInstancerManager, GPUInstancerSpatialPartitioningData<GPUInstancerCell>> SpData =
        AccessTools.FieldRefAccess<GPUInstancerManager, GPUInstancerSpatialPartitioningData<GPUInstancerCell>>("spData");
    private static Vector3 _drawnPos; private static Quaternion _drawnRot; private static float _drawnField; private static Matrix4x4 _drawnProj; private static int _drawnFrame = -10;
    private static int _probeNoPose, _probeUpdates, _probeFlips, _probeActive, _activeBefore, _hashBefore, _managersThisFrame, _managersMax, _lastUpdateFrame;
    private static float _probeAngle, _probeMove, _probeField, _probeProj, _probeRealAngle, _probeRealMove, _probeAt;
    private static bool _probeOnce;
    private static Vector3 _probeEuler; private static float _probeUp, _probeUpAngle, _probeOffset, _lastFrustumOffset;

    private static Vector3 _renderPos; private static Quaternion _renderRot = Quaternion.identity; private static float _renderField; private static int _renderFrame = -10;
    private static float _probeMovedAfter;

    // At the main camera's pre-render, when nothing moves it any more for this frame.
    internal static void Rendered(Camera camera)
    {
        if (!NewCameraSwitch.Enabled || !camera.CompareTag("MainCamera"))
            return;
        Transform t = camera.transform;
        _renderPos = t.position; _renderRot = t.rotation; _renderField = camera.fieldOfView; _renderFrame = Time.frameCount;
        if (_drawnFrame == Time.frameCount)
            _probeMovedAfter = Mathf.Max(_probeMovedAfter, Quaternion.Angle(_drawnRot, _renderRot) + Vector3.Distance(_drawnPos, _renderPos) * 100f);
    }

    internal static void Drawn(Camera camera)
    {
        Transform t = camera.transform;
        _drawnPos = t.position; _drawnRot = t.rotation; _drawnField = camera.fieldOfView; _drawnProj = camera.projectionMatrix; _drawnFrame = Time.frameCount;
    }

    private static int Hash(GPUInstancerManager m, out int count)
    {
        count = 0;
        var sp = SpData(m);
        if (sp == null || sp.activeCellList == null)
            return 0;
        int h = 0;
        for (int i = 0; i < sp.activeCellList.Count; i++)
        {
            var c = sp.activeCellList[i];
            if (c != null) { h += c.CalculateHash() * (i + 1); count++; }
        }
        return h;
    }

    private static void ProbeBefore(GPUInstancerManager m)
    {
        if (_lastUpdateFrame != Time.frameCount) { _lastUpdateFrame = Time.frameCount; _managersThisFrame = 0; }
        _managersThisFrame++;
        if (_managersThisFrame > _managersMax) _managersMax = _managersThisFrame;
        _hashBefore = Hash(m, out _activeBefore);
    }

    private static void ProbeUsed(Camera camera, Kept real)
    {
        _probeUpdates++;
        Transform t = camera.transform;
        _probeRealAngle = Mathf.Max(_probeRealAngle, Quaternion.Angle(real.Rotation, t.rotation));
        _probeRealMove = Mathf.Max(_probeRealMove, Vector3.Distance(real.Position, t.position));
        if (Time.frameCount - _drawnFrame > 2)
            return;
        float angle = Quaternion.Angle(_drawnRot, t.rotation);
        if (angle > _probeAngle)
        {
            _probeAngle = angle;
            Vector3 e = (Quaternion.Inverse(_drawnRot) * t.rotation).eulerAngles;
            _probeEuler = new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.z));
        }
        float pitch = -Mathf.DeltaAngle(0f, _drawnRot.eulerAngles.x);
        if (pitch > _probeUp) { _probeUp = pitch; _probeUpAngle = angle; }
        _probeOffset = Mathf.Max(_probeOffset, Mathf.Abs(_lastFrustumOffset));
        _probeMove = Mathf.Max(_probeMove, Vector3.Distance(_drawnPos, t.position));
        _probeField = Mathf.Max(_probeField, Mathf.Abs(_drawnField - camera.fieldOfView));
        Matrix4x4 p = camera.projectionMatrix;
        float d = Mathf.Max(Mathf.Abs(p.m00 - _drawnProj.m00), Mathf.Abs(p.m11 - _drawnProj.m11), Mathf.Abs(p.m02 - _drawnProj.m02), Mathf.Abs(p.m12 - _drawnProj.m12));
        _probeProj = Mathf.Max(_probeProj, d);
    }

    private static void ProbeAfter(GPUInstancerManager m)
    {
        _lastFrustumOffset = m.cameraData != null ? m.cameraData.LastAngularFrustumOffset : 0f;
        int h = Hash(m, out int count);
        if (h != _hashBefore || count != _activeBefore)
            _probeFlips++;
        _probeActive = count;
        if (Time.time - _probeAt < 5f && _probeOnce)
            return;
        _probeOnce = true;
        _probeAt = Time.time;
        Camera? c = m.Camera;
        NewCameraPlugin.Log?.LogInfo("Grass probe (5 s): " + _probeUpdates + " culls from the pose rendered, " + _probeNoPose + " without (the camera as the game left it); the camera moved after this mod placed it by up to " + _probeMovedAfter.ToString("F2") + " (deg + cm, the free camera); "
            + "against the camera as last drawn: turned up to " + _probeAngle.ToString("F2") + " deg, moved " + _probeMove.ToString("F3") + " m, field off by " + _probeField.ToString("F2")
            + " (pitch/yaw/roll " + _probeEuler.ToString("F2") + "), the most looked up " + _probeUp.ToString("F1") + " deg, off by " + _probeUpAngle.ToString("F2")
            + " then; frustum widening for turning up to " + _probeOffset.ToString("F3") + ", projection off by " + _probeProj.ToString("F4") + "; the camera as the game left it was " + _probeRealAngle.ToString("F2") + " deg / " + _probeRealMove.ToString("F3") + " m away; "
            + "grass cells: " + _probeActive + " active, the set changed " + _probeFlips + " time(s); managers a frame " + _managersMax
            + (c != null ? "; at " + c.transform.position.ToString("F1") : ""));
        _probeNoPose = _probeUpdates = _probeFlips = _managersMax = 0;
        _probeAngle = _probeMove = _probeField = _probeProj = _probeRealAngle = _probeRealMove = _probeUp = _probeUpAngle = _probeOffset = 0f;
        _probeUp = -90f;
        _probeMovedAfter = 0f;
    }
}
