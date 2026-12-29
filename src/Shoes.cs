using System;
using System.Collections;
using System.Reflection;
using System.Text;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
namespace KKAutoFit
{
    internal static class AbmxBridge
    {
        const BindingFlags Any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        static bool probed;
        static Type controllerType;
        static FieldInfo baselineKnown,rotMod;
        static PropertyInfo needsBaseline;
        static MethodInfo getModifier,getCoordMod;

        static void Ensure()
        {
            if(probed) return;
            probed=true;
            try
            {
                if(!Chainloader.PluginInfos.ContainsKey("KKABMX.Core")) return;
                Assembly dll=Chainloader.PluginInfos["KKABMX.Core"].Instance.GetType().Assembly;
                Type bc=dll.GetType("KKABMX.Core.BoneController");
                Type bm=dll.GetType("KKABMX.Core.BoneModifier");
                Type bmd=dll.GetType("KKABMX.Core.BoneModifierData");
                if(bc==null || bm==null || bmd==null) return;
                baselineKnown=bc.GetField("_baselineKnown",Any);
                needsBaseline=bc.GetProperty("NeedsBaselineUpdate",Any);
                getModifier=bc.GetMethod("GetModifier",Any,null,new Type[]{typeof(string)},null);
                getCoordMod=bm.GetMethod("GetModifier",Any,null,new Type[]{typeof(ChaFileDefine.CoordinateType)},null);
                rotMod=bmd.GetField("RotationModifier",Any);
                if(getModifier!=null && getCoordMod!=null && rotMod!=null) controllerType=bc;
            }
            catch(Exception) { controllerType=null; }
        }

        internal static bool NeedsBaseline(ChaControl c)
        {
            Ensure();
            if(controllerType==null || !c) return false;
            try
            {
                Component bc=c.GetComponent(controllerType);
                if(!bc || (bc is Behaviour && !((Behaviour)bc).isActiveAndEnabled)) return false;
                if(baselineKnown!=null)
                {
                    object known=baselineKnown.GetValue(bc);
                    if(known==null || !(bool)known) return true;
                }
                if(needsBaseline!=null && (bool)needsBaseline.GetValue(bc,null)) return true;
            }
            catch(Exception) { }
            return false;
        }

        // Return average symmetric foot pitch already applied by KKABMX, or 0.
        internal static float FootPitch(ChaControl c)
        {
            Ensure();
            if(controllerType==null || !c || c.fileStatus==null) return 0f;
            try
            {
                Component bc=c.GetComponent(controllerType);
                if(!bc) return 0f;
                var coord=(ChaFileDefine.CoordinateType)c.fileStatus.coordinateType;
                object ml=getModifier.Invoke(bc,new object[]{"cf_j_foot_L"});
                object mr=getModifier.Invoke(bc,new object[]{"cf_j_foot_R"});
                if(ml==null || mr==null) return 0f;
                object dl=getCoordMod.Invoke(ml,new object[]{coord});
                object dr=getCoordMod.Invoke(mr,new object[]{coord});
                if(dl==null || dr==null) return 0f;
                float xl=((Vector3)rotMod.GetValue(dl)).x;
                float xr=((Vector3)rotMod.GetValue(dr)).x;
                if(xl>=4f && xr>=4f && Math.Abs(xl-xr)<=5f) return (xl+xr)*.5f;
            }
            catch(Exception) { }
            return 0f;
        }
    }

    internal static class Stiletto13
    {
        internal static Type Info;
        // Pick one driver for the session. Never race a late-loading HeelInfo.
        internal static bool Native { get; private set; }
        static FieldInfo height,ankle,toes,leg,flags,active,ankleOn,toeOn,heightOn,kneeBend,worn,bodyField;
        static FieldInfo footLField,footRField,dictAnimFlags,guiActive;
        static PropertyInfo name,pathProp,animProp,keyProp;
        static MethodInfo set,refresh;
        static object[] boxedFlags;
        static Dictionary<string,byte> clipIndex,hCtrlIndex;
        static bool indicesBuilt;
        static readonly HashSet<string> sessionMuted=new HashSet<string>(StringComparer.Ordinal);
        const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        const BindingFlags StaticFlags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
        internal static void Init(Harmony harmony)
        {
            Native=!Chainloader.PluginInfos.ContainsKey("com.essu.stiletto");
            if(Native) return;
            Assembly dll=Chainloader.PluginInfos["com.essu.stiletto"].Instance.GetType().Assembly;
            Type t=dll.GetType("Stiletto.HeelInfo");
            if(t==null) return;
            if(dll.GetName().Version.Major==2)
            {
                Native=Stiletto2.Init(t,harmony);
                return;
            }
            name=t.GetProperty("heelName",Flags);
            pathProp=t.GetProperty("pathName",Flags);
            animProp=t.GetProperty("animationName",Flags);
            keyProp=t.GetProperty("key",Flags);
            toes=t.GetField("angleB",Flags);
            ankle=t.GetField("angleA",Flags); leg=t.GetField("angleLeg",Flags); height=t.GetField("height",Flags);
            worn=t.GetField("active",Flags); bodyField=t.GetField("body",Flags);
            footLField=t.GetField("footL",Flags); footRField=t.GetField("footR",Flags);
            set=t.GetMethod("UpdateValues",Flags,null,new Type[]{typeof(float),typeof(float),typeof(float)},null);
            MethodInfo setup=t.GetMethod("Setup",Flags,null,new Type[]{typeof(string),typeof(ChaControl),typeof(float),typeof(float),typeof(float)},null);
            if(set==null || setup==null || name==null || height==null || ankle==null || leg==null || toes==null || toes.FieldType!=typeof(Quaternion) ||
               height.FieldType!=typeof(Vector3) || ankle.FieldType!=typeof(Quaternion) || leg.FieldType!=typeof(Quaternion)) return;
            Type mainType=dll.GetType("Stiletto.Stiletto");
            if(mainType!=null)
            {
                MethodInfo load=mainType.GetMethod("LoadHeelFile",StaticFlags,null,new Type[]{typeof(ChaControl)},null);
                if(load!=null) harmony.Patch(load,transpiler:new HarmonyMethod(typeof(Stiletto13),"SafeFileNames"));
                refresh=mainType.GetMethod("HeelIndexChanged",StaticFlags);
                dictAnimFlags=mainType.GetField("dictAnimFlags",StaticFlags);
                guiActive=mainType.GetField("GUI_ACTIVE",StaticFlags);
            }
            flags=t.GetField("flags",Flags);
            if(flags!=null)
            {
                active=flags.FieldType.GetField("ACTIVE",Flags);
                ankleOn=flags.FieldType.GetField("ANKLE_ROLL",Flags);
                toeOn=flags.FieldType.GetField("TOE_ROLL",Flags);
                heightOn=flags.FieldType.GetField("HEIGHT",Flags);
                kneeBend=flags.FieldType.GetField("KNEE_BEND",Flags);
                if(active!=null && ankleOn!=null && toeOn!=null && heightOn!=null && kneeBend!=null)
                {
                    boxedFlags=new object[32];
                    for(int b=0;b<32;b++)
                    {
                        object row=Activator.CreateInstance(flags.FieldType);
                        active.SetValue(row,(b&FlagRule.Active)!=0);
                        heightOn.SetValue(row,(b&FlagRule.Height)!=0);
                        toeOn.SetValue(row,(b&FlagRule.Toe)!=0);
                        ankleOn.SetValue(row,(b&FlagRule.Ankle)!=0);
                        kneeBend.SetValue(row,(b&FlagRule.Knee)!=0);
                        boxedFlags[b]=row;
                    }
                }
            }
            harmony.Patch(setup,postfix:new HarmonyMethod(typeof(Stiletto13),"Loaded"));
            MethodInfo preRead=t.GetMethod("OnPreRead",Flags);
            if(preRead!=null)
            {
                var getAngle=t.GetMethod("get_AngleA",Flags);
                if(getAngle!=null && getAngle.ReturnType==typeof(Quaternion))
                    harmony.Patch(getAngle,postfix:new HarmonyMethod(typeof(Stiletto13),"BlendAnkle"));
                harmony.Patch(preRead,
                    prefix:new HarmonyMethod(typeof(Stiletto13),"BeforePreRead"),
                    postfix:new HarmonyMethod(typeof(Stiletto13),"AfterPreRead"));
            }
            Info=t;
        }
        // Only Stiletto's per-shoe file lookup sees the alias. Keep the
        // original name in the Maker, list data and AutoFit mesh key.
        static IEnumerable<CodeInstruction> SafeFileNames(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getter=typeof(ListInfoBase).GetProperty("Name").GetGetMethod();
            foreach(var op in instructions)
            {
                if(getter.Equals(op.operand))
                {
                    op.opcode=System.Reflection.Emit.OpCodes.Call;
                    op.operand=typeof(Stiletto13).GetMethod("FileName",StaticFlags);
                }
                yield return op;
            }
        }
        static readonly char[] badName=System.IO.Path.GetInvalidFileNameChars();
        internal static string FileName(ListInfoBase item)
        {
            string s=item.Name;
            if(string.IsNullOrEmpty(s) || s.Trim().Length==0) return "AutoFit_unnamed_"+item.Id;
            if(s.Length<=128 && s.IndexOfAny(badName)<0 && s.IndexOfAny(new char[]{'/','\\',':'})<0) return s;
            using(var sha=System.Security.Cryptography.SHA256.Create())
                return "AutoFit_"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s)),0,12).Replace("-","");
        }
        static byte UnpackFlags(object row)
        {
            if(row==null) return 0;
            return FlagRule.Pack(
                (bool)active.GetValue(row),
                (bool)heightOn.GetValue(row),
                (bool)toeOn.GetValue(row),
                (bool)ankleOn.GetValue(row),
                (bool)kneeBend.GetValue(row));
        }
        static void EnsureFlagIndices()
        {
            if(indicesBuilt) return;
            indicesBuilt=true;
            clipIndex=new Dictionary<string,byte>(StringComparer.Ordinal);
            hCtrlIndex=new Dictionary<string,byte>(StringComparer.Ordinal);
            if(dictAnimFlags==null || active==null) return;
            try
            {
                var dict=dictAnimFlags.GetValue(null) as IDictionary;
                if(dict==null) return;
                var clipVotes=new Dictionary<string,Dictionary<byte,int>>(StringComparer.Ordinal);
                var hVotes=new Dictionary<string,Dictionary<byte,int>>(StringComparer.Ordinal);
                foreach(DictionaryEntry de in dict)
                {
                    string k=de.Key as string;
                    if(string.IsNullOrEmpty(k)) continue;
                    byte bits=UnpackFlags(de.Value);
                    if((bits&FlagRule.Active)==0) continue;
                    int slash=k.IndexOf('/');
                    if(slash<=0 || slash+1>=k.Length) continue;
                    string path=k.Substring(0,slash);
                    string clip=k.Substring(slash+1);
                    if(FlagRule.IsHController(path))
                    {
                        Dictionary<byte,int> counts;
                        if(!hVotes.TryGetValue(path,out counts)) { counts=new Dictionary<byte,int>(); hVotes[path]=counts; }
                        int prev;
                        counts.TryGetValue(bits,out prev);
                        counts[bits]=prev+1;
                    }
                    else
                    {
                        Dictionary<byte,int> counts;
                        if(!clipVotes.TryGetValue(clip,out counts)) { counts=new Dictionary<byte,int>(); clipVotes[clip]=counts; }
                        int prev;
                        counts.TryGetValue(bits,out prev);
                        counts[bits]=prev+1;
                    }
                }
                foreach(var kv in clipVotes)
                {
                    byte best=0; int bestCount=0;
                    foreach(var vc in kv.Value) if(vc.Value>bestCount) { bestCount=vc.Value; best=vc.Key; }
                    if(best!=0) clipIndex[kv.Key]=best;
                }
                foreach(var kv in hVotes)
                {
                    byte best=0; int bestCount=0,total=0;
                    foreach(var vc in kv.Value) { total+=vc.Value; if(vc.Value>bestCount) { bestCount=vc.Value; best=vc.Key; } }
                    // Inherit sibling flags only when the controller has >= 80% consensus.
                    // Mixed standing/sitting controllers defer to real-time posture detection.
                    if(best!=0 && total>0 && bestCount*5>=total*4) hCtrlIndex[kv.Key]=best;
                }
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        internal static bool SamplePosture(ChaControl c,Component hi,Transform origin,FitController ctl,
                                           out float hipsY,out float lFootY,out float rFootY,
                                           out float lKneeY,out float rKneeY,out float lUpY,out float rUpY,
                                           out float anklePitchDeg)
        {
            hipsY=lFootY=rFootY=lKneeY=rKneeY=lUpY=rUpY=anklePitchDeg=0f;
            Transform fl,fr;
            if(Native)
            {
                fl=ctl.Shoes.Preview.LeftFoot;
                fr=ctl.Shoes.Preview.RightFoot;
            }
            else
            {
                if(footLField==null || footRField==null) return false;
                fl=footLField.GetValue(hi) as Transform;
                fr=footRField.GetValue(hi) as Transform;
            }
            Transform hips,kl,kr;
            if(!fl || !fr || !ctl.GetPostureBones(out hips,out kl,out kr)) return false;
            Vector3 bodyOffset=origin.parent?origin.parent.TransformVector(origin.localPosition):origin.localPosition;
            float bodyY=c.transform.InverseTransformVector(bodyOffset).y;
            hipsY=c.transform.InverseTransformPoint(hips.position).y-bodyY;
            lFootY=c.transform.InverseTransformPoint(fl.position).y-bodyY;
            rFootY=c.transform.InverseTransformPoint(fr.position).y-bodyY;
            lKneeY=c.transform.InverseTransformPoint(kl.position).y-bodyY;
            rKneeY=c.transform.InverseTransformPoint(kr.position).y-bodyY;
            lUpY=c.transform.InverseTransformDirection(fl.up).y;
            rUpY=c.transform.InverseTransformDirection(fr.up).y;
            anklePitchDeg=.5f*(Mathf.DeltaAngle(0f,fl.localEulerAngles.x)+Mathf.DeltaAngle(0f,fr.localEulerAngles.x));
            return true;
        }
        // Scale only the effective rotation. Keep the fitted angle, card and
        // Stiletto preset untouched, even if the animation is interrupted.
        static int blendedFrame=-1;
        static void BlendAnkle(Component __instance,ref Quaternion __result)
        {
            if(blendedFrame!=Time.frameCount || !__instance) return;
            var ctl=__instance.GetComponent<FitController>();
            if(ctl && ctl.ankleBlendFrame==Time.frameCount && ctl.injectedOwner==__instance &&
               ctl.injectedKey==(string)keyProp.GetValue(__instance,null) && ActionBits(__instance)==ctl.injectedBits)
                __result=Quaternion.Slerp(Quaternion.identity,__result,ctl.ankleWeight);
        }
        // Outside Maker and Studio, fill in missing Stiletto action flags (0,0,0,0,0)
        // for MainGame Map, ADV dialogue, and Free-H / Story-H without overwriting
        // Stiletto's own tuned entries or mutating _flags.txt on disk.
        static void BeforePreRead(Component __instance)
        {
            if(!FitPlugin.Running || !FitPlugin.Heels.Value || !FitPlugin.AutoFlags.Value || !__instance) return;
            if(GameContext.Maker || GameContext.Studio) return;
            if(boxedFlags==null || worn==null || bodyField==null || pathProp==null || animProp==null || keyProp==null) return;
            try
            {
                var ctl=__instance.GetComponent<FitController>();
                if(!ctl || ctl.Paused || !ctl.enabled || !ctl.ChaControl || !ctl.ChaControl.loadEnd) return;
                var c=ctl.ChaControl;
                bool shoeWorn=(bool)worn.GetValue(__instance);
                bool isHScene=ctl.SceneName=="H";
                if(!shoeWorn)
                {
                    if(isHScene) { ctl.EndShoeAction();return; }
                    if(!FitPlugin.Bare.Value) return;
                }
                if(shoeWorn && !ctl.Shoes.Handles(__instance)) return;
                object row=flags.GetValue(__instance);
                byte current=UnpackFlags(row);
                bool editing=guiActive!=null && (bool)guiActive.GetValue(null);
                if(!editing) ctl.LastGuiKey=null;
                if(current!=0)
                {
                    if(!editing && !ctl.injectedOwner) return;
                    string configured=keyProp.GetValue(__instance,null) as string;
                    if(ctl.injectedKey!=configured || current!=ctl.injectedBits) ctl.injectedOwner=null;
                    if(editing && !ctl.injectedOwner)
                    {
                        ctl.LastGuiKey=configured;
                        sessionMuted.Remove(configured);
                    }
                    return;
                }
                string key=keyProp.GetValue(__instance,null) as string;
                if(string.IsNullOrEmpty(key)) return;
                if(editing)
                {
                    // Only an observed nonzero-to-zero edit of this same preset
                    // is a mute. The GUI also sees empty flags on clip changes.
                    if(ctl.LastGuiKey==key) sessionMuted.Add(key);
                    ctl.LastGuiKey=null;
                    ctl.injectedOwner=null;
                    return;
                }
                if(sessionMuted.Contains(key)) return;
                var origin=bodyField.GetValue(__instance) as Transform;
                if(!origin) return;
                EnsureFlagIndices();
                string path=pathProp.GetValue(__instance,null) as string;
                string clip=animProp.GetValue(__instance,null) as string;
                float hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,anklePitchDeg;
                bool isStanding=false;
                if(SamplePosture(c,__instance,origin,ctl,out hipsY,out lFootY,out rFootY,
                                 out lKneeY,out rKneeY,out lUpY,out rUpY,out anklePitchDeg))
                {
                    isStanding=ctl.StandingForLift(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,ctl.AutoStand);
                    ctl.AutoStand=isStanding;
                }
                else anklePitchDeg=0f;
                float weight;
                byte resolved=FlagRule.Resolve(path,clip,isHScene,clipIndex,hCtrlIndex,isStanding,anklePitchDeg,out weight);
                if((resolved&FlagRule.Active)!=0)
                {
                    flags.SetValue(__instance,boxedFlags[resolved&31]);
                    ctl.injectedKey=key;
                    ctl.injectedOwner=__instance;
                    ctl.injectedBits=(byte)(resolved&31);
                    ctl.ankleWeight=weight;
                    ctl.ankleBlendFrame=-1;
                    if(weight<1f && (resolved&FlagRule.Ankle)!=0)
                        blendedFrame=ctl.ankleBlendFrame=Time.frameCount;
                    ctl.savedFlags=row;
                }
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        // Stiletto 1.3 writes body.localPosition in OnPreRead, before IK. Its
        // editor can save the current flags, so never clear a preset's HEIGHT bit.
        static void CheckAirLift(ChaControl c,FitController ctl,Component driver,Transform origin)
        {
            if(!FitPlugin.AutoFlags.Value || !(bool)worn.GetValue(driver) ||
               !ctl.Shoes.Handles(driver) || Suppressed(driver)) return;
            Vector3 offset=origin.localPosition;
            if(offset.y<=0f || !Mathf.Approximately(offset.y,((Vector3)height.GetValue(driver)).y)) return;
            float hip,l,r,kl,kr,ul,ur,pitch;
            if(!SamplePosture(c,driver,origin,ctl,out hip,out l,out r,out kl,out kr,out ul,out ur,out pitch)) return;
            int frame=Time.frameCount;
            if(!FlagRule.FoldedInAir(hip,l,r,kl,kr,ctl.Shoes.FootScaleValue,ctl.Shoes.AirLiftFrame>=frame-1)) return;
            offset.y=0f;
            origin.localPosition=offset;
            ctl.Shoes.AirLiftFrame=frame;
        }
        static void AfterPreRead(Component __instance)
        {
            if(!FitPlugin.Running || !FitPlugin.Heels.Value || !__instance) return;
            if(GameContext.Maker || GameContext.Studio) return;
            try
            {
                if(worn==null || bodyField==null || flags==null || active==null || heightOn==null || kneeBend==null) return;
                object row=flags.GetValue(__instance);
                if(!(bool)active.GetValue(row) || !(bool)heightOn.GetValue(row) || (bool)kneeBend.GetValue(row)) return;
                var ctl=__instance.GetComponent<FitController>();
                if(!ctl || ctl.Paused || !ctl.enabled || !ctl.ChaControl || !ctl.ChaControl.loadEnd) return;
                var c=ctl.ChaControl;
                var origin=bodyField.GetValue(__instance) as Transform;
                if(!origin) return;
                if(ctl.SceneName=="H")
                {
                    CheckAirLift(c,ctl,__instance,origin);
                    return;
                }
                if(!FitPlugin.Bare.Value || !GameContext.MainGame) return;
                MeasureMapBase(c,ctl,__instance,origin,null);
                if(Mathf.Abs(ctl.MapBaseLift)>=.003f)
                {
                    Vector3 lift=c.transform.TransformVector(Vector3.up*ctl.MapBaseLift);
                    origin.localPosition+=origin.parent?origin.parent.InverseTransformVector(lift):lift;
                }
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        static string MotionKey(Component driver,string clipName)
        {
            return Native?clipName:keyProp==null?null:keyProp.GetValue(driver,null) as string;
        }
        // Both drivers sample the same unposed body, but only the active one applies the offset.
        internal static void MeasureMapBase(ChaControl c,FitController ctl,Component driver,Transform origin,string clipName)
        {
            if(ctl.MapIdleSupport.Live)
            {
                bool valid=ctl.MapIdleSupport.Maintain(MotionKey(driver,clipName),Time.frameCount);
                if(valid && Time.frameCount>=ctl.MapBaseNextFrame)
                {
                    // Recheck the support leg without baking the body mesh again.
                    ctl.MapBaseNextFrame=Time.frameCount+18;
                    float hip,l,r,kl,kr,ul,ur,pitch;
                    valid=(Native || (bool)worn.GetValue(driver)) && ctl.Shoes.Handles(driver) &&
                          SamplePosture(c,driver,origin,ctl,out hip,out l,out r,out kl,out kr,out ul,out ur,out pitch) &&
                          ctl.MapIdleSupport.SameFoot(IdleSupport.ForePose(hip,l,r,kl,kr,ul,ur,ctl.Shoes.FootScaleValue)
                              ?IdleSupport.Both:IdleSupport.Candidate(hip,l,r,kl,kr,ul,ur,ctl.Shoes.FootScaleValue));
                }
                if(!valid)ctl.ClearMapHeight();
            }
            if(!ctl.MapBaseChecked && Time.frameCount>=ctl.MapBaseNextFrame)
            {
                ctl.MapBaseNextFrame=Time.frameCount+18;
                string clip=Native?clipName:animProp==null?null:animProp.GetValue(driver,null) as string;
                bool idle=FlagRule.MapIdle(clip);
                float hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,anklePitchDeg;
                if(!AbmxBridge.NeedsBaseline(c) &&
                   SamplePosture(c,driver,origin,ctl,out hipsY,out lFootY,out rFootY,
                                 out lKneeY,out rKneeY,out lUpY,out rUpY,out anklePitchDeg))
                {
                    float scale=ctl.Shoes.FootScaleValue;
                    bool level=FlagRule.IsLevelStanding(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,scale,idle);
                    int side=0;
                    if(idle && ctl.SceneName=="Action" && (Native || keyProp!=null) &&
                       (Native || (bool)worn.GetValue(driver)) && ctl.Shoes.Handles(driver))
                    {
                        if(!level)side=IdleSupport.Candidate(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,scale);
                        else if(IdleSupport.ForePose(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,scale))side=IdleSupport.Both;
                    }
                    if(!level)ctl.MapSamples=new MapBaseSamples();
                    if(side!=0 && side!=IdleSupport.Both)
                    {
                        if(!ctl.MapIdleSupport.Begin(MotionKey(driver,clipName),side,Time.frameCount))return;
                    }
                    else if(side==0)
                    {
                        ctl.MapIdleSupport=new IdleSupport();
                        if(!level)return;
                    }
                    Vector3 saved=origin.localPosition;
                    origin.localPosition=Vector3.zero;
                    float y;
                    try
                    {
                        bool temporary;
                        bool valid=Contact.MapPad(c.rendBody as SkinnedMeshRenderer,c.transform,idle,side,out y,out temporary);
                        if(temporary)
                        {
                            if(side==IdleSupport.Both && !ctl.MapIdleSupport.Begin(MotionKey(driver,clipName),side,Time.frameCount))return;
                            ctl.MapSamples=new MapBaseSamples();
                            if(!ctl.MapIdleSupport.Confirm(valid,y))return;
                            ctl.MapBaseChecked=true;
                            ctl.MapBaseLift=-y;
                            FitPlugin.Log("地图待机承重脚 "+ctl.Title+"  "+(-y*1000f).ToString("0.0")+" mm");
                        }
                        else if(valid)
                        {
                            ctl.MapIdleSupport=new IdleSupport();
                            if(!ctl.MapSamples.Confirm(clip,Time.frameCount,y))return;
                            ctl.MapBaseChecked=true;
                            ctl.MapBaseLift=Mathf.Abs(y)>=.003f?-y:0f;
                            FitPlugin.Log("地图裸脚基线 "+ctl.Title+"  "+(ctl.MapBaseLift*1000f).ToString("+0.0;-0.0;0")+" mm");
                        }
                        else { ctl.MapSamples=new MapBaseSamples();ctl.MapIdleSupport.Confirm(false,0); }
                    }
                    finally { origin.localPosition=saved; }
                }
                else ctl.MapSamples=new MapBaseSamples();
            }
        }
        // Stiletto can reload the same shoe without replacing the GameObject.
        static void Loaded(ChaControl chaControl)
        {
            if(!chaControl) return;
            FitController ctl=chaControl.GetComponent<FitController>();
            if(ctl) ctl.ShoeLoaded();
        }
        internal static string Name(Component c) { return name.GetValue(c,null) as string; }
        // Undo only our own transient switch for the same animation and character.
        internal static void ReleaseFlags(FitController ctl)
        {
            Component owner=ctl.injectedOwner;
            ctl.injectedOwner=null;
            try
            {
                if(owner && ctl.injectedKey==(string)keyProp.GetValue(owner,null) &&
                   ActionBits(owner)==ctl.injectedBits) flags.SetValue(owner,ctl.savedFlags);
            }
            catch(Exception e) { FitPlugin.Warn(e); }
            finally { ctl.savedFlags=null;ctl.injectedKey=null;ctl.injectedBits=0; }
        }
        internal static byte ActionBits(Component c)
        {
            return c && boxedFlags!=null ? UnpackFlags(flags.GetValue(c)) : (byte)0;
        }
        internal static string BodyOffset(Component c)
        {
            var t=c && bodyField!=null ? bodyField.GetValue(c) as Transform : null;
            return t?UI.T(" · 身体 Y "," · Body Y "," · 身体 Y ")+(t.localPosition.y*1000f).ToString("0.0")+" mm":"";
        }
        internal static bool Suppressed(Component c)
        {
            if(!c || (guiActive!=null && (bool)guiActive.GetValue(null)))return true;
            return sessionMuted.Count!=0 && keyProp!=null && sessionMuted.Contains(keyProp.GetValue(c,null) as string);
        }
        internal static string AnimationNotice(Component c,Pose value)
        {
            if(!c || value.IsZero || active==null || ankleOn==null || toeOn==null || heightOn==null) return "";
            object row=flags.GetValue(c);
            if(!(bool)active.GetValue(row)) return "当前动作关闭了 Stiletto。可按右 Shift 核对动作开关。";
            if(Math.Abs(value.Height)>.0001f && !(bool)heightOn.GetValue(row)) return "此动作禁止抬升，已保留原动作设置。";
            if(Math.Abs(value.Angle)>.05f && (!(bool)ankleOn.GetValue(row) || !(bool)toeOn.GetValue(row)))
                return "此动作限制脚踝或脚趾旋转，已保留原动作设置。";
            return "";
        }
        internal static Pose Read(Component c)
        {
            float x=Mathf.DeltaAngle(0,((Quaternion)ankle.GetValue(c)).eulerAngles.x);
            float t=Mathf.DeltaAngle(0,((Quaternion)toes.GetValue(c)).eulerAngles.x);
            return new Pose(((Vector3)height.GetValue(c)).y,x,
                Mathf.DeltaAngle(0,((Quaternion)leg.GetValue(c)).eulerAngles.x),x+t);
        }
        internal static void Write(Component c,Pose p)
        {
            set.Invoke(c,new object[]{p.Height,p.Angle,p.Leg});
            if(Math.Abs(p.Toe)>.001f) toes.SetValue(c,Quaternion.Euler(p.Toe-p.Angle,0,0));
            if(refresh!=null) { try { refresh.Invoke(null,null); } catch(Exception) { refresh=null; } }
        }
    }

    internal static class ShoeMesh
    {
        internal static float Weight(BoneWeight w,int b)
        {
            if(w.boneIndex0==b) return w.weight0;
            if(w.boneIndex1==b) return w.weight1;
            if(w.boneIndex2==b) return w.weight2;
            if(w.boneIndex3==b) return w.weight3;
            return 0f;
        }
        internal static float FootScale(ChaControl c,SkinnedMeshRenderer[] rs,float fallback=1f,GameObject shoe=null)
        {
            if(!c) return fallback;
            Transform lf=null,rf=null;
            if(c.objBodyBone)
            {
                Transform body=c.objBodyBone.transform;
                const string prefix="cf_j_root/cf_n_height/cf_j_hips/cf_j_waist01/cf_j_waist02/";
                lf=body.Find(prefix+"cf_j_thigh00_L/cf_j_leg01_L/cf_j_leg03_L/cf_j_foot_L");
                rf=body.Find(prefix+"cf_j_thigh00_R/cf_j_leg01_R/cf_j_leg03_R/cf_j_foot_R");
                if(!lf && body.parent) lf=body.parent.Find(prefix+"cf_j_thigh00_L/cf_j_leg01_L/cf_j_leg03_L/cf_j_foot_L");
                if(!rf && body.parent) rf=body.parent.Find(prefix+"cf_j_thigh00_R/cf_j_leg01_R/cf_j_leg03_R/cf_j_foot_R");
            }
            if((!lf || !rf) && rs==null && shoe) rs=shoe.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            if((!lf || !rf) && rs!=null)
            {
                foreach(var r in rs)
                {
                    if(!r) continue;
                    var bones=r.bones;
                    if(bones==null) continue;
                    foreach(var b in bones)
                    {
                        if(!b) continue;
                        if(!lf && b.name=="cf_j_foot_L") lf=b;
                        if(!rf && b.name=="cf_j_foot_R") rf=b;
                    }
                    if(lf && rf) break;
                }
            }
            return MeasureFootScale(c.transform,lf,rf,fallback);
        }
        // A world-space up vector changes length when a posed ankle rotates
        // under a nonuniformly scaled parent. Only use the rig's Y scales.
        // This also excludes scene scale and our own foot/toe length edits.
        static float RigScale(Transform root,Transform foot)
        {
            float value=1f;
            for(var bone=foot;bone;bone=bone.parent)
            {
                if(bone==root) return Mathf.Abs(value);
                value*=bone.localScale.y;
            }
            return 0f;
        }
        internal static float MeasureFootScale(Transform root,Transform lf,Transform rf,float fallback=1f)
        {
            float left=RigScale(root,lf),right=RigScale(root,rf);
            float scale=left>0f && right>0f?(left+right)*.5f:Mathf.Max(left,right);
            return scale>=.5f && scale<=2.2f ? scale : fallback;
        }
        internal static void Sample(Sole sole,SkinnedMeshRenderer r,int stride=0)
        {
            Mesh m=r.sharedMesh;
            if(!m || !m.isReadable || m.vertexCount>100000 || m.vertexCount<24) return;
            Transform[] bones=r.bones;
            Matrix4x4[] bind=m.bindposes;
            int f=-1,t=-1,selectedSide=0;
            for(int side=0;side<2;side++)
            {
                f=t=-1;
                string suffix=(side==0)?"_R":"_L";
                for(int i=0;i<bones.Length && i<bind.Length;i++)
                {
                    if(!bones[i]) continue;
                    string n=bones[i].name;
                    if(n=="cf_j_foot"+suffix) f=i;
                    if(n=="cf_j_toes"+suffix) t=i;
                }
                if(f>=0 || t>=0) { selectedSide=side;break; }
            }
            if(f<0 && t<0) return;
            Matrix4x4 F=bind[f>=0?f:t],T=bind[t>=0?t:f];
            Vector3 pivot=f>=0 && t>=0 ? F.MultiplyPoint3x4(T.inverse.MultiplyPoint3x4(Vector3.zero)) : new Vector3(0,-.0074f,.107f);
            if(!(pivot.z>.060f && pivot.z<.15f && Mathf.Abs(pivot.y)<.04f)) return;
            Vector3[] v=m.vertices;
            BoneWeight[] weights=m.boneWeights;
            if(weights.Length!=v.Length) return;
            Vector3[] normals=f<0?m.normals:null;
            int step=Math.Max(1,stride>0?stride:1+v.Length/26000);
            bool rigidRear=false,deep=false;
            for(int i=0;i<v.Length && sole.Count<26000;i+=step)
            {
                BoneWeight w=weights[i];
                float wt=Weight(w,t),wf=Weight(w,f);
                float total=wt+wf;
                if(total<.65f) continue;
                float toe=wt/total;
                Vector3 q=T.MultiplyPoint3x4(v[i]);
                if(f<0)
                {
                    float up=normals!=null && normals.Length==v.Length?T.MultiplyVector(normals[i]).normalized.y:0f;
                    sole.AddToeOnly(q.x,q.y,q.z,up);
                    continue;
                }
                Vector3 p=F.MultiplyPoint3x4(v[i]);
                if(p.y<-.170f && total>.8f && Sole.DeepPart(p.x,p.y,p.z,toe)>=0)deep=true;
                if(wt>.995f && q.z<-.042f && q.y<-.040f)rigidRear=true;
                sole.Add(p.z,p.y*(1-toe)+pivot.y*toe,p.z*(1-toe)+pivot.z*toe,q.y*toe,toe,p.x);
            }
            if(deep)
            {
                // A single side or a single spike cannot justify an extreme
                // lift. Resample both sides at full resolution only here.
                for(int side=selectedSide;side<2;side++)
                {
                    int ankle=f,tip=t;
                    if(side!=selectedSide)
                    {
                        ankle=tip=-1;
                        for(int j=0;j<bones.Length && j<bind.Length;j++)
                        {
                            if(!bones[j])continue;
                            if(bones[j].name=="cf_j_foot_L")ankle=j;
                            if(bones[j].name=="cf_j_toes_L")tip=j;
                        }
                    }
                    if(ankle<0)continue;
                    Matrix4x4 foot=bind[ankle],toes=tip>=0?bind[tip]:foot;
                    Vector3 center=tip>=0?foot.MultiplyPoint3x4(toes.inverse.MultiplyPoint3x4(Vector3.zero)):Vector3.zero;
                    if(tip>=0 && !(center.z>.060f && center.z<.15f && Mathf.Abs(center.y)<.04f))continue;
                    for(int i=0;i<v.Length;i++)
                    {
                        float wt=Weight(weights[i],tip),total=wt+Weight(weights[i],ankle);
                        if(total<=.8f)continue;
                        Vector3 p=foot.MultiplyPoint3x4(v[i]);
                        float toe=wt/total;
                        int part=Sole.DeepPart(p.x,p.y,p.z,toe);
                        if(part<0)continue;
                        Vector3 q=toes.MultiplyPoint3x4(v[i]);
                        sole.AddDeep(side,part,p.x,p.y*(1-toe)+center.y*toe,p.z*(1-toe)+center.z*toe,q.y*toe,q.z*toe);
                    }
                }
            }
            if(!rigidRear)return;
            normals=m.normals;
            if(normals==null || normals.Length!=v.Length)return;
            for(int i=0;i<v.Length;i+=step)
            {
                if(Weight(weights[i],t)<=.995f)continue;
                Vector3 q=T.MultiplyPoint3x4(v[i]);
                sole.AddToeSupport(q.x,q.y,q.z,T.MultiplyVector(normals[i]).normalized.y);
            }
        }
    }

    internal sealed class ShoeState
    {
        Component target;
        GameObject obj;
        string key, baseKey, name;
        ChaControl wearer;
        int cardIndex=-1;
        string fingerprint;
        bool bypassSaved;
        bool Bound
        {
            get { return wearer && wearer.fileStatus!=null && cardIndex>=0 &&
                CardFits.Index(wearer,wearer.fileStatus.shoesType==0?7:8)==cardIndex; }
        }
        void Remember(CardFits.Fit fit)
        {
            if(!Bound || string.IsNullOrEmpty(fingerprint))return;
            fit.Shoe=fingerprint;
            CardFits.Remember(wearer,cardIndex,fit);
        }
        const float ScaleEpsilon=.0001f;
        float footScale=1f, abmxPitch;
        float? normalizedHeight;
        bool owned, toeStepped, cacheSeed, localSupport;
        internal readonly MakerPreview Preview=new MakerPreview();
        internal readonly HeelPost Boot=new HeelPost();
        internal readonly RearPlate Plate=new RearPlate();
        internal string Source="";
        internal int LastPost=-100;
        internal int AirLiftFrame=-100;
        Studio.OCIChar studioActor;
        internal bool Controlled(ChaControl c)
        {
            if(studioActor==null || studioActor.charInfo!=c)
                studioActor=GameContext.Actor(c);
            if(studioActor==null || studioActor.oiCharInfo==null)return true;
            return studioActor.oiCharInfo.enableFK || studioActor.oiCharInfo.enableIK;
        }
        internal string Evidence
        {
            get
            {
                if(!Ready)return "";
                if(Preview.Recent)
                {
                    var support=Preview.Support;
                    if(support.Busy)return UI.T("正在测量支撑脚…","Checking foot contact…","接地を測定中…");
                    if(support.Lift!=0 || support.Pitch!=0)
                        return UI.T("当前动作","Current pose","現在のポーズ")+
                            string.Format("  {0:+0.0;-0.0;0}°  {1:+0.0;-0.0;0} mm",support.Pitch,support.Lift*1000f);
                    return (Preview.StandingPose?UI.T("站立抬升","Standing lift","立位補正"):UI.T("保留动作高度","Keeping pose height","姿勢の高さを維持"))+Stiletto13.BodyOffset(target);
                }
                if(GameContext.Maker)return UI.T("等待编辑器预览","Waiting for Maker preview","プレビュー待機中");
                if(Time.frameCount-LastPost>2)return UI.T("等待脚部更新","Waiting for foot update","足の更新待ち");
                byte bits=Stiletto13.ActionBits(target);
                if((bits&FlagRule.Active)==0)return UI.T("当前动作未启用校正","Inactive for this action","現在の動作では補正なし");
                bool lift=(bits&FlagRule.Height)!=0 && AirLiftFrame<Time.frameCount-1;
                string on=UI.T("开","on","オン"),off=UI.T("关","off","オフ");
                return UI.T("脚踝 ","Ankle ","足首 ")+((bits&FlagRule.Ankle)!=0?on:off)+UI.T(" / 抬升 "," / Lift "," / 高さ ")+(lift?on:off)+Stiletto13.BodyOffset(target);
            }
        }
        internal float SolveMs;
        internal bool FromGeometry;
        internal string Route
        {
            get
            {
                string route=UI.Source(Source);
                if(FromGeometry)route+=" "+SolveMs.ToString("0.00")+" ms";
                if(Plate.Ready)route+=UI.T(" · 后置薄板避地"," · Rear plate clearance"," · 後部プレート補正");
                return route;
            }
        }
        bool paired;
        int mounts;
        internal readonly ShoeClearance Upper=new ShoeClearance();
        int upperWait=-1;
        internal void ResetUpper()
        {
            if(upperWait!=-1) Upper.Clear();
            upperWait=-1;
        }
        internal void HidePreview(AccessoryFix accessories)
        {
            Preview.ResetAction();
            // The upper may own a copy of the repaired heel. Unwind in reverse order.
            ResetUpper();
            if(Boot.RequiresToePlate) Boot.Clear();
            else Boot.Display(false);
            Plate.Show(false);
            accessories.ClearTips();
        }
        internal string ContactText="";
        bool explicitCheck,flat,automatic;
        int tries,wait;
        Pose initial;
        float bestError;
        float bracketLow,bracketHigh;
        Pose best;
        Pose original;
        internal Pose Value;
        internal ShoeTrim Trim;
        internal CardFootPose Card;
        internal string Status="等待鞋子载入", Label="";
        internal bool Ready { get { return target && !string.IsNullOrEmpty(key); } }
        internal bool Busy { get { return tries>0 || Preview.Remaining!=0 || Preview.Support.Busy; } }
        internal bool CanTrack { get { return automatic && !paired && key==baseKey && Card.ScaleZ==0 && Trim.Neutral; } }
        internal float FootScaleValue { get { return footScale; } }
        internal GameObject Object { get { return obj; } }
        internal bool Handles(Component c) { return Ready && target==c && (Stiletto13.Native || Stiletto13.Name(c)==name) && Value.Valid; }
        internal string Notice { get { return Preview.Shown && Preview.Status.Length>0?Preview.Status:Stiletto13.AnimationNotice(target,Value); } }

        internal void Forget()
        {
            Contact.InvalidateAtlas();
            ResetUpper();
            Boot.Clear();Plate.Clear();studioActor=null;LastPost=AirLiftFrame=-100;Source="";SolveMs=0;FromGeometry=false;Preview.Clear();target=null;obj=null;key=baseKey=null;owned=toeStepped=false;Value=new Pose();
            footScale=1f;abmxPitch=0f;normalizedHeight=null;sceneHeel=false;
            explicitCheck=bypassSaved=false;wearer=null;cardIndex=-1;fingerprint=null;
            tries=0;ContactText="";paired=flat=automatic=cacheSeed=localSupport=false;Trim=new ShoeTrim();Card=new CardFootPose();
        }
        internal void Reset()
        {
            if(!Stiletto13.Native && owned && target && Stiletto13.Name(target)==name && Stiletto13.Read(target).Close(Value))
                Stiletto13.Write(target,original);
            Forget();
            Label=""; Status="未穿鞋或等待换装";
        }
        void Apply(Pose p,string status)
        {
            if(!target || !p.Valid || (!Stiletto13.Native && Stiletto13.Name(target)!=name)) return;
            ResetUpper();
            if(!Stiletto13.Native) Stiletto13.Write(target,p);
            owned=true; Value=p; Status=status;normalizedHeight=null;
        }
        float CurrentScale() { return ShoeMesh.FootScale(wearer,null,footScale,obj); }
        // ABMX sliders can change the rig without changing shapeValueBody,
        // the shoe slot or any accessory stamp. Sample on the normal scan.
        internal bool RefreshScale(ChaControl c)
        {
            if(!Ready || c!=wearer) return false;
            float scale=CurrentScale();
            if(Math.Abs(scale-footScale)<ScaleEpsilon) return false;
            float previous=footScale;
            footScale=scale;
            // Keep external presets and unsaved manual adjustments absolute.
            // Retain the unclamped height across consecutive slider edits.
            if(owned && (normalizedHeight.HasValue || (automatic && original.IsZero)))
            {
                float intrinsic=normalizedHeight ?? Value.Height/previous;
                Pose p=Value;
                p.Height=Mathf.Clamp((float)Math.Round(intrinsic*scale,4),-.05f,p.HeightLimit);
                Apply(p,Status);
                normalizedHeight=intrinsic;
            }
            return true;
        }
        internal void Adjust(float angle,float mm,float toe=0)
        {
            if(!Ready) return;
            ResetUpper();
            Boot.Clear();tries=0;ContactText="";automatic=false;
            Pose p=Value;
            p.Angle=Mathf.Clamp(p.Angle+angle,Mathf.Min(-12f,p.Angle),Pose.MaxAngle);
            p.Height=Mathf.Clamp(p.Height+mm*.001f,-.05f,p.HeightLimit);
            p.Toe=Mathf.Clamp(p.Toe+toe,-12,22);
            Source="手动微调";FromGeometry=false;Apply(p,"临时微调");
        }
        internal void SetTrim(ShoeTrim t)
        {
            ResetUpper();
            if(!Ready) return;
            Boot.Clear();Trim=t;tries=0;ContactText="";automatic=false;Status="站姿细调 · 可重新校准贴地";
        }
        internal void Balance()
        {
            ShoeTrim t=Trim;
            if(Ready && Preview.Balance(ref t)) { SetTrim(t);Calibrate(); }
        }
        internal void Save(bool clear)
        {
            if(!Ready || (!clear && (!Bound || AbmxBridge.NeedsBaseline(wearer)))) return;
            var lines=new List<string>();
            foreach(string s in FitPlugin.Profiles.Value.Split('|'))
                if(s.Length>0 && !s.StartsWith(key+":",StringComparison.Ordinal)) lines.Add(s);
            // Saving can precede the next scheduled scan after a slider edit.
            // Rescale the pose and the divisor together for normalized fits.
            if(!clear) RefreshScale(wearer);
            string values=clear?null:ShoeTrim.StoreProfile(Value,Trim,footScale);
            if(!clear) lines.Add(key+":"+values+(Plate.Ready?"@p":""));
            if(CardFits.Available || bypassSaved)
            {
                if(clear)
                {
                    if(Bound)CardFits.ClearManual(wearer,cardIndex,fingerprint);
                }
                else Remember(new CardFits.Fit { Manual=true,Plate=Plate.Ready,Values=values });
            }
            FitPlugin.Profiles.Value=string.Join("|",lines.ToArray());
            FitPlugin.Rescan(false);
        }
        internal void Tick(ChaControl c)
        {
            if(!FitPlugin.Heels.Value || (!Stiletto13.Native && Stiletto13.Info==null))
            {
                if(target) Reset();
                Status=!FitPlugin.Heels.Value?"鞋型校正已关闭":"未检测到兼容的 Stiletto 1.3";return;
            }
            if(c.fileStatus==null) return;
            int i=c.fileStatus.shoesType==0?7:8;
            byte[] states=c.fileStatus.clothesState;
            if(c.objClothes==null || c.objClothes.Length<=i || c.infoClothes==null || c.infoClothes.Length<=i ||
               c.infoClothes[i]==null || states==null || states.Length<=i || states[i]!=0 || !c.objClothes[i] ||
               !BareStand.HasVisibleShoe(c.objClothes[i])) { Reset();return; }
            GameObject shoe=c.objClothes[i];
            string shoeName=Stiletto13.FileName(c.infoClothes[i]);
            Component comp=Stiletto13.Native?c.GetComponent<FitController>():c.GetComponent(Stiletto13.Info);
            if(!comp || string.IsNullOrEmpty(shoeName) || (!Stiletto13.Native && Stiletto13.Name(comp)!=shoeName))
            { Reset(); Status="等待 Stiletto 载入鞋型";return; }
            if(GameContext.Studio && Controlled(c))
            {
                if(target)Reset();
                Status="工作室 · 等待角色就绪或保留 FK / IK 摆姿";return;
            }
            bool changedMounts=false;
            if(target==comp && obj==shoe && name==shoeName && Bound)
            {
                Pose now=Stiletto13.Native?Value:Stiletto13.Read(comp);
                if(!Value.Close(now)) { Preview.ResetAction();ResetUpper();Boot.Clear();Plate.Clear();Source="外部调整";FromGeometry=false;tries=0;ContactText="";owned=automatic=false; original=Value=now; Status="已保留外部调整"; }
                int stamp=AccessorySole.Stamp(c);
                if(stamp==mounts)return;
                // A moved skinned tail can keep both the shoe instance and its sole key.
                if(GameContext.Maker)
                {
                    var ctl=c.GetComponent<FitController>();
                    if(ctl)ctl.Accessories.ClearTips();
                }
                Preview.ResetAction();
                mounts=stamp;
                string suffix=AccessorySole.KeySuffix(c);
                string changedKey=suffix.Length==0 ? baseKey : Convert.ToBase64String(
                    Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Convert.FromBase64String(baseKey))+suffix));
                // A manual fit also belongs to a particular sole. Re-enter
                // the same selection path after changing an attachment.
                if(changedKey==key)
                {
                    if(automatic && original.IsZero && Card.ScaleZ==0 && (Preview.Basic || !GameContext.Maker))
                    {
                        ResetUpper();Boot.Clear();Plate.Clear();
                        var current=shoe.GetComponentsInChildren<SkinnedMeshRenderer>(false);
                        PreparePlate(current);
                        Fit(current,c,i,true);
                    }
                    return;
                }
                changedMounts=true;
            }
            Reset();
            SkinnedMeshRenderer[] rs=shoe.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            StringBuilder model=new StringBuilder(c.infoClothes[i].Name??"");
            int count=0;
            foreach(var r in rs)
                if(r && r.enabled && r.sharedMesh) { model.Append('/').Append(r.sharedMesh.name).Append('#').Append(r.sharedMesh.vertexCount); count++; }
            if(count==0) return;
            target=comp;name=shoeName;obj=shoe;
            Label=string.IsNullOrEmpty(c.infoClothes[i].Name)?"未命名鞋型":c.infoClothes[i].Name;
            mounts=AccessorySole.Stamp(c);
            footScale=ShoeMesh.FootScale(c,rs);
            string baseModel=model.ToString();
            string accKeySuffix=AccessorySole.KeySuffix(c);
            baseKey=Convert.ToBase64String(Encoding.UTF8.GetBytes(baseModel));
            key=accKeySuffix.Length>0 ? Convert.ToBase64String(Encoding.UTF8.GetBytes(baseModel+accKeySuffix)) : baseKey;
            original=Value=Stiletto13.Native?new Pose():Stiletto13.Read(target);
            wearer=c;cardIndex=CardFits.Index(c,i);
            fingerprint=CardFits.Available?CardFits.Fingerprint(c,i,key,accKeySuffix,rs):key;
            var saved=CardFits.Lookup(c,cardIndex,fingerprint);
            bypassSaved=saved!=null && saved.Override;
            // A different outfit can have a local override for this same shoe.
            // Only use that global fallback if this slot has no record of its own.
            if(saved!=null && saved.Manual && LoadManual(saved.Values,saved.Plate,rs,CardFits.Available))return;
            if(saved==null && TryLoadProfile(key,rs))return;
            if(saved!=null && (saved.Pending || saved.Manual))
            {
                PreparePlate(rs);
                Fit(rs,c,i,true);
                return;
            }
            // Stiletto's shoe-only preset cannot identify a newly attached
            // sole. Card and local profile keys above include the mounts.
            if(!bypassSaved && !(changedMounts && saved==null && key!=baseKey) && !original.IsZero && FitPlugin.Keep.Value)
            {
                Source="Stiletto 预设";Status="沿用 Stiletto 参数";
                if(original.Valid) { automatic=true;Recheck(); }
                return;
            }
            PreparePlate(rs);
            if(saved!=null)
            {
                Pose stored;ShoeTrim unused;bool normalized;
                if(!Plate.Ready && original.IsZero &&
                   ShoeTrim.Read(saved.Values,out stored,out unused,out normalized) && normalized &&
                   UseMeasured(c,i,new ShoeCache.Entry{Pose=stored,Normalized=true,MakerVerified=true,
                        Paired=saved.Paired,Flat=saved.Flat},CardFits.Available))return;
                Fit(rs,c,i,true);
                return;
            }
            if(!bypassSaved && TryLoadAutoCache(c,i)) return;
            Fit(rs,c,i);
        }
        // A plate correction needs its own geometry and cache namespace.
        // Ordinary shoes and saved manual profiles keep their original keys.
        internal string AutoKey
        {
            get
            {
                if(!Plate.Ready)return key;
                bool maker=GameContext.Maker && MakerPreview.IsBasic(target);
                return key+(maker?"#plate1M-":"#plate1V-")+Plate.Fingerprint;
            }
        }
        bool TryLoadAutoCache(ChaControl c,int slot)
        {
            if(!FitPlugin.AutoCache.Value || FitPlugin.Cache==null || !original.IsZero) return false;
            ShoeCache.Entry entry;
            if(!FitPlugin.Cache.TryGet(AutoKey,FitPlugin.Floor.Value,out entry)) return false;
            return UseMeasured(c,slot,entry,false);
        }
        bool UseMeasured(ChaControl c,int slot,ShoeCache.Entry entry,bool fromCard)
        {
            if(entry.Paired && key==baseKey) return false;
            // Respect BSS / CardFootPose if the card itself carries matching foot hints.
            CardFootPose hints;
            if(!entry.Flat && !entry.Paired && !entry.Pose.Deep && c && FitPlugin.CardPose.Value &&
               CardFootPose.TryRead(c,slot,out hints) && hints.CanApply &&
               Math.Abs(hints.Angle-entry.Pose.Angle)<=8f)
                return false;
            abmxPitch=c?AbmxBridge.FootPitch(c):0f;
            Pose pose=entry.Pose;
            if(entry.Normalized && Math.Abs(footScale-1f)>=ScaleEpsilon)
                pose.Height=Mathf.Clamp((float)Math.Round(pose.Height*footScale,4),-.05f,pose.HeightLimit);
            if(!entry.Flat && abmxPitch>=4f)
                pose.Angle=Mathf.Max(0f,(float)Math.Round(pose.Angle-abmxPitch,2));
            if(!pose.Valid) return false;
            flat=entry.Flat;
            paired=entry.Paired;
            Trim=new ShoeTrim();
            Card=new CardFootPose();
            ResetUpper();
            Boot.Clear();
            string tag=fromCard?"随卡测量":entry.Paired?"本机缓存 · 附加鞋底":(entry.Flat?"本机缓存 · 平底":"本机已适配缓存");
            Source=fromCard?"随卡测量":"自动缓存";FromGeometry=false;
            Apply(pose,tag);
            if(entry.Normalized) normalizedHeight=entry.Pose.Height;
            // Even a verified mesh can be on a different rig. Use its pose
            // immediately, then check the actual feet once Maker has settled.
            automatic=cacheSeed=true;
            Recheck();
            FitPlugin.Log(Source+" "+name+"  "+pose+"  scale="+footScale.ToString("0.00")+"  M="+entry.MakerVerified);
            return true;
        }
        void SaveAutoCache(bool makerVerified,bool verifiedContact=false)
        {
            if(!Ready || !original.IsZero || Card.ScaleZ!=0 || !Trim.Neutral)
                return;
            if(!automatic || explicitCheck || localSupport || (paired && key==baseKey) || abmxPitch>=4f ||
               Preview.LocalAdjustment || Value.Height<-.001f) return;
            // A slider can move between two scans. Reject that contact
            // sample until the controller has refreshed and rechecked it.
            if(!Bound || AbmxBridge.NeedsBaseline(wearer) || Math.Abs(CurrentScale()-footScale)>=ScaleEpsilon) return;
            // A height clipped to this rig's limit is not a reusable estimate.
            if(!makerVerified && normalizedHeight.HasValue &&
               Math.Abs(normalizedHeight.Value*footScale-Value.Height)>.0001f) return;
            Pose intrinsic=Value;
            intrinsic.Leg=0f;
            if(!intrinsic.Valid) return;
            // Only a directly observed, converged contact can travel with
            // a card. Map estimates and best-effort fallbacks stay local.
            if(verifiedContact && makerVerified && !Plate.Ready && (CardFits.Available || bypassSaved))
            {
                string values=ShoeTrim.StoreProfile(intrinsic,new ShoeTrim(),footScale);
                Pose stored;ShoeTrim unused;bool normalized;
                if(ShoeTrim.Read(values,out stored,out unused,out normalized) && normalized &&
                   ShoeCache.Reusable(stored,flat))
                    Remember(new CardFits.Fit{Values=values,Flat=flat,Paired=paired,Override=bypassSaved});
            }
            if(!FitPlugin.AutoCache.Value || FitPlugin.Cache==null)return;
            if(FitPlugin.Cache.Store(AutoKey,intrinsic,footScale,makerVerified,FitPlugin.Floor.Value,flat,paired,name))
                FitPlugin.Log("写入本机缓存 "+name+"  "+intrinsic+"  M="+makerVerified+"  paired="+paired);
        }
        void PreparePlate(SkinnedMeshRenderer[] rs)
        {
            if(original.IsZero && FitPlugin.Refine.Value && key==baseKey && !Plate.Ready)
            {
                try { Plate.Prepare(rs); }
                catch(Exception ex) { Plate.Clear();FitPlugin.Warn(ex); }
            }
        }
        bool TryLoadProfile(string lookup,SkinnedMeshRenderer[] rs)
        {
            foreach(string s in FitPlugin.Profiles.Value.Split('|'))
            {
                if(!s.StartsWith(lookup+":",StringComparison.Ordinal))continue;
                bool needsPlate=s.EndsWith("@p",StringComparison.Ordinal);
                string stored=s.Substring(lookup.Length+1);
                if(needsPlate)stored=stored.Substring(0,stored.Length-2);
                if(LoadManual(stored,needsPlate,rs,false))return true;
            }
            return false;
        }
        bool LoadManual(string stored,bool needsPlate,SkinnedMeshRenderer[] rs,bool fromCard)
        {
            Pose pose;ShoeTrim trim;bool normalized;
            if(!ShoeTrim.Read(stored,out pose,out trim,out normalized))return false;
            ResetUpper();Boot.Clear();Plate.Clear();
            if(needsPlate)
            {
                PreparePlate(rs);
                if(!Plate.Ready)return false;
            }
            float intrinsic=pose.Height;
            if(normalized)pose.Height=Mathf.Clamp((float)Math.Round(pose.Height*footScale,4),-.05f,pose.HeightLimit);
            if(!pose.Valid)return false;
            automatic=cacheSeed=false;tries=0;Source=fromCard?"随卡微调":"手动设定";
            FromGeometry=false;Trim=trim;Apply(pose,"已保存的鞋型");
            if(normalized) normalizedHeight=intrinsic;
            return true;
        }
        internal void Refit(ChaControl c=null)
        {
            Contact.InvalidateAtlas();
            if(!Ready || !Bound || !obj)return;
            if(!c)c=wearer;
            if(c!=wearer || AbmxBridge.NeedsBaseline(c))return;
            bypassSaved=true;
            Remember(new CardFits.Fit {Override=true});
            if(FitPlugin.Cache!=null && !string.IsNullOrEmpty(key)) FitPlugin.Cache.Remove(AutoKey);
            Preview.InvalidateBase();
            Trim=new ShoeTrim();
            int slot=c && c.fileStatus!=null ? (c.fileStatus.shoesType==0?7:8) : -1;
            if(Ready && obj)
            {
                ResetUpper();Boot.Clear();
                var rs=obj.GetComponentsInChildren<SkinnedMeshRenderer>(false);
                PreparePlate(rs);
                Fit(rs,c,slot,true);
            }
        }
        internal static bool RefineVirtual(SkinnedMeshRenderer[] rs,ChaControl c,float floorDepth,
                                           bool flat,bool allowToe,ref Pose fit,out bool paired)
        {
            bool local;
            return RefineVirtual(rs,c,floorDepth,flat,allowToe,ref fit,out paired,out local);
        }
        static bool RefineVirtual(SkinnedMeshRenderer[] rs,ChaControl c,float floorDepth,
                                           bool flat,bool allowToe,ref Pose fit,out bool paired,out bool local,float cardScaleZ=0f)
        {
            paired=local=false;
            if(rs==null || rs.Length==0) return false;
            float baseAngle=fit.Angle;
            Pose cur=fit,best=fit;
            float bestErr=float.MaxValue;
            for(int iter=0;iter<(paired?9:5);iter++)
            {
                bool checkSole=allowToe && !flat && !paired && cur.Angle>=12f && cur.Angle<=65f;
                bool steep=checkSole && cur.Angle>=35f;
                float rear,front,excess,lowest;
                bool extended,rigidToe,pitchSupport,trimmed;
                if(!Contact.MeasureVirtual(rs,cur.Angle,cur.Toe,out rear,out front,out excess,out lowest,out extended,out rigidToe,
                                           checkSole,steep,cur.Deep,out pitchSupport,out trimmed,cardScaleZ>0f?cardScaleZ:1f))
                    break;
                local|=trimmed;
                // A fitted rigid forefoot already specifies its bearing plane.
                if(fit.Toe<-.1f && !rigidToe)excess=0;
                float accRear,accFront,accSpan=.105f;
                if(c && AccessorySole.MeasureVirtual(c,cur.Angle,cur.Toe,rear,front,out accRear,out accFront,out accSpan))
                {
                    paired=true;
                    rear=accRear;front=accFront;
                    lowest=Math.Min(lowest,Math.Min(rear,front));
                    excess=0f;extended=true;
                }
                float diff=front-rear;
                float floor=Math.Min(front,rear);
                float under=floor-lowest;
                if(!paired && (under>.012f || (under>.003f && (Math.Abs(diff)<=.004f || iter==4) && (under>.006f || cur.Height<.035f))))
                    break;
                floor=Math.Min(floor,lowest);
                float rawLift=Math.Max(0f,-floor-floorDepth);
                if(rawLift>cur.HeightLimit) break;
                bool levelOnly=flat && !paired && !extended && !pitchSupport;
                cur.Height=levelOnly && rawLift<=.002f ? 0f : (float)Math.Round(rawLift,4);
                // Fixed card pose: solve height once, never iterate its angles.
                if(cardScaleZ>0f)
                {
                    if(paired || !cur.Valid)return false;
                    fit=cur;
                    return true;
                }
                float err=(levelOnly?0f:Math.Abs(diff))+excess*.0008f;
                if(err<bestErr && cur.Valid) { bestErr=err;best=cur; }
                if((levelOnly || Math.Abs(diff)<.0007f) && excess<=0f) break;
                float gain=paired?Mathf.Clamp(45f/Math.Max(.055f,accSpan),170f,650f):(extended?230f:450f);
                float delta=levelOnly?0f:Mathf.Clamp(diff*gain,-10f,10f);
                float spanLimit=paired?52f:pitchSupport?15f:8f;
                Pose next=cur;
                float lower=pitchSupport && !paired?Pose.MinSupportAngle:-12f;
                next.Angle=(float)Math.Round(Mathf.Clamp(cur.Angle+delta,Math.Max(lower,baseAngle-spanLimit),Math.Min(Pose.MaxAngle,baseAngle+spanLimit)),2);
                if(rigidToe && !paired) next.Toe=Mathf.Clamp(cur.Toe+next.Angle-cur.Angle,-12f,22f);
                if(excess>0f && Math.Abs(diff)<.006f && !paired)
                {
                    float cap=steep && (excess>16f || cur.Toe>0f)?22f:16f;
                    next.Toe=(float)Math.Round(Math.Max(cur.Toe,Math.Min(cap,cur.Toe+Math.Min(excess,steep?cap:(checkSole?13f:9f)))),2);
                }
                if(next.Close(cur)) break;
                cur=next;
            }
            if(bestErr<float.MaxValue && best.Valid) { fit=best; return true; }
            return false;
        }
        void Fit(SkinnedMeshRenderer[] rs,ChaControl c=null,int slot=-1,bool resetOnFail=false)
        {
            ResetUpper();
            Plate.Show(true);
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            FromGeometry=true;Source="现场计算中";
            bool solved=false;
            try { solved=FitGeometry(rs,c,slot,resetOnFail); }
            finally {
                SolveMs=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency);
                Source=!solved?"采样不足":Card.ScaleZ!=0?"网格 + 卡内脚型":"现场计算";
                if(!automatic)Plate.Clear();
            }
        }
        bool FitGeometry(SkinnedMeshRenderer[] rs,ChaControl c,int slot,bool resetOnFail)
        {
            tries=0;ContactText="";explicitCheck=automatic=paired=flat=toeStepped=cacheSeed=localSupport=false;
            Card=new CardFootPose();
            Boot.Clear();
            if(c) footScale=ShoeMesh.FootScale(c,rs);
            abmxPitch=c?AbmxBridge.FootPitch(c):0f;
            int totalVerts=0;
            foreach(var r in rs)
                if(r && r.enabled && r.sharedMesh && r.sharedMesh.isReadable && r.sharedMesh.vertexCount<=100000 && r.sharedMesh.vertexCount>=24)
                    totalVerts+=r.sharedMesh.vertexCount;
            int sharedStride=1+totalVerts/26000;
            Sole sole=new Sole();
            foreach(var r in rs) if(r && r.enabled) ShoeMesh.Sample(sole,r,sharedStride);
            float floorDepth=FitPlugin.Floor.Value*.001f;
            Pose fit;
            if(!sole.Solve(floorDepth,out fit))
            {
                bool solvedAccOnly=false;
                bool inMaker0=GameContext.Maker;
                bool makerBasic0=inMaker0 && MakerPreview.IsBasic(target);
                if(c && (!inMaker0 || !makerBasic0) && FitPlugin.Refine.Value)
                {
                    float accR,accF,accS;
                    if(AccessorySole.MeasureVirtual(c,0f,0f,0f,0f,out accR,out accF,out accS,true))
                    {
                        float lift=Mathf.Clamp(-Math.Min(accR,accF)-floorDepth,0f,Pose.MaxHeight);
                        float ang=Mathf.Clamp((float)Math.Round(Mathf.Atan2(accF-accR,Math.Max(.055f,accS))*Mathf.Rad2Deg,2),-12f,Pose.MaxAngle);
                        Pose accPose=new Pose((float)Math.Round(lift,4),ang,0f,0f);
                        if(accPose.Valid)
                        {
                            fit=accPose;
                            paired=true;flat=false;solvedAccOnly=true;
                        }
                    }
                }
                if(!solvedAccOnly)
                {
                    Plate.Clear();
                    if(resetOnFail)
                    {
                        Pose fallback=original.Valid?original:new Pose();
                        Apply(fallback,sole.Reason);
                    }
                    else Status=sole.Reason;
                    if(Value.Valid && (sole.Count>=24 || AccessorySole.Stamp(c)!=0 ||
                       (inMaker0 && Contact.CanSampleBaked(rs))))
                    {
                        automatic=true;
                        Recheck();
                    }
                    return false;
                }
            }
            else flat=sole.Flat;
            bool sceneRefined=false;
            bool inMaker=GameContext.Maker;
            bool makerBasic=inMaker && MakerPreview.IsBasic(target);
            float sceneFloor=floorDepth;
            if((!inMaker || !makerBasic) && FitPlugin.Refine.Value)
            {
                float measuredBare;
                if(c && Contact.BareDepth(c.rendBody as SkinnedMeshRenderer,out measuredBare))
                    sceneFloor=Mathf.Clamp(measuredBare+(FitPlugin.Floor.Value-40)*.001f,.010f,.060f);
                bool accPaired;
                sceneRefined=RefineVirtual(rs,c,sceneFloor,flat,original.IsZero,ref fit,out accPaired,out localSupport);
                if(accPaired) { paired=true;flat=false; }
            }
            CardFootPose hints;
            // Slots can outlive the shoes. The model pitch must independently
            // support the card. Never put a heel preset on a flat replacement.
            if(!bypassSaved && !flat && !paired && !fit.Deep && !sole.RigidToe && c && FitPlugin.CardPose.Value &&
               CardFootPose.TryRead(c,slot,out hints) && hints.CanApply &&
               Math.Abs(hints.Angle-fit.Angle)<=8f)
            {
                Pose hinted=fit;
                hinted.Angle=hints.Angle;hinted.Toe=hints.Toe;
                bool hintPaired,hintLocal;
                // Basic Maker measures the actual posed mesh. Other poses need
                // a fresh standing height for the card angles before scaling.
                if((makerBasic && FitPlugin.Stand.Value && FitPlugin.Refine.Value) ||
                   RefineVirtual(rs,c,sceneFloor,false,original.IsZero,ref hinted,out hintPaired,out hintLocal,hints.ScaleZ))
                {
                    Card=hints;
                    fit=hinted;
                }
            }
            float intrinsicHeight=fit.Height;
            if(Math.Abs(footScale-1f)>=ScaleEpsilon)
                fit.Height=Mathf.Clamp((float)Math.Round(fit.Height*footScale,4),-.05f,fit.HeightLimit);
            string desc=paired?"附加鞋底 · 自动拟合"
                :(flat?(fit.Height>0?"平底厚底 · 校正高度":"平底鞋 · 保持脚踝水平")
                :(sceneRefined && fit.Toe>.5f?"鞋底精算 + 压趾"
                :(sole.Extended?"超高跟 · 已识别跟尖":sole.Low?"小高跟拟合":"鞋底自动拟合")));
            if(!flat && abmxPitch>=4f && Card.ScaleZ==0)
            {
                fit.Angle=Mathf.Max(0f,(float)Math.Round(fit.Angle-abmxPitch,2));
                desc="ABMX 已有脚角 · 差值拟合";
            }
            Apply(fit,desc);
            normalizedHeight=intrinsicHeight;
            automatic=true;
            if(sceneRefined && original.IsZero && Card.ScaleZ==0) SaveAutoCache(false);
            Recheck();
            FitPlugin.Log("鞋型 "+name+"  "+fit+"  scale="+footScale.ToString("0.00"));
            return owned && Value.Close(fit);
        }

        internal void Recheck()
        {
            if(Ready && automatic && FitPlugin.Refine.Value && FitPlugin.Stand.Value &&
               GameContext.Maker) BeginCheck(false);
        }
        internal void Calibrate() { if(Ready) { Preview.InvalidateBase();automatic=false;BeginCheck(true); } }
        void BeginCheck(bool manual)
        {
            Contact.InvalidateAtlas();
            ResetUpper();
            Boot.Clear();
            initial=best=Value;bestError=float.MaxValue;toeStepped=false;
            bracketLow=-100f;bracketHigh=100f;
            explicitCheck=manual;tries=manual?12:9;wait=Time.frameCount+3;
            ContactText=manual?"等待基本站姿，正在准备测量":"";
        }
        // Pose-independent HeelPost + ShoeClearance pass for MainGame Map,
        // ADV dialogue, Free-H, Story-H, and Studio.
        bool CanLevelHeel
        {
            get { return original.IsZero || (automatic && original.Valid && original.Angle>=6f && Mathf.Abs(Value.Angle-original.Angle)<=3f); }
        }
        bool sceneHeel;
        internal void RenderScene(ChaControl c)
        {
            if(!Handles(target) || !obj) return;
            if(GameContext.Studio && Controlled(c))
            { Reset();Status="工作室 · 保留 FK / IK 摆姿";return; }
            if(Stiletto13.Native)
            {
                var ctl=target as FitController;
                if(!ctl || !FitPlugin.AutoFlags.Value || AbmxBridge.NeedsBaseline(c) ||
                   !Preview.Show(c,target,obj,Value,Trim,Card,false,true))
                {
                    if(ctl) HidePreview(ctl.Accessories);
                    return;
                }
                LastPost=Time.frameCount;
            }
            else if(GameContext.Studio)
            {
                // Studio's default FK/IK-off actor has a solver, but no continuing
                // callbacks. Only take over while it is idle and the pose is ours.
                if(owned && FitPlugin.AutoFlags.Value && Time.frameCount-LastPost>2 &&
                   !(studioActor.finalIK && studioActor.finalIK.enabled) &&
                   !Stiletto13.Suppressed(target) && !AbmxBridge.NeedsBaseline(c))
                {
                    byte bits=Stiletto13.ActionBits(target);
                    if(bits==0 || (bits&FlagRule.Active)!=0)
                        Preview.Show(c,target,obj,Value,Trim,Card,false,true,bits);
                }
            }
            Plate.Show(true);
            float effectiveAngle=Value.Angle+(Card.ScaleZ==0?abmxPitch:0f);
            const byte ankleMask=FlagRule.Active|FlagRule.Ankle;
            bool level=!flat && !paired && Trim.Neutral && CanLevelHeel && Card.ScaleZ==0 &&
                FitPlugin.Refine.Value && effectiveAngle>=6f && effectiveAngle<=65f &&
                (Preview.Shown?Preview.DrivesAnkle:LastPost==Time.frameCount &&
                 (Stiletto13.ActionBits(target)&ankleMask)==ankleMask);
            // The upper can wrap either mesh. Unwind it before hiding a post
            // or preparing one after a toe-only action.
            if(sceneHeel!=level) { ResetUpper();sceneHeel=level; }
            if(level) Boot.PrepareVirtual(obj,effectiveAngle,Value.Toe,!original.IsZero);
            if(Boot.Ready) Boot.Display(level);
            if(FitPlugin.Upper.Value)
            {
                if(upperWait<0) upperWait=Time.frameCount+4;
                if(Time.frameCount>=upperWait)
                {
                    if(Upper.Fit(c,obj,effectiveAngle,true)) upperWait=int.MaxValue;
                    else upperWait=Time.frameCount+15;
                }
            }
        }
        internal void Render(ChaControl c)
        {
            if(!Handles(target) || !obj) return;
            Plate.Show(true);
            bool previous=Preview.Basic;
            if(!Preview.Show(c,target,obj,Value,Trim,Card,automatic && tries>0 && bestError==float.MaxValue)) return;
            float effectiveAngle=Value.Angle+(Card.ScaleZ==0?abmxPitch:0f);
            bool bootEligible=automatic && !flat && !paired && Trim.Neutral && CanLevelHeel && Card.ScaleZ==0 &&
                FitPlugin.Refine.Value && effectiveAngle>=6f && effectiveAngle<=65f;
            var ctrl=c.GetComponent<FitController>();
            bool align=Preview.Basic && tries==0 && Preview.Remaining==0 && FitPlugin.Accessories.Value && automatic;
            bool toePlate=align && paired && ctrl && ctrl.Accessories.PrimaryHeel && Trim.Neutral &&
                Card.ScaleZ==0 && original.IsZero && FitPlugin.Refine.Value;
            if(previous!=Preview.Basic) ResetUpper();
            if((Boot.RequiresToePlate && !toePlate) || (Preview.Basic && tries>0 && Boot.Ready))
            {
                ResetUpper();
                Boot.Clear();
            }
            if(Preview.Basic)
            {
                if(tries==0 && Preview.Remaining==0)
                {
                    if(bootEligible || toePlate)
                        Boot.Prepare(obj,c.transform,effectiveAngle,!original.IsZero,toePlate);
                }
                if(Boot.Ready) { Boot.Display(true);Preview.Status=Boot.Status; }
                if(tries==0 && Preview.Remaining==0 && FitPlugin.Upper.Value)
                {
                    if(upperWait<0) upperWait=Time.frameCount+3;
                    if(Time.frameCount>=upperWait) { upperWait=int.MaxValue;Upper.Fit(c,obj); }
                }
            }
            else
            {
                if(!Boot.Ready && bootEligible)
                    Boot.PrepareVirtual(obj,effectiveAngle,Value.Toe,!original.IsZero);
                if(Boot.Ready) Boot.Display(true);
                if(FitPlugin.Upper.Value && upperWait!=int.MaxValue)
                {
                    if(upperWait<0) upperWait=Time.frameCount+4;
                    if(Time.frameCount>=upperWait)
                    {
                        if(Upper.Fit(c,obj,effectiveAngle,true)) upperWait=int.MaxValue;
                        else upperWait=Time.frameCount+15;
                    }
                }
            }
            if(ctrl) ctrl.Accessories.AlignOutliers(c,obj,align,paired);
            if(!Preview.Basic)
            {
                // No saved calibration state may straddle two animations.
                tries=0;ContactText="";
                if(CanTrack && Preview.Support.TakeSample(Time.frameCount))
                {
                    float back,ball,tip,low,slope;
                    bool wide,rigid,bed,cut;
                    Contact.ContactMode kind;
                    bool ok=Contact.Measure(obj,c.transform,out back,out ball,out tip,out low,out wide,out rigid,
                        false,false,Value.Deep,out bed,out cut,false,out kind,out slope,Preview.Support.Side);
                    Preview.Support.Observe(ok,back,ball,low,wide,Value.Angle);
                }
                return;
            }
            if(!previous && tries==0 && ContactText.Length==0) Recheck();
            if(tries==0 || Time.frameCount<wait) return;
            if(!Stiletto13.Native && !Stiletto13.Read(target).Close(Value)) { tries=0;automatic=false;return; }
            // Measure the rendered sole, not the toe tip. The editor character
            // root is the ground proxy, so reject implausible absolute offsets.
            wait=Time.frameCount+3;
            tries--;
            float rear,front,excess,lowest;
            bool extended,rigidToe;
            bool checkSole=automatic && !flat && !Boot.Ready && Card.ScaleZ==0 && original.IsZero &&
                Value.Angle>=12f && Value.Angle<=65f && Trim.Neutral;
            bool steep=checkSole && Value.Angle>=35f;
            bool pitchSupport,trimmed;
            Contact.ContactMode mode;float pitch;
            bool allowSkin=automatic && !explicitCheck && !paired && Trim.Neutral && original.IsZero && Card.ScaleZ==0 && Mathf.Abs(abmxPitch)<4f;
            bool primaryOk=Contact.Measure(obj,c.transform,out rear,out front,out excess,out lowest,out extended,out rigidToe,checkSole,steep,Value.Deep,out pitchSupport,out trimmed,allowSkin,out mode,out pitch);
            localSupport|=trimmed || mode!=Contact.ContactMode.Sole;
            if(automatic && Value.Toe<-.1f && !rigidToe && Card.ScaleZ==0)excess=0;
            float attachedSpan=.105f;
            bool attached=primaryOk
                ? AccessorySole.Measure(c,c.transform,rear,front,out rear,out front,out attachedSpan,false)
                : AccessorySole.Measure(c,c.transform,0f,0f,out rear,out front,out attachedSpan,true);
            if(!primaryOk && !attached)
            {
                tries=0;ContactText="鞋底测点不足或左右脚差异大，建议手动精调";return;
            }
            // A GPU-only shoe can fail the bind-pose scan and then yield a
            // valid posed contact. Do not keep the earlier failure on the panel.
            if(FromGeometry && Source=="采样不足") Source="现场计算";
            bool bareBall=!attached && mode==Contact.ContactMode.BareBall;
            if(!attached && mode==Contact.ContactMode.Decoration)
            {
                if(!Value.IsZero) Apply(new Pose(),"单侧脚饰 · 沿用裸足基准");
                tries=0;Status="单侧脚饰 · 沿用裸足基准";ContactText="脚饰高于裸足，保留原脚角";
                return;
            }
            if(attached)
            {
                if(!paired && automatic && tries>0) tries+=3;
                paired=true;
                if(key==baseKey && !string.IsNullOrEmpty(baseKey))
                {
                    string accSuffix=AccessorySole.KeySuffix(c);
                    if(accSuffix.Length>0)
                        key=Convert.ToBase64String(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Convert.FromBase64String(baseKey))+accSuffix));
                }
                lowest=primaryOk ? Math.Min(lowest,Math.Min(rear,front)) : Math.Min(rear,front);
                excess=0;extended=true;
            }
            rear+=Preview.Remaining;front+=Preview.Remaining;lowest+=Preview.Remaining;
            float diff=front-rear;
            float floor=Math.Min(front,rear);
            ContactText=string.Format("后跟 {0:+0.0;-0.0;0} / 前掌 {1:+0.0;-0.0;0} mm",rear*1000f,front*1000f);
            if(bareBall)ContactText="后跟与裸足前掌 · "+ContactText;
            if(!attached && mode==Contact.ContactMode.Wedge)
            {
                ContactText="连续坡底 · "+ContactText;
                if(bestError==float.MaxValue && tries>0 && Value.Angle>pitch+4f && Value.Angle<pitch+17f &&
                   Value.Toe<4f && rear-lowest>.006f && Mathf.Abs(front-lowest)<.006f)
                {
                    var candidate=Value;
                    candidate.Angle=pitch;
                    // Share the correction with the ankle. Applying the full
                    // ramp pitch to the toes plants only the very front lip.
                    candidate.Toe=pitch*.5f;
                    candidate.Height=Mathf.Clamp(Value.Height-rear,-.05f,candidate.HeightLimit);
                    cacheSeed=false;
                    Apply(candidate,"按坡底前后缘校准");
                    return;
                }
                rigidToe=true;
            }
            if(extended) ContactText=(attached?"附加鞋底 · ":"加长鞋底 · ")+ContactText;
            float under=floor-lowest;
            if(cacheSeed && (Mathf.Abs(diff)>.009f || Mathf.Abs(floor)>.018f || under>.008f || paired!=attached))
            {
                // Reconstruct from bind data once. Never feed the previous
                // character's offsets back into another calibration.
                cacheSeed=false;
                Preview.InvalidateBase();
                Fit(obj.GetComponentsInChildren<SkinnedMeshRenderer>(false),c,c.fileStatus.shoesType==0?7:8,true);
                return;
            }
            if(!explicitCheck && automatic && tries>0 && under<.008f &&
               Preview.Compensate(floor,diff,attached))
            {
                bestError=float.MaxValue;
                ContactText+="，正在复核站姿高度";
                return;
            }
            // Allow main sole to level and ground first even if an arch blade or
            // ornament pokes lower; only stop for under-sole spikes once grounded.
            bool underSevere=under>.012f;
            bool underSettled=under>.003f && (Math.Abs(diff)<=.004f || tries==0) && (under>.006f || Value.Height<.035f);
            bool mainSoleGrounded=Math.Abs(diff)<=.006f && Math.Abs(floor)<=.006f;
            if((underSevere && (mainSoleGrounded || tries==0)) ||
               (underSettled && (Math.Abs(floor)<.004f || tries==0)))
            {
                tries=0;
                if(bestError<float.MaxValue && !best.Close(Value)) Apply(best,"恢复较稳的站姿");
                ContactText+="，另有更低的网格，请核对装饰或鞋底";
                return;
            }
            if(!underSevere) floor=Math.Min(floor,lowest);
            if(Math.Abs(diff)>.14f || Math.Abs(floor)>.2f ||
                (!explicitCheck && !attached && (Math.Abs(diff)>.085f || Math.Abs(floor)>.105f)))
            {
                if(bestError<float.MaxValue && !best.Close(Value)) Apply(best,"恢复较稳的站姿");
                tries=0;
                ContactText+=under>.06f && lowest<-.20f?"，有超长下垂网格，保留原高度":"，偏差过大，已停止";
                return;
            }
            if(attached && automatic && !toeStepped && Trim.Neutral && Card.ScaleZ==0 &&
               original.IsZero && Math.Abs(Value.Toe)<1f && Math.Abs(floor)<.006f && Math.Abs(diff)<.006f)
            {
                float ramp=AccessorySole.ToeRamp(c);
                if(ramp>0)
                {
                    localSupport=true;toeStepped=true;
                    Pose test=Value;
                    test.Toe+=ramp;
                    bestError=float.MaxValue;bracketLow=-100f;bracketHigh=100f;
                    tries=Math.Max(tries,5);
                    Apply(test,"校平附加前掌");
                    wait=Time.frameCount+2;
                    return;
                }
            }
            bool levelOnly=flat && !explicitCheck && !attached && !extended && !pitchSupport && !bareBall && abmxPitch<4f;
            float error=(levelOnly?0:Math.Abs(diff))+Math.Abs(floor)*.8f+excess*.0008f;
            if(error<bestError)
            {
                bestError=error;best=Value;
                // For a rigid accessory stack the vertical solution is
                // independent of pitch. Retain the grounded height even
                // when a change of contact patch prevents further leveling.
                if(attached && Mathf.Abs(floor)>.001f && Mathf.Abs(floor)<.15f && under<.004f)
                    best.Height=Mathf.Clamp(Value.Height-floor,-.05f,Value.HeightLimit);
            }
            if((levelOnly || Math.Abs(diff)<.00065f) && Math.Abs(floor)<.00075f && excess<=0 &&
               (mode!=Contact.ContactMode.Wedge || under<.003f))
            {
                tries=0;toeStepped=false;
                SaveAutoCache(true,Math.Abs(diff)<.0025f && Math.Abs(lowest)<.0025f && !bareBall);
                ContactText+=levelOnly?"，已校准高度":"，测点接地";
                return;
            }
            bool justPressedToe=toeStepped;
            toeStepped=false;
            if(tries==0 || (!attached && !justPressedToe && error>bestError*1.3f+.0009f))
            {
                tries=0;
                if(!best.Close(Value))
                {
                    Apply(best,"站姿校准");
                    if(bestError<.0025f) SaveAutoCache(true);
                    ContactText="已恢复偏差更小的一次测量，仍可精调";
                }
                else
                {
                    if(bestError<.0025f) SaveAutoCache(true);
                    ContactText+="，已达校准上限";
                }
                return;
            }
            Pose next=Value;
            next.Leg=0f;
            // About 0.105 m from heel to ball. A positive local X angle lowers
            // the forefoot. Use damped, bounded steps and verify after IK again.
            // Use the actual lever arm for accessory soles to avoid >2x loop gain.
            float gain=attached?Mathf.Clamp(45f/Math.Max(.055f,attachedSpan),170f,650f):extended?230f:450f;
            float delta=levelOnly?0:Mathf.Clamp(diff*gain,-10f,10f);
            if(attached && Mathf.Abs(diff)>.0005f)
            {
                if(diff>0) bracketLow=Value.Angle;else bracketHigh=Value.Angle;
                if(bracketLow> -90f && bracketHigh<90f && bracketHigh>bracketLow &&
                   (Value.Angle+delta<=bracketLow || Value.Angle+delta>=bracketHigh))
                    delta=(bracketLow+bracketHigh)*.5f-Value.Angle;
            }
            float span=attached?52f:explicitCheck?40f:(bareBall || abmxPitch>=4f)?35f:15f;
            float lower=pitchSupport && !attached?Pose.MinSupportAngle:-12f;
            if(bareBall)lower=0f;
            next.Angle=Mathf.Clamp(Value.Angle+delta,Mathf.Max(lower,initial.Angle-span),Mathf.Min(Pose.MaxAngle,initial.Angle+span));
            if(rigidToe && !attached) next.Toe=Mathf.Clamp(Value.Toe+next.Angle-Value.Angle,-12f,22f);
            if(excess>0 && Math.Abs(diff)<.006f)
            {
                float cap=explicitCheck || (steep && (excess>16 || Value.Toe>0)) || (Value.Toe>8f && excess>4f)?22:16;
                next.Toe=Math.Max(Value.Toe,Math.Min(cap,Value.Toe+Math.Min(excess,steep?cap:checkSole?13:9)));
                if(Math.Abs(next.Toe-Value.Toe)>.05f) toeStepped=true;
            }
            float dAngle=next.Angle-Value.Angle;
            float dToe=Math.Max(0f,next.Toe-Value.Toe);
            float predicted=Math.Min(rear+(extended && !attached?.0016f*dAngle:0),front-dAngle*.0018f-dToe*.0005f);
            if(under>0 && !underSevere) predicted-=under;
            float limit=(explicitCheck || attached) ? .185f : .095f;
            next.Height=Mathf.Clamp(Value.Height-predicted,Mathf.Max(-.05f,initial.Height-limit),Mathf.Min(next.HeightLimit,initial.Height+limit));
            next.Height=(float)Math.Round(next.Height,4);
            next.Angle=(float)Math.Round(next.Angle,2);
            next.Toe=(float)Math.Round(next.Toe,2);
            if(next.Close(Value)) { tries=0;ContactText+="，仍可精调";return; }
            Apply(next,explicitCheck?"站姿校准":(levelOnly?"平底鞋 · 仅校正高度":"鞋底拟合 + 站姿微调"));
        }
    }
}
