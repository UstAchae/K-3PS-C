using System;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The T-7 under DLSS (2.0.77, the user's word, 2026-12-22: "我要开 DLSS 的时候不能有任何问题"): rings of flat steps with dark
// winding lines in the sky, and the grass flickering, with DLSS on; neither with it off. Offline tests did not make
// them, so this build takes the game's own frames: once per launch, after the T-7 has been the main picture for ten
// seconds, twelve frames in a row at three places of the game's chain, as they are (16-bit floats, no conversion):
//  a: what goes into the upscaler (the T-7's picture at the render size),
//  b: what comes out of it (before anything of ours or the game's after it),
//  c: after the game's last thermal pass (its noise),
// and the game's motion, a middle piece of each, with each frame's camera and the upscaler's numbers.
internal static partial class NightVisionEyepieces
{
    private const float CaptureAfter = 10f;
    private const int CaptureFrames = 12;
    private const float CapturePart = 0.5f;   // the middle half of the width and height
    private static float _captureSince = -1f;
    private static int _captureLeft = -1, _captureDone, _captureSent;   // -1: not begun
    private static string? _captureDir;
    // (2.0.78: taken standing still, the user's finding of 2026-12-22: walking it is fine, standing it is not. Still:
    // under 3 mm and 0.05 degrees a frame, for half a second.)
    private static Vector3 _capturePos;
    private static Quaternion _captureRot;
    private static float _captureStill = -1f;
    private static readonly StringBuilder _captureMeta = new();
    private const int CaptureRuns = 5;
    // (2.0.91: off. The T-7 was accepted at 2.0.88; each run wrote some 300 MB of raw frames from the game's own thread,
    //  up to five a launch, and the game stuttered while it did, the user's "感觉现在有点卡", 2026-12-22.)
    private static readonly bool CaptureWanted = false;
    private static int _captureRuns;
    private static float _captureEnded;
    private static int _captureScreenIndex = -1;   // the frame whose 8-bit picture the screen is to keep ("s"), after its "c"
    private static readonly AccessTools.FieldRef<SSAAPropagator, RenderTexture[]>? HdrTargets =
        AccessTools.FieldRefAccess<SSAAPropagator, RenderTexture[]>("_resampledColorTargetHDR");
    private static readonly AccessTools.FieldRef<SSAAPropagator, int>? HdrNow =
        AccessTools.FieldRefAccess<SSAAPropagator, int>("_currentDestinationHDR");

    private static void InstallCapture(Harmony harmony)
    {
        if (!CaptureWanted)
            return;
        MethodInfo? upscale = AccessTools.Method(typeof(SSAAImpl), nameof(SSAAImpl.RenderImage), new[] { typeof(RenderTexture), typeof(RenderTexture), typeof(bool), typeof(CommandBuffer) });
        MethodInfo? fill = AccessTools.Method(typeof(SSAAPropagator), nameof(SSAAPropagator.FillCommandBuffer));
        if (upscale != null)
            harmony.Patch(upscale, prefix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(CaptureBefore), BindingFlags.NonPublic | BindingFlags.Static)),
                postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(CaptureAfterUpscale), BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.First + 1 });
        if (fill != null)
            harmony.Patch(fill, postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(CaptureAfterNoise), BindingFlags.NonPublic | BindingFlags.Static)));
        NewCameraPlugin.Log?.LogInfo($"T-7 capture: ready (upscaler {upscale != null}, last thermal pass {fill != null}, its targets {HdrTargets != null}); once per launch, {CaptureAfter:F0} s after the T-7 is on and half a second standing still, {CaptureFrames} frames.");
    }

    // Each frame, from where the T-7's state is known.
    private static void CaptureTick(bool thermalOnMain)
    {
        if (!CaptureWanted)
            return;
        // (2.0.85: again a minute after one is done, up to five a launch: one at the first chance caught a plain picture,
        //  the T-7 just on, and the night's bands were never kept)
        if (_captureLeft == 0 && _captureRuns < CaptureRuns && _captureDone == _captureSent && Time.realtimeSinceStartup - _captureEnded > 60f)
        {
            _captureLeft = -1;
            _captureSince = Time.realtimeSinceStartup - CaptureAfter;
            _captureStill = -1f;
        }
        if (_captureLeft == 0 || _captureLeft > 0)
        {
            if (_captureLeft > 0 && !thermalOnMain)
            {
                _captureLeft = 0;
                NewCameraPlugin.Log?.LogInfo("T-7 capture: stopped, the T-7 went off.");
            }
            return;
        }
        if (!thermalOnMain)
        {
            _captureSince = -1f;
            return;
        }
        if (_captureSince < 0f)
            _captureSince = Time.realtimeSinceStartup;
        if (Time.realtimeSinceStartup - _captureSince < CaptureAfter || _edgeCamera == null)
            return;
        Transform t = _edgeCamera.transform;
        bool still = (t.position - _capturePos).sqrMagnitude < 0.003f * 0.003f && Quaternion.Angle(t.rotation, _captureRot) < 0.05f;
        _capturePos = t.position;
        _captureRot = t.rotation;
        if (!still)
        {
            _captureStill = -1f;
            return;
        }
        if (_captureStill < 0f)
            _captureStill = Time.realtimeSinceStartup;
        if (Time.realtimeSinceStartup - _captureStill < 0.5f)
            return;
        _captureDir = Path.Combine(BepInEx.Paths.BepInExRootPath, "K3PSC-T7-capture", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(_captureDir);
        _captureLeft = CaptureFrames;
        _captureRuns++;
        _captureMeta.Clear();
        NewCameraPlugin.Log?.LogInfo("T-7 capture: begun standing still, " + CaptureFrames + " frames.");
    }

    private static bool Capturing(Component instance) =>
        _captureLeft > 0 && _edgeCamera != null && instance.gameObject == _edgeCamera.gameObject && _captureDir != null;

    private static void CaptureBefore(SSAAImpl __instance, RenderTexture source, RenderTexture destination, CommandBuffer externalCommandBuffer)
    {
        if (!Capturing(__instance) || externalCommandBuffer == null || source == null || destination == null)
            return;
        Camera c = _edgeCamera!;
        Vector3 p = c.transform.position;
        Quaternion q = c.transform.rotation;
        _captureMeta.AppendLine($"frame {Time.frameCount} index {CaptureFrames - _captureLeft} src {source.width}x{source.height} {source.format} dst {destination.width}x{destination.height} {destination.format} dlss {__instance.IsUsingDLSS()} sharp {__instance.DLSSSharpness} mvscale {__instance.DLSSMVScale} jitter {UnityEngine.Rendering.PostProcessing.TemporalAntialiasing.jitterPixelSpace.x:F4},{UnityEngine.Rendering.PostProcessing.TemporalAntialiasing.jitterPixelSpace.y:F4} pos {p.x:F4},{p.y:F4},{p.z:F4} rot {q.x:F6},{q.y:F6},{q.z:F6},{q.w:F6} fov {c.fieldOfView:F3} dt {Time.deltaTime:F4}");
        CaptureCopy(externalCommandBuffer, source, "a");
        if (_motionKept != null)
            CaptureCopy(externalCommandBuffer, _motionKept, "m");
    }

    private static void CaptureAfterUpscale(SSAAImpl __instance, RenderTexture destination, CommandBuffer externalCommandBuffer)
    {
        if (!Capturing(__instance) || externalCommandBuffer == null || destination == null)
            return;
        CaptureCopy(externalCommandBuffer, destination, "b");
        externalCommandBuffer.SetRenderTarget(destination);
    }

    private static void CaptureAfterNoise(SSAAPropagator __instance, CommandBuffer externalCommandBuffer)
    {
        if (!Capturing(__instance) || externalCommandBuffer == null || HdrTargets == null || HdrNow == null)
            return;
        RenderTexture[] t = HdrTargets(__instance);
        int now = HdrNow(__instance);
        if (t != null && now >= 0 && now < t.Length && t[now] != null)
            CaptureCopy(externalCommandBuffer, t[now], "c");
        _captureScreenIndex = CaptureFrames - _captureLeft;
        _captureLeft--;
        if (_captureLeft == 0)
        {
            File.WriteAllText(Path.Combine(_captureDir!, "frames.txt"), _captureMeta.ToString());
            _captureEnded = Time.realtimeSinceStartup;
        }
    }

    // The 8-bit picture the T-7 screen reads, the same frame as "c" (2.0.84: to see the game's own tone mapping against
    // the 16-bit picture, pixel by pixel, before the screen is made to read the 16-bit one).
    private static void CaptureScreen(Texture picture)
    {
        if (_captureScreenIndex < 0 || _captureDir == null || picture == null)
            return;
        int index = _captureScreenIndex;
        _captureScreenIndex = -1;
        int w = Mathf.RoundToInt(picture.width * CapturePart), h = Mathf.RoundToInt(picture.height * CapturePart);
        int x = (picture.width - w) / 2, y = (picture.height - h) / 2;
        if (picture is not RenderTexture rt)
            return;
        RenderTextureFormat format = rt.format;
        // (its own description, sRGB or not, so that the copy is between like formats)
        RenderTextureDescriptor d = rt.descriptor;
        d.width = w;
        d.height = h;
        d.depthBufferBits = 0;
        d.msaaSamples = 1;
        d.useMipMap = false;
        d.autoGenerateMips = false;
        var to = new RenderTexture(d) { name = "Justachae T-7 capture", hideFlags = HideFlags.DontSave };
        to.Create();
        Graphics.CopyTexture(picture, 0, 0, x, y, w, h, to, 0, 0, 0, 0);
        string file = Path.Combine(_captureDir, $"s_{index:D2}_{w}x{h}_{format}.raw");
        _captureSent++;
        AsyncGPUReadback.Request(to, 0, r =>
        {
            try
            {
                if (!r.hasError)
                    File.WriteAllBytes(file, r.GetData<byte>().ToArray());
            }
            catch (Exception e)
            {
                NewCameraPlugin.Log?.LogWarning("T-7 capture: " + e.Message);
            }
            to.Release();
            UnityEngine.Object.Destroy(to);
            _captureDone++;
            if (_captureDone == _captureSent && _captureLeft == 0)
                NewCameraPlugin.Log?.LogInfo($"T-7 capture: done, {_captureDone} pieces written (folder K3PSC-T7-capture under BepInEx).");
        });
    }

    // The middle piece copied as it is (same format), read back in the command buffer's order, written raw.
    private static void CaptureCopy(CommandBuffer cb, RenderTexture from, string stage)
    {
        int w = Mathf.RoundToInt(from.width * CapturePart), h = Mathf.RoundToInt(from.height * CapturePart);
        int x = (from.width - w) / 2, y = (from.height - h) / 2;
        var to = new RenderTexture(w, h, 0, from.format, RenderTextureReadWrite.Linear) { name = "Justachae T-7 capture", hideFlags = HideFlags.DontSave };
        to.Create();
        cb.CopyTexture(from, 0, 0, x, y, w, h, to, 0, 0, 0, 0);
        string file = Path.Combine(_captureDir!, $"{stage}_{CaptureFrames - _captureLeft:D2}_{w}x{h}_{from.format}.raw");
        _captureSent++;
        cb.RequestAsyncReadback(to, r =>
        {
            try
            {
                if (!r.hasError)
                    File.WriteAllBytes(file, r.GetData<byte>().ToArray());
                else
                    NewCameraPlugin.Log?.LogWarning("T-7 capture: a readback failed, " + Path.GetFileName(file));
            }
            catch (Exception e)
            {
                NewCameraPlugin.Log?.LogWarning("T-7 capture: " + e.Message);
            }
            to.Release();
            UnityEngine.Object.Destroy(to);
            _captureDone++;
            if (_captureDone == _captureSent && _captureLeft == 0)
                NewCameraPlugin.Log?.LogInfo($"T-7 capture: done, {_captureDone} pieces written (folder K3PSC-T7-capture under BepInEx).");
        });
    }
}
