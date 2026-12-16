using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKAutoFit
{
    // Temporary Maker-only base height. No changes to the card, ABMX or
    // Stiletto presets. Wearing shoes invalidates the barefoot correction.
    internal sealed class BareStand
    {
        Transform body;
        SkinnedMeshRenderer skin;
        Mesh mesh;
        readonly List<AnimatorClipInfo> clips=new List<AnimatorClipInfo>(2);
        static readonly List<Renderer> renderers=new List<Renderer>(8);
        Vector3 before,after;
        float targetHeight;
        float mountedAngle,mountedLift;
        int mountStamp;
        int? mountInputs;
        float mountDepth,mountSpan;
        string mountNote;
        internal bool Mounted { get {return posed && mountedAngle>0f;} }
        internal bool Inclined { get; private set; }
        internal bool FullSole { get {return extraLift>0f;} }
        int? extraKey;
        float extraLift,extraAngle;
        string extraName;
        void ClearExtra()
        {
            extraKey=null;extraLift=extraAngle=0;extraName=null;
        }
        float nextMount;
        readonly Transform[] joints=new Transform[4];
        readonly Quaternion[] oldRot=new Quaternion[4],newRot=new Quaternion[4];
        bool posed;
        void RestoreFeet()
        {
            if(!posed)return;
            for(int i=0;i<4;i++)
                if(joints[i] && Mathf.Abs(Quaternion.Dot(joints[i].localRotation,newRot[i]))>.9999998f)
                    joints[i].localRotation=oldRot[i];
            posed=false;
        }
        void Pitch(float angle)
        {
            for(int i=0;i<4;i++)
            {
                if(!posed) oldRot[i]=joints[i].localRotation;
                newRot[i]=oldRot[i]*Quaternion.Euler(i<2?angle:-angle,0f,0f);
                joints[i].localRotation=newRot[i];
            }
            posed=true;
        }
        void ForgetMounted()
        {
            mountInputs=null;mountNote=null;
            mountedAngle=mountedLift=0;
        }
        // Some outfits have no shoe item and use two heel-mounted meshes.
        bool FindMount(FitController ctl,Transform root,float floor,out float rear,out float span)
        {
            if(!AccessorySole.MeasureMounted(ctl.ChaControl,root,floor,out rear,out span) ||
               floor-rear<.012f || floor-rear>.12f) return false;
            return FindFeet(ctl);
        }
        bool FindFeet(FitController ctl) { return BindFeet(ctl,joints); }
        internal static bool BindFeet(FitController ctl,Transform[] joints)
        {
            Transform hip,l,r;
            if(!ctl.GetPostureBones(out hip,out l,out r))return false;
            joints[0]=l.Find("cf_j_leg03_L/cf_j_foot_L");
            joints[1]=r.Find("cf_j_leg03_R/cf_j_foot_R");
            if(!joints[0] || !joints[1])return false;
            joints[2]=joints[0].Find("cf_j_toes_L");
            joints[3]=joints[1].Find("cf_j_toes_R");
            return joints[2] && joints[3];
        }
        // A complete rigid accessory or a pair of soles skinned into a lower
        // garment can be worn while the actual shoe slot is empty. Keep this
        // separate from the barefoot baseline and from narrow heel shafts.
        void FindExtra(FitController ctl,Transform root,float floor)
        {
            ChaControl c=ctl.ChaControl;
            if(!FindFeet(ctl)) { ClearExtra();return; }
            GameObject lower=c.objClothes.Length>1?c.objClothes[1]:null;
            var parts=EmbeddedSole.Parts(lower);
            int key=EmbeddedSole.Key(parts,MountInputs(c));
            if(extraKey==key)return;
            ClearExtra();
            extraKey=key;
            float back,ball,span;
            SkinnedMeshRenderer sole=null;
            if(mountStamp!=0 && AccessorySole.Measure(c,root,floor,floor,out back,out ball,out span,true) &&
                span>=.080f && span<=.265f && floor-back>.005f && floor-ball>.005f &&
                Mathf.Abs(back-ball)<.018f)
                extraName="成对整鞋挂件";
            else
            {
                sole=EmbeddedSole.Find(parts);
                if(!sole || !EmbeddedSole.Measure(sole,root,out back,out ball) ||
                   floor-back<.022f || floor-ball<.003f || ball-back<.005f || ball-back>.080f)return;
                extraName="下装内嵌鞋底";
            }
            float lift=floor-Mathf.Min(back,ball);
            if(lift<.005f || lift>.110f)return;
            if(Mathf.Abs(back-ball)<.0025f) {extraLift=lift;return;}
            float lo=sole?0f:-6f,hi=sole?Mathf.Min(Pose.MaxAngle,52f):6f;
            try
            {
                for(int i=0;i<7;i++)
                {
                    float a=(lo+hi)*.5f;
                    Pitch(a);
                    if(sole)
                    {
                        if(!EmbeddedSole.Measure(sole,root,out back,out ball))return;
                    }
                    else if(!AccessorySole.Measure(c,root,floor,floor,out back,out ball,out span,true))return;
                    if(Mathf.Abs(back-ball)<.002f)
                    {
                        float bare;string details;
                        float low=Mathf.Min(back,ball);
                        if(!Contact.Bare(skin,root,out bare,out details,true,a>0f) ||
                           bare<low-.001f || floor-low<.003f || floor-low>.135f)return;
                        extraLift=floor-low;extraAngle=a;return;
                    }
                    if(ball>back)lo=a;else hi=a;
                }
            }
            finally { RestoreFeet(); }
        }
        // FitController clears us on outfit/slider changes. External bone edits
        // can happen in place. Idle ankle motion changes world matrices even
        // on an unchanged rig. Use the card's pitch and static rig inputs.
        int MountInputs(ChaControl c)
        {
            unchecked
            {
                int h=mountStamp*31+Mathf.RoundToInt(AbmxBridge.FootPitch(c)*100f);
                for(int i=0;i<joints.Length;i++)
                {
                    h=h*31+joints[i].GetInstanceID();
                    h=h*31+joints[i].localScale.GetHashCode();
                    if(i>=2) h=h*31+joints[i].localPosition.GetHashCode();
                }
                int count=mesh.blendShapeCount;
                for(int i=0;i<count;i++)
                    h=h*31+Mathf.RoundToInt(skin.GetBlendShapeWeight(i)*100f);
                return h;
            }
        }
        bool SameMount(int key,float depth,float span)
        {
            // Match the 2 mm solve tolerance. Compare to the last solve, so
            // cumulative edits also invalidate the cached trial angles.
            return mountInputs==key && Mathf.Abs(depth-mountDepth)<.002f && Mathf.Abs(span-mountSpan)<.002f;
        }
        // Require actual skin under the ball and bilateral heel support.
        // Trial poses are undone within the same LateUpdate, before rendering.
        void FitMounted(ChaControl c,Transform root,float floor,float rear,float span,int key)
        {
            ForgetMounted();
            mountDepth=floor-rear;mountSpan=span;
            float a=0f,error=floor-rear;
            float lower=0,upper=Mathf.Min(64f,Pose.MaxAngle);
            try
            {
                for(int i=0;i<8;i++)
                {
                    float step=Mathf.Atan2(error,Mathf.Clamp(span,.070f,.185f))*Mathf.Rad2Deg*.90f;
                    a=i==0 || a+step<=lower || a+step>=upper || i>=4 ? (lower+upper)*.5f:a+step;
                    Pitch(a);
                    float ball;string detail;
                    if(!Contact.Bare(skin,root,out ball,out detail,true,true)) { mountNote=" · 缺少前掌支撑";return; }
                    if(!AccessorySole.MeasureMounted(c,root,ball,out rear,out span)) { mountNote=" · 试角后跟不对称";return; }
                    error=ball-rear;
                    if(error>0f)lower=a;else upper=a;
                    float lift=floor-Mathf.Min(rear,ball);
                    if(a>=3f && Mathf.Abs(error)<.002f && lift>.003f && lift<.135f)
                    {
                        mountedAngle=a;mountedLift=lift;mountInputs=key;return;
                    }
                }
                // A complete search with no solution is repeatable too. Missing
                // or incomplete support above is transient and must be retried.
                mountNote=string.Format(" · 附加鞋跟未收敛 {0:0.#}° 差 {1:0.#} mm",a,error*1000);
                mountInputs=key;
            }
            finally { RestoreFeet(); }
        }
        bool measured;
        bool applied;
        internal bool Shown { get { return applied && last==Time.frameCount; } }
        float next;
        int last=-1;
        internal string Status="";
        internal void Undo()
        {
            RestoreFeet();
            if(applied && body && (body.localPosition-after).sqrMagnitude<1e-12f) body.localPosition=before;
            applied=false;
        }
        bool wasStanding;
        internal void Clear()
        {
            Undo();body=null;skin=null;mesh=null;measured=false;wasStanding=false;targetHeight=0;next=0;last=-1;Status="";
            ForgetMounted();ClearExtra();Inclined=false;mountStamp=0;
        }
        // Empty and hidden shoe prefabs can stay active. Renderer.isVisible
        // depends on camera culling, so check the actual enabled meshes instead.
        internal static bool HasVisibleShoe(GameObject shoe)
        {
            if(!shoe || !shoe.activeInHierarchy) return false;
            try
            {
                shoe.GetComponentsInChildren<Renderer>(false,renderers);
                foreach(Renderer r in renderers)
                {
                    if(!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var skinned=r as SkinnedMeshRenderer;
                    var filter=r is MeshRenderer?r.GetComponent<MeshFilter>():null;
                    Mesh m=skinned?skinned.sharedMesh:(filter?filter.sharedMesh:null);
                    if(m && m.vertexCount>=3 && m.subMeshCount>0) return true;
                }
                return false;
            }
            finally { renderers.Clear(); }
        }
        // Stiletto's HeelInfo may disappear or keep a stale clip after
        // removing shoes. Verify the live base layer, including blend states.
        // Follow the dominant base clip during blends without allocating a clip array.
        AnimationClip dominant;
        string currentClip="";
        RuntimeAnimatorController currentController;
        string controllerName="";
        internal string Clip(Animator animator,out string asset)
        {
            asset="";
            if(!animator || !animator.isInitialized || animator.layerCount==0)return "";
            var controller=animator.runtimeAnimatorController;
            if(controller!=currentController)
            {
                currentController=controller;
                controllerName=controller?controller.name:"";
            }
            asset=controllerName;
            clips.Clear();
            animator.GetCurrentAnimatorClipInfo(0,clips);
            float weight=0;
            AnimationClip best=null;
            foreach(var item in clips)
                if(item.weight>weight && item.clip) { best=item.clip;weight=item.weight; }
            if(!best)return "";
            if(best!=dominant) { dominant=best;currentClip=best.name; }
            return currentClip;
        }
        internal bool Basic(Animator animator)
        {
            if(!animator || !animator.isInitialized || animator.layerCount==0 || animator.IsInTransition(0)) return false;
            var controller=animator.runtimeAnimatorController;
            if(!controller || !string.Equals(controller.name,"custom_pose",StringComparison.OrdinalIgnoreCase)) return false;
            clips.Clear();
            animator.GetCurrentAnimatorClipInfo(0,clips);
            bool basic=false;
            foreach(var item in clips)
            {
                if(item.weight<=0) continue;
                if(!item.clip || !string.Equals(item.clip.name,"Stand_D_00",StringComparison.OrdinalIgnoreCase)) return false;
                basic=true;
            }
            return basic;
        }
        bool StandingPose(ChaControl c,Transform origin,FitController ctl)
        {
            if(!c || !origin || !ctl) return false;
            Transform hips,kl,kr;
            if(!ctl.GetPostureBones(out hips,out kl,out kr)) return false;
            Transform fl=kl.Find("cf_j_leg03_L/cf_j_foot_L");
            Transform fr=kr.Find("cf_j_leg03_R/cf_j_foot_R");
            if(!fl || !fr) return false;
            Vector3 bodyOffset=origin.parent?origin.parent.TransformVector(origin.localPosition):origin.localPosition;
            float bodyY=c.transform.InverseTransformVector(bodyOffset).y;
            float hipsY=c.transform.InverseTransformPoint(hips.position).y-bodyY;
            float lFootY=c.transform.InverseTransformPoint(fl.position).y-bodyY;
            float rFootY=c.transform.InverseTransformPoint(fr.position).y-bodyY;
            float lKneeY=c.transform.InverseTransformPoint(kl.position).y-bodyY;
            float rKneeY=c.transform.InverseTransformPoint(kr.position).y-bodyY;
            float lUpY=c.transform.InverseTransformDirection(fl.up).y;
            float rUpY=c.transform.InverseTransformDirection(fr.up).y;
            return FlagRule.IsStandingOrSingleLeg(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,ctl.Shoes.FootScaleValue,wasStanding);
        }
        internal void Render(ChaControl c)
        {
            if(last==Time.frameCount) return;
            if(!c || !c.loadEnd || c.fileStatus==null || c.fileStatus.clothesState==null ||
               !c.objBodyBone || c.objClothes==null)
            { Clear();return; }
            int slot=c.fileStatus.shoesType==0?7:8;
            if(slot>=c.fileStatus.clothesState.Length || slot>=c.objClothes.Length ||
               (c.fileStatus.clothesState[slot]==0 && HasVisibleShoe(c.objClothes[slot]))) { Clear();return; }
            last=Time.frameCount;
            var ctl=c.GetComponent<FitController>();
            Transform origin=c.objBodyBone.transform.parent;
            bool basic=Basic(c.animBody);
            if(basic)
            {
                wasStanding=true;
                StandLegs.Apply(c);
                Align(c.rendBody as SkinnedMeshRenderer,origin,c.transform,ctl);
                return;
            }
            Undo();
            // Any fitted shoe or authored toe-stand offset belongs to the
            // neutral pose. Only the ordinary barefoot baseline is reusable.
            if(FullSole) { ClearExtra();next=0; }
            if(Inclined) { Inclined=false;measured=false;targetHeight=0;next=0; }
            bool stand=StandingPose(c,origin,ctl);
            wasStanding=stand;
            if(!stand)
            {
                Status="赤脚 · 非站姿不抬升";
                return;
            }
            if(measured && body==origin && origin && origin.parent && targetHeight!=0f)
            {
                Vector3 shift=origin.parent.InverseTransformVector(c.transform.TransformVector(targetHeight*Vector3.up));
                before=origin.localPosition;after=before+shift;origin.localPosition=after;applied=true;
                Status=string.Format("赤脚 · 沿用站姿基准 {0:+0.0;-0.0;0} mm",targetHeight*1000f);
            }
            else Status=measured?"赤脚 · 双脚已贴地":"赤脚 · 切回「基本」可测基线";
        }
        internal void Align(SkinnedMeshRenderer source,Transform origin,Transform root,FitController ctl=null)
        {
            Undo();
            if(!source || !source.sharedMesh || !source.enabled || !source.gameObject.activeInHierarchy || !origin || !root ||
               origin==root || !origin.parent || !origin.IsChildOf(root))
            { Clear();Status="赤脚 · 等待身体网格与骨骼";return; }
            int stamp=mountStamp;
            if(Time.realtimeSinceStartup>=nextMount || next==0)
            {
                nextMount=Time.realtimeSinceStartup+.35f;
                stamp=ctl && FitPlugin.Heels.Value && FitPlugin.Refine.Value && GameContext.Maker
                    ?AccessorySole.Stamp(ctl.ChaControl):0;
            }
            bool changed=body!=origin || skin!=source || mesh!=source.sharedMesh || stamp!=mountStamp;
            if(changed || Time.realtimeSinceStartup>=next)
            {
                if(changed){ForgetMounted();ClearExtra();}
                mountStamp=stamp;
                body=origin;skin=source;mesh=source.sharedMesh;next=Time.realtimeSinceStartup+1.8f;
                float y;string detail;
                measured=Contact.Bare(skin,root,out y,out detail,true);
                Inclined=false;
                if(!measured && ctl && stamp==0 && AbmxBridge.FootPitch(ctl.ChaControl)>=6f)
                    Inclined=measured=Contact.BareIncline(skin,root,out y,out detail);
                if(!measured) { ForgetMounted();ClearExtra();Status="赤脚 · "+detail;return; }
                targetHeight=Mathf.Abs(y)<.0008f?0:-y;
                Status=targetHeight==0?"赤脚 · 双脚已贴地"+detail:
                    string.Format("赤脚 · 临时校准高度 {0:+0.0;-0.0;0} mm",-y*1000)+detail;
                float rear,span;
                if(stamp!=0 && ctl && FindMount(ctl,root,y,out rear,out span))
                {
                    ClearExtra();
                    // Keep the periodic barefoot sample for in-place edits, but
                    // avoid baking the entire body up to eight more times on idle.
                    int key=MountInputs(ctl.ChaControl);
                    if(!SameMount(key,y-rear,span))FitMounted(ctl.ChaControl,root,y,rear,span,key);
                    if(mountNote!=null)Status+=mountNote;
                }
                else
                {
                    ForgetMounted();
                    if(!Inclined && ctl && FitPlugin.Heels.Value && FitPlugin.Refine.Value && GameContext.Maker)
                        FindExtra(ctl,root,y);
                    else ClearExtra();
                }
                if(FullSole)Status=string.Format("{0} · 脚踝 {1:0.#}°  抬升 {2:0.#} mm",extraName,extraAngle,extraLift*1000f);
                if(mountedAngle>0f)Status=string.Format("附加鞋跟 · 脚踝 {0:0.#}°  抬升 {1:0.#} mm",mountedAngle,mountedLift*1000f);
            }
            if(!measured) return;
            if(mountedAngle>0f && joints[0] && joints[1] && joints[2] && joints[3])Pitch(mountedAngle);
            if(FullSole && extraAngle!=0f && joints[0] && joints[1] && joints[2] && joints[3])Pitch(extraAngle);
            float lift=FullSole?(extraAngle==0f || posed?extraLift:0f):(posed?mountedLift:0f);
            float offset=ctl?ctl.PreviewLift(targetHeight+lift):targetHeight;
            if(offset!=0)
            {
                Vector3 shift=body.parent.InverseTransformVector(root.TransformVector(offset*Vector3.up));
                before=body.localPosition;after=before+shift;body.localPosition=after;applied=true;
            }
        }
    }
}
