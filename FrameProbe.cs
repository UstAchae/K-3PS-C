using EFT;
using UnityEngine;

namespace EFTNewCamera;

// Evidence only (2.0.92): the user's "瞄准的时候还是卡卡的", 2026-12-22. Every 5 s in a raid, one line for the frames
// aimed and one for the rest: how many, the mean and the slowest frame, how many took over 50 ms, the garbage
// collections meanwhile, and whether a scope's camera drew. Changes nothing; no allocation per frame.
internal sealed class FrameProbe : MonoBehaviour
{
    private const float Every = 5f;
    private const int MostLines = 120;
    private struct Tally { public int Frames, Slow; public double Sum; public float Max; }
    private Tally _aimed, _rest;
    private float _since = -1f;
    private int _gcAt, _lines, _opticFrames;

    internal static void Install()
    {
        var go = new GameObject("Justachae frame probe") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<FrameProbe>();
    }

    private void Update()
    {
        if (_lines >= MostLines)
            return;
        Player? player = Comfort.Common.Singleton<GameWorld>.Instantiated ? Comfort.Common.Singleton<GameWorld>.Instance.MainPlayer : null;
        if (player == null)
        {
            _since = -1f;
            return;
        }
        float now = Time.realtimeSinceStartup;
        if (_since < 0f)
        {
            _since = now;
            _gcAt = System.GC.CollectionCount(0);
            _aimed = _rest = default;
            _opticFrames = 0;
            return;
        }
        float ms = Time.unscaledDeltaTime * 1000f;
        bool aiming = player.HandsController is Player.FirearmController fc && fc.IsAiming;
        if (aiming)
            Add(ref _aimed, ms);
        else
            Add(ref _rest, ms);
        Camera? optic = EFT.CameraControl.CameraManager.Instance?.OpticCameraManager?.Camera;
        if (optic != null && optic.isActiveAndEnabled)
            _opticFrames++;
        if (now - _since < Every)
            return;
        int gc = System.GC.CollectionCount(0) - _gcAt;
        NewCameraPlugin.Log?.LogInfo($"Frame probe: aimed {Line(_aimed)} | not aimed {Line(_rest)} | GC {gc}, scope camera on {_opticFrames} frames");
        _lines++;
        _since = -1f;
    }

    private static void Add(ref Tally t, float ms)
    {
        t.Frames++;
        t.Sum += ms;
        if (ms > t.Max)
            t.Max = ms;
        if (ms > 50f)
            t.Slow++;
    }

    private static string Line(Tally t) =>
        t.Frames == 0 ? "-" : $"{t.Frames} frames, mean {t.Sum / t.Frames:F1} ms, slowest {t.Max:F0} ms, over 50 ms {t.Slow}";
}
