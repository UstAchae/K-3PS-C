using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.LowLevel;

namespace EFTNewCamera;

// A record of stutters, to find what makes them (the user's, 2026-12-20: "我上把玩的时候一卡一卡的，是什么原因？"; the game's logs have no
// frame times). In a raid: each frame that took over twice the usual and over Least is noted with what went on in it; a
// line every Every seconds. 2.0.19: and which parts of the frame took the time (a time stamp after each step of the
// engine's loop), the slowest camera, the memory taken: stops of 450 ms were left unexplained. To be taken out once it is known.
internal static class StutterLog
{
    private const float Least = 0.035f, Every = 15f;   // seconds
    private const int Most = 12;                       // noted a line
    private static readonly StringBuilder Noted = new StringBuilder(4096);
    private static float _usual, _since, _worst, _sum;
    private static int _frames, _slow, _collections;
    private static float _aroundBefore;
    private static bool _shownBefore, _cursorBefore;
    private static long _heap;

    // The steps: the time since the stamp before goes to the step just done.
    private sealed class Stamp { internal string Name = ""; internal long Took, Last; internal void Run() { long now = Stopwatch.GetTimestamp(); Took += now - _at; _at = now; } }
    private struct StutterMarker { }
    private static readonly List<Stamp> Stamps = new List<Stamp>();
    private static long _at;
    private static bool _ran;          // the stamps still stand in the loop: the game puts its own loop back as a raid loads (2.0.19 and 2.0.20 timed nothing after that)
    private static int _installs;
    private static readonly Camera?[] _drawing = new Camera?[8];
    private static readonly long[] _drawingFrom = new long[8];
    private static int _drawn;
    private static Camera? _slowest, _slowestLast;
    private static long _slowestTook, _slowestTookLast;

    // 2.0.24: and which script. A stop of 426 ms was found to lie in the scripts' Update, with nothing in any log: every
    // script's Update (the game's and the mods'), the players' and the bots' parts are timed, and one over SlowScript is
    // named (the inner ones first). Only a time stamp before and after each: nothing in them is changed.
    private const float SlowScript = 15f;   // ms
    private static readonly long SlowTicks = (long)(SlowScript * Stopwatch.Frequency / 1000f);
    private static readonly List<MethodInfo> ToTime = new List<MethodInfo>();
    private static int _timedTo = -1, _timedWell;
    private static Harmony? _timing;
    private struct SlowOne { internal Type Of; internal long Took; internal string? Step; }
    private static List<SlowOne> _slowNow = new List<SlowOne>(16), _slowLast = new List<SlowOne>(16);

    private static void ScriptFrom(out long __state) => __state = Stopwatch.GetTimestamp();

    private static void ScriptDone(object __instance, long __state)
    {
        long took = Stopwatch.GetTimestamp() - __state;
        if (took > SlowTicks && _slowNow.Count < 16 && __instance != null)
            _slowNow.Add(new SlowOne { Of = __instance.GetType(), Took = took });
    }

    // 2.0.25: the steps of a bot coming to life, by name. The stops of 180 to 430 ms lay in one bot's update (365 ms of
    // 385, 2026-12-20 05:13:51), in none of its usual parts, about when a PMC was given its brain.
    private static readonly HashSet<MethodInfo> Steps = new HashSet<MethodInfo>();

    private static void StepDone(MethodBase __originalMethod, object __instance, long __state)
    {
        long took = Stopwatch.GetTimestamp() - __state;
        if (took > SlowTicks && _slowNow.Count < 16 && __instance != null)
            _slowNow.Add(new SlowOne { Of = __instance.GetType(), Took = took, Step = __originalMethod.Name });
    }

    private static void FindScripts()
    {
        const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var seen = new HashSet<MethodInfo>();
        void Add(Type? type, string name)
        {
            if (type == null || type.IsValueType || type.ContainsGenericParameters || type.IsGenericType)
                return;
            foreach (MethodInfo method in type.GetMethods(Own))
                if (method.Name == name && !method.IsAbstract && !method.ContainsGenericParameters && method.ReturnType == typeof(void)
                    && method.GetMethodBody() != null && seen.Add(method))
                    ToTime.Add(method);
        }
        void Step(Type? type, string name)
        {
            int from = ToTime.Count;
            Add(type, name);
            for (int i = from; i < ToTime.Count; i++)
                Steps.Add(ToTime[i]);
        }
        var assemblies = new HashSet<Assembly> { typeof(GameWorld).Assembly };
        foreach (BepInEx.PluginInfo plugin in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
            if (plugin.Instance != null)
                assemblies.Add(plugin.Instance.GetType().Assembly);
        foreach (Assembly assembly in assemblies)
        {
            Type?[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            foreach (Type? type in types)
            {
                try
                {
                    if (type != null && typeof(MonoBehaviour).IsAssignableFrom(type))
                        Add(type, "Update");
                }
                catch (Exception) { }   // (a type of a mod whose own parts are missing)
            }
        }
        for (Type? type = typeof(Player); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            foreach (string name in new[] { "UpdateTick", "FixedUpdateTick", "AfterMainTick" })
                Add(type, name);
        Add(typeof(BotsController), "UpdateByUnity");
        Add(typeof(BotOwner), "UpdateManual");
        foreach (PropertyInfo part in typeof(BotOwner).GetProperties(Own))
        {
            Add(part.PropertyType, "ManualUpdate");
            Step(part.PropertyType, "Activate");
            Step(part.PropertyType, "Init");
        }
        Step(typeof(BotOwner), "method_10");
        Step(typeof(BotOwner), "PreActivate");
        Step(typeof(BotOwner), "CalcGoal");
        foreach (FieldInfo part in typeof(BotOwner).GetFields(Own))
            Add(part.FieldType, "ManualUpdate");
    }

    // A few each frame, so that the timing itself makes no stop.
    private static void TimeScripts()
    {
        if (_timedTo >= ToTime.Count)
            return;
        if (_timedTo < 0)
        {
            _timedTo = 0;
            _timing = new Harmony("Justachae.StutterRecord");
            FindScripts();
            return;
        }
        var before = new HarmonyMethod(AccessTools.Method(typeof(StutterLog), nameof(ScriptFrom))) { priority = Priority.First };
        var after = new HarmonyMethod(AccessTools.Method(typeof(StutterLog), nameof(ScriptDone))) { priority = Priority.Last };
        var stepDone = new HarmonyMethod(AccessTools.Method(typeof(StutterLog), nameof(StepDone))) { priority = Priority.Last };
        long from = Stopwatch.GetTimestamp();
        while (_timedTo < ToTime.Count && Ms(Stopwatch.GetTimestamp() - from) < 4f)
        {
            try
            {
                _timing!.Patch(ToTime[_timedTo], before, Steps.Contains(ToTime[_timedTo]) ? stepDone : after);
                _timedWell++;
            }
            catch (Exception) { }   // (one that cannot be timed is left as it is)
            _timedTo++;
        }
        if (_timedTo >= ToTime.Count)
            NewCameraPlugin.Log?.LogInfo($"Stutter record: {_timedWell} of {ToTime.Count} scripts timed.");
    }

    private static void NoteScripts()
    {
        for (int i = 0; i < _slowLast.Count; i++)
            Noted.Append(i == 0 ? " {" : ", ").Append(_slowLast[i].Of.FullName).Append(_slowLast[i].Step != null ? "." : "").Append(_slowLast[i].Step).Append(' ').Append(Ms(_slowLast[i].Took).ToString("F0"));
        if (_slowLast.Count > 0)
            Noted.Append('}');
    }

    private static void FrameStart()
    {
        (_slowLast, _slowNow) = (_slowNow, _slowLast);
        _slowNow.Clear();
        long now = Stopwatch.GetTimestamp();
        _ran = true;
        for (int i = 0; i < Stamps.Count; i++)
        {
            Stamps[i].Last = Stamps[i].Took;
            Stamps[i].Took = 0;
        }
        if (Stamps.Count > 0)
            Stamps[0].Last = now - _at;   // (what the engine did between two loops)
        _at = now;
        _slowestLast = _slowest;
        _slowestTookLast = _slowestTook;
        _slowest = null;
        _slowestTook = 0;
        _drawn = 0;
    }

    private static void CameraFrom(Camera camera)
    {
        if (_drawn < _drawing.Length)
        {
            _drawing[_drawn] = camera;
            _drawingFrom[_drawn++] = Stopwatch.GetTimestamp();
        }
    }

    private static void CameraDone(Camera camera)
    {
        for (int i = _drawn - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(_drawing[i], camera))
                continue;
            long took = Stopwatch.GetTimestamp() - _drawingFrom[i];
            _drawn = i;
            if (took > _slowestTook)
            {
                _slowestTook = took;
                _slowest = camera;
            }
            return;
        }
    }

    // The stamps put into the engine's loop, whenever they no longer run there.
    private static void Install()
    {
        PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
        if (loop.subSystemList == null)
            return;
        if (_installs >= 20)
            return;
        _installs++;
        Stamps.Clear();
        Stamps.Add(new Stamp { Name = "between frames" });
        var parts = new List<PlayerLoopSystem> { new PlayerLoopSystem { type = typeof(StutterMarker), updateDelegate = FrameStart } };
        foreach (PlayerLoopSystem was in loop.subSystemList)
        {
            if (was.type == typeof(StutterMarker))
                continue;
            PlayerLoopSystem part = was;
            if (part.subSystemList != null && part.subSystemList.Length > 0)
            {
                var steps = new List<PlayerLoopSystem>(part.subSystemList.Length * 2);
                foreach (PlayerLoopSystem step in part.subSystemList)
                {
                    if (step.type == typeof(StutterMarker))
                        continue;
                    steps.Add(step);
                    var stamp = new Stamp { Name = (part.type != null ? part.type.Name : "?") + "." + (step.type != null ? step.type.Name : "?") };
                    Stamps.Add(stamp);
                    steps.Add(new PlayerLoopSystem { type = typeof(StutterMarker), updateDelegate = stamp.Run });
                }
                part.subSystemList = steps.ToArray();
            }
            parts.Add(part);
        }
        loop.subSystemList = parts.ToArray();
        PlayerLoop.SetPlayerLoop(loop);
        _at = Stopwatch.GetTimestamp();
        Camera.onPreCull -= CameraFrom;
        Camera.onPreCull += CameraFrom;
        Camera.onPostRender -= CameraDone;
        Camera.onPostRender += CameraDone;
        NewCameraPlugin.Log?.LogInfo($"Stutter record: {Stamps.Count} steps of the engine's loop timed (time {_installs}).");
    }

    private static float Ms(long ticks) => ticks * 1000f / Stopwatch.Frequency;

    private static void NoteSteps()
    {
        float above = float.MaxValue;
        for (int n = 0; n < 3; n++)
        {
            Stamp? most = null;
            foreach (Stamp stamp in Stamps)
                if (Ms(stamp.Last) < above && (most == null || stamp.Last > most.Last))
                    most = stamp;
            if (most == null || Ms(most.Last) < 3f)
                break;
            above = Ms(most.Last);
            Noted.Append(n == 0 ? " [" : ", ").Append(most.Name).Append(' ').Append(above.ToString("F0"));
        }
        if (above < float.MaxValue)
            Noted.Append(']');
        if (_slowestLast != null && Ms(_slowestTookLast) >= 3f)
            Noted.Append(" camera ").Append(_slowestLast.name).Append(' ').Append(Ms(_slowestTookLast).ToString("F0"));
    }

    internal static void Update()
    {
        TimeScripts();
        GameWorld? world = Singleton<GameWorld>.Instance;
        if (world == null || world is HideoutGameWorld || world.MainPlayer == null)
        {
            _frames = 0;
            _usual = 0f;
            return;
        }
        bool timed = _ran;
        _ran = false;
        if (!timed)
            Install();
        float took = Time.unscaledDeltaTime, now = Time.realtimeSinceStartup;
        int collections = System.GC.CollectionCount(0);
        long heap = System.GC.GetTotalMemory(false);
        if (_frames == 0)
        {
            _since = now;
            _worst = _sum = 0f;
            _slow = 0;
            Noted.Length = 0;
            if (_usual <= 0f)
            {
                _usual = Mathf.Min(took, 0.03f);
                _collections = collections;
                _heap = heap;
            }
        }
        _frames++;
        _sum += took;
        _worst = Mathf.Max(_worst, took);
        bool shown = NightVisionEyepieces.ThermalGogglesOn, cursor = Cursor.visible;
        float around = NightVisionEyepieces.AroundGone;
        if (took > Least && took > 2f * _usual)
        {
            _slow++;
            if (_slow <= Most)
            {
                Noted.Append(" | ").Append(System.DateTime.Now.ToString("HH:mm:ss.fff")).Append(' ').Append((took * 1000f).ToString("F0")).Append("ms");
                if (timed)
                    NoteSteps();
                else
                    Noted.Append(" [steps not timed]");
                NoteScripts();
                if (heap - _heap > 2 << 20)
                    Noted.Append(" +").Append((heap - _heap) >> 20).Append("MB");
                if (collections != _collections)
                    Noted.Append(" gc");
                if (cursor)
                    Noted.Append(cursor != _cursorBefore ? " menu-opened" : " menu");
                if (shown != _shownBefore)
                    Noted.Append(" T7-switched");
                if (around >= 1f != _aroundBefore >= 1f)
                    Noted.Append(" scene-switched");
            }
        }
        else
            _usual = Mathf.Lerp(_usual, took, 0.02f);
        _collections = collections;
        _heap = heap;
        _shownBefore = shown;
        _cursorBefore = cursor;
        _aroundBefore = around;
        if (now - _since < Every)
            return;
        NewCameraPlugin.Log?.LogInfo($"Stutter record: {_frames / _sum:F0} fps, usual {_usual * 1000f:F1} ms, worst {_worst * 1000f:F0}, {_slow} slow; thermal {(shown ? "on" : "off")}, around dark {around:F1}, heap {heap >> 20} MB, collecting {UnityEngine.Scripting.GarbageCollector.GCMode}{Noted}");
        _frames = 0;
    }
}
