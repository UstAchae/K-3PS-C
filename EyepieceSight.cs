using System;
using System.Collections.Generic;
using EFT;
using EFT.CameraControl;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// A magnified sight's own picture as the goggles see it through the sight: the game's night-vision switch off in it, as in
// the frame (EyepieceLasers.cs); the infrared lasers, and the discs of tritium vials (EyepieceTritium.cs), laid into it after
// its own effects, so that its bloom spreads neither. The light it loses in the sight's exit pupil comes after, over the lens.
// (From NightVisionScopeTritium.cs and NightVisionIr.cs of 2.x, for the SPT 5.0.0 line.)
//
// The vials: the sight is focused far off, so its own objective spreads each into a disc, as wide in the sight's field as the
// objective over the vial's distance. The gun's own are behind the sight.
internal static partial class NightVisionEyepieces
{
    private static readonly int SightWithId = Shader.PropertyToID("_JustachaeSightWith"), SightBeamsId = Shader.PropertyToID("_JustachaeSightBeams");

    private static CommandBuffer? _sightLay;
    private static Camera? _sightOn;
    private static bool _sightFilled;
    private static Material? _sightTube;
    private static readonly List<VialSeen> _sightVials = new();
    private static readonly Il2CppStructArray<Vector4> _sightShape = new(MaxVials), _sightTint = new(MaxVials);

    // The sight's own copy of the game's filter, whose set-up turns the shaders' night-vision switch on for its camera.
    private static RenderStackStructure.ImageEffects.NightVisionStructure.NightVision? _sightPlain;

    private static RenderStackStructure.ImageEffects.NightVisionStructure.NightVision? SightEffect => CameraManager.Exist
        ? CameraManager.Instance?.OpticCameraManager?.TryCast<OpticCameraManagerRs>()?._nightVisionController?._nightVisionEffect : null;

    // A sight whose eyepiece shows a screen of its own (its own night vision or thermal), not the light its objective takes in.
    private static bool SightHasScreen => SightEffect is { IsEnabled: true }
        || CameraManager.Exist && CameraManager.Instance?.OpticCameraManager?.TryCast<OpticCameraManagerRs>()?._thermalVisionController is { On: true };

    private static void KeepSightPlain(bool hold)
    {
        var effect = hold ? SightEffect : null;
        // (A sight with night vision of its own keeps it.)
        if (effect is { IsEnabled: true })
            effect = null;
        if (_sightPlain != null && !Il2.Same(_sightPlain, effect))
        {
            if (_sightPlain._setupCommandBuffer != null)
                _sightPlain.RebuildSetupCommandBuffer();
            _sightPlain = null;
        }
        if (effect?._setupCommandBuffer is not { } setup)
            return;
        // (Each frame: the game writes it anew whenever its night vision is switched.)
        setup.Clear();
        setup.SetGlobalFloat(NightVisionOnId, 0f);
        _sightPlain = effect;
        Il2.Once("Eyepieces: the magnified sight's picture is drawn as with no night vision too.");
    }

    // Before the sight's camera culls, the gun and its lasers placed.
    private static void OnSightPreCull(Camera sight)
    {
        ClearSightPicture();
        ShowSightPoints();
        KeepSightPlain(FilterOff);
        // A sight with night vision of its own sees infrared itself: its picture is the game's altogether, lamps and lasers too.
        // (Up to 3.0.0-dev.53 the lamps were kept out of it whenever goggles were worn, up or down, and not put back.)
        if (FilterOff && SightEffect is { IsEnabled: true })
        {
            GiveIrLightsBack(null);
            Il2.Once("Eyepieces: a sight with night vision of its own: its infrared left to the game.");
            return;
        }
        HoldIrLights(sight, FilterOff, Active && !_thermalNow && !_device.Thermal && _tube != null && TwoEyes.BareAimShare <= 0.5f);
        // (The bare eye aiming beside a monocular looks through the sight without the goggles.)
        if (!Active || _thermalNow || _device.Thermal || _tube == null || TwoEyes.BareAimShare > 0.5f)
            return;
        bool beams = _lasersFrame == Time.frameCount && LasersLit();
        bool vials = SightVialsSeen(sight), lights = IrLightsFor(sight);
        if (!beams && !vials && !lights)
            return;
        int width = sight.pixelWidth, height = sight.pixelHeight;
        if (width < 1 || height < 1)
            return;
        AttachSight(sight);
        _sightFilled = true;
        Matrix4x4 view = sight.worldToCameraMatrix, steady = sight.nonJitteredProjectionMatrix, jittered = sight.projectionMatrix;
        RenderTargetIdentifier target = new(BuiltinRenderTextureType.CameraTarget);
        if (lights)
            FillIrLights(sight, width, height);
        CommandBuffer lay = _sightLay!;
        RenderTargetIdentifier with = new(SightWithId), picture = new(SightBeamsId);
        if (beams)
        {
            float near = sight.nearClipPlane, far = sight.farClipPlane;
            lay.GetTemporaryRT(SightBeamsId, width, height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
            lay.SetRenderTarget(picture);
            lay.ClearRenderTarget(false, true, Color.clear);
            lay.SetGlobalVector(SightMetresId, new Vector4((far / near - 1f) / far, 1f / far, 0f, 0f));
            lay.SetGlobalVector(SightFrameId, new Vector4(1f / width, 1f / height, -0.5f * (jittered.m02 - steady.m02), -0.5f * (jittered.m12 - steady.m12)));
            lay.SetViewProjectionMatrices(view, steady);
            DrawLasers(lay, sight, steady, width, height, SightWhite);
            lay.SetViewProjectionMatrices(view, jittered);
            HideSightPoints();
        }
        lay.GetTemporaryRT(SightWithId, width, height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        lay.SetGlobalTexture(BeamsId, beams ? picture : new RenderTargetIdentifier(Texture2D.blackTexture));
        lay.SetGlobalTexture(IrLitId, lights ? IrLayerNow : new RenderTargetIdentifier(Texture2D.blackTexture));
        lay.Blit(target, with, _tube, BeamsAddPass);
        if (vials)
            LaySightVials(lay, with, sight, width, height, steady, jittered);
        lay.Blit(with, target);
        lay.ReleaseTemporaryRT(SightWithId);
        if (beams)
            lay.ReleaseTemporaryRT(SightBeamsId);
        Il2.Once($"Eyepieces: laid into the magnified sight's picture ({width}x{height}): {(beams ? "lasers" : "no lasers")}, {(lights ? "infrared lights" : "no infrared lights")}, {_sightVials.Count} tritium vial(s).");
    }

    private static bool SightVialsSeen(Camera sight)
    {
        _sightVials.Clear();
        if (TritiumBrightness <= 0f || _holdersNear.Count == 0 || _sightObjective <= 0f)
            return false;
        Transform at = sight.transform;
        Vector3 from = at.position, right = at.right, up = at.up, ahead = at.forward;
        Matrix4x4 steady = sight.nonJitteredProjectionMatrix;
        RenderTextureDescriptor size = new(Mathf.Max(sight.pixelWidth, 1), Mathf.Max(sight.pixelHeight, 1));
        float pixelsPerRadian = 0.5f * size.height * steady.m11;
        foreach (VialHolder holder in _holdersNear)
            SeeVials(_sightVials, holder, false, VialRangeSight, _sightObjective, from, from, right, up, ahead, steady, pixelsPerRadian, size);
        return _sightVials.Count > 0;
    }

    private static void LaySightVials(CommandBuffer buffer, RenderTargetIdentifier into, Camera sight, int width, int height, Matrix4x4 steady, Matrix4x4 jittered)
    {
        // (A material of its own: what it is given is read as it is drawn, and the frame's own discs are drawn after.)
        if (_sightTube == null)
            _sightTube = new Material(_tube!) { name = "Justachae NVG tritium in the sight", hideFlags = HideFlags.DontSave };
        _sightVials.Sort(ByDistance);
        int count = Mathf.Min(_sightVials.Count, MaxVials);
        for (int k = 0; k < count; k++)
        {
            _sightShape[k] = _sightVials[k].Shape;
            _sightTint[k] = _sightVials[k].Tint;
        }
        _sightTube.SetVectorArray(VialsId, _sightShape);
        _sightTube.SetVectorArray(VialTintId, _sightTint);
        float near = sight.nearClipPlane, far = sight.farClipPlane;
        buffer.SetGlobalVector(SightMetresId, new Vector4((far / near - 1f) / far, 1f / far, 0f, 0f));
        buffer.SetGlobalVector(VialFrameId, new Vector4(width, height, -0.5f * (jittered.m02 - steady.m02), -0.5f * (jittered.m12 - steady.m12)));
        buffer.SetGlobalTexture(VialWayId, new RenderTargetIdentifier(Texture2D.blackTexture));
        buffer.SetRenderTarget(into);
        buffer.DrawProcedural(Matrix4x4.identity, _sightTube, VialPass, MeshTopology.Triangles, count * 6);
    }

    private static void AttachSight(Camera sight)
    {
        _sightLay ??= new CommandBuffer { name = "Justachae goggles' light in the sight" };
        if (_sightOn != null && Il2.Same(_sightOn, sight))
            return;
        DetachSight();
        sight.AddCommandBuffer(CameraEvent.AfterEverything, _sightLay);
        _sightOn = sight;
    }

    private static void DetachSight()
    {
        if (_sightOn != null)
        {
            _sightOn.RemoveCommandBuffer(CameraEvent.AfterEverything, _sightLay);
        }
        _sightOn = null;
    }

    private static void ClearSightPicture()
    {
        if (!_sightFilled)
            return;
        _sightFilled = false;
        _sightLay!.Clear();
    }

    private static void ReleaseSightPicture()
    {
        KeepSightPlain(false);
        DetachSight();
        ClearSightPicture();
        _sightVials.Clear();
        if (_sightTube != null)
            UnityEngine.Object.Destroy(_sightTube);
        _sightTube = null;
    }
}
