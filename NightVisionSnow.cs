using System.Reflection;
using EFT.CameraControl;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The falling snow in the T-7's picture, drawn after the upscaler.
//
// The game draws its snowflakes with the scene, before the main camera's thermal turns the frame to heat and DLSS
// makes it larger. The flakes leave no depth and no motion of their own, so DLSS laid each frame's flakes over the last
// ones carried along with the ground: streaks behind every flake (the user, 2026-12-22, "T-7 里面看飘落的雪也有拖影";
// "雪要能看见，而且不能拖影"). Kept from the main camera's scene, they are drawn by the game's own renderers and
// materials after the upscaler at the picture's size, from this frame alone, and coloured by the game's own heat, the
// same pass and the same albedo behind them as before: in an offline test of the game's thermal shader every pixel the
// same as with the flakes in the scene (largest difference 0.000), hidden behind walls as before.
//
// Only while the T-7 is down with its picture through the main camera and the frame goes through the upscaler (its
// RenderImage); otherwise the game's snow is left as it is.
internal static partial class NightVisionEyepieces
{
    private static Shader? _snowShader;
    private static Material? _snowMaterial;
    private static Mesh? _snowTriangle;
    private static SnowFlakes? _snow;
    private static bool _snowWanted;
    private static Camera? _snowCamera;
    private static Material? _snowHeat;
    private static readonly MeshRenderer?[] _snowDrawn = new MeshRenderer?[4];
    private static int _snowDrawnCount;
    private static int _snowDrawnFrame = -10;
    private static readonly MeshRenderer?[] _snowHidden = new MeshRenderer?[4];
    private static int _snowHiddenCount;
    private static bool _snowNoted;

    private static readonly AccessTools.FieldRef<SnowFlakes, MeshRenderer[]> SnowFlakesRef = AccessTools.FieldRefAccess<SnowFlakes, MeshRenderer[]>("_flakes");
    private static readonly AccessTools.FieldRef<SnowFlakes, MeshRenderer[]> SnowStormRef = AccessTools.FieldRefAccess<SnowFlakes, MeshRenderer[]>("_flakesInStorm");
    private static readonly AccessTools.FieldRef<ThermalVision, Material> ThermalMaterialRef = AccessTools.FieldRefAccess<ThermalVision, Material>("_material");

    private static readonly int SnowDepthId = Shader.PropertyToID("_JustachaeSnowDepth");
    private static readonly int SnowBlackId = Shader.PropertyToID("_JustachaeSnowBlack");
    private static readonly int SnowWhiteId = Shader.PropertyToID("_JustachaeSnowWhite");
    private static readonly int SnowAloneId = Shader.PropertyToID("_JustachaeSnowAlone");
    private static readonly int SnowHeatId = Shader.PropertyToID("_JustachaeSnowHeat");

    private static void InstallSnowAfter(Harmony harmony)
    {
        MethodInfo? start = AccessTools.Method(typeof(SnowFlakes), nameof(SnowFlakes.Start));
        if (start != null)
            harmony.Patch(start, postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(SnowStartPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
        MethodInfo? upscale = AccessTools.Method(typeof(SSAAImpl), nameof(SSAAImpl.RenderImage), new[] { typeof(RenderTexture), typeof(RenderTexture), typeof(bool), typeof(CommandBuffer) });
        if (upscale != null)
            harmony.Patch(upscale, postfix: new HarmonyMethod(typeof(NightVisionEyepieces).GetMethod(nameof(SnowAfterPostfix), BindingFlags.NonPublic | BindingFlags.Static)));
        Camera.onPreCull += SnowPreCull;
        Camera.onPostRender += SnowPostRender;
    }

    // The level's snow, as the game makes it (once per level).
    private static void SnowStartPostfix(SnowFlakes __instance) => _snow = __instance;

    // Each frame, before the main camera renders: whether its snow is to be drawn after the upscaler.
    private static void SnowAfterUpscaler(CameraManager? cameras, bool thermalOnMain)
    {
        _snowWanted = false;
        if (!thermalOnMain || _snow == null || cameras?.Camera == null || cameras.ThermalVision == null)
            return;
        Material? heat = ThermalMaterialRef(cameras.ThermalVision);
        if (heat == null || !SnowMaterial())
            return;
        _snowCamera = cameras.Camera;
        _snowHeat = heat;
        _snowWanted = true;
    }

    private static bool SnowMaterial()
    {
        if (_snowMaterial != null)
            return true;
        if (_snowShader == null)
            return false;
        _snowMaterial = new Material(_snowShader) { name = "Justachae snow after the upscaler", hideFlags = HideFlags.DontSave };
        _snowTriangle = new Mesh
        {
            name = "Justachae whole-target triangle",
            vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) },
            triangles = new[] { 0, 1, 2 },
            bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f),
            hideFlags = HideFlags.DontSave,
        };
        return true;
    }

    // The upscaler's commands for the main camera just made (PostProcessLayer.OnPreCull, the camera already placed for
    // this frame): the flakes drawn after it, at the picture's size.
    private static void SnowAfterPostfix(SSAAImpl __instance, RenderTexture destination, CommandBuffer externalCommandBuffer)
    {
        if (!_snowWanted || externalCommandBuffer == null || destination == null || _snow == null || _snowMaterial == null || _snowTriangle == null || _snowHeat == null)
            return;
        Camera? main = _snowCamera;
        if (main == null || __instance.gameObject != main.gameObject)
            return;
        _snowDrawnCount = 0;
        TakeFlakes(SnowFlakesRef(_snow));
        TakeFlakes(SnowStormRef(_snow));
        if (_snowDrawnCount == 0)
            return;
        _snowDrawnFrame = Time.frameCount;

        CommandBuffer cb = externalCommandBuffer;
        int w = destination.width, h = destination.height;
        cb.GetTemporaryRT(SnowDepthId, w, h, 24, FilterMode.Point, RenderTextureFormat.Depth);
        cb.GetTemporaryRT(SnowBlackId, w, h, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
        cb.GetTemporaryRT(SnowWhiteId, w, h, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
        cb.GetTemporaryRT(SnowAloneId, w, h, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
        cb.GetTemporaryRT(SnowHeatId, w, h, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
        cb.SetRenderTarget(SnowBlackId, SnowDepthId);
        cb.ClearRenderTarget(true, true, Color.clear);
        cb.DrawMesh(_snowTriangle, Matrix4x4.identity, _snowMaterial, 0, 0);
        // (Drawn twice, over black and over white: how much each pixel is covered, and by what colour.)
        cb.SetViewProjectionMatrices(main.worldToCameraMatrix, main.nonJitteredProjectionMatrix);
        DrawFlakes(cb);
        cb.SetRenderTarget(SnowWhiteId, SnowDepthId);
        cb.ClearRenderTarget(false, true, Color.white);
        DrawFlakes(cb);
        cb.SetViewProjectionMatrices(main.worldToCameraMatrix, main.projectionMatrix);
        cb.Blit(SnowBlackId, SnowAloneId, _snowMaterial, 1);
        cb.Blit(SnowAloneId, SnowHeatId, _snowHeat, 0);
        cb.Blit(SnowHeatId, destination, _snowMaterial, 2);
        cb.ReleaseTemporaryRT(SnowDepthId);
        cb.ReleaseTemporaryRT(SnowBlackId);
        cb.ReleaseTemporaryRT(SnowWhiteId);
        cb.ReleaseTemporaryRT(SnowAloneId);
        cb.ReleaseTemporaryRT(SnowHeatId);
        cb.SetRenderTarget(destination);
        if (!_snowNoted)
        {
            _snowNoted = true;
            NewCameraPlugin.Log?.LogInfo($"T-7 snow: {_snowDrawnCount} snowflake renderers drawn after the upscaler at {w}x{h}, kept out of the scene before it.");
        }
    }

    private static void TakeFlakes(MeshRenderer[]? renderers)
    {
        if (renderers == null)
            return;
        foreach (MeshRenderer renderer in renderers)
        {
            if (_snowDrawnCount < _snowDrawn.Length && renderer != null && renderer.enabled && renderer.sharedMaterial != null)
                _snowDrawn[_snowDrawnCount++] = renderer;
        }
    }

    private static void DrawFlakes(CommandBuffer cb)
    {
        for (int i = 0; i < _snowDrawnCount; i++)
        {
            MeshRenderer? renderer = _snowDrawn[i];
            if (renderer != null)
                cb.DrawRenderer(renderer, renderer.sharedMaterial);
        }
    }

    // The flakes kept out of the main camera's scene, only in a frame where they are drawn after its upscaler; given
    // back when it is done, for any other camera (a sight's).
    private static void SnowPreCull(Camera camera)
    {
        if (_snowDrawnFrame != Time.frameCount || camera != _snowCamera)
            return;
        for (int i = 0; i < _snowDrawnCount; i++)
        {
            MeshRenderer? renderer = _snowDrawn[i];
            if (renderer == null || _snowHiddenCount >= _snowHidden.Length)
                continue;
            renderer.forceRenderingOff = true;
            _snowHidden[_snowHiddenCount++] = renderer;
        }
    }

    private static void SnowPostRender(Camera camera)
    {
        if (_snowHiddenCount == 0 || camera != _snowCamera)
            return;
        GiveSnowBack();
    }

    private static void GiveSnowBack()
    {
        for (int i = 0; i < _snowHiddenCount; i++)
        {
            MeshRenderer? renderer = _snowHidden[i];
            if (renderer != null)
                renderer.forceRenderingOff = false;
            _snowHidden[i] = null;
        }
        _snowHiddenCount = 0;
    }

    private static void ReleaseSnowAfter()
    {
        _snowWanted = false;
        _snowDrawnFrame = -10;
        GiveSnowBack();
    }
}
