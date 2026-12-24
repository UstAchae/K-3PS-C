using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// Tritium vials seen through the objective: each a small, steady light a hand's breadth or two from the lens, which the
// wide-open lens focused far away spreads into an evenly lit disc, as wide as its aperture over the vial's distance from it,
// its edge as clear as the aperture's: a rear sight's two vials are two large overlapping discs, the front sight's a smaller
// one further off. Laid into the light the tubes are given, after the near blur (whose lens this is) and before the filter.
// Each of a disc's points is lit through one point of the aperture, across from it. So what stands in the way is drawn as the
// vial sees it, the aperture filling the view: the gun in hand's parts, into a tile for each vial. For the vials on what lies
// about or is in others' hands: whether the frame shows the vial.
// (From NightVisionTritium.cs for the SPT 5.0.0 line, where the vials were found in the models and read back from the GPU, and
// the way traced through the gun's triangles. That reading back does not work in this build of the game, and the game has four
// pairs of such sights: their vials are listed, measured from its own files, 2026-12-24. In a magnified sight's own picture:
// EyepieceSight.cs.)
internal static partial class NightVisionEyepieces
{
    internal static float TritiumBrightness = 0.6f;
    private const float VialGlow = 0.25f;            // a vial's disc, in the frame's light
    private const int MaxVials = 16, VialTile = 64;  // the shader's (NvgTube.shader, pass 15)
    private const float VialRange = 15f, VialRangeSight = 50f;   // m, from the lens; through a magnified sight
    private const int VialSearchesEachFrame = 3;
    private const float VialMinRadius = 1.5f;        // the least disc drawn (frame pixels)
    private const float VialOwnPost = 0.012f;        // its own post or notch round it stands in no one's way (m)
    private const int VialPass = 15, LootEachFrame = 20;

    private static readonly Color Green = new(0.35f, 1f, 0.4f), Yellow = new(1f, 0.8f, 0.25f);

    // By the sight's finest mesh's object: the vials whose open end looks back along the sight (+Y), in its frame (m).
    private static readonly Dictionary<string, (Vector3[] At, Color Tint)> VialsOf = new()
    {
        ["sight_front_ak_izhmash_akmp_LOD0"] = (new[] { new Vector3(0f, 0.0054f, -0.00087f) }, Yellow),
        ["sight_rear_ak_izhmash_akmp_LOD0"] = (new[] { new Vector3(0.00002f, 0.00664f, 0.00262f) }, Yellow),
        ["sight_front_glock_dead_ringer_snake_eyes_glock_sights_LOD0"] = (new[] { new Vector3(0f, 0.01156f, 0.00307f) }, Green),
        ["sight_rear_glock_dead_ringer_snake_eyes_glock_sights_LOD0"] = (new[] { new Vector3(-0.00797f, 0.00754f, 0.00602f), new Vector3(0.00797f, 0.00754f, 0.00602f) }, Green),
        ["sight_front_glock_truglo_tfx_glock_sight_LOD0"] = (new[] { new Vector3(0.00002f, 0.02349f, 0.00315f) }, Green),
        ["sight_rear_glock_truglo_tfx_glock_sight_LOD0"] = (new[] { new Vector3(-0.0042f, 0.00813f, 0.00283f), new Vector3(0.0042f, 0.00813f, 0.00283f) }, Green),
        ["sight_front_p226_meprolight_tru_dot_night_sight_LOD0"] = (new[] { new Vector3(0.00016f, 0.0064f, 0.00495f) }, Green),
        ["sight_rear_p226_meprolight_tru_dot_night_sight_LOD0"] = (new[] { new Vector3(-0.00391f, 0.01308f, 0.00453f), new Vector3(0.00444f, 0.01311f, 0.00453f) }, Green),
    };

    // A thing that has some, or none: looked through once.
    private sealed class VialHolder
    {
        internal Transform Root = null!;
        internal (Transform Sight, Vector3[] At, Color Tint)[] Sights = Array.Empty<(Transform, Vector3[], Color)>();
        internal float Searched, Near;
    }

    private struct VialSeen
    {
        internal float Distance;
        internal Vector3 At;
        internal Vector4 Shape, Tint;
        internal bool InHand;
    }

    private static readonly Dictionary<IntPtr, VialHolder> _holders = new();
    private static readonly List<VialHolder> _holdersNear = new();
    private static readonly List<IntPtr> _holdersGone = new();
    private static VialHolder? _heldVials;
    private static IntPtr _heldPartsOf;
    private static float _heldPartsAt;
    private static (Renderer Renderer, int Subs)[] _heldParts = Array.Empty<(Renderer, int)>();
    private static int _lootAt, _vialSearches;
    private static readonly List<VialSeen> _vialsSeen = new();
    private static readonly Comparison<VialSeen> ByDistance = (a, b) => a.Distance.CompareTo(b.Distance);
    private static readonly Il2CppStructArray<Vector4> _vialShape = new(MaxVials), _vialTint = new(MaxVials);
    private static readonly int VialsId = Shader.PropertyToID("_Vials"), VialTintId = Shader.PropertyToID("_VialTint"), VialFrameId = Shader.PropertyToID("_VialFrame"),
        VialWayId = Shader.PropertyToID("_VialWay"), VialWayTempId = Shader.PropertyToID("_JustachaeNvgVialWay"),
        VialSeenTempId = Shader.PropertyToID("_JustachaeNvgVialSeen");

    // The vials in the view this frame.
    private static bool TritiumSeen(RenderTextureDescriptor size, Camera camera)
    {
        _vialsSeen.Clear();
        if (_tube == null || _body == null || TritiumBrightness <= 0f || _lensPlaced.Length == 0)
            return false;
        Transform eye = camera.transform;
        Vector3 from = eye.position, right = eye.right, up = eye.up, ahead = eye.forward;
        Vector3 lens = ObjectiveAt(from, ahead);
        FindVials(lens);
        Matrix4x4 steady = camera.nonJitteredProjectionMatrix;
        float pixelsPerRadian = 0.5f * size.height * steady.m11;
        if (_heldVials != null)
            SeeVials(_vialsSeen, _heldVials, true, VialRange, DefocusAperture, lens, from, right, up, ahead, steady, pixelsPerRadian, size);
        foreach (VialHolder holder in _holdersNear)
            SeeVials(_vialsSeen, holder, false, VialRange, DefocusAperture, lens, from, right, up, ahead, steady, pixelsPerRadian, size);
        return _vialsSeen.Count > 0;
    }

    private static Vector3 ObjectiveAt(Vector3 from, Vector3 ahead) =>
        from + ahead * Mathf.Clamp(Vector3.Dot(_lensRestPlaces[0].MultiplyPoint3x4(_objectiveFront), ahead), 0f, MaxEyeDistance);

    private static bool _vialsNoted;

    // Added to `seen`, which must be a picture of our own.
    private static void LayTritium(CommandBuffer buffer, RenderTargetIdentifier seen, RenderTextureDescriptor size, Camera camera)
    {
        Transform eye = camera.transform;
        Vector3 right = eye.right, up = eye.up, ahead = eye.forward, lens = ObjectiveAt(eye.position, ahead);
        Matrix4x4 steady = camera.nonJitteredProjectionMatrix;
        _vialsSeen.Sort(ByDistance);
        int count = Mathf.Min(_vialsSeen.Count, MaxVials), drawn = 0;
        RenderTargetIdentifier ways = new(VialWayTempId);
        buffer.GetTemporaryRT(VialWayTempId, MaxVials * VialTile, VialTile, 0, FilterMode.Bilinear, RenderTextureFormat.R8);
        buffer.SetRenderTarget(ways);
        buffer.ClearRenderTarget(false, true, Color.clear);
        for (int k = 0; k < count; k++)
        {
            VialSeen vial = _vialsSeen[k];
            _vialShape[k] = vial.Shape;
            _vialTint[k] = vial.Tint;
            if (vial.InHand)
                drawn += DrawWay(buffer, vial.At, lens, right, up, ahead, k);
        }
        buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
        buffer.SetRenderTarget(seen);
        buffer.SetGlobalTexture(VialWayId, ways);
        Matrix4x4 jittered = camera.projectionMatrix;
        float near = camera.nearClipPlane, far = camera.farClipPlane;
        buffer.SetGlobalVector(SightMetresId, new Vector4((far / near - 1f) / far, 1f / far, 0f, 0f));
        buffer.SetGlobalVector(VialFrameId, new Vector4(size.width, size.height, -0.5f * (jittered.m02 - steady.m02), -0.5f * (jittered.m12 - steady.m12)));
        _tube.SetVectorArray(VialsId, _vialShape);
        _tube.SetVectorArray(VialTintId, _vialTint);
        buffer.DrawProcedural(Matrix4x4.identity, _tube!, VialPass, MeshTopology.Triangles, count * 6);
        buffer.ReleaseTemporaryRT(VialWayTempId);
        if (_vialsNoted || !_vialsSeen[0].InHand)
            return;
        _vialsNoted = true;
        Plugin.Log?.LogInfo($"Eyepieces: {count} tritium vial(s) before the lens, the nearest {_vialsSeen[0].Distance * 1000f:0} mm off, a disc of {_vialsSeen[0].Shape.z:0} pixels' radius; {drawn} part(s) drawn for what stands in their way.");
    }

    private static void SeeVials(List<VialSeen> into, VialHolder holder, bool inHand, float range, float aperture, Vector3 lens, Vector3 from, Vector3 right, Vector3 up, Vector3 ahead, Matrix4x4 steady, float pixelsPerRadian, RenderTextureDescriptor size)
    {
        foreach ((Transform sight, Vector3[] places, Color tint) in holder.Sights)
        {
            if (sight == null || !sight.gameObject.activeInHierarchy)
                continue;
            Matrix4x4 toWorld = sight.localToWorldMatrix;
            Vector3 opens = toWorld.MultiplyVector(Vector3.up).normalized;
            foreach (Vector3 place in places)
            {
                Vector3 at = toWorld.MultiplyPoint3x4(place), toLens = lens - at, seen = at - from;
                float distance = toLens.magnitude, depth = Vector3.Dot(seen, ahead);
                if (distance < 0.02f || distance > range || depth < 0.01f || Vector3.Dot(-toLens, ahead) < VialOwnPost * 2f)
                    continue;
                // It glows out of its open end, toward whoever looks along the sight.
                float facing = Mathf.Clamp01(Vector3.Dot(opens, toLens / distance) * 3f);
                float x = 0.5f + 0.5f * steady.m00 * Vector3.Dot(seen, right) / depth, y = 0.5f + 0.5f * steady.m11 * Vector3.Dot(seen, up) / depth;
                float radius = aperture * 0.5f / distance * pixelsPerRadian, glow = VialGlow * TritiumBrightness * facing;
                if (facing <= 0f || x < -3f * radius / size.width || x > 1f + 3f * radius / size.width || y < -3f * radius / size.height || y > 1f + 3f * radius / size.height)
                    continue;
                // (A disc smaller than the least drawn keeps its light, not its brightness.)
                if (radius < VialMinRadius)
                {
                    glow *= radius * radius / (VialMinRadius * VialMinRadius);
                    radius = VialMinRadius;
                }
                into.Add(new VialSeen { Distance = distance, At = at, InHand = inHand, Shape = new Vector4(x, y, radius, glow), Tint = new Vector4(tint.r, tint.g, tint.b, inHand ? 0f : depth) });
            }
        }
    }

    // The gun's parts between a vial and the aperture, as the vial sees them, the aperture's circle filling its tile: the disc's
    // point (x, y) is lit through the aperture's point across from it, (-x, -y).
    private static int DrawWay(CommandBuffer buffer, Vector3 vial, Vector3 lens, Vector3 right, Vector3 up, Vector3 ahead, int tile)
    {
        Vector3 to = lens - vial;
        float deep = -Vector3.Dot(to, ahead), radius = DefocusAperture * 0.5f;
        Matrix4x4 view = Matrix4x4.identity, projection = Matrix4x4.zero;
        view.SetRow(0, new Vector4(right.x, right.y, right.z, -Vector3.Dot(right, vial)));
        view.SetRow(1, new Vector4(up.x, up.y, up.z, -Vector3.Dot(up, vial)));
        view.SetRow(2, new Vector4(ahead.x, ahead.y, ahead.z, -Vector3.Dot(ahead, vial)));
        projection.m00 = projection.m11 = -deep / radius;
        projection.m02 = -Vector3.Dot(to, right) / radius;
        projection.m12 = -Vector3.Dot(to, up) / radius;
        projection.m22 = -(deep + VialOwnPost) / (deep - VialOwnPost);
        projection.m23 = -2f * deep * VialOwnPost / (deep - VialOwnPost);
        projection.m32 = -1f;
        buffer.SetViewport(new Rect(tile * VialTile, 0f, VialTile, VialTile));
        buffer.SetViewProjectionMatrices(view, projection);
        Bounds along = new(vial, Vector3.zero);
        along.Encapsulate(lens);
        along.Expand(2f * DefocusAperture);
        int drawn = 0;
        foreach ((Renderer renderer, int subs) in _heldParts)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || !along.Intersects(renderer.bounds))
                continue;
            for (int s = 0; s < subs; s++)
                buffer.DrawRenderer(renderer, _tube, s, LensSolidPass);
            drawn++;
        }
        // A magnified sight is a closed tube: the light that goes into it does not go straight on to the objective.
        if (OpticPicture.LensNow is { } glass && glass != null && glass.enabled && glass.gameObject.activeInHierarchy)
            buffer.DrawRenderer(glass, _tube, 0, LensSolidPass);
        return drawn;
    }

    // The things with vials near the lens: the gun in hand; what lies about, the game's own list of it gone through a few
    // each frame; and the guns others hold. Each looked through once, those in hands again every few seconds.
    private const float VialRescan = 3f, VialForget = 30f;

    private static void FindVials(Vector3 lens)
    {
        GameWorld? world = Singleton<GameWorld>.Instance;
        Player? player = NewCameraSwitch.MainPlayer;
        Transform? weapon = player?.ProceduralWeaponAnimation?.HandsContainer?.Weapon;
        float now = Time.time;
        _heldVials = weapon != null ? Holder(weapon, now, VialRescan) : null;
        if (_heldVials is { Sights.Length: 0 })
            _heldVials = null;
        if (_heldVials != null && (_heldPartsOf != weapon!.Pointer || now - _heldPartsAt > VialRescan))
        {
            _heldPartsOf = weapon.Pointer;
            _heldPartsAt = now;
            FindHeldParts(weapon);
        }
        if (world == null)
            return;
        float range = OpticPicture.LensNow != null ? VialRangeSight : VialRange, reach = range * range;
        _vialSearches = VialSearchesEachFrame;
        var loot = world.LootItems;
        int count = loot != null ? loot.Count : 0;
        for (int i = 0; i < Mathf.Min(LootEachFrame, count); i++)
        {
            _lootAt = (_lootAt + 1) % count;
            LootItem? item = loot!.GetByIndex(_lootAt);
            if (item != null && (item.transform.position - lens).sqrMagnitude < reach)
            {
                // (A few looked through each frame at most; the list comes round again.)
                if (!_holders.ContainsKey(item.transform.Pointer) && _vialSearches-- <= 0)
                    break;
                Holder(item.transform, now, float.PositiveInfinity).Near = now;
            }
        }
        if (Time.frameCount % 30 != 0)
            return;
        if (world.AllAlivePlayersList is { } players)
        {
            for (int i = 0; i < players.Count; i++)
            {
                Player other = players[i];
                if (other == null || Il2.Same(other, player) || (other.Position - lens).sqrMagnitude >= reach)
                    continue;
                Transform? held = other.ProceduralWeaponAnimation?.HandsContainer?.Weapon;
                if (held != null)
                    Holder(held, now, VialRescan).Near = now;
            }
        }
        _holdersNear.Clear();
        _holdersGone.Clear();
        foreach (KeyValuePair<IntPtr, VialHolder> entry in _holders)
        {
            VialHolder holder = entry.Value;
            if (holder.Root == null || now - Mathf.Max(holder.Near, holder.Searched) > VialForget)
                _holdersGone.Add(entry.Key);
            else if (holder.Sights.Length > 0 && !ReferenceEquals(holder, _heldVials))
                _holdersNear.Add(holder);
        }
        foreach (IntPtr gone in _holdersGone)
            _holders.Remove(gone);
    }

    private static VialHolder Holder(Transform root, float now, float rescan)
    {
        if (_holders.TryGetValue(root.Pointer, out VialHolder? known) && known.Root != null && now - known.Searched <= rescan)
            return known;
        known = new VialHolder { Root = root, Searched = now, Near = now };
        List<(Transform, Vector3[], Color)>? found = null;
        foreach (MeshFilter mesh in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (VialsOf.TryGetValue(mesh.name, out (Vector3[] At, Color Tint) vials))
                (found ??= new()).Add((mesh.transform, vials.At, vials.Tint));
        }
        if (found != null)
            known.Sights = found.ToArray();
        _holders[root.Pointer] = known;
        return known;
    }

    // The gun's solid parts, each of its finest level.
    private static void FindHeldParts(Transform weapon)
    {
        List<(Renderer, int)> parts = new();
        foreach (Renderer renderer in weapon.GetComponentsInChildren<Renderer>(true))
        {
            Mesh? mesh = renderer.TryCast<SkinnedMeshRenderer>() is { } skin ? skin.sharedMesh
                : renderer.TryCast<MeshRenderer>() != null ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;
            if (mesh != null && Opaque(Il2.CopyMaterials(renderer.sharedMaterials)) && FinestLevel(renderer))
                parts.Add((renderer, mesh.subMeshCount));
        }
        _heldParts = parts.ToArray();
    }

    private static void ReleaseTritium()
    {
        _holders.Clear();
        _holdersNear.Clear();
        _heldVials = null;
        _heldParts = Array.Empty<(Renderer, int)>();
        _heldPartsOf = IntPtr.Zero;
    }
}
