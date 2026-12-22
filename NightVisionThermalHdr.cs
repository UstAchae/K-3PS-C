using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// Bands on the snow, a 255th apart and moving (the user's, 2026-12-22: "地上的阴影分层也有些夸张，而且还会闪",
// "这些分层应该就是过渡不够细腻导致的"). The screen measured and showed the frame at the eyepieces' stage: the log has it
// 2560x1600 ARGB32, after the game's tone mapping, so 8 bits; the screen widens its contrast up to 3 times and the
// sRGB steps of the snow (1/255 each) came out as plateaus 3 levels apart (the user's screenshot: 84.7, 87.7, 90.7 down
// the snow, ~90 px each). The T-7's own picture before the tone mapping is 16-bit (the game's thermal target, after its
// noise pass); kept each frame and shown in the 8-bit one's terms (its mean and spread matched, NvgThermalScreen pass
// 12), the screen looks as it did, with a 1/8000 of the range for a step.
internal static partial class NightVisionEyepieces
{
    private const int HdrEquivPass = 12, HdrMeasurePass = 13;
    private static RenderTexture? _thermalHdr, _frameMeasure, _hdrMeasure, _hdrEquiv;
    private static readonly RenderTexture?[] _frameLevels = new RenderTexture?[2], _hdrLevels = new RenderTexture?[2];
    private static int _hdrLevelNow;
    private static int _hdrFrame = -10;
    private static int _hdrFlip = -1;   // -1 not yet known
    private static bool _hdrAsking, _hdrNoted;
    private static readonly int ScreenFrameMeasureId = Shader.PropertyToID("_ScreenFrameMeasure"), ScreenHdrMeasureId = Shader.PropertyToID("_ScreenHdrMeasure"),
        ScreenHdrFlipId = Shader.PropertyToID("_ScreenHdrFlip");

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

    // The picture the screen works from: the 16-bit one in the 8-bit one's terms, when this frame's is kept.
    private static Texture HdrScreenPicture(Material screen, Texture picture)
    {
        if (_hdrFrame != Time.frameCount || _thermalHdr == null || _thermalHdr.width != picture.width || _thermalHdr.height != picture.height)
            return picture;
        if (_frameMeasure == null)
        {
            _frameMeasure = ScreenTexture(64, true);
            _hdrMeasure = ScreenTexture(64, true);
            for (int k = 0; k < 2; k++)
            {
                _frameLevels[k] = ScreenTexture(1, false);
                _hdrLevels[k] = ScreenTexture(1, false);
            }
        }
        Graphics.Blit(picture, _frameMeasure, screen, 0);
        _frameMeasure.GenerateMips();
        Graphics.Blit(_thermalHdr, _hdrMeasure, screen, HdrMeasurePass);
        _hdrMeasure!.GenerateMips();
        if (_hdrFlip < 0)
        {
            AskHdrFlip();
            return picture;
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
        // (Eased as the screen's own level is, pass 1 from last frame's; the screen sets its own after this.)
        int was = _hdrLevelNow;
        _hdrLevelNow = 1 - _hdrLevelNow;
        screen.SetTexture(ScreenLevelId, _frameLevels[was]);
        Graphics.Blit(_frameMeasure, _frameLevels[_hdrLevelNow], screen, 1);
        screen.SetTexture(ScreenLevelId, _hdrLevels[was]);
        Graphics.Blit(_hdrMeasure, _hdrLevels[_hdrLevelNow], screen, 1);
        screen.SetTexture(ScreenFrameMeasureId, _frameLevels[_hdrLevelNow]);
        screen.SetTexture(ScreenHdrMeasureId, _hdrLevels[_hdrLevelNow]);
        screen.SetFloat(ScreenHdrFlipId, _hdrFlip);
        Graphics.Blit(_thermalHdr, _hdrEquiv, screen, HdrEquivPass);
        if (!_hdrNoted)
        {
            _hdrNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: from the T-7's 16-bit picture before the tone mapping ({_thermalHdr.width}x{_thermalHdr.height} {_thermalHdr.format}), in the 8-bit frame's terms ({picture.width}x{picture.height}){(_hdrFlip == 1 ? ", upside down to it" : "")}.");
        }
        return _hdrEquiv;
    }

    // Once: whether the two are the same way up, from their 8x8 brightness (the better match of the two ways).
    private static void AskHdrFlip()
    {
        if (_hdrAsking)
            return;
        _hdrAsking = true;
        RenderTexture f = _frameMeasure!, h = _hdrMeasure!;
        AsyncGPUReadback.Request(f, 3, TextureFormat.RGBAFloat, rf =>
        {
            if (rf.hasError)
            {
                _hdrAsking = false;
                return;
            }
            Vector4[] a = rf.GetData<Vector4>().ToArray();
            AsyncGPUReadback.Request(h, 3, TextureFormat.RGBAFloat, rh =>
            {
                _hdrAsking = false;
                if (rh.hasError)
                    return;
                Vector4[] b = rh.GetData<Vector4>().ToArray();
                float same = Correlation(a, b, false), flipped = Correlation(a, b, true);
                if (Mathf.Max(same, flipped) < 0.5f)
                    return;   // (a picture with too little in it to tell: asked again)
                _hdrFlip = flipped > same ? 1 : 0;
                NewCameraPlugin.Log?.LogInfo($"NVG thermal screen: the 16-bit picture against the 8-bit frame, correlation {same:F2} as it is, {flipped:F2} upside down.");
            });
        });
    }

    private static float Correlation(Vector4[] a, Vector4[] b, bool flip)
    {
        int n = 8;
        double ma = 0, mb = 0;
        for (int i = 0; i < 64; i++)
        {
            ma += a[i].x;
            mb += b[flip ? (n - 1 - i / n) * n + i % n : i].x;
        }
        ma /= 64; mb /= 64;
        double sab = 0, saa = 0, sbb = 0;
        for (int i = 0; i < 64; i++)
        {
            double x = a[i].x - ma, y = b[flip ? (n - 1 - i / n) * n + i % n : i].x - mb;
            sab += x * y; saa += x * x; sbb += y * y;
        }
        return saa <= 1e-12 || sbb <= 1e-12 ? 0f : (float)(sab / System.Math.Sqrt(saa * sbb));
    }

    private static void ReleaseHdr(bool all)
    {
        foreach (RenderTexture? t in all ? new[] { _thermalHdr, _frameMeasure, _hdrMeasure, _hdrEquiv, _frameLevels[0], _frameLevels[1], _hdrLevels[0], _hdrLevels[1] } : new[] { _thermalHdr })
        {
            if (t == null)
                continue;
            t.Release();
            Object.Destroy(t);
        }
        _thermalHdr = null;
        if (all)
            _frameMeasure = _hdrMeasure = _hdrEquiv = _frameLevels[0] = _frameLevels[1] = _hdrLevels[0] = _hdrLevels[1] = null;
        _hdrFrame = -10;
    }
}
