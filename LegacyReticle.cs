using EFT.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The mark of the old scopes whose drum moves it (PU, PSO-1): a picture on the lens (_MarkTex), moved by drawing it shifted
// into a texture of our own. The game draws the mark with what it finds on the lens's renderer first, then its material
// (CrosshairEffectHelper.CopyTexture), so the texture is put on the renderer only.
internal static class LegacyReticle
{
    private static readonly int MarkId = Shader.PropertyToID("_MarkTex"), ScalesId = Shader.PropertyToID("_Scales");
    private static Renderer? _lens;
    private static Texture? _source;
    private static RenderTexture? _shifted;
    private static MaterialPropertyBlock? _block;
    private static CommandBuffer? _draw;
    private static float _drawn = float.NaN, _ratio = 1f;

    internal static string State => _shifted != null ? $"moved by {_drawn:0.0000} of itself" : "left where it is";

    // shift: in the picture's half heights, as added to the projection.
    internal static void Apply(OpticSight? sight, float shift)
    {
        Renderer? lens = sight != null ? sight.LensRenderer : null;
        if (lens == null)
        {
            Release();
            return;
        }
        if (_lens == null || !Il2.Same(_lens, lens))
        {
            if (shift == 0f)
                return;
            Release();
            Material? material = lens.sharedMaterial;
            Texture? source = material != null && material.HasProperty(MarkId) ? material.GetTexture(MarkId) : null;
            if (source == null)
            {
                Il2.Once($"Elevation: no mark on the lens of {sight!.name}.");
                return;
            }
            _lens = lens;
            _source = source;
            Vector4 scales = material!.GetVector(ScalesId);
            _ratio = Mathf.Abs(scales.x) > 0.000001f ? Mathf.Abs(scales.y / scales.x) : 1f;
            _shifted = new RenderTexture(source.width, source.height, 0, RenderTextureFormat.ARGB32)
                { name = "Reticle moved", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        }
        // The mark's place on the lens is 10 uv - 4.5, on a quad Scales.x / Scales.y of the lens's (as in 4.1.6, whose sign this is:
        // PageDown, a negative setting, moves the mark up).
        float uv = -0.5f * shift * 10f * _ratio;
        if (float.IsNaN(_drawn) || Mathf.Abs(uv - _drawn) > 0.0000001f)
        {
            // (Graphics.Blit with an offset is not in the game's build of Unity; what the command buffer's own Blits call is.)
            _draw ??= new CommandBuffer { name = "Reticle moved" };
            _draw.Clear();
            RenderTargetIdentifier to = new RenderTargetIdentifier(_shifted);
            _draw.Blit_Texture(_source, ref to, null, -1, Vector2.one, new Vector2(0f, uv), -1, 0);
            Graphics.ExecuteCommandBuffer(_draw);
            _drawn = uv;
        }
        Put(_shifted!);
    }

    // What the game set on the lens is kept.
    private static void Put(Texture mark)
    {
        _block ??= new MaterialPropertyBlock();
        _lens!.GetPropertyBlock(_block);
        _block.SetTexture(MarkId, mark);
        _lens.SetPropertyBlock(_block);
    }

    internal static void Release()
    {
        if (_lens != null && _source != null)
            Put(_source);
        if (_shifted != null)
        {
            _shifted.Release();
            Object.Destroy(_shifted);
        }
        _lens = null;
        _source = null;
        _shifted = null;
        _drawn = float.NaN;
    }
}
