**Justachae‘s 3rd-Person Skeleton and Camera [K-3PS-C]**

**尤斯塔 · K 的第三人称骨架与镜头【K-3PS-C】**

> **这个分支是 SPT 5.0.0 版（3.1.0）。** SPT 4.1.6 请用 [2.1.0](https://github.com/UstAchae/K-3PS-C/releases/tag/v2.1.0)，两个版本不能混用。
>
> **This branch is for SPT 5.0.0 (3.1.0).** For SPT 4.1.6 use [2.1.0](https://github.com/UstAchae/K-3PS-C/releases/tag/v2.1.0); the two cannot be mixed.

**中文**

**安装（SPT 5.0.0）**
1. 关掉游戏和 SPT 服务端。
2. 把压缩包解压到 SPT 根目录（`EscapeFromTarkov.exe` 所在的那一层）。
3. 装好后应该有这两个文件夹，缺一不可：
   - `BepInEx/plugins/UstAchae-K3PSC/`（客户端）
   - `SPT_Runtime/user/mods/UstAchae-K3PSC-Server/`（服务端，让 PVS-14 能留在左眼槽位）

卸载前，先把左眼槽位里的 PVS-14 拿出来；忘了拿的话，服务端下次启动时会把它放回仓库。

**简介**
这个模组的宗旨其实非常简单：将镜头的位置放到两个眼睛之间，并且让镜头跟随头部摆动，达到增强沉浸感的目的。之所以叫做“第三人称骨架”，是因为这个模组默认将角色的动画完全替换成第三人称动画，它与第一人称动画的最重要的体感上的区别就是：玩家能够真实的感受到呼吸时身体的晃动，以及进行包括但不限于换弹、切枪、治疗、进食等动作时角色头部做出的摆动。
夜视仪模块也是这个模组的一个特色，由于镜头被放置到两眼之间，玩家如果启用夜视仪，镜头会被夜视仪的模型完全挡住视野，于是我索性直接将夜视仪的模型做成像其他瞄具那样可以透过目镜成像的物品。

**镜头与动作**

镜头的原理与内耳前庭：
镜头默认位置放到角色的两个眼睛之间；
镜头完全以头部的摆动为参考而摆动，但摆动幅度受到前庭平衡模块的约束。当前庭平衡完全归 0 时，镜头完全跟随头部摆动，画面非常会晃。前庭平衡越高，镜头画面越平稳。默认参数为：前庭平衡强度 70%，扭转补偿 25%。
之所以叫做前庭平衡是因为这个地方模拟了人体的内耳前庭，在日常生活中，我们的头部一直都在摆动，但为什么我们感觉不到晃呢？因为人的眼球并不是完全跟随头部摆动的，如果你恰好带眼镜的话，可以尝试盯着远处的物体看，然后晃动自己的头部，同时用余光看自己的镜框，你会发现镜框在你的视野中的移动幅度很大，但远处的画面一直都是平稳的。这个模组中的镜头也是如此，头部与镜头的相对位置其实一直都是静止的，只是镜头为了模拟内耳前庭的平衡功能一直在向程序判定的正前方朝向做旋转补偿，前庭平衡强度与扭转补偿就是用来调整这个旋转强度的。

瞄准部分与原版的区别：
在原版中，瞄准以后，镜头其实是以一个弧线滑到瞄具后面的，只是达到看起来手臂将枪摆到了镜头前的效果。
在这个模组中，手臂是真的将枪挪到了角色的瞄准眼前，并且瞄准的时候镜头会平移到瞄准眼的位置；
瞄准眼默认为右眼，换肩后变为左眼。枪在瞄准时前后距离可以用 `-`/`=` 调整。注意，只有在瞄准的时候，`-`/`=` 这两个热键才能用来调整瞄具的前后距离，否则调整的是头部装备的俯仰。

抵肩瞄准介绍：
模组中还增加了“抵肩瞄准”的姿势，如果玩家将瞄准设为鼠标右键点击，抵肩瞄准的热键为鼠标右键按住，如果玩家将瞄准设为鼠标右键按住，抵肩瞄准的热键为鼠标右键点击。抵肩瞄准的姿势可以在 F12 里面调整位置与旋转角度，当角色使用 E/Q 探头的时候抵肩瞄准，手中的枪会额外朝探头的方向旋转一个角度。

**瞄具分划的调整**

密位调整的热键依然是 `PgUp` 和 `PgDn`，但是效果不一样了。
大部分光学瞄具的分划调整会将瞄具里的画面整体移动，除了几个老式的俄式瞄具的效果是直接移动分划。

**鱼眼**

F12 中新增鱼眼功能，最开始由网友提议加入到这个模组当中，但这个模组其实是模拟人眼的，按理说不应该有这种效果，但发现确实能增强游玩体验就保留下来了。

**夜视仪与热成像**

夜视仪画面的原理：
夜视仪的模型被做成了真正可以透过目镜成像的物品，夜视画面只在目镜的成像区域内。夜视仪的两个镜筒会分别被在两个眼睛的位置各画一次，然后合并到主镜头画面中，看起来就像是两个镜头被合在了一起，这也符合现实中使用夜视仪的视觉效果。我在藏身处测试的结果是夜视仪翻下后多大约 6 毫秒开销。目前没有比较好的优化办法，把夜视仪模型做成真的可以透过目镜成像的做法，我目前也没有在其他游戏中见到过，也所以没有比较好的参考。夜视仪的成像效果使用原版的；SPT 5.0.0 版不再和 BRNVG 联动。
开销明细（藏身处，在 SPT 4.1.6 上测的，5.0.0 上还没有重测）：

| 部分                                   | 毫秒    |
| -------------------------------------- | ------- |
| 夜视仪模型给每只眼睛单独画一遍         | **2.2** |
| 近处虚化                               | 1.3     |
| 镜筒成像（颗粒、增益）                 | 1.0     |
| 合成画面（镜片遮罩、拼合）             | 0.9     |
| 目镜的其余部分（镜片映射、脸上的光等） | 0.8     |

近处虚化：
使用夜视仪时近处的物体会有虚化的效果，这个地方有一定的性能开销。我在没有人机的工厂中测试了一下。这个效果默认关闭，可以在 F12 中打开；热成像的近处虚化是单独的一项。

> 近处虚化一定有开销，哪个游戏都一样。它要知道每个点离得多近，再按远近糊开，还要把被挡住的背景补出来，这些都得在显卡上一个像素一个像素地算。—— Claude

氚光准星与照门：
打开近处虚化后，氚光准星与照门在夜视仪中会出现光圈遮挡视野，这个地方参考了现实。

倍镜中的画面：
倍镜在夜视仪中不会模糊，但是倍镜倍率越高，倍镜内的画面越暗。

单筒夜视仪：
Norotos 双燕尾转接器（DDT）有右眼和左眼两个槽位，PVS-14 单筒夜视仪可以放在其中任意一个，不管放在哪个眼上，如果用另一边的裸眼进行瞄准的话，会在有夜视仪的那只眼睛里混合进一个裸眼里看到的枪，裸眼混合的透明度会在 5 秒内从 50% 降到10%，模拟人眼适应的过程；按 `/` 键切换到纯裸眼瞄准，效果类似于闭上有夜视仪的那只眼睛。 如果瞄准眼和夜视眼都是同一个眼睛，效果与其他双筒夜视仪没有区别。

夜视仪镜头水平翻上：
PVS-31A 一边的镜筒现在可以水平翻上去（Claude 说这种在现实中叫做 "铰接式镜筒"），默认热键 `Alt` + `←`/`→`，翻上一边后会获得单筒夜视仪瞄准时的混合效果。

支架调整与头部装备俯仰调整：
支架俯仰：`Shift` + `-`/`=`
支架前后：`Ctrl` + `-`/`=`
支架垂直：`Alt` + `-`/`=`
头盔俯仰：`-`/`=`

眼睛要对准目镜：
支架调得太高或太低，画面会先被镜片边缘切掉一部分，再偏就变暗，直到全黑。上下和前后移动支架时，画面里的圆圈（T-7 是矩形）不会跟着移动，只有倾斜才会，这和现实中的目镜一样。没有调过的支架第一次戴上时会自己对准眼睛；用快捷键调过以后，就一直用你调的位置。

---

**English**

**Install (SPT 5.0.0)**
1. Close the game and the SPT server.
2. Extract the archive into the SPT root folder (where `EscapeFromTarkov.exe` is).
3. You should then have both of these folders; both are needed:
   - `BepInEx/plugins/UstAchae-K3PSC/` (client)
   - `SPT_Runtime/user/mods/UstAchae-K3PSC-Server/` (server; it lets a PVS-14 stay in the left-eye slot)

Before uninstalling, take the PVS-14 out of the left-eye slot; if you forget, the server moves it to your stash the next time it starts.

**About**
The idea of this mod is simple: put the camera between the character's two eyes and let it move with the head, for more immersion. It is called a "third-person skeleton" because by default it replaces the character's animations entirely with the third-person ones. The biggest difference you feel against the first-person animations: you really feel the body sway as the character breathes, and the head moves while reloading, switching weapons, healing, eating and more.
Night vision is another feature of this mod. With the camera between the eyes, a night-vision goggle's model would block the whole view when flipped down, so I made the goggle's model a real optical device that you look through its eyepieces, the way you look through other sights.

**Camera and movement**

The camera and the inner ear (vestibular system):
By default the camera sits between the character's two eyes.
The camera moves entirely with the head, but how much it moves is limited by the vestibular balance. With the vestibular balance at 0, the camera follows the head fully and the picture shakes a lot. The higher it is, the steadier the picture. Defaults: vestibular balance strength 70%, roll compensation 25%.
It is called vestibular balance because it imitates the vestibular system of the inner ear. Our heads move all the time in daily life, so why don't we feel the shaking? Because our eyes do not simply follow the head. If you wear glasses, try this: look at something far away, shake your head, and watch your glasses' frame from the corner of your eye. The frame moves a lot in your view, but the far scene stays steady. The camera in this mod works the same way: it never moves relative to the head, but it keeps rotating back toward what the mod takes as straight ahead, as the inner ear does. The vestibular balance strength and roll compensation set how strongly it rotates back.

How aiming differs from vanilla:
In vanilla, when you aim, the camera actually slides along an arc to behind the sight, which only makes it look as if the arms brought the gun up in front of the camera.
In this mod, the arms really bring the gun up in front of the aiming eye, and the camera moves over to the aiming eye while aiming.
The aiming eye is the right eye by default, and the left eye after switching shoulders. While aiming, `-`/`=` move the gun closer or farther. Note: `-`/`=` adjust the sight's distance only while aiming; otherwise they adjust the pitch of the headwear.

Shouldered aiming (chest stance):
The mod adds a "shouldered aiming" stance. If your aim is set to right-click, shouldered aiming is holding the right mouse button; if your aim is set to holding the right mouse button, shouldered aiming is a right click. Its position and rotation can be adjusted in F12. When leaning with Q/E in shouldered aiming, the gun turns a little further toward the lean.

**Adjusting the sight's reticle**

The zeroing keys are still `PgUp` and `PgDn`, but they work differently.
For most optical sights, adjusting moves the whole picture inside the sight; on a few old Russian sights it moves the reticle itself.

**Fisheye**

F12 has a new fisheye option. A player first suggested it. This mod imitates the human eye, so strictly it should not have this effect, but it does make the game more fun to play, so it stayed.

**Night vision and thermal**

How the night-vision picture works:
The goggle's model is made into a real optical device you look through; the night-vision picture is only inside the eyepieces' image. Each of the goggle's two tubes is drawn once from the position of each eye, and then merged into the main camera's picture, so it looks as if the two pictures were combined into one, which matches what using night vision is like in real life. In my test in the hideout, flipping the goggle down costs about 6 ms more per frame. I have no good way to make it cheaper for now: I have not seen another game that makes a goggle's model a real device you look through its eyepieces, so there is not much to learn from. The night-vision look is the vanilla one; the SPT 5.0.0 version no longer works together with BRNVG.
Cost breakdown (hideout, measured on SPT 4.1.6, not measured again on 5.0.0):

| Part                                                   | ms      |
| ------------------------------------------------------ | ------- |
| The goggle's model drawn once more for each eye        | **2.2** |
| Near blur                                              | 1.3     |
| Tube image (grain, gain)                               | 1.0     |
| Compositing (lens mask, merging)                       | 0.9     |
| The rest of the eyepieces (lens mapping, glow on face) | 0.8     |

Near blur:
With night vision, things close to you are blurred. This costs some performance; I tested it in Factory with no bots. It is off by default and can be turned on in F12; near blur for thermal goggles is a separate entry.

> Near blur always has a cost, in any game. It has to know how close every point is, blur it by its distance, and fill in the background that was hidden behind near things, and all of that is worked out pixel by pixel on the GPU. — Claude

Tritium front sights and rear sights:
With near blur on, tritium front and rear sights under night vision show a glow halo that blocks part of the view, based on real life.

The picture inside magnified scopes:
Scopes are not blurred under night vision, but the higher a scope's magnification, the darker the picture inside it.

Monocular goggles:
The Norotos dual dovetail adapter (DDT) has two slots, right eye and left eye, and the PVS-14 monocular can go in either. Whichever eye it is on, if you aim with the other, bare eye, the gun as the bare eye sees it is blended into the goggle eye's picture. The blend's transparency goes from 50% down to 10% over 5 seconds, imitating how the eye adapts. Press `/` to switch to aiming with the bare eye alone, much like closing the eye behind the goggle. If the aiming eye and the goggle eye are the same, it works the same as other binocular goggles.

Pods flipped up sideways:
One tube of the PVS-31A can now be flipped up sideways (Claude says this is called "articulating pods" in real life). Default keys: `Alt` + `←`/`→`. With one side flipped up, you get the same blended aiming as with a monocular.

Mount adjustment and headwear pitch:
Mount pitch: `Shift` + `-`/`=`
Mount fore-aft: `Ctrl` + `-`/`=`
Mount height: `Alt` + `-`/`=`
Helmet pitch: `-`/`=`

The eye has to line up with the eyepiece:
With the mount too high or too low, the lens's edge first cuts off part of the picture, then the picture darkens until it is black. Moving the mount up, down, forward or back does not move the circle of the picture (a rectangle on the T-7); only tilting does, as with a real eyepiece. A mount that was never adjusted lines itself up with your eye the first time you wear it; once you adjust it with the keys, your own setting is kept.


**许可 / License**

MIT，见 / see [LICENSE](LICENSE)。

---

## 3.1.0

**中文**

### 改动
- 游戏运行中产生的内存垃圾大幅减少，游戏因清理内存而停顿的次数会变少。
- 模组的代码改在游戏加载时准备好，不再等到战局里第一次用到时才准备。
- 单筒夜视仪配裸眼瞄准时，看不见的那部分夜视画面不再计算，省一些性能。
- 戴着的夜视仪会加载完整清晰度的贴图。

### 修正
- 近处虚化：瞄具画面边缘不再有一圈生硬的切边。
- 检查弹匣时，子弹数不再先在屏幕别处闪一下。
- 修正少数情况下目镜画面熄灭后不再恢复的问题。

### Justachae 的物品
- ENVG-B、F-PANO、ECOTI 和夹式瞄具现在支持 SPT 5.0.0，需要另外安装 [Justachae 2.0.0](https://github.com/UstAchae/K-Justachae/releases/tag/v2.0.0)；要让热像显示在目镜里，再装它给 K-3PS-C 的 addon。

**English**

### Changes
- Far less garbage is left in memory while playing, so the game has to stop less often to clear it.
- The mod's code is made ready while the game loads, no longer when it is first needed in the middle of a raid.
- While you aim with the bare eye beside a monocular, the part of the night-vision picture you cannot see is no longer worked out, which saves some performance.
- The goggles you wear load their textures in full detail.

### Fixes
- Near blur: a sight's picture no longer has a hard cut round its edge.
- The round count of a magazine check no longer flashes elsewhere on the screen first.
- Fixed rare cases where the eyepieces' picture went out and did not come back.

### Justachae's items
- The ENVG-B, F-PANO, ECOTI and the clip-on sights now support SPT 5.0.0; they need [Justachae 2.0.0](https://github.com/UstAchae/K-Justachae/releases/tag/v2.0.0), a separate download, and its addon for K-3PS-C to show the thermal picture in the eyepieces.

## 3.0.0：支持 SPT 5.0.0 / 3.0.0: SPT 5.0.0 support

**中文**

第一个支持 SPT 5.0.0 的正式版，2.1.0 的主要功能都已经搬了过来。

### 和 2.1.0 不同的地方
- 现在分客户端和服务端两部分，都要安装。
- 眼睛要对准目镜才看得清：支架调得太高或太低，画面会变暗，直到全黑。T-7 也一样。
- 没有调过的支架第一次戴上时会自己对准眼睛；用快捷键调过以后，一直用你调的位置。
- 单筒夜视仪的左眼槽位在关掉总开关后也保留。
- 挥刀和刺击的手臂动作重新做过。
- T-7 遮罩的亮度、明暗对比和反光可以在 F12 里调。

### 测试版 1 之后
- 激光的粗细和亮度跟原版一样，不再过粗；红外激光仍然只有在夜视仪里才看得见。
- T-7 里能看到远处的空投飞机、降落伞和燃烧的信号弹。
- MP-155 Ultima 这类枪上的屏幕：抵肩瞄准时不再熄灭，隔着夜视仪看会有近处虚化。
- 自带夜视的瞄具能看到红外灯，隔着夜视仪看也不再变暗。
- 修正裸眼瞄准时全息准星可能消失、右目镜边上多出一圈绿光的问题。
- 新支架第一次翻下时一步到位，不再分两段。
- 修正摘下或换掉夜视仪时会闪一下原版热像遮罩、支架偶尔只能调仰俯的问题。
- 修正换下头部装备时可能出现的报错，以及其他一些小问题。

### 这一版没有的
- 不再和 BRNVG、AutoStances、SPT Recoil Rework 联动。
- 去掉了目镜的镜片反光。
- ENVG-B、F-PANO、ECOTI、夹式瞄具和商人物品还不支持 SPT 5.0.0。

### 需要知道的
- 夜视仪翻下会降低帧数。在作者的电脑上（2560x1440），一局里从 100 帧左右降到 77 到 85 帧；开不开近处虚化看不出差别。
- 用光学瞄具瞄准时，枪上的热像屏幕会熄灭。这是游戏的限制：它只有一个瞄具镜头，同一时间只能给一个瞄具供画面。

遇到问题请附上 `BepInEx/LogOutput.log`。

**English**

The first full release for SPT 5.0.0, with the main features of 2.1.0 carried over.

### Different from 2.1.0
- There is now a client part and a server part; install both.
- Your eye has to line up with the eyepiece: with the mount too high or too low, the picture darkens until it is black. The same goes for the T-7.
- A mount that was never adjusted lines itself up with your eye the first time you wear it; once you adjust it with the keys, your own setting is kept.
- The monocular's left-eye slot stays when the mod's master switch is off.
- The arm movement of knife swings and stabs has been redone.
- The brightness, contrast and shine of the T-7's surround can be set in F12.

### Since beta 1
- Lasers are as thick and as bright as in the base game, no longer too thick; infrared ones are still only visible through night vision.
- The T-7 shows the airdrop plane, its parachute and burning signal flares at a distance.
- Screens on guns such as the MP-155 Ultima no longer go dark in the shouldered stance, and get near blur when seen through the goggles.
- Sights with their own night vision show infrared lights, and are no longer dimmed when seen through the goggles.
- Fixed the holographic mark that could vanish for the bare eye, and a green ring beside the right eyepiece.
- A new mount goes straight to its place the first time it is flipped down.
- Fixed the base game's thermal mask flashing when goggles were taken off or changed, and a mount that could sometimes only be tilted.
- Fixed an error that could come up when headwear was taken off, and other small things.

### Not in this version
- It no longer works together with BRNVG, AutoStances or SPT Recoil Rework.
- Lens reflections on the eyepieces have been removed.
- ENVG-B, F-PANO, ECOTI, the clip-on sights and the trader's items do not support SPT 5.0.0 yet.

### Good to know
- Flipping the goggles down lowers the frame rate. On the author's PC (2560x1440) a raid went from about 100 FPS to between 77 and 85; near blur on or off made no visible difference.
- While you aim through a magnified sight, a thermal screen on the gun goes dark. This is a limit of the game: it has a single sight camera, which can feed one sight at a time.

If something goes wrong, please attach `BepInEx/LogOutput.log`.

## 3.0.0-beta.1：支持 SPT 5.0.0（测试版）/ 3.0.0-beta.1: SPT 5.0.0 support (beta)

**中文**

这是第一个支持 SPT 5.0.0 的版本，2.1.0 的主要功能都已经搬了过来。它是测试版，请先备份存档。

### 和 2.1.0 不同的地方
- 现在分客户端和服务端两部分，都要安装。
- 眼睛要对准目镜才看得清：支架调得太高或太低，画面会变暗，直到全黑。T-7 也一样。
- 没有调过的支架第一次戴上时会自己对准眼睛；用快捷键调过以后，一直用你调的位置。
- 单筒夜视仪的左眼槽位在关掉总开关后也保留。
- 挥刀和刺击的手臂动作重新做过。
- T-7 遮罩的亮度、明暗对比和反光可以在 F12 里调。

### 这一版没有的
- 不再和 BRNVG、AutoStances、SPT Recoil Rework 联动。
- 去掉了目镜的镜片反光。
- ENVG-B、F-PANO、ECOTI、夹式瞄具和商人物品还不支持 SPT 5.0.0。

### 还没有充分测试的
- 隐藏界面的各个选项
- 水平翻上一边镜筒后，再次进藏身处
- T-7 里的 BTR、飞机和空投
- AGS-17 的瞄准
- 面罩滤镜
- 近处虚化在战局里对帧数的影响

遇到问题请附上 `BepInEx/LogOutput.log`。

**English**

The first version for SPT 5.0.0, with the main features of 2.1.0 carried over. It is a beta: please back up your profile first.

### Different from 2.1.0
- There is now a client part and a server part; install both.
- Your eye has to line up with the eyepiece: with the mount too high or too low, the picture darkens until it is black. The same goes for the T-7.
- A mount that was never adjusted lines itself up with your eye the first time you wear it; once you adjust it with the keys, your own setting is kept.
- The monocular's left-eye slot stays when the mod's master switch is off.
- The arm movement of knife swings and stabs has been redone.
- The brightness, contrast and shine of the T-7's surround can be set in F12.

### Not in this version
- It no longer works together with BRNVG, AutoStances or SPT Recoil Rework.
- Lens reflections on the eyepieces have been removed.
- ENVG-B, F-PANO, ECOTI, the clip-on sights and the trader's items do not support SPT 5.0.0 yet.

### Not fully tested yet
- The options that hide parts of the HUD
- Entering the hideout again with one pod flipped up sideways
- The BTR, planes and airdrops in the T-7
- Aiming the AGS-17
- The face shield filter
- What near blur costs in frame rate during a raid

If something goes wrong, please attach `BepInEx/LogOutput.log`.

---

## 2.1.0：T-7 热成像目镜重做，放大瞄具画面不再被晃动拖动，激光更平滑，夜视仪开销降低 / 2.1.0: T-7 thermal eyepiece reworked, magnified sight picture no longer dragged by sway, smoother lasers, cheaper night vision

**中文**

相对 2.0.0 的全部变化。

### T-7 热成像目镜
- 目镜里的屏幕做成真正的屏幕：亮的矩形屏幕和上面的标记，`←`/`→` 切换白热和黑热，`↑`/`↓` 切换 2 倍数码变焦，倍数显示在屏幕上。
- 画面按游戏自己的热成像曲线，用 16 位精度计算，雪地和天空不再有一圈圈的色带；加入细节增强（DDE），小的温差更容易看清。
- 主镜头只画屏幕里看得到的部分，画面更细；屏幕外面的视野变暗。F12 里可以关掉。
- 走路时画面不再一跳一跳。
- 修复：人走过以后留下拖影；人周围的草闪烁；雪花拖出长条；人周围的光晕和白边；红点镜片在 T-7 里是透明的。
- BTR 和空投飞机按游戏自己的方式发热。

### 夜视仪
- 夜视仪改为直接画进主画面，开销比 2.0.0 低。
- GPNVG-18 和 F-PANO 每个镜筒 40 度，两个合起来 97 度。
- 夹式瞄具在 GPNVG-18 上的圆按一个镜筒算；换肩瞄准时，圆的大小不变，并且靠向自己那一侧的镜筒。
- 其他玩家脸上，原版的绿点换成了目镜发出的光，颜色跟随所选的荧光屏颜色。
- 修复：开 DLSS 时其他人身后有拖影；夜视画面上有动态模糊。

### 瞄准
- 放大瞄具里的画面放在无限远，不再被枪的晃动拖着走。
- 通过夹式瞄具瞄准时，方向键交给夹式瞄具（调增益、切换白热和黑热）。
- 头部跟着前庭平衡一起转，头上戴的东西在眼前保持不动。F12 里新增这一项的强度。
- 胸口抵肩时往另一边探头，会先收回抵肩的倾斜角。

### 激光
- 开 DLSS 或 FSR 时，激光光束画得平滑。
- 地上的枪和其他人的激光，重新出现在瞄具和夹式瞄具的画面里；自己的激光也会出现在夹式瞄具的画面里。

### 其他
- F12 设置跟随游戏语言：游戏是中文时显示中文，其他语言显示英文。已存的设置不受影响。
- 戴着翻下的夜视仪进藏身处、或在局内换上另一个翻下的夜视仪时，不再闪一下 BRNVG 或原版的全屏遮罩。
- 移动时，夜视画面里的红外激光不再在旁边留下一道淡淡的重影。
- F12 新增「T-7 细节增强」开关（默认开）：关掉后 T-7 画面更平滑，草和树皮的纹理少一些。
- F12 里去掉了「热成像护目镜优化」「T-7 画面加细」「T-7 周围自动变黑」，三者一直开着（关掉前者时 T-7 目镜里是黑的）。
- 默认设置：近处虚化关闭；前庭平衡的头部跟随强度 0.7；胸口抵肩时枪身原点低于视线 0.1 米、偏右 -0.03 米、靠前 -0.03 米，倾斜 60 度。
- 用自由视角从外面看时，夜视仪和 T-7 的目镜画面正确。
- 新增给其他模组用的接口（转动视线、控制头部），没装对应模组时不起作用。

**English**

All changes since 2.0.0.

### T-7 thermal eyepiece
- The eyepiece screen is a real screen: a bright rectangle with its markings. `←`/`→` switch white hot and black hot, `↑`/`↓` switch the 2x digital zoom, shown on the screen.
- The picture follows the game's own thermal curve at 16-bit precision, so snow and sky no longer show bands. Detail enhancement (DDE) makes small heat differences easier to see.
- The main camera draws only what the screen shows, so the picture is finer; the view around the screen goes dark. Can be turned off in F12.
- The picture no longer jumps while walking.
- Fixed: trails behind people; flickering grass around people; streaks behind snowflakes; haze and white rims around people; red-dot glass see-through in the T-7.
- The BTR and the airdrop plane give off heat the game's own way.

### Night vision
- Goggles are drawn straight into the main picture; cheaper than 2.0.0.
- GPNVG-18 and F-PANO tubes are 40 degrees each, 97 together.
- A clip-on's circle on the GPNVG-18 is sized by one tube; aiming from the other shoulder it keeps its size and sits over its own tube.
- On other players' faces the game's green dot is replaced by the eyepieces' light, in the colour of the chosen phosphor.
- Fixed: trails behind people with DLSS; motion blur over the night vision picture.

### Aiming
- A magnified sight's picture sits at infinity and is no longer dragged by the gun's sway.
- While aiming through a clip-on sight, the arrow keys go to the clip-on (gain, white/black hot).
- The head turns with the balanced view, so what is worn on it stays still before the eyes; its strength is a new F12 setting.
- Leaning the other way from the chest stance takes its cant back first.

### Lasers
- Laser beams are smooth under DLSS or FSR.
- Lasers of guns on the ground and of other players show again in scope and clip-on pictures; your own lasers show in the clip-on picture too.

### Other
- F12 settings follow the game's language: Chinese when the game is in Chinese, English otherwise. Saved settings are kept.
- Entering the hideout with a goggle down, or putting on another goggle that is down in a raid, no longer flashes BRNVG's or the game's full-screen mask.
- IR lasers in the night-vision picture no longer leave a faint second beam beside them while you move.
- New F12 switch "T-7 detail enhancement" (on by default): off gives a smoother T-7 picture with less grass and bark texture.
- "T-7 way", "T-7 finer picture" and "T-7 surroundings go dark" are gone from F12 and always on (with the former off the T-7 eyepieces were black).
- Defaults: near blurs off; the balanced view's head follow 0.7; in the chest stance the gun's origin 0.1 m below the eye line, -0.03 m to the right, -0.03 m forward, cant 60 degrees.
- Seen from outside with a free camera, goggle and T-7 eyepiece pictures are right.
- New hooks for other mods (turning the view, holding the head); they do nothing without such a mod.

---

## 2.0.0：支持 Auto Stances，挥刀对准视线，近处虚化开销降低，裸眼瞄准时枪逐渐看清 / 2.0.0: Auto Stances support, knife swing on the line of sight, cheaper near blur, bare-eye gun clearer over the aim

**中文**

相对 1.9.0 的全部变化。

### 近战
- 挥刀时右臂从肩膀抬起、伸直，刀在眼睛里的位置和原版第一人称一致（原版的挥刀动画是按第一人称镜头做的）。
- 刀按屏幕上的画面摆放，走路、跳跃时不再跟着头晃。
- 挥刀时前庭平衡完全稳住视线：蹲下挥刀不再把视线往下带约 20 度。手臂够不到的地方，刀沿视线方向收回，在屏幕上的位置不变。

### 端枪姿势与 Auto Stances
- F12「03 瞄准」新增“端枪姿势”：可选 shwng 的 Auto Stances 或原版。选 Auto Stances 时由它决定端枪姿势，本模组的胸口抵肩不再使用；选原版时撤下它的改动。没装 Auto Stances 不受影响。
- Auto Stances 的姿势叠加在本模组放好的枪上，走路时枪不再跟着头上下摆动（以前每一步摆动约 28 度）。举灯、举激光的姿势按胸口抵肩的方式端在腰射位置。
- 结束瞄准时 Auto Stances 直接转入它的姿势，不再先在腰射位置停一下。
- 胸口抵肩：进出姿势时，枪的移动和倾斜一起在 0.35 秒内完成（以前是 0.2 秒，而且倾斜比枪先到位）。
- 新增给其他模组的接口 `HandsOffset`：在本模组放好枪之后再偏移枪的位置和角度，也可以让其他模组接管端枪姿势。

### 夜视仪
- 近处虚化的开销降到原来的约三分之一：按画面八分之一的大小计算，而且只算两个镜筒 40 度视场以内的部分。
- 瞄具镜片周围的镜筒内壁也和其他部分一起虚化，只有镜片边缘保持清晰。
- 修复：每个镜筒的正中间有一个透明的小点。
- 一只眼戴夜视仪、用裸眼瞄准时，混合进来的裸眼画面里的枪（和瞄具镜片）会越来越清楚：透明度在 5 秒内从 50% 降到 10%，模拟人眼适应的过程。

**English**

All changes since 1.9.0.

### Melee
- When swinging a knife, the right arm rises from the shoulder and straightens, so the blade is where the eye sees it in vanilla first person (vanilla's swing animations are made for the first-person camera).
- The knife is placed by the picture on screen, so it no longer sways with the head while walking or jumping.
- While swinging, the vestibular balance holds the view fully steady: swinging while crouched no longer pulls the view about 20 degrees down. Where the arm cannot reach, the blade comes in along the line of sight and keeps its place on screen.

### Stances and Auto Stances
- New F12 option in 「03 瞄准」 (Aiming): "端枪姿势" (stance), either shwng's Auto Stances or vanilla. With Auto Stances it decides the stances and this mod's chest stance is not used; with vanilla its changes are taken out. Nothing changes if Auto Stances is not installed.
- Auto Stances' stance is laid on top of the gun as this mod places it, so the gun no longer bobs with the head while walking (it used to swing about 28 degrees each step). The light/laser stance is held at the hip as the chest stance is.
- When the aim ends, Auto Stances turns straight into its stance instead of stopping at the hip first.
- Chest stance: going in or out, the gun's move and its cant finish together in 0.35 s (was 0.2 s, and the cant arrived before the gun).
- New interface for other mods, `HandsOffset`: offset the gun's position and angle after this mod has placed it, and let another mod take over the stances.

### Night vision
- Near blur costs about a third of what it did: it is worked out at an eighth of the frame's size, and only inside the two tubes' 40-degree fields.
- The tube wall around a sight's lens is now blurred with the rest; only the lens's edge stays sharp.
- Fixed: a small see-through dot in the middle of each tube.
- With a goggle on one eye and aiming with the bare eye, the gun (and the sight's lens) in the blended bare-eye picture gets clearer: its transparency goes from 50% to 10% over 5 seconds, imitating how the eye adapts.

## 1.9.0：单筒夜视仪重做，目镜水平翻上，T-7 目镜热成像，支持 ENVG-B、F-PANO 和 ECOTI

相对 1.8.2 的全部变化（包括 1.9.0 beta 1 的内容）。

### 单筒夜视仪（PVS-14，以及双筒夜视仪翻上一个目镜时）
- 重做：翻下夜视仪时镜头不再移到目镜后面，和其他夜视仪一样留在原位。夜视仪在一只眼前，另一只眼是裸眼。
- 用裸眼那一侧瞄准时，按 `/`（F12「11 夜视仪与热成像」里的“单筒：切换主视眼”）在两种看法之间切换：
  - 以夜视眼为主：夜视眼的画面完整，裸眼的画面以一半叠在上面，越往目镜边缘越淡。
  - 以裸眼为主：只显示裸眼看到的画面，枪是游戏原本的枪。
- 裸眼瞄准时按 N 翻上翻下夜视仪，直接翻动，中间不再有过渡或闪烁。
- 裸眼瞄准时，枪上的阴影在夜视仪翻上和翻下时一致。
- 修复：裸眼瞄准时射击，打在物体上的灰尘在裸眼里是红色的（红外灯照亮了它）。
- 修复：裸眼瞄准时，其他模组的热融合画面里看不到枪。
- 修复：过渡时夜视成像区域后面露出一个洞。
- 修复：从藏身处进战局后，瞄准时看不见枪。
- 修复：戴单筒夜视仪时，夜视瞄具（如 Vulcan MG）自己的夜视效果没了。

### 目镜水平翻上（ENVG-B、PVS-31A）
- 新增：两个目镜可以各自向外水平翻上。快捷键是 F12「11 夜视仪与热成像」里的“目镜水平翻上：左／右”，默认左 Alt 加左、右方向键。翻上一个就按单筒处理。
- 翻上的状态按每个夜视仪分别记住，重启游戏后还在。物品图标、检视窗口、加载页面的人物、装备总览里都按翻上的样子显示，目镜照在脸上的光也跟着变。
- 在 F12 里关掉本模组时，目镜放回原位，交还给夜视仪自己的模组。
- PVS-31A 需要安装 WTT-ContentBackport。

### 夜视仪成像
- PVS-14、PVS-31A、PNV-10T、PNV-57E、N-15 的视场按真实的 40 度，不再是 60 度。
- 夜视仪靠近眼睛、两个目镜在画面上分开时，每个目镜按自己的位置成像。
- 目镜照在脸上的光恢复（1.8.2 之后的开发版里缺失过）。
- 加载页面、装备预览里的人物：夜视仪跟着支架的调整走，目镜的光是夜视画面的颜色。
- 修复：在局内换上另一个夜视仪后，换下的那个模型还留在头上。
- 修复：用倍镜或放大镜瞄准时，瞄具里看到了自己头上的夜视仪或夹在上面的 ECOTI。

### T-7 热成像
- T-7 只在两个目镜里显示热成像，目镜以外是眼罩挡住的黑色，翻下后双目合并。（1.8.2 之后的开发版里这项功能缺失过，现在恢复。）
- 视场按真实 SPI T7 的广角镜头：50 度宽、35 度高的矩形，铺满整个镜片。
- 新增 F12“热成像护目镜优化”（默认打开）：热成像直接用游戏自己的热成像画面，支持 DLSS 等放大，帧率更高。关掉就用以前的单独镜头。
- 热成像画面去掉了游戏加的方块、残影、卡帧和噪点，不受其他模组的运动模糊影响。
- T-7 完全翻下后，被眼罩挡住的场景不再绘制。翻上翻下的过程中照常绘制。

### 其他模组的夜视仪和夹装件（需要另外安装对应模组）
- 支持 K-ENVG-B 的 ENVG-B 和 K-FPANO 的 F-PANO：目镜成像、双目合并、支架调节。只装本模组不装它们没有影响。
- ENVG-B 的眼罩：戴上眼罩后眼睛离镜片的距离和不戴时一样，画面大小不再因为眼罩而变化；眼罩里面是黑的。
- F-PANO：四个筒的目镜，电源线随翻转和支架调节弯曲。
- 支持 K-ECOTI 的 ECOTI 热成像夹装件：夹在 PVS-14 或 PVS-31A 的一个镜筒前，热融合画面只出现在那个镜筒的目镜里。目镜翻上时热融合也跟着消失。
- 提供给其他模组的接口 `EFTNewCamera.Interop.EyepieceFusion`：把自己的画面叠进指定夜视仪或指定镜筒的目镜里，把只有透过夜视仪才看得见的红外光源画进红外层；`EyepiecePods` 让夜视仪自己的模组把目镜翻上交给本模组。

### 夜视仪支架
- 所有支架向下、向靠近脸的方向各多 10 毫米的调节范围。调到新的尽头时，零件会略微超出模型上的限位。
- Norotos TATM 向脸再多 40 毫米，L4 G24 再多 33 毫米。
- GPNVG-18 的支架回到模型本身的行程。

### 瞄准
- 修复：瞄准时切换瞄具（Alt 或 Ctrl 加右键），或换到备用瞄具再瞄准，手臂会前后移动。EOTech 的放大镜和全息之间切换同样修复。
- 胸口抵肩时侧身（Q、E）：枪按侧身的幅度向那一侧转并横移。
- 修复：从胸口抵肩回到正常瞄准时，瞄具画面闪一下。
- 修复：胸口抵肩时按鼠标中键扭头，枪也跟着转。

### 去掉的设置
- F12“夜视仪透明度”和“单筒：裸眼瞄准时分划的透明度”去掉：两只眼的叠法现在是固定的，不再让玩家调。

### 性能
- 近处虚化只在目镜周围计算。

已知情况：

- T-7 的热成像画面里看不到自己的手臂。
- 夜视仪翻下后的帧率低于翻上，F12 里关掉“近处虚化”可以提高一些。

## 1.8.2：瞄准的前后距离调整加回来

- 瞄准的“前后距离”设置（F12「03 瞄准」）和瞄准时按住 `=`、`-` 调远调近的功能加回来了，默认 -0.05 米，和 1.7.0 一样。1.8.0 去掉它以后，没调过这个值的玩家会觉得瞄准位置比 1.7.0 远了 5 厘米。胸口抵肩和两脚架瞄准也跟着这个值走，固定重机枪不受影响（眼睛仍在瞄具的位置，和原版一样）。

## 1.8.1：健身房看得见手臂，重机枪瞄准位置对齐原版，胸口抵肩恢复前庭平衡

- 健身房：锻炼时视线往下看向双手，手臂不再出了画面。视线是慢慢跟过去的，举起放下时镜头不会跟着上下晃。
- 修复：PVS-14 另一只眼一侧的渐变透明把目镜也一起透明了，目镜里有一部分露出了没有夜视的画面。现在只有机身变透明，目镜的成像和镜片保持完整。
- 修复：打开鱼眼等更大视野时，近处虚化在枪周围的暗色模糊范围变大。现在虚化大小按画面实际的角度比例计算，和视野无关。
- 修复：戴夜视仪通过倍镜看时，倍镜里的红外激光在镜框周围有一圈光晕。
- 修复：上固定重机枪瞄准时，眼睛被放到了瞄具前面约 40 厘米（1.7.0 起）。现在和原版一样，眼睛就在瞄具的位置。
- 胸口抵肩重新做前庭平衡（1.8.0 为了去掉抖动关掉了它）：先对镜头做平衡，再按平衡后的镜头摆枪，手和枪依旧不抖。F12 里前庭平衡的设置对抵肩重新起作用。

已知情况：

- 夜视仪翻转的过程中，两个目镜之间的上方中间偶尔有一条细亮缝。
- 戴夜视仪时瞄具准星变暗，是 Borkel's Realistic NVGs 的“NVG Sight Dimmer”造成的，不是本模组。不想要的话，在它的 F12 设置里关掉“Enable NVG sight dimming”。

## 1.8.0：夜视仪近处虚化按物镜重做，胸口抵肩不再抖，瞄准距离按原版

### 夜视仪
- 近处虚化重做：按真实夜视仪物镜（对焦在远处、光圈很大）的方式成像。近处的手、枪和机瞄按各自的距离散成模糊的圆斑，盖在后面的景物上，越近越虚，几米外是清楚的。镜头的抖动、枪的呼吸摆动不会再让虚化的边缘闪烁或跳动。透过倍镜看时，倍镜的镜片保持清楚，镜片里的红外激光也不会再溢出到镜框外。
- F12「11 夜视仪与热成像」里的“近处虚化距离”和“近处虚化上限”去掉，换成一个开关“近处虚化”（默认打开）。
- 修复：瞄准时关掉夜视仪，目镜里会闪一下没有夜视的画面。
- 修复：夜视仪翻下但关着时，镜片变成透明的洞，能看到后面的房间。

### 瞄准
- 胸口抵肩时镜头和开镜一样稳定（锁定头部，不做前庭平衡），原地左右转时手和枪不再抖；“跟随头部”在抵肩时也起作用。
- 瞄准时眼睛离瞄具多远，完全按原版对每把枪、每个瞄具的算法：F12 里的“前后距离”和瞄准时按 `=`、`-` 调整的功能去掉。胸口抵肩的前后位置也和开镜时一样，“枪身原点靠前”改为在这个位置上再前后调整，默认 0。
- 修复：腰射时可见激光会离开枪上的激光器：鼠标停下时光束脱开，移动时来回跳。

### 其他
- F12「15 UI 隐藏」新增“隐藏版本号”：左下角的版本号（SPT 和游戏的版本）。它在主菜单里也显示，打开后那里也隐藏。默认关闭。

## 1.7.2：F12 里胸口抵肩的位置设置回到原分组

- 修复：1.7.0 改名的三项胸口抵肩位置设置（“枪身原点低于视线／偏右／靠前”）在 F12 里单独成了一个“胸口抵肩”分组，现在回到「07 胸口抵肩」里，已经调过的值会带过去。

## 1.7.1：拉栓枪开镜时枪稳不住

- 修复：用拉栓枪时，在战局里开镜，枪一直有晃动压不下来：屏息时也稳不住，“跟随头部”看起来不起作用，胸口抵肩也晃得更大。藏身处没有这个问题。原因是本模组把“取射击方向”当成开过一枪，拉栓枪就进入拉栓动作，期间枪不直接对准视线、而是慢慢追过去；战局里别的模组（作者装的 SAIN、XM250 都会用到它）会频繁去取你的枪的射击方向，于是几乎一直处在拉栓动作里。现在拉栓动作只在真正开枪后开始。
- 切换射击模式的动作也只在模式真正改变时才算，重复设置同一个模式不再当成切换。

## 1.7.0：夜视仪直接画进主相机，PVS-14 可以换眼，后坐力以原版为准

PVS-14 插在左眼槽位时不要直接删除模组：先在 F12 关掉总开关，让它移回原槽位。

### 夜视仪
- 翻下的夜视仪不再用两台眼睛相机单独渲染，而是直接画进主相机，两个目镜在模型层面合并，帧率更高。作者只在藏身处同一位置对比过（1.6.1 约 37 到 40 出头 FPS，1.7.0 约 50 多到 60 出头 FPS）。
- PVS-14 可以换到另一只眼：双燕尾转接件有两个槽位，插在哪个就在哪只眼前。瞄准时目距随镜头平移归零，结束后回到原值。另一只眼那一侧的机身往画面边缘逐渐变透明，左右眼都一样；设置“PVS-14 左眼透明度”改名为“PVS-14 另一只眼透明度”，原来的值保留。
- 夜视仪不在瞄准眼前时（比如左眼 PVS-14、右肩瞄准），光学瞄具按肉眼看的正常画面显示：没有夜视滤镜，没有红外激光，可见激光是肉眼的亮度。
- 透过夜视仪看光学瞄具时，瞄具只在成像区域内变暗。可见激光按自身亮度进入夜视管：没装 Borkel's Realistic NVGs 时，倍镜里不再出现一大团白光，亮的激光也不再溢出目镜边缘。
- 戴着翻下的夜视仪时，目镜以外的可见激光保持肉眼看到的亮度；Borkel's Realistic NVGs 对可见激光的减弱只留在目镜画面里。
- 修复：没装 Borkel's Realistic NVGs 时，翻下夜视仪后目镜以外的地方变亮。原版夜视打开时会把整个场景的环境光换成更亮的一套；现在这份提亮只加在目镜里（每个表面按自己的颜色、遮蔽和朝向多得到“夜视环境光减去地图本来环境光”的那一份，原本黑的地方也会亮起来，和原版一样），目镜以外仍是肉眼看到的亮度。只多一个全屏处理步骤，不用重新渲染场景。用 Borkel's Realistic NVGs 的画面时不加（它本来就去掉这份提亮）。
- F12「11 夜视仪与热成像」新增“原版夜视目镜增益”（1–8，默认 1）和“原版夜视目镜亮处压缩”（0–1，默认 0）：目镜里用原版夜视滤镜成像时，先把亮度乘以增益，再让亮处像夜视管那样逐渐饱和。Borkel's Realistic NVGs 的画面不受影响。
- “夜视画面来源”只剩 Borkel's Realistic NVGs 和原版两项（去掉“自动”），游戏里随时可以来回切换，默认原版；以前选“自动”的变成原版。没装它时后面写着 [未安装]。在藏身处选 Borkel's Realistic NVGs 时，它在那里不画滤镜，目镜里用原版画面。
- 修复：翻下夜视仪时摘头盔或直接换头盔，短暂闪现全屏滤镜。
- 修复：TATM 滑块上的螺丝转动后露出缺口。

### 后坐力
以前的后坐力是在几个版本里一块块试出来的：镜头跟着枪口转的那一下一直没有做，于是把枪口上翻缩到四分之一、把镜头那一下放大到三倍去凑手感。现在这些实验全部去掉，以原版第一人称为准，每一部分只算一次，1 倍就是原版。
- 枪往后顶：瞄准时镜头追着瞄具，速度用游戏自己的瞄准速度，开枪时变慢，所以能看到枪往后一顶（以前也是这样）。
- 枪口上翻：从 0.25 倍改为 1 倍，绕游戏自己的后坐支点转，架枪时绕架枪的转动中心转，子弹跟着枪口。腰射时枪口也会翻（以前腰射不翻）。瞄准时镜头像原版一样追着上翻后的瞄具。
- 镜头跟着枪口转：新加。瞄准时镜头朝枪口上翻的方向转过去，连射越久转得越快，停火或退出瞄准后转回来；快慢用每把枪自己的数值。胸口抵肩、架枪瞄准、固定武器时不转。
- 镜头自己的那一下：从约 3 倍改为 1 倍，只转镜头，和原版一样不再推动胸腔和头。
- 后坐力的快慢不再随帧率变化：原版的后坐力弹簧每个物理帧（每秒约 60 次）走一步，以前本模组让它每个画面帧走一步，帧率越高后坐力越快（144 帧时快到约 2.4 倍）。现在手部晃动仍然每帧走，后坐力按游戏自己的物理帧走。
- 瞄准时不再做前庭平衡（胸口抵肩除外），和 1.1.1 一样：瞄准时画面跟着头的晃动走。
- “后坐力上跳”换成“后坐力力度”（0–2，默认 1）：上面几部分一起放大或缩小，1 是原版第一人称。以前调过的“后坐力上跳”不会带过来。
- F12「03 瞄准」的“后坐力”只剩两项：SPTRecoilReworkLegacy（没装它时后面写着 [未安装]，选了也按原版）和原版，游戏里随时可以来回切换，默认原版。选 SPTRecoilReworkLegacy 时和不装本模组、只装它时一样：枪和镜头按它调过的数值走，镜头不跟着枪口转，它把视角往上拉、它给镜头的抖动都照常有，“后坐力力度”不起作用。以前选 Recoil Rework 的会自动对上，旧版后坐力、物理后坐力变成原版。

### 瞄准
- 胸口抵肩只是一个姿势：只按枪本身把手臂和枪放到位置，摆动和正常开镜一样，和装了什么瞄具无关，局内拆装瞄具后不再转圈。三个位置设置改成从枪身原点算（“枪身原点低于视线／偏右／靠前”），含义变了，以前调过的值不带过来。
- 机瞄和瞄具的眼睛位置按原版的规则算：局内拆下瞄具后，用准星照门瞄准时眼睛在照门后面。
- 修复：关掉总开关后，原版的 Alt+右键切换瞄具用不了。

### 其他
- 修复：加载界面的头盔角度和人物实际不一致，并且会跳一下。
- 没有调过角度的头盔现在按 0° 算，和原版一样。之前没单独调过的头盔位置可能会变，需要的话用 `=` 和 `-` 重新调。

### 已知情况
- 作者确认过 57E、N-15 和 PVS-14；GPNVG、T-7 和其他型号在这个版本上还没有确认。
- 架枪瞄准时枪口不上翻，镜头也不跟着转（只有镜头自己的那一下）。
- 夜视仪外壳离镜头不到约 4 厘米的部分，深度是压缩过的，这部分的光照不完全准确。

## 1.6.1：榴弹瞄具对齐原版，藏身处镜头，草地不再闪烁

- 修复：开着本模组时，M32A1 装 M2A1 瞄具瞄准，瞄具不随归零距离转动，枪翘得很高，瞄具跑到画面上方。现在瞄具和枪的角度跟原版一样，瞄具在视线正中。
- AGS-17 瞄具的落点和原版一致：用游戏自己的计算，不再用模组自己的弹道和射线，瞄准时转动不再一卡一卡。PgUp/PgDn 调的是目标比脚下低或高多少（每次 0.5 米，±10 米），和原版一样，目标高度不同要调这个数才打得准。
- F12「15 UI 隐藏」的“隐藏瞄具提示”也隐藏归零距离（M2A1 的距离、AGS 的角度和高度），不再算在“隐藏弹药和射击模式提示”里。
- 藏身处走动时选区域的交互选项，镜头不再飞到总览视角，直接显示界面，和打开仓库一样。
- 藏身处健身房锻炼时，镜头在角色头上，看到的是角色的视角（原版是上方的固定镜头）。
- 鱼眼“高清”去掉分辨率上限（原来最多 1.5 倍），F12 里这一项改成红色并直接显示警告。高清极吃性能和显存：视野和弯曲开满时约 2.8 倍（像素约 7.8 倍），8GB 显存在 2560×1440 下就可能卡住好几秒。开 DLSS/FSR 时，超分的输入不能大于输出，这一点还在。
- 鱼眼“清晰度补偿”上限从 1 放到 2：大于 1 是真正的超采样，中心每个屏幕像素渲染多个像素后再平均，能减轻草地和远处细线的闪烁。默认视野和弯曲下，1 约 1.8 倍像素，2 约 7.3 倍。渲染倍率超过 2 时，鱼眼之后先逐级减半做平均，多渲染的像素才不会被游戏最后一步的缩放丢掉。
- 修复：开着本模组时，移动鼠标时草地闪烁。草的裁剪和运动矢量是在模组摆好相机之前算的，用的是旧的视野和朝向，现在给它用模组实际的相机。
- M2A1 瞄准时可以用 PgUp/PgDn 连续调距离（50–400 米）：点一下 5 米，按住连续变化，右下角显示当前距离，瞄具和枪的角度跟着变。原版只有每 50 米一档。

## 1.6.0：验弹显示、局内 UI 隐藏、测距仪可用

**新功能**
- 验弹（检查弹匣）时，游戏右下角的弹药面板显示在弹匣口，盖在最上面那发子弹上，跟着弹匣走，结束后回到右下角。文字、字体、颜色、淡入淡出和显示时长都和原版一样（熟练度低时是“约一半”这类估计，高时是准确数字）。弹匣卸不下来的枪（霰弹枪的管状弹仓、左轮）显示在枪膛位置，也就是机匣中部。
- 检查枪膛（Shift + T）时，这个面板显示在抛壳口，跟着枪走，显示膛内子弹的名称，空膛显示“空”。原版这个动作只有动画，不显示文字。左轮和卡壳时游戏不走这个动作，不显示。
- 局内 UI 可以逐项隐藏：F12「15 UI 隐藏」有血条、体力和姿态、快捷栏（含换弹时选弹匣的面板）、交互选项、弹药和射击模式提示、瞄具提示、战术装置提示、手势面板、时间，默认都不隐藏。隐藏后这些面板仍然在工作，比如看不见选项也能开门。
- 手持测距仪可以瞄准了：它像枪的瞄具一样有自己的瞄准点，镜片举到眼前，方向摆正，手臂跟着它走，持握姿势不变，目镜里有光学画面和距离读数。

**修复**
- 开着本模组验弹时，既不显示弹药数，也不会把弹匣标记为“已检查”。
- 开着本模组时，切换和检查射击模式的文字提示（右下角）、拿出指南针时屏幕上的方位面板都看不到。

**改动**
- 删除物理后坐力（1.4.0 加入）。F12「03 瞄准」→“后坐力”现在只有“旧版后坐力”和“Recoil Rework”（装了 SPTRecoilReworkLegacy 才有这一项），默认旧版。存档里选的是“物理后坐力”或“原版”的，会自动变成旧版。
- 旧版后坐力就是 1.1.1 的做法：用游戏自己的后坐力，枪口上跳乘一个力度，镜头和身体跟着动。
- “后坐力上跳”滑条放回来（0–2，默认 0.25，和 1.1.1 一样）。“后坐力传到胸腔”“后坐力传到头部”不恢复滑条，固定为 1.1.1 的默认值 2 和 1。
- 一起去掉的设置：肩窝硬度、后坐距离倍数、上跳倍数。手枪也不再单独计算，按旧版后坐力走。
- 去掉日志里只用来确认功能生效的提示。

## 1.5.2：夜视仪翻下时光学瞄具里能看到 IR 激光

- 修复：翻下夜视仪后，从光学瞄具里看不到 IR 激光。游戏只在“夜视开着”这个全局开关打开时画 IR 激光，瞄具的画面沿用主镜头设的值；本模组为了让 IR 只出现在目镜里，把主镜头的这个开关关着，瞄具也跟着看不到。现在瞄具画面渲染时按原版的规则打开它，渲染完再关上。

## 1.5.1：藏身处里 T-7 能翻下来

- 修复：藏身处里戴 T-7 热成像时按 N 翻不下来。按 N 时要找到头上的热成像或夜视，以前是在头盔模型上找，T-7 找不到；现在和战局里一样，从戴着的头盔物品里找。
- 胸口抵肩“比开镜时偏右”的默认值从 0 改为 -0.05（已经调过的不受影响）。

## 1.5.0：藏身处里用和调整夜视仪，胸口抵肩适配各种瞄准方式，一批修复

- 胸口抵肩按游戏里“瞄准”的按键方式自动对调：设成点击瞄准时和以前一样（点一下开镜，按住进入胸口抵肩，松开退出）；设成按住瞄准时反过来，按住是正常开镜（松开退出），点一下进入胸口抵肩并保持，再点一下退出，保持中按住转为开镜、松开回到胸口抵肩，枪碰到墙时游戏收枪、离开墙后回到胸口抵肩；设成双击瞄准时，双击是正常开镜，按住进入胸口抵肩、松开退出。
- 修复：按住右键进入胸口抵肩时，有的枪被转了大半圈（约 160°），双手被带到肩膀上方，手肘支到肩膀高度（第一人称里像手臂翻到脸前挡住画面）。胸口抵肩要先认出枪的“上方”再往左斜 30°，以前看瞄具骨骼的朝向，可各把枪的骨骼约定不一样：MP-155 的一个瞄具骨骼“前方”朝下，枪的上方就被认成了下方。现在看瞄具相对枪管的位置（瞄具总在枪管上方），不看骨骼朝向。
- 修复：镜头离一侧目镜太近、或走路转头时眼睛偏出目镜的出瞳，镜片上没有画面的那部分露出了游戏原本发绿光的镜片模型。现在“这里是不是镜片”单独判断（不受出瞳影响），镜片上画面暗掉的地方，镜片也跟着暗下去，像真实目镜从出瞳外看过去那样。
- 修复：眼睛离目镜很近时，那一侧不成像。两个眼睛相机和镜片里画面的近裁剪面原来固定 1 厘米，成像是画在目镜开口上方几毫米的一块卡片上的，眼睛离它不到 1 厘米就被裁掉。F12「头戴式成像装备」新增“双眼近裁剪面（米）”，0.00001–0.02，默认 0.001（1 毫米）；和主镜头的近裁剪面互不影响。
- 头盔仰俯（腰射时按 = / -）每顶头盔各自记住，像夜视仪支架一样：换一顶头盔用它自己的角度，存在 `BepInEx/config/justachae.thirdpersoncamera.helmets.txt`。F12 里原来那个所有头盔共用的“头部装备仰俯”滑条不再显示，它的值只作为还没调过的头盔的起始角度。
- 夜视仪支架的调整（升降、仰俯、前后）现在是支架真实的位置，不再只是主镜头画面里的样子：以前每帧渲染前挪过去、渲染后挪回原位，Amanda 光影等的动态模糊把它当成每帧都在动，翻上去的夜视仪被拉出拖影；现在调整后的位置一直保持，所有相机看到的都一样。
- 藏身处里可以正常用夜视仪和热成像：原版藏身处在玩家不是第一人称时，会把戴着的夜视仪换成它自己给俯瞰镜头用的通用夜视滤镜，热成像直接关掉；本 mod 让玩家在藏身处保持第三人称，所以以前总是这个滤镜。现在戴什么就用什么，和战局里一样：N 翻下、翻上、开关的就是身上那台，装备界面里的状态跟着变；藏身处界面里原版的夜视按钮不再显示。BRNVG 在藏身处不画滤镜，“画面来源”选自动时镜片里显示游戏自己的夜视画面。
- 藏身处里的人物模型穿的就是身上的装备：以前模型穿的是读档时复制的一份（游戏给靶场用的），装备界面里换了夜视仪、头盔，模型上还是旧的，要进一次靶场才更新。现在换装立刻跟着变，进出靶场模型也不再重新装一遍；靶场里手上拿着的枪不会在背上再出现一把。
- 夜视仪支架的调整和头盔仰俯，在藏身处、靶场、战局里是同一份记录（记在那件装备上）：以前藏身处读的是靶场那份复制装备，靶场外找不到头盔，用的是默认值。
- 藏身处里镜头和战局里一样只由本 mod 控制：原版藏身处有一个镜头控制器（Cinemachine）每帧在本 mod 之后改一次镜头（视野、近远裁剪面），走动时把它关掉，回到俯瞰时还给它。
- 修复：藏身处里翻下夜视仪后，夜视仪外壳一直发黑，只有蹲下时偶尔被照亮，旁边手里的枪却是亮的，看起来像枪从外壳里透出来。两只眼睛画夜视仪的相机只看半米，可灯光是画灯的照射范围加上去的，人在范围里时要画的是几米外的那一面，被半米的远裁剪面裁掉，所以没有一盏灯照得到夜视仪；战局里主要靠游戏的环境光补光，看不出来，藏身处没有这种环境光就全黑。现在眼睛相机仍只画半米内的东西（性能不变），灯光按 100 米计算；战局里的灯（手电、路灯）现在也照得到夜视仪。
- 修复：镜片里有时露出没经过夜视处理的真实场景（两只眼睛画面交界的那一条、调前后距离后视线偏出出瞳的地方）。镜片后面是像增强管，看不到外面：现在镜片范围内只有夜视画面，画面不够的地方是暗的玻璃。
- “双眼近裁剪面”现在只管镜片里的成像，可以调到最小；眼睛画夜视仪外壳时最小按 0.5 毫米算（更小时灯光和阴影的深度不够精确，外壳会一闪一闪）。
- F12「01 镜头」里“前后”的默认值从 0.13 改为 0.115（已经调过的不受影响）。
- F12「08 人物显示」里“显示头部”默认改为关闭（头只投阴影；已经生成过设置文件的不受影响）。
- 人物总览和进图加载画面里的人物，夜视仪支架（升降、仰俯、前后）和头盔仰俯显示成你调过的样子，和身上的一样（只对调过的装备，不碰对局里的其他人）；夜视仪开着时目镜的光照在脸上，颜色是你在局内看到的荧光颜色，原版夜视仪自带的绿光关掉。
- 修复：F12 打开“显示头部”时，翻下的夜视仪上半部分看不见。两只眼睛的相机在头里面，自己头部模型的眼皮、眉毛就贴在它们前面几毫米，挡住了外壳；现在两只眼睛不画自己的头（影子照旧），主画面里的头照常显示。
- 修复：屏幕中间用来捡东西、开门的白点和实际指到的东西对不上。游戏从原版第一人称镜头的位置打这条“看向”的射线，本 mod 把镜头放在头部（瞄准时在瞄准眼）；现在射线从本 mod 的镜头穿过屏幕中心发出，捡物品、开门、开关、绊线等都按白点来。
- 修复：开着游戏自带的“屏幕空间反射”时，地面上有一片跟着视线走的黑影（中键扭头时更明显），金属表面的反光也很夸张。游戏的后处理在每帧开始渲染前就把反射要用的相机朝向定下来了，这一步比本 mod 把镜头放到头部还早，于是反射是按原版第一人称镜头的位置和朝向算的，画面却是按本 mod 的镜头画的。现在先放好镜头，再让后处理准备这一帧。（SSRSix 会替换掉游戏自带的反射，所以开着它时看不到这个问题。）
- 同一类问题：游戏的环境光把“室内遮挡”（屋檐下、建筑里天空照不到的地方）按原版第一人称镜头的位置和视野来画。现在本 mod 放好镜头后，按镜头真正的位置和视野重新画一遍；夜视仪的两只眼睛也一样。
- 夜视仪目镜成像不再每帧分配内存（头盔部件的渲染器、材质、细节层级只在装备变化时重新整理）。
- 修复：枪上没有一个瞄具明显在枪管上方时，以前会把枪的侧面当成上方（枪转 90°），现在保留默认的上方。

## 1.4.6：开枪的冲击更明显

- 物理后坐力里，枪托在肩窝里被顶住的硬度单独调软（身体其他部分不变，不会像弹簧一样晃）：一发 5.56 枪往后坐的距离从约 5 毫米加大到约 8 毫米，回正的快慢不变、也不回弹。
- F12「03 瞄准」新增“肩窝硬度”，0.1–1，默认 0.2；1 是以前的效果。
- 枪是沿视线退向眼睛的，按物理算的几毫米从眼睛看几乎看不出来。F12「03 瞄准」新增“后坐距离倍数”，1–8，默认 4：画面上枪往后坐的距离放大这么多倍（一发 5.56 大约 3 厘米），每一枪能看到枪往后一顶。只放大往后退的距离，不转动枪，枪口指向和子弹方向不变。
- F12「03 瞄准」新增“上跳倍数”，1–6，默认 3：开枪时枪口上跳和回正一起放大（一发 5.56 从约 0.3° 到约 1°），快慢不变，左右方向不变。子弹沿枪口射出，连射时散布也跟着变大。
- 手枪单独建模：没装抵肩枪托的手枪不再按“端步枪的上身”算，而是绕手腕翻、手臂沿前后缓冲，枪管比手腕高约 7 厘米。一发 9 毫米像挨了一记刺拳：约 36 毫秒猛地上跳到约 8°（实测双手持手枪 5–10°），然后马上收回，150 毫秒时已不到 1.5°，不来回摆；手臂往后缓冲约 2 厘米。以前只有约 0.3°。上跳倍数、后坐距离倍数对这种手枪不起作用，开枪时头也不跟着枪走（手枪不贴脸）。装了抵肩枪托的手枪仍按步枪算。
- 手枪的手腕更软、手臂更硬：手腕的弹簧软了约三成，阻尼稍低于临界，一发 9 毫米约 45 毫秒翻到约 9°，150 毫秒时回到 2° 以内，越过瞄准点最多几百分之一度，看不出回摆；手臂伸直锁住，往后缓冲从约 2 厘米减到约 1 厘米，约 20 毫秒就到头。左右方向的手腕也稍软一点。
- 手枪的重量算进去了：同样的手腕和手臂，越重的枪越难被推翻、推后（以上数字按 1 公斤的枪算）。手腕和手臂越接近活动范围的尽头越硬（翻到 20° 时硬一倍，后退 2 厘米时硬一倍），所以大口径不会翻到离谱：沙漠之鹰 .50 AE 一发（约 17 N·s）约 35 毫秒翻到约 30°，回来时不越过瞄准点；9 毫米几乎不受影响。
- 修复沙漠之鹰这类大口径手枪开枪时一会儿正常、一会儿手和枪完全不动：一发翻过约 57° 时会触发保护，把整个后坐模型清零，那一枪就停在原地。现在不会再翻到那里；就算到了，也只是停在活动范围的尽头，不再清零。
- F12「03 瞄准」新增“后坐力”，选开枪时用谁的后坐力：物理后坐力（默认，本 mod 的）、原版（游戏自己的）、Recoil Rework（别人的 mod SPTRecoilReworkLegacy，装了它才出现这一项）。那个 mod 自己没有开关，所以不选它时，本 mod 把它的改动全部撤下；选它时再原样装回去。局内可以随时切换；切到或切离 Recoil Rework 后，换一次枪才完全生效。它的服务端部分改了一些枪的后坐数值，这部分在这里关不掉，选“原版”时也带着。关掉本 mod 的总开关时，Recoil Rework 照常工作。
- 修复自己的一部分声音按“别人”的处理：游戏更新后，冲刺、停步、装备摩擦、搜刮、移动音量和衰减、受伤（骨折）、戴面罩时的呼吸、季节脚步层等声音的方法换了名字，本 mod 让它们按第一人称播放的处理一直没装上，这些声音被当成旁边另一个人发出的（有空间定位、遮挡、按距离衰减）。现在按新名字补上，和原版第一人称一样贴在耳边。冲刺时武器晃动的步频不受影响。
- 修复“幽灵后坐”：每一发里枪机（套筒）撞到后方、复进撞回前方的两下，以前按游戏里的射速排时间，手枪和半自动枪的射速数值很低，这两下被拉到开枪后约 60 和 170 毫秒，看起来像又打了两发。现在手枪的套筒循环固定 40 毫秒，步枪最多 80 毫秒，两下和开枪那一下融在一起。
- 瞄准开枪时头跟着枪走：脸贴着枪托，头跟着枪一起动，镜头的位置和方向随枪的后坐一起转，眼睛始终在瞄准线上，整个画面随每一枪跳起、再随回正落回来。子弹方向不受影响。以前画面不动，准星和枪在画面里跳，连射时瞄准线会跑到眼睛上面。
- 去掉了 F12「02 前庭平衡」里的“开枪时头偏转的眼球回正比例”“……回正时间（秒）”：瞄准开枪时头跟着枪走，用不到它们；腰射时头被枪托带偏，现在和上身后仰一样，由眼睛立刻完全抵消，画面不再先偏一下再慢慢回来。

## 1.4.5：F12 设置重新归类

- F12 里的设置按用途重新分组，组名前加编号固定顺序，每组里的条目也按固定顺序排列（以前没有指定顺序的条目按名字排，比较乱）：
  - 总开关、骨架（最上面，不分组）
  - 01 镜头：水平、垂直、前后、瞄准时移到瞄准眼、瞄准眼离中线、近裁剪面
  - 02 前庭平衡；03 瞄准；04–06 瞄准摆动（平时、屏息、没体力）；07 胸口抵肩
  - 08 人物显示：头部、头部仰俯、头部装备、面部装备、眼部装备、面罩滤镜
  - 09 头部动作：走路摇头、中键扭头的三项
  - 10 头盔：头部装备仰俯和它的两个快捷键
  - 11 夜视仪与热成像：画面来源、双眼镜头、目镜光晕、镜片反光、近处虚化、氚光亮度、PVS-14 左眼透明度
  - 12 夜视仪挂架：六个挂架快捷键
  - 13 鱼眼；14 镜头朝向（高级）
- 条目名字、说明和默认值都没有变。已经调过的值会自动搬到新的分组里，不用重新设置。

## 1.4.4：瞄准摆动的三组设置恢复

- 1.4.2 误删了“瞄准摆动-平时／屏息／没体力”三组设置（每组：摆动、跟随头部、呼吸），现在加回来，默认值和以前一样。只去掉“瞄准摆动”那一组（跟手延迟、后坐力上跳、后坐力传到胸腔、后坐力传到头部、物理后坐力）。

## 1.4.3：头盔帽檐不再缺一块

- 修复：在地图里，头盔帽檐靠近镜头的一截被切掉，透出后面的天空（藏身处没有这个问题）。原因是离镜头比“近裁剪面”还近的东西不画：游戏在地图里是 0.03 米，藏身处是 0.01 米，镜头贴着帽檐，地图里就切到了帽檐。
- F12「镜头位置」新增“近裁剪面（米）”，0.005–0.03，默认 0.01（和藏身处一样）：本模组摆放镜头时把主相机的近裁剪面设成这个值并保持不变（不会比游戏原来的更远），关掉本模组或进入自由镜头时还给游戏。

## 1.4.2：F12 设置整理

- 鱼眼的几项单独成组（“鱼眼”：启用、视野、弯曲、暗角、清晰度方式、清晰度补偿），骨架移到总开关下面。
- “瞄准摆动”那一组设置去掉，按原来的默认值固定：物理后坐力始终开着，跟手延迟 0.1 秒。（1.4.2 当时把“瞄准摆动-屏息/平时/没体力”三组也一起去掉了，1.4.4 已恢复。）
- 前庭平衡“开枪时头偏转的眼球回正时间”的范围改为 0.3–1 秒。
- 胸口抵肩“按住多久算按住”取到小数点后两位。
- 默认值调整：显示头部 开；开枪时头偏转的眼球回正比例 0.5、回正时间 0.3 秒；夜视画面来源 原版；目镜光晕、镜片反光 关；氚光亮度 0.6；按住多久算按住 0.15 秒；比开镜时低 0.05 米、偏右 0；倾斜 20 度；镜头位置前后 0.13 米。
- 从旧版本升级时，建议删掉 BepInEx/config/justachae.thirdpersoncamera.cfg 让它重新生成（鱼眼几项换了分组，旧的值不会带过来）。

## 1.4.1：藏身处里可以按 Esc 了

- 修复：开着本模组在藏身处走动时，Esc 没有反应（退不出靶场、关不掉区域界面、打不开菜单）。原因是游戏的藏身处只在第一人称视角下处理 Esc，其他视角一律吞掉这个键（那是给藏身处总览的自由镜头用的）；本模组在走动时把人物设成第三人称，Esc 就被吞了。现在走动时 Esc 按第一人称处理，藏身处总览的自由镜头仍和原版一样。

## 1.4.0：物理后坐力

- 原版后坐力（每发随机抽一个方向和力度）换成按物理算的后坐力。站立、蹲姿开枪时由本模组接管；卧姿、两脚架、固定武器、榴弹发射器仍是原版。AI 和其他玩家不受影响。
- 每发的推力（冲量）按这一发子弹算：弹头质量 × 初速（含枪管长度对初速的影响）＋ 火药燃气的动量（装药量由枪口动能估算，燃气速度取弹头的 1.75 倍）。5.56 约 5.6 N·s，和弹道摆实测的 5.5–6.1 N·s 相符。每发分三下：燃气、枪机撞到后方、枪机复进撞到前方（往前，枪口往下点一下），时间按这把枪的射速分配；栓动枪只有燃气那一下。
- 推力作用在“腰—肩窝—脖子”这套弹簧阻尼的身体上（7 个自由度）：上身绕腰后仰和偏转、枪在肩窝里后坐和转动、头被枪托（贴腮）带着转。人在约 0.2 秒后把枪往回拉，连发几发后越拉越稳；左右方向比上下难控制，枪整体往右上漂；每发的握持不完全一样，弹着点会随机散开，连射越久散得越开。参数来自几篇人—枪系统的研究，再按手感校准，单发和连射停火后都平滑回正、不回弹。
- 子弹沿枪口射出：下一发会受到上一发后坐的影响，连发时弹着点往右上散开。激光和光学瞄具里的画面也跟着枪走。
- 眼睛像真人一样反向转动：上身后仰的那部分立刻完全抵消，画面稳在目标上，看到的是枪和瞄具在跳；头被枪托带偏的那部分，眼睛随后才转回来、也转不回全部。F12「前庭平衡」里新增“开枪时头偏转的眼球回正比例”（默认 0.8）和“开枪时头偏转的眼球回正时间（秒）”（默认 0.08）。前庭平衡在开镜时也起作用了。
- 枪的总重按所有配件、弹匣相加，越重后坐越小。
- 枪口装置按游戏自己的枪口类型：制退类（brake）把它的后坐数值乘 8 从冲量里减，消音器乘 5，补偿类（conpensator）乘 8 从枪口上跳里减（往下压枪口）；从冲量里减掉的不超过火药燃气那一份的 1.5 倍。
- 枪托不改变冲量：后坐数值让肩窝更软、头被震得更轻；没有抵肩的部件（枪托折叠、只装缓冲管）时只靠手扛，枪绕握把翻，上跳大得多；没有枪托槽的枪（AUG、MDR、RFB、ASh-12 等无托或一体枪托）算作抵肩。前握把（后坐数值和人机工效）让人更压得住枪，左右方向更明显。后握把按人机工效 E：上下压枪力度 ×(1+0.03E)，枪托被拉进肩窝更紧 ×(1+0.02E)。其他配件的后坐数值目前不起作用。
- F12「瞄准摆动」新增“物理后坐力”开关，关掉就回到原版后坐和原来的三项后坐滑条。

## 1.3.0：鱼眼

- F12 最上面、总开关下面新增“鱼眼”“鱼眼视野”“鱼眼弯曲”“鱼眼暗角”。打开后画面像透过执法记录仪、运动相机那样的广角镜头看：视野更宽，直线往外弯，四角有镜头的暗角。
- “鱼眼视野”是屏幕左边缘到右边缘之间的角度，100 到 140 度，默认 120。游戏设置里的视野是上下方向的，75 在 16:9 屏幕上大约相当于这里的 107。
- “鱼眼弯曲”从 0 到 1：0 是同样视野的普通广角画面（中心不放大，边缘的东西拉得很大），1 是立体投影鱼眼（中间往外鼓）。默认 0.4，接近执法记录仪的感觉。“鱼眼暗角”让四角变暗，开大后露出镜筒的黑色圆边，默认 0.6。
- 做法：游戏相机先按普通（直线）透视画一张视野足够宽的画面，宽到鱼眼画面的四个角正好落在它的四个角上；然后在超分辨率（DLSS/FSR）放大之后，按 r = f·tan(kθ)/k 重新排布到屏幕上（k 从 1 的直线画面到 1/2 的立体投影，由弯曲决定）。边缘的景物都是真实画出来的，不是把原画面硬拉开。
- 作用在整个游戏画面上：瞄准时的瞄具和准星、头戴夜视仪和热成像的目镜都在同一张加宽的画面里画好，再和其他景物一起变形，不会错位，也不会因为瞄准或戴夜视仪而关掉。装了 BRNVG 时，目镜由 BRNVG 那一步放进画面，鱼眼就挪到那一步之后做。
- 鱼眼会把画面中心放大（120 度时默认弯曲约 1.3 倍，弯曲开满约 1.8 倍），中心会变软。“鱼眼清晰度方式”有两种：
  - 省性能（默认）：不提高渲染分辨率。被放大的地方用 Catmull-Rom 双三次插值读画面（比双线性锐利），被压缩的地方按每个屏幕像素覆盖的范围多点取平均。几乎没有额外开销，和一般游戏的鱼眼、执法记录仪效果做法相同。
  - 高清：由“鱼眼清晰度补偿”按更高的分辨率渲染，真正补回中心的细节：游戏 SSAA 阶段的画面缓冲（所有后处理都在里面接力，最后才画到屏幕上）放大到屏幕的同样倍数，相机也按同样倍数渲染更多像素（乘在游戏的超采样比例上；开了 DLSS/FSR 时乘在它们的渲染比例上，它们的输出也跟着变大，放大比例不变）。补满时中心每个屏幕像素都有自己的渲染像素，边缘则是多个渲染像素合成一个，也更干净。
- 代价：补满时渲染和后处理的像素是原来的“放大倍数的平方”（默认约 1.8 倍），帧数会明显下降；0 是不补，没有额外开销。界面（HUD）不受影响。
- 渲染倍数最多是屏幕的 1.5 倍（像素 2.25 倍）。视野 140、弯曲 1 时中心放大约 2.8 倍，不设上限的话 2560×1440 的画面要按 7168×4032 渲染，8 GB 显存会被占满，游戏一卡就是几秒；有了上限，这种设置下中心补不满，会略糊。8 GB 显卡配高画质贴图时显存本来就紧，建议把贴图画质调到中，或者把清晰度补偿调低。
- 游戏自己的视野设置没有被改动：每帧画完就还给游戏。

- 修复：枪上装着斜边热成像（T12W 之类）时，全息和红点的准星在 DLSS 下拖影。原来斜边热成像被当成 MP-155 Ultima 那种枪身上自带屏幕的瞄具，一直开着，游戏就一直登记着它的镜片，不再把准星放到超分之后画。现在斜边热成像只在侧过枪通过它瞄准时才打开；通过全息、红点瞄准时，MP-155 Ultima 那种枪身上的屏幕也不开，准星优先。和鱼眼无关。

## 1.2.1：代码整理，功能不变

- 原来 2273 行的 AimArms.cs 拆出几块相互独立的部分，各自一个文件、各管自己的状态：
  - `PoseMath.cs`：精确的小角度转动（TurnFromTo、Settled、Scale、Twist）和按枪的位移搬动一个骨骼；
  - `LimbIk.cs`：手臂和腿的两骨 IK；
  - `GrenadeSight.cs`：判断手里是不是 AGS-17（瞄具画面用游戏自己的）；
  - `LaserReplay.cs`：激光按每个相机重画；
  - `AimStamina.cs`：瞄准时的体力消耗；
  - `BodySkins.cs`：身体蒙皮的设置和上臂骨骼列表；
  - `AimPatches.cs`：这些部分要用的游戏方法补丁都在这里注册。
- 只是搬代码，没有改任何计算。唯一的行为差别：某个游戏方法找不到或者打补丁失败时，日志里会写出是哪一个，其他补丁照常装上（原来是不提示，第一个找不到时后面全部不装）。

## 1.2.0：第一人称骨架；头戴成像装备覆盖更多型号；开镜不再卡一下

### 骨架
- F12 最上面新增“骨架”：第三人称骨架（原来的样子）或第一人称骨架。第一人称骨架的身体动作用游戏原版的第一人称（没有呼吸起伏、跑步转向时头部翻滚，换枪、翻背包没有身体动作），晃得少，适合觉得第三人称骨架晕的玩家。镜头挂在头上、人物显示、瞄准等其他功能两种骨架一样，局内可以随时切换。
- 第一人称骨架下瞄准时，枪本身按原版第一人称的呼吸和手抖晃动，屏息时由原版减弱；手臂跟着身体动作的晃动仍由“摆动”滑条管，“跟随头部”照常，“呼吸”滑条不起作用。

### 瞄准
- 开镜到一半时枪会顿一下的问题修好了：瞄具对准视线用的 Unity 函数把 0.08 度以内的偏差当成零，偏差一超过这个门槛就一下子补上几个像素。现在按实际角度算。手臂 IK 和前庭平衡也换成了同样的算法。
- 手部的程序动画（弹簧、后坐力）每帧推进，不再只在物理更新的那帧推进；帧数高于 60 时枪不再隔一帧动一次。
- 开镜和退镜过渡时，枪在画面里的转动和位置走同一条平滑曲线。
- 瞄准时按 Q/E 探头，枪马上跟上，不再慢慢回正。
- 全息和红点的准星交给游戏自己的超分辨率（DLSS 等）在放大之后画，晃动时不留虚影；激光同样在放大之后画。

### 头戴式成像装备
- F12 里原来的夜视分组改名为“头戴式成像装备”。
- 目镜成像支持 GPNVG-18、PNV-10T、PNV-57E、Armasight N-15、AN/PVS-14（单筒）、模组物品 PVS-31A 和 T-7 热成像，其他型号仍是游戏原样的全屏滤镜。目镜以外是不带夜视的原样画面。
- 目镜的圆直接从模型量出来（每个圆过镜片外圈最外面的顶点）。
- 支架可调：腰射时按住 左Alt+= / 左Alt+- 升降，左Shift+= / 左Shift+- 仰俯，左Ctrl+= / 左Ctrl+- 前后；每个支架各自记住自己的位置。GPNVG-18 可以整体上翻到 15 度。
- 头盔可以单独往上抬（“头部装备仰俯”，0 到 5 度，腰射时按 = / -）。
- 目镜的光照到脸上和密封眼罩里（T-7 除外）；“目镜光晕”“镜片反光”可以关掉，“PVS-14 左眼透明度”可调。
- 红外光只在目镜里看得见，红外照到的地方不再闪烁。
- 藏起头盔时夜视仪仍会画出；设备在眼睛相机画它时保留自己的影子。
- 每局开始重新接管，上一局的设备不会残留。

### 其他
- 关掉总开关时，所有被接管的东西都还给游戏（包括切到自由镜头、一局结束）。
- 去掉“原版细腻手部”（手腕接缝有问题）。

## 1.1.0：双眼改回两台真实相机，加上眼睛的光学失焦

- 1.0.9 到 1.0.11 为了省两次场景渲染，用逐像素公式代替了两台眼睛相机，三个圆变成了贴在屏幕上的算出来的形状，不再是看到的真实模型。这条路不对，全部撤掉。
- 现在两台眼睛相机各自从眼睛的位置渲染完整场景（夜视仪、头盔照常画出），左半屏是左眼看到的原画面左半边，右半屏是右眼的右半边，在原版夜视滤镜所在的 SSAA 阶段放进画面。
- 眼睛对焦在远处，所以每只眼的画面再经过一层光学处理：
  - 离眼 30 厘米以内的前景（夜视仪外壳、眼罩、头盔边）按真实景深失焦：每一点散成一个圆斑，角直径是瞳孔直径除以它的距离，几厘米外的外壳会糊开很大一片，越近越糊。
  - 目镜里的像在无穷远，是清晰的。从同一只眼的位置另渲染一张“镜片透光图”：四片镜片各占一个通道，只算镜片通光口径以内、“8”字中缝各归一边、并且没被外壳和眼罩挡住的部分；这张图按镜片到眼睛的距离同样失焦，再乘上各自镜筒的视场光阑，把清晰的夜视画面叠上去。
  - 所以镜片边缘、“8”字接缝、外壳的遮挡全部来自真实模型，跟着夜视仪一起动。
- 每帧比平时多渲染两次完整场景（两只眼），另有一次夜视画面和两次很小的镜片透光图。
- 已编译通过，需进游戏验证。

## 1.0.11：目镜的圆重新跟着夜视仪动

- 1.0.10 按纯角度排布三个视场，圆只跟夜视仪的转动走，夜视仪相对镜头平移（走路颠簸、头部晃动）时圆在屏幕上不动，像一张遮罩。
- 现在三个视场的排布钉在中间镜片所在的平面上：每条视线先打到这个平面，再从“设计眼点”去看这个交点来决定落在哪个视场、哪条隔缝、哪圈暗边。设计眼点是夜视开启那一刻每只眼相对夜视仪的位置，之后跟着夜视仪走；镜头位置改动超过 3 厘米时重新记录。于是夜视仪平移、转动时圆跟着移动和转动，镜头离得更近时圆变大；起始位置上三个圆仍然紧挨着。圆里的夜视画面照旧按真实视线方向取，景物稳定，动的只是“窗口”。
- 已编译通过，需进游戏验证。

## 1.0.10：镜头贴近目镜时三个圆仍然相接；目镜以外显示原场景

- 1.0.9 按模型几何计算镜片平面，镜头离目镜近时，中间镜筒 40° 的视场和侧镜片之间留出空档，“8”字之间出现大块阴影。现实中眼睛贴着目镜也不会这样：每个目镜正对着眼睛，眼睛看到的是每个镜筒的整个视场。现在按角度分配：中间镜筒管正前方，侧镜筒管向外偏 26.8° 的那片视场，两者在两根轴的角平分线处交接；交接处的薄隔板按瞳孔模糊（离眼越近越宽、越淡，约压暗 15%）。中间镜片的边缘只在镜头离得够远、看得到它时才起作用。
- 每只眼只看自己那一侧的眼罩（中间镜片和相邻的侧镜片）。
- 目镜以外不再全黑：镜筒视场外先是一圈约 4° 的柔和暗边（目镜本身），再往外是不带夜视的原场景。双眼模式下夜视仪模型不画（它贴在眼前，对焦在远处的眼睛看不清它），离开双眼模式后照常画出。
- 已编译通过，离线模拟检查过近（2 厘米）和远（4.5 厘米）两种距离，需进游戏验证。

## 1.0.9：双眼画面不再有生硬的黑边

- 生硬的黑边来自夜视仪外壳、眼罩和头盔的轮廓：它们离眼睛只有几厘米，却被清清楚楚地画了出来。眼睛对焦在远处时，这些东西只是一片边缘柔和的黑。
- 双眼模式改为逐条视线计算：每只眼从自己的位置看原画面的那一半，每个像素沿视线穿过各镜片平面，算出镜片边缘按瞳孔宽度挡掉多少、“8”字两片镜片交界处各透过多少（各带自己镜筒的视场光阑），再按方向取夜视画面；镜片以外是黑的。在 SSAA 阶段一次完成，不再为两只眼各渲染一次场景，省掉两次整场景渲染。外壳的硬轮廓和屏幕中线的竖缝随之消失；目镜以外的裸眼景物不再显示。
- 已编译通过，离线模拟检查过三个圆和柔边，需进游戏验证。

## 1.0.8：双眼平移距离可调

- F12“夜视仪”新增“双眼平移比例”，默认 0.8：两个眼睛相机各自往外平移到原先距离的八成（1 是正好对准自己那一侧的中间镜片）。景物始终完整（画面按方向取用），平移只改变目镜的圆在画面里的位置和被镜片边缘挡掉多少。
- 已编译通过，需进游戏验证。

## 1.0.7：夜视画面交给 BRNVG；目镜边缘按瞳孔柔化

- 本模组只负责“成像”：画面从哪里看、落在哪个目镜、视场光阑在哪。夜视画面本身（荧光颜色、自动增益、噪点、光晕、雾化等）交给 BRNVG：把 BRNVG 的渲染器组件挂到本模组的画面相机上，按 BRNVG 给这台夜视仪的设置配置，只是镜片纹理全透、遮罩为空、不用分镜筒布局（目镜本身就是光圈）。不复制 BRNVG 的代码，运行时通过反射接入；目镜成像需要安装 BRNVG（软依赖，没装时整个模组照常运行，只是目镜成像不开）。原先自带的像增强管着色器和“目镜亮度”设置去掉。
- 目镜边缘和“8”字两片镜片的衔接处改为按瞳孔柔化：眼睛看远处时，贴近眼睛的边缘会在瞳孔那么宽的一条带子里逐渐挡住视线。镜片边缘在这条带子里渐暗；两片镜片交界处，瞳孔同时透过两片镜片看，各自带着自己镜筒的视场，两半在交界处数值一致，中间的薄隔壁再压暗一点。原先的硬切直线没有了。视场光阑边缘也稍放宽到 1.5°。
- F12“夜视仪”新增“瞳孔直径（毫米）”，默认 5，越大边缘越柔。
- 已编译通过，需进游戏验证。

## 1.0.6：左眼渲染左半边，右眼渲染右半边

- 1.0.5 的每个眼睛相机用的是以自己为中心的对称视角，左右两半各是一张缩窄的完整画面。现在两个相机都用原镜头的投影，左眼只取它的左半边、右眼只取右半边（离轴视锥），各自从自己的眼睛位置渲染，两半合起来就是原来的整个视野。
- 已编译通过，需进游戏验证。

## 1.0.5：双眼镜头改为左右分屏

- 1.0.4 的做法是把两只眼的画面按 70% 重叠拼成一张，不是想要的效果。现在改为两个真正的眼睛相机：各自横移到对准自己那一侧“8”字目镜的中间镜片，屏幕从中间分成两半，左半边是左眼相机的完整画面，右半边是右眼相机的完整画面，不重叠、不融合。
- 每个相机的上下视角和原镜头相同，左右视角按半个屏幕的宽度。两半在原版夜视滤镜所在的位置（SSAA 阶段，HDR，色调映射之前）放进画面，主镜头之后的后处理对两半都生效；主镜头本身不再挪动。
- 去掉“单眼画面宽度”设置。每帧多渲染两次整个场景（主镜头的画面目前仍照常渲染后被替换）。已编译通过，需进游戏验证。

## 1.0.4：夜视仪双眼镜头

- 目镜成像时，镜头在原地分成左右两个：各自沿镜头的右方向横移，对准自己那一侧“8”字目镜的中间镜片。主镜头当左眼，另一个镜头复制主镜头的设置渲染右眼。
- 两只眼的画面在原版夜视滤镜所在的位置合成（SSAA 阶段，HDR，色调映射之前；没有 SSAA 时用原版滤镜的命令缓冲）：左眼画面占屏幕左边，右眼占右边，中间重叠处取较亮的一方。两个中间镜片都在各自画面的正中，合成一个圆；两侧镜片各在一边，最终是三个圆连在一起。
- 夜视画面改为按整个屏幕渲染一次，两只眼共用（按视线方向取用）。
- F12“夜视仪”新增“双眼镜头”（默认打开）和“单眼画面宽度”（默认 0.7，即中间 40% 重叠）。镜头离夜视仪超过 15 厘米（例如自由镜头）时不分开。
- 右眼镜头没有主镜头上的后处理组件（抗锯齿、环境光遮蔽等），右半边的场景可能和左半边略有差别；每帧多渲染一次完整场景。已编译通过，需进游戏验证（右眼画面若上下颠倒，说明 SSAA 阶段的纹理方向与预想相反）。

## 1.0.3：目镜成像不再一闪一闪

- 自动增益原先每帧直接取画面最小一级 mip 的平均亮度，没有时间平滑；画面纹理又随目镜在屏幕上的范围按 64 像素一档频繁重建（前庭平衡让镜头相对头转动，范围每帧都在变），新纹理的 mip 未必已生成，增益就在最低和最高之间跳，画面一亮一暗。
- 现在把画面缩到 128×64 的小纹理，显式生成 mip 取平均亮度，再按 BRNVG 的 GPNVG-18 速度在两张 1×1 纹理之间做时间平滑：变亮时每秒 30、变暗时每秒 2。画面纹理只在太小或大出很多时才重建，并多留两成余量。
- 已编译通过，需进游戏验证。

## 1.0.2：头戴夜视仪的目镜成像（试验，默认关闭）

- F12 新增“夜视仪”分组：“目镜成像”开关（默认关闭）和“目镜亮度”。打开后，夜视画面不再铺满屏幕，而是只出现在夜视仪的目镜里，夜视仪模型照常画出；目镜以外是不带夜视的原样画面。BRNVG 或原版的全屏夜视滤镜在此期间跳过。目前只支持 GPNVG-18。
- 原理：夜视镜筒是 1 倍无焦系统，从眼睛穿过目镜任一点的视线，看到的就是同一方向的景物。所以从镜头位置渲染一张画面，近裁剪面斜切在夜视仪物镜前方（夜视仪、头盔、头部都不进画面），裁到四个目镜在屏幕上的范围，经过像增强管模型（光谱响应、自动增益、读出噪声和散粒噪声、颗粒、固定图案、闪烁、白色荧光）；每个目镜镜片按视线方向取这张画面，超出镜筒视场（半角 20°）的视线落在视场光阑上，只剩一点荧光。
- GPNVG-18 的几何从游戏模型里量出：中间两根镜筒朝正前方，两侧镜筒整体向外偏 26.8°；每个眼罩里两片镜片相距 26.5 毫米，通光半径 15.5 毫米，两片在中线处切开，形成“8”字和中间的细缝。
- 着色器在 `Unity/` 下的 Unity 2022.3.43f1 小项目里，`BuildShaders.Build` 打包成 `nightvision.bundle`，和 DLL 放在同一个文件夹。
- 画面里不画阴影，以节省开销。已编译通过，需进游戏验证。下一步是夜视开启时把镜头分成左右两个、各自对准一个“8”字目镜，再拼成完整画面。

## 1.0.1：可选的原版细腻手部和手表

- F12 的“人物”里新增“原版细腻手部”开关，默认关闭。打开后，自己的双手换成原版第一人称那套手部模型（例如 BEAR 默认手部约 15000 个顶点，而第三人称整件高领衫连手约 1600 个），手指细节完整；同时戴上原版第一人称的手表，表针照常走。
- 只换外观，不用原版的第一人称动作：原版本来就给每个人物加载了这套模型，只是第三人称时不画，并且蒙皮在单独的手部骨架上。现在把它按骨骼名蒙皮到第三人称骨架的同名骨骼上，动作完全由第三人称动画和本模组的手臂 IK 驱动。手表也从手部骨架移到第三人称骨架的同名骨骼（左前臂末端）上，位置不变。
- 袖子用身上衣服自己的：原版第一人称模型的袖子是另一份美术资源，和第三人称衣服的样式、长短、粗细都对不上。所以只保留它的手（按顶点在手掌、手指骨骼上的权重判断），第三人称上衣则去掉同样判断出的手部，两者在手腕处对接。两套模型在手腕处的分界基本重合。
- 穿脱护甲、胸挂、背包时上衣网格会换，去掉手部的副本随之更新。手部模型同时投射阴影。关掉开关或关闭新镜头时全部恢复原样。
- 已编译通过，需进游戏验证（重点看手腕接缝和手表位置）。

## 1.0.0：正式版

- 在 0.1.278 的基础上，反转 A 类（PU、PSO-1 系列）旧式镜片分划的移动方向：PageDown 加补偿时分划往上走，与新式分划组件路径一致。版本号定为 1.0.0。
- 所有设置的默认值改为作者实际使用的值：总开关默认打开，头部仰俯 17°，前庭平衡强度 0.7，平时的摆动 0.05、跟随头部 0.1，镜头垂直位置 0.05 米。已经保存过这些设置的玩家保持自己的值。
- 安装：把压缩包解压到 SPT 文件夹（`EscapeFromTarkov.exe` 所在的那一层），得到 `BepInEx/plugins/JustachaeThirdPersonCamera/JustachaeThirdPersonCamera.dll`；启动游戏即生效，可在 F12 里调整。

## 0.1.278：恢复前庭平衡的动态注视距离

- 撤销 0.1.277 的试验，恢复按视线射线测得的动态注视距离：镜头盯住视线上实际看到的东西，近处时连头的平移颠动也一并抵消。与 0.1.276 的前庭平衡行为相同。

## 0.1.276：光学密位调整范围改为 0 到 -4 mrad

- 所有 A、B 类瞄具的调整范围从 0 至 -3 mrad 放宽到 0 至 -4 mrad，方向与按键不变。回归检查同步改为 -4。

## 0.1.275：用过 AGS／固定机枪后，手里的枪不再和手臂脱节

- 原版在离开固定武器状态时，用人物创建时的视角恢复枪的程序动画模式（`Player.Init` 里的回调）。人物以第一人称创建、之后才由模组切到第三人称，于是离开 AGS 后程序动画变成第一人称模式：按第一人称把枪摆到镜头前、按 FOV 缩放胸腔，枪在第三人称骨架上脱离手臂乱飘。
- 给 `ProceduralWeaponAnimation.SetStrategy(EPointOfView)` 加前置补丁：新镜头打开、且是自己人物处于第三人称时，传入的视角改为当前的第三人称。
- 已经处在错误状态的对局，需要再上下一次固定武器，或重新进局。已编译通过，需进游戏验证。

## 0.1.274：架枪瞄准时画面不再上下颠倒

- 架枪（掩体或两脚架）瞄准时，镜头按瞄具骨骼确定朝向，其中“哪边朝上”取骨骼的 up 轴（名为 aim_camera 的骨骼取 forward 轴）。各瞄具骨骼的轴向并不统一：拆掉瞄具的莫辛，其铁瞄骨骼为 aim_camera，算出的上方实为下方，画面翻转 180°（诊断日志实测：架枪、开镜、头部锁定正常、镜头翻滚正好 180°）。
- 改为算出的上方若朝向地面就反过来：架枪瞄准的画面不会真正倒置，此规则适用于所有瞄具。原先只为固定机枪写的上下翻转特例随之删除。
- 已编译通过，需进游戏验证（含固定机枪）。

## 0.1.273：两脚架左右转动时左肘不再过度弯曲

- 架枪时转鼠标，游戏也会把“手与身体的夹角”交给身体动画，动画本身已把上身扭向枪的一部分。0.1.272 按人物根节点计算枪转了多少，等于把这部分又转了一次，上身转过头，左肩被带到左手附近，左肘弯曲过度。
- 改为按动画后的上身朝向（两肩连线的垂直方向）计算枪相对身体转了多少，只补动画没转到的部分。腰射和开镜都受影响，一并修正。
- 已编译通过，需进游戏验证。

## 0.1.272：两脚架／架枪腰射时身体跟着枪转

- 架枪但不开镜时，游戏只让枪绕架点左右转，身体留在原处，左右晃鼠标时枪和人脱节。现在记下架枪那一刻枪相对身体的水平朝向，之后枪转了多少，身体就绕同一个架点（两脚架或架枪的旋转中心）转多少，人始终在枪后面。
- 移动身体沿用开镜架枪的做法：骨盆承担位移和一半的水平转动，上身从腰部弯曲，双腿用 IK 保持双脚不动，双手保持握把。开镜时再由原有逻辑把头移到瞄具后。
- 已编译通过，需进游戏验证。

## 0.1.271：开镜时肩膀不再变形；架枪时骨盆和腿跟着动

- 开镜：原先把整条上臂连同枪平移到镜头前，上臂根部被拉出肩关节，一侧肩膀凸出、另一侧凹进。现在上臂留在肩关节，只把手移到枪被搬到的握把位置，由双骨 IK 弯肘去够；枪本身的位置和朝向不变。
- 架枪／两脚架：原先只移动腰以上，骨盆和腿不动，上身压进骨盆（肚子被挤没），左右转动时上下半身脱节。现在由骨盆承担位移和一半的水平转动，上身从腰部弯曲完成其余转动；双腿用双骨 IK（大腿、小腿、脚）让脚留在原地，膝盖弯曲来补；双手照旧回到握把。
- 手臂和腿共用同一套 IK；后坐力推胸腔时同样使用。腿的骨骼按名字（LCalf／LFoot、RCalf／RFoot）查找，找不到时退回旧做法。
- 已编译通过，需进游戏验证。

## 0.1.270：架枪瞄准和后坐力推胸腔时手臂不再扭曲

- 原因：架在掩体上或用两脚架瞄准时，模组把腰以上整段上身移到瞄具后方，同时把前臂和手掌钉在原处以保持握枪。上臂随肩膀移走而前臂不动，肘关节被拉开、扭曲。后坐力推胸腔时同样如此，幅度较小。
- 改为只记住双手握枪的位置和朝向；上身移动后，对每只手臂做双骨 IK（上臂和前臂，按余弦定理），让手回到原握把位置，肘部朝原来的一侧（随上身一起移动）自然弯曲。枪本身仍固定在原处。
- 手够不到时（上身移得过远），肘部伸直，手腕处对齐握把。
- 已编译通过，需进游戏验证。

## 0.1.269：光学密位调整范围改为 0 到 -3 mrad

- 所有 A、B 类瞄具的调整范围从 0 至 -50 mrad 缩小为 0 至 -3 mrad：PageDown 最多加 3 mrad 补偿，PageUp 回到 0，方向与按键不变。
- 3 mrad 约为 100 米归零时 7.62 mm 弹在 500 米左右的下坠，已覆盖游戏里的常见交战距离；原先 50 mrad 是实物瞄具可用上调量的数倍。
- 已在游戏里调过的补偿若超出新范围，下一次调整时会被限制到 -3。

## 0.1.268：ATACR 与 Mark 5HD 的密位刻度

- 游戏内实看分划：Nightforce ATACR 7-35x56 的分划标有“MOA”，刻度 10／20／30／40，为 MOA 版，每格 1/4 MOA（≈0.0727 mrad）。
- Leupold Mark 5HD 5-25x56（FDE）的分划刻度为 1–7 的密位，为 MIL 版，每格 0.1 mil（M5C3）。

## 0.1.267：光学密位按型号使用真实旋钮刻度

- 查到公开刻度的型号改用各自的每格角度（单位 mrad；1/4 MOA≈0.0727，1/2 MOA≈0.1454）：
  - 0.1：Hensoldt FF 4-16x56、March 3-24x42 FFP、DEON March-F 1-8x24 Shorty、S&B PM II 3-20x50／5-25x56（含黑色版）。
  - 0.2：EOTech Vudu 1-6x24（游戏内为 SR-1 MRAD 分划）、SIG TANGO6T 1-6x24。
  - 1/4 MOA：Leupold Mark 4 LR/T 6.5-20x50（M1）、Nightforce NXS 2.5-10x24（游戏内分划沿用 Burris 的 MOA 弹道分划）。
  - 1/2 MOA：Burris TAC30 1-4x24、Vortex Razor HD Gen II 1-6x24、NcSTAR ADO P4 3-9x42、ELCAN SpecterDR（两款）。
- 其余保持 0.05 mrad：Nightforce ATACR 与 Leupold Mark 5HD（实物有 MOA／MIL 两版，游戏内分划是网格模型，未能确认单位）、S&B PM II 1-8x24 及其黑色版与 Leupold Mark 4 MR/T 2.5-8x36（未查到可靠数值）、KMZ 1P59／1P69、各热成像（菜单数字归零，无公开每步数值）、PU 与 PSO-1 系列（实物高低为距离刻度鼓轮）。
- 资料多来自零售商规格页与评测，未逐款核对厂家说明书。

## 0.1.266：后坐力默认值

- 后坐力上跳默认 0.25（原 1），后坐力传到胸腔默认 2（原 0.5），后坐力传到头部默认 1（原 0.5）。跟手延迟仍为 0.1 秒。
- 只影响新的配置文件；已经保存过这几项的配置保持原值。

## 0.1.265：F12 去掉“新镜头”标题，走路摇头移到人物

- 总开关不再归在“新镜头”分组下，F12 里直接显示在插件名下方，没有分组标题（配置文件中位于 `[]` 段）。
- 走路摇头移到“人物”分组的最上面。
- 两项在旧位置保存过的值会在首次启动时自动迁移到新位置，迁移后旧条目从配置文件中删除。

## 0.1.264：精简前庭平衡设置

- F12 → 前庭平衡只保留三项，按此顺序：总开关、强度、扭转补偿（用 ConfigurationManager 的 Order 排序）。
- 注视距离始终按视线实际看到的东西动态取值；删除“动态注视距离”开关和固定的“注视距离（米）”。
- 动作时保留头部转向始终启用；删除其开关。
- 旧配置文件里这三项不再读取。

## 0.1.263：前庭平衡在动作时保留头部转向

- 新增 F12 → 前庭平衡 → 动作时保留头部转向（默认开）。第三人称动画在切枪、换弹、检查弹匣、打药、使用快捷物品、打开背包、搜刮、捡东西、开关门、开锁、破门、安放物品时会让头转去看手或包；原先“想看的方向”只取鼠标，这些转头被平衡抹掉。
- 动作期间，头相对鼠标方向的转动（经 0.15 秒平滑，去掉大部分走路抖动）并入想看的方向；动作开始和结束各用 0.25 秒过渡。
- 判断动作：背包打开、手上是药品或快捷使用物品、枪的手部动画层不在待机或正在过渡、身体处于搜刮／捡起／开关门／开锁／破门／接近交互／安放状态。
- 已编译通过，需进游戏验证。

## 0.1.262：前庭平衡总开关；光学密位设置不再出现在 F12

- 新增 F12 → 前庭平衡 → 总开关（默认开）。关闭后镜头完全按头部原样晃动，其余平衡设置保留但不起作用。
- 光学密位调节的五项设置（A／B 类开关、每格角度、按住每秒步数、画面平滑时间）不再出现在 F12 和配置文件中，改为代码内固定值：A、B 类都启用，每格 0.05 mrad，按住每秒 60 步，画面平滑 0.04 秒。PageUp／PageDown 的调节行为不变。旧配置文件里已有的这几项不再读取。
- 运行时诊断记录只存在于已删除的诊断分支，正式版不含任何调试输出。

## 0.1.261：扭转补偿；修正上下晃鼠标时头盔一顿一顿

- 新增 F12 → 前庭平衡 → 扭转补偿（默认 0.25）。头绕视线歪斜时，镜头反向扭回这个比例；人眼的反向扭转只有头部歪斜的约一到三成。0 为完全不管翻滚，探头的歪斜也按此比例减小，最终再乘强度。
- 修正：前庭平衡原先以最新的鼠标为“想看的方向”，而头骨（以及视野边缘的头盔）按上一帧移动更新的鼠标摆姿（0.1.257 已实测）。鼠标输入不均匀时，画面比头快一帧，头盔就相对画面一顿一顿。现在想看的方向改用骨骼实际摆姿的鼠标朝向（BTR 内仍用游戏自己的转向），画面与头保持同一帧，头盔只随真实的起伏移动。画面对鼠标的响应与平衡加入前（镜头直接挂头）相同。
- 已编译通过，需进游戏验证。

## 0.1.260：前庭平衡不再参与翻滚

- 前庭平衡只转偏航和俯仰。镜头绕视线的翻滚（歪斜）完全保持头的样子，走路每步的左右歪、探头的歪斜都原样保留。
- 平衡后的朝向改为“从镜头当前视线转到注视点的最短转动”，这种转动没有绕视线的成分；删除翻滚的两级平滑。
- 已编译通过，需进游戏验证。

## 0.1.259：前庭平衡的动态注视距离

- F12 → 前庭平衡 → 动态注视距离（默认开）。从稳定的眼睛位置沿玩家想看的方向射一条直线，用子弹判定命中的碰撞层（BallisticsCalculatorConstants.HitMask：地形、高精度碰撞体、透明碰撞体、水、尸体、身体部位）找到第一个被看到的东西，用它的距离作注视距离。自己的身体部位碰撞体和自己身上的物体不算。
- 范围 0.5–100 米，什么都没看到时按 100 米。距离按 1／距离做 0.15 秒平滑，像眼睛重新对焦，视线扫过墙角时注视点不会一下跳到远处。
- 视线是直线，不用子弹下坠：眼睛看到的是光线，弹道下坠与注视无关。每帧一次射线检测，只在平衡起作用时进行。
- 关闭后沿用固定的“注视距离（米）”。已编译通过，需进游戏验证。

## 0.1.258：前庭平衡

- 新增 F12 → 前庭平衡。模仿内耳前庭带动眼球：镜头位置仍挂在头上不动，只转镜头，让它一直对准“玩家想看的方向”这条直线上的一点，抵消走路、跑步时头的转动、歪斜和上下左右的晃动。
- 想看的方向＝Player.HandsRotation（鼠标的偏航和俯仰，BTR 内沿用游戏自己的转向）再叠加中键自由看（与脖子上转头用同一个转动）。注视点＝稳定的眼睛位置沿这条线向前“注视距离”米；稳定眼位是镜头相对人物根节点的位置（按身体朝向）经两级 0.25 秒平滑，去掉每一步的起伏而保留蹲起等慢变化。
- 头部翻滚同样两级平滑后保留慢的部分，探头的歪斜不会被拉平；走路每步的左右歪会被抵消。后坐力在平衡之后才推到镜头上，冲击感保留。
- 开镜、架枪、固定武器、翻越、攀爬、BTR 时在 0.2 秒内淡出，交回原有逻辑（开镜仍由“跟随头部”控制）。
- 设置：强度（默认 0.8，0 为原样，1 为完全平衡）；注视距离（默认 5 米，0.5–100 米，越近抵消头部位移时转得越多，越远越接近只抵消转动）。
- 已编译通过，需进游戏调手感。

## 0.1.257：身体骨骼按上一帧的鼠标对齐（修正 0.1.256）

- 诊断记录（藏身处，摆动全部 100%，约 4000 帧）表明：鼠标每帧的转动量并不均匀，每隔 8–12 帧会有一帧多出 1.5–2 倍；每次出现，Weapon_Root_Third 都正好晚一帧才跟上。实测它相对当前鼠标的帧间转动，与“鼠标转动量的帧间变化”相关系数 0.992、比值 1.00，即身体骨骼摆姿用的是上一帧移动更新交给动画的鼠标。
- 0.1.256 把摆姿鼠标当成了这一帧的值，晚的这一帧被当作快的晃动；摆动调到 100% 时全部保留，开镜晃鼠标就一顿一顿。现在改为使用上一帧移动更新时记录的鼠标；没有连续记录时沿用旧的“上一帧鼠标”假设。
- 鼠标抹匀不恢复。已编译通过，需进游戏确认。

## 0.1.256：去掉鼠标抹匀，改为按实际摆姿用的鼠标对齐

- 删除“鼠标抹匀（秒）”设置以及拦截 Player.Rotate、在插件 Update 里分批放出鼠标的代码。鼠标输入按原版直接交给游戏，不再多出约 0.05 秒的延迟。
- 枪抖的根源推测为时序：身体动画按移动更新时的鼠标朝向摆姿（Aim_angle／DeltaRotation 在 MovementContext 的移动更新里写入），而鼠标输入可能在这之前或之后到达。原代码固定假设“身体用的是上一帧的鼠标”，与实际顺序不符时，每帧会差一帧的鼠标转动量。
- 现在在 Player.MovementUpdate 之后记录这一帧摆姿实际用的鼠标朝向，瞄准摆放和头部转动都以它为准；没有记录时沿用原来的假设。
- 已编译通过，尚未进游戏验证；需实测开镜快速转动时枪是否仍抖。

## 0.1.255：瞄准视野改为不生效，不再事后压回

- 原版瞄准缩视野用的是两个常量：铁瞄为“游戏视野 − AimDeltaFov(15)”，光学为“OpticsFov(35)”。常量在编译时已直接写进调用处，无法改字段，因此在计算瞄准视野的三处（ProceduralWeaponAnimation.OnAimOrPoseChanged、OnFovChange、Player.Look）把这两个数换掉：总开关打开时铁瞄减 0、光学用游戏视野；关闭时仍是原版数值。只替换 IsOptic 判断到 SetFov 调用之间的数，Player.Look 里其他的 15 不动。
- 删除每帧在 PreCull／PreRender 把主镜头视野写回设置值的代码，以及 CameraManager.SetFov 的强制改写。游戏和其他模组对视野的其他改动（如部分健康效果）不再被覆盖。
- 新镜头接管时把视野设回游戏设置一次，防止接管前第一人称瞄准或冲刺的视野残留。
- 不包含 0.1.254 的莫辛眼距修正；PgUp／PgDn 密位调节保留。已编译通过，尚未进游戏验证。

## 0.1.253：反转密位实际移动方向

- 按用户实测反馈，反转A类分划纹理偏移及分划投影、B类镜内场景投影的符号。PageDown仍从0调向-50，PageUp仍返回0，但实际画面／分划移动方向与0.1.252相反。
- 范围、步长、按住连调和平滑设置不变，不引入调试、距离计算或骨架改动。

## 0.1.252：仅保留单向密位调节，移除全部调试模块

- 删除交点与距离求解、近远读数、黄线／紫线／红终点、侧视面板、探针记录、诊断面板、测试总开关及回放工具。安装包只包含插件DLL，不包含调试组件。
- A/B类范围固定为初始位置0至-50 mrad：PgDown向下，PgUp只能返回初始位置；不能高于0或低于-50。每步沿用现有配置（默认0.05 mrad），按住连调和平滑过渡保留，旧上下限配置不再读取。
- 保留两个KMZ的B类分类和已有个人设置。AimArms.cs与0.1.228一致；主镜头骨架更新核心不变，仅接入密位渲染。默认前后距离快捷键仍为Equals／Minus。
- 已通过编译及7项调节边界检查。历史调试代码可从Git历史找回，不在当前插件中加载。

## 0.1.251：KMZ 1P59／1P69 接入B类

- 按用户指定，将KMZ 1P59和1P69 3–10×加入B类名单。PageUp／PageDown上下调节镜内画面，分划保持原位置；复用现有平滑、按住连调、距离估算及默认关闭的测试总开关。
- 已核对本地物品ID及瞄准通道数据：两者各有一个瞄准通道，覆盖其3×／10×模式。此处采用统一B类行为，不声称还原实物的倍率／测距／瞄准角联动机构，最终画面需进游戏验证。

## 0.1.250：总开关关闭时隐藏全部测试提示框

- 左侧密位数值和右侧近／远交点读数也受测试总开关控制。总开关默认关闭时不显示这两个提示框；密位调节本身继续生效。

## 0.1.249：默认关闭的统一测试开关与B类测试

- F12 → 光学密位测试 → 测试总开关，默认关闭。统一控制侧视面板、渲染诊断面板、黄色弹道及理论延长、红色终点、紫色射线、绿色交点和双探针记录。旧版显示预测弹道／显示瞄准基准／双探针独立开关不再绑定，已有旧配置值不会绕过总开关。
- 关闭或切换时立即清空命令缓冲区和采样缓存、关闭记录文件；重新开启时使用新采样。密位调节、当前调节量提示和独立近远距离读数仍由原功能控制。
- A类与现有28款B类（含合并的C/D）都走同一测试开关。B类在当前分划画面坐标反投影调节后的镜内场景投影，生成从镜内观察原点出发的射线；不再依赖可能位于摄像头后方的分划网格位置。独立距离设置提供B类分划中心X/Y，默认(0.5,0.5)，非居中型号仍需校准。
- B类探针标记的瞄准点是射线上1米处的绘图辅助点，不声称是实体分划的三维位置；该长度不参与方向或交点定义。增加B类零位、调节方向、观察原点固定以及中心／非中心画面投影往返检查。

## 0.1.248：使用本帧最终观察姿态，识别手动渲染的镜内画面

- 0.1.247实测日志显示镜内先渲染时，读取主Camera的姿态仍是游戏覆盖前的位置，与分划点存在约24厘米横向差，导致零密位射线严重倾斜。旧式分划现在直接取NewCameraSwitch本帧计算并将在主视野应用的最终观察位置／朝向；若本帧未准备完成则暂停求交，不读取旧位置作替代。
- 主视野遮罩不再用Camera.enabled判断镜内画面是否存在。改用实际镜内pre-render帧号，兼容手动渲染摄像头。镜片投影不可用时只保留镜内绘制，暂时抑制主视野叠画，避免泄漏第二条线；探针记录suppressed状态。
- 以上是对计算时序和遮罩判断的修正，编译与离线检查不能代替实际截图验收。原生轴零位标定／分划尖端像素识别的限制仍与0.1.247相同。

## 0.1.247：从观察镜头穿过分划点求射线

- 撤销A类紫线的平行移动。旧式PU／PSO使用主观察镜头的视图原点，以原生瞄准轴与实际虚拟分划平面的交点标定零位，再叠加分划纹理的实际位移；紫线方向由“当前分划点减观察位置”归一化得到。观察位置不随密位移动，分划移动时射线绕它转动。
- 独立镜内分划使用镜内观察原点及分划平面；B类把镜内场景投影变化换算到当前瞄准点。点位于观察镜头后方、与观察位置重合、或平面无法求交时明确报错，不生成反向或任意长度的替代射线。
- 原生节点仅用于零位标定，不再充当射线起点。零位仍基于用户选定的原生轴，未声称已经逐镜识别纹理十字／尖端像素。旧式纹理位移仍使用已核对中央UV映射，极端偏移需实机验证。
- 探针新增观察镜头ID／来源、零位分划点及当前分划点，紫色点标记当前分划点。近远交点显示和黄线计算保留。几何回归覆盖观察点固定、射线穿过当前分划点、眼距比例和错误点位拒绝。

## 0.1.246：密位调整双探针和侧视回放

- F12 → 密位双探针：默认开启记录与侧视窗口。瞄准并调整密位后自动记录2秒，长按连续延长记录窗口。黄线与紫线分别采样，保留实际帧号及阶段，不把不同帧伪装成同步结果。仅观测已有计算，不改发射向量或密位逻辑。
- 黄线探针记录实体枪口、校正后的预测起点／方向、碰撞截断路径、主视野／镜内相机矩阵；紫线探针记录原生轴、调节后射线、理论路径、所有垂直候选、横向偏差和三维有效交点。主视野遮罩是否生效及屏幕矩形也单独记录。
- 游戏左下显示侧视窗口：横向前进距离、纵向高度均标真实米数，横纵比例独立缩放。侧视重合不等于三维相交。近远读数改在右侧独立区域绘制，并记录失败原因，便于排查缺失读数。
- 记录保存在 `BepInEx/ballistic-probes/probe-*.jsonl`，每次调整期间至多每秒10组坐标快照；单次进程最多12000条或64MiB。默认记录仅在调整后2秒内写文件，可在F12关闭。`BepInEx/ballistic-probes/viewer.html` 可加载记录、拖动时间并分别回放镜内／主视野探针。没有真实记录时不生成演示数据。
- 本版提供诊断证据链；不声称旧版镜内重复线或分划对齐已经由实际游戏验证修好。下一步应根据实测文件判断相机、遮罩和求交的具体错误。

## 0.1.245：镜内重复叠画裁剪和双交点距离

- 主视野GUI线段在当前光学镜片的屏幕投影包围区域内裁掉，镜内仅保留光学摄像头的绘制。包围区域根据镜片网格及旧式着色器遮罩缩放／偏移计算，采用保守矩形，因此镜框附近也可能少一小段主视野调试线。此裁剪用于所有调试线和标记，防止黄线、紫线及叉号重复叠画。
- 紫线对应的世界射线仍是唯一距离计算基准，不把主摄像头的屏幕线反推为瞄准方向。右下角同时显示近、远交点；各自小于50米时显示 `< 50 m`，只有一个交点时另一栏显示 `—`。镜内保留全部有效交点的绿色叉号。
- 增加穿过镜片、完全位于镜片内／外、离开镜片的裁剪回归，以及双交点、单交点和无交点显示检查。实际镜片边界和最终画面仍需进局验证。

## 0.1.244：以紫色原生节点轴为瞄准基准

- 移除青色相机中心估算线；紫线零位使用游戏原生瞄准节点位置／轴向，绿叉及右下角距离都使用当前紫线。
- A类保持轴向不变，以实际分划纹理UV平移量、材质缩放和网格UV方向换算世界位移。PU／PSO原生网格不可CPU读取时，使用从SPT 4.1.6原资源中央UV三角形提取的数据，并核对型号、网格名、顶点数和尺寸；不另设毫米／mrad比例。该换算是中央区域的局部映射，未自动识别尖端像素，极端偏移处与最终着色画面的吻合仍需进局确认。
- B类也使用原生节点零位，计入现有镜内场景投影带来的方向差。保留原有A/B调节手感、黄线弹道、红色终点以及近交点／50米显示规则。旧基准X/Y设置不再参与计算。
- 离线验证包括平移方向、轴向保持平行、屏幕位移换算与原生四款A类网格回退；不把离线计算通过当成实机画面对齐已确认。

## 0.1.243：主视野弹道投影修正

- 移除0.1.242新增的SSAA最终合成补画；主视野改为用主相机将世界坐标直接投影到屏幕，裁剪相机背后及屏幕外的线段。镜内仍使用光学相机绘制。
- 主视野绘制前重新采样当前骨架姿态，弹道和距离估算都从实体枪口Original.position读取位置，避免BifacialTransform缓存位置与可见枪口不同步。
- 保留实际发射向量的预测校正、黄色轨迹、红色终点及A/B类密位调节。编译通过；镜头转动时与枪口、背景的对齐仍需游戏内验证。

## 0.1.242：瞄准基准／交点可视化和主视野弹道

- F12 → 等效归零距离 → 显示瞄准基准与交点，默认开启，需要同时启用弹道调试。青色射线是当前估算算法实际使用的基准，绿色叉标出其全部有效交点，主读数仍选近交点。
- 紫色点和线是当前游戏SightNBone.Bone的原生节点位置／轴向（沿插件持枪对齐使用的节点轴定义）；紫叉为该轴与理论弹道的有效交点。明确与青色估算射线区分，不声称它已经对应分划纹理尖端。
- 黄色实线及红色首次碰撞终点保留。瞄准基准调试开启时，用黄色虚线延伸忽略碰撞的理论弹道，方便观察墙后远交点；这不表示子弹可以穿过墙。
- 射线默认绘制至50000米模拟无限延长，可在弹道调试里调节；实际可见部分受相机远裁剪限制，交点仍只计算至既有最大距离／20秒。
- 在SSAAPropagator最终合成结果中补画主视野的世界空间线条，保留镜内绘制；避免仅在镜内看到黄线。绘制只读世界坐标，不改枪口与弹道。
- 编译检查通过。世界视野可见性、原生节点轴与估算射线的对应仍需进局观察；正对射线时会投影成点，可中键侧看辅助检查。

## 0.1.241：距离改取近交点

- 按要求，等效归零距离改为取最近的有效交点。即使远交点超过50米，只要近交点小于50米也显示 `< 50 m`；无有效交点仍显示 `—`。

## 0.1.240：等效归零距离试验读数

- F12 → 等效归零距离 → 显示估算距离，默认开启。瞄准已接管的A/B类瞄具时，在右下角单独显示，不替换原版归零档位。
- 用当前弹药、初速系数、枪口位置／方向及G1阻力、重力积分理论弹道，与计入A/B类调节量的三维瞄准射线求交；忽略场景碰撞，与黄线是否启用无关。
- 优先显示有效远交点，≥50米显示一位小数；<50米显示 `< 50 m`；范围内无交点或横向未重合显示 `—`。默认计算至2000米／20秒，横向容差0.1mrad，可配置。
- 首版以原版画面中心为初始瞄准点，未自动识别逐镜的尖柱／尖角，显示为“估算”。F12基准X/Y可手动校准；不把小数位当成真实精度。
- 合成强制偏移测试开启时显示无效读数。已通过本地程序集编译及交点插值、双交点、50米阈值、横向不重合等离线回归；实际弹着需进局验收。

## 0.1.239：旧式A类直接平移分划纹理

- 0.1.238日志证明新材质已提交且21mrad对应材质参数已改变，但用户画面仍无变化；不能据此认定旧式着色器几何参数方案有效。
- 改为只平移原始_MarkTex的透明图层，保留_Shifts、_Scales、镜片网格、遮罩与背景。纹理副本采用Clamp避免重复图案，静止时不重复Blit，释放时还原原始材质及属性块。
- Renderer每材质槽属性块和SSAA合成缓存同时绑定分划纹理副本，日志legacy.texture记录实际UV偏移。
- 同版本Unity/D3D11对原始PU分划纹理做GPU离屏测试：0/+0.03/-0.03 UV的alpha重心Y分别为823.124、866.590、779.099像素，上下平移方向及可见像素变化通过。原完整着色器离屏重建未得到有效分划图像，故该测试只验证纹理平移，不代表整局合成已验证。
- 最终PU/PSO画面仍需游戏内验收；保留B类和黄线／红色终点。

## 0.1.238：旧式分划接入SSAA合成缓存

- 实际日志确认PU/PSO已收到角度且_Shifts.x写入成功，但SSAAPropagator缓存的_opticLensMaterial仍引用原材质，旧版只替换Renderer材质未影响最终合成命令。
- 在匹配当前瞄具LensRenderer的FillCommandBuffer前暂时替换缓存材质，让DrawRenderer录入当前分划副本；命令构建后恢复原缓存引用。不改其他武器、瞄具、背景或弹道。
- 新增legacy.ssaa.bind日志，记录Renderer、旧材质、实际提交绘制材质的实例ID和shift，便于核对最终绘制路径。
- 已编译；实际画面位移仍需进局确认。

## 0.1.237：PU旧式分划材质支持

- 实际运行日志确认PU已收到1mrad角度，镜内场景保持不动；资源检查确认PU的ScopeData.Reticle为空，分划来自镜片CW FX/OpticSight材质的_MarkTex，因此0.1.236的独立分划命令不会画出它。
- 为无OpticRetrice的A类瞄具增加旧式材质路径：复制当前镜片的分划材质，只改_Shifts.x，保持_Shifts.y遮罩、_Scales及原纹理不变。退出插件或切换路径时恢复原材质并销毁副本。
- 使用本地着色器DXBC反汇编确认分划顶点使用_Shifts.x/_Scales.x，遮罩使用_Shifts.y/_Scales.y；按投影差分换算调节方向与步长。保留B类和黄线／红色终点。
- 编译通过。PU及其他旧式分划的最终垂直方向、幅度和形状仍需游戏内确认；日志legacy.mark记录实际材质参数及换算导数。

## 0.1.236：恢复红色预测终点

- 在黄色轨迹终点恢复红色十字，表示首次碰撞或预测上限的位置。与黄线共用世界坐标与场景投影。继续不显示青色枪口线和弹道文字面板。

## 0.1.235：黄色弹道与A类分划

- 弹道调试只保留黄色预测曲线，移除青色枪口线、红色终点和弹道文字面板。
- 黄线改用场景后处理前的命令缓冲区绘制，使用场景投影；不使用A类分划投影，也不在图像处理完成后依赖可能已重置的投影绘制。禁用／换手时清除旧线，卸载时移除命令缓冲区与资源。
- 预测发射向量按插件姿态修正→原版枪口长度退让→原版FOV/RibcageScale修正顺序计算，不改写实际射击。诊断日志 trajectory.world 记录世界起点、方向及终点供对照；仍不模拟随机散布、跳弹与穿透。
- A类明确接入PU 3.5x、PSO-1、PSO-1M2、PSO-1M2-1。场景投影不变，只偏移分划绘制投影，不移动／旋转／缩放分划模型，背景与黄线不受A类角度影响。
- A类共享0.05mrad单步、60步/秒连调、0.04秒平滑，可在F12单独禁用；PageUp分划上移、PageDown下移。B类控制保持原流程。
- 已使用本地客户端程序集编译；A类分划形状、黄线与实弹的最终吻合仍需进局验证。

## 0.1.234：细步长、按住连调与平滑过渡

- 默认步长0.05mrad；PageUp/PageDown可按住，立即单步后延迟0.15秒开始每秒60步连续调整。F12可调整每秒步数。
- 画面按0.04秒时间常数平滑追随目标调节量，F12可设0关闭平滑；诊断强制20%偏移仍独立生效。
- 同帧输入去重，避免原版归零命令和按住逻辑重复计数。连调按时间累计以适应不同帧率，镜头多次渲染不重复平滑。
- 编译通过，检查30/60/144fps下连调计数与平滑收敛；游戏内效果待验证。

## 0.1.233：镜内相机运行时诊断

- F12 → 光学密位诊断 → 记录镜内渲染流程，默认开启；只在瞄准时记录。`BepInEx/LogOutput.log` 中搜索 `[OpticDiag]`。
- 记录物理PageUp/PageDown、游戏TranslateCommand、接管或回退及最终mrad；记录相机实例ID、管理器相机ID、RenderTexture ID/尺寸、FOV、当前瞄具模板、完整视图/投影矩阵。
- 取样点包括全局preCull/preRender/postRender、PostProcessLayer.OnPreCull前后、密位修改前后、分划命令重建及恢复前。相同相机与阶段限每秒一条，活动相机清单每5秒一次。
- F12 → 光学密位诊断 → 强制镜内画面上移测试（默认关闭）：绕过型号和密位数值，在骨架镜头开启且瞄准时将管理器镜内相机场景上移画面高度20%。用于验证实际出画面路径，测试完关闭。
- 此版本用于收集运行时证据，未声称已解决之前的画面无变化问题。编译通过；下一步需在游戏中测试并检查各阶段日志。

## 0.1.232：修正B类场景／分划绘制及输入接管

- 撤销0.1.231中旋转镜内相机和搬动分划对象的方式。现在只偏移场景投影的垂直中心；分划命令缓冲区使用原始投影及游戏原有的 `_NonJitteredProj`、`_Scale` 参数，分划对象的位置、朝向、大小不变。
- 在输入翻译层接管归零命令，阻止先生成／应用已改变原版归零档位的ScopeState数组；原来的动画层拦截保留为回退。
- 放宽瞄具识别，不再要求当前SightNBone上直接缓存的光学组件必须等于镜内相机管理器的活动组件；沿骨骼父子节点解析，覆盖不同装配方式。
- 保留28模板白名单、0.1mrad步长、Equals/Minus距离调整。已编译，仍需游戏内固定倍率验证Hensoldt和Vudu的场景位移、分划不变及切镜恢复。

## 0.1.231：B类镜内画面角度调节

- 瞄准前后距离默认改为 Equals 调远、Minus 调近。现有自定义键位保留。
- F12 → 光学密位：默认开启。在骨架镜头开启且瞄准白名单瞄具时，接管原版归零上下命令（默认 PageUp/PageDown），不同时切换原版距离档位。关闭此功能或骨架镜头时恢复原版命令。
- 按此前分类，B类、SpecterDR两种颜色（C类）、REAP-IR/FLIR/Zeus/ECHO1/Shakhin/T12W/Ultima（D类）共28个物品模板统一按B类效果处理。PU、PSO与未确认型号不接管；组合瞄具的备用瞄准通道不接管。
- PageUp 让背景向上移动，PageDown 向下；通过镜内相机视角偏转实现，原版单独绘制的分划随相机携带以保持原屏幕位置，渲染完成后恢复。倍率变化保持相同角度，镜外主相机和真实子弹参数不直接修改。
- 默认每格0.1 mrad、范围±30 mrad，均可在F12调整。这是首版统一步长／范围，不代表已核实的现实旋钮参数。按瞄具实例与通道独立保存于内存，退出游戏后归零；保留当前原版归零作为基准。状态显示可在F12关闭。
- 已用本地客户端程序集编译；镜内背景方向、分划稳定、热成像屏幕、切镜和实际瞄准效果仍需游戏内逐类验收。

## 0.1.230：逐帧弹道预览

- 去掉20Hz定时刷新，改为每个渲染帧在骨架／镜头渲染准备完成后读取枪口姿态并预测；主镜头和镜内相机共用同帧结果，不复用上一帧轨迹。
- 关闭时不计算轨迹。调试状态栏标注“逐帧”。尚需游戏内验证跟随与性能。

## 0.1.229：弹道调试预览

- F12 → 弹道调试 → 显示预测弹道，默认关闭；独立于骨架镜头总开关，可比较开启和关闭骨架镜头时的结果。
- 黄色表示按当前弹药、武器初速系数、重力和 G1 阻力计算的预测轨迹；青色表示枪口初始方向直线；红色十字表示预测终点（首次碰撞或模拟上限）。状态栏注明终点原因。
- 每秒更新20次，默认最大路径1000米，可设50～2000米，最长模拟20秒。主镜头和光学镜内相机分别绘制，线条作为调试叠加显示。
- 不修改真实射击；不模拟随机散布、穿透、跳弹、移动目标未来位置。复用已有榴弹预测公式，尚需游戏内对照实际弹着验证，不能视为精确命中保证。
- 已使用本地客户端程序集编译；游戏内可见性、镜内绘制与弹着吻合程度需要实际进局验收。

## 0.1.228：铁瞄校准

- 铁瞄使用当前武器装配中层级最深、仍然显示的 `mod_align_front` / `mod_align_rear` 标记确定瞄准线，支持集成照门和独立配件。换装后重新收集标记，折叠后不使用隐藏的标记。
- 持枪对齐和架枪时的眼位使用同一条瞄准线，保留瞄准平面控制的前后距离，不再只对齐单个瞄准节点。
- 仅在原版当前瞄具允许铁瞄校准时启用。光学瞄具及不允许此校准的瞄具沿用原有流程；缺少有效前后标记时回退到原有瞄准节点。
- 物理铁瞄方向已包含前后瞄具的倾角，不重复应用原版缓存的铁瞄倾角。
- 已通过 SPT 4.1.6 客户端引用编译、Unity 2022.3 标记选择/折叠/换装/回退测试，以及 10 组真实资源装配的共线检查。离线检查不能替代最终游戏内动画与镜头验收。

## 安装

1. 把压缩包解压到 SPT 文件夹（`EscapeFromTarkov.exe` 所在的那一层）。解压后文件在：
   `BepInEx/plugins/JustachaeThirdPersonCamera/JustachaeThirdPersonCamera.dll` 和同一文件夹里的 `nightvision.bundle`
2. 启动游戏，按 F12 打开设置，插件名下方的 **总开关** 默认已打开，装好即生效。
3. 设置保存在 `BepInEx/config/justachae.thirdpersoncamera.cfg`。

只改客户端，不需要服务端模组。

## 做了什么改动

### 镜头和骨架

- 自己的人物改用第三人称的骨架和动画，游戏镜头每帧按头骨的位置和朝向摆放。看出去仍是第一人称，但身体、手臂和枪的动作都是第三人称那一套。
- 也可以在 F12 的“骨架”里选第一人称骨架：身体动作换成原版第一人称的，其他一样。
- 镜头相对头骨的朝向和位置可以在 F12 里微调。视野角度沿用游戏设置里的 FOV。
- 走路和跑步时头的左右摆动可以压小（“走路摇头”），站着不动和中键扭头不受影响。
- 第三人称下游戏会因为“看不到自己的身体”而停掉枪和手臂的程序动画，抬头跑步时枪会闪。现在自己的人物始终按看得见处理。
- 进藏身处前的俯瞰和健身房使用游戏原版的自由镜头，这时模组不接管；走进藏身处后照常接管。
- 关掉总开关会恢复第一人称和所有被改过的显示。

### 瞄准

- 瞄准时把枪和手臂摆到镜头前，瞄具对准眼睛。前后距离可以调（-0.10 到 0 米），也可以在瞄准时按住 = / - 调（按键可改）。
- 瞄准时的晃动按三种状态分开设置：平时、屏息（左 Alt）、手臂没体力。每种状态有三个滑条：
  - **摆动**：枪和手臂快的晃动（甩枪、走路、手上动作）。
  - **跟随头部**：瞄准方向跟着头的晃动走多少。
  - **呼吸**：慢的晃动（多半是呼吸）。
- 瞄具的位置像原版第一人称一样“慢半拍”追过去；枪的转动只在拉栓、切换或查看开火模式时慢半拍，动作结束后很快回正，其他时候钉在眼前。
- **跟手延迟**：晃鼠标时枪落后画面一点，开镜和腰射都用。子弹始终跟着枪口。
- 放大镜、热成像、夜视瞄具和 MP-155 智能瞄具这类自带画面的瞄具，在第三人称下也会打开镜内画面。
- 全息和红点的准星交给游戏自己的超分辨率（DLSS 等）在放大之后画，晃动时不留虚影；激光同样在放大之后画。
- 激光会按新的镜头位置重画，不会和枪脱开。
- 第一人称骨架下，枪本身按原版第一人称的呼吸和手抖晃（屏息时减弱）；“摆动”只管手臂跟着身体动作的晃动，“呼吸”滑条不起作用。

### 后坐力

- **后坐力上跳**：瞄准开枪时枪口上跳的力度，1 是原版第一人称的力度。子弹跟着枪口走。
- **后坐力传到胸腔 / 传到头部**：原版第一人称给镜头的那一下后坐力，分别推到胸腔和头上，镜头跟着头被推开再回来；枪和手留在原地。两项加起来是 1 时，镜头受到的力度和原版第一人称相同。

### 架枪、两脚架和固定武器

- 架在掩体上或打开两脚架瞄准时，头和上身跟着瞄具走，枪、前臂和手掌留在架好的位置。
- 架枪时开枪不再推动人物身体；不架枪时照原版。
- 固定机枪和 AGS 榴弹发射器可以正常瞄准。AGS 的瞄具外壳只左右转，镜内画面对准榴弹实际会落到的地方。

### 中键自由看

- 按住鼠标中键自由看时，从脖子转头和低头，身体和枪不动。
- 左右最多转多少度、比原版多低多少度、转头那根轴前后倾斜多少，都可以在 F12 里调。

### 人物显示

- 头部默认不画，只投影子。头部装备、面部装备、眼部装备和面罩玻璃上的滤镜可以分别开关。
- 头盔或面罩上挂的夜视和热成像，要等它自己的滤镜真正亮起才藏起来，滤镜关掉就再画出来。兼容 BorkelRNVG 夜视模组。
- 头部模型可以单独往上或往下转（“头部仰俯”），镜头不跟着动。

### 声音

- 第三人称下游戏会按第三人称播放自己的声音。现在总开关打开时，按第一人称处理自己的声音。

## F12 设置默认值

| 分组 | 设置 | 默认 |
|---|---|---|
| （无分组） | 总开关 | 开 |
| （无分组） | 骨架 | 第三人称骨架 |
| 人物 | 走路摇头 | 0.2 |
| 镜头位置 | 水平 / 垂直 / 前后 | 0 / 0.05 / 0.08 米 |
| 镜头朝向 | 俯仰 / 偏航 / 翻滚 | -90 / -20 / 90 度 |
| 瞄准 | 前后距离 | -0.05 米 |
| 瞄准 | 调远 / 调近快捷键 | = / -（瞄准时） |
| 瞄准摆动 | 跟手延迟 | 0.1 秒 |
| 瞄准摆动 | 后坐力上跳 | 0.25 |
| 瞄准摆动 | 后坐力传到胸腔 / 头部 | 2 / 1 |
| 瞄准摆动-平时 | 摆动 / 跟随头部 / 呼吸 | 0.05 / 0.1 / 1 |
| 瞄准摆动-屏息 | 摆动 / 跟随头部 / 呼吸 | 0 / 0 / 0 |
| 瞄准摆动-没体力 | 摆动 / 跟随头部 / 呼吸 | 1 / 1 / 1 |
| 人物 | 显示头部 | 关 |
| 人物 | 显示头部装备 | 开 |
| 人物 | 显示面部装备 / 眼部装备 / 面罩滤镜 | 关 / 关 / 关 |
| 人物 | 头部仰俯 | 17 度 |
| 前庭平衡 | 总开关 / 强度 / 扭转补偿 | 开 / 0.7 / 0.25 |
| 人物 | 中键扭头角度 | 80 度 |
| 人物 | 中键低头额外角度 | 20 度 |
| 人物 | 中键扭头轴前后倾斜 | 5 度 |

## 自己编译

需要 .NET 10 SDK，以及启动过一次的 SPT 5.0.0（编译要用 `BepInEx/interop` 里生成的文件）。

着色器包先用 Unity 2022.3.43f1 打开 `Unity/` 工程，运行 `BuildShaders.Build` 生成 `_build/bundle/nightvision.bundle`。然后运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Build-Spt5.ps1 -Game "你的 SPT 5.0.0 文件夹"
```

输出是 `_build/K-3PS-C-<版本>.zip`，可以直接解压到 SPT 根目录。

`K3PSC.Spt5.csproj` 里列出的才是 5.0.0 版编译的文件；其余的 `.cs`（以及 `Build-Local.ps1`）是 SPT 4.1.6 版留下的，留作参考。
