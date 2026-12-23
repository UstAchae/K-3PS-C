using System;
using System.Collections.Generic;
using EFT.CameraControl;
using UnityEngine;

namespace EFTNewCamera;

// What the sights came to, said in the log once for each: a red dot's mark, whether the game had it on its list and what it
// needs to be drawn; a magnified sight's picture, whether its camera is on and stands where the gun carries it.
internal static class SightReport
{
    private const int Most = 12, PictureFrames = 60;
    private static readonly HashSet<IntPtr> Marks = new(), Pictures = new();
    private static IntPtr _picture;
    private static int _frames;
    private static float _offMost, _turnMost;

    internal static void Mark(CollimatorSight sight, bool missing)
    {
        if (Marks.Count >= Most || !Marks.Add(sight.Pointer))
            return;
        Renderer? renderer = sight.Renderer;
        float off = renderer != null ? Vector3.Distance(renderer.bounds.center, sight.transform.position) : float.NaN;
        Plugin.Log?.LogInfo($"Red dot {sight.name}: {(missing ? "was NOT on the game's list, put on it" : "on the game's list already")}; renderer {renderer != null}, material {(sight.Material is { } m && m != null ? m.shader.name : "none")}, "
            + $"mesh {sight.Mesh != null}, its bounds {off * 1000f:0} mm from it.");
    }

    internal static void Picture(OpticSight? sight, Camera camera, OpticCameraManagerRs manager)
    {
        if (sight == null || Pictures.Count >= Most || Pictures.Contains(sight.Pointer))
            return;
        if (_picture != sight.Pointer)
        {
            _picture = sight.Pointer;
            _frames = 0;
            _offMost = _turnMost = 0f;
        }
        Transform? pivot = manager._opticUpdater?._cameraPivot;
        if (pivot != null)
        {
            _offMost = Mathf.Max(_offMost, Vector3.Distance(pivot.position, camera.transform.position));
            _turnMost = Mathf.Max(_turnMost, Quaternion.Angle(pivot.rotation, camera.transform.rotation));
        }
        if (++_frames < PictureFrames)
            return;
        Pictures.Add(sight.Pointer);
        RenderTexture? target = manager.RenderTarget;
        Plugin.Log?.LogInfo($"Sight picture {sight.name}: camera on, fov {camera.fieldOfView:0.00}, target {(target != null ? $"{target.width}x{target.height}" : "none")}, screen {manager._isScreenMode}, camera fed to the lens {sight._hasCameraFeed}, lens hidden {sight._isLensHidden}; "
            + $"over {_frames} frames the camera at most {_offMost * 1000f:0.0} mm and {_turnMost:0.00} deg off its place on the gun; at infinity: {OpticInfinity.On}.");
    }
}
