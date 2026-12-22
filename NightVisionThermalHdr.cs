using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// Bands on the snow, a 255th apart and moving (the user's, 2026-12-22: "地上的阴影分层也有些夸张，而且还会闪",
// "现在就 t-7 有这个分层的问题，不能有分层"). The goggles took the frame at their stage: 2560x1600 ARGB32, after the
// game's tone mapping, so 8 bits; the screen widens it 3 times and its 1/255 steps were plateaus. The T-7's own
// picture before the tone mapping is 16-bit (the game's thermal target after its noise pass), kept each frame and put
// through the game's own curve from heat to the display (HeatToDisplay) in place of the 8-bit frame, before anything of
// the goggles' own (the IR layer, the objective's focus, the near blur, the screen), so all of it works on the smooth one.
// The curve was measured on the user's captures (2026-12-22, seven in focus, day and night): the same in each, the
// fixed one below within 0.1 level of the game's on the mean. It is fixed: 2.0.86 measured it every frame against the
// 8-bit frame, which carries the game's glow about warm things and, looking at the ground up close, the objective's
// blur: the screen followed those, lighter and darker ("感觉还在自动变暗"). The game's own heat has steps too (pass 12
// evens those under 0.003).
internal static partial class NightVisionEyepieces
{
    private const int HdrMapPass = 12;
    private static RenderTexture? _thermalHdr, _hdrEquiv;
    private static Texture2D? _heatToDisplay;
    private static int _hdrFrame = -10;
    private static bool _hdrNoted;
    private static readonly int ScreenCurveId = Shader.PropertyToID("_ScreenCurve");
    private static readonly int ThermalDdeId = Shader.PropertyToID("_ThermalDde");

    // The game's curve: the display's value (0-1, gamma) for heats from 0.1 to 1.6, evenly by their log (heatT in the
    // shader). From the captures 20261222-084445 to -093351: 0.1323 (the coldest) 61 levels, 0.15 73, 0.2 100, 0.3 154;
    // past 0.34 carried on as it went (white on the screen there).
    private static readonly float[] HeatToDisplay =
    {
        0.08563f, 0.09634f, 0.10588f, 0.11457f, 0.12262f, 0.13016f, 0.13728f, 0.14406f,
        0.15054f, 0.15677f, 0.16277f, 0.16859f, 0.17423f, 0.17972f, 0.18507f, 0.19030f,
        0.19541f, 0.20043f, 0.20534f, 0.21018f, 0.21493f, 0.21961f, 0.22422f, 0.22877f,
        0.23326f, 0.23770f, 0.24239f, 0.24722f, 0.25137f, 0.25535f, 0.25932f, 0.26314f,
        0.26677f, 0.27040f, 0.27418f, 0.27856f, 0.28295f, 0.28734f, 0.29181f, 0.29629f,
        0.30076f, 0.30524f, 0.30971f, 0.31409f, 0.31759f, 0.32109f, 0.32460f, 0.32810f,
        0.33160f, 0.33446f, 0.33669f, 0.33892f, 0.34115f, 0.34338f, 0.34617f, 0.35089f,
        0.35560f, 0.36031f, 0.36503f, 0.37000f, 0.37579f, 0.38159f, 0.38738f, 0.39318f,
        0.39869f, 0.40391f, 0.40914f, 0.41436f, 0.41958f, 0.42506f, 0.43054f, 0.43601f,
        0.44149f, 0.44715f, 0.45288f, 0.45861f, 0.46435f, 0.47023f, 0.47622f, 0.48221f,
        0.48819f, 0.49435f, 0.50059f, 0.50684f, 0.51308f, 0.51955f, 0.52605f, 0.53255f,
        0.53880f, 0.54443f, 0.55006f, 0.55568f, 0.56056f, 0.56523f, 0.56990f, 0.57517f,
        0.58122f, 0.58727f, 0.59288f, 0.59664f, 0.60040f, 0.60424f, 0.60943f, 0.61461f,
        0.61979f, 0.62515f, 0.63050f, 0.63558f, 0.63834f, 0.64110f, 0.64463f, 0.65032f,
        0.65601f, 0.66116f, 0.66578f, 0.67042f, 0.67507f, 0.67973f, 0.68440f, 0.68909f,
        0.69378f, 0.69849f, 0.70322f, 0.70795f, 0.71270f, 0.71746f, 0.72224f, 0.72703f,
        0.73183f, 0.73665f, 0.74148f, 0.74633f, 0.75119f, 0.75607f, 0.76096f, 0.76586f,
        0.77079f, 0.77572f, 0.78068f, 0.78565f, 0.79063f, 0.79563f, 0.80065f, 0.80568f,
        0.81074f, 0.81580f, 0.82089f, 0.82599f, 0.83111f, 0.83625f, 0.84140f, 0.84658f,
        0.85177f, 0.85698f, 0.86220f, 0.86745f, 0.87272f, 0.87800f, 0.88330f, 0.88862f,
        0.89397f, 0.89933f, 0.90471f, 0.91011f, 0.91553f, 0.92097f, 0.92643f, 0.93191f,
        0.93741f, 0.94293f, 0.94848f, 0.95404f, 0.95963f, 0.96524f, 0.97087f, 0.97652f,
        0.98219f, 0.98789f, 0.99360f, 0.99934f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f,
        1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f, 1.00000f
    };

    private static void InstallHdr(Harmony harmony)
    {
        MethodInfo? fill = AccessTools.Method(typeof(SSAAPropagator), nameof(SSAAPropagator.FillCommandBuffer));
        if (fill != null)
            harmony.Patch(fill, postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(KeepHdrPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
    }

    private static void KeepHdrPostfix(SSAAPropagator __instance, CommandBuffer externalCommandBuffer)
    {
        if (!_followWanted || externalCommandBuffer == null || _edgeCamera == null || __instance.gameObject != _edgeCamera.gameObject || HdrTargets == null || HdrNow == null)
            return;
        RenderTexture[] t = HdrTargets(__instance);
        int now = HdrNow(__instance);
        if (t == null || now < 0 || now >= t.Length || t[now] == null)
            return;
        RenderTexture from = t[now];
        if (_thermalHdr == null || _thermalHdr.width != from.width || _thermalHdr.height != from.height || _thermalHdr.format != from.format)
        {
            ReleaseHdr(false);
            _thermalHdr = new RenderTexture(from.width, from.height, 0, from.format, RenderTextureReadWrite.Linear)
            {
                name = "Justachae T-7 picture before tone mapping", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _thermalHdr.Create();
        }
        externalCommandBuffer.CopyTexture(from, _thermalHdr);
        _hdrFrame = Time.frameCount;
    }

    // The frame the goggles work from: the T-7's 16-bit picture through the game's curve, when this frame's is kept;
    // null when not (the 8-bit frame then, as before).
    private static RenderTexture? HdrFrame(RenderTexture frame)
    {
        if (_thermalScreenShader == null || _hdrFrame != Time.frameCount || _thermalHdr == null || _thermalHdr.width != frame.width || _thermalHdr.height != frame.height)
            return null;
        Material screen = _thermalScreenMaterial ??= new Material(_thermalScreenShader) { name = "Justachae thermal screen", hideFlags = HideFlags.DontSave };
        if (_heatToDisplay == null)
        {
            _heatToDisplay = new Texture2D(HeatToDisplay.Length, 1, TextureFormat.RFloat, false, true)
            {
                name = "Justachae T-7 curve", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _heatToDisplay.SetPixelData(HeatToDisplay, 0);
            _heatToDisplay.Apply(false, true);
        }
        if (_hdrEquiv == null || _hdrEquiv.width != frame.width || _hdrEquiv.height != frame.height)
        {
            if (_hdrEquiv != null)
            {
                _hdrEquiv.Release();
                Object.Destroy(_hdrEquiv);
            }
            _hdrEquiv = new RenderTexture(frame.width, frame.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "Justachae T-7 frame", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _hdrEquiv.Create();
        }
        screen.SetTexture(ScreenCurveId, _heatToDisplay);
        screen.SetFloat(ThermalDdeId, ThermalDetail ? 1f : 0f);
        screen.SetVector(ScreenTintId, new Vector4(ScreenWhite.r, ScreenWhite.g, ScreenWhite.b, QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f : 0f));
        Graphics.Blit(_thermalHdr, _hdrEquiv, screen, HdrMapPass);
        if (!_hdrNoted)
        {
            _hdrNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: from the T-7's 16-bit picture before the tone mapping ({_thermalHdr.width}x{_thermalHdr.height} {_thermalHdr.format}), through the game's own curve (fixed), before the goggles' focus and near blur.");
        }
        return _hdrEquiv;
    }

    private static void ReleaseHdr(bool all)
    {
        foreach (RenderTexture? t in all ? new[] { _thermalHdr, _hdrEquiv } : new[] { _thermalHdr })
        {
            if (t == null)
                continue;
            t.Release();
            Object.Destroy(t);
        }
        _thermalHdr = null;
        if (all)
        {
            _hdrEquiv = null;
            if (_heatToDisplay != null)
                Object.Destroy(_heatToDisplay);
            _heatToDisplay = null;
        }
        _hdrFrame = -10;
    }
}
