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
// How they look (NvgLaser.shader): of a width in pixels, not in the world. By the game's own beam, some millimetres wide, a
// laser was a solid line with the gun at the eye and a broken hair with it at the hip, the infrared one and the visible one
// alike (the user's four pictures, 2026-12-24 13:46). In the game's own night vision a visible beam is the thicker, an
// infrared one the thinner (the user looked, 2026-12-24): so here. A visible one is drawn over what the frame has of it.
//
// A magnified sight's own camera had the game's night-vision switch on still, set by its own copy of the filter: every laser
// in the sight's picture at its night-vision light, before that picture's bloom, a ball that swelled and shrank with each
// frame's sampling. It is off there too, and the infrared ones laid into that picture after its effects (EyepieceSight.cs).
internal static partial class NightVisionEyepieces
{
    private const int BeamsAddPass = 12;    // NvgTube.shader
    private static readonly int LaserFactorId = Shader.PropertyToID("_Factor"), BeamsId = Shader.PropertyToID("_IrBeams"), WithBeamsId = Shader.PropertyToID("_JustachaeNvgWithBeams");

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
        if (_tube == null)
            return false;
        bool lasers = _lasersFrame == Time.frameCount && LasersLit(), lights = IrLightsFor(camera);
        if (!lasers && !lights)
            return false;
        int width = camera.pixelWidth, height = camera.pixelHeight;
        Matrix4x4 view = camera.worldToCameraMatrix, steady = camera.nonJitteredProjectionMatrix;
        BeginBeams(camera, width, height);
        if (lasers)
            DrawLasers(_beams!, camera, view, steady, width, height, InFrame, height / 1440f);
        if (lights)
            FillIrLights(camera, width, height);
        // What a magnified sight's lens covers is not seen past it: its own picture has the laser where that one shows it.
        if (OpticPicture.LensNow is { } lens && lens != null && lens.enabled && lens.gameObject.activeInHierarchy)
        {
            Matrix4x4 jittered = camera.projectionMatrix;
            float near = camera.nearClipPlane, far = camera.farClipPlane;
            _beams!.SetGlobalFloat(SightLightId, 0f);
            _beams.SetGlobalVector(SightFrameId, new Vector4(1f / width, 1f / height, -0.5f * (jittered.m02 - steady.m02), -0.5f * (jittered.m12 - steady.m12)));
            _beams.SetGlobalVector(SightMetresId, new Vector4((far / near - 1f) / far, 1f / far, 0f, 0f));
            _beams.SetViewProjectionMatrices(view, steady);
            _beams.SetRenderTarget(new RenderTargetIdentifier(_beamsPicture));
            _beams.DrawRenderer(lens, _tube, 0, SightLightPass);
            if (lights)
            {
                _beams.SetRenderTarget(IrLayerNow);
                _beams.DrawRenderer(lens, _tube, 0, SightLightPass);
            }
        }
        _beams!.SetViewProjectionMatrices(view, camera.projectionMatrix);
        _beams.SetRenderTarget(new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
        RenderTargetIdentifier with = new(WithBeamsId);
        buffer.GetTemporaryRT(WithBeamsId, size, FilterMode.Bilinear);
        buffer.SetGlobalTexture(BeamsId, new RenderTargetIdentifier(_beamsPicture));
        buffer.SetGlobalTexture(IrLitId, lights ? SteadyIr(buffer, camera) : new RenderTargetIdentifier(Texture2D.blackTexture));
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
        _beamsFilled = true;
    }

    // How a laser is drawn: its light at the middle, and its half width (where e^-2 of that is left) in pixels.
    private readonly struct LaserLook
    {
        internal readonly float Beam, BeamHalf, Point, PointHalf;

        internal LaserLook(float beam, float beamHalf, float point, float pointHalf)
        {
            Beam = beam;
            BeamHalf = beamHalf;
            Point = point;
            PointHalf = pointHalf;
        }
    }

    // In the frame, in pixels of a picture 1440 high; and in a magnified sight's, in its own. (The sight's picture goes through
    // the game's own effects yet, which make some 16 times as much of a laser there: worked out from how far out the game's
    // point, a disc with a wide soft skirt, was white in the user's picture, 2026-12-24 13:51. That skirt was the ball.)
    private static readonly (LaserLook Infrared, LaserLook Visible) InFrame = (new(0.28f, 2.5f, 0.6f, 4f), new(0.4f, 3.9f, 0.9f, 5f));
    private static readonly (LaserLook Infrared, LaserLook Visible) InSight = (new(0.045f, 3.5f, 0.15f, 8f), new(0.06f, 5.5f, 0.2f, 10f));
    private const float BeamHalfWorld = 0.001f, PointHalfWorld = 0.003f, PointSpread = 0.0003f;   // m, and m for each m gone

    private static readonly int LaserFromId = Shader.PropertyToID("_LaserFrom"), LaserToId = Shader.PropertyToID("_LaserTo"), LaserShapeId = Shader.PropertyToID("_LaserShape");
    private static readonly int LaserFrameId = Shader.PropertyToID("_LaserFrame"), LaserEyeId = Shader.PropertyToID("_LaserEye"), IrLitId = Shader.PropertyToID("_IrLit");
    private static Material? _laser;
    private static MaterialPropertyBlock? _laserBlock;

    private static bool Laser(LaserBeam laser, out BeamInfo info, out bool infrared)
    {
        info = null!;
        infrared = false;
        if (laser == null || !laser.isActiveAndEnabled || laser._beamInfo is not { } found)
            return false;
        info = found;
        Material? any = found.BeamMaterial;
        if (any == null)
            any = found.PointMaterial;
        if (any == null)
            return false;
        infrared = any.HasProperty(LaserFactorId) && any.GetFloat(LaserFactorId) <= 0f;
        NoteLaser(laser, any, infrared);
        return true;
    }

    private static bool LasersLit()
    {
        if (_laser == null)
            return false;
        foreach (LaserBeam laser in _lasersNow)
            if (Laser(laser, out _, out _))
                return true;
        return false;
    }

    // Every laser of this frame, into the picture `buffer` has set; `scale` the picture's pixels to those the looks are in.
    private static void DrawLasers(CommandBuffer buffer, Camera camera, Matrix4x4 view, Matrix4x4 steady, int width, int height, (LaserLook Infrared, LaserLook Visible) looks, float scale)
    {
        MaterialPropertyBlock block = _laserBlock ??= new MaterialPropertyBlock();
        Vector3 eye = camera.transform.position;
        buffer.SetViewProjectionMatrices(view, steady);
        block.SetVector(LaserFrameId, new Vector4(width, height, steady.m11, 0f));
        block.SetVector(LaserEyeId, new Vector4(eye.x, eye.y, eye.z, 0f));
        foreach (LaserBeam laser in _lasersNow)
        {
            if (!Laser(laser, out BeamInfo info, out bool infrared))
                continue;
            LaserLook look = infrared ? looks.Infrared : looks.Visible;
            Matrix4x4 at = info.BeamTransform;
            Vector3 from = at.GetColumn(3), ahead = at.GetColumn(2);
            float length = info.Distance, half = look.BeamHalf * scale;
            Vector3 to = from + ahead.normalized * length;
            block.SetVector(LaserFromId, new Vector4(from.x, from.y, from.z, 0f));
            // (The values are copied into the buffer as each draw is recorded.)
            if (info.BeamMaterial != null)
            {
                block.SetVector(LaserToId, new Vector4(to.x, to.y, to.z, look.Beam));
                block.SetVector(LaserShapeId, new Vector4(BeamHalfWorld, half, half * 1.6f, 0f));
                buffer.DrawProcedural(Matrix4x4.identity, _laser, 0, MeshTopology.Triangles, 6, 1, block);
            }
            if (info.DrawPoint)
            {
                Vector3 spot = info.PointTransform.GetColumn(3);
                half = look.PointHalf * scale;
                block.SetVector(LaserToId, new Vector4(spot.x, spot.y, spot.z, look.Point));
                block.SetVector(LaserShapeId, new Vector4(PointHalfWorld + PointSpread * length, half, half * 2f, 0f));
                buffer.DrawProcedural(Matrix4x4.identity, _laser, 1, MeshTopology.Triangles, 6, 1, block);
            }
        }
    }

    // The game's own point of a visible laser, left out of a magnified sight's picture while the goggles look through it: ours is
    // there. Its skirt was as wide as the infrared one's, and many times as bright.
    private static readonly List<BeamInfo> _sightPoints = new();

    private static void HideSightPoints()
    {
        ShowSightPoints();
        foreach (LaserBeam laser in _lasersNow)
        {
            if (!Laser(laser, out BeamInfo info, out bool infrared) || infrared || !info.DrawPoint)
                continue;
            info.DrawPoint = false;
            _sightPoints.Add(info);
        }
    }

    private static void ShowSightPoints()
    {
        foreach (BeamInfo info in _sightPoints)
            info.DrawPoint = true;
        _sightPoints.Clear();
    }

    // Said once of each kind of laser: how it is drawn.
    private static IntPtr _laserNoted;

    private static void NoteLaser(LaserBeam laser, Material material, bool infrared)
    {
        if (material.Pointer == _laserNoted)
            return;
        _laserNoted = material.Pointer;
        Il2.Once($"Eyepieces: laser {laser.name} ({material.name}): {(infrared ? "infrared, drawn for the tubes alone" : "visible, in the frame at its own light, and drawn for the tubes over that")}.");
    }
}
