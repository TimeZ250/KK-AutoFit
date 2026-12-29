using System;
using BepInEx.Configuration;
using UnityEngine;

namespace KKAutoFit
{
    internal enum DisplayLanguage { 简体中文, English, 日本語 }

    internal static class UI
    {
        internal static ConfigEntry<DisplayLanguage> Language;
        internal static string T(string zh,string en,string ja)
        {
            switch(Language==null ? DisplayLanguage.简体中文 : Language.Value)
            {
                case DisplayLanguage.English: return en;
                case DisplayLanguage.日本語: return ja;
                default: return zh;
            }
        }
        // Translate when drawing so an open card can switch languages without a refit.
        internal static string Source(string source)
        {
            switch(source)
            {
                case "手动微调":return T(source,"Manual","手動調整");
                case "外部调整":return T(source,"External","外部設定");
                case "Stiletto 预设":return T(source,"Stiletto preset","Stiletto プリセット");
                case "随卡微调":return T(source,"Card adjustment","カードの微調整");
                case "随卡测量":return T(source,"Card measurement","カードの測定値");
                case "自动缓存":return T(source,"Cache","キャッシュ");
                case "手动设定":return T(source,"Saved fit","保存済み");
                case "现场计算中":return T(source,"Measuring","計測中");
                case "采样不足":return T(source,"Insufficient data","計測点不足");
                case "网格 + 卡内脚型":return T(source,"Mesh + card","メッシュとカード");
                case "现场计算":return T(source,"Live fit","自動計測");
                default:return T("待确认","Pending","確認中");
            }
        }
    }

    public sealed partial class FitPlugin
    {
        DisplayLanguage appliedLanguage;
        bool tuning,details,advanced,confirmClear;
        GUIStyle buttonStyle,activeStyle,textStyle,captionStyle,numberStyle,centerStyle,boxStyle;
        readonly System.Collections.Generic.List<Texture2D> skins=new System.Collections.Generic.List<Texture2D>();
        static string T(string cn,string en,string ja) { return UI.T(cn,en,ja); }

        Texture2D Pixel(byte r,byte g,byte b)
        {
            var tex=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
            tex.hideFlags=HideFlags.HideAndDontSave;tex.SetPixel(0,0,new Color32(r,g,b,255));
            tex.Apply(false,true);skins.Add(tex);return tex;
        }
        static GUIStyle Text(int size,Color color,bool center=false,bool bold=false)
        {
            var s=new GUIStyle(GUI.skin.label);
            s.fontSize=size;s.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            s.normal.textColor=color;s.hover.textColor=color;
            s.alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
            s.wordWrap=false;s.clipping=TextClipping.Clip;s.padding=new RectOffset(3,3,1,1);
            s.margin=new RectOffset(1,1,2,2);
            return s;
        }
        void PanelStyles()
        {
            EnsureStyles();
            if(buttonStyle!=null && buttonStyle.normal.background) return;
            var ink=new Color32(32,50,74,255);
            textStyle=Text(13,ink);
            captionStyle=Text(12,new Color32(62,84,110,255));
            numberStyle=Text(17,new Color32(18,89,148,255),true,true);
            centerStyle=Text(12,ink,true);
            buttonStyle=Text(13,ink,true);
            buttonStyle.margin=new RectOffset(3,3,3,3);
            buttonStyle.normal.background=Pixel(225,235,245);
            buttonStyle.hover.background=Pixel(199,223,244);
            buttonStyle.active.background=Pixel(21,72,117);
            buttonStyle.active.textColor=Color.white;
            activeStyle=new GUIStyle(buttonStyle);
            activeStyle.normal.textColor=activeStyle.hover.textColor=Color.white;
            activeStyle.normal.background=Pixel(36,103,162);
            activeStyle.hover.background=Pixel(29,87,142);
            boxStyle=new GUIStyle(GUIStyle.none);
            boxStyle.padding=new RectOffset(6,6,7,7);
            boxStyle.margin=new RectOffset(2,2,6,6);
            boxStyle.normal.background=Pixel(239,244,250);
        }
        bool Button(string label,float width=0,bool accent=false)
        {
            return GUILayout.Button(label,accent?activeStyle:buttonStyle,
                width>0?GUILayout.Width(width):GUILayout.ExpandWidth(true),GUILayout.Height(27));
        }
        void Label(string label) { GUILayout.Label(label,textStyle,GUILayout.Height(22)); }
        void Hint(string label) { GUILayout.Label(label,captionStyle,GUILayout.Height(20)); }
        void Toggle(ConfigEntry<bool> entry,string title)
        {
            GUILayout.BeginHorizontal();
            Label(title);GUILayout.FlexibleSpace();
            bool value=entry.Value;
            if(Button(value?T("开启","On","オン"):T("关闭","Off","オフ"),62,value)) entry.Value=!value;
            GUILayout.EndHorizontal();
        }
        void KeyHint(string title,KeyboardShortcut key,bool map)
        {
            GUILayout.BeginHorizontal();
            Hint(title);GUILayout.FlexibleSpace();Label(KeyLabel(key,map));
            GUILayout.EndHorizontal();
        }
        void OnGUI()
        {
            DrawComparisonNotice();
            if(!visible) return;
            rect.width=Mathf.Min(396,Screen.width-8);
            float height=page==1?(advanced?536:380):(tuning?514:details?354:278);
            rect.height=Mathf.Min(height,Screen.height-8);
            rect.x=Mathf.Clamp(rect.x,0,Screen.width-rect.width);
            rect.y=Mathf.Clamp(rect.y,0,Screen.height-rect.height);
            int depth=GUI.depth;
            Color old=GUI.color,content=GUI.contentColor,background=GUI.backgroundColor;
            try
            {
                GUI.depth=-1000;
                GUI.color=GUI.contentColor=GUI.backgroundColor=Color.white;
                PanelStyles();
                rect=GUI.Window(GetInstanceID(),rect,Draw,GUIContent.none,panelStyle);
                GameContext.EatInput(rect,comparing!=null);
            }
            finally
            {
                GUI.color=old;GUI.contentColor=content;GUI.backgroundColor=background;GUI.depth=depth;
            }
        }
        void Draw(int id)
        {
            GUI.Label(new Rect(14,5,200,26),"KK AutoFit",titleStyle);
            GUI.Label(new Rect(rect.width-155,5,112,26),SceneLabel(),centerStyle);
            if(GUI.Button(new Rect(rect.width-37,6,26,23),"×",buttonStyle))visible=false;
            GUILayout.BeginArea(new Rect(12,34,rect.width-24,rect.height-44));
            GUILayout.BeginHorizontal();
            if(Button(T("校正","Fit","補正"),0,page==0)) SelectPage(0);
            if(Button(T("设置","Settings","設定"),0,page==1)) SelectPage(1);
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            if(page==1)
            {
                GUILayout.BeginHorizontal();
                for(int i=0;i<3;i++)
                    if(Button(((DisplayLanguage)i).ToString(),0,i==(int)UI.Language.Value))
                        UI.Language.Value=(DisplayLanguage)i;
                GUILayout.EndHorizontal();
            }
            scroll=GUILayout.BeginScrollView(scroll);
            if(page==1)Settings();
            else MainPage();
            GUILayout.EndScrollView();GUILayout.EndArea();
            GUI.DragWindow(new Rect(0,0,rect.width-40,32));
        }
        void SelectPage(int index)
        {
            if(page==index)return;
            page=index;scroll=Vector2.zero;confirmClear=false;
        }
        static string SceneLabel()
        {
            if(GameContext.Maker)return T("编辑器","Maker","キャラメイク");
            if(GameContext.Studio)return T("工作室","Studio","スタジオ");
            if(InMap())return T("大地图","Map","マップ");
            return T("主游戏","Game","ゲーム");
        }
        void Metric(string title,string value)
        {
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.Label(title,centerStyle,GUILayout.Height(20));
            GUILayout.Label(value,numberStyle,GUILayout.Height(26));
            GUILayout.EndVertical();
        }
        void MainPage()
        {
            int n=Characters.Count;
            bool map=InMap();
            if(n==0) { Label(T("等待载入角色","Waiting for a character","キャラクターの読み込み待ち"));return; }
            if(map && mapSelection)selected=Characters.IndexOf(mapSelection);
            GUILayout.BeginHorizontal();
            if(Button("‹",30))selected--;
            if(Button("›",30))selected++;
            selected=(selected+n)%n;
            var ctl=Characters[selected];
            if(map)mapSelection=ctl;
            Label((selected+1)+" / "+n+"    "+(ctl?ctl.Title:"…"));
            GUILayout.FlexibleSpace();
            if(Button(T("重测","Refresh","再測定"),86) && ctl)ctl.Schedule(true);
            GUILayout.EndHorizontal();
            if(!ctl)return;
            if(map && CanUseMapKey(mapCompare.Value) && !mapCompare.Value.Equals(mapPanel.Value))
                Hint(T("按住对比    ","Hold to compare    ","長押しで比較    ")+KeyLabel(mapCompare.Value,true));
            if(ctl.Comparing)
            {
                Label(T("校正前","Before","補正前"));return;
            }
            if(ctl.Paused)
            {
                if(Button("ON",0,true))ctl.TogglePause();
                return;
            }
            var s=ctl.Shoes;
            if(s.Ready && Heels.Value)
            {
                GUILayout.BeginVertical(boxStyle);
                Label(s.Label=="未命名鞋型"?T("未命名鞋型","Unnamed shoes","名称未設定の靴"):s.Label);
                GUILayout.BeginHorizontal();
                Metric(T("脚踝","Ankle","足首"),s.Value.Angle.ToString("0.##")+"°");
                Metric(T("抬升","Lift","高さ"),(s.Value.Height*1000).ToString("0.#")+" mm");
                Metric(T("压趾","Toe","つま先"),s.Value.Toe.ToString("0.##")+"°");
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();

            }
            else if(!Heels.Value)Label(T("鞋型校正已关闭","Shoe fitting off","靴の補正オフ"));
            else if(ctl.V2.Owns)Label(T("当前由 Stiletto 2.x 校正","Stiletto 2.x is in control","Stiletto 2.x で補正中"));
            else if(!Stiletto13.Native && Stiletto13.Info==null)Label(T("Stiletto 版本不兼容","Incompatible Stiletto version","Stiletto のバージョンが非対応です"));
            else if(ctl.Bare.FullSole)Label(T("已识别附加鞋底","Accessory sole detected","アクセサリーの靴底を検出"));
            else Label(T("未穿鞋或正在换装","No shoes or changing outfit","靴なし、または着替え中"));
            GUILayout.BeginHorizontal();
            bool pause=Button("OFF");
            if(s.Ready && Heels.Value)
            {
                if(Button(T("详情","Details","詳細"),0,details)) {details=!details;tuning=false;}
                if(Button(T("微调","Adjust","微調整"),0,tuning)) {tuning=!tuning;details=false;}
            }
            GUILayout.EndHorizontal();
            if(pause) { ctl.TogglePause();return; }
            if(!s.Ready || !Heels.Value)return;
            if(details)
            {
                Hint(s.Route);Hint(s.Evidence);
                if(s.Preview.Remaining!=0)Hint(T("调整高度…","Adjusting height…","高さを調整中…"));
                else if(s.Upper.Moved>0)Hint(T("鞋面避让","Shoe clearance","靴の干渉補正")+"   "+s.Upper.MaxMillimeters.ToString("0.#")+" mm");
            }
            if(tuning)AdjustShoes(ctl);
        }

        void Settings()
        {
            GUILayout.Space(3);
            Toggle(Heels,ConfigText.Title("Enabled"));
            Toggle(Upper,ConfigText.Title("Maker shoe upper"));
            if(HasGuard)Toggle(Guard,ConfigText.Title("Limit Pushup"));
            Toggle(Eyes,ConfigText.Title("Eye draw order"));
            GUILayout.BeginVertical(boxStyle);
            Hint(T("快捷键   ·   F1","Shortcuts   ·   F1","キー設定   ·   F1"));
            KeyHint(ConfigText.Title("Map panel"),mapPanel.Value,true);
            KeyHint(ConfigText.Title("Map compare"),mapCompare.Value,true);
            KeyHint(ConfigText.Title("Panel"),hotkey.Value,false);
            if(CanUseMapKey(mapPanel.Value) && mapPanel.Value.Equals(mapCompare.Value))
                Hint(T("按键重复，面板优先","Duplicate shortcut. Panel takes priority.","キーが重複しています。パネルを優先します"));
            GUILayout.EndVertical();
            if(Button((advanced?"−  ":"+  ")+T("高级设置","Advanced","詳細設定")))
            { advanced=!advanced;confirmClear=false; }
            if(!advanced)return;
            Toggle(AutoFlags,ConfigText.Title("Auto scene flags"));
            if(Stiletto13.Info!=null)Toggle(Keep,ConfigText.Title("Keep existing"));
            if(CardFits.Available && GameContext.Maker)Toggle(ShareFits,ConfigText.Title("Save fits on cards"));
            Toggle(AutoCache,ConfigText.Title("Auto cache fitted shoes"));
            Toggle(Stand,ConfigText.Title("Maker stand preview"));
            Toggle(Straight,ConfigText.Title("Straighten basic stance"));
            Toggle(Refine,ConfigText.Title("Maker contact"));
            Toggle(CardPose,ConfigText.Title("Maker card foot pose"));
            Toggle(Bare,ConfigText.Title("Bare foot contact"));
            Toggle(Accessories,ConfigText.Title("Accessory renderer"));
            Toggle(View,ConfigText.Title("Maker viewport"));
            Floor.Value=(int)Step(T("参考踝高","Ankle reference","足首の基準高"),Floor.Value,1,25,55," mm",false);
            if(HasGuard)Change.Value=(int)Step(T("Pushup 变化上限","Pushup limit","Pushup 変化上限"),Change.Value,1,0,100," %",false);
            if(confirmClear)
            {
                Hint(T("仅清除自动缓存，保留单鞋设定","Saved shoe overrides will be kept.","個別の靴設定は残ります"));
                GUILayout.BeginHorizontal();
                if(Button(T("确认清除","Confirm","削除する"))) { Cache.ClearAll();Rescan(false);confirmClear=false; }
                if(Button(T("取消","Cancel","キャンセル")))confirmClear=false;
                GUILayout.EndHorizontal();
            }
            else if(Button(T("清除自动缓存","Clear automatic cache","自動キャッシュを削除")+"  ("+Cache.Count+")"))confirmClear=true;
            if(Button(T("恢复校正默认值","Reset fit settings","補正設定を初期化")))
            {
                Heels.Value=Keep.Value=Guard.Value=Stand.Value=Refine.Value=CardPose.Value=Bare.Value=Straight.Value=Upper.Value=AutoFlags.Value=AutoCache.Value=Eyes.Value=Accessories.Value=View.Value=true;
                ShareFits.Value=true;Floor.Value=40;Change.Value=22;confirmClear=false;
            }
        }
        float Step(string title,float value,float step,float lo,float hi,string unit,bool zero=true)
        {
            GUILayout.BeginHorizontal();
            Label(title);GUILayout.FlexibleSpace();
            GUILayout.Label(value.ToString("0.##")+unit,centerStyle,GUILayout.Width(80),GUILayout.Height(26));
            if(Button("−",36))value-=step;
            if(Button("+",36))value+=step;
            if(zero && Button(T("归零","Zero","ゼロ"),51))value=0;
            GUILayout.EndHorizontal();
            return Mathf.Clamp(value,lo,hi);
        }
        void AdjustShoes(FitController ctl)
        {
            var s=ctl.Shoes;
            if(Button(fine?T("精调步长","Fine steps","細かく調整"):T("标准步长","Normal steps","通常の調整"),0,fine))fine=!fine;
            float angle=fine?.25f:1f,mm=fine?.5f:2f;
            Axis(s,0,T("脚踝","Ankle","足首"),s.Value.Angle,angle,"°");
            Axis(s,1,T("抬升","Lift","高さ"),s.Value.Height*1000,mm," mm");
            Axis(s,2,T("压趾","Toe","つま先"),s.Value.Toe,angle,"°");
            if(GameContext.Maker && Stand.Value && s.Preview.Recent)
            {
                if(s.Preview.Basic && Button(T("双脚回正并校准贴地","Align both feet and calibrate","両足を揃えて接地補正")))s.Balance();
                if(!s.Preview.StandingPose)Hint(T("此动作保留原高度","This pose keeps its height.","このポーズでは高さを維持します"));
                var t=s.Trim;
                t.Turn=Step(T("脚掌旋转 Y","Turn Y","足の回転 Y"),t.Turn,.5f,-15,15,"°");
                t.Roll=Step(T("脚底侧倾 Z","Roll Z","足の傾き Z"),t.Roll,.5f,-12,12,"°");
                t.FootZ=Step(T("脚掌前后","Foot depth","足の前後"),t.FootZ,.5f,-12,12," mm");
                t.ToeY=Step(T("脚趾上下","Toe height","つま先の高さ"),t.ToeY,.5f,-10,10," mm");
                t.Length=Step(T("脚趾长度","Toe length","つま先の長さ"),t.Length,1,-20,30,"%");
                if(!s.Trim.Equals(t))s.SetTrim(t);
                GUILayout.BeginHorizontal();
                if(Button(T("重置五项","Reset five axes","5 項目をリセット")))s.SetTrim(new ShoeTrim());
                if(s.Preview.Basic && Button(T("校准贴地","Calibrate","接地補正")))s.Calibrate();
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if(Button(T("记住这双鞋","Save fit","保存"),0,true))s.Save(false);
            if(Button(T("清除单鞋设定","Clear fit","保存値を削除")))s.Save(true);
            if(Button(T("按鞋底重算","Recalculate","再計算")))s.Refit(ctl.ChaControl);
            GUILayout.EndHorizontal();
        }
        void Axis(ShoeState s,int axis,string label,float current,float step,string unit)
        {
            GUILayout.BeginHorizontal();
            Label(label);GUILayout.FlexibleSpace();
            GUILayout.Label(current.ToString("0.##")+unit,centerStyle,GUILayout.Width(80),GUILayout.Height(26));
            float delta=0;
            if(Button("−"+step.ToString("0.##"),65))delta=-step;
            if(Button("+"+step.ToString("0.##"),65))delta=step;
            if(axis==2 && Button(T("归零","Zero","ゼロ"),51))delta=-current;
            if(delta!=0)s.Adjust(axis==0?delta:0,axis==1?delta:0,axis==2?delta:0);
            GUILayout.EndHorizontal();
        }
    }
}
