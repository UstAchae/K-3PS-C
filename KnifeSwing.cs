using EFT;
using EFT.Animations;
using UnityEngine;

namespace EFTNewCamera;

// A knife's swing, seen from the real eye as the game's first person shows it from its own camera.
// The game's swings are made for that camera, which stands at the hands' CameraOffset in the frame the weapon hangs from
// (the ribcage) and looks along it. The camera here is at the eye, so the same swing passed low and short under it.
// While a swing plays the knife is laid from the eye as it lies from that camera, its place and its turn both, and the
// hands and arms follow it. (Up to 2.0.x only the blade's place was, the arm turned about the shoulder: the body's lean
// and twist in moving stayed in the blade's angle; the user's, 2026-12-24.)
//
// The game has two swings: the hands' own, which its first person shows, and the body's, for others to see. The body's is
// on the animator's Weapon layer, off in first person; in third person it takes the weapon over altogether (Weapon_3rd,
// Hand_Right), and the knife then goes with the body: low as it leans into a run, high as it backs away (3.0.0-dev.34:
// 20 degrees below the middle going forward, 8 going back). So the hands' own pose is taken here, from before the body's
// is put on it (PlayerBones.Offset and DeltaRotation), and it depends on the look alone.
//
// Even so the game's own stab lands 12 degrees right of the middle and 16 below it, the slash as low, with the arm not
// straight (read from its clips, and the same in the log of dev.35). As a blow lands it is therefore brought to where one
// looks and the arm stretched out; the wind-up and the way back stay the game's. The user's, 2026-12-24.
internal static class KnifeSwing
{
    private const float InSeconds = 0.12f;
    private const float OutSeconds = 0.2f;
    private const int AccountsMost = 40;

    // A blow counts as landing from how far ahead of the camera the blade is (the clips: 0.33 m at rest, 0.50 to 0.55 out).
    private const float RestAhead = 0.34f, OutAhead = 0.5f;
    // By how much it is brought to the middle then: the stab's point (7 cm right, 15 low in the clip) to 4 cm below it.
    private const float StabLeft = 0.075f, Lift = 0.11f;
    private const float ArmOut = 0.97f, PushMost = 0.25f;

    private static float _weight;
    private static Player.AbstractHandsController? _hands;
    private static Player.BaseKnifeController? _knife;
    private static bool _quick;
    private static System.IntPtr _operation;
    private static bool _kick;

    // The carry of this frame (one delegate, no allocation per frame).
    private static Vector3 _from, _to;
    private static Quaternion _turn = Quaternion.identity;
    private static readonly System.Func<Vector3, Vector3> Carried = point => _to + _turn * (point - _from);

    // How fully the view keeps its eyes on the point while a swing plays (VestibularView), 0 to 1: crouched, the swing
    // bends the body and took the view some 20 degrees down with it.
    internal static float GazeHold => _weight * _weight * (3f - 2f * _weight);

    internal static void Reset()
    {
        _weight = 0f;
        _inSwing = false;
    }

    // Each swing's account in the log: what the body's lean would have left in the blade's angle, what is left of it with
    // the swing fully in, and how far the blade was drawn in for the arm.
    private static bool _inSwing;
    private static float _bodyTurn, _left, _cut, _moved, _speed, _miss, _ahead, _aheadOut, _reachOut, _outNow, _gameHigh, _gameAcross, _armBent, _armOut, _across, _high, _highBefore;
    private static int _accounts;
    private static bool _stab;

    private static bool Swinging(Player player)
    {
        Player.AbstractHandsController? hands = player.HandsController;
        if (!Il2.Same(_hands, hands))
        {
            _hands = hands;
            _knife = hands?.TryCast<Player.BaseKnifeController>();
            _quick = _knife?.TryCast<Player.QuickKnifeKickController>() != null;
            _operation = System.IntPtr.Zero;
            _kick = false;
        }
        if (_knife == null || _quick)
            return _knife != null;
        Player.ObjectInHandsOperation? operation = _knife.CurrentHandsOperation;
        System.IntPtr now = operation?.Pointer ?? System.IntPtr.Zero;
        if (now != _operation)
        {
            _operation = now;
            _kick = operation?.TryCast<Player.KnifeController.Kick>() != null;
        }
        return _kick;
    }

    // Once the camera's place and turn are final for the frame: eye and view are what is drawn.
    internal static void Apply(Player player, Vector3 eye, Quaternion view)
    {
        bool swinging = Swinging(player);
        _weight = Mathf.MoveTowards(_weight, swinging ? 1f : 0f, Time.deltaTime / (swinging ? InSeconds : OutSeconds));
        if (swinging && !_inSwing)
        {
            _inSwing = true;
            _bodyTurn = _left = _cut = _moved = _speed = _miss = _aheadOut = _reachOut = _high = _highBefore = 0f;
        }
        else if (!swinging && _inSwing)
        {
            _inSwing = false;
            if (_accounts++ < AccountsMost)
                Plugin.Log?.LogInfo($"Knife swing: {(_stab ? "stab" : "slash")}, furthest out the blade is seen {_high:F1} deg high, {_across:F1} deg to the right, {_outNow * 100f:F0} cm ahead, the arm {_armOut * 100f:F0}% out (the game's own {_gameHigh:F1}, {_gameAcross:F1}, {_reachOut * 100f:F0} cm, {_armBent * 100f:F0}% once centred; the body's swing {_highBefore:F1} high), going ahead at {_aheadOut:F1} m/s; the body turned from the view by up to {_bodyTurn:F1} deg; the blade's turn off the game's first person by {_left:F2} deg once in; moved up to {_moved:F2} m, drawn in along the sight by up to {_cut:F2} m (arm too short); the hand off the handle by {_miss * 100f:F1} cm at most; speed {_speed:F1} m/s, state {player.MovementContext?.CurrentState?.Name}.");
        }
        if (_knife == null || _weight <= 0f)
            return;

        PlayerBones? bones = player.PlayerBones;
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        PlayerSpring? spring = animation?.HandsContainer;
        Transform? weapon = bones?.Weapon_Root_Anim;
        Transform? frame = spring?.WeaponRoot != null ? spring.WeaponRoot.parent : null;
        KnifeCollider? blade = _knife._knifeCollider;
        BoxCollider? box = blade != null ? blade.Collider : null;
        Transform? hand = bones?.RightPalm;
        if (bones == null || animation == null || spring == null || weapon == null || frame == null || blade == null || box == null || hand == null)
            return;
        BodySkins.EnsureUpperarms(player);
        if (!LimbIk.ArmOf(hand, BodySkins.Upperarms, out Transform shoulderBone, out float reach))
            return;

        // From the game's camera (in the frame it stands in), and the same from the eye.
        Vector3 bladePoint = blade.transform.TransformPoint(box.center);
        // Where the first person has the weapon: as the hands' own skeleton and the hand springs leave it.
        Vector3 bladeThere = bladePoint;
        Quaternion own = Quaternion.identity;
        if (weapon.parent is { } holder && holder != null)
        {
            Quaternion there = holder.rotation * bones.DeltaRotation;
            own = there * Quaternion.Inverse(weapon.rotation);
            bladeThere = holder.TransformPoint(bones.Offset) + own * (bladePoint - weapon.position);
        }
        Vector3 offset = spring.CameraOffset + animation._cameraByFOVOffset;
        Vector3 seen = frame.InverseTransformPoint(bladeThere) - offset;
        Vector3 game = seen;
        float landing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RestAhead, OutAhead, seen.z));
        bool stab = _quick || _knife.LastKickType == Player.EKickType.Stab;
        seen += new Vector3(stab ? -StabLeft : 0f, Lift, 0f) * landing;
        Quaternion whole = view * Quaternion.Inverse(frame.rotation) * own;

        // Where the arm does not reach that far (the eye is higher and further from the shoulder than the game's camera),
        // the knife comes in along the line of sight: on screen it stays where it is, turned as it is, only nearer.
        Vector3 shoulder = shoulderBone.position, held = whole * (hand.position - bladePoint);
        // The arm out: straight ahead until it is all but straight.
        Vector3 bent = eye + view * seen + held - shoulder;
        float arm = ArmOut * reach, short2 = arm * arm - bent.sqrMagnitude;
        if (landing > 0f && short2 > 0f)
        {
            float along = Vector3.Dot(bent, view * Vector3.forward);
            seen.z += landing * Mathf.Min(PushMost, Mathf.Sqrt(along * along + short2) - along);
        }
        Vector3 target = eye + view * seen;
        Vector3 place = target;
        if ((target + held - shoulder).sqrMagnitude > reach * reach)
        {
            float near = 0f, far = 1f;
            bool any = (eye + held - shoulder).sqrMagnitude <= reach * reach;
            for (int i = 0; i < 14; i++)
            {
                float mid = 0.5f * (near + far);
                if ((Vector3.LerpUnclamped(eye, target, mid) + held - shoulder).sqrMagnitude <= reach * reach)
                {
                    near = mid;
                    any = true;
                }
                else
                    far = mid;
            }
            if (any)
                place = Vector3.LerpUnclamped(eye, target, near);
        }

        float weight = GazeHold;
        _from = bladePoint;
        _to = Vector3.Lerp(bladePoint, place, weight);
        _turn = Quaternion.Slerp(Quaternion.identity, whole, weight);
        // Nowhere on the line in reach, or on the way in and out: no further than the arm straight.
        Vector3 palm = Carried(hand.position) - shoulder;
        if (palm.sqrMagnitude > reach * reach)
            _to += palm * (reach / palm.magnitude - 1f);

        float left = Mathf.Clamp01(player._firstPersonLeftHand);
        Vector3 rightPosition = Carried(hand.position);
        Quaternion rightRotation = _turn * hand.rotation;
        Transform? leftHand = bones.LeftPalm;
        bool both = leftHand != null && left > 0f;
        Vector3 leftPosition = Vector3.zero;
        Quaternion leftRotation = Quaternion.identity;
        if (both)
        {
            // As far as the game itself holds the left hand on the weapon.
            leftPosition = Vector3.Lerp(leftHand!.position, Carried(leftHand.position), left);
            leftRotation = Quaternion.Slerp(leftHand.rotation, _turn * leftHand.rotation, left);
        }
        Quaternion asFirstPerson = view * (Quaternion.Inverse(frame.rotation) * own * blade.transform.rotation);
        weapon.SetPositionAndRotation(Carried(weapon.position), _turn * weapon.rotation);
        if (_inSwing)
        {
            _bodyTurn = Mathf.Max(_bodyTurn, Quaternion.Angle(Quaternion.identity, whole));
            _cut = Mathf.Max(_cut, Vector3.Distance(place, target));
            _moved = Mathf.Max(_moved, Vector3.Distance(_to, bladePoint));
            _speed = Mathf.Max(_speed, player.Velocity.magnitude);
            _ahead = Vector3.Dot(player.Velocity, Vector3.ProjectOnPlane(view * Vector3.forward, Vector3.up).normalized);
            // Where the blade is furthest out, how high it is seen: as laid now, and as the body's swing would have it.
            if (_weight >= 1f && game.z > _reachOut)
            {
                Vector3 before = frame.InverseTransformPoint(bladePoint) - offset;
                _reachOut = game.z;
                _outNow = seen.z;
                _stab = stab;
                _gameHigh = Mathf.Atan2(game.y, game.z) * Mathf.Rad2Deg;
                _gameAcross = Mathf.Atan2(game.x, game.z) * Mathf.Rad2Deg;
                _armBent = bent.magnitude / reach;
                _armOut = Vector3.Distance(rightPosition, shoulder) / reach;
                _high = Mathf.Atan2(seen.y, seen.z) * Mathf.Rad2Deg;
                _across = Mathf.Atan2(seen.x, seen.z) * Mathf.Rad2Deg;
                _highBefore = Mathf.Atan2(before.y, before.z) * Mathf.Rad2Deg;
                _aheadOut = _ahead;
            }
        }
        LimbIk.GripHand(hand, BodySkins.Upperarms, rightPosition, rightRotation);
        if (both)
            LimbIk.GripHand(leftHand!, BodySkins.Upperarms, leftPosition, leftRotation);
        LimbIk.Reach(Carried);
        // (Read back from the bones once all is moved.)
        if (_inSwing && _weight >= 1f)
        {
            _left = Mathf.Max(_left, Quaternion.Angle(blade.transform.rotation, asFirstPerson));
            _miss = Mathf.Max(_miss, Vector3.Distance(hand.position, rightPosition));
        }
        Il2.Once($"Knife swing: laid from the eye as from the game's own camera, place and turn (camera offset {spring.CameraOffset.x:0.00}, {spring.CameraOffset.y:0.00}, {spring.CameraOffset.z:0.00}).");
    }
}
