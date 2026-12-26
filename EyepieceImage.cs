using System;
using System.IO;
using EFT.CameraControl;
using Il2CppInterop.Runtime;
using RenderStackStructure.Core;
using UnityEngine;
using UnityEngine.Rendering;
using GameEffects = RenderStackStructure.Core.ImageEffects;

namespace EFTNewCamera;

// The night vision laid into the lenses, where the game would lay its filter over the whole frame: the frame taken as it
// is there, the game's own filter material run over a copy of it, the copy seen through the lenses alone.
// (From NightVisionComposite.cs for the SPT 5.0.0 line. This game draws its image effects from one command buffer it
// fills each frame before the camera renders: ours goes on the end of the same buffer.)
internal static partial class NightVisionEyepieces
{
    private static readonly int FrameId = Shader.PropertyToID("_JustachaeNvgFrame"), PictureId = Shader.PropertyToID("_JustachaeNvgPicture");
    private static readonly int LightId = Shader.PropertyToID("_JustachaeNvgLight"), LightAId = Shader.PropertyToID("_JustachaeNvgLightA"), LightBId = Shader.PropertyToID("_JustachaeNvgLightB");
    private static readonly int NightVisionId = Shader.PropertyToID("_NightVision"), GlowId = Shader.PropertyToID("_Glow"), DirectionId = Shader.PropertyToID("_Direction"), ModeId = Shader.PropertyToID("_Mode");

    private static Material? _binocular, _glow, _tube, _meshRead;
    private static AssetBundleCreateRequest? _bundle;
    private static bool _bundleFailed, _broken;
    private static IntPtr _nightEffects;            // the main camera's image effects that hold the night vision
    private static IntPtr _otherEffects;

    private const float TryAgainSeconds = 0.25f, FailuresWithin = 60f;
    private const int MostFailures = 5;
    private static float _failedAt = float.NegativeInfinity, _tryAgainAt;
    private static int _failures;
    private static bool ImageReady => _binocular != null && !_broken && GamePatches.Ran[(int)GamePatches.Id.ImageEffects];

    // The fisheye's lens: null until the shaders are read.
    private static Material? _fisheye;
    internal static Material? FisheyeMaterial => LoadShaders() ? _fisheye : null;

    // For ScreenMark: null until the shaders are read.
    internal static Material? TubeMaterial => LoadShaders() ? _tube : null;

    // The shaders beside the mod's DLL, read without holding the game up.
    private static bool LoadShaders()
    {
        if (_binocular != null)
            return true;
        if (_bundleFailed)
            return false;
        if (_bundle == null)
        {
            string path = Path.Combine(Path.GetDirectoryName(typeof(NightVisionEyepieces).Assembly.Location) ?? "", "nightvision.bundle");
            if (!File.Exists(path))
            {
                _bundleFailed = true;
                Plugin.Log?.LogWarning("Eyepieces: nightvision.bundle is not beside the mod's DLL; the night vision stays the game's own.");
                return false;
            }
            _bundle = AssetBundle.LoadFromFileAsync(path);
            return false;
        }
        if (!_bundle.isDone)
            return false;
        AssetBundle? bundle = _bundle.assetBundle;
        Material? Of(string name)
        {
            foreach (UnityEngine.Object asset in _loaded!)
            {
                if (asset != null && asset.name == name && asset.TryCast<Shader>() is Shader shader && shader.isSupported)
                    return new Material(shader) { name = name, hideFlags = HideFlags.DontSave };
            }
            Plugin.Log?.LogWarning($"Eyepieces: the shader {name} is missing or does not run here.");
            return null;
        }
        _loaded = bundle != null ? bundle.LoadAllAssets(Il2CppType.Of<Shader>()) : null;
        Material? binocular = null;
        if (_loaded != null)
        {
            _glow = Of("Justachae/NVG/Glow");
            _tube = Of("Justachae/NVG/Tube");
            _meshRead = Of("Justachae/NVG/MeshRead");
            _air = Of("Justachae/NVG/AirLight");
            _laser = Of("Justachae/NVG/Laser");
            _housing = Of("Justachae/NVG/Housing");
            _irLight = Of("Justachae/NVG/IrLight");
            _directMaterial = Of("Justachae/NVG/Direct");
            _lensMapMaterial = Of("Justachae/NVG/LensMask");
            _defocus = Of("Justachae/NVG/Defocus");
            _thermalScreen = Of("Justachae/NVG/ThermalScreen");
            _fisheye = Of("Justachae/Fisheye");
            binocular = Of("Justachae/NVG/Binocular");
        }
        if (binocular == null || _glow == null || _tube == null || _directMaterial == null || _lensMapMaterial == null)
        {
            _bundleFailed = true;
            Plugin.Log?.LogWarning("Eyepieces: the shaders did not load; the night vision stays the game's own.");
            return false;
        }
        _quad = Quad("Justachae NVG quad", 1e6f);
        _card = Quad("Justachae NVG lens card", 2f);
        _binocular = binocular;
        // What this step has not brought over yet, given as none.
        _binocular.SetFloat(ModeId, 1f);
        _binocular.SetTexture(Shader.PropertyToID("_Fused"), Texture2D.blackTexture);
        Plugin.Log?.LogInfo("Eyepieces: the shaders are loaded.");
        return true;
    }

    private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Object>? _loaded;

    private static void ReleaseTargets()
    {
        for (int side = 0; side < 2; side++)
        {
            Drop(ref _lensMaps[side]);
            Drop(ref _glassMaps[side]);
            _lensTargets[side] = null;
        }
        ReleaseBeams();
        ReleaseSightPicture();
        ReleaseIrLights();
        ReleaseHousing();
        ReleaseNear();
    }

    // The game's image effects of one camera, just put into their command buffer (before the camera renders, its
    // projection already as it is drawn with).
    internal static void ImageEffectsPostfix(GameEffects __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.ImageEffects] = true;
        if (_body is null && !_filled && !_shadersPlain && !FilterOff && !Fisheye.On || __instance.Pointer == _otherEffects)
            return;
        FeatureContext context = __instance._featureContext;
        Camera camera = context.Camera;
        if (!Il2.Same(camera, NewCameraSwitch.GameCamera))
            return;
        if (__instance.Pointer != _nightEffects)
        {
            if (!__instance._effectsByType.ContainsKey(Il2CppType.Of<RenderStackStructure.ImageEffects.NightVisionStructure.NightVision>()))
            {
                _otherEffects = __instance.Pointer;
                return;
            }
            _nightEffects = __instance.Pointer;
        }
        try
        {
            Render(__instance, context, camera);
        }
        catch (Exception e)
        {
            // The game's own filter for a moment, then the eyepieces anew; for good only if it goes on failing.
            _broken = true;
            float now = Time.unscaledTime;
            _failures = now - _failedAt > FailuresWithin ? 1 : _failures + 1;
            _failedAt = now;
            _tryAgainAt = _failures < MostFailures ? now + TryAgainSeconds : float.PositiveInfinity;
            Plugin.Log?.LogError($"Eyepieces: drawing them failed; the night vision is the game's own {(_failures < MostFailures ? "for a moment" : "from now on")}: {e}");
            try
            {
                Release();
            }
            catch (Exception again)
            {
                Il2.Once($"Eyepieces: letting go failed too: {again}");
            }
        }
        Fisheye.Draw(context, camera, __instance._injectionPoint, __instance.HasEnabledEffects);
    }

    private static bool _filled, _orderNoted;

    // Said once: what the game draws over the frame before and after the lenses are laid in.
    private static void NoteOrder(GameEffects effects, Camera camera)
    {
        System.Text.StringBuilder text = new("Eyepieces: before them");
        Il2CppSystem.Collections.Generic.List<IImageEffect> list = effects._imageEffects;
        for (int i = 0; i < list.Count; i++)
            text.Append(i == 0 ? " " : ", ").Append(list[i].Cast<Il2CppSystem.Object>().GetIl2CppType().Name).Append(list[i].IsEnabled ? " (on)" : "");
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].TryCast<RenderStackStructure.ImageEffects.DesaturateStructure.Desaturate>() is { } grey)
                text.Append($" (night-vision share of the greying {grey.NvRatio:0.00})");
        }
        string ours = effects._commandBuffer.name;
        text.Append($"; drawn in \"{ours}\"");
        foreach (CameraEvent at in new[] { CameraEvent.BeforeImageEffects, CameraEvent.AfterImageEffects, CameraEvent.AfterEverything })
        {
            text.Append($"; {at}:");
            foreach (CommandBuffer buffer in camera.GetCommandBuffers(at))
                text.Append(' ').Append(buffer.name).Append(',');
        }
        Plugin.Log?.LogInfo(text.ToString());
    }

    private static void Render(GameEffects effects, FeatureContext context, Camera camera)
    {
        KeepShadersPlain(FilterOff);
        if (!_direct || _placedFrame != Time.frameCount)
        {
            if (_filled)
                ClearBuffers();
            _filled = false;
            return;
        }
        ClearBuffers();
        _filled = true;
        InjectionPoint point = effects._injectionPoint;
        RenderTextureDescriptor size = context.GetActiveTargetDescriptor(point);
        size.depthBufferBits = 0;
        size.msaaSamples = 1;
        if (size.width != _outWidth || size.height != _outHeight)
        {
            _outWidth = size.width;
            _outHeight = size.height;
        }
        _drawnWidth = camera.pixelWidth;
        _drawnHeight = camera.pixelHeight;
        PrepareEyes(camera);
        // With an effect of the game's before ours the frame is where they leave it; with none, where they would find it.
        bool enabled = effects.HasEnabledEffects;
        RenderTargetIdentifier frame = enabled ? context.GetCameraTarget(point) : context.GetCurrentActive(point);
        Compose(effects, context, point, frame, size);
        if (Active && !_orderNoted)
        {
            _orderNoted = true;
            NoteOrder(effects, camera);
        }
        Il2.Once($"Eyepieces: the frame there is {size.width}x{size.height} {size.graphicsFormat}, at {point}, {(enabled ? "after the game's effects" : "with none of the game's effects on")}; the camera draws {camera.pixelWidth}x{camera.pixelHeight}.");
    }

    private static void Compose(GameEffects effects, FeatureContext context, InjectionPoint point, RenderTargetIdentifier target, RenderTextureDescriptor size)
    {
        // The bare eye aiming and leading: the frame as it is, and the tubes' picture not made at all.
        if (PictureUnseen && !_gunsDrawn)
        {
            Il2.Once("Eyepieces: the bare eye aims and leads: the tubes' picture is not made while none of it is seen.");
            return;
        }
        CommandBuffer buffer = effects._commandBuffer;
        buffer.BeginSample("Justachae NVG eyepieces");
        RenderTargetIdentifier frame = new RenderTargetIdentifier(FrameId), picture = new RenderTargetIdentifier(PictureId);
        buffer.GetTemporaryRT(FrameId, size, FilterMode.Bilinear);
        buffer.Blit(target, frame);
        Material? filter = Active && !_thermalNow && !_device.Thermal ? NightMaterial() : null;
        int pictureId = PictureId;
        if (filter != null)
        {
            // The light that reaches the tube first, then the objective's blur, then the tube.
            bool dimmed = SightDimmed(buffer, frame, size, context.Camera, out RenderTargetIdentifier reaching);
            bool beams = WithBeams(buffer, ref reaching, size, context.Camera);   // and infrared lights
            bool blurred = NearBlurred(buffer, reaching, size, context.Camera, out RenderTargetIdentifier seen, out Pic cover);
            // Tritium's discs are the lens's too, but asked for on their own: with the near blur off they lie over the frame as it is.
            bool vials = TritiumSeen(size, context.Camera);
            bool copied = vials && !blurred;
            if (copied)
            {
                RenderTargetIdentifier own = new RenderTargetIdentifier(VialSeenTempId);
                buffer.GetTemporaryRT(VialSeenTempId, size, FilterMode.Bilinear);
                buffer.Blit(seen, own);
                seen = own;
            }
            if (vials)
                LayTritium(buffer, seen, size, context.Camera);
            filter.EnableKeyword(RenderStackStructure.ImageEffects.NightVisionStructure.NightVision.NightVisionNoiseKeyword);
            buffer.GetTemporaryRT(PictureId, size, FilterMode.Bilinear);
            buffer.Blit(seen, picture, filter);
            if (blurred && cover.Width > 0)
            {
                RenderTargetIdentifier eased = new RenderTargetIdentifier(EasedId);
                buffer.GetTemporaryRT(EasedId, size, FilterMode.Bilinear);
                Draw(picture, size.width, size.height, eased, GrainPass);
                buffer.ReleaseTemporaryRT(PictureId);
                picture = eased;
                pictureId = EasedId;
                NearDone(buffer, cover);
            }
            if (copied)
                buffer.ReleaseTemporaryRT(VialSeenTempId);
            if (beams)
                buffer.ReleaseTemporaryRT(WithBeamsId);
            if (dimmed)
                buffer.ReleaseTemporaryRT(DimmedId);
            buffer.SetGlobalTexture(NightVisionId, picture);
        }
        else if (_thermalNow)
            ComposeHeat(buffer, frame, size, context.Camera);
        else
            buffer.SetGlobalTexture(NightVisionId, new RenderTargetIdentifier(Texture2D.blackTexture));
        bool glow = EyepieceGlow && filter != null;
        if (glow)
            Glow(buffer, frame, size);
        else
            buffer.SetGlobalTexture(GlowId, new RenderTargetIdentifier(Texture2D.blackTexture));
        buffer.Blit(frame, target, _binocular, 0);
        if (_gunsDrawn)
            LayBareEye(buffer, target, frame, size, context, point, effects);
        if (glow)
            buffer.ReleaseTemporaryRT(LightAId);
        if (filter != null || _thermalNow)
            buffer.ReleaseTemporaryRT(pictureId);
        buffer.ReleaseTemporaryRT(FrameId);
        buffer.EndSample("Justachae NVG eyepieces");
    }

    private static Material? NightMaterial()
    {
        Material? material = Filter()?._nightVisionEffect?._material;
        if (material == null)
            Il2.Once("Eyepieces: the game's night-vision material was not found; the lenses are dark.");
        return material != null ? material : null;
    }

    // The lenses' light alone, spread wide and soft.
    private static void Glow(CommandBuffer buffer, RenderTargetIdentifier frame, RenderTextureDescriptor size)
    {
        _glow!.CopyPropertiesFromMaterial(_binocular);
        int width = Mathf.Max(size.width / 4, 1), height = Mathf.Max(size.height / 4, 1), half = Mathf.Max(width / 2, 1), low = Mathf.Max(height / 2, 1);
        RenderTargetIdentifier light = new RenderTargetIdentifier(LightId), a = new RenderTargetIdentifier(LightAId), b = new RenderTargetIdentifier(LightBId);
        buffer.GetTemporaryRT(LightId, width, height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        buffer.GetTemporaryRT(LightAId, half, low, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        buffer.GetTemporaryRT(LightBId, half, low, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        buffer.Blit(frame, light, _glow, 0);
        buffer.Blit(light, a);
        buffer.ReleaseTemporaryRT(LightId);
        for (int i = 0; i < 2; i++)
        {
            buffer.SetGlobalVector(DirectionId, new Vector4(1f, 0f, 0f, 0f));
            buffer.Blit(a, b, _glow, 1);
            buffer.SetGlobalVector(DirectionId, new Vector4(0f, 1f, 0f, 0f));
            buffer.Blit(b, a, _glow, 1);
        }
        buffer.ReleaseTemporaryRT(LightBId);
        buffer.SetGlobalTexture(GlowId, a);
    }

    // The game's filter over the whole frame, and its goggles' mask, left out on the main camera while the lenses show it.
    internal static bool FilterPrefix(RenderStackStructure.ImageEffects.NightVisionStructure.NightVision __instance, ref RenderResult __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.NightFilter] = true;
        if (!FilterOff || !Il2.Same(__instance._camera, NewCameraSwitch.GameCamera))
            return true;
        __result = RenderResult.Skip;
        return false;
    }

    internal static bool MaskPrefix(RenderStackStructure.ImageEffects.TextureMaskStructure.TextureMask __instance, ref RenderResult __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.NightMask] = true;
        // (One mask for both kinds of goggles: left out for the kind that is on.)
        bool night = FilterOff && Filter() is { On: true } filter && Il2.Same(__instance, filter._textureMaskEffect);
        bool thermal = !night && HeatOff && HeatFilter() is { On: true } heat && Il2.Same(__instance, heat._textureMaskEffect);
        if (!night && !thermal || !Il2.Same(__instance._camera, NewCameraSwitch.GameCamera))
            return true;
        __result = RenderResult.Skip;
        return false;
    }
}
