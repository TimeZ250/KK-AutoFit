# KK AutoFit

**简体中文** · [English](README.md) · [日本語](README.ja.md)

在《恋活！》里换上高跟鞋、厚底鞋或靴子，AutoFit 会自动调节脚踝、脚趾和站立高度，让鞋跟和前掌尽量同时贴地。

**[下载 KK-AutoFit-1.0.0.zip](https://github.com/TimeZ250/KK-AutoFit/releases/download/v1.0.0/KK-AutoFit-1.0.0.zip)** · [更多实拍对比](docs/GALLERY.zh-CN.md)

玩游戏只需下载上面的安装包。GitHub 的 **Code → Download ZIP** 和 **Source code** 提供的是源码。

![同一双高跟鞋的侧面对比。左图鞋跟穿地，右图鞋跟与前掌落在参考线上。](docs/images/contact.svg)

## 第一次安装

适用于 Windows 版《恋活！》`Koikatu.exe` 和工作室 `CharaStudio.exe`。自动调鞋只需 **BepInEx 5**，它负责让游戏加载插件。

1. **找到游戏目录。** 右键单击游戏快捷方式，选择「打开文件所在的位置」，找到能看到 `Koikatu.exe` 的文件夹。
2. **检查前置。** 右键单击 `BepInEx/core/BepInEx.dll`，查看「属性 → 详细信息」。版本号以 5 开头就可以继续。
3. **关闭游戏和工作室。** 打开安装包，把里面的 `BepInEx` 文件夹拖到 `Koikatu.exe` 旁边，合并文件夹。更新时替换同名 DLL。
4. **检查目录后再启动。** 如果以前装过旧版 `KK_AutoFit.dll`（下划线），把它移出 `plugins` 及其子目录，只保留一份 `KK-AutoFit.dll`（中划线）。

```text
游戏目录/
├─ Koikatu.exe
└─ BepInEx/
   ├─ core/
   │  └─ BepInEx.dll
   └─ plugins/
      └─ KK-AutoFit.dll
```

<details>
<summary>找不到 BepInEx 文件夹怎么办？</summary>

在 [BepInEx 5 官方下载页](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) 的 **Assets** 里选择 `BepInEx_win_x64_5.4.23.5.zip`。把全部内容解压到游戏目录，启动一次游戏再退出，然后回到第 3 步。已有其他版本时，请先查看[官方安装指南](https://docs.bepinex.dev/articles/user_guide/installation/index.html)。

</details>

**不用专门装 Stiletto。** 没装时 AutoFit 直接调鞋，装了 1.3 可沿用已有预设。装有 **Stiletto 2.x** 时，本版 AutoFit 会把鞋型校正交给 Stiletto。请保留角色卡用到的鞋子、服装和饰品模组。

## 第一次试穿

1. 在编辑器里选「基本」站姿，换上一双高跟鞋。把镜头转到正侧面，看鞋跟和前掌是否同时贴地。
2. 按 **左 Ctrl + F8** 打开面板。第二个标签页「设置」可以切换语言。
3. 在「校正」页点 **OFF** 看原始姿势，再点 **ON** 恢复校正。鞋子本来就贴地时，变化可能很小。

<img src="docs/images/fit.png" width="396" alt="校正页，显示脚踝角度、抬升和压趾"> <img src="docs/images/settings.png" width="396" alt="设置页，包含语言和功能开关">

| 操作 | 默认快捷键 |
| --- | --- |
| 编辑器、自由 H、工作室开关面板 | `左 Ctrl` + `F8` |
| 大地图开关面板 | `左 Ctrl` + `\` |
| 大地图按住看原样，松开恢复 | `左 Ctrl` + `]` |

大地图里可以在面板里选人，也可以关掉面板，把角色对准画面中央再按住对比键。装有 Configuration Manager 时，可在 **F1 → KK AutoFit** 改键。

## 重测、重算和随卡保存

- **刚换好衣服？** 等模型显示完整后点「重测」，重新读取当前鞋子和可用记录。
- **旧设定不合脚？** 点 **校正 → 微调 → 按鞋底重算**，跳过旧值，按当前鞋底重新测量。
- **想保留手调？** 微调后点「记住这双鞋」。只在本机使用时，到这一步就可以了。

要把校正分享给别人，需要 **ExtendedSave**（BepisPlugins 中的 `ExtensibleSaveFormat.dll`）。加载后，编辑器的 **设置 → 高级设置 → 随卡保存** 默认开启。没装时只使用本机记录。

1. 在「基本」站姿下等自动校正完成，或点「记住这双鞋」确认手调。每套搭配的室内鞋、室外鞋分别记录。
2. 在编辑器里**保存角色卡或服装卡**，此时才会写入已确认的微调和通过站姿校验的自动结果。试穿、重算都不会改写磁盘上的原卡。想保留原版就另存新卡。
3. 对方需要 AutoFit、ExtendedSave 和对应的鞋子及饰品资源。读卡时会核对鞋子和附加鞋底，不匹配就重算。脱鞋状态和动作带来的临时高度不会随卡保存。

## 为什么鞋跟和前掌要分开测？

鞋跟扎进地面、前掌却悬空时，整个人抬高只会让前掌离地更远。AutoFit 会根据两处的高度差调整脚踝，再整体升降，必要时调整脚趾弯曲，保留鞋尖本身的弧度。

新鞋可以直接在大地图测量，无需先在编辑器读卡。以后会复用匹配的结果。脱鞋时撤回穿鞋校正。自由 H 会跟随动作，工作室里手动设置的 FK 或 IK 姿势可能优先。

<details>
<summary>还有悬空、上翘或穿模，怎么调？</summary>

在「基本」站姿下打开 **校正 → 微调**。两端一起悬空就减小「抬升」，一起穿地就增加。只有一端偏高时先小幅调整「脚踝」，鞋头弯曲异常再调「压趾」。

「清除单鞋设定」可删除手调记录。「清除自动缓存」会保留手调。脚或袜子穿出封闭鞋面时，可开启「鞋面防穿模」局部外移鞋面，最多 6 毫米。严重变形可能仍需修改鞋子模型。

</details>

<details>
<summary>脱鞋后蝴蝶结、支架或厚底还在？</summary>

有些角色卡把这些部件做成了独立饰品。展开饰品列表，逐个隐藏对应槽位即可确认。[看穿脱实拍](docs/GALLERY.zh-CN.md)

</details>

<details>
<summary>其他可选功能</summary>

KKAPI 可帮助识别编辑器读卡状态。加载 KK Pushup 后可限制换装引起的体形变化。编辑器基本站姿下可减轻过度屈膝。眼部修正可处理部分头模中眼白遮住虹膜的问题。

</details>

<details>
<summary>打不开面板，或想卸载？</summary>

核对当前场景的快捷键。检查安装路径里有没有两层 `BepInEx`，以及 `plugins` 子目录中是否有旧版 DLL。

卸载时退出游戏和工作室，再移除 `BepInEx/plugins/KK-AutoFit.dll`。其他模组和角色卡可以保留。

</details>
