using EFT;
using UnityEngine;

namespace EFTNewCamera;

// The gun's way into and out of the stock at the chest, as seen, said in the log a number of times: its largest step from one
// frame to the next beside the usual one, and how far off the start of the way was as it used to be taken.
internal static class StanceReport
{
    private const int Most = 40;
    private static int _said, _frames, _lastFrame = -10;
    private static bool _on, _balanced;
    private static string _way = "";
    private static float _before, _first, _largest, _largestAt, _largestTurn, _sum, _speed;
    private static Vector3 _seen;
    private static Quaternion _turn;

    internal static void Begin(string way, float before, bool balanced)
    {
        if (_said >= Most)
            return;
        if (_on)
            Say("cut short");
        _on = true;
        _way = way;
        _before = before;
        _balanced = balanced;
        _frames = 0;
        _first = _largest = _largestAt = _largestTurn = _sum = _speed = 0f;
    }

    // Each frame, once the view is known: how far on its way the gun is, and where it is seen.
    internal static void Step(Player player, float at, Vector3 seen, Quaternion turn)
    {
        if (_said >= Most)
            return;
        if (_on && _lastFrame == Time.frameCount - 1)
        {
            float step = Vector3.Distance(seen, _seen);
            if (_frames++ == 0)
                _first = step;
            _sum += step;
            if (step > _largest)
            {
                _largest = step;
                _largestAt = at;
            }
            _largestTurn = Mathf.Max(_largestTurn, Quaternion.Angle(turn, _turn));
            _speed = Mathf.Max(_speed, player.Velocity.magnitude);
            if (at >= 1f)
                Say("done");
        }
        _seen = seen;
        _turn = turn;
        _lastFrame = Time.frameCount;
    }

    private static void Say(string how)
    {
        _on = false;
        if (_frames == 0)
            return;
        _said++;
        Plugin.Log?.LogInfo($"Stance: the gun {_way}, {how}, {_frames} frames at up to {_speed:0.0} m/s{(_balanced ? "" : ", NOT on the balanced view")}: steps as seen {_first * 1000f:0.0} mm first, "
            + $"{_sum / _frames * 1000f:0.0} on average, {_largest * 1000f:0.0} at most (at {_largestAt:0.00} of the way), {_largestTurn:0.0} deg at most; its start was {_before * 1000f:0} mm off as taken before.");
    }
}
