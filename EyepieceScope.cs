using System;
using System.Text.RegularExpressions;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// A magnified sight looked through with the goggles down: its light leaves the eyepiece through its exit pupil (the
// objective's diameter over the magnification), and only what of that the goggles' objective takes in reaches the tube. So
// the sight's picture is as bright as the pupil's disc over the objective's own, all over its field: the higher the power, the
// dimmer, while the tube's noise, laid on after, stays as it was.
// Not a sight with night vision or thermal of its own: its eyepiece shows a screen, whose light has nothing to do with the
// objective or the power, and reaches the tube whole, as in the game's own picture (the user's comparison, 2026-12-25).
// (From NightVisionScope.cs for the SPT 5.0.0 line. The blur of what is near keeps the sight's picture sharp by itself,
// EyepieceDefocus.cs.)
internal static partial class NightVisionEyepieces
{
    private const int SightLightPass = 11, ScreenLightPass = 16;
    private const float DefaultScopeObjective = 0.032f;  // a sight's objective when its name gives none (m)
    // "..._4_16x56" 56 mm; the PSO-1's "4\u00d724"; the Advance Dual Optic's "3_9x_42".
    private static readonly Regex ObjectiveInName = new(@"\d+(?:[.,]\d+)?[x\u00d7]_?(\d+)", RegexOptions.Compiled);
    private static readonly int DimmedId = Shader.PropertyToID("_JustachaeNvgDimmed"), SightLightId = Shader.PropertyToID("_SightLight"), SightFrameId = Shader.PropertyToID("_SightFrame"), SightMetresId = Shader.PropertyToID("_SightMetres");

    // The sight last looked through: read from its item once, not each frame.
    private static IntPtr _sightOf;
    private static int _sightScope;
    private static float _sightObjective, _sightLeast, _sightMost, _sightWidest;   // (m, powers, degrees at the least power; 0: not a smooth one)
    private static float _sightNoted;

    // The frame as its light reaches the tube, in DimmedId (to be let go of by the caller); false when it is the frame itself.
    private static bool SightDimmed(CommandBuffer buffer, RenderTargetIdentifier frame, RenderTextureDescriptor size, Camera camera, out RenderTargetIdentifier reaching)
    {
        reaching = frame;
        // (The bare eye aiming beside a monocular looks through the sight without the goggles.)
        if (_tube == null || TwoEyes.BareAimShare > 0.5f || OpticPicture.LensNow is not { } lens || lens == null || !lens.enabled || !lens.gameObject.activeInHierarchy)
            return false;
        if (OpticPicture.BareScreenNow)
        {
            // Looked at itself, all its light reaches the tube, which is white with it many times over: not taken past white,
            // or the near blur would spread it far past the screen.
            Il2.Once("Eyepieces: a bare screen in the goggles: blurred as near as it is, its light held at the tube's white.");
            LayOnLens(buffer, frame, size, camera, lens, 1.2f / FilterGain / 3f, ScreenLightPass, out reaching);
            return true;
        }
        if (SightHasScreen)
        {
            Il2.Once("Eyepieces: a sight with a screen of its own in the goggles: all of its light reaches the tube.");
            return false;
        }
        Player? player = NewCameraSwitch.MainPlayer;
        if (player == null || Scopes.Current(player.ProceduralWeaponAnimation) is not { IsOptic: true } scope || scope.Mod is not { } mod)
            return false;
        float power = SightPower(mod, OpticPicture.FieldNow), pupil = _sightObjective / power;
        float light = Mathf.Min(1f, pupil * pupil / (DefocusAperture * DefocusAperture));
        if (Mathf.Abs(power - _sightNoted) > 0.5f)
        {
            _sightNoted = power;
            Il2.Once($"Eyepieces: {mod.Item.Template._name} at {power:0.0}x, objective {_sightObjective * 1000f:0} mm: {light * 100f:0.0}% of its light reaches the tube.");
        }
        if (light > 0.999f)
            return false;
        LayOnLens(buffer, frame, size, camera, lens, light, SightLightPass, out reaching);
        return true;
    }

    private static void LayOnLens(CommandBuffer buffer, RenderTargetIdentifier frame, RenderTextureDescriptor size, Camera camera, Renderer lens, float light, int pass, out RenderTargetIdentifier reaching)
    {
        Matrix4x4 steady = camera.nonJitteredProjectionMatrix, jittered = camera.projectionMatrix;
        float near = camera.nearClipPlane, far = camera.farClipPlane;
        reaching = new RenderTargetIdentifier(DimmedId);
        buffer.GetTemporaryRT(DimmedId, size, FilterMode.Bilinear);
        buffer.Blit(frame, reaching);
        buffer.SetGlobalFloat(SightLightId, light);
        buffer.SetGlobalVector(SightFrameId, new Vector4(1f / size.width, 1f / size.height, -0.5f * (jittered.m02 - steady.m02), -0.5f * (jittered.m12 - steady.m12)));
        // (The depth reversed, as on every machine this game runs on.)
        buffer.SetGlobalVector(SightMetresId, new Vector4((far / near - 1f) / far, 1f / far, 0f, 0f));
        buffer.SetRenderTarget(reaching);
        buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, steady);
        buffer.DrawRenderer(lens, _tube, 0, pass);
        buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, jittered);
    }

    // The sight's power now. A smooth one's by its camera's field, the widest at the least power (the game's own figure is
    // one end of it only); any other's from the game's table, by the mode it is in.
    private static float SightPower(SightComponent mod, float field)
    {
        if (mod.Pointer != _sightOf || mod.SelectedScope != _sightScope)
        {
            _sightOf = mod.Pointer;
            _sightScope = mod.SelectedScope;
            _sightNoted = 0f;
            _sightWidest = 0f;
            ItemTemplate template = mod.Item.Template;
            // (Of this scope of the sight's alone: the iron sight or red dot on top of it is another, at 1x.)
            if (template.TryCast<SightModTemplate>() is { IsAdjustableOptic: true } smooth && smooth.Zooms is { } zooms && _sightScope >= 0 && _sightScope < zooms.Length && zooms[_sightScope] is { Length: > 0 } powers)
            {
                _sightLeast = _sightMost = powers[0];
                for (int i = 1; i < powers.Length; i++)
                {
                    _sightLeast = Mathf.Min(_sightLeast, powers[i]);
                    _sightMost = Mathf.Max(_sightMost, powers[i]);
                }
                _sightLeast = Mathf.Max(_sightLeast, 1f);
                _sightWidest = smooth.MinMaxFov.x;
            }
            _sightObjective = DefaultScopeObjective;
            MatchCollection found = ObjectiveInName.Matches(template._name ?? "");
            if (found.Count > 0 && float.TryParse(found[found.Count - 1].Groups[1].Value, out float mm) && mm >= 15f && mm <= 80f)
                _sightObjective = mm / 1000f;
        }
        if (_sightWidest > 0.01f && field > 0.01f && _sightMost > _sightLeast + 0.01f)
            return Mathf.Clamp(_sightLeast * Mathf.Tan(_sightWidest * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(field * 0.5f * Mathf.Deg2Rad), _sightLeast, _sightMost);
        return Mathf.Max(mod.GetCurrentOpticZoom(), 1f);
    }
}
