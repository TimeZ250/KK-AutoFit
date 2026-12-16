# KK AutoFit

[简体中文](README.zh-CN.md) · **English** · [日本語](README.ja.md)

KK AutoFit adjusts ankle angle, toe bend and standing height when you change shoes in Koikatu. It helps the heel and front of the sole touch the floor together, even with platforms and boots.

**[Download KK-AutoFit-1.0.0.zip](https://github.com/TimeZ250/KK-AutoFit/releases/download/v1.0.0/KK-AutoFit-1.0.0.zip)** · [See more in-game examples](docs/GALLERY.md)

Use the download above to play. GitHub’s **Code → Download ZIP** and **Source code** links are for developers.

![The same shoe in Maker. On the left the heel sinks through the floor. On the right both the heel and forefoot meet the guide line.](docs/images/contact.svg)

## Install

For Koikatu on Windows (`Koikatu.exe`) and its Studio (`CharaStudio.exe`). Shoe fitting only requires **BepInEx 5**, the loader that lets the game run plugins.

1. **Find your game folder.** It contains `Koikatu.exe`. If you launch the game from a desktop shortcut, right-click it and choose **Open file location**.
2. **Check for BepInEx.** Open `BepInEx/core`, right-click `BepInEx.dll` and check **Properties → Details**. If the version starts with 5, you’re ready.
3. **Close the game and Studio.** Open the downloaded ZIP. Drag its `BepInEx` folder next to `Koikatu.exe` and merge the folders. If updating, replace the existing `KK-AutoFit.dll`.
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

**Stiletto is optional.** AutoFit works on its own and can use Stiletto 1.3 presets. With **Stiletto 2.x** installed, AutoFit leaves shoe fitting to Stiletto. Keep the shoe, clothing and accessory mods your cards use.

## Try your first pair

1. In Maker, switch to the basic standing pose and put on heels. Turn the camera to the side to check the heel and the front of the sole.
2. Press **Left Ctrl + F8**. The panel opens in Chinese by default. Click the second tab **设置** and choose **English**.
3. On **Fit**, click **OFF** to see the original pose, then **ON** to restore the fit. If the shoes already fit, you may see little change.

<img src="docs/images/fit.png" width="396" alt="Fit tab with ankle, lift and toe values"> <img src="docs/images/settings.png" width="396" alt="Settings tab with languages and switches">

| Action | Default keys |
| --- | --- |
| Toggle the panel in Maker, Free H or Studio | `Left Ctrl` + `F8` |
| Toggle the panel on the map | `Left Ctrl` + `\` |
| Hold to compare on the map | `Left Ctrl` + `]` |

On the map, select a character in the panel or close it and center the character on screen. Hold the comparison keys to see the original pose and release to restore the fit. With Configuration Manager installed, you can change the shortcuts under **F1 → KK AutoFit**.

## Refresh, recalculate or save

- **Just changed outfits?** Wait for the model to load and click **Refresh** to read the current shoes and available settings again.
- **An old fit looks wrong?** Choose **Fit → Adjust → Recalculate** to skip the old values and measure the current sole from scratch.
- **Want to keep a manual adjustment?** Click **Save fit**. For local use, you’re done.

To share a fit on a card, you need **ExtendedSave** (`ExtensibleSaveFormat.dll` from BepisPlugins). When it’s loaded, **Settings → Advanced → Save fits on cards** appears in Maker and is on by default. Without ExtendedSave, AutoFit uses local records only.

1. In Maker’s basic pose, let AutoFit finish measuring or confirm your adjustments with **Save fit**. Each outfit has separate records for indoor and outdoor shoes.
2. **Save a character or outfit card in Maker.** Only this step writes confirmed manual fits and automatic results that passed the standing pose checks to the card. Trying on shoes or recalculating leaves the file untouched. Save a new card to keep the original.
3. Anyone using the card needs AutoFit, ExtendedSave and the matching shoe and accessory mods. AutoFit checks the shoes and any add-on soles when loading. If they differ, it measures again. The card omits the shoes-off state and temporary height changes from poses.

## Why measure two points?

If the heel sinks into the floor while the front of the sole floats, lifting the character makes the gap at the front even larger. AutoFit uses the difference in height to adjust the ankle, then moves the character up or down. It can also adjust toe bend so a curved shoe tip can keep its shape.

New shoes can be measured directly on the map, even if you’ve never opened the card in Maker. AutoFit reuses compatible fits and removes the correction when you take the shoes off. Free H follows the animation. In Studio, manual FK or IK posing may take priority.

<details>
<summary>The shoes still float, clip or curl up</summary>

In the basic pose, open **Fit → Adjust**. Lower **Lift** if both ends float, or raise it if both sink. If just one end is too high, adjust **Ankle** in small steps. Use **Toe** for excess curl.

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

Check the shortcuts for your scene. Look for a second `BepInEx` folder inside the first, or duplicate DLLs in subfolders of `plugins`.

To uninstall, close the game and Studio and remove `BepInEx/plugins/KK-AutoFit.dll`. You can keep your other mods and cards.

</details>
