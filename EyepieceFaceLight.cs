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
// And, at the user's wish, in the air on its way there (NvgAirLight.shader): far stronger than air would show it, and by
// the game's own setting for volumetric light: none with it off, fewer slices with it low. Not drawn by the game's volumetric lights, which only its main and scope cameras draw: the models shown apart
// would have none.
// (From NightVisionFaceLight.cs and NightVisionPreviewMounts.cs for the SPT 5.0.0 line.)
internal static partial class NightVisionEyepieces
{
    private const float FaceLightRange = 0.15f;        // m, beyond the lens
    private const float FaceField = 40f;                // degrees, an eyepiece's
    private const float FaceLightIntensity = 10f;
    private const float OthersFaceLightReach = 25f;     // m: beyond it a face is some pixels wide, its light left out
    private const int CookieSize = 128;
    private const float AirGlow = 0.2f;                 // the frame's light, a way across the whole beam
    private const float AirReach = 0.045f;              // m, from the lens: past the eye, where the face has cut it off
    private const float AirFrom = 0.2f, AirWhole = 0.35f;   // m: the camera by the eyepiece looks through the beam, not at it
    private const int SlicesHigh = 32, SlicesLow = 16;
    private static int _slicesNow;                      // 0: the game's volumetric light is off
    private static int _slicesRead;
    private static Material? _air;
    private static Mesh? _airHigh, _airLow;
    private static readonly int AirId = Shader.PropertyToID("_Air"), AirLightId = Shader.PropertyToID("_AirLight"), SlicesId = Shader.PropertyToID("_Slices");

    private sealed class AirBeam
    {
        internal MeshRenderer Renderer = null!;
        internal Material Material = null!;
        internal MeshFilter Filter = null!;
        internal int Slices;
    }

    private sealed class FaceGlow
    {
        internal Transform Body = null!;
        internal GameObject? Model;             // the slot's model it is on (none: the goggles worn)
        internal NightVisionDevice? Switch;
        internal bool Others;                   // another player's in the raid: lit near the camera only
        internal bool Lit;
        internal readonly List<(Light Light, float Behind, int Tube, Transform? Pod)> Lights = new();
        internal readonly List<float> Radii = new();
        internal AirBeam[]? Air;                // one a light, made when first lit
    }

    private static readonly Dictionary<int, Texture2D> FaceCookies = new();   // by lens radius (0.01 mm)
    private static readonly List<FaceGlow> _shownGlows = new();
    private static FaceGlow? _wornGlow;

    private static FaceGlow MakeGlow(Transform body, Device kind, NightVisionDevice? device)
    {
        FaceGlow glow = new() { Body = body, Switch = device };
        float half = FaceField * 0.5f * Mathf.Deg2Rad;
        PodNodes? pods = ShownPods(kind, device);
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
            // (An eyepiece's light goes with its pod.)
            int pod = pods != null ? HangOnPod(holder.transform, body, pods) : -1;
            Light light = holder.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 2f * Mathf.Atan((radius + spread) / (behind + EyeRelief)) * Mathf.Rad2Deg;
            light.cookie = FaceCookie(radius, spread);
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            light.enabled = false;
            glow.Lights.Add((light, behind, i, pod >= 0 ? pods!.Nodes[pod][0] : null));
            glow.Radii.Add(radius);
        }
        return glow;
    }

    private static void DropGlow(FaceGlow glow)
    {
        foreach ((Light light, float _, int _, Transform? _) in glow.Lights)
        {
            if (light != null)
                UnityEngine.Object.Destroy(light.gameObject);
        }
        glow.Lights.Clear();
        if (glow.Air != null)
        {
            foreach (AirBeam beam in glow.Air)
            {
                if (beam.Material != null)
                    UnityEngine.Object.Destroy(beam.Material);
            }
            glow.Air = null;
        }
        // The game's own light back as the game has it. (The worn goggles': KeepGlow.)
        if (glow.Model is not null && glow.Switch != null && glow.Switch._light is { } own && own != null)
            own.enabled = glow.Switch._nightVision?.Togglable is { On: true };
    }

    // The game's volumetric light, as the player has it set: looked at once a second.
    private static float AirLight()
    {
        if (Time.frameCount >= _slicesRead)
        {
            _slicesRead = Time.frameCount + 60;
            EFT.Settings.Graphics.ESSRMode set = Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance?.Graphics?.Settings?.VolumetricLight?.Value ?? EFT.Settings.Graphics.ESSRMode.Off;
            int slices = set == EFT.Settings.Graphics.ESSRMode.Off ? 0 : set == EFT.Settings.Graphics.ESSRMode.Low ? SlicesLow : SlicesHigh;
            if (slices != _slicesNow)
                Plugin.Log?.LogInfo($"Eyepieces: their light in the air as the game's volumetric light: {set}, {slices} slices.");
            _slicesNow = slices;
        }
        return _slicesNow > 0 ? 1f : 0f;
    }

    private static Mesh Slices(int count)
    {
        Mesh? sheets = count == SlicesLow ? _airLow : _airHigh;
        if (sheets == null)
        {
            Vector3[] corners = new Vector3[count * 4];
            int[] triangles = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                corners[i * 4] = new Vector3(-1f, -1f, i);
                corners[i * 4 + 1] = new Vector3(1f, -1f, i);
                corners[i * 4 + 2] = new Vector3(1f, 1f, i);
                corners[i * 4 + 3] = new Vector3(-1f, 1f, i);
                int v = i * 4, t = i * 6;
                triangles[t] = triangles[t + 3] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            sheets = new Mesh { name = "Justachae NVG air light", hideFlags = HideFlags.DontSave };
            sheets.vertices = new Il2CppStructArray<Vector3>(corners);
            sheets.triangles = new Il2CppStructArray<int>(triangles);
            // (The shader places them; the bounds are the beam's, about the lens, in the light's frame.)
            sheets.bounds = new Bounds(new Vector3(0f, 0f, 0.05f), Vector3.one * 0.2f);
            if (count == SlicesLow)
                _airLow = sheets;
            else
                _airHigh = sheets;
        }
        return sheets;
    }

    // A beam's slices on each of its lights, going with it.
    private static AirBeam[] MakeAir(FaceGlow glow)
    {
        AirBeam[] made = new AirBeam[glow.Lights.Count];
        for (int i = 0; i < made.Length; i++)
        {
            (Light light, float behind, int _, Transform? _) = glow.Lights[i];
            Material material = new(_air!) { hideFlags = HideFlags.DontSave };
            material.SetVector(AirId, new Vector4(behind, glow.Radii[i], Mathf.Tan(FaceField * 0.5f * Mathf.Deg2Rad), AirReach));
            GameObject holder = light.gameObject;
            MeshFilter filter = holder.AddComponent<MeshFilter>();
            MeshRenderer renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            made[i] = new AirBeam { Renderer = renderer, Material = material, Filter = filter };
        }
        Il2.Once($"Eyepieces: their light is drawn in the air too.");
        return made;
    }

    private static void Shine(FaceGlow glow, bool lit, float[]? powers, float air, float share = 1f)
    {
        if (!lit && !glow.Lit)
            return;
        glow.Lit = lit;
        Color color = lit ? Phosphor(glow.Switch?._nightVision) : Color.black;
        float scale = lit ? glow.Body.lossyScale.x : 1f;
        if (air > 0.001f && lit && glow.Air == null && _air != null && glow.Lights.TrueForAll(l => l.Light != null))
            glow.Air = MakeAir(glow);
        for (int i = 0; i < glow.Lights.Count; i++)
        {
            (Light light, float behind, int tube, Transform? pod) = glow.Lights[i];
            if (light == null)
                continue;
            float power = !lit ? 0f : (powers == null ? 1f : powers[tube]) * share;
            if (pod is not null && pod != null)
                power *= 1f - Gone(Quaternion.Angle(pod.localRotation, Quaternion.identity));
            light.enabled = power > 0.01f;
            if (glow.Air != null && glow.Air[i].Renderer != null)
            {
                bool seen = power * air > 0.001f;
                glow.Air[i].Renderer.enabled = seen;
                if (seen && glow.Air[i].Slices != _slicesNow)
                {
                    glow.Air[i].Slices = _slicesNow;
                    glow.Air[i].Filter.sharedMesh = Slices(_slicesNow);
                    glow.Air[i].Material.SetFloat(SlicesId, _slicesNow);
                }
                if (seen)
                    glow.Air[i].Material.SetVector(AirLightId, color * (AirGlow * power * air));
            }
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
        // Not while the camera is the eye behind them: the face is not seen from there, and with the camera at one eye (aiming)
        // that tube's light lay on its own rubber, a green ring round the one eyepiece (the user's picture, 2026-12-25).
        float air = 0f, share = 1f;
        if (lit && _wornGlow.Lights.Count > 0 && _wornGlow.Lights[0].Light is { } first && first != null && NewCameraSwitch.GameCamera is { } eye && eye != null)
        {
            share = Mathf.InverseLerp(AirFrom, AirWhole, (first.transform.position - eye.transform.position).magnitude);
            air = AirLight() > 0f ? share : 0f;
            if (share <= 0f)
                Il2.Once("Eyepieces: their light on the face left out while the camera is the eye behind them.");
        }
        Shine(_wornGlow, lit, _power, air, share);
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
        if (_shownGlows.Count == 0)
            return;
        LoadShaders();
        Camera? eye = NewCameraSwitch.GameCamera;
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
            Shine(glow, lit, null, AirLight());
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
