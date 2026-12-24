using System;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using UnityEngine;

namespace EFTNewCamera;

// The third-person skeleton with the camera on its head: put on the player, kept, and let go of; the camera placed just
// before the frame is culled. (Split from NewCameraPlugin.cs for the SPT 5.0.0 line; the aim, the eyepieces and the rest
// join it as they are ported, in the places they have there.)
internal static class NewCameraSwitch
{
    internal static bool Enabled;
    internal static bool FirstPersonSkeleton;
    private static bool _applied;
    internal static bool Applied => _applied;
    private static int _poseFrame = -1;
    private static Vector3 _posePosition;
    private static Quaternion _poseRotation;

    // The player and the camera, read from the game once a frame.
    private static int _readFrame = -1;
    private static Player? _mainPlayer;
    private static Camera? _gameCamera;

    internal static Player? MainPlayer
    {
        get
        {
            Read();
            return _mainPlayer != null ? _mainPlayer : null;
        }
    }

    // The first-person camera. (Exist first: asking for the instance makes one.)
    internal static Camera? GameCamera
    {
        get
        {
            Read();
            return _gameCamera != null ? _gameCamera : null;
        }
    }

    private static void Read()
    {
        int frame = Time.frameCount;
        if (_readFrame == frame)
            return;
        _readFrame = frame;
        GameWorld? world = Singleton<GameWorld>.Instance;
        _mainPlayer = world != null ? world.MainPlayer : null;
        _gameCamera = CameraManager.Exist ? CameraManager.Instance?.Camera : null;
    }

    // The camera is where this mod put it this frame, at the player's eyes, and has not been moved off since (a free
    // camera places itself after this mod does).
    internal static bool AtEyes(Camera camera) => _poseFrame == Time.frameCount && (camera.transform.position - _posePosition).sqrMagnitude < 1e-6f;

    // Placed by this mod this frame and carried off by something else since: a free camera.
    internal static bool CarriedOff(Camera camera) => _poseFrame == Time.frameCount && (camera.transform.position - _posePosition).sqrMagnitude > 1e-4f;

    // Where the camera was for the frame just drawn.
    internal static bool LastPose(out Vector3 position, out Quaternion rotation)
    {
        position = _posePosition;
        rotation = _poseRotation;
        return _applied && _poseFrame == Time.frameCount - 1;
    }

    // Where this mod has the camera for this player (last placed: this frame, or the one before if not yet this one).
    internal static bool CameraOf(Player player, out Vector3 position, out Quaternion rotation)
    {
        position = _posePosition;
        rotation = _poseRotation;
        return _applied && _poseFrame >= Time.frameCount - 1 && Il2.Same(player, _appliedTo);
    }

    // The view balanced (VestibularView.cs), and the head with it: turned by just as much as the view was, about its own
    // joint, the eyes with it (as the neck's own reflex does). HeadShare of that turn (F12): 0 the head as animated, 1
    // wholly with the view. The bones are posed anew each frame, so nothing is put back.
    internal static float HeadShare = 0.7f;
    private static Quaternion _headTurn = Quaternion.identity;

    private static void Balance(Player player, Vector3 headPosition)
    {
        Quaternion before = _poseRotation;
        _poseRotation = VestibularView.Stabilize(player, _posePosition, _poseRotation);
        _lastBalance = Quaternion.Angle(before, _poseRotation);
        if (_lastBalance > 0.01f)
            _balanced++;
        if (HeadShare <= 0f)
            return;
        Quaternion turn = Quaternion.Slerp(Quaternion.identity, _poseRotation * Quaternion.Inverse(before), HeadShare);
        _headTurn = turn;
        PoseFromHead = turn * PoseFromHead;
        _posePosition = headPosition + PoseFromHead;
    }

    internal static Transform? PoseHead;
    internal static Vector3 PoseFromHead;

    internal static void LateUpdate()
    {
        Hitches.Frame(MainPlayer != null && MainPlayer.IsYourPlayer, _applied);
        using Hitches.Timed timed = Hitches.Time(Hitches.Part.Late);
        Player? player = MainPlayer;
        bool mine = player != null && player.IsYourPlayer;
        EPointOfView view = mine ? player!.PointOfView : EPointOfView.FreeCamera;
        // The hideout overview (before walking in) and the gym use the game's free camera.
        bool wanted = Enabled && mine && view != EPointOfView.FreeCamera;
        // Let go of whenever this mod stops applying: switched off, the free camera, or the player gone or another
        // one (a raid over), whether or not there is a player to hand things back to.
        if (_applied)
        {
            bool same = Il2.Same(player, _appliedTo);
            if (!wanted || !same)
            {
                ReleaseAll(same ? player : null);
                _applied = false;
                _appliedTo = null;
            }
        }
        // The hideout seen from above: with the bare eye. What walking in needs is made ready meanwhile.
        HideoutPlayer? hideout = Enabled && view == EPointOfView.FreeCamera ? player?.TryCast<HideoutPlayer>() : null;
        NightVisionEyepieces.KeepOverview(Enabled && view == EPointOfView.FreeCamera && (player == null || hideout != null), wanted);
        if (hideout != null)
        {
            HideoutGear.Update(hideout);
            HideoutNight.Update(hideout);
        }
        if (!wanted)
            return;

        if (view != EPointOfView.ThirdPerson)
            player!.PointOfView = EPointOfView.ThirdPerson;
        if (!_applied)
        {
            AimFieldOfView.Reset();
            VestibularView.Reset();
            _appliedAt = Time.time;
            HideoutNight.LookNow();
            Plugin.Log?.LogInfo($"Third-person skeleton on: player {player!.GetIl2CppType().Name}, view was {view}, now {player.PointOfView}; camera {(GameCamera is Camera c ? c.name : "none")}.");
        }
        ChooseSkeleton(player!);
        CameraNear.Apply();
        ChestStance.Update(player!);
        OpticPicture.Update(player!);
        // The goggles first: whether they are before one eye this frame decides where the camera goes and what is drawn, and
        // the two must agree. (Up to 3.0.0-dev.17 they came last: as the goggles were flipped while aiming, for one frame at
        // each end they were drawn for one state with the camera still where the other had it.)
        try
        {
            NightVisionEyepieces.Update(player!);
        }
        catch (Exception e)
        {
            Il2.Once($"The eyepieces' update failed (said once): {e}");
        }
        CameraPosition.UpdateAimEye(player!);
        TwoEyes.Update();
        AimArms.Apply(player!);
        BodySkins.EnsureBody(player!);
        HideoutCinemachine.Update(player!);
        HideoutGear.Update(player!);
        BodyVisibility.Apply(player!);
        HideoutNight.Update(player!);
        _applied = true;
        _appliedTo = player;
        if (!_reported && Time.time - _appliedAt > ReportSeconds)
        {
            _reported = true;
            GamePatches.Report();
            Plugin.Log?.LogInfo($"Camera placed on {_placedFrames} frames: {_placedByStack} by RenderStack.OnCameraPreCull, {_placedByUnity} by Camera.onPreCull; moved off its place before drawing on {_movedOff}; "
                + $"balanced on {_balanced} (last turn {_lastBalance:0.0} deg); eye {_fromHead:0.000} m from the head bone; view against the mouse look: {_lookOff:0.0} deg now, {_lookOffMost:0.0} at most.");
        }
    }

    private const float ReportSeconds = 30f;
    private static float _appliedAt;
    private static bool _reported;

    // The body's animation, all else as the third-person view has it: the first-person skeleton is the game's
    // first-person animator (no breathing sway, no roll of the head turning at a run, no body moves for changing the
    // weapon or opening the backpack). The game sets it as it sets the point of view: the first-person one is set
    // every frame, the third-person one again once chosen back.
    private static void ChooseSkeleton(Player player)
    {
        bool first = FirstPersonSkeleton;
        if (!first && !_firstSkeleton && Il2.Same(_skeletonOf, player))
            return;
        player.MovementContext?.PlayerAnimatorPointOfView(first ? EPointOfView.FirstPerson : EPointOfView.ThirdPerson);
        _firstSkeleton = first;
        _skeletonOf = player;
    }

    private static bool _firstSkeleton;
    private static Player? _skeletonOf;
    private static Player? _appliedTo;

    // Everything this mod changed handed back, as the game had it; player: the one it was applied to, when still there.
    private static void ReleaseAll(Player? player)
    {
        NightVisionEyepieces.Release();
        CameraPosition.ResetAimEye();
        HeadwearTilt.Release();
        CameraNear.Release();
        OpticPicture.Release();
        AimArms.Release(player);
        BodyVisibility.Restore();
        // (Walking out to the overview it stays on the worn gear: dressed anew each time, the goggles' model came a while after.)
        if (!Enabled || player?.TryCast<HideoutPlayer>() == null)
            HideoutGear.Release(player);
        HideoutCinemachine.Release();
        ChestStance.Release();
        KnifeSwing.Reset();
        MagazineCount.StopFollowing();
        FirstPersonView.Forget();
        _skeletonOf = null;
        PoseHead = null;
        if (player == null || Enabled)
            return;
        // Switched off: the game's own view back at once, not at the next aim or pose change.
        if (player.PointOfView != EPointOfView.FirstPerson)
            player.PointOfView = EPointOfView.FirstPerson;
        AimArms.GiveBackAim(player);
    }

    private static int _mainPlacedFrame = -1;
    private static int _placedFrames, _placedByStack, _placedByUnity, _movedOff, _balanced;
    private static float _lastBalance, _fromHead, _lookOff, _lookOffMost;   // (said in the log once, LateUpdate)

    // Before RenderStack.OnCameraPreCull, which culls and takes the camera's constants: the camera's place for the frame.
    internal static void RenderStackPreCull(Camera __0)
    {
        GamePatches.Ran[(int)GamePatches.Id.PreCull] = true;
        PreCull(__0, true);
    }

    // Unity's own callback, subscribed at the start: ahead of RenderStack's own (measured), and there if that one's patch
    // is not. Whichever comes first places the camera; the other finds it placed.
    internal static void UnityPreCull(Camera camera) => PreCull(camera, false);

    internal static void PostRender(Camera camera)
    {
        Hitches.Rendered();
        if (camera != null)
            NightVisionEyepieces.WidenAgain(camera);
        if (_poseFrame == Time.frameCount && Il2.Same(camera, GameCamera))
        {
            AimReport.Drawn();
            GunBounds.HeadDrawn(camera);
        }
        if (camera != null)
        {
            NightVisionEyepieces.OnCameraPostRender(camera, Il2.Same(camera, GameCamera));
            Fisheye.PostRender(camera);
        }
    }

    private static void PreCull(Camera camera, bool stack)
    {
        Hitches.Culling();
        using Hitches.Timed timed = Hitches.Time(Hitches.Part.PreCull);
        Fisheye.Reassert();
        try
        {
            OnCameraPreCull(camera, stack);
        }
        catch (Exception e)
        {
            Il2.Once($"Placing the camera failed (said once): {e}");
        }
        try
        {
            // The lasers held back for the gun to be placed: run now, whether or not it was.
            // Before a magnified sight's camera too, which comes first and draws them in its picture: up to 3.0.0-dev.36 it had
            // them where they were the frame before, and they shook in it as one moved.
            if (camera != null && (Il2.Same(camera, GameCamera) || OpticPicture.IsCamera(camera)))
            {
                int before = LaserReplay.Runs;
                LaserReplay.Run();
                if (LaserReplay.Runs > before && !Il2.Same(camera, GameCamera))
                    Il2.Once("Lasers: placed before the magnified sight's camera, which draws first.");
            }
        }
        catch (Exception e)
        {
            Il2.Once($"The lasers failed (said once): {e}");
        }
        try
        {
            // The goggles, once the camera is placed: where they are from it.
            if (_applied && camera != null)
            {
                bool main = Il2.Same(camera, GameCamera);
                if (main || OpticPicture.IsCamera(camera))
                    NightVisionEyepieces.OnCameraPreCull(camera, main);
            }
        }
        catch (Exception e)
        {
            Il2.Once($"Placing the eyepieces failed (said once): {e}");
        }
    }

    private static void OnCameraPreCull(Camera camera, bool stack)
    {
        if (!Enabled || camera == null)
            return;
        bool main = Il2.Same(camera, GameCamera);
        // A magnified sight's camera, culled before the main one: the gun it sits on is placed for the frame first.
        if (!main && (GameCamera == null || !OpticPicture.IsCamera(camera)))
            return;

        Player? player = MainPlayer;
        if (player == null || main && HideoutWorkout.Place(player, camera))
            return;
        if (!main)
        {
            if (_mainPlacedFrame == Time.frameCount)
                return;
            camera = GameCamera!;
        }
        int frame = Time.frameCount;
        if (_mainPlacedFrame == frame)
        {
            if (_poseFrame == frame)
            {
                if (CarriedOff(camera))
                    _movedOff++;
                camera.transform.SetPositionAndRotation(_posePosition, _poseRotation);
            }
            return;
        }
        if (!_applied || !player.IsYourPlayer || player.PointOfView == EPointOfView.FreeCamera)
            return;
        Transform? head = player.PlayerBones?.Head?.Original;
        if (head == null)
            return;
        _mainPlacedFrame = frame;

        GunBounds.Before();
        AimArms.UnliftHead(head);
        AimArms.FollowMountedGun(player);
        Quaternion headRotation = head.rotation;
        Vector3 headPosition = head.position;
        _poseRotation = CameraDirection.Resolve(headRotation);
        _posePosition = CameraPosition.Resolve(headPosition, _poseRotation);
        PoseFromHead = CameraPosition.Offset(_poseRotation);
        // 2.0.1: another mod turning the eyes (EyeTurn): the eye's place from the head as before, the view turned
        _poseRotation = EyeTurn.Apply(_poseRotation);
        AimArms.ObserveHead(player, _posePosition, _poseRotation);
        // The stock at the chest: the view balanced first, and the gun placed on the view as it is seen. So too another
        // mod's stance held as an aim (HandsOffset.SetHeld).
        bool balancedFirst = ChestStance.Active || AimArms.HeldStance(player) || AimArms.StanceBlending;
        AimArms.HeadView(_posePosition, _poseRotation);
        _headTurn = Quaternion.identity;
        if (balancedFirst)
            Balance(player, headPosition);
        AimArms.AlignToCamera(player, _posePosition, _poseRotation, balancedFirst);
        if (AimArms.TrackMountedSight(player))
        {
            headRotation = head.rotation;
            headPosition = head.position;
            _poseRotation = CameraDirection.Resolve(headRotation);
            _posePosition = CameraPosition.Resolve(headPosition, _poseRotation);
            PoseFromHead = CameraPosition.Offset(_poseRotation);
            _headTurn = Quaternion.identity;
        }
        if (!balancedFirst)
            Balance(player, headPosition);
        AimArms.NoteViews(player, _posePosition, _poseRotation);
        // The recoil on the view, in the order the game's first-person camera takes it: its turn after the gun's flip
        // (aimed), then the camera recoil.
        _poseRotation = AimArms.FollowGun(player, _poseRotation);
        _poseRotation = AimArms.CameraRecoil(player, _poseRotation);
        // The knife from the view as it is drawn.
        try
        {
            KnifeSwing.Apply(player, _posePosition, _poseRotation);
        }
        catch (Exception e)
        {
            Il2.Once($"The knife's swing failed (said once): {e}");
        }
        PoseHead = head;
        head.rotation = _headTurn * headRotation;
        AimArms.LiftHead(head);
        _poseFrame = frame;
        CameraPose.RaisePlaced(player);
        camera.transform.SetPositionAndRotation(_posePosition, _poseRotation);
        EarlyPlace.Drawn(_posePosition, _poseRotation);
        try
        {
            MagazineCount.Place(camera);
        }
        catch (Exception e)
        {
            Il2.Once($"The magazine's count failed (said once): {e}");
        }
        // (The bare eye aiming beside a goggle: the sight's picture as that eye sees it.)
        OpticPicture.Placed(_posePosition + TwoEyes.BareShift(_poseRotation));

        _fromHead = Vector3.Distance(_posePosition, headPosition);
        _lookOff = Vector3.Angle(_poseRotation * Vector3.forward, player.HandsRotation * Vector3.forward);
        if (!_reported && Time.time - _appliedAt > 5f)
            _lookOffMost = Mathf.Max(_lookOffMost, _lookOff);
        _placedFrames++;
        if (stack)
            _placedByStack++;
        else
            _placedByUnity++;
    }
}
