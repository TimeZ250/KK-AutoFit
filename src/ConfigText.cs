using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;

namespace KKAutoFit
{
    internal static class ConfigText
    {
        // ConfigurationManager reads this type by name and copies its public fields.
        // Only the presentation changes. BepInEx still uses the original section and key.
        sealed class ConfigurationManagerAttributes
        {
            public string Category, DispName, Description;
            public int Order;
            public bool? ShowRangeAsPercent=false, Browsable, IsAdvanced;
            internal Action Translate;
        }

        static readonly Dictionary<string,ConfigurationManagerAttributes> Labels=
            new Dictionary<string,ConfigurationManagerAttributes>();

        static void Add(string key,Func<string> category,string zh,string en,string ja,
            string zhTip,string enTip,string jaTip)
        {
            // Version 19.1 sorts by descending Order. Keep related controls together
            // even when a different language would change their alphabetical order.
            var tag=new ConfigurationManagerAttributes { Order=-Labels.Count };
            if(key=="Profiles") tag.Browsable=false;
            if(key!="Language" && key!="Panel" && key!="Map panel" && key!="Map compare" &&
               key!="Enabled" && key!="Limit Pushup" && key!="Maker shoe upper" && key!="Eye draw order")
                tag.IsAdvanced=true;
            tag.Translate=delegate {
                tag.Category=category();
                tag.DispName=UI.T(zh,en,ja);
                tag.Description=UI.T(zhTip,enTip,jaTip);
            };
            Labels.Add(key,tag);
        }

        internal static ConfigDescription Describe(string key,AcceptableValueBase range=null)
        {
            ConfigurationManagerAttributes tag;
            if(!Labels.TryGetValue(key,out tag)) return new ConfigDescription(key,range);
            tag.Translate();
            return new ConfigDescription(tag.Description,range,tag);
        }

        internal static string Title(string key)
        {
            ConfigurationManagerAttributes tag;
            if(!Labels.TryGetValue(key,out tag)) return key;
            if(tag.DispName==null) tag.Translate();
            return tag.DispName;
        }

        internal static void Refresh()
        {
            foreach(var tag in Labels.Values) tag.Translate();

            // An open manager has already copied the tags. Use its public refresh API
            // from Update, outside the GUI event that changed the language.
            try
            {
                PluginInfo info;
                if(!Chainloader.PluginInfos.TryGetValue("com.bepis.bepinex.configurationmanager",out info)
                    || info==null || !info.Instance) return;
                var manager=info.Instance;
                var type=manager.GetType();
                var visible=type.GetProperty("DisplayingWindow");
                if(visible==null || visible.PropertyType!=typeof(bool) || !(bool)visible.GetValue(manager,null)) return;
                var rebuild=type.GetMethod("BuildSettingList",Type.EmptyTypes);
                if(rebuild!=null) rebuild.Invoke(manager,null);
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }

        static ConfigText()
        {
            Func<string> general=()=>UI.T("1 常规","1 General","1 一般");
            const string language="Language / 语言 / 言語";
            Add("Language",general,language,language,language,
                "选择 AutoFit 面板和设置项的显示语言。",
                "Choose the language for the AutoFit panel and its settings.",
                "AutoFit のパネルと設定項目の表示言語を選びます。");
            Add("Panel",general,"其他场景面板","Other scenes","その他のシーン",
                "在角色编辑器、工作室等场景中开关面板。大地图使用单独的快捷键。",
                "Toggle the panel in Maker, Studio and other scenes. The map has a separate shortcut.",
                "キャラメイクやスタジオなどでパネルを開閉します。マップでは専用のキーを使います。");
            Add("Map panel",general,"大地图面板","Map panel","マップのパネル",
                "在大地图开关面板。F8 用于跳过，含 F8 的组合键无效。设为 None 可禁用。",
                "Toggle the panel on the map. F8 is reserved for skipping. Select None to disable the shortcut.",
                "マップでパネルを開閉します。F8 はスキップ用のため併用できません。None で無効にできます。");
            Add("Map compare",general,"大地图对比（按住）","Map compare (hold)","マップ比較（長押し）",
                "按住看校正前的效果，松开恢复。面板关闭时选取画面中心附近的女角色，否则使用所选角色。与面板同键时面板优先。设为 None 可禁用。",
                "Hold to see the selected character before correction. Release to restore. With the panel closed, this targets a female character near screen center. The panel shortcut takes priority. Select None to disable.",
                "押している間だけ選択中のキャラを補正前の状態で表示します。パネルが閉じているときは画面中央付近の女性キャラが対象です。同じキーならパネルの開閉を優先します。None で無効にできます。");
            Add("Maker viewport",general,"编辑器转镜头防残影","Reduce camera trails in Maker","キャラメイクの残像を軽減",
                "减少编辑器转动镜头时的残影。拍照和保存角色卡时沿用游戏原视图。",
                "Prevent trails when rotating the camera in Maker. Photos and card saves use the original view.",
                "キャラメイクでカメラを回したときの残像を防ぎます。撮影時とキャラカードの保存時は元の表示を使います。");
            Add("Verbose",general,"详细日志","Detailed logging","詳細ログ",
                "在日志中记录鞋型校正结果和处理的网格数量。",
                "Log shoe corrections and the number of meshes processed.",
                "靴の補正結果と処理したメッシュ数をログに記録します。");

            Func<string> shoes=()=>UI.T("2 鞋类","2 Shoes","2 靴");
            Add("Enabled",shoes,"鞋型自动校正","Auto-fit shoes","靴の自動補正",
                "根据鞋底形状调整脚踝和高度，可选用 Stiletto 1.3。",
                "Fit ankle angle and lift to the sole. Stiletto 1.3 is optional.",
                "靴底に合わせて足首と高さを補正します。Stiletto 1.3 は任意です。");
            Add("Keep existing",shoes,"优先使用 Stiletto 预设","Prefer Stiletto presets","Stiletto プリセット優先",
                "以 Stiletto 的非零预设为起点。手动保存的单鞋设定优先。",
                "Start with nonzero Stiletto presets. Manually saved settings for the shoe take priority.",
                "Stiletto にゼロ以外の設定値があれば初期値に使います。靴ごとに手動で保存した設定が最優先です。");
            Add("Auto scene flags",shoes,"根据动作启用校正","Adapt to the current animation","動作に合わせて補正",
                "大地图、对话和 H 场景中，按姿势判断是否补充 Stiletto 未启用的校正。也允许在工作室补算，不改写 _flags.txt。",
                "Use the pose to decide when to supplement Stiletto on the map, in dialogue and in H scenes. Also allow fallback corrections in Studio. Leaves _flags.txt unchanged.",
                "マップ、会話、H シーンで Stiletto の補正が無効な動作を姿勢に応じて補正します。スタジオでの補正も許可します。_flags.txt は変更しません。");
            Add("Save fits on cards",shoes,"随卡保存","Save fits on cards","カードに保存",
                "保存角色或服装时附带已确认的微调和可靠的站姿测量。需要 ExtendedSave。",
                "Include saved adjustments and verified standing fits when you save a character or outfit. Requires ExtendedSave.",
                "キャラや衣装を保存するときに、保存した微調整と確認済みの接地データを含めます。ExtendedSave が必要です。");
            Add("Auto cache fitted shoes",shoes,"自动缓存鞋型","Cache shoe fits","靴の補正値をキャッシュ",
                "没有 Stiletto 或 BSS 预设时，按鞋型和附加鞋底在本机缓存贴地结果，供下次复用。",
                "For shoes without Stiletto or BSS presets, save ground alignment locally for each shoe and sole combination.",
                "Stiletto や BSS の設定がない靴は、靴と追加の靴底の組み合わせごとに接地結果をこの PC に保存して再利用します。");
            Add("Maker stand preview",shoes,"编辑器站姿预览","Maker pose preview","立ち姿のプレビュー",
                "编辑器中在 IK 计算后校正鞋跟和贴地高度。坐、跪、躺等姿势不会自动抬升。",
                "Adjust heels and ground contact after IK in Maker. Sitting, kneeling and lying poses skip automatic lift.",
                "キャラメイクで IK の計算後にヒールの傾きと接地を補正します。座り姿勢や膝立ち、寝姿勢では持ち上げません。");
            Add("Straighten basic stance",shoes,"基本站姿减轻屈膝","Reduce knee bend in the basic pose","基本姿勢で膝の曲がりを軽減",
                "仅在编辑器基本站姿下减轻双膝弯曲，保持骨长、脚的位置和上身角度。",
                "Reduce knee bend only in Maker’s basic pose. Preserve bone lengths, foot positions and upper body angle.",
                "キャラメイクの基本ポーズで両膝の曲がりを抑えます。骨の長さ、足の位置、上半身の角度は保ちます。");
            Add("Maker contact",shoes,"鞋底精算与鞋跟校正","Refine sole contact and heel alignment","接地とヒールの精密補正",
                "在编辑器基本站姿、大地图和 H 场景中，结合鞋底和附加鞋底微调鞋尖、鞋跟和贴地高度。",
                "Fine-tune toe angle, heel alignment and ground contact using the sole and any added soles in Maker’s basic pose, on the map and in H scenes.",
                "キャラメイクの基本ポーズ、マップ、H シーンで追加の靴底も考慮し、つま先の角度、ヒールの傾き、接地位置を微調整します。");
            Add("Bare foot contact",shoes,"赤脚基线校准","Barefoot calibration","裸足の高さ調整",
                "在基本站姿和大地图中根据 ABMX 调整赤脚高度。通常最多调整 65 mm，双脚平稳且同时陷地时最多抬升 180 mm。",
                "Adjust barefoot height for ABMX in the basic pose and on the map. The usual limit is 65 mm. Lift can reach 180 mm when both feet are steady and below ground.",
                "基本ポーズとマップで ABMX に合わせて裸足の高さを調整します。通常は 65 mm 以内です。両足が安定して地面に沈んでいる場合は最大 180 mm 持ち上げます。");
            Add("Maker shoe upper",shoes,"鞋面防穿模","Prevent shoe clipping","靴のめり込み防止",
                "在所有场景中，脚或袜子穿出封闭鞋面时，局部向外撑开鞋面，最多 6 mm。",
                "In all scenes, expand closed shoe uppers locally by up to 6 mm where feet or socks show through.",
                "全シーンで足や靴下が靴の甲から突き出す部分を最大 6 mm 広げます。つま先が覆われた靴が対象です。");
            Add("Maker card foot pose",shoes,"读取卡内脚型","Use card foot settings","カードの足設定を使用",
                "未安装 BSS 时，读取衣装中与鞋型相符的双脚参数。手动保存的单鞋设定优先。",
                "When BSS is absent, use the foot pose saved in the outfit if it matches the shoes. Manual shoe settings take priority.",
                "BSS がない場合、靴に合う足のポーズを衣装から読み込みます。靴ごとに手動で保存した設定が優先されます。");
            Add("Ankle reference mm",shoes,"参考踝高 (mm)","Ankle height (mm)","足首の基準高 (mm)",
                "自动计算时使用的参考踝高。数值越大，自动抬升量越小。",
                "Reference ankle height in millimeters. A higher value reduces automatic lift.",
                "自動計算に使う足首の基準の高さです。値を大きくすると持ち上げ量が減ります。");
            Add("Profiles",shoes,"单鞋设定","Saved shoe settings","靴ごとの設定",
                "在 AutoFit 面板中保存或清除每双鞋的手动设定。",
                "Use the AutoFit panel to save or clear manual settings for each pair of shoes.",
                "AutoFit パネルで靴ごとの手動設定を保存または削除します。");

            Func<string> shape=()=>UI.T("3 体形","3 Body shape","3 体型");
            Add("Limit Pushup",shape,"Pushup 限制","Limit Pushup","Pushup 制限",
                "限制 Pushup 在穿衣时对原体形的额外调整。",
                "Limit how much Pushup changes the original body shape when dressed.",
                "着衣時に Pushup で元の体型から変化する量を制限します。");
            Add("Maximum delta",shape,"最大变化量","Maximum change","最大変化量",
                "每个滑杆相对原值最多能变化多少个百分点。设为 0 可保持原值。",
                "Maximum change from each slider’s original value in percentage points. Set to 0 to keep the original values.",
                "各スライダーの元の値から許容する変化幅をパーセントポイントで指定します。0 にすると元の値を保ちます。");

            Func<string> model=()=>UI.T("4 模型修复","4 Model fixes","4 モデル修正");
            Add("Eye draw order",model,"眼部修正","Eye correction","目の描画補正",
                "启用前发不遮眼时，修复部分头模中眼白遮住虹膜的问题。",
                "Fix the whites of the eyes covering the iris on some head models when eyes are drawn over bangs.",
                "前髪の手前に目を表示するとき、一部の頭部モデルで白目が虹彩を隠す問題を修正します。");
            Add("Accessory renderer",model,"修复饰品渲染引用","Repair accessory renderer links","アクセサリーの描画参照を修復",
                "仅在饰品有一个缺失的渲染器引用且只有一个匹配网格时补回引用。",
                "Restore a missing renderer reference only if the accessory has one empty slot and exactly one matching mesh.",
                "アクセサリーでレンダラーの参照が 1 つ欠け、対応するメッシュが 1 つだけある場合に参照を復元します。");
        }
    }
}
