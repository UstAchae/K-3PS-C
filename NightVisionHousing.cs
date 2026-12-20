using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The housing about a thermal goggles' screen while the main camera draws the screen alone (Fisheye.Narrowed): that frame
// holds nothing of the device nor of the light about it, and all around the screen was black (the user's, 2026-12-20: "T-7
// 的物品的轮廓只有在关闭优化的时候才能显现"). Drawn here instead, from each eye as NightVisionDirect.cs has it, by a fixed light of
// its own (NvgHousing.shader; the user's choice: "加个静态光也行，不管什么时候在什么位置光照表现都一样"), and laid in by the composite
// as the eyes' view of the device. A few thousand triangles at half the screen's size, no light of the level's.
internal static partial class NightVisionEyepieces
{
    private const float HousingScale = 0.5f;
    // The light from above and behind, from everywhere, its glint, and what the housing's own colour is lifted by: set by
    // the model drawn offline from the eyes' places against the user's screenshot with the optimisation off (about 20 to 30
    // of 255 about the screen).
    private static readonly Vector4 HousingLight = new Vector4(0.35f, 0.5f, 0.004f, 0.012f);
    private const float HousingBlurTexels = 1.5f;

    private static Shader? _housingShader;
    private static Material? _housingMaterial;
    private static CommandBuffer? _housingBuffer;
    private static MaterialPropertyBlock? _housingBlock;
    private static readonly RenderTexture?[] _housings = new RenderTexture?[2];
    private static bool _housingNoted;
    private static readonly int HousingTexId = Shader.PropertyToID("_HousingTex"), HousingBumpId = Shader.PropertyToID("_HousingBump"),
        HousingColorId = Shader.PropertyToID("_HousingColor"), HousingTileId = Shader.PropertyToID("_HousingTile"),
        HousingUpId = Shader.PropertyToID("_HousingUp"), HousingBackId = Shader.PropertyToID("_HousingBack"),
        HousingLightId = Shader.PropertyToID("_HousingLight"), HousingShapeId = Shader.PropertyToID("_HousingShape"),
        HousingRadii0Id = Shader.PropertyToID("_HousingRadii0"), HousingRadii1Id = Shader.PropertyToID("_HousingRadii1"),
        HousingBlurId = Shader.PropertyToID("_HousingBlur"), HousingDrawnId = Shader.PropertyToID("_HousingDrawn"), HousingAcrossId = Shader.PropertyToID("_HousingAcross"),
        ItsTexId = Shader.PropertyToID("_MainTex"), ItsBumpId = Shader.PropertyToID("_BumpMap"), ItsColorId = Shader.PropertyToID("_Color");
    private static readonly int[] HousingCupIds = { Shader.PropertyToID("_HousingCup0"), Shader.PropertyToID("_HousingCup1") },
        HousingAxisIds = { Shader.PropertyToID("_HousingAxis0"), Shader.PropertyToID("_HousingAxis1") };

    private static void DrawHousing(Material binocular, Vector3 position, Quaternion seen, Vector3 leftShift, Vector3 rightShift, Matrix4x4 turned, Matrix4x4 projection, int width, int height)
    {
        if (_housingShader == null || _pieces.Count == 0)
            return;
        _housingMaterial ??= new Material(_housingShader) { name = "Justachae NVG housing", hideFlags = HideFlags.DontSave };
        _housingBuffer ??= new CommandBuffer { name = "Justachae NVG housing" };
        _housingBlock ??= new MaterialPropertyBlock();
        CommandBuffer buffer = _housingBuffer;
        buffer.Clear();
        int across = Mathf.Max((int)(width * HousingScale), 8), down = Mathf.Max((int)(height * HousingScale), 8);
        float scale = _body!.lossyScale.x;
        buffer.SetGlobalVector(HousingUpId, seen * Vector3.up);
        buffer.SetGlobalVector(HousingBackId, seen * Vector3.back);
        buffer.SetGlobalVector(HousingLightId, HousingLight);
        buffer.SetGlobalVector(HousingShapeId, new Vector4(_device.FloorDepth * scale, _device.CupHeight * scale, 0.001f * scale, 0f));
        buffer.SetGlobalVector(HousingRadii0Id, _device.CupRadii0 * scale);
        buffer.SetGlobalVector(HousingRadii1Id, _device.CupRadii1 * scale);
        for (int half = 0; half < 2; half++)
        {
            Vector3 shift = half == 0 ? leftShift : rightShift;
            for (int cup = 0; cup < 2; cup++)
            {
                Transform lens = _lensRest[cup == 0 ? CentreLensA : CentreLensB];
                Vector3 place = (Vector3)FromCamera(lens, position).GetColumn(3) - shift;
                buffer.SetGlobalVector(HousingCupIds[cup], new Vector4(place.x, place.y, place.z, 1f));
                buffer.SetGlobalVector(HousingAxisIds[cup], lens.forward);
            }
            RenderTexture housing = Target(_housings, half, across, down, 0, RenderTextureFormat.ARGB32, "Justachae NVG housing");
            buffer.GetTemporaryRT(HousingDrawnId, across, down, 24, FilterMode.Bilinear, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            buffer.SetRenderTarget(HousingDrawnId);
            buffer.ClearRenderTarget(true, true, Color.clear);
            buffer.SetViewProjectionMatrices(turned, projection);
            Matrix4x4 fromEye = Matrix4x4.Translate(-shift);
            foreach (Piece piece in _pieces)
            {
                int count = Mathf.Min(piece.Materials.Length, piece.Mesh.subMeshCount);
                for (int s = 0; s < count; s++)
                {
                    Material its = piece.Materials[s];
                    if (its == null || piece.Passes[s] < 0)
                        continue;
                    Texture? colour = its.HasProperty(ItsTexId) ? its.GetTexture(ItsTexId) : null;
                    Texture? bump = its.HasProperty(ItsBumpId) ? its.GetTexture(ItsBumpId) : null;
                    _housingBlock.SetTexture(HousingTexId, colour != null ? colour : Texture2D.grayTexture);
                    _housingBlock.SetTexture(HousingBumpId, bump != null ? bump : Texture2D.normalTexture);
                    _housingBlock.SetVector(HousingColorId, its.HasProperty(ItsColorId) ? (Vector4)its.GetColor(ItsColorId) : Vector4.one);
                    Vector2 tile = colour != null ? its.GetTextureScale(ItsTexId) : Vector2.one, offset = colour != null ? its.GetTextureOffset(ItsTexId) : Vector2.zero;
                    _housingBlock.SetVector(HousingTileId, new Vector4(tile.x, tile.y, offset.x, offset.y));
                    buffer.DrawMesh(piece.Mesh, fromEye * piece.FromCamera, _housingMaterial, s, 0, _housingBlock);
                }
            }
            buffer.GetTemporaryRT(HousingAcrossId, across, down, 0, FilterMode.Bilinear, RenderTextureFormat.ARGB32);
            buffer.SetGlobalVector(HousingBlurId, new Vector4(HousingBlurTexels / across, 0f, 0f, 0f));
            buffer.Blit(HousingDrawnId, HousingAcrossId, _housingMaterial, 1);
            buffer.SetGlobalVector(HousingBlurId, new Vector4(0f, HousingBlurTexels / down, 0f, 0f));
            buffer.Blit(HousingAcrossId, housing, _housingMaterial, 1);
            buffer.ReleaseTemporaryRT(HousingDrawnId);
            buffer.ReleaseTemporaryRT(HousingAcrossId);
            binocular.SetTexture(EyeIds[half], housing);
        }
        Graphics.ExecuteCommandBuffer(buffer);
        if (!_housingNoted)
        {
            _housingNoted = true;
            float back = Vector3.Dot(leftShift - (Vector3)FromCamera(_lensRest[CentreLensA], position).GetColumn(3), _lensRest[CentreLensA].forward);
            NewCameraPlugin.Log?.LogInfo($"NVG housing: drawn about the screen by its own light, {_pieces.Count} parts at {across}x{down}, the eye {back * 1000f:F0} mm before the tube's lip.");
        }
    }
}
