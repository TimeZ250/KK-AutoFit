using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKAutoFit
{
    // Some Maker outfits have separate rigid platforms and heel caps. Treat
    // them as ground contacts only when the visible geometry is mirrored and
    // both ends agree. The original shoe measurements are always the fallback.
    internal static class AccessorySole
    {
        // Measurements, including later recalibrations, always see the
        // original geometry even while a temporary preview is displayed.
        static readonly Dictionary<Mesh,Mesh> originals=new Dictionary<Mesh,Mesh>();
        static Mesh Source(MeshFilter filter)
        {
            if(!filter) return null;
            Mesh mesh=filter.sharedMesh,original;
            return mesh && originals.TryGetValue(mesh,out original)?original:mesh;
        }

        // Card edits often turn the same accessory into two different parts
        // by cutting away different areas of its main texture. Sample only CPU
        // readable UVs. Never render a mask, request pixels back from the GPU,
        // or instantiate the renderer's materials.
        static bool Visibility(Renderer r,Mesh mesh,out bool[] visiblePoints)
        {
            visiblePoints=null;
            Material mat=r.sharedMaterial;
            if(!mat || !mesh || !mesh.isReadable || mesh.subMeshCount!=1 || !mat.HasProperty("_MainTex"))return false;
            var tex=mat.mainTexture as Texture2D;
            if(!tex || mesh.vertexCount>12000)return false;
            try
            {
                Vector2 scale=mat.mainTextureScale,offset=mat.mainTextureOffset;
                var uv=mesh.uv;
                if(uv.Length!=mesh.vertexCount)return false;
                bool[] mask=null;
                for(int i=0;i<uv.Length;i++)
                {
                    float u=uv[i].x*scale.x+offset.x,v=uv[i].y*scale.y+offset.y;
                    bool keep=tex.GetPixelBilinear(u,v).a>.16f;
                    if(!keep && mask==null)
                    {
                        mask=new bool[uv.Length];
                        for(int j=0;j<i;j++)mask[j]=true;
                    }
                    if(mask!=null)mask[i]=keep;
                }
                visiblePoints=mask;
                return true;
            }
            catch(UnityException) { return false; }
        }

        // Some multipart platforms also carry a mirrored pair of narrow
        // ornaments several times taller than the actual load-bearing blocks.
        // Only shorten an isolated overhang after both supports are verified.
        internal sealed class Tip
        {
            MeshFilter filter;
            Mesh original,display;
            Vector3[] points;
            Vector3 low,high;
            Matrix4x4 toRoot;
            string rearBlock;
            internal bool ToePlate { get; private set; }
            internal bool Platform { get { return rearBlock!=null || ToePlate; } }
            internal bool Shown
            {
                get { return display && filter && filter.gameObject.activeInHierarchy && filter.sharedMesh==display; }
            }

            internal static Tip Find(ChaControl c,string side)
            {
                Transform ankle=Ankle(c.objBodyBone.transform,side);
                if(!ankle) return null;
                Transform foot=ankle.Find("cf_j_foot_"+side);
                Transform toe=foot?foot.Find("cf_j_toes_"+side):null;
                if(!toe) return null;
                Tip found=null;
                Vector3 origin=c.transform.InverseTransformPoint(foot.position);
                int budget=60000;
                foreach(var r in toe.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if(!r || !r.enabled || !r.sharedMaterial || !Mounted(r.transform,ankle,side)) continue;
                    var filter=r.GetComponent<MeshFilter>();
                    var mesh=Source(filter);
                    if(!mesh || !mesh.isReadable || mesh.vertexCount<8 || mesh!=filter.sharedMesh) continue;
                    budget-=mesh.vertexCount;
                    if(budget<0) return null;
                    Matrix4x4 map=c.transform.worldToLocalMatrix*r.transform.localToWorldMatrix;
                    Vector3 low=Vector3.one*10,high=Vector3.one*(-10);
                    var points=mesh.vertices;
                    foreach(var p in points)
                    {
                        var v=map.MultiplyPoint3x4(p);
                        low=Vector3.Min(low,v);
                        high=Vector3.Max(high,v);
                    }
                    Vector3 size=high-low,offset=(low+high)*.5f-origin;
                    if(!(low.y<-.15f && low.y>-.52f && high.y>.035f && high.y<.23f &&
                         size.y>.28f && size.y>2.6f*Mathf.Max(size.z,size.x) &&
                         size.x>.006f && size.x<.065f && Mathf.Abs(offset.x)<.045f &&
                         offset.z>0f && offset.z<.20f && Mathf.Abs(map.determinant)>1e-9f)) continue;
                    if(found!=null) return null;
                    found=new Tip{filter=filter,original=mesh,points=points,low=low,high=high,toRoot=map};
                }
                return found;
            }
            // Only a rigid extrusion with two parallel rings may be extended.
            // The lower face must rise towards the front and touch at its back
            // edge. Move all coincident copies of its rim, preserving the top.
            static bool LevelFace(Mesh mesh,Vector3[] points,Matrix4x4 map,Vector3[] posed,bool toeOnly)
            {
                int[] indices=mesh.triangles;
                for(int j=0;j+2<indices.Length;j+=3)
                {
                    Vector3 a=posed[indices[j]],b=posed[indices[j+1]],d=posed[indices[j+2]];
                    if(Mathf.Min(a.y,Mathf.Min(b.y,d.y))>.004f)continue;
                    Vector3 normal=Vector3.Cross(b-a,d-a).normalized;
                    if(normal.y<0)normal=-normal;
                    if(!(normal.y>.83f && normal.z<(toeOnly?-.045f:-.18f) && Mathf.Abs(normal.x)<.10f))continue;
                    Vector3 lo=Vector3.one*10,hi=-lo;
                    float top=0;
                    bool valid=true;
                    foreach(Vector3 p in posed)
                    {
                        float distance=Vector3.Dot(normal,p-a);
                        if(Mathf.Abs(distance)<.0008f)
                        {
                            lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
                        }
                        else if(distance>.018f && distance<.115f && (top==0 || Mathf.Abs(top-distance)<.001f))
                            top=distance;
                        else {valid=false;break;}
                    }
                    if(!valid || top==0 || hi.x-lo.x<.016f || hi.z-lo.z<.038f ||
                       hi.y-lo.y<(toeOnly?.004f:.010f) || hi.y>.040f || hi.y>top*.85f)continue;
                    if(toeOnly && (top<.032f || hi.z-lo.z<.048f || hi.x-lo.x<.021f))continue;
                    Matrix4x4 inverse=map.inverse;
                    for(int i=0;i<points.Length;i++)
                    {
                        Vector3 p=posed[i];
                        if(Mathf.Abs(Vector3.Dot(normal,p-a))>=.0008f)continue;
                        p.y=.0003f;
                        points[i]=inverse.MultiplyPoint3x4(p);
                    }
                    return true;
                }
                return false;
            }
            internal static Tip FindPlatform(ChaControl c,string side)
            {
                Transform ankle=Ankle(c.objBodyBone.transform,side);
                Transform foot=ankle?ankle.Find("cf_j_foot_"+side):null;
                if(!foot)return null;
                Vector3 origin=c.transform.InverseTransformPoint(foot.position);
                string rear=null;
                Tip candidate=null;
                foreach(var r in foot.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if(!r.enabled || !r.sharedMaterial || !Mounted(r.transform,ankle,side))continue;
                    bool toeOnly=UnderToes(r.transform,foot,side);
                    if(!toeOnly && !UnderHeel(r.transform,ankle,side))continue;
                    var f=r.GetComponent<MeshFilter>();
                    var mesh=Source(f);
                    if(!mesh || mesh!=f.sharedMesh || !mesh.isReadable || mesh.vertexCount<8 ||
                       mesh.vertexCount>128 || mesh.subMeshCount!=1)continue;
                    Matrix4x4 map=c.transform.worldToLocalMatrix*r.transform.localToWorldMatrix;
                    if(!(Mathf.Abs(map.determinant)>1e-9f))continue;
                    var points=mesh.vertices;
                    var posed=new Vector3[points.Length];
                    Vector3 lo=Vector3.one*10,hi=-lo;
                    for(int i=0;i<points.Length;i++)
                    {
                        Vector3 p=posed[i]=map.MultiplyPoint3x4(points[i]);
                        lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
                    }
                    Vector3 size=hi-lo,offset=(lo+hi)*.5f-origin;
                    if(!(Mathf.Abs(lo.y)<.003f && size.y>.028f && size.y<.145f && size.x>.014f &&
                         size.x<.10f && size.z>.018f && size.z<(toeOnly?.17f:.14f) && Mathf.Abs(offset.x)<.026f))continue;
                    if(!toeOnly && offset.z<.022f && offset.z>-.065f)
                    {
                        if(rear!=null)return null;
                        rear=MeshKey(mesh);
                    }
                    else if(lo.z-origin.z>.025f && offset.z>.065f && offset.z<.17f && LevelFace(mesh,points,map,posed,toeOnly))
                    {
                        if(candidate!=null)return null;
                        candidate=new Tip{filter=f,original=mesh,points=points,low=lo,high=hi,toRoot=map,ToePlate=toeOnly};
                    }
                }
                // A toe-only plate needs the main shoe's own heel; a plate
                // mounted at the heel needs an independent rear support.
                if(candidate==null || candidate.ToePlate!=(rear==null))return null;
                candidate.rearBlock=rear;
                return candidate;
            }
            internal static bool Mirrored(Tip left,Tip right)
            {
                if(left==null || right==null || left.ToePlate!=right.ToePlate ||
                   left.rearBlock!=right.rearBlock || MeshKey(left.original)!=MeshKey(right.original)) return false;
                Vector3 delta=(left.high-left.low)-(right.high-right.low);
                return delta.sqrMagnitude<.012f*.012f && Math.Abs(left.low.y-right.low.y)<.006f &&
                    Math.Abs(left.low.x+right.high.x)<.015f && Math.Abs(left.low.z-right.low.z)<.012f;
            }
            internal void Show(float shoeY)
            {
                float join=Mathf.Min(high.y-.005f,shoeY);
                if((!Platform && join<.015f) || !filter || filter.sharedMesh!=original) return;
                Matrix4x4 inverse=toRoot.inverse;
                float scale=(join-.001f)/(join-low.y);
                for(int i=0;!Platform && i<points.Length;i++)
                {
                    Vector3 p=toRoot.MultiplyPoint3x4(points[i]);
                    if(p.y>=join) continue;
                    p.y=join+(p.y-join)*scale;
                    points[i]=inverse.MultiplyPoint3x4(p);
                }
                display=UnityEngine.Object.Instantiate(original);
                display.name=original.name;
                display.hideFlags=HideFlags.DontSave;
                display.vertices=points;
                display.RecalculateBounds();
                display.RecalculateNormals();
                points=null;
                originals[display]=original;
                filter.sharedMesh=display;
            }
            internal void Clear()
            {
                if(ReferenceEquals(display,null)) return;
                originals.Remove(display);
                if(filter && filter.sharedMesh==display) filter.sharedMesh=original;
                if(display) UnityEngine.Object.Destroy(display);
                display=null;
            }
        }

        // Paired cloth tails mounted outside the toes may hang well below
        // otherwise planted shoes. Work only on their skinned preview copies.
        internal sealed class Tail
        {
            Outfit.Sample sample;
            Mesh display;
            float low,high;
            internal bool Shown {get {return display && sample.renderer && sample.renderer.enabled &&
                sample.renderer.gameObject.activeInHierarchy && sample.renderer.sharedMesh==display;}}
            static List<Tail> Find(ChaControl c,string side)
            {
                var list=new List<Tail>();
                var ankle=Ankle(c.objBodyBone.transform,side);
                if(!ankle)return list;
                var toe=ankle.Find("cf_j_foot_"+side+"/cf_j_toes_"+side);
                if(!toe)return list;
                var mat=c.transform.worldToLocalMatrix;
                Vector3 pivot=mat.MultiplyPoint3x4(toe.position);
                int budget=30000;
                foreach(var r in toe.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if(!r.enabled || !r.sharedMesh || !r.sharedMaterial || !Mounted(r.transform,ankle,side) ||
                       r.sharedMesh.vertexCount<32 || r.sharedMesh.blendShapeCount!=0)continue;
                    budget-=r.sharedMesh.vertexCount;
                    if(budget<0)break;
                    var s=Outfit.Sample.Read(r,mat,true);
                    if(s==null)continue;
                    bool[] mask;
                    if(!Visibility(r,s.original,out mask))continue;
                    Vector3 lo=Vector3.one*10,hi=-lo;
                    for(int i=0;i<s.v.Length;i++)
                    {
                        if(mask!=null && !mask[i])continue;
                        var v=s.v[i];
                        Vector3 p=new Vector3(v.x,v.y,v.z);
                        lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
                    }
                    float lateral=((lo.x+hi.x)*.5f-pivot.x)*(side=="L"?-1:1);
                    if(lo.y<-.012f && lo.y>-.165f && hi.y>.032f && hi.y<.16f &&
                       lateral>.022f && lateral<.095f && hi.z-lo.z<.14f && hi.x-lo.x<.17f &&
                       Mathf.Abs((hi.z+lo.z)*.5f-pivot.z)<.075f)
                        list.Add(new Tail{sample=s,low=lo.y,high=hi.y});
                }
                list.Sort((a,b)=>a.low.CompareTo(b.low));
                return list;
            }
            internal static void Fit(ChaControl c,List<Tail> active)
            {
                var l=Find(c,"L");
                if(l.Count==0 || l[0].low>-.038f)return;
                var r=Find(c,"R");
                if(l.Count!=r.Count || r[0].low>-.038f)return;
                for(int i=0;i<l.Count;i++)
                {
                    if(MeshKey(l[i].sample.original)!=MeshKey(r[i].sample.original) ||
                       Mathf.Abs(l[i].low-r[i].low)>.022f || Mathf.Abs(l[i].high-r[i].high)>.022f) continue;
                    active.Add(l[i]);active.Add(r[i]);
                    if(!l[i].Show() || !r[i].Show())
                    {
                        l[i].Clear();r[i].Clear();active.RemoveRange(active.Count-2,2);
                    }
                }
            }
            void Blend(ref Matrix4x4 m,int index,float w)
            {
                if(w<=0 || (uint)index>=(uint)sample.skin.Length)return;
                Matrix4x4 t=sample.skin[index];
                for(int a=0;a<3;a++)for(int b=0;b<3;b++)m[a,b]+=t[a,b]*w;
            }
            bool Show()
            {
                var points=sample.original.vertices;
                float join=high*.72f;
                float ratio=(join-.005f)/(join-low);
                for(int i=0;i<points.Length;i++)
                {
                    float y=sample.v[i].y;
                    if(y>=join)continue;
                    BoneWeight w=sample.weights[i];
                    Matrix4x4 m=Matrix4x4.zero;m.m33=1f;
                    Blend(ref m,w.boneIndex0,w.weight0);Blend(ref m,w.boneIndex1,w.weight1);
                    Blend(ref m,w.boneIndex2,w.weight2);Blend(ref m,w.boneIndex3,w.weight3);
                    if(!(Mathf.Abs(m.determinant)>1e-12f))return false;
                    Vector3 delta=m.inverse.MultiplyVector(Vector3.up*((join-y)*(1f-ratio)));
                    if(!(delta.sqrMagnitude<100f))return false;
                    points[i]+=delta;
                }
                display=UnityEngine.Object.Instantiate(sample.original);
                display.name=sample.original.name;display.hideFlags=HideFlags.DontSave;
                display.vertices=points;display.RecalculateBounds();display.RecalculateNormals();
                sample.renderer.sharedMesh=display;
                sample.v=sample.n=null;sample.weights=null;sample.skin=null;sample.triangles=null;
                return Shown;
            }
            internal void Clear()
            {
                if(display && sample.renderer && sample.renderer.sharedMesh==display)sample.renderer.sharedMesh=sample.original;
                if(display) UnityEngine.Object.Destroy(display);
                display=null;
            }
        }

        struct Patch
        {
            public string mesh;
            public int count;
            public bool front,toeMount,heelMount,cap;
            public float y,z,x,bandX,width,depth;
        }

        static Transform Ankle(Transform body,string side)
        {
            string path="cf_j_root/cf_n_height/cf_j_hips/cf_j_waist01/cf_j_waist02/cf_j_thigh00_"+side+
                "/cf_j_leg01_"+side+"/cf_j_leg03_"+side;
            Transform ankle=body.Find(path);
            if(!ankle && body.parent) ankle=body.parent.Find(path);
            return ankle;
        }

        // Polled with the existing shoe check, never in the per-frame pass.
        static readonly List<Renderer> visible=new List<Renderer>();
        internal static int Stamp(ChaControl c)
        {
            if(!c || !c.objBodyBone)return 0;
            int code=0;
            bool maker=GameContext.Maker;
            for(int j=0;j<2;j++)
            {
                var ankle=Ankle(c.objBodyBone.transform,j==0?"L":"R");
                if(!ankle)continue;
                ankle.GetComponentsInChildren<Renderer>(false,visible);
                foreach(var r in visible)
                {
                    if(!r || !r.enabled) continue;
                    code=unchecked(code*31+r.GetInstanceID());
                    if(!maker || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                    // Maker edits update the slot's adjustment nodes in
                    // place. Ignore animated foot and toe rotations.
                    for(Transform t=r.transform;t && t!=ankle;t=t.parent)
                    {
                        string n=t.name;
                        if(n.StartsWith("ca_slot",StringComparison.Ordinal)) break;
                        if(n!="N_move" && n!="N_move2") continue;
                        code=unchecked(code*31+t.localPosition.GetHashCode());
                        code=unchecked(code*31+t.localRotation.GetHashCode());
                        code=unchecked(code*31+t.localScale.GetHashCode());
                    }
                }
                visible.Clear();
            }
            return code;
        }
        static string MeshKey(Mesh mesh)
        {
            string n=mesh.name;
            if(n.EndsWith("_L",StringComparison.OrdinalIgnoreCase) || n.EndsWith("_R",StringComparison.OrdinalIgnoreCase))
                n=n.Substring(0,n.Length-2);
            return n+"#"+mesh.vertexCount;
        }
        // Hash the attachment relative to its socket, never the animated foot
        // or the camera-facing bounds of the skinned shoe. The same primitive
        // is often reused as a tall heel on one card and a toe ornament on another.
        static int MountKey(Transform t,Transform ankle,string side)
        {
            Matrix4x4 local=Matrix4x4.identity;
            int kind=0;
            for(;t && t!=ankle;t=t.parent)
            {
                string n=t.name;
                if(n=="a_n_heel_"+side) { kind=1;break; }
                if(n=="cf_j_toes_"+side) { kind=2;break; }
                if(n=="cf_j_foot_"+side) { kind=3;break; }
                if(n=="a_n_ankle_"+side) { kind=4;break; }
                local=Matrix4x4.TRS(t.localPosition,t.localRotation,t.localScale)*local;
            }
            int hash=kind;
            for(int i=0;i<3;i++) for(int j=0;j<4;j++)
                hash=unchecked(hash*31+Mathf.RoundToInt(local[i,j]*1000f));
            return hash;
        }
        // A skinned mesh's world bounds may extend well below its actual sole.
        // Use a separate key whenever both feet have matching accessories.
        // Only the sampled contact patches may decide whether they bear weight.
        internal static string KeySuffix(ChaControl c)
        {
            if(!c || !c.objBodyBone) return "";
            var left=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            var right=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            var body=c.objBodyBone.transform;
            for(int j=0;j<2;j++)
            {
                string side=j==0?"L":"R";
                var ankle=Ankle(body,side);
                if(!ankle) continue;
                var bucket=j==0?left:right;
                ankle.GetComponentsInChildren<Renderer>(false,visible);
                foreach(var r in visible)
                {
                    if(!r || !r.enabled || !r.gameObject.activeInHierarchy || !r.sharedMaterial ||
                       !Mounted(r.transform,ankle,side)) continue;
                    var skin=r as SkinnedMeshRenderer;
                    var filter=r is MeshRenderer?r.GetComponent<MeshFilter>():null;
                    var mesh=skin?skin.sharedMesh:Source(filter);
                    if(!mesh || mesh.vertexCount<8 || mesh.subMeshCount==0) continue;
                    string name=MeshKey(mesh);
                    List<string> mounts;
                    if(!bucket.TryGetValue(name,out mounts)) bucket.Add(name,mounts=new List<string>());
                    mounts.Add(side+MountKey(r.transform,ankle,side).ToString("x8"));
                }
                visible.Clear();
            }
            if(left.Count==0 || right.Count==0) return "";
            var paired=new List<string>();
            foreach(var pair in left)
            {
                List<string> other;
                if(!right.TryGetValue(pair.Key,out other)) continue;
                pair.Value.AddRange(other);
                pair.Value.Sort(StringComparer.Ordinal);
                paired.Add(pair.Key+"@"+string.Join("",pair.Value.ToArray()));
            }
            if(paired.Count==0) return "";
            paired.Sort(StringComparer.Ordinal);
            return "|acc:"+string.Join("+",paired.ToArray());
        }
        // Only attachment slots under this foot/ankle may contribute. The primary
        // skinned shoe or a body mesh must not be counted a second time.
        static bool Mounted(Transform t,Transform ankle,string side)
        {
            bool slot=false;
            for(;t && t!=ankle;t=t.parent)
            {
                string n=t.name;
                if(n.StartsWith("ca_slot",StringComparison.Ordinal)) slot=true;
                if(slot && (n=="cf_j_foot_"+side || n=="cf_j_toes_"+side || n=="a_n_heel_"+side || n=="a_n_ankle_"+side)) return true;
            }
            return false;
        }

        static bool UnderFootBone(Transform t,Transform ankle,string side)
        {
            string footName="cf_j_foot_"+side;
            for(;t && t!=ankle;t=t.parent)
                if(t.name==footName) return true;
            return false;
        }

        // Work in horizontal axes of the posed foot, with absolute Y in
        // character coordinates. Handles both split heel/forefoot accessories
        // and single full-length platform/geta accessory meshes.
        static bool TryBandPatch(Vector3[] points,int count,float zMin,float zMax,bool forceFront,bool useForceFront,
                                 float primaryRear,float primaryFront,bool noPrimary,
                                 Vector3 loAll,Vector3 hiAll,string meshName,out Patch result)
        {
            result=new Patch();
            float bandLoY=float.MaxValue,bandHiY=float.MinValue;
            float bandLoX=float.MaxValue,bandHiX=float.MinValue;
            float bandLoZ=float.MaxValue,bandHiZ=float.MinValue;
            int inBand=0;
            for(int i=0;i<count;i++)
            {
                Vector3 p=points[i];
                if(p.z<zMin || p.z>zMax) continue;
                inBand++;
                if(p.y<bandLoY) bandLoY=p.y;
                if(p.y>bandHiY) bandHiY=p.y;
                if(p.x<bandLoX) bandLoX=p.x;
                if(p.x>bandHiX) bandHiX=p.x;
                if(p.z<bandLoZ) bandLoZ=p.z;
                if(p.z>bandHiZ) bandHiZ=p.z;
            }
            if(inBand<3) return false;
            float width=bandHiX-bandLoX, depth=bandHiZ-bandLoZ;
            // On a box or wedge, every vertex in one end band can be on
            // exactly the same transverse edge. The rest of the sole gives
            // that edge its depth. Do not reject both ends as zero-width.
            if(useForceFront && depth<.025f && width>=.020f)
                depth=Mathf.Min(.08f,(hiAll.z-loAll.z)*.5f);
            if(width<.010f || width>.15f || depth<.010f || depth>.245f) return false;
            int n=0;
            Vector3 a=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);
            Vector3 b=new Vector3(float.MinValue,float.MinValue,float.MinValue);
            for(int i=0;i<count;i++)
            {
                Vector3 p=points[i];
                if(p.z<zMin || p.z>zMax || p.y-bandLoY>.005f) continue;
                a=Vector3.Min(a,p);
                b=Vector3.Max(b,p);
                n++;
            }
            // A taper can terminate at a single vertex. It must belong to a
            // substantial attachment and will still require a mirrored tip.
            if(n<2 || Mathf.Max(b.z-a.z,b.x-a.x)<.002f)
            {
                if(inBand<8 || width<.014f || depth<.014f || bandHiY-bandLoY<.035f) return false;
            }
            float x=(a.x+b.x)*.5f,z=(a.z+b.z)*.5f;
            float bandX=(bandLoX+bandHiX)*.5f;
            if((Mathf.Abs(x)>.050f && Mathf.Abs(bandX)>.022f) || z<-.105f || z>.245f) return false;
            bool front=useForceFront?forceFront:(z>.053f);
            if(noPrimary)
            {
                if(!(bandLoY<.015f && bandLoY>-.195f && hiAll.y>=-.065f)) return false;
            }
            else
            {
                float primary=front?primaryFront:primaryRear;
                // The accessory must meet the shoe, extend below its normal
                // support (up to 180 mm tall platforms/geta), and have solid width.
                if(!(primary-bandLoY>.004f && primary-bandLoY<.182f && hiAll.y>=primary-.016f)) return false;
            }
            if(front && (width<.020f || depth<.025f)) return false;
            result=new Patch{mesh=meshName,count=count,front=front,y=bandLoY,x=x,z=z,bandX=bandX,width=width,depth=depth};
            return true;
        }

        // A rigid block fixed to the heel can be tilted so far forward
        // that the whole lower face lies under the toes. Cutting this
        // silhouette into heel and toe bands would pitch it the wrong way.
        // Recognise only two-ring extrusions with a substantial flat end.
        static bool HeelCap(Vector3[] points,Matrix4x4 map,Vector3 center,Vector3 right,Vector3 forward,
                            float primaryRear,string meshName,List<Patch> output)
        {
            if(points.Length<12 || points.Length>1024) return false;
            Vector3 axis=map.MultiplyVector(Vector3.up);
            Vector3 normal=Vector3.Cross(map.MultiplyVector(Vector3.right),map.MultiplyVector(Vector3.forward)).normalized;
            if(!(Mathf.Abs(normal.y)>.55f && Mathf.Abs(Vector3.Dot(normal,right))<.16f)) return false;
            float minY=float.MaxValue,maxY=float.MinValue;
            foreach(var p in points) { minY=Mathf.Min(minY,p.y);maxY=Mathf.Max(maxY,p.y); }
            float height=axis.magnitude*(maxY-minY);
            if(!(height>.10f && height<.235f)) return false;
            float end=axis.y<0f?maxY:minY;
            float tol=(maxY-minY)*.005f;
            Vector3 lo=Vector3.one*10,hi=Vector3.one*(-10);
            int n=0;
            foreach(var p in points)
            {
                if(p.y>minY+tol && p.y<maxY-tol) return false;
                if(Mathf.Abs(p.y-end)>tol) continue;
                Vector3 pos=map.MultiplyPoint3x4(p),d=pos-center;
                Vector3 v=new Vector3(Vector3.Dot(right,d),pos.y,Vector3.Dot(forward,d));
                lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);n++;
            }
            float width=hi.x-lo.x,depth=hi.z-lo.z,x=(hi.x+lo.x)*.5f;
            if(!(n>=6 && points.Length-n>=6 && width>.024f && width<.115f && depth>.035f && depth<.21f &&
                 Mathf.Abs(x)<.025f && lo.z>-.12f && hi.z<.25f &&
                 primaryRear-lo.y>.04f && primaryRear-lo.y<.18f &&
                 hi.y+Mathf.Abs(axis.y)*(maxY-minY)>primaryRear-.012f)) return false;
            float rise=-depth*Vector3.Dot(normal,forward)/normal.y;
            if(Mathf.Abs(rise)>.125f) return false;
            Patch pBack=new Patch{mesh=meshName,count=points.Length,heelMount=true,cap=true,bandX=x,x=x,
                width=width,depth=depth,z=lo.z,y=lo.y+Mathf.Max(0f,-rise)};
            Patch pFront=pBack;
            pFront.front=true;pFront.z=hi.z;pFront.y=lo.y+Mathf.Max(0f,rise);
            output.Add(pBack);output.Add(pFront);
            return true;
        }

        static bool SplitMount(Renderer renderer,Mesh source,Transform foot,string side,bool onToes)
        {
            if(!(renderer is MeshRenderer))return false;
            foreach(var other in foot.GetComponentsInChildren<MeshRenderer>(false))
            {
                if(other==renderer || !other.enabled || !other.sharedMaterial ||
                   !Mounted(other.transform,foot,side))continue;
                bool opposite=onToes?UnderHeel(other.transform,foot,side):UnderToes(other.transform,foot,side);
                if(!opposite)continue;
                var m=Source(other.GetComponent<MeshFilter>());
                if(m && MeshKey(m)==MeshKey(source))return true;
            }
            return false;
        }

        // In a split toe/heel assembly, the same full-length mesh can be
        // mounted on two different bones. Measure the distal supporting
        // plane of the toe copy only. A curved toe spring or a narrow blade
        // does not supply a broad, coplanar, load-bearing contact.
        static float FrontPlane(Vector3[] points,int[] triangles)
        {
            Vector3 low=new Vector3(0,float.MaxValue,0);
            foreach(var p in points)
                if(p.z>=.055f && p.z<=.27f && p.y<low.y)low=p;
            if(low.y==float.MaxValue || low.z>.16f)return 0f;
            float best=0;
            Vector3 normal=Vector3.zero;
            for(int i=0;i+2<triangles.Length;i+=3)
            {
                Vector3 a=points[triangles[i]],b=points[triangles[i+1]],d=points[triangles[i+2]];
                if(a.z<.045f || b.z<.045f || d.z<.045f)continue;
                Vector3 n=Vector3.Cross(b-a,d-a);
                float area=n.magnitude;
                if(area<.000025f || area<=best)continue;
                n/=n.y<0?-area:area;
                if(n.y<.94f || Mathf.Abs(n.x)>.105f || n.z>-.06f ||
                   Mathf.Abs(Vector3.Dot(n,a-low))>.0018f)continue;
                best=area;normal=n;
            }
            if(best==0)return 0f;
            int count=0;
            Vector3 lo=Vector3.one*10,hi=-lo;
            foreach(var p in points)
            {
                if(p.z<.055f || p.z>.27f)continue;
                float distance=Vector3.Dot(normal,p-low);
                if(distance<-.002f)return 0f;
                if(distance>.0018f)continue;
                count++;
                lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
            }
            if(count<9 || hi.z-lo.z<.062f || hi.x-lo.x<.030f || hi.y-lo.y<.006f)return 0f;
            float angle=Mathf.Atan2(-normal.z,normal.y)*Mathf.Rad2Deg;
            return angle>=4f && angle<=16f?angle:0f;
        }
        static float ToeRampSide(ChaControl c,string side,out string key)
        {
            key=null;
            var ankle=Ankle(c.objBodyBone.transform,side);
            var foot=ankle?ankle.Find("cf_j_foot_"+side):null;
            var toe=foot?foot.Find("cf_j_toes_"+side):null;
            if(!toe)return 0f;
            Vector3 center=c.transform.InverseTransformPoint(foot.position);
            Vector3 forward=c.transform.InverseTransformDirection(foot.forward);
            forward.y=0;
            if(forward.sqrMagnitude<.12f)return 0f;
            forward.Normalize();
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            float angle=0;
            foreach(var r in toe.GetComponentsInChildren<MeshRenderer>(false))
            {
                if(!r.enabled || !r.sharedMaterial || !Mounted(r.transform,ankle,side))continue;
                var m=Source(r.GetComponent<MeshFilter>());
                if(!m || !m.isReadable || m.vertexCount<24 || m.vertexCount>6000 || m.subMeshCount!=1 ||
                   !SplitMount(r,m,foot,side,true))continue;
                Vector3[] points=m.vertices;
                Matrix4x4 map=c.transform.worldToLocalMatrix*r.transform.localToWorldMatrix;
                Vector3 lo=Vector3.one*10,hi=-lo;
                for(int i=0;i<points.Length;i++)
                {
                    Vector3 d=map.MultiplyPoint3x4(points[i])-center;
                    var p=new Vector3(Vector3.Dot(right,d),d.y,Vector3.Dot(forward,d));
                    points[i]=p;lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
                }
                if(!(hi.z-lo.z>.225f && lo.z<-.03f && hi.z>.10f && hi.x-lo.x>.035f &&
                     hi.x-lo.x<.15f && Mathf.Abs(lo.x+hi.x)<.05f))continue;
                if(key!=null)return 0f;
                key=MeshKey(m);
                angle=FrontPlane(points,m.triangles);
            }
            return angle;
        }
        internal static float ToeRamp(ChaControl c)
        {
            if(!c || !c.loadEnd || !c.objBodyBone || !GameContext.Maker)return 0f;
            var owner=c.GetComponent<FitController>();
            if(!owner || owner.Accessories.PrimaryHeel)return 0f;
            try
            {
                string l,r;
                float a=ToeRampSide(c,"L",out l);
                if(a<=0)return 0f;
                float b=ToeRampSide(c,"R",out r);
                return l==r && b>0f && Mathf.Abs(a-b)<1.8f?(a+b)*.5f:0f;
            }
            catch(UnityException) { return 0f; }
        }

        static void CollectSupport(Vector3[] points,Matrix4x4 map,Vector3 center,Vector3 right,Vector3 forward,
                                   float primaryRear,float primaryFront,bool noPrimary,string meshName,List<Patch> output,
                                   bool onToes,bool onHeel,Renderer renderer,Mesh source,Transform foot,string side)
        {
            if(onHeel && !noPrimary && HeelCap(points,map,center,right,forward,primaryRear,meshName,output)) return;
            Vector3 lo=Vector3.one*10,hi=Vector3.one*(-10);
            for(int i=0;i<points.Length;i++)
            {
                Vector3 p=map.MultiplyPoint3x4(points[i]);
                Vector3 d=p-center;
                Vector3 v=new Vector3(Vector3.Dot(right,d),p.y,Vector3.Dot(forward,d));
                if(!(Mathf.Abs(v.x)<.135f && Mathf.Abs(v.z)<.335f && Mathf.Abs(v.y)<.58f)) return;
                points[i]=v; // vertices is a copy, never written back to the mesh
                lo=Vector3.Min(lo,v);
                hi=Vector3.Max(hi,v);
            }
            Vector3 span=hi-lo;
            bool split=(onToes || onHeel) && span.z>.225f && span.x>.035f && span.x<.150f &&
                lo.z<-.030f && hi.z>.10f && SplitMount(renderer,source,foot,side,onToes);
            // Filter separately on each mount. A shared boot mesh can be
            // masked to just the toe on one slot and just the heel on another.
            if(split || span.z>.255f || span.x>.15f || (onToes && renderer is SkinnedMeshRenderer))
            {
                bool[] mask;
                if(Visibility(renderer,source,out mask) && mask!=null)
                {
                    int n=0;
                    lo=Vector3.one*10;hi=-lo;
                    for(int i=0;i<points.Length;i++)
                    {
                        if(!mask[i])continue;
                        Vector3 p=points[i];
                        points[n++]=p;
                        lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
                    }
                    if(n<6)return;
                    Array.Resize(ref points,n);
                    span=hi-lo;
                }
            }
            if(split)
            {
                // Each copy is parented to a different bone. Never let the
                // rear of the toe copy compete with the actual heel or vice
                // versa, even if the texture was still loading on this frame.
                Patch support;
                bool ok=TryBandPatch(points,points.Length,onToes?.055f:-.185f,onToes?.290f:.033f,
                    onToes,true,primaryRear,primaryFront,noPrimary,lo,hi,meshName,out support);
                if(ok)
                {
                    support.heelMount=onHeel;
                    support.toeMount=onToes;
                    output.Add(support);
                }
                return;
            }
            if(onToes && Mathf.Abs(lo.x+hi.x)>.055f && span.z<.14f) return;
            // Without matching opposing mounts, oversize volumes may be
            // masked duplicates. Do not let their hidden ends displace a
            // smaller, independent heel or toe attachment.
            if(span.x<.010f || span.x>.15f || span.y<.008f || span.y>.36f || span.z<.012f || span.z>.260f) return;

            // Single full-length accessory sole (spans both heel and forefoot):
            // extract both rear and front contact patches from the same mesh.
            // A tall toe block can overlap the rear sampling band without
            // supporting the heel. Splitting it there would hide a separate,
            // higher heel and falsely declare the shoe level.
            bool foreOnly=onToes && lo.z>-.020f && span.z<.175f;
            bool heelOnly=onHeel && span.x<.037f && span.y>.040f && lo.z<.020f;
            if(!foreOnly && !heelOnly && lo.z<=.030f && hi.z>=.090f && span.z>=.120f)
            {
                Patch pBack,pFront;
                bool okBack=TryBandPatch(points,points.Length,-.12f,.058f,false,true,primaryRear,primaryFront,noPrimary,lo,hi,meshName,out pBack);
                bool okFront=TryBandPatch(points,points.Length,.068f,.26f,true,true,primaryRear,primaryFront,noPrimary,lo,hi,meshName,out pFront);
                if(okBack) { pBack.heelMount=onHeel;output.Add(pBack); }
                if(okFront) { pFront.toeMount=onToes;output.Add(pFront); }
                if(okBack || okFront) return;
            }
            Patch single;
            if(TryBandPatch(points,points.Length,-.12f,.26f,foreOnly,foreOnly || heelOnly,primaryRear,primaryFront,noPrimary,lo,hi,meshName,out single))
            {
                single.toeMount=onToes;single.heelMount=onHeel;
                output.Add(single);
            }
        }

        static bool ResolvePairs(List<Patch> left,List<Patch> right,float primaryRear,float primaryFront,bool noPrimary,
                                 out float rear,out float front,out float span)
        {
            rear=primaryRear;front=primaryFront;span=.105f;
            Patch back,ball;
            bool hasBack=Pair(left,right,false,out back);
            bool hasBall=Pair(left,right,true,out ball);
            if(hasBack && hasBall)
            {
                float s=ball.z-back.z;
                if(back.cap && ball.cap && back.mesh==ball.mesh) s=Mathf.Max(s,.055f);
                // Toe rotation cancels ankle pitch. A converging pair of tips
                // can be millimetres apart while the toe pivot still moves
                // with the whole length of the foot. Use that lever arm.
                if(ball.toeMount && back.heelMount && s>-.025f && s<.080f)
                    s=Mathf.Clamp(.100f-back.z,.065f,.16f);
                if(s>=.052f && s<=.415f && Math.Abs(back.y-ball.y)<=.130f)
                {
                    rear=back.y;front=ball.y;span=s;
                    return true;
                }
            }
            if(!noPrimary && hasBack)
            {
                float r=Math.Min(primaryRear,back.y);
                if(primaryRear-back.y>.004f && Math.Abs(r-primaryFront)<=.130f)
                {
                    rear=r;front=primaryFront;span=Mathf.Clamp(.105f-back.z,.055f,.18f);
                    return true;
                }
            }
            if(!noPrimary && hasBall)
            {
                float f=Math.Min(primaryFront,ball.y);
                if(primaryFront-ball.y>.004f && Math.Abs(primaryRear-f)<=.130f)
                {
                    rear=primaryRear;front=f;span=Mathf.Clamp(ball.z,.055f,.18f);
                    return true;
                }
            }
            return false;
        }

        static bool Collect(Transform body,Transform root,string side,float primaryRear,float primaryFront,bool noPrimary,
                            List<Patch> patches,ref Mesh baked)
        {
            Transform ankle=Ankle(body,side);
            if(!ankle) return false;
            Transform foot=ankle.Find("cf_j_foot_"+side);
            if(!foot) return false;
            Vector3 center=root.InverseTransformPoint(foot.position);
            Vector3 forward=root.InverseTransformDirection(foot.forward);
            forward.y=0;
            if(forward.sqrMagnitude<.025f) return false;
            forward.Normalize();
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            Matrix4x4 fromWorld=root.worldToLocalMatrix;
            int budget=60000;
            foreach(var r in ankle.GetComponentsInChildren<Renderer>(false))
            {
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy || !r.sharedMaterial ||
                    !Mounted(r.transform,ankle,side)) continue;
                var skin=r as SkinnedMeshRenderer;
                var filter=r is MeshRenderer?r.GetComponent<MeshFilter>():null;
                var mesh=skin?skin.sharedMesh:Source(filter);
                if(!mesh || mesh.vertexCount<8 || mesh.subMeshCount==0 || (!skin && !mesh.isReadable)) continue;
                budget-=mesh.vertexCount;
                if(budget<0) return false;
                Vector3[] points;
                Matrix4x4 local;
                if(skin)
                {
                    if(!baked) baked=new Mesh();
                    baked.Clear();
                    skin.BakeMesh(baked);
                    points=baked.vertices;
                    // Unity 5.6 includes transform scale during skinning.
                    local=Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
                }
                else
                {
                    points=mesh.vertices;
                    local=r.transform.localToWorldMatrix;
                }
                if(points.Length!=mesh.vertexCount) continue;
                CollectSupport(points,fromWorld*local,center,right,forward,primaryRear,primaryFront,noPrimary,MeshKey(mesh),patches,
                               UnderToes(r.transform,foot,side),UnderHeel(r.transform,ankle,side),r,mesh,foot,side);
            }
            return patches.Count>0;
        }

        static bool Pair(List<Patch> left,List<Patch> right,bool front,out Patch result)
        {
            result=new Patch();
            bool found=false;
            foreach(Patch a in left)
            {
                if(a.front!=front)continue;
                foreach(Patch b in right)
                {
                    // A rolled prism may touch one lateral edge on both
                    // feet. Its footprint must still be centred and mirrored.
                    bool symmetricBand=a.width>.035f && b.width>.035f &&
                        Math.Abs(a.bandX)<.022f && Math.Abs(b.bandX)<.022f && Math.Abs(a.bandX+b.bandX)<=.012f;
                    if(b.front!=front || a.cap!=b.cap || a.mesh!=b.mesh || a.count!=b.count ||
                        Math.Abs(a.y-b.y)>.005f || Math.Abs(a.z-b.z)>.010f || (Math.Abs(a.x+b.x)>.012f && !symmetricBand) ||
                        Math.Abs(a.width-b.width)>.008f || Math.Abs(a.depth-b.depth)>.009f) continue;
                    float y=Math.Min(a.y,b.y);
                    if(found && result.y<=y)continue;
                    result=a;result.y=y;found=true;
                }
            }
            return found;
        }

        static bool UnderToes(Transform t,Transform foot,string side)
        {
            string toeName="cf_j_toes_"+side;
            for(;t && t!=foot;t=t.parent)
                if(t.name==toeName) return true;
            return false;
        }
        static bool UnderHeel(Transform t,Transform ankle,string side)
        {
            string heelName="a_n_heel_"+side;
            for(;t && t!=ankle;t=t.parent)
                if(t.name==heelName) return true;
            return false;
        }

        // Bare-foot outfits may consist of *only* two narrow rigid heels.
        // Their tip moves past the ball's height while testing an ankle angle,
        // and its projected footprint can shrink to a line. Identify the
        // shaft by the actual heel socket and its two ends instead of applying
        // the platform width and below-sole filters.
        struct Shaft
        {
            internal string mesh;
            internal int count;
            internal Vector3 size,tip;
            internal float lever;
        }
        static bool MountedHeel(Transform body,Transform root,string side,float ball,out Shaft shaft)
        {
            shaft=new Shaft();
            Transform ankle=Ankle(body,side);
            Transform foot=ankle?ankle.Find("cf_j_foot_"+side):null;
            Transform toe=foot?foot.Find("cf_j_toes_"+side):null;
            if(!toe) return false;
            Vector3 center=root.InverseTransformPoint(foot.position);
            Vector3 forward=root.InverseTransformDirection(foot.forward);
            forward.y=0;
            if(forward.sqrMagnitude<.12f) return false;
            forward.Normalize();
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            float toeZ=Vector3.Dot(root.InverseTransformPoint(toe.position)-center,forward);
            if(!(toeZ>.035f && toeZ<.18f)) return false;
            int budget=30000;
            foreach(var r in foot.GetComponentsInChildren<MeshRenderer>(false))
            {
                if(!r || !r.enabled || !r.sharedMaterial || !UnderHeel(r.transform,ankle,side) ||
                   !Mounted(r.transform,ankle,side)) continue;
                Mesh mesh=Source(r.GetComponent<MeshFilter>());
                if(!mesh || !mesh.isReadable || mesh.vertexCount<8 || mesh.subMeshCount==0) continue;
                budget-=mesh.vertexCount;
                if(budget<0) return false;
                Matrix4x4 map=root.worldToLocalMatrix*r.transform.localToWorldMatrix;
                Vector3 lo=Vector3.one*10,hi=Vector3.one*(-10);
                var points=mesh.vertices;
                for(int i=0;i<points.Length;i++)
                {
                    Vector3 p=map.MultiplyPoint3x4(points[i]),d=p-center;
                    points[i]=new Vector3(Vector3.Dot(d,right),p.y,Vector3.Dot(d,forward));
                    lo=Vector3.Min(lo,points[i]);hi=Vector3.Max(hi,points[i]);
                }
                Vector3 size=hi-lo;
                if(!(size.x>.005f && size.x<.038f && size.y>.045f && size.y<.195f &&
                     size.y>2f*size.x && lo.x>-.040f && hi.x<.040f &&
                     lo.z>-.14f && hi.z<.080f && lo.y>ball-.155f && lo.y<ball+.065f &&
                     Mathf.Abs(hi.y-center.y)<.080f)) continue;
                Vector3 end=Vector3.zero,head=Vector3.zero;
                int n=0,m=0;
                foreach(var p in points)
                {
                    if(p.y<lo.y+.003f) {end+=p;n++;}
                    if(p.y>hi.y-.003f) {head+=p;m++;}
                }
                if(n==0 || m==0) continue;
                end/=n;head/=m;
                if(head.z>.012f || Mathf.Abs(end.x)>.030f || toeZ-end.z<.025f) continue;
                // Two distinct candidate shafts on one foot are ambiguous.
                if(shaft.count>0) return false;
                end.y=lo.y;
                shaft=new Shaft{mesh=MeshKey(mesh),count=points.Length,tip=end,size=size,lever=toeZ-end.z};
            }
            return shaft.count>0;
        }

        internal static bool MeasureMounted(ChaControl c,Transform root,float ball,out float rear,out float span)
        {
            rear=ball;span=.105f;
            if(!c || !c.loadEnd || !root || !c.objBodyBone || !GameContext.Maker) return false;
            Shaft l,r;
            try
            {
                if(!MountedHeel(c.objBodyBone.transform,root,"L",ball,out l) ||
                   !MountedHeel(c.objBodyBone.transform,root,"R",ball,out r)) return false;
            }
            catch(UnityException) { return false; }
            if(l.mesh!=r.mesh || l.count!=r.count || Mathf.Abs(l.tip.x+r.tip.x)>.008f ||
               Mathf.Abs(l.tip.z-r.tip.z)>.008f || Mathf.Abs(l.tip.y-r.tip.y)>.004f ||
               Mathf.Abs(l.size.x-r.size.x)>.005f || Mathf.Abs(l.size.z-r.size.z)>.008f ||
               Mathf.Abs(l.size.y-r.size.y)>.008f || Mathf.Abs(l.lever-r.lever)>.009f) return false;
            rear=Mathf.Min(l.tip.y,r.tip.y);
            span=(l.lever+r.lever)*.5f;
            return true;
        }

        static bool CollectVirtual(Transform body,string side,float angle,float toe,
                                   float primaryRear,float primaryFront,bool noPrimary,List<Patch> patches,ref Mesh baked)
        {
            Transform ankle=Ankle(body,side);
            if(!ankle) return false;
            Transform foot=ankle.Find("cf_j_foot_"+side);
            if(!foot) return false;
            Transform toes=foot.Find("cf_j_toes_"+side);
            Vector3 pivot=toes?foot.InverseTransformPoint(toes.position):new Vector3(0f,-.0074f,.107f);
            if(!(pivot.z>.050f && pivot.z<.16f && Mathf.Abs(pivot.y)<.05f)) pivot=new Vector3(0f,-.0074f,.107f);
            Matrix4x4 mFoot=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(angle,0f,0f),Vector3.one);
            Matrix4x4 mToes=mFoot*Matrix4x4.TRS(pivot,Quaternion.Euler(toe-angle,0f,0f),Vector3.one);
            int budget=60000;
            foreach(var r in ankle.GetComponentsInChildren<Renderer>(false))
            {
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy || !r.sharedMaterial ||
                    !Mounted(r.transform,ankle,side)) continue;
                var skin=r as SkinnedMeshRenderer;
                var filter=r is MeshRenderer?r.GetComponent<MeshFilter>():null;
                var mesh=skin?skin.sharedMesh:Source(filter);
                if(!mesh || mesh.vertexCount<8 || mesh.subMeshCount==0 || (!skin && !mesh.isReadable)) continue;
                budget-=mesh.vertexCount;
                if(budget<0) return false;
                bool onFoot=UnderFootBone(r.transform,ankle,side);
                bool onToes=onFoot && toes && UnderToes(r.transform,foot,side);
                Transform parentBone=onToes?toes:(onFoot?foot:ankle);
                Matrix4x4 toVirtual=(onToes?mToes:(onFoot?mFoot:Matrix4x4.identity))*parentBone.worldToLocalMatrix;
                Vector3[] points;
                Matrix4x4 local;
                if(skin)
                {
                    if(!baked) baked=new Mesh();
                    baked.Clear();
                    skin.BakeMesh(baked);
                    points=baked.vertices;
                    local=Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
                }
                else
                {
                    points=mesh.vertices;
                    local=r.transform.localToWorldMatrix;
                }
                if(points.Length!=mesh.vertexCount) continue;
                CollectSupport(points,toVirtual*local,Vector3.zero,Vector3.right,Vector3.forward,primaryRear,primaryFront,noPrimary,MeshKey(mesh),patches,
                               onToes,UnderHeel(r.transform,ankle,side),r,mesh,foot,side);
            }
            return patches.Count>0;
        }

        // Pose-independent attached sole measurement for MainGame Map, ADV,
        // and Free-H where the character may be walking, sitting, or lying down.
        internal static bool MeasureVirtual(ChaControl c,float angle,float toe,
                                            float primaryRear,float primaryFront,
                                            out float rear,out float front,out float span,bool noPrimary=false)
        {
            rear=primaryRear;front=primaryFront;span=.105f;
            if(!c || !c.loadEnd || !c.objBodyBone) return false;
            var left=new List<Patch>();
            var right=new List<Patch>();
            var body=c.objBodyBone.transform;
            Mesh baked=null;
            try
            {
                if(!CollectVirtual(body,"L",angle,toe,primaryRear,primaryFront,noPrimary,left,ref baked) ||
                   !CollectVirtual(body,"R",angle,toe,primaryRear,primaryFront,noPrimary,right,ref baked)) return false;
                return ResolvePairs(left,right,primaryRear,primaryFront,noPrimary,out rear,out front,out span);
            }
            catch(UnityException) { return false; }
            finally { if(baked) UnityEngine.Object.Destroy(baked); }
        }

        // Called with the primary shoe already posed in basic Maker stance.
        // Always return a complete pair of contacts, never mix in a lone charm.
        internal static bool Measure(ChaControl c,Transform root,float primaryRear,float primaryFront,
                                     out float rear,out float front)
        {
            float unused;
            return Measure(c,root,primaryRear,primaryFront,out rear,out front,out unused,false);
        }
        internal static bool Measure(ChaControl c,Transform root,float primaryRear,float primaryFront,
                                     out float rear,out float front,out float span,bool noPrimary=false)
        {
            rear=primaryRear;front=primaryFront;span=.105f;
            if(!c || !c.loadEnd || !root || !c.objBodyBone || !GameContext.Maker) return false;
            var left=new List<Patch>();
            var right=new List<Patch>();
            var body=c.objBodyBone.transform;
            Mesh baked=null;
            try
            {
                if(!Collect(body,root,"L",primaryRear,primaryFront,noPrimary,left,ref baked) ||
                   !Collect(body,root,"R",primaryRear,primaryFront,noPrimary,right,ref baked)) return false;
                return ResolvePairs(left,right,primaryRear,primaryFront,noPrimary,out rear,out front,out span);
            }
            catch(UnityException) { return false; }
            finally { if(baked) UnityEngine.Object.Destroy(baked); }
        }
    }
}
