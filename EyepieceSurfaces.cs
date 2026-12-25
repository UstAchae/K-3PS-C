using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EFTNewCamera;

// The surfaces of the goggles worn, in full. This game always loads textures by how large it reckons them on the screen
// (4.1.x had a setting for it, off by default); the goggles it reckons by its own copy of them, which only casts a shadow
// while they are drawn here (EyepieceDraw.cs), a few centimetres from the eye. A coarse level is blurred, and all one
// colour: the mean of the texture, brown for the GPNVG-18's (the user's, 2026-12-25: "表面材质发棕发糊"). So the finest level is
// asked for while they are worn; the player's own texture quality still holds, being a limit under it.
internal static partial class NightVisionEyepieces
{
    private static readonly int[] SurfaceTextures = { Shader.PropertyToID("_MainTex"), Shader.PropertyToID("_BumpMap"), Shader.PropertyToID("_SpecMap") };
    private static readonly List<Texture2D> _surfaces = new();
    private static readonly HashSet<IntPtr> _surfacesKnown = new();
    private static StringBuilder? _surfacesBefore;        // said once they are in, then no more
    private static bool _surfacesSaid;

    // (-1: this build of the engine may have been made without the question)
    private static int Level(Texture2D? texture)
    {
        try
        {
            return texture != null ? texture.loadedMipmapLevel : -1;
        }
        catch (Exception)
        {
            return -1;
        }
    }

    private static void SharpenSurfaces(Material[] materials)
    {
        try
        {
            Sharpen(materials);
        }
        catch (Exception e)
        {
            Il2.Once($"Eyepieces: the goggles' surfaces are left as the game loads them (said once): {e}");
        }
    }

    private static void Sharpen(Material[] materials)
    {
        foreach (Material material in materials)
        {
            if (material == null)
                continue;
            foreach (int id in SurfaceTextures)
            {
                if (!material.HasProperty(id) || material.GetTexture(id)?.TryCast<Texture2D>() is not { } texture || texture == null || !_surfacesKnown.Add(texture.Pointer))
                    continue;
                int had = _surfacesSaid ? -1 : Level(texture);
                texture.requestedMipmapLevel = 0;
                if (!_surfacesSaid)
                    (_surfacesBefore ??= new StringBuilder()).Append(' ').Append(texture.name).Append(' ').Append(texture.width).Append(" at level ").Append(had).Append(texture.IsRequestedMipmapLevelLoaded() ? " (in full already);" : " (coarse);");
                _surfaces.Add(texture);
            }
        }
    }

    // Twice a second at most, until it is said.
    private static void NoteSurfaces()
    {
        if (_surfacesSaid || _surfacesBefore == null)
            return;
        foreach (Texture2D texture in _surfaces)
        {
            if (texture != null && !texture.IsRequestedMipmapLevelLoaded())
                return;
        }
        _surfacesSaid = true;
        StringBuilder now = new();
        foreach (Texture2D texture in _surfaces)
            now.Append(' ').Append(Level(texture));
        Plugin.Log?.LogInfo($"Eyepieces: the goggles' surfaces as the game had loaded them:{_surfacesBefore} now at level{now} (0 is the finest, -1 not known).");
        _surfacesBefore = null;
    }

    private static void ReleaseSurfaces()
    {
        foreach (Texture2D texture in _surfaces)
        {
            if (texture != null)
                texture.ClearRequestedMipmapLevel();
        }
        _surfaces.Clear();
        _surfacesKnown.Clear();
        _surfacesBefore = null;
    }
}
