using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// TEMPORARY (2.0.58; only with an ECOTI on the goggle): what drawing the device straight into the frame ahead of the scene (and each lens map by its half) saves over 2.0.55, and what the
// near blur and the ECOTI cost now. With a night-vision goggle down and not aiming, from ten seconds after: four
// configurations in turn, a slice of frames each, forward one round and backward the next, so a drift (heat, the view)
// falls on all alike. Nothing of the goggle itself is switched. Read off the log ("ONCE PROBE"), then taken out.
internal static class NightVisionOnceProbe
{
    private static readonly string[] Names = { "old: as 2.0.55", "new: drawn ahead of the scene", "new, near blur off", "new, ECOTI off" };
    private const int Rounds = 8, Count = 40, Warm = 15, WarmEcoti = 45, HoldSeconds = 10;
    private static readonly float[][] _medians = { new float[Rounds], new float[Rounds], new float[Rounds], new float[Rounds] };
    private static readonly float[] _slice = new float[Count];
    private static bool _done, _running, _ecotiOff, _patched, _blurWas;
    private static float _heldSince = -1f;
    private static int _round, _at, _frame, _cfgBefore = -1, _dropped;

    // K-ECOTI's own question whether its goggle is worn and down, answered no for its slices.
    private static bool NoEcoti(ref bool __result)
    {
        if (!_ecotiOff)
            return true;
        __result = false;
        return false;
    }

    private static void Patch()
    {
        _patched = true;
        MethodInfo? down = AccessTools.PropertyGetter(AccessTools.TypeByName("EcotiFusion.EnvgFusion"), "EnvgbDown");
        if (down != null)
            new Harmony("justachae.thirdpersoncamera.onceprobe").Patch(down, prefix: new HarmonyMethod(typeof(NightVisionOnceProbe), nameof(NoEcoti)));
        NewCameraPlugin.Log?.LogInfo("ONCE PROBE: ECOTI's switch " + (down != null ? "found" : "NOT found: its slices say nothing"));
    }

    private static bool Held()
    {
        Player? player = Singleton<GameWorld>.Instance?.MainPlayer;
        NightVisionComponent? night = player != null && player.IsYourPlayer ? player.NightVisionObserver?.Component : null;
        return night?.Togglable != null && night.Togglable.On && NightVisionEyepieces.OnceSeen && (_running || Interop.EyepieceFusion.ClaimedClipOn != null)
            && !(player!.HandsController != null && player.HandsController.IsAiming) && !Cursor.visible;
    }

    private static void Put(int cfg)
    {
        NightVisionEyepieces.DrawFirst = cfg != 0;
        // (On for the rest whatever it was set to; as it was once done.)
        NightVisionEyepieces.NearBlurOn = _running ? cfg != 2 : _blurWas;
        _ecotiOff = cfg == 3;
    }

    internal static void Tick()
    {
        if (_done)
            return;
        // (An ECOTI slice is let its own way to be: the eyepieces show either way.)
        if (!Held())
        {
            _heldSince = -1f;
            if (_running)
            {
                _running = false;
                _dropped++;
                _frame = 0;
                Put(1);
            }
            return;
        }
        if (_heldSince < 0f)
            _heldSince = Time.unscaledTime;
        if (Time.unscaledTime - _heldSince < (_round + _at > 0 ? 2 : HoldSeconds))
            return;
        if (!_running)
        {
            _running = true;
            _frame = 0;
            _blurWas = NightVisionEyepieces.NearBlurOn;
            if (!_patched)
                Patch();
            if (_round + _at == 0)
                NewCameraPlugin.Log?.LogInfo($"ONCE PROBE: begins, {Rounds} rounds, near blur {_blurWas}, {Screen.width}x{Screen.height}, frame cap {Application.targetFrameRate}, {NightVisionEyepieces.OnceNote}");
        }
        int cfg = _round % 2 == 0 ? _at : Names.Length - 1 - _at;
        if (_frame == 0)
            Put(cfg);
        int warm = cfg == 3 || _cfgBefore == 3 ? WarmEcoti : Warm;
        // (deltaTime is the frame before's: one more let go.)
        int n = _frame++ - warm - 1;
        if (n < 0)
            return;
        _slice[n] = Time.unscaledDeltaTime * 1000f;
        if (n < Count - 1)
            return;
        Array.Sort(_slice);
        _medians[cfg][_round] = _slice[Count / 2];
        _cfgBefore = cfg;
        _frame = 0;
        if (++_at < Names.Length)
            return;
        _at = 0;
        if (++_round >= Rounds)
            Finish();
    }

    private static void Finish()
    {
        _done = true;
        _running = false;
        Put(1);
        for (int c = 0; c < Names.Length; c++)
            NewCameraPlugin.Log?.LogInfo($"ONCE PROBE: {Names[c]}: mean {Mean(_medians[c]):F2} ms, rounds [{string.Join(" ", Array.ConvertAll(_medians[c], v => v.ToString("F2")))}]");
        Differ("drawn ahead saves", 0, 1);
        Differ("near blur costs", 1, 2);
        Differ("ECOTI costs", 1, 3);
        NewCameraPlugin.Log?.LogInfo($"ONCE PROBE: DONE ({_dropped} time(s) let go of); the new drawing stays on.");
    }

    // Round by round, so that what drifts falls out; the spread over the rounds says how far the mean is to be trusted.
    private static void Differ(string what, int a, int b)
    {
        var d = new float[Rounds];
        for (int r = 0; r < Rounds; r++)
            d[r] = _medians[a][r] - _medians[b][r];
        float mean = Mean(d), sum = 0f;
        foreach (float v in d)
            sum += (v - mean) * (v - mean);
        NewCameraPlugin.Log?.LogInfo($"ONCE PROBE: {what} {mean:F2} ms (+-{Mathf.Sqrt(sum / (Rounds - 1) / Rounds) * 2f:F2}), rounds [{string.Join(" ", Array.ConvertAll(d, v => v.ToString("F2")))}]");
    }

    private static float Mean(float[] v)
    {
        float sum = 0f;
        foreach (float x in v)
            sum += x;
        return sum / v.Length;
    }
}
