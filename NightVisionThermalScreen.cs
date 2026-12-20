using BepInEx.Configuration;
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
//    WHT or BLK for white hot or black hot (the T7 has both, by a button), and the bar, full.
internal static partial class NightVisionEyepieces
{
    internal static bool ThermalBlackHot;
    internal static KeyboardShortcut ThermalNextKey = new KeyboardShortcut(KeyCode.RightArrow), ThermalPreviousKey = new KeyboardShortcut(KeyCode.LeftArrow);
    internal static System.Action? ThermalPolarityTurned;   // a key pressed: the setting turned over (NewCameraPlugin)

    private const float ScreenMiddle = 0.5f, ScreenContrast = 3f, ScreenSpread = 0.16f, ScreenFollow = 0.8f;   // the last in seconds
    private static readonly Color ScreenWhite = new Color(0.89f, 0.96f, 1f);   // a faint cool white (the user's, 2026-12-20: 2.0.9's less blue, its blue edge kept)
    private const float ScreenCupLight = 0.25f;     // the screen's light in its eyecup, of a tube's

    private static Shader? _thermalScreenShader;
    private static Material? _thermalScreenMaterial;
    private static RenderTexture? _screenMeasure;
    private static readonly RenderTexture?[] _screenLevels = new RenderTexture?[2];
    private static int _screenLevelNow, _screenFrame = -10;
    private static Texture2D? _screenMarks;
    private static bool _screenMarksBlack, _screenNoted;
    private static readonly int ScreenAreaId = Shader.PropertyToID("_ScreenArea"), ScreenId = Shader.PropertyToID("_Screen");
    private static readonly int ScreenTintId = Shader.PropertyToID("_ScreenTint"), ScreenEaseId = Shader.PropertyToID("_ScreenEase");
    private static readonly int ScreenLevelId = Shader.PropertyToID("_ScreenLevel"), ScreenMarksId = Shader.PropertyToID("_ScreenMarks");
    private static readonly int ScreenOnId = Shader.PropertyToID("_ScreenOn");

    // Each frame, while the goggles show: the keys, the arrows as the other goggles' modes have them (the user's, 2026-12-20).
    // Not while a menu or the inventory has the cursor. With only two kinds of picture either turns it over. (Not KeyboardShortcut.IsDown, which any other key held, walking, stops.)
    private static void UpdateThermalScreen(bool shown)
    {
        if (shown && !Cursor.visible && (PressedNow(ThermalNextKey) || PressedNow(ThermalPreviousKey)))
            ThermalPolarityTurned?.Invoke();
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
        screen.SetVector(ScreenId, new Vector4(ScreenMiddle, ScreenContrast, ScreenSpread, ThermalBlackHot ? 1f : 0f));
        screen.SetVector(ScreenTintId, new Vector4(ScreenWhite.r, ScreenWhite.g, ScreenWhite.b, linear ? 1f : 0f));
        // (Followed only from the frame before; switched on again, the mean as it is now.)
        screen.SetFloat(ScreenEaseId, _screenFrame >= Time.frameCount - 1 ? 1f - Mathf.Exp(-Time.deltaTime / ScreenFollow) : 1f);
        Graphics.Blit(picture, _screenMeasure, screen, 0);
        _screenMeasure.GenerateMips();
        screen.SetTexture(ScreenLevelId, _screenLevels[_screenLevelNow]);
        _screenLevelNow = 1 - _screenLevelNow;
        Graphics.Blit(_screenMeasure, _screenLevels[_screenLevelNow], screen, 1);
        screen.SetTexture(ScreenLevelId, _screenLevels[_screenLevelNow]);
        made = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.ARGBHalf);
        Graphics.Blit(picture, made, screen, 2);
        _screenFrame = Time.frameCount;
        if (!_screenNoted)
        {
            _screenNoted = true;
            NoteScreenLevel(linear);
        }
        return made;
    }

    // Once a session, a moment after it comes on: what the mean and the spread were, without holding up a frame.
    private static void NoteScreenLevel(bool linear)
    {
        AsyncGPUReadback.Request(_screenMeasure!, 6, TextureFormat.RGBAFloat, request =>
        {
            if (request.hasError)
                return;
            Vector4 level = request.GetData<Vector4>()[0];
            float spread = Mathf.Sqrt(Mathf.Max(level.y - level.x * level.x, 0f));
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: the game's picture has a mean of {level.x:F3} and a spread of {spread:F3} of the display's range ({(linear ? "linear" : "gamma")} colour); shown about {ScreenMiddle:F2}, contrast times {Mathf.Clamp(ScreenSpread / Mathf.Max(spread, 1e-3f), 1f, ScreenContrast):F2}; {(ThermalBlackHot ? "black" : "white")} hot.");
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

    // Where each eyepiece's own marks stand (the user's, 2026-12-20: "UI 做成两个目镜都有，拉近以后自然合并成一个"). Further out the
    // two glasses are two rounds side by side, and each has its marks about its own middle; as they near and each shows
    // more of the screen, the marks go to the screen's own middle, which is one for both. By how wide a glass is seen:
    // apart at MarksApart (the tangent of its half width), one at MarksOne, where the whole screen shows.
    private const float MarksApart = 0.22f, MarksOne = 0.48f;
    private static readonly int[] ScreenMarkIds = { Shader.PropertyToID("_ScreenMark0"), Shader.PropertyToID("_ScreenMark1") };
    private static readonly int[] ScreenAxisIds = { Shader.PropertyToID("_ScreenAxis0"), Shader.PropertyToID("_ScreenAxis1") };
    private static void PlaceMarks(Material composite, int side, Vector3 axis, Vector3 line, float radius, Vector3 up)
    {
        Vector3 above = (up - axis * Vector3.Dot(up, axis)).normalized, across = Vector3.Cross(above, axis);
        float along = Vector3.Dot(line, axis), apart = 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Tan(radius) - MarksApart) / (MarksOne - MarksApart));
        Vector2 middle = along > 0.1f
            ? new Vector2(Vector3.Dot(line, across) / along / Mathf.Tan(_device.FieldRect.x * 0.5f * Mathf.Deg2Rad),
                Vector3.Dot(line, above) / along / Mathf.Tan(_device.FieldRect.y * 0.5f * Mathf.Deg2Rad))
            : Vector2.zero;
        composite.SetVector(ScreenMarkIds[side], new Vector4(middle.x, middle.y, apart, 0f));
        composite.SetVector(ScreenAxisIds[side], axis);
        if (side == 0 && Active && Time.unscaledTime >= _marksNoteAt && Mathf.Abs(apart - _marksNoted) > 0.2f)
        {
            _marksNoteAt = Time.unscaledTime + 2f;
            _marksNoted = apart;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: the left glass {radius * 2f * Mathf.Rad2Deg:F0} degrees wide, its middle {middle.x:F2},{middle.y:F2} of the screen; the eyepieces' marks apart {apart:F2}.");
        }
    }
    private static float _marksNoteAt, _marksNoted = -1f;

    // The screen straight ahead of the eyes. As the head's pose holds the goggles they look a little aside of the view, steadily:
    // in the user's screens of 2026-12-20 the rectangle and its cross stood 0.5 degrees left of and 0.3 above where the gun
    // aims, aimed or not ("这个十字准星离玩家的瞄准点偏左"). That steady part is taken out; what is quicker (the head's bob) is left,
    // and what is more than a few degrees too: that is the mount's or the helmet's tilt as the player set it.
    private const float StraightFollow = 1f, StraightWithin = 2f, StraightPast = 4f;   // seconds; degrees
    private static Quaternion _screenStraight = Quaternion.identity;
    private static Vector2 _screenAside;
    private static int _screenAsideFrame = -10, _screenAsideCount;
    private static void FollowScreenAxis(Transform view)
    {
        _screenStraight = Quaternion.identity;
        if (!_device.Thermal || !Active)
            return;
        Vector3 axis = view.InverseTransformDirection(-_lensNodes[CentreLensA].forward);
        Vector2 aside = new Vector2(Mathf.Atan2(axis.x, axis.z), Mathf.Atan2(axis.y, new Vector2(axis.x, axis.z).magnitude)) * Mathf.Rad2Deg;
        bool follows = _screenAsideFrame >= Time.frameCount - 1;
        _screenAside = follows ? Vector2.Lerp(_screenAside, aside, 1f - Mathf.Exp(-Time.deltaTime / StraightFollow)) : aside;
        _screenAsideFrame = Time.frameCount;
        float Out(float steady) => steady * (1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(steady) - StraightWithin) / (StraightPast - StraightWithin)));
        _screenStraight = Quaternion.AngleAxis(-Out(_screenAside.x), view.up) * Quaternion.AngleAxis(Out(_screenAside.y), view.right);
        _screenAsideCount = follows ? _screenAsideCount + 1 : 0;
        if (_screenAsideCount == 240)
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: the goggles look {_screenAside.x:F2} degrees right of and {_screenAside.y:F2} above the view, steadily; {Out(_screenAside.x):F2} and {Out(_screenAside.y):F2} taken out.");
    }

    // For the composite: what is written on the screen, with the goggles on.
    private static void SetThermalMarks(Material composite)
    {
        bool on = _device.Thermal && Active && _thermalScreenShader != null;
        composite.SetFloat(ScreenOnId, on ? 1f : 0f);
        if (!on)
            return;
        if (_screenMarks == null || _screenMarksBlack != ThermalBlackHot)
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
        var pixels = new Color32[MarksWide * MarksHigh];
        // (Clear of the marks' own colour, so that their edges do not darken as they are sampled between pixels.)
        Color32 yellow = new Color32(255, 236, 120, 255), clear = new Color32(255, 236, 120, 0);
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = clear;
        void Dot(int x, int y, Color32 colour) => pixels[y * MarksWide + x] = colour;
        // The middle: a small cross.
        for (int d = -2; d <= 2; d++)
        {
            Dot(MarksWide / 2 + d, MarksHigh / 2, yellow);
            Dot(MarksWide / 2, MarksHigh / 2 + d, yellow);
        }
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
        for (int letter = 0; letter < word.Length; letter++)
            for (int row = 0; row < 7; row++)
                for (int column = 0; column < 5; column++)
                    if (word[letter][row][column] == '#')
                        Dot(203 + letter * 7 + column, MarksHigh - 11 - row, yellow);
        // Bottom right: the bar, green over yellow.
        for (int x = 197; x < 228; x++)
            for (int y = 8; y < 14; y++)
                Dot(x, y, y >= 11 ? new Color32(30, 225, 120, 255) : new Color32(190, 225, 40, 255));
        _screenMarks.SetPixels32(pixels);
        _screenMarks.Apply(false);
    }

    private static void ReleaseThermalScreen()
    {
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
