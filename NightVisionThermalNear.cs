using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The T-7's lens is out of focus near (2.0.17, the user's, 2026-12-20: "加上，按较轻的程度做"), as any lens focused far away: a point
// d from it is spread over a disc as wide, seen from it, as its aperture over d. Its aperture is taken as 8.5 mm (its wide
// lens at f/1; a night-vision tube's objective has 22.5), so half a metre off a disc is a degree across, at five metres a
// tenth: under a pixel of its sensor. It is not the tubes' defocus (NightVisionDefocus.cs): that goes by the main camera's
// depth, which has no scene in it while the surroundings are dark (SkipMainScene); this by the thermal camera's own.
// On the goggles' picture before its display (NvgThermalScreen.shader, passes 3 to 6).
internal static partial class NightVisionEyepieces
{
    internal static bool ThermalNearBlurOn = true;    // F12 T-7 近处虚化 (its own switch, the user's, 2026-12-20)
    private const float ThermalAperture = 0.0085f;   // m
    private const float ThermalNearMost = 2f;        // degrees: what a disc's radius eases toward, nearer and nearer
    private const float ThermalNearTexels = 7f;      // that, in texels of the grid it is spread on (the shader's reach)

    private static Material? _thermalNearMaterial, _thermalNearDepth;
    private static RenderTexture? _thermalNear;      // our thermal camera's discs' radii, this frame
    private static Vector2 _thermalNearJitter;
    private static bool _thermalNearNoted;
    private static readonly int NearLensId = Shader.PropertyToID("_NearLens"), NearTanId = Shader.PropertyToID("_NearTan"),
        NearGridId = Shader.PropertyToID("_NearGrid"), NearJitterId = Shader.PropertyToID("_NearJitter"), NearRadiusId = Shader.PropertyToID("_NearRadius"),
        NearCutId = Shader.PropertyToID("_NearCut"), NearSpreadId = Shader.PropertyToID("_NearSpread");

    private static float ThermalPixelsPerRadian(Matrix4x4 projection, int height) => height * 0.5f * projection.m11;

    // For pass 3, on a camera at the main camera's place: how wide a disc is, in pixels of a picture that high.
    private static Material ThermalNearDepth(Camera main, int height)
    {
        Material depth = _thermalNearDepth ??= new Material(_thermalScreenShader!) { name = "Justachae thermal nearness", hideFlags = HideFlags.DontSave };
        Matrix4x4 projection = main.nonJitteredProjectionMatrix;
        Transform eye = main.transform;
        float ahead = Mathf.Clamp(Vector3.Dot(_body!.TransformPoint(_objectiveFront) - eye.position, eye.forward), 0f, MaxEyeDistance);
        float pixels = ThermalPixelsPerRadian(projection, height);
        depth.SetVector(NearLensId, new Vector4(0.5f * ThermalAperture * pixels, ThermalNearMost * Mathf.Deg2Rad * pixels, ahead, 0f));
        depth.SetVector(NearTanId, new Vector2(1f / projection.m00, 1f / projection.m11));
        return depth;
    }

    // In our thermal camera's buffer, while its depth is there.
    private static void DrawThermalNear(CommandBuffer buffer, Camera main, int width, int height)
    {
        if (!ThermalNearBlurOn || _thermalScreenShader == null || _body == null)
        {
            ReleaseThermalNear();
            return;
        }
        if (_thermalNear == null || _thermalNear.width != width || _thermalNear.height != height)
        {
            ReleaseThermalNear();
            _thermalNear = new RenderTexture(width, height, 0, RenderTextureFormat.RHalf)
            {
                name = "Justachae thermal nearness", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            _thermalNear.Create();
        }
        buffer.Blit(Texture2D.blackTexture, _thermalNear, ThermalNearDepth(main, height), 3);
    }

    // The picture as the lens gives it, into a temporary; null when it is left as it is.
    private static RenderTexture? ThermalNearBlur(Component camera, Texture picture)
    {
        if (!ThermalNearBlurOn || _body == null || !camera.TryGetComponent(out Camera view))
            return null;
        RenderTexture? radii = _thermalNear, made = null;
        Vector2 jitter = _thermalNearJitter;
        if (_thermalOnMain)
        {
            // (Through the main camera: its own depth, which has the scene then.)
            radii = made = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.RHalf);
            made.filterMode = FilterMode.Bilinear;
            made.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(Texture2D.blackTexture, made, ThermalNearDepth(view, picture.height), 3);
            jitter = -0.5f * _renderedJitter;
        }
        if (radii == null)
            return null;
        Material near = _thermalNearMaterial ??= new Material(_thermalScreenShader!) { name = "Justachae thermal near blur", hideFlags = HideFlags.DontSave };
        float texels = ThermalNearTexels / (ThermalNearMost * Mathf.Deg2Rad * ThermalPixelsPerRadian(view.nonJitteredProjectionMatrix, picture.height));
        int width = Mathf.Max(Mathf.RoundToInt(picture.width * texels), 1), height = Mathf.Max(Mathf.RoundToInt(picture.height * texels), 1);
        near.SetVector(NearGridId, new Vector4(1f / width, 1f / height, texels, 0f));
        near.SetVector(NearJitterId, jitter);
        near.SetTexture(NearRadiusId, radii);
        RenderTexture cut = Temporary(width, height), spread = Temporary(width, height);
        Graphics.Blit(picture, cut, near, 4);
        Graphics.Blit(cut, spread, near, 5);
        near.SetTexture(NearCutId, cut);
        near.SetTexture(NearSpreadId, spread);
        RenderTexture blurred = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.ARGBHalf);
        Graphics.Blit(picture, blurred, near, 6);
        near.SetTexture(NearRadiusId, Texture2D.blackTexture);
        near.SetTexture(NearCutId, Texture2D.blackTexture);
        near.SetTexture(NearSpreadId, Texture2D.blackTexture);
        RenderTexture.ReleaseTemporary(cut);
        RenderTexture.ReleaseTemporary(spread);
        if (made != null)
            RenderTexture.ReleaseTemporary(made);
        if (!_thermalNearNoted)
        {
            _thermalNearNoted = true;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal: what is near out of focus ({ThermalAperture * 1000f:F1} mm aperture; {picture.width}x{picture.height}, spread on {width}x{height}; by {(_thermalOnMain ? "the main camera's" : "our camera's")} depth).");
        }
        return blurred;
    }

    private static void ReleaseThermalNear()
    {
        if (_thermalNear == null)
            return;
        _thermalNear.Release();
        Object.Destroy(_thermalNear);
        _thermalNear = null;
    }
}
