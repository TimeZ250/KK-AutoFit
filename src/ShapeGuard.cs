using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
namespace KKAutoFit
{
    // Called only when the installed Pushup plugin is available. Its own save
    // path passes BaseData. Never replace or change that argument.
    internal static class ShapeGuard
    {
        static Type controller;
        static FieldInfo baseData;
        static MethodInfo recalculate,copyTo;
        static PropertyInfo[] values;

        internal static void Patch(Harmony harmony)
        {
            var plugin=Chainloader.PluginInfos["com.deathweasel.bepinex.pushup"].Instance.GetType();
            controller=plugin.GetNestedType("PushupController");
            var data=plugin.GetNestedType("BodyData");
            if(controller==null || !typeof(Component).IsAssignableFrom(controller) || data==null ||
                !data.IsClass || data.GetConstructor(Type.EmptyTypes)==null)
                throw new MissingMemberException("Incompatible KK_Pushup");
            var m=AccessTools.Method(controller,"MapBodyInfoToChaFile",new[]{data});
            recalculate=controller.GetMethod("RecalculateBody",new[]{typeof(bool),typeof(bool)});
            copyTo=data.GetMethod("CopyTo",new[]{data});
            baseData=controller.GetField("BaseData");
            var current=controller.GetField("CurrentPushupData");
            if(m==null || m.IsStatic || recalculate==null || copyTo==null || baseData==null ||
                baseData.FieldType!=data || current==null || current.FieldType!=data)
                throw new MissingMemberException("Incompatible KK_Pushup");
            var names=new[]{"Size","VerticalPosition","HorizontalAngle","HorizontalPosition","VerticalAngle","Depth","Roundness"};
            values=new PropertyInfo[names.Length];
            for(int i=0;i<names.Length;i++)
            {
                var p=data.GetProperty(names[i]);
                if(p==null || p.PropertyType!=typeof(float) || !p.CanRead || !p.CanWrite)
                    throw new MissingMemberException(data.FullName,names[i]);
                values[i]=p;
            }
            harmony.Patch(m,prefix:new HarmonyMethod(typeof(ShapeGuard),"BindPrefix"));
        }
        // HarmonyX 2.9 only writes __args back for by-ref arguments. Bind the
        // exact ref type for Pushup's by-value argument without a DLL reference.
        static MethodInfo BindPrefix(MethodBase original)
        {
            return typeof(ShapeGuard).GetMethod("BeforeApply",BindingFlags.NonPublic|BindingFlags.Static)
                .MakeGenericMethod(original.GetParameters()[0].ParameterType);
        }
        internal static void Refresh(ChaControl c)
        {
            var component=c.GetComponent(controller);
            if(component && baseData.GetValue(component)!=null && c.objBody && c.loadEnd)
                recalculate.Invoke(component,new object[]{false,true});
        }
        static void BeforeApply<T>(Component __instance,ref T __0,T ___BaseData,T ___CurrentPushupData) where T:class,new()
        {
            try
            {
                if(!FitPlugin.Guard.Value) return;
                var ctl=__instance.GetComponent<FitController>();
                if(ctl && ctl.Paused) return;
                if(!object.ReferenceEquals(__0,___CurrentPushupData))
                {
                    if(ctl && object.ReferenceEquals(__0,___BaseData)) ctl.Limited=false;
                    return;
                }
                bool changed;
                __0=Limit(___BaseData,__0,FitPlugin.Change.Value*.01f,out changed);
                if(ctl) ctl.Limited=changed;
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        internal static T Limit<T>(T b,T p,float d,out bool changed) where T:class,new()
        {
            changed=false;
            if(b==null || p==null || object.ReferenceEquals(b,p)) return p;
            T q=null;
            foreach(var prop in values)
            {
                float target=(float)prop.GetValue(p,null);
                float value=ShapeLimit.Clamp((float)prop.GetValue(b,null),target,d);
                if(value==target) continue;
                if(q==null) { q=new T();copyTo.Invoke(p,new object[]{q}); }
                prop.SetValue(q,value,null);
            }
            changed=q!=null;
            return q??p;
        }
    }
}
