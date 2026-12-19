using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The T-7's screens (2.0.8, the user's, 2026-12-19: "眼罩里面黑乎乎的", with stills of a real one: a bright, cool white
// rectangle, its sides bowed in a little, a deep blue line at its edge, a small mark in the middle, some yellow
// characters at the top right, a green and yellow bar at the bottom right). The heat stays the game's own; this is
// only how the display shows it (NvgThermalScreen.shader), and what is written on it.
//  - Why it was dark: the game's thermal shows a cold room at a tenth of the display's range (the hideout), and the
//    lenses showed it as it is. A thermal camera's display spreads what it sees over its own range; so does this: the
//    mean of what the screen shows, followed slowly, stands at the screen's middle, the contrast widened by at most
//    ScreenContrast. All of it on the GPU, nothing read back.
//  - What is written: the stills are too poor to read, and the maker's manual could not be had, so the words are ours:
//    WHT or BLK for white hot or black hot (the T7 has both, by a button), and the bar, full.
internal static partial class NightVisionEyepieces
{
    internal static bool ThermalBlackHot;
    internal static KeyboardShortcut ThermalPolarityKey = new KeyboardShortcut(KeyCode.Backslash);
    internal static System.Action? ThermalPolarityTurned;   // the key pressed: the setting turned over (NewCameraPlugin)

    private const float ScreenMiddle = 0.5f, ScreenContrast = 3f, ScreenSpread = 0.16f, ScreenFollow = 0.8f;   // the last in seconds
    private static readonly Color ScreenWhite = new Color(0.74f, 0.90f, 1f);
    private const float ScreenCupLight = 0.25f;     // the screen's light in its eyecup, of a tube's
    // The eyecups are soft and give against the face: the eyes stand this much nearer the glasses than the mount alone puts
    // them. Without it they stood 64 mm from them, the glasses 25 degrees wide each, and the screen's edges (50 by 35
    // degrees) all lay outside: two circles, no rectangle. The mount's fore and aft still counts: further out, the
    // glasses cut the screen round again, as the real one seen from afar.
    private const float CupsPressed = 0.038f;

    private static Shader? _thermalScreenShader;
    private static Material? _thermalScreenMaterial;
    private static RenderTexture? _screenMeasure;
    private static readonly RenderTexture?[] _screenLevels = new RenderTexture?[2];
    private static int _screenLevelNow, _screenFrame = -10;
    private static Texture2D? _screenMarks;
    private static bool _screenMarksBlack, _screenNoted;
    private static float _pressedNoted = -1f;
    private static readonly int ScreenAreaId = Shader.PropertyToID("_ScreenArea"), ScreenId = Shader.PropertyToID("_Screen");
    private static readonly int ScreenTintId = Shader.PropertyToID("_ScreenTint"), ScreenEaseId = Shader.PropertyToID("_ScreenEase");
    private static readonly int ScreenLevelId = Shader.PropertyToID("_ScreenLevel"), ScreenMarksId = Shader.PropertyToID("_ScreenMarks");
    private static readonly int ScreenOnId = Shader.PropertyToID("_ScreenOn");

    // Each frame, while the goggles show: the key. (Not KeyboardShortcut.IsDown, which any other key held, walking, stops.)
    private static void UpdateThermalScreen(bool shown)
    {
        if (!shown || ThermalPolarityKey.MainKey == KeyCode.None || !Input.GetKeyDown(ThermalPolarityKey.MainKey))
            return;
        foreach (KeyCode[] group in ModifierKeys)
        {
            bool wanted = false;
            foreach (KeyCode modifier in ThermalPolarityKey.Modifiers)
                wanted |= modifier == group[0] || modifier == group[1];
            if (wanted != (Input.GetKey(group[0]) || Input.GetKey(group[1])))
                return;
        }
        ThermalPolarityTurned?.Invoke();
    }

    // An eye nearer its glass by as much as the soft cup gives (KeptClear then keeps it out of the glass).
    private static Vector3 PressedIn(Transform lens, Vector3 position, Vector3 shift)
    {
        if (!_device.Thermal || !_device.Sealed)
            return shift;
        if (_split >= 0.999f && _pressedNoted < 0f)
        {
            _pressedNoted = lens.InverseTransformPoint(position + shift).z * lens.lossyScale.x;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: an eye {_pressedNoted * 1000f:F1} mm from its eyepiece's mouth, brought {CupsPressed * 1000f:F0} mm nearer (the soft cups pressed on the face).");
        }
        return shift - lens.forward * (CupsPressed * Mathf.Clamp01(_split));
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
