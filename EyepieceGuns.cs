using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// A goggle before one eye, the bare eye aiming: the two eyes' views of the goggle one over the other, and both eyes' guns,
// all in the one frame of the main camera. Each is drawn apart by its own materials into G-buffers of its own and put into
// the camera's after the scene, each pixel one eye's (a chessboard for the two guns), so the scene's lights fall on them as
// on anything else; the bare eye's gun is then taken out of the lit frame, what it covered filled from the goggle eye's
// pixels, and laid over once the eyepieces are drawn (EyepieceBareEye.cs).
// (From NightVisionDirect.cs and TwoEyes.cs for the SPT 5.0.0 line; the shaders are the same.)
internal static partial class NightVisionEyepieces
{
    private const float DirectFar = 2f, DirectDepthRatio = 2e5f;
    private static float DirectNear => Mathf.Max(EyeNear, DirectFar / DirectDepthRatio);
    private const int InsertPass = 0, SurfacePass = 1, EvenPass = 2, MotionPass = 3, GunInsertPass = 13, GunSurfacePass = 14, GunLensPass = 15, GunWhichPass = 16,
        GunMotionPass = 17, BareMotionPass = 18, BareMotionFromNextPass = 21;
    private const int LensSolidPass = 1, GunAndLensPass = 2, BareViewPass = 3, GoggleViewPass = 4, GoggleFillPass = 5, DepthWeighPass = 7, DepthPullPass = 8, BareGatherPass = 9, GunBlurPass = 10;

    private static readonly int[][] DirectSides = { Ids("_DirectL0", "_DirectL1", "_DirectL2", "_DirectL3"), Ids("_DirectR0", "_DirectR1", "_DirectR2", "_DirectR3") };
    private static readonly int[] DirectSideDepth = Ids("_DirectLD", "_DirectRD"), DirectGlass = Ids("_DirectGlass0", "_DirectGlass1");
    // The guns: 0 the bare eye's, 1 the goggle eye's.
    private static readonly int[][] DirectGuns = { Ids("_DirectG0", "_DirectG1", "_DirectG2", "_DirectG3"), Ids("_DirectH0", "_DirectH1", "_DirectH2", "_DirectH3") };
    private static readonly int[] DirectGunDepth = Ids("_DirectGD", "_DirectHD");
    private static readonly int DirectPlanes = Shader.PropertyToID("_DirectPlanes"), DirectStrip = Shader.PropertyToID("_DirectStrip"), DirectOnceId = Shader.PropertyToID("_DirectOnce"), DirectSizeId = Shader.PropertyToID("_DirectSize"),
        DirectSeeThroughId = Shader.PropertyToID("_DirectSeeThrough"), DirectBareRightId = Shader.PropertyToID("_DirectBareRight"), DirectHalf = Shader.PropertyToID("_DirectHalf"), DirectOldMSame = Shader.PropertyToID("_DirectOldMSame"),
        DirectLitNow = Shader.PropertyToID("_DirectLitNow"), DirectTexel = Shader.PropertyToID("_DirectTexel"), DirectGunShownId = Shader.PropertyToID("_DirectGunShown"), DirectGoggleShownId = Shader.PropertyToID("_DirectGoggleShown"),
        DirectBareAimsId = Shader.PropertyToID("_DirectBareAims"), DirectGunLensId = Shader.PropertyToID("_DirectGunLens"), DirectGunTexelId = Shader.PropertyToID("_DirectGunTexel"), GunWhichId = Shader.PropertyToID("_GunWhich"),
        GunMotionCopyId = Shader.PropertyToID("_GunMotionCopy"), ApartTempId = Shader.PropertyToID("_JustachaeGunsApart"), GunTexelId = Shader.PropertyToID("_GunTexel"), GoggleShareId = Shader.PropertyToID("_GoggleShare"),
        BareHistoryId = Shader.PropertyToID("_BareHistory"), BareMotionId = Shader.PropertyToID("_BareMotion"), BareHistoryOnId = Shader.PropertyToID("_BareHistoryOn"), CameraDepthId = Shader.PropertyToID("_CameraDepthTexture");

    private static readonly RenderTextureFormat[] DirectFormats = { RenderTextureFormat.ARGB32, RenderTextureFormat.ARGB32, RenderTextureFormat.ARGB2101010, RenderTextureFormat.DefaultHDR };

    // Four sets of G-buffers with their depth: the goggle from the left eye's half and the right's, the bare eye's gun, the
    // goggle eye's gun. Kept while a goggle before one eye is in use, let go with it (some hundred megabytes).
    private static readonly RenderTexture?[][] _sets = { new RenderTexture?[5], new RenderTexture?[5], new RenderTexture?[5], new RenderTexture?[5] };
    private static readonly Il2CppStructArray<RenderTargetIdentifier>?[] _setTargets = new Il2CppStructArray<RenderTargetIdentifier>?[4];
    private static readonly RenderTexture?[] _kept = new RenderTexture?[16];
    private const int WhichAt = 0, LensMaskAt = 1, BareMotionAt = 2, BareViewAt = 3, GatheredAt = 4, FillAt = 6, DepthFillAt = 7, GoggleDepthAt = 8, LayerAt = 9, DoneAt = 10, MarkedAt = 11, MarkAt = 12;

    private static CommandBuffer? _insert, _again, _even, _apart;
    private static Camera? _laidOn;
    private static int _laidArrangeAt, _laidFrame = -100;
    private static bool _laid;                        // the two eyes' views laid over each other this frame
    private static bool _gunsDrawn;                   // and their guns
    private static TwoEyes.DeviceBlend _blend;
    private static bool _goggleEyeRight;
    private static Il2CppStructArray<RenderTargetIdentifier>? _surface;
    private static string? _laidNoted;

    internal static bool OneEyeOnly => _body is not null && (_device.Monocular || PodMonocular(out _, out _)) && ImageReady && (Active || BinocularOn);

    private static RenderTexture Keep(RenderTexture?[] kept, int at, int width, int height, int depth, RenderTextureFormat format, string name, bool srgb = false, bool mips = false, FilterMode filter = FilterMode.Point)
    {
        RenderTexture? texture = kept[at];
        if (texture is not null && texture != null && texture.width == width && texture.height == height)
            return texture;
        Drop(ref kept[at]);
        texture = new RenderTexture(width, height, depth, format, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear)
            { name = "Justachae " + name, filterMode = filter, hideFlags = HideFlags.DontSave, useMipMap = mips, autoGenerateMips = false };
        texture.Create();
        kept[at] = texture;
        return texture;
    }

    private static RenderTargetIdentifier Of(RenderTexture texture) => new(texture);
    private static RenderTargetIdentifier Of(BuiltinRenderTextureType type) => new(type);

    private static void SetTargets(CommandBuffer buffer, int set, int width, int height, string name)
    {
        bool made = _setTargets[set] == null || _sets[set][0] is not RenderTexture first || first == null || first.width != width || first.height != height;
        for (int t = 0; t < 4; t++)
            Keep(_sets[set], t, width, height, 0, DirectFormats[t], name + " " + t, srgb: t < 2);
        RenderTexture depth = Keep(_sets[set], 4, width, height, 32, RenderTextureFormat.Depth, name + " depth");
        if (made)
            _setTargets[set] = new Il2CppStructArray<RenderTargetIdentifier>(new[] { Of(_sets[set][0]!), Of(_sets[set][1]!), Of(_sets[set][2]!), Of(_sets[set][3]!) });
        buffer.SetRenderTarget(_setTargets[set], Of(depth));
        buffer.ClearRenderTarget(true, true, Color.clear);
    }

    private static void GiveSet(CommandBuffer buffer, int set, int[] ids, int depthId)
    {
        for (int t = 0; t < 4; t++)
            buffer.SetGlobalTexture(ids[t], Of(_sets[set][t]!));
        buffer.SetGlobalTexture(depthId, Of(_sets[set][4]!));
    }

    private static void ReleaseLaid()
    {
        for (int set = 0; set < 4; set++)
        {
            for (int t = 0; t < 5; t++)
                Drop(ref _sets[set][t]);
            _setTargets[set] = null;
        }
        for (int i = 0; i < _kept.Length; i++)
            Drop(ref _kept[i]);
        _laid = _gunsDrawn = false;
        _gatheredFrame = _gunMotionFrame = -100;
        TwoEyes.Release();
    }

    private static void ClearLaid()
    {
        _insert?.Clear();
        _again?.Clear();
        _even?.Clear();
        _apart?.Clear();
        _laid = _gunsDrawn = false;
    }

    // Ours last before the lights and last of the opaque effects (the decals are done by then), and first after the
    // transparent things or anywhere else it makes no difference. Put on again as each aim starts, and now and then.
    private static void ArrangeLaid(Camera main)
    {
        if (_insert == null || _again == null || _even == null || _apart == null)
        {
            _insert = new CommandBuffer { name = "Justachae NVG two eyes' views put in" };
            _again = new CommandBuffer { name = "Justachae NVG two eyes' views after the decals" };
            _even = new CommandBuffer { name = "Justachae NVG two eyes' views evened" };
            _apart = new CommandBuffer { name = "Justachae NVG bare eye's gun taken apart" };
        }
        bool same = Il2.Same(_laidOn, main);
        if (same && _laidFrame == Time.frameCount - 1 && Time.frameCount < _laidArrangeAt)
            return;
        _laidArrangeAt = Time.frameCount + ArrangeFrames;
        if (_laidOn is not null && _laidOn != null)
        {
            _laidOn.RemoveCommandBuffer(CameraEvent.AfterGBuffer, _insert);
            _laidOn.RemoveCommandBuffer(CameraEvent.BeforeLighting, _again);
            _laidOn.RemoveCommandBuffer(CameraEvent.AfterImageEffectsOpaque, _even);
            _laidOn.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _apart);
        }
        main.AddCommandBuffer(CameraEvent.AfterGBuffer, _insert);
        main.AddCommandBuffer(CameraEvent.BeforeLighting, _again);
        main.AddCommandBuffer(CameraEvent.AfterImageEffectsOpaque, _even);
        main.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _apart);
        _laidOn = main;
    }

    private static void DrawLaid(Camera main, Vector3 leftShift, Vector3 rightShift, float split)
    {
        Arrange(main);
        ArrangeLaid(main);
        CommandBuffer buffer = _insert!;
        Material material = _directMaterial!, composite = _binocular!;
        int width = main.pixelWidth, height = main.pixelHeight;
        Quaternion turn = main.transform.rotation;
        Vector3 place = main.transform.position;
        Matrix4x4 view = main.worldToCameraMatrix, projection = main.projectionMatrix;
        Matrix4x4 turned = view;
        turned.SetColumn(3, new Vector4(0f, 0f, 0f, 1f));
        // The main camera's view with a near plane of the goggle's own, to a far plane past all of it.
        float near = DirectNear;
        Matrix4x4 close = Planes(projection, near, DirectFar);
        // (The bare eye's gun without the camera's jitter: it is laid over after the frame is smoothed over frames.)
        Matrix4x4 closeSteady = Planes(main.nonJitteredProjectionMatrix, near, DirectFar);
        RenderTargetIdentifier target = Of(BuiltinRenderTextureType.CameraTarget);

        buffer.SetGlobalVector(DirectPlanes, new Vector4(1f / near, 1f / DirectFar, 1f / main.nearClipPlane, 1f / main.farClipPlane));
        buffer.SetGlobalFloat(DirectOnceId, 0f);
        buffer.SetGlobalVector(DirectSizeId, new Vector4(width, height, 0f, 0f));
        buffer.SetGlobalFloat(DirectSplit, split);
        buffer.SetGlobalFloat(DirectStrip, Overscan);
        buffer.SetGlobalFloat(DirectSeeThroughId, 0f);
        buffer.SetGlobalVector(DirectOverId, new Vector4(_blend.Mix, _blend.GoggleShare, _blend.BareShare, _blend.BareBeforePicture));
        buffer.SetGlobalFloat(DirectBareRightId, _goggleEyeRight ? 0f : 1f);
        buffer.SetGlobalVector(DirectInset, new Vector4(DirectInsetPixels / _outWidth, DirectInsetPixels / _outHeight, 0f, 0f));
        for (int side = 0; side < 2; side++)
        {
            buffer.SetGlobalTexture(DirectLens[side], Of(_lensMaps[side]!));
            buffer.SetGlobalTexture(DirectGlass[side], Of(_glassMaps[side]!));
        }
        GiveFields(material, composite);

        // From the eye's own place, all of it small numbers.
        buffer.SetGlobalVector(CameraPlaceId, new Vector4(0f, 0f, 0f, 1f));
        int drawn = 0, unseen = GoggleViewUnseen ? (_goggleEyeRight ? 1 : 0) : -1;   // (that side's targets only cleared)
        for (int half = 0; half < 2; half++)
        {
            SetTargets(buffer, half, width, height, half == 0 ? "NVG device left" : "NVG device right");
            buffer.SetViewProjectionMatrices(turned, close);
            foreach (Part part in _parts)
            {
                if (!part.Shown || half == unseen)
                    continue;
                Matrix4x4 fromEye = Matrix4x4.Translate(-PieceShift(part, half, leftShift, rightShift));
                part.Renderer.GetPropertyBlock(_block);
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                int count = Mathf.Min(part.Materials.Length, part.Subs);
                for (int s = 0; s < count; s++)
                {
                    if (part.Passes[s] < 0 || part.Materials[s] == null)
                        continue;
                    buffer.DrawMesh(mesh, fromEye * part.FromCamera, part.Materials[s], s, part.Passes[s], _block);
                    drawn++;
                }
            }
            GiveSet(buffer, half, DirectSides[half], DirectSideDepth[half]);
        }

        bool guns = TwoEyes.GunHere(turn, out Vector3 bareShift, out Vector3 goggleShift);
        int gunDrawn = guns ? DrawGuns(buffer, place, turned, close, closeSteady, bareShift, goggleShift, width, height) : 0;
        guns &= gunDrawn > 0;
        buffer.SetGlobalFloat(DirectGunShownId, guns ? 0.5f : 0f);
        buffer.SetGlobalFloat(DirectGoggleShownId, guns && TwoEyes.GoggleGunSeen ? 1f : 0f);
        buffer.SetGlobalFloat(DirectBareAimsId, guns ? 1f : 0f);

        buffer.SetGlobalVector(CameraPlaceId, new Vector4(place.x, place.y, place.z, 1f));
        buffer.SetRenderTarget(MainGBuffer, target);
        buffer.SetViewProjectionMatrices(view, projection);
        buffer.DrawMesh(_quad, Matrix4x4.identity, material, 0, InsertPass);
        if (guns)
        {
            buffer.DrawMesh(_quad, Matrix4x4.identity, material, 0, GunInsertPass);
            RenderTexture which = Keep(_kept, WhichAt, width, height, 0, RenderTextureFormat.R8, "NVG which eye's gun");
            buffer.SetRenderTarget(Of(which));
            buffer.ClearRenderTarget(false, true, Color.clear);
            buffer.DrawMesh(_quad, Matrix4x4.identity, material, 0, GunWhichPass);
            buffer.SetGlobalTexture(GunWhichId, Of(which));
            buffer.SetRenderTarget(MainGBuffer, target);
        }

        // After the decals, which are thrown on whatever the depth holds.
        _surface ??= new Il2CppStructArray<RenderTargetIdentifier>(new[] { Of(BuiltinRenderTextureType.GBuffer0), Of(BuiltinRenderTextureType.GBuffer1), Of(BuiltinRenderTextureType.GBuffer2) });
        _again!.SetRenderTarget(_surface, target);
        _again.DrawMesh(_quad, Matrix4x4.identity, material, 0, SurfacePass);
        if (guns)
            _again.DrawMesh(_quad, Matrix4x4.identity, material, 0, GunSurfacePass);
        _again.SetRenderTarget(target);

        bool motion = (main.depthTextureMode & DepthTextureMode.MotionVectors) != 0;
        if (motion)
            LaidMotion(_motion!, main, view, turned, projection, close, leftShift, rightShift);
        else
            _motionFrame = -100;
        if (guns)
            GunMotion(_motion!, main, view, turned, projection, close, closeSteady, bareShift, goggleShift, motion, width, height);

        // Once all is lit: a view seen through, kept at some pixels and left out at others, evened.
        _even!.SetGlobalVector(DirectTexel, new Vector4(1f / width, 1f / height, 0f, 0f));
        _even.GetTemporaryRT(DirectLitNow, width, height, 0, FilterMode.Point, RenderTextureFormat.DefaultHDR);
        _even.Blit(target, new RenderTargetIdentifier(DirectLitNow));
        _even.SetGlobalTexture(DirectLitNow, new RenderTargetIdentifier(DirectLitNow));
        _even.SetRenderTarget(target);
        _even.DrawMesh(_quad, Matrix4x4.identity, material, 0, EvenPass);
        _even.ReleaseTemporaryRT(DirectLitNow);

        if (guns)
            TakeApart(_apart!, view, turned, projection, close, closeSteady, bareShift, goggleShift, place, width, height);
        _laid = true;
        _gunsDrawn = guns;
        _laidFrame = Time.frameCount;
        string note = guns ? "guns" : "no guns";
        if (_laidNoted != note)
        {
            _laidNoted = note;
            Plugin.Log?.LogInfo($"Two eyes: the two views laid over each other ({TwoEyes.State}); {drawn} pieces of {_device.Node} twice over, {gunDrawn} of the guns; mixed {_blend.Mix:0.00}, goggle {_blend.GoggleShare:0.00}, bare {_blend.BareShare:0.00}; "
                + $"left eye {Vector3.Dot(leftShift, turn * Vector3.right) * 1000f:0} mm, right eye {Vector3.Dot(rightShift, turn * Vector3.right) * 1000f:0} mm off the camera, the bare eye's gun {Vector3.Dot(bareShift, turn * Vector3.right) * 1000f:0}, the goggle's {Vector3.Dot(goggleShift, turn * Vector3.right) * 1000f:0}; motion {motion}, {width}x{height}.");
        }
    }

    // What the composite works out what is open by, for the goggle's own shader.
    private static void GiveFields(Material material, Material composite)
    {
        for (int side = 0; side < 2; side++)
        {
            material.SetMatrix(EyeInvVpIds[side], _eyeInverse);
            material.SetVector(EyeAimIds[side], composite.GetVector(EyeAimIds[side]));
        }
        for (int i = 0; i < TubeAxisIds.Length; i++)
            material.SetVector(TubeAxisIds[i], composite.GetVector(TubeAxisIds[i]));
        material.SetVector(TubeFieldId, composite.GetVector(TubeFieldId));
        material.SetVector(TubeRectId, composite.GetVector(TubeRectId));
        material.SetVector(TubeUpId, composite.GetVector(TubeUpId));
        material.SetFloat(DirectStencilRefId, _stencilRef);
    }

    // Both eyes' guns, each into G-buffers of its own.
    private static int DrawGuns(CommandBuffer buffer, Vector3 place, Matrix4x4 turned, Matrix4x4 close, Matrix4x4 closeSteady, Vector3 bareShift, Vector3 goggleShift, int width, int height)
    {
        int drawn = 0;
        for (int eye = 0; eye < 2; eye++)
        {
            SetTargets(buffer, 2 + eye, width, height, eye == 0 ? "NVG bare eye's gun" : "NVG goggle eye's gun");
            buffer.SetViewProjectionMatrices(turned, eye == 0 ? closeSteady : close);
            Matrix4x4 fromEye = Matrix4x4.Translate(eye == 0 ? -bareShift : -goggleShift);
            foreach (TwoEyes.GunPart part in TwoEyes.Gun)
            {
                if (!part.Shown)
                    continue;
                int count = Mathf.Min(part.Materials.Length, part.Subs);
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                bool read = false;
                for (int s = 0; s < count; s++)
                {
                    if (part.Solid[s] < 0 || part.Materials[s] == null)
                        continue;
                    if (!read)
                        part.Renderer.GetPropertyBlock(_block);
                    read = true;
                    buffer.DrawMesh(mesh, fromEye * part.FromCamera, part.Materials[s], s, part.Solid[s], _block);
                    drawn++;
                }
            }
            GiveSet(buffer, 2 + eye, DirectGuns[eye], DirectGunDepth[eye]);
        }
        // The aimed sight's lens on the bare eye's gun: the gun left out there, so the frame keeps what lies behind it.
        RenderTexture lensMask = Keep(_kept, LensMaskAt, width, height, 0, RenderTextureFormat.R8, "NVG gun's sight lens");
        buffer.SetRenderTarget(Of(lensMask), Of(_sets[2][4]!));
        buffer.ClearRenderTarget(false, true, Color.clear);
        Renderer? lens = OpticPicture.LensNow;
        Mesh? glass = lens != null ? lens.GetComponent<MeshFilter>()?.sharedMesh : null;
        if (glass != null)
        {
            buffer.SetViewProjectionMatrices(turned, closeSteady);
            Matrix4x4 at = Matrix4x4.Translate(-bareShift - place) * lens!.localToWorldMatrix;
            for (int s = 0; s < glass.subMeshCount; s++)
                buffer.DrawMesh(glass, at, _directMaterial, s, GunLensPass);
        }
        buffer.SetGlobalTexture(DirectGunLensId, Of(lensMask));
        buffer.SetGlobalVector(DirectGunTexelId, new Vector4(1f / width, 1f / height, 0f, 0f));
        return drawn;
    }

    // The goggle's motion on the screen, in both its views (as DrawMotion for one drawn ahead of the scene).
    private static void LaidMotion(CommandBuffer buffer, Camera main, Matrix4x4 view, Matrix4x4 turned, Matrix4x4 projection, Matrix4x4 close, Vector3 leftShift, Vector3 rightShift)
    {
        int frame = Time.frameCount;
        Matrix4x4 nowVP = main.nonJitteredProjectionMatrix * turned;
        bool continued = _motionFrame == frame - 1;
        if (!continued)
            _oldVP = nowVP;
        buffer.SetViewProjectionMatrices(turned, close);
        buffer.SetGlobalMatrix(DirectNowVP, nowVP);
        buffer.SetGlobalMatrix(DirectOldVP, _oldVP);
        buffer.SetRenderTarget(Of(BuiltinRenderTextureType.MotionVectors));
        int unseen = GoggleViewUnseen ? (_goggleEyeRight ? 1 : 0) : -1;
        for (int half = 0; half < 2; half++)
        {
            buffer.SetGlobalFloat(DirectHalf, half);
            foreach (Part part in _parts)
            {
                if (!part.Shown)
                    continue;
                Vector3 shift = PieceShift(part, half, leftShift, rightShift);
                bool known = continued && part.OldFrame == frame - 1;
                Matrix4x4 fromEye = Matrix4x4.Translate(-shift), old = known ? part.Old : part.FromCamera;
                buffer.SetGlobalMatrix(DirectOldM, Matrix4x4.Translate(known ? -part.OldShift[half] : -shift) * old);
                part.OldShift[half] = shift;
                if (half == unseen)
                    continue;
                buffer.SetGlobalMatrix(DirectOldMSame, fromEye * old);
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                for (int s = 0; s < Mathf.Min(part.Materials.Length, part.Subs); s++)
                {
                    if (part.Passes[s] >= 0)
                        buffer.DrawMesh(mesh, fromEye * part.FromCamera, _directMaterial, s, MotionPass);
                }
            }
        }
        buffer.SetViewProjectionMatrices(view, projection);
        buffer.SetRenderTarget(Of(BuiltinRenderTextureType.CameraTarget));
        foreach (Part part in _parts)
        {
            part.Old = part.FromCamera;
            part.OldFrame = part.Shown ? frame : -1;
        }
        _oldVP = nowVP;
        _motionFrame = frame;
    }

    private static Matrix4x4 _gunOldVP;
    private static Vector3 _bareOld, _goggleOld;
    private static int _gunMotionFrame = -100;

    private static void GunMotion(CommandBuffer buffer, Camera main, Matrix4x4 view, Matrix4x4 turned, Matrix4x4 projection, Matrix4x4 close, Matrix4x4 closeSteady, Vector3 bareShift, Vector3 goggleShift, bool cameras, int width, int height)
    {
        int frame = Time.frameCount;
        Matrix4x4 nowVP = main.nonJitteredProjectionMatrix * turned;
        bool continued = _gunMotionFrame == frame - 1;
        if (!continued)
        {
            _gunOldVP = nowVP;
            _bareOld = bareShift;
            _goggleOld = goggleShift;
        }
        buffer.SetGlobalMatrix(DirectNowVP, nowVP);
        buffer.SetGlobalMatrix(DirectOldVP, _gunOldVP);
        // The bare eye's gun's into a target of its own (its picture is gathered over frames by it), the goggle eye's into the camera's.
        RenderTexture bare = Keep(_kept, BareMotionAt, width, height, 0, RenderTextureFormat.RGHalf, "NVG bare eye's gun motion");
        for (int eye = 0; eye < (cameras ? 2 : 1); eye++)
        {
            buffer.SetRenderTarget(eye == 0 ? Of(bare) : Of(BuiltinRenderTextureType.MotionVectors));
            if (eye == 0)
                buffer.ClearRenderTarget(false, true, Color.clear);
            buffer.SetViewProjectionMatrices(turned, eye == 0 ? closeSteady : close);
            Matrix4x4 fromEye = Matrix4x4.Translate(eye == 0 ? -bareShift : -goggleShift), fromOldEye = Matrix4x4.Translate(eye == 0 ? -_bareOld : -_goggleOld);
            foreach (TwoEyes.GunPart part in TwoEyes.Gun)
            {
                if (!part.Shown)
                    continue;
                buffer.SetGlobalMatrix(DirectOldM, fromOldEye * (continued && part.OldFrame == frame - 1 ? part.Old : part.FromCamera));
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                for (int s = 0; s < Mathf.Min(part.Materials.Length, part.Subs); s++)
                {
                    if (part.Solid[s] >= 0)
                        buffer.DrawMesh(mesh, fromEye * part.FromCamera, _directMaterial, s, eye == 0 ? BareMotionPass : GunMotionPass);
                }
            }
        }
        buffer.SetViewProjectionMatrices(view, projection);
        if (cameras)
        {
            // The pixels given the bare eye's gun show what the goggle eye sees: the motion of the pixel next to them.
            RenderTargetIdentifier copy = new RenderTargetIdentifier(GunMotionCopyId), motion = Of(BuiltinRenderTextureType.MotionVectors);
            buffer.GetTemporaryRT(GunMotionCopyId, width, height, 0, FilterMode.Point, RenderTextureFormat.RGHalf);
            buffer.Blit(motion, copy);
            buffer.SetGlobalTexture(GunMotionCopyId, copy);
            buffer.SetRenderTarget(motion);
            buffer.DrawMesh(_quad, Matrix4x4.identity, _directMaterial, 0, BareMotionFromNextPass);
            buffer.ReleaseTemporaryRT(GunMotionCopyId);
        }
        buffer.SetRenderTarget(Of(BuiltinRenderTextureType.CameraTarget));
        foreach (TwoEyes.GunPart part in TwoEyes.Gun)
        {
            part.Old = part.FromCamera;
            part.OldFrame = part.Shown ? frame : -1;
        }
        _gunOldVP = nowVP;
        _bareOld = bareShift;
        _goggleOld = goggleShift;
        _gunMotionFrame = frame;
    }

    private static int _gatheredFrame = -100;
    private static RenderTexture? _bareNow;

    // All drawn, before the frame is smoothed and scaled up: the bare eye's gun taken out and gathered over frames; the frame
    // left as the goggle's eye sees it, and its depth alike; then the guns' see-through parts, each eye's with its gun.
    private static void TakeApart(CommandBuffer buffer, Matrix4x4 view, Matrix4x4 turned, Matrix4x4 projection, Matrix4x4 close, Matrix4x4 closeSteady, Vector3 bareShift, Vector3 goggleShift, Vector3 place, int width, int height)
    {
        Material tube = _tube!;
        int at = Time.frameCount & 1;
        RenderTargetIdentifier target = Of(BuiltinRenderTextureType.CameraTarget), whole = new RenderTargetIdentifier(ApartTempId);
        RenderTexture bareView = Keep(_kept, BareViewAt, width, height, 0, RenderTextureFormat.ARGBHalf, "bare eye's gun", filter: FilterMode.Bilinear);
        RenderTexture? last = _kept[GatheredAt + 1 - at];
        bool history = last is not null && last != null && last.width == width && last.height == height && _gatheredFrame == Time.frameCount - 1;
        RenderTexture gathered = Keep(_kept, GatheredAt + at, width, height, 0, RenderTextureFormat.ARGBHalf, "bare eye's gun gathered " + at, filter: FilterMode.Bilinear);
        buffer.SetGlobalVector(GunTexelId, new Vector4(1f / width, 1f / height, width, height));
        buffer.SetGlobalFloat(GoggleShareId, TwoEyes.GoggleGunShareNow);
        buffer.GetTemporaryRT(ApartTempId, width, height, 0, FilterMode.Point, RenderTextureFormat.DefaultHDR);
        buffer.Blit(target, whole);
        buffer.Blit(whole, Of(bareView), tube, BareViewPass);
        buffer.SetGlobalTexture(BareHistoryId, history ? Of(last!) : new RenderTargetIdentifier(Texture2D.blackTexture));
        buffer.SetGlobalTexture(BareMotionId, Of(_kept[BareMotionAt]!));
        buffer.SetGlobalFloat(BareHistoryOnId, history ? 1f : 0f);
        buffer.Blit(Of(bareView), Of(gathered), tube, BareGatherPass);
        _bareNow = gathered;
        _gatheredFrame = Time.frameCount;
        RenderTexture fill = Keep(_kept, FillAt, width, height, 0, RenderTextureFormat.ARGBHalf, "goggle eye's frame to fill", mips: true, filter: FilterMode.Bilinear);
        buffer.Blit(whole, Of(fill), tube, GoggleViewPass);
        buffer.GenerateMips(Of(fill));
        buffer.Blit(Of(fill), target, tube, GoggleFillPass);
        RenderTexture depthFill = Keep(_kept, DepthFillAt, width, height, 0, RenderTextureFormat.RGFloat, "goggle eye's depth to fill", mips: true, filter: FilterMode.Bilinear);
        RenderTexture depth = Keep(_kept, GoggleDepthAt, width, height, 0, RenderTextureFormat.RFloat, "goggle eye's depth");
        buffer.Blit(whole, Of(depthFill), tube, DepthWeighPass);
        buffer.GenerateMips(Of(depthFill));
        buffer.Blit(Of(depthFill), Of(depth), tube, DepthPullPass);
        buffer.ReleaseTemporaryRT(ApartTempId);

        // The guns' see-through parts and small fittings with no G-buffer pass: the bare eye's into its gun's own picture, by its
        // gun's own depth; the goggle eye's into the frame.
        buffer.SetGlobalVector(CameraPlaceId, new Vector4(0f, 0f, 0f, 1f));
        for (int eye = 0; eye < 2; eye++)
        {
            if (eye == 1 && TwoEyes.Lead > 0.5f)
                break;
            if (eye == 0)
                buffer.SetRenderTarget(Of(gathered), Of(_sets[2][4]!));
            else
                buffer.SetRenderTarget(target);
            buffer.SetViewProjectionMatrices(turned, eye == 0 ? closeSteady : projection);
            Matrix4x4 fromEye = Matrix4x4.Translate(eye == 0 ? -bareShift : -goggleShift);
            foreach (TwoEyes.GunPart part in TwoEyes.Gun)
            {
                if (!part.Shown)
                    continue;
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                for (int s = 0; s < Mathf.Min(part.Materials.Length, part.Subs); s++)
                {
                    if (part.See[s] < 0 || eye == 0 && part.Glass[s] || part.Materials[s] == null)
                        continue;
                    part.Renderer.GetPropertyBlock(_block);
                    buffer.DrawMesh(mesh, fromEye * part.FromCamera, part.Materials[s], s, part.See[s], _block);
                }
            }
        }
        buffer.SetGlobalVector(CameraPlaceId, new Vector4(place.x, place.y, place.z, 1f));
        buffer.SetViewProjectionMatrices(view, projection);
        buffer.SetRenderTarget(target);

        // From here on the depth all that follows reads is the goggle eye's too (the upscaler above all): by its name, and,
        // where the camera keeps it as a picture of its own, in it as well: the game's upscaler asks for that one.
        if (DepthIsPicture())
            buffer.Blit(Of(depth), Of(BuiltinRenderTextureType.ResolvedDepth));
        buffer.SetGlobalTexture(CameraDepthId, Of(depth));
        buffer.SetRenderTarget(target);
    }

    private static int _depthKind = -1, _drawnWidth, _drawnHeight;   // (the size the camera draws at)

    private static bool DepthIsPicture() => _depthKind == 1;

    // How the camera keeps its depth, read once it has rendered: before that the name still stands for another camera's
    // (dev.15 read a 1024x512 one of a shadow's there and took it for this one).
    private static void NoteDepth()
    {
        if (_depthKind >= 0 || _eyesFrame != Time.frameCount)
            return;
        RenderTexture? depth = Shader.GetGlobalTexture("_CameraDepthTexture")?.TryCast<RenderTexture>();
        if (depth == null || Il2.Same(depth, _kept[GoggleDepthAt]))
            return;
        if (depth.width != _drawnWidth || depth.height != _drawnHeight)
        {
            Il2.Once($"Eyepieces: the depth by its name after the camera is {depth.format} {depth.width}x{depth.height}, the camera draws {_drawnWidth}x{_drawnHeight}: not its own.");
            return;
        }
        _depthKind = depth.format == RenderTextureFormat.RFloat ? 1 : 0;
        Plugin.Log?.LogInfo($"Eyepieces: the camera's depth is kept as {depth.format} {depth.width}x{depth.height}; with both eyes' views the upscaler is {(_depthKind == 1 ? "given the goggle eye's" : "left with the camera's own")}.");
    }
}
