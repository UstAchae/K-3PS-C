using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace EFTNewCamera;

// The plugin on SPT 5.0.0 (BepInEx 6, IL2CPP). The settings here are those of the parts ported so far, under the same
// names, groups and saved values as in 2.x; the rest are in NewCameraPlugin.cs until their parts come over.
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "justachae.thirdpersoncamera";
    public const string PluginName = "Justachae's Third-Person Skeleton and Camera";
    public const string PluginVersion = "3.0.0";
    public const string Stage = "3.0.0-dev.1";   // (a BepInEx version has no room for it: said in the log)

    internal new static ManualLogSource? Log;
    private const string SkeletonThird = "第三人称骨架", SkeletonFirst = "第一人称骨架";

    public override void Load()
    {
        Log = base.Log;
        Bind();
        GamePatches.Install();
        AddComponent<Host>();
        Log.LogInfo($"K-3PS-C {Stage}: the third-person skeleton and camera only; the aim, the recoil, the lasers and the eyepieces are not in yet.");
    }

    // A setting's value given to the code now and at each change.
    private static void Follow<T>(ConfigEntry<T> entry, Action<T> set)
    {
        entry.SettingChanged += (_, _) => set(entry.Value);
        set(entry.Value);
    }

    private ConfigEntry<float> Number(string section, string key, float value, float least, float most, string description) =>
        SettingsLayout.Bind(Config, section, key, value, new ConfigDescription(description, new AcceptableValueRange<float>(least, most)));

    private void Bind()
    {
        // No section: the F12 window shows the master switch right under the plugin's name, without a heading.
        Follow(SettingsLayout.Bind(Config, "", "总开关", true, "关掉后整个 mod 不起作用，一切按游戏原样。"), v => NewCameraSwitch.Enabled = v);
        Follow(SettingsLayout.Bind(Config, "", "骨架", SkeletonThird,
            new ConfigDescription("第三人称骨架：用第三人称的身体动作（呼吸摆动、跑步转向时头部翻滚、换枪和翻背包的动作）。第一人称骨架：身体动作用游戏原版的第一人称（没有呼吸摆动和跑步转向时的头部翻滚，换枪、翻背包没有身体动作），晃得少，适合觉得第三人称骨架晕的玩家。除了身体动作，两种骨架的其他功能完全一样（镜头挂在头部、人物显示、瞄准等），只是第一人称骨架下瞄准时枪本身按原版第一人称的摆动晃（呼吸、手抖，屏息时由原版自己减弱），“瞄准摆动”那几组里的“摆动”只管手臂跟着身体动作的晃动，“呼吸”不起作用。局内可以随时切换。", new AcceptableValueList<string>(SkeletonThird, SkeletonFirst))), v => NewCameraSwitch.FirstPersonSkeleton = v == SkeletonFirst);

        Follow(Number("镜头朝向", "俯仰", -90f, -180f, 360f, "头骨坐标到镜头坐标的俯仰对齐，单位为度。"), v => CameraDirection.Pitch = v);
        Follow(Number("镜头朝向", "偏航", -20f, -180f, 360f, "头骨坐标到镜头坐标的偏航对齐，单位为度。"), v => CameraDirection.Yaw = v);
        Follow(Number("镜头朝向", "翻滚", 90f, -180f, 360f, "头骨坐标到镜头坐标的翻滚对齐，单位为度。"), v => CameraDirection.Roll = v);

        Follow(Number("镜头位置", "水平", 0f, -0.05f, 1f, "沿镜头右方向移动，单位为米。"), v => CameraPosition.Across = CameraPosition.Horizontal = v);
        Follow(Number("镜头位置", "垂直", 0.05f, -0.05f, 1f, "沿镜头上方向移动，单位为米。"), v => CameraPosition.Vertical = v);
        Follow(Number("镜头位置", "前后", 0.115f, -0.05f, 1f, "沿镜头前方向移动，单位为米。"), v => CameraPosition.Forward = v);
        Follow(Number("镜头位置", "近裁剪面（米）", 0.01f, 0.005f, 0.03f, "离镜头比这个距离还近的东西不画。游戏在地图里是 0.03 米（藏身处 0.01 米），镜头挂在头上、贴着头盔帽檐，帽檐靠近镜头的一截会被切掉，从切口透出后面的景物。调小可以把更近的东西也画出来。不会比游戏原来的距离更远。"), v => CameraNear.Near = v);

        Follow(SettingsLayout.Bind(Config, "人物", "显示头部", false, "画出自己的头。关掉时头只投阴影，画面里看不见。"), v => BodyVisibility.ShowHead = v);
        Follow(SettingsLayout.Bind(Config, "人物", "显示头部装备", true, "画出头盔和帽子。关掉后头部装备不画，但头盔上挂的夜视仪、热成像和它们的支架照常画出（用来对付全封闭头盔挡住视线）。"), v => BodyVisibility.ShowHeadwear = v);
        Follow(SettingsLayout.Bind(Config, "人物", "显示面部装备", false, "画出面罩和头套。关掉后整个面部装备都不画。"), v => BodyVisibility.ShowFaceCover = v);
        Follow(SettingsLayout.Bind(Config, "人物", "显示眼部装备", false, "画出眼镜和护目镜。关掉后整个眼部装备都不画。"), v => BodyVisibility.ShowEyewear = v);
        Follow(Number("人物", "头部仰俯", 17f, -45f, 45f, "只转头部模型，镜头保持原位。正值把脸往上抬，单位为度。"), v => AimArms.HeadModelPitch = v);
        Follow(Number("人物", "走路摇头", 0.2f, 0f, 1f, "走路和跑步时，把头的左右转动收到平均朝向上。镜头仍按原来的固定位置挂在头上，和头一起转。0 是不摇头，1 是游戏原样。站着不动和中键扭头不受影响。"), v => AimArms.WalkHeadSway = v);
        Follow(Number("人物", "中键扭头角度", 80f, 30f, 150f, "按住鼠标中键自由看时，头最多往左或往右转多少度。"), v => AimArms.FreeLookYaw = v);
        Follow(Number("人物", "中键低头额外角度", 20f, 0f, 60f, "按住鼠标中键自由看时，在原版能低头的角度上再多低多少度。0 是原版的范围。"), v => AimArms.FreeLookDownExtra = v);
        Follow(Number("人物", "中键扭头轴前后倾斜", 5f, -60f, 60f, "中键左右扭头时绕的那根轴，0 是竖直。正值让轴的上端往前倒，负值往后倒，单位为度。"), v => AimArms.LookAxisForward = v);

        Follow(SettingsLayout.Bind(Config, "前庭平衡", "总开关", true, "像内耳前庭带着眼球那样，镜头位置不动，只把镜头转回玩家想看的方向，抵消走路、跑步时头的晃动。注视点取视线上实际看到的东西的距离；切枪、换弹、打药、翻背包、搜刮、开门等动作时，动画让头转去看手或包的部分会保留。开枪时后坐力给镜头的转动不受影响。开镜（胸口抵肩除外）、架枪、固定武器、翻越、攀爬时不起作用；中键自由看保留。关闭后镜头完全按头部原样晃动。"), v => VestibularView.Enabled = v);
        Follow(Number("前庭平衡", "头部跟随强度", 0.7f, 0f, 1f, "头部模型跟着平衡后的视线转多少，和上面的强度互不影响。0：头照原来的动画晃，头上戴的夜视仪、热成像和头盔在眼前随脚步摆动。1：头完全跟着视线，它们在眼前不动。"), v => NewCameraSwitch.HeadShare = v);
        Follow(Number("前庭平衡", "强度", 0.7f, 0f, 1f, "左右和上下平衡多少。0 是不平衡（原样），1 是完全平衡。"), v => VestibularView.Strength = v);
        Follow(Number("前庭平衡", "扭转补偿", 0.25f, 0f, 1f, "头绕视线歪斜（翻滚）时，镜头反向扭回多少。人眼只能反向扭回头部歪斜的一小部分（约一到三成），所以默认 0.25。0 是完全不管翻滚，1 是歪斜全部扭回。探头的歪斜也按这个比例减小。最终效果再乘上强度。"), v => VestibularView.Torsion = v);
        SettingsLayout.Arrange(Config);
    }
}

// The per-frame part, on an object of BepInEx's own that lives as long as the game.
public sealed class Host : MonoBehaviour
{
    public Host(IntPtr pointer) : base(pointer) { }

    // Kept: the game holds only the native side of it.
    private static Camera.CameraCallback? _preCull;

    public void Start()
    {
        _preCull = (Camera.CameraCallback)new Action<Camera>(NewCameraSwitch.UnityPreCull);
        Camera.onPreCull = Il2CppSystem.Delegate.Combine(_preCull, Camera.onPreCull).Cast<Camera.CameraCallback>();
    }

    public void LateUpdate()
    {
        try
        {
            NewCameraSwitch.LateUpdate();
        }
        catch (Exception e)
        {
            Il2.Once($"The frame's update failed (said once): {e}");
        }
    }
}
