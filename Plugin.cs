using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using UnityEngine;

namespace EFTNewCamera;

// The plugin on SPT 5.0.0 (BepInEx 6, IL2CPP). The settings here are those of the parts ported so far, under the same
// names, groups and saved values as in 2.x; the rest are in NewCameraPlugin.cs until their parts come over.
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BasePlugin
{
    public const string PluginGuid = "justachae.thirdpersoncamera";
    public const string PluginName = "Justachae's Third-Person Skeleton and Camera";
    public const string PluginVersion = "3.0.1";
    public const string Stage = "3.0.1-dev.14";   // (a BepInEx version has no room for it: said in the log)

    internal new static ManualLogSource? Log;
    internal static Plugin? Instance;
    private const string SkeletonThird = "第三人称骨架", SkeletonFirst = "第一人称骨架";

    public override void Load()
    {
        Log = base.Log;
        Instance = this;
        Bind();
        GamePatches.Install();
        AddComponent<Host>();
        Log.LogInfo($"K-3PS-C {Stage}: the third-person skeleton, the camera, the aim, the recoil, the lasers, the sights (pictures, marks, elevation) and the night-vision eyepieces, a monocular with both eyes, the near blur, the helmet's tilt and the T-7's thermal picture.");
    }

    // A setting's value given to the code now and at each change.
    private static void Follow<T>(ConfigEntry<T> entry, Action<T> set)
    {
        entry.SettingChanged += (_, _) => set(entry.Value);
        set(entry.Value);
    }

    private ConfigEntry<float> Number(string section, string key, float value, float least, float most, string description) =>
        SettingsLayout.Bind(Config, section, key, value, new ConfigDescription(description, new AcceptableValueRange<float>(least, most)));

    private const string FisheyeLight = "省性能", FisheyeSharp = "高清";
    private static GUIStyle? _warning;

    // The fisheye's clarity in F12: "high" in red, with what it costs said in place, not left to the tooltip.
    private static void DrawFisheyeClarity(ConfigEntryBase entry)
    {
        bool sharp = (string)entry.BoxedValue == FisheyeSharp;
        Color color = GUI.color;
        GUILayout.BeginVertical();
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(!sharp, Lang.T(FisheyeLight), GUI.skin.button, GUILayout.ExpandWidth(true)) && sharp)
            entry.BoxedValue = FisheyeLight;
        GUI.color = new Color(1f, 0.35f, 0.3f);
        if (GUILayout.Toggle(sharp, Lang.T(FisheyeSharp) + Lang.T("（极吃性能）"), GUI.skin.button, GUILayout.ExpandWidth(true)) && !sharp)
            entry.BoxedValue = FisheyeSharp;
        GUILayout.EndHorizontal();
        _warning ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = true };
        GUI.color = sharp ? new Color(1f, 0.35f, 0.3f) : new Color(1f, 0.8f, 0.3f);
        GUILayout.Label(Lang.T(sharp
            ? "【注意】高清正在开启：按更高的分辨率渲染，帧数会下降，显存占用会增加。卡顿就换回省性能，或调低下面的清晰度补偿。"
            : "高清画面中心更清楚，但极吃性能和显存，配置不够不要开。"), _warning);
        GUI.color = color;
        GUILayout.EndVertical();
    }

    private void Bind()
    {
        // No section: the F12 window shows the master switch right under the plugin's name, without a heading.
        Follow(SettingsLayout.Bind(Config, "", "总开关", true, "关掉后整个 mod 不起作用，一切按游戏原样。"), v =>
        {
            NewCameraSwitch.Enabled = v;
            HudPanels.Changed();
        });
        Follow(SettingsLayout.Bind(Config, "", "骨架", SkeletonThird,
            new ConfigDescription("第三人称骨架：用第三人称的身体动作（呼吸摆动、跑步转向时头部翻滚、换枪和翻背包的动作）。第一人称骨架：身体动作用游戏原版的第一人称（没有呼吸摆动和跑步转向时的头部翻滚，换枪、翻背包没有身体动作），晃得少，适合觉得第三人称骨架晕的玩家。除了身体动作，两种骨架的其他功能完全一样（镜头挂在头部、人物显示、瞄准等），只是第一人称骨架下瞄准时枪本身按原版第一人称的摆动晃（呼吸、手抖，屏息时由原版自己减弱），“瞄准摆动”那几组里的“摆动”只管手臂跟着身体动作的晃动，“呼吸”不起作用。局内可以随时切换。", new AcceptableValueList<string>(SkeletonThird, SkeletonFirst))), v => NewCameraSwitch.FirstPersonSkeleton = v == SkeletonFirst);

        Follow(Number("镜头朝向", "俯仰", -90f, -180f, 360f, "头骨坐标到镜头坐标的俯仰对齐，单位为度。"), v => CameraDirection.Pitch = v);
        Follow(Number("镜头朝向", "偏航", -20f, -180f, 360f, "头骨坐标到镜头坐标的偏航对齐，单位为度。"), v => CameraDirection.Yaw = v);
        Follow(Number("镜头朝向", "翻滚", 90f, -180f, 360f, "头骨坐标到镜头坐标的翻滚对齐，单位为度。"), v => CameraDirection.Roll = v);

        Follow(Number("镜头位置", "水平", 0f, -0.05f, 1f, "沿镜头右方向移动，单位为米。"), v => CameraPosition.Across = CameraPosition.Horizontal = v);
        Follow(Number("镜头位置", "垂直", 0.05f, -0.05f, 1f, "沿镜头上方向移动，单位为米。"), v => CameraPosition.Vertical = v);
        Follow(Number("镜头位置", "前后", 0.115f, -0.05f, 1f, "沿镜头前方向移动，单位为米。"), v => CameraPosition.Forward = v);
        Follow(Number("镜头位置", "近裁剪面（米）", 0.01f, 0.005f, 0.03f, "离镜头比这个距离还近的东西不画。游戏在地图里是 0.03 米（藏身处 0.01 米），镜头挂在头上、贴着头盔帽檐，帽檐靠近镜头的一截会被切掉，从切口透出后面的景物。调小可以把更近的东西也画出来。不会比游戏原来的距离更远。"), v => CameraNear.Near = v);

        Follow(SettingsLayout.Bind(Config, "镜头位置", "瞄准时移到瞄准眼", true, "开镜时，镜头的水平位置平滑移到瞄准用的那只眼：右肩时到右眼，换到左肩时到左眼，枪跟着一起过去；胸口抵肩时镜头不动，枪的姿势仍按移到那只眼时摆；退出瞄准时回到上面设的水平位置。"), v => CameraPosition.AimEyeEnabled = v);
        Follow(Number("镜头位置", "瞄准眼离中线（米）", 0.03f, 0f, 0.06f, "开镜时镜头离头部中线多远：右眼是正值这么远，左眼是负值这么远。"), v => CameraPosition.AimEye = v);

        BindAim();
        BindSway();

        // The eyepieces.
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "挂架升高", new KeyboardShortcut(KeyCode.Equals, KeyCode.LeftAlt),
            new ConfigDescription("按住时把支架往上调（TATM 的滑块、G24 的托架）。只在夜视仪开着、并且处于腰射（没有瞄准）时有效。每个支架（每一件物品）各自记住自己调好的高度、仰俯和前后，存在配置文件夹里的 justachae.thirdpersoncamera.mounts.txt。", null, new ConfigurationManagerAttributes { Order = -1 })), v => NightVisionEyepieces.RaiseMount = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "挂架降低", new KeyboardShortcut(KeyCode.Minus, KeyCode.LeftAlt),
            new ConfigDescription("按住时把支架往下调。只在夜视仪开着、并且处于腰射（没有瞄准）时有效。", null, new ConfigurationManagerAttributes { Order = -2 })), v => NightVisionEyepieces.LowerMount = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "挂架仰起", new KeyboardShortcut(KeyCode.Equals, KeyCode.LeftShift),
            new ConfigDescription("按住时把支架往上仰（目镜抬高）。只在夜视仪开着、并且处于腰射（没有瞄准）时有效。", null, new ConfigurationManagerAttributes { Order = -4 })), v => NightVisionEyepieces.TiltUp = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "挂架俯下", new KeyboardShortcut(KeyCode.Minus, KeyCode.LeftShift),
            new ConfigDescription("按住时把支架往下俯（目镜降低）。只在夜视仪开着、并且处于腰射（没有瞄准）时有效。", null, new ConfigurationManagerAttributes { Order = -5 })), v => NightVisionEyepieces.TiltDown = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "挂架往前", new KeyboardShortcut(KeyCode.Equals, KeyCode.LeftControl),
            new ConfigDescription("按住时把夜视仪沿支架往前推（离眼睛远；G24 一格一格地走）。只在夜视仪开着、并且处于腰射（没有瞄准）时有效。", null, new ConfigurationManagerAttributes { Order = -7 })), v => NightVisionEyepieces.SlideForward = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "挂架往后", new KeyboardShortcut(KeyCode.Minus, KeyCode.LeftControl),
            new ConfigDescription("按住时把夜视仪沿支架往后拉（离眼睛近）。只在夜视仪开着、并且处于腰射（没有瞄准）时有效。", null, new ConfigurationManagerAttributes { Order = -8 })), v => NightVisionEyepieces.SlideBack = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "头部装备仰起", new KeyboardShortcut(KeyCode.Equals),
            new ConfigDescription("按住时把头盔前沿往上抬（只转头盔和挂在上面的夜视仪，头和镜头不动）。每顶头盔各自记住自己的角度，像夜视仪支架一样。只在腰射（没有瞄准）时有效，瞄准时同样的键调瞄准距离。",
            null, new ConfigurationManagerAttributes { Order = -10 })), v => HeadwearTilt.Up = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "头部装备俯下", new KeyboardShortcut(KeyCode.Minus),
            new ConfigDescription("按住时把头盔前沿往回放（最低回到原位）。",
            null, new ConfigurationManagerAttributes { Order = -11 })), v => HeadwearTilt.Down = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "目镜水平翻上：左", new KeyboardShortcut(KeyCode.LeftArrow, KeyCode.LeftAlt),
            new ConfigDescription("把夜视仪的左目镜向外水平翻上，再按一次翻回来。只对目镜能单独翻动的夜视仪有效（ENVG-B、PVS-31A）。翻上还是放下会按夜视仪记住，重进游戏后仍然保持，加载页面、仓库和总览里的角色也照着显示。",
            null, new ConfigurationManagerAttributes { Order = -12 })), v => NightVisionEyepieces.PodLeftKey = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "目镜水平翻上：右", new KeyboardShortcut(KeyCode.RightArrow, KeyCode.LeftAlt),
            new ConfigDescription("把夜视仪的右目镜向外水平翻上，再按一次翻回来。其余同上。",
            null, new ConfigurationManagerAttributes { Order = -13 })), v => NightVisionEyepieces.PodRightKey = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "单筒：切换主视眼", new KeyboardShortcut(KeyCode.Slash),
            new ConfigDescription("戴单筒夜视仪（PVS-14，或 ENVG-B 翻上一个目镜）、用没戴夜视仪的那只眼瞄准时，按这个键在两种画面之间切换。夜视眼为主：镜头移到戴夜视仪的那只眼，夜视眼看到的枪和夜视仪是实心的，裸眼看到的枪和夜视仪以一半的透明度叠上去。裸眼为主：镜头像平时瞄准一样移到瞄准眼，只显示裸眼看到的画面，夜视眼的东西（目镜里的夜视画面、它看到的枪和夜视仪）一概不叠上来，是纯裸眼瞄准。只在这样瞄准时有效，选择会一直保留到下次切换。", null, new ConfigurationManagerAttributes { Order = 0 })), v => TwoEyes.LeadKey = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "目镜光晕", false,
            new ConfigDescription("夜视开着时，镜片的光往四周晕开，照在镜片玻璃边缘和眼罩内侧的那一圈光。关掉后只剩镜片里的画面。热成像也一样。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.EyepieceGlow = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "夜视去雾", true,
            new ConfigDescription("游戏给远处盖了一层固定的灰雾，跟天气无关，夜视仪会把它一起放大，远处就发白。打开时，戴着夜视仪就不画这层雾，画面更通透。天气本身的雾、雨不受影响。可以在局里随时开关，马上生效。热成像里本来就看不到这层雾；夹式瞄具自己的成像一直不带它。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.FogLeftOut = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "近处虚化", false,
            new ConfigDescription("夜视仪的物镜对焦在远处，近处的手、枪和机瞄是虚的，越近越虚，几米外是清楚的，和真实夜视仪的物镜一样。原版夜视和 Borkel's Realistic NVGs 的画面都会这样，热成像另见「热成像近处虚化」。关掉后目镜里近处也是清楚的。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.NearBlurOn = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "热成像近处虚化", false,
            new ConfigDescription("和「近处虚化」一样的效果，用在热成像上：T-7，以及 ENVG-B、F-PANO、ECOTI 的热融合。热融合时只虚化热像这一层，不会和夜视画面自己的虚化叠加。关掉后热像里近处也是清楚的。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.ThermalNearOn = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 细节增强", true,
            new ConfigDescription("T-7 目镜里把细小的温差放大，草、树皮、衣服的纹理更清楚。关掉后画面更平滑，细节少一些。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.ThermalDetail = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 遮罩亮度", 1f, new ConfigDescription("T-7 翻下时，屏幕四周的遮罩内壁有一层固定的光，不管在哪里、什么时候都一样。这一项调它有多亮：1 是默认，0 是全黑。只影响遮罩，不影响热成像画面。", new AcceptableValueRange<float>(0f, 5f), new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.HousingBrightness = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 遮罩明暗对比", 1f, new ConfigDescription("遮罩上的光从上方来的占多少：调高，朝上的面更亮、其他面更暗，形状更立体；调低，四面亮度更接近。1 是默认。", new AcceptableValueRange<float>(0f, 2f), new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.HousingContrast = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 遮罩反光", 1f, new ConfigDescription("遮罩表面的反光有多强。1 是默认，0 是没有反光。", new AcceptableValueRange<float>(0f, 10f), new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.HousingGlint = v);
        ConfigEntry<string> polarity = SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 画面", "白热",
            new ConfigDescription("T-7 目镜里的画面：白热是越热越亮，黑热是越热越暗。也可以用下面的快捷键切换。",
            new AcceptableValueList<string>("白热", "黑热"), new ConfigurationManagerAttributes { Order = 0 }));
        Follow(polarity, v => NightVisionEyepieces.ThermalBlackHot = v == "黑热");
        NightVisionEyepieces.ThermalPolarityTurned = () => polarity.Value = polarity.Value == "黑热" ? "白热" : "黑热";
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 下一个模式", new KeyboardShortcut(KeyCode.RightArrow),
            new ConfigDescription("T-7 翻下并打开时，按一下在白热和黑热之间切换。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.ThermalNextKey = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 上一个模式", new KeyboardShortcut(KeyCode.LeftArrow),
            new ConfigDescription("同上。只有白热和黑热两种画面，所以两个键效果一样。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.ThermalPreviousKey = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 放大", new KeyboardShortcut(KeyCode.UpArrow),
            new ConfigDescription("T-7 翻下并打开时，按一下画面放大到 2 倍（数码放大：只把中间拉大，不会更清楚）。右上角显示当前倍率。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.ThermalZoomInKey = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "T-7 缩小", new KeyboardShortcut(KeyCode.DownArrow),
            new ConfigDescription("按一下回到 1 倍。",
            null, new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.ThermalZoomOutKey = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "氚光亮度", 0.6f, new ConfigDescription("透过夜视仪看氚光机瞄（以及游戏里做了氚光的其他瞄具）：每个氚光点被物镜散成一个亮度均匀、边缘清楚的圆盘，离眼睛越近圆盘越大、越暗。这一项调这些圆盘有多亮，0 是不画。", new AcceptableValueRange<float>(0f, 4f), new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.TritiumBrightness = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "双眼近裁剪面（米）", 0.00001f,
            new ConfigDescription("夜视仪翻下时镜片里成像的近裁剪面：离眼睛比这更近的不算。太大时眼睛贴近目镜，那一侧的镜片就不成像；可以调到最小。眼睛画夜视仪外壳时最小按 0.5 毫米算（更近时灯光和阴影不稳，外壳会闪）。和「镜头位置」里主镜头的近裁剪面互不影响。",
            new AcceptableValueRange<float>(0.00001f, 0.02f), new ConfigurationManagerAttributes { Order = 0 })), v => NightVisionEyepieces.EyeNearPlane = v);
        Follow(SettingsLayout.Bind(Config, "头戴式成像装备", "双眼平移比例", 0.8f,
            new ConfigDescription("两个目镜往中间合多少：1 是各自正好对准画面中间，0 是不合。画面里的景物始终完整，这里只改变目镜的样子。",
            new AcceptableValueRange<float>(0f, 1.2f), new ConfigurationManagerAttributes { Order = 1 })), v => NightVisionEyepieces.EyeShift = v);

        Follow(SettingsLayout.Bind(Config, "鱼眼", "启用", false, "画面像透过执法记录仪、运动相机那样的广角镜头看：视野更宽，直线往外弯，四角有镜头的暗角。作用在整个游戏画面上，瞄准时的瞄具、头戴夜视仪和热成像的目镜也一起变形。画面中心是放大过的，由下面的“清晰度方式”决定怎么补。"), v => Fisheye.Enabled = v);
        Follow(Number("鱼眼", "视野", 120f, 100f, 140f, "鱼眼开着时，屏幕左边缘到右边缘之间的角度（度）。游戏设置里的视野是上下方向的，75 在 16:9 屏幕上大约相当于这里的 107。"), v => Fisheye.Field = v);
        Follow(Number("鱼眼", "弯曲", 0.4f, 0f, 1f, "0：不弯，是同样视野的普通广角画面，中心不放大，边缘的东西被拉得很大。1：完全的鱼眼，画面中间往外鼓，边缘压得扁。默认 0.4 接近执法记录仪、运动相机的感觉。"), v => Fisheye.Curve = v);
        Follow(Number("鱼眼", "暗角", 0.6f, 0f, 1f, "镜头四角变暗：越往边缘越暗，开大后四角露出镜筒的黑色圆边。0 是没有暗角。"), v => Fisheye.Vignette = v);
        Follow(SettingsLayout.Bind(Config, "鱼眼", "清晰度方式", FisheyeLight, new ConfigDescription("鱼眼把画面中心放大了，中心会变软。省性能：不提高渲染分辨率，中心用更锐利的插值放大，边缘多点取平均，几乎没有额外开销，这是一般游戏的做法。高清：按更高的分辨率渲染，真正把中心的细节补回来（程度由“清晰度补偿”决定）。高清很吃性能和显存，而且要开着 DLSS 或 FSR 才起作用：最多补到它们省下的那么多（画质档每边约 1.5 倍），DLAA 下补不了。",
            new AcceptableValueList<string>(FisheyeLight, FisheyeSharp), new ConfigurationManagerAttributes { CustomDrawer = DrawFisheyeClarity })), v => Fisheye.HighResolution = v == FisheyeSharp);
        Follow(Number("鱼眼", "清晰度补偿", 1f, 0f, 2f, "只在清晰度方式为“高清”时起作用。0：不补，没有额外开销。1：把鱼眼对中心的放大补回来。大于 1：比放大的更多，能减轻草地、远处细线的闪烁。代价按平方增长：默认视野和弯曲下，1 约 1.8 倍像素。最多到 DLSS 或 FSR 省下的那么多，再往上调没有变化。"), v => Fisheye.Detail = v);

        Follow(SettingsLayout.Bind(Config, "人物", "显示头部", false, "画出自己的头。关掉时头只投阴影，画面里看不见。"), v => BodyVisibility.ShowHead = v);
        Follow(SettingsLayout.Bind(Config, "人物", "显示头部装备", true, "画出头盔和帽子。关掉后头部装备不画，但头盔上挂的夜视仪、热成像和它们的支架照常画出（用来对付全封闭头盔挡住视线）。"), v => BodyVisibility.ShowHeadwear = v);
        Follow(SettingsLayout.Bind(Config, "人物", "显示面部装备", false, "画出面罩和头套。关掉后整个面部装备都不画。"), v => BodyVisibility.ShowFaceCover = v);
        Follow(SettingsLayout.Bind(Config, "人物", "显示眼部装备", false, "画出眼镜和护目镜。关掉后整个眼部装备都不画。"), v => BodyVisibility.ShowEyewear = v);
        Follow(SettingsLayout.Bind(Config, "人物", "显示面罩滤镜", false, "画出面罩玻璃上的滤镜。关掉后玻璃还在，滤镜画面没有。"), v => VisorFilter.Show = v);
        Follow(Number("人物", "头部仰俯", 17f, -45f, 45f, "只转头部模型，镜头保持原位。正值把脸往上抬，单位为度。"), v => AimArms.HeadModelPitch = v);
        Follow(Number("人物", "走路摇头", 0.2f, 0f, 1f, "走路和跑步时，把头的左右转动收到平均朝向上。镜头仍按原来的固定位置挂在头上，和头一起转。0 是不摇头，1 是游戏原样。站着不动和中键扭头不受影响。"), v => AimArms.WalkHeadSway = v);
        Follow(Number("人物", "中键扭头角度", 80f, 30f, 150f, "按住鼠标中键自由看时，头最多往左或往右转多少度。"), v => AimArms.FreeLookYaw = v);
        Follow(Number("人物", "中键低头额外角度", 20f, 0f, 60f, "按住鼠标中键自由看时，在原版能低头的角度上再多低多少度。0 是原版的范围。"), v => AimArms.FreeLookDownExtra = v);
        Follow(Number("人物", "中键扭头轴前后倾斜", 5f, -60f, 60f, "中键左右扭头时绕的那根轴，0 是竖直。正值让轴的上端往前倒，负值往后倒，单位为度。"), v => AimArms.LookAxisForward = v);

        Follow(SettingsLayout.Bind(Config, "前庭平衡", "总开关", true, "像内耳前庭带着眼球那样，镜头位置不动，只把镜头转回玩家想看的方向，抵消走路、跑步时头的晃动。注视点取视线上实际看到的东西的距离；切枪、换弹、打药、翻背包、搜刮、开门等动作时，动画让头转去看手或包的部分会保留。开枪时后坐力给镜头的转动不受影响。开镜（胸口抵肩除外）、架枪、固定武器、翻越、攀爬时不起作用；中键自由看保留。关闭后镜头完全按头部原样晃动。"), v => VestibularView.Enabled = v);
        Follow(Number("前庭平衡", "头部跟随强度", 0.7f, 0f, 1f, "头部模型跟着平衡后的视线转多少，和上面的强度互不影响。0：头照原来的动画晃，头上戴的夜视仪、热成像和头盔在眼前随脚步摆动。1：头完全跟着视线，它们在眼前不动。"), v => NewCameraSwitch.HeadShare = v);
        Follow(Number("前庭平衡", "强度", 0.7f, 0f, 1f, "左右和上下平衡多少。0 是不平衡（原样），1 是完全平衡。"), v => VestibularView.Strength = v);
        Follow(Number("前庭平衡", "扭转补偿", 0.25f, 0f, 1f, "头绕视线歪斜（翻滚）时，镜头反向扭回多少。人眼只能反向扭回头部歪斜的一小部分（约一到三成），所以默认 0.25。0 是完全不管翻滚，1 是歪斜全部扭回。探头的歪斜也按这个比例减小。最终效果再乘上强度。"), v => VestibularView.Torsion = v);
        foreach (HudPanels.Panel panel in HudPanels.Panels)
        {
            Follow(SettingsLayout.Bind(Config, "隐藏界面", panel.Key, false, panel.Description), v =>
            {
                panel.Hidden = v;
                HudPanels.Changed();
            });
        }
        SettingsLayout.Arrange(Config);
    }

    private void BindAim()
    {
        _aimDistance = SettingsLayout.Bind(Config, "瞄准", "前后距离", 0f,
            new ConfigDescription("瞄准时枪离镜头多远，在原版第一人称的位置上前后移动，单位为米。0 是原版的位置；负值让枪离镜头更近，正值更远。",
                new AcceptableValueRange<float>(AimDistanceMin, AimDistanceMax)));
        _aimDistanceFarther = SettingsLayout.Bind(Config, "瞄准", "前后距离调远快捷键", new KeyboardShortcut(KeyCode.Equals),
            "瞄准时按住，瞄准的前后距离慢慢变大，枪离镜头更远。不瞄准时这个键不起作用（腰射时同样的键调夜视仪挂架）。");
        _aimDistanceCloser = SettingsLayout.Bind(Config, "瞄准", "前后距离调近快捷键", new KeyboardShortcut(KeyCode.Minus),
            "瞄准时按住，瞄准的前后距离慢慢变小，枪离镜头更近。不瞄准时这个键不起作用（腰射时同样的键调夜视仪挂架）。");
        Follow(Number("瞄准", "后坐力力度", 1f, 0f, 2f, "原版后坐力的力度：枪往后顶、枪口上翻、镜头跟着枪口转、镜头自己的那一下，一起按这个数放大或缩小。1 是原版第一人称，0 是都没有。子弹跟着枪口走。"), v => AimArms.RecoilStrength = v);
        Follow(_aimDistance, v => AimArms.ForwardDistance = v);
    }

    private const float AimDistanceMin = -0.10f;
    private const float AimDistanceMax = 0.10f;
    private const float AimDistanceSpeed = 0.05f;
    private ConfigEntry<float>? _aimDistance;
    private ConfigEntry<KeyboardShortcut>? _aimDistanceFarther;
    private ConfigEntry<KeyboardShortcut>? _aimDistanceCloser;

    internal void AdjustAimDistance()
    {
        if (_aimDistance == null || _aimDistanceFarther == null || _aimDistanceCloser == null || !NewCameraSwitch.Enabled)
            return;
        // Only while aiming: the same keys set the helmet mount at the hip.
        // Not in the stance at the chest (its place is set in the settings).
        bool aiming = NewCameraSwitch.MainPlayer?.ProceduralWeaponAnimation?.IsAiming == true && !ChestStance.Active;
        float step = 0f;
        if (aiming && _aimDistanceFarther.Value.IsPressed())
            step += AimDistanceSpeed * Time.deltaTime;
        if (aiming && _aimDistanceCloser.Value.IsPressed())
            step -= AimDistanceSpeed * Time.deltaTime;

        // Setting the config value saves the whole file, so it is written once when the key is let go.
        if (step != 0f)
        {
            AimArms.ForwardDistance = Mathf.Clamp(AimArms.ForwardDistance + step, AimDistanceMin, AimDistanceMax);
            _aimDistanceHeld = true;
        }
        else if (_aimDistanceHeld)
        {
            _aimDistanceHeld = false;
            _aimDistance.Value = AimArms.ForwardDistance;
        }
    }

    private bool _aimDistanceHeld;

    // The follow delay and the view's share of the recoil are the code's own (AimArms), with no settings.
    private void BindSway()
    {
        BindSwaySet("瞄准摆动-平时", "平时（不屏息、手臂有体力）", AimArms.Normal, 0.05f, 0.1f, 1f);
        BindSwaySet("瞄准摆动-屏息", "按住左 Alt 屏息时", AimArms.Holding, 0f, 0f, 0f);
        BindSwaySet("瞄准摆动-没体力", "手臂没体力时（优先于屏息）", AimArms.Exhausted, 1f, 1f, 1f);
        BindChestStance();
    }

    private void BindChestStance()
    {
        const string section = "胸口抵肩";
        ConfigEntry<bool> enabled = SettingsLayout.Bind(Config, section, "启用", true,
            "按住瞄准键不放时，不把瞄具对到眼前，而是枪托抵在胸口正中、枪放低并向内倾斜，枪管和视线平行，靠激光指示器瞄准（戴夜视仪时的常用姿势）。点一下瞄准键仍是正常开镜（松开时开镜）；按住超过下面的时间就直接进入胸口抵肩，松开就退出瞄准。摆动、呼吸、后坐力和开镜时一样，走路速度不按开镜减慢，鼠标灵敏度和红点、全息开镜时一样，前庭平衡照常起作用（枪按平衡后的镜头摆放）。游戏里瞄准键设成长按瞄准时两者对换：按住是正常开镜（松开退出），点一下进入胸口抵肩并保持，再点一下退出，保持中按住则转为正常开镜，松开回到胸口抵肩。设成双击瞄准时：双击是正常开镜，按住进入胸口抵肩，松开退出（和点击瞄准时一样）。");
        ConfigEntry<KeyCode> key = SettingsLayout.Bind(Config, section, "瞄准键", KeyCode.Mouse1,
            "游戏里绑定的瞄准键（默认鼠标右键 Mouse1），用来判断是否还按着。改了游戏里的瞄准键时这里也要改。");
        ConfigEntry<float> hold = SettingsLayout.Bind(Config, section, "按住多久算按住（秒）", 0.15f,
            new ConfigDescription("瞄准键按下后，这个时间内松开算点一下（松开时正常开镜），超过这个时间还按着算按住（直接进入胸口抵肩；游戏里设成长按瞄准时反过来）。越短按住时等得越少，但慢一点的点击可能被当成按住。", new AcceptableValueRange<float>(0.1f, 1f)));
        // The stance places the gun by itself (its own origin), not by a sight: new names, as the old values meant the sight's place.
        ConfigEntry<float> drop = SettingsLayout.Bind(Config, section, "枪身原点低于视线（米）", 0.1f,
            new ConfigDescription("胸口抵肩时，枪身原点在视线下方多少（负数是在上方）。只看枪本身，和装了什么瞄具无关。", new AcceptableValueRange<float>(-0.1f, 0.4f)));
        ConfigEntry<float> side = SettingsLayout.Bind(Config, section, "枪身原点偏右（米）", -0.03f,
            new ConfigDescription("胸口抵肩时，枪身原点在视线右边多少（负数是往左）。只看枪本身，和装了什么瞄具无关。", new AcceptableValueRange<float>(-0.15f, 0.15f)));
        ConfigEntry<float> ahead = SettingsLayout.Bind(Config, section, "枪身原点靠前（米）", -0.03f,
            new ConfigDescription("胸口抵肩时，枪身原点在开镜时的前后位置上再往前多少（负数是往后）。0 是和开镜时一样远：前后位置和开镜一样，按原版对这把枪、这个瞄具的算法算出来。", new AcceptableValueRange<float>(-0.2f, 0.3f)));
        ConfigEntry<float> cant = SettingsLayout.Bind(Config, section, "倾斜（度）", 60f,
            new ConfigDescription("胸口抵肩时，枪绕着瞄准线转多少度，正数是枪的上面往左倒（向内），负数往右。", new AcceptableValueRange<float>(-60f, 60f)));
        ConfigEntry<float> leanCant = SettingsLayout.Bind(Config, section, "探头时额外倾斜（度）", 15f,
            new ConfigDescription("胸口抵肩时按 Q／E 探头，枪往探头的那一侧倒多少度。姿势本来就往这一侧歪的（默认往左歪，按 Q），在姿势上再多转这么多；歪向另一侧的（按 E），先把姿势本身的角度转回来，再往这一侧转这么多，所以最后枪的上面从竖直往右倒这么多。这是完全探头时的值，探一半就转一半。", new AcceptableValueRange<float>(0f, 45f)));
        ConfigEntry<float> leanShift = SettingsLayout.Bind(Config, section, "探头时水平移动（米）", 0.05f,
            new ConfigDescription("胸口抵肩时按 Q／E 探头，枪再往探头的那一侧水平移动多少。这是完全探头时的值，探一半就移一半。0 是不额外移动。", new AcceptableValueRange<float>(0f, 0.2f)));
        // Two decimals: the slider's value rounded to hundredths of a second.
        float rounded = Mathf.Round(hold.Value * 100f) / 100f;
        if (rounded != hold.Value)
            hold.Value = rounded;
        hold.SettingChanged += (_, _) =>
        {
            float hundredths = Mathf.Round(hold.Value * 100f) / 100f;
            if (hundredths != hold.Value)
                hold.Value = hundredths;
        };
        void Refresh()
        {
            ChestStance.Enabled = enabled.Value;
            ChestStance.Key = key.Value;
            ChestStance.HoldSeconds = hold.Value;
            ChestStance.Drop = drop.Value;
            ChestStance.Ahead = ahead.Value;
            ChestStance.Side = side.Value;
            ChestStance.Cant = cant.Value;
            ChestStance.LeanCant = leanCant.Value;
            ChestStance.LeanShift = leanShift.Value;
        }
        enabled.SettingChanged += (_, _) => Refresh();
        key.SettingChanged += (_, _) => Refresh();
        hold.SettingChanged += (_, _) => Refresh();
        drop.SettingChanged += (_, _) => Refresh();
        ahead.SettingChanged += (_, _) => Refresh();
        side.SettingChanged += (_, _) => Refresh();
        cant.SettingChanged += (_, _) => Refresh();
        leanCant.SettingChanged += (_, _) => Refresh();
        leanShift.SettingChanged += (_, _) => Refresh();
        Refresh();
    }

    private void BindSwaySet(string section, string when, AimArms.SwayAmounts target, float sway, float headFollowDefault, float breathDefault)
    {
        ConfigEntry<float> swayAmount = BindAmount(section, "摆动", sway,
            Lang.T(when) + Lang.T("：枪和手臂快的晃动（转视角时的甩动、走路、手上动作等）带来的平移和转动。0 是瞄具钉在眼前不动，1 是游戏原样。"));
        ConfigEntry<float> headFollow = BindAmount(section, "跟随头部", headFollowDefault,
            Lang.T(when) + Lang.T("：瞄准方向跟着头的晃动（呼吸、走路颠簸、姿势带来的偏角）走多少，镜头和枪一起跟。0 是只认鼠标方向（探头的歪斜照样保留），1 是完全跟着头。"));
        ConfigEntry<float> breath = BindAmount(section, "呼吸", breathDefault,
            Lang.T(when) + Lang.T("：手臂和枪跟着慢晃（多半是呼吸）转多少。摆动滑条只管快的晃动，这个管更慢的那部分。0 是不跟着转，1 是游戏原样。"));
        void Refresh()
        {
            target.GunMove = swayAmount.Value;
            target.GunTurn = swayAmount.Value;
            target.ArmMove = swayAmount.Value;
            target.ArmTurn = swayAmount.Value;
            target.HeadFollow = headFollow.Value;
            target.Breath = breath.Value;
        }

        swayAmount.SettingChanged += (_, _) => Refresh();
        headFollow.SettingChanged += (_, _) => Refresh();
        breath.SettingChanged += (_, _) => Refresh();
        Refresh();
    }

    private ConfigEntry<float> BindAmount(string section, string key, float defaultValue, string description)
    {
        return SettingsLayout.Bind(Config, section, key, defaultValue,
            new ConfigDescription(description, new AcceptableValueRange<float>(0f, 1f)));
    }
}

// The per-frame part, on an object of BepInEx's own that lives as long as the game.
public sealed class Host : MonoBehaviour
{
    public Host(IntPtr pointer) : base(pointer) { }

    // Kept: the game holds only the native side of it.
    private static Camera.CameraCallback? _preCull;
    private static Camera.CameraCallback? _postRender;

    public void Start()
    {
        _preCull = (Camera.CameraCallback)new Action<Camera>(NewCameraSwitch.UnityPreCull);
        Camera.onPreCull = Il2CppSystem.Delegate.Combine(_preCull, Camera.onPreCull).Cast<Camera.CameraCallback>();
        _postRender = (Camera.CameraCallback)new Action<Camera>(NewCameraSwitch.PostRender);
        Camera.onPostRender = Il2CppSystem.Delegate.Combine(Camera.onPostRender, _postRender).Cast<Camera.CameraCallback>();
    }

    public void Update()
    {
        Fisheye.GiveBack();
        Early.Update(static text => Plugin.Log?.LogInfo(text));
    }

    public void LateUpdate()
    {
        try
        {
            Plugin.Instance?.AdjustAimDistance();
            NewCameraSwitch.LateUpdate();
            NightVisionEyepieces.UpdateShown();
            HudPanels.Update();
        }
        catch (Exception e)
        {
            Il2.Once($"The frame's update failed (said once): {e}");
        }
    }
}
