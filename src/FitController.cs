using System;
using UnityEngine;
namespace KKAutoFit
{
    [DisallowMultipleComponent]
    public sealed class FitController : MonoBehaviour
    {
        public ChaControl ChaControl { get; private set; }
        internal readonly ShoeState Shoes=new ShoeState();
        internal readonly Stiletto2 V2=new Stiletto2();
        internal readonly EyeFix Eyes=new EyeFix();
        internal readonly AccessoryFix Accessories=new AccessoryFix();
        internal readonly BareStand Bare=new BareStand();
        internal readonly StandLegs Legs=new StandLegs();
        internal bool Limited;
        bool paused;
        internal bool Comparing { get; private set; }
        internal bool Paused { get { return paused || Comparing; } set { paused=value; } }
        internal float MapBaseLift;
        internal bool MapBaseChecked;
        internal int MapBaseNextFrame;
        internal MapBaseSamples MapSamples;
        internal IdleSupport MapIdleSupport;
        internal bool AutoStand;
        internal string LastGuiKey;
        internal Component injectedOwner;
        internal string injectedKey;
        internal byte injectedBits;
        internal int ankleBlendFrame=-1;
        internal float ankleWeight=1f;
        internal object savedFlags;
        Transform boneBody,cachedHips,cachedKneeL,cachedKneeR;
        internal bool GetPostureBones(out Transform hips,out Transform kneeL,out Transform kneeR)
        {
            hips=kneeL=kneeR=null;
            var c=ChaControl;
            if(!c || !c.objBodyBone) return false;
            Transform body=c.objBodyBone.transform;
            if(boneBody!=body || !cachedHips || !cachedKneeL || !cachedKneeR)
            {
                boneBody=body;
                string rootPath="cf_j_root/cf_n_height/cf_j_hips";
                cachedHips=body.Find(rootPath);
                if(!cachedHips && body.parent) cachedHips=body.parent.Find(rootPath);
                if(cachedHips)
                {
                    cachedKneeL=cachedHips.Find("cf_j_waist01/cf_j_waist02/cf_j_thigh00_L/cf_j_leg01_L");
                    cachedKneeR=cachedHips.Find("cf_j_waist01/cf_j_waist02/cf_j_thigh00_R/cf_j_leg01_R");
                }
                else { cachedKneeL=cachedKneeR=null; }
            }
            hips=cachedHips;kneeL=cachedKneeL;kneeR=cachedKneeR;
            return hips && kneeL && kneeR;
        }
        // Called after SamplePosture, with the original pre-lift ankle positions.
        // In H a seated actor can have both shins upright and both feet near
        // the floor. Require support from the same leg that reaches the floor.
        internal bool StandingForLift(float hipsY,float lFootY,float rFootY,float lKneeY,float rKneeY,
                                      float lUpY,float rUpY,bool wasStanding)
        {
            float scale=Shoes.FootScaleValue;
            if(!FlagRule.IsStandingOrSingleLeg(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,scale,wasStanding))
                return false;
            if(SceneName!="H") return true;
            float reach=(wasStanding?.16f:.14f)*Mathf.Clamp(scale,.55f,1.8f);
            return (lFootY<=reach && SupportsLift(cachedKneeL,lUpY,wasStanding)) ||
                   (rFootY<=reach && SupportsLift(cachedKneeR,rUpY,wasStanding));
        }
        bool SupportsLift(Transform knee,float footUp,bool wasStanding)
        {
            // Keep flat-footed crouches. With an inclined foot, check how much
            // of the thigh points down, independent of stature and leg length.
            if(footUp>=(wasStanding?.94f:.96f)) return true;
            if(!knee || !knee.parent) return false;
            Vector3 thigh=ChaControl.transform.InverseTransformVector(knee.parent.position-knee.position);
            return thigh.normalized.y>=(wasStanding?.50f:.60f);
        }
        internal void ClearMapHeight()
        {
            MapIdleSupport=new IdleSupport();
            MapBaseLift=0;MapBaseChecked=false;MapBaseNextFrame=0;MapSamples=new MapBaseSamples();
        }
        internal void ResetMapBase()
        {
            ClearMapHeight();
            AutoStand=false;LastGuiKey=null;
        }
        float next,stable;
        int signature;
        int lastShoe;
        UnityEngine.SceneManagement.Scene cachedScene;
        string sceneName;
        // Check ownership on scene moves without asking Unity for a new name on every IK callback.
        internal string SceneName
        {
            get
            {
                var scene=gameObject.scene;
                if(sceneName==null || cachedScene!=scene)
                {
                    cachedScene=scene;
                    sceneName=scene.name;
                }
                return sceneName;
            }
        }
        internal void EndShoeAction()
        {
            if(injectedOwner || savedFlags!=null) Stiletto13.ReleaseFlags(this);
            AutoStand=false;
            LastGuiKey=null;
        }
        int liftFrame=-1;
        float displayedLift;
        // Both the shoe and barefoot passes request a height relative to
        // the unmodified character. Advance at most once per rendered frame.
        internal void SyncPreviewLift(float value)
        {
            displayedLift=value;
            liftFrame=Time.frameCount;
        }
        internal float PreviewLift(float desired,bool firstEstimate=false)
        {
            int frame=Time.frameCount;
            if(liftFrame<0 || liftFrame<frame-1) displayedLift=0;
            // A reloaded heel can briefly report a much lower bind-pose
            // estimate. Let the first contact sample confirm a downward step.
            if(liftFrame!=frame && !(firstEstimate && displayedLift>desired))
                displayedLift=Mathf.MoveTowards(displayedLift,desired,Mathf.Clamp(.36f*Time.unscaledDeltaTime,.003f,.008f));
            liftFrame=frame;
            return displayedLift;
        }
        internal void ShoeLoaded()
        {
            Shoes.Forget();
            if(!Paused) next=0;
        }
        internal void ChangeDriver()
        {
            Shoes.Reset();
            Bare.Clear();Legs.Clear();Accessories.ClearTips();
            ResetMapBase();liftFrame=-1;next=0;
        }
        static int VisibleSlot(ChaControl c)
        {
            if(!c || !c.loadEnd || c.fileStatus==null || c.objClothes==null || c.fileStatus.clothesState==null)return 0;
            int i=c.fileStatus.shoesType==0?7:8;
            if(i>=c.objClothes.Length || i>=c.fileStatus.clothesState.Length || c.fileStatus.clothesState[i]!=0)return 0;
            var shoe=c.objClothes[i];
            return shoe && shoe.activeInHierarchy?shoe.GetInstanceID():0;
        }
        bool pendingShoeTick,pendingShoeRecheck;
        internal string Title
        {
            get { return ChaControl && ChaControl.fileParam!=null ? ChaControl.fileParam.fullname : UI.T("角色","Character","キャラ"); }
        }
        internal void Reload()
        {
            EndShoeAction();
            liftFrame=-1;
            boneBody=cachedHips=cachedKneeL=cachedKneeR=null;
            lastShoe=signature=0;
            Limited=false;
            Schedule(true);
        }
        internal void TogglePause()
        {
            if(Comparing) return;
            paused=!paused;
            PauseChanged();
        }
        internal void Compare(bool value)
        {
            if(Comparing==value || paused) return;
            Comparing=value;
            PauseChanged();
        }
        void PauseChanged()
        {
            if(Paused) Stiletto13.ReleaseFlags(this);
            liftFrame=-1;
            ResetMapBase();
            Limited=false;
            Schedule(true);
            if(FitPlugin.HasGuard && ChaControl) ShapeGuard.Refresh(ChaControl);
        }
        void Awake() { ChaControl=GetComponent<ChaControl>(); }
        void OnEnable()
        {
            if(!ChaControl) return;
            if(!FitPlugin.Characters.Contains(this)) FitPlugin.Characters.Add(this);
            Reload();
        }
        void OnDisable() { Release(); }
        void OnDestroy() { Release(); }
        void Release()
        {
            Comparing=false;
            Stiletto13.ReleaseFlags(this);
            FitPlugin.Characters.Remove(this);
            boneBody=cachedHips=cachedKneeL=cachedKneeR=null;
            ResetMapBase();
            ClearRepairs();
            try { Shoes.Reset(); } catch(Exception e) { FitPlugin.Warn(e); }
            pendingShoeTick=pendingShoeRecheck=false;
        }
        internal void Schedule(bool shoes)
        {
            if(shoes) { pendingShoeTick=false; Shoes.Reset(); ClearRepairs(); ResetMapBase(); }
            else { Bare.Clear();Shoes.ResetUpper(); ResetMapBase(); }
            pendingShoeRecheck=true;
            stable=Time.realtimeSinceStartup+.68f;
            next=0;
        }
        internal void ClearRepairs()
        {
            Bare.Clear();
            Legs.Clear();
            try { Eyes.Reset(); } catch(Exception e) { FitPlugin.Warn(e); }
            try { Accessories.Reset(); } catch(Exception e) { FitPlugin.Warn(e); }
        }
        internal void CheckRepairs(ChaControl c)
        {
            try { if(!Paused && FitPlugin.Eyes.Value) Eyes.Tick(c);else Eyes.Reset(); }
            catch(Exception e) { FitPlugin.Warn(e); Eyes.Reset(); }
            try { if(!Paused && FitPlugin.Accessories.Value) Accessories.Tick(c);else Accessories.Reset(); }
            catch(Exception e) { FitPlugin.Warn(e); Accessories.Reset(); }
        }
        static int Signature(ChaControl c)
        {
            unchecked
            {
                int h=c.rendBody?c.rendBody.GetInstanceID():1;
                var body=c.rendBody as SkinnedMeshRenderer;
                if(body && body.sharedMesh) h=h*31+body.sharedMesh.GetInstanceID();
                var states=c.fileStatus.clothesState;
                GameObject[] slots=c.objClothes;
                if(FitPlugin.Upper.Value)
                {
                    int shoe=c.fileStatus.shoesType==0?7:8;
                    if(states!=null && shoe<states.Length && shoe<slots.Length && states[shoe]==0 && slots[shoe] && slots[shoe].activeInHierarchy)
                        h=h*31+shoe;
                }
                for(int i=0;i<Math.Min(7,slots.Length);i++)
                {
                    GameObject ob=slots[i];
                    h=h*31+(ob?ob.GetInstanceID():0);
                    h=h*31+(ob && ob.activeInHierarchy?1:0);
                    if(states!=null && i<states.Length) h=h*31+states[i];
                }
                float[] values=c.fileBody==null?null:c.fileBody.shapeValueBody;
                if(values!=null) for(int i=0;i<values.Length;i++) h=h*31+Mathf.RoundToInt(values[i]*1000);
                return h;
            }
        }
        void Update()
        {
            Bare.Undo();Shoes.Preview.Undo();Legs.Undo();
            float now=Time.realtimeSinceStartup;
            if(!FitPlugin.Running || !ChaControl) return;
            // Stiletto can finish Setup one frame before the shoe root becomes active.
            // Only wake the regular scan on a visibility or instance change.
            if(!Paused && FitPlugin.Heels.Value &&
               (Stiletto13.Native || (FitPlugin.Stand.Value && GameContext.Maker) || SceneName=="H"))
            {
                int slot=VisibleSlot(ChaControl);
                if(lastShoe!=slot)
                {
                    lastShoe=slot;
                    next=0;
                    if(slot==0 && SceneName=="H") EndShoeAction();
                }
            }
            if(now<next)return;
            next=now+.38f;
            ChaControl c=ChaControl;
            if(!c || !c.loadEnd || c.fileStatus==null || c.objClothes==null || !c.objBodyBone) return;
            try
            {
                CheckRepairs(c);
                int hash=Signature(c);
                if(signature!=hash) { signature=hash;Schedule(false);next=now+.32f; }
                pendingShoeTick=!Paused;
            }
            catch(Exception e) { pendingShoeTick=pendingShoeRecheck=false; next=now+3;FitPlugin.Warn(e); }
        }
        // KKABMX finishes collecting its baseline at end of frame and only
        // applies the new scale in the following LateUpdate. Consume the
        // scheduled scan once, after that pass and before our own preview.
        internal void TickShoes()
        {
            if(!pendingShoeTick) return;
            ChaControl c=ChaControl;
            if(!c || !c.loadEnd || c.fileStatus==null || c.objClothes==null || !c.objBodyBone ||
               AbmxBridge.NeedsBaseline(c)) return;
            pendingShoeTick=false;
            float now=Time.realtimeSinceStartup;
            try
            {
                Shoes.Tick(c);
                bool scaleChanged=Shoes.RefreshScale(c);
                if(scaleChanged) ClearMapHeight();
                if(!scaleChanged && (!pendingShoeRecheck || now<stable)) return;
                if(now>=stable) pendingShoeRecheck=false;
                // The initial shoe setup can precede the final body mesh
                // and scale. Refresh after changes have settled.
                Shoes.Preview.RefreshBase();
                Shoes.Recheck();
            }
            catch(Exception e) { pendingShoeRecheck=false; next=now+3;FitPlugin.Warn(e); }
        }
    }
}
