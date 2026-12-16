# KK AutoFit

[简体中文](README.zh-CN.md) · [English](README.md) · **日本語**

『コイカツ！』で靴を履き替えるたびに、かかとと足の指の付け根が床に着くよう、足首の角度や高さを自動で調整します。キャラカードは書き換えません。

**[KK AutoFit 1.0.0 をダウンロード（ZIP）](https://github.com/TimeZ250/KK_AutoFit/releases/download/v1.0.0/KK_AutoFit_1.0.0.zip)**

ゲームに入れる場合は上のリンクを使ってください。GitHub の「Code → Download ZIP」で取得できるのはソースコードです。

![キャラメイクでの比較。左はヒールが床にめり込んだ状態、右はヒールと靴底の前側が床に着いた状態です。](docs/images/contact.svg)

[補正前の原寸画像](docs/images/contact-before.png) · [補正後の原寸画像](docs/images/contact-after.png) · [厚底や飾り付きの靴の例](docs/GALLERY.ja.md)

## 1. ゲームフォルダーを確認する

`Koikatu.exe` があるフォルダーを開きます。AutoFit に必要な前提プラグインは **BepInEx 5** だけです。

`BepInEx/core/BepInEx.dll` があり、ゲームを一度起動した後の `BepInEx/LogOutput.log` に `BepInEx 5` と表示されていれば、上書きせずに次へ進んでください。

<details>
<summary>BepInEx が入っていない場合</summary>

1. ゲームを終了し、[BepInEx の配布ページ](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)の「Assets」から `BepInEx_win_x64_5.4.23.5.zip` をダウンロードします。
2. ZIP の中身を `Koikatu.exe` と同じ場所に展開します。
3. ゲームを一度起動して終了し、上記のログを確認します。[公式の導入手順](https://docs.bepinex.dev/articles/user_guide/installation/index.html)も参照できます。

</details>

<details>
<summary>Stiletto やほかの MOD も必要？</summary>

- **Stiletto なし**　AutoFit が自動で補正します。
- **Stiletto 1.3**　既存のプリセットを利用できます。
- **Stiletto 2.x**　このバージョンの AutoFit は靴の補正を行わず、Stiletto に任せます。
- **KKAPI・ExtendedSave・KK Pushup**　いずれも任意です。KK Pushup が読み込まれると、着替えによる体形の変化を制限する項目が表示されます。

キャラカードで使われている靴や衣装の MOD は別途必要です。すでに導入済みのものはそのまま残してください。

</details>

## 2. AutoFit を入れる

ゲームとスタジオを終了します。ダウンロードした `KK_AutoFit_1.0.0.zip` を開き、中の `BepInEx` フォルダーを `Koikatu.exe` と同じ場所にコピーします。既存のフォルダーに統合すると、次の配置になります。

```text
Koikatu.exe
BepInEx/
└── plugins/
    └── KK_AutoFit.dll
```

## 3. キャラメイクで試す

1. キャラにヒールを履かせ、ポーズを「基本」にします。カメラを真横に回し、足元を拡大します。
2. `左 Ctrl` を押しながら `F8` を押します。初回は中国語で開くので、上部の2番目のタブ「设置」で **日本語** を選びます。
3. 「補正」タブの **一時停止** で元の状態に戻し、**補正を再開** で見比べます。ヒールの先と靴底の前側の両方が床に着いていれば完了です。靴を履き替えるたびに保存する必要はありません。

<img src="docs/images/fit.png" width="396" alt="補正パネルの英語表示"> <img src="docs/images/settings.png" width="396" alt="設定パネルの英語表示">

<details>
<summary>まだ浮いたり、めり込んだりするとき</summary>

まず「基本」ポーズのまま **再測定** を押します。さらに調整したいときは **補正 → 微調整** を開きます。

- ヒールと靴底の前側に高低差がある場合は **足首**、靴全体が浮く場合は **高さ** を少しずつ調整します。靴の先だけが反る場合は **つま先** を調整します。
- **保存** でこの靴の調整値をこの PC に記録できます。自動補正に戻すには **保存値を削除** を選びます。自動キャッシュを削除しても手動の保存値は残ります。

</details>

## 操作方法

| 操作 | 初期キー |
| --- | --- |
| キャラメイク・フリーH・スタジオでパネルを開閉 | `左 Ctrl` + `F8` |
| マップでパネルを開閉 | `左 Ctrl` + `\` |
| マップで押している間だけ補正前の状態を表示 | `左 Ctrl` + `]` |

マップではパネルでキャラを選ぶか、パネルを閉じて見たいキャラを画面中央に合わせます。比較キーを離すと補正が戻ります。Configuration Manager があれば **F1 → KK AutoFit** でキーを変更できます。

## 補正の仕組み

AutoFit はヒールの先と靴底の前側を別々に調べます。左右の足の姿勢を見ながら、前後の高低差を足首の角度で、床までの距離をキャラ全体の上下移動で調整します。靴の形に合わせてつま先の曲がりも調整するので、少し反った靴先まで床に押し付ける必要はありません。

つま先が覆われた靴から足や靴下が突き出す場合は、該当する部分だけ靴の甲を最大 6 mm 広げます。靴を脱ぐと、その靴の補正は解除されます。

キャラメイクで開いたことがないカードでも、マップ上で計算できます。次回からは使える補正値があれば自動で再利用します。フリーHではモーションに従い、スタジオでは手動のポーズ指定（FK・IK）が優先される場合があります。

<details>
<summary>よくある質問とアンインストール</summary>

**パネルが開きません。**

上の表でシーンごとのキーを確認します。次に、`BepInEx` フォルダーが二重になっていないか、起動後の `BepInEx/LogOutput.log` に `KK AutoFit` があるかを確認してください。

**靴を脱いでもリボンや厚底が残ります。**

靴とは別にアクセサリーとして装着されていることがあります。アクセサリー欄で該当するパーツを非表示にしてください。[ゲーム内の例を見る](docs/GALLERY.ja.md)

**AutoFit を外すには？**

ゲームとスタジオを終了し、`BepInEx/plugins/KK_AutoFit.dll` だけを削除します。

</details>
