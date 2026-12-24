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
//
// How bright: in the game's own night vision a visible beam is the thicker (80 times its light), an infrared one (once its
// own) the thinner; the user looked, 2026-12-24. Here a visible one is at its own light, so an infrared one at half of that.
//
// A magnified sight's own camera had the game's night-vision switch on still, set by its own copy of the filter: every laser
// in the sight's picture at its night-vision light, before that picture's bloom, a ball that swelled and shrank with each
// frame's sampling. It is off there too, and the infrared ones laid into that picture after its effects (EyepieceSight.cs).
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
        if (_tube == null || _lasersFrame != Time.frameCount || !InfraredLit())
            return false;
        int width = camera.pixelWidth, height = camera.pixelHeight;
        Matrix4x4 view = camera.worldToCameraMatrix, steady = camera.nonJitteredProjectionMatrix;
        BeginBeams(camera, width, height);
        DrawInfrared(_beams!, view, steady, width, height, VisibleBeam * InfraredShare, VisiblePoint * InfraredShare);
        // What a magnified sight's lens covers is not seen past it: its own picture has the laser where that one shows it.
        if (OpticPicture.LensNow is { } lens && lens != null && lens.enabled && lens.gameObject.activeInHierarchy)
        {
            Matrix4x4 jittered = camera.projectionMatrix;
            float near = camera.nearClipPlane, far = camera.farClipPlane;
            _beams!.SetRenderTarget(new RenderTargetIdentifier(_beamsPicture));
            _beams.SetGlobalFloat(SightLightId, 0f);
            _beams.SetGlobalVector(SightFrameId, new Vector4(1f / width, 1f / height, -0.5f * (jittered.m02 - steady.m02), -0.5f * (jittered.m12 - steady.m12)));
            _beams.SetGlobalVector(SightMetresId, new Vector4((far / near - 1f) / far, 1f / far, 0f, 0f));
            _beams.SetViewProjectionMatrices(view, steady);
            _beams.DrawRenderer(lens, _tube, 0, SightLightPass);
        }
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

    // The light of the game's visible red laser, its beam's and its point's (the mean of the colours; its materials, laser.bundle).
    private const float VisibleBeam = 0.165f, VisiblePoint = 2.6f, InfraredShare = 0.5f;
    private static readonly int LaserIkFactorId = Shader.PropertyToID("_IkFactor"), LaserColorId = Shader.PropertyToID("_Color");

    private static bool Infrared(LaserBeam laser, out BeamInfo info, out Material? beam, out Material? point)
    {
        info = null!;
        beam = point = null;
        if (laser == null || !laser.isActiveAndEnabled || laser._beamInfo is not { } found)
            return false;
        info = found;
        beam = found.BeamMaterial;
        point = found.PointMaterial;
        Material? any = beam != null ? beam : point;
        if (any == null)
            return false;
        bool infrared = any.HasProperty(LaserFactorId) && any.GetFloat(LaserFactorId) <= 0f;
        NoteLaser(laser, any, infrared);
        return infrared;
    }

    private static bool InfraredLit()
    {
        foreach (LaserBeam laser in _lasersNow)
            if (Infrared(laser, out _, out _, out _))
                return true;
        return false;
    }

    // What of a material's own night-vision light gives `light` (never more than it has).
    private static float ShareFor(Material material, float light)
    {
        Color c = material.GetColor(LaserColorId);
        float own = material.GetFloat(LaserIkFactorId) * (c.r + c.g + c.b) / 3f;
        return own > light ? light / own : 1f;
    }

    // The infrared lasers, each beam and point no brighter than given, into the picture `buffer` has set.
    private static void DrawInfrared(CommandBuffer buffer, Matrix4x4 view, Matrix4x4 steady, int width, int height, float beamLight, float pointLight)
    {
        foreach (LaserBeam laser in _lasersNow)
        {
            if (!Infrared(laser, out BeamInfo info, out Material? beam, out Material? point))
                continue;
            Mesh? spot = laser._laserBeamEffect?.PointMesh, line = info.BeamMesh;
            bool drawBeam = beam != null && line != null, drawPoint = point != null && info.DrawPoint && spot != null;
            // (The intensity is copied into the buffer as each draw is recorded.)
            float own = info.Intensity, each = own / BeamOffsets.Length;
            float ofBeam = drawBeam ? each * ShareFor(beam!, beamLight) : 0f, ofPoint = drawPoint ? each * ShareFor(point!, pointLight) : 0f;
            foreach (Vector2 offset in BeamOffsets)
            {
                Matrix4x4 projection = steady;
                projection.m02 += 2f * offset.x / width;
                projection.m12 += 2f * offset.y / height;
                buffer.SetViewProjectionMatrices(view, projection);
                if (drawBeam)
                {
                    info.Intensity = ofBeam;
                    buffer.DrawMesh(line, info.BeamTransform, beam, 0, 0, info.BeamBlock);
                }
                if (drawPoint)
                {
                    info.Intensity = ofPoint;
                    buffer.DrawMesh(spot, info.PointTransform, point, 0, 0, info.PointBlock);
                }
            }
            info.Intensity = own;
        }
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
