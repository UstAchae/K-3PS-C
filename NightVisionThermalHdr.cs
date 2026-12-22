using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// Bands on the snow, a 255th apart and moving (the user's, 2026-12-22: "地上的阴影分层也有些夸张，而且还会闪",
// "这些分层应该就是过渡不够细腻导致的"; at night most: "现在就 t-7 有这个分层的问题，不能有分层"). The screen read the frame
// at the eyepieces' stage: 2560x1600 ARGB32, after the game's tone mapping, so 8 bits; widened 3 times, its 1/255 steps
// were plateaus. The T-7's own picture before the tone mapping is 16-bit (the game's thermal target, after its noise
// pass), kept each frame. Through what curve the game makes the one of the other was measured on the user's captures
// (2026-12-22: the same at day and at night, within half a level; 99.4% alike pixel by pixel), and is measured here each
// frame the same way (NvgThermalScreen passes 13, 14: the frame's brightness by the heat's bin, a line through the bins
// about each point, held), then the 16-bit picture is put through it (pass 12). Offline on the four captures: within half
// a level of the game's own curve, detail 0.97-1.04 of it, no plateaus. (2.0.80-2.0.82 took one straight line by the
// mean and the spread instead, which lost the grass.)
internal static partial class NightVisionEyepieces
{
    private const int HdrMapPass = 12, HdrScatterPass = 13, HdrCurvePass = 14, HdrSamples = 256 * 160;
    private static RenderTexture? _thermalHdr, _hdrStats, _hdrEquiv;
    private static readonly RenderTexture?[] _hdrCurves = new RenderTexture?[2];
    private static int _hdrCurveNow;
    private static int _hdrFrame = -10;
    private static bool _hdrNoted;
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex"), ScreenHdrId = Shader.PropertyToID("_ScreenHdr"), ScreenStatsId = Shader.PropertyToID("_ScreenStats"),
        ScreenCurveId = Shader.PropertyToID("_ScreenCurve"), ScreenCurveWasId = Shader.PropertyToID("_ScreenCurveWas");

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

    // The picture the screen works from: the 16-bit one through the 8-bit one's curve, when this frame's is kept.
    private static Texture HdrScreenPicture(Material screen, Texture picture)
    {
        if (_hdrFrame != Time.frameCount || _thermalHdr == null || _thermalHdr.width != picture.width || _thermalHdr.height != picture.height)
            return picture;
        if (_hdrStats == null)
        {
            _hdrStats = new RenderTexture(128, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            {
                name = "Justachae T-7 curve bins", filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave,
            };
            _hdrStats.Create();
            for (int k = 0; k < 2; k++)
            {
                _hdrCurves[k] = new RenderTexture(256, 1, 0, RenderTextureFormat.RGFloat, RenderTextureReadWrite.Linear)
                {
                    name = "Justachae T-7 curve", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
                _hdrCurves[k]!.Create();
                RenderTexture keep = RenderTexture.active;
                RenderTexture.active = _hdrCurves[k];
                GL.Clear(false, true, Color.clear);
                RenderTexture.active = keep;
            }
        }
        if (_hdrEquiv == null || _hdrEquiv.width != picture.width || _hdrEquiv.height != picture.height)
        {
            if (_hdrEquiv != null)
            {
                _hdrEquiv.Release();
                Object.Destroy(_hdrEquiv);
            }
            _hdrEquiv = new RenderTexture(picture.width, picture.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "Justachae T-7 screen picture", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _hdrEquiv.Create();
        }
        // The bins: the 8-bit frame's brightness by the heat, from 256 x 160 points over the part shown.
        RenderTexture was = RenderTexture.active;
        RenderTexture.active = _hdrStats;
        GL.Clear(false, true, Color.clear);
        screen.SetTexture(MainTexId, picture);
        screen.SetTexture(ScreenHdrId, _thermalHdr);
        screen.SetPass(HdrScatterPass);
        Graphics.DrawProceduralNow(MeshTopology.Points, HdrSamples);
        RenderTexture.active = was;
        // The curve, held over frames (the screen's own ease: _ScreenEase, set before this).
        int then = _hdrCurveNow;
        _hdrCurveNow = 1 - _hdrCurveNow;
        screen.SetTexture(ScreenStatsId, _hdrStats);
        screen.SetTexture(ScreenCurveWasId, _hdrCurves[then]);
        Graphics.Blit(null, _hdrCurves[_hdrCurveNow], screen, HdrCurvePass);
        screen.SetTexture(ScreenCurveId, _hdrCurves[_hdrCurveNow]);
        Graphics.Blit(_thermalHdr, _hdrEquiv, screen, HdrMapPass);
        if (!_hdrNoted)
        {
            _hdrNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: from the T-7's 16-bit picture before the tone mapping ({_thermalHdr.width}x{_thermalHdr.height} {_thermalHdr.format}), through the curve the 8-bit frame ({picture.width}x{picture.height}) is measured to follow.");
        }
        return _hdrEquiv;
    }

    private static void ReleaseHdr(bool all)
    {
        foreach (RenderTexture? t in all ? new[] { _thermalHdr, _hdrStats, _hdrEquiv, _hdrCurves[0], _hdrCurves[1] } : new[] { _thermalHdr })
        {
            if (t == null)
                continue;
            t.Release();
            Object.Destroy(t);
        }
        _thermalHdr = null;
        if (all)
            _hdrStats = _hdrEquiv = _hdrCurves[0] = _hdrCurves[1] = null;
        _hdrFrame = -10;
    }
}
