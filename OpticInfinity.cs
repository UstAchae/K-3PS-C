using EFT;
using EFT.Animations;
using EFT.CameraControl;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// The picture in a magnified sight at infinity (2.0.48). The game lays it, with the mark, on a plane some 15 cm ahead of
// the lens, so a gun swaying before the eye dragged the picture along (two thirds of the way, measured on the user's
// video, 2026-12-20: "手臂在晃的同时在拽着画面一起晃"). A real sight's picture leaves the eyepiece in parallel light: it is
// seen in the direction of the sight's axis, wherever in the window of the lens the eye finds it. So while the gun only
// shifts, the picture stands and the sight's rim slides over it; turned, the mark goes with the gun and the scene the
// other way. The shot is the mark's as before: both are moved as one.
internal static class OpticInfinity
{
    private const string Echo1 = "6478641c19d732620e045e17";   // SIG Echo1: a screen looked at, not an eyepiece
    private static readonly int DirectionId = Shader.PropertyToID("_ShiftDirection"), ShiftsId = Shader.PropertyToID("_Shifts"),
        HidenessId = Shader.PropertyToID("_NormalHideness");
    private static readonly AccessTools.FieldRef<SSAAPropagator, Renderer> Lens =
        AccessTools.FieldRefAccess<SSAAPropagator, Renderer>("_opticLensRenderer");
    private static readonly AccessTools.FieldRef<SSAAPropagator, Material> LensMaterial =
        AccessTools.FieldRefAccess<SSAAPropagator, Material>("_opticLensMaterial");
    private static readonly MaterialPropertyBlock Block = new();
    private static Renderer? _on;
    private static Vector4 _own;
    private static float _ownHideness;
    private static Renderer? _noted;

    internal static void Install() =>
        new Harmony(NewCameraPlugin.PluginGuid + ".opticInfinity").Patch(
            AccessTools.Method(typeof(SSAAPropagator), nameof(SSAAPropagator.FillCommandBuffer)),
            prefix: new HarmonyMethod(typeof(OpticInfinity), nameof(BeforeComposite)));

    // As the game records the lens's drawing, the gun and the camera where they are drawn. (While the bare eye aims it is
    // drawn from that eye: TwoEyes.DrawLensLayer.)
    private static void BeforeComposite(SSAAPropagator __instance)
    {
        try
        {
            if (!__instance.CompareTag("MainCamera"))
                return;
            if (!NewCameraSwitch.Enabled)
                Release();
            else if (!TwoEyes.BareAims)
                Place(Lens(__instance), LensMaterial(__instance), __instance.transform.position);
        }
        catch
        {
        }
    }

    internal static void Place(Renderer? lens, Material? material, Vector3 eye)
    {
        if (_on != null && _on != lens)
            Release();
        Camera? optic = CameraManager.Instance?.OpticCameraManager?.Camera;
        ProceduralWeaponAnimation? animation = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer?.ProceduralWeaponAnimation;
        float share = CameraPosition.ViewAimed;
        // (A screen is at its own place: the smart sight's, the thermal ones seen from the side, the Echo1.)
        if (lens == null || material == null || optic == null || animation == null || share <= 0f
            || !material.HasProperty(DirectionId) || !material.HasProperty(ShiftsId) || !material.HasProperty(HidenessId)
            || Scopes.Current(animation) is not { IsOptic: true } scope || scope.Mod?.Item.TemplateId == Echo1
            || CameraManager.Instance?.OpticCameraManager?.CurrentOpticSight is not { IsThermalSightAvailableAt45Degrees: false } sight
            || sight.LensRenderer != lens)
        {
            Release();
            return;
        }
        Matrix4x4 at = lens.localToWorldMatrix;
        _own = material.GetVector(DirectionId);
        float shift = material.GetVector(ShiftsId).x;
        Vector4 direction = OpticInfinityMath.Direction(at, _own, shift, eye, optic.transform.forward, share);
        // (Slot 0: the game draws the lens with its first material. What is set on it already is kept: LegacyReticle.)
        lens.GetPropertyBlock(Block, 0);
        Block.SetVector(DirectionId, direction);
        _ownHideness = material.GetFloat(HidenessId);
        Block.SetFloat(HidenessId, OpticInfinityMath.Fade(at, _own, direction, eye, _ownHideness));
        lens.SetPropertyBlock(Block, 0);
        _on = lens;
        if (_noted != lens && share >= 1f)
        {
            _noted = lens;
            Vector3 axis = optic.transform.forward, off = Vector3.ProjectOnPlane(eye - at.MultiplyPoint3x4(Vector3.zero), axis);
            NewCameraPlugin.Log?.LogInfo($"Sight picture at infinity: {lens.name} of {sight.name}, its plane {shift:0.000} from the lens, the eye {off.magnitude * 1000f:0.0} mm off the axis and {Vector3.Dot(at.MultiplyPoint3x4(Vector3.zero) - eye, axis) * 1000f:0} mm behind, direction {direction - _own}.");
        }
    }

    internal static void Release()
    {
        if (_on != null)
        {
            _on.GetPropertyBlock(Block, 0);
            Block.SetVector(DirectionId, _own);
            Block.SetFloat(HidenessId, _ownHideness);
            _on.SetPropertyBlock(Block, 0);
        }
        _on = null;
    }
}
