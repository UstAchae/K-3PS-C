using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// The boxes the engine judges the parts of the gun in hand by, made roomier. The gun is moved to its place at the last moment
// before the frame is drawn (Camera.onPreCull), and what a camera sees may be judged by where the parts were before. The main
// camera is wide and never minds; a magnified sight's is a few degrees wide, and a part at its edge went out whole while the
// sway passed the same place (the SKS's front sight in the PSO-1's picture; the user's video, 2026-12-23: 15 frames, twice, 294
// frames apart). A part judged in that is not costs nothing to speak of; one judged out that is in is a hole. The box is the
// mesh's own, grown about its middle, so its light is taken where it was.
// (3.0.0-dev.8 took it for the level's occlusion: the log said the camera does not use it.)
internal static class GunBounds
{
    private const float Room = 0.3f;   // metres, on every side

    private sealed class Part
    {
        internal Renderer Renderer = null!;
        internal Transform At = null!;
        internal Bounds Own;
    }

    private static readonly List<Part> Parts = new();

    // Looked up when the gun's sights are listed anew, not every frame.
    internal static void Changed(Player player)
    {
        Release();
        GameObject? gun = player.HandsController != null ? player.HandsController.ControllerGameObject : null;
        if (gun == null)
            return;
        foreach (MeshRenderer renderer in gun.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter? filter = renderer.GetComponent<MeshFilter>();
            Mesh? mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
                continue;
            Part part = new() { Renderer = renderer, At = renderer.transform, Own = mesh.bounds };
            Vector3 scale = part.At.lossyScale;
            Bounds roomy = part.Own;
            roomy.Expand(new Vector3(Grow(scale.x), Grow(scale.y), Grow(scale.z)));
            renderer.localBounds = roomy;
            Parts.Add(part);
        }
    }

    // A model taken off, put away or shown as an item: its parts have their own boxes again. The game uses its models over, and
    // an item's window stands its camera off by those boxes: what had been worn was shown from far away (the user, dev.47).
    internal static void GiveBack(Transform root)
    {
        if (root == null)
            return;
        for (int i = Parts.Count - 1; i >= 0; i--)
        {
            Part part = Parts[i];
            if (part.Renderer != null && part.At != null)
            {
                if (!part.At.IsChildOf(root))
                    continue;
                OwnBox(part);
            }
            Parts.RemoveAt(i);
        }
    }

    // The mesh's box as it is by now (a mount's is in pieces while it is worn), and as it was. (Renderer.ResetLocalBounds is
    // not to be had in this build.)
    private static void OwnBox(Part part)
    {
        Bounds own = part.Own;
        MeshFilter? filter = part.Renderer.GetComponent<MeshFilter>();
        Mesh? mesh = filter != null ? filter.sharedMesh : null;
        if (mesh != null)
            own.Encapsulate(mesh.bounds);
        part.Renderer.localBounds = own;
    }

    private static float Grow(float scale) => 2f * Room / Mathf.Max(0.01f, Mathf.Abs(scale));

    internal static void Release()
    {
        foreach (Part part in Parts)
            if (part.Renderer != null)
                OwnBox(part);
        Parts.Clear();
    }
}
