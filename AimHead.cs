using Comfort.Common;
using EFT;
using EFT.Animations;
using UnityEngine;
using static EFTNewCamera.PoseMath;

namespace EFTNewCamera;

// The head's part of AimArms: the mouse look the body is posed with, the free look at the neck, the walk's head sway,
// the sprint's pitch, the lifted head model. (Split from AimArms.cs for the SPT 5.0.0 line, where it came first.)
internal static partial class AimArms
{
    // Leaving an aim (as aimed or at the chest) to the hip: as long as the game's own lowering of the gun takes.
    private const float LeaveSeconds = 0.35f;

    private const float HeadSmoothSeconds = 0.05f;

    private const float HeadLockSeconds = 0.2f;

    internal sealed class SwayAmounts
    {
        public float GunMove;
        public float GunTurn;
        public float ArmMove;
        public float ArmTurn;
        public float HeadFollow;
        public float Breath;
    }

    internal static readonly SwayAmounts Normal = new() { GunMove = 0.05f, GunTurn = 0.05f, ArmMove = 0.05f, ArmTurn = 0.05f, HeadFollow = 0.1f, Breath = 1f };
    internal static readonly SwayAmounts Holding = new();
    internal static readonly SwayAmounts Exhausted = new() { GunMove = 1f, GunTurn = 1f, ArmMove = 1f, ArmTurn = 1f, HeadFollow = 1f, Breath = 1f };

    private static readonly SwayAmounts Now = new() { GunMove = 0.05f, GunTurn = 0.05f, ArmMove = 0.05f, ArmTurn = 0.05f, HeadFollow = 0.1f, Breath = 1f };

    private const float FollowDelay = 0.1f;   // seconds the gun trails the view when swinging the mouse
    internal static float WalkHeadSway;
    internal static float HeadModelPitch;
    private const float MaxDelayDegrees = 15f;

    private static Quaternion _lagLook = Quaternion.identity;

    private static bool _hasCenter;
    private const float StateBlendSeconds = 0.3f;
    private static float _holdWeight;
    private static float _tiredWeight;
    private static int _turnFrame = -1;
    private static int _rotateHeadFrame = -1;
    private static Quaternion _headTurnRaw = Quaternion.identity;
    private static bool _hasYawCenter;
    private static Quaternion _lookCenter = Quaternion.identity;
    private static Quaternion _headTurnSmooth = Quaternion.identity;
    private static float _headLock;
    private static bool _hasObserved;
    private static Quaternion _smoothLook = Quaternion.identity;

    // The mouse the body bones were posed with. The body animator poses from what the previous frame's
    // movement update handed it, so the bones trail MovementContext.Rotation by one movement update.
    private static Quaternion _bodyLook = Quaternion.identity;
    private static Vector2 _posedMouse;
    private static int _posedFrame = -1;
    private static Vector2 _previousPosedMouse;
    private static int _previousPosedFrame = -1;
    private static Vector3 _neckPosition;
    private static Vector3 _headPositionNow;

    private static Vector3 _smoothedHead;
    private static int _headSmoothFrame = -1;

    private static bool _mounted;

    // The movement update hands Aim_angle / DeltaRotation to the body animator. Measured in game, the
    // bones seen this frame follow the value handed over in the previous frame, so both are kept.
    internal static void MovementUpdatePostfix(MovementContext __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.Movement] = true;
        if (!NewCameraSwitch.Enabled || !Il2.Same(NewCameraSwitch.MainPlayer?.MovementContext, __instance))
            return;

        if (_posedFrame != Time.frameCount)
        {
            _previousPosedMouse = _posedMouse;
            _previousPosedFrame = _posedFrame;
        }
        _posedMouse = __instance.Rotation;
        _posedFrame = Time.frameCount;
    }

    // Third-person VisualPass only places the weapon (sprint pose included) while the body
    // mesh is on screen. Looking up from the head camera takes the body out of view.
    internal static void VisiblePostfix(Player __instance, ref bool __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.IsVisible] = true;
        if (!__result && NewCameraSwitch.Enabled && __instance.IsYourPlayer)
            __result = true;
    }

    internal static void SetStrategyPrefix(ProceduralWeaponAnimation __instance, ref EPointOfView pointOfView)
    {
        GamePatches.Ran[(int)GamePatches.Id.SetStrategy] = true;
        if (!NewCameraSwitch.Enabled)
            return;
        Player? player = NewCameraSwitch.MainPlayer;
        if (player != null && player.IsYourPlayer && Il2.Same(player.ProceduralWeaponAnimation, __instance)
            && player.PointOfView == EPointOfView.ThirdPerson)
            pointOfView = EPointOfView.ThirdPerson;
    }

    // A bipod and a scene gun (the mounted machine gun or grenade launcher) both stay where they are.
    // Aiming moves the head onto that sight instead of moving the gun.
    private static bool PlantedAim(Player player)
    {
        if (player.HandsController == null || !player.HandsController.IsAiming || player.MovementContext == null)
            return false;

        return player.MovementContext.IsInMountedState || player.MovementContext.IsStationaryWeaponInHands;
    }

    internal static void VisualPassPostfix(Player __instance)
    {
        using Hitches.Timed timed = Hitches.Time(Hitches.Part.Body);
        GamePatches.Ran[(int)GamePatches.Id.VisualPass] = true;
        if (!NewCameraSwitch.Enabled || !__instance.IsYourPlayer)
            return;

        _mounted = __instance.MovementContext != null && __instance.MovementContext.IsInMountedState;
        ApplyHeadLock(__instance);
        UpdateFreeLookReturn(__instance);
        SprintHeadPitch(__instance);
        CalmWalkHead(__instance);
        Transform? head = __instance.PointOfView != EPointOfView.FreeCamera ? __instance.PlayerBones?.Head?.Original : null;
        if (head != null)
        {
            LiftHead(head);
            HeadwearTilt.Apply(__instance, head);
        }
    }

    private static Vector3 _freeLookFrom;
    private static float _freeLookWeight;
    private static bool _freeLookReturning;
    private static bool _pitchUnderLook;

    // While the button is held the head follows the free look. After release, that offset
    // shrinks back to the sprint pose; the pose corrections have to grow in step with it,
    // or the head visits the raw animation and then jumps.
    private static void UpdateFreeLookReturn(Player player)
    {
        Vector3 raw = player.HeadRotation;
        float now = Mathf.Max(_smoothedHead.magnitude, raw.magnitude);
        bool live = raw.sqrMagnitude > 0.01f || _smoothedHead.sqrMagnitude > 0.01f;
        if (!live)
        {
            _freeLookReturning = false;
            _freeLookFrom = Vector3.zero;
            _freeLookWeight = 0f;
            return;
        }

        bool holding = !_freeLookReturning && (player.MouseLookControl || !player.IsResettingLook);
        if (holding)
        {
            _freeLookFrom = _smoothedHead.magnitude >= raw.magnitude ? _smoothedHead : raw;
            _freeLookWeight = 1f;
            return;
        }

        _freeLookReturning = true;
        if (_freeLookFrom.sqrMagnitude < 0.01f)
            _freeLookFrom = _smoothedHead.magnitude >= raw.magnitude ? _smoothedHead : raw;
        float span = _freeLookFrom.magnitude;
        _freeLookWeight = span < 0.01f ? 0f : Mathf.Clamp01(now / span);
    }

    private const float SprintPitchSeconds = 0.2f;
    private static float _sprintPitch;
    private const float PitchCenterSeconds = 0.5f;
    private static bool _hasPitchCenter;
    private static float _pitchCenter;

    // Sprint animation holds the head level; third-person RotateHead only adds free look, not mouse pitch.
    private static void SprintHeadPitch(Player player)
    {
        Transform? head = player.PlayerBones?.Head?.Original;
        if (head == null || player.MovementContext == null)
            return;

        bool sprinting = player.MovementContext.CurrentState != null
            && player.MovementContext.CurrentState.Name == EPlayerState.Sprint
            && (player.HandsController == null || !player.HandsController.IsAiming);
        _sprintPitch = Mathf.MoveTowards(_sprintPitch, sprinting ? 1f : 0f, Time.deltaTime / SprintPitchSeconds);

        if (_freeLookWeight <= 0f)
        {
            Vector3 forward = CameraDirection.Resolve(head.rotation) * Vector3.forward;
            float headPitch = -Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (!_hasPitchCenter)
            {
                _pitchCenter = headPitch;
                _hasPitchCenter = true;
            }
            else
                _pitchCenter = Mathf.Lerp(_pitchCenter, headPitch, 1f - Mathf.Exp(-Time.deltaTime / PitchCenterSeconds));
        }

        float sprintBlend = _sprintPitch * _sprintPitch * (3f - 2f * _sprintPitch);
        bool underLook = _pitchUnderLook;
        _pitchUnderLook = false;
        if (underLook || sprintBlend <= 0f)
            return;

        float missing = Mathf.DeltaAngle(_pitchCenter, player.MovementContext.Pitch) * sprintBlend;
        if (Mathf.Abs(missing) < 0.01f)
            return;

        ApplySprintPitch(player, missing);
    }

    private static bool SprintPitchAngle(Player player, out float missing)
    {
        missing = 0f;
        if (player.MovementContext == null)
            return false;

        float sprintBlend = _sprintPitch * _sprintPitch * (3f - 2f * _sprintPitch);
        if (sprintBlend <= 0f)
            return false;

        missing = Mathf.DeltaAngle(_pitchCenter, player.MovementContext.Pitch) * sprintBlend;
        return Mathf.Abs(missing) >= 0.01f;
    }

    private static void ApplySprintPitch(Player player, float missing)
    {
        if (player.MovementContext == null)
            return;

        Vector3 axis = Quaternion.Euler(0f, player.MovementContext.Rotation.x, 0f) * Vector3.right;
        Transform? neck = player.PlayerBones?.Neck;
        Transform? head = player.PlayerBones?.Head?.Original;
        float neckTurn = neck != null ? missing * 0.5f : 0f;
        if (neck != null)
            neck.rotation = Quaternion.AngleAxis(neckTurn, axis) * neck.rotation;
        if (head != null)
            head.rotation = Quaternion.AngleAxis(missing - neckTurn, axis) * head.rotation;
    }

    private static void ApplyHeadLock(Player player)
    {
        if (_headLock <= 0f)
            return;

        Transform? head = player.PlayerBones?.Head?.Original;
        if (head == null)
            return;

        float weight = _headLock * _headLock * (3f - 2f * _headLock);
        head.rotation = Quaternion.Slerp(head.rotation, CameraDirection.Unresolve(_smoothLook * AimTurn()), weight);
    }

    internal static void CalmWalkHead(Player player)
    {
        Transform? head = player.PlayerBones?.Head?.Original;
        if (head == null || player.MovementContext == null || _freeLookWeight >= 1f)
            return;

        // The turn about the vertical is read from the head's whole rotation, not from a flattened
        // view direction: flattening blows a small run tilt up into a large turn when looking far up or down.
        Quaternion local = Quaternion.Inverse(Quaternion.Euler(0f, player.MovementContext.Rotation.x, 0f)) * CameraDirection.Resolve(head.rotation);
        if (_freeLookWeight <= 0f)
        {
            if (!_hasYawCenter)
            {
                _lookCenter = local;
                _hasYawCenter = true;
            }
            else
                _lookCenter = Quaternion.Slerp(_lookCenter, local, 1f - Mathf.Exp(-Time.deltaTime / 0.5f)).normalized;
        }

        Quaternion delta = local * Quaternion.Inverse(_lookCenter);
        float yaw = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(delta.y, delta.w) * Mathf.Rad2Deg);
        float moving = Mathf.Clamp01(player.MovementContext.ActualLinearVelocity / 0.6f);
        float keep = Mathf.Lerp(1f, WalkHeadSway, moving);
        float fix = -yaw * (1f - keep) * (1f - _freeLookWeight);
        if (Mathf.Abs(fix) > 0.01f)
            head.rotation = Quaternion.AngleAxis(fix, Vector3.up) * head.rotation;
    }

    // The head model lifted about the camera's right axis, as the bones are posed for the frame: lifted only as the
    // cameras cull, with nothing in hand the face was drawn as the animation left it. The camera is placed from the
    // head as it was before (UnliftHead), which the lift turns about the axis it keeps; lifted again after.
    internal static void LiftHead(Transform head)
    {
        _lifted = null;
        // 2.0.6: another mod posing the head itself keeps it off (HeadLift.Hold)
        float pitch = HeadModelPitch * HeadLift.Kept;
        if (Mathf.Abs(pitch) < 0.01f)
            return;

        Vector3 axis = CameraDirection.Resolve(head.rotation) * Vector3.right;
        head.rotation = Quaternion.AngleAxis(-pitch, axis) * head.rotation;
        _liftedPitch = pitch;
        _lifted = head;
        _liftedFrame = Time.frameCount;
    }

    // The head as the animation left it, for the camera's placing.
    internal static void UnliftHead(Transform head)
    {
        if (_lifted != head || _liftedFrame != Time.frameCount)
            return;
        _lifted = null;
        Vector3 axis = CameraDirection.Resolve(head.rotation) * Vector3.right;
        head.rotation = Quaternion.AngleAxis(_liftedPitch, axis) * head.rotation;
    }

    private static float _liftedPitch;

    private static Transform? _lifted;
    private static int _liftedFrame = -1;

    internal static void ObserveHead(Player player, Vector3 cameraPosition, Quaternion cameraRotation)
    {
        _hasObserved = false;
        Transform? neck = player.PlayerBones?.Neck;
        if (neck == null)
            return;

        if (_turnFrame != Time.frameCount && !UpdateTurn(player, cameraRotation))
            return;

        _neckPosition = neck.position;
        _headPositionNow = Quaternion.Inverse(_smoothLook) * (cameraPosition - _neckPosition);
        _hasObserved = true;
    }

    private static PhysicalBase? _staminaOf;
    private static Physical? _stamina;

    private static void UpdateBreathState(Player player)
    {
        bool holding = false;
        bool tired = false;
        try
        {
            if (player.Physical != null)
            {
                holding = player.Physical.HoldingBreath;
                if (!Il2.Same(_staminaOf, player.Physical))
                {
                    _staminaOf = player.Physical;
                    _stamina = _staminaOf.TryCast<Physical>();
                }
                if (_stamina != null)
                    AimStamina.ApplyAimDrain(_stamina);
                tired = player.Physical.HandsStamina != null && player.Physical.HandsStamina.Exhausted;
            }
        }
        catch
        {
        }

        float step = Time.deltaTime / StateBlendSeconds;
        _holdWeight = Mathf.MoveTowards(_holdWeight, holding ? 1f : 0f, step);
        _tiredWeight = Mathf.MoveTowards(_tiredWeight, tired ? 1f : 0f, step);
        float hold = Smooth(_holdWeight);
        float tiredness = Smooth(_tiredWeight);
        float Mix(float normal, float held, float exhausted) => Mathf.Lerp(Mathf.Lerp(normal, held, hold), exhausted, tiredness);
        Now.HeadFollow = Mix(Normal.HeadFollow, Holding.HeadFollow, Exhausted.HeadFollow);
        Now.ArmMove = Mix(Normal.ArmMove, Holding.ArmMove, Exhausted.ArmMove);
        Now.ArmTurn = Mix(Normal.ArmTurn, Holding.ArmTurn, Exhausted.ArmTurn);
        // The first-person skeleton's gun sways against the arms as the game's first-person view has it (the
        // procedural breath and hand shake, which the game itself calms while the breath is held); the arms, moved
        // by the body, are held as set, as with the third-person skeleton.
        if (NewCameraSwitch.FirstPersonSkeleton)
        {
            Now.GunMove = Now.GunTurn = Now.Breath = 1f;
            return;
        }
        Now.GunMove = Mix(Normal.GunMove, Holding.GunMove, Exhausted.GunMove);
        Now.GunTurn = Mix(Normal.GunTurn, Holding.GunTurn, Exhausted.GunTurn);
        Now.Breath = Mix(Normal.Breath, Holding.Breath, Exhausted.Breath);
    }

    private static float Smooth(float t)
    {
        return t * t * (3f - 2f * t);
    }

    private static bool UpdateTurn(Player player, Quaternion rawCamera)
    {
        Vector2 mouse;
        try
        {
            if (player.MovementContext == null)
                return false;
            mouse = player.MovementContext.Rotation;
        }
        catch
        {
            return false;
        }

        Quaternion look = Quaternion.Euler(mouse.y, mouse.x, 0f);
        bool continuous = _turnFrame == Time.frameCount - 1;
        if (_posedFrame == Time.frameCount && _previousPosedFrame == Time.frameCount - 1)
            _bodyLook = Quaternion.Euler(_previousPosedMouse.y, _previousPosedMouse.x, 0f);
        else
            _bodyLook = continuous ? _smoothLook : look;
        _turnFrame = Time.frameCount;
        _smoothLook = look;

        if (!_hasCenter || FollowDelay <= 0f)
            _lagLook = _smoothLook;
        else
            _lagLook = Quaternion.Slerp(_lagLook, _smoothLook, 1f - Mathf.Exp(-Time.deltaTime / FollowDelay)).normalized;
        float behind = Quaternion.Angle(_smoothLook, _lagLook);
        if (behind > MaxDelayDegrees)
            _lagLook = Quaternion.Slerp(_smoothLook, _lagLook, MaxDelayDegrees / behind).normalized;

        UpdateBreathState(player);

        Quaternion rawTurn = Quaternion.Inverse(_bodyLook) * rawCamera;
        _headTurnRaw = rawTurn;
        if (!_hasCenter)
        {
            _headTurnSmooth = rawTurn;
            _hasCenter = true;
        }
        else
        {
            _headTurnSmooth = Quaternion.Slerp(_headTurnSmooth, rawTurn, 1f - Mathf.Exp(-Time.deltaTime / HeadSmoothSeconds)).normalized;
        }

        return true;
    }

    private static Quaternion Lean(Quaternion headTurn)
    {
        Vector4 twist = new Vector4(0f, 0f, headTurn.z, headTurn.w);
        float length = twist.magnitude;
        return length < 0.0001f ? Quaternion.identity : new Quaternion(0f, 0f, twist.z / length, twist.w / length);
    }

    private static Quaternion AimTurn()
    {
        Quaternion sway = _headTurnSmooth * Quaternion.Inverse(Lean(_headTurnSmooth));
        return Scale(sway, _mounted ? 0f : Now.HeadFollow) * Lean(_headTurnRaw);
    }

    internal static float FreeLookYaw = 70f;
    internal static float FreeLookDownExtra;
    private static Vector2 _lookLimitSaved;
    private static Vector2 _verticalLimitSaved;
    private static bool _lookLimitSwapped;

    internal static void LookPrefix(Player __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.Look] = true;
        _lookLimitSwapped = false;
        if (!NewCameraSwitch.Enabled || !__instance.IsYourPlayer)
            return;

        EFTHardSettings settings = EFTHardSettings.Instance;
        if (settings == null)
            return;

        _lookLimitSaved = settings.MOUSE_LOOK_HORIZONTAL_LIMIT;
        float scale = 1f;
        if (__instance.HandsController != null && __instance.HandsController.IsAiming)
            scale = settings.MOUSE_LOOK_LIMIT_IN_AIMING_COEF;
        if (scale < 0.01f)
            scale = 1f;
        float reach = FreeLookYaw / scale;
        settings.MOUSE_LOOK_HORIZONTAL_LIMIT = new Vector2(-reach, reach);
        _verticalLimitSaved = settings.MOUSE_LOOK_VERTICAL_LIMIT;
        settings.MOUSE_LOOK_VERTICAL_LIMIT = new Vector2(_verticalLimitSaved.x, _verticalLimitSaved.y + FreeLookDownExtra);
        _lookLimitSwapped = true;
    }

    internal static void LookPostfix()
    {
        if (!_lookLimitSwapped)
            return;

        _lookLimitSwapped = false;
        EFTHardSettings settings = EFTHardSettings.Instance;
        if (settings != null)
        {
            settings.MOUSE_LOOK_HORIZONTAL_LIMIT = _lookLimitSaved;
            settings.MOUSE_LOOK_VERTICAL_LIMIT = _verticalLimitSaved;
        }
    }

    internal static void RotateHeadPostfix(PlayerBones __instance, Vector3 offset)
    {
        if (NewCameraSwitch.Enabled)
            TurnLook(__instance);

        if (!NewCameraSwitch.Enabled || _turnFrame == Time.frameCount)
            return;

        Player? player = NewCameraSwitch.MainPlayer;
        Transform? head = __instance.Head?.Original;
        if (player == null || head == null || !Il2.Same(player.PlayerBones, __instance))
            return;

        _rotateHeadFrame = Time.frameCount;
        if (!UpdateTurn(player, CameraDirection.Resolve(head.rotation)))
            return;

        bool aiming = player.HandsController != null && player.HandsController.IsAiming;
        // The stock at the chest leaves the head free, as at the hip: the view goes with the head and the balance, and the gun is
        // placed on that view (AlignToCameraCore), so nothing changes as the stance is let go.
        float target = aiming && !ChestStance.Active && _smoothedHead.sqrMagnitude <= 0.01f ? 1f : 0f;
        _headLock = Mathf.MoveTowards(_headLock, target, Time.deltaTime / (target > _headLock ? HeadLockSeconds : LeaveSeconds));
    }

    internal static void RotateHeadPrefix(PlayerBones __instance, ref Vector3 offset)
    {
        GamePatches.Ran[(int)GamePatches.Id.RotateHead] = true;
        if (!NewCameraSwitch.Enabled)
            return;

        Player? player = NewCameraSwitch.MainPlayer;
        if (player == null || !Il2.Same(player.PlayerBones, __instance))
            return;

        if (_headSmoothFrame != Time.frameCount)
        {
            _headSmoothFrame = Time.frameCount;
            _smoothedHead = Vector3.Lerp(_smoothedHead, offset, 1f - Mathf.Exp(-Time.deltaTime / HeadSmoothSeconds));
            if (offset == Vector3.zero && _smoothedHead.sqrMagnitude < 0.0001f)
                _smoothedHead = Vector3.zero;
        }

        offset = _smoothedHead;
        if (PlantedAim(player))
            offset = Vector3.zero;
        _look = offset;
        offset = Vector3.zero;
        if (player.HeadRotation.sqrMagnitude <= 0.01f && _smoothedHead.sqrMagnitude <= 0.01f)
            return;
        if (!SprintPitchAngle(player, out float missing))
            return;

        // Free look is applied on top of this rotation. Pitch has to be underneath it,
        // otherwise starting a look drops the head back to the level sprint pose first.
        ApplySprintPitch(player, missing);
        _pitchUnderLook = true;
    }

    internal static float LookAxisForward;
    private static Vector3 _look;
    private static float _lookYawSign = 1f;

    // The game turns the free look about the neck and head bones' own axes, which lean forward
    // with the neck, and splits it so the head falls short of the full angle. The whole look is
    // turned at the neck instead: down about the body's right, then sideways about the set axis.
    private static void TurnLook(PlayerBones bones)
    {
        Player? player = NewCameraSwitch.MainPlayer;
        if (player == null || !Il2.Same(player.PlayerBones, bones))
            return;

        Vector3 look = _look;
        _look = Vector3.zero;
        ApplyLook(player, bones, look);
    }

    private static void ApplyLook(Player player, PlayerBones bones, Vector3 offset)
    {
        float yaw = offset.x;
        float down = -offset.z;
        if (Mathf.Abs(yaw) < 0.01f && Mathf.Abs(down) < 0.01f)
            return;

        Transform? pivot = bones.Neck != null ? bones.Neck : bones.Head?.Original;
        if (pivot == null || player.MovementContext == null)
            return;

        float up = Vector3.Dot(pivot.rotation * Vector3.right, Vector3.up);
        if (Mathf.Abs(up) > 0.3f)
            _lookYawSign = Mathf.Sign(up);
        pivot.rotation = LookTurn(player.MovementContext, yaw, down) * pivot.rotation;
    }

    private static Quaternion LookTurn(MovementContext movement, float yaw, float down)
    {
        Quaternion body = Quaternion.Euler(0f, movement.Rotation.x, 0f);
        Vector3 axis = body * (Quaternion.Euler(LookAxisForward, 0f, 0f) * Vector3.up);
        return Quaternion.AngleAxis(yaw * _lookYawSign, axis) * Quaternion.AngleAxis(down, body * Vector3.right);
    }

    // The mouse look the body bones (and so the head, the helmet on it and the gun) were posed with this frame.
    // It trails the newest mouse by one movement update; see _bodyLook.
    internal static Quaternion PosedLook(Player player)
    {
        return _turnFrame == Time.frameCount ? _bodyLook : player.HandsRotation;
    }

    // The free look as a world turn on top of the mouse look, the same turn ApplyLook puts on the neck.
    internal static Quaternion FreeLookTurn(Player player)
    {
        if (player.MovementContext == null || PlantedAim(player))
            return Quaternion.identity;
        float yaw = _smoothedHead.x;
        float down = -_smoothedHead.z;
        if (Mathf.Abs(yaw) < 0.01f && Mathf.Abs(down) < 0.01f)
            return Quaternion.identity;
        return LookTurn(player.MovementContext, yaw, down);
    }

    // This mod let go of the player: the head's state as at the start. (Called from AimArms.Release.)
    internal static void ReleaseHead()
    {
        _smoothedHead = Vector3.zero;
        _freeLookFrom = Vector3.zero;
        _freeLookWeight = 0f;
        _freeLookReturning = false;
        _pitchUnderLook = false;
        _headLock = 0f;
        _hasYawCenter = _hasPitchCenter = _hasCenter = false;
        BodySkins.Restore();
    }
}
