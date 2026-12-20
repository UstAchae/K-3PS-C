using System.Text;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// A record of stutters, to find what makes them (the user's, 2026-12-20: "我上把玩的时候一卡一卡的，是什么原因？"; the game's logs have no
// frame times). In a raid: each frame that took over twice the usual and over Least is noted with what went on in it; a
// line every Every seconds. To be taken out once it is known.
internal static class StutterLog
{
    private const float Least = 0.035f, Every = 15f;   // seconds
    private const int Most = 12;                       // noted a line
    private static readonly StringBuilder Noted = new StringBuilder(2048);
    private static readonly FrameTiming[] Timing = new FrameTiming[1];
    private static float _usual, _since, _worst, _sum;
    private static int _frames, _slow, _collections;
    private static float _aroundBefore;
    private static bool _shownBefore;

    internal static void Update()
    {
        GameWorld? world = Singleton<GameWorld>.Instance;
        if (world == null || world is HideoutGameWorld || world.MainPlayer == null)
        {
            _frames = 0;
            _usual = 0f;
            return;
        }
        float took = Time.unscaledDeltaTime, now = Time.realtimeSinceStartup;
        int collections = System.GC.CollectionCount(0);
        FrameTimingManager.CaptureFrameTimings();
        if (_frames == 0)
        {
            _since = now;
            _worst = _sum = 0f;
            _slow = 0;
            Noted.Length = 0;
            _collections = collections;
            if (_usual <= 0f)
                _usual = Mathf.Min(took, 0.03f);
        }
        _frames++;
        _sum += took;
        _worst = Mathf.Max(_worst, took);
        bool shown = NightVisionEyepieces.ThermalGogglesOn;
        float around = NightVisionEyepieces.AroundGone;
        if (took > Least && took > 2f * _usual)
        {
            _slow++;
            if (_slow <= Most)
            {
                Noted.Append(" | ").Append(System.DateTime.Now.ToString("HH:mm:ss.fff")).Append(' ').Append((took * 1000f).ToString("F0")).Append("ms");
                if (FrameTimingManager.GetLatestTimings(1, Timing) > 0)
                    Noted.Append(" cpu").Append(Timing[0].cpuFrameTime.ToString("F0")).Append(" gpu").Append(Timing[0].gpuFrameTime.ToString("F0"));
                if (collections != _collections)
                    Noted.Append(" gc");
                if (shown != _shownBefore)
                    Noted.Append(" T7-switched");
                if (around >= 1f != _aroundBefore >= 1f)
                    Noted.Append(" scene-switched");
            }
        }
        else
            _usual = Mathf.Lerp(_usual, took, 0.02f);
        _collections = collections;
        _shownBefore = shown;
        _aroundBefore = around;
        if (now - _since < Every)
            return;
        NewCameraPlugin.Log?.LogInfo($"Stutter record: {_frames / _sum:F0} fps, usual {_usual * 1000f:F1} ms, worst {_worst * 1000f:F0}, {_slow} slow; thermal {(shown ? "on" : "off")}, around dark {around:F1}, heap {System.GC.GetTotalMemory(false) >> 20} MB, graphics {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} MB{Noted}");
        _frames = 0;
    }
}
