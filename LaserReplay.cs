using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// Lasers on the player or the weapon draw where the game posed them, before this mod carries the gun. Their
// LateUpdate is held back and run again for each camera as it culls, with the emitter carried along with the gun,
// and drawn for that camera only.
internal static class LaserReplay
{
    private static MethodInfo? _laserLateUpdate;
    private static Camera? _drawCamera;
    private static int _laserFrame = -1;
    private static bool _replayingLaser;
    private static readonly List<MonoBehaviour> DeferredLasers = new();

    // The lasers' LateUpdate, the method patched; null when the game has no LaserBeam.
    internal static MethodInfo? FindLateUpdate()
    {
        System.Type? laserType = AccessTools.TypeByName("LaserBeam");
        _laserLateUpdate = laserType == null ? null : AccessTools.Method(laserType, "LateUpdate");
        return _laserLateUpdate;
    }

    internal static void Replay(Camera camera)
    {
        if (_laserLateUpdate == null || DeferredLasers.Count == 0)
            return;

        _drawCamera = camera;
        _replayingLaser = true;
        bool opticBare = OpticPicture.IsCamera(camera) && !NightVisionEyepieces.SightSeenWithNightVision;
        // A goggle before one eye, the bare eye aiming (TwoEyes.cs): for the main camera the lasers on the gun go from the
        // gun as the goggle's eye sees it (their emitters moved by the opposite of that eye's offset).
        Vector3 goggleShift = Vector3.zero;
        bool toGoggle = camera.CompareTag("MainCamera") && TwoEyes.GoggleLaserShift(camera, out goggleShift);
        try
        {
            foreach (MonoBehaviour laser in DeferredLasers)
            {
                if (laser == null || !laser.isActiveAndEnabled)
                    continue;
                // An IR laser not drawn into a sight's picture that is not seen with night vision (the bare eye at it): BRNVG
                // gives IR beams their light whatever the goggle is, and there it showed red to the bare eye.
                if (opticBare && laser is LaserBeam beam && beam.BeamMaterial != null && beam.BeamMaterial.name == "LaserBeamIk")
                    continue;

                Transform emitter = laser.transform;
                bool alreadyMoved = EmitterAlreadyMoved(emitter);
                Vector3 saved = emitter.position;
                Quaternion savedRotation = emitter.rotation;
                if (AimArms.GunCarried && !alreadyMoved)
                    AimArms.CarryWithGun(emitter);
                bool shifted = toGoggle && OnTheGun(emitter);
                if (shifted)
                    emitter.position -= goggleShift;
                _laserLateUpdate.Invoke(laser, null);
                if (DiagFrame && laser is LaserBeam db)
                {
                    Light? dl = db.GetComponentInChildren<Light>(true);
                    NewCameraPlugin.Log?.LogInfo($"LASER DIAG f{Time.frameCount} replay for {camera.name}: {db.name} emitter {V(db.transform.position)} hit {HitOf(db.transform, db)} light {(dl == null ? "none" : V(dl.transform.position))} shifted {shifted} carried {AimArms.GunCarried && !alreadyMoved}");
                }
                if (AimArms.GunCarried && !alreadyMoved || shifted)
                    emitter.SetPositionAndRotation(saved, savedRotation);
            }
        }
        finally
        {
            _replayingLaser = false;
            _drawCamera = null;
        }
    }

    // The camera a laser is being drawn for now (null: drawn by the game for all of them).
    internal static Camera? DrawCamera => _drawCamera;

    public static Camera? GetDrawCamera()
    {
        // Under an upscaler the FPS camera's lasers are drawn apart and put in after the upscale (NightVisionIr.cs).
        return NightVisionEyepieces.LaserDrawCamera(_drawCamera);
    }

    internal static IEnumerable<CodeInstruction> DrawForReplayCamera(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> list = new List<CodeInstruction>(instructions);
        MethodInfo? getCamera = typeof(LaserReplay).GetMethod(nameof(GetDrawCamera), BindingFlags.Public | BindingFlags.Static);
        if (getCamera == null)
            return list;

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].opcode != OpCodes.Call || list[i].operand is not MethodInfo called || called.Name != nameof(Graphics.DrawMesh))
                continue;

            for (int previous = i - 1; previous >= 0 && previous >= i - 8; previous--)
            {
                if (list[previous].opcode != OpCodes.Ldnull)
                    continue;

                list[previous] = new CodeInstruction(OpCodes.Call, getCamera);
                break;
            }
        }

        return list;
    }

    // On the gun in the hands (not the helmet's or the body's lights).
    internal static bool OnTheGun(Transform emitter)
    {
        Player? player = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
        Transform? weapon = player?.PlayerBones?.Weapon_Root_Anim;
        return weapon != null && emitter.IsChildOf(weapon) || TwoEyes.IsOnGun(emitter);
    }

    private static bool EmitterAlreadyMoved(Transform emitter)
    {
        foreach (Transform arm in BodySkins.Upperarms)
        {
            if (arm != null && emitter.IsChildOf(arm))
                return true;
        }

        Player? player = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
        Transform? weapon = player?.PlayerBones?.Weapon_Root_Anim;
        return weapon != null && emitter.IsChildOf(weapon);
    }

    // Another mod may draw a laser in its own prefix to LaserBeam.LateUpdate, for all cameras, and skip the game's body
    // (EngineFixes 0.21: "laser spam"). HarmonyX runs every prefix whatever the earlier ones return, so for the lasers
    // this mod draws, the beam and point meshes are taken away before the other prefixes and given back after them: one
    // that checks for them draws nothing, and the game's body (camera set by DrawForReplayCamera) draws the beam once.
    private static readonly AccessTools.FieldRef<LaserBeam, Mesh?> BeamMesh = AccessTools.FieldRefAccess<LaserBeam, Mesh?>("_beamMesh");
    private static readonly AccessTools.FieldRef<LaserBeam, Mesh?> PointMesh = AccessTools.FieldRefAccess<LaserBeam, Mesh?>("_pointMesh");
    private static LaserBeam? _heldLaser;
    private static Mesh? _heldBeam;
    private static Mesh? _heldPoint;
    private static bool _heldLogged;

    // DIAG 1.9.17 (temporary): where the player's lasers point and light, every 90 frames.
    internal static bool DiagFrame => Time.frameCount % 90 == 0;
    private static string V(Vector3 v) => $"({v.x:F2},{v.y:F2},{v.z:F2})";
    private static string HitOf(Transform t, LaserBeam b)
    {
        Vector3 f = t.forward;
        return Physics.Raycast(t.position + f * b.RayStart, f, out RaycastHit hit, b.MaxDistance, b.Mask) ? V(hit.point) : "none";
    }
    internal static void DiagLights(string where)
    {
        if (!DiagFrame)
            return;
        foreach (MonoBehaviour laser in DeferredLasers)
        {
            if (laser is not LaserBeam b || b == null)
                continue;
            Light? l = b.GetComponentInChildren<Light>(true);
            NewCameraPlugin.Log?.LogInfo($"LASER DIAG f{Time.frameCount} {where}: {b.name} mat {b.BeamMaterial?.name} emitter {V(b.transform.position)} hit {HitOf(b.transform, b)} light {(l == null ? "none" : V(l.transform.position) + " i " + l.intensity.ToString("F2") + " on " + l.isActiveAndEnabled)}");
        }
    }

    private static void HoldMeshes(MonoBehaviour laser)
    {
        if (laser is not LaserBeam beam)
            return;

        _heldLaser = beam;
        _heldBeam = BeamMesh(beam);
        _heldPoint = PointMesh(beam);
        BeamMesh(beam) = null;
        PointMesh(beam) = null;
    }

    private static void GiveMeshesBack()
    {
        if (_heldLaser == null)
        {
            _heldLaser = null;
            return;
        }

        if (BeamMesh(_heldLaser) == null)
            BeamMesh(_heldLaser) = _heldBeam;
        if (PointMesh(_heldLaser) == null)
            PointMesh(_heldLaser) = _heldPoint;
        _heldLaser = null;
        _heldBeam = null;
        _heldPoint = null;
    }

    // Last of the prefixes: the meshes back before the game's body runs (or is skipped).
    internal static void LaserMeshesBackPrefix(MonoBehaviour __instance)
    {
        if (_heldLaser != null && !_heldLogged)
        {
            _heldLogged = true;
            NewCameraPlugin.Log?.LogInfo("Lasers: the player's lasers kept from other mods' LateUpdate prefixes (drawn once, by this mod)");
        }
        GiveMeshesBack();
    }

    internal static bool LaserLateUpdatePrefix(MonoBehaviour __instance)
    {
        // Left held only if a prefix between threw.
        GiveMeshesBack();
        if (__instance == null || !NewCameraSwitch.Enabled)
            return true;
        if (_replayingLaser)
        {
            HoldMeshes(__instance);
            return true;
        }

        if (_laserFrame != Time.frameCount)
        {
            DeferredLasers.Clear();
            _laserFrame = Time.frameCount;
        }

        Player? player = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
        if (player == null || !player.IsYourPlayer)
            return true;
        // The free camera places nothing; the game's own drawing stands.
        if (player.PointOfView == EPointOfView.FreeCamera)
            return true;
        // From the hip too, the gun at rest included: left to the game's own LateUpdate there, the beam came away from the
        // emitter whenever the mouse stopped (and jumped between the two as it moved), though the emitter stood where it was.

        Transform playerRoot = ((Component)player).transform;
        Transform? weapon = player.PlayerBones?.Weapon_Root_Anim;
        bool onPlayer = __instance.transform.IsChildOf(playerRoot);
        bool onWeapon = weapon != null && __instance.transform.IsChildOf(weapon);
        if (!onPlayer && !onWeapon)
            return true;

        DeferredLasers.Add(__instance);
        if (DiagFrame && __instance is LaserBeam gb)
            NewCameraPlugin.Log?.LogInfo($"LASER DIAG f{Time.frameCount} game's own call held: {gb.name} emitter {V(gb.transform.position)} hit {HitOf(gb.transform, gb)}");
        HoldMeshes(__instance);
        return false;
    }
}
