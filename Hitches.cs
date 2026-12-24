using System;
using System.Diagnostics;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace EFTNewCamera;

// Each frame that takes far longer than those before it, said in the log with how much of it was this mod's, and whether
// memory was cleared in it: the game's own (its IL2CPP side) or the plugins' (.NET). From one LateUpdate to the next, and which stretch
// of the frame was the long one. The frames with the mod on and off are counted apart, those with the game in front only and once the
// first two hundred are over, so that the two can be compared; the count starts anew with each world.
internal static class Hitches
{
    internal enum Part { Late, PreCull, Body, Sway, Effects, Count }
    private const int Most = 40;
    private const double LeastMilliseconds = 25, Times = 2.5;
    private static readonly long[] Spent = new long[(int)Part.Count];
    private static long _last;
    private static double _usual, _ours;
    private static int _settle, _said, _seen, _collected;
    private static TimeSpan _paused;
    private static long _updating, _culling, _rendered;
    private static bool _was, _wasOn;
    private const double BigMilliseconds = 100;

    // Of the frames with the mod on, and off.
    private struct Tally
    {
        internal int Frames, Slow, Big;
        internal double Milliseconds, Ours;
        internal long Bytes, Collected, Taken, OursTaken;

        internal readonly string Said => Frames == 0 ? "none" :
            $"{Frames} frames in {Milliseconds / 1000:0} s ({Milliseconds / Frames:0.0} ms each), slow {Slow} ({Slow * 60000 / Milliseconds:0.0} a minute), over {BigMilliseconds:0} ms {Big}; this mod {Ours / Frames:0.00} ms a frame, plugins' memory {Bytes / 1024.0 / Frames:0.0} KB a frame, the game's memory {Taken / 1024.0 / Frames:0.0} KB a frame, {OursTaken / 1024.0 / Frames:0.0} of it in this mod's work, cleared {Collected} times";
    }

    private static readonly Tally[] Tallies = new Tally[2];
    private static long _allocated;

    internal readonly struct Timed : IDisposable
    {
        private readonly Part _part;
        private readonly long _from, _used;

        internal Timed(Part part)
        {
            _part = part;
            _used = Used();
            _from = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            Spent[(int)_part] += Stopwatch.GetTimestamp() - _from;
            _taken += Math.Max(0L, Used() - _used);
        }
    }

    // The game's own memory in use (its IL2CPP side), which it stops to clear every so often. It grows by whole blocks, so what one
    // frame takes says little; summed over thousands, this mod's share of all that is taken can be told.
    private static long Used()
    {
        if (_unread)
            return 0;
        try
        {
            return IL2CPP.il2cpp_gc_get_used_size();
        }
        catch (Exception e)
        {
            _unread = true;   // (the game's functions go by other names: this one may not be among those known)
            Plugin.Log?.LogInfo("The game's memory in use cannot be read here: " + e.GetType().Name);
            return 0;
        }
    }

    private static bool _unread;
    private static long _used, _taken;

    internal static Timed Time(Part part) => new(part);

    internal static void Updating() => _updating = Stopwatch.GetTimestamp();
    internal static void Culling()
    {
        if (_culling < _last)
            _culling = Stopwatch.GetTimestamp();
    }
    internal static void Rendered() => _rendered = Stopwatch.GetTimestamp();

    // The frame's stretches: this mod's LateUpdate to the first camera, the cameras, the end of the frame and the wait for the
    // next, and the updates up to this LateUpdate.
    private static string Stretches(long from, long to) => _culling < from || _rendered < _culling || _updating < _rendered ? "not all told" :
        $"late updates {Milliseconds(_culling - from):0.0}, drawing {Milliseconds(_rendered - _culling):0.0}, end and wait {Milliseconds(_updating - _rendered):0.0}, updates {Milliseconds(to - _updating):0.0}";

    private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    // At the start of each LateUpdate. (Not until the player has been in the world for some two hundred frames.)
    internal static void Frame(bool playing, bool on)
    {
        long now = Stopwatch.GetTimestamp(), from = _last;
        double took = Milliseconds(now - from);
        string? stretches = took > LeastMilliseconds && playing ? Stretches(from, now) : null;
        _last = now;
        if (playing && !_was)
        {
            _said = _seen = 0;
            Array.Clear(Tallies);
        }
        else if (!playing && _was && Tallies[0].Frames + Tallies[1].Frames > 0)
            Plugin.Log?.LogInfo($"Frames of this world with the mod on: {Tallies[1].Said}. With it off: {Tallies[0].Said}.");
        _was = playing;
        // (Switched: the frames about it belong to neither.)
        if (on != _wasOn)
            _settle = 200;
        _wasOn = on;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long used = Used();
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
            Count(on, took, ours, allocated, collected, used).Slow++;
            if (took > BigMilliseconds)
                Tallies[on ? 1 : 0].Big++;
            if (_said < Most)
            {
                _said++;
                Plugin.Log?.LogInfo($"Slow frame {_seen} at {DateTime.Now:HH:mm:ss.fff}: {took:0.0} ms (usual {_usual:0.0}), {(on ? "mod on" : "MOD OFF")}: {stretches}; this mod {ours:0.00} ms of it (usual {_ours:0.00}): late {Of(Part.Late)}, before drawing {Of(Part.PreCull)}, body {Of(Part.Body)}, "
                    + $"sway {Of(Part.Sway)}, effects {Of(Part.Effects)}; the game cleared memory {collected - _collected} times, the plugins stood still {(paused - _paused).TotalMilliseconds:0.0} ms for theirs.");
            }
        }
        else
        {
            Count(on, took, ours, allocated, collected, used);
            _usual += (took - _usual) * 0.05;
            _ours += (ours - _ours) * 0.05;
        }
        Array.Clear(Spent);
        _collected = collected;
        _paused = paused;
        _allocated = allocated;
        _used = used;
        _taken = 0;
    }

    private static ref Tally Count(bool on, double took, double ours, long allocated, int collected, long used)
    {
        ref Tally tally = ref Tallies[on ? 1 : 0];
        tally.Frames++;
        tally.Milliseconds += took;
        tally.Ours += ours;
        tally.Bytes += allocated - _allocated;
        tally.Collected += collected - _collected;
        tally.Taken += Math.Max(0L, used - _used);
        tally.OursTaken += _taken;
        return ref tally;
    }

    private static string Of(Part part) => Milliseconds(Spent[(int)part]).ToString("0.00");
}
