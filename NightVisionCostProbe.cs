using System.Text;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// TEMPORARY (2026-12-06, the user: something drifts where the gun's laser would land, no laser switched on; too faint to
// record). While a night-vision goggle is down: every laser the game updates this frame (what our IR layer is given) and
// every IR light it lights, logged whenever that set changes ("NVG laser diag" lines). Taken out once read.
internal static partial class NightVisionEyepieces
{
    private static string _laserDiagLast = "";
    private static int _laserDiagLogged;
    private static readonly StringBuilder _laserDiagText = new StringBuilder(1024);

    // Each frame, from NewCameraPlugin.LateUpdate (this frame's lasers are those recorded by the last LateUpdates, so read
    // every 10th frame, a frame late, which is enough to see what is there).
    internal static void CostProbeTick()
    {
        if (_laserDiagLogged >= 200 || Time.frameCount % 10 != 0)
            return;
        Player? player = Singleton<GameWorld>.Instance?.MainPlayer;
        if (player == null || !player.IsYourPlayer || player.NightVisionObserver?.Component?.Togglable?.On != true)
            return;
        StringBuilder b = _laserDiagText;
        b.Clear();
        b.Append("IrWanted ").Append(IrWanted).Append(", lifted ").Append(LasersLifted).Append(", lasers recorded ").Append(_irMeshesFrame >= Time.frameCount - 1 ? _irLaserRecords.Count : 0);
        if (_irMeshesFrame >= Time.frameCount - 1)
        {
            foreach (var pair in _irLaserRecords)
            {
                LaserBeam beam = pair.Key;
                if (beam == null)
                {
                    b.Append(" | (destroyed)");
                    continue;
                }
                IrLaser r = pair.Value;
                Transform t = beam.transform;
                b.Append(" | ").Append(LaserDiagPath(t)).Append(" enabled ").Append(beam.isActiveAndEnabled)
                    .Append(" beamMat ").Append(beam.BeamMaterial != null ? beam.BeamMaterial.name : "null")
                    .Append(" pointMat ").Append(beam.PointMaterial != null ? beam.PointMaterial.name : "null")
                    .Append(" intensity ").Append(beam.IntensityFactor.ToString("F2"))
                    .Append(" seen ").Append(r.Seen).Append(" beam ").Append(r.Beam != null).Append(" point ").Append(r.Point != null)
                    .Append(" light ").Append(r.Light != null ? r.Light.Value.Intensity.ToString("F2") : "none")
                    .Append(" onPlayerGun ").Append(player.HandsController != null && t.IsChildOf(player.HandsController.WeaponRoot));
            }
        }
        if (_irLightsFrame >= Time.frameCount - 1)
            foreach (IrLight l in _irLights)
                b.Append(" | IR light ").Append(l.Light != null ? LaserDiagPath(l.Light.transform) : "null").Append(" intensity ").Append(l.Intensity.ToString("F2"));
        string now = b.ToString();
        if (now == _laserDiagLast)
            return;
        _laserDiagLast = now;
        _laserDiagLogged++;
        NewCameraPlugin.Log?.LogInfo($"NVG laser diag ({(player.HandsController != null && player.HandsController.IsAiming ? "aiming" : "not aiming")}, {(player is HideoutPlayer ? "hideout" : "raid")}): {now}");
    }

    private static string LaserDiagPath(Transform t)
    {
        string p = t.name;
        Transform? up = t.parent;
        for (int i = 0; i < 4 && up != null; i++, up = up.parent)
            p = up.name + "/" + p;
        return p;
    }
}
