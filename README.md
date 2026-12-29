# KK AutoFit

[简体中文](README.zh-CN.md) · **English** · [日本語](README.ja.md)

KK AutoFit adjusts ankle angle, toe bend and standing height when you change shoes in Koikatu. It helps the heel and front of the sole touch the floor together, even with platforms and boots.

**[Download KK AutoFit](https://github.com/TimeZ250/KK-AutoFit/releases)** · [See more in-game examples](docs/GALLERY.md)

**1.0.3** fixes an issue where a previous pair’s settings could block the fit for new shoes. Shoe height now updates when you change body proportions, and heels return to their original shape when an animation disables ankle correction.

![The same shoe in Maker. On the left the heel sinks through the floor. On the right both the heel and forefoot meet the guide line.](docs/images/contact.svg)

## Install

For Koikatu on Windows (`Koikatu.exe`) and its Studio (`CharaStudio.exe`). Shoe fitting only requires **BepInEx 5**, the loader that lets the game run plugins.

**Steam users** can follow the same steps with `Koikatsu Party.exe` in place of `Koikatu.exe`. Version 1.0.3 recognizes the Steam executable. The Steam edition has not been tested yet.

1. **Find your game folder.** It contains `Koikatu.exe`. If you launch the game from a desktop shortcut, right-click it and choose **Open file location**.
2. **Check for BepInEx.** Open `BepInEx/core`, right-click `BepInEx.dll` and check **Properties → Details**. If the version starts with 5, you’re ready.
3. **Close the game and Studio.** On the release page, download the ZIP starting with `KK-AutoFit-` under **Assets**. Drag its `BepInEx` folder next to `Koikatu.exe` and merge the folders. If updating, replace the existing `KK-AutoFit.dll`.
4. **Check the layout and start the game.** If you have an older `KK_AutoFit.dll` (underscore), move it out of `plugins` and its subfolders. Keep only one copy of `KK-AutoFit.dll` (hyphen).

```text
Koikatu/
├─ Koikatu.exe
└─ BepInEx/
   ├─ core/
   │  └─ BepInEx.dll
   └─ plugins/
      └─ KK-AutoFit.dll
```

<details>
<summary>I don’t have a BepInEx folder</summary>

Download `BepInEx_win_x64_5.4.23.5.zip` from **Assets** on the [BepInEx 5 release page](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5). Extract the entire ZIP next to `Koikatu.exe`. Start the game once, exit, then continue with step 3. If you already have a different version, check the [official installation guide](https://docs.bepinex.dev/articles/user_guide/installation/index.html) before changing your setup.

</details>

**Stiletto is optional. Install only one version.** You can keep your 1.3 presets. With [Stiletto 2.4.2](https://github.com/IllusionMods/Stiletto/tree/2.4.2) for KK, AutoFit handles unconfigured shoes in standard poses. Stiletto takes priority for its presets, manual edits and custom poses. If the panel says **Stiletto 2.x is in control**, adjust the shoes in Stiletto.

## Try your first pair

1. In Maker, switch to the basic standing pose and put on heels. Turn the camera to the side to check the heel and the front of the sole.
2. Press **Left Ctrl + F8**. The panel opens in Chinese by default. Click the second tab **设置** and choose **English**.
3. On **Fit**, click **OFF** to see the original pose, then **ON** to restore the fit. If the shoes already fit, you may see little change.

<img src="docs/images/fit.png" width="396" alt="Fit tab with ankle, lift and toe values"> <img src="docs/images/settings.png" width="396" alt="Settings tab with languages and switches">

## How fitting works in each scene

AutoFit runs when you change shoes. To fine-tune a pair, use **‹ ›** in the panel to select a character. Once the shoe name appears, open **Fit → Adjust** to change **Ankle**, **Lift** and **Toe**.

| Scene | Open panel | What to expect |
| --- | --- | --- |
| Maker · Basic pose | `Left Ctrl` + `F8` | Use this pose to align both feet, calibrate ground contact or reduce knee bend. These controls only work in the basic pose. |
| Maker · Other poses | `Left Ctrl` + `F8` | Once the stance settles, AutoFit can temporarily adjust the supporting ankle and overall height. It preserves raised feet and tiptoe poses. Sitting, kneeling and lying poses ignore **Lift**. |
| Map | `Left Ctrl` + `\` | No need to load the card in Maker first. AutoFit reuses a matching fit or measures the shoes on the spot. Standing, walking and running animations can use the extra shoe height. |
| Studio | `Left Ctrl` + `F8` | Turn **both FK and IK off** for automatic fitting. Enabling either removes AutoFit’s shoe correction for that character to preserve your pose. |
| Free H | `Left Ctrl` + `F8` | Seated poses usually keep their original height. When both legs are tucked up and both feet are well off the ground, AutoFit suspends body lift from Stiletto 1.3. Turn off **Adapt to the current animation** to use the original preset. |

**In Maker**, enable **Maker pose preview** to adjust foot rotation, roll, depth, toe height and toe length in any pose. AutoFit omits temporary adjustments labeled **Current pose** in **Details** when saving a fit.

**On the map**, hold `Left Ctrl` + `]` to see the original pose (left). Release to restore the fit (right). With the panel closed, center the character on screen first. The game uses `F8` to skip.

![The same heels on the classroom map. On the left the heels sink through the floor. On the right both heels are fully visible.](docs/images/map.svg)

**No change on the map or in Studio?** Check **Settings → Advanced → Adapt to the current animation**. Open **Fit → Details** to see where the fit came from and which adjustments are active.

## Refresh, recalculate or save

**Does changing poses require a new fit?** AutoFit usually reuses the same fit across poses as long as the shoes and any add-on soles stay the same. Lift depends on the pose and animation settings. Some seated animations on the map keep lift active. Check **Details** to see if it’s on.

- **Just changed outfits?** Wait for the model to load and click **Refresh** to read the current shoes and available settings again.
- **An old fit looks wrong?** Choose **Fit → Adjust → Recalculate** to skip the old values and measure the current sole from scratch.
- **Want to keep a manual adjustment?** Click **Save fit**. For local use, you’re done.

To share a fit on a card, you need **ExtendedSave** (`ExtensibleSaveFormat.dll` from BepisPlugins). When it’s loaded, **Settings → Advanced → Save fits on cards** appears in Maker and is on by default. Without ExtendedSave, AutoFit uses local records only.

1. In Maker’s basic pose, let AutoFit finish measuring or confirm your adjustments with **Save fit**. Each outfit has separate records for indoor and outdoor shoes.
2. **Save a character or outfit card in Maker.** Only this step writes confirmed manual fits and automatic results that passed the standing pose checks to the card. Trying on shoes or recalculating leaves the file untouched. Save a new card to keep the original.
3. Anyone using the card needs AutoFit, ExtendedSave and the matching shoe and accessory mods. If the shoes or add-on soles differ from the saved pair, AutoFit checks for local adjustments, Stiletto presets and cached fits for the current pair before measuring again. The card omits the shoes-off state and temporary height changes from poses.

## Why measure two points?

If the heel sinks into the floor while the front of the sole floats, lifting the character makes the gap at the front even larger. AutoFit uses the difference in height to adjust the ankle, then moves the character up or down. It can also adjust toe bend so a curved shoe tip can keep its shape.

Taking the shoes off removes their correction. AutoFit estimates height from the soles and the character’s pose. Stairs, slopes and custom floors in Studio may still need manual adjustments.

<details>
<summary>The shoes still float, clip or curl up</summary>

Switch to Maker’s basic pose. Lower **Lift** if both ends float, or raise it if both sink. If only one end floats, adjust **Ankle** in small steps. Use **Toe** for excess curl.

**Clear fit** removes a manual adjustment. Clearing the automatic cache leaves manual fits intact. If a foot or sock pokes through a closed shoe, **Prevent shoe clipping** can move the affected part of the upper outward by up to 6 mm. Severe distortion may still need a model edit.

</details>

<details>
<summary>A bow, heel support or platform stays visible after I take the shoes off</summary>

Some cards put these parts in separate accessory slots. Toggle the slots one at a time to find the part and hide it. [See the in-game comparisons](docs/GALLERY.md).

</details>

<details>
<summary>Optional integrations and other fixes</summary>

KKAPI helps detect card loading in Maker. The Pushup limit appears when KK Pushup is loaded. AutoFit can also reduce excessive knee bend in Maker’s basic pose and correct the draw order on some head models where the whites of the eyes cover the irises.

</details>

<details>
<summary>The panel won’t open, or I want to uninstall</summary>

Check the shortcuts for your scene. With Configuration Manager installed, you can change them under **F1 → KK AutoFit**. Look for a second `BepInEx` folder inside the first, or duplicate DLLs in subfolders of `plugins`.

To uninstall, close the game and Studio and remove `BepInEx/plugins/KK-AutoFit.dll`. You can keep your other mods and cards.

</details>
