using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The objective's defocus (step 3 of the eyepieces' picture, NightVisionComposite.cs). A point at a distance d from a
// lens of aperture D focused at s is spread over a disc of even light, whose diameter seen from the lens is
// D·|1/d − 1/s|; nearer, it eases toward DefocusMostDegrees instead of growing without end, so the arms and the gun stay
// things seen, softly, the nearer the softer. At a quarter of the frame's size (NvgDefocus.shader): how near each part
// is, from the depth's own texels at the points they show this frame (the camera is jittered, its picture smoothed over
// it, its depth not) and gathered over the frames; the near parts blurred in bands of their radius, each as much as it
// is near; shown over what lies behind them by their share against it, as a table behind them would count; what lies
// behind them filled in from about them. A magnified sight's lens and the ring of its eyepiece are left as they are.
internal static partial class NightVisionEyepieces
{
    private const float DefocusAperture = 0.0225f;      // the objective's, 27 mm at f/1.2 (as the tritium's)
    private const float DefocusMostDegrees = 3f;        // what a disc's radius eases toward, nearer and nearer
    private const int DefocusScale = 4;
    private const int DefocusLevels = 4;                // the sizes of what is filled in behind a near thing

    private static Shader? _defocusShader;
    private static Material? _defocus;
    private static readonly RenderTexture?[] _levelFar = new RenderTexture?[DefocusLevels];
    private static bool _defocusNoted;
    private const float RegionReach = 28f;              // quarter-size pixels about the glass still worked on
    private static readonly int UseRegionId = Shader.PropertyToID("_UseRegion"), RegionId = Shader.PropertyToID("_Region"),
        RegionLensId = Shader.PropertyToID("_RegionLens"), GlassAId = Shader.PropertyToID("_GlassA"), GlassBId = Shader.PropertyToID("_GlassB"),
        RegionTexelId = Shader.PropertyToID("_RegionTexel");

    private static readonly int DefocusLensId = Shader.PropertyToID("_DefocusLens");
    private static readonly int CoverId = Shader.PropertyToID("_Cover");
    private static readonly int[] FarIds = { Shader.PropertyToID("_Far0"), Shader.PropertyToID("_Far1"), Shader.PropertyToID("_Far2"),
        Shader.PropertyToID("_Far3") };

    // Step 3 the lens's way: false (the frame left to the older blur) without the shader.
    private static bool DefocusThrough(Camera view, RenderTexture frame, ref RenderTexture? made)
    {
        if (_defocus == null)
            return false;
        Material defocus = _defocus;
        // (TEMPORARY probe, NightVisionCostProbe.cs: ProbeEighth works at an eighth of the size; ProbeDouble does one
        // group of passes once more and throws it away, for what that group costs; ProbeFourBands four bands in place
        // of seven.)
        int defocusScale = ProbeEighth ? 8 : DefocusScale;
        int width = Mathf.Max(frame.width / defocusScale, 1), height = Mathf.Max(frame.height / defocusScale, 1);
        NoteDefocusStage(frame, width, height);
        float tanUp = Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float pixelsPerRadian = height / (2f * tanUp);
        float ahead = Mathf.Clamp(Vector3.Dot(_body!.TransformPoint(_objectiveFront) - _renderedFrom, _renderedForward), 0f, MaxEyeDistance);
        // x: 1 over the focus distance (far away: 0); y: a disc's radius in quarter-size pixels per unit of |1/d − 1/s|;
        // z: how far the objective is ahead of the camera; w: the radius it eases toward (quarter-size pixels).
        defocus.SetVector(DefocusLensId, new Vector4(0f, 0.5f * DefocusAperture * pixelsPerRadian, ahead,
            DefocusMostDegrees * Mathf.Deg2Rad * pixelsPerRadian));
        defocus.SetVector(TanHalfId, TanHalf(view, frame));
        defocus.SetVector(DepthTexelId, new Vector4(1f / frame.width, 1f / frame.height, frame.width, frame.height));
        // Where in the depth the picture's (unjittered) point is: a point at p in NDC is drawn at p - jitter, half that
        // in UV. Without it each near outline in the depth walked about the picture's from frame to frame.
        Texture? depthTexture = Shader.GetGlobalTexture(CameraDepthId);
        int depthWidth = depthTexture != null ? depthTexture.width : frame.width, depthHeight = depthTexture != null ? depthTexture.height : frame.height;
        defocus.SetVector(DepthSizeId, new Vector4(depthWidth, depthHeight, 1f / depthWidth, 1f / depthHeight));
        defocus.SetVector(DepthJitterId, new Vector4(-0.5f * _renderedJitter.x, -0.5f * _renderedJitter.y, 0f, 0f));
        // Only about the eyepieces (1.8.194). Measured by a probe that left parts out in turn (1.8.192, 1.8.193; the probe
        // is in the history at 1.8.195, taken out 1.8.196 at the user's word, to be put back to measure what this saves,
        // which is NOT yet known): on an N-15 the eyepieces 8 ms a frame over the game's own picture, 4.3 of it this
        // step; on a PNV-10T this step 3.2 ms, 1.4 of it the bands, 1.8 taking the frame down and laying it back, the
        // fill, the closing and the gathering nothing that shows; all of it over the whole frame: where either eye looks at an
        // eyepiece's glass, at a sixteenth of the frame's size (pass 19), and that spread by RegionReach quarter-size
        // pixels, as far as a band's blur and the wider one after it reach. The heavy passes give back at once elsewhere
        // (InRegion), the last one off the glass itself. Without this frame's glass maps, all over the frame as before.
        RenderTexture? regionLens = null, region = null, regionWide = null;
        defocus.SetFloat(UseRegionId, 0f);
        SetCones(view, defocus, pixelsPerRadian);
        if (_eyesFrame == Time.frameCount && _glassMaps[0] != null && _glassMaps[1] != null)
        {
            int regionWidth = Mathf.Max(width / 4, 1), regionHeight = Mathf.Max(height / 4, 1);
            regionLens = Temporary(regionWidth, regionHeight);
            defocus.SetTexture(GlassAId, _glassMaps[0]);
            defocus.SetTexture(GlassBId, _glassMaps[1]);
            defocus.SetVector(RegionTexelId, new Vector2(1f / regionWidth, 1f / regionHeight));
            Graphics.Blit(Texture2D.blackTexture, regionLens, defocus, 19);
            region = MinMax(regionLens, Mathf.Ceil(RegionReach / 4f), true, defocus);
            if (ProbeDouble == 1)
            {
                RenderTexture again = Temporary(regionWidth, regionHeight);
                Graphics.Blit(Texture2D.blackTexture, again, defocus, 19);
                RenderTexture.ReleaseTemporary(MinMax(again, Mathf.Ceil(RegionReach / 4f), true, defocus));
                RenderTexture.ReleaseTemporary(again);
            }
            defocus.SetTexture(RegionLensId, regionLens);
            defocus.SetTexture(RegionId, region);
            regionWide = MinMax(regionLens, Mathf.Ceil(RegionWideReach / 4f), true, defocus);
            defocus.SetTexture(RegionWideId, regionWide);
            defocus.SetFloat(UseRegionId, 1f);

        }
        // the frame's width over its height, and how far about a magnified sight's lens its eyepiece's own dark ring
        // reaches (of the frame's height): neither blurred
        defocus.SetFloat(AspectId, (float)frame.width / frame.height);
        defocus.SetFloat(ScopeMarginId, 0.04f);
        // A magnified sight's lens mask at a quarter of the size, blurred over that margin: what of the frame is the
        // sight's own, eased (its edge stepped, and differently each frame).
        RenderTexture? scopeSoft = null;
        if (ScopeMasked)
        {
            RenderTexture quarterLens = Temporary(width, height);
            Graphics.Blit(_scopeLens!, quarterLens);
            scopeSoft = Blur(quarterLens, 0.04f * height * 0.5f, defocus);
            RenderTexture.ReleaseTemporary(quarterLens);
        }
        defocus.SetTexture(ScopeSoftId, scopeSoft != null ? scopeSoft : Texture2D.blackTexture);
        BindScope(defocus);

        // Its sizes are in quarter-size pixels as they were set: at 386 of them a radian (a 1440-line frame at the game's
        // field). Scaled by this frame's pixels a radian, not its height alone: with the fisheye on, the frame is rendered
        // over a far wider field, the gun is fewer pixels across while each blur stayed as many, and its dark spread was
        // the wider about it.
        float scale = pixelsPerRadian / DefocusPixelsPerRadianSet;

        // The frame and how near each part of it is, at a quarter of the size.
        RenderTexture qColor = Temporary(width, height), qRad = Temporary(width, height);
        // pass 9 takes the frame by bilinear taps, two pixels each
        FilterMode frameFilter = frame.filterMode;
        frame.filterMode = FilterMode.Bilinear;
        Graphics.Blit(frame, qColor, defocus, 9);
        frame.filterMode = frameFilter;
        // each depth texel's nearest, once, for pass 10
        RenderTexture nearestZ = RenderTexture.GetTemporary(depthWidth, depthHeight, 0, RenderTextureFormat.RFloat);
        nearestZ.filterMode = FilterMode.Point;
        Graphics.Blit(Texture2D.blackTexture, nearestZ, defocus, 20);
        defocus.SetTexture(NearestZId, nearestZ);
        Graphics.Blit(frame, qRad, defocus, 10);
        if (ProbeDouble == 2)
            ProbeAgain(frame, width, height, defocus, 9);
        if (ProbeDouble == 3)
            ProbeAgain(frame, width, height, defocus, 10);
        defocus.SetTexture(NearestZId, Texture2D.blackTexture);
        RenderTexture.ReleaseTemporary(nearestZ);
        // How near, gathered over the frames as the game gathers its picture: the game's camera is jittered by part of a
        // pixel of its render on every frame in a long cycle, and its picture smoothed over them, but not its depth: a
        // thin part (a sight's ring, two or three texels of the depth) covered more texels or fewer as the jitter went,
        // and its blur pulsed while the picture stood still (raw floats of four frames, 2026-11-11). A quarter of this
        // frame's is taken each frame, the rest the gathered one held within what this frame has about each pixel (its
        // three by three): what moves is followed at once, only what stands still is gathered.
        qRad = Gathered(qRad, defocus);
        if (ProbeDouble == 3)
        {
            RenderTexture again = Temporary(width, height);
            defocus.SetTexture(HistoryId, qRad);
            Graphics.Blit(qRad, again, defocus, 18);
            defocus.SetTexture(HistoryId, Texture2D.blackTexture);
            RenderTexture.ReleaseTemporary(again);
        }
        // What is not near (by the nearness just made, not each pixel's own depth taken at the jittered texel nearest
        // it), for what is filled in behind a near thing: each a Gaussian of the quarter-size one (1.5, 4, 10 and 24
        // quarter-size pixels), not halvings, whose pixels jumped as the gun swayed with the breath.
        defocus.SetTexture(QRadId, qRad);
        RenderTexture farQuarter = Temporary(width, height);
        Graphics.Blit(frame, farQuarter, defocus, 3);
        for (int level = 0; level < DefocusLevels; level++)
        {
            _levelFar[level] = BlurWide(farQuarter, DefocusFillSigmas[level] * scale, defocus);
            defocus.SetTexture(FarIds[level], _levelFar[level]);
        }
        if (ProbeDouble == 4)
        {
            RenderTexture again = Temporary(width, height);
            Graphics.Blit(frame, again, defocus, 3);
            for (int level = 0; level < DefocusLevels; level++)
                RenderTexture.ReleaseTemporary(BlurWide(again, DefocusFillSigmas[level] * scale, defocus));
            RenderTexture.ReleaseTemporary(again);
        }
        RenderTexture.ReleaseTemporary(farQuarter);
        // How near, as it is (no line drawn at a threshold: such a line moved from frame to frame).
        RenderTexture nearSoft = Threshold(qRad, -1f, defocus);
        // What the near parts close about (5 quarter-size pixels): a sight's window and the gaps between parts.
        RenderTexture grown = MinMax(nearSoft, 5f * scale, true, defocus), closed = MinMax(grown, 5f * scale, false, defocus);
        RenderTexture.ReleaseTemporary(grown);
        if (ProbeDouble == 5)
        {
            RenderTexture t1 = Threshold(qRad, -1f, defocus);
            RenderTexture t2 = MinMax(t1, 5f * scale, true, defocus);
            RenderTexture.ReleaseTemporary(MinMax(t2, 5f * scale, false, defocus));
            RenderTexture.ReleaseTemporary(t1);
            RenderTexture.ReleaseTemporary(t2);
        }

        defocus.SetTexture(QColorId, qColor);
        defocus.SetTexture(QRadId, qRad);
        defocus.SetTexture(ClosedId, closed);
        // Thin parts taken as the thick ones, everywhere: with a table behind it a sight's thin parts joined the table
        // into one thick near shape and showed full and soft, the look wanted; measured thin against a far scene, they
        // went into it (transparent), and flipped as the gun swung across the edge of what is near. Nothing passes the
        // thin parts' gate, and their layers stay empty.
        defocus.SetTexture(ThickId, Texture2D.blackTexture);
        defocus.SetFloat(ThinNearId, 1e6f);
        // Each near point blurred as much as it is near: in bands of its disc's radius (their shares easing from band to
        // band), each band by DefocusBlurPerRadius of its radius, so the blur grows on from what is just near to the
        // nearest, with no step where what is near begins. One blur for all (the A version's 8) made what was only a
        // little near as soft as the gun.
        RenderTexture thickBlurred = Temporary(width, height), masksBlurred = Temporary(width, height);
        Graphics.Blit(Texture2D.blackTexture, thickBlurred);
        Graphics.Blit(Texture2D.blackTexture, masksBlurred);
        float[] middles = ProbeFourBands ? FourBandMiddles : DefocusBandMiddles;
        for (int pass = 0; pass < (ProbeDouble == 6 ? 2 : 1); pass++)
        for (int band = 0; band < middles.Length; band++)
        {
            float middle = middles[band] * scale;
            float below = band == 0 ? -1f : middles[band - 1] * scale;
            float above = band == middles.Length - 1 ? 1e6f : middles[band + 1] * scale;
            defocus.SetVector(BandHatId, new Vector3(below, middle, above));
            defocus.SetFloat(EncInId, band == (ProbeFourBands ? 2 : DefocusEncBand) ? 1f : 0f);
            RenderTexture layer = Layer(0, width, height, defocus), mask = Layer(2, width, height, defocus);
            // at least a quarter-size pixel: less, a band was shown at a quarter of the size all but unblurred, and moved
            // in its pixels' steps
            float sigma = Mathf.Max(DefocusBlurPerRadius * middle, scale);
            RenderTexture layerBlurred = Blur(layer, sigma, defocus), maskBlurred = Blur(mask, sigma, defocus);
            Graphics.Blit(layerBlurred, thickBlurred, defocus, 16);
            Graphics.Blit(maskBlurred, masksBlurred, defocus, 16);
            RenderTexture.ReleaseTemporary(layer);
            RenderTexture.ReleaseTemporary(mask);
            RenderTexture.ReleaseTemporary(layerBlurred);
            RenderTexture.ReleaseTemporary(maskBlurred);
        }
        // About any near thing (one quarter-size pixel out, eased), what lies behind is the filled-in.
        RenderTexture anyGrown = MinMax(nearSoft, Mathf.Max(1f, Mathf.Round(scale)), true, defocus);
        RenderTexture seam = Blur(anyGrown, scale, defocus);
        RenderTexture.ReleaseTemporary(anyGrown);
        RenderTexture? nearSoftKept = nearSoft;

        made = RenderTexture.GetTemporary(frame.width, frame.height, 0, frame.format);
        defocus.SetTexture(LThickBId, thickBlurred);
        defocus.SetTexture(LThinBId, Texture2D.blackTexture);
        defocus.SetTexture(LThinFId, Texture2D.blackTexture);
        defocus.SetTexture(MaskBId, masksBlurred);
        RenderTexture thickWide = Blur(thickBlurred, DefocusShareSigma * scale, defocus), masksWide = Blur(masksBlurred, DefocusShareSigma * scale, defocus);
        if (ProbeDouble == 7)
        {
            RenderTexture g = MinMax(nearSoftKept!, Mathf.Max(1f, Mathf.Round(scale)), true, defocus);
            RenderTexture.ReleaseTemporary(Blur(g, scale, defocus));
            RenderTexture.ReleaseTemporary(g);
            RenderTexture.ReleaseTemporary(Blur(thickBlurred, DefocusShareSigma * scale, defocus));
            RenderTexture.ReleaseTemporary(Blur(masksBlurred, DefocusShareSigma * scale, defocus));
        }
        defocus.SetTexture(LThickWId, thickWide);
        defocus.SetTexture(MaskWId, masksWide);
        defocus.SetTexture(MaskFId, Texture2D.blackTexture);
        defocus.SetTexture(SeamId, seam);
        Graphics.Blit(frame, made, defocus, 5);
        if (ProbeDouble == 8)
        {
            RenderTexture again = RenderTexture.GetTemporary(frame.width, frame.height, 0, frame.format);
            Graphics.Blit(frame, again, defocus, 5);
            RenderTexture.ReleaseTemporary(again);
        }
        RenderTexture.ReleaseTemporary(nearSoftKept);
        AddTritium(view, made);
        ReleaseMask();
        _blurMask = Temporary(width, height);
        defocus.SetTexture(CoverId, masksBlurred);
        Graphics.Blit(frame, _blurMask, defocus, 6);
        if (ProbeDouble == 9)
        {
            RenderTexture again = Temporary(width, height);
            Graphics.Blit(frame, again, defocus, 6);
            RenderTexture.ReleaseTemporary(again);
        }
        defocus.SetTexture(CoverId, Texture2D.blackTexture);
        foreach (int id in TunerTextureIds)
            defocus.SetTexture(id, Texture2D.blackTexture);
        RenderTexture.ReleaseTemporary(thickBlurred);
        RenderTexture.ReleaseTemporary(masksBlurred);
        defocus.SetTexture(LThickWId, Texture2D.blackTexture);
        defocus.SetTexture(MaskWId, Texture2D.blackTexture);
        RenderTexture.ReleaseTemporary(thickWide);
        RenderTexture.ReleaseTemporary(masksWide);
        RenderTexture.ReleaseTemporary(seam);
        RenderTexture.ReleaseTemporary(qColor);
        RenderTexture.ReleaseTemporary(qRad);
        RenderTexture.ReleaseTemporary(closed);
        defocus.SetTexture(ScopeSoftId, Texture2D.blackTexture);
        if (scopeSoft != null)
            RenderTexture.ReleaseTemporary(scopeSoft);
        defocus.SetFloat(UseRegionId, 0f);
        defocus.SetFloat(UseConeId, 0f);
        defocus.SetTexture(RegionLensId, Texture2D.blackTexture);
        defocus.SetTexture(RegionId, Texture2D.blackTexture);
        defocus.SetTexture(GlassAId, Texture2D.blackTexture);
        defocus.SetTexture(GlassBId, Texture2D.blackTexture);
        if (regionLens != null)
            RenderTexture.ReleaseTemporary(regionLens);
        if (region != null)
            RenderTexture.ReleaseTemporary(region);
        defocus.SetTexture(RegionWideId, Texture2D.blackTexture);
        if (regionWide != null)
            RenderTexture.ReleaseTemporary(regionWide);
        for (int level = 0; level < DefocusLevels; level++)
        {
            defocus.SetTexture(FarIds[level], Texture2D.blackTexture);
            RenderTexture.ReleaseTemporary(_levelFar[level]);
            _levelFar[level] = null;
        }
        if (!_defocusNoted)
        {
            _defocusNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG objective: defocus by bands of nearness (each blurred 0.35 x its radius, shown as against a table), depth jitter-corrected and gathered over frames ({width}x{height} quarter grid, scale {scale:F2}; {(region != null ? "about the eyepieces only" : "all over the frame")}).");
        }
        return true;
    }


    // Bands of a disc's radius (quarter-size pixels at 1440 lines; the most is 20.2) and how much each is blurred per
    // quarter-size pixel of it: the nearest by 0.35 × 20 = 7, a thing spread by 2.5 by under one.
    private static readonly float[] DefocusBandMiddles = { 1f, 2.5f, 4.5f, 7f, 10.5f, 15f, 20.2f };
    private static readonly float[] FourBandMiddles = { 1.5f, 4.5f, 10.5f, 20.2f };   // (TEMPORARY probe's)
    private const int DefocusEncBand = 4;   // what the near parts close about goes with the gun's own (10.5)
    private const float DefocusBlurPerRadius = 0.35f;
    private const float DefocusPixelsPerRadianSet = 386f;
    // How much wider (quarter-size pixels) the layers are blurred again for the share they show by (as against a table).
    private const float DefocusShareSigma = 5f;
    private static RenderTexture? _gatheredQRad;
    private static readonly int HistoryId = Shader.PropertyToID("_History"), TakeId = Shader.PropertyToID("_Take"), TolId = Shader.PropertyToID("_Tol");
    private const float DefocusTake = 0.35f;
    private static RenderTexture Gathered(RenderTexture current, Material defocus)
    {
        ref RenderTexture? held = ref _gatheredQRad;
        if (held == null || held.width != current.width || held.height != current.height)
        {
            held?.Release();
            held = new RenderTexture(current.width, current.height, 0, RenderTextureFormat.ARGBHalf) { name = "Justachae NVG defocus gathered nearness", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            held.Create();
            Graphics.Blit(current, held);
        }
        RenderTexture gathered = Temporary(current.width, current.height);
        defocus.SetTexture(HistoryId, held);
        defocus.SetFloat(TakeId, DefocusTake);
        // how far the jitter moves each (radius, nearness, nearness by Front) at a thin part (raw floats, 2026-11-11: near
        // changed by up to 0.12 a frame where the picture stood still)
        defocus.SetVector(TolId, new Vector4(1.5f, 0.12f, 0.06f, 1f));
        Graphics.Blit(current, gathered, defocus, 18);
        defocus.SetTexture(HistoryId, Texture2D.blackTexture);
        Graphics.Blit(gathered, held);
        RenderTexture.ReleaseTemporary(current);
        return gathered;
    }
    // quarter-size pixels about the glass what lies behind a near thing is taken from: the widest fill blur's reach
    // (24 × 3, halved twice and blurred at a quarter of that) and a little over
    private const float RegionWideReach = 80f;
    private static readonly int RegionWideId = Shader.PropertyToID("_RegionWide");
    // The tubes' cones about their axes, as the frame (rendered from `view`) has them: where the eyepieces show it.
    // Not for a screen's rectangle (the T-7's): there the region by the glass alone, as before.
    private static readonly Vector4[] ConeAxes = new Vector4[4];
    private static readonly int ConeAxisId = Shader.PropertyToID("_ConeAxis"), ConeCosId = Shader.PropertyToID("_ConeCos"),
        UseConeId = Shader.PropertyToID("_UseCone");
    private static void SetCones(Camera view, Material defocus, float pixelsPerRadian)
    {
        bool cone = _device.FieldRect.x <= 0f && _lensNodes.Length > 0;
        defocus.SetFloat(UseConeId, cone ? 1f : 0f);
        if (!cone)
            return;
        Matrix4x4 toView = view.worldToCameraMatrix;
        for (int k = 0; k < ConeAxes.Length; k++)
        {
            Transform? node = k < _lensNodes.Length ? _lensNodes[k] : null;
            if (node == null)
            {
                ConeAxes[k] = Vector4.zero;
                continue;
            }
            Vector3 a = toView.MultiplyVector(-node.forward).normalized;
            ConeAxes[k] = new Vector4(a.x, a.y, -a.z, 1f);
        }
        defocus.SetVectorArray(ConeAxisId, ConeAxes);
        // the field, its fade, and a degree over (the frame taken as unjittered and centred)
        float edge = (_device.FieldDegrees * 0.5f + TubeFieldFade + 1f) * Mathf.Deg2Rad;
        float perRadian = Mathf.Max(pixelsPerRadian, 1f);
        defocus.SetVector(ConeCosId, new Vector3(Mathf.Cos(Mathf.Min(edge, Mathf.PI)),
            Mathf.Cos(Mathf.Min(edge + RegionReach / perRadian, Mathf.PI)), Mathf.Cos(Mathf.Min(edge + RegionWideReach / perRadian, Mathf.PI))));
        NoteConeShare(view, edge + RegionReach / perRadian);
    }

    // TEMPORARY (1.9.21): how much of the frame the heavy passes now work on, once a phase (the probe's).
    private static bool _regionShareAsked;
    private static void NoteConeShare(Camera view, float reach)
    {
        if (_regionShareAsked)
            return;
        _regionShareAsked = true;
        float tanUp = Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad), tanRight = tanUp * view.aspect, limit = Mathf.Cos(reach);
        int inside = 0, total = 0;
        for (int y = 0; y < 45; y++)
            for (int x = 0; x < 80; x++)
            {
                var ray = new Vector3(((x + 0.5f) / 80f * 2f - 1f) * tanRight, ((y + 0.5f) / 45f * 2f - 1f) * tanUp, 1f).normalized;
                float best = -1f;
                foreach (Vector4 axis in ConeAxes)
                    if (axis.w > 0.5f)
                        best = Mathf.Max(best, Vector3.Dot(ray, axis));
                total++;
                if (best >= limit)
                    inside++;
            }
        NewCameraPlugin.Log?.LogInfo($"NVG cost: the near blur works on {100f * inside / total:F0}% of the frame (the tubes' {_device.FieldDegrees:F0} degree cones, the fade and the passes' reach; was 100%)");
    }
    private static void NoteRegionShareUnused(RenderTexture region)
    {
        if (_regionShareAsked || !SystemInfo.supportsAsyncGPUReadback)
            return;
        _regionShareAsked = true;
        int w = region.width, h = region.height;
        UnityEngine.Rendering.AsyncGPUReadback.Request(region, 0, TextureFormat.RGBAHalf, request =>
        {
            if (request.hasError)
                return;
            var data = request.GetData<ushort>();
            int inside = 0, minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (Mathf.HalfToFloat(data[(y * w + x) * 4]) <= 0.001f)
                        continue;
                    inside++;
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                    minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                }
            float box = maxX < 0 ? 0f : (float)(maxX - minX + 1) * (maxY - minY + 1) / (w * h);
            NewCameraPlugin.Log?.LogInfo($"NVG cost: the region about the glass is {100f * inside / (w * h):F0}% of the frame ({w}x{h} at a sixteenth), its bounding box {100f * box:F0}% (x {minX}-{maxX}, y {minY}-{maxY})");
        });
    }
    private static readonly int NearestZId = Shader.PropertyToID("_NearestZ");
    private static readonly int DepthTexelId = Shader.PropertyToID("_DepthTexel"), DepthJitterId = Shader.PropertyToID("_DepthJitter"),
        DepthSizeId = Shader.PropertyToID("_DepthSize"), CameraDepthId = Shader.PropertyToID("_CameraDepthTexture");
    private static readonly int LThickWId = Shader.PropertyToID("_LThickW"), MaskWId = Shader.PropertyToID("_MaskW");
    private static readonly float[] DefocusFillSigmas = { 1.5f, 4f, 10f, 24f };
    private static readonly int BandHatId = Shader.PropertyToID("_BandHat"), EncInId = Shader.PropertyToID("_EncIn"),
        AspectId = Shader.PropertyToID("_Aspect"), ScopeMarginId = Shader.PropertyToID("_ScopeMargin"),
        ScopeSoftId = Shader.PropertyToID("_ScopeSoft");
    private static readonly int QColorId = Shader.PropertyToID("_QColor"), QRadId = Shader.PropertyToID("_QRad"),
        ThickId = Shader.PropertyToID("_Thick"), ClosedId = Shader.PropertyToID("_Closed"), LThickBId = Shader.PropertyToID("_LThickB"),
        LThinBId = Shader.PropertyToID("_LThinB"), LThinFId = Shader.PropertyToID("_LThinF"), MaskBId = Shader.PropertyToID("_MaskB"),
        MaskFId = Shader.PropertyToID("_MaskF"), SeamId = Shader.PropertyToID("_Seam"), RadiusId = Shader.PropertyToID("_Radius"),
        MinMaxModeId = Shader.PropertyToID("_Mode"), SigmaId = Shader.PropertyToID("_Sigma"), WhichId = Shader.PropertyToID("_Which"),
        ThreshId = Shader.PropertyToID("_Thresh"), ScaleId = Shader.PropertyToID("_Scale"), ThinNearId = Shader.PropertyToID("_ThinNear");
    private static readonly int[] TunerTextureIds = { LThickBId, LThinBId, LThinFId, MaskBId, MaskFId, SeamId, QColorId, QRadId, ThickId, ClosedId };

    // (TEMPORARY probe's) one full pass once more, thrown away.
    private static void ProbeAgain(RenderTexture frame, int width, int height, Material defocus, int pass)
    {
        RenderTexture again = Temporary(width, height);
        Graphics.Blit(frame, again, defocus, pass);
        RenderTexture.ReleaseTemporary(again);
    }

    // (TEMPORARY probe's) the size the step works at, once a phase.
    private static int _defocusStageNoted = -1;
    private static void NoteDefocusStage(RenderTexture frame, int width, int height)
    {
        if (_defocusStageNoted == ProbePhaseNow)
            return;
        _defocusStageNoted = ProbePhaseNow;
        NewCameraPlugin.Log?.LogInfo($"NVG cost: the near blur works on a {frame.width}x{frame.height} frame at {width}x{height}; region from the glass {(_eyesFrame == Time.frameCount && _glassMaps[0] != null && _glassMaps[1] != null)}; a magnified sight's lens {ScopeMasked}; field {Camera.main?.fieldOfView:F1} deg.");
    }

    // 1 where how near (green) is above the threshold.
    private static RenderTexture Threshold(RenderTexture source, float threshold, Material defocus)
    {
        RenderTexture result = Temporary(source.width, source.height);
        defocus.SetFloat(ThreshId, threshold);
        Graphics.Blit(source, result, defocus, 12);
        return result;
    }

    // A square min (or max) of red, `radius` texels each way.
    private static RenderTexture MinMax(RenderTexture source, float radius, bool max, Material defocus)
    {
        RenderTexture across = Temporary(source.width, source.height), result = Temporary(source.width, source.height);
        defocus.SetFloat(RadiusId, radius);
        defocus.SetFloat(MinMaxModeId, max ? 1f : 0f);
        defocus.SetVector(StepId, new Vector2(1f, 0f));
        Graphics.Blit(source, across, defocus, 11);
        defocus.SetVector(StepId, new Vector2(0f, 1f));
        Graphics.Blit(across, result, defocus, 11);
        RenderTexture.ReleaseTemporary(across);
        return result;
    }

    private static RenderTexture Layer(int which, int width, int height, Material defocus)
    {
        RenderTexture result = Temporary(width, height);
        defocus.SetFloat(WhichId, which);
        Graphics.Blit(Texture2D.blackTexture, result, defocus, 14);
        return result;
    }

    // A Gaussian of `sigma` texels.
    private static RenderTexture Blur(RenderTexture source, float sigma, Material defocus)
    {
        RenderTexture across = Temporary(source.width, source.height), result = Temporary(source.width, source.height);
        defocus.SetFloat(SigmaId, Mathf.Max(sigma, 0.3f));
        defocus.SetVector(StepId, new Vector2(1f, 0f));
        Graphics.Blit(source, across, defocus, 15);
        defocus.SetVector(StepId, new Vector2(0f, 1f));
        Graphics.Blit(across, result, defocus, 15);
        RenderTexture.ReleaseTemporary(across);
        return result;
    }

    // A wide Gaussian (`sigma` quarter-size pixels): halved until it is a dozen texels or less, then blurred.
    private static RenderTexture BlurWide(RenderTexture source, float sigma, Material defocus)
    {
        RenderTexture current = source;
        while (sigma > 12f && current.width > 8 && current.height > 8)
        {
            RenderTexture half = Temporary(Mathf.Max(current.width / 2, 1), Mathf.Max(current.height / 2, 1));
            Graphics.Blit(current, half, defocus, 7);
            if (current != source)
                RenderTexture.ReleaseTemporary(current);
            current = half;
            sigma /= 2f;
        }
        RenderTexture result = Blur(current, sigma, defocus);
        if (current != source)
            RenderTexture.ReleaseTemporary(current);
        return result;
    }
}
