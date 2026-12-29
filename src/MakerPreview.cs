using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace KKAutoFit
{
    // In basic Maker stance the shoe correction belongs AFTER IK. Keep the IK
    // targets at their original heights. StandLegs owns optional knee alignment.
    internal sealed class MakerPreview
    {
        const BindingFlags All=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static FieldInfo flags,active,worn,body;
        static PropertyInfo path,clip;
        static FieldInfo[] joints;
        static bool initialized;
        readonly Transform[] bones=new Transform[4];
        readonly Quaternion[] before=new Quaternion[4],after=new Quaternion[4];
        readonly Vector3[] oldPosition=new Vector3[4],newPosition=new Vector3[4];
        readonly Vector3[] oldScale=new Vector3[4],newScale=new Vector3[4];
        float mirrorYaw,mirrorRoll;
        internal Transform LeftFoot { get { return bones[0]; } }
        internal Transform RightFoot { get { return bones[1]; } }
        Transform origin;
        Vector3 oldHeight,newHeight;
        int lastFrame=-1,blocked=-1,reapplyFrame=-1;
        bool applied;
        internal bool DrivesAnkle { get; private set; }
        internal bool Basic;
        internal bool StandingPose;
        internal MakerSupport Support;
        internal bool Recent { get { return lastFrame>=0 && Time.frameCount-lastFrame<=1; } }
        float actionBase;
        string measuredClip;
        internal float BaseLift;
        internal bool LocalAdjustment;
        float pendingLift;
        // Keep large common-mode offsets on this instance. Confirm on a second
        // frame so a loading pose can never become a portable shoe profile.
        internal bool Compensate(float floor,float difference,bool attachment)
        {
            if(!Basic || LocalAdjustment || Mathf.Abs(difference)>.009f ||
               Mathf.Abs(floor)<.055f || Mathf.Abs(floor)>(attachment?.29f:floor>0?.24f:.165f))return false;
            if(Mathf.Abs(pendingLift-floor)>.004f) {pendingLift=floor;return true;}
            float next=BaseLift-floor;
            if(Mathf.Abs(next)>(attachment?.30f:next<0?.25f:.185f))return false;
            LocalAdjustment=true;
            BaseLift=next;
            pendingLift=0;
            return true;
        }
        bool checkedBase;
        bool wasStanding;
        internal float Remaining;
        internal bool Shown { get { return applied && lastFrame==Time.frameCount; } }
        internal string Status="";
        internal static void Setup(Type info,Harmony harmony)
        {
            if(info==null) return;
            flags=info.GetField("flags",All);
            worn=info.GetField("active",All);
            body=info.GetField("body",All);
            path=info.GetProperty("pathName",All);
            clip=info.GetProperty("animationName",All);
            var rise=info.GetMethod("OnPreRead",All);
            var rotate=info.GetMethod("PostUpdate",All);
            if(flags==null || worn==null || body==null || path==null || clip==null || rise==null || rotate==null) return;
            active=flags.FieldType.GetField("ACTIVE",All);
            if(active==null) return;
            string[] keys={"footL","footR","toesL","toesR"};
            joints=new FieldInfo[keys.Length];
            for(int j=0;j<keys.Length;j++)
                if((joints[j]=info.GetField(keys[j],All))==null) return;
            harmony.Patch(rise,prefix:new HarmonyMethod(typeof(MakerPreview),"PreRead"));
            harmony.Patch(rotate,prefix:new HarmonyMethod(typeof(MakerPreview),"PreRotate"));
            initialized=true;
        }
        static bool Eligible
        {
            get {return initialized && FitPlugin.Running && FitPlugin.Stand.Value && FitPlugin.Heels.Value && GameContext.Maker;}
        }
        internal static bool IsBasic(Component info)
        {
            if(!info)return false;
            var ctrl=Stiletto13.Native?info as FitController:info.GetComponent<FitController>();
            return ctrl && ctrl.ChaControl && ctrl.Bare.Basic(ctrl.ChaControl.animBody);
        }
        static bool BasicPose(string asset,string state)
        {
            return string.Equals(asset,"custom_pose",StringComparison.OrdinalIgnoreCase)
                && string.Equals(state,"Stand_D_00",StringComparison.OrdinalIgnoreCase);
        }
        static bool Wearing(ChaControl c,GameObject shoe)
        {
            if(!c || !shoe || !shoe.activeInHierarchy || c.chaFile==null || c.fileStatus==null ||
               c.fileStatus.clothesState==null || c.objClothes==null) return false;
            int i=c.fileStatus.shoesType==0?7:8;
            return c.objClothes.Length>i && c.objClothes[i]==shoe && c.fileStatus.clothesState.Length>i &&
                c.fileStatus.clothesState[i]==0;
        }
        static bool PreRead(Component __instance) { return Allow(__instance,true); }
        static bool PreRotate(Component __instance)
        {
            if(__instance && FitPlugin.Running && !GameContext.Maker)
            {
                var ctl=__instance.GetComponent<FitController>();
                if(ctl && ctl.enabled)ctl.Shoes.LastPost=Time.frameCount;
            }
            return Allow(__instance,false);
        }
        static bool Allow(Component info,bool early)
        {
            if(!Eligible || !info) return true;
            try
            {
                if(!(bool)worn.GetValue(info)) return true;
                var ctl=info.GetComponent<FitController>();
                if(!ctl || ctl.Paused || !ctl.enabled || !ctl.Shoes.Handles(info) ||
                   !Wearing(ctl.ChaControl,ctl.Shoes.Object)) return true;
                var preview=ctl.Shoes.Preview;
                var origin=body.GetValue(info) as Transform;
                if(!origin) return true;
                for(int i=0;i<joints.Length;i++) if(!(joints[i].GetValue(info) as Transform)) return true;
                // Keep neutral height before FinalIK across all Maker poses so
                // Stiletto never injects pre-IK knee bend or drops non-basic poses.
                if(preview.Shown) preview.reapplyFrame=Time.frameCount;
                if(early || preview.blocked!=Time.frameCount)
                {
                    preview.Undo();
                    ctl.Legs.Undo();
                    if(preview.reapplyFrame!=Time.frameCount)origin.localPosition=Vector3.zero;
                    preview.blocked=Time.frameCount;
                    preview.lastFrame=-1;
                }
                // Only StandPass may run the contact solve and mesh edits, after
                // KKABMX. If IK ran late, restore just the pose already shown.
                if(!early && preview.reapplyFrame==Time.frameCount && !AbmxBridge.NeedsBaseline(ctl.ChaControl))
                    preview.Show(ctl.ChaControl,info,ctl.Shoes.Object,ctl.Shoes.Value,ctl.Shoes.Trim,ctl.Shoes.Card);
                return false;
            }
            catch(Exception ex) { FitPlugin.Warn(ex);return true; }
        }
        internal static bool Standing(string asset,string state)
        {
            return string.Equals(asset,"custom_pose",StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(state) && (state.StartsWith("Stand_",StringComparison.OrdinalIgnoreCase)
                || state.StartsWith("Mstand_",StringComparison.OrdinalIgnoreCase));
        }
        // A later modifier can touch just one axis. Keep that edit, but remove
        // our remaining offsets before reading the next pose.
        static void Restore(Transform bone,Vector3 prior,Vector3 shown,bool scale=false)
        {
            if((prior-shown).sqrMagnitude==0f)return;
            Vector3 current=scale?bone.localScale:bone.localPosition;
            Vector3 restored=current;
            if(current.x==shown.x)restored.x=prior.x;
            if(current.y==shown.y)restored.y=prior.y;
            if(current.z==shown.z)restored.z=prior.z;
            if((restored-current).sqrMagnitude==0f)return;
            if(scale)bone.localScale=restored;
            else bone.localPosition=restored;
        }
        internal void Undo()
        {
            if(!applied) return;
            applied=false;
            if(origin) Restore(origin,oldHeight,newHeight);
            for(int j=0;j<bones.Length;j++)
            {
                if(!bones[j]) continue;
                if(Quaternion.Angle(bones[j].localRotation,after[j])<.08f) bones[j].localRotation=before[j];
                Restore(bones[j],oldPosition[j],newPosition[j]);
                Restore(bones[j],oldScale[j],newScale[j],true);
            }
        }
        internal bool Balance(ref ShoeTrim trim)
        {
            if(!Basic || !bones[0] || !bones[1]) return false;
            trim.Turn=mirrorYaw;trim.Roll=mirrorRoll;
            return true;
        }
        internal void Clear() { Undo();Status="";lastFrame=blocked=reapplyFrame=-1;Basic=StandingPose=wasStanding=false;Remaining=0;InvalidateBase();origin=null;Array.Clear(bones,0,bones.Length); }
        internal void InvalidateBase()
        {
            checkedBase=LocalAdjustment=false;BaseLift=pendingLift=0;
            ResetAction();
        }
        internal void ResetAction() { Support=new MakerSupport();measuredClip=null;actionBase=0; }
        internal void RefreshBase()
        {
            if(Basic || (Support.Side==0 && Support.Lift==0)) { InvalidateBase();return; }
            // The delayed body refresh must not drop a settled single-leg fit
            // for several frames. Recheck it in place and remeasure on return.
            if(checkedBase)actionBase=BaseLift;
            checkedBase=LocalAdjustment=false;BaseLift=pendingLift=0;
            Support.Recheck();
        }
        internal bool WasOverwritten()
        {
            if(!applied || lastFrame!=Time.frameCount) return false;
            if(origin && (origin.localPosition-newHeight).sqrMagnitude>=1e-12f) return true;
            for(int j=0;j<bones.Length;j++)
                if(bones[j] && (Quaternion.Angle(bones[j].localRotation,after[j])>.15f ||
                   (bones[j].localPosition-newPosition[j]).sqrMagnitude>=1e-12f ||
                   (bones[j].localScale-newScale[j]).sqrMagnitude>=1e-12f)) return true;
            return false;
        }
        internal bool Show(ChaControl c,Component info,GameObject shoe,Pose pose,ShoeTrim trim,CardFootPose card,bool firstEstimate=false,bool sceneMode=false,byte bits=0)
        {
            if(lastFrame==Time.frameCount && !WasOverwritten()) return applied;
            Undo();Status="";Basic=false;StandingPose=false;
            if(!info || !Wearing(c,shoe))return false;
            bool native=Stiletto13.Native;
            var ctl=native?info as FitController:c.loadEnd && c.animBody?c.GetComponent<FitController>():null;
            string asset,clipName;
            if(native)
            {
                if(!ctl || !c.objBodyBone || !c.loadEnd || !c.animBody)return false;
                Transform root=c.objBodyBone.transform.parent;
                if(!root || ((origin!=root || !bones[0] || !bones[1] || !bones[2] || !bones[3]) &&
                             !BareStand.BindFeet(ctl,bones))) return false;
                origin=root;
                clipName=ctl.Bare.Clip(c.animBody,out asset);
            }
            else
            {
                if((sceneMode?!initialized:!Eligible) || !(bool)worn.GetValue(info))return false;
                asset=path.GetValue(info,null) as string;
                clipName=clip.GetValue(info,null) as string;
                origin=body.GetValue(info) as Transform;
                if(!origin)return false;
            }
            // Stiletto may still report the previous clip during a crossfade.
            if(!native && !sceneMode && ctl && c.animBody)
                clipName=ctl.Bare.Clip(c.animBody,out asset);
            bool basic=!sceneMode && ctl && BasicPose(asset,clipName) && ctl.Bare.Basic(c.animBody);
            if(basic) StandLegs.Apply(c);
            for(int j=0;j<bones.Length;j++)
            {
                if(!native)bones[j]=joints[j].GetValue(info) as Transform;
                if(!bones[j]) { Status="缺少脚部骨骼，未应用站姿预览";return false; }
                before[j]=bones[j].localRotation;
                oldPosition[j]=bones[j].localPosition;
                oldScale[j]=bones[j].localScale;
            }
            float pitch=0;
            bool liftAllowed=basic;
            bool levelStand=basic;
            bool action=!sceneMode && !basic && ctl && c.animBody && c.animBody.isInitialized &&
                c.animBody.layerCount>0 && !c.animBody.IsInTransition(0) &&
                string.Equals(asset,"custom_pose",StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(clipName);
            if(!action || measuredClip!=clipName)ResetAction();
            bool tracked=false;
            if(!basic)
            {
                if(FlagRule.IsNonStandingClip(clipName) && !(native && sceneMode))
                {
                    liftAllowed=false;
                }
                else
                {
                    float hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,anklePitchDeg;
                    if(ctl && Stiletto13.SamplePosture(c,info,origin,ctl,out hipsY,out lFootY,out rFootY,
                                                       out lKneeY,out rKneeY,out lUpY,out rUpY,out anklePitchDeg))
                    {
                        pitch=anklePitchDeg;
                        float fs=ctl.Shoes.FootScaleValue;
                        liftAllowed=ctl.StandingForLift(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,wasStanding);
                        levelStand=FlagRule.IsLevelStanding(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,fs);
                        if(action && liftAllowed && FitPlugin.Refine.Value && (ctl.Shoes.CanTrack || Support.Side!=0))
                        {
                            Vector3 up=c.transform.up;
                            float lf=Vector3.Dot(bones[0].forward,up),rf=Vector3.Dot(bones[1].forward,up);
                            float lt=Vector3.Dot(bones[2].forward,up),rt=Vector3.Dot(bones[3].forward,up);
                            bool toeStand=lf<-.07f && rf<-.07f && Mathf.Abs(lt)<.08f && Mathf.Abs(rt)<.08f;
                            int side=MakerSupport.Candidate(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,fs,toeStand);
                            Support.Track(clipName,Time.frameCount,side,lFootY,rFootY,lf,rf,ctl.Shoes.CanTrack,lt,rt);
                            tracked=true;
                        }
                    }
                    else
                    {
                        liftAllowed=Standing(asset,clipName);
                    }
                }
            }
            if(!tracked)Support=new MakerSupport();
            bool nativeScene=native && sceneMode;
            float ankleWeight=1f;
            if(nativeScene)
            {
                // No Stiletto action table is present. Use the live pose, including toe-only motions.
                bits=FlagRule.Resolve(asset,clipName,ctl.SceneName=="H",null,null,liftAllowed,pitch,out ankleWeight);
                if(bits==0)bits=liftAllowed?FlagRule.Stand:FlagRule.Pose;
                liftAllowed=(bits&FlagRule.Height)!=0;
            }
            else if(sceneMode && bits==0 && !liftAllowed)
            {
                // Known non-standing clips may skip the full posture sample.
                pitch=.5f*(Mathf.DeltaAngle(0f,before[0].eulerAngles.x)+Mathf.DeltaAngle(0f,before[1].eulerAngles.x));
                bits=FlagRule.NonStanding(pitch,out ankleWeight);
            }
            bool mask=sceneMode && bits!=0;
            bool ankleOn=!mask || (bits&FlagRule.Ankle)!=0;
            bool toeOn=!mask || (bits&FlagRule.Toe)!=0;
            if(mask && ((bits&FlagRule.Height)==0 || (bits&FlagRule.Knee)!=0))liftAllowed=false;
            wasStanding=liftAllowed;
            if(basic)
            {
                // Only cancel the mirror component. A common turn or slope must
                // survive. Derive the suggested values before applying shoe pitch.
                Vector3 left=c.transform.InverseTransformDirection(bones[0].forward);
                Vector3 right=c.transform.InverseTransformDirection(bones[1].forward);
                float yawL=Mathf.Atan2(left.x,left.z)*Mathf.Rad2Deg;
                float yawR=Mathf.Atan2(right.x,right.z)*Mathf.Rad2Deg;
                float rollL=Mathf.Asin(Mathf.Clamp(c.transform.InverseTransformDirection(bones[0].right).y,-1,1))*Mathf.Rad2Deg;
                float rollR=Mathf.Asin(Mathf.Clamp(c.transform.InverseTransformDirection(bones[1].right).y,-1,1))*Mathf.Rad2Deg;
                mirrorYaw=Mathf.Clamp(Mathf.Round(Mathf.DeltaAngle(yawL,yawR)*2)*.25f,-15,15);
                mirrorRoll=Mathf.Clamp(Mathf.Round((rollR-rollL)*2)*.25f,-12,12);
            }
            bool useCard=card.ScaleZ>0;
            oldHeight=origin.localPosition;
            // Never reuse a measurement made in another pose as the basic
            // barefoot reference. The reverse is safe for the same character.
            if(nativeScene && !GameContext.Studio)
            {
                BaseLift=0;
                if(FitPlugin.Bare.Value && ctl.SceneName!="H" && liftAllowed && GameContext.MainGame)
                {
                    Stiletto13.MeasureMapBase(c,ctl,info,origin,clipName);
                    BaseLift=ctl.MapBaseLift;
                }
            }
            else if(!checkedBase && (basic || (sceneMode && levelStand)))
            {
                checkedBase=true;
                float y;
                string detail;
                if(Contact.Bare(c.rendBody as SkinnedMeshRenderer,c.transform,out y,out detail,basic) && Mathf.Abs(y)>=.002f)
                    BaseLift=-y;
            }
            else if(action && !checkedBase && levelStand && measuredClip!=clipName)
            {
                float y;
                actionBase=Contact.Bare(c.rendBody as SkinnedMeshRenderer,c.transform,out y) && Mathf.Abs(y)>=.002f?-y:0;
            }
            if(action)measuredClip=clipName;
            // A calibration step can move the target by centimetres. Limit
            // visible motion while the solver samples the full target height.
            float baseline=action && !checkedBase?actionBase:BaseLift;
            float desired=liftAllowed?(pose.Height+baseline+Support.Lift):0f;
            float displayed=(basic && ctl)?ctl.PreviewLift(desired,firstEstimate):desired;
            if(!basic && ctl) ctl.SyncPreviewLift(liftAllowed?displayed:pose.Height+BaseLift);
            Remaining=desired-displayed;
            Vector3 lift=c.transform.TransformVector(Vector3.up*displayed);
            newHeight=oldHeight+(origin.parent?origin.parent.InverseTransformVector(lift):lift);
            float angleL=basic?pose.Angle:FlagRule.ClampPoseAnkle(Mathf.DeltaAngle(0f,before[0].eulerAngles.x),pose.Angle);
            float angleR=basic?pose.Angle:FlagRule.ClampPoseAnkle(Mathf.DeltaAngle(0f,before[1].eulerAngles.x),pose.Angle);
            for(int j=0;j<bones.Length;j++)
            {
                float turnScale=j==0?ankleWeight:-ankleWeight;
                float ang=(j==0 || j==2)?angleL:angleR;
                // Mask each local delta separately. A toe-only action must retain
                // its relative rotation even when the ankle is not driven.
                float toeDelta=toeOn?pose.Toe-(ankleOn?Mathf.Lerp(pose.Angle,ang,ankleWeight):pose.Angle):0f;
                ang*=ankleWeight;
                // Rotate the shoe as one piece. Leave the relative toe curl and
                // the lifted leg's ankle completely out of the contact solve.
                if(j<2 && (Support.Side==MakerSupport.Both || Support.Side==(j==0?MakerSupport.Left:MakerSupport.Right)))
                    ang+=Support.Pitch;
                after[j]=j<2?(ankleOn?before[j]*Quaternion.Euler(0,turnScale*trim.Turn,turnScale*trim.Roll)*Quaternion.Euler(ang,0,0):before[j])
                            :before[j]*Quaternion.Euler(toeDelta,0,0);
                newPosition[j]=oldPosition[j]+(j<2?before[j]*Vector3.forward*trim.FootZ:Vector3.up*trim.ToeY)*.001f;
                // ABMX applies the card's offset in parent space. Its Z scale
                // belongs to the foot, independent of the toe-length slider.
                if(j<2 && useCard) newPosition[j].z+=card.Z;
                float z=j>=2?1+trim.Length*.01f:useCard?card.ScaleZ:1;
                newScale[j]=Vector3.Scale(oldScale[j],new Vector3(1,1,z));
            }
            lastFrame=Time.frameCount;
            DrivesAnkle=ankleOn && ankleWeight>0f;
            applied=true;
            origin.localPosition=newHeight;
            for(int j=0;j<bones.Length;j++)
            {
                bones[j].localRotation=after[j];
                if(useCard || !trim.Neutral)
                {
                    bones[j].localPosition=newPosition[j];
                    bones[j].localScale=newScale[j];
                }
            }
            Basic=basic;
            StandingPose=liftAllowed;
            if(nativeScene && !GameContext.Studio)Status=liftAllowed?"内置站立校正":"内置脚部校正 · 保留动作高度";
            else if(sceneMode)Status=liftAllowed?"工作室 · 自动站立校正":"工作室 · 保留动作高度";
            else if(basic) Status=useCard?"卡内 BSS 脚型 · 基本站姿，已按鞋底测量":"基本站姿 · 解算后贴地，保留上身姿势";
            else if(liftAllowed) Status=Support.Side!=0?"编辑器动作 · 支撑脚临时校正":"编辑器动作 · 保留鞋型";
            else Status="编辑器动作 · 脚踝与鞋跟已保持（非站姿不抬升）";
            return true;
        }
    }
}
