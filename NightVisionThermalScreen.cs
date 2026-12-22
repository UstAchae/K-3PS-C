using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The T-7's screens (2.0.8, the user's, 2026-12-19: "眼罩里面黑乎乎的", with stills of a real one: a bright
// rectangle, a deep blue line at its edge, a small mark in the middle, some yellow
// characters at the top right, a green and yellow bar at the bottom right). The heat stays the game's own; this is
// only how the display shows it (NvgThermalScreen.shader), and what is written on it.
//  - Why it was dark: the game's thermal shows a cold room at a tenth of the display's range (the hideout), and the
//    lenses showed it as it is. A thermal camera's display spreads what it sees over its own range; so does this: the
//    mean of what the screen shows, followed slowly, stands at the screen's middle, the contrast widened by at most
//    ScreenContrast. All of it on the GPU, nothing read back.
//  - The screen's shape and field are as they were (50 by 35 degrees, its edges seen with the goggles near the eyes, cut round by
//    the glasses further out, as the real one's): the user's, the same day. 2.0.8 had the eyes 38 mm nearer; taken out.
//  - What is written: the stills are too poor to read, and the maker's manual could not be had, so the words are ours:
//    WHT or BLK for white hot or black hot (the T7 has both, by a button), the zoom, and the bar, full.
//  - The zoom (2.0.15, the user's, 2026-12-20): the T7's own 2x digital one: the middle of the picture drawn out, no finer.
internal static partial class NightVisionEyepieces
{
    internal static bool ThermalBlackHot;
    internal static KeyboardShortcut ThermalNextKey = new KeyboardShortcut(KeyCode.RightArrow), ThermalPreviousKey = new KeyboardShortcut(KeyCode.LeftArrow);
    internal static KeyboardShortcut ThermalZoomInKey = new KeyboardShortcut(KeyCode.UpArrow), ThermalZoomOutKey = new KeyboardShortcut(KeyCode.DownArrow);
    private const int ScreenZoomMost = 2;
    private static int _screenZoom = 1;
    internal static System.Action? ThermalPolarityTurned;   // a key pressed: the setting turned over (NewCameraPlugin)

    // White hot: the mean at the grey of the game's own T-7 (54 of 255 after the screen's curve; the user's, 2026-12-20: the
    // half grey it had was too white beside vanilla's). Black hot: half grey as before, so that what is hot has dark to go to.
    private const float ScreenMiddle = 0.263f, ScreenMiddleBlack = 0.5f, ScreenContrast = 3f, ScreenSpread = 0.16f, ScreenFollow = 0.8f;   // the last in seconds
    private static readonly Color ScreenWhite = new Color(0.89f, 0.96f, 1f);   // a faint cool white (the user's, 2026-12-20: 2.0.9's less blue, its blue edge kept)
    private const float ScreenCupLight = 0.25f;     // the screen's light in its eyecup, of a tube's

    private static Shader? _thermalScreenShader;
    private static Material? _thermalScreenMaterial;
    private static RenderTexture? _screenMeasure;
    private static readonly RenderTexture?[] _screenLevels = new RenderTexture?[2];
    private static int _screenLevelNow, _screenFrame = -10;
    // Just on, the first frames are not yet what the goggles see (the frame the game blacks out, our camera's first ones):
    // the mean taken from them was far off, and the picture came on dark and rose for five seconds (the user's, 2026-12-20;
    // on their recording 24 of 255 a second after it came on, 53 after five). For this long the mean is the frame's own.
    private const float ScreenSettles = 1f;
    // Fixed levels (2.0.86, the user's word): the mean the screen used to follow to, as the log has it on the T-7 in the
    // snow (0.29 of the display's range), shown at its usual widening (3).
    private const float ScreenFixedMean = 0.29f;
    private static readonly int ScreenFixedId = Shader.PropertyToID("_ScreenFixed");
    private static float _screenSince;
    private static int _screenNotes;
    private static Texture2D? _screenMarks;
    private static bool _screenMarksBlack;
    private static int _screenMarksZoom;
    private static readonly int ScreenAreaId = Shader.PropertyToID("_ScreenArea"), ScreenId = Shader.PropertyToID("_Screen");
    private static readonly int ScreenTintId = Shader.PropertyToID("_ScreenTint"), ScreenEaseId = Shader.PropertyToID("_ScreenEase");
    private static readonly int ScreenLevelId = Shader.PropertyToID("_ScreenLevel"), ScreenMarksId = Shader.PropertyToID("_ScreenMarks");
    private static readonly int ScreenOnId = Shader.PropertyToID("_ScreenOn"), ScreenZoomId = Shader.PropertyToID("_ScreenZoom");

    // Each frame, while the goggles show: the keys, the arrows as the other goggles' modes have them (the user's, 2026-12-20).
    // Not while a menu or the inventory has the cursor. With only two kinds of picture either turns it over. (Not KeyboardShortcut.IsDown, which any other key held, walking, stops.)
    private static void UpdateThermalScreen(bool shown)
    {
        if (!shown || Cursor.visible)
            return;
        if (!ClipOnLink.TakesModeArrows && (PressedNow(ThermalNextKey) || PressedNow(ThermalPreviousKey)))
            ThermalPolarityTurned?.Invoke();
        if (ClipOnLink.TakesArrows)
            return;   // aiming through a night-vision clip-on: the arrows turn its gain knob
        if (PressedNow(ThermalZoomInKey))
            _screenZoom = ScreenZoomMost;
        else if (PressedNow(ThermalZoomOutKey))
            _screenZoom = 1;
    }

    private static bool PressedNow(KeyboardShortcut key)
    {
        if (key.MainKey == KeyCode.None || !Input.GetKeyDown(key.MainKey))
            return false;
        foreach (KeyCode[] group in ModifierKeys)
        {
            bool wanted = false;
            foreach (KeyCode modifier in key.Modifiers)
                wanted |= modifier == group[0] || modifier == group[1];
            if (wanted != (Input.GetKey(group[0]) || Input.GetKey(group[1])))
                return false;
        }
        return true;
    }

    // The goggles' picture as their screens show it.
    private static Texture ThermalScreen(Component camera, Texture picture, ref RenderTexture? made)
    {
        if (_thermalScreenShader == null)
            return picture;
        Material screen = _thermalScreenMaterial ??= new Material(_thermalScreenShader) { name = "Justachae thermal screen", hideFlags = HideFlags.DontSave };
        if (_screenMeasure == null)
        {
            _screenMeasure = ScreenTexture(64, true);
            _screenLevels[0] = ScreenTexture(1, false);
            _screenLevels[1] = ScreenTexture(1, false);
            _screenFrame = -10;
        }
        Vector2 area = new Vector2(0.5f, 0.5f);
        if (camera.TryGetComponent(out Camera view))
        {
            float tall = Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
            area.x = Mathf.Min(0.5f, 0.5f * Mathf.Tan(_device.FieldRect.x * 0.5f * Mathf.Deg2Rad) / (tall * view.aspect));
            area.y = Mathf.Min(0.5f, 0.5f * Mathf.Tan(_device.FieldRect.y * 0.5f * Mathf.Deg2Rad) / tall);
        }
        bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        screen.SetVector(ScreenAreaId, area);
        screen.SetVector(ScreenId, new Vector4(ThermalBlackHot ? ScreenMiddleBlack : ScreenMiddle, ScreenContrast, ScreenSpread, ThermalBlackHot ? 1f : 0f));
        screen.SetVector(ScreenTintId, new Vector4(ScreenWhite.r, ScreenWhite.g, ScreenWhite.b, linear ? 1f : 0f));
        screen.SetVector(ScreenFixedId, new Vector4(ScreenFixedMean, ScreenContrast, 1f, 0f));
        // (Followed only from the frame before; switched on again, the mean as it is now.)
        if (_screenFrame < Time.frameCount - 1)
            _screenSince = Time.time;
        float on = Time.time - _screenSince;
        screen.SetFloat(ScreenEaseId, on < ScreenSettles ? 1f : 1f - Mathf.Exp(-Time.deltaTime / ScreenFollow));
        CaptureScreen(picture);
        picture = HdrScreenPicture(screen, picture);   // (NightVisionThermalHdr.cs)
        Graphics.Blit(picture, _screenMeasure, screen, 0);
        _screenMeasure.GenerateMips();
        screen.SetTexture(ScreenLevelId, _screenLevels[_screenLevelNow]);
        _screenLevelNow = 1 - _screenLevelNow;
        Graphics.Blit(_screenMeasure, _screenLevels[_screenLevelNow], screen, 1);
        screen.SetTexture(ScreenLevelId, _screenLevels[_screenLevelNow]);
        made = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.ARGBHalf);
        RenderTexture? blurred = ThermalNear(camera, picture);   // (NightVisionDefocus.cs)
        Graphics.Blit(blurred != null ? blurred : picture, made, screen, 2);
        if (blurred != null)
            RenderTexture.ReleaseTemporary(blurred);
        _screenFrame = Time.frameCount;
        if (_screenNotes < 4 && on >= _screenNotes * 0.5f)
        {
            _screenNotes++;
            NoteScreenLevel(linear, on);
        }
        return made;
    }

    // Once a session, as it comes on and in the second and a half after: what the mean and the spread were, without holding up a frame.
    private static void NoteScreenLevel(bool linear, float on)
    {
        AsyncGPUReadback.Request(_screenMeasure!, 6, TextureFormat.RGBAFloat, request =>
        {
            if (request.hasError)
                return;
            Vector4 level = request.GetData<Vector4>()[0];
            float spread = Mathf.Sqrt(Mathf.Max(level.y - level.x * level.x, 0f));
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen, on for {on:F1} s: the game's picture has a mean of {level.x:F3} and a spread of {spread:F3} of the display's range ({(linear ? "linear" : "gamma")} colour); shown about {(ThermalBlackHot ? ScreenMiddleBlack : ScreenMiddle):F2}, contrast times {Mathf.Clamp(ScreenSpread / Mathf.Max(spread, 1e-3f), 1f, ScreenContrast):F2}; {(ThermalBlackHot ? "black" : "white")} hot.");
        });
    }

    private static RenderTexture ScreenTexture(int size, bool mips)
    {
        var texture = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
        {
            name = "Justachae thermal screen level", useMipMap = mips, autoGenerateMips = false,
            filterMode = mips ? FilterMode.Trilinear : FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
        };
        texture.Create();
        return texture;
    }

    // The marks stay where they are on the screen, however near the goggles are and wherever each glass shows it from; a
    // glass cuts them off as it does the screen itself (the user's, 2026-12-20: "HUD 不要让它动，让它一直待在矩形的固定位置上").
    // 2.0.10 to 2.0.38 had them about the middle of each glass, going to the screen's as the goggles came near.
    private static readonly int[] ScreenAxisIds = { Shader.PropertyToID("_ScreenAxis0"), Shader.PropertyToID("_ScreenAxis1") };

    // For the composite: what is written on the screen, with the goggles on.
    private static void SetThermalMarks(Material composite)
    {
        bool on = _device.Thermal && Active && _thermalScreenShader != null;
        composite.SetFloat(ScreenOnId, on ? 1f : 0f);
        if (!on)
            return;
        composite.SetFloat(ScreenZoomId, _screenZoom);
        if (_screenMarks == null || _screenMarksBlack != ThermalBlackHot || _screenMarksZoom != _screenZoom)
            DrawMarks();
        composite.SetTexture(ScreenMarksId, _screenMarks);
    }

    private const int MarksWide = 240, MarksHigh = 168;
    private static void DrawMarks()
    {
        _screenMarks ??= new Texture2D(MarksWide, MarksHigh, TextureFormat.RGBA32, false)
        {
            name = "Justachae thermal screen marks", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
        };
        _screenMarksBlack = ThermalBlackHot;
        _screenMarksZoom = _screenZoom;
        var pixels = new Color32[MarksWide * MarksHigh];
        // (Clear of the marks' own colour, so that their edges do not darken as they are sampled between pixels.)
        Color32 yellow = new Color32(255, 236, 120, 255), clear = new Color32(255, 236, 120, 0);
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = clear;
        void Dot(int x, int y, Color32 colour) => pixels[y * MarksWide + x] = colour;
        // (No cross in the middle: taken out at the user's word, 2026-12-20.)
        // Top right: the picture's kind, 5 by 7 letters.
        string[][] word = ThermalBlackHot
            ? new[]
            {
                new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
                new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
                new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
            }
            : new[]
            {
                new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#" },
                new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
                new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
            };
        void Write(string[][] letters, int left, int top)
        {
            for (int letter = 0; letter < letters.Length; letter++)
                for (int row = 0; row < 7; row++)
                    for (int column = 0; column < 5; column++)
                        if (letters[letter][row][column] == '#')
                            Dot(left + letter * 7 + column, top - row, yellow);
        }
        Write(word, 203, MarksHigh - 11);
        // Under it, level with its right end: how many times the picture is drawn out.
        Write(new[]
        {
            new[] { ".....", ".....", "#...#", ".#.#.", "..#..", ".#.#.", "#...#" },
            _screenZoom > 1
                ? new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" }
                : new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
        }, 210, MarksHigh - 22);
        // Bottom right: the bar, green over yellow.
        for (int x = 197; x < 228; x++)
            for (int y = 8; y < 14; y++)
                Dot(x, y, y >= 11 ? new Color32(30, 225, 120, 255) : new Color32(190, 225, 40, 255));
        _screenMarks.SetPixels32(pixels);
        _screenMarks.Apply(false);
    }

    // The band the game's thermal draws about whatever is near (it sharpens its picture: some four pixels of a darker rim on
    // what lies behind the gun) moves with the gun, but its pixels have the motion of what lies behind. The upscaler kept the
    // last frames' rims where they had been: aiming and standing still, copies of the sight's edges trailed beside it (the
    // user's, 2026-12-20: "瞄准，枪会有拖影"; the frames before the upscaler had none, recorded 2026-12-20, and the gun's own motion
    // was right to 0.1 px). So within 5 px of something nearer a pixel has that thing's motion (NvgThermalScreen.shader,
    // passes 3 to 5), once the scene and its motion are drawn and before the upscaler reads them. The heat and the game's
    // drawing of it are as they were.
    // (2.0.68: the game's sharpening is off in the goggles' picture, so there are no rims and nothing beside the gun is
    // given its motion any more, passes 3 and 4 unused: it would be the wrong one for what lies behind.)
    private const int EdgeBackPass = 5, PeopleKeepPass = 6;
    private static readonly int NearMotionId = Shader.PropertyToID("_ThermalNearMotion");
    private static CommandBuffer? _edgeMotion;
    private static Camera? _edgeCamera;
    private static bool _edgeNoted, _edgeRims, _edgePlainNoted;

    // Without any device too: the game's DLSS leaves the same trail behind people in the plain picture (the user's test,
    // 2026-12-21: gone with DLSS off, not with the motion blur off). There the game's motion is put back as soon as the
    // upscaler has read it (giveBack): the player's own motion blur comes after it and must not read "forget".
    private static bool _edgeGives, _edgeGiveNoted;
    private static RenderTexture? _motionKept;          // the game's motion as it was, this frame

    private static bool PlainTrails(Camera? camera) =>
        camera != null && camera.TryGetComponent(out SSAA stage) && stage.IsUsingDLSS();

    private static void InstallMotionBack(Harmony harmony)
    {
        MethodInfo? upscale = AccessTools.Method(typeof(SSAAImpl), nameof(SSAAImpl.RenderImage), new[] { typeof(RenderTexture), typeof(RenderTexture), typeof(bool), typeof(CommandBuffer) });
        if (upscale != null)
            harmony.Patch(upscale, postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(MotionBackPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
        // (first of the postfixes on the upscaler: the snow drawn after it is not followed, NightVisionSnow.cs)
        if (upscale != null)
            harmony.Patch(upscale, postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(FollowPostfix), BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.First });
        if (upscale != null)
            harmony.Patch(upscale, postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(HaloPostfix), BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.First });
        InstallCapture(harmony);
        InstallHdr(harmony);
    }

    private static void MotionBackPostfix(SSAAImpl __instance, RenderTexture destination, CommandBuffer externalCommandBuffer)
    {
        if (!_edgeGives || _edgeCamera == null || _motionKept == null || externalCommandBuffer == null || __instance.gameObject != _edgeCamera.gameObject)
            return;
        externalCommandBuffer.Blit(_motionKept, BuiltinRenderTextureType.MotionVectors);
        externalCommandBuffer.SetRenderTarget(destination);
        if (!_edgeGiveNoted)
        {
            _edgeGiveNoted = true;
            NewCameraPlugin.Log?.LogInfo("Plain picture: where a person has just gone DLSS is told to forget them; the game's motion put back after it.");
        }
    }

    private static RenderTexture MotionKept(int width, int height)
    {
        if (_motionKept != null && _motionKept.width == width && _motionKept.height == height)
            return _motionKept;
        ReleaseMotionKept();
        _motionKept = new RenderTexture(width, height, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
        {
            name = "Justachae motion kept", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
        };
        _motionKept.Create();
        return _motionKept;
    }

    private static void ReleaseMotionKept()
    {
        if (_motionKept == null)
            return;
        _motionKept.Release();
        Object.Destroy(_motionKept);
        _motionKept = null;
    }

    //
    // Without the rims for the tubes' picture (rims false): the same upscaler left other people's old places dark on the
    // snow beside them, seen through a fusion most of all, the heat keeping to the man and the tubes' picture of him
    // trailing (the user's video, 2026-12-21 13:14: "热融合的拖影还在"). There only the people's step runs.
    private static void ThermalEdgeMotion(Camera? camera, bool wanted, bool rims, bool giveBack = false)
    {
        wanted = wanted && camera != null && _thermalScreenShader != null && (camera.depthTextureMode & DepthTextureMode.MotionVectors) != 0;
        if (wanted && ReferenceEquals(_edgeCamera, camera) && _edgeRims == rims && _edgeGives == giveBack && _peopleWas != null && _peopleWas.width == camera!.pixelWidth && _peopleWas.height == camera.pixelHeight)
            return;
        if (_edgeCamera != null && _edgeMotion != null)
            _edgeCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _edgeMotion);
        _edgeCamera = null;
        if (!wanted)
            return;
        bool sized = _peopleWas != null && _peopleWas.width == camera!.pixelWidth && _peopleWas.height == camera.pixelHeight;
        if (_edgeMotion == null || !sized || _edgeRims != rims || _edgeGives != giveBack)
        {
            Material screen = _thermalScreenMaterial ??= new Material(_thermalScreenShader!) { name = "Justachae thermal screen", hideFlags = HideFlags.DontSave };
            RenderTexture people = PeopleWas(camera!.pixelWidth, camera.pixelHeight);   // (NightVisionThermalPeople.cs)
            screen.SetTexture(PeopleWasId, people);
            _edgeMotion ??= new CommandBuffer { name = "Justachae thermal edges' motion" };
            _edgeMotion.Clear();
            _edgeRims = rims;
            _edgeGives = giveBack;
            // (kept in the thermal too: the picture's own following reads it, pass 8, after the upscaler)
            RenderTexture? kept = MotionKept(camera.pixelWidth, camera.pixelHeight);
            if (kept == null)
                _edgeMotion.GetTemporaryRT(NearMotionId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear);
            if (kept != null)
            {
                _edgeMotion.Blit(BuiltinRenderTextureType.MotionVectors, kept);
                _edgeMotion.SetGlobalTexture(NearMotionId, kept);
            }
            else
                _edgeMotion.Blit(BuiltinRenderTextureType.MotionVectors, NearMotionId);
            _edgeMotion.Blit(BuiltinRenderTextureType.None, BuiltinRenderTextureType.MotionVectors, screen, EdgeBackPass);
            _edgeMotion.Blit(BuiltinRenderTextureType.None, people, screen, PeopleKeepPass);
            if (kept == null)
                _edgeMotion.ReleaseTemporaryRT(NearMotionId);
            _edgeMotion.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
        }
        _edgeCamera = camera;
        camera!.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _edgeMotion);
        if (!rims && !giveBack && !_edgePlainNoted)
        {
            _edgePlainNoted = true;
            NewCameraPlugin.Log?.LogInfo("NVG tubes: where a person has just gone the upscaler is told to forget them.");
        }
        if (rims && !_edgeNoted)
        {
            _edgeNoted = true;
            NewCameraPlugin.Log?.LogInfo("NVG thermal: the game's sharpening of the heat off (no rims about things); where a person has just gone the upscaler is told to forget them.");
        }
    }

    // The picture followed in time (pass 8), right after the upscaler and before the game's last thermal pass, which adds
    // the sensor's noise: followed after that pass (2.0.73) the noise was averaged away with the flicker, and the smooth
    // sky showed its 8-bit steps as rings round the trees, moving with the head (the user's video, 2026-12-22). The
    // noise comes after it now, new each frame, as in the vanilla T-7.
    // Off since 2.0.77: it softened the picture (the user, 2026-12-22: "现在感觉很柔和") and did not take the flicker
    // away; the game's frames are taken first (NightVisionThermalCapture.cs).
    private const bool FollowOn = false;
    private const int FollowPass = 8;
    private const float FollowNew = 1f / 6f;   // this frame's share: about six frames held, as the fusion's full heat
    // softened first by a gaussian of half a pixel (the user's choice, 2026-12-22). Offline, fine leaves swaying by
    // under a pixel: the flicker 0.034 raw, 0.023 followed, 0.021 softened and followed; the finest detail 80% of the
    // true picture's (147% raw, aliased). Wider (0.6 to 0.85) took the detail to 51% to 24% for under 6% less flicker.
    private const float FollowSoft = 0.5f;
    private static readonly RenderTexture?[] _followed = new RenderTexture?[2];
    private static int _followNow, _followFrame = -10;
    private static bool _followNoted, _followWanted;
    private static readonly int ScreenHistoryId = Shader.PropertyToID("_ScreenHistory"), ScreenMotionId = Shader.PropertyToID("_ScreenMotion"),
        ScreenHistoryOnId = Shader.PropertyToID("_ScreenHistoryOn"), ScreenNewId = Shader.PropertyToID("_ScreenNew"), ScreenSoftId = Shader.PropertyToID("_ScreenSoft");

    // Each frame: whether the T-7 is the main camera's picture now.
    private static void FollowThermal(bool wanted)
    {
        _followWanted = wanted;
        if (!wanted)
            _followFrame = -10;
    }

    private static void FollowPostfix(SSAAImpl __instance, RenderTexture destination, CommandBuffer externalCommandBuffer)
    {
        if (!FollowOn || !_followWanted || externalCommandBuffer == null || destination == null || _motionKept == null || _edgeCamera == null
            || _thermalScreenMaterial == null || __instance.gameObject != _edgeCamera.gameObject)
            return;
        for (int k = 0; k < 2; k++)
        {
            RenderTexture? t = _followed[k];
            if (t != null && t.width == destination.width && t.height == destination.height)
                continue;
            if (t != null)
            {
                t.Release();
                Object.Destroy(t);
            }
            _followed[k] = t = new RenderTexture(destination.width, destination.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "Justachae thermal picture followed", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            t.Create();
            _followFrame = -10;
        }
        RenderTexture was = _followed[_followNow]!, now = _followed[1 - _followNow]!;
        CommandBuffer cb = externalCommandBuffer;
        cb.SetGlobalTexture(ScreenHistoryId, was);
        cb.SetGlobalTexture(ScreenMotionId, _motionKept);
        cb.SetGlobalFloat(ScreenHistoryOnId, _followFrame == Time.frameCount - 1 ? 1f : 0f);
        cb.SetGlobalFloat(ScreenNewId, FollowNew);
        cb.SetGlobalFloat(ScreenSoftId, FollowSoft);
        cb.Blit(destination, now, _thermalScreenMaterial, FollowPass);
        cb.Blit(now, destination);
        cb.SetRenderTarget(destination);
        _followNow = 1 - _followNow;
        _followFrame = Time.frameCount;
        if (!_followNoted)
        {
            _followNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: the T-7's picture followed in time right after the upscaler, before the game's noise, softened by half a pixel, the still world followed by the cameras themselves ({destination.width}x{destination.height} {destination.format}, the game's motion {_motionKept.width}x{_motionKept.height}, this frame 1/6).");
        }
    }

    private static void ReleaseFollowed()
    {
        _followFrame = -10;
        for (int k = 0; k < 2; k++)
        {
            if (_followed[k] == null)
                continue;
            _followed[k]!.Release();
            Object.Destroy(_followed[k]);
            _followed[k] = null;
        }
    }

    private static void ReleaseThermalScreen()
    {
        ReleaseHdr(true);
        ReleaseFollowed();
        ThermalEdgeMotion(null, false, true);
        ReleasePeople();
        ReleaseMotionKept();
        foreach (RenderTexture? texture in new[] { _screenMeasure, _screenLevels[0], _screenLevels[1] })
        {
            if (texture == null)
                continue;
            texture.Release();
            Object.Destroy(texture);
        }
        _screenMeasure = _screenLevels[0] = _screenLevels[1] = null;
        _screenFrame = -10;
    }
}
