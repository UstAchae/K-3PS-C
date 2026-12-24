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
    private const int WatchFrames = 1200;

    private sealed class Part
    {
        internal Renderer Renderer = null!;
        internal Transform At = null!;
        internal Bounds Own;
        internal Matrix4x4 Before;
        internal bool Shown;
        internal int Missed, Switched;
    }

    private static readonly List<Part> Parts = new();
    private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Plane> Planes = new(6);
    private static int _watched, _beforeFrame = -1, _said;
    private static float _movedMost;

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
            Part part = new() { Renderer = renderer, At = renderer.transform, Own = mesh.bounds, Shown = Shown(renderer) };
            Vector3 scale = part.At.lossyScale;
            Bounds roomy = part.Own;
            roomy.Expand(new Vector3(Grow(scale.x), Grow(scale.y), Grow(scale.z)));
            renderer.localBounds = roomy;
            Parts.Add(part);
        }
        _watched = 0;
        _movedMost = 0f;
        if (_said < 4 && Parts.Count > 0)
            Plugin.Log?.LogInfo($"The gun's {Parts.Count} parts are judged by boxes {Room * 100f:0} cm roomier.");
    }

    // The same for what is on the head: just over the eyes, at the picture's edge, and turned with the head as late as the gun
    // is moved. Looked up when the headwear changes.
    private static readonly List<Part> HeadParts = new();
    private static int _headFrames, _headTold;

    internal static void HeadChanged(Renderer[] renderers)
    {
        ReleaseHead();
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer.TryCast<MeshRenderer>() == null)
                continue;
            MeshFilter? filter = renderer.GetComponent<MeshFilter>();
            Mesh? mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
                continue;
            Part part = new() { Renderer = renderer, At = renderer.transform, Own = mesh.bounds };
            Vector3 scale = part.At.lossyScale;
            Bounds roomy = part.Own;
            roomy.Expand(new Vector3(Grow(scale.x), Grow(scale.y), Grow(scale.z)));
            renderer.localBounds = roomy;
            HeadParts.Add(part);
        }
        _headFrames = 0;
    }

    internal static void ReleaseHead()
    {
        foreach (Part part in HeadParts)
            if (part.Renderer != null)
                OwnBox(part);
        HeadParts.Clear();
    }

    // The evidence, the frame drawn: any of them in the view, and to be drawn, that the engine left out all the same.
    internal static void HeadDrawn(Camera camera)
    {
        if (HeadParts.Count == 0 || _headFrames >= WatchFrames || _headTold >= 4 || Time.frameCount % 5 != 0)
            return;
        GeometryUtility.CalculateFrustumPlanes(camera, Planes);
        foreach (Part part in HeadParts)
        {
            if (part.Renderer == null || part.Renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly || !Shown(part.Renderer)
                || !GeometryUtility.TestPlanesAABB(Planes, Box(part.At.localToWorldMatrix, part.Own)))
                continue;
            part.Switched++;
            if (!part.Renderer.isVisible)
                part.Missed++;
        }
        if (++_headFrames < WatchFrames)
            return;
        _headTold++;
        string list = "";
        foreach (Part part in HeadParts)
            if (part.Switched > 0 && part.Renderer != null)
                list += $" {part.Renderer.name}: in view {part.Switched}, left out {part.Missed};";
        Plugin.Log?.LogInfo($"What is on the head, over {WatchFrames} frames looked at:{(list == "" ? " none in view." : list)}");
    }

    // A model taken off, put away or shown as an item: its parts have their own boxes again. The game uses its models over, and
    // an item's window stands its camera off by those boxes: what had been worn was shown from far away (the user, dev.47).
    internal static int GiveBack(Transform root)
    {
        if (root == null)
            return 0;
        return GiveBack(HeadParts, root) + GiveBack(Parts, root);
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

    private static int GiveBack(List<Part> parts, Transform root)
    {
        int given = 0;
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            Part part = parts[i];
            if (part.Renderer == null || part.At == null)
            {
                parts.RemoveAt(i);
                continue;
            }
            if (!part.At.IsChildOf(root))
                continue;
            OwnBox(part);
            parts.RemoveAt(i);
            given++;
        }
        return given;
    }

    // The evidence, for the first items' windows: how large the game takes the item for, and any part still with a roomier box.
    private static int _windowsTold;

    internal static void Window(GameObject model, int given)
    {
        if (model == null || _windowsTold >= 12)
            return;
        _windowsTold++;
        Bounds all = default;
        int count = 0, roomier = 0;
        foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(false))
        {
            MeshFilter? filter = renderer.GetComponent<MeshFilter>();
            Mesh? mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
                continue;
            if ((renderer.bounds.size - Box(renderer.transform.localToWorldMatrix, mesh.bounds).size).magnitude > 0.3f)
                roomier++;
            if (count++ == 0)
                all = renderer.bounds;
            else
                all.Encapsulate(renderer.bounds);
        }
        Plugin.Log?.LogInfo($"An item's window, {model.name}: {count} parts, {all.size.magnitude * 100f:0} cm from corner to corner; {given} given their own boxes back just now, {roomier} still roomier.");
    }

    private static float Grow(float scale) => 2f * Room / Mathf.Max(0.01f, Mathf.Abs(scale));

    internal static void Release()
    {
        foreach (Part part in Parts)
            if (part.Renderer != null)
                OwnBox(part);
        Parts.Clear();
    }

    // The evidence, over the first aimed frames of each gun: where the parts were before the gun was moved for the frame ...
    internal static void Before()
    {
        if (_watched >= WatchFrames || Parts.Count == 0 || _said >= 4 || NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation is not { IsAiming: true })
            return;
        _beforeFrame = Time.frameCount;
        foreach (Part part in Parts)
            if (part.At != null)
                part.Before = part.At.localToWorldMatrix;
    }

    // ... and whether, by that, one was out of the sight's view that is in it; and any that something switched off.
    internal static void After(Camera sight)
    {
        if (_beforeFrame != Time.frameCount)
            return;
        _beforeFrame = -1;
        GeometryUtility.CalculateFrustumPlanes(sight, Planes);
        foreach (Part part in Parts)
        {
            if (part.Renderer == null)
                continue;
            Matrix4x4 now = part.At.localToWorldMatrix;
            _movedMost = Mathf.Max(_movedMost, Vector3.Distance(now.MultiplyPoint3x4(part.Own.center), part.Before.MultiplyPoint3x4(part.Own.center)));
            if (GeometryUtility.TestPlanesAABB(Planes, Box(now, part.Own)) && !GeometryUtility.TestPlanesAABB(Planes, Box(part.Before, part.Own)))
                part.Missed++;
            bool shown = Shown(part.Renderer);
            if (shown != part.Shown)
                part.Switched++;
            part.Shown = shown;
        }
        if (++_watched < WatchFrames)
            return;
        _said++;
        string list = "";
        foreach (Part part in Parts)
            if (part.Missed > 0 || part.Switched > 0)
                list += $" {part.Renderer.name}: {part.Missed} frames, switched {part.Switched} times;";
        Plugin.Log?.LogInfo($"The gun over {WatchFrames} aimed frames: moved {_movedMost * 1000f:0} mm at most just before drawing; parts in the sight's view that were out of it before that move:{(list == "" ? " none, and none switched on or off." : list)}");
    }

    private static bool Shown(Renderer renderer) => renderer.enabled && !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy;

    private static Bounds Box(Matrix4x4 at, Bounds own)
    {
        Vector3 e = own.extents;
        return new Bounds(at.MultiplyPoint3x4(own.center), 2f * new Vector3(
            Mathf.Abs(at.m00) * e.x + Mathf.Abs(at.m01) * e.y + Mathf.Abs(at.m02) * e.z,
            Mathf.Abs(at.m10) * e.x + Mathf.Abs(at.m11) * e.y + Mathf.Abs(at.m12) * e.z,
            Mathf.Abs(at.m20) * e.x + Mathf.Abs(at.m21) * e.y + Mathf.Abs(at.m22) * e.z));
    }
}
