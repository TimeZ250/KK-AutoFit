# KK AutoFit

**简体中文** · [English](README.md) · [日本語](README.ja.md)

换上高跟鞋、厚底鞋或靴子时，AutoFit 会自动调节脚踝、脚趾和站立高度，让鞋跟与前掌尽量同时贴地。校正只在游戏运行时生效，原角色卡保持不变。

**[下载 KK_AutoFit_1.0.0.zip](https://github.com/TimeZ250/KK_AutoFit/releases/download/v1.0.0/KK_AutoFit_1.0.0.zip)**　·　[更多实拍对比](docs/GALLERY.zh-CN.md)

安装时只需上面的 ZIP。GitHub 绿色 **Code → Download ZIP** 和 **Source code** 下载的是源码。

![同一双高跟鞋的侧面对比。左图鞋跟穿地，右图鞋跟与前掌落在参考线上。](docs/images/contact.svg)

[校正前原图](docs/images/contact-before.png) · [校正后原图](docs/images/contact-after.png)

## 第一次安装

适用于 Windows 版《恋活！》`Koikatu.exe` 和随附的工作室 `CharaStudio.exe`。唯一必需的前置是 **BepInEx 5**，它负责让游戏加载插件。

1. **找到游戏目录。** 打开能看到 `Koikatu.exe` 的文件夹。只看到桌面快捷方式时，右键选择「打开文件所在的位置」。
2. **检查前置。** 如果已有 `BepInEx/core/BepInEx.dll`，右键查看「属性 → 详细信息」。版本号以 5 开头就可以直接安装 AutoFit。
3. **关闭游戏和工作室。** 打开下载的 ZIP，把里面的 `BepInEx` 文件夹拖到 `Koikatu.exe` 旁边，与已有文件夹合并。更新时只替换同名 DLL。
4. **对照目录再启动。** 从游戏根目录进入一次 `BepInEx` 就应该能看到 `plugins`。多套一层 `BepInEx` 会导致插件加载失败。

```text
游戏目录/
├─ Koikatu.exe
└─ BepInEx/
   ├─ core/
   │  └─ BepInEx.dll
   └─ plugins/
      └─ KK_AutoFit.dll
```

<details>
<summary>找不到 BepInEx 文件夹怎么办？</summary>

打开 [BepInEx 5 官方下载页](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)，在 Assets 里选择 `BepInEx_win_x64_5.4.23.5.zip`。把压缩包里的全部内容解压到游戏目录，启动一次游戏再退出。如果生成了 `BepInEx/LogOutput.log`，就可以回到第 3 步。已有其他版本时，请先查看[官方安装指南](https://docs.bepinex.dev/articles/user_guide/installation/index.html)，避免覆盖整合包环境。

</details>

**不用专门装 Stiletto。** 没装时由 AutoFit 直接调鞋，装了 1.3 可沿用已有预设。若装有 **Stiletto 2.x**，本版会把鞋型控制留给它，AutoFit 的自动调鞋不会启动。角色卡用到的鞋子、服装和饰品仍需另备。

## 第一次试穿

1. 进入角色编辑器，选「基本」站姿，换一双高跟鞋，转到正侧面观察鞋跟和前掌。
2. 按 **左 Ctrl + F8** 打开面板。点「暂停并还原」看原始姿势，再点「恢复校正」比较。鞋子本来就贴地时，变化可能很小。
3. 若刚换完装仍有偏差，等模型显示完整后点「重测」。第二个标签页「设置」可以切换语言。

<img src="docs/images/fit.png" width="396" alt="校正页，显示脚踝角度、抬升和压趾"> <img src="docs/images/settings.png" width="396" alt="设置页，包含语言和功能开关">

| 操作 | 默认快捷键 |
| --- | --- |
| 编辑器、自由 H、工作室开关面板 | `左 Ctrl` + `F8` |
| 大地图开关面板 | `左 Ctrl` + `\` |
| 大地图按住看原样，松开恢复 | `左 Ctrl` + `]` |

在大地图用面板选人，或关掉面板后把角色对准画面中央，再按住对比键。装有 Configuration Manager 时，可在 **F1 → KK AutoFit** 改键。

## 为什么鞋跟和前掌要分开测？

鞋跟扎进地面、前掌却悬空时，整个人抬高只会让前掌离地更远。AutoFit 会分别找出两处支撑位置，用高度差调整脚踝，再整体升降。必要时还会调整脚趾弯曲，保留鞋尖本身的弧度。

新鞋可以直接在大地图测量，无需先在编辑器读卡。同一双鞋再次出现时，插件会复用合适的本机记录，省去反复调角度、试高度的步骤。脱鞋后会撤回穿鞋校正。自由 H 会跟随动作，工作室里手动控制的骨骼可能由 FK 或 IK 接管。

<details>
<summary>还有一点悬空、上翘或穿模，怎么微调？</summary>

在基本站姿下打开 **校正 → 微调**。两端一起悬空就减小「抬升」，一起穿地就增加。只有一端偏高时先小幅调整「脚踝」，鞋头弯曲异常再改「压趾」。满意后点「记住这双鞋」保存在本机。

「清除单鞋设定」会删除手动记录。「清除自动缓存」会保留这些记录。封闭鞋面被脚或袜子顶穿时，可开启「鞋面防穿模」做局部修正，最多外移 6 毫米。严重的模型变形仍可能需要修改鞋子本身。

</details>

<details>
<summary>为什么脱鞋后蝴蝶结、支架或厚底还在？</summary>

有些角色卡把这些部件做成了独立饰品。展开饰品列表，逐个隐藏对应槽位即可确认。[看穿脱实拍](docs/GALLERY.zh-CN.md)

</details>

<details>
<summary>其他插件和附加功能</summary>

KKAPI 与 ExtendedSave 可选，用于识别编辑器读卡状态和扩展数据。装有 KK Pushup 时，面板会显示体形变化限制。编辑器基本站姿下可减轻过度屈膝。眼部修正可处理部分头模中眼白遮住虹膜的问题。

</details>

<details>
<summary>打不开面板，或者想卸载？</summary>

先核对当前场景的快捷键和上面的目录结构。在 `BepInEx/LogOutput.log` 中搜索 `KK AutoFit ready`，可以确认插件是否启动。更新后有冲突时，检查 `plugins` 的子目录中是否还有旧版 DLL。

卸载时先退出游戏和工作室，再移除 `BepInEx/plugins/KK_AutoFit.dll`。其他模组和角色卡都可以保留。

</details>
