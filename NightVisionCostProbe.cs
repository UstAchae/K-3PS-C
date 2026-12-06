using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace EFTNewCamera;

// TEMPORARY (2026-12-06, the user: "整个夜视仪的开销是多少？" then "测，改成藏身处里也能测"): what this mod's night vision
// costs against the game's own, in the build as it ships. Taken out once read.
//
// In a raid or the hideout, 30 s after the player appears, a night-vision goggle (not thermal) worn, not aiming. Two
// phases, each run while the player holds it (let go part way: the slice under way is dropped, the phase goes on when held
// again):
//   DOWN   goggle down:     this mod on and off in turn (off: the game's own camera and night-vision picture).
//   UP     goggle flipped up: the same, for what this mod costs with no night vision in front of the eyes.
// The night vision's own cost is DOWN's difference less UP's. Slices are long (switching the mod takes the game's camera
// over and back; the first frames of each are let go), many rounds, so what drifts falls on both alike.
// Written to the log as "NVG whole cost" lines.
internal static partial class NightVisionEyepieces
{
    private static readonly string[] WholePhaseNames = { "DOWN (goggle down, not aiming)", "UP (goggle flipped up, not aiming)" };
    private const int WholeRounds = 8, WholeWarm = 60, WholeCount = 120, WholeMax = 4096;
    private const float WholeSettle = 30f;

    private sealed class WholeSamples
    {
        internal readonly float[] On = new float[WholeMax], Off = new float[WholeMax];
        internal int OnCount, OffCount, Round, Slice, Frame, Dropped;
        internal readonly float[] RoundOn = new float[WholeRounds], RoundOff = new float[WholeRounds];
        internal int RoundOnFrom, RoundOffFrom;
        internal bool Done;
        internal float Cost;
    }

    private static readonly WholeSamples[] _wholePhases = { new WholeSamples(), new WholeSamples() };
    private static readonly float[] _wholeSort = new float[WholeMax];
    private static int _wholePhase = -1, _wholeSettleFrames;
    private static float _wholeSince = -1f;
    private static Player? _wholePlayer;
    private static bool _wholeAllDone, _wholeModOff;

    // Each frame, from NewCameraPlugin.LateUpdate, whether this mod is switched on or not.
    internal static void CostProbeTick()
    {
        if (_wholeAllDone)
            return;
        float frame = Time.unscaledDeltaTime * 1000f;
        int phase = WholeWantedPhase(out Player? player);
        if (_wholePhase >= 0 && phase != _wholePhase)
        {
            WholeSamples was = _wholePhases[_wholePhase];
            if (was.Frame > 0)
            {
                was.Dropped++;
                NewCameraPlugin.Log?.LogInfo($"NVG whole cost: {WholePhaseNames[_wholePhase]} let go of part way; it goes on when held again.");
            }
            was.Frame = 0;
            WholeModOff(false);
            _wholePhase = -1;
        }
        if (phase < 0 || _wholePhases[phase].Done)
            return;
        if (_wholePhase < 0)
        {
            if (++_wholeSettleFrames < 60)
                return;
            _wholeSettleFrames = 0;
            _wholePhase = phase;
            WholeReport(phase, player!);
        }
        WholeSamples s = _wholePhases[phase];
        // Slices alternate on/off, starting on in even rounds and off in odd ones.
        bool off = (s.Slice + s.Round) % 2 == 1;
        if (s.Frame == 0)
            WholeModOff(off);
        s.Frame++;
        if (s.Frame > WholeWarm + 1)
        {
            if (off && s.OffCount < WholeMax)
                s.Off[s.OffCount++] = frame;
            else if (!off && s.OnCount < WholeMax)
                s.On[s.OnCount++] = frame;
        }
        if (s.Frame <= WholeWarm + WholeCount)
            return;
        s.Frame = 0;
        if (++s.Slice < 2)
            return;
        s.Slice = 0;
        s.RoundOn[s.Round] = WholeMedian(s.On, s.RoundOnFrom, s.OnCount - s.RoundOnFrom);
        s.RoundOff[s.Round] = WholeMedian(s.Off, s.RoundOffFrom, s.OffCount - s.RoundOffFrom);
        s.RoundOnFrom = s.OnCount;
        s.RoundOffFrom = s.OffCount;
        if (++s.Round < WholeRounds)
            return;
        s.Done = true;
        WholeModOff(false);
        _wholePhase = -1;
        WholeEnd(phase, s);
    }

    // As the F12 master switch does.
    private static void WholeModOff(bool off)
    {
        if (off == _wholeModOff)
            return;
        _wholeModOff = off;
        NewCameraSwitch.Enabled = !off;
        RecoilMode.Refresh();
        StancesMode.Refresh();
        HudHiding.Apply();
    }

    private static int WholeWantedPhase(out Player? player)
    {
        player = Singleton<GameWorld>.Instance?.MainPlayer;
        if (player == null || !player.IsYourPlayer)
            return -1;
        if (!ReferenceEquals(player, _wholePlayer))
        {
            _wholePlayer = player;
            _wholeSince = Time.unscaledTime;
        }
        if (Time.unscaledTime - _wholeSince < WholeSettle)
            return -1;
        if (player.ThermalVisionObserver?.Component?.Togglable?.On == true)
            return -1;
        NightVisionComponent? night = player.NightVisionObserver?.Component;
        if (night?.Togglable == null)
            return -1;
        if (player.HandsController != null && player.HandsController.IsAiming)
            return -1;
        return night.Togglable.On ? 0 : 1;
    }

    private static void WholeReport(int phase, Player player)
    {
        Camera? main = Camera.main;
        string input = "";
        if (main != null && main.TryGetComponent(out SSAA ssaa))
            input = $", render {ssaa.GetInputWidth()}x{ssaa.GetInputHeight()}";
        NewCameraPlugin.Log?.LogInfo($"NVG whole cost: ===== {WholePhaseNames[phase]} begins ===== version {NewCameraPlugin.PluginVersion}, {(player is HideoutPlayer ? "hideout" : "map " + Singleton<GameWorld>.Instance?.LocationId)}, screen {Screen.width}x{Screen.height}{input}, frame cap {Application.targetFrameRate}, vsync {QualitySettings.vSyncCount}, GPU {SystemInfo.graphicsDeviceName}; device {(_body != null ? _device.Node : "none yet")}, clip-on {Interop.EyepieceFusion.ClaimedClipOn ?? "none"}, picture {(UseBrnvg ? Picture : PictureGame)}, near blur {NearBlurOn}.");
    }

    private static void WholeEnd(int phase, WholeSamples s)
    {
        float on = WholeMedian(s.On, 0, s.OnCount), off = WholeMedian(s.Off, 0, s.OffCount);
        s.Cost = on - off;
        string rounds = "";
        float[] diffs = new float[WholeRounds];
        for (int r = 0; r < WholeRounds; r++)
        {
            diffs[r] = s.RoundOn[r] - s.RoundOff[r];
            rounds += (r > 0 ? " " : "") + diffs[r].ToString("F2");
        }
        System.Array.Sort(diffs);
        float spread = (diffs[WholeRounds * 3 / 4] - diffs[WholeRounds / 4]) * 0.5f;
        var log = NewCameraPlugin.Log;
        log?.LogInfo($"NVG whole cost: ===== {WholePhaseNames[phase]} done ({s.Dropped} slice(s) dropped) =====");
        log?.LogInfo($"NVG whole cost {phase}: this mod ON median {on:F2} ms ({1000f / on:F0} fps, n {s.OnCount}); OFF (game's own) median {off:F2} ms ({1000f / off:F0} fps, n {s.OffCount}); THIS MOD COSTS {s.Cost:F2} ms (rounds' middle half spread +-{spread:F2}); each round on-off: [{rounds}]");
        if (_wholePhases[0].Done && _wholePhases[1].Done)
        {
            _wholeAllDone = true;
            log?.LogInfo($"NVG whole cost: BOTH PHASES DONE. The night vision's own cost (DOWN less UP): {_wholePhases[0].Cost - _wholePhases[1].Cost:F2} ms. All put back; this build measures nothing more.");
        }
        else
            log?.LogInfo($"NVG whole cost: still to do: {(_wholePhases[0].Done ? "" : "DOWN ")}{(_wholePhases[1].Done ? "" : "UP")}");
    }

    private static float WholeMedian(float[] values, int from, int count)
    {
        if (count <= 0)
            return 0f;
        System.Array.Copy(values, from, _wholeSort, 0, count);
        System.Array.Sort(_wholeSort, 0, count);
        return _wholeSort[count / 2];
    }
}
