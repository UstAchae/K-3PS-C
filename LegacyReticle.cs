using EFT.CameraControl;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The mark of the old scopes whose drum moves it (PU, PSO-1): a picture on the lens (_MarkTex), moved by drawing it shifted
// into a texture of our own. The game draws the mark with what it finds on the lens's renderer first, then its material
// (CrosshairEffectHelper.CopyTexture), so the texture is put on the renderer only. And only as the mark is drawn: laying the
// sight's picture (ScopeOverlayRenderer.RecordLens) the game sets a block of its own on the lens every frame, with no mark in
// it, so one put there earlier was gone by then, and the mark never moved (up to 3.0.0-dev.8).
internal static class LegacyReticle
{
    private static readonly int MarkId = Shader.PropertyToID("_MarkTex");
    private static Renderer? _lens;
    private static Texture? _source;
    private static RenderTexture? _shifted;
    private static MaterialPropertyBlock? _block;
    private static CommandBuffer? _draw;
    private static float _drawn = float.NaN;
    private static OpticSight? _sight;
    private static bool _said;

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
            _sight = sight;
            _source = source;
            _shifted = new RenderTexture(source.width, source.height, 0, RenderTextureFormat.ARGB32)
                { name = "Reticle moved", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        }
        // The lens's shader (CW FX/OpticSight) lays the mark and the sight's picture by the same coordinates, so a part of the
        // picture's height is the same part of the mark's (checked on the user's video: ten of the PSO-1's mils are 48 px of a
        // mark 450 px high, as its camera's 5.75 degrees say). Up to 3.0.0-dev.7, as in 2.x, it was scaled by _Scales too, a
        // fifth of the way. PageDown, a negative setting, moves the mark down, as it moves the scene up in the others.
        float uv = -0.5f * shift;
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
    }

    internal static bool DrawPrefix(CrosshairEffect __instance, RenderStackStructure.Core.ImageEffectContext __0, ref RenderStackStructure.Core.RenderResult __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.LensMark] = true;
        if (_shifted != null && _lens != null)
            Put(_shifted);
        // (Left to the bare eye's view while that eye aims beside a goggle.)
        return NightVisionEyepieces.MarkPrefix(__instance, __0, ref __result);
    }

    // What the mark was really drawn with, said once for each sight.
    internal static void DrawPostfix(CrosshairEffect __instance)
    {
        if (_said || _shifted == null || _lens == null || !Il2.Same(__instance._opticSight as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase, _sight))
            return;
        _said = true;
        Plugin.Log?.LogInfo($"The mark on {_lens.name} is drawn with the moved picture: {Il2.Same(__instance._propertyBlock?.GetTexture(MarkId), _shifted)}.");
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
        _sight = null;
        _source = null;
        _shifted = null;
        _said = false;
        _drawn = float.NaN;
    }
}
