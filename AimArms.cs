using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Animations;
using EFT.Animations.Recoil;
using EFT.InventoryLogic;
using EFT.Settings;
using HarmonyLib;
using UnityEngine;
using static EFTNewCamera.PoseMath;

namespace EFTNewCamera;

internal static partial class AimArms
{
    internal static float ForwardDistance;   // F12 前后距离: the sight moved along the view from where the game's first person has it
    private const float BlendSeconds = 0.2f;
    // Into or out of the stock at the chest (from the hip or from the aim; to the hip it is LeaveSeconds): slower, the
    // cant with the move. The user's, 2026-12-05: at 0.2 s it felt faster than aiming in (measured, it was not, in
    // centimetres or as seen), and the cant turned apart from the move looked abrupt.
    private const float StanceBlendSeconds = 0.35f;
    private static bool _blendStance;
    private static bool _wasStance;
    private const float MeanSeconds = 1f;
    private const float AimInSeconds = 0.7f;
    private const float AimInMeanSeconds = 0.08f;
    private const float LeanCatchSeconds = 0.15f;
    private static float _leanTilt;
    private static float _leanCatchUntil;
    private const float GunSmoothSeconds = 0.04f;
    private const float ReleaseSeconds = 0.3f;

    private const float BreathCenterSeconds = 6f;
    // 2.0.5: read by AimSway (public) for weapons this mod does not place (a bow); the arms' shares, which do not
    // become 1 under the first-person skeleton as the gun's do
    internal static float NowSway => Now.ArmMove;
    internal static float NowHeadFollow => Now.HeadFollow;
    internal static float NowBreath => Mathf.Min(Now.Breath, 1f);

    private static bool _suppress;
    private static bool _blendAiming;
    private static int _blendSightId;
    private static float _blend = 1f;
    private static float _mountBlend;
    private static Vector3 _offset;
    // The gun as drawn last frame, by its sight and by itself, in the world, and the two views of that frame: the head's
    // own and the balanced one that was drawn. A blend starts from it against the view the gun is placed for.
    private struct Drawn
    {
        internal Transform? Part;
        internal Vector3 Place;
        internal Quaternion Turn;
    }

    private static Drawn _drawnSight, _drawnGun;
    private static int _drawnFrame = -10;
    private static Vector3 _headEye, _viewEye, _rawEye;
    private static Quaternion _rawView = Quaternion.identity;
    private static Quaternion _headView = Quaternion.identity, _drawnView = Quaternion.identity;

    private static void Remember(Transform? sight, Transform? gun, Vector3 pivot, Vector3 displacement, Quaternion turn)
    {
        _drawnFrame = Time.frameCount;
        _drawnSight = AsDrawn(sight, pivot, displacement, turn);
        _drawnGun = AsDrawn(gun, pivot, displacement, turn);
    }

    private static Drawn AsDrawn(Transform? part, Vector3 pivot, Vector3 displacement, Quaternion turn) => part == null ? default
        : new Drawn { Part = part, Place = pivot + displacement + turn * (part.position - pivot), Turn = turn * part.rotation };

    // The frame's views, once both are known.
    internal static void NoteViews(Player player, Vector3 viewEye, Quaternion view)
    {
        _headEye = _rawEye;
        _headView = _rawView;
        _viewEye = viewEye;
        _drawnView = view;
        if (_drawnFrame == Time.frameCount && _drawnGun.Part != null)
            StanceReport.Step(player, _blendSeen ? _blend : 1f, Quaternion.Inverse(view) * (_drawnGun.Place - viewEye), Quaternion.Inverse(view) * _drawnGun.Turn);
    }

    // The gun on its way into or out of a stance placed on the balanced view: the view is balanced first until it is there,
    // or the frame the stance ends would lay the gun on another view than the one it was seen in.
    internal static bool StanceBlending => _wasStance || _blend < 1f && _blendSeen;

    private static Vector3 _blendFrom;
    private static bool _blendSeen;
    private static Vector3 _seenFrom;
    private static Quaternion _turn = Quaternion.identity;
    private static Quaternion _turnFrom = Quaternion.identity;
    private static Quaternion _viewTurnFrom = Quaternion.identity;
    private static Transform? _viewTurnPart;
    private static bool _hasMean;
    private static int _meanSightId;
    private static Vector3 _armMoveMean;
    private static Vector3 _gunMoveMean;
    private static Quaternion _armTurnMean = Quaternion.identity;
    private static Quaternion _gunTurnMean = Quaternion.identity;
    private static float _meanStart;
    private static Quaternion _armTurnCenter = Quaternion.identity;
    private static Quaternion _gunTurnCenter = Quaternion.identity;
    private static float _sightCatch;
    private static Vector3 _gunMoveSmooth;
    private static Quaternion _gunTurnSmooth = Quaternion.identity;
    private static bool _hasChase;
    private static Quaternion _chaseTurn = Quaternion.identity;
    private static bool _handAction;
    private static bool _chaseCatching;
    private static float _handActionStart;
    private static float _chaseCatchStart;
    private const float ChaseCatchSeconds = 0.4f;
    private static float _handActionMin;
    private const float BoltMinSeconds = 0.3f;
    private const float FireModeMinSeconds = 0.5f;
    private const float HandActionMaxSeconds = 2.5f;
    private static Vector3 _chase;
    private static bool _hasHeadMean;
    private static Vector3 _heldHeadPosition;
    private static Quaternion _heldHeadTurn = Quaternion.identity;
    private static float _release;
    // How the gun was carried this frame (about the pivot), which the optic camera, the lasers and the shot take too.
    private static bool _hasCarry;
    private static bool _wasHeld;   // the last placement into or out of the aim was another mod's held stance
    private static Vector3 _carryDisplacement;
    private static Vector3 _carryPivot;
    private static Quaternion _carryTurn = Quaternion.identity;
    private static int _opticFrame = -1;
    // The game's own (first-person) recoil, as a whole: the gun's slide back (the hands' position recoil) and flip (the
    // hands' turn recoil, about the recoil pivot), the view's chase of the sight and its turn after the gun
    // (FollowGun), and the view's own kick (CameraRecoil). 1 is the game's first person in all of them (F12 后坐力力度).
    internal static float RecoilStrength = 1f;
    private static float Strength => RecoilStrength;
    private static int _shotFrame = -1;
    private static Vector3? _shotFireport;

    // Leaving a scene gun (AGS, mounted machine gun) sets the procedural animation strategy from the point of
    // view the player was created with, which is first person. In third person that puts first-person weapon
    // placement and FOV scaling on the third-person rig, and the gun floats off the arms. The player's current
    // point of view is used instead.
    // The game steps the hands' springs only on frames that had a physics tick (about 60 a second): its first-person
    // camera hangs on the same springs and steps with them, but ours follows the head every frame, so above 60 fps
    // the gun moved on every other frame against the view. Our player's springs are stepped every frame, by the
    // frame's own time, instead.
    // Not the shot's recoil (RecoilStepPrefix): its springs take no account of the time a step stands for
    // (RecoilProcessBase.CalculateRecoil), so stepped every frame they played the faster the higher the frame rate
    // (2.4 times at 144 fps). They step as many times as the game's own physics ticks, as in 1.1.1.
    internal static void EveryFramePrefix(ProceduralWeaponAnimation __instance, ref float deltaTime, ref int nFixedFrames)
    {
        GamePatches.Ran[(int)GamePatches.Id.Effectors] = true;
        if (!NewCameraSwitch.Enabled || nFixedFrames < 0 || Time.deltaTime <= 0f || !Il2.Same(NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation, __instance))
            return;
        _recoilStepFor = __instance.Shootingg?.CurrentRecoilEffect;
        _recoilSteps = nFixedFrames;
        _recoilStepTime = nFixedFrames > 0 ? deltaTime / nFixedFrames : 0f;
        deltaTime = Time.deltaTime;
        nFixedFrames = 1;
        using Hitches.Timed timed = Hitches.Time(Hitches.Part.Sway);
        CalibratedSight.EveryFrame(__instance);
    }

    private static IRecoilShotEffect? _recoilStepFor;
    private static int _recoilSteps;
    private static float _recoilStepTime;
    private static bool _steppingRecoil;

    // NewRecoilShotEffect / OldRecoilShotEffect.FixedUpdate: the one step the frame's springs give the recoil is
    // taken as the game's own steps of that frame (none on a frame without a physics tick). EFT 1.3.5 steps its recoil
    // so by itself (CalculateRecoil still takes no account of the time), and it is EveryFramePrefix that would undo it.
    internal static bool NewRecoilStepPrefix(EFT.Animations.NewRecoil.NewRecoilShotEffect __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.RecoilStep] = true;
        return StepRecoil(__instance.Pointer);
    }

    internal static bool OldRecoilStepPrefix(OldRecoilShotEffect __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.RecoilStepOld] = true;
        return StepRecoil(__instance.Pointer);
    }

    private static bool StepRecoil(System.IntPtr effect)
    {
        IRecoilShotEffect? ours = _recoilStepFor;
        if (_steppingRecoil || ours == null || ours.Pointer != effect)
            return true;
        _recoilStepFor = null;
        _steppingRecoil = true;
        try
        {
            for (int i = 0; i < _recoilSteps; i++)
                ours.FixedUpdate(_recoilStepTime);
        }
        finally
        {
            _steppingRecoil = false;
        }
        return false;
    }

    // The third-person procedural animation leaves out the breath and the hands' shake that sway the gun in first
    // person; with the first-person skeleton they are put back, as the first-person procedural animation runs them
    // (into the hands' springs, which the third-person one then steps on).
    internal static void BreatheAsFirstPerson(ProceduralWeaponAnimation pwa, float deltaTime, int nFixedFrames)
    {
        GamePatches.Ran[(int)GamePatches.Id.Strategy] = true;
        if (!NewCameraSwitch.Enabled || !NewCameraSwitch.FirstPersonSkeleton || nFixedFrames <= 0 || pwa.HandsContainer?.WeaponRootAnim == null
            || !pwa.enabled || Mathf.Approximately(deltaTime, 0f))
            return;
        if (!Il2.Same(NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation, pwa))
            return;
        float step = deltaTime / nFixedFrames;
        for (int i = 0; i < nFixedFrames; i++)
        {
            if ((pwa.Mask & EProceduralAnimationMask.Breathing) != 0)
                pwa.Breath.Process(step);
            if ((pwa.Mask & EProceduralAnimationMask.HandShake) != 0)
                pwa.HandShakeEffector.Process(step);
        }
    }

    internal static void Apply(Player player)
    {
        _suppress = true;
        player.MovementContext?.PlayerAnimator?.SetAiming(false);
    }

    // The gun in the player's hands, or null; the game object told apart from the last one by its address, so the kind is
    // asked once per thing taken in hand.
    private static Player.AbstractHandsController? _hands;   // kept, so that its address stays its own
    private static Player.FirearmController? _firearm;

    internal static Player.FirearmController? Firearm(Player player)
    {
        Player.AbstractHandsController? hands = player.HandsController;
        if (hands == null)
            return null;
        if (!Il2.Same(_hands, hands))
        {
            _hands = hands;
            _firearm = hands.TryCast<Player.FirearmController>();
        }
        return _firearm;
    }

    // Another mod's stance held as an aim (HandsOffset.SetHeld), from the hip.
    internal static bool HeldStance(Player player) =>
        HandsOffset.HeldAsked && Firearm(player) != null && !player.HandsController.IsAiming
        && !(player.MovementContext != null && player.MovementContext.IsInMountedState);

    // The head's own view this frame, before it is balanced.
    internal static void HeadView(Vector3 eye, Quaternion view)
    {
        _rawEye = eye;
        _rawView = view;
    }

    internal static void AlignToCamera(Player player, Vector3 cameraPosition, Quaternion cameraRotation, bool balanced)
    {
        AlignToCameraCore(player, cameraPosition, cameraRotation, balanced);
    }

    private static void AlignToCameraCore(Player player, Vector3 cameraPosition, Quaternion cameraRotation, bool balanced)
    {
        _mounted = player.MovementContext != null && player.MovementContext.IsInMountedState;
        UpdateHandAction(player);
        HandsOffset.Aligned();
        PlayerBones bones = player.PlayerBones;
        bool gameAiming = player.HandsController != null && player.HandsController.IsAiming;
        // Another mod's stance held as an aim (HandsOffset.SetHeld): placed as the stock at the chest is, with the aim's
        // sway amounts, into it and out of it as that stance; its own pose (HandsOffset.Set) on top.
        bool held = HeldStance(player);
        bool aiming = gameAiming || held;
        bool stance = aiming && (held || ChestStance.Active);
        bool wasStance = _wasStance;
        _wasStance = stance;
        int sightId = 0;
        Vector3 target = Vector3.zero;
        Quaternion turn = Quaternion.identity;
        Vector3? sightPoint = null;
        Transform? gunPart = bones?.Weapon_Root_Anim;
        Transform? gunWhole = player.ProceduralWeaponAnimation?.HandsContainer?.Weapon;
        if (bones != null)
        {
            ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
            Transform? bone = animation != null && animation.ScopeAimTransforms != null && animation.ScopeAimTransforms.Count > 0
                ? Scopes.Current(animation)?.Bone
                : null;
            // The stock at the chest is a stance, as crouching is: the gun is placed by itself, its own origin and its bore along the view,
            // whatever sights it carries; only up at the eye is a sight looked through.
            Transform? gunItself = (held || aiming && ChestStance.Active) && animation != null ? animation.HandsContainer?.Weapon : null;
            if (gunItself != null)
                bone = gunItself;
            Vector3 sightPosition = bone != null ? bone.position : Vector3.zero;
            Vector3 sightForward = Vector3.forward;
            bool ironAligned = gunItself != null || bone != null && animation != null && ResolveIronSight(animation, bone, out sightPosition, out sightForward);
            if (gunItself != null)
                sightForward = -gunItself.up;   // the bore
            // The rangefinder: its lens is the aim point, whatever the game's aim bone does.
            bool rangefinder = RangefinderSight.TryGet(player, out Transform rangefinderLens, out Transform rangefinderBody, out float rangefinderRelief);
            if (rangefinder)
            {
                bone = rangefinderLens;
                sightPosition = bone.position;
                sightForward = RangefinderSight.Forward(rangefinderBody);
                ironAligned = true;
            }
            if (bone != null)
            {
                sightPoint = sightPosition;
                gunPart = bone;
            }
            if (PlantedAim(player))
            {
                // The mounted hip pose is already the aim pose. Leave the gun there.
                _offset = Vector3.zero;
                _turn = Quaternion.identity;
                _blend = 1f;
                _blendAiming = true;
                _blendSightId = 0;
                _hasCarry = false;
                return;
            }
            if (aiming && bone != null && animation != null)
            {
                sightId = bone.GetInstanceID();
                // How far ahead of the eye, as the game's first person has it for the sight aimed through (EyeDepth); in the stance
                // at the chest the same, for the gun's own origin, so the gun is as far forward as when aimed.
                float relief = rangefinder ? rangefinderRelief - ForwardDistance : SightRelief(animation, bone);
                // From the aiming eye: the camera, or where the eye would be at the chest, where the camera stays.
                Vector3 aimPoint = new Vector3(CameraPosition.PoseAcross, 0f, ForwardDistance + relief);
                // The stock at the chest (ChestStance): the gun's own origin there, lower and to the right of the eye. Into it and out of it
                // the gun goes as the change of what places it has it (the blend below).
                float chest = gunItself != null ? 1f : 0f;
                // Another mod's held stance: the gun's own origin where it is at the hip from the game's first-person
                // camera (HandsOffset.HipPlace), not at the chest.
                if (held && gunItself != null)
                    aimPoint = HandsOffset.HipPlace(animation, gunItself);
                else if (gunItself != null)
                    aimPoint += ChestStance.Offset;
                Transform? root = bones.Weapon_Root_Anim;
                SteadyHead(player, cameraPosition, cameraRotation, out Vector3 steadyPosition, out Quaternion steadyRotation);
                // The stock at the chest: on the view itself, balanced already (the head is not held for it).
                // (But not on the free look, 1.9.37: the head turned by the middle mouse button took the gun round with
                // it, the view being what the gun is laid along; the user's, 2026-11-27: "抵肩瞄准的时候用鼠标中键扭头，
                // 枪也跟着动了". The view as it would be without that turn: the turn taken off again about the neck.)
                if (gunItself != null)
                {
                    steadyPosition = cameraPosition;
                    steadyRotation = cameraRotation;
                    Quaternion free = FreeLookTurn(player);
                    if (_hasObserved && !Settled(free))
                    {
                        Quaternion back = Quaternion.Inverse(free);
                        steadyRotation = back * cameraRotation;
                        steadyPosition = _neckPosition + back * (cameraPosition - _neckPosition);
                    }
                }
                Quaternion bodyRotation = _bodyLook * Quaternion.Inverse(_smoothLook) * steadyRotation;
                Vector3 bodyPosition = CameraPosition.Resolve(steadyPosition - CameraPosition.Resolve(Vector3.zero, steadyRotation), bodyRotation);
                // What the recoil will still do to the sight once it is placed (the flip about the recoil pivot, and the
                // slide back as the strength has it): the place is chased with it, as the game's camera chases the sight.
                Vector3 later = !_mounted && root != null ? RecoilLater(animation, root, sightPosition) : Vector3.zero;
                if (bones.Weapon_Root_Third != null && root != null)
                    Sway(animation, bones.Weapon_Root_Third, root, bone, sightPosition, sightForward, ironAligned, sightId, bodyPosition, bodyRotation, aimPoint, later, out target, out turn);
                else
                {
                    target = bodyPosition - (sightPosition + later) + bodyRotation * aimPoint;
                    if (ironAligned)
                        turn = TurnFromTo(sightForward, bodyRotation * Vector3.forward);
                }

                if (rangefinder)
                    turn = RangefinderSight.Level(turn, rangefinderBody, bodyRotation);

                // Canted in about the line of sight, through the sight (the carry's pivot), by the same angle whatever sight
                // the game has turned the gun for.
                if (chest > 0f && !held)
                    turn = ChestStance.Canted(animation, turn, bodyRotation, chest);
                Quaternion delay = _lagLook * Quaternion.Inverse(_bodyLook);
                Vector3 placed = sightPosition + target;
                target = steadyPosition + delay * (placed - bodyPosition) - sightPosition;
                turn = delay * turn;
            }
            else if (!aiming && FollowDelay > 0f && Firearm(player) != null && bones.Weapon_Root_Anim != null)
            {
                Quaternion delay = _lagLook * Quaternion.Inverse(_smoothLook);
                if (Settled(delay))
                    delay = Quaternion.identity;
                sightPoint = cameraPosition;
                turn = delay;
            }
        }

        if (!aiming)
        {
            _hasMean = false;
            _hasHeadMean = false;
        }

        // From the hip too the gun flips with a shot, mounted or not (the game's third person leaves that out; its first
        // person has it, about the mount's centre when mounted).
        bool hipRecoil = Firearm(player) != null && RecoilMoves(player.ProceduralWeaponAnimation);
        if (!aiming && !hipRecoil && !_blendAiming && _offset.sqrMagnitude < 0.00000001f && Settled(_turn) && Settled(turn) && _blend >= 1f && !HandsOffset.Pending)
        {
            _hasCarry = false;
            Remember(gunPart, gunWhole, Vector3.zero, Vector3.zero, Quaternion.identity);
            return;
        }

        if (bones == null)
        {
            _hasCarry = false;
            return;
        }

        Transform? sightPart = gunPart;
        Vector3 pivotNow = sightPoint ?? (bones.Weapon_Root_Anim != null ? bones.Weapon_Root_Anim.position : Vector3.zero);
        Vector3? seenPivot = null;
        if (aiming != _blendAiming || sightId != _blendSightId)
        {
            _blendFrom = _offset;
            // Into or out of the stance at the chest: the gun goes along a straight line as seen, whatever the game's
            // own aim animation does under it (leaving, it starts from the eye, and would carry the gun up first). Where
            // the part was seen as it was last carried.
            // The gun itself, not its sight: the stance is by the one and the aim and the hip by the other, and a part not
            // carried last frame has no place to start from.
            _blendSeen = (stance || wasStance || ChestStance.Weight > 0f || held || _wasHeld) && gunWhole != null;
            if (_blendSeen)
                gunPart = gunWhole;
            Drawn last = _blendSeen ? _drawnGun : _drawnSight;
            Vector3 eyeThen = balanced ? _viewEye : _headEye;
            Quaternion backThen = Quaternion.Inverse(balanced ? _drawnView : _headView);
            // As it was drawn last frame, against that frame's camera: last frame's carry applied to this frame's bones
            // would put it off by however far the body moved in between, turned by the carry's turn (the stance's cant),
            // and the gun would start the blend with a jump while walking.
            bool drawnLast = gunPart != null && Il2.Same(gunPart, last.Part) && _drawnFrame == Time.frameCount - 1;
            _seenFrom = drawnLast
                ? backThen * (last.Place - eyeThen)
                : gunPart != null
                    ? Quaternion.Inverse(cameraRotation) * (_carryPivot + _turn * (gunPart.position - _carryPivot) + _offset - cameraPosition)
                    : Vector3.zero;
            _turnFrom = _turn;
            _viewTurnFrom = drawnLast
                ? backThen * last.Turn
                : gunPart != null ? Quaternion.Inverse(cameraRotation) * (_turn * gunPart.rotation) : Quaternion.identity;
            _viewTurnPart = gunPart;
            if (_blendSeen && drawnLast)
                StanceReport.Begin(!aiming ? "to the hip" : stance ? "into the stance" : "to the eye",
                    // (How far off the start was before 3.0.0-dev.28: last frame's carry on this frame's bones, against the head's own view.)
                    Vector3.Distance(_seenFrom, Quaternion.Inverse(_rawView) * (_carryPivot + _turn * (gunPart!.position - _carryPivot) + _offset - _rawEye)), balanced);
            _blend = 0f;
            _blendStance = stance || wasStance;
            _blendAiming = aiming;
            _wasHeld = held;
            _blendSightId = sightId;
        }

        if (_blend < 1f)
        {
            if (_blendSeen)
                gunPart = gunWhole;
            // Out of the stance to the hip, over as long as the game's own lowering of the gun takes, which would
            // otherwise go on moving it once the blend was done.
            _blend = Mathf.Min(1f, _blend + Time.deltaTime / (!aiming ? LeaveSeconds : _blendStance ? StanceBlendSeconds : BlendSeconds));
            float t = _blend * _blend * (3f - 2f * _blend);
            // The gun turns, as seen, along the same curve: from how it lay in view when the blend began to how it lies
            // once there. The game's own aim-in turns it in steps (the first-person animation turns it fast and stops
            // halfway), which would otherwise show as the gun halting mid-way.
            if (gunPart != null && Il2.Same(gunPart, _viewTurnPart))
            {
                Quaternion there = Quaternion.Inverse(cameraRotation) * (turn * gunPart.rotation);
                _turn = cameraRotation * Quaternion.Slerp(_viewTurnFrom, there, t) * Quaternion.Inverse(gunPart.rotation);
            }
            else
                _turn = Quaternion.Slerp(_turnFrom, turn, t);
            if (_blendSeen && gunPart != null && Il2.Same(gunPart, _viewTurnPart))
            {
                // The part where it is seen along the line, the gun turned about the part itself all the while (the
                // pivot the stance had): the hip's pivot, the camera, would swing the still-turned gun about as it came.
                // Where the hip will have it: about its own pivot.
                Vector3 part = gunPart.position;
                Vector3 there = pivotNow + turn * (part - pivotNow) + target;
                Vector3 seen = Vector3.Lerp(_seenFrom, Quaternion.Inverse(cameraRotation) * (there - cameraPosition), t);
                _offset = cameraPosition + cameraRotation * seen - part;
                seenPivot = part;
            }
            else
                _offset = Vector3.Lerp(_blendFrom, target, t);
        }
        else
        {
            _offset = target;
            _turn = turn;
        }

        Vector3 displacement = _offset;
        Quaternion carryTurn = _turn;
        Vector3 pivot = seenPivot ?? sightPoint ?? (bones.Weapon_Root_Anim != null ? bones.Weapon_Root_Anim.position : Vector3.zero);
        if (Firearm(player) != null)
        {
            displacement -= SlideBackCut(player.ProceduralWeaponAnimation, bones.Weapon_Root_Anim);
            Recoil(player.ProceduralWeaponAnimation, bones.Weapon_Root_Anim, pivot, ref displacement, ref carryTurn);
        }
        _carryDisplacement = displacement;
        _carryPivot = pivot;
        _carryTurn = carryTurn;
        _hasCarry = displacement.sqrMagnitude >= 0.00000001f || !Settled(carryTurn);
        Remember(sightPart, gunWhole, pivot, displacement, carryTurn);
        // Another mod's hand offset (HandsOffset), on the gun as placed: after Remember, so the blends into and out
        // of the aim start from the gun without it (it is put on again every frame).
        if (bones.Weapon_Root_Anim != null && HandsOffset.Pending)
        {
            HandsOffset.Compose(player, bones.Weapon_Root_Anim, aiming, ref pivot, ref displacement, ref carryTurn);
            _carryDisplacement = displacement;
            _carryPivot = pivot;
            _carryTurn = carryTurn;
            _hasCarry = displacement.sqrMagnitude >= 0.00000001f || !Settled(carryTurn);
        }
        BodySkins.EnsureUpperarms(player);
        for (int i = BodySkins.Upperarms.Count - 1; i >= 0; i--)
        {
            Transform arm = BodySkins.Upperarms[i];
            if (arm == null)
            {
                BodySkins.Upperarms.RemoveAt(i);
                continue;
            }

            for (int j = 0; j < BodySkins.Upperarms.Count; j++)
            {
                Transform other = BodySkins.Upperarms[j];
                if (i != j && other != null && arm.IsChildOf(other))
                {
                    BodySkins.Upperarms.RemoveAt(i);
                    break;
                }
            }
        }

        // The upper arms stay in their shoulders. Only the hands go where the carried gun puts them, and each
        // arm bends to reach (two-bone IK). Carrying the whole arm pulled the upper arm out of its shoulder, so
        // one shoulder bulged and the other sank in.
        Transform? weapon = bones.Weapon_Root_Anim;
        Vector3 weaponPosition = weapon != null ? pivot + displacement + carryTurn * (weapon.position - pivot) : Vector3.zero;
        Quaternion weaponRotation = weapon != null ? carryTurn * weapon.rotation : Quaternion.identity;
        Vector3 aimPivot = pivot;
        Vector3 aimDisplacement = displacement;
        Quaternion aimTurn = carryTurn;
        System.Func<Vector3, Vector3> carried = point => aimPivot + aimDisplacement + aimTurn * (point - aimPivot);
        LimbIk.GripArms(bones, BodySkins.Upperarms, null, carried, carryTurn);
        foreach (Transform arm in BodySkins.Upperarms)
        {
            if (arm != null && !LimbIk.Reaching(arm))
                Carry(arm, pivot, displacement, carryTurn);
        }
        LimbIk.Reach(carried);

        if (weapon == null)
            return;
        weapon.SetPositionAndRotation(weaponPosition, weaponRotation);
        _shotFrame = Time.frameCount;
        AimReport.Placed(player, weapon, weaponPosition, cameraPosition, cameraRotation, gameAiming && !stance && _blend >= 1f && !_mounted);
        _shotFireport = Firearm(player) is { } firearm && firearm.CurrentFireport?.Original != null
            ? firearm.CurrentFireport.Original.position
            : (Vector3?)null;
    }

    private static void StartHandAction(float minSeconds)
    {
        _handAction = true;
        _handActionStart = Time.time;
        _handActionMin = minSeconds;
    }

    private static bool IsMainFirearmsAnimator(FirearmsAnimator animator)
    {
        return NewCameraSwitch.MainPlayer is { } player && Il2.Same(Firearm(player)?.FirearmsAnimator, animator);
    }

    // A switch of the fire mode, not the mode set again as it was (other mods set it too): each call taken as a switch would keep the
    // aimed gun chasing its place, the sway through it whatever the settings (the breath held, 跟随头部).
    private static FirearmsAnimator? _fireModeOf;
    private static int _fireMode = -1;

    internal static void FireModePostfix(FirearmsAnimator __instance, Weapon.EFireMode __0, bool skipAnimation)
    {
        GamePatches.Ran[(int)GamePatches.Id.FireMode] = true;
        if (!NewCameraSwitch.Enabled || !IsMainFirearmsAnimator(__instance))
            return;
        bool switched = Il2.Same(_fireModeOf, __instance) && _fireMode != (int)__0;
        _fireModeOf = __instance;
        _fireMode = (int)__0;
        if (switched && !skipAnimation)
            StartHandAction(FireModeMinSeconds);
    }

    // A bolt worked after a shot: the shot itself (InitiateShot), not the shot's vectors, which other mods (SAIN, XM250) ask the
    // gun in hand for every frame.
    internal static void BoltShotPostfix(Player.FirearmController __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.Shot] = true;
        if (NewCameraSwitch.Enabled && Il2.Same(NewCameraSwitch.MainPlayer?.HandsController, __instance)
            && __instance.Item?.TryCast<Weapon>() is { BoltAction: true })
            StartHandAction(BoltMinSeconds);
    }

    internal static void FireModeCheckPostfix(FirearmsAnimator __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.FireModeCheck] = true;
        if (NewCameraSwitch.Enabled && IsMainFirearmsAnimator(__instance))
            StartHandAction(FireModeMinSeconds);
    }

    // The action lasts until the hands layer is back in idle, but at least long enough for the
    // trigger to reach the animator.
    private static void UpdateHandAction(Player player)
    {
        if (!_handAction)
            return;

        float elapsed = Time.time - _handActionStart;
        bool idle = true;
        try
        {
            FirearmsAnimator? animator = Firearm(player)?.FirearmsAnimator;
            if (animator != null)
                idle = animator.IsIdling() && !animator.Animator.IsInTransition(FirearmsAnimator.HANDS_LAYER_INDEX);
        }
        catch
        {
        }
        if (elapsed >= HandActionMaxSeconds || (elapsed >= _handActionMin && idle))
            _handAction = false;
    }

    internal static void AdjustShotPrefix(Player.FirearmController __instance, ref Vector3 position, ref Vector3 direction)
    {
        GamePatches.Ran[(int)GamePatches.Id.ShotVectors] = true;
        if (!NewCameraSwitch.Enabled)
            return;
        if (!_hasCarry || Time.frameCount - _shotFrame > 2)
            return;
        if (!Il2.Same(NewCameraSwitch.MainPlayer?.HandsController, __instance))
            return;
        if (_shotFireport.HasValue && (__instance.CurrentFireport?.Original?.position - _shotFireport.Value)?.sqrMagnitude < 0.000001f)
            return;

        // The game's own pose of the gun, then the carry, which was taken from the bones as they stood.
        position = _carryPivot + _carryDisplacement + _carryTurn * (position - _carryPivot);
        direction = _carryTurn * direction;
    }

    internal static void CarryOptic(Camera camera)
    {
        if (_opticFrame == Time.frameCount)
            return;
        OpticEarly.Back(camera.transform);
        if (!_hasCarry)
        {
            _opticFrame = Time.frameCount;
            OpticEarly.Drawn(camera);
            return;
        }

        _opticFrame = Time.frameCount;
        // The game placed the sight's camera from the gun as it posed it; the carry moves it with the gun.
        CarryWithGun(camera.transform);
        OpticEarly.Drawn(camera);
    }

    internal static bool GunCarried => _hasCarry;

    internal static void CarryWithGun(Transform transform)
    {
        Carry(transform, _carryPivot, _carryDisplacement, _carryTurn);
    }

    // The gun left where the game put it (not aimed, or back from the aim).
    internal static bool GunAtRest => _offset.sqrMagnitude < 0.00000001f && Settled(_turn);

    private static Quaternion Recoil(ProceduralWeaponAnimation? animation, Transform? weapon, Vector3 pivot, ref Vector3 displacement, ref Quaternion turn)
    {
        if (animation == null || weapon == null || animation.HandsContainer == null)
            return Quaternion.identity;

        Quaternion weaponRotation = turn * weapon.rotation;
        Quaternion kick = ShotKick(animation, weaponRotation);
        if (Settled(kick))
            return Quaternion.identity;

        Vector3 weaponPosition = pivot + displacement + turn * (weapon.position - pivot);
        Vector3 localPivot = animation.HandsContainer.RecoilPivot;
        if (animation.IsMountedState)
            localPivot = animation.IsBipodUsed && !animation.IsVerticalMounting
                ? animation.HandsContainer.MountingRotationCenterBipods
                : animation.HandsContainer.MountingRotationCenter;
        Vector3 recoilPivot = weaponPosition + weaponRotation * localPivot;
        displacement = recoilPivot + kick * (pivot + displacement - recoilPivot) - pivot;
        turn = kick * turn;
        return kick;
    }

    // The hands' turn recoil as the game's first person turns the gun with it (ApplyComplexRotation: the vector taken
    // into the gun's frame, about the recoil pivot), by the strength. Its fov compensation is left out: the gun here
    // is drawn at the scene's field of view.
    private static Quaternion ShotKick(ProceduralWeaponAnimation? animation, Quaternion space)
    {
        if (animation == null || animation.Shootingg?.CurrentRecoilEffect == null || Strength <= 0f)
            return Quaternion.identity;

        Vector3 recoil = animation.Shootingg.CurrentRecoilEffect.GetHandRotationRecoil();
        if (animation.Shootingg.CurrentRecoilEffect.WeaponRecoilEffect != null)
            recoil += animation.Shootingg.CurrentRecoilEffect.WeaponRecoilEffect.GetRotationRecoil();
        if (recoil.sqrMagnitude < 0.00000001f)
            return Quaternion.identity;

        return Quaternion.Euler(space * (recoil * Strength));
    }

    // The hands' position recoil, as the game put it on the gun (ApplyPosition: in the gun root's parent), in the world.
    private static Vector3 SlideBack(ProceduralWeaponAnimation? animation, Transform? root)
    {
        if (animation?.Shootingg?.CurrentRecoilEffect == null || root == null || root.parent == null)
            return Vector3.zero;
        Vector3 back = animation.Shootingg.CurrentRecoilEffect.GetHandPositionRecoil();
        if (animation.Shootingg.CurrentRecoilEffect.WeaponRecoilEffect != null)
            back += animation.Shootingg.CurrentRecoilEffect.WeaponRecoilEffect.GetPositionRecoil();
        return root.parent.TransformVector(back);
    }

    // The part of the slide back the strength takes off (none at 1): the game puts all of it on the bones.
    private static Vector3 SlideBackCut(ProceduralWeaponAnimation? animation, Transform? root)
    {
        return Mathf.Approximately(Strength, 1f) ? Vector3.zero : (1f - Strength) * SlideBack(animation, root);
    }

    private static bool RecoilMoves(ProceduralWeaponAnimation? animation)
    {
        Transform? root = animation?.HandsContainer?.WeaponRootAnim;
        return animation != null && root != null
            && (!Settled(ShotKick(animation, root.rotation)) || SlideBackCut(animation, root).sqrMagnitude > 0.00000001f);
    }

    // Aimed: how far the recoil still moves the sight once it is placed, the flip about the recoil pivot less the part
    // of the slide back the strength takes off. Worked out on the gun as the game posed it.
    private static Vector3 RecoilLater(ProceduralWeaponAnimation animation, Transform root, Vector3 sight)
    {
        Vector3 later = -SlideBackCut(animation, root);
        Quaternion kick = ShotKick(animation, root.rotation);
        if (animation.HandsContainer != null && !Settled(kick))
        {
            Vector3 recoilPivot = root.position + root.rotation * animation.HandsContainer.RecoilPivot;
            later += recoilPivot + kick * (sight - recoilPivot) - sight;
        }
        return later;
    }

    // Aimed, the game's first-person camera turns after the gun's flip (AddHandRecoilRotateToCamera): toward it at a
    // speed that grows through a burst (CameraToWeaponAngleStep, within CameraToWeaponAngleSpeedRange, the gun's own),
    // held while the recoil is steady, and let go after the shots or off the aim. Ours does the same, by the strength,
    // after the view is placed.
    private static Quaternion _follow = Quaternion.identity;
    private static Quaternion _followTarget = Quaternion.identity;
    private static float _followSpeed;
    private static int _followFrame = -1;

    internal static Quaternion FollowGun(Player player, Quaternion view)
    {
        if (_followFrame != Time.frameCount)
        {
            _followFrame = Time.frameCount;
            StepFollow(player);
        }
        return Settled(_follow) ? view : view * _follow;
    }

    private static void StepFollow(Player player)
    {
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        RotationRecoilProcessBase? hands = animation?.Shootingg?.CurrentRecoilEffect?.HandRotationRecoilEffect;
        if (animation == null || hands == null || Strength <= 0f
            || Firearm(player) == null)
        {
            _follow = _followTarget = Quaternion.identity;
            _followSpeed = 0f;
            return;
        }
        // The free look holds it where it is, as the game's does.
        if (!Settled(FreeLookTurn(player)))
            return;
        MovementContext? movement = player.MovementContext;
        bool aimed = player.HandsController.IsAiming && !ChestStance.Active
            && movement != null && !movement.IsInMountedState && !movement.IsStationaryWeaponInHands;
        bool auto = hands.TryCast<NewRotationRecoilProcess>() is { AutoFireOn: true };
        Vector3 current = hands.Current * Strength;
        Vector2 range = animation.CameraToWeaponAngleSpeedRange;
        float step = animation.CameraToWeaponAngleStep * Time.deltaTime;
        if (auto && aimed && current != Vector3.zero)
        {
            _followSpeed = Mathf.Clamp(_followSpeed + step, range.x, range.y);
            if (!hands.StableOn)
                _followTarget = Quaternion.Euler(current);
            _follow = Quaternion.Lerp(_follow, _followTarget, _followSpeed);
        }
        else if (!auto && aimed)
        {
            _followSpeed = Mathf.Clamp(_followSpeed - step, range.x, range.y);
            _followTarget = Quaternion.Euler(current);
            _follow = Quaternion.Lerp(_follow, _followTarget, _followSpeed);
        }
        else if (!aimed)
        {
            _followSpeed = Mathf.Clamp(_followSpeed - step, range.x, range.y);
            _followTarget = Quaternion.identity;
            _follow = Quaternion.Lerp(_follow, Quaternion.identity, range.y);
        }
    }

    internal static bool TrackMountedSight(Player player)
    {
        bool want = PlantedAim(player);
        PlayerBones? bones = player.PlayerBones;
        Transform? head = bones?.Head?.Original;
        if (bones == null || head == null || !SightCamera(player, out Vector3 cameraPosition, out Quaternion cameraRotation))
        {
            _mountBlend = 0f;
            return false;
        }

        _mountBlend = Mathf.MoveTowards(_mountBlend, want ? 1f : 0f, Time.deltaTime / BlendSeconds);
        float along = _mountBlend * _mountBlend * (3f - 2f * _mountBlend);
        if (along <= 0.0001f)
            return false;

        // The camera stays fixed on the head. Ease that camera onto the planted sight, and back off it.
        Quaternion fromCamera = CameraDirection.Resolve(head.rotation);
        Quaternion partialCamera = Quaternion.Slerp(fromCamera, cameraRotation, along);
        Vector3 partialCameraPosition = Vector3.Lerp(CameraPosition.Resolve(head.position, fromCamera), cameraPosition, along);
        Quaternion turn = CameraDirection.Unresolve(partialCamera) * Quaternion.Inverse(head.rotation);
        Vector3 displacement = partialCameraPosition - CameraPosition.Resolve(Vector3.zero, partialCamera) - head.position;
        MoveBody(player, bones, head, displacement, turn);
        ApplyMountedLook(bones, head);
        return true;
    }

    // Moves the body so the head lands where (displacement, turn) puts it while the gun stays planted: the hips
    // take the move and half the turn about the vertical, the upper body bends from its base for the rest, the legs
    // bend to keep their feet and the hands keep their grip.
    private static void MoveBody(Player player, PlayerBones bones, Transform head, Vector3 displacement, Quaternion turn)
    {
        Transform moved = FollowRoot(bones, head);
        BodySkins.EnsureUpperarms(player);
        BodySkins.EnsureBody(player);
        Transform? pelvis = bones.Pelvis?.Original;
        bool split = pelvis != null && moved.IsChildOf(pelvis);
        HeldPose[] planted = PlantedPoses(bones, split ? pelvis! : moved);
        System.Func<Vector3, Vector3> stay = point => point;
        LimbIk.GripArms(bones, BodySkins.Upperarms, moved, stay, Quaternion.identity);
        if (split)
            LimbIk.GripLegs(bones, pelvis!);

        // The gun stays planted, so the body has to come to the sight. Moving only the upper body squashed it
        // into the hips and twisted it off the legs. Now the hips carry the move and half the turn about the
        // vertical, the upper body bends from its base for the rest, and the legs bend to keep their feet.
        Vector3 headTarget = head.position + displacement;
        Vector3 waist = moved.position;
        Quaternion hips = split ? Scale(Twist(turn, Vector3.up), HipTurnShare) : Quaternion.identity;
        Quaternion torso = turn * Quaternion.Inverse(hips);
        Vector3 shift = headTarget - waist - turn * (head.position - waist);
        Vector3 bentWaist = waist + shift;
        System.Func<Vector3, Vector3> hipsMove = point => waist + shift + hips * (point - waist);
        System.Func<Vector3, Vector3> bodyMove = point => bentWaist + torso * (hipsMove(point) - bentWaist);
        if (split)
            Carry(pelvis!, waist, shift, hips);
        else
            Carry(moved, waist, shift, hips);
        Carry(moved, bentWaist, Vector3.zero, torso);
        CarryLooseSplit(bones.Ribcage?.Original, moved, pelvis, waist, shift, hips, bentWaist, torso);
        CarryLooseSplit(bones.Spine3?.Original, moved, pelvis, waist, shift, hips, bentWaist, torso);
        if (bones.Shoulders != null)
        {
            foreach (Transform shoulder in bones.Shoulders)
                CarryLooseSplit(shoulder, moved, pelvis, waist, shift, hips, bentWaist, torso);
        }
        CarryLooseSplit(bones.LeftShoulder?.Original, moved, pelvis, waist, shift, hips, bentWaist, torso);
        CarryLooseSplit(bones.RightShoulder?.Original, moved, pelvis, waist, shift, hips, bentWaist, torso);
        LimbIk.Reach(bodyMove, hipsMove);
        for (int i = 0; i < planted.Length; i++)
            planted[i].Transform.SetPositionAndRotation(planted[i].Position, planted[i].Rotation);
    }

    private static bool _hasMountYaw;
    private static float _mountYaw;

    // Hip-firing from a bipod or a mount: the game swings the gun about the mount point and leaves the body
    // where it was. The body is swung about the same point by the gun's turn since mounting, so it stays behind it.
    // The turn is measured against the upper body as animated: mouse turns while mounted also reach the body
    // animator (DeltaRotation), which already twists the chest part of the way. Measuring against the root
    // turned that part a second time, swinging the far shoulder onto the left hand and folding the elbow.
    internal static void FollowMountedGun(Player player)
    {
        MovementContext? movement = player.MovementContext;
        PlayerBones? bones = player.PlayerBones;
        Transform? head = bones?.Head?.Original;
        Transform? weapon = bones?.Weapon_Root_Anim;
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        if (movement == null || !movement.IsInMountedState || bones == null || head == null || weapon == null
            || animation?.HandsContainer == null || Firearm(player) is not { } firearm)
        {
            _hasMountYaw = false;
            return;
        }

        Vector3 direction = Vector3.ProjectOnPlane(firearm.WeaponDirection, Vector3.up);
        if (direction.sqrMagnitude < 0.0001f)
            return;
        float gunYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float relative = Mathf.DeltaAngle(ChestYaw(bones, player.Transform.rotation.eulerAngles.y), gunYaw);
        if (!_hasMountYaw)
        {
            _mountYaw = relative;
            _hasMountYaw = true;
        }
        float swing = Mathf.DeltaAngle(_mountYaw, relative);
        if (Mathf.Abs(swing) < 0.01f)
            return;

        Vector3 localPivot = animation.IsBipodUsed && !animation.IsVerticalMounting
            ? animation.HandsContainer.MountingRotationCenterBipods
            : animation.HandsContainer.MountingRotationCenter;
        Vector3 pivot = weapon.position + weapon.rotation * localPivot;
        Quaternion turn = Quaternion.AngleAxis(swing, Vector3.up);
        Vector3 displacement = pivot + turn * (head.position - pivot) - head.position;
        BodySkins.EnsureUpperarms(player);
        MoveBody(player, bones, head, displacement, turn);
    }

    // Facing of the upper body about the vertical, from the line across the shoulders.
    private static float ChestYaw(PlayerBones bones, float fallback)
    {
        Transform? left = bones.LeftShoulder?.Original;
        Transform? right = bones.RightShoulder?.Original;
        if (left == null || right == null)
            return fallback;
        Vector3 facing = Vector3.Cross(Vector3.ProjectOnPlane(right.position - left.position, Vector3.up), Vector3.up);
        if (facing.sqrMagnitude < 0.0001f)
            return fallback;
        return Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
    }

    // The aim pose is applied after the game turns the head, so it would wipe a free look.
    // The game look is withheld while mounted aiming, and put back on the aim pose here.
    private static void ApplyMountedLook(PlayerBones bones, Transform head)
    {
        if (_smoothedHead.sqrMagnitude < 0.0001f)
            return;

        Player? player = NewCameraSwitch.MainPlayer;
        if (player != null)
            ApplyLook(player, bones, _smoothedHead);
    }

    // The game's first-person camera takes the camera recoil on itself (CameraTransform.localEulerAngles += it), after
    // its turn after the gun; the body has none of it. Here the same on the view, by the strength.
    internal static Quaternion CameraRecoil(Player player, Quaternion cameraRotation)
    {
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        float strength = Strength;
        if (animation?.Shootingg?.CurrentRecoilEffect == null || strength <= 0f || Firearm(player) == null)
            return cameraRotation;

        Vector3 recoil = animation.Shootingg.CurrentRecoilEffect.GetCameraRotationRecoil();
        if (animation.Shootingg.CurrentRecoilEffect.WeaponRecoilEffect != null)
            recoil += animation.Shootingg.CurrentRecoilEffect.WeaponRecoilEffect.GetCameraRotationRecoil();
        if (recoil.sqrMagnitude < 0.00000001f)
            return cameraRotation;
        return cameraRotation * Quaternion.Euler(recoil * strength);
    }

    private struct HeldPose
    {
        internal Transform Transform;
        internal Vector3 Position;
        internal Quaternion Rotation;
    }

    // The torso follows the head, from the waist up. Legs stay. A bone that is not under that
    // chain still has to take the same step, or the chest and shoulders stay in the hip pose.
    private static Transform FollowRoot(PlayerBones bones, Transform head)
    {
        Transform? pelvis = bones.Pelvis?.Original;
        Transform? root = bones.RootJoint;
        Transform best = head;
        Transform? cursor = head.parent;
        while (cursor != null && cursor != pelvis && cursor != root)
        {
            best = cursor;
            cursor = cursor.parent;
        }
        return best;
    }

    private static HeldPose[] PlantedPoses(PlayerBones bones, Transform moved)
    {
        List<HeldPose> held = new();
        Hold(held, bones.Weapon_Root_Anim, moved);
        Hold(held, bones.Weapon_Root_Third, moved);
        return held.ToArray();
    }

    private const float HipTurnShare = 0.5f;

    // A bone outside the moved chain takes the hips' step unless it already sits under the hips, then the
    // upper body's bend.
    private static void CarryLooseSplit(Transform? bone, Transform moved, Transform? pelvis, Vector3 waist, Vector3 shift, Quaternion hips, Vector3 bentWaist, Quaternion torso)
    {
        if (bone == null || bone == moved || bone.IsChildOf(moved) || moved.IsChildOf(bone))
            return;
        if (pelvis == null || !bone.IsChildOf(pelvis))
            Carry(bone, waist, shift, hips);
        Carry(bone, bentWaist, Vector3.zero, torso);
    }

    private static void Hold(List<HeldPose> held, Transform? transform, Transform moved)
    {
        if (transform == null || transform == moved || !transform.IsChildOf(moved))
            return;

        // A child kept beside its parent gets a world pose while the parent is still moving,
        // which changes the grip. The parent's saved pose already brings the gun back with the hand.
        for (int i = held.Count - 1; i >= 0; i--)
        {
            Transform kept = held[i].Transform;
            if (transform == kept || transform.IsChildOf(kept))
                return;
            if (kept.IsChildOf(transform))
                held.RemoveAt(i);
        }

        held.Add(new HeldPose { Transform = transform, Position = transform.position, Rotation = transform.rotation });
    }

    private static bool SightCamera(Player player, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        ProceduralWeaponAnimation? animation = player.ProceduralWeaponAnimation;
        Transform? bone = animation != null && animation.ScopeAimTransforms != null && animation.ScopeAimTransforms.Count > 0
            ? Scopes.Current(animation)?.Bone
            : null;
        if (animation == null || bone == null)
            return false;

        ResolveIronSight(animation, bone, out Vector3 sightPosition, out Vector3 forward);
        if (forward.sqrMagnitude < 0.0001f)
            return false;
        forward.Normalize();
        bool ags = GrenadeSight.InHands(player);
        if (ags)
        {
            // The sight body only yaws. The picture inside the glass follows the barrel, and the eye sits on the sight.
            Vector3 eye = bone.position;
            Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f)
                return false;
            flat.Normalize();
            rotation = Quaternion.LookRotation(flat, Vector3.up);
            position = eye;
            return true;
        }

        Vector3 up = Vector3.ProjectOnPlane(bone.name == "aim_camera" ? bone.forward : bone.up, forward);
        if (up.sqrMagnitude < 0.0001f)
            up = Vector3.ProjectOnPlane(Vector3.up, forward);
        if (up.sqrMagnitude < 0.0001f)
            return false;
        // Sight bones do not agree on which axis is up: an "aim_camera" bone (such as a Mosin's iron sight)
        // and the mounted machine guns come out upside down. A planted sight is never upside down, so up is
        // whichever way faces the sky.
        if (Vector3.Dot(up, Vector3.up) < 0f)
            up = -up;

        rotation = Quaternion.LookRotation(forward, up);
        // A mounted machine gun: the game's first person has the eye on its sight point (measured: within a few millimetres).
        // The hand-held gun's eye depth (its aim plane, held behind the far plane, with the gun's place in the hands) put it
        // 386 mm ahead of the sight, the gun's place in the hands being nearly a metre there.
        position = player.MovementContext != null && player.MovementContext.IsStationaryWeaponInHands
            ? sightPosition
            : sightPosition - forward * (ForwardDistance + SightRelief(animation, bone));
        return true;
    }

    private static void Sway(ProceduralWeaponAnimation animation, Transform third, Transform anim, Transform sightBone, Vector3 sight, Vector3 sightForward, bool ironAligned, int sightId, Vector3 cameraPosition, Quaternion cameraRotation, Vector3 aimPoint, Vector3 later, out Vector3 displacement, out Quaternion turn)
    {
        Quaternion toCamera = Quaternion.Inverse(cameraRotation);
        Vector3 sightOnThird = third.position + third.rotation * (Quaternion.Inverse(anim.rotation) * (sight - anim.position));
        Vector3 armMove = toCamera * (sightOnThird - cameraPosition);
        Vector3 rawGunMove = toCamera * (sight - sightOnThird);
        Quaternion armTurn = toCamera * third.rotation;
        Quaternion rawGunTurn = Quaternion.Inverse(third.rotation) * anim.rotation;

        bool sightChanged = !_hasMean || sightId != _meanSightId;
        if (sightChanged)
        {
            _gunMoveSmooth = rawGunMove;
            _gunTurnSmooth = rawGunTurn;
            _lagLook = _smoothLook;
            _armMoveMean = armMove;
            _gunMoveMean = rawGunMove;
            _armTurnMean = armTurn;
            _gunTurnMean = rawGunTurn;
            _armTurnCenter = armTurn;
            _gunTurnCenter = rawGunTurn;
            _meanSightId = sightId;
            _meanStart = Time.time;
            _hasMean = true;
            _hasChase = false;
            _sightCatch = 0.35f;
        }
        else
        {
            float smooth = 1f - Mathf.Exp(-Time.deltaTime / GunSmoothSeconds);
            _gunMoveSmooth = Vector3.Lerp(_gunMoveSmooth, rawGunMove, smooth);
            _gunTurnSmooth = Quaternion.Slerp(_gunTurnSmooth, rawGunTurn, smooth).normalized;
        }

        Vector3 gunMove = _gunMoveSmooth;
        Quaternion gunTurn = _gunTurnSmooth;
        float meanSeconds = Time.time - _meanStart < AimInSeconds ? AimInMeanSeconds : MeanSeconds;
        // Leaning is a change of pose, not sway: while the lean changes, and a little after, the means and centres
        // catch up at once, so the gun follows the lean instead of drifting there over a second or more.
        float tilt = NewCameraSwitch.MainPlayer?.MovementContext?.SmoothedTilt ?? 0f;
        if (!sightChanged && Mathf.Abs(tilt - _leanTilt) > 0.001f)
            _leanCatchUntil = Time.time + LeanCatchSeconds;
        _leanTilt = tilt;
        if (Time.time < _leanCatchUntil)
        {
            meanSeconds = AimInMeanSeconds;
            _sightCatch = Mathf.Max(_sightCatch, Time.deltaTime);
        }
        float follow = 1f - Mathf.Exp(-Time.deltaTime / meanSeconds);
        _armMoveMean = Vector3.Lerp(_armMoveMean, armMove, follow);
        _gunMoveMean = Vector3.Lerp(_gunMoveMean, gunMove, follow);
        _armTurnMean = Quaternion.Slerp(_armTurnMean, armTurn, follow).normalized;
        _gunTurnMean = Quaternion.Slerp(_gunTurnMean, gunTurn, follow).normalized;

        Vector3 smoothSight = sight + cameraRotation * (gunMove - rawGunMove);
        float armMoveScale = _mounted ? 0f : Now.ArmMove;
        float gunMoveScale = _mounted ? 0f : Now.GunMove;
        float armTurnScale = _mounted ? 0f : Now.ArmTurn;
        float gunTurnScale = _mounted ? 0f : Now.GunTurn;
        float breathScale = _mounted ? 0f : Now.Breath;
        Vector3 sway = armMoveScale * (armMove - _armMoveMean) + gunMoveScale * (gunMove - _gunMoveMean);
        Vector3 pinned = toCamera * (cameraPosition + cameraRotation * (aimPoint + sway) - smoothSight - later);
        float side = 1f;
        bool chasing = _hasChase && (_handAction || _chaseCatching);
        if (_hasChase)
        {
            float speed = animation.AimingSpeed * animation.CameraSmoothBlender.Value;
            if (speed <= 0f)
                speed = 16f;
            side = 1f - Mathf.Exp(-speed * Time.deltaTime);
            float depth = 1f - Mathf.Exp(-animation.CameraSmoothTime * Time.deltaTime);
            _chase.x += (pinned.x - _chase.x) * side;
            _chase.y += (pinned.y - _chase.y) * side;
            _chase.z += (pinned.z - _chase.z) * depth;
        }
        else
        {
            _chase = pinned;
        }
        displacement = smoothSight - sight + cameraRotation * _chase;

        if (_sightCatch > 0f)
        {
            float catchUp = 1f - Mathf.Exp(-Time.deltaTime / 0.08f);
            _armTurnCenter = Quaternion.Slerp(_armTurnCenter, armTurn, catchUp).normalized;
            _gunTurnCenter = Quaternion.Slerp(_gunTurnCenter, rawGunTurn, catchUp).normalized;
            _sightCatch -= Time.deltaTime;
        }
        else
        {
            float slow = 1f - Mathf.Exp(-Time.deltaTime / BreathCenterSeconds);
            _armTurnCenter = Quaternion.Slerp(_armTurnCenter, _armTurnMean, slow).normalized;
            _gunTurnCenter = Quaternion.Slerp(_gunTurnCenter, _gunTurnMean, slow).normalized;
        }
        Quaternion armBase = _armTurnCenter * Scale(Quaternion.Inverse(_armTurnCenter) * _armTurnMean, breathScale);
        Quaternion gunBase = _gunTurnCenter * Scale(Quaternion.Inverse(_gunTurnCenter) * _gunTurnMean, breathScale);
        Quaternion keptArm = armBase * Scale(Quaternion.Inverse(_armTurnMean) * armTurn, armTurnScale);
        Quaternion keptGun = gunBase * Scale(Quaternion.Inverse(_gunTurnMean) * gunTurn, gunTurnScale);
        // The position above is always chased. The turn is chased only during a bolt cycle or fire mode
        // switch, so that animation shows first; otherwise chasing it lets breath sway through a held breath.
        Quaternion pinnedTurn = LineOfSight(animation, sightBone, sightForward, ironAligned, anim, armBase * gunBase) * keptArm * keptGun * Quaternion.Inverse(armTurn * rawGunTurn);
        // The catch-up after the action has a fixed length. Waiting for the chase to settle never ends
        // while breath sway keeps moving the target.
        if (_handAction)
            _chaseCatchStart = Time.time;
        if (chasing)
        {
            _chaseTurn = Quaternion.Slerp(_chaseTurn, pinnedTurn, side).normalized;
            if (!_handAction)
            {
                float t = Mathf.Clamp01((Time.time - _chaseCatchStart) / ChaseCatchSeconds);
                _chaseTurn = Quaternion.Slerp(_chaseTurn, pinnedTurn, t * t * (3f - 2f * t)).normalized;
                if (t >= 1f)
                    _chaseCatching = false;
            }
        }
        else
        {
            _chaseTurn = pinnedTurn;
        }
        _hasChase = true;
        if (_handAction)
            _chaseCatching = true;
        turn = cameraRotation * _chaseTurn * toCamera;
    }

    private static Quaternion LineOfSight(ProceduralWeaponAnimation animation, Transform sightBone, Vector3 sightForward, bool ironAligned, Transform anim, Quaternion weaponInCamera)
    {
        Vector3 axis = ironAligned ? sightForward : sightBone.name == "aim_camera" ? -sightBone.up : -sightBone.forward;
        Vector3 sightInCamera = weaponInCamera * (Quaternion.Inverse(anim.rotation) * axis);
        float zeroing = 0f;
        try
        {
            // The physical marker axis already contains the iron-sight slope.
            // Applying the native cached slope again would calibrate it twice.
            if (!ironAligned) zeroing = animation._currentLineOfSightDeltaAngle;
        }
        catch
        {
        }
        if (Mathf.Abs(zeroing) > 0.0001f)
            sightInCamera = Quaternion.AngleAxis(-zeroing, weaponInCamera * Vector3.right) * sightInCamera;
        return TurnFromTo(sightInCamera, Vector3.forward);
    }

    private static void SteadyHead(Player player, Vector3 cameraPosition, Quaternion cameraRotation, out Vector3 position, out Quaternion rotation)
    {
        position = cameraPosition;
        rotation = cameraRotation;
        if (!_hasObserved)
            return;

        if (_smoothedHead.sqrMagnitude > 0.01f)
        {
            if (!_hasHeadMean)
            {
                _heldHeadPosition = _headPositionNow;
                _heldHeadTurn = AimTurn();
                _hasHeadMean = true;
            }
            _release = 1f;
            position = _neckPosition + _smoothLook * _heldHeadPosition;
            rotation = _smoothLook * _heldHeadTurn;
            return;
        }

        if (!_hasHeadMean)
        {
            _release = 0f;
            _hasHeadMean = true;
        }

        Vector3 steadyPosition = _headPositionNow;
        Quaternion steadyTurn = AimTurn();
        if (_release > 0f)
        {
            _release = Mathf.Max(0f, _release - Time.deltaTime / ReleaseSeconds);
            float held = _release * _release * (3f - 2f * _release);
            steadyPosition = Vector3.Lerp(steadyPosition, _heldHeadPosition, held);
            steadyTurn = Quaternion.Slerp(steadyTurn, _heldHeadTurn, held);
        }

        _heldHeadPosition = steadyPosition;
        _heldHeadTurn = steadyTurn;
        position = _neckPosition + _smoothLook * steadyPosition;
        rotation = _smoothLook * steadyTurn;
    }

    // The point aimed through and the line it looks along, as the gun lies now (AimReport).
    internal static void SightLine(ProceduralWeaponAnimation animation, Transform bone, out Vector3 position, out Vector3 forward) =>
        ResolveIronSight(animation, bone, out position, out forward);

    private static bool ResolveIronSight(ProceduralWeaponAnimation animation, Transform bone, out Vector3 position, out Vector3 forward)
    {
        if (CalibratedSight.TryResolve(animation, bone, out position, out forward))
            return true;
        position = bone.position;
        forward = bone.name == "aim_camera" ? -bone.up : -bone.forward;
        var scope = Scopes.Current(animation);
        Transform? weapon = animation.HandsContainer?.Weapon;
        return scope != null && weapon != null && IronSightAlignment.TryResolve(weapon, bone,
            scope.AlignIfAvailable, scope.IsOptic, out position, out forward);
    }

    // Where the eye is along the gun's bore (in the gun's frame, m), as the game puts the first-person camera there: at the aim plane the
    // game chose for the sight (FindCameraDepth: the sight's own, a magnified sight's far plane, else the gun's default; that plane is
    // in the gun root's frame), no further forward than the far plane allows (UpdateFarPlane: just behind the nearest magnified
    // sight's eyepiece, its eye guard off it). The game works those out again as the sights change only in first person; this mod's
    // view is third person, and they are worked out for it as the sights change (Scopes.DepthAsFirstPerson).
    private static float EyeDepth(ProceduralWeaponAnimation animation)
    {
        var hands = animation.HandsContainer;
        WeaponPrefab.AimPlane? plane = GunAimPlane(animation, out float far);
        if (plane == null)
            return float.NaN;
        float shift = hands.Weapon.localPosition.y;
        float depth = Mathf.Min(plane.Depth, far - shift);
        if (animation._currentAimingPlane?.Pointer != _loggedGamePlane?.Pointer || animation._farPlane?.Pointer != _loggedGameFar?.Pointer)
        {
            _loggedGamePlane = animation._currentAimingPlane;
            _loggedGameFar = animation._farPlane;
            WeaponPrefab.AimPlane? game = animation._currentAimingPlane ?? hands.DefaultAimPlane;
            float gameDepth = game == null ? float.NaN
                : animation._farPlane != null ? Mathf.Min(game.Depth, animation._farPlane.Depth - shift) : game.Depth;
            if (game != null && Mathf.Abs(gameDepth - depth) > 0.001f)
                Plugin.Log?.LogInfo($"Eye along the gun {(depth + shift) * 1000f:F0} mm (aim plane {plane.Name}), the game's for this sight as it is set {(gameDepth + shift) * 1000f:F0} mm ({game.Name})");
        }
        return depth + shift;
    }

    // One aim plane for the gun, whichever of its sights is aimed through and whatever it is set to: the game picks one for each sight
    // and each of its settings (FindCameraDepth; a sight counts as magnified only while set so, IsOptic), and the arms moved forward or back
    // with Alt or Ctrl and the right button (an EOTech's magnifier and its holographic sight), or when the aim began on another sight than
    // last time. The plane is the one the game picks for the gun's first sight that can magnify, as it picks it while that is set to
    // magnify (its eye behind the eyepiece), else for its first sight (the one the game starts on). The far plane, behind each such sight's
    // eyepiece (UpdateFarPlane), likewise counts every sight that can magnify, however it is set.
    private static WeaponPrefab.AimPlane? GunAimPlane(ProceduralWeaponAnimation animation, out float far)
    {
        var hands = animation.HandsContainer;
        var sights = animation.ScopeAimTransforms;
        far = hands.FarPlane != null ? hands.FarPlane.Depth : float.PositiveInfinity;
        if (sights == null || sights.Count == 0)
        {
            if (animation._farPlane != null)
                far = animation._farPlane.Depth;
            return animation._currentAimingPlane ?? hands.DefaultAimPlane;
        }
        ProceduralWeaponAnimation.SightNBone? main = null;
        for (int i = 0; i < sights.Count; i++)
        {
            ProceduralWeaponAnimation.SightNBone sight = sights[i];
            if (!CanMagnify(sight))
                continue;
            main ??= sight;
            if (sight.Bone != null)
                far = Mathf.Min(far, animation.AimTransformDepth(sight.Bone) - sight.EyeGuardShift);
        }
        bool magnifies = main != null;
        main ??= sights[0];
        string? custom = main?.Mod?.CustomAimPlane;
        if (!string.IsNullOrEmpty(custom) && hands.CustomAimPlanes != null)
            foreach (WeaponPrefab.AimPlane p in hands.CustomAimPlanes)
                if (p != null && p.Name == custom)
                    return p;
        return (magnifies ? hands.FarPlane : hands.DefaultAimPlane) ?? animation._currentAimingPlane;
    }

    private static bool CanMagnify(ProceduralWeaponAnimation.SightNBone? sight)
        => sight != null && sight.ScopePrefabCache != null && sight.ScopePrefabCache.HasOptics && sight.BoneRelatesToOptics;

    private static WeaponPrefab.AimPlane? _loggedGamePlane, _loggedGameFar;

    private static float SightRelief(ProceduralWeaponAnimation animation, Transform bone)
    {
        if (animation.HandsContainer == null || animation.HandsContainer.Weapon == null)
            return 0f;

        float eye = EyeDepth(animation);
        if (float.IsNaN(eye))
            return 0f;

        float boneDepth = 0f - animation.HandsContainer.Weapon.InverseTransformPoint(bone.position).y;
        return boneDepth - eye;
    }

    internal static void Release(Player? player)
    {
        _blendAiming = false;
        _blendSightId = 0;
        _blend = 1f;
        _mountBlend = 0f;
        _offset = Vector3.zero;
        _blendFrom = Vector3.zero;
        _turn = Quaternion.identity;
        _turnFrom = Quaternion.identity;
        _viewTurnPart = null;
        _hasMean = false;
        _hasHeadMean = false;
        _hasChase = false;
        _handAction = false;
        _chaseCatching = false;
        _release = 0f;
        _smoothedHead = Vector3.zero;
        _freeLookFrom = Vector3.zero;
        _freeLookWeight = 0f;
        _freeLookReturning = false;
        _pitchUnderLook = false;
        _headLock = 0f;
        ReleaseHead();
        _hands = null;
        _firearm = null;
        _drawnSight = _drawnGun = default;
        _blendSeen = _wasStance = false;
        if (!_suppress)
            return;

        _suppress = false;
        if (player?.HandsController != null && player.HandsController.IsAiming)
            player.MovementContext?.PlayerAnimator?.SetAiming(true);
    }

    // Switched off: the aim stamina drain and the aim field of view worked out by the game's own rules again.
    internal static void GiveBackAim(Player player)
    {
        try
        {
            if (player.Physical?.TryCast<Physical>() is { } physical)
                physical.Aim(physical._aimMass);
            player.ProceduralWeaponAnimation?.OnAimOrPoseChanged(true);
        }
        catch (System.Exception e)
        {
            Plugin.Log?.LogWarning("Giving the aim back to the game failed: " + e.Message);
        }
    }

    internal static void SetAimingPrefix(PlayerAnimator __instance, ref bool isAiming)
    {
        GamePatches.Ran[(int)GamePatches.Id.SetAiming] = true;
        if (!_suppress || !isAiming || !NewCameraSwitch.Enabled)
            return;

        if (Il2.Same(NewCameraSwitch.MainPlayer?.MovementContext?.PlayerAnimator, __instance))
            isAiming = false;
    }
}
