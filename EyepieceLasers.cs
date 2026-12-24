using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using BeamInfo = RenderStackStructure.LaserBeamStructure.BeamInfo;

namespace EFTNewCamera;

// The lasers with the goggles on (as in NightVisionIr.cs of 2.x). The game draws every laser by its _Factor, or with
// _NightVisionOn by its _IkFactor: 80 times a visible one's own light, and all an infrared one has (its _Factor is 0). That
// look is made for the game's order: its filter first, which clamps what it gives at 1, the bloom after. The eyepieces are
// laid after the bloom, so up to 3.0.0-dev.22 the bloom spread a point of 60 and the tube amplified all of its halo: a white
// ball and a beam as thick as an arm (the user's video, Factory, 2026-12-24 07:32).
// So the frame is drawn with _NightVisionOn at 0 throughout: a visible laser is in it at its own light, which the tube
// amplifies as all the rest, an infrared one is not in it at all, nor seen by the bare eye. The infrared ones are drawn into
// a picture of their own, against the frame's depth, and added to the light the tubes are given.
internal static partial class NightVisionEyepieces
{
    private const int BeamsAddPass = 12;    // NvgTube.shader
    private static readonly int LaserFactorId = Shader.PropertyToID("_Factor"), BeamsId = Shader.PropertyToID("_IrBeams"), WithBeamsId = Shader.PropertyToID("_JustachaeNvgWithBeams");
    // Within a pixel about its middle: a thin beam, drawn once more smooth than the frame's own grid has it.
    private static readonly Vector2[] BeamOffsets =
    {
        new(-0.4375f, -0.1875f), new(-0.1875f, 0.4375f), new(0.1875f, -0.4375f), new(0.4375f, 0.1875f),
        new(-0.3125f, 0.0625f), new(0.0625f, 0.3125f), new(-0.0625f, -0.3125f), new(0.3125f, -0.0625f),
    };

    private static readonly List<LaserBeam> _lasersNow = new();
    private static int _lasersFrame = -1;
    private static CommandBuffer? _beams;
    private static Camera? _beamsOn;
    private static RenderTexture? _beamsPicture;
    private static bool _beamsFilled;

    // Every laser lit this frame, the player's own or another's (from its LateUpdate).
    internal static void LaserLit(LaserBeam laser)
    {
        if (_lasersFrame != Time.frameCount)
        {
            _lasersFrame = Time.frameCount;
            _lasersNow.Clear();
        }
        _lasersNow.Add(laser);
    }

    private static void ClearBeams()
    {
        if (!_beamsFilled)
            return;
        _beamsFilled = false;
        _beams!.Clear();
    }

    private static void ReleaseBeams()
    {
        if (_beamsOn != null && _beams != null)
            _beamsOn.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _beams);
        _beamsOn = null;
        ClearBeams();
        _lasersNow.Clear();
        Drop(ref _beamsPicture);
    }

    // The infrared lasers added to the light that reaches the tubes, in WithBeamsId (to be let go of by the caller); false
    // when there are none.
    private static bool WithBeams(CommandBuffer buffer, ref RenderTargetIdentifier light, RenderTextureDescriptor size, Camera camera)
    {
        ClearBeams();
        if (_tube == null || _lasersFrame != Time.frameCount)
            return false;
        int width = camera.pixelWidth, height = camera.pixelHeight;
        Matrix4x4 view = camera.worldToCameraMatrix, steady = camera.nonJitteredProjectionMatrix;
        foreach (LaserBeam laser in _lasersNow)
        {
            if (laser == null || !laser.isActiveAndEnabled || laser._beamInfo is not { } info)
                continue;
            Material? beam = info.BeamMaterial, point = info.PointMaterial;
            Material? any = beam != null ? beam : point;
            if (any == null)
                continue;
            bool infrared = any.HasProperty(LaserFactorId) && any.GetFloat(LaserFactorId) <= 0f;
            NoteLaser(laser, any, infrared);
            if (!infrared)
                continue;
            if (!_beamsFilled)
                BeginBeams(camera, width, height);
            Mesh? spot = laser._laserBeamEffect?.PointMesh;
            float own = info.Intensity;
            info.Intensity = own / BeamOffsets.Length;     // (copied into the buffer as each draw is recorded)
            foreach (Vector2 offset in BeamOffsets)
            {
                Matrix4x4 projection = steady;
                projection.m02 += 2f * offset.x / width;
                projection.m12 += 2f * offset.y / height;
                _beams!.SetViewProjectionMatrices(view, projection);
                if (beam != null && info.BeamMesh != null)
                    _beams.DrawMesh(info.BeamMesh, info.BeamTransform, beam, 0, 0, info.BeamBlock);
                if (point != null && info.DrawPoint && spot != null)
                    _beams.DrawMesh(spot, info.PointTransform, point, 0, 0, info.PointBlock);
            }
            info.Intensity = own;
        }
        if (!_beamsFilled)
            return false;
        _beams!.SetGlobalFloat(NightVisionOnId, 0f);
        _beams.SetViewProjectionMatrices(view, camera.projectionMatrix);
        _beams.SetRenderTarget(new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
        RenderTargetIdentifier with = new(WithBeamsId);
        buffer.GetTemporaryRT(WithBeamsId, size, FilterMode.Bilinear);
        buffer.SetGlobalTexture(BeamsId, new RenderTargetIdentifier(_beamsPicture));
        buffer.Blit(light, with, _tube, BeamsAddPass);
        light = with;
        return true;
    }

    private static void BeginBeams(Camera camera, int width, int height)
    {
        _beams ??= new CommandBuffer { name = "Justachae NVG infrared lasers" };
        if (_beamsOn == null || !Il2.Same(_beamsOn, camera))
        {
            if (_beamsOn != null)
                _beamsOn.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _beams);
            camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _beams);
            _beamsOn = camera;
        }
        if (_beamsPicture == null || _beamsPicture.width != width || _beamsPicture.height != height)
        {
            Drop(ref _beamsPicture);
            _beamsPicture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf) { name = "Justachae NVG infrared lasers", filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            _beamsPicture.Create();
        }
        _beams.SetRenderTarget(new RenderTargetIdentifier(_beamsPicture), new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
        _beams.ClearRenderTarget(false, true, Color.clear);
        _beams.SetGlobalFloat(NightVisionOnId, 1f);
        _beamsFilled = true;
    }

    // Said once of each kind of laser: how it is drawn.
    private static IntPtr _laserNoted;

    private static void NoteLaser(LaserBeam laser, Material material, bool infrared)
    {
        if (material.Pointer == _laserNoted)
            return;
        _laserNoted = material.Pointer;
        Il2.Once($"Eyepieces: laser {laser.name} ({material.name}): {(infrared ? "infrared, drawn for the tubes alone" : "visible, in the frame at its own light")}.");
    }
}
