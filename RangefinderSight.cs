using EFT;
using EFT.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The handheld rangefinder aimed like a gun's scope: its aim point is the lens itself, at the eye relief the item's own
// data gives, on the axis of its optic. The game's aim_camera bone is not on the device: the first-person camera only
// meets the eyepiece through the aim animation, and our camera does not go to that bone but brings the bone to itself.
//
// The game turns its optic and its display on as it is aimed in first person only (PortableRangeFinderIdling.SetAiming, read
// from 1.3.5's machine code); for our player they are turned on here. The rest of the picture is the magnified sights' own
// (OpticPicture): the game takes the rangefinder's optic for its sight camera itself.
internal static class RangefinderSight
{
    // A little further off the eye than the item's own relief.
    private const float ExtraRelief = 0.015f;

    private static Player.AbstractHandsController? _hands;
    private static PortableRangeFinderController? _controller;
    private static bool _said;

    internal static bool TryGet(Player player, out Transform lens, out Transform device, out float relief)
    {
        lens = null!;
        device = null!;
        relief = 0f;
        OpticSight? optic = Held(player)?._opticSight;
        if (optic == null || optic.LensRenderer == null)
            return false;
        lens = optic.LensRenderer.transform;
        device = optic.transform;
        relief = optic.DistanceToCamera + ExtraRelief;
        return true;
    }

    // The rangefinder in hand, if it is one.
    private static PortableRangeFinderController? Held(Player? player)
    {
        Player.AbstractHandsController? hands = player != null ? player.HandsController : null;
        if (hands == null)
            return null;
        if (!Il2.Same(_hands, hands))
        {
            _hands = hands;
            _controller = hands.TryCast<PortableRangeFinderController>();
        }
        return _controller;
    }

    // Ours, seen in third person, which the game leaves dark.
    private static PortableRangeFinderController? Dark()
    {
        Player? player = NewCameraSwitch.Enabled ? NewCameraSwitch.MainPlayer : null;
        return player != null && player.PointOfView == EPointOfView.ThirdPerson ? Held(player) : null;
    }

    // The optic first, as the game has it: the aim hands it to the sight camera.
    internal static void AimPrefix(bool __0)
    {
        if (__0 && Dark()?._opticSight is { } optic && optic != null)
            optic.enabled = true;
    }

    // On while it is aimed (an aim not allowed there turns nothing on).
    internal static void AimPostfix()
    {
        GamePatches.Ran[(int)GamePatches.Id.Finder] = true;
        if (Dark() is not { } controller)
            return;
        bool aimed = controller.IsAiming;
        if (controller._opticSight is { } optic && optic != null)
            optic.enabled = aimed;
        if (controller._rangeFinderController is { } display && display != null)
            display.gameObject.SetActive(aimed);
        Il2.Once($"Rangefinder: aimed {aimed}, its optic {controller._opticSight != null} and display {controller._rangeFinderController != null} turned on with it.");
    }

    // The device's forward: its optic camera looks along the item's -Y, with +X to its right.
    internal static Vector3 Forward(Transform device)
    {
        return -device.up;
    }

    // The turn, with the device's roll taken out, so that it lies level in the view whatever the hold pose has it at.
    internal static Quaternion Level(Quaternion turn, Transform device, Quaternion view)
    {
        Vector3 axis = view * Vector3.forward;
        Vector3 right = Vector3.ProjectOnPlane(turn * device.right, axis);
        if (right.sqrMagnitude < 0.000001f)
            return turn;
        return Quaternion.AngleAxis(Vector3.SignedAngle(right, view * Vector3.right, axis), axis) * turn;
    }

    // Its reading. Unity takes canvases for drawing as it updates them, before the camera's pre-cull in which this mod
    // places the device and its camera, so the display's canvas does not show (found in 2.x, 1.6.11): the game's own text, its
    // meshes and materials, is drawn into the picture instead, where the canvas has it before that camera.
    private static readonly System.Collections.Generic.List<(Mesh Mesh, Material Material)> Parts = new();
    private static CommandBuffer? _reading;
    private static Camera? _readingOn;
    private static TacticalRangeFinderController? _display;
    private static RectTransform? _canvasPlace, _textPlace;
    private static float _since;
    private static int _again;
    private static int _measured;
    private const float CanvasMetres = 2f;   // as the game sets it (TacticalRangeFinderController.OnEnable); its size goes with it
    private static bool _drawn;

    // Each frame, the sight's camera placed.
    internal static void DrawReading(Camera camera)
    {
        TacticalRangeFinderController? display = Dark() is { IsAiming: true } controller ? controller._rangeFinderController : null;
        if (display == null || !display.isActiveAndEnabled || display._canvas is not { } canvas || canvas == null || !canvas.enabled)
        {
            ClearReading();
            return;
        }
        // The text changes as it measures: what it is made of is read again then, and for the two frames it is laid out in.
        float since = display._timeSinceLastDelay;
        if (since < _since || !Il2.Same(_display, display))
        {
            _again = 3;
            Measure(display, camera);
        }
        _since = since;
        _display = display;
        if (_again > 0)
        {
            _again--;
            ReadParts(display, canvas);
        }
        if (Parts.Count == 0 || _canvasPlace == null || _textPlace == null)
        {
            ClearReading();
            return;
        }
        _reading ??= new CommandBuffer { name = "Justachae rangefinder reading" };
        if (!Il2.Same(_readingOn, camera))
        {
            if (_readingOn != null)
                _readingOn.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _reading);
            camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _reading);
            _readingOn = camera;
        }
        // The canvas fills its camera's view at its distance: from the camera as it stands now.
        Transform eye = camera.transform;
        float far = CanvasMetres, high = _canvasPlace.rect.height;
        if (high <= 0f)
            return;
        float scale = 2f * far * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / high;
        Matrix4x4 place = Matrix4x4.TRS(eye.position + eye.forward * far, eye.rotation, new Vector3(scale, scale, scale))
            * (_canvasPlace.worldToLocalMatrix * _textPlace.localToWorldMatrix);
        _reading.Clear();
        foreach ((Mesh mesh, Material material) in Parts)
            if (mesh != null && material != null)
                _reading.DrawMesh(mesh, place, material, 0, 0);
        _drawn = true;
        if (!_said && _again == 0)
        {
            _said = true;
            Vector3 at = camera.WorldToViewportPoint(place.MultiplyPoint3x4(Vector3.zero)), own = camera.WorldToViewportPoint(_textPlace.position);
            Plugin.Log?.LogInfo($"Rangefinder: its reading \"{display._textOnDisplay.text}\" drawn in {Parts.Count} parts at {at.x:0.00}, {at.y:0.00} of the picture (the canvas had it at {own.x:0.00}, {own.y:0.00}), canvas {canvas.renderMode}, {far:0.0} m off, field {camera.fieldOfView:0.0}.");
        }
    }

    // Measured again with the device where it is seen: the game does it in its Update, before the device is placed for the frame.
    private static void Measure(TacticalRangeFinderController display, Camera camera)
    {
        bool say = _measured < 6 && display._textOnDisplay != null;
        string before = say ? display._textOnDisplay.text : "";
        display.MeasureDistance();
        if (!say)
            return;
        _measured++;
        float off = display._boneToCastRay is { } bone && bone != null ? Vector3.Angle(bone.forward, camera.transform.forward) : float.NaN;
        Plugin.Log?.LogInfo($"Rangefinder: measured \"{before}\" by the game, \"{display._textOnDisplay.text}\" from where it is seen; its ray {off:0.00} deg from the middle of its picture.");
    }

    private static void ReadParts(TacticalRangeFinderController display, Canvas canvas)
    {
        Parts.Clear();
        _canvasPlace = canvas.transform.TryCast<RectTransform>();
        TMPro.TMP_Text? text = display._textOnDisplay;
        if (text == null)
            return;
        _textPlace = text.rectTransform;
        Add(text.mesh, text.fontSharedMaterial);
        // The characters of another typeface than the first are in meshes of their own.
        if (text.TryCast<TMPro.TextMeshProUGUI>()?.m_subTextObjects is not { } others)
            return;
        for (int i = 0; i < others.Length; i++)
            if (others[i] is { } other && other != null && other.isActiveAndEnabled)
                Add(other.mesh, other.sharedMaterial);
    }

    private static void Add(Mesh? mesh, Material? material)
    {
        if (mesh != null && material != null && mesh.vertexCount > 0)
            Parts.Add((mesh, material));
    }

    internal static void ClearReading()
    {
        if (!_drawn)
            return;
        _drawn = false;
        _reading?.Clear();
    }

    // The mod off, or the player gone.
    internal static void ReleaseReading()
    {
        ClearReading();
        if (_readingOn != null && _reading != null)
            _readingOn.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _reading);
        _readingOn = null;
        _display = null;
        _canvasPlace = _textPlace = null;
        Parts.Clear();
        _hands = null;
        _controller = null;
    }
}
