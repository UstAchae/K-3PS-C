using System;
using Il2CppInterop.Runtime;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.DepthOfFieldStructure;
using UnityEngine;
using UnityEngine.Rendering;
using GameEffects = RenderStackStructure.Core.ImageEffects;

namespace EFTNewCamera;

// The tubes' objective, focused far away: what is near is out of focus in the lenses. Two ways of drawing it:
// Ours (NightVisionDefocus.cs, NvgDefocus.shader; the reasons for each step are there): a point at a distance d spread over
// a disc of D·|1/d − 1/s|, easing toward DefocusMostDegrees; at an eighth of the frame's size, how near each part is from
// the depth's own texels, gathered over frames, the near parts blurred in bands of their radius and shown by their share
// over what lies behind them, filled in from about them.
// The game's: its own depth of field, asked for on our copy of the frame, by a depth that has nothing near where no lens is.
// Either is laid into the picture the night-vision filter is given, so only the lenses show it.
// (For the SPT 5.0.0 line: all of it recorded into the game's command buffer before the camera renders, so what changes
// from pass to pass is given as globals. Not in yet: the tritium vials' discs.)
internal static partial class NightVisionEyepieces
{
    internal enum NearBlurWay { Off, Ours, Games }
    internal static NearBlurWay NearBlur = NearBlurWay.Off;

    private const float DefocusAperture = 0.0225f;      // the objective's, 27 mm at f/1.2
    private const float DefocusMostDegrees = 3f;
    private const int DefocusScale = 8, DefocusLevels = 4;
    private const float ScopeKeptMargin = 0.006f;       // of the frame's height, about a magnified sight's lens
    private const float RegionReach = 28f, RegionWideReach = 80f;   // quarter-size pixels about the glass still worked on
    private const float DefocusBlurPerRadius = 0.35f, DefocusPixelsPerRadianSet = 386f, DefocusShareSigma = 5f, DefocusTake = 0.35f;
    private const int DefocusEncBand = 4;
    private static readonly float[] DefocusBandMiddles = { 1f, 2.5f, 4.5f, 7f, 10.5f, 15f, 20.2f }, DefocusFillSigmas = { 1.5f, 4f, 10f, 24f };
    private const int FarPass = 3, LayPass = 5, HalvePass = 7, TakePass = 9, NearPass = 10, MinMaxPass = 11, ThresholdPass = 12, LayerPass = 14, GaussPass = 15,
        AddPass = 16, GatherPass = 18, RegionPass = 19, NearestPass = 20, GrainPass = 23, OwnDepthPass = 24;

    private static Material? _defocus;

    private static readonly int StepId = Near("_Step"), RadiusId = Near("_Radius"), MinMaxModeId = Near("_Mode"), SigmaId = Near("_Sigma"), WhichId = Near("_Which"), ThreshId = Near("_Thresh"),
        BandHatId = Near("_BandHat"), EncInId = Near("_EncIn"), ScopeLensId = Near("_ScopeLens"), ScopeSoftId = Near("_ScopeSoft"), LThickWId = Near("_LThickW"), MaskWId = Near("_MaskW"), QColorId = Near("_QColor"),
        QRadId = Near("_QRad"), ClosedId = Near("_Closed"), LThickBId = Near("_LThickB"), MaskBId = Near("_MaskB"), SeamId = Near("_Seam"), RegionId = Near("_Region"), RegionLensId = Near("_RegionLens"),
        RegionWideId = Near("_RegionWide"), NearestZId = Near("_NearestZ"), HistoryId = Near("_History"), SourceTexelId = Shader.PropertyToID("_JusNearTexel");
    private static readonly int[] FarIds = { Near("_Far0"), Near("_Far1"), Near("_Far2"), Near("_Far3") };
    private static readonly int DefocusLensId = Shader.PropertyToID("_DefocusLens"), TanHalfId = Shader.PropertyToID("_TanHalf"), DepthTexelId = Shader.PropertyToID("_DepthTexel"), DepthSizeId = Shader.PropertyToID("_DepthSize"),
        DepthJitterId = Shader.PropertyToID("_DepthJitter"), TapSpreadId = Shader.PropertyToID("_TapSpread"), DepthTapsId = Shader.PropertyToID("_DepthTaps"), UseRegionId = Shader.PropertyToID("_UseRegion"),
        RegionTexelId = Shader.PropertyToID("_RegionTexel"), GlassAId = Shader.PropertyToID("_GlassA"), GlassBId = Shader.PropertyToID("_GlassB"), AspectId = Shader.PropertyToID("_Aspect"),
        ScopeMarginId = Shader.PropertyToID("_ScopeMargin"), ScopeOnId = Shader.PropertyToID("_ScopeOn"), UseConeId = Shader.PropertyToID("_UseCone"), ConeAxisId = Shader.PropertyToID("_ConeAxis"),
        ConeCosId = Shader.PropertyToID("_ConeCos"), TakeId = Shader.PropertyToID("_Take"), TolId = Shader.PropertyToID("_Tol"), ThinNearId = Shader.PropertyToID("_ThinNear"),
        BlurredId = Shader.PropertyToID("_JustachaeNearFrame"), EasedId = Shader.PropertyToID("_JustachaeNearEased"), ScopeTempId = Shader.PropertyToID("_JustachaeNearScope"), NearestTempId = Shader.PropertyToID("_JustachaeNearNearest"),
        OwnDepthId = Shader.PropertyToID("_JustachaeNearDepth");

    private static int Near(string name) => Shader.PropertyToID("_JusNear" + name);

    // A picture of the working: one of a few names, taken and handed back as the steps are recorded.
    private struct Pic
    {
        internal int At, Width, Height;
        internal RenderTargetIdentifier Target;
    }

    private const int PicMost = 24;
    private static readonly int[] PicIds = new int[PicMost];
    private static readonly RenderTargetIdentifier[] PicTargets = new RenderTargetIdentifier[PicMost];
    private static readonly bool[] PicTaken = new bool[PicMost];
    private static bool _picsMade;
    private static CommandBuffer _near = null!;         // the buffer being filled, while it is
    private static RenderTargetIdentifier _black;

    private static Pic Take(int width, int height, RenderTextureFormat format = RenderTextureFormat.ARGBHalf, FilterMode filter = FilterMode.Bilinear)
    {
        int at = Array.IndexOf(PicTaken, false);
        if (at < 0)
            throw new InvalidOperationException("the near blur ran out of pictures");
        PicTaken[at] = true;
        width = Mathf.Max(width, 1);
        height = Mathf.Max(height, 1);
        _near.GetTemporaryRT(PicIds[at], width, height, 0, filter, format);
        return new Pic { At = at, Width = width, Height = height, Target = PicTargets[at] };
    }

    private static void Give(in Pic pic)
    {
        if (pic.Width == 0 || !PicTaken[pic.At])
            return;
        PicTaken[pic.At] = false;
        _near.ReleaseTemporaryRT(PicIds[pic.At]);
    }

    private static void Draw(RenderTargetIdentifier source, int width, int height, RenderTargetIdentifier into, int pass)
    {
        _near.SetGlobalVector(SourceTexelId, new Vector4(1f / width, 1f / height, width, height));
        _near.Blit(source, into, _defocus, pass);
    }

    private static void Draw(in Pic source, in Pic into, int pass) => Draw(source.Target, source.Width, source.Height, into.Target, pass);

    // A Gaussian of `sigma` texels.
    private static Pic Gauss(in Pic source, float sigma)
    {
        Pic across = Take(source.Width, source.Height), result = Take(source.Width, source.Height);
        _near.SetGlobalFloat(SigmaId, Mathf.Max(sigma, 0.3f));
        _near.SetGlobalVector(StepId, new Vector4(1f, 0f, 0f, 0f));
        Draw(source, across, GaussPass);
        _near.SetGlobalVector(StepId, new Vector4(0f, 1f, 0f, 0f));
        Draw(across, result, GaussPass);
        Give(across);
        return result;
    }

    // A wide one: halved until it is a dozen texels or less, then blurred.
    private static Pic GaussWide(in Pic source, float sigma)
    {
        Pic current = source;
        bool own = false;
        while (sigma > 12f && current.Width > 8 && current.Height > 8)
        {
            Pic half = Take(current.Width / 2, current.Height / 2);
            Draw(current, half, HalvePass);
            if (own)
                Give(current);
            current = half;
            own = true;
            sigma /= 2f;
        }
        Pic result = Gauss(current, sigma);
        if (own)
            Give(current);
        return result;
    }

    // A square min (or max) of red, `radius` texels each way.
    private static Pic MinMax(in Pic source, float radius, bool max)
    {
        Pic across = Take(source.Width, source.Height), result = Take(source.Width, source.Height);
        _near.SetGlobalFloat(RadiusId, radius);
        _near.SetGlobalFloat(MinMaxModeId, max ? 1f : 0f);
        _near.SetGlobalVector(StepId, new Vector4(1f, 0f, 0f, 0f));
        Draw(source, across, MinMaxPass);
        _near.SetGlobalVector(StepId, new Vector4(0f, 1f, 0f, 0f));
        Draw(across, result, MinMaxPass);
        Give(across);
        return result;
    }

    // The front of the goggles (the far end from the eyes, across from the tubes), in their first lens's own frame.
    private static Vector3 _objectiveFront;

    private static void MeasureObjective(Transform body)
    {
        Mesh? mesh = body.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null)
            mesh = body.GetComponent<SkinnedMeshRenderer>()?.sharedMesh;
        Vector3 across = Vector3.zero;
        foreach (Tube tube in _device.Tubes)
            across += tube.Centre;
        across /= Mathf.Max(_device.Tubes.Length, 1);
        Vector3 front = new Vector3(across.x, mesh != null ? mesh.bounds.min.y : across.y, across.z);
        _objectiveFront = Quaternion.Inverse(_lensNodes[0].localRotation) * (front - _device.Tubes[0].Centre);
    }

    // The frame as the objective lays it on the tube; false when it stays as it is. Ours is in BlurredId, to be let go of by
    // the caller (NearDone), with `cover`: how blurred each part of it is, for the tube's grain.
    private static bool NearBlurred(CommandBuffer buffer, RenderTargetIdentifier frame, RenderTextureDescriptor size, GameEffects effects, FeatureContext context, InjectionPoint point, out RenderTargetIdentifier blurred, out Pic cover)
    {
        cover = default;
        blurred = frame;
        NearBlurWay way = NearBlur;
        if (way == NearBlurWay.Off || _defocus == null || _eyesFrame != Time.frameCount || _glassMaps[0] == null || _glassMaps[1] == null)
            return false;
        if (!_picsMade)
        {
            _picsMade = true;
            for (int i = 0; i < PicMost; i++)
            {
                PicIds[i] = Shader.PropertyToID("_JustachaeNear" + i);
                PicTargets[i] = new RenderTargetIdentifier(PicIds[i]);
            }
            _black = new RenderTargetIdentifier(Texture2D.blackTexture);
            foreach (string none in new[] { "_Thick", "_LThinB", "_LThinF", "_MaskF" })
                _defocus.SetTexture(none, Texture2D.blackTexture);
            _defocus.SetFloat(ThinNearId, 1e6f);
        }
        _near = buffer;
        Array.Clear(PicTaken, 0, PicMost);
        Camera camera = context.Camera;
        Matrix4x4 steady = camera.nonJitteredProjectionMatrix;
        int depthWidth = camera.pixelWidth, depthHeight = camera.pixelHeight;
        _defocus.SetTexture(GlassAId, _glassMaps[0]);
        _defocus.SetTexture(GlassBId, _glassMaps[1]);
        bool scope = ScopeMask(buffer, camera, steady, size);
        bool made = way == NearBlurWay.Ours
            ? OurNearBlur(frame, size, camera, steady, depthWidth, depthHeight, scope, out cover)
            : GamesNearBlur(buffer, frame, size, effects, context, point, steady, depthWidth, depthHeight, out blurred);
        if (made && way == NearBlurWay.Ours)
            blurred = new RenderTargetIdentifier(BlurredId);
        if (scope)
            buffer.ReleaseTemporaryRT(ScopeTempId);
        return made;
    }

    // A magnified sight's lens in the frame the goggles look at: its picture is at infinity.
    private static bool ScopeMask(CommandBuffer buffer, Camera camera, Matrix4x4 steady, RenderTextureDescriptor size)
    {
        Renderer? lens = _gunsDrawn ? null : OpticPicture.LensNow;
        bool there = lens != null && lens.enabled && lens.gameObject.activeInHierarchy;
        _defocus!.SetFloat(ScopeOnId, there ? 1f : 0f);
        if (!there)
        {
            buffer.SetGlobalTexture(ScopeLensId, _black);
            return false;
        }
        RenderTargetIdentifier mask = new RenderTargetIdentifier(ScopeTempId);
        buffer.GetTemporaryRT(ScopeTempId, Mathf.Max(size.width / 2, 1), Mathf.Max(size.height / 2, 1), 0, FilterMode.Bilinear, RenderTextureFormat.R8);
        buffer.SetRenderTarget(mask);
        buffer.ClearRenderTarget(false, true, Color.clear);
        buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, steady);
        buffer.DrawRenderer(lens, _tube, 0, LensSolidPass);
        buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
        buffer.SetGlobalTexture(ScopeLensId, mask);
        return true;
    }

    private static bool _oursNoted;
    private static readonly RenderTexture?[] _gathered = new RenderTexture?[2];
    private static int _gatheredNearFrame = -100, _gatheredNear;

    private static bool OurNearBlur(RenderTargetIdentifier frame, RenderTextureDescriptor size, Camera camera, Matrix4x4 steady, int depthWidth, int depthHeight, bool scope, out Pic cover)
    {
        Material defocus = _defocus!;
        CommandBuffer buffer = _near;
        int width = Mathf.Max(size.width / DefocusScale, 1), height = Mathf.Max(size.height / DefocusScale, 1);
        float pixelsPerRadian = 0.5f * height * steady.m11;
        float ahead = Mathf.Clamp(Vector3.Dot(_lensPlaces[0].MultiplyPoint3x4(_objectiveFront), camera.transform.forward), 0f, MaxEyeDistance);
        Matrix4x4 jittered = camera.projectionMatrix;
        // x: 1 over the focus distance (far away: 0); y: a disc's radius in small pixels per unit of |1/d − 1/s|; z: how far
        // the objective is ahead of the camera; w: the radius it eases toward.
        defocus.SetVector(DefocusLensId, new Vector4(0f, 0.5f * DefocusAperture * pixelsPerRadian, ahead, DefocusMostDegrees * Mathf.Deg2Rad * pixelsPerRadian));
        defocus.SetVector(TanHalfId, new Vector4(1f / steady.m00, 1f / steady.m11, 0f, 0f));
        defocus.SetVector(DepthTexelId, new Vector4(1f / size.width, 1f / size.height, size.width, size.height));
        defocus.SetVector(DepthSizeId, new Vector4(depthWidth, depthHeight, 1f / depthWidth, 1f / depthHeight));
        defocus.SetVector(DepthJitterId, new Vector4(-0.5f * (jittered.m02 - steady.m02), -0.5f * (jittered.m12 - steady.m12), 0f, 0f));
        float tapSpread = DefocusScale / 4f;
        defocus.SetFloat(TapSpreadId, tapSpread);
        defocus.SetFloat(DepthTapsId, Mathf.Min(Mathf.Ceil(8f * tapSpread * depthWidth / size.width) + 1f, 15f));
        defocus.SetFloat(AspectId, (float)size.width / size.height);
        defocus.SetFloat(ScopeMarginId, ScopeKeptMargin);
        SetCones(camera, defocus);
        float scale = pixelsPerRadian / DefocusPixelsPerRadianSet;

        // Only about the eyepieces.
        int regionWidth = Mathf.Max(width / 4, 1), regionHeight = Mathf.Max(height / 4, 1);
        defocus.SetVector(RegionTexelId, new Vector4(1f / regionWidth, 1f / regionHeight, 0f, 0f));
        // (The passes that make the region are gated by it themselves: open to them meanwhile.)
        defocus.SetFloat(UseRegionId, 1f);
        buffer.SetGlobalTexture(RegionId, new RenderTargetIdentifier(Texture2D.whiteTexture));
        Pic regionLens = Take(regionWidth, regionHeight);
        Draw(_black, 1, 1, regionLens.Target, RegionPass);
        Pic region = MinMax(regionLens, Mathf.Ceil(RegionReach / 4f), true), regionWide = MinMax(regionLens, Mathf.Ceil(RegionWideReach / 4f), true);
        buffer.SetGlobalTexture(RegionLensId, regionLens.Target);
        buffer.SetGlobalTexture(RegionId, region.Target);
        buffer.SetGlobalTexture(RegionWideId, regionWide.Target);

        Pic scopeSoft = default;
        if (scope)
        {
            Pic small = Take(width, height);
            buffer.Blit(new RenderTargetIdentifier(ScopeTempId), small.Target);
            scopeSoft = Gauss(small, ScopeKeptMargin * height * 0.5f);
            Give(small);
        }
        buffer.SetGlobalTexture(ScopeSoftId, scope ? scopeSoft.Target : _black);

        // The frame, and how near each part of it is.
        Pic qColor = Take(width, height), qRad = Take(width, height);
        Draw(frame, size.width, size.height, qColor.Target, TakePass);
        buffer.GetTemporaryRT(NearestTempId, depthWidth, depthHeight, 0, FilterMode.Point, RenderTextureFormat.RFloat);
        RenderTargetIdentifier nearest = new RenderTargetIdentifier(NearestTempId);
        Draw(_black, 1, 1, nearest, NearestPass);
        buffer.SetGlobalTexture(NearestZId, nearest);
        Draw(frame, size.width, size.height, qRad.Target, NearPass);
        buffer.ReleaseTemporaryRT(NearestTempId);
        RenderTargetIdentifier nearness = GatherNear(qRad);
        buffer.SetGlobalTexture(QRadId, nearness);

        // What is not near, for what is filled in behind a near thing.
        Pic far = Take(width, height);
        Draw(frame, size.width, size.height, far.Target, FarPass);
        Pic far0 = GaussWide(far, DefocusFillSigmas[0] * scale), far1 = GaussWide(far, DefocusFillSigmas[1] * scale), far2 = GaussWide(far, DefocusFillSigmas[2] * scale), far3 = GaussWide(far, DefocusFillSigmas[3] * scale);
        Give(far);
        buffer.SetGlobalTexture(FarIds[0], far0.Target);
        buffer.SetGlobalTexture(FarIds[1], far1.Target);
        buffer.SetGlobalTexture(FarIds[2], far2.Target);
        buffer.SetGlobalTexture(FarIds[3], far3.Target);

        Pic soft = Take(width, height);
        buffer.SetGlobalFloat(ThreshId, -1f);
        Draw(nearness, width, height, soft.Target, ThresholdPass);
        Pic grown = MinMax(soft, 5f * scale, true), closed = MinMax(grown, 5f * scale, false);
        Give(grown);
        buffer.SetGlobalTexture(QColorId, qColor.Target);
        buffer.SetGlobalTexture(ClosedId, closed.Target);

        // Each near point blurred as much as it is near, in bands of its disc's radius.
        Pic near = Take(width, height), masks = Take(width, height);
        buffer.SetRenderTarget(near.Target);
        buffer.ClearRenderTarget(false, true, Color.clear);
        buffer.SetRenderTarget(masks.Target);
        buffer.ClearRenderTarget(false, true, Color.clear);
        int bands = DefocusBandMiddles.Length;
        for (int band = 0; band < bands; band++)
        {
            float middle = DefocusBandMiddles[band] * scale;
            float below = band == 0 ? -1f : DefocusBandMiddles[band - 1] * scale, above = band == bands - 1 ? 1e6f : DefocusBandMiddles[band + 1] * scale;
            buffer.SetGlobalVector(BandHatId, new Vector4(below, middle, above, 0f));
            buffer.SetGlobalFloat(EncInId, band == DefocusEncBand ? 1f : 0f);
            float sigma = Mathf.Max(DefocusBlurPerRadius * middle, scale);
            for (int which = 0; which <= 2; which += 2)
            {
                Pic layer = Take(width, height);
                buffer.SetGlobalFloat(WhichId, which);
                Draw(_black, 1, 1, layer.Target, LayerPass);
                Pic blurred = Gauss(layer, sigma);
                Draw(blurred, which == 0 ? near : masks, AddPass);
                Give(layer);
                Give(blurred);
            }
        }
        Pic anyGrown = MinMax(soft, Mathf.Max(1f, Mathf.Round(scale)), true), seam = Gauss(anyGrown, scale);
        Give(anyGrown);
        Give(soft);
        Pic nearWide = Gauss(near, DefocusShareSigma * scale), masksWide = Gauss(masks, DefocusShareSigma * scale);
        buffer.SetGlobalTexture(LThickBId, near.Target);
        buffer.SetGlobalTexture(MaskBId, masks.Target);
        buffer.SetGlobalTexture(LThickWId, nearWide.Target);
        buffer.SetGlobalTexture(MaskWId, masksWide.Target);
        buffer.SetGlobalTexture(SeamId, seam.Target);
        buffer.GetTemporaryRT(BlurredId, size, FilterMode.Bilinear);
        Draw(frame, size.width, size.height, new RenderTargetIdentifier(BlurredId), LayPass);
        cover = masks;
        Give(near);
        Give(nearWide);
        Give(masksWide);
        Give(seam);
        Give(closed);
        Give(qColor);
        Give(qRad);
        Give(far0);
        Give(far1);
        Give(far2);
        Give(far3);
        Give(scopeSoft);
        Give(regionLens);
        Give(region);
        Give(regionWide);
        if (!_oursNoted)
        {
            _oursNoted = true;
            Plugin.Log?.LogInfo($"Near blur, ours: recorded at {width}x{height}, scale {scale:0.00}, the depth {depthWidth}x{depthHeight}, jitter {jittered.m02 - steady.m02:0.00000} {jittered.m12 - steady.m12:0.00000}, the objective {ahead * 1000f:0} mm ahead, a sight's lens {scope}.");
        }
        return true;
    }

    // How near, gathered over the frames as the game gathers its picture (only what stands still).
    private static RenderTargetIdentifier GatherNear(in Pic now)
    {
        int at = _gatheredNear = 1 - _gatheredNear;
        bool kept = _gatheredNearFrame == Time.frameCount - 1 && _gathered[1 - at] is { } last && last != null && last.width == now.Width && last.height == now.Height;
        _gatheredNearFrame = Time.frameCount;
        RenderTexture into = Keep(_gathered, at, now.Width, now.Height, 0, RenderTextureFormat.ARGBHalf, "NVG nearness gathered " + (at == 0 ? "0" : "1"), filter: FilterMode.Bilinear);
        _defocus!.SetFloat(TakeId, kept ? DefocusTake : 1f);
        _defocus.SetVector(TolId, new Vector4(1.5f, 0.12f, 0.06f, 1f));
        _near.SetGlobalTexture(HistoryId, kept ? new RenderTargetIdentifier(_gathered[1 - at]) : _black);
        RenderTargetIdentifier target = new RenderTargetIdentifier(into);
        Draw(now.Target, now.Width, now.Height, target, GatherPass);
        return target;
    }

    // The tubes' cones about their axes, as the frame has them: where the eyepieces show it.
    private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector4> ConeAxes = new(4);

    private static void SetCones(Camera camera, Material defocus)
    {
        bool cone = _device.FieldRect.x <= 0f && _lensNodes.Length > 0;
        defocus.SetFloat(UseConeId, cone ? 1f : 0f);
        if (!cone)
            return;
        Matrix4x4 toView = camera.worldToCameraMatrix;
        for (int k = 0; k < 4; k++)
        {
            Vector3 a = k < _lensNodes.Length ? toView.MultiplyVector(FieldAxis(k)).normalized : Vector3.zero;
            ConeAxes[k] = k < _lensNodes.Length ? new Vector4(a.x, a.y, -a.z, 1f) : Vector4.zero;
        }
        defocus.SetVectorArray(ConeAxisId, ConeAxes);
        float edge = (_device.FieldDegrees * 0.5f + TubeFieldFade + 1f) * Mathf.Deg2Rad;
        defocus.SetVector(ConeCosId, new Vector4(Mathf.Cos(Mathf.Min(edge, Mathf.PI)), Mathf.Cos(Mathf.Min(edge + RegionReach / DefocusPixelsPerRadianSet, Mathf.PI)),
            Mathf.Cos(Mathf.Min(edge + RegionWideReach / DefocusPixelsPerRadianSet, Mathf.PI)), 0f));
    }

    // ---- the game's depth of field ----
    // Its settings are taken as it is recorded (read from 1.3.5's machine code), so they are put in for our call alone.
    private const float GamesFocus = 50f, GamesRange = 0.005f, GamesOverlap = 1f;   // m; a share of the far distance; the near part's spread
    private const int DofSourceAt = 13, DofResultAt = 14;
    private const int SettingsOffset = 0x2C;            // the settings in force within its value, checked below
    internal static bool GamesDrew;                     // it did draw when last asked
    private static DepthOfField? _games;
    private static IntPtr _gamesOf;
    private static ImageEffectContext? _gamesContext;
    private static bool _gamesNoted, _gamesChecked, _gamesFailed;

    private static unsafe bool GamesNearBlur(CommandBuffer buffer, RenderTargetIdentifier frame, RenderTextureDescriptor size, GameEffects effects, FeatureContext context, InjectionPoint point, Matrix4x4 steady, int depthWidth, int depthHeight, out RenderTargetIdentifier blurred)
    {
        blurred = frame;
        if (_gamesFailed)
            return false;
        if (_gamesOf != effects.Pointer)
        {
            _gamesOf = effects.Pointer;
            _games = null;
            _gamesContext = new ImageEffectContext(context, buffer, point);
            Il2CppSystem.Collections.Generic.List<IImageEffect> list = effects._imageEffects;
            for (int i = 0; i < list.Count && _games is null; i++)
                _games = list[i].TryCast<DepthOfField>();
        }
        if (_games?._value is not { } value)
        {
            Il2.Once("Near blur, the game's: its depth of field was not found.");
            return false;
        }
        if (!_gamesChecked)
        {
            _gamesChecked = true;
            IntPtr field = IL2CPP.GetIl2CppField(IL2CPP.il2cpp_object_get_class(value.Pointer), "_current");
            uint offset = field == IntPtr.Zero ? 0u : IL2CPP.il2cpp_field_get_offset(field);
            if (offset != SettingsOffset)
            {
                _gamesFailed = true;
                Plugin.Log?.LogWarning($"Near blur, the game's: its settings are at {offset:X}, not where they were in 1.3.5; left out.");
                return false;
            }
        }

        // (The frame is already in the source, Compose.)
        RenderTexture source = Same(DofSourceAt, size, "near blur's frame"), result = Same(DofResultAt, size, "near blur's result");
        RenderTargetIdentifier depth = new RenderTargetIdentifier(OwnDepthId);
        buffer.GetTemporaryRT(OwnDepthId, depthWidth, depthHeight, 0, FilterMode.Point, RenderTextureFormat.RFloat);
        _near = buffer;
        Draw(_black, 1, 1, depth, OwnDepthPass);
        buffer.SetGlobalTexture(CameraDepthId, depth);

        // The same lens as ours: a disc's radius of half the aperture over the distance, no more than the same most.
        float pixelsPerRadian = 0.5f * size.height * steady.m11, most = DefocusMostDegrees * Mathf.Deg2Rad;
        byte* settings = (byte*)value.Pointer + SettingsOffset;
        const int bytes = 28;
        byte* before = stackalloc byte[bytes];
        Buffer.MemoryCopy(settings, before, bytes, bytes);
        bool high = _games.HighResolution;
        EBlurType type = _games.BlurType;
        EBlurSampleCount samples = _games.BlurSampleCount;
        RenderResult done;
        try
        {
            settings[0] = 1;                                                              // on
            *(float*)(settings + 4) = GamesFocus;
            *(float*)(settings + 8) = GamesRange;
            *(float*)(settings + 12) = 10f * 0.5f * DefocusAperture / (GamesFocus * most);   // (it divides by ten)
            *(float*)(settings + 16) = 0.5f * most * pixelsPerRadian;                      // in pixels of half the size
            settings[20] = 1;                                                             // what is near spreads over what is not
            *(float*)(settings + 24) = GamesOverlap;
            _games._HighResolution_k__BackingField = false;
            _games._BlurType_k__BackingField = EBlurType.DiscBlur;
            _games._BlurSampleCount_k__BackingField = EBlurSampleCount.High;
            _gamesContext!.Prepare(source, result);
            done = _games.Render(_gamesContext);
        }
        finally
        {
            Buffer.MemoryCopy(before, settings, bytes, bytes);
            _games._HighResolution_k__BackingField = high;
            _games._BlurType_k__BackingField = type;
            _games._BlurSampleCount_k__BackingField = samples;
        }
        buffer.SetGlobalTexture(CameraDepthId, _gunsDrawn ? Of(_kept[GoggleDepthAt]!) : Of(BuiltinRenderTextureType.ResolvedDepth));
        buffer.ReleaseTemporaryRT(OwnDepthId);
        if (!_gamesNoted)
        {
            _gamesNoted = true;
            Plugin.Log?.LogInfo($"Near blur, the game's: {done}, {size.width}x{size.height}, at most {most * pixelsPerRadian:0} pixels; its own were {(before[0] != 0 ? "on" : "off")}, focus {*(float*)(before + 4):0.00}, range {*(float*)(before + 8):0.000}, "
                + $"aperture {*(float*)(before + 12):0.000}, most {*(float*)(before + 16):0.0}, near {before[20] != 0} {*(float*)(before + 24):0.00}, {(high ? "whole" : "half")} size, {type}, {samples} samples.");
        }
        blurred = Of(result);
        return GamesDrew = done == RenderResult.Execute;
    }

    private static void NearDone(CommandBuffer buffer, in Pic cover)
    {
        if (cover.Width == 0)
            return;
        Give(cover);
        buffer.ReleaseTemporaryRT(BlurredId);
    }

    private static void ReleaseNear()
    {
        Drop(ref _gathered[0]);
        Drop(ref _gathered[1]);
        _gatheredNearFrame = -100;
    }
}
