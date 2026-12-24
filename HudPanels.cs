using System;
using System.Collections.Generic;
using EFT.UI;
using UnityEngine;

namespace EFTNewCamera;

// The in-raid HUD's panels hidden one by one (F12). A hidden panel is scaled to nothing: it goes on working unseen, and
// the game, which fades its panels through their transparency and moves none by its scale, does not bring it back.
// (From HudHiding.cs for the SPT 5.0.0 line. The battle screen's Show is a generic method there, which cannot be patched: the
// panels are set as the UI they are in is made, told by its being another one than before.)
internal static class HudPanels
{
    internal sealed class Panel
    {
        internal readonly string Key;
        internal readonly string Description;
        internal readonly Func<EftBattleUIScreen, Component?>? Find;   // (none: the version's label, in the menus too)
        internal bool Hidden;

        internal Panel(string key, string description, Func<EftBattleUIScreen, Component?>? find)
        {
            Key = key;
            Description = description;
            Find = find;
        }
    }

    private static readonly Panel Optic = new("隐藏瞄具提示", "切换瞄具倍率、模式时的提示，以及归零距离（比如 M2A1 的距离、AGS 的角度和高度）。", s => s._opticCratePanel);

    internal static readonly Panel[] Panels =
    {
        new("隐藏血条", "身体各部位的血量面板。", s => s._characterHealthPanel),
        new("隐藏体力和姿态", "左下角的体力条和姿态小人。", s => s._battleStancePanel),
        new("隐藏快捷栏", "快捷栏的物品格子，以及换弹时选弹匣的面板（按住 R 滚动滚轮）。", s => s._quickAccessPanel),
        new("隐藏交互选项", "开门、搜刮这类选项。看不见选项，操作仍然有效。", s => s._actionPanel),
        new("隐藏弹药和射击模式提示", "验弹、检查枪膛的显示，以及射击模式的提示。", s => s._ammoCountPanel),
        Optic,
        new("隐藏战术装置提示", "切换激光、手电时的提示。", s => s._tacticalInteractionPanel),
        new("隐藏手势面板", "手势和语音的选择面板。", s => s._gesturesPanel),
        new("隐藏时间", "局内时间面板。", s => s._locationTimePanel),
        // The corner label the game writes its version in (SPT writes its own there).
        new("隐藏版本号", "左下角的版本号（SPT 和游戏的版本）。它在主菜单里也显示，打开后那里也隐藏。", null),
    };

    // The panels hidden now, by the panel's own place in Panels: what was scaled, and what it was before.
    private static readonly Dictionary<Panel, (Transform At, Vector3 Scale)> Scaled = new();
    private static IntPtr _battle, _preloader;
    private static bool _changed;

    // A setting or the master switch changed: set at the next frame (the first ones are read before there is any UI).
    internal static void Changed() => _changed = true;

    // The range shares the ammo's panel on screen, but it is the sight's: it is stopped on its way from the player. (A
    // chamber check's name goes to that panel directly.)
    internal static bool RangePrefix()
    {
        GamePatches.Ran[(int)GamePatches.Id.RangePanel] = true;
        return !(Optic.Hidden && NewCameraSwitch.Enabled);
    }

    private static EftBattleUIScreen? Battle()
    {
        if (!MonoBehaviourSingleton<CommonUI>.Instantiated)
            return null;
        CommonUI ui = MonoBehaviourSingleton<CommonUI>.Instance;
        return ui != null ? ui.EftBattleUIScreen : null;
    }

    private static PreloaderUI? Preloader() => MonoBehaviourSingleton<PreloaderUI>.Instantiated ? MonoBehaviourSingleton<PreloaderUI>.Instance : null;

    // Once a frame: a change, or, while anything is to be hidden, the UI made anew.
    internal static void Update()
    {
        if (_changed)
        {
            _changed = false;
            Apply();
            return;
        }
        if (!NewCameraSwitch.Enabled || !Array.Exists(Panels, p => p.Hidden))
            return;
        IntPtr battle = Battle()?.Pointer ?? IntPtr.Zero, preloader = Preloader()?.Pointer ?? IntPtr.Zero;
        if (battle != _battle || preloader != _preloader)
            Apply();
    }

    private static void Apply()
    {
        try
        {
            EftBattleUIScreen? battle = Battle();
            PreloaderUI? preloader = Preloader();
            _battle = battle?.Pointer ?? IntPtr.Zero;
            _preloader = preloader?.Pointer ?? IntPtr.Zero;
            int hidden = 0;
            foreach (Panel panel in Panels)
            {
                Component? shown = panel.Find == null ? preloader != null ? preloader._alphaVersionLabel : null : battle != null ? panel.Find(battle) : null;
                Transform? at = shown != null ? shown.transform : null;
                bool hide = panel.Hidden && NewCameraSwitch.Enabled && at != null;
                if (Scaled.TryGetValue(panel, out (Transform At, Vector3 Scale) was) && (!hide || !Il2.Same(was.At, at)))
                {
                    if (was.At != null)
                        was.At.localScale = was.Scale;
                    Scaled.Remove(panel);
                }
                if (!hide)
                    continue;
                hidden++;
                if (!Scaled.ContainsKey(panel))
                    Scaled[panel] = (at!, at!.localScale);
                at!.localScale = Vector3.zero;
            }
            if (hidden > 0 && battle != null)
                Il2.Once($"HUD: {hidden} panel(s) hidden.");
        }
        catch (Exception e)
        {
            Il2.Once($"The HUD's panels not hidden (said once): {e}");
        }
    }
}
