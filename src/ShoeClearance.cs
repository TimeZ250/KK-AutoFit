using System;
using System.Collections.Generic;
using UnityEngine;
using V=KKAutoFit.FitSolver.V;
using Sample=KKAutoFit.Outfit.Sample;

namespace KKAutoFit
{
    // Temporary posed-mesh correction, after the ankle and sole have settled.
    // Only connected toe boxes are eligible. Never move the foot or the source
    // geometry of a card, even if the same shoe is used by another character.
    internal sealed class ShoeClearance
    {
        readonly List<Action> undo=new List<Action>();
        internal string Status="";
        internal int Checked,Moved,Meshes;
        internal float MaxMillimeters;
        const float Depth=.011f,Limit=.006f,Gap=.0025f;

        internal void Clear()
        {
            for(int i=undo.Count-1;i>=0;i--)
                try { undo[i](); } catch(Exception e) { FitPlugin.Warn(e); }
            undo.Clear();
            Status="";Checked=Moved=Meshes=0;MaxMillimeters=0;
        }
        static float Weight(BoneWeight w,int b)
        {
            if(b<0) return 0;
            if(w.boneIndex0==b)return w.weight0;
            if(w.boneIndex1==b)return w.weight1;
            if(w.boneIndex2==b)return w.weight2;
            return w.boneIndex3==b?w.weight3:0;
        }
        static float Square(V v) { return v.x*v.x+v.y*v.y+v.z*v.z; }
        static int Root(int[] parent,int i)
        {
            while(parent[i]!=i) { parent[i]=parent[parent[i]];i=parent[i]; }
            return i;
        }
        static void Link(int[] parent,int a,int b)
        {
            if(parent[a]<0 || parent[b]<0)return;
            int x=Root(parent,a),y=Root(parent,b);
            if(x!=y)parent[x]=y;
        }
        // Work in the ankle's bind space so the eligibility of a shoe does
        // not depend on pitch. Do not let a separate bow, heel post or strap
        // borrow the width or reach of the main upper.
        static int Mask(Sample shoe,Vector3[] verts,Vector3[] normals,Matrix4x4 frame,
                        int foot,int toes,float ankleAngle,bool poseIndependent,V[] eligible)
        {
            int n=verts.Length;
            int[] parent=new int[n];
            byte[] coverage=new byte[n];
            Vector3 soleUp=poseIndependent?Quaternion.Euler(-ankleAngle,0f,0f)*Vector3.up:Vector3.up;
            float minSoleProj=float.MaxValue;
            if(poseIndependent)
            {
                for(int i=0;i<n;i++)
                {
                    BoneWeight w=shoe.weights[i];
                    if(Weight(w,foot)+Weight(w,toes)<.55f) continue;
                    Vector3 p=frame.MultiplyPoint3x4(verts[i]);
                    if(!(Math.Abs(p.x)<.065f && p.z>-.055f && p.z<.21f && p.y>-.15f && p.y<.055f)) continue;
                    float proj=Vector3.Dot(p,soleUp);
                    if(proj<minSoleProj) minSoleProj=proj;
                }
            }
            for(int i=0;i<n;i++)
            {
                parent[i]=-1;
                BoneWeight w=shoe.weights[i];
                if(Weight(w,foot)+Weight(w,toes)<.55f)continue;
                Vector3 p=frame.MultiplyPoint3x4(verts[i]);
                if(!(Math.Abs(p.x)<.065f && p.z>-.055f && p.z<.21f && p.y>-.10f && p.y<.055f))continue;
                parent[i]=i;
                Vector3 normal=frame.MultiplyVector(normals[i]).normalized;
                if(p.z<.085f)coverage[i]|=1;
                if(p.z>.13f)coverage[i]|=2;
                if(p.z>.085f && p.z<.16f)
                {
                    if(p.x<-.012f)coverage[i]|=4;
                    if(p.x>.012f)coverage[i]|=8;
                    if(p.z>.105f && Math.Abs(p.x)<.016f && p.y>-.06f && normal.y>.5f)coverage[i]|=16;
                }
                bool aboveSole=poseIndependent
                    ?(minSoleProj<1f && Vector3.Dot(p,soleUp)>minSoleProj+.005f)
                    :(shoe.v[i].y>.005f);
                if(p.z>-.043f && p.z<.203f && Math.Abs(p.x)<.054f && p.y>-.08f && p.y<.045f &&
                   aboveSole && normal.y>-.36f && normal.x*p.x>-.005f)
                    coverage[i]|=32;
            }
            int[] t=shoe.triangles;
            for(int j=0;j+2<t.Length;j+=3)
            {
                Link(parent,t[j],t[j+1]);Link(parent,t[j+1],t[j+2]);Link(parent,t[j+2],t[j]);
            }
            for(int i=0;i<n;i++)
                if(parent[i]>=0)coverage[Root(parent,i)]|=(byte)(coverage[i]&31);
            int count=0;
            for(int i=0;i<n;i++)
                if((coverage[i]&32)!=0 && (coverage[Root(parent,i)]&31)==31)
                { eligible[i]=shoe.n[i];count++; }
            return count;
        }
        // A cropped body or stocking snapshot keeps the BVH small. Accept
        // GPU-only skin via BakeMesh, which does not require readable weights.
        static FitSolver.Surface Surface(Sample s,Matrix4x4 toFoot,float footCenterY,bool poseIndependent)
        {
            if(s==null || s.n.Length!=s.v.Length)return null;
            var p=new List<V>();var n=new List<V>();var t=new List<int>();
            int[] remap=new int[s.v.Length];
            for(int i=0;i<s.v.Length;i++)
            {
                V v=s.v[i];
                if(poseIndependent) { if(Math.Abs(v.y-footCenterY)>.26f) continue; }
                else { if(v.y<-.03f || v.y>.24f) continue; }
                Vector3 a=toFoot.MultiplyPoint3x4(new Vector3(v.x,v.y,v.z));
                if(Math.Abs(a.x)>.061f || a.z<-.066f || a.z>.213f || a.y<-.095f || a.y>.112f)continue;
                p.Add(v);n.Add(s.n[i]);remap[i]=p.Count;
            }
            if(p.Count<12)return null;
            for(int i=0;i+2<s.triangles.Length;i+=3)
            {
                int a=remap[s.triangles[i]],b=remap[s.triangles[i+1]],c=remap[s.triangles[i+2]];
                if(a>0 && b>0 && c>0){ t.Add(a-1);t.Add(b-1);t.Add(c-1); }
            }
            return t.Count>=24?new FitSolver.Surface(p.ToArray(),n.ToArray(),t.ToArray(),Depth):null;
        }
        static void Sources(ChaControl c,SkinnedMeshRenderer r,Matrix4x4 fromWorld,
                            List<FitSolver.Surface>[] layers,ref int budget,bool poseIndependent)
        {
            if(!r || !r.enabled || !r.gameObject.activeInHierarchy || !r.sharedMesh ||
               r.sharedMesh.vertexCount>budget)return;
            Transform[] feet=new Transform[2];
            foreach(Transform b in r.bones)
                if(b)
                {
                    if(b.name=="cf_j_foot_L")feet[0]=b;
                    if(b.name=="cf_j_foot_R")feet[1]=b;
                }
            if(!feet[0] && !feet[1])return;
            budget-=r.sharedMesh.vertexCount;
            Sample source=Sample.Read(r,fromWorld,false);
            for(int side=0;side<2;side++)
            {
                if(!feet[side])continue;
                float footCenterY=c.transform.InverseTransformPoint(feet[side].position).y;
                var surface=Surface(source,feet[side].worldToLocalMatrix*c.transform.localToWorldMatrix,footCenterY,poseIndependent);
                if(surface!=null)layers[side].Add(surface);
            }
        }
        void FitPiece(ChaControl c,Sample s,List<FitSolver.Surface>[] layers,float ankleAngle,bool poseIndependent)
        {
            int n=s.v.Length;
            if(s.n.Length!=n)return;
            Transform[] bones=s.renderer.bones;
            Matrix4x4[] bind=s.original.bindposes;
            Vector3[] verts=s.original.vertices,normals=s.original.normals;
            if(normals.Length!=n || verts.Length!=n)return;
            s.offset=new V[n];
            Vector3 soleUpLocal=poseIndependent?Quaternion.Euler(-ankleAngle,0f,0f)*Vector3.up:Vector3.up;
            for(int side=0;side<2;side++)
            {
                if(layers[side].Count==0)continue;
                string suffix=side==0?"_L":"_R";
                int foot=-1,toes=-1;
                for(int j=0;j<bones.Length;j++)
                {
                    if(!bones[j])continue;
                    if(bones[j].name=="cf_j_foot"+suffix)foot=j;
                    if(bones[j].name=="cf_j_toes"+suffix)toes=j;
                }
                if(foot<0)continue;
                V[] allowed=new V[n];
                int count=Mask(s,verts,normals,bind[foot],foot,toes,ankleAngle,poseIndependent,allowed);
                if(count<12)continue;
                Checked+=count;
                Vector3 up=Vector3.up;
                if(poseIndependent && bones[foot])
                {
                    up=c.transform.InverseTransformDirection(bones[foot].TransformDirection(soleUpLocal));
                    up=up.sqrMagnitude>1e-6f?up.normalized:Vector3.up;
                }
                V[] deltas=new V[n];
                foreach(var layer in layers[side])
                {
                    if(layer.Solve(s.v,allowed,s.triangles,Gap,Limit,deltas)==0)continue;
                    for(int i=0;i<n;i++)
                    {
                        V d=deltas[i];
                        float length=(float)Math.Sqrt(Square(d));
                        float upDot=d.x*up.x+d.y*up.y+d.z*up.z;
                        if(!(length>.00008f) || upDot<-.45f*length)continue;
                        float push=Math.Min(Limit,length);
                        if(push*push>Square(s.offset[i]))s.offset[i]=d*(push/length);
                    }
                }
            }
            float max=0;
            foreach(V d in s.offset)
                if(Square(d)>0) { s.hits++;max=Math.Max(max,Square(d)); }
            if(s.hits<2 || s.hits>2500)return;
            int moved=s.Commit(undo);
            if(moved>0)
            {
                Meshes++;Moved+=moved;
                MaxMillimeters=Math.Max(MaxMillimeters,(float)Math.Sqrt(max)*1000f);
            }
        }
        static bool ToesCalm(SkinnedMeshRenderer body)
        {
            foreach(Transform b in body.bones)
            {
                if(!b) continue;
                if(b.name=="cf_j_toes_L" || b.name=="cf_j_toes_R")
                {
                    if(Mathf.Abs(Mathf.DeltaAngle(0f,b.localEulerAngles.x))>65f) return false;
                }
            }
            return true;
        }
        internal bool Fit(ChaControl c,GameObject shoe,float ankleAngle=0f,bool poseIndependent=false)
        {
            Clear();
            if(!c || !shoe || !shoe.activeInHierarchy)return true;
            var body=c.rendBody as SkinnedMeshRenderer;
            if(!body || !body.sharedMesh)return true;
            if(poseIndependent && !ToesCalm(body)) return false;
            try
            {
                Matrix4x4 fromWorld=c.transform.worldToLocalMatrix;
                var layers=new[]{new List<FitSolver.Surface>(),new List<FitSolver.Surface>()};
                int budget=140000;
                Sources(c,body,fromWorld,layers,ref budget,poseIndependent);
                var roots=c.objClothes;
                for(int slot=(int)ChaFileDefine.ClothesKind.panst;slot<=(int)ChaFileDefine.ClothesKind.socks;slot++)
                {
                    if(roots==null || roots.Length<=slot || !roots[slot] || !roots[slot].activeInHierarchy)continue;
                    foreach(var r in roots[slot].GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    {
                        if(layers[0].Count+layers[1].Count>=8)break;
                        if(r!=c.rendBody)Sources(c,r,fromWorld,layers,ref budget,poseIndependent);
                    }
                }
                if(layers[0].Count+layers[1].Count==0){ Status="鞋面 · 足部网格不足";return true; }
                budget=35000;
                foreach(var r in shoe.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if(!r || !r.enabled || !r.sharedMesh || r.sharedMesh.vertexCount>budget ||
                       r==body || r.sharedMesh==body.sharedMesh)continue;
                    Sample s=Sample.Read(r,fromWorld,true);
                    if(s==null)continue;
                    budget-=s.v.Length;
                    FitPiece(c,s,layers,ankleAngle,poseIndependent);
                }
                Status=Checked==0?"鞋面 · 未识别到封闭鞋头":
                    string.Format("鞋面 · 检查 {0}，外扩 {1} 点，最大 {2:0.0} mm",Checked,Moved,MaxMillimeters);
                return true;
            }
            catch(Exception ex) { Clear();Status="鞋面 · 本次调整已撤回";FitPlugin.Warn(ex);return true; }
        }
    }
}
