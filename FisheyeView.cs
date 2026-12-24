using System;
using EFT;
using RenderStackStructure;
using RenderStackStructure.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// (From Fisheye.cs for the SPT 5.0.0 line, whose render stack is another.)
// A fisheye lens on the view. The game's camera renders straight with a field wide enough for the fisheye's corners, and
// the finished frame is laid out as the lens would (Justachae/Fisheye), last of what is done to it before it goes to the
// display: the sights and the eyepieces are in it, drawn straight at the wide field like the rest, and bent with it.
// The field is widened before the game chooses what to draw (RenderStack.LateUpdate) and handed back once the frame is
// drawn, so the game's own zoom never sees ours.
// The lens magnifies the centre. Light on the card, the frame is read sharper there. For the centre's own detail
// (HighResolution) the upscaler is told of a display that much larger (DisplayPresenter.ScreenSize, which the stack looks
// at each frame): it is given more pixels and makes a larger frame. The camera draws within the display's own size, so
// that goes as far as the upscaler saves, and not at all with none.
internal static class Fisheye
{
    internal static bool Enabled;
    internal static float Field = 120f;     // degrees, across the screen
    internal static float Curve = 0.4f;     // 0 the straight picture at that field, 1 the stereographic fisheye
    internal static float Vignette = 0.6f;  // 0 none, 1 the corners well into the lens barrel's dark
    internal static bool HighResolution;    // the frame made larger for the centre's detail (else read sharper)
    internal static float Detail = 1f;      // the centre's magnification made up for: 0 none, 1 all; above, more than all
    private const float FadeSeconds = 0.25f;
    private const float MaxCornerDegrees = 85f;
    private const CameraEvent At = CameraEvent.BeforeImageEffects;

    private static readonly int ShapeId = Shader.PropertyToID("_Fisheye"), ShadeId = Shader.PropertyToID("_FisheyeShade"), FrameId = Shader.PropertyToID("_JustachaeFisheyeFrame");
    private static float _weight;           // 0 the straight picture, 1 the whole fisheye
    private static int _frame = -1, _drawnFrame = -10;
    private static Camera? _widened;        // the camera given our field this frame
    private static float _gameField, _wideField;
    private static Vector4 _shape;          // k, f, the straight frame's half height, aspect
    private static Vector4 _shade;          // the image circle's radius and soft edge, the light's falloff
    private static CommandBuffer? _buffer;
    private static Camera? _bufferOn;
    private static bool _failed;

    // The frame is, or is about to be, bent.
    internal static bool On => _widened is not null || _bufferOn is not null;

    // The field the last frame was drawn with, where it was ours; 0 the game's own.
    internal static float LastField => _drawnFrame >= Time.frameCount - 1 ? _wideField : 0f;

    // Once a frame, before anything chooses what to draw.
    internal static void Widen()
    {
        if (_frame == Time.frameCount)
            return;
        _frame = Time.frameCount;
        GiveBack();
        TakeOff();
        Camera? camera = NewCameraSwitch.GameCamera;
        Player? player = NewCameraSwitch.Enabled && !_failed && (Enabled || _weight > 0f) ? NewCameraSwitch.MainPlayer : null;
        bool ours = camera != null && player != null && player.IsYourPlayer;
        _weight = ours ? Mathf.MoveTowards(_weight, Enabled ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds) : 0f;
        float t = _weight * _weight * (3f - 2f * _weight);
        if (!ours || t <= 0.0001f || NightVisionEyepieces.FisheyeMaterial == null)
        {
            _scale = 1f;
            return;
        }
        // r = f tan(k theta) / k, in half screen heights: k = 1 the game's straight view at its own field, k = 1/2 the
        // stereographic fisheye; the curve set picks between, at the field set.
        float aspect = camera!.aspect;
        _gameField = camera.fieldOfView;
        float gameAcross = 2f * Mathf.Atan(Mathf.Tan(_gameField * 0.5f * Mathf.Deg2Rad) * aspect);
        float across = Mathf.Lerp(gameAcross, Field * Mathf.Deg2Rad, t);
        float k = 1f - 0.5f * Curve * t;
        Lens(aspect, across, k, out float f, out float halfHeight);
        _shape = new Vector4(k, f, halfHeight, aspect);
        // The image circle shrinks from past the corners (none of it seen) to within them.
        float shade = Vignette * t;
        _shade = new Vector4(1.2f - 0.3f * shade, 0.15f, 0.35f * shade, 0f);
        _wideField = 2f * Mathf.Atan(halfHeight) * Mathf.Rad2Deg;
        camera.fieldOfView = _wideField;
        _widened = camera;
        _scale = Enabled && HighResolution ? Mathf.Min(WantedScale(aspect), _most) : 1f;
    }

    // Before the frame's first camera is culled: whatever set the camera's field again since (in the hideout a Cinemachine
    // brain does each frame) is taken as the game's, and ours put back.
    internal static void Reassert()
    {
        if (_widened is not { } camera || camera == null)
            return;
        float now = camera.fieldOfView;
        if (Mathf.Abs(now - _wideField) < 0.01f)
            return;
        _gameField = now;
        camera.fieldOfView = _wideField;
    }

    // The game's field again on the camera, once its frame is drawn (and before the next one is worked out).
    internal static void GiveBack()
    {
        if (_widened is null)
            return;
        if (_widened != null && Mathf.Abs(_widened.fieldOfView - _wideField) < 0.01f)
            _widened.fieldOfView = _gameField;
        _widened = null;
    }

    internal static void PostRender(Camera camera)
    {
        if (_widened is null || !Il2.Same(camera, _widened))
            return;
        GiveBack();
        if (_orderNoted || _bufferOn is null)
            return;
        // Said once: ours must be the last of them.
        _orderNoted = true;
        System.Text.StringBuilder text = new("Fisheye: the frame went through");
        foreach (CommandBuffer buffer in camera.GetCommandBuffers(At))
            text.Append(' ').Append(buffer.name).Append(',');
        Plugin.Log?.LogInfo(text.ToString());
    }

    // The fisheye r = f tan(k theta) / k across the screen at across, and the straight frame's half height (as a
    // tangent) that reaches just as far as its corners; its edges then reach past the fisheye's.
    private static void Lens(float aspect, float across, float k, out float f, out float halfHeight)
    {
        f = aspect * k / Mathf.Tan(k * across * 0.5f);
        float corner = Mathf.Sqrt(aspect * aspect + 1f);
        float cornerAngle = Mathf.Min(Mathf.Atan(k * corner / f) / k, MaxCornerDegrees * Mathf.Deg2Rad);
        halfHeight = Mathf.Tan(cornerAngle) / corner;
    }

    // ---- The lens, laid over the finished frame. ----

    // The game's image effects of the main camera just put into their buffer. Ours goes on the camera's last at that place
    // each frame, the game putting some of its own (the heat haze) on and off as it likes: in one that goes after ours, it
    // would be laid straight on the bent frame.
    internal static void Draw(FeatureContext context, Camera camera, InjectionPoint point, bool effectsOn)
    {
        TakeOff();
        if (_failed || _widened is null || !Il2.Same(camera, _widened) || NightVisionEyepieces.FisheyeMaterial is not { } lens)
            return;
        try
        {
            RenderTextureDescriptor size = context.GetActiveTargetDescriptor(point);
            size.depthBufferBits = 0;
            size.msaaSamples = 1;
            RenderTargetIdentifier target = effectsOn ? context.GetCameraTarget(point) : context.GetCurrentActive(point), frame = new RenderTargetIdentifier(FrameId);
            lens.SetVector(ShapeId, _shape);
            lens.SetVector(ShadeId, _shade);
            _buffer ??= new CommandBuffer { name = "Justachae fisheye" };
            _buffer.Clear();
            _buffer.GetTemporaryRT(FrameId, size, FilterMode.Bilinear);
            _buffer.Blit(target, frame);
            _buffer.Blit(frame, target, lens, 0);
            _buffer.ReleaseTemporaryRT(FrameId);
            camera.AddCommandBuffer(At, _buffer);
            _bufferOn = camera;
            _drawnFrame = Time.frameCount;
            Room(context);
            if (_notes < 6 && _weight >= 1f && (size.width != _notedWidth || Mathf.Abs(_wideField - _notedField) > 0.5f) && Time.unscaledTime >= _noteAt)
            {
                _notes++;
                _noteAt = Time.unscaledTime + 5f;
                _notedWidth = size.width;
                _notedField = _wideField;
                Plugin.Log?.LogInfo($"Fisheye: {Field:0} degrees across, curve {Curve:0.00}; the camera draws {_wideField:0.0} degrees high for the game's {_gameField:0.0} ({camera.fieldOfView:0.0} on it now), {camera.pixelWidth}x{camera.pixelHeight}; the frame bent is {size.width}x{size.height}, "
                    + $"{_scale:0.00} times the display (centre magnified {_shape.y * _shape.z:0.00}, room for {_most:0.00}).");
            }
        }
        catch (Exception e)
        {
            _failed = true;
            TakeOff();
            Plugin.Log?.LogError($"Fisheye: it failed and stays off: {e}");
        }
    }

    private static bool _orderNoted;
    private static int _notes, _notedWidth;
    private static float _notedField, _noteAt;

    private static void TakeOff()
    {
        if (_bufferOn is null)
            return;
        if (_bufferOn != null && _buffer != null)
            _bufferOn.RemoveCommandBuffer(At, _buffer);
        _bufferOn = null;
    }

    // ---- The frame made larger. ----

    private static float _scale = 1f, _most = 1f;
    private static IntPtr _presenter;       // the main camera's way to the display

    // In steps of 0.05, so dragging a slider does not make the frame anew every frame.
    private static float WantedScale(float aspect)
    {
        Lens(aspect, Field * Mathf.Deg2Rad, 1f - 0.5f * Curve, out float f, out float halfHeight);
        float magnified = Mathf.Max(1f, f * halfHeight);
        return Mathf.Round((Detail <= 1f ? Mathf.Lerp(1f, magnified, Detail) : magnified * Detail) * 20f) / 20f;
    }

    // How much larger the upscaler's frame may be made before the camera's own no longer fits the display it draws in.
    private static void Room(FeatureContext context)
    {
        if (!HighResolution)
            return;
        _presenter = context._presenter?.Pointer ?? IntPtr.Zero;
        IUpscaler? upscaler = context._upscaler;
        _most = 1f;
        if (upscaler == null || upscaler.IsEmpty() || upscaler.LowResTarget is not { } low || upscaler.HighResTarget is not { } high)
        {
            Il2.Once("Fisheye: no upscaler is on, so the frame is not made larger for the centre.");
            return;
        }
        Vector2Int from = low.Size, to = high.Size;
        if (from.x > 0 && from.y > 0)
            _most = Mathf.Max(1f, Mathf.Floor(Mathf.Min((float)to.x / from.x, (float)to.y / from.y) * 20f + 0.05f) / 20f);
    }

    internal static void ScreenSizePostfix(DisplayPresenter __instance, ref Vector2Int __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.DisplaySize] = true;
        if (_scale > 1.001f && __instance.Pointer == _presenter)
            __result = new Vector2Int(Mathf.RoundToInt(__result.x * _scale), Mathf.RoundToInt(__result.y * _scale));
    }
}
