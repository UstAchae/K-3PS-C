using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using EFT.Visual;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

namespace EFTNewCamera;

// Thermal goggles (the T-7): the game turns every material on the main camera to heat for the whole frame, so that
// frame has no naked scene left for around the eyepieces. A thermal scope is done the other way: the main camera
// stays as it is and the scope's own camera renders the scene a second time with its own ThermalVision. So here: the
// game's thermal on the main camera is kept off while the eyepieces take the goggles, and a camera of our own, made
// from the same prefab the game makes its scope camera from, renders the thermal picture from the main camera's
// place and view (the device and its mount hidden as for the main camera), with the goggles' settings as the game
// gave them to the main camera's ThermalVision. The eyepieces show it as they show BRNVG's picture (LensPicture).
// (Taken out with the eyepieces-only branch, 2026-11-15, the goggles left to the game's picture over the whole frame;
// back 1.8.168 at the user's word, as 1.8.2 had it. The device is out of this camera's sight as it is out of the main
// camera's: HideDevice has its renderers casting shadows only by the time this renders.)
internal static partial class NightVisionEyepieces
{
    private static Camera? _thermalCamera;
    private static ThermalVision? _thermal;            // ours
    private static ThermalVision? _heldOff;            // the main camera's, kept off
    private static bool _thermalWanted;                // what the game last asked of it
    private static bool _switchingMain;
    private static RenderTexture? _thermalPicture;
    private static ThermalVisionDevice? _thermalDarkened;
    private static CommandBuffer? _thermalFinish;
    private static bool _effectsCopied;
    // Found 2026-11-22 (1.8.185, pictures saved of one run, and each way timed over 200 frames):
    //  - The goggles' sharpening (reach 5, bias 2) is not what made the edges come in steps: still, the picture at that
    //    reach has clean edges. It is as the game has it.
    //  - Moving, the picture came in streaks and blocks: the game holds the goggles' frame for a few frames at a time
    //    (IsFpsStuck, on for the main camera's ThermalVision), a frame standing still on the screen while the hold
    //    over frames below follows the world; the two together tore it. Not held on ours.
    //  - 15.8 ms a frame as it was; 15.2 without the effects copied from the main camera, 15.3 without them and our
    //    camera's post-processing layer (nothing to gain there); 13.6 with the MAIN camera's layer off.
    //  - The game's own picture of the goggles, from where this mod has the camera, is the inside of the eyecups over the
    //    whole frame: nothing to hold ours against.

    // The picture held over frames (NvgIrLight.shader pass 6). The vanilla goggles' frame is the main camera's, jittered
    // and smoothed over frames by the game; ours was one sample a pixel from a camera not jittered, and every edge in
    // it crawled with the breathing (the user's, 2026-11-22: "跟 ENVG-B 遇到的波动差不多"). So: our camera jittered
    // by a sub-pixel pattern (its own layer's, when that has temporal anti-aliasing on; else one of our own), and its
    // frame blended into the frames before. Where: after the goggles' own passes (their grain with them) and before
    // the one the SSAA stage gives the main camera's (FinishThermal), which is where the game's smoothing stands for
    // the main camera's frame: the grain is smoothed with the rest, as the vanilla goggles' is. (1.8.171 had it
    // before the goggles' passes, the grain left whole and new every frame: the user's "感觉还是有噪点".)
    private static CommandBuffer? _thermalHold;
    private static Material? _thermalHoldMaterial;
    private static readonly RenderTexture?[] _thermalHistory = new RenderTexture?[2];
    private static int _thermalHistoryNow, _thermalHeldFrame = -10, _thermalJitterAt;
    private static Matrix4x4 _thermalThen;
    private static bool _thermalJitterHooked, _thermalHoldNoted;
    private const int ThermalHoldPass = 6;            // NvgIrLight.shader
    private const float ThermalHoldShare = 0.12f;     // how much of each new frame goes in
    private const int ThermalJitterCount = 8;
    private static readonly int ThermalHistoryId = Shader.PropertyToID("_ThermalHistory");
    private static readonly int ThermalFrameId = Shader.PropertyToID("_JustachaeThermalFrame");
    private static readonly int ThermalClipToWorldId = Shader.PropertyToID("_ThermalClipToWorld");
    private static readonly int ThermalNowId = Shader.PropertyToID("_ThermalNow");
    private static readonly int ThermalThenId = Shader.PropertyToID("_ThermalThen");
    private static readonly int ThermalHoldId = Shader.PropertyToID("_ThermalHold");

    private static float Halton(int index, int radix)
    {
        float result = 0f, fraction = 1f / radix;
        while (index > 0)
        {
            result += index % radix * fraction;
            index /= radix;
            fraction /= radix;
        }
        return result;
    }

    // Before our camera renders: this frame's command buffer, the last frame's history to read and the other to write.
    private static void PrepareThermalHold(int width, int height)
    {
        if (_thermalCamera == null || _irLightShader == null)
            return;
        for (int i = 0; i < 2; i++)
        {
            RenderTexture? history = _thermalHistory[i];
            if (history != null && history.width == width && history.height == height)
                continue;
            if (history != null)
            {
                history.Release();
                Object.Destroy(history);
            }
            _thermalHistory[i] = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf)
            {
                name = "Justachae thermal history " + i, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _thermalHeldFrame = -10;
        }
        _thermalHoldMaterial ??= new Material(_irLightShader) { name = "Justachae thermal hold", hideFlags = HideFlags.DontSave };
        if (_thermalHold == null)
        {
            _thermalHold = new CommandBuffer { name = "Justachae thermal held over frames" };
            // After the game's own buffer there (the goggles' passes, added as its ThermalVision woke), before ours
            // that finishes the picture.
            if (_thermalFinish != null)
                _thermalCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _thermalFinish);
            _thermalCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _thermalHold);
            if (_thermalFinish != null)
                _thermalCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _thermalFinish);
        }
        if (!_thermalJitterHooked)
        {
            _thermalJitterHooked = true;
            Camera.onPreRender += JitterThermal;
        }
        int read = _thermalHistoryNow, write = 1 - read;
        _thermalHistoryNow = write;
        _thermalHold.Clear();
        _thermalHold.GetTemporaryRT(ThermalFrameId, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
        _thermalHold.Blit(BuiltinRenderTextureType.CameraTarget, ThermalFrameId);
        _thermalHold.SetGlobalTexture(ThermalHistoryId, _thermalHistory[read]);
        _thermalHold.Blit(ThermalFrameId, _thermalHistory[write], _thermalHoldMaterial, ThermalHoldPass);
        // (Last onto the camera's own target, as the game's buffer before this one leaves it.)
        _thermalHold.Blit(_thermalHistory[write], BuiltinRenderTextureType.CameraTarget);
        _thermalHold.ReleaseTemporaryRT(ThermalFrameId);
    }

    // As our camera is about to render (its layer has set its projection by now): jittered, and the matrices the hold
    // follows the still world by.
    private static void JitterThermal(Camera camera)
    {
        if (camera != _thermalCamera || _thermalHoldMaterial == null || _thermalPicture == null)
            return;
        // Its own layer's temporal anti-aliasing has jittered it by now (the log of 1.8.171: on, for ours as for the main
        // camera): that jitter taken as it is. Else one of our own.
        bool layerJitters = camera.TryGetComponent(out PostProcessLayer ownLayer) && ownLayer.enabled
            && ownLayer.antialiasingMode == PostProcessLayer.Antialiasing.TemporalAntialiasing;
        Matrix4x4 plain = layerJitters ? camera.nonJitteredProjectionMatrix : camera.projectionMatrix, jittered = camera.projectionMatrix;
        float x = (jittered.m02 - plain.m02) * 0.5f * _thermalPicture.width, y = (jittered.m12 - plain.m12) * 0.5f * _thermalPicture.height;
        if (!layerJitters)
        {
            _thermalJitterAt = (_thermalJitterAt + 1) % ThermalJitterCount;
            x = Halton(_thermalJitterAt + 1, 2) - 0.5f;
            y = Halton(_thermalJitterAt + 1, 3) - 0.5f;
            jittered.m02 += 2f * x / _thermalPicture.width;
            jittered.m12 += 2f * y / _thermalPicture.height;
            camera.nonJitteredProjectionMatrix = plain;
            camera.projectionMatrix = jittered;
        }
        Matrix4x4 view = camera.worldToCameraMatrix, now = plain * view;
        // A history only from the frame right before this one.
        bool follows = _thermalHeldFrame == Time.frameCount - 1;
        _thermalHoldMaterial.SetMatrix(ThermalClipToWorldId, (jittered * view).inverse);
        _thermalHoldMaterial.SetMatrix(ThermalNowId, now);
        _thermalHoldMaterial.SetMatrix(ThermalThenId, follows ? _thermalThen : now);
        _thermalHoldMaterial.SetVector(ThermalHoldId, new Vector4(follows ? 1f : 0f, ThermalHoldShare, 0f, 0f));
        _thermalThen = now;
        _thermalHeldFrame = Time.frameCount;
        if (!_thermalHoldNoted && follows)
        {
            _thermalHoldNoted = true;
            string own = camera.TryGetComponent(out PostProcessLayer layer) ? layer.antialiasingMode.ToString() : "no layer";
            Camera? main = Camera.main;
            string mains = main != null && main.TryGetComponent(out PostProcessLayer mainLayer) ? mainLayer.antialiasingMode.ToString() : "no layer";
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: the picture held over frames ({_thermalPicture.width}x{_thermalPicture.height}, jitter {x:F2},{y:F2} px, {(layerJitters ? "its layer's" : "our own")}; after the goggles' passes); anti-aliasing of our camera's layer {own}, of the main camera's {mains}.");
        }
    }

    private static readonly AccessTools.FieldRef<ThermalVision, Material> ThermalMaterial =
        AccessTools.FieldRefAccess<ThermalVision, Material>("_material");
    private static readonly int ThermalFinishId = Shader.PropertyToID("_JustachaeThermalFinish");

    private static void InstallThermal(Harmony harmony)
    {
        MethodInfo? switchMethod = AccessTools.Method(typeof(ThermalVision), nameof(ThermalVision.Switch));
        MethodInfo? prefix = typeof(NightVisionEyepieces).GetMethod(nameof(ThermalSwitchPrefix), BindingFlags.NonPublic | BindingFlags.Static);
        if (switchMethod != null && prefix != null)
            harmony.Patch(switchMethod, prefix: new HarmonyMethod(prefix));
        // (Within the game's own OnPreCull, the last it calls before it asks whether to hold, lag and pixelate.)
        MethodInfo? properties = AccessTools.Method(typeof(ThermalVision), nameof(ThermalVision.SetMaterialProperties));
        MethodInfo? postfix = typeof(NightVisionEyepieces).GetMethod(nameof(ThermalPropertiesPostfix), BindingFlags.NonPublic | BindingFlags.Static);
        if (properties != null && postfix != null)
            harmony.Patch(properties, postfix: new HarmonyMethod(postfix) { priority = Priority.Last });
        MethodInfo? preCull = AccessTools.Method(typeof(ThermalVision), nameof(ThermalVision.OnPreCull));
        MethodInfo? fine = typeof(NightVisionEyepieces).GetMethod(nameof(ThermalFineTranspiler), BindingFlags.NonPublic | BindingFlags.Static);
        if (preCull != null && fine != null)
            harmony.Patch(preCull, transpiler: new HarmonyMethod(fine));
    }

    // The T-7's heat in steps of a 255th (2.0.78; the user's, 2026-12-22: rings of flat steps in the sky and the grass
    // flickering with DLSS on, "只要我在走动就不会有问题，一静止定下来就有问题"). The game's OnPreCull colours the heat
    // through a temporary texture asked for with no format (GetTemporaryRT(id, -1, -1)): 8 bits a channel. The capture of
    // 2.0.77 showed what went into DLSS: six levels over the middle of the screen, a 255th apart and nothing between.
    // Standing still, DLSS settles on them exactly (flat steps, widened by the screen's contrast); walking, its
    // resampling smears them. The same texture in 16-bit floats for the main camera's T-7 (a 1/8000 of the range at the
    // sky's level): the same heat, the same ramp, nothing rounded. Other thermals (sights) as the game has them.
    private static bool _fineNoted;
    private static IEnumerable<CodeInstruction> ThermalFineTranspiler(IEnumerable<CodeInstruction> code)
    {
        MethodInfo? plain = AccessTools.Method(typeof(CommandBuffer), nameof(CommandBuffer.GetTemporaryRT), new[] { typeof(int), typeof(int), typeof(int) });
        MethodInfo fine = typeof(NightVisionEyepieces).GetMethod(nameof(ThermalTemporary), BindingFlags.NonPublic | BindingFlags.Static)!;
        int swapped = 0;
        foreach (CodeInstruction c in code)
        {
            if (plain != null && c.Calls(plain))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, fine);
                swapped++;
                continue;
            }
            yield return c;
        }
        NewCameraPlugin.Log?.LogInfo($"NVG thermal: the T-7's colouring texture asked for in 16-bit floats for the main camera ({swapped} place).");
    }

    private static void ThermalTemporary(CommandBuffer cb, int id, int width, int height, ThermalVision self)
    {
        if (_mainTaken != null && ReferenceEquals(self, _mainTaken))
        {
            cb.GetTemporaryRT(id, width, height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
            if (!_fineNoted)
            {
                _fineNoted = true;
                NewCameraPlugin.Log?.LogInfo("NVG thermal: the main camera's T-7 coloured in 16-bit floats (was 8 bits: steps of a 255th into DLSS).");
            }
        }
        else
            cb.GetTemporaryRT(id, width, height);
    }

    // Nothing held, lagging or in blocks in the goggles' picture through the main camera, whatever was set since
    // MainThermalMode: BRNVG's own T-7 settings (held to 60 frames a second, 240 rows; its defaults) are written in a prefix
    // of this method every frame, after ours in LateUpdate, and so were on all along. Held, the picture stood still every
    // second frame above 60 while the depth and the motion DLSS gets went on (the capture of 2026-12-20: those frames the
    // very same texels as the one before, the picture off by that frame's whole turn, each time): the shake of 2.0.26 to 2.0.31.
    private static bool _setAgainNoted;
    private static void ThermalPropertiesPostfix(ThermalVision __instance)
    {
        if (_mainTaken == null || !ReferenceEquals(__instance, _mainTaken))
            return;
        if (!_setAgainNoted && (__instance.IsFpsStuck || __instance.IsPixelated || __instance.IsMotionBlurred || __instance.IsNoisy))
        {
            _setAgainNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: set on again by another mod right before the goggles' picture is drawn, and put off there: held {__instance.IsFpsStuck} ({__instance.StuckFpsUtilities?.MaxFramerate} a second), blocks {__instance.IsPixelated} ({__instance.PixelationUtilities?.BlockCount:F0} across), lag {__instance.IsMotionBlurred}, noisy {__instance.IsNoisy}.");
        }
        __instance.IsNoisy = false;
        __instance.IsFpsStuck = false;
        __instance.IsMotionBlurred = false;
        __instance.IsPixelated = false;
        __instance.UnsharpRadiusBlur = 0f;
    }

    // The game switching the main camera's thermal while the eyepieces have the goggles: noted, and kept off.
    private static void ThermalSwitchPrefix(ThermalVision __instance, ref bool on)
    {
        if (_switchingMain || __instance == _thermal || __instance != _heldOff)
            return;
        _thermalWanted = on;
        on = false;
    }

    // Our camera's picture leaves the main camera's scene as it is, so the room is seen around the goggles, as with night
    // vision (the user's, 2026-12-19: "T-7 热成像你帮我改回能看到周围的景象"). From 1.8.176 to 2.0.6 the main camera drew no
    // scene while sealed goggles were down, to save its cost (14.0 ms a frame instead of 18.3 in the hideout).
    //
    // 2.0.16 (the user's, 2026-12-20: "如果玩家长时间没有调整过热成像的支架，就渐渐把周围的景象关掉，只保留热成像设备的外壳和光照"): the
    // room is there to set the mount by. Left alone for AroundSeconds (counted from when the goggles came on, or a key of
    // the mount or of the helmet's tilt was last held) it darkens over AroundGoes (_SceneOff, NvgBinocular.shader), and once
    // it is black the main camera draws no scene, as 2.0.6 had it: the device and its light are this mod's own drawing on it
    // and go on. A key held, or the goggles off, and the scene is drawn again at once and comes up over AroundComes.
    private const float AroundSeconds = 15f, AroundGoes = 4f, AroundComes = 0.5f;
    internal static bool ThermalAroundGoes = true;   // F12 T-7 周围自动变黑
    // For the stutter record (StutterLog.cs).
    internal static bool ThermalGogglesOn => Active && _device.Thermal;
    internal static float AroundGone => _aroundGone;
    private static float _aroundGone, _mountTouched = -1000f;   // 0 the room seen, 1 black; when a key was last held
    private static bool _wasAlone;

    private static void FollowAround(bool alone)
    {
        if (alone && !_wasAlone)
            TouchMount();
        _wasAlone = alone;
        bool goes = ThermalAroundGoes && alone && Time.time - _mountTouched >= AroundSeconds;
        _aroundGone = Mathf.MoveTowards(_aroundGone, goes ? 1f : 0f, Time.deltaTime / (goes ? AroundGoes : AroundComes));
    }

    internal static void TouchMount() => _mountTouched = Time.time;

    private static Camera? _sceneSkipped;
    private static int _skippedMask;
    private static CameraClearFlags _skippedClear;
    private static Color _skippedBackground;
    // And it sees no further than the device: with nothing in its culling mask the lights were still lit and their shafts
    // through the air still marched, on to the far plane with no scene to stop at. Further off than this is out of its sight.
    private static float _skippedFarPlane;
    private const float SkippedFar = 2f;
    private static bool _skipNoted;

    // As the main camera is about to cull, for that frame only.
    private static void SkipMainScene(Camera camera)
    {
        GiveMainSceneBack();
        if (_aroundGone < 1f || !_direct || !_device.Thermal || !_device.Sealed || !Active || _flip < 0.999f
            || _thermalCamera == null || _thermalPicture == null || _thermalOnMain)
            return;
        _sceneSkipped = camera;
        _skippedMask = camera.cullingMask;
        _skippedClear = camera.clearFlags;
        _skippedBackground = camera.backgroundColor;
        _skippedFarPlane = camera.farClipPlane;
        if (camera.farClipPlane > SkippedFar)
            camera.farClipPlane = SkippedFar;
        camera.cullingMask = 0;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        if (!_skipNoted)
        {
            _skipNoted = true;
            NewCameraPlugin.Log?.LogInfo("NVG thermal: the mount left alone, the surroundings gone dark; the main camera draws no scene (only the device and the eyepieces).");
        }
    }

    // Once it has rendered (and whenever the goggles are let go of). (Its post-processing layer stays on: it is what makes
    // the frame the eyepieces are laid on anew; off, that frame stood still, 1.8.186 to 1.8.190.)
    private static void GiveMainSceneBack()
    {
        if (_sceneSkipped != null)
        {
            _sceneSkipped.cullingMask = _skippedMask;
            _sceneSkipped.clearFlags = _skippedClear;
            _sceneSkipped.backgroundColor = _skippedBackground;
            _sceneSkipped.farClipPlane = _skippedFarPlane;
        }
        _sceneSkipped = null;
    }

    // The goggles' picture through the main camera (1.9.25, at the user's word, 2026-11-25). With the goggles all the
    // way down and on, the main camera's own thermal is given back and draws the frame as the game has it: the scene
    // once, at the upscaler's input size, its two passes there, scaled up to the screen by the game's upscaler (DLSS
    // at the user's settings), the goggles' last pass at the screen's size (SSAAPropagator). The eyepieces take that
    // frame for their picture, as with night vision, and show nothing of it around the lenses (NvgBinocular,
    // _SceneOff: it is all heat, the device drawn into it too). No camera of ours renders then, the main camera's
    // scene is not left out, and nothing of the picture is ours to smooth or sharpen.
    // Why: our own camera's picture had no upscaler (1707x960 laid straight into the lenses, the goggles' last pass at
    // that size), and cost a second drawing of the scene (2.6 to 3.2 ms of 13.2 to 15.1 a frame, the probe of
    // 2026-11-25; the game's own 8.3).
    // Kept as the game does not have them, as on our camera before (the user's, 2026-11-22): no grain, not held for
    // frames at a time, no lag, no blocks; the game's mask off. Put back as they were when the goggles go up.
    // (F12 热成像护目镜优化, on by default; off, our own camera's picture as before 1.9.25: the user's, 2026-11-26.)
    internal static bool ThermalThroughMain = true;
    internal static bool ThermalDetail = true;   // the T-7 screen's detail enhancement (F12)

    // The T-7 looked at by a free camera (the user's, 2026-12-21, with a picture of two plain grey discs in black: "T-7 按 F7
    // 后切到自由视角里面看不见东西"). The main camera draws the goggles' picture, and out there it draws it from behind the
    // goggles: their own back, and nothing else. So from outside the main camera has the scene as the bare eye sees it,
    // our own camera, from the same place and without the goggles, the picture for their glasses (as with
    // 热成像护目镜优化 off), and nothing goes dark about them.
    private static bool _seenFromOutside, _outsideNoted;
    private static int _outsideFrames;

    private static void FollowOutside(EFT.Player player, bool shown)
    {
        // (Told by the frame before; two in a row, so that no single odd frame turns the picture over.)
        bool now = shown && (player.PointOfView == EPointOfView.FreeCamera || _carriedOffFrame >= Time.frameCount - 1);
        _outsideFrames = now ? _outsideFrames + 1 : 0;
        _seenFromOutside = _outsideFrames >= 2;
        if (_seenFromOutside && !_outsideNoted)
        {
            _outsideNoted = true;
            NewCameraPlugin.Log?.LogInfo("NVG thermal: the goggles looked at from outside: their picture by our own camera, the scene about them as the bare eye sees it.");
        }
    }

    private static int _carriedOffFrame = -10;
    private static bool _thermalOnMain;
    private static ThermalVision? _mainTaken;
    private static readonly System.Collections.Generic.List<MotionBlur> _mainBlurHeld = new System.Collections.Generic.List<MotionBlur>();
    private static bool _mainNoisy, _mainStuck, _mainBlurred, _mainPixelated, _mainNoted;
    private static float _mainUnsharp;
    // The game's bloom held off while the T-7's picture comes through the main camera: the effect, and whether the
    // game's thermal switches it (then it is given back as the thermal is, else simply back on).
    private static readonly System.Collections.Generic.List<(MonoBehaviour Effect, bool Switched)> _bloomHeld = new();
    private static PrismEffects? _prismHeld;
    private static bool MainThermalOn => _mainTaken != null && _mainTaken.On;

    // That frame drew the whole view, at the upscaler's input size, and all but the T-7's screen of it was then black: the
    // screen had some 55% of its width and 66% of its height (the user's, 2026-12-20: "热成像的清晰度要是能再高些就好了"). The
    // main camera's field narrowed to the screen instead (about its own forward, so that the game's own steps that go by
    // the field or the projection stay right), all its pixels go there; zoomed in, to the part the zoom shows, which is
    // then drawn finer and not only larger. The eyes and the eyepieces keep the game's field (Fisheye.SeenField). The device
    // itself is not drawn into that frame (it was seen nowhere, and is laid out by the screen).
    // The frame is turned with the screen, each frame, the field one and the same at each zoom (2.0.26 had it by the needs
    // of the moment: 66 jumps in 105 s). 2.0.28 did so and shook, which was laid to the upscaler; it was the picture held
    // every second frame (ThermalPropertiesPostfix): the motion DLSS gets was right to 0.01 px. 2.0.29 to 2.0.31 turned it
    // slowly and left room about the screen for its swing, 1.28 times as fine for 1.4.
    internal static bool ThermalFine = true;
    private const float AimRoom = 0.4f;                           // degrees about the screen: the two axes are not quite one
    private static Vector2 _aim;                                  // degrees across and up of the view seen
    private static int _aimFrame = -10;
    private static int _narrowNotes, _narrowNotedZoom;

    internal static bool ThermalAim(Quaternion seen, out Quaternion aim)
    {
        aim = seen;
        if (!_device.Thermal || _lensNodes.Length == 0)
            return false;
        Vector3 ahead = Quaternion.Inverse(seen) * (-_lensNodes[CentreLensA].forward - _lensNodes[Mathf.Min(CentreLensB, _lensNodes.Length - 1)].forward);
        if (ahead.z <= 0.5f)
            return false;
        Vector2 screen = new Vector2(Mathf.Atan2(ahead.x, ahead.z), Mathf.Atan2(ahead.y, new Vector2(ahead.x, ahead.z).magnitude)) * Mathf.Rad2Deg;
        Vector2 last = _aim;
        bool on = _aimFrame >= Time.frameCount - 2;
        _aim = screen;
        _aimFrame = Time.frameCount;
        aim = seen * Quaternion.Euler(-_aim.y, _aim.x, 0f);
        if (on)
            NoteAim(screen, (_aim - last).magnitude);
        return true;
    }

    // How far off the view the screen stands, how fast the frame turns with it: three times a session.
    private static int _aimNotes, _aimFrames;
    private static Vector2 _aimSum;
    private static float _aimRun;
    private static void NoteAim(Vector2 screen, float step)
    {
        if (_aimNotes >= 3)
            return;
        _aimSum += screen;
        _aimRun += step;
        if (++_aimFrames < 1800)
            return;
        _aimNotes++;
        NewCameraPlugin.Log?.LogInfo($"NVG thermal: the main camera turned to where the T-7's screen stands, over 1800 frames {_aimSum.x / _aimFrames:F1} degrees across and {_aimSum.y / _aimFrames:F1} up of the view; {_aimRun / _aimFrames:F3} degrees a frame.");
        _aimFrames = 0;
        _aimSum = Vector2.zero;
        _aimRun = 0f;
    }

    // Half the height (a tangent) that holds the screen, at its zoom, with the room about it.
    private static float NarrowTall(float aspect)
    {
        float zoom = Mathf.Max(_screenZoom, 1f), most = 0f;
        Vector3 corner = new Vector3(Mathf.Tan(_device.FieldRect.x * 0.5f * Mathf.Deg2Rad) / zoom, Mathf.Tan(_device.FieldRect.y * 0.5f * Mathf.Deg2Rad) / zoom, 1f);
        for (int way = 0; way < 4; way++)
        {
            Vector3 at = Quaternion.Euler((way & 1) == 0 ? -AimRoom : AimRoom, (way & 2) == 0 ? -AimRoom : AimRoom, 0f) * corner;
            most = Mathf.Max(most, Mathf.Abs(at.y / at.z), Mathf.Abs(at.x / at.z) / aspect);
        }
        return most * 1.01f;
    }

    // The field for the main camera this frame (degrees, its height), or 0: the game's.
    internal static float ThermalNarrowField(Camera camera)
    {
        if (!ThermalFine || !_thermalOnMain || !Active || !MainThermalOn || !_direct || !_device.Thermal || _device.FieldRect.x <= 0f || _lensNodes.Length == 0)
            return 0f;
        float tall = NarrowTall(camera.aspect), game = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        if (tall >= game * 0.97f)
            return 0f;
        float field = 2f * Mathf.Atan(tall) * Mathf.Rad2Deg;
        if (_narrowNotes < 4 && _narrowNotedZoom != _screenZoom)
        {
            _narrowNotes++;
            _narrowNotedZoom = _screenZoom;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: the main camera draws the T-7's screen alone, {field:F1} degrees high for the game's {camera.fieldOfView:F1} (zoom {_screenZoom}): {game / tall:F2} times as fine each way.");
        }
        return field;
    }

    private static void MainThermalMode(CameraManager? cameras, bool now)
    {
        ThermalVision? main = now ? cameras?.ThermalVision : null;
        if (_mainTaken != null && _mainTaken != main)
        {
            _mainTaken.IsNoisy = _mainNoisy;
            _mainTaken.IsFpsStuck = _mainStuck;
            _mainTaken.IsMotionBlurred = _mainBlurred;
            _mainTaken.IsPixelated = _mainPixelated;
            _mainTaken.UnsharpRadiusBlur = _mainUnsharp;
            foreach ((MonoBehaviour effect, bool switched) in _bloomHeld)
            {
                if (effect != null)
                    effect.enabled = !switched || _mainTaken.On;
            }
            _bloomHeld.Clear();
            if (_prismHeld != null)
                _prismHeld.useBloom = true;
            _prismHeld = null;
            GiveVignettes();
            // (Its mask back if the game still has it on with nobody holding it off: this mod switched off in the menu.)
            if (_mainTaken.On && _mainTaken != _heldOff && _mainTaken.TextureMask != null)
                _mainTaken.TextureMask.enabled = true;
            _mainTaken = null;
        }
        if (main == null)
        {
            GiveMotionBlurBack(_mainBlurHeld);
            return;
        }
        // (Nor a post-processing motion blur: another mod's, a shutter of 270 degrees, drew leaves and edges out along
        // every turn of the head in the goggles' picture, the user's "拖影" of 2026-12-20 (their recording). Our own
        // camera's picture had it kept off since 2026-11-22, this way through the main camera had not. Each frame, as
        // the volumes a camera is in change; given back as the goggles go up.)
        if (cameras?.Camera != null)
            HoldMotionBlur(cameras.Camera, _mainBlurHeld);
        if (_mainTaken == null)
        {
            _mainTaken = main;
            _mainNoisy = main.IsNoisy;
            _mainStuck = main.IsFpsStuck;
            _mainBlurred = main.IsMotionBlurred;
            _mainPixelated = main.IsPixelated;
            _mainUnsharp = main.UnsharpRadiusBlur;
            TakeBloom(main);
        }
        // (Each frame: the game's thermal switch turns its own back on.)
        foreach ((MonoBehaviour effect, bool _) in _bloomHeld)
        {
            if (effect != null && effect.enabled)
                effect.enabled = false;
        }
        if (_prismHeld != null && _prismHeld.useBloom)
            _prismHeld.useBloom = false;
        if (_prismVignette != null && _prismVignette.useVignette)
            _prismVignette.useVignette = false;
        main.IsNoisy = false;
        main.IsFpsStuck = false;
        main.IsMotionBlurred = false;
        main.IsPixelated = false;
        // Nor the game's sharpening of the heat (the user's, 2026-12-21: a white rim about a person, "把这个去掉"). Measured
        // on the game's own shader (its pass 2): five pixels either side of every edge pushed apart by a quarter of the
        // step, light outside a dark man and dark within. With a radius of 0 the heat goes through as it is.
        main.UnsharpRadiusBlur = 0f;
        if (main.TextureMask != null && main.TextureMask.enabled)
            main.TextureMask.enabled = false;
        if (!_mainNoted && main.On)
        {
            _mainNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: the goggles' picture through the main camera's own thermal (as the game had it: noisy {_mainNoisy}, stuck {_mainStuck}, lag {_mainBlurred}, blocks {_mainPixelated}; all off); no camera of ours renders, the eyepieces take the frame.");
        }
    }

    // Nor the game's bloom (the user's, 2026-12-22: rings of a soft haze, one in another, about a man in the T-7, "这个不要").
    // The game switches a bloom on with its thermal (ThermalVision.SwitchComponentsOn): the light grass spread over a
    // wide area, and about a dark (warm) man less of it, in steps of its smaller pictures. The game's thermal display has
    // nothing of the scene's light in it to glow; found once as the main camera is taken, named in the log.
    private static void TakeBloom(ThermalVision main)
    {
        _bloomHeld.Clear();
        _prismHeld = null;
        GiveVignettes();
        var names = new System.Text.StringBuilder();
        MonoBehaviour[] switched = main.SwitchComponentsOn ?? System.Array.Empty<MonoBehaviour>();
        foreach (MonoBehaviour effect in switched)
        {
            if (effect == null || !Held(effect))
                continue;
            _bloomHeld.Add((effect, true));
            names.Append(effect.GetType().Name).Append(" (with the thermal) ");
        }
        foreach (MonoBehaviour effect in main.GetComponents<MonoBehaviour>())
        {
            if (effect is PrismEffects prism)
            {
                if (prism.useBloom)
                {
                    _prismHeld = prism;
                    names.Append("PrismEffects' bloom ").Append(System.Array.IndexOf(switched, effect) >= 0 ? "(with the thermal) " : "");
                }
                if (prism.useVignette)
                {
                    _prismVignette = prism;
                    names.Append($"PrismEffects' vignette (strength {prism.vignetteStrength:F2}) ");
                }
                continue;
            }
            if (effect == null || !effect.enabled || !Held(effect) || System.Array.IndexOf(switched, effect) >= 0)
                continue;
            _bloomHeld.Add((effect, false));
            names.Append(effect.GetType().Name).Append(' ');
        }
        // The post-processing stack's own vignette: a volume of ours over the camera's that has it off.
        if (main.TryGetComponent(out PostProcessLayer layer) && layer.volumeLayer.value != 0)
        {
            Vignette? blended = layer.GetSettings<Vignette>();
            names.Append($"post-processing vignette {(blended != null && blended.enabled.value ? $"on (intensity {blended.intensity.value:F2})" : "off")} ");
            var off = ScriptableObject.CreateInstance<Vignette>();
            off.enabled.Override(false);
            int index = 0;
            while ((layer.volumeLayer.value & (1 << index)) == 0)
                index++;
            _vignetteVolume = PostProcessManager.instance.QuickVolume(index, 10000f, off);
        }
        NewCameraPlugin.Log?.LogInfo($"NVG thermal: the game's bloom and vignettes held off in the T-7's picture: {(names.Length > 0 ? names.ToString() : "none found")}");
    }

    // The T-7's screen is the main camera's whole picture since 2.0.x (its corners the frame's corners): a vignette of
    // the game's laid over it darkened the screen's corners in an ellipse (the user's, 2026-12-22: "T-7屏幕的四个角有阴影
    // 形成椭圆，这个不要"). A display has none; held off with the bloom while the T-7 is the picture.
    private static PrismEffects? _prismVignette;
    private static PostProcessVolume? _vignetteVolume;
    private static bool Held(MonoBehaviour effect)
    {
        string name = effect.GetType().Name;
        return name.Contains("Bloom") || name.Contains("Vignette");
    }

    private static void GiveVignettes()
    {
        if (_prismVignette != null)
            _prismVignette.useVignette = true;
        _prismVignette = null;
        if (_vignetteVolume != null)
            RuntimeUtilities.DestroyVolume(_vignetteVolume, true, true);
        _vignetteVolume = null;
    }

    // Measured 2026-11-22 (1.8.176, the hideout, 2560x1440; the vanilla goggles 10.5 ms): the picture at the main
    // camera's size before its SSAA stage (1707x960) with the scene drawn 18.3 ms a frame, not drawn 14.0; at the
    // screen's size not drawn 19.0, drawn 24.2.
    //
    // With the scene not drawn, light bands came into what the eyepieces show ("白色阴影"): the lights' shafts, gone
    // with the far plane brought in (SkippedFar; 15.6 ms a frame then, elsewhere in the hideout).
    //
    // The picture at the main camera's size before its SSAA stage, not the screen's (the user's, on the numbers above:
    // 71 frames a second down to 53 "不是更差了吗").

    // The main camera's thermal held off (taken) or given back as the game last asked for it.
    private static void HoldMainThermal(CameraManager? cameras, bool taken)
    {
        ThermalVision? main = taken ? cameras?.ThermalVision : null;
        if (_heldOff != null && _heldOff != main)
        {
            if (_thermalWanted && _heldOff != null)
                SwitchMain(_heldOff, true);
            _heldOff = null;
            _thermalWanted = false;
        }
        if (main == null)
            return;
        _heldOff = main;
        if (main.On)
        {
            _thermalWanted = true;
            SwitchMain(main, false);
        }
    }

    private static void SwitchMain(ThermalVision thermal, bool on)
    {
        _switchingMain = true;
        try
        {
            thermal.Switch(on);
        }
        finally
        {
            _switchingMain = false;
        }
    }

    // The goggles' own light (their glow on the face) off, or back as the game would have it.
    private static void KeepThermalGlow(ThermalVisionDevice? device)
    {
        if (_thermalDarkened != null && _thermalDarkened != device && _thermalDarkened._light != null)
            _thermalDarkened.CG_Init();
        _thermalDarkened = device;
        if (device != null && device._light != null && device._light.enabled)
            device._light.enabled = false;
    }

    // Our thermal camera: the game's scope camera prefab, without what ties it to a scope.
    private static bool EnsureThermalCamera()
    {
        if (_thermalCamera != null && _thermal != null)
            return true;
        if (UnityResourcesProxy.Load("BaseOpticCamera") is not GameObject prefab)
            return false;
        var holder = new GameObject("Justachae thermal holder");
        holder.SetActive(false);
        GameObject made = Object.Instantiate(prefab, holder.transform);
        made.name = "Justachae thermal camera";
        made.tag = "Untagged";
        foreach (MonoBehaviour behaviour in made.GetComponents<MonoBehaviour>())
        {
            if (behaviour is OpticComponentUpdater || behaviour is OpticRetrice)
                Object.DestroyImmediate(behaviour);
        }
        made.transform.SetParent(null, false);
        Object.Destroy(holder);
        Object.DontDestroyOnLoad(made);
        _thermalCamera = made.GetComponent<Camera>();
        _thermal = made.GetComponent<ThermalVision>();
        if (made.TryGetComponent(out BSG.CameraEffects.NightVision nightVision))
            nightVision.enabled = false;
        if (made.TryGetComponent(out PostProcessLayer layer))
            layer.computeAutoExposure = false;
        if (_thermalCamera == null || _thermal == null)
        {
            Object.Destroy(made);
            _thermalCamera = null;
            _thermal = null;
            return false;
        }
        _thermalCamera.enabled = false;
        // The prefab comes with its ThermalVision off (the game turns it on only for a thermal scope), and with what
        // makes a scope's picture: its lens's warp and vignette, and its own culling.
        _thermal.enabled = true;
        foreach (MonoBehaviour behaviour in made.GetComponents<MonoBehaviour>())
        {
            string kind = behaviour != null ? behaviour.GetType().Name : "";
            if (kind == "Fisheye" || kind == "CC_FastVignette" || kind == "OpticCullingMask")
                behaviour!.enabled = false;
        }
        return true;
    }

    private static void ReleaseThermal()
    {
        HoldMainThermal(BodyVisibility.Cameras, false);
        MainThermalMode(BodyVisibility.Cameras, false);
        _thermalOnMain = false;
        KeepThermalGlow(null);
        GiveMainSceneBack();
        _aroundGone = 0f;
        _wasAlone = false;
        ReleaseThermalScreen();
        if (_thermalCamera != null)
            Object.Destroy(_thermalCamera.gameObject);
        _thermalCamera = null;
        _thermal = null;
        _thermalFinish?.Release();
        _thermalFinish = null;
        _thermalHold?.Release();
        _thermalHold = null;
        _thermalHeldFrame = -10;
        for (int i = 0; i < 2; i++)
        {
            RenderTexture? history = _thermalHistory[i];
            if (history == null)
                continue;
            history.Release();
            Object.Destroy(history);
            _thermalHistory[i] = null;
        }
        _effectsCopied = false;
        if (_thermalPicture != null)
        {
            _thermalPicture.Release();
            Object.Destroy(_thermalPicture);
        }
        _thermalPicture = null;
    }

    // The thermal picture of what the main camera sees, from its place and with its view (not jittered), with the
    // goggles' settings as the game set them on the main camera's ThermalVision.
    private static void RenderThermal(Camera main)
    {
        if (_thermalCamera == null || _thermal == null)
            return;
        ThermalVision? source = BodyVisibility.Cameras?.ThermalVision;
        if (source != null)
        {
            _thermal.ThermalVisionUtilities = source.ThermalVisionUtilities;
            _thermal.StuckFpsUtilities = source.StuckFpsUtilities;
            _thermal.MotionBlurUtilities = source.MotionBlurUtilities;
            _thermal.GlitchUtilities = source.GlitchUtilities;
            _thermal.PixelationUtilities = source.PixelationUtilities;
            // No grain on the goggles' picture (the user's, 2026-11-22: the real T-7 has none to speak of; the game adds it).
            _thermal.IsNoisy = false;
            // (Not held for frames at a time: see above.)
            _thermal.IsFpsStuck = false;
            // Nor the lag the game gives them (each frame blended into the ones before, through a texture of its own, by up
            // to 0.92: at our frame rate everything bright left a trail; the user's, 2026-11-22, "物体也拖影").
            _thermal.IsMotionBlurred = false;
            _thermal.IsGlitch = source.IsGlitch;
            // Nor the game's blocks (256 across, some 7 pixels of this picture each): the goggles' own data has them off
            // (items.json: IsPixelated false), yet the main camera's ThermalVision, held off here, still said on, and
            // the picture came in blocks (the user's "还是不清晰"). (It says, in the hideout: noisy false, blurred false, pixelated
            // true at 635 blocks, stuck true: not the goggles' own values.)
            _thermal.IsPixelated = false;
            _thermal.ChromaticAberrationThermalShift = source.ChromaticAberrationThermalShift;
            _thermal.UnsharpRadiusBlur = 0f;   // (no rims about things: MainThermalMode)
            _thermal.UnsharpBias = source.UnsharpBias;
        }
        if (!_thermal.On)
        {
            try
            {
                _thermal.Switch(true);
            }
            catch (System.Exception e)
            {
                _thermal.On = true;
                NewCameraPlugin.Log?.LogWarning("Thermal picture: switching it on failed, set on directly: " + e.Message);
            }
        }
        if (!_thermal.enabled)
            _thermal.enabled = true;
        if (_thermal.TextureMask != null && _thermal.TextureMask.enabled)
            _thermal.TextureMask.enabled = false;
        FinishThermal();

        // At the main camera's own size before its SSAA stage scales it to the screen (two thirds of the screen's at the
        // user's settings; lower with DLSS and the like): what a frame of it costs is what the goggles' own cost the game.
        int width = Mathf.Max(Screen.width, 1), height = Mathf.Max(Screen.height, 1);
        if (main.TryGetComponent(out SSAA ssaa))
        {
            width = Mathf.Max(ssaa.GetInputWidth(), 1);
            height = Mathf.Max(ssaa.GetInputHeight(), 1);
        }
        if (_thermalPicture == null || _thermalPicture.width != width || _thermalPicture.height != height)
        {
            if (_thermalPicture != null)
            {
                _thermalPicture.Release();
                Object.Destroy(_thermalPicture);
            }
            _thermalPicture = new RenderTexture(width, height, 24, main.allowHDR ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32)
            {
                name = "Justachae thermal picture",
                filterMode = FilterMode.Bilinear,
            };
            _thermalPicture.Create();
        }

        PrepareThermalHold(width, height);
        if (!_effectsCopied)
            CopyMainEffects(main);
        Camera camera = _thermalCamera;
        camera.CopyFrom(main);
        camera.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
        camera.rect = new Rect(0f, 0f, 1f, 1f);
        // The main camera as it would be, were its scene not left out for this frame (SkipMainScene).
        if (_sceneSkipped == main)
        {
            camera.cullingMask = _skippedMask;
            camera.clearFlags = _skippedClear;
            camera.backgroundColor = _skippedBackground;
            camera.farClipPlane = _skippedFarPlane;
        }
        camera.projectionMatrix = main.nonJitteredProjectionMatrix;
        camera.targetTexture = _thermalPicture;
        // Its layer's own temporal anti-aliasing off: that follows the engine's motion vectors, which this camera, rendered
        // out of turn, has none worth the name (they smeared a motion blur over its whole picture); with the view moving it
        // left copies of every bright thing behind it, in steps (the lamp in the picture saved 2026-11-22). The hold above
        // is the one smoothing over frames, by this camera's own matrices, with a jitter of our own (JitterThermal).
        // (1.8.187 put the layer's SMAA in its place, and 1.8.188 and 1.8.189 drew the eyepieces' region alone, with and
        // without the hold: each left the picture shaking and not following the head (the user's, each time). Back to
        // how 1.8.186 had it, the last the user found whole, until what went wrong is seen and not guessed.)
        if (camera.TryGetComponent(out PostProcessLayer ownLayer) && ownLayer.antialiasingMode != PostProcessLayer.Antialiasing.None)
            ownLayer.antialiasingMode = PostProcessLayer.Antialiasing.None;
        _motionBlurHeld.Clear();
        HoldMotionBlur(camera, _motionBlurHeld);
        ShowSightGlass(ssaa);
        try
        {
            camera.Render();
        }
        catch (System.Exception e)
        {
            NewCameraPlugin.Log?.LogWarning("Thermal picture: render failed: " + e);
        }
        finally
        {
            HideSightGlass();
            camera.ResetProjectionMatrix();
            camera.targetTexture = null;
            GiveMotionBlurBack(_motionBlurHeld);
        }
    }

    // The glass of a red dot: under the goggles the game's shader (CW FX/Collimator) draws it black and opaque, so a sight
    // cannot be seen through. But the game takes the aimed one out of every camera's scene (forceRenderingOff) to lay it
    // on the main camera's frame itself, and puts it back only while its own goggles are on (SSAAPropagator.
    // SetThermalVisionOn), which are held off here: the room was seen through the sight (the user's, 2026-12-20). In the
    // scene for our render alone. Asked of SSAAPropagator, which hides it: SSAA's own note of it (2.0.21) is emptied
    // when the gun is put away (DisableCollimatorRenderer) while the glass stays hidden.
    private static readonly AccessTools.FieldRef<SSAAPropagator, Renderer> HiddenGlass =
        AccessTools.FieldRefAccess<SSAAPropagator, Renderer>("_collimatorRenderer");
    private static readonly System.Collections.Generic.List<Renderer> _glassShown = new System.Collections.Generic.List<Renderer>(4);
    private static Renderer? _glassNoted;

    private static void ShowSightGlass(SSAA? ssaa)
    {
        _glassShown.Clear();
        Renderer? held = ssaa != null && ssaa.TryGetComponent(out SSAAPropagator stage) ? HiddenGlass(stage) : null;
        ShowGlass(held);
        ScopePrefabCache? cache = Scopes.Current(Singleton<GameWorld>.Instance?.MainPlayer?.ProceduralWeaponAnimation)?.ScopePrefabCache;
        if (cache == null || !cache.HasCollimators)
            return;
        for (int i = 0; i < cache.ModesCount; i++)
        {
            CollimatorSight? sight = cache.GetScopeModeInfo(i).CollimatorSight;
            Renderer? glass = sight != null ? sight.CollimatorMeshRenderer : null;
            if (glass == null)
                continue;
            bool hidden = glass.forceRenderingOff;
            ShowGlass(glass);
            if (_glassNoted != glass && sight!.isActiveAndEnabled)
            {
                _glassNoted = glass;
                Material? material = glass.sharedMaterial;
                NewCameraPlugin.Log?.LogInfo($"NVG thermal: the sight's glass {glass.name} on {cache.name}: hidden by the game {hidden || _glassShown.Contains(glass)}, held by its last stage {held == glass}, by its first {(ssaa != null ? ssaa.GetCollimatorRenderer() : null) == glass}, enabled {glass.enabled}, shader {(material != null ? material.shader.name : "none")}; in our thermal camera's scene.");
            }
        }
    }

    private static void ShowGlass(Renderer? glass)
    {
        if (glass == null || !glass.forceRenderingOff)
            return;
        glass.forceRenderingOff = false;
        _glassShown.Add(glass);
    }

    private static void HideSightGlass()
    {
        foreach (Renderer glass in _glassShown)
        {
            if (glass != null)
                glass.forceRenderingOff = true;
        }
        _glassShown.Clear();
    }

    // No post-processing motion blur on this camera's picture: it is rendered out of turn, from a place set by hand,
    // and has no motion vectors of its own worth the name; a motion blur in a volume it comes under (any mod's, or
    // the game's) smeared its whole picture (the user's, 2026-11-22, with another mod's motion blur on). Off in the
    // volumes this camera's layer takes, for this render only; the main camera's frame keeps it.
    private static readonly System.Collections.Generic.List<PostProcessVolume> _thermalVolumes = new System.Collections.Generic.List<PostProcessVolume>();
    private static readonly System.Collections.Generic.List<MotionBlur> _motionBlurHeld = new System.Collections.Generic.List<MotionBlur>();
    private static bool _motionBlurNoted;

    private static void HoldMotionBlur(Camera camera, System.Collections.Generic.List<MotionBlur> held)
    {
        if (!camera.TryGetComponent(out PostProcessLayer layer) || PostProcessManager.instance == null)
            return;
        _thermalVolumes.Clear();
        PostProcessManager.instance.GetActiveVolumes(layer, _thermalVolumes, true, true);
        foreach (PostProcessVolume volume in _thermalVolumes)
        {
            PostProcessProfile? profile = volume != null ? volume.sharedProfile : null;
            if (volume != null && volume.HasInstantiatedProfile())
                profile = volume.profile;
            if (profile == null || !profile.TryGetSettings(out MotionBlur blur) || blur == null || !blur.enabled.value)
                continue;
            blur.enabled.value = false;
            if (!held.Contains(blur))
                held.Add(blur);
        }
        if (held.Count > 0 && !_motionBlurNoted)
        {
            _motionBlurNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: a post-processing motion blur ({held.Count}) kept off the goggles' picture ({camera.name}).");
        }
    }

    private static void GiveMotionBlurBack(System.Collections.Generic.List<MotionBlur> held)
    {
        if (held.Count == 0)
            return;
        foreach (MotionBlur blur in held)
        {
            if (blur != null)
                blur.enabled.value = true;
        }
        held.Clear();
    }

    // On the main camera the game's SSAA stage gives the thermal frame one more pass of the goggles' own material
    // (SSAAPropagator: pass 1, once the scene and ThermalVision's own passes are done, before the rest of the
    // post-processing); a scope's camera has no such stage. Ours does it at the same point, after ThermalVision's own
    // buffer there, with the same material as ThermalVision set it for this frame.
    private static void FinishThermal()
    {
        if (_thermalCamera == null || _thermal == null || _thermalFinish != null)
            return;
        Material? material = ThermalMaterial(_thermal);
        if (material == null)
            return;
        _thermalFinish = new CommandBuffer { name = "Justachae thermal SSAA pass" };
        _thermalFinish.GetTemporaryRT(ThermalFinishId, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.DefaultHDR);
        _thermalFinish.Blit(BuiltinRenderTextureType.CameraTarget, ThermalFinishId);
        _thermalFinish.Blit(ThermalFinishId, BuiltinRenderTextureType.CameraTarget, material, 1);
        _thermalFinish.ReleaseTemporaryRT(ThermalFinishId);
        _thermalCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _thermalFinish);
    }

    // The image effects the game runs the goggles' frame through on the main camera, after its thermal passes: its
    // own (bloom, colour, sharpening) and the bloom it switches on for thermal (ThermalVision.SwitchComponentsOn). A
    // scope's camera has none of them; ours gets each, in the main camera's order, set as the game set the main
    // camera's, and runs it on its own frame.
    private static readonly string[] MainEffects = { "Bloom", "UltimateBloom", "PrismEffects", "BloomAndFlares", "CC_Sharpen" };

    private static void CopyMainEffects(Camera main)
    {
        _effectsCopied = true;
        if (_thermalCamera == null)
            return;
        ThermalVision? mainThermal = main.GetComponent<ThermalVision>();
        var switchedOn = new System.Collections.Generic.HashSet<MonoBehaviour>(mainThermal?.SwitchComponentsOn ?? System.Array.Empty<MonoBehaviour>());
        GameObject ours = _thermalCamera.gameObject;
        // Made while ours is inactive, so each wakes with the main camera's settings already in it.
        ours.SetActive(false);
        try
        {
            foreach (MonoBehaviour effect in main.GetComponents<MonoBehaviour>())
            {
                if (effect == null || System.Array.IndexOf(MainEffects, effect.GetType().Name) < 0)
                    continue;
                bool wanted = effect.enabled || switchedOn.Contains(effect);
                if (!wanted)
                    continue;
                Component made = ours.AddComponent(effect.GetType());
                CopySettings(effect, made);
                // No film grain on our picture (1.9.24). Measured 2026-11-25 on saved pictures (1707x960, a raid): with the
                // copied effects the picture's fine noise 0.0171 about a mean of 0.229, the same in every 32-pixel block
                // and with no likeness between neighbours; without them 0.0007; the hold over frames made no difference.
                // Of the five only this one has a grain. On the game's own frame it is laid on once, on the whole frame;
                // on ours it was laid on the picture at two thirds of the screen's size and then again with the frame.
                if (made is PrismEffects prism)
                {
                    NewCameraPlugin.Log?.LogInfo($"NVG thermal: the copied PrismEffects had its grain {(prism.useNoise ? "on" : "off")} (intensity {prism.noiseIntensity:F3}, scale {prism.noiseScale:F2}, {prism.noiseType}); off on our camera.");
                    prism.useNoise = false;
                }
                ((MonoBehaviour)made).enabled = true;
            }
        }
        catch (System.Exception e)
        {
            NewCameraPlugin.Log?.LogWarning("Thermal picture: copying the main camera's effects failed: " + e);
        }
        finally
        {
            ours.SetActive(true);
        }
    }

    // What Unity would save of a component: its public fields and those marked to be serialised, down its classes.
    private static void CopySettings(Component from, Component to)
    {
        for (System.Type? type = from.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.IsNotSerialized || field.IsInitOnly || (!field.IsPublic && field.GetCustomAttribute<SerializeField>() == null))
                    continue;
                field.SetValue(to, field.GetValue(from));
            }
        }
    }
}
