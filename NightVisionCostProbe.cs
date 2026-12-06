using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using UnityEngine;

namespace EFTNewCamera;

// TEMPORARY (2026-12-06, the user: "再测一下"): what the near blur (F12 近处虚化) costs in the build as it ships, goggle
// down not aiming, and aiming. Taken out once read.
//
// In a raid, a minute after it starts, a night-vision goggle down (not thermal). Each phase runs while the player holds
// it (let go part way: the slice under way is dropped, the phase goes on when held again). The near blur on and off in
// turn, a slice of frames each (the first frames of each slice let go), many rounds, so what drifts falls on both alike.
// Written to the log as "NVG blur cost" lines: median frame time on and off, each round's medians, the difference.
internal static partial class NightVisionEyepieces
{
    private static readonly string[] BlurPhaseNames = { "DOWN (goggle down, not aiming)", "AIM (goggle down, aiming)" };
    private const int BlurRounds = 16, BlurWarm = 15, BlurCount = 60, BlurMax = 4096;
    private const float BlurRaidSettle = 60f;

    private sealed class BlurSamples
    {
        internal readonly float[] On = new float[BlurMax], Off = new float[BlurMax];
        internal int OnCount, OffCount, Round, Slice, Frame, Dropped;
        internal readonly float[] RoundOn = new float[BlurRounds], RoundOff = new float[BlurRounds];
        internal int RoundOnFrom, RoundOffFrom;
        internal bool Done;
    }

    private static readonly BlurSamples[] _blurPhases = { new BlurSamples(), new BlurSamples() };
    private static readonly float[] _blurSort = new float[BlurMax];
    private static int _blurPhase = -1, _blurSettle;
    private static float _blurRaidSince = -1f;
    private static Player? _blurPlayer;
    private static bool _blurKeptOn = true, _blurAllDone;

    // Each frame, from NewCameraPlugin.LateUpdate.
    internal static void CostProbeTick()
    {
        if (_blurAllDone)
            return;
        float frame = Time.unscaledDeltaTime * 1000f;
        int phase = BlurWantedPhase();
        if (_blurPhase >= 0 && phase != _blurPhase)
        {
            BlurSamples was = _blurPhases[_blurPhase];
            if (was.Frame > 0)
            {
                was.Dropped++;
                NewCameraPlugin.Log?.LogInfo($"NVG blur cost: {BlurPhaseNames[_blurPhase]} let go of part way; it goes on when held again.");
            }
            was.Frame = 0;
            NearBlurOn = _blurKeptOn;
            _blurPhase = -1;
        }
        if (phase < 0 || _blurPhases[phase].Done)
            return;
        if (_blurPhase < 0)
        {
            if (++_blurSettle < 60)
                return;
            _blurSettle = 0;
            _blurPhase = phase;
            _blurKeptOn = NearBlurOn;
            if (!_blurKeptOn)
            {
                NewCameraPlugin.Log?.LogInfo("NVG blur cost: the near blur is switched off in F12; nothing to measure.");
                _blurAllDone = true;
                _blurPhase = -1;
                return;
            }
            BlurReport(phase);
        }
        BlurSamples s = _blurPhases[phase];
        // Slices alternate on/off, starting on in even rounds and off in odd ones.
        bool off = (s.Slice + s.Round) % 2 == 1;
        if (s.Frame == 0)
            NearBlurOn = !off;
        s.Frame++;
        if (s.Frame > BlurWarm + 1)
        {
            if (off && s.OffCount < BlurMax)
                s.Off[s.OffCount++] = frame;
            else if (!off && s.OnCount < BlurMax)
                s.On[s.OnCount++] = frame;
        }
        if (s.Frame <= BlurWarm + BlurCount)
            return;
        s.Frame = 0;
        if (++s.Slice < 2)
            return;
        s.Slice = 0;
        s.RoundOn[s.Round] = BlurMedian(s.On, s.RoundOnFrom, s.OnCount - s.RoundOnFrom);
        s.RoundOff[s.Round] = BlurMedian(s.Off, s.RoundOffFrom, s.OffCount - s.RoundOffFrom);
        s.RoundOnFrom = s.OnCount;
        s.RoundOffFrom = s.OffCount;
        if (++s.Round < BlurRounds)
            return;
        s.Done = true;
        NearBlurOn = _blurKeptOn;
        _blurPhase = -1;
        BlurEnd(phase, s);
    }

    private static int BlurWantedPhase()
    {
        Player? player = Singleton<GameWorld>.Instance?.MainPlayer;
        if (player == null || player is HideoutPlayer || !player.IsYourPlayer)
            return -1;
        if (!ReferenceEquals(player, _blurPlayer))
        {
            _blurPlayer = player;
            _blurRaidSince = Time.unscaledTime;
        }
        if (Time.unscaledTime - _blurRaidSince < BlurRaidSettle)
            return -1;
        if (player.ThermalVisionObserver?.Component?.Togglable?.On == true)
            return -1;
        NightVisionComponent? night = player.NightVisionObserver?.Component;
        if (night?.Togglable == null || !night.Togglable.On)
            return -1;
        return player.HandsController != null && player.HandsController.IsAiming ? 1 : 0;
    }

    private static void BlurReport(int phase)
    {
        Camera? main = Camera.main;
        string input = "";
        if (main != null && main.TryGetComponent(out SSAA ssaa))
            input = $", render {ssaa.GetInputWidth()}x{ssaa.GetInputHeight()}";
        string sight = CameraManager.Instance?.OpticCameraManager?.CurrentOpticSight?.name ?? "none";
        NewCameraPlugin.Log?.LogInfo($"NVG blur cost: ===== {BlurPhaseNames[phase]} begins ===== version {NewCameraPlugin.PluginVersion}, map {Singleton<GameWorld>.Instance?.LocationId}, screen {Screen.width}x{Screen.height}{input}, frame cap {Application.targetFrameRate}, vsync {QualitySettings.vSyncCount}, GPU {SystemInfo.graphicsDeviceName}; device {(_body != null ? _device.Node : "none yet")}, clip-on {Interop.EyepieceFusion.ClaimedClipOn ?? "none"}, picture {(UseBrnvg ? Picture : PictureGame)}, sight {sight}.");
    }

    private static void BlurEnd(int phase, BlurSamples s)
    {
        float on = BlurMedian(s.On, 0, s.OnCount), off = BlurMedian(s.Off, 0, s.OffCount);
        string rounds = "";
        float spread = 0f;
        for (int r = 0; r < BlurRounds; r++)
        {
            float d = s.RoundOn[r] - s.RoundOff[r];
            rounds += (r > 0 ? " " : "") + d.ToString("F2");
        }
        // Half the range between the middle rounds' differences (a rough "good to").
        float[] diffs = new float[BlurRounds];
        for (int r = 0; r < BlurRounds; r++)
            diffs[r] = s.RoundOn[r] - s.RoundOff[r];
        System.Array.Sort(diffs);
        spread = (diffs[BlurRounds * 3 / 4] - diffs[BlurRounds / 4]) * 0.5f;
        var log = NewCameraPlugin.Log;
        log?.LogInfo($"NVG blur cost: ===== {BlurPhaseNames[phase]} done ({s.Dropped} slice(s) dropped) =====");
        log?.LogInfo($"NVG blur cost {phase}: near blur ON median {on:F2} ms ({1000f / on:F0} fps, n {s.OnCount}); OFF median {off:F2} ms ({1000f / off:F0} fps, n {s.OffCount}); NEAR BLUR COSTS {on - off:F2} ms (rounds' middle half spread +-{spread:F2}); each round on-off: [{rounds}]");
        if (_blurPhases[0].Done && _blurPhases[1].Done)
        {
            _blurAllDone = true;
            log?.LogInfo("NVG blur cost: BOTH PHASES DONE; the near blur put back as it was. This build measures nothing more.");
        }
        else
            log?.LogInfo($"NVG blur cost: still to do: {(_blurPhases[0].Done ? "" : "DOWN ")}{(_blurPhases[1].Done ? "" : "AIM")}");
    }

    private static float BlurMedian(float[] values, int from, int count)
    {
        if (count <= 0)
            return 0f;
        System.Array.Copy(values, from, _blurSort, 0, count);
        System.Array.Sort(_blurSort, 0, count);
        return _blurSort[count / 2];
    }
}
