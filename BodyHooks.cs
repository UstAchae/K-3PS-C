using System;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// 2.0.6: public hooks for another mod that poses the body itself (a bow).
//
// HeadLift.Hold(weight), every frame it is wanted: this mod's head-model pitch (F12 人物/头部仰俯, which lifts the face
// for the game's own animations) is left off the head by that weight, for an animation that already poses the head
// as it should be (not set for two frames: off).
//
// CameraPose.Placed: raised once a frame for the local player after this mod has placed the camera and posed the head
// (Camera.onPreCull, the last moment before the body is drawn), so a mod can set its own bones last.
public static class HeadLift
{
    private static int _frame = -10;
    private static float _weight;

    public static void Hold(float weight)
    {
        _weight = Mathf.Clamp01(weight); _frame = Time.frameCount;
    }

    internal static float Kept => Time.frameCount - _frame > 1 ? 1f : 1f - _weight;
}

public static class CameraPose
{
    public static event Action<Player>? Placed;

    internal static void RaisePlaced(Player player)
    {
        Action<Player>? placed = Placed;
        if (placed == null) return;
        try { placed(player); }
        catch (Exception e) { NewCameraPlugin.Log?.LogWarning($"CameraPose.Placed: {e.GetType().Name}: {e.Message}"); }
    }
}
