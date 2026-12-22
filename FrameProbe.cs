using System.Collections.Generic;
using EFT;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace EFTNewCamera;

// Evidence only (2.0.92): the user's "瞄准的时候还是卡卡的", 2026-12-22. Every 5 s in a raid, one line for the frames
// aimed and one for the rest: how many, the mean and the slowest frame, how many took over 50 ms, the garbage
// collections meanwhile, and whether a scope's camera drew. Changes nothing; no allocation per frame.
// (2.0.93: and on a frame over 100 ms, what the engine was busy with in it, from its own profiler markers that a
// release player keeps: scripts, rendering, shader compiles, loading, instantiating, garbage collection; the user's
// "记录在忙什么", 2026-12-22. The mod log lines just before such a line say whose code was starting then.)
internal sealed class FrameProbe : MonoBehaviour
{
    private const float Every = 5f;
    private const int MostLines = 720;   // (an hour)
    private struct Tally { public int Frames, Slow; public double Sum; public float Max; }
    private Tally _aimed, _rest;
    private float _since = -1f;
    private int _gcAt, _lines, _opticFrames, _hitches;
    // (2.0.95: the scripts were cleared, 2.0.94: no mod's code is slow in the flip-down frames. So: how much texture
    // memory and how many textures came and went in the slow frame, from the engine's own totals, read each frame)
    private ulong _texMemWas;
    private long _texCountWas;
    private const float HitchMs = 100f;
    private const int MostHitches = 150;
    private static readonly string[] Wanted =
    {
        // (2.0.96: the names this player has, from 2.0.95's list)
        "CPU Main Thread Frame Time", "CPU Render Thread Frame Time", "GPU Frame Time", "FrameTime.GPU",
        "Render Textures Changes Count", "Render Textures Count", "Render Textures Bytes", "Used Buffers Bytes", "Video Used Memory",
        "SetPass Calls Count", "Draw Calls Count", "Vertex Buffer Upload In Frame Bytes", "Index Buffer Upload In Frame Bytes",
        "Main Thread", "Render Thread", "GC Allocated In Frame",
        "PlayerLoop", "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
        "FixedUpdate.ScriptRunBehaviourFixedUpdate", "FixedUpdate.PhysicsFixedUpdate", "Update.ScriptRunDelayedDynamicFrameRate",
        "PostLateUpdate.FinishFrameRendering", "Camera.Render", "Culling", "Render.OpaqueGeometry", "Render.TransparentGeometry",
        "Graphics.ExecuteCommandBuffer", "Shader.CreateGPUProgram", "CreateGPUProgram", "Shader.Parse", "Shader.WarmupAllShaders",
        "Loading.ReadObject", "Loading.AwakeFromLoad", "Loading.LockPersistentManager", "Application.Integrate Assets in Background",
        "Instantiate", "Instantiate.Copy", "Instantiate.Awake", "Resources.UnloadUnusedAssets", "GC.Collect", "GC.Alloc",
        "Gfx.WaitForPresentOnGfxThread", "Gfx.WaitForRenderThread", "Gfx.WaitForGfxCommandsFromMainThread",
        "Mesh.UploadMeshData", "RenderTexture.Create", "Texture.AwakeFromLoad", "Physics.Simulate", "Animators.Update",
        "Director.ProcessFrame", "AssetBundle.LoadAsset", "Preload Single Step", "Destroy",
    };
    private static readonly List<ProfilerRecorder> _recorders = new();
    private static readonly List<string> _recorderNames = new();
    private static readonly List<ProfilerMarkerDataUnit> _recorderUnits = new();
    private static long[] _recorderWas = new long[0];   // each recorder's value the frame before (for counts and sizes: the change)
    private static readonly System.Text.StringBuilder _hitchLine = new(1024);

    internal static void Install()
    {
        var go = new GameObject("Justachae frame probe") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<FrameProbe>();
        StartRecorders();
        try { FrameTimers.Install(); }
        catch (System.Exception e) { NewCameraPlugin.Log?.LogWarning("Frame timers: not installed: " + e.Message); }
    }

    private static void StartRecorders()
    {
        try
        {
            var all = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(all);
            var byName = new Dictionary<string, ProfilerRecorderHandle>();
            foreach (ProfilerRecorderHandle h in all)
            {
                string name = ProfilerRecorderHandle.GetDescription(h).Name;
                if (!byName.ContainsKey(name))
                    byName[name] = h;
            }
            var missing = new List<string>();
            foreach (string name in Wanted)
            {
                if (!byName.TryGetValue(name, out ProfilerRecorderHandle h))
                {
                    missing.Add(name);
                    continue;
                }
                ProfilerRecorderDescription d = ProfilerRecorderHandle.GetDescription(h);
                var r = new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default);
                r.Start();
                _recorders.Add(r);
                _recorderNames.Add(name);
                _recorderUnits.Add(d.UnitType);
            }
            var allNames = new List<string>(byName.Keys);
            allNames.Sort();
            NewCameraPlugin.Log?.LogInfo("Frame probe: the player's markers: " + string.Join(", ", allNames));
            _recorderWas = new long[_recorders.Count];
            NewCameraPlugin.Log?.LogInfo($"Frame probe: {all.Count} profiler markers in this player; recording {_recorders.Count} ({string.Join(", ", _recorderNames)}); not here: {string.Join(", ", missing)}");
        }
        catch (System.Exception e)
        {
            NewCameraPlugin.Log?.LogWarning("Frame probe: no profiler recorders: " + e.Message);
        }
    }

    // a frame over HitchMs (the one just ended: what the recorders hold): each recorder's value in it, time in ms
    private void LogHitch(float ms, bool aiming)
    {
        if (_hitches >= MostHitches)
            return;
        _hitches++;
        _hitchLine.Clear();
        _hitchLine.Append("Frame probe: hitch ").Append(ms.ToString("F0")).Append(" ms").Append(aiming ? " (aimed)" : "").Append(", frame ").Append(Time.frameCount - 1).Append(':');
        for (int i = 0; i < _recorders.Count; i++)
        {
            ProfilerRecorder r = _recorders[i];
            if (!r.Valid)
                continue;
            long v = r.LastValue;
            ProfilerMarkerDataUnit unit = _recorderUnits[i];
            if (unit == ProfilerMarkerDataUnit.TimeNanoseconds)
            {
                double vms = v / 1e6;
                if (vms >= 2.0)
                    _hitchLine.Append(' ').Append(_recorderNames[i]).Append(' ').Append(vms.ToString("F0")).Append(" ms;");
            }
            else if (v != 0)
            {
                // (the frame before's value it holds, read each frame; the change from it shows what came in this frame)
                long was = i < _recorderWas.Length ? _recorderWas[i] : 0;
                bool bytes = unit == ProfilerMarkerDataUnit.Bytes;
                _hitchLine.Append(' ').Append(_recorderNames[i]).Append(' ')
                    .Append(bytes ? (v / (1024 * 1024)).ToString() + " MB" : v.ToString())
                    .Append(" (").Append(bytes ? ((v - was) / (1024 * 1024)).ToString() + " MB" : (v - was).ToString()).Append(");");
            }
        }
        _hitchLine.Append(" GC count ").Append(System.GC.CollectionCount(0));
        long texNow = (long)Texture.currentTextureMemory, texWas = (long)_texMemWas;
        _hitchLine.Append("; textures ").Append((texNow - texWas) / (1024 * 1024)).Append(" MB (now ").Append(texNow / (1024 * 1024)).Append(" MB), non-streaming textures ")
            .Append((long)Texture.nonStreamingTextureCount - _texCountWas).Append(" (now ").Append(Texture.nonStreamingTextureCount).Append(')');
        FrameTimers.AppendTop(_hitchLine);
        NewCameraPlugin.Log?.LogInfo(_hitchLine.ToString());
    }

    private void Update()
    {
        Player? player = Comfort.Common.Singleton<GameWorld>.Instantiated ? Comfort.Common.Singleton<GameWorld>.Instance.MainPlayer : null;
        if (player == null || _lines >= MostLines)
        {
            _since = -1f;
            FrameTimers.Clear();
            return;
        }
        FrameTimers.CameraCallbacks();
        try { Tick(player); }
        finally
        {
            FrameTimers.Clear();
            _texMemWas = Texture.currentTextureMemory;
            _texCountWas = (long)Texture.nonStreamingTextureCount;
            for (int i = 0; i < _recorders.Count && i < _recorderWas.Length; i++)
                _recorderWas[i] = _recorders[i].Valid ? _recorders[i].LastValue : 0;
        }
    }

    private void Tick(Player player)
    {
        float now = Time.realtimeSinceStartup;
        float ms = Time.unscaledDeltaTime * 1000f;
        bool aiming = player.HandsController is Player.FirearmController fc && fc.IsAiming;
        if (ms > HitchMs)
            LogHitch(ms, aiming);
        if (_since < 0f)
        {
            _since = now;
            _gcAt = System.GC.CollectionCount(0);
            _aimed = _rest = default;
            _opticFrames = 0;
            return;
        }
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
