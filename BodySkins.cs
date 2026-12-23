using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// The player's skinned meshes, and the upper arms among their bones. Bones this mod moves after the animator has
// posed them are drawn only if each skin works its matrices out again for every render, also off screen; how each
// skin had that is kept and handed back.
internal static class BodySkins
{
    private struct SkinState
    {
        public SkinnedMeshRenderer Renderer;
        public bool ForceMatrix;
        public bool UpdateWhenOffscreen;
    }

    private static System.IntPtr _skinOwnerId;
    internal static readonly List<Transform> Upperarms = new();
    private static readonly List<SkinState> Skins = new();

    internal static void EnsureUpperarms(Player player)
    {
        System.IntPtr ownerId = player.Pointer;
        if (_skinOwnerId == ownerId && Upperarms.Count > 0)
            return;

        Restore();
        _skinOwnerId = ownerId;
        HashSet<Transform> seen = new();
        foreach (SkinnedMeshRenderer renderer in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer == null)
                continue;

            bool carriesArm = false;
            foreach (Transform bone in renderer.bones)
            {
                if (bone == null || !IsUpperarm(bone.name))
                    continue;
                carriesArm = true;
                if (seen.Add(bone))
                    Upperarms.Add(bone);
            }

            if (!carriesArm)
            {
                RememberSkin(renderer);
                continue;
            }

            RememberSkin(renderer);
        }
    }

    private static System.IntPtr _bodySkinOwner;

    internal static void EnsureBody(Player player)
    {
        System.IntPtr ownerId = player.Pointer;
        if (_bodySkinOwner == ownerId)
            return;

        _bodySkinOwner = ownerId;
        foreach (SkinnedMeshRenderer renderer in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer != null)
                RememberSkin(renderer);
        }
    }

    private static void RememberSkin(SkinnedMeshRenderer renderer)
    {
        foreach (SkinState skin in Skins)
        {
            if (skin.Renderer == renderer)
                return;
        }

        Skins.Add(new SkinState
        {
            Renderer = renderer,
            ForceMatrix = ForceMatrix(renderer),
            UpdateWhenOffscreen = renderer.updateWhenOffscreen
        });
        ForceMatrix(renderer, true);
        renderer.updateWhenOffscreen = true;
    }

    // The game itself does not use this switch, so its build may have none (SPT 5.0.0: a call that then throws). Without
    // it, bones moved after the frame's update may be drawn as they were before; all else goes on.
    private static bool _noForceMatrix;

    private static bool ForceMatrix(SkinnedMeshRenderer renderer)
    {
        if (_noForceMatrix)
            return false;
        try { return renderer.forceMatrixRecalculationPerRender; }
        catch (System.Exception e) { NoForceMatrix(e); return false; }
    }

    private static void ForceMatrix(SkinnedMeshRenderer renderer, bool on)
    {
        if (_noForceMatrix)
            return;
        try { renderer.forceMatrixRecalculationPerRender = on; }
        catch (System.Exception e) { NoForceMatrix(e); }
    }

    private static void NoForceMatrix(System.Exception e)
    {
        _noForceMatrix = true;
        Plugin.Log?.LogWarning($"The skins cannot be made to follow late bone moves ({e.GetType().Name}); the head's balance turn may not show on the body.");
    }

    private static bool IsUpperarm(string name)
    {
        string normalized = name.Replace(" ", string.Empty).Replace("_", string.Empty);
        return normalized.IndexOf("upperarm", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    internal static void Restore()
    {
        foreach (SkinState skin in Skins)
        {
            if (skin.Renderer == null)
                continue;
            ForceMatrix(skin.Renderer, skin.ForceMatrix);
            skin.Renderer.updateWhenOffscreen = skin.UpdateWhenOffscreen;
        }

        Skins.Clear();
        Upperarms.Clear();
        _skinOwnerId = System.IntPtr.Zero;
        _bodySkinOwner = System.IntPtr.Zero;
    }
}
