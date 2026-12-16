using System;
using UnityEngine;

namespace KKAutoFit
{
    // Garments sometimes include an entire pair of shoes. Require a deep
    // heel AND a broad forefoot on each side of the same skinned mesh.
    internal static class EmbeddedSole
    {
        internal static SkinnedMeshRenderer[] Parts(GameObject lower)
        {
            return lower && lower.activeInHierarchy?lower.GetComponentsInChildren<SkinnedMeshRenderer>(false):null;
        }
        internal static int Key(SkinnedMeshRenderer[] parts,int hash)
        {
            if(parts!=null)foreach(var r in parts)
                if(r && r.enabled && r.sharedMesh)
                    hash=unchecked((hash*31+r.GetInstanceID())*31+r.sharedMesh.GetInstanceID());
            return hash;
        }
        struct Patch
        {
            int rear,front;
            float left,right,low,ball;
            internal void Add(Vector3 p)
            {
                if(Mathf.Abs(p.x)>.055f || p.y<-.145f)return;
                if(p.y<-.045f && p.z>=-.055f && p.z<=.065f)
                { rear++;low=Math.Min(low,p.y); }
                if(p.y<-.022f && p.z>=.090f && p.z<.190f)
                {
                    front++;ball=Math.Min(ball,p.y);
                    left=Math.Min(left,p.x);right=Math.Max(right,p.x);
                }
            }
            internal bool Matches(Patch b)
            {
                return rear>=4 && front>=8 && left<-.008f && right>.008f &&
                       Math.Abs(low-b.low)<.004f && Math.Abs(ball-b.ball)<.004f;
            }
        }
        static float Weight(BoneWeight w,int a,int b)
        {
            return (w.boneIndex0==a || w.boneIndex0==b?w.weight0:0f)+
                   (w.boneIndex1==a || w.boneIndex1==b?w.weight1:0f)+
                   (w.boneIndex2==a || w.boneIndex2==b?w.weight2:0f)+
                   (w.boneIndex3==a || w.boneIndex3==b?w.weight3:0f);
        }
        static bool Candidate(SkinnedMeshRenderer r)
        {
            if(!r || !r.enabled || !r.sharedMaterial || !r.sharedMesh || !r.sharedMesh.isReadable)return false;
            Mesh m=r.sharedMesh;
            if(m.vertexCount<64 || m.vertexCount>40000)return false;
            var bones=r.bones;
            var bind=m.bindposes;
            int lf=-1,rf=-1,lt=-1,rt=-1;
            for(int i=0;i<Math.Min(bones.Length,bind.Length);i++)
            {
                if(!bones[i])continue;
                switch(bones[i].name)
                {
                    case "cf_j_foot_L":lf=i;break;
                    case "cf_j_foot_R":rf=i;break;
                    case "cf_j_toes_L":lt=i;break;
                    case "cf_j_toes_R":rt=i;break;
                }
            }
            if(lf<0 || rf<0 || lt<0 || rt<0)return false;
            var w=m.boneWeights;var v=m.vertices;
            if(w.Length!=v.Length)return false;
            var l=new Patch();var b=new Patch();
            for(int i=0;i<w.Length;i++)
            {
                if(Weight(w[i],lf,lt)>.70f)l.Add(bind[lf].MultiplyPoint3x4(v[i]));
                else if(Weight(w[i],rf,rt)>.70f)b.Add(bind[rf].MultiplyPoint3x4(v[i]));
            }
            return l.Matches(b) && b.Matches(l);
        }
        internal static SkinnedMeshRenderer Find(SkinnedMeshRenderer[] parts)
        {
            SkinnedMeshRenderer sole=null;
            if(parts!=null)foreach(var r in parts)
                if(Candidate(r))
                {
                    if(sole || r.GetComponentsInChildren<SkinnedMeshRenderer>(false).Length!=1)return null;
                    sole=r;
                }
            return sole;
        }
        internal static bool Measure(SkinnedMeshRenderer r,Transform root,out float rear,out float front)
        {
            float excess,low;
            return Contact.Measure(r.gameObject,root,out rear,out front,out excess,out low) &&
                   low>=Math.Min(rear,front)-.004f;
        }
    }
}
