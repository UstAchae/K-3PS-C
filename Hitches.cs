using System;
using System.Diagnostics;
using UnityEngine;

namespace EFTNewCamera;

// Each frame that takes far longer than those before it, said in the log with how much of it was this mod's, and whether
// memory was cleared in it: the game's own (its IL2CPP side) or the plugins' (.NET). From one LateUpdate to the next.
internal static class Hitches
{
    internal enum Part { Late, PreCull, Body, Sway, Effects, Count }
    private const int Most = 30;
    private const double LeastMilliseconds = 25, Times = 2.5;
    private static readonly long[] Spent = new long[(int)Part.Count];
    private static long _last;
    private static double _usual, _ours;
    private static int _settle, _said, _seen, _collected;
    private static TimeSpan _paused;

    internal readonly struct Timed : IDisposable
    {
        private readonly Part _part;
        private readonly long _from;

        internal Timed(Part part)
        {
            _part = part;
            _from = Stopwatch.GetTimestamp();
        }

        public void Dispose() => Spent[(int)_part] += Stopwatch.GetTimestamp() - _from;
    }

    internal static Timed Time(Part part) => new(part);

    private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    // At the start of each LateUpdate. (Not until the player has been in the world for some two hundred frames.)
    internal static void Frame(bool playing)
    {
        long now = Stopwatch.GetTimestamp();
        double took = Milliseconds(now - _last);
        _last = now;
        int collected = Il2CppSystem.GC.CollectionCount(0);
        TimeSpan paused = GC.GetTotalPauseDuration();
        long all = 0;
        foreach (long part in Spent)
            all += part;
        double ours = Milliseconds(all);
        if (!playing || !Application.isFocused)
            _settle = 200;
        else if (_settle > 0)
        {
            _settle--;
            _usual = took;
            _ours = ours;
        }
        else if (took > LeastMilliseconds && took > _usual * Times)
        {
            _seen++;
            if (_said < Most)
            {
                _said++;
                Plugin.Log?.LogInfo($"Slow frame {_seen} at {DateTime.Now:HH:mm:ss.fff}: {took:0.0} ms (usual {_usual:0.0}); this mod {ours:0.00} ms of it (usual {_ours:0.00}): late {Of(Part.Late)}, before drawing {Of(Part.PreCull)}, body {Of(Part.Body)}, "
                    + $"sway {Of(Part.Sway)}, effects {Of(Part.Effects)}; the game cleared memory {collected - _collected} times, the plugins stood still {(paused - _paused).TotalMilliseconds:0.0} ms for theirs.");
            }
        }
        else
        {
            _usual += (took - _usual) * 0.05;
            _ours += (ours - _ours) * 0.05;
        }
        Array.Clear(Spent);
        _collected = collected;
        _paused = paused;
    }

    private static string Of(Part part) => Milliseconds(Spent[(int)part]).ToString("0.00");
}
