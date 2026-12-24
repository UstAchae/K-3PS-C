using EFT.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The cross of a sight that is a screen (the MP-155 Ultima's thermal camera) while the gun is not aimed through it. The game
// lights the screen then all the same, but draws one mark over the frame only, that of the sight aimed through, cut to that
// sight's glass (read from 1.3.5's machine code and its CrosshairEffect shader): the lit screen had no cross at the hip or
// with the red dot beside it. A real one has it in its picture, and that is where it is put here, before the frame that
// shows the screen: the lens takes its mark (_MarkTex) by the very coordinates it takes the picture by, so one is laid over
// the other whole. Aimed through, it is the game's own again.
internal static class ScreenMark
{
    private const int MarkPass = 13;
    private const CameraEvent At = CameraEvent.BeforeGBuffer;
    private static readonly int MarkTexId = Shader.PropertyToID("_MarkTex"), ScreenMarkId = Shader.PropertyToID("_ScreenMark");
    private static CommandBuffer? _buffer;
    private static Camera? _on;
    private static OpticSight? _sight, _without;   // the one lit; the last that has no mark of this kind
    private static RenderTexture? _picture;
    private static bool _said;

    // Each frame, the sight's camera at work.
    internal static void Place(OpticCameraManagerRs manager, OpticSight? sight)
    {
        Camera? main = NewCameraSwitch.GameCamera;
        RenderTexture? picture = manager.RenderTarget;
        if (!manager._isScreenMode || sight == null || main == null || picture == null || manager._crosshairOpticController is { IsEnabled: true })
        {
            Clear();
            return;
        }
        if (Il2.Same(_without, sight) || Il2.Same(_on, main) && Il2.Same(_sight, sight) && Il2.Same(_picture, picture))
            return;
        Clear();
        Material? lens = sight.LensRenderer is { } renderer && renderer != null ? renderer.sharedMaterial : null;
        Texture? mark = lens != null && lens.HasProperty(MarkTexId) ? lens.GetTexture(MarkTexId) : null;
        if (mark == null)
        {
            _without = sight;
            return;
        }
        if (NightVisionEyepieces.TubeMaterial is not { } material)
            return;   // (not read yet)
        _buffer ??= new CommandBuffer { name = "Justachae screen's mark" };
        _buffer.Clear();
        _buffer.SetGlobalTexture(ScreenMarkId, new RenderTargetIdentifier(mark));
        _buffer.SetRenderTarget(new RenderTargetIdentifier(picture));
        _buffer.DrawProcedural(Matrix4x4.identity, material, MarkPass, MeshTopology.Triangles, 3, 1, null);
        main.AddCommandBuffer(At, _buffer);
        _on = main;
        _sight = sight;
        _picture = picture;
        if (_said)
            return;
        _said = true;
        Plugin.Log?.LogInfo($"Screen {sight.name}, lit but not aimed through: its mark {mark.name} laid on its picture ({picture.width}x{picture.height}).");
    }

    internal static void Clear()
    {
        if (_on is null)
            return;
        if (_on != null && _buffer != null)
            _on.RemoveCommandBuffer(At, _buffer);
        _on = null;
        _sight = null;
        _picture = null;
    }

    internal static void Release()
    {
        Clear();
        _buffer?.Release();
        _buffer = null;
    }
}
