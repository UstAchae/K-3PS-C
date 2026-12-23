using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// The parts of the gun in hand are not left out as hidden behind the level. Unity leaves out what the level's baked
// occlusion says is behind a wall, by the box around each part and the camera's place; for a gun held before the camera that
// is a guess at the edge of its cells, and a part of it went out for a quarter of a second each time the sway passed the same
// place (the SKS's front sight in the PSO-1's picture; the user's video, 2026-12-23: 15 frames, twice, 294 frames apart).
// What is looked past at arm's length is never behind a wall. Looked up when the gun's sights are listed anew, not every frame.
internal static class GunOcclusion
{
    private static readonly List<Renderer> Kept = new();
    private static GameObject? _gun;
    private static int _said;

    internal static void Changed(Player player)
    {
        GameObject? gun = player.HandsController != null ? player.HandsController.ControllerGameObject : null;
        if (!Il2.Same(gun, _gun))
            Release();
        if (gun == null)
            return;
        _gun = gun;
        Kept.Clear();
        foreach (Renderer renderer in gun.GetComponentsInChildren<Renderer>(true))
        {
            renderer.allowOcclusionWhenDynamic = false;
            Kept.Add(renderer);
        }
        if (_said++ < 4)
            Plugin.Log?.LogInfo($"The gun's {Kept.Count} parts are not to be left out as hidden behind the level; the camera leaves things out so: {NewCameraSwitch.GameCamera is { } camera && camera != null && camera.useOcclusionCulling}.");
    }

    internal static void Release()
    {
        foreach (Renderer renderer in Kept)
            if (renderer != null)
                renderer.allowOcclusionWhenDynamic = true;   // (as every part comes)
        Kept.Clear();
        _gun = null;
    }
}
