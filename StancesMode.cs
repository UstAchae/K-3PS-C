using System;
using System.Linq.Expressions;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace EFTNewCamera;

// Whose stances the gun has (F12 「瞄准」 → 端枪姿势): shwng's Auto Stances, or the game's own with this mod's stock at
// the chest. Auto Stances is found and reached by name only (a soft dependency, as SPTRecoilReworkLegacy is): this
// mod builds and runs without it.
//
// Auto Stances chosen, while this mod places the gun (HandsOffset.Active): its stance offset is not added to the
// game's hand springs (its HandsSpringPatch postfix skipped), it is given to HandsOffset instead, so it goes on the gun
// after the sight is laid on the eye; this mod's own stock-at-the-chest stance is not used (HandsOffset.TakeStances);
// the stance a light or laser brings (not High or Low Ready) is held as that stance holds the gun (HandsOffset.SetHeld).
// 原版 chosen: all of Auto Stances' patches taken out of the game and its director not run, what it changed on the
// player put back (its Shutdown): the game's stances. This mod switched off: Auto Stances as it is without this mod.
internal static class StancesMode
{
    internal const string Game = "原版";

    private static OtherModPatches? _patches;
    private static Func<Vector3>? _position, _rotation;
    private static Func<bool>? _devicesOn;
    private static Func<int>? _current;
    private static Action? _shutdown;
    private static int _highReady, _lowReady;
    private static bool _use, _in = true;

    internal static bool Installed => _patches != null;

    // At load, after Auto Stances (a soft dependency, so it loads first).
    internal static void Find()
    {
        if (!Chainloader.PluginInfos.TryGetValue(OtherMods.StancesGuid, out BepInEx.PluginInfo info) || info.Instance == null)
            return;
        Assembly mod = info.Instance.GetType().Assembly;
        try
        {
            Type director = Need(mod.GetType("AutoStances.StanceDirector"), "StanceDirector");
            Type devices = Need(mod.GetType("AutoStances.WeaponDevices"), "WeaponDevices");
            Type stance = Need(mod.GetType("AutoStances.Stance"), "Stance");
            Type springPatch = Need(mod.GetType("AutoStances.Patches.HandsSpringPatch"), "HandsSpringPatch");
            MethodInfo spring = Need(AccessTools.Method(springPatch, "Postfix"), "HandsSpringPatch.Postfix");
            MethodInfo tick = Need(AccessTools.Method(director, "Tick", new[] { typeof(float) }), "StanceDirector.Tick");
            _position = Getter<Vector3>(director, "PositionOffset");
            _rotation = Getter<Vector3>(director, "RotationOffset");
            _devicesOn = Getter<bool>(devices, "AnyOn");
            PropertyInfo current = Need(AccessTools.Property(director, "Current"), "StanceDirector.Current");
            _current = Expression.Lambda<Func<int>>(Expression.Convert(Expression.Property(null, current), typeof(int))).Compile();
            _shutdown = (Action)Delegate.CreateDelegate(typeof(Action), Need(AccessTools.Method(director, "Shutdown"), "StanceDirector.Shutdown"));
            _highReady = Convert.ToInt32(Enum.Parse(stance, "HighReady"));
            _lowReady = Convert.ToInt32(Enum.Parse(stance, "LowReady"));

            MethodInfo? exitReady = AccessTools.Method(director, "UpdateExitReadiness", new[] { typeof(bool), typeof(float) });
            MethodInfo? setExitReadiness = AccessTools.PropertySetter(director, "ExitReadiness");
            if (exitReady != null && setExitReadiness != null && exitReady.ReturnType == typeof(float))
                _setExitReadiness = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), setExitReadiness);
            else
                NewCameraPlugin.Log?.LogWarning("Auto Stances: its wait for the gun to leave the eye was not found; leaving the aim it still waits.");

            var harmony = new Harmony(NewCameraPlugin.PluginGuid + ".autostances");
            harmony.Patch(spring, prefix: new HarmonyMethod(typeof(StancesMode), nameof(SpringPrefix)));
            harmony.Patch(tick, prefix: new HarmonyMethod(typeof(StancesMode), nameof(TickPrefix)));
            if (_setExitReadiness != null)
                harmony.Patch(exitReady, prefix: new HarmonyMethod(typeof(StancesMode), nameof(ExitReadyPrefix)));
            _patches = new OtherModPatches(mod);
            NewCameraPlugin.Log?.LogInfo($"Auto Stances taken in (no wait for the gun to leave the eye: {_setExitReadiness != null}).");
        }
        catch (Exception e)
        {
            _patches = null;
            NewCameraPlugin.Log?.LogWarning($"Auto Stances: not taken in ({e.Message}); it works as it does without this mod.");
        }
    }

    private static T Need<T>(T? found, string name) where T : class
        => found ?? throw new MissingMemberException(name);

    private static Func<T> Getter<T>(Type type, string name)
    {
        MethodInfo get = Need(AccessTools.PropertyGetter(type, name), type.Name + "." + name);
        return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), get);
    }

    internal static void Set(bool useStances)
    {
        _use = useStances && Installed;
        Refresh();
    }

    // Also when the master switch changes: with the mod off, Auto Stances works as it would without it.
    internal static void Refresh()
    {
        if (!Installed)
            return;
        bool on = _use || !NewCameraSwitch.Enabled;
        if (on == _in)
            return;
        _in = on;
        if (on)
        {
            _patches!.PutBack();
            return;
        }
        _patches!.TakeOut();
        try
        {
            _shutdown!();
        }
        catch (Exception e)
        {
            NewCameraPlugin.Log?.LogWarning($"Auto Stances: what it changed was not all put back ({e.Message}).");
        }
    }

    // Auto Stances' own postfix on the hand springs: adds nothing while this mod puts its offset on the gun.
    private static bool SpringPrefix() => !(_use && HandsOffset.Active);

    // Leaving the aim, Auto Stances holds its swing into the stance until the gun has left the eye (its "Exit: Leave
    // Eye First"), as the game's own aim takes the gun off the eye. Here this mod takes it off the eye (its blend out of
    // the aim), so the wait only held the swing back till the gun was at the hip: the user's, 2026-12-05: "先回到腰射然后再
    // canted aiming". While this mod places the gun, the swing starts with the aim's end.
    private static Action<float>? _setExitReadiness;

    private static bool ExitReadyPrefix(ref float __result)
    {
        if (!_use || !HandsOffset.Active)
            return true;
        _setExitReadiness!(1f);
        __result = 1f;
        return false;
    }

    // Its director runs only while its patches are in.
    private static bool TickPrefix() => _in;

    // Every frame, after Auto Stances' director has run (its Update).
    internal static void LateUpdate()
    {
        if (!_use || !NewCameraSwitch.Enabled)
            return;
        HandsOffset.TakeStances();
        if (!HandsOffset.Active)
            return;
        HandsOffset.Set(_position!(), _rotation!());
        int now = _current!();
        HandsOffset.SetHeld(_devicesOn!() && now != _highReady && now != _lowReady);
    }
}
