using System;
using EFT;
using EFT.Animations;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// A knife's swing, seen from the real eye as the game's first person shows it from its own camera.
// The game's swing animations are made for its first-person camera, which stands at the hands' CameraOffset from the
// frame the weapon hangs from (the ribcage; PlayerSpring.CameraOffset, (0.04, 0.04, 0.07) in the player prefab). The
// camera here is at the eye, much higher up the body, so the same swing passed low and short under it. While a swing
// plays the arm is raised and reached at the shoulder until the blade is where it is from that camera, as seen from the
// eye: the shoulder stays put, the right arm turns about it and straightens or bends, and the left arm goes along only
// as far as the game itself holds the left hand on the weapon (its left hand weight). The hit is cast from the blade
// as it was drawn, so it goes with it.
internal static class KnifeSwing
{
    private const float InSeconds = 0.12f;
    private const float OutSeconds = 0.2f;
    private static float _weight;
    private static bool _reported;

    private static readonly AccessTools.FieldRef<Player, float>? LeftHandWeight = Field<Player, float>("_firstPersonLeftHand");
    private static readonly AccessTools.FieldRef<ProceduralWeaponAnimation, Vector3>? FieldOfViewOffset = Field<ProceduralWeaponAnimation, Vector3>("_cameraByFOVOffset");

    private static AccessTools.FieldRef<T, F>? Field<T, F>(string name)
    {
        try
        {
            if (AccessTools.Field(typeof(T), name) != null)
                return AccessTools.FieldRefAccess<T, F>(name);
        }
        catch (Exception)
        {
        }
        NewCameraPlugin.Log?.LogWarning($"Knife swing: {typeof(T).Name}.{name} not found");
        return null;
    }

    internal static void Reset()
    {
        _weight = 0f;
        _inSwing = false;
    }

    // Each swing's account in the log (temporary, for 1.9.2's check): how far the head turned away from the view on
    // screen, and how much of the reach the arm could not give.
    private static bool _inSwing;
    private static float _swingAngle;
    private static float _swingCut;
    private static float _swingMoved;
    private static int _swingCount;

    // Once the camera's place and turn are final for the frame (balanced, recoil on): eye and view are what is drawn.
    // head: the head's own turn, for the log only.
    internal static void Apply(Player player, Vector3 eye, Quaternion view, Quaternion head)
    {
        Player.BaseKnifeController? knife = player.HandsController as Player.BaseKnifeController;
        bool swinging = knife is Player.QuickKnifeKickController
            || knife != null && knife.CurrentHandsOperation is Player.KnifeController.Kick;
        _weight = Mathf.MoveTowards(_weight, swinging ? 1f : 0f, Time.deltaTime / (swinging ? InSeconds : OutSeconds));
        if (swinging && !_inSwing)
        {
            _inSwing = true;
            _swingAngle = _swingCut = _swingMoved = 0f;
        }
        else if (!swinging && _inSwing)
        {
            _inSwing = false;
            if (_swingCount++ < 40)
                NewCameraPlugin.Log?.LogInfo($"Knife swing: head off the view by up to {_swingAngle:F1} deg, reach cut by up to {_swingCut:F3} m, blade moved up to {_swingMoved:F3} m, state {player.MovementContext?.CurrentState?.Name}");
        }
        if (_inSwing)
            _swingAngle = Mathf.Max(_swingAngle, Quaternion.Angle(head, view));
        if (knife == null || _weight <= 0f)
            return;

        PlayerBones? bones = player.PlayerBones;
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        Transform? weapon = bones?.Weapon_Root_Anim;
        Transform? frame = animation?.HandsContainer?.WeaponRoot != null ? animation.HandsContainer.WeaponRoot.parent : null;
        KnifeCollider? blade = knife._knifeCollider;
        Transform? hand = bones?.RightPalm;
        if (bones == null || animation == null || weapon == null || frame == null || blade == null || blade.Collider == null || hand == null)
            return;
        BodySkins.EnsureUpperarms(player);
        if (!LimbIk.ArmOf(hand, BodySkins.Upperarms, out Transform shoulderBone, out float reach))
            return;

        // Where the blade is from the game's camera, in the frame that camera stands in; the same from the eye.
        Vector3 cameraOffset = animation.HandsContainer.CameraOffset + (FieldOfViewOffset != null ? FieldOfViewOffset(animation) : Vector3.zero);
        Vector3 bladePoint = blade.transform.TransformPoint(blade.Collider.center);
        Vector3 target = eye + view * (frame.InverseTransformPoint(bladePoint) - cameraOffset);

        Vector3 shoulder = shoulderBone.position;
        Vector3 from = bladePoint - shoulder;
        Vector3 to = target - shoulder;
        if (from.sqrMagnitude < 1e-6f || to.sqrMagnitude < 1e-6f)
            return;
        float weight = _weight * _weight * (3f - 2f * _weight);
        Quaternion turn = Quaternion.Slerp(Quaternion.identity, PoseMath.TurnFromTo(from, to), weight);
        Vector3 along = (turn * from).normalized;
        float extend = weight * (to.magnitude - from.magnitude);
        // No further than the hand can reach with the arm straight.
        Vector3 palm = turn * (hand.position - shoulder);
        float ahead = Vector3.Dot(palm, along);
        float room = ahead * ahead - palm.sqrMagnitude + reach * reach;
        float wanted = extend;
        extend = room >= 0f ? Mathf.Min(extend, Mathf.Sqrt(room) - ahead) : Mathf.Min(extend, 0f);
        if (_inSwing)
        {
            _swingCut = Mathf.Max(_swingCut, wanted - extend);
            _swingMoved = Mathf.Max(_swingMoved, Vector3.Distance(target, bladePoint));
        }
        Vector3 shift = along * extend;
        Func<Vector3, Vector3> carried = point => shoulder + turn * (point - shoulder) + shift;

        float left = LeftHandWeight != null ? Mathf.Clamp01(LeftHandWeight(player)) : 0f;
        Vector3 rightPosition = carried(hand.position);
        Quaternion rightRotation = turn * hand.rotation;
        Transform? leftHand = bones.LeftPalm;
        Vector3 leftPosition = Vector3.zero;
        Quaternion leftRotation = Quaternion.identity;
        if (leftHand != null && left > 0f)
        {
            leftPosition = Vector3.Lerp(leftHand.position, carried(leftHand.position), left);
            leftRotation = Quaternion.Slerp(leftHand.rotation, turn * leftHand.rotation, left);
        }

        if (!_reported)
        {
            _reported = true;
            NewCameraPlugin.Log?.LogInfo($"Knife swing pose engaged: {knife.Item?.ShortName.Localized()} camera offset {cameraOffset:F3}, blade moved {Vector3.Distance(target, bladePoint):F3} m to its place from the eye, left hand weight {left:F2}");
        }

        weapon.SetPositionAndRotation(carried(weapon.position), turn * weapon.rotation);
        LimbIk.GripHand(hand, BodySkins.Upperarms, rightPosition, rightRotation);
        if (leftHand != null && left > 0f)
            LimbIk.GripHand(leftHand, BodySkins.Upperarms, leftPosition, leftRotation);
        LimbIk.Reach(carried);
    }
}
