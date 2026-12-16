using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace KKAutoFit
{
    // 2.x has a different pose model from 1.3. Do not write its profiles,
    // animation flags (shared across characters), or IK callback delegates.
    internal sealed class Stiletto2
    {
        static Type infoType;
        static FieldInfo flags,dirty;
        static readonly string[] names={"Height","AnkleAngle","ToesAngle","LegAngle",
            "ShoeScaleX","ShoeScaleY","ShoeScaleZ","ShoeAngle",
            "ShoeTranslateY","ShoeTranslateZ","ShoeShearY","ShoeShearZ"};
        static readonly MethodInfo[] values=new MethodInfo[names.Length];
        static readonly string[] flagNames={"ACTIVE","ANKLE_ROLL","TOE_ROLL","HEIGHT","KNEE_BEND","CUSTOM_POSE"};
        static readonly MethodInfo[] switches=new MethodInfo[flagNames.Length];
        internal static bool Available { get { return infoType!=null; } }
        internal static bool Init(Type type,Harmony harmony)
        {
            const BindingFlags all=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
            flags=type.GetField("flags",all);
            dirty=type.GetField("_shoeDirty",all);
            if(dirty!=null && dirty.FieldType!=typeof(bool))dirty=null;
            MethodInfo post=type.GetMethod("PostUpdate",all,null,Type.EmptyTypes,null);
            MethodInfo warp=type.GetMethod("UpdateShoeWarp",all,null,Type.EmptyTypes,null);
            if(flags==null || post==null || warp==null || !typeof(Component).IsAssignableFrom(type))return false;
            for(int i=0;i<values.Length;i++)
            {
                PropertyInfo p=type.GetProperty(names[i],all);
                if(p==null || p.PropertyType!=typeof(float) || (values[i]=p.GetGetMethod())==null)return false;
            }
            for(int i=0;i<switches.Length;i++)
            {
                PropertyInfo p=flags.FieldType.GetProperty(flagNames[i],all);
                if(p==null || p.PropertyType!=typeof(bool) || (switches[i]=p.GetGetMethod())==null)return false;
            }
            harmony.Patch(post,prefix:new HarmonyMethod(typeof(Stiletto2),"BeforePost"));
            harmony.Patch(warp,prefix:new HarmonyMethod(typeof(Stiletto2),"BeforeWarp"));
            infoType=type;
            return true;
        }

        Component info;
        object row;
        Func<float>[] read;
        Func<bool>[] enabled;
        bool failed;
        internal bool Owns { get; private set; }
        static Func<T>[] Bind<T>(object target,MethodInfo[] methods)
        {
            var result=new Func<T>[methods.Length];
            for(int i=0;i<methods.Length;i++)
                result[i]=(Func<T>)Delegate.CreateDelegate(typeof(Func<T>),target,methods[i]);
            return result;
        }
        bool Priority(FitController ctl,Component source)
        {
            var c=ctl.ChaControl;
            if(!c || !c.loadEnd || c.fileStatus==null || c.fileStatus.clothesState==null)return true;
            int slot=c.fileStatus.shoesType==0?7:8;
            if(c.fileStatus.clothesState.Length<=slot || c.fileStatus.clothesState[slot]!=0)return false;
            if(!source)source=info?info:c.GetComponent(infoType);
            if(!source)return false;
            // Slider values reset before the next Update restores bind poses.
            // Wait for that restore before measuring or caching the clean shoe.
            if(Owns && dirty!=null && (bool)dirty.GetValue(source))return true;
            if(source!=info)
            {
                info=source;read=Bind<float>(source,values);
            }
            object current=flags.GetValue(source);
            if(current==null)return true;
            if(current!=row)
            {
                row=current;enabled=Bind<bool>(current,switches);
            }
            // Only a standard, enabled action with a neutral shoe is vacant.
            for(int i=0;i<enabled.Length;i++)
                if(enabled[i]()!=(i<4))return true;
            for(int i=0;i<read.Length;i++)
            {
                float n=read[i]();
                if(i>=1 && i<=3)n=Mathf.DeltaAngle(0,n);
                if(i>=4 && i<=6)n-=1f;
                if(!(Mathf.Abs(n)<.00001f))return true;
            }
            return false;
        }
        internal bool Defer(FitController ctl,Component source=null)
        {
            if(!Available)return false;
            if(failed)return true;
            try
            {
                bool take=Priority(ctl,source);
                if(take!=Owns)
                {
                    Owns=take;
                    ctl.ChangeDriver();
                }
                return take;
            }
            catch(Exception e)
            {
                // A destroyed rig or incompatible getter must not abort
                // Stiletto's own PostUpdate or shoe restoration.
                failed=Owns=true;
                FitPlugin.Warn(e);
                try { ctl.ChangeDriver(); } catch(Exception ex) { FitPlugin.Warn(ex); }
                return true;
            }
        }
        static void BeforeWarp(Component __instance)
        {
            if(!Available || !FitPlugin.Running || !__instance)return;
            // Release our mesh copies before 2.x writes the bind poses.
            var ctl=__instance.GetComponent<FitController>();
            if(ctl && ctl.enabled && !ctl.Paused)ctl.V2.Defer(ctl,__instance);
        }
        static bool BeforePost(Component __instance)
        {
            if(!Available || !FitPlugin.Running || !__instance)return true;
            var ctl=__instance.GetComponent<FitController>();
            if(!ctl || !ctl.enabled || ctl.Paused || !FitPlugin.Heels.Value)return true;
            // A neutral early callback resets the previous height and IK weights.
            // A late one would undo a pose that AutoFit has already displayed.
            if(!ctl.Shoes.Preview.Shown && !ctl.Bare.Shown)return true;
            return ctl.V2.Defer(ctl,__instance);
        }
    }
}
