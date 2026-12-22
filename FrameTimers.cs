using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// Evidence only (2.0.94): whose code a slow frame spent its time in. The release player's own profiler gives only the
// frame's total (2.0.93), so each mod's per-frame entry points are timed: every plugin assembly's Update, LateUpdate,
// FixedUpdate, OnPreCull, OnPreRender, OnPostRender, OnRenderImage and OnGUI; every Harmony prefix, postfix and
// finalizer (the mods' code run inside the game's); the methods on the cameras' callbacks; and the game's night vision,
// thermal vision and upscaler. On a frame over 100 ms FrameProbe logs the ten slowest. Changes nothing.
internal static class FrameTimers
{
    private static readonly Dictionary<MethodBase, int> _ids = new();
    private static readonly List<string> _names = new();
    private static long[] _ticks = new long[0];
    private static int[] _calls = new int[0];
    private static Harmony? _harmony;
    private static bool _cameraDone;
    private static readonly int[] _top = new int[10];
    private static readonly System.Text.StringBuilder _line = new(2048);

    private static readonly HashSet<string> EntryNames = new()
        { "Update", "LateUpdate", "FixedUpdate", "OnPreCull", "OnPreRender", "OnPostRender", "OnRenderImage", "OnGUI" };

    internal static void Install()
    {
        var watch = Stopwatch.StartNew();
        _harmony = new Harmony("justachae.thirdpersoncamera.frametimers");
        var targets = new List<MethodBase>();
        Assembly own = typeof(FrameTimers).Assembly;
        // the plugins' MonoBehaviours' entry points
        var assemblies = new HashSet<Assembly>();
        foreach (BepInEx.PluginInfo info in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
        {
            if (info.Instance != null)
                assemblies.Add(info.Instance.GetType().Assembly);
        }
        foreach (Assembly a in assemblies)
        {
            System.Type[] types;
            try { types = a.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = System.Array.FindAll(e.Types, t => t != null)!; }
            foreach (System.Type t in types)
            {
                if (t == null || !typeof(MonoBehaviour).IsAssignableFrom(t) || t.IsGenericTypeDefinition)
                    continue;
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (EntryNames.Contains(m.Name) && !m.IsAbstract && !m.ContainsGenericParameters)
                        targets.Add(m);
                }
            }
        }
        // every mod's Harmony patch methods (prefixes, postfixes, finalizers), ours aside from the timers themselves
        foreach (MethodBase original in Harmony.GetAllPatchedMethods())
        {
            Patches? info = Harmony.GetPatchInfo(original);
            if (info == null)
                continue;
            foreach (IEnumerable<Patch> list in new[] { info.Prefixes, info.Postfixes, info.Finalizers })
            {
                foreach (Patch p in list)
                {
                    if (p.owner != _harmony.Id && p.PatchMethod != null)
                        targets.Add(p.PatchMethod);
                }
            }
        }
        // the game's own: night vision, thermal vision, the upscaler
        AddAll(targets, AccessTools.TypeByName("BSG.CameraEffects.NightVision"));
        AddAll(targets, AccessTools.TypeByName("BSG.CameraEffects.ThermalVision"));
        AddAll(targets, AccessTools.TypeByName("SSAAImpl"), "RenderImage", "OnRenderImage", "OnPreCull", "OnPostRender");
        AddAll(targets, AccessTools.TypeByName("DLSSWrapper"), "OnRenderImage", "CreateDLSSFeature", "SetCreateDLSSFeatureParameters", "OnPreCull");
        // (2.0.96) the game's own code for its head devices: every type whose name speaks of night vision, thermal vision,
        // something togglable, a face shield or a visor, and the player's methods about them
        System.Type? anyGame = AccessTools.TypeByName("EFT.Player");
        if (anyGame != null)
        {
            System.Type[] gameTypes;
            try { gameTypes = anyGame.Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { gameTypes = System.Array.FindAll(e.Types, t => t != null)!; }
            foreach (System.Type t in gameTypes)
            {
                if (t == null || t.IsGenericTypeDefinition || t.IsInterface)
                    continue;
                string n = t.Name;
                if (n.Contains("NightVision") || n.Contains("ThermalVision") || n.Contains("Togglable") || n.Contains("FaceShield") || n.Contains("Visor"))
                    AddAll(targets, t);
            }
            foreach (MethodInfo m in anyGame.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                string n = m.Name;
                if ((n.Contains("NightVision") || n.Contains("Thermal") || n.Contains("Togglable") || n.Contains("HeadDevice") || n.Contains("FaceShield") || n.Contains("Visor"))
                    && !m.IsAbstract && !m.ContainsGenericParameters && m.GetMethodBody() != null)
                    targets.Add(m);
            }
        }
        int patched = Patch(targets);
        NewCameraPlugin.Log?.LogInfo($"Frame timers: {patched} methods timed of {targets.Count} found, in {watch.ElapsedMilliseconds} ms");
    }

    private static void AddAll(List<MethodBase> targets, System.Type? type, params string[] only)
    {
        if (type == null)
            return;
        foreach (MethodInfo m in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (m.IsAbstract || m.ContainsGenericParameters || m.GetMethodBody() == null)
                continue;
            if (only.Length > 0 && System.Array.IndexOf(only, m.Name) < 0)
                continue;
            if (only.Length == 0 && (m.IsSpecialName || m.GetMethodBody()!.GetILAsByteArray()!.Length < 24))
                continue;   // (properties and tiny methods: called often, cost nothing)
            targets.Add(m);
        }
    }

    private static int Patch(List<MethodBase> targets)
    {
        var prefix = new HarmonyMethod(typeof(FrameTimers).GetMethod(nameof(Before), BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.First };
        var postfix = new HarmonyMethod(typeof(FrameTimers).GetMethod(nameof(After), BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.Last };
        var names = new List<string>();
        int done = 0;
        foreach (MethodBase m in targets)
        {
            if (m == null || _ids.ContainsKey(m) || m.DeclaringType == typeof(FrameTimers) || m.DeclaringType == typeof(FrameProbe))
                continue;
            try
            {
                if (m.GetMethodBody() == null)
                    continue;
                _ids[m] = names.Count;
                names.Add((m.DeclaringType?.Assembly.GetName().Name ?? "?") + ": " + (m.DeclaringType?.Name ?? "?") + "." + m.Name);
                _harmony!.Patch(m, prefix, postfix);
                done++;
            }
            catch (System.Exception e)
            {
                if (_ids.TryGetValue(m, out int id) && id == names.Count - 1)
                {
                    _ids.Remove(m);
                    names.RemoveAt(id);
                }
                NewCameraPlugin.Log?.LogDebug("Frame timers: not timed " + m.DeclaringType?.Name + "." + m.Name + ": " + e.Message);
            }
        }
        _names.AddRange(names);
        System.Array.Resize(ref _ticks, _names.Count);
        System.Array.Resize(ref _calls, _names.Count);
        return done;
    }

    // the cameras' callbacks (Camera.onPreCull and the rest), once mods have added theirs: in the first raid frame
    internal static void CameraCallbacks()
    {
        if (_cameraDone || _harmony == null)
            return;
        _cameraDone = true;
        var targets = new List<MethodBase>();
        foreach (System.Delegate? d in new System.Delegate?[] { Camera.onPreCull, Camera.onPreRender, Camera.onPostRender })
        {
            if (d == null)
                continue;
            foreach (System.Delegate one in d.GetInvocationList())
                targets.Add(one.Method);
        }
        int patched = Patch(targets);
        NewCameraPlugin.Log?.LogInfo($"Frame timers: {patched} camera callbacks timed of {targets.Count}");
    }

    private static void Before(out long __state) => __state = Stopwatch.GetTimestamp();

    private static void After(long __state, MethodBase __originalMethod)
    {
        if (__originalMethod != null && _ids.TryGetValue(__originalMethod, out int i) && i < _ticks.Length)
        {
            _ticks[i] += Stopwatch.GetTimestamp() - __state;
            _calls[i]++;
        }
    }

    // the ten slowest since the last Clear, into the log line
    internal static void AppendTop(System.Text.StringBuilder into)
    {
        int count = 0;
        for (int i = 0; i < _ticks.Length; i++)
        {
            if (_ticks[i] <= 0)
                continue;
            int at = count < _top.Length ? count++ : _top.Length;
            if (at == _top.Length)
            {
                if (_ticks[i] <= _ticks[_top[_top.Length - 1]])
                    continue;
                at = _top.Length - 1;
            }
            _top[at] = i;
            while (at > 0 && _ticks[_top[at]] > _ticks[_top[at - 1]])
            {
                (_top[at], _top[at - 1]) = (_top[at - 1], _top[at]);
                at--;
            }
        }
        double perMs = Stopwatch.Frequency / 1000.0;
        into.Append(" | slowest code:");
        for (int k = 0; k < count; k++)
        {
            int i = _top[k];
            double ms = _ticks[i] / perMs;
            if (ms < 1.0)
                break;
            into.Append(' ').Append(_names[i]).Append(' ').Append(ms.ToString("F0")).Append(" ms x").Append(_calls[i]).Append(';');
        }
    }

    internal static void Clear()
    {
        System.Array.Clear(_ticks, 0, _ticks.Length);
        System.Array.Clear(_calls, 0, _calls.Length);
    }
}
