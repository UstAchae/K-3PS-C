using System;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP.Configuration;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Way = EFTNewCamera.NightVisionEyepieces.NearBlurWay;

namespace EFTNewCamera;

// The two ways of the near blur (EyepieceDefocus.cs) against each other and against none: a key to see one after another,
// and a key that has them take turns in one stand while the frames are timed. For the choice between them only; to be
// taken out with it.
internal static class NearBlurCompare
{
    internal const string Ours = "本模组", Games = "游戏自带景深";
    internal static KeyboardShortcut NextKey, TimeKey;
    internal static NearBlurWords? Words;

    private static bool _on, _games;

    internal static void Set(bool? on = null, bool? games = null)
    {
        _on = on ?? _on;
        _games = games ?? _games;
        if (!_timing)
            NightVisionEyepieces.NearBlur = Chosen;
    }

    private static Way Chosen => !_on ? Way.Off : _games ? Way.Games : Way.Ours;

    private static string Name(Way way) => way switch { Way.Ours => "本模组画的", Way.Games => "游戏自带景深画的", _ => "不虚化" };

    // Short turns, each round in another order, so that the machine's own drift (it warms, it cools) falls on all alike.
    private const int Rounds = 9, Ways = 3;
    private const float TurnSeconds = 2f, SettleSeconds = 0.5f;
    private static readonly float[][] FrameMs = NewTable(), GpuMs = NewTable();
    private static readonly List<float> Frames = new(2048), Gpu = new(2048);
    private static Il2CppStructArray<FrameTiming>? _timings;
    private static bool _timing, _gpuAsked;
    private static int _round, _turn, _rateBefore;
    private static float _turnAt;
    private static Vector3 _stoodAt;
    private static Quaternion _looked;
    private static float _moved, _turned;
    private static Way _before;

    private static float[][] NewTable() => new[] { new float[Rounds], new float[Rounds], new float[Rounds] };

    // (Each three rounds every way is once first, once second and once last.)
    private static Way Now => (Way)((_turn + _round) % Ways);

    internal static void Update()
    {
        if (NextKey.IsDown() && !_timing)
        {
            if (!NightVisionEyepieces.Active)
                Words?.Say("近处虚化：先打开夜视仪。", 4f);
            else
            {
                NightVisionEyepieces.NearBlur = (Way)(((int)NightVisionEyepieces.NearBlur + 1) % Ways);
                Words?.Say("近处虚化：" + Name(NightVisionEyepieces.NearBlur), 4f);
                Plugin.Log?.LogInfo($"Near blur: now {NightVisionEyepieces.NearBlur}.");
            }
        }
        if (TimeKey.IsDown())
        {
            if (_timing)
                Stop("近处虚化计时：已中止。");
            else if (!NightVisionEyepieces.Active)
                Words?.Say("近处虚化计时：先打开夜视仪。", 4f);
            else
                Start();
            return;
        }
        if (_timing)
            Step();
    }

    private static void Start()
    {
        _timing = true;
        _before = NightVisionEyepieces.NearBlur;
        _round = _turn = 0;
        _moved = _turned = 0f;
        // The frames not held back meanwhile, or a dearer way would not show. (Not the vertical sync: this game's engine has
        // no way left to ask what it was.)
        _rateBefore = Application.targetFrameRate;
        Application.targetFrameRate = -1;
        if (NewCameraSwitch.GameCamera is { } camera)
        {
            _stoodAt = camera.transform.position;
            _looked = camera.transform.rotation;
        }
        Words?.Say($"近处虚化计时：约 {Rounds * Ways * TurnSeconds:0} 秒，请站着不动。", 3f);
        Plugin.Log?.LogInfo($"Near blur timing: begins (frame rate limit {_rateBefore}, off meanwhile).");
        Begin();
    }

    private static void Begin()
    {
        NightVisionEyepieces.NearBlur = Now;
        _turnAt = Time.realtimeSinceStartup;
        Frames.Clear();
        Gpu.Clear();
    }

    private static void Step()
    {
        if (!NightVisionEyepieces.Active)
        {
            Stop("近处虚化计时：夜视仪关了，已中止。");
            return;
        }
        double gpu = GpuFrame();
        float into = Time.realtimeSinceStartup - _turnAt;
        // (The first turn a moment longer: the words on the screen go first.)
        float settle = _round == 0 && _turn == 0 ? 3.5f : SettleSeconds;
        if (into < settle)
            return;
        Frames.Add(Time.unscaledDeltaTime * 1000f);
        if (gpu > 0.0)
            Gpu.Add((float)gpu);
        if (into < settle + TurnSeconds - SettleSeconds)
            return;
        if (NewCameraSwitch.GameCamera is { } camera)
        {
            _moved = Mathf.Max(_moved, (camera.transform.position - _stoodAt).magnitude);
            _turned = Mathf.Max(_turned, Quaternion.Angle(camera.transform.rotation, _looked));
        }
        FrameMs[(int)Now][_round] = Middle(Frames);
        GpuMs[(int)Now][_round] = Middle(Gpu);
        if (++_turn == Ways)
        {
            _turn = 0;
            if (++_round == Rounds)
            {
                Tell();
                return;
            }
        }
        Begin();
    }

    // The graphics card's own time for the latest frame it has finished, where the game's player keeps it; 0 otherwise.
    private static double GpuFrame()
    {
        try
        {
            FrameTimingManager.CaptureFrameTimings();
            _timings ??= new Il2CppStructArray<FrameTiming>(1);
            return FrameTimingManager.GetLatestTimings(1, _timings) > 0 ? _timings[0].gpuFrameTime : 0.0;
        }
        catch (Exception e)
        {
            if (!_gpuAsked)
                Plugin.Log?.LogInfo($"Near blur timing: the graphics card's time is not to be had: {e.Message}");
            _gpuAsked = true;
            return 0.0;
        }
    }

    // The mean of the middle half: a stutter counts for nothing.
    private static float Middle(List<float> of)
    {
        if (of.Count < 8)
            return 0f;
        of.Sort();
        int from = of.Count / 4, to = of.Count - from;
        float sum = 0f;
        for (int i = from; i < to; i++)
            sum += of[i];
        return sum / (to - from);
    }

    // What a way costs over none: each round's own difference, their middle one, and how far the middle half of them spreads.
    private static (float Middle, float Spread) Over(float[][] table, Way way)
    {
        float[] apart = new float[Rounds];
        for (int i = 0; i < Rounds; i++)
            apart[i] = table[(int)way][i] - table[(int)Way.Off][i];
        Array.Sort(apart);
        return (apart[Rounds / 2], 0.5f * (apart[Rounds * 3 / 4] - apart[Rounds / 4]));
    }

    private static void Tell()
    {
        float none = Middle(new List<float>(FrameMs[0]));
        bool gpu = GpuMs[0][0] > 0f && GpuMs[1][0] > 0f && GpuMs[2][0] > 0f;
        (float ours, float oursSpread) = Over(FrameMs, Way.Ours);
        (float games, float gamesSpread) = Over(FrameMs, Way.Games);
        string shown = $"近处虚化计时结果\n不虚化：每帧 {none:0.00} 毫秒\n本模组画的：多 {ours:0.00} 毫秒（±{oursSpread:0.00}）\n游戏自带景深画的：多 {games:0.00} 毫秒（±{gamesSpread:0.00}）";
        string log = $"Near blur timing: none {none:0.000} ms a frame; ours +{ours:0.000} (±{oursSpread:0.000}), the game's +{games:0.000} (±{gamesSpread:0.000})";
        if (gpu)
        {
            (float oursGpu, float oursGpuSpread) = Over(GpuMs, Way.Ours);
            (float gamesGpu, float gamesGpuSpread) = Over(GpuMs, Way.Games);
            shown += $"\n只算显卡：{oursGpu:0.00} / {gamesGpu:0.00} 毫秒";
            log += $"; the graphics card alone {Middle(new List<float>(GpuMs[0])):0.000}, ours +{oursGpu:0.000} (±{oursGpuSpread:0.000}), the game's +{gamesGpu:0.000} (±{gamesGpuSpread:0.000})";
        }
        else
            log += "; the graphics card's own time not kept by the game";
        if (!NightVisionEyepieces.GamesDrew)
        {
            shown += "\n（游戏自带的景深没有画出来，它那一行不算数）";
            log += "; THE GAME'S DID NOT DRAW";
        }
        Plugin.Log?.LogInfo(log + $". The camera moved {_moved * 1000f:0} mm and turned {_turned:0.0} degrees at most; {Screen.width}x{Screen.height}; the frame rate limit at the end {Application.targetFrameRate}.");
        for (int i = 0; i < Rounds; i++)
            Plugin.Log?.LogInfo($"Near blur timing, round {i + 1}: frame {FrameMs[0][i]:0.000} {FrameMs[1][i]:0.000} {FrameMs[2][i]:0.000}; graphics card {GpuMs[0][i]:0.000} {GpuMs[1][i]:0.000} {GpuMs[2][i]:0.000} (none, ours, the game's).");
        Stop(shown, 25f);
    }

    private static void Stop(string words, float seconds = 5f)
    {
        _timing = false;
        Application.targetFrameRate = _rateBefore;
        NightVisionEyepieces.NearBlur = _before;
        Words?.Say(words, seconds);
    }
}

// A few words in the corner of the screen; switched off while there are none.
public sealed class NearBlurWords : MonoBehaviour
{
    public NearBlurWords(IntPtr pointer) : base(pointer) { }

    private string _words = "";
    private float _until;
    private GUIStyle? _style;

    public void Awake() => enabled = false;

    internal void Say(string words, float seconds)
    {
        _words = words;
        _until = Time.realtimeSinceStartup + seconds;
        enabled = true;
    }

    public void OnGUI()
    {
        if (Time.realtimeSinceStartup > _until)
        {
            enabled = false;
            return;
        }
        _style ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(Screen.height / 50, 14) };
        GUI.Label(new Rect(Screen.width * 0.02f, Screen.height * 0.05f, Screen.width * 0.6f, Screen.height * 0.4f), _words, _style);
    }
}
