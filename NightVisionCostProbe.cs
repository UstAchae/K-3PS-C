using System.Diagnostics;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using UnityEngine;

namespace EFTNewCamera;

// What the night vision costs against the game's own, measured whole in one run (the user's, 2026-12-05: "做对比测量，
// 但是你做就给我做全了"). TEMPORARY: taken out once read.
//
// In a raid (not the hideout), a minute after it starts, with a night-vision goggle (not a thermal one) on the head, three
// phases, each once, each run while the player holds it (let go of part way, the slice under way is dropped and the phase
// goes on where it was once held again):
//   UP      goggle flipped up:          this mod on, this mod switched off (the game's own camera and picture).
//   DOWN    goggle down, not aiming:    the eyepieces' parts taken out one after another (CONFIGS), and this mod off.
//   AIM     goggle down, aiming:        the same.
// The configurations are taken in turn, a slice of frames each, round after round (forward one round, backward the next),
// so that what drifts while the player stands (the view, the AI, the time) falls on all alike; this mod switched off is a
// longer slice of its own after every second round (switching it takes the game's camera over and back). Each slice's
// first frames are let go (temporary textures made anew, the frame's history settled).
// Written to the log ("NVG cost" lines): each configuration's median frame time over all its frames, its mean, 10th and
// 90th percentile, its median in each round (how far one round strays from the next: what a difference can be trusted
// to), this mod's own CPU time a frame (its callbacks, its update, its image effect), and the game's own frame timing
// split (CPU main thread, render thread, GPU) where the game has it switched on. Then each part's cost, as the difference
// between one configuration and the next, and this mod against the game's own.
internal static partial class NightVisionEyepieces
{
    // Read by the eyepieces' steps (each taken out with all those before it on the list).
    internal static bool ProbeNoIr, ProbeNoTube, ProbeNoEffect, ProbeNoDirect, ProbeNoEyepieces;
    // This mod's own CPU time, summed over a frame (NewCameraPlugin's callbacks, its updates, the image effect).
    internal static bool ProbeTiming;
    internal static long ProbeOwnTicks;

    private enum Cfg { Full, NoBlur, NoIr, NoTube, NoEffect, NoDirect, NoEyepieces, ModOff, ModOn }
    private static readonly string[] CfgNames =
    {
        "eyepieces as they are",
        "- the objective's near blur",
        "- the IR layer (IR lights, lasers, the night-vision ambient in the lenses)",
        "- the tube's picture (tube, grain, gain) and any fusion",
        "- the eyepieces' image effect (lens mask, compose: the frame passed through)",
        "- the device drawn from each eye (the game draws it)",
        "- the rest of the eyepieces (lens maps, face light...): the game's own night vision over the whole frame",
        "THIS MOD SWITCHED OFF: the game's own camera and picture",
        "this mod on",
    };
    private static readonly Cfg[] DownCfgs = { Cfg.Full, Cfg.NoBlur, Cfg.NoIr, Cfg.NoTube, Cfg.NoEffect, Cfg.NoDirect, Cfg.NoEyepieces };
    private static readonly string[] PhaseNames = { "UP (goggle flipped up)", "DOWN (goggle down, not aiming)", "AIM (goggle down, aiming)" };

    private const int Rounds = 6;                 // rounds of the down phases; this mod off after every second
    private const int SliceWarm = 15, SliceCount = 45;
    private const int OffWarm = 90, OffCount = 135;
    private const int UpRounds = 4, UpWarm = 30, UpCount = 120;
    private const float RaidSettleSeconds = 30f;   // (1.9.29: the hideout too, the user's "在藏身处")
    private const int MaxSamples = 4096;

    private sealed class Samples
    {
        internal readonly float[] Frame = new float[MaxSamples], Own = new float[MaxSamples];
        internal readonly float[] Main = new float[MaxSamples], Render = new float[MaxSamples], Gpu = new float[MaxSamples];
        internal int Count, Timed;
        internal readonly float[] RoundMedian = new float[NightVisionEyepieces.Rounds + 2];
        internal int RoundsDone;
        internal int RoundStart;
    }

    private struct Slice
    {
        internal Cfg Cfg;
        internal int Warm, Count, Round;
    }

    private static Samples[]? _samples;
    private static Slice[]? _plan;
    private static int _phase = -1, _sliceAt, _sliceFrame;
    private static readonly bool[] _phaseDone = { false, false, true };   // (no AIM phase: the user, 1.9.22)
    private static float _raidSince = -1f;
    private static Player? _probePlayer;
    private static bool _probeAllDone, _modOffNow, _blurKept, _blurHeld, _timingNoted;
    private static readonly FrameTiming[] _timings = new FrameTiming[1];
    private static readonly float[] _sortBuffer = new float[MaxSamples];
    private static Vector3 _phaseFrom;
    private static float _phaseYaw, _phaseMoved, _phaseTurned;
    private static int _phaseDropped;

    // Each frame, before this mod's own update (NewCameraPlugin.LateUpdate), whether this mod is switched on or not.
    internal static void CostProbeTick()
    {
        if (_probeAllDone)
            return;
        float frame = Time.unscaledDeltaTime;
        long own = ProbeOwnTicks;
        ProbeOwnTicks = 0;
        int phase = WantedPhase(out Player? player);
        if (_phase >= 0 && phase != _phase)
        {
            // Let go of: what the slice under way had is dropped, all is put back; the phase goes on once held again.
            if (_sliceFrame > 0)
            {
                _phaseDropped++;
                NewCameraPlugin.Log?.LogInfo($"NVG cost: {PhaseNames[_phase]} let go of part way (slice {_sliceAt + 1} of {_plan!.Length} dropped); it goes on when held again.");
            }
            _sliceFrame = 0;
            Apply(Cfg.ModOn);
            _heldPhase = _phase;
            _phase = -1;
        }
        if (phase < 0 || _phaseDone[phase])
            return;
        if (_phase < 0)
        {
            if (++_settle < 60)
                return;
            _settle = 0;
            BeginPhase(phase, player!);
        }
        Slice slice = _plan![_sliceAt];
        if (_sliceFrame == 0)
            Apply(slice.Cfg);
        _sliceFrame++;
        ProbeTiming = true;
        if (_sliceFrame > slice.Warm + 1)
            Record(slice.Cfg, frame, own);
        if (player != null)
        {
            _phaseMoved = Mathf.Max(_phaseMoved, (player.Position - _phaseFrom).magnitude);
            _phaseTurned = Mathf.Max(_phaseTurned, Mathf.Abs(Mathf.DeltaAngle(player.Rotation.x, _phaseYaw)));
        }
        if (_sliceFrame > slice.Warm + slice.Count)
        {
            Samples s = _samples![(int)slice.Cfg];
            // (A round's median of this configuration, once its slice of that round is done.)
            if (s.Count > s.RoundStart && s.RoundsDone < s.RoundMedian.Length)
                s.RoundMedian[s.RoundsDone++] = Median(s.Frame, s.RoundStart, s.Count - s.RoundStart);
            s.RoundStart = s.Count;
            _sliceFrame = 0;
            _sliceAt++;
            if (_sliceAt >= _plan.Length)
                EndPhase();
        }
    }

    private static int _settle, _heldPhase = -1;

    // The phase the player holds now, or -1.
    private static int WantedPhase(out Player? player)
    {
        player = Singleton<GameWorld>.Instance?.MainPlayer;
        if (player == null || !player.IsYourPlayer)
        {
            if (_raidSince >= 0f && !ReferenceEquals(player, _probePlayer))
                _raidSince = -1f;
            return -1;
        }
        if (!ReferenceEquals(player, _probePlayer))
        {
            _probePlayer = player;
            _raidSince = Time.unscaledTime;
        }
        if (Time.unscaledTime - _raidSince < RaidSettleSeconds)
            return -1;
        if (player.ThermalVisionObserver?.Component?.Togglable?.On == true)
            return -1;
        NightVisionComponent? night = player.NightVisionObserver?.Component;
        if (night?.Togglable == null)
            return -1;
        if (!night.Togglable.On)
            return 0;
        bool aiming = player.HandsController != null && player.HandsController.IsAiming;
        return aiming ? -1 : 1;
    }

    private static void BeginPhase(int phase, Player player)
    {
        bool resumed = _heldPhase == phase && _plan != null && _sliceAt > 0;
        _phase = phase;
        if (!resumed)
        {
            _samples = new Samples[CfgNames.Length];
            for (int i = 0; i < _samples.Length; i++)
                _samples[i] = new Samples();
            _plan = PlanOf(phase);
            _sliceAt = 0;
            _phaseDropped = 0;
            _phaseFrom = player.Position;
            _phaseYaw = player.Rotation.x;
            _phaseMoved = _phaseTurned = 0f;
            _blurKept = NearBlurOn;
            Report(phase, player);
        }
        _sliceFrame = 0;
    }

    private static Slice[] PlanOf(int phase)
    {
        var plan = new System.Collections.Generic.List<Slice>();
        if (phase == 0)
        {
            for (int r = 0; r < UpRounds; r++)
            {
                plan.Add(new Slice { Cfg = Cfg.ModOn, Warm = UpWarm, Count = UpCount, Round = r });
                plan.Add(new Slice { Cfg = Cfg.ModOff, Warm = OffWarm, Count = UpCount, Round = r });
            }
            return plan.ToArray();
        }
        for (int r = 0; r < Rounds; r++)
        {
            for (int i = 0; i < DownCfgs.Length; i++)
                plan.Add(new Slice { Cfg = DownCfgs[r % 2 == 0 ? i : DownCfgs.Length - 1 - i], Warm = SliceWarm, Count = SliceCount, Round = r });
            if (r % 2 == 1)
                plan.Add(new Slice { Cfg = Cfg.ModOff, Warm = OffWarm, Count = OffCount, Round = r / 2 });
        }
        return plan.ToArray();
    }

    // A configuration put in (each on the list with all those before it taken out).
    private static void Apply(Cfg cfg)
    {
        bool off = cfg == Cfg.ModOff;
        if (off != _modOffNow)
        {
            _modOffNow = off;
            NewCameraSwitch.Enabled = !off;
            // (As the F12 master switch does.)
            RecoilMode.Refresh();
            StancesMode.Refresh();
            HudHiding.Apply();
        }
        int level = cfg switch
        {
            Cfg.NoBlur => 1, Cfg.NoIr => 2, Cfg.NoTube => 3, Cfg.NoEffect => 4, Cfg.NoDirect => 5, Cfg.NoEyepieces => 6,
            _ => 0,
        };
        if (level >= 1 && !_blurHeld)
        {
            _blurHeld = true;
            _blurKept = NearBlurOn;
        }
        if (_blurHeld)
            NearBlurOn = level < 1 && _blurKept;
        if (level == 0 && _blurHeld)
        {
            NearBlurOn = _blurKept;
            _blurHeld = false;
        }
        ProbeNoIr = level >= 2;
        ProbeNoTube = level >= 3;
        ProbeNoEffect = level >= 4;
        ProbeNoDirect = level >= 5;
        ProbeNoEyepieces = level >= 6;
        if (cfg == Cfg.ModOn)
            ProbeTiming = false;
    }

    private static void Record(Cfg cfg, float frame, long own)
    {
        Samples s = _samples![(int)cfg];
        if (s.Count >= MaxSamples)
            return;
        s.Frame[s.Count] = frame * 1000f;
        s.Own[s.Count] = own * 1000f / Stopwatch.Frequency;
        s.Count++;
        if (FrameTimingManager.IsFeatureEnabled())
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timings) > 0 && _timings[0].gpuFrameTime > 0.0)
            {
                s.Main[s.Timed] = (float)_timings[0].cpuMainThreadFrameTime;
                s.Render[s.Timed] = (float)_timings[0].cpuRenderThreadFrameTime;
                s.Gpu[s.Timed] = (float)_timings[0].gpuFrameTime;
                s.Timed++;
            }
        }
        else if (!_timingNoted)
        {
            _timingNoted = true;
            NewCameraPlugin.Log?.LogInfo("NVG cost: the game's own frame timing (CPU, GPU) is not switched on in this build: frame times only, and this mod's own CPU time.");
        }
    }

    private static void EndPhase()
    {
        int phase = _phase;
        Apply(Cfg.ModOn);
        ProbeTiming = false;
        _phaseDone[phase] = true;
        _phase = -1;
        _heldPhase = -1;
        var log = NewCameraPlugin.Log;
        log?.LogInfo($"NVG cost: ===== {PhaseNames[phase]} done ({_phaseDropped} slice(s) dropped; the player moved up to {_phaseMoved:F2} m, turned up to {_phaseTurned:F1} deg) =====");
        float? before = null;
        Cfg[] order = phase == 0 ? new[] { Cfg.ModOn, Cfg.ModOff } : new[] { Cfg.Full, Cfg.NoBlur, Cfg.NoIr, Cfg.NoTube, Cfg.NoEffect, Cfg.NoDirect, Cfg.NoEyepieces, Cfg.ModOff };
        foreach (Cfg cfg in order)
        {
            Samples s = _samples![(int)cfg];
            if (s.Count == 0)
                continue;
            float median = Median(s.Frame, 0, s.Count);
            string rounds = "";
            for (int r = 0; r < s.RoundsDone; r++)
                rounds += (r > 0 ? " " : "") + s.RoundMedian[r].ToString("F2");
            string timed = s.Timed > 0
                ? $"; game timing: main {Median(s.Main, 0, s.Timed):F2}, render {Median(s.Render, 0, s.Timed):F2}, GPU {Median(s.Gpu, 0, s.Timed):F2} ms ({s.Timed} frames)"
                : "";
            log?.LogInfo($"NVG cost {phase}: {CfgNames[(int)cfg]}: median {median:F2} ms ({1000f / median:F0} fps), mean {Mean(s.Frame, s.Count):F2}, p10 {Percentile(s.Frame, s.Count, 0.1f):F2}, p90 {Percentile(s.Frame, s.Count, 0.9f):F2}, n {s.Count}; rounds [{rounds}]; this mod's CPU {Median(s.Own, 0, s.Count):F2} ms{timed}");
            if (before != null && phase != 0 && cfg != Cfg.ModOff)
                log?.LogInfo($"NVG cost {phase}:     the part taken out here cost {before.Value - median:F2} ms");
            before = median;
        }
        Samples full = _samples![(int)(phase == 0 ? Cfg.ModOn : Cfg.Full)], vanilla = _samples[(int)Cfg.ModOff];
        if (full.Count > 0 && vanilla.Count > 0)
        {
            float a = Median(full.Frame, 0, full.Count), b = Median(vanilla.Frame, 0, vanilla.Count);
            log?.LogInfo($"NVG cost {phase}: THIS MOD AGAINST THE GAME'S OWN: {a:F2} against {b:F2} ms, {a - b:F2} ms more ({1000f / a:F0} against {1000f / b:F0} fps)");
            if (phase != 0)
            {
                Samples noEye = _samples[(int)Cfg.NoEyepieces];
                if (noEye.Count > 0)
                {
                    float c = Median(noEye.Frame, 0, noEye.Count);
                    log?.LogInfo($"NVG cost {phase}:   of which the eyepieces {a - c:F2} ms, and this mod without its eyepieces (camera, body, the rest) {c - b:F2} ms");
                }
            }
        }
        if (_phaseDone[0] && _phaseDone[1] && _phaseDone[2])
        {
            _probeAllDone = true;
            log?.LogInfo("NVG cost: ALL THREE PHASES DONE; all put back as it was. This build measures nothing more.");
        }
        else
            log?.LogInfo($"NVG cost: still to do: {(_phaseDone[0] ? "" : "UP ")}{(_phaseDone[1] ? "" : "DOWN ")}{(_phaseDone[2] ? "" : "AIM")}");
    }

    private static void Report(int phase, Player player)
    {
        Camera? main = Camera.main;
        string input = "";
        if (main != null && main.TryGetComponent(out SSAA ssaa))
            input = $", render {ssaa.GetInputWidth()}x{ssaa.GetInputHeight()}";
        string sight = CameraManager.Instance?.OpticCameraManager?.CurrentOpticSight?.name ?? "none";
        NewCameraPlugin.Log?.LogInfo($"NVG cost: ===== {PhaseNames[phase]} begins ===== version {NewCameraPlugin.PluginVersion}, {(player is HideoutPlayer ? "hideout" : "map " + Singleton<GameWorld>.Instance?.LocationId)}, screen {Screen.width}x{Screen.height}{input}, frame cap {Application.targetFrameRate}, vsync {QualitySettings.vSyncCount}, GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}); device {(_body != null ? _device.Node : "none yet")}, pods {PodGone(CentreLensA):F0}/{PodGone(CentreLensB):F0}, clip-on {Interop.EyepieceFusion.ClaimedClipOn ?? "none"}, fusion device {_device.Fusion}, picture {(UseBrnvg ? Picture : PictureGame)}, near blur {NearBlurOn}, glow {EyepieceGlow}, sight {sight}; {_plan!.Length} slices.");
    }

    private static float Median(float[] values, int from, int count)
    {
        if (count <= 0)
            return 0f;
        System.Array.Copy(values, from, _sortBuffer, 0, count);
        System.Array.Sort(_sortBuffer, 0, count);
        return _sortBuffer[count / 2];
    }

    private static float Percentile(float[] values, int count, float at)
    {
        if (count <= 0)
            return 0f;
        System.Array.Copy(values, 0, _sortBuffer, 0, count);
        System.Array.Sort(_sortBuffer, 0, count);
        return _sortBuffer[Mathf.Clamp((int)(count * at), 0, count - 1)];
    }

    private static float Mean(float[] values, int count)
    {
        double sum = 0;
        for (int i = 0; i < count; i++)
            sum += values[i];
        return count > 0 ? (float)(sum / count) : 0f;
    }
}
