using System;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using RenderStackStructure.ScopeMaskRenderingStructure;
using UnityEngine;
using UnityEngine.Rendering;
using GameEffects = RenderStackStructure.Core.ImageEffects;

namespace EFTNewCamera;

// What the bare eye sees, laid over the goggle eye's picture once the eyepieces are drawn: its gun, its sight's picture and
// mark, and through a red dot's window the frame as it is without night vision.
// The sight's picture and mark are the game's own drawing, only at another moment and from another eye: it draws both from
// the camera, before the eyepieces, so while the bare eye aims that is held back and asked for here instead.
// (From TwoEyes.cs, TakeEye, DrawLensLayer and DrawCollimator, for the SPT 5.0.0 line.)
internal static partial class NightVisionEyepieces
{
    private static readonly int BlurAId = Shader.PropertyToID("_JustachaeGunBlurA"), BlurBId = Shader.PropertyToID("_JustachaeGunBlurB"), LensMaskTempId = Shader.PropertyToID("_JustachaeLensMask"), WindowTempId = Shader.PropertyToID("_JustachaeWindowMask"),
        OtherId = Shader.PropertyToID("_Other"), LensLayerId = Shader.PropertyToID("_LensLayer"), LensMaskId = Shader.PropertyToID("_LensMask"), GunShareId = Shader.PropertyToID("_GunShare"), LensShareId = Shader.PropertyToID("_LensShare"),
        WindowShareId = Shader.PropertyToID("_WindowShare"), BareLasersId = Shader.PropertyToID("_BareLasers"), WindowMaskId = Shader.PropertyToID("_WindowMask"), SceneBareId = Shader.PropertyToID("_SceneBare"),
        WindowWorldId = Shader.PropertyToID("_WindowWorld"), WindowDepthId = Shader.PropertyToID("_WindowDepth"), BareLitId = Shader.PropertyToID("_BareLit"), BlurStepId = Shader.PropertyToID("_BlurStep");

    private static ScopeOverlayRenderer? _lensOf;       // the game's drawing of the sight's picture held back this frame
    private static int _lensHeld = -100;
    private static CrosshairEffect? _markOf;
    private static int _markHeld = -100;
    private static ImageEffectContext? _context;       // ours, for the game's effects asked for here
    private static IntPtr _contextOf;
    // The effects by which the game grades the frame, in its order, the sight's mark among them: what the bare eye sees is
    // taken apart before them and laid over after, so it is put through them too. (Those of one plain drawing each, that
    // keep nothing from frame to frame: read from 1.3.5's machine code. Not the bloom, the sharpening and the blood.)
    private static readonly System.Collections.Generic.List<(IImageEffect Effect, bool Mark)> _grading = new();
    private static readonly string[] GradingNames = { "Tonemapping", "Vignette", "CrosshairEffect", "ColorCorrectionCurves", "Vintage", "Grayscale", "Desaturate" };
    private static bool _askedByUs, _bareNoted;

    // The guns will be drawn for each eye this frame.
    private static bool Holding(Camera? camera) => !_broken && TwoEyes.GunHidden && Il2.Same(camera, NewCameraSwitch.GameCamera);

    private static Matrix4x4 BareView(Camera camera) => camera.worldToCameraMatrix * Matrix4x4.Translate(-TwoEyes.BareShift(camera.transform.rotation));

    // Where the sight's glass is on the screen, for its mark to be cut to: from the bare eye.
    internal static void ScopeMaskPrefix(ScopeOverlayRenderer __instance, out bool __state)
    {
        GamePatches.Ran[(int)GamePatches.Id.ScopeMask] = true;
        __state = false;
        Camera? camera = __instance._featureContext?.Camera;
        if (!Holding(camera))
            return;
        __state = true;
        __instance._commandBufferBeforeGBuffer.SetViewProjectionMatrices(BareView(camera!), camera!.projectionMatrix);
    }

    internal static void ScopeMaskPostfix(ScopeOverlayRenderer __instance, bool __state)
    {
        if (!__state)
            return;
        Camera camera = __instance._featureContext.Camera;
        __instance._commandBufferBeforeGBuffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
    }

    internal static bool LensPrefix(ScopeOverlayRenderer __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.ScopeLens] = true;
        if (_askedByUs || !Holding(__instance._featureContext?.Camera))
            return true;
        _lensOf = __instance;
        _lensHeld = Time.frameCount;
        return false;
    }

    // The sight's mark: held back with its glass (true: the game goes on with it).
    internal static bool MarkPrefix(CrosshairEffect effect, ImageEffectContext context, ref RenderResult result)
    {
        if (_askedByUs || !Holding(context.Camera))
            return true;
        _markOf = effect;
        _markHeld = Time.frameCount;
        result = RenderResult.Skip;
        return false;
    }

    // target: the frame with the eyepieces done; scene: as it was before them.
    private static void LayBareEye(CommandBuffer buffer, RenderTargetIdentifier target, RenderTargetIdentifier scene, RenderTextureDescriptor size, FeatureContext context, InjectionPoint point, GameEffects effects)
    {
        Camera camera = context.Camera;
        Material tube = _tube!;
        int width = size.width, height = size.height, frame = Time.frameCount;
        Matrix4x4 view = camera.worldToCameraMatrix, projection = camera.projectionMatrix, steady = camera.nonJitteredProjectionMatrix, bareView = BareView(camera);
        Vector3 place = camera.transform.position, eye = place + TwoEyes.BareShift(camera.transform.rotation);
        RenderTargetIdentifier black = new RenderTargetIdentifier(Texture2D.blackTexture);
        RenderTexture done = Same(DoneAt, size, "two eyes' frame");
        buffer.Blit(target, Of(done));

        Renderer? lensRenderer = OpticPicture.LensNow;
        bool lens = lensRenderer != null && _lensOf is not null && _lensHeld >= frame - 1 && lensRenderer.enabled && lensRenderer.gameObject.activeInHierarchy;
        bool mark = _markOf is not null && _markHeld >= frame - 1 && _markOf.IsEnabled;
        // Whose mark it is: the lens's own, or a red dot's, also with a thermal screen lit beside it on the gun (up to
        // 3.0.0-dev.54 the screen was taken for the sight aimed through, and the red dot's mark not drawn at all).
        bool lensMark = lens && !OpticPicture.ScreenBeside;
        if (_context == null || _contextOf != effects.Pointer)
            FindGrading(effects, context, buffer, point);

        // Its gun, the more blurred the further the aim is from up: it comes out of the goggle's picture of the gun.
        RenderTexture bare = _bareNow!;
        float blur = TwoEyes.GunBlurNow;
        bool blurred = blur > 0.01f;
        if (blurred)
        {
            int w = bare.width, h = bare.height;
            float step = blur * h * 0.003f;   // (pixels from one sample to the next; four each way)
            RenderTargetIdentifier a = new RenderTargetIdentifier(BlurAId), b = new RenderTargetIdentifier(BlurBId);
            buffer.GetTemporaryRT(BlurAId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
            buffer.GetTemporaryRT(BlurBId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
            buffer.SetGlobalVector(BlurStepId, new Vector4(step / w, 0f, 0f, 0f));
            buffer.Blit(Of(bare), a, tube, GunBlurPass);
            buffer.SetGlobalVector(BlurStepId, new Vector4(0f, step / h, 0f, 0f));
            buffer.Blit(a, b, tube, GunBlurPass);
        }
        RenderTargetIdentifier gun = blurred ? new RenderTargetIdentifier(BlurBId) : Of(bare);

        // Its gun and its sight's picture, as the camera drew them, graded as the frame was.
        RenderTexture lit = Same(LayerAt, size, "bare eye's view"), other = Same(MarkedAt, size, "bare eye's view graded");
        if (lens)
        {
            // (The game lays the sight's picture on the frame itself: taken from there, the frame put back below.)
            buffer.Blit(gun, target);
            LookFrom(buffer, bareView, steady, eye);
            RecordLens(buffer);
            buffer.Blit(target, Of(lit));
        }
        else
            buffer.Blit(gun, Of(lit));
        LookFrom(buffer, bareView, steady, eye);
        int graded = 0;
        for (int i = 0; i < _grading.Count; i++)
        {
            (IImageEffect effect, bool itsMark) = _grading[i];
            if (itsMark ? !lensMark || !mark : !effect.IsEnabled)
                continue;
            _context!.Prepare(lit, other);
            if (!(itsMark ? DrawMark() : effect.Render(_context) == RenderResult.Execute))
                continue;
            (lit, other) = (other, lit);
            graded++;
        }
        if (lens)
        {
            buffer.GetTemporaryRT(LensMaskTempId, width, height, 0, FilterMode.Bilinear, RenderTextureFormat.R8);
            buffer.SetRenderTarget(new RenderTargetIdentifier(LensMaskTempId));
            buffer.ClearRenderTarget(false, true, Color.clear);
            buffer.SetViewProjectionMatrices(bareView, steady);
            buffer.DrawRenderer(lensRenderer, tube, 0, LensSolidPass);
        }
        buffer.SetGlobalTexture(BareLitId, Of(lit));
        buffer.SetGlobalTexture(LensLayerId, lens ? Of(lit) : black);
        buffer.SetGlobalTexture(LensMaskId, lens ? new RenderTargetIdentifier(LensMaskTempId) : black);

        // The windows of its red dots.
        bool windows = TwoEyes.GunHasGlass;
        if (windows)
        {
            Matrix4x4 turned = view;
            turned.SetColumn(3, new Vector4(0f, 0f, 0f, 1f));
            buffer.GetTemporaryRT(WindowTempId, width, height, 0, FilterMode.Bilinear, RenderTextureFormat.R8);
            buffer.SetRenderTarget(new RenderTargetIdentifier(WindowTempId));
            buffer.ClearRenderTarget(false, true, Color.clear);
            buffer.SetViewProjectionMatrices(turned, steady);
            Matrix4x4 fromEye = Matrix4x4.Translate(place - eye);
            foreach (TwoEyes.GunPart part in TwoEyes.Gun)
            {
                if (!part.Shown)
                    continue;
                for (int s = 0; s < Mathf.Min(part.Materials.Length, part.Subs); s++)
                {
                    if (part.Glass[s])
                        buffer.DrawMesh(part.Skin != null ? part.Baked! : part.Mesh!, fromEye * part.FromCamera, tube, s, LensSolidPass);
                }
            }
        }
        LookFrom(buffer, view, projection, place);
        buffer.SetGlobalTexture(WindowMaskId, windows ? new RenderTargetIdentifier(WindowTempId) : black);
        buffer.SetGlobalTexture(SceneBareId, scene);
        // In a window the two eyes' views stand apart, each layer moved over to its own eye's place by the depth at the pixel.
        // (A raw depth to metres: 1 / (y * raw + z), the depth reversed as on every machine this game runs on.)
        float scale = 0.5f * projection.m00, near = camera.nearClipPlane, far = camera.farClipPlane;
        Vector2 across = TwoEyes.Across;
        buffer.SetGlobalVector(WindowWorldId, new Vector4(scale * across.x, (far / near - 1f) / far, 1f / far, scale * across.y));
        buffer.SetGlobalTexture(WindowDepthId, Of(_kept[GoggleDepthAt]!));

        buffer.SetGlobalTexture(OtherId, gun);
        buffer.SetGlobalTexture(BareLasersId, black);   // (not brought over yet: the lasers on that gun)
        buffer.SetGlobalFloat(GunShareId, TwoEyes.GunShareNow);
        buffer.SetGlobalFloat(LensShareId, TwoEyes.LensShareNow);
        buffer.SetGlobalFloat(WindowShareId, TwoEyes.WindowShareNow);

        float markShare = TwoEyes.MarkShareNow;
        bool dot = mark && !lensMark && markShare > 0.002f, dotDrew = false;
        if (!dot)
            buffer.Blit(Of(done), target, tube, GunAndLensPass);
        else
        {
            // A red dot's mark, over all of it.
            RenderTexture laid = other, marked = Same(MarkAt, size, "red dot's mark");
            buffer.Blit(Of(done), Of(laid), tube, GunAndLensPass);
            LookFrom(buffer, bareView, steady, eye);
            _context!.Prepare(laid, marked);
            dotDrew = DrawMark();
            LookFrom(buffer, view, projection, place);
            if (dotDrew && markShare < 0.999f)
            {
                // (Seen in part: the frame with it over the one without, by the gun's own pass, as if all of it were gun.)
                buffer.SetGlobalTexture(BareLitId, Of(marked));
                buffer.SetGlobalTexture(OtherId, new RenderTargetIdentifier(Texture2D.whiteTexture));
                buffer.SetGlobalTexture(LensMaskId, black);
                buffer.SetGlobalTexture(WindowMaskId, black);
                buffer.SetGlobalFloat(GunShareId, markShare);
                buffer.Blit(Of(laid), target, tube, GunAndLensPass);
            }
            else
                buffer.Blit(Of(dotDrew ? marked : laid), target);
        }
        if (blurred)
        {
            buffer.ReleaseTemporaryRT(BlurAId);
            buffer.ReleaseTemporaryRT(BlurBId);
        }
        if (lens)
            buffer.ReleaseTemporaryRT(LensMaskTempId);
        if (windows)
            buffer.ReleaseTemporaryRT(WindowTempId);
        buffer.SetGlobalTexture(CameraDepthId, Of(BuiltinRenderTextureType.ResolvedDepth));
        if (!_bareNoted && TwoEyes.LensShareNow > 0.1f)
        {
            _bareNoted = true;
            Plugin.Log?.LogInfo($"Two eyes: the bare eye's gun laid over ({TwoEyes.State}): share {TwoEyes.GunShareNow:0.00}, blur {blur:0.00}, the sight's picture {lens} (held back {frame - _lensHeld} frames ago), its mark {mark}{(dot ? $", a red dot's, drawn {dotDrew}" : "")}, windows {windows}; graded by {graded} of the game's effects.");
        }
    }

    private static void LookFrom(CommandBuffer buffer, Matrix4x4 view, Matrix4x4 projection, Vector3 place)
    {
        buffer.SetViewProjectionMatrices(view, projection);
        buffer.SetGlobalVector(CameraPlaceId, new Vector4(place.x, place.y, place.z, 1f));
    }

    private static void FindGrading(GameEffects effects, FeatureContext context, CommandBuffer buffer, InjectionPoint point)
    {
        _context = new ImageEffectContext(context, buffer, point);
        _contextOf = effects.Pointer;
        _grading.Clear();
        string found = "";
        Il2CppSystem.Collections.Generic.List<IImageEffect> list = effects._imageEffects;
        for (int i = 0; i < list.Count; i++)
        {
            string name = list[i].Cast<Il2CppSystem.Object>().GetIl2CppType().Name;
            if (Array.IndexOf(GradingNames, name) < 0)
                continue;
            _grading.Add((list[i], name == "CrosshairEffect"));
            found += " " + name;
        }
        Plugin.Log?.LogInfo($"Two eyes: what the bare eye sees is graded by{found}.");
    }

    private static void RecordLens(CommandBuffer into)
    {
        ScopeOverlayRenderer overlay = _lensOf!;
        CommandBuffer own = overlay._lensCommandBuffer;
        _askedByUs = true;
        overlay._lensCommandBuffer = into;
        try
        {
            overlay.RecordLens();
        }
        finally
        {
            overlay._lensCommandBuffer = own;
            _askedByUs = false;
        }
    }

    private static bool DrawMark()
    {
        _askedByUs = true;
        try
        {
            return _markOf!.Render(_context) == RenderResult.Execute;
        }
        finally
        {
            _askedByUs = false;
        }
    }

    // One of our own of just the frame's kind.
    private static RenderTexture Same(int at, RenderTextureDescriptor size, string name)
    {
        RenderTexture? texture = _kept[at];
        if (texture is not null && texture != null && texture.width == size.width && texture.height == size.height && texture.graphicsFormat == size.graphicsFormat)
            return texture;
        Drop(ref _kept[at]);
        texture = new RenderTexture(size) { name = "Justachae " + name, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
        texture.Create();
        _kept[at] = texture;
        return texture;
    }
}
