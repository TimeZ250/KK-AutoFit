using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKAutoFit
{
    // A rigid trailing fin on two short struts is not a heel. Match the full
    // topology on both feet, including a usable load surface in front of it.
    // Only the fin and its struts move, in ankle bind space on an owned copy.
    internal sealed class RearPlate
    {
        SkinnedMeshRenderer owner;
        Mesh source,copy;
        internal string Fingerprint { get; private set; }
        // Bind cached pitch to the repaired geometry. An older pose for the
        // unmodified fin, or a different mesh with the same name, cannot match.
        static string Stamp(Vector3[] points,BoneWeight[] weights)
        {
            unchecked
            {
                uint hash=2166136261;
                for(int i=0;i<points.Length;i++)
                {
                    var p=points[i];
                    hash=(hash^(uint)Mathf.RoundToInt(p.x*100000f))*16777619;
                    hash=(hash^(uint)Mathf.RoundToInt(p.y*100000f))*16777619;
                    hash=(hash^(uint)Mathf.RoundToInt(p.z*100000f))*16777619;
                    hash=(hash^(uint)weights[i].boneIndex0)*16777619;
                    hash=(hash^(uint)Mathf.RoundToInt(weights[i].weight0*10000f))*16777619;
                }
                return hash.ToString("X8");
            }
        }
        internal bool Ready { get { return owner && source && copy; } }
        internal static bool Mounted(SkinnedMeshRenderer r)
        {
            if(r==null)return false;
            var ctl=r.GetComponentInParent<FitController>();
            if(!ctl)return false;
            var plate=ctl.Shoes.Plate;
            return plate.Ready && plate.owner==r && r.sharedMesh!=plate.source;
        }
        internal void Show(bool on)
        {
            if(!Ready)return;
            if(on && owner.sharedMesh==source)owner.sharedMesh=copy;
            else if(!on && owner.sharedMesh==copy)owner.sharedMesh=source;
        }
        internal void Clear()
        {
            Show(false);
            if(copy)UnityEngine.Object.Destroy(copy);
            owner=null;source=copy=null;Fingerprint=null;
        }

        static int Head(int[] p,int a)
        {
            while(p[a]!=a) {p[a]=p[p[a]];a=p[a];}
            return a;
        }
        static void Link(int[] p,int a,int b)
        {
            int x=Head(p,a),y=Head(p,b);
            if(x!=y)p[Math.Max(x,y)]=Math.Min(x,y);
        }
        static int[] Components(Vector3[] v,int[] triangles)
        {
            int[] p=new int[v.Length];
            var seam=new Dictionary<Vector3,int>();
            for(int j=0;j<p.Length;j++)
            {
                p[j]=j;
                var key=new Vector3(Mathf.Round(v[j].x*100000),Mathf.Round(v[j].y*100000),Mathf.Round(v[j].z*100000));
                int k;
                if(seam.TryGetValue(key,out k))Link(p,j,k);else seam.Add(key,j);
            }
            for(int k=0;k+2<triangles.Length;k+=3)
            {
                Link(p,triangles[k],triangles[k+1]);
                Link(p,triangles[k],triangles[k+2]);
            }
            for(int j=0;j<p.Length;j++)p[j]=Head(p,j);
            return p;
        }
        internal struct Part
        {
            internal int n;
            internal Vector3 low,high;
            internal float minWeight;
            internal void Add(Vector3 p,float weight)
            {
                if(n++==0){low=high=p;minWeight=weight;}
                else {low=Vector3.Min(low,p);high=Vector3.Max(high,p);minWeight=Mathf.Min(minWeight,weight);}
            }
            internal bool Fin
            {
                get
                {
                    var size=high-low;
                    return n>=12 && minWeight>.98f && size.x>.0008f && size.x<.009f &&
                        low.x>-.013f && high.x<.013f && low.z<-.14f && low.z>-.24f &&
                        high.z<-.060f && high.z>-.105f && size.z>.065f && size.y>.065f &&
                        high.y>.005f && low.y>-.130f && low.y<-.055f;
                }
            }
            internal bool Bracket
            {
                get
                {
                    var size=high-low;
                    return n>=6 && minWeight>.88f && low.x>-.018f && high.x<.018f &&
                        size.z>.004f && size.z<.034f && size.y<.034f && size.x<.030f &&
                        high.z<-.045f && low.z>-.135f && low.y>-.065f && high.y<.015f;
                }
            }
        }
        sealed class Layout
        {
            internal int fin=-1,a=-1,b=-1;
            internal float drop,angle,shift;
            internal Matrix4x4 change;
            internal bool Moving(int i){return i==fin || i==a || i==b;}
            // The bracket envelopes must overlap both the fin and the main
            // shell. Reject side ornaments and unsupported single spikes.
            static bool Touch(Part x,Part y)
            {
                return x.low.y<=y.high.y+.003f && x.high.y>=y.low.y-.003f &&
                    x.low.z<=y.high.z+.003f && x.high.z>=y.low.z-.003f &&
                    x.low.x<=y.high.x+.002f && x.high.x>=y.low.x-.002f;
            }
            internal bool Plan(int[] index,Vector3[] v,BoneWeight[] w,int foot,Matrix4x4 bind)
            {
                var pieces=new Dictionary<int,Part>();
                int body=-1;
                for(int j=0;j<v.Length;j++)
                {
                    Part part;
                    pieces.TryGetValue(index[j],out part);
                    part.Add(bind.MultiplyPoint3x4(v[j]),ShoeMesh.Weight(w[j],foot));
                    pieces[index[j]]=part;
                }
                foreach(var item in pieces)
                {
                    var z=item.Value;
                    if(z.Fin){if(fin>=0)return false;fin=item.Key;}
                    if(z.n>80 && z.low.y<-.02f && z.low.z<-.035f && z.high.z>.09f && z.low.x<-.012f && z.high.x>.012f &&
                       z.low.x>-.09f && z.high.x<.09f)
                    { if(body>=0)return false;body=item.Key; }
                }
                if(fin<0 || body<0)return false;
                Part blade=pieces[fin],shell=pieces[body];
                foreach(var item in pieces)
                {
                    if(!item.Value.Bracket || !Touch(item.Value,blade) || !Touch(item.Value,shell))continue;
                    if(a<0)a=item.Key;else if(b<0)b=item.Key;else return false;
                }
                if(b<0)return false;
                Part upper=pieces[a],lower=pieces[b];
                if(upper.high.y<lower.high.y){Part swap=lower;lower=upper;upper=swap;}
                if(upper.high.y-lower.high.y<.006f || upper.high.z>=lower.high.z)return false;
                float heel=1,ball=1,tip=1,heelZ=0,ballZ=0,tipZ=0;
                int hn=0,bn=0;
                for(int j=0;j<v.Length;j++)
                {
                    if(index[j]!=fin && index[j]!=body)continue;
                    var p=bind.MultiplyPoint3x4(v[j]);
                    if(index[j]==fin)
                    {
                        if(p.y<tip || (p.y==tip && p.z<tipZ)){tip=p.y;tipZ=p.z;}
                        continue;
                    }
                    if(Mathf.Abs(p.x)>.06f || p.y>-.02f)continue;
                    if(p.z>=-.060f && p.z<=.015f)
                    {
                        hn++;if(p.y<heel || (p.y==heel && p.z<heelZ)){heel=p.y;heelZ=p.z;}
                    }
                    if(p.z>=.065f && p.z<=.18f)
                    {
                        bn++;if(p.y<ball || (p.y==ball && p.z>ballZ)){ball=p.y;ballZ=p.z;}
                    }
                }
                drop=heel-tip;
                if(hn<6 || bn<6 || Mathf.Abs(heel-ball)>.017f || drop<.013f || drop>.049f ||
                   ballZ-heelZ<.105f || tipZ>heelZ-.035f)return false;
                var pivot=new Vector3(0,(upper.high.y+lower.low.y)*.5f,lower.high.z);
                angle=Mathf.Atan2(drop,ballZ-tipZ)*Mathf.Rad2Deg;
                if(angle>14)return false;
                Quaternion turn=Quaternion.Euler(angle,0,0);
                // Match the outer face of the shell and keep both brackets seated.
                float back=shell.low.z-upper.high.z+.006f;
                if(back<-.042f || back>-.006f)return false;
                float slope=(ball-heel)/(ballZ-heelZ);
                float y0=1;
                for(int j=0;j<v.Length;j++)if(index[j]==fin)
                {
                    Vector3 q=pivot+turn*(bind.MultiplyPoint3x4(v[j])-pivot);
                    y0=Mathf.Min(y0,q.y-heel-slope*(q.z+back-heelZ));
                }
                shift=.009f-y0;
                if(shift<.008f || shift>.048f)return false;
                change=bind.inverse*Matrix4x4.TRS(pivot+new Vector3(0,shift,back)-turn*pivot,turn,Vector3.one)*bind;
                return true;
            }
        }
        internal bool Prepare(SkinnedMeshRenderer[] rs)
        {
            if(Ready){Show(true);return true;}
            if(rs==null || rs.Length!=1 || !rs[0] || !rs[0].enabled)return false;
            var r=rs[0];var m=r.sharedMesh;
            if(!m || !m.isReadable || m.vertexCount<200 || m.vertexCount>30000 || m.blendShapeCount!=0)return false;
            var bones=r.bones;
            int lf=Array.FindIndex(bones,b=>b && b.name=="cf_j_foot_L");
            int rf=Array.FindIndex(bones,b=>b && b.name=="cf_j_foot_R");
            if(lf<0 || rf<0)return false;
            var bind=m.bindposes;
            if(lf>=bind.Length || rf>=bind.Length)return false;
            var v=m.vertices;var w=m.boneWeights;
            if(v.Length!=w.Length)return false;
            int l=0,h=0;
            // Cheap bilateral gate before allocating topology data.
            for(int j=0;j<v.Length;j++)
            {
                bool left=ShoeMesh.Weight(w[j],lf)>.98f;
                if(!left && ShoeMesh.Weight(w[j],rf)<=.98f)continue;
                var p=bind[left?lf:rf].MultiplyPoint3x4(v[j]);
                if(p.z<-.14f && Mathf.Abs(p.x)<.013f && p.y<.06f) {if(left)l++;else h++;}
            }
            if(l<4 || h<4)return false;
            var ids=Components(v,m.triangles);
            var L=new Layout();var R=new Layout();
            if(!L.Plan(ids,v,w,lf,bind[lf]) || !R.Plan(ids,v,w,rf,bind[rf]) ||
                Mathf.Abs(L.drop-R.drop)>.003f || Mathf.Abs(L.shift-R.shift)>.004f ||
                Mathf.Abs(L.angle-R.angle)>2f || L.Moving(R.fin) || L.Moving(R.a) || L.Moving(R.b))return false;
            var normal=m.normals;var tangent=m.tangents;
            for(int j=0;j<v.Length;j++)
            {
                Layout plan=L.Moving(ids[j])?L:R.Moving(ids[j])?R:null;
                if(plan==null)continue;
                v[j]=plan.change.MultiplyPoint3x4(v[j]);
                if(normal.Length==v.Length)normal[j]=plan.change.MultiplyVector(normal[j]).normalized;
                if(tangent.Length==v.Length)
                {
                    var d=plan.change.MultiplyVector(tangent[j]).normalized;
                    tangent[j]=new Vector4(d.x,d.y,d.z,tangent[j].w);
                }
            }
            Fingerprint=Stamp(v,w);
            source=m;owner=r;copy=UnityEngine.Object.Instantiate(m);copy.name=m.name;
            copy.hideFlags=HideFlags.DontSave;
            copy.vertices=v;if(normal.Length==v.Length)copy.normals=normal;
            if(tangent.Length==v.Length)copy.tangents=tangent;
            copy.RecalculateBounds();Show(true);
            FitPlugin.Log("双侧后置薄板 · 连杆整体避地 "+(L.shift*1000f).ToString("0.0")+" mm");
            return true;
        }
    }
}
