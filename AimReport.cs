using EFT;
using UnityEngine;

namespace EFTNewCamera;

// What the aim came to, read back from the bones and said in the log a few times: whether the sight is on the view's
// middle line, whether the gun is still where it was put once the frame is drawn, whether the hands are on it.
internal static class AimReport
{
    private const float EverySeconds = 8f;   // of aiming
    private const int Most = 4;

    private static int _said, _frames, _moved, _sights;
    private static float _aimed, _offMost, _offSum, _turnMost, _gripFirst, _gripMost, _kickMost;
    private static Transform? _weapon;
    private static Vector3 _place;
    private static int _placeFrame = -1;

    internal static void Placed(Player player, Transform weapon, Vector3 place, Vector3 camera, Quaternion view, bool atTheEye)
    {
        if (_said >= Most)
            return;
        _weapon = weapon;
        _place = place;
        _placeFrame = Time.frameCount;
        if (!atTheEye)
            return;
        _aimed += Time.deltaTime;
        _frames++;
        var animation = player.ProceduralWeaponAnimation;
        Transform? bone = Scopes.Current(animation)?.Bone;
        if (bone != null)
        {
            AimArms.SightLine(animation, bone, out Vector3 sight, out Vector3 forward);
            Vector3 seen = Quaternion.Inverse(view) * (sight - camera);
            float off = new Vector2(seen.x, seen.y).magnitude * 1000f;
            _offSum += off;
            _offMost = Mathf.Max(_offMost, off);
            _turnMost = Mathf.Max(_turnMost, Vector3.Angle(forward, view * Vector3.forward));
            _sights++;
        }
        Transform? hand = player.PlayerBones?.RightPalm;
        if (hand != null)
        {
            float grip = Vector3.Distance(hand.position, weapon.position);
            if (_frames == 1)
                _gripFirst = grip;
            _gripMost = Mathf.Max(_gripMost, Mathf.Abs(grip - _gripFirst));
        }
        var recoil = animation.Shootingg?.CurrentRecoilEffect;
        if (recoil != null)
            _kickMost = Mathf.Max(_kickMost, recoil.GetHandRotationRecoil().magnitude);
        if (_aimed < EverySeconds)
            return;
        _said++;
        Plugin.Log?.LogInfo($"Aim over {_frames} frames: the sight {(_sights > 0 ? _offSum / _sights : 0f):0.0} mm off the view's line on average, {_offMost:0.0} at most, its line {_turnMost:0.00} deg off at most; "
            + $"the gun moved off its place before the frame was drawn on {_moved} frames; right hand against the gun {_gripMost * 1000f:0} mm at most from the first frame; "
            + $"recoil turn up to {_kickMost:0.00} deg; own lasers run after placing {LaserReplay.Runs} times.");
        _aimed = _offMost = _offSum = _turnMost = _gripMost = _kickMost = 0f;
        _frames = _moved = _sights = 0;
    }

    internal static void Drawn()
    {
        if (_said < Most && _placeFrame == Time.frameCount && _weapon != null && (_weapon.position - _place).sqrMagnitude > 1e-8f)
            _moved++;
    }
}
