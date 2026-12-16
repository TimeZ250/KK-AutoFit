using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace KKAutoFit
{
    // Restore a missing reference only on a live accessory instance. Never edit
    // a shared prefab, card, material, or the archive from which it was loaded.
    internal sealed class AccessoryFix
    {
        sealed class Link
        {
            internal ChaAccessoryComponent owner;
            internal Renderer[] original, patched;
            internal int index;
            internal Renderer renderer;

            internal bool Held
            {
                get { return owner && ReferenceEquals(owner.rendNormal,patched) &&
                    ReferenceEquals(patched[index],renderer); }
            }
            internal void Undo()
            {
                if(!Held) return;
                // Preserve any edits to other slots made after the repair.
                for(int i=0;i<patched.Length;i++)
                    if(i!=index && !ReferenceEquals(patched[i],original[i]))
                    { patched[index]=original[index];return; }
                owner.rendNormal=original;
            }
        }

        readonly List<Link> repairs=new List<Link>();
        internal string Status="等待检查饰品";
        AccessorySole.Tip leftTip,rightTip;
        readonly List<AccessorySole.Tail> tails=new List<AccessorySole.Tail>();
        GameObject inspectedShoe;
        internal bool PrimaryHeel
        {
            get
            {
                return inspectedShoe && inspectedShoe.activeInHierarchy && leftTip!=null && rightTip!=null &&
                    leftTip.ToePlate && rightTip.ToePlate && leftTip.Shown && rightTip.Shown;
            }
        }

        internal void ClearTips()
        {
            inspectedShoe=null;
            foreach(var tail in tails)tail.Clear();
            tails.Clear();
            if(leftTip!=null) leftTip.Clear();
            if(rightTip!=null) rightTip.Clear();
            leftTip=rightTip=null;
        }
        internal void AlignOutliers(ChaControl c,GameObject shoe,bool active,bool paired=true)
        {
            if(!active || !c || !shoe || !c.objBodyBone || !GameContext.Maker)
            { ClearTips();return; }
            if(inspectedShoe==shoe) return;
            ClearTips();
            inspectedShoe=shoe;
            try
            {
                float rear,front,baseRear,baseFront;
                if(!paired)
                {
                    if(AccessorySole.Stamp(c)!=0 && Contact.Measure(shoe,c.transform,out baseRear,out baseFront) &&
                       Mathf.Abs(baseRear)<.007f && Mathf.Abs(baseFront)<.007f)
                        AccessorySole.Tail.Fit(c,tails);
                    return;
                }
                var left=AccessorySole.Tip.Find(c,"L");
                if(left==null)left=AccessorySole.Tip.FindPlatform(c,"L");
                if(left==null) return;
                var right=left.Platform?AccessorySole.Tip.FindPlatform(c,"R"):AccessorySole.Tip.Find(c,"R");
                if(!AccessorySole.Tip.Mirrored(left,right)) return;
                if(!Contact.Measure(shoe,c.transform,out baseRear,out baseFront) ||
                   !AccessorySole.Measure(c,c.transform,baseRear,baseFront,out rear,out front) ||
                   Mathf.Abs(rear)>.008f || Mathf.Abs(front)>.008f ||
                   baseFront-front<.025f) return;
                if(left.ToePlate)
                {
                    if(Mathf.Abs(baseRear)>.004f || Mathf.Abs(baseRear-rear)>.002f ||
                       Mathf.Abs(front)>.004f || Mathf.Abs(baseFront-front)>.16f)return;
                }
                else if(baseRear-rear<.025f)return;
                leftTip=left;rightTip=right;
                float join=Mathf.Min(baseRear,baseFront)-.004f;
                left.Show(join);
                right.Show(join);
                if(!left.Shown || !right.Shown) ClearTips();
            }
            catch(Exception e)
            {
                ClearTips();
                inspectedShoe=shoe;
                FitPlugin.Warn(e);
            }
        }

        internal static void Init(Harmony harmony)
        {
            // KK calls ChangeAccessoryColor before loadEnd. A missing renderer
            // can already be dereferenced here when a colour channel is enabled.
            var target=typeof(ChaControl).GetMethod("ChangeAccessoryColor",new[]{typeof(int)});
            if(target!=null)
                harmony.Patch(target,prefix:new HarmonyMethod(typeof(AccessoryFix),"BeforeColor"));
        }
        static void BeforeColor(ChaControl __instance,int slotNo)
        {
            if(!__instance || !FitPlugin.Running || !FitPlugin.Accessories.Value) return;
            try
            {
                var ctl=__instance.GetComponent<FitController>();
                if(ctl && ctl.enabled && !ctl.Paused)
                    ctl.Accessories.Check(At(__instance,slotNo));
            }
            catch(Exception e) { FitPlugin.Warn(e); }
        }
        static ChaAccessoryComponent At(ChaControl c,int i)
        {
            var slots=c.cusAcsCmp;
            var objects=c.objAccessory;
            if(i<0 || slots==null || objects==null || i>=slots.Length || i>=objects.Length) return null;
            var owner=slots[i];
            if(!owner || objects[i]!=owner.gameObject) return null;
            return owner;
        }
        static bool Uses(Renderer[] entries,Renderer item)
        {
            return entries!=null && Array.IndexOf(entries,item)>=0;
        }
        static SkinnedMeshRenderer Find(ChaAccessoryComponent owner)
        {
            // A nested accessory can have its own distinct set of references.
            if(owner.GetComponentsInChildren<ChaAccessoryComponent>(true).Length!=1) return null;
            SkinnedMeshRenderer found=null;
            foreach(var r in owner.GetComponentsInChildren<Renderer>(true))
            {
                if(!r || Uses(owner.rendNormal,r) || Uses(owner.rendHair,r) || Uses(owner.rendAlpha,r)) continue;
                if(!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if(found || !(r is SkinnedMeshRenderer)) return null;
                // KK's Initialize assigns on_* to rendNormal. The tutorial's
                // Implacable accessory uses n_c. Never guess for oa_* or cf_hair.
                if(r.name!="n_c" && !r.name.StartsWith("on_",StringComparison.Ordinal)) return null;
                found=(SkinnedMeshRenderer)r;
                if(!found.sharedMesh || found.sharedMesh.vertexCount==0 || !found.sharedMaterial) return null;
            }
            return found;
        }
        // False only for a missing reference that cannot be matched safely.
        bool Check(ChaAccessoryComponent owner)
        {
            if(!owner) return true;
            var list=owner.rendNormal;
            if(list==null || list.Length==0) return true;
            int hole=-1;
            for(int i=0;i<list.Length;i++)
            {
                if(list[i]) continue;
                if(hole>=0 || !ReferenceEquals(list[i],null)) return false;
                hole=i;
            }
            if(hole<0 || !owner.gameObject.scene.IsValid()) return true;
            var item=Find(owner);
            if(!item) return false;
            var copy=new Renderer[list.Length];
            Array.Copy(list,copy,list.Length);
            copy[hole]=item;
            repairs.Add(new Link {owner=owner,original=list,patched=copy,index=hole,renderer=item});
            owner.rendNormal=copy;
            return true;
        }
        internal void Tick(ChaControl c)
        {
            if(!c || c.cusAcsCmp==null || c.objAccessory==null) { Reset();return; }
            if(leftTip!=null || tails.Count>0)
            {
                int slot=c.fileStatus==null?-1:(c.fileStatus.shoesType==0?7:8);
                bool missing=leftTip!=null && (!leftTip.Shown || !rightTip.Shown);
                foreach(var t in tails) if(!t.Shown) missing=true;
                if(missing || !inspectedShoe || !inspectedShoe.activeInHierarchy || slot<0 ||
                   c.objClothes==null || c.objClothes.Length<=slot || c.objClothes[slot]!=inspectedShoe ||
                   c.fileStatus.clothesState==null || c.fileStatus.clothesState.Length<=slot ||
                   c.fileStatus.clothesState[slot]!=0 || !FitPlugin.Heels.Value || !FitPlugin.Stand.Value)
                    ClearTips();
            }
            int count=Math.Min(c.cusAcsCmp.Length,c.objAccessory.Length);
            for(int i=repairs.Count-1;i>=0;i--)
            {
                var link=repairs[i];
                int slot=Array.IndexOf(c.cusAcsCmp,link.owner);
                if(link.Held && link.renderer && At(c,slot)==link.owner &&
                   !Uses(link.owner.rendAlpha,link.renderer) && !Uses(link.owner.rendHair,link.renderer) &&
                   link.renderer.transform.IsChildOf(link.owner.transform)) continue;
                link.Undo();
                repairs.RemoveAt(i);
            }
            int unknown=0,first=0;
            for(int i=0;i<count;i++)
            {
                if(Check(At(c,i))) continue;
                if(++unknown==1) first=i+1;
            }
            Status=repairs.Count==0?"未发现可补回的饰品引用":"临时补回 "+repairs.Count+" 个饰品渲染引用";
            if(leftTip!=null) Status+=leftTip.Platform?"，已临时补平前掌底面":"，已临时收短穿地的成对鞋饰";
            if(tails.Count>0) Status+="，已临时收起穿地的鞋面飘带";
            if(unknown>0) Status+="，"+unknown+" 个槽位待核对（槽 "+first+"）";
        }
        internal void Reset()
        {
            ClearTips();
            foreach(var link in repairs) link.Undo();
            repairs.Clear();
            Status="等待检查饰品";
        }
    }
}
