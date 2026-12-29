using System;
using System.Collections.Generic;
using UnityEngine;
using V=KKAutoFit.FitSolver.V;
using UObj=UnityEngine.Object;

namespace KKAutoFit
{
    // Shared posed-mesh snapshots for shoe clearance and foot accessories.
    internal static class Outfit
    {
        sealed class Edit
        {
            internal SkinnedMeshRenderer renderer;
            internal Mesh original,copy;
            internal void Restore()
            {
                if(renderer && copy && renderer.sharedMesh==copy && original) Assign(renderer,original);
                if(copy) UObj.Destroy(copy);
            }
        }
        internal static void Assign(SkinnedMeshRenderer r,Mesh m)
        {
            int count=Math.Min(r.sharedMesh.blendShapeCount,m.blendShapeCount);
            if(count==0) { r.sharedMesh=m;return; }
            float[] saved=new float[count];
            for(int i=0;i<count;i++) saved[i]=r.GetBlendShapeWeight(i);
            r.sharedMesh=m;
            for(int i=0;i<count;i++) r.SetBlendShapeWeight(i,saved[i]);
        }

        internal sealed class Sample
        {
            internal SkinnedMeshRenderer renderer;
            internal Mesh original;
            internal V[] v,n,offset;
            internal int[] triangles;
            internal Matrix4x4[] skin;
            internal BoneWeight[] weights;
            internal int hits;
            internal static Sample Read(SkinnedMeshRenderer r, Matrix4x4 fromWorld, bool editable)
            {
                Mesh m=r.sharedMesh;
                if(!m || m.vertexCount<3 || m.vertexCount>100000 || (editable && !m.isReadable)) return null;
                var s=new Sample { renderer=r,original=m };
                if(editable)
                {
                    var bones=r.bones;
                    var bind=m.bindposes;
                    s.weights=m.boneWeights;
                    if(bones.Length==0 || bind.Length!=bones.Length || s.weights.Length!=m.vertexCount) return null;
                    s.skin=new Matrix4x4[bones.Length];
                    for(int j=0;j<bind.Length;j++)
                        if(bones[j]) s.skin[j]=fromWorld*bones[j].localToWorldMatrix*bind[j];
                }
                Mesh posed=new Mesh();
                try
                {
                    r.BakeMesh(posed);
                    if(posed.vertexCount!=m.vertexCount) return null;
                    Vector3[] p=posed.vertices,normals=posed.normals;
                    s.triangles=posed.triangles;
                    if(s.triangles.Length<3 || s.triangles.Length>600000) return null;
                    s.v=new V[p.Length];s.n=new V[normals.Length];
                    Matrix4x4 transform=fromWorld*Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
                    Matrix4x4 nm=transform.inverse.transpose;
                    for(int j=0;j<p.Length;j++) { Vector3 a=transform.MultiplyPoint3x4(p[j]); s.v[j]=new V(a.x,a.y,a.z); }
                    for(int j=0;j<normals.Length;j++) { Vector3 a=nm.MultiplyVector(normals[j]); s.n[j]=new V(a.x,a.y,a.z); }
                    return s;
                }
                finally { UObj.Destroy(posed); }
            }

            void Blend(ref Matrix4x4 m,int index,float w)
            {
                if(w<=0 || (uint)index>=(uint)skin.Length) return;
                Matrix4x4 t=skin[index];
                m.m00+=t.m00*w;m.m01+=t.m01*w;m.m02+=t.m02*w;
                m.m10+=t.m10*w;m.m11+=t.m11*w;m.m12+=t.m12*w;
                m.m20+=t.m20*w;m.m21+=t.m21*w;m.m22+=t.m22*w;
            }
            // Invert the weighted 3x3 part of the skinning transform. A delta
            // is a vector, so translations do not participate in this inverse.
            internal int Commit(List<Action> undo)
            {
                if(hits<=0 || !renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                   !original || renderer.sharedMesh!=original || original.vertexCount!=offset.Length) return 0;
                Vector3[] vertices=original.vertices;
                int changed=0;
                for(int j=0;j<vertices.Length;j++)
                {
                    V move=offset[j];
                    if(move.x==0 && move.y==0 && move.z==0) continue;
                    BoneWeight w=weights[j];
                    Matrix4x4 m=Matrix4x4.identity;
                    m.m00=m.m11=m.m22=0;
                    Blend(ref m,w.boneIndex0,w.weight0);Blend(ref m,w.boneIndex1,w.weight1);
                    Blend(ref m,w.boneIndex2,w.weight2);Blend(ref m,w.boneIndex3,w.weight3);
                    if(Math.Abs(m.determinant)<1e-7f) continue;
                    Vector3 delta=m.inverse.MultiplyVector(new Vector3(move.x,move.y,move.z));
                    if(!(delta.sqrMagnitude>1e-14f && delta.sqrMagnitude<.01f)) continue;
                    vertices[j]+=delta; changed++;
                }
                if(changed==0) return 0;
                Mesh copy=UObj.Instantiate(original);
                copy.name=original.name;
                copy.hideFlags=HideFlags.DontSave;
                try
                {
                    copy.vertices=vertices;
                    copy.RecalculateBounds();
                    Assign(renderer,copy);
                }
                catch { UObj.Destroy(copy);throw; }
                var e=new Edit {renderer=renderer, original=original,copy=copy};
                undo.Add(e.Restore);
                return changed;
            }
        }
    }
}
