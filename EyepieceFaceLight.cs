using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using EFT.Visual;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace EFTNewCamera;

// The eyepieces' light on the wearer's face: each lens throws the picture it shows back toward the eye, and seen from
// outside it lights the eye sockets, the bridge of the nose and the cheeks. Every point of the lens sends its light over the
// eyepiece's field of view, so at the face, an eye relief out, the light is the lens's disc spread by that field: a spot light
// on each lens's axis, behind it, throws that profile from its cookie. In the colour of the goggles' phosphor. On the player's
// own goggles as bright as each tube is (warming up, dying away); on the player's models shown elsewhere (the overview, the
// inventory, the loading screen) and on anyone else's, while they are switched on. The game's own light there, a green point
// at the eye 5 cm all round, is off meanwhile.
// (From NightVisionFaceLight.cs and NightVisionPreviewMounts.cs for the SPT 5.0.0 line. Plain lights, not the game's volumetric
// ones: the light goes through a finger's breadth of air, which sends nothing to be seen to the side.)
internal static partial class NightVisionEyepieces
{
    private const float FaceLightRange = 0.15f;        // m, beyond the lens
    private const float FaceField = 40f;                // degrees, an eyepiece's
    private const float FaceLightIntensity = 10f;
    private const float OthersFaceLightReach = 25f;     // m: beyond it a face is some pixels wide, its light left out
    private const int CookieSize = 128;

    private sealed class FaceGlow
    {
        internal Transform Body = null!;
        internal GameObject? Model;             // the slot's model it is on (none: the goggles worn)
        internal NightVisionDevice? Switch;
        internal bool Others;                   // another player's in the raid: lit near the camera only
        internal bool Lit;
        internal readonly List<(Light Light, float Behind, int Tube)> Lights = new();
    }

    private static readonly Dictionary<int, Texture2D> FaceCookies = new();   // by lens radius (0.01 mm)
    private static readonly List<FaceGlow> _shownGlows = new();
    private static FaceGlow? _wornGlow;

    private static FaceGlow MakeGlow(Transform body, Device kind, NightVisionDevice? device)
    {
        FaceGlow glow = new() { Body = body, Switch = device };
        float half = FaceField * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i < kind.Tubes.Length; i++)
        {
            // One for each lens of its own (an eyecup's single lens is listed twice, a monocular's four times).
            bool repeated = false;
            for (int j = 0; j < i; j++)
                repeated |= kind.Tubes[j].Centre == kind.Tubes[i].Centre;
            if (repeated)
                continue;
            Tube tube = kind.Tubes[i];
            Vector3 normal = tube.Normal.normalized;
            Vector3 floor = tube.LensRadius > 0f ? tube.Lens : tube.Centre - normal * kind.FloorDepth;
            float radius = tube.LensRadius > 0f ? tube.LensRadius : kind.LensRadius;
            // As far behind the lens as the lens is wide for the field, its cone reaching the light's rim at the face.
            float spread = EyeRelief * Mathf.Tan(half), behind = radius / Mathf.Tan(half);
            GameObject holder = new("Justachae NVG face light") { layer = body.gameObject.layer };
            holder.transform.SetParent(body, false);
            holder.transform.localPosition = floor - normal * behind;
            holder.transform.localRotation = Quaternion.LookRotation(normal, Vector3.forward);
            Light light = holder.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 2f * Mathf.Atan((radius + spread) / (behind + EyeRelief)) * Mathf.Rad2Deg;
            light.cookie = FaceCookie(radius, spread);
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            light.enabled = false;
            glow.Lights.Add((light, behind, i));
        }
        return glow;
    }

    private static void DropGlow(FaceGlow glow)
    {
        foreach ((Light light, float _, int _) in glow.Lights)
        {
            if (light != null)
                UnityEngine.Object.Destroy(light.gameObject);
        }
        glow.Lights.Clear();
        // The game's own light back as the game has it. (The worn goggles': KeepGlow.)
        if (glow.Model is not null && glow.Switch != null && glow.Switch._light is { } own && own != null)
            own.enabled = glow.Switch._nightVision?.Togglable is { On: true };
    }

    private static void Shine(FaceGlow glow, bool lit, float[]? powers)
    {
        if (!lit && !glow.Lit)
            return;
        glow.Lit = lit;
        Color color = lit ? Phosphor(glow.Switch?._nightVision) : Color.black;
        float scale = lit ? glow.Body.lossyScale.x : 1f;
        foreach ((Light light, float behind, int tube) in glow.Lights)
        {
            if (light == null)
                continue;
            float power = !lit ? 0f : powers == null ? 1f : powers[tube];
            light.enabled = power > 0.01f;
            if (power <= 0.01f)
                continue;
            light.color = color;
            light.intensity = FaceLightIntensity * power;
            light.range = (behind + FaceLightRange) * scale;
        }
    }

    private static IntPtr _phosphorOf;
    private static Color _phosphor = Color.white;

    private static Color Phosphor(NightVisionComponent? component)
    {
        if (component == null)
            return Color.white;
        if (component.Pointer == _phosphorOf)
            return _phosphor;
        Color color = component.Template.Color;
        float brightest = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        _phosphorOf = component.Pointer;
        return _phosphor = brightest > 1e-4f ? color / brightest : Color.white;
    }

    // The goggles worn, once a frame, by what each of their tubes gives.
    private static void LightOwnFace(bool lit)
    {
        if (_wornGlow == null || _body == null)
            return;
        Shine(_wornGlow, lit, _power);
        if (lit)
            Il2.Once($"Eyepieces: their light is on the wearer's face, from {_wornGlow.Lights.Count} lens(es).");
    }

    private static void ShowGlow(GameObject model, Transform body, Device kind, NightVisionDevice device, bool others)
    {
        ForgetGlow(model);
        FaceGlow glow = MakeGlow(body, kind, device);
        glow.Model = model;
        glow.Others = others;
        _shownGlows.Add(glow);
    }

    private static void ForgetGlow(GameObject model)
    {
        for (int i = _shownGlows.Count - 1; i >= 0; i--)
        {
            if (!Il2.Same(_shownGlows[i].Model, model))
                continue;
            DropGlow(_shownGlows[i]);
            _shownGlows.RemoveAt(i);
        }
    }

    private static void UpdateShownGlows()
    {
        Camera? eye = _shownGlows.Count > 0 ? NewCameraSwitch.GameCamera : null;
        Vector3 from = eye != null ? eye.transform.position : Vector3.zero;
        for (int i = _shownGlows.Count - 1; i >= 0; i--)
        {
            FaceGlow glow = _shownGlows[i];
            if (glow.Model == null || glow.Body == null || glow.Switch == null || !NewCameraSwitch.Enabled || Il2.Same(glow.Switch, _worn))
            {
                DropGlow(glow);
                _shownGlows.RemoveAt(i);
                continue;
            }
            bool lit = glow.Switch._nightVision?.Togglable is { On: true } && glow.Body.gameObject.activeInHierarchy;
            if (lit && glow.Others)
                lit = eye != null && (glow.Body.position - from).sqrMagnitude < OthersFaceLightReach * OthersFaceLightReach;
            Light? own = glow.Switch._light;
            if (own != null && own.enabled)
                own.enabled = false;
            Shine(glow, lit, null);
            if (lit)
                Il2.Once($"Eyepieces: their light is on the face of {(glow.Others ? "another player" : "a model of the player shown apart")}.");
        }
    }

    // The light across the spot's cone at the face: at r from the axis, the share of a disc of the field's spread there
    // (centred at r) that the lens's disc covers, against the most it can.
    private static Texture2D FaceCookie(float radius, float spread)
    {
        int key = Mathf.RoundToInt(radius * 1e5f);
        if (FaceCookies.TryGetValue(key, out Texture2D? cached) && cached != null)
            return cached;
        Texture2D cookie = new(CookieSize, CookieSize, TextureFormat.RGBA32, false)
        {
            name = "Justachae NVG face light", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
        };
        Il2CppStructArray<Color32> pixels = new(CookieSize * CookieSize);
        const float half = CookieSize * 0.5f;
        float reach = radius + spread, most = Mathf.PI * Mathf.Min(radius, spread) * Mathf.Min(radius, spread);
        for (int y = 0; y < CookieSize; y++)
        {
            for (int x = 0; x < CookieSize; x++)
            {
                float u = Mathf.Sqrt((x + 0.5f - half) * (x + 0.5f - half) + (y + 0.5f - half) * (y + 0.5f - half)) / half;
                byte share = (byte)(255f * Mathf.Clamp01(u >= 1f ? 0f : Overlap(radius, spread, u * reach) / most));
                pixels[y * CookieSize + x] = new Color32(share, share, share, share);
            }
        }
        cookie.SetPixels32(pixels);
        cookie.Apply(false, true);
        FaceCookies[key] = cookie;
        return cookie;
    }

    // The area two discs share, of radii a and b, their centres d apart.
    private static float Overlap(float a, float b, float d)
    {
        if (d >= a + b)
            return 0f;
        if (d <= Mathf.Abs(a - b))
            return Mathf.PI * Mathf.Min(a, b) * Mathf.Min(a, b);
        float alpha = Mathf.Acos(Mathf.Clamp((d * d + a * a - b * b) / (2f * d * a), -1f, 1f));
        float beta = Mathf.Acos(Mathf.Clamp((d * d + b * b - a * a) / (2f * d * b), -1f, 1f));
        return a * a * (alpha - Mathf.Sin(2f * alpha) * 0.5f) + b * b * (beta - Mathf.Sin(2f * beta) * 0.5f);
    }
}
