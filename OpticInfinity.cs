using EFT;
using EFT.Animations;
using EFT.CameraControl;
using UnityEngine;

namespace EFTNewCamera;

// The picture in a magnified sight at infinity (2.0.48). The game lays it, with the mark, on a plane some 15 cm ahead of
// the lens, so a gun swaying before the eye dragged the picture along (two thirds of the way, measured on the user's
// video, 2026-12-20: "手臂在晃的同时在拽着画面一起晃"). A real sight's picture leaves the eyepiece in parallel light: it is
// seen in the direction of the sight's axis, wherever in the window of the lens the eye finds it. So while the gun only
// shifts, the picture stands and the sight's rim slides over it; turned, the mark goes with the gun and the scene the
// other way. The shot is the mark's as before: both are moved as one.
// (EFT 1.3.5 draws the current sight's lens anew over the frame, ScopeOverlayRenderer.RecordLens, with the direction taken from
// the lens's own renderer: from its property block, the whole renderer's, when it is there, else from its material.)
internal static class OpticInfinity
{
    private const string Echo1 = "6478641c19d732620e045e17";   // SIG Echo1: a screen looked at, not an eyepiece
    private static readonly int DirectionId = Shader.PropertyToID("_ShiftDirection"), ShiftsId = Shader.PropertyToID("_Shifts");
    private static MaterialPropertyBlock? _block;
    private static Renderer? _on;
    private static Vector4 _own;

    internal static bool On => _on != null;

    internal static void Place(OpticSight? sight, Camera optic, bool screen, Vector3 eye)
    {
        Renderer? lens = sight != null ? sight.LensRenderer : null;
        if (_on != null && !Il2.Same(_on, lens))
            Release();
        float share = CameraPosition.ViewAimed;
        ProceduralWeaponAnimation? animation = NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation;
        Material? material = lens != null ? lens.sharedMaterial : null;
        // (A screen is at its own place: the smart sight's, the thermal ones seen from the side, the Echo1.)
        if (sight == null || lens == null || material == null || screen || share <= 0f || sight.IsThermalSightAvailableAt45Degrees
            || !material.HasProperty(DirectionId) || !material.HasProperty(ShiftsId)
            || Scopes.Current(animation) is not { IsOptic: true } scope || scope.Mod?.Item.TemplateId.ToString() == Echo1)
        {
            Release();
            return;
        }
        _own = material.GetVector(DirectionId);
        Vector4 direction = OpticInfinityMath.Direction(lens.localToWorldMatrix, _own, material.GetVector(ShiftsId).x, eye, OpticElevation.Axis(optic), share);
        Set(lens, direction);
        _on = lens;
    }

    // What the game set on the lens is kept.
    private static void Set(Renderer lens, Vector4 direction)
    {
        _block ??= new MaterialPropertyBlock();
        lens.GetPropertyBlock(_block);
        _block.SetVector(DirectionId, direction);
        lens.SetPropertyBlock(_block);
    }

    internal static void Release()
    {
        if (_on != null)
            Set(_on, _own);
        _on = null;
    }
}
