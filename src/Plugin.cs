using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

[assembly: AssemblyTitle("KK AutoFit")]
[assembly: AssemblyVersion("1.0.2.2")]

namespace KKAutoFit
{
    // Unity 5.6 updates the visible skinned mesh before Camera.onPreCull.
    // Run separately from FitController.Update so rollback still precedes animation.
    // Restore MakerViewport only at WaitForEndOfFrame (strictly AFTER OnRenderImage
    // blits the full-frame RenderTexture to the screen, never in Camera.onPostRender).
    [DefaultExecutionOrder(32000)]
    internal sealed class StandPass : MonoBehaviour
    {
        static readonly WaitForEndOfFrame EndOfFrame=new WaitForEndOfFrame();
        void OnEnable() { StartCoroutine(RestoreViewport()); }
        IEnumerator RestoreViewport()
        {
            while(enabled)
            {
                yield return EndOfFrame;
                MakerViewport.End();
            }
        }
        void LateUpdate() { FitPlugin.ShowShoes();MakerViewport.Begin(); }
    }

    [BepInPlugin(Id,"KK AutoFit","1.0.2.2")]
    [BepInDependency("marco.kkapi",BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.bepis.bepinex.extendedsave",BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.essu.stiletto",BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.deathweasel.bepinex.pushup",BepInDependency.DependencyFlags.SoftDependency)]
    [BepInProcess("Koikatu.exe"),BepInProcess("CharaStudio.exe")]
    public sealed partial class FitPlugin : BaseUnityPlugin
    {
        internal const string Id="local.kk.autofit";
        internal static readonly List<FitController> Characters=new List<FitController>();
        internal static ConfigEntry<bool> Heels,Keep,AutoFlags,AutoCache,Guard,Stand,Refine,Eyes,Accessories,Bare,CardPose,Straight;
        internal static ConfigEntry<bool> View,Upper,ShareFits;
        internal static ConfigEntry<int> Floor,Change;
        internal static ConfigEntry<string> Profiles;
        internal static readonly ShoeCache Cache=new ShoeCache();
        internal static bool Running,HasGuard;
        static FitPlugin self;
        static int warnings;
        ConfigEntry<KeyboardShortcut> hotkey;
        ConfigEntry<bool> verbose;
        Harmony harmony;
        StandPass standPass;
        int selected,page;
        long previous;
        bool visible;
        bool fine;
        Texture2D panelBackground;
        GUIStyle panelStyle,titleStyle;
        Rect rect=new Rect(26,65,456,490);
        Vector2 scroll;
        internal static void Log(string s) { if(self && self.verbose.Value) self.Logger.LogInfo(s); }
        internal static void Warn(Exception e) { if(self && warnings++<10) self.Logger.LogWarning(e); }
        ConfigEntry<int> Number(string section,string key,int n,int min,int max)
        {
            return Config.Bind(section,key,n,ConfigText.Describe(key,new AcceptableValueRange<int>(min,max)));
        }
        void Awake()
        {
            self=this;
            UI.Language=Config.Bind("1 General","Language",DisplayLanguage.简体中文,ConfigText.Describe("Language"));
            appliedLanguage=UI.Language.Value;
            hotkey=Config.Bind("1 General","Panel",new KeyboardShortcut(KeyCode.F8,KeyCode.LeftControl),ConfigText.Describe("Panel"));
            BindMapKeys();
            verbose=Config.Bind("1 General","Verbose",false,ConfigText.Describe("Verbose"));
            View=Config.Bind("1 General","Maker viewport",true,ConfigText.Describe("Maker viewport"));
            MakerViewport.External=Chainloader.PluginInfos.ContainsKey("codex.kk.makerfullscreencam");
            Heels=Config.Bind("2 Shoes","Enabled",true,ConfigText.Describe("Enabled"));
            Keep=Config.Bind("2 Shoes","Keep existing",true,ConfigText.Describe("Keep existing"));
            AutoFlags=Config.Bind("2 Shoes","Auto scene flags",true,ConfigText.Describe("Auto scene flags"));
            ShareFits=Config.Bind("2 Shoes","Save fits on cards",true,ConfigText.Describe("Save fits on cards"));
            AutoCache=Config.Bind("2 Shoes","Auto cache fitted shoes",true,ConfigText.Describe("Auto cache fitted shoes"));
            Cache.Init(System.IO.Path.Combine(Paths.ConfigPath,"KK_AutoFit_AutoCache.txt"));
            Stand=Config.Bind("2 Shoes","Maker stand preview",true,ConfigText.Describe("Maker stand preview"));
            Straight=Config.Bind("2 Shoes","Straighten basic stance",true,ConfigText.Describe("Straighten basic stance"));
            Refine=Config.Bind("2 Shoes","Maker contact",true,ConfigText.Describe("Maker contact"));
            Floor=Number("2 Shoes","Ankle reference mm",40,25,55);
            Profiles=Config.Bind("2 Shoes","Profiles","",ConfigText.Describe("Profiles"));
            CardPose=Config.Bind("2 Shoes","Maker card foot pose",true,ConfigText.Describe("Maker card foot pose"));
            Bare=Config.Bind("2 Shoes","Bare foot contact",true,ConfigText.Describe("Bare foot contact"));
            Guard=Config.Bind("3 Shape","Limit Pushup",true,ConfigText.Describe("Limit Pushup"));
            Change=Number("3 Shape","Maximum delta",22,0,100);
            Upper=Config.Bind("4 Clothes","Maker shoe upper",true,ConfigText.Describe("Maker shoe upper"));
            Eyes=Config.Bind("5 Model","Eye draw order",true,ConfigText.Describe("Eye draw order"));
            Accessories=Config.Bind("5 Model","Accessory renderer",true,ConfigText.Describe("Accessory renderer"));
            harmony=new Harmony(Id);
            try { AccessoryFix.Init(harmony); } catch(Exception e) { Warn(e); }
            try { Stiletto13.Init(harmony); MakerPreview.Setup(Stiletto13.Info,harmony); } catch(Exception e) { Warn(e); }
            if(Chainloader.PluginInfos.ContainsKey("com.deathweasel.bepinex.pushup"))
                try { ShapeGuard.Patch(harmony); HasGuard=true; } catch(Exception e) { Warn(e); }
            ConfigText.Refresh();
            previous=ConfigHash();
            Running=true;
            standPass=gameObject.AddComponent<StandPass>();
            GameContext.Init(harmony);
            CardFits.Init(harmony);
            Logger.LogInfo("KK AutoFit ready | Built-in fitting="+Stiletto13.Native+" | Stiletto 1.3="+(Stiletto13.Info!=null)+" | Stiletto 2.x="+Stiletto2.Available+" | Card data="+CardFits.Available+" | Pushup="+HasGuard+" | Panel="+hotkey.Value+" | Map="+mapPanel.Value+" | Compare="+mapCompare.Value);
        }
        void OnDestroy()
        {
            EndComparison();
            Running=false;
            CardFits.Close();
            MakerViewport.Release();
            if(standPass) Destroy(standPass);
            foreach(var tex in skins) if(tex) Destroy(tex);
            skins.Clear();
            foreach(var c in Characters.ToArray()) if(c) { Stiletto13.ReleaseFlags(c);c.ClearRepairs();c.Shoes.Reset(); }
            if(harmony!=null) harmony.UnpatchSelf();
        }
        static long ConfigHash()
        {
            return (Heels.Value?1:0)+(Keep.Value?2:0)+(Guard.Value?4:0)+
                (Floor.Value<<4)+(Change.Value<<24)
                +(Stand.Value?1L<<31:0)+(Refine.Value?1L<<32:0)+(CardPose.Value?1L<<33:0)+(Straight.Value?1L<<34:0)+(Upper.Value?1L<<35:0)
                +(AutoFlags.Value?1L<<37:0)+(AutoCache.Value?1L<<38:0);
        }
        internal static void Rescan(bool refreshShape)
        {
            foreach(var c in Characters.ToArray()) if(c)
            {
                try
                {
                    if(!Heels.Value || !AutoFlags.Value) Stiletto13.ReleaseFlags(c);
                    if(refreshShape && HasGuard && c.ChaControl)
                    {
                        c.Limited=false;
                        ShapeGuard.Refresh(c.ChaControl);
                    }
                    c.Schedule(true);
                }
                catch(Exception e) { Warn(e); }
            }
        }
        internal static void ShowShoes()
        {
            if(!Running) return;
            bool inMaker=GameContext.Maker;
            for(int i=0;i<Characters.Count;i++)
            {
                var c=Characters[i];
                if(c && c.enabled && !c.Paused && c.ChaControl)
                    try
                    {
                        if(c.V2.Defer(c))continue;
                        if(inMaker && Stand.Value)
                        {
                            // Never mutate bones while KKABMX CollectBaselineCo is still
                            // capturing clean baselines at WaitForEndOfFrame.
                            if(!AbmxBridge.NeedsBaseline(c.ChaControl))
                            {
                                // Keep the leg pass alive across shoe swaps and empty slots.
                                // Re-apply if KKABMX overwrote bones after FinalIK's PostUpdate.
                                StandLegs.Apply(c.ChaControl);
                                if(Heels.Value)
                                {
                                    if(c.Shoes.Ready)
                                    {
                                        c.Bare.Clear();c.Shoes.Render(c.ChaControl);
                                        if(!c.Shoes.Preview.Shown) c.Shoes.HidePreview(c.Accessories);
                                    }
                                    else if(Bare.Value) c.Bare.Render(c.ChaControl);
                                    else c.Bare.Clear();
                                }
                            }
                        }
                        else if(!inMaker && Heels.Value && c.Shoes.Ready)
                        {
                            c.Shoes.RenderScene(c.ChaControl);
                        }
                    }
                    catch(Exception e) { Warn(e); }
            }
        }
        void Update()
        {
            MakerViewport.End();
            if(appliedLanguage!=UI.Language.Value)
            {
                appliedLanguage=UI.Language.Value;
                mapNotice=null;
                ConfigText.Refresh();
            }
            UpdateShortcuts(Input.anyKeyDown);
            long hash=ConfigHash();
            if(hash!=previous)
            {
                bool shape=((hash^previous)&(4|(127<<24)))!=0;
                previous=hash;Rescan(shape);
            }
        }
        void EnsureStyles()
        {
            if(panelBackground && panelStyle!=null) return;
            // Use the window's own background. A separate full-rect draw in
            // OnGUI can be composited in front of the entire IMGUI window.
            panelBackground=Pixel(252,252,250);
            panelStyle=new GUIStyle(GUIStyle.none);
            foreach(var state in new[]{panelStyle.normal,panelStyle.hover,panelStyle.active,panelStyle.focused,
                panelStyle.onNormal,panelStyle.onHover,panelStyle.onActive,panelStyle.onFocused})
                state.background=panelBackground;
            titleStyle=Text(15,new Color32(32,50,74,255),false,true);
        }
    }
}
