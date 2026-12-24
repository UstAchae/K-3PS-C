using System;
using System.Collections.Generic;
using EFT;
using EFT.Animations;
using EFT.CameraControl;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using UnityEngine;

namespace EFTNewCamera;

// What the sights came to, said in the log once for each: a red dot's mark, whether the game had it on its list and what it
// needs to be drawn; a magnified sight's picture, whether its camera is on and stands where the gun carries it.
internal static class SightReport
{
    private const int Most = 12, PictureFrames = 60;
    private static readonly HashSet<IntPtr> Marks = new(), Pictures = new(), Dots = new();
    private static readonly HashSet<(IntPtr, int)> Guns = new();
    private static readonly HashSet<(IntPtr, bool, bool)> Magnifieds = new();
    private static float _missing;
    private static int _missingSaid;
    private static IntPtr _picture;
    private static int _frames;
    private static float _offMost, _turnMost;

    internal static void Mark(CollimatorSight sight, bool missing)
    {
        if (Marks.Count >= Most || !Marks.Add(sight.Pointer))
            return;
        Renderer? renderer = sight.Renderer;
        float off = renderer != null ? Vector3.Distance(renderer.bounds.center, sight.transform.position) : float.NaN;
        Plugin.Log?.LogInfo($"Red dot {sight.name}: {(missing ? "was NOT on the game's list, put on it" : "on the game's list already")}; renderer {renderer != null}, material {(sight.Material is { } m && m != null ? m.shader.name : "none")}, "
            + $"mesh {sight.Mesh != null}, its bounds {off * 1000f:0} mm from it.");
    }

    internal static void Given(CollimatorSight sight, bool had, CrosshairEffectController? marks)
    {
        if (Dots.Count >= Most || !Dots.Add(sight.Pointer))
            return;
        CrosshairEffect? effect = marks?._effect?.TryCast<CrosshairEffect>();
        Plugin.Log?.LogInfo($"Red dot {sight.name}: the game {(had ? "drew its mark already" : "had NOT been told to draw its mark, told now")}; its drawing there {effect != null}, on {effect != null && effect.IsEnabled}, for this sight {Il2.Same(effect?._opticSight as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase, sight)}, on camera {marks?._cameraType}.");
    }

    // At most twice for each sight and what was found: a fault the first look did not show is said too.
    internal static void Magnified(OpticSight sight, bool same, bool on)
    {
        if (Magnifieds.Count >= Most * 2 || !Magnifieds.Add((sight.Pointer, same, on)))
            return;
        Plugin.Log?.LogInfo($"Mark of the magnified sight {sight.name}: the game {(same && on ? "draws it" : same ? "had it, but switched OFF, told again" : "had NOT been given it, told now")}.");
    }

    // Every sight of the gun in hand as the game has it, said once for each and each time its mode changes.
    internal static void Gun(ProceduralWeaponAnimation animation)
    {
        var sights = animation.ScopeAimTransforms;
        if (sights == null || Guns.Count >= Most * 2)
            return;
        for (int i = 0; i < sights.Count; i++)
        {
            var sight = sights[i];
            if (sight == null)
                continue;
            ScopePrefabCache? cache = sight.ScopePrefabCache;
            if (!Guns.Add((sight.Pointer, cache != null ? cache.CurrentModeId : -1)))
                continue;
            string modes = "none";
            if (cache != null && cache._scopeModeInfos is { } infos)
            {
                modes = "";
                for (int j = 0; j < infos.Length; j++)
                {
                    CollimatorSight? dot = infos[j]?.CollimatorSight;
                    OpticSight? optic = infos[j]?.OpticSight;
                    modes += $"[{j}: red dot {(dot == null ? "none" : dot.isActiveAndEnabled ? "on" : "off")}, magnified {(optic == null ? "none" : optic.isActiveAndEnabled ? "on" : "off")}]";
                }
            }
            Plugin.Log?.LogInfo($"Sight {i} of the gun, {(sight.Bone != null ? sight.Bone.name : "no bone")} of {(cache != null ? cache.name : "no scope model")}: uses the sight camera {sight.UsesOpticCamera}, has a magnified one {cache != null && cache.HasOptics}, mode {(cache != null ? cache.CurrentModeId : -1)}, modes {modes}.");
        }
    }

    // Aimed through a magnified sight, and its camera still off after a second: where it stopped.
    internal static void NoPicture(OpticCameraManagerRs? manager)
    {
        if (_missingSaid >= 3)
            return;
        ProceduralWeaponAnimation? animation = NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation;
        if (animation == null || ChestStance.Active || !animation.IsAiming || Scopes.Current(animation) is not { } scope || !scope.UsesOpticCamera)
        {
            _missing = 0f;
            return;
        }
        float before = _missing;
        _missing += Time.deltaTime;
        if (before >= 1f || _missing < 1f)
            return;
        _missingSaid++;
        Plugin.Log?.LogWarning($"Aimed through a magnified sight, but its camera is off: the gun's list has {animation._optics?.Count ?? -1}, the player's sight {(animation.CurrentOpticSight is { } a && a != null ? a.name : "none")}, "
            + $"the camera's {(manager?.CurrentOpticSight is { } b && b != null ? b.name : "none")}, sight camera there {manager?.Camera != null}, view {animation._pointOfView}.");
    }

    internal static void Picture(OpticSight? sight, Camera camera, OpticCameraManagerRs manager)
    {
        if (sight == null || Pictures.Count >= Most || Pictures.Contains(sight.Pointer))
            return;
        if (_picture != sight.Pointer)
        {
            _picture = sight.Pointer;
            _frames = 0;
            _offMost = _turnMost = 0f;
        }
        Transform? pivot = manager._opticUpdater?._cameraPivot;
        if (pivot != null)
        {
            _offMost = Mathf.Max(_offMost, Vector3.Distance(pivot.position, camera.transform.position));
            _turnMost = Mathf.Max(_turnMost, Quaternion.Angle(pivot.rotation, camera.transform.rotation));
        }
        if (++_frames < PictureFrames)
            return;
        Pictures.Add(sight.Pointer);
        RenderTexture? target = manager.RenderTarget;
        Plugin.Log?.LogInfo($"Sight picture {sight.name}: camera on, fov {camera.fieldOfView:0.00}, target {(target != null ? $"{target.width}x{target.height}" : "none")}, screen {manager._isScreenMode}, camera fed to the lens {sight._hasCameraFeed}, lens hidden {sight._isLensHidden}; "
            + $"over {_frames} frames the camera at most {_offMost * 1000f:0.0} mm and {_turnMost:0.00} deg off its place on the gun; at infinity: {OpticInfinity.On}.");
    }
}
