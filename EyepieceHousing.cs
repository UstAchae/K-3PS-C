using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The inside of the thermal goggles' cups about their screen, by a fixed light of its own (NvgHousing.shader). The camera draws
// the screen's part of the level alone, as heat, so its frame has neither the goggles nor any light on them, and all about
// the screen was black. Drawn from each eye and laid in by the composite as that eye's view of the device. The same whenever
// and wherever they are worn (the user's choice, 2026-12-20: "加个静态光也行，不管什么时候在什么位置光照表现都一样"); how it looks is set in
// F12 (the user's, 2026-12-24).
// (From NightVisionHousing.cs for the SPT 5.0.0 line.)
internal static partial class NightVisionEyepieces
{
    internal static float HousingBrightness = 1f, HousingContrast = 1f, HousingGlint = 1f;

    private const float HousingScale = 0.5f, HousingBlurTexels = 1.5f;
    // From above and behind; from everywhere; the glint; and what the housing's own colour is lifted by: as set on the 4.1.6
    // line against the game's own light on it.
    private const float HousingAbove = 0.35f, HousingAround = 0.5f, HousingShine = 0.004f, HousingLift = 0.012f;

    private readonly struct HousingLook
    {
        internal readonly Texture Colour, Bump;
        internal readonly Vector4 Tint, Tile;

        internal HousingLook(Texture colour, Texture bump, Vector4 tint, Vector4 tile)
        {
            Colour = colour;
            Bump = bump;
            Tint = tint;
            Tile = tile;
        }
    }

    private static Material? _housing;
    private static CommandBuffer? _housingBuffer;
    private static MaterialPropertyBlock? _housingBlock;
    private static readonly RenderTexture?[] _housings = new RenderTexture?[2];
    private static readonly Dictionary<IntPtr, HousingLook> _housingLooks = new();
    private static readonly int HousingTexId = Shader.PropertyToID("_HousingTex"), HousingBumpId = Shader.PropertyToID("_HousingBump"), HousingColorId = Shader.PropertyToID("_HousingColor"), HousingTileId = Shader.PropertyToID("_HousingTile");
    private static readonly int HousingUpId = Shader.PropertyToID("_HousingUp"), HousingBackId = Shader.PropertyToID("_HousingBack"), HousingLightId = Shader.PropertyToID("_HousingLight"), HousingBlurId = Shader.PropertyToID("_HousingBlur");
    private static readonly int HousingDrawnId = Shader.PropertyToID("_HousingDrawn"), HousingAcrossId = Shader.PropertyToID("_HousingAcross");
    private static readonly int ItsTexId = Shader.PropertyToID("_MainTex"), ItsBumpId = Shader.PropertyToID("_BumpMap"), ItsColorId = Shader.PropertyToID("_Color");

    // `turned`, `projection`: the view the eyepieces are laid out by, from the camera as the origin.
    private static void DrawHousing(Material composite, Quaternion seen, Vector3 leftShift, Vector3 rightShift, Matrix4x4 turned, Matrix4x4 projection)
    {
        if (_housing == null || !_device.Sealed || HousingBrightness <= 0f)
            return;
        CommandBuffer buffer = _housingBuffer ??= new CommandBuffer { name = "Justachae thermal goggles' housing" };
        MaterialPropertyBlock block = _housingBlock ??= new MaterialPropertyBlock();
        buffer.Clear();
        int across = Mathf.Max((int)(_outWidth * HousingScale), 8), down = Mathf.Max((int)(_outHeight * HousingScale), 8);
        Vector3 up = seen * Vector3.up, back = seen * Vector3.back;
        buffer.SetGlobalVector(HousingUpId, new Vector4(up.x, up.y, up.z, 0f));
        buffer.SetGlobalVector(HousingBackId, new Vector4(back.x, back.y, back.z, 0f));
        // (More contrast: less from everywhere, more from above. The whole about as bright.)
        float contrast = Mathf.Clamp(HousingContrast, 0f, 2f);
        buffer.SetGlobalVector(HousingLightId, new Vector4(HousingAbove * contrast, HousingAround * (1f - 0.35f * (contrast - 1f)), HousingShine * HousingGlint, HousingLift) );
        RenderTargetIdentifier drawnInto = new(HousingDrawnId), blurred = new(HousingAcrossId);
        int drawn = 0;
        for (int side = 0; side < 2; side++)
        {
            RenderTexture? housing = _housings[side];
            if (housing == null || housing.width != across || housing.height != down)
            {
                Drop(ref _housings[side]);
                housing = new RenderTexture(across, down, 0, RenderTextureFormat.ARGBHalf) { name = "Justachae thermal goggles' housing", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                housing.Create();
                _housings[side] = housing;
            }
            buffer.GetTemporaryRT(HousingDrawnId, across, down, 24, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Default, 4);
            buffer.SetRenderTarget(drawnInto);
            buffer.ClearRenderTarget(true, true, Color.clear);
            buffer.SetViewProjectionMatrices(turned, projection);
            Matrix4x4 fromEye = Matrix4x4.Translate(side == 0 ? -leftShift : -rightShift);
            foreach (Part part in _parts)
            {
                if (!part.Shown)
                    continue;
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                int count = Mathf.Min(part.Materials.Length, part.Subs);
                for (int s = 0; s < count; s++)
                {
                    if (part.Passes[s] < 0 || part.Materials[s] == null)
                        continue;
                    HousingLook look = LookOf(part.Materials[s]);
                    block.SetTexture(HousingTexId, look.Colour);
                    block.SetTexture(HousingBumpId, look.Bump);
                    block.SetVector(HousingColorId, look.Tint);
                    block.SetVector(HousingTileId, look.Tile);
                    buffer.DrawMesh(mesh, fromEye * part.FromCamera, _housing, s, 0, block);
                    drawn++;
                }
            }
            buffer.GetTemporaryRT(HousingAcrossId, across, down, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
            buffer.SetGlobalVector(HousingBlurId, new Vector4(HousingBlurTexels / across, 0f, 0f, 1f));
            buffer.Blit(drawnInto, blurred, _housing, 1);
            buffer.SetGlobalVector(HousingBlurId, new Vector4(0f, HousingBlurTexels / down, 0f, HousingBrightness));
            buffer.Blit(blurred, new RenderTargetIdentifier(housing), _housing, 1);
            buffer.ReleaseTemporaryRT(HousingDrawnId);
            buffer.ReleaseTemporaryRT(HousingAcrossId);
            composite.SetTexture(EyeIds[side], housing);
        }
        Graphics.ExecuteCommandBuffer(buffer);
        Il2.Once($"Eyepieces: the inside of the thermal goggles drawn about their screen by its own light, {drawn} pieces for both eyes, {across}x{down} an eye.");
    }

    // A material's own colours, asked for once.
    private static HousingLook LookOf(Material its)
    {
        if (_housingLooks.TryGetValue(its.Pointer, out HousingLook known) && known.Colour != null && known.Bump != null)
            return known;
        Texture? colour = its.HasProperty(ItsTexId) ? its.GetTexture(ItsTexId) : null, bump = its.HasProperty(ItsBumpId) ? its.GetTexture(ItsBumpId) : null;
        Vector4 tint = its.HasProperty(ItsColorId) ? (Vector4)its.GetColor(ItsColorId) : Vector4.one;
        Vector2 tile = colour != null ? its.GetTextureScale(ItsTexId) : Vector2.one, offset = colour != null ? its.GetTextureOffset(ItsTexId) : Vector2.zero;
        HousingLook look = new(colour != null ? colour : Texture2D.grayTexture, bump != null ? bump : Texture2D.normalTexture, tint, new Vector4(tile.x, tile.y, offset.x, offset.y));
        Il2.Once($"Eyepieces: the housing's {its.name}: colours {(colour != null ? colour.name : "none")}, relief {(bump != null ? bump.name : "none")}.");
        return _housingLooks[its.Pointer] = look;
    }

    private static void ReleaseHousing()
    {
        Drop(ref _housings[0]);
        Drop(ref _housings[1]);
        _housingLooks.Clear();
    }
}
