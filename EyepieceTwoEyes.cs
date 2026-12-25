using System;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP.Configuration;
using EFT;
using EFT.Visual;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// A goggle before one eye only (the PVS-14, or a PVS-31A with one eyepiece swung up on its pod), seen with both eyes. As the user set it out, 2026-11-15 to 18.
//
// The camera: where it is for any goggle while not aiming. Aiming, it goes over to an eye, as with any goggle: with the
// goggle's eye aiming, to that eye; with the bare eye aiming, to the eye that leads (BareLeads): the goggle's or the bare
// one (CameraPosition, AimAcross).
//
// The goggle's eye leading, the bare eye's gun, drawn from that eye, is laid half seen through over the goggle's picture
// (EyepieceGuns.cs draws both guns, EyepieceBareEye.cs lays the bare eye's view over).
// (From TwoEyes.cs for the SPT 5.0.0 line; how much of each thing is seen is in TwoEyesBlend.cs, as it was.)
internal static partial class TwoEyes
{
    internal static bool Now => NightVisionEyepieces.OneEyeOnly;

    // How much the aiming eye is the bare one, 0 to 1 (it goes over as the gun changes shoulders).
    // (And as far as the other eyepiece has swung off it, where there are two.)
    internal static float BareAimShare => Now ? BareSide * NightVisionEyepieces.OneEyeShare : 0f;
    private static float BareSide => Mathf.Clamp01(0.5f + 0.5f * CameraPosition.AimSide * Mathf.Sign(BareEye));

    // Which eye aims (_shareBare: 1 the bare eye), and how far the aim has come up (_aim, 0 to 1).
    private static float _shareBare, _aim;
    // (As the aim is let go, over a fifth of a second (_handed) the goggle eye's gun comes to where the bare eye's is and
    // the bare eye's fades from over it; then the game's own gun, in that same place.)
    private static bool BareAimsAny => _shareBare > 0.5f && _aim > 0.001f && !(CameraPosition.AimLeaving && _handed >= 1f);
    // The bare eye aims AND something of the goggle's eye is laid with it (the goggle's eye leading, or on the way from one
    // to the other): only then are the guns drawn here. The bare eye leading, the gun is the game's own.
    internal static bool BareAims => BareAimsAny && _lead < 0.999f;
    private static float _handed;
    private const float HandSeconds = 0.2f;
    private static float Handed => Mathf.SmoothStep(0f, 1f, _handed);
    // Which eye leads while the bare eye aims: false the goggle's, true the bare eye. _lead follows it over a quarter second
    // (_chosen), and the goggles' flip: up, there is the bare eye's view alone; over the first half of their way down it goes
    // over to the goggle's eye, and back over the last half of their way up, as with the key. (Up to 3.0.0-dev.18, as in 2.x
    // since 1.9.44, the camera went from eye to eye in one frame there: "还是没有过渡，直接跳过去的", the user's, 2026-12-24.)
    internal static bool BareLeads;
    private static float _lead = 1f, _chosen;
    internal static float Lead => _lead;
    internal static KeyboardShortcut LeadKey = new(KeyCode.Slash);

    // Each frame, the camera's way over to the aiming eye known (CameraPosition.UpdateAimEye).
    internal static void Update()
    {
        bool now = Now;
        _shareBare = now ? BareSide : 0f;
        // (Out and back by how far the gun has come over to the bare eye's shoulder as well: up to 3.0.0-dev.17, as in 2.x, the
        // second gun stood there at half and both had jumped apart from one frame to the next, halfway through the change.)
        _aim = now ? CameraPosition.ViewAimed * NightVisionEyepieces.OneEyeShare * Mathf.SmoothStep(0f, 1f, 2f * _shareBare - 1f) : 0f;
        if (now && BareAimsAny && LeadKey.IsDown())
        {
            BareLeads = !BareLeads;
            Plugin.Log?.LogInfo($"Two eyes: the {(BareLeads ? "bare eye" : "goggle's eye")} leads from now on.");
        }
        _chosen = Mathf.MoveTowards(_chosen, BareLeads ? 1f : 0f, Time.deltaTime * 4f);
        float before = _lead;
        _lead = 1f - (1f - _chosen) * (now ? Mathf.SmoothStep(0f, 1f, 2f * NightVisionEyepieces.Down) * NightVisionEyepieces.LoneBefore : 0f);
        NoteSlide(before);
        bool handing = CameraPosition.AimLeaving;
        _handed = Mathf.MoveTowards(_handed, handing ? 1f : 0f, Time.deltaTime / (handing ? HandSeconds : 0.1f));
        // How long the bare eye has aimed (TwoEyesBlend.BareGunSeen): kept while the aim is let go; from nothing at the next.
        if (!BareAimsAny)
            _aimHeld = 0f;
        else if (!handing)
            _aimHeld += Time.deltaTime;
    }

    // Said in the log: the first few times the view goes over with the flip, in how many frames and by how much at most.
    private static int _slideFrames, _slidesSaid;
    private static float _slideMost, _slideWas;

    private static void NoteSlide(float before)
    {
        float at = CameraPosition.Horizontal, step = Mathf.Abs(at - _slideWas);
        _slideWas = at;
        bool sliding = BareAimsAny && _chosen < 0.001f && Mathf.Abs(_lead - before) > 1e-5f;
        if (sliding || _slideFrames > 0)
            _slideMost = Mathf.Max(_slideMost, step);
        if (sliding)
        {
            _slideFrames++;
            return;
        }
        if (_slideFrames > 0 && _slidesSaid < 6)
        {
            _slidesSaid++;
            Plugin.Log?.LogInfo($"Two eyes: the view went over with the goggles' flip in {_slideFrames} frames, {_slideMost * 1000f:0.0} mm at most in one ({State}).");
        }
        _slideFrames = 0;
        _slideMost = 0f;
    }

    // Where the camera goes to aim, across from the head's middle: the aiming eye, or, the bare eye aiming and the goggle's
    // eye leading, the goggle's eye.
    internal static float AimAcross(float aimingEye) => Mathf.Lerp(aimingEye, Mathf.Lerp(_goggleEye, aimingEye, _lead), BareAimShare);

    // The goggle's eye across from the head's middle (m), from where its lens is; the bare eye the other side.
    private static float _goggleEye = 0.03f;
    private static float BareEye => -_goggleEye;

    internal static void SeeLens(float across)
    {
        if (Now && Mathf.Abs(across) >= 0.01f)
            _goggleEye = across;
    }

    // From the camera to each eye, for its gun, along the world's axes.
    private static Vector3 GoggleShift(Quaternion turn) => turn * new Vector3((_goggleEye - CameraPosition.Horizontal) * GunGoggleOut, 0f, 0f);
    internal static Vector3 BareShift(Quaternion turn) => BareAims ? turn * new Vector3((CameraPosition.AimingEyeAcross - CameraPosition.Horizontal) * GunBareOut, 0f, 0f) : Vector3.zero;

    // ---------------------------------------------------------------- the gun, the hands and the arms

    internal sealed class GunPart
    {
        internal Renderer Renderer = null!;
        internal GameObject Object = null!;
        internal Transform At = null!;
        internal SkinnedMeshRenderer? Skin;
        internal Mesh? Mesh, Baked;
        internal int Subs;
        internal bool Finest;
        internal Material[] Materials = Array.Empty<Material>();
        internal int[] Solid = Array.Empty<int>(), See = Array.Empty<int>();   // each material's G-buffer pass and forward pass (-1: none)
        internal bool[] Glass = Array.Empty<bool>();
        internal ShadowCastingMode Casting;
        internal bool Hidden, Shown;                 // Shown: to be drawn this frame
        internal Matrix4x4 FromCamera, Old;
        internal int OldFrame = -1;
    }

    private static readonly Dictionary<IntPtr, GunPart> _known = new();
    internal static readonly List<GunPart> Gun = new();
    private static IntPtr _gunOf, _bodyOf;
    private static int _gunFrame = -1000;
    private const int GunSearchFrames = 30;
    private static bool _gunHidden;
    internal static bool GunHidden => _gunHidden;
    internal static bool GunHasGlass { get; private set; }

    // The gun in hand (its whole model) and the body's hands and arms: found again when the gun or the body changes, and
    // twice a second (a magazine, a device put on), only while the bare eye aims.
    private static bool GatherGun(Player player)
    {
        GameObject? gun = player.HandsController != null ? player.HandsController.ControllerGameObject : null;
        PlayerBody? body = player.PlayerBody;
        if (gun == null || body == null)
            return false;
        if (gun.Pointer == _gunOf && body.Pointer == _bodyOf && Time.frameCount - _gunFrame < GunSearchFrames && !Gun.Exists(p => p.Renderer == null))
            return Gun.Count > 0;
        if (gun.Pointer != _gunOf || body.Pointer != _bodyOf)
            Forget();
        _gunOf = gun.Pointer;
        _bodyOf = body.Pointer;
        _gunFrame = Time.frameCount;
        Gun.Clear();
        GunHasGlass = false;
        Gather(gun.GetComponentsInChildren<Renderer>(true));
        int ofGun = Gun.Count;
        foreach (EBodyModelPart part in new[] { EBodyModelPart.Hands, EBodyModelPart.Body })
        {
            if (body.BodySkins.TryGetValue(part, out LoddedSkin? skin) && skin != null)
                Gather(skin.GetComponentsInChildren<Renderer>(true));
        }
        Il2.Once($"Two eyes: the gun in hand has {ofGun} parts, the hands and arms {Gun.Count - ofGun}.");
        return Gun.Count > 0;
    }

    private static void Gather(IEnumerable<Renderer> renderers)
    {
        foreach (Renderer r in renderers)
        {
            if (!_known.TryGetValue(r.Pointer, out GunPart? part))
            {
                SkinnedMeshRenderer? skin = r.TryCast<SkinnedMeshRenderer>();
                if (skin == null && r.TryCast<MeshRenderer>() == null)
                    continue;
                _known[r.Pointer] = part = new GunPart { Renderer = r, Object = r.gameObject, At = r.transform, Skin = skin, Finest = NightVisionEyepieces.FinestLevel(r) };
            }
            part.Mesh = part.Skin != null ? part.Skin.sharedMesh : part.Object.GetComponent<MeshFilter>()?.sharedMesh;
            part.Subs = part.Mesh != null ? part.Mesh.subMeshCount : 0;
            ReadMaterials(part, r);
            if (part.Finest && Array.IndexOf(part.Glass, true) >= 0)
                GunHasGlass = true;
            Gun.Add(part);
        }
    }

    private static void ReadMaterials(GunPart part, Renderer r)
    {
        var materials = r.sharedMaterials;
        if (!NightVisionEyepieces.SameMaterials(part.Materials, materials))
        {
            int count = materials.Length;
            part.Materials = new Material[count];
            part.Solid = new int[count];
            part.See = new int[count];
            part.Glass = new bool[count];
            for (int i = 0; i < count; i++)
            {
                Material material = part.Materials[i] = materials[i];
                part.Solid[i] = part.See[i] = -1;
                if (material == null)
                    continue;
                // What the game draws see-through, by its queue (a sight's window): not into the G-buffer, where it would
                // be solid; by its forward pass if it has one.
                bool through = material.renderQueue > 2500;
                int solid = material.FindPass("DEFERRED");
                if (!through)
                    part.Solid[i] = solid;
                if (through || solid < 0)
                {
                    int forward = material.FindPass("FORWARD");
                    part.See[i] = forward >= 0 ? forward : solid < 0 && material.passCount > 0 && material.FindPass("ShadowCaster") != 0 ? 0 : -1;
                }
                // A sight's glass: not drawn into the bare eye's gun's own picture, where nothing stands behind it.
                part.Glass[i] = through && (material.shader.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0 || material.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }
    }

    // The main camera placed, about to cull: the gun's own copy kept to its shadow while both eyes' are drawn instead, and
    // where each part of it is.
    internal static void OnCameraPreCull(Camera main, bool drawn)
    {
        if (!drawn || !BareAims || NewCameraSwitch.MainPlayer is not { } player || !GatherGun(player))
            return;
        _gunHidden = true;
        Vector3 place = main.transform.position;
        Matrix4x4 fromWorld = Matrix4x4.Translate(-place);
        Renderer? lens = OpticPicture.LensNow;
        foreach (GunPart part in Gun)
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
            // Only what the camera itself would draw (the first-person arms are switched off in third person). Not the aimed
            // sight's lens: its picture is laid apart.
            if (!part.Finest || part.Mesh == null || !r.enabled || r.forceRenderingOff || part.Casting == ShadowCastingMode.ShadowsOnly || Il2.Same(r, lens))
                continue;
            if (part.Skin != null)
            {
                if (part.Baked == null)
                {
                    part.Baked = new Mesh { name = "Justachae gun piece", hideFlags = HideFlags.DontSave };
                    part.Baked.MarkDynamic();
                }
                part.Skin.BakeMesh(part.Baked, true);
            }
            if (NightVisionEyepieces.Gone(part.Materials, part.Solid, part.See))
            {
                Il2.Once($"Two eyes: the game threw away a material of {part.Object.name}; the part is read again.");
                part.Materials = Array.Empty<Material>();
                ReadMaterials(part, r);
            }
            part.FromCamera = fromWorld * part.At.localToWorldMatrix;
            part.Shown = true;
        }
    }

    // The main camera's frame is done: the gun is the game's again.
    internal static void ShowGunAgain()
    {
        if (!_gunHidden)
            return;
        _gunHidden = false;
        foreach (GunPart part in Gun)
        {
            if (!part.Hidden)
                continue;
            part.Hidden = false;
            if (part.Renderer != null)
                part.Renderer.shadowCastingMode = part.Casting;
        }
    }

    // The two eyes' guns to draw this frame, and where each eye is from the camera.
    internal static bool GunHere(Quaternion turn, out Vector3 bare, out Vector3 goggle)
    {
        bare = goggle = Vector3.zero;
        if (!_gunHidden)
            return false;
        bare = BareShift(turn);
        goggle = GoggleShift(turn);
        return true;
    }

    private static void Forget()
    {
        ShowGunAgain();
        foreach (GunPart part in _known.Values)
        {
            if (part.Baked != null)
                UnityEngine.Object.Destroy(part.Baked);
        }
        _known.Clear();
        Gun.Clear();
        _gunOf = _bodyOf = IntPtr.Zero;
    }

    internal static void Release()
    {
        Forget();
        _shareBare = _aim = _handed = _aimHeld = 0f;
    }

    // ---------------------------------------------------------------- for laying the bare eye's view over (EyepieceBareEye.cs)

    internal static float GunShareNow => GunBareShare;
    internal static float GoggleGunShareNow => GunGoggleShare;
    internal static float GunBlurNow => GunBareBlur;
    internal static float MarkShareNow => Mathf.Lerp(NightVisionEyepieces.GunLit, 1f, _lead);
    internal static float LensShareNow => SightLensShare;
    internal static float WindowShareNow => SightWindowShare;
    // How far each eye stands across from the camera (m), by how far the aim is up: the bare eye, the goggle's.
    internal static Vector2 Across => new Vector2(CameraPosition.AimingEyeAcross - CameraPosition.Horizontal, _goggleEye - CameraPosition.Horizontal) * _aim;
    internal static string State => $"aim {_aim:0.00}, lead {_lead:0.00}, goggle's eye {_goggleEye * 1000f:0} mm, camera {CameraPosition.Horizontal * 1000f:0} mm, aiming eye {CameraPosition.AimingEyeAcross * 1000f:0} mm";
}
