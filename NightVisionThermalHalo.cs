using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

namespace EFTNewCamera;

// A dark halo about bright things in the T-7 with DLSS on (2.0.79; the user's video of 2026-12-22, "晕还在"). The
// capture of 2.0.78, standing still: what went into DLSS had the sky clean up to the tree; what came out had it darker
// by 0.14 of a 255th up to 40 px from it, 0.12 to 80, 0.05 to 160 (made visible by the screen's contrast). The
// upscaler's own doing. Without it (the picture scaled up alone, its jitter taken back) the trees flickered twice as
// much, so it stays: its picture keeps its fine detail, and the broad brightness (a gaussian of 12 pixels) is the
// scene's own, taken from what went into it. On the 12 captured frames: the halo 0.142 -> 0.001 past 10 px, the
// flicker per detail 0.336 -> 0.361. The jitter's sign read off those frames (the picture moved by +jitter: sampled at
// uv - jitter, so that it drifts smoothly with the head).
internal static partial class NightVisionEyepieces
{
    private const int HaloDown = 4;
    private const int HaloPass = 9, HaloBlurPass = 10, HaloAddPass = 11;
    private static readonly int HaloJitterId = Shader.PropertyToID("_HaloJitter"), HaloStepId = Shader.PropertyToID("_HaloStep"),
        HaloSceneId = Shader.PropertyToID("_HaloScene"), HaloMadeId = Shader.PropertyToID("_HaloMade"),
        HaloTempId = Shader.PropertyToID("_JustachaeHaloTemp");
    private static bool _haloNoted;

    private static void HaloPostfix(SSAAImpl __instance, RenderTexture source, RenderTexture destination, CommandBuffer externalCommandBuffer)
    {
        if (!_followWanted || externalCommandBuffer == null || source == null || destination == null || _edgeCamera == null
            || _thermalScreenMaterial == null || __instance.gameObject != _edgeCamera.gameObject || !__instance.IsUsingDLSS())
            return;
        CommandBuffer cb = externalCommandBuffer;
        int w = Mathf.Max(1, destination.width / HaloDown), h = Mathf.Max(1, destination.height / HaloDown);
        // (The jitter as the game keeps it, in pixels of what goes in; the scales the game gives DLSS are its own convention.)
        Vector2 j = TemporalAntialiasing.jitterPixelSpace;
        Vector4 pixel = new Vector4(0f, 0f, 1f / destination.width, 1f / destination.height);
        cb.GetTemporaryRT(HaloSceneId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cb.GetTemporaryRT(HaloMadeId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cb.GetTemporaryRT(HaloTempId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cb.SetGlobalVector(HaloJitterId, new Vector4(j.x / source.width, j.y / source.height, pixel.z, pixel.w));
        cb.Blit(source, HaloSceneId, _thermalScreenMaterial, HaloPass);
        cb.SetGlobalVector(HaloJitterId, pixel);
        cb.Blit(destination, HaloMadeId, _thermalScreenMaterial, HaloPass);
        foreach (int id in new[] { HaloSceneId, HaloMadeId })
        {
            cb.SetGlobalVector(HaloStepId, new Vector4(1f / w, 0f, 0f, 0f));
            cb.Blit(id, HaloTempId, _thermalScreenMaterial, HaloBlurPass);
            cb.SetGlobalVector(HaloStepId, new Vector4(0f, 1f / h, 0f, 0f));
            cb.Blit(HaloTempId, id, _thermalScreenMaterial, HaloBlurPass);
        }
        cb.Blit(BuiltinRenderTextureType.None, destination, _thermalScreenMaterial, HaloAddPass);
        cb.ReleaseTemporaryRT(HaloSceneId);
        cb.ReleaseTemporaryRT(HaloMadeId);
        cb.ReleaseTemporaryRT(HaloTempId);
        cb.SetRenderTarget(destination);
        if (!_haloNoted)
        {
            _haloNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: the T-7's broad brightness put back under DLSS (its halo about bright things): {w}x{h}, gaussian 3 of those, jitter scale {__instance.DLSSJitterXScale},{__instance.DLSSJitterYScale}, now {j.x:F3},{j.y:F3} px of {source.width}x{source.height}.");
        }
    }
}
