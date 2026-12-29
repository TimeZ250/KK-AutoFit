using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace KKAutoFit
{
    // The game owns character lifetime. KKAPI, if loaded, only supplies the
    // precise Maker-ready flag and original card for partial loads.
    internal static class GameContext
    {
        static Func<bool> makerReady;
        static Func<ChaFile> lastCard;

        internal static void Init(Harmony harmony)
        {
            try
            {
                var api=PluginType("marco.kkapi","KKAPI.Maker.MakerAPI");
                if(api!=null)
                {
                    makerReady=Getter<bool>(api,"InsideAndLoaded");
                    lastCard=Getter<ChaFile>(api,"LastLoadedChaFile");
                }
            }
            catch(Exception e) { FitPlugin.Warn(e); }
            CardFootPose.Init();

            var attach=new HarmonyMethod(typeof(GameContext),"Attach");
            var invalidate=new HarmonyMethod(typeof(GameContext),"Invalidate");
            // BaseLoader also has a parameterless Initialize. Only the concrete
            // character initializer owns the lifecycle of this controller.
            harmony.Patch(CharacterMethod("Initialize",typeof(byte),typeof(int),typeof(bool),
                typeof(GameObject),typeof(int),typeof(int),typeof(ChaFileControl)),postfix:attach);
            // The synchronous Load and Reload wrappers also use these methods.
            // Release old mesh and pose ownership before the game replaces them.
            harmony.Patch(CharacterMethod("LoadAsync",typeof(bool),typeof(bool)),prefix:invalidate);
            harmony.Patch(CharacterMethod("ReloadAsync",typeof(bool),typeof(bool),typeof(bool),
                typeof(bool),typeof(bool)),prefix:invalidate);
            harmony.Patch(CharacterMethod("ChangeCoordinateType",typeof(ChaFileDefine.CoordinateType),typeof(bool)),
                postfix:new HarmonyMethod(typeof(GameContext),"CoordinateChanged"));
        }
        static MethodInfo CharacterMethod(string name,params Type[] parameters)
        {
            var method=typeof(ChaControl).GetMethod(name,
                BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Public,null,parameters,null);
            if(method==null) throw new MissingMethodException(typeof(ChaControl).FullName,name);
            return method;
        }
        internal static Type PluginType(string id,string name)
        {
            BepInEx.PluginInfo info;
            if(!Chainloader.PluginInfos.TryGetValue(id,out info) || info==null || !info.Instance) return null;
            return info.Instance.GetType().Assembly.GetType(name,false);
        }
        static Func<T> Getter<T>(Type type,string name)
        {
            var getter=type.GetMethod("get_"+name,BindingFlags.Public|BindingFlags.Static);
            if(getter==null || getter.ReturnType!=typeof(T)) return null;
            return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>),getter);
        }
        static void Attach(ChaControl __instance)
        {
            if(!__instance || !FitPlugin.Running) return;
            try
            {
                var existing=__instance.GetComponent<FitController>();
                if(!existing) __instance.gameObject.AddComponent<FitController>();
                else if(existing.isActiveAndEnabled) existing.Reload();
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        static void Invalidate(ChaControl __instance)
        {
            if(!__instance || !FitPlugin.Running) return;
            try
            {
                var controller=__instance.GetComponent<FitController>();
                if(controller && controller.isActiveAndEnabled) controller.Reload();
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        static void CoordinateChanged(ChaControl __instance,bool __result)
        {
            if(__result) Invalidate(__instance);
        }

        internal static ChaControl MakerCharacter
        {
            get
            {
                if(!Singleton<ChaCustom.CustomBase>.IsInstance()) return null;
                var custom=Singleton<ChaCustom.CustomBase>.Instance;
                return custom ? custom.chaCtrl : null;
            }
        }
        internal static bool Maker
        {
            get
            {
                if(makerReady!=null) return makerReady();
                var character=MakerCharacter;
                return character && character.loadEnd;
            }
        }
        internal static ChaFile LastCard(ChaControl wearer)
        {
            return lastCard!=null && Maker && MakerCharacter==wearer ? lastCard() : null;
        }
        internal static bool Studio { get { return Singleton<global::Studio.Studio>.IsInstance(); } }
        internal static bool MainGame
        {
            get { return !Studio && !Maker && Singleton<Manager.Game>.IsInstance(); }
        }
        internal static global::Studio.OCIChar Actor(ChaControl c)
        {
            if(!Studio || !c) return null;
            var studio=Singleton<global::Studio.Studio>.Instance;
            if(!studio || studio.dicInfo==null) return null;
            foreach(var item in studio.dicInfo.Values)
            {
                var actor=item as global::Studio.OCIChar;
                if(actor!=null && actor.charInfo==c) return actor;
            }
            return null;
        }
        internal static void EatInput(Rect rect,bool comparing)
        {
            var point=Input.mousePosition;
            if(!rect.Contains(new Vector2(point.x,Screen.height-point.y))) return;
            // ResetInputAxes also clears held keys. During a map comparison
            // consume the pointer event without interrupting the shortcut.
            if(!comparing) Input.ResetInputAxes();
            else if(Event.current.isMouse || Event.current.type==EventType.ScrollWheel) Event.current.Use();
        }
    }
}
