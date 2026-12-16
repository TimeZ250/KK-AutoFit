# KK AutoFit

[简体中文](README.zh-CN.md) · **English** · [日本語](README.ja.md)

KK AutoFit adjusts ankle angle, toe bend and height when you change shoes in Koikatu. It helps heels, platforms and boots sit on the floor without editing your character card.

**[Download KK_AutoFit_1.0.0.zip](https://github.com/TimeZ250/KK_AutoFit/releases/download/v1.0.0/KK_AutoFit_1.0.0.zip)**　·　[See more in-game examples](docs/GALLERY.md)

Use the download above to play. GitHub’s green **Code → Download ZIP** button and the **Source code** links are for developers.

![The same shoe in Maker. On the left the heel sinks through the floor. On the right both the heel and forefoot meet the guide line.](docs/images/contact.svg)

[Original before image](docs/images/contact-before.png) · [Original after image](docs/images/contact-after.png)

## Install

For Koikatu on Windows (`Koikatu.exe`) and its Studio (`CharaStudio.exe`). The only required dependency is **BepInEx 5**, the loader that lets the game run plugins.

1. **Find your game folder.** It contains `Koikatu.exe`. If you launch the game from a desktop shortcut, right-click it and choose **Open file location**.
2. **Check for BepInEx.** Open `BepInEx/core`, right-click `BepInEx.dll` and check **Properties → Details**. If the version starts with 5, you’re ready.
3. **Close the game and Studio.** Open the downloaded ZIP. Drag its `BepInEx` folder next to `Koikatu.exe` and merge the folders. If updating, replace the existing `KK_AutoFit.dll`.
4. **Check the layout and start the game.** You should only go through one `BepInEx` folder on the way to `plugins`.

```text
Koikatu/
├─ Koikatu.exe
└─ BepInEx/
   ├─ core/
   │  └─ BepInEx.dll
   └─ plugins/
      └─ KK_AutoFit.dll
```

<details>
<summary>I don’t have a BepInEx folder</summary>

Download `BepInEx_win_x64_5.4.23.5.zip` from **Assets** on the [BepInEx 5 release page](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5). Extract its entire contents next to `Koikatu.exe`. Start the game once, then exit. If you see `BepInEx/LogOutput.log`, continue with step 3. If you already have a different version, check the [official installation guide](https://docs.bepinex.dev/articles/user_guide/installation/index.html) before changing your setup.

</details>

**Stiletto is optional.** AutoFit handles shoes directly on its own and can use Stiletto 1.3 presets. If you have **Stiletto 2.x**, AutoFit leaves shoe fitting to that plugin. You still need the shoe, clothing and accessory mods used by your cards.

## Try your first pair

1. In Maker, switch to the basic standing pose and put on heels. Turn the camera to the side so you can see the heel and the front of the sole.
2. Press **Left Ctrl + F8**. The panel opens in Chinese by default. Click the second tab **设置** and choose **English**.
3. On **Fit**, click **Pause & restore** to see the original pose, then **Resume** to compare. If the shoes already fit, you may see little change. After an outfit change, wait for the model to load and click **Refresh** if needed.

<img src="docs/images/fit.png" width="396" alt="Fit tab with ankle, lift and toe values"> <img src="docs/images/settings.png" width="396" alt="Settings tab with languages and switches">

| Action | Default keys |
| --- | --- |
| Toggle the panel in Maker, Free H or Studio | `Left Ctrl` + `F8` |
| Toggle the panel on the map | `Left Ctrl` + `\` |
| Hold to compare on the map | `Left Ctrl` + `]` |

On the map, select a character in the panel or close it and center the character on screen. Hold the comparison keys to see the original pose and release to restore the fit. With Configuration Manager installed, you can change the shortcuts under **F1 → KK AutoFit**.

## Why measure two points?

If the heel sinks into the floor while the front of the sole floats, lifting the character makes the gap at the front even larger. AutoFit checks where the heel and forefoot should touch the floor. It uses the difference in height to adjust the ankle, then moves the character up or down. It can also adjust toe bend so a curved shoe tip can keep its shape.

New shoes can be measured directly on the map, even if you’ve never opened the card in Maker. AutoFit reuses a compatible local fit the next time you wear them. Taking the shoes off removes their correction. Free H follows the animation. In Studio, manual FK or IK posing may take priority.

<details>
<summary>The shoes still float, clip or curl up</summary>

In the basic pose, open **Fit → Adjust**. Lower **Lift** if both ends float, or raise it if both sink. If just one end is too high, adjust **Ankle** in small steps. Use **Toe** for excess curl.

Click **Save fit** to keep the adjustment on this PC. **Clear fit** removes it. Clearing the automatic cache leaves saved fits intact.

If a foot or sock pokes through a closed shoe, **Prevent shoe clipping** can move the affected part of the upper outward by up to 6 mm. Severe mesh distortion may still need a model edit.

</details>

<details>
<summary>A bow, heel support or platform stays visible after I take the shoes off</summary>

Some cards put these parts in separate accessory slots. Toggle the slots one at a time to find the part and hide it. [See the in-game comparisons](docs/GALLERY.md).

</details>

<details>
<summary>Optional integrations and other fixes</summary>

AutoFit can use KKAPI and ExtendedSave to detect card loading in Maker and read extra card data. The Pushup limit appears when KK Pushup is loaded. AutoFit can also reduce excessive knee bend in Maker’s basic pose and correct the draw order on some head models where the whites of the eyes cover the irises.

</details>

<details>
<summary>The panel won’t open, or I want to uninstall</summary>

Check the shortcuts for your scene and the folder layout above. Search `BepInEx/LogOutput.log` for `KK AutoFit ready` to confirm that the plugin started. After an update, check subfolders of `plugins` for duplicate copies.

To uninstall, close the game and Studio and remove `BepInEx/plugins/KK_AutoFit.dll`. You can keep your other mods and cards.

</details>
