using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The goggles themselves, drawn by their own materials straight into the main camera's G-buffer, ahead of the scene: the
// left half of the frame as the left eye has them, the right half as the right eye, met between the two lenses. What is
// seen through a lens is kept open for the scene behind. The scene's lights then fall on them as on anything else. The
// game's own copy is kept to its shadow meanwhile, for the camera hangs a hand's breadth off where the eyes are.
// (From NightVisionDirect.cs and NightVisionPrecise.cs for the SPT 5.0.0 line. This game has no scissor to draw half a
// frame with: each half has a viewport of its own there, and its projection narrowed to it, which gives the same pixels.)
internal static partial class NightVisionEyepieces
{
    private const int PartSearchFrames = 30, ArrangeFrames = 300, StencilRetryFrames = 60;
    private const float DirectInsetPixels = 6f;   // of the screen: past a pixel of the upscaler's render and its jitter
    private const int StencilBitsPass = 4, LensClosePass = 23, LensOpenPass = 24, FirstStencilPass = 25, FirstMotionPass = 26;

    private static readonly int[] DirectLens = { Shader.PropertyToID("_DirectLens0"), Shader.PropertyToID("_DirectLens1") };
    private static readonly int DirectInset = Shader.PropertyToID("_DirectInset"), DirectSplit = Shader.PropertyToID("_DirectSplit"), DirectOverId = Shader.PropertyToID("_DirectOver");
    private static readonly int CameraPlaceId = Shader.PropertyToID("_WorldSpaceCameraPos"), DirectStencilRefId = Shader.PropertyToID("_DirectStencilRef");
    private static readonly int DirectNowVP = Shader.PropertyToID("_DirectNowVP"), DirectOldVP = Shader.PropertyToID("_DirectOldVP"), DirectOldM = Shader.PropertyToID("_DirectOldM");

    // A place on the goggles, from their slot's root down: worked out from the bones' own small numbers, not from places in
    // the world, which are rounded to a tenth of a millimetre far from the map's middle (a lens a hand's breadth off shook).
    private sealed class Placed
    {
        private readonly Transform[] _down;

        internal Placed(Transform root, Transform to)
        {
            List<Transform> path = new();
            for (Transform? at = to; at != null && !Il2.Same(at, root); at = at.parent)
                path.Insert(0, at);
            _down = path.ToArray();
        }

        internal Matrix4x4 InRoot()
        {
            Matrix4x4 m = Matrix4x4.identity;
            foreach (Transform t in _down)
                m *= Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
            return m;
        }
    }

    private sealed class Part
    {
        internal Renderer Renderer = null!;
        internal GameObject Object = null!;
        internal Placed Place = null!;
        internal SkinnedMeshRenderer? Skin;
        internal Mesh? Mesh, Baked;
        internal int Subs;
        internal Material[] Materials = Array.Empty<Material>();
        internal int[] Passes = Array.Empty<int>();   // each material's G-buffer pass (-1: none)
        internal bool Drawn;                          // solid, of the finest level, with something to draw into the G-buffer
        internal ShadowCastingMode Casting;
        internal bool Hidden, Shown;
        internal Matrix4x4 FromCamera, Old;           // its mesh's frame from the camera (turned with the world, not moved); as last drawn
        internal int OldFrame = -1;
    }

    private static Transform? _slot;                  // the goggles' slot on the helmet: all that hangs under it is theirs
    private static Matrix4x4 _slotFromCamera = Matrix4x4.identity;
    private static Placed? _slotFromShared, _headFromShared;
    private static Transform? _shared, _placedHead;
    private static Placed[] _lensPlaced = Array.Empty<Placed>();
    private static readonly Matrix4x4[] _lensPlaces = new Matrix4x4[4];   // each lens node from the camera, this frame
    private static readonly Dictionary<IntPtr, Part> _known = new();
    private static readonly List<Part> _parts = new();
    private static int _partsFrame;
    private static readonly MaterialPropertyBlock _block = new();

    private static CommandBuffer? _first, _motion, _stencilProbe;
    private static Camera? _buffersOn;
    private static int _arrangeAt;
    private static Material? _directMaterial;
    private static Mesh? _quad;
    private static Il2CppStructArray<RenderTargetIdentifier>? _gBuffer;
    private static bool _direct;                      // the goggles drawn here this frame

    private static void BindPlaces()
    {
        Transform root = _worn != null ? _worn.transform : _body!;
        for (Transform? t = root.parent; t != null && t.parent != null; t = t.parent)
        {
            if (t.name.StartsWith("mod_nvg", StringComparison.Ordinal))
                root = t;
        }
        _slot = root;
        _placedHead = null;
        _lensPlaced = Array.ConvertAll(_lensNodes, n => new Placed(root, n));
        FindParts();
    }

    private static void ReleasePlaces()
    {
        foreach (Part part in _known.Values)
        {
            if (part.Baked != null)
                UnityEngine.Object.Destroy(part.Baked);
        }
        _known.Clear();
        _parts.Clear();
        _slot = null;
        _shared = _placedHead = null;
        _slotFromShared = _headFromShared = null;
        _lensPlaced = Array.Empty<Placed>();
        _motionFrame = -100;
    }

    // The slot's renderers, read twice a second (the eyecups and clip-ons are put on and taken off).
    private static void FindParts()
    {
        _partsFrame = Time.frameCount;
        _parts.Clear();
        foreach (Renderer r in _slot!.GetComponentsInChildren<Renderer>(true))
        {
            if (!_known.TryGetValue(r.Pointer, out Part? part))
                _known[r.Pointer] = part = new Part { Renderer = r, Object = r.gameObject, Skin = r.TryCast<SkinnedMeshRenderer>() };
            part.Place = new Placed(_slot, r.transform);
            part.Mesh = part.Skin != null ? part.Skin.sharedMesh : r.TryCast<MeshRenderer>() != null ? part.Object.GetComponent<MeshFilter>()?.sharedMesh : null;
            part.Subs = part.Mesh != null ? part.Mesh.subMeshCount : 0;
            Il2CppReferenceArray<Material> materials = r.sharedMaterials;
            if (!SameMaterials(part.Materials, materials))
            {
                part.Materials = new Material[materials.Length];
                part.Passes = new int[materials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    part.Materials[i] = materials[i];
                    // (Every pass of the game's shaders for the G-buffer is named so: read from its shader file, 2026-12-23.
                    // The passes' tags cannot be asked for in this build of the game.)
                    part.Passes[i] = materials[i] != null ? materials[i].FindPass("DEFERRED") : -1;
                }
            }
            part.Drawn = part.Mesh != null && Opaque(part.Materials) && Array.Exists(part.Passes, p => p >= 0) && FinestLevel(r);
            _parts.Add(part);
        }
    }

    private static bool SameMaterials(Material[] known, Il2CppReferenceArray<Material> now)
    {
        if (known.Length != now.Length || known.Length == 0)
            return false;
        for (int i = 0; i < known.Length; i++)
        {
            if (!Il2.Same(known[i], now[i]))
                return false;
        }
        return true;
    }

    // Not the glass: this mod draws the lenses.
    private static bool Opaque(Material[] materials)
    {
        foreach (Material material in materials)
        {
            if (material != null && (material.renderQueue > 2500 || material.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0))
                return false;
        }
        return true;
    }

    private static bool FinestLevel(Renderer renderer)
    {
        LODGroup? group = Above<LODGroup>(renderer.transform);
        if (group == null)
            return true;
        Il2CppReferenceArray<LOD> levels = group.GetLODs();
        for (int i = 0; i < levels.Length; i++)
        {
            foreach (Renderer r in levels[i].renderers)
            {
                if (Il2.Same(r, renderer))
                    return i == 0;
            }
        }
        return true;
    }

    // Where the goggles are from the camera, by way of the head the camera hangs on. No, when the camera is not at the
    // player's eyes (a free camera sees the goggles as any other thing on the player).
    private static bool PlaceGoggles(Camera camera)
    {
        Transform? head = NewCameraSwitch.PoseHead;
        if (head == null || _slot == null || _body == null || !NewCameraSwitch.AtEyes(camera))
            return false;
        if (!Il2.Same(head, _placedHead))
        {
            _placedHead = head;
            _shared = _slot;
            while (_shared != null && !head.IsChildOf(_shared))
                _shared = _shared.parent;
            if (_shared == null)
            {
                Il2.Once("Eyepieces: the goggles do not hang on the head the camera is on; they are left to the game.");
                return false;
            }
            _headFromShared = new Placed(_shared, head);
            _slotFromShared = new Placed(_shared, _slot);
        }
        if (_shared == null)
            return false;
        Vector4 fromHead = _slotFromShared!.InRoot().GetColumn(3) - _headFromShared!.InRoot().GetColumn(3);
        Matrix4x4 turn = _shared.localToWorldMatrix;
        turn.SetColumn(3, new Vector4(0f, 0f, 0f, 1f));
        _slotFromCamera = Matrix4x4.TRS(turn.MultiplyVector(fromHead) - NewCameraSwitch.PoseFromHead, _slot.rotation, _slot.lossyScale);
        for (int i = 0; i < _lensPlaced.Length && i < 4; i++)
            _lensPlaces[i] = _slotFromCamera * _lensPlaced[i].InRoot();
        return true;
    }

    // Before the main camera culls: the game's copy of the goggles kept to its shadow, and where each part of them is.
    private static void HideDevice()
    {
        if (Time.frameCount - _partsFrame >= PartSearchFrames || _parts.Exists(p => p.Renderer == null))
            FindParts();
        foreach (Part part in _parts)
        {
            Renderer r = part.Renderer;
            part.Shown = false;
            if (r == null || !part.Object.activeInHierarchy)
                continue;
            if (!part.Hidden)
            {
                part.Hidden = true;
                part.Casting = r.shadowCastingMode;
            }
            r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            if (!part.Drawn || !r.enabled)
                continue;
            if (part.Skin != null)
            {
                if (part.Baked == null)
                {
                    part.Baked = new Mesh { name = "Justachae NVG piece", hideFlags = HideFlags.DontSave };
                    part.Baked.MarkDynamic();
                }
                part.Skin.BakeMesh(part.Baked, true);
            }
            part.FromCamera = _slotFromCamera * part.Place.InRoot();
            part.Shown = true;
        }
    }

    private static void ShowDeviceAgain()
    {
        foreach (Part part in _parts)
        {
            if (!part.Hidden)
                continue;
            part.Hidden = false;
            if (part.Renderer != null)
                part.Renderer.shadowCastingMode = part.Casting;
        }
    }

    // A magnified sight's own camera, near the gun, looks past the head: the goggles before it left out, for its render.
    private static Camera? _hiddenFrom;

    private static void HideFromSight(Camera sight)
    {
        if (_body == null || !Active && !BinocularOn || _hiddenFrom != null)
            return;
        foreach (Part part in _parts)
        {
            if (part.Renderer == null || part.Hidden)
                continue;
            part.Hidden = true;
            part.Casting = part.Renderer.shadowCastingMode;
            part.Renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
        _hiddenFrom = sight;
    }

    // Before a camera culls, the main one already placed (CameraSwitch.cs).
    internal static void OnCameraPreCull(Camera camera, bool main)
    {
        if (!main)
        {
            HideFromSight(camera);
            return;
        }
        if (_placedFrame == Time.frameCount)
            return;   // (called once by Unity's own event and once by the game's render stack)
        _placedFrame = Time.frameCount;
        AdjustMount();
        _direct = LensesOn(camera) && PlaceGoggles(camera);
        if (_direct)
            HideDevice();
        KeepAmbient(FilterOff);
    }

    // What is seen past the goggles is lit as for the naked eye: the level's own light, not the one the game puts in its
    // place with the night vision on (given back when the filter is the game's again).
    private static bool _ambientHeld;

    // The same for the game's switch in its shaders: with the night vision on, its ambient pass (Hidden/WriteScreenAmbient)
    // lights every surface more, and the bloom takes other limits, in the whole frame. Off for those, and on only while the
    // transparent things are drawn, by which the infrared lasers are seen at all.
    private static readonly int NightVisionOnId = Shader.PropertyToID("_NightVisionOn");
    private static CommandBuffer? _nightOn, _nightOff;
    private static Camera? _nightSwitchOn;
    private static bool _shadersPlain;

    private static void KeepShadersPlain(Camera main, bool hold)
    {
        RenderStackStructure.ImageEffects.NightVisionStructure.NightVision? effect = hold || _shadersPlain ? Filter()?._nightVisionEffect : null;
        CommandBuffer? setup = effect?._setupCommandBuffer;
        bool plain = hold && setup != null && effect!.IsEnabled;
        if (plain)
        {
            if (_nightOn == null || _nightOff == null)
            {
                _nightOn = new CommandBuffer { name = "Justachae NVG night vision on" };
                _nightOn.SetGlobalFloat(NightVisionOnId, 1f);
                _nightOff = new CommandBuffer { name = "Justachae NVG night vision off" };
                _nightOff.SetGlobalFloat(NightVisionOnId, 0f);
            }
            // (Each frame: the game writes it anew whenever its night vision is switched.)
            setup!.Clear();
            setup.SetGlobalFloat(NightVisionOnId, 0f);
        }
        else if (_shadersPlain && setup != null)
            effect!.RebuildSetupCommandBuffer();
        _shadersPlain = plain;
        if (plain == (_nightSwitchOn != null) && (!plain || Il2.Same(_nightSwitchOn, main)))
            return;
        if (_nightSwitchOn != null)
        {
            _nightSwitchOn.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, _nightOn);
            _nightSwitchOn.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _nightOff);
        }
        _nightSwitchOn = plain ? main : null;
        if (!plain)
            return;
        main.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, _nightOn);
        main.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _nightOff);
        PutFirst(main, CameraEvent.BeforeForwardAlpha, _nightOn!);
        Il2.Once("Eyepieces: the game's shaders draw the frame as with no night vision, but for the lasers.");
    }

    private static void KeepAmbient(bool hold)
    {
        if (!hold && !_ambientHeld)
            return;
        LevelSettings? level = Comfort.Common.Singleton<LevelSettings>.Instance;
        if (level == null)
        {
            _ambientHeld = false;
            return;
        }
        if (!hold)
        {
            _ambientHeld = false;
            NightVisionController? filter = Filter();
            if (filter != null && filter.On)
                level.AmbientType = AmbientType.NightVision;
            return;
        }
        if (level.AmbientType == AmbientType.Default)
            return;
        _ambientHeld = true;
        _ambientSeen = level.AmbientType;
        level.AmbientType = AmbientType.Default;
    }

    private static int _placedFrame = -1;
    private static AmbientType _ambientSeen;

    internal static void OnCameraPostRender(Camera camera, bool main)
    {
        if (main || _hiddenFrom is not null && Il2.Same(camera, _hiddenFrom))
        {
            _hiddenFrom = null;
            ShowDeviceAgain();
        }
    }

    // The part of the frame from one pixel column to another alone: the same picture as the whole projection has there.
    private static Matrix4x4 Narrowed(Matrix4x4 projection, float from, float to, float width)
    {
        float centre = (from + to) / width - 1f, half = (to - from) / width;
        projection.SetRow(0, (projection.GetRow(0) - projection.GetRow(3) * centre) / half);
        return projection;
    }

    private static void ClearBuffers()
    {
        _first?.Clear();
        _motion?.Clear();
    }

    private static Mesh Quad(string name, float bounds)
    {
        Mesh mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
        mesh.vertices = new Il2CppStructArray<Vector3>(new[] { new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(-1f, 1f, 0f) });
        mesh.triangles = new Il2CppStructArray<int>(new[] { 0, 1, 2, 0, 2, 3 });
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * bounds);
        return mesh;
    }

    // Our two buffers first of their events: the goggles' depth is to be there before the game's grass and occlusion, and
    // their motion before what reads it. The game's render stack puts its own back after ours when it adds to them.
    private static void Arrange(Camera main)
    {
        if (_first == null || _motion == null)
        {
            _first = new CommandBuffer { name = "Justachae NVG device ahead of the scene" };
            _motion = new CommandBuffer { name = "Justachae NVG device's motion" };
        }
        if (!Il2.Same(_buffersOn, main))
        {
            if (_buffersOn != null)
            {
                _buffersOn.RemoveCommandBuffer(CameraEvent.BeforeGBuffer, _first);
                _buffersOn.RemoveCommandBuffer(CameraEvent.BeforeImageEffectsOpaque, _motion);
            }
            _buffersOn = main;
            main.AddCommandBuffer(CameraEvent.BeforeGBuffer, _first);
            main.AddCommandBuffer(CameraEvent.BeforeImageEffectsOpaque, _motion);
            _arrangeAt = 0;
        }
        if (Time.frameCount < _arrangeAt)
            return;
        _arrangeAt = Time.frameCount + ArrangeFrames;
        PutFirst(main, CameraEvent.BeforeGBuffer, _first);
        PutFirst(main, CameraEvent.BeforeImageEffectsOpaque, _motion);
    }

    private static void PutFirst(Camera main, CameraEvent at, CommandBuffer ours)
    {
        Il2CppReferenceArray<CommandBuffer> all = main.GetCommandBuffers(at);
        string name = ours.name;
        if (all.Length > 0 && all[0].name == name)
            return;
        main.RemoveCommandBuffers(at);
        main.AddCommandBuffer(at, ours);
        List<string> others = new();
        foreach (CommandBuffer other in all)
        {
            string its = other.name;
            if (its == name)
                continue;
            others.Add(its);
            main.AddCommandBuffer(at, other);
        }
        Il2.Once($"Eyepieces: put first of {at}, before {(others.Count > 0 ? string.Join(", ", others) : "nothing else")}.");
    }

    private static void DrawAhead(Camera main, Vector3 leftShift, Vector3 rightShift, float split)
    {
        Arrange(main);
        CommandBuffer buffer = _first!;
        Material material = _directMaterial!, composite = _binocular!;
        int width = main.pixelWidth, height = main.pixelHeight;
        Matrix4x4 view = main.worldToCameraMatrix, projection = main.projectionMatrix;
        Matrix4x4 turned = view;
        turned.SetColumn(3, new Vector4(0f, 0f, 0f, 1f));
        Vector3 place = main.transform.position;
        float line = Mathf.Clamp(Mathf.Round(split * width), 0f, width);
        Rect whole = new Rect(0f, 0f, width, height);
        for (int side = 0; side < 2; side++)
        {
            buffer.SetGlobalTexture(DirectLens[side], new RenderTargetIdentifier(_lensMaps[side]));
            material.SetMatrix(EyeInvVpIds[side], _eyeInverse);
            material.SetVector(EyeAimIds[side], composite.GetVector(EyeAimIds[side]));
        }
        for (int i = 0; i < TubeAxisIds.Length; i++)
            material.SetVector(TubeAxisIds[i], composite.GetVector(TubeAxisIds[i]));
        material.SetVector(TubeFieldId, composite.GetVector(TubeFieldId));
        material.SetVector(TubeRectId, composite.GetVector(TubeRectId));
        material.SetVector(TubeUpId, composite.GetVector(TubeUpId));
        material.SetFloat(DirectStencilRefId, _stencilRef);
        buffer.SetGlobalFloat(DirectSplit, line <= 0f ? -1f : line >= width ? 2f : line / width);
        buffer.SetGlobalVector(DirectOverId, Vector4.zero);
        buffer.SetGlobalVector(DirectInset, new Vector4(DirectInsetPixels / _outWidth, DirectInsetPixels / _outHeight, 0f, 0f));
        _gBuffer ??= new Il2CppStructArray<RenderTargetIdentifier>(new[]
        {
            new RenderTargetIdentifier(BuiltinRenderTextureType.GBuffer0), new RenderTargetIdentifier(BuiltinRenderTextureType.GBuffer1),
            new RenderTargetIdentifier(BuiltinRenderTextureType.GBuffer2), new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget),
        });
        RenderTargetIdentifier target = new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
        buffer.SetRenderTarget(_gBuffer, target);
        buffer.DrawMesh(_quad, Matrix4x4.identity, material, 0, LensClosePass);
        // From the camera's own place, all of it small numbers.
        buffer.SetGlobalVector(CameraPlaceId, new Vector4(0f, 0f, 0f, 1f));
        int drawn = 0;
        for (int half = 0; half < 2; half++)
        {
            float from = half == 0 ? 0f : line, to = half == 0 ? line : width;
            if (to - from < 1f)
                continue;
            buffer.SetViewport(new Rect(from, 0f, to - from, height));
            buffer.SetViewProjectionMatrices(turned, Narrowed(projection, from, to, width));
            Matrix4x4 fromEye = Matrix4x4.Translate(half == 0 ? -leftShift : -rightShift);
            foreach (Part part in _parts)
            {
                if (!part.Shown)
                    continue;
                part.Renderer.GetPropertyBlock(_block);
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                int count = Mathf.Min(part.Materials.Length, part.Subs);
                for (int s = 0; s < count; s++)
                {
                    if (part.Passes[s] < 0)
                        continue;
                    buffer.DrawMesh(mesh, fromEye * part.FromCamera, part.Materials[s], s, part.Passes[s], _block);
                    drawn++;
                }
            }
        }
        buffer.SetViewport(whole);
        buffer.SetGlobalVector(CameraPlaceId, new Vector4(place.x, place.y, place.z, 1f));
        buffer.SetViewProjectionMatrices(view, projection);
        buffer.DrawMesh(_quad, Matrix4x4.identity, material, 0, LensOpenPass);
        buffer.DrawMesh(_quad, Matrix4x4.identity, material, 0, FirstStencilPass);
        bool motion = (main.depthTextureMode & DepthTextureMode.MotionVectors) != 0;
        if (motion)
            DrawMotion(_motion!, main, view, turned, projection, leftShift, rightShift, line, width, whole);
        else
            _motionFrame = -100;
        if (_drawNoted != _device.Node)
        {
            _drawNoted = _device.Node;
            Plugin.Log?.LogInfo($"Eyepieces: {_device.Node} drawn ahead of the scene, {drawn} pieces, met at {split:0.00} of {width}x{height} (shown at {_outWidth}x{_outHeight}), stencil {_stencilRef:0}, motion {motion}; "
                + $"the lenses {_lensAcross.x * 1000f:0} and {_lensAcross.y * 1000f:0} mm across, {_lensAway * 1000f:0} mm away; " + string.Join(", ", _parts.ConvertAll(p => $"{p.Renderer.name}{(p.Shown ? "" : " (left out)")}")) + ".");
        }
    }

    private static string? _drawNoted;
    private static Matrix4x4 _oldVP;
    private static Vector3 _oldLeft, _oldRight;
    private static int _motionFrame = -100;

    // The goggles' own motion on the screen: they were not in what the camera worked its motion out from, and left to what
    // lies behind they would be smeared by the smoothing over frames.
    private static void DrawMotion(CommandBuffer buffer, Camera main, Matrix4x4 view, Matrix4x4 turned, Matrix4x4 projection, Vector3 leftShift, Vector3 rightShift, float line, int width, Rect whole)
    {
        int frame = Time.frameCount;
        Matrix4x4 nowVP = main.nonJitteredProjectionMatrix * turned;
        bool continued = _motionFrame == frame - 1;
        if (!continued)
        {
            _oldVP = nowVP;
            _oldLeft = leftShift;
            _oldRight = rightShift;
        }
        buffer.SetGlobalMatrix(DirectNowVP, nowVP);
        buffer.SetGlobalMatrix(DirectOldVP, _oldVP);
        buffer.SetRenderTarget(new RenderTargetIdentifier(BuiltinRenderTextureType.MotionVectors));
        for (int half = 0; half < 2; half++)
        {
            float from = half == 0 ? 0f : line, to = half == 0 ? line : width;
            if (to - from < 1f)
                continue;
            buffer.SetViewport(new Rect(from, 0f, to - from, whole.height));
            buffer.SetViewProjectionMatrices(turned, Narrowed(projection, from, to, width));
            Matrix4x4 fromEye = Matrix4x4.Translate(half == 0 ? -leftShift : -rightShift), fromOldEye = Matrix4x4.Translate(half == 0 ? -_oldLeft : -_oldRight);
            foreach (Part part in _parts)
            {
                if (!part.Shown)
                    continue;
                buffer.SetGlobalMatrix(DirectOldM, fromOldEye * (continued && part.OldFrame == frame - 1 ? part.Old : part.FromCamera));
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                int count = Mathf.Min(part.Materials.Length, part.Subs);
                for (int s = 0; s < count; s++)
                {
                    if (part.Passes[s] >= 0)
                        buffer.DrawMesh(mesh, fromEye * part.FromCamera, _directMaterial, s, FirstMotionPass);
                }
            }
        }
        buffer.SetViewProjectionMatrices(view, projection);
        buffer.SetRenderTarget(new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
        foreach (Part part in _parts)
        {
            part.Old = part.FromCamera;
            part.OldFrame = part.Shown ? frame : -1;
        }
        _oldVP = nowVP;
        _oldLeft = leftShift;
        _oldRight = rightShift;
        _motionFrame = frame;
    }

    // The stencil the game leaves under the goggles when it draws them itself (its lights and decals go by it), read once
    // for each pair while they are seen flipped up; until then the value most things on the player have.
    private static float _stencilRef = 128f;
    private static IntPtr _stencilOf;
    private static int _stencilAt = -1000;
    private static bool _stencilWaiting;
    private static Camera? _stencilCamera;
    private static RenderTexture? _stencilSeen;

    private static void ProbeStencil(Camera main)
    {
        if (_stencilWaiting)
        {
            _stencilWaiting = false;
            if (_stencilCamera != null)
                _stencilCamera.RemoveCommandBuffer(CameraEvent.AfterGBuffer, _stencilProbe);
            ReadStencil();
            return;
        }
        if (_body == null || _slot == null || _slot.Pointer == _stencilOf || Time.frameCount - _stencilAt < StencilRetryFrames || !NewCameraSwitch.AtEyes(main))
            return;
        _stencilAt = Time.frameCount;
        int width = main.pixelWidth, height = main.pixelHeight;
        if (_stencilSeen == null || _stencilSeen.width != width || _stencilSeen.height != height)
        {
            Drop(ref _stencilSeen);
            _stencilSeen = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "Justachae NVG stencil seen", filterMode = FilterMode.Point };
        }
        _stencilProbe ??= new CommandBuffer { name = "Justachae NVG stencil of the device" };
        _stencilProbe.Clear();
        _stencilProbe.SetRenderTarget(new RenderTargetIdentifier(_stencilSeen), new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
        _stencilProbe.ClearRenderTarget(false, true, Color.clear);
        for (int bit = 0; bit < 8; bit++)
        {
            foreach (Part part in _parts)
            {
                if (!part.Drawn || part.Skin != null || part.Renderer == null || !part.Object.activeInHierarchy || !part.Renderer.enabled)
                    continue;
                for (int s = 0; s < part.Subs; s++)
                    _stencilProbe.DrawRenderer(part.Renderer, _directMaterial, s, StencilBitsPass + bit);
            }
        }
        _stencilProbe.SetRenderTarget(new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
        main.AddCommandBuffer(CameraEvent.AfterGBuffer, _stencilProbe);
        _stencilCamera = main;
        _stencilWaiting = true;
    }

    private static void ReadStencil()
    {
        if (_stencilSeen == null || _slot == null)
            return;
        RenderTexture? active = RenderTexture.active;
        Texture2D read = new Texture2D(_stencilSeen.width, _stencilSeen.height, TextureFormat.RGBA32, false, true);
        RenderTexture.active = _stencilSeen;
        read.ReadPixels(new Rect(0, 0, _stencilSeen.width, _stencilSeen.height), 0, 0);
        RenderTexture.active = active;
        int[] counts = new int[256];
        Color32[] pixels = read.GetPixels32();   // (copied out whole: one by one across to the game would take long)
        foreach (Color32 c in pixels)
            counts[c.r]++;
        UnityEngine.Object.Destroy(read);
        int best = 0;
        for (int v = 1; v < 256; v++)
        {
            if (counts[v] > counts[best] || best == 0)
                best = v;
        }
        if (counts[best] < 16)
            return;
        _stencilOf = _slot.Pointer;
        _stencilRef = best;
        Drop(ref _stencilSeen);
        Plugin.Log?.LogInfo($"Eyepieces: the game's stencil under {_device.Node} is {best} ({counts[best]} pixels).");
    }

    private static void Drop(ref RenderTexture? texture)
    {
        if (texture is not null && texture != null)
        {
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
        texture = null;
    }
}
