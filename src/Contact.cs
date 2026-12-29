using System;
using UnityEngine;

namespace KKAutoFit
{
    // Classify vertices once in the shoe's bind space, then measure their
    // *posed* heights in character space. Never mix the two feet in one pair.
    internal static class Contact
    {
        sealed class Patch
        {
            // Preserve the lowest few samples across every piece of this sole.
            // A thin heel may contribute only a handful of points on a large boot.
            readonly float[] lowest=new float[24];
            int count;
            internal void Add(float y)
            {
                if(!(Math.Abs(y)<100f)) return;
                int i=Math.Min(count++,lowest.Length-1);
                if(count>lowest.Length && y>=lowest[i]) return;
                while(i>0 && y<lowest[i-1]) { lowest[i]=lowest[i-1];i--; }
                lowest[i]=y;
            }
            internal bool TryHeight(out float y,bool three=false)
            {
                y=0;
                int n=Math.Min(count,lowest.Length);
                // Require support from neighbouring heights. Skip isolated spikes,
                // but don't skip a small heel tip just because the upper is dense.
                for(int i=0;i+2<n;i++)
                {
                    if(lowest[i+2]-lowest[i]>.004f) continue;
                    y=lowest[i+Math.Min(2,count/200)];
                    return true;
                }
                if(!three && n>=2 && lowest[1]-lowest[0]<=.006f) { y=lowest[1]; return true; }
                return false;
            }
        }

        struct CutSupport
        {
            float hidden,visible,front,left,right;
            int removed,kept,ball;
            internal void Add(Vector3 p,bool transparent)
            {
                if(p.z>=.065f)
                {
                    if(!transparent) { front=Math.Min(front,p.y);ball++; }
                }
                else if(transparent) { hidden=Math.Min(hidden,p.y);removed++; }
                else
                {
                    visible=Math.Min(visible,p.y);kept++;
                    left=Math.Min(left,p.x);right=Math.Max(right,p.x);
                }
            }
            internal bool Confirmed
            {
                get { return removed>=5 && kept>=4 && ball>=5 && left<-.005f && right>.005f &&
                             visible-hidden>.005f && visible-hidden<.032f && Math.Abs(front-hidden)<.004f; }
            }
        }
        // The material editor composites the shoe atlas on the GPU. Only
        // sample on a flat, plausible sole in Maker. Reuse the snapshot within
        // a calibration, since the same render target can be repainted in place.
        const int AtlasSize=512;
        static RenderTexture lastSource;
        static SkinnedMeshRenderer lastShoe;
        static Color32[] preview;
        internal static void InvalidateAtlas()
        {
            lastSource=null;lastShoe=null;preview=null;
        }
        static Color32[] ReadAtlas(RenderTexture source,SkinnedMeshRenderer shoe)
        {
            if(!GameContext.Maker || !source.IsCreated())return null;
            if(lastSource==source && lastShoe==shoe)return preview;
            lastSource=source;lastShoe=shoe;preview=null;
            RenderTexture old=RenderTexture.active,buffer=null;
            Texture2D copy=null;
            try
            {
                buffer=RenderTexture.GetTemporary(AtlasSize,AtlasSize,0,RenderTextureFormat.ARGB32);
                Graphics.Blit(source,buffer);
                RenderTexture.active=buffer;
                copy=new Texture2D(AtlasSize,AtlasSize,TextureFormat.RGBA32,false);
                copy.ReadPixels(new Rect(0,0,AtlasSize,AtlasSize),0,0,false);
                preview=copy.GetPixels32();
                return preview;
            }
            finally
            {
                RenderTexture.active=old;
                if(buffer)RenderTexture.ReleaseTemporary(buffer);
                if(copy)UnityEngine.Object.Destroy(copy);
            }
        }
        struct Atlas
        {
            internal Texture2D original;
            internal Color32[] pixels;
            internal bool clamp;
            internal bool Clear(Vector2 uv,Vector2 scale,Vector2 offset)
            {
                float u=uv.x*scale.x+offset.x,v=uv.y*scale.y+offset.y;
                if(pixels==null)return original.GetPixelBilinear(u,v).a<.05f;
                if(!clamp){u-=Mathf.Floor(u);v-=Mathf.Floor(v);}
                int x=Mathf.Clamp((int)(u*AtlasSize),0,AtlasSize-1);
                int y=Mathf.Clamp((int)(v*AtlasSize),0,AtlasSize-1);
                return pixels[y*AtlasSize+x].a<13;
            }
        }
        // Material overrides can cut off a whole heel without changing a
        // single vertex. Only accept a bilateral cut with a visible seat and
        // forefoot. Never modify the material.
        static bool[] CutHeel(SkinnedMeshRenderer r,Mesh m,Vector3[] flat,BoneWeight[] weights,
                              Matrix4x4[] bind,int lf,int rf)
        {
            if(lf<0 || rf<0 || flat.Length>12000 || m.subMeshCount!=1)return null;
            Material mat=r.sharedMaterial;
            if(!mat || !mat.HasProperty("_MainTex"))return null;
            Texture source=mat.GetTexture("_MainTex");
            if(!source)return null;
            Atlas tex=new Atlas{original=source as Texture2D};
            RenderTexture rt=source as RenderTexture;
            if(!tex.original && !rt)return null;
            try
            {
                float back=0,front=0;
                for(int i=0;i<flat.Length;i++)
                {
                    int foot=Weight(weights[i],lf)>.85f?lf:Weight(weights[i],rf)>.85f?rf:-1;
                    if(foot<0)continue;
                    Vector3 p=bind[foot].MultiplyPoint3x4(flat[i]);
                    if(Math.Abs(p.x)>.067f)continue;
                    if(p.z>=-.060f && p.z<=.025f)back=Math.Min(back,p.y);
                    if(p.z>=.065f && p.z<=.110f)front=Math.Min(front,p.y);
                }
                if(back>-.017f || back<-.1f || Math.Abs(front-back)>.004f)return null;
                Vector2[] uv=m.uv;
                if(uv.Length!=flat.Length)return null;
                if(rt)
                {
                    tex.pixels=ReadAtlas(rt,r);
                    if(tex.pixels==null)return null;
                    tex.clamp=rt.wrapMode==TextureWrapMode.Clamp;
                }
                Vector2 scale=mat.mainTextureScale,offset=mat.mainTextureOffset;
                bool[] cut=null;
                for(int i=0;i<flat.Length;i++)
                {
                    int foot=Weight(weights[i],lf)>.85f?lf:Weight(weights[i],rf)>.85f?rf:-1;
                    if(foot<0)continue;
                    Vector3 p=bind[foot].MultiplyPoint3x4(flat[i]);
                    if(p.z<-.060f || p.z>.025f || p.y>-.012f || Math.Abs(p.x)>.067f)continue;
                    if(!tex.Clear(uv[i],scale,offset))continue;
                    if(cut==null)cut=new bool[flat.Length];
                    cut[i]=true;
                }
                if(cut==null)return null;
                // An opaque adjacent face owns its vertices even if their UV
                // lands just beyond the border of an atlas island.
                int[] tris=m.triangles;
                for(int i=0;i+2<tris.Length;i+=3)
                {
                    int a=tris[i],b=tris[i+1],c=tris[i+2];
                    if(!(cut[a] || cut[b] || cut[c]))continue;
                    if(!tex.Clear((uv[a]+uv[b]+uv[c])/3f,scale,offset))cut[a]=cut[b]=cut[c]=false;
                }
                CutSupport left=new CutSupport(),right=new CutSupport();
                for(int i=0;i<flat.Length;i++)
                {
                    int foot=Weight(weights[i],lf)>.85f?lf:Weight(weights[i],rf)>.85f?rf:-1;
                    if(foot<0)continue;
                    Vector3 p=bind[foot].MultiplyPoint3x4(flat[i]);
                    if(p.z<-.060f || p.z>.110f || (p.z>.025f && p.z<.065f) ||
                       p.y>-.012f || Math.Abs(p.x)>.067f)continue;
                    bool hidden=p.z>=.065f?tex.Clear(uv[i],scale,offset):cut[i];
                    if(foot==lf)left.Add(p,hidden);else right.Add(p,hidden);
                }
                return left.Confirmed && right.Confirmed?cut:null;
            }
            catch(UnityException) { return null; }
        }

        sealed class Foot
        {
            readonly bool deep;
            internal int bound;
            internal Sole.Wedge wedge;
            internal Sole.WideTread tread;
            float tipZ=-1,bindMin=1,heelMin=1;
            internal void Bound(Vector3 p,float z)
            {
                bound++;tipZ=Math.Max(tipZ,z);bindMin=Math.Min(bindMin,p.y);
                if(z>=-.060f && z<=.065f)heelMin=Math.Min(heelMin,p.y);
            }
            internal bool DorsalOnly
            {
                get { return bound>=24 && heelMin>0 && heelMin<.080f && bindMin>-.025f && tipZ>.09f; }
            }
            internal bool RearOnly(out float y)
            {
                y=0;
                return bound>=24 && tipZ<.055f && heelMin<-.045f && heelMin>-.130f && back.TryHeight(out y,true);
            }
            internal Foot(bool deep=false) { this.deep=deep; }
            readonly Patch back=new Patch(), ball=new Patch(), tip=new Patch(), heelTip=new Patch();
            readonly Patch toeBack=new Patch();
            int toeBackCount;
            int rigidHeelCount,rigidBallCount;
            float rigidHeel=float.MaxValue,rigidBall=float.MaxValue;
            internal bool rigidToe;
            Sole.LevelBed bed;
            bool levelBed;
            internal bool splitBed,trimmed;
            Sole.ShortBed shortBed;
            Patch sandal;
            float exposed=float.MaxValue;
            internal bool Short { get { return shortBed.Present; } }
            internal void Exposed(float y) { exposed=y; }
            readonly Patch outerHeel=new Patch(),outerBall=new Patch();
            internal Sole.LongEnds longEnds;
            Patch tail;
            readonly Patch platform=new Patch();
            // Distal samples are relative to the actual length of the toe box.
            // A fixed 140 mm cutoff includes the flat ball on longer shoes.
            readonly Patch[] ends=new Patch[18];
            int last=-1;
            internal float heelY,ballY;
            internal float up;
            internal float ToeExcess(bool checkSole,bool steep=false)
            {
                // Here the toe controls the entire shoe, not just its tip.
                if(rigidToe || levelBed || deep || Short)return 0;
                float y;
                if(checkSole && steep && last>=4 && up> -4f && up<3.5f &&
                   ends[last]!=null && ends[last].TryHeight(out y))
                {
                    float rise=y-ballY;
                    if(last>=6 && rise>.014f && rise<.05f) return Sole.SteepToeExcess(last,rise,0f);
                    // A supported short box blends into the steep correction
                    // instead of snapping to the maximum at 21 mm.
                    if(rise>.021f && rise<.055f && heelTip.TryHeight(out y) && Mathf.Abs(y-heelY)<.004f)
                        return Sole.SteepToeExcess(last,rise,OrdinaryToeExcess(checkSole,steep));
                }
                return OrdinaryToeExcess(checkSole,steep);
            }
            float OrdinaryToeExcess(bool checkSole,bool steep)
            {
                float y;
                if(checkSole && (steep || up<=-9f) && last>=10 && up<=-4f && up> -22f && ends[last]!=null &&
                   ends[last].TryHeight(out y) && y-ballY>.006f && y-ballY<.028f)
                    return Mathf.Min(up+22f,(y-ballY-.003f)*850f);
                if(checkSole && tip.TryHeight(out y) && y-ballY>=.018f && up>=-14f && up<3.5f)
                    return Mathf.Min(up+14f,(y-ballY-.010f)*1050f);
                if(checkSole && last>=4 && up> -12f && up<3.5f)
                {
                    // Seek a supported patch near the tip, stepping over sparse
                    // vertices on a pointed cap. Preserve a small toe spring.
                    for(int i=last;i>=last-2;i--)
                    {
                        if(ends[i]==null || !ends[i].TryHeight(out y)) continue;
                        float rise=y-ballY;
                        if(rise>.006f && rise<.055f)
                        {
                            float span=Mathf.Clamp(.130f+i*.006f-.122f,.040f,.100f);
                            float amount=Mathf.Atan2(rise-.003f,span)*Mathf.Rad2Deg*.9f;
                            return Mathf.Min(up+14f,amount);
                        }
                        break;
                    }
                }
                if(!tip.TryHeight(out y) || y-ballY<.0025f || up>55f) return 0;
                if(up>=3.5f) return Mathf.Min(up-1.5f,(y-ballY-.001f)*1250f);
                return 0;
            }
            internal void Toe(float z,float weight,float y)
            {
                if(z>=.140f && z<.202f && weight>.72f) tip.Add(y);
                if(z<.130f || z>=.238f || weight<.65f) return;
                int band=(int)((z-.130f)/.006f);
                if(band<0 || band>=ends.Length) return;
                last=Math.Max(last,band);
                for(int j=band;j<=Math.Min(band+2,ends.Length-1);j++)
                {
                    if(ends[j]==null) ends[j]=new Patch();
                    ends[j].Add(y);
                }
            }
            int plateHeel,plateFront;
            internal void MountedPad(Vector3 p,float h)
            {
                if(Math.Abs(p.x)>.068f || p.y>.10f)return;
                if(p.z>=-.060f && p.z<.012f)
                {
                    if(plateHeel++==0 || h<heelY)heelY=h;
                }
                if(p.z>.035f && p.z<=.183f)
                {
                    if(plateFront++==0 || h<ballY)ballY=h;
                }
            }
            internal bool Read(bool widePair=false)
            {
                float deep;
                if(plateHeel!=0 || plateFront!=0)return plateHeel>=6 && plateFront>=6;
                bool hasBack=back.TryHeight(out heelY);
                bool hasTip=heelTip.TryHeight(out deep);
                // A separate toe cap can never overrule an ankle-bound heel.
                if(!hasBack && !hasTip && toeBackCount>=12 && toeBack.TryHeight(out heelY))
                {
                    hasBack=true;
                    rigidToe=true;
                }
                if(!hasBack && !hasTip)return false;
                if(Short)
                {
                    if(!sandal.TryHeight(out ballY,true))return false;
                    if(Math.Abs(exposed-ballY)<.025f)ballY=Math.Min(ballY,exposed);
                }
                else if(!ball.TryHeight(out ballY))return false;
                if(widePair && hasBack && hasTip && !Short)
                {
                    ballY=Math.Min(ballY,deep);
                    hasTip=false;
                }
                heelY=hasBack && hasTip ? Math.Min(heelY,deep) : (hasBack ? heelY : deep);
                if(rigidHeelCount>=12 && rigidBallCount>=12 &&
                   Math.Abs(heelY-rigidHeel)<.0015f && Math.Abs(ballY-rigidBall)<.0015f)
                    rigidToe=true;
                float bedRear,bedFront;
                bool split;
                if(!rigidToe && !trimmed && bed.Read(out bedRear,out bedFront,out split) &&
                   Math.Abs(Math.Min(heelY,ballY)-Math.Min(bedRear,bedFront))<=.002f)
                {
                    levelBed=true;
                    splitBed=split;
                    heelY=bedRear;
                    ballY=Math.Min(ballY,bedFront);
                }
                return true;
            }
            internal bool Platform(out float y) { return platform.TryHeight(out y); }
            // Oversized soles can extend behind the ordinary KK heel by
            // several centimetres. Require support at both ends of each foot.
            // Only footwear reaches this path. Bare feet retain the small box.
            internal void SampleOuter(Vector3 p,float y,float toeWeight)
            {
                if(deep)
                {
                    int part=Sole.DeepPart(p.x,p.y,p.z,toeWeight);
                    if(part==0)back.Add(y);
                    if(part==1)ball.Add(y);
                    return;
                }
                longEnds.Add(p.x,p.y,p.z,y);
                if(!trimmed && Math.Abs(p.x)<.067f)tread.Add(p.x,p.y,p.z,toeWeight);
                if(Math.Abs(p.x)<.067f && shortBed.Add(p.z,p.y,toeWeight))
                {
                    if(sandal==null)sandal=new Patch();
                    sandal.Add(y);
                }
                if(!(Math.Abs(p.x)<.125f && p.y<-.025f && p.y>-.18f)) return;
                if(toeWeight<.35f && Math.Abs(p.x)<.067f && p.y<-.045f)bed.Add(p.z,p.y,y,p.x);
                // Some rigid platforms use the ankle only for the upper.
                if(toeWeight>.995f && p.y<-.047f && Math.Abs(p.x)<.067f)
                {
                    if(p.z>=-.060f && p.z<=.065f) { rigidHeelCount++;rigidHeel=Math.Min(rigidHeel,y); }
                    if(p.z>=.090f && p.z<=.190f) { rigidBallCount++;rigidBall=Math.Min(rigidBall,y); }
                }
                if(p.z>=-.155f && p.z<-.060f && toeWeight<.1f) outerHeel.Add(y);
                if(p.z>=-.155f && p.z<-.075f && toeWeight<.1f && Math.Abs(p.x)<.055f && p.y<-.035f)
                {
                    if(tail==null)tail=new Patch();
                    tail.Add(y);
                }
                if(p.z>.190f && p.z<=.265f && toeWeight>.5f) outerBall.Add(y);
            }
            internal bool RearEdge(out float height)
            {
                height=0;
                // A thin rear trim can dip below the ordinary, broad footbed.
                // It may constrain a small pitch change, never a large lift.
                return tail!=null && !rigidToe && !levelBed && tail.TryHeight(out height,true)
                    && height<heelY-.002f && heelY-height<.045f && Math.Abs(ballY-height)<.024f;
            }
            internal bool Outer(out float heel,out float front)
            {
                front=0;
                return outerHeel.TryHeight(out heel) && outerBall.TryHeight(out front);
            }
            internal float Floor { get { return Math.Min(heelY,ballY); } }
            internal float Tilt { get { return heelY-ballY; } }
            internal void Add(Vector3 local,float y,bool toeSpace,float toeWeight)
            {
                if(deep)return;
                if(!(Math.Abs(local.x)<.067f && local.y>-.185f && local.y<.095f)) return;
                if(trimmed && !toeSpace)
                {
                    if(local.z>=-.060f && local.z<=.025f && local.y<.028f)back.Add(y);
                    else if(local.z>=.065f && local.z<=.190f)ball.Add(y);
                    return;
                }
                if(toeSpace)
                {
                    // A separate toe cap can have only the toe bone in its palette.
                    // Its origin lies near +107 mm in KK foot space.
                    if(local.z>=-.017f && local.z<=.083f && local.y<.025f) ball.Add(y);
                    else if(local.z>=-.167f && local.z<=-.042f && local.y<.025f && toeWeight>.95f)
                    { toeBack.Add(y);toeBackCount++; }
                    return;
                }
                if(local.z>=-.060f && local.z<=.065f && local.y<.028f) back.Add(y);
                else if(local.z>.065f && local.z<.09f && local.y<-.055f && toeWeight>=.35f) platform.Add(y);
                else if(Sole.HeelCandidate(local.z,local.y,toeWeight)) heelTip.Add(y);
                else if(local.z>=.090f && local.z<=.190f) ball.Add(y);
            }
        }

        static float Weight(BoneWeight w,int index)
        {
            if(index<0) return 0;
            if(index==w.boneIndex0) return w.weight0;
            if(index==w.boneIndex1) return w.weight1;
            if(index==w.boneIndex2) return w.weight2;
            if(index==w.boneIndex3) return w.weight3;
            return 0;
        }

        static void Sample(SkinnedMeshRenderer r, Mesh mesh, Matrix4x4 rootFromWorld,
                           Mesh baked,Foot left,Foot right,Patch all)
        {
            Transform[] bones=r.bones;
            Matrix4x4[] bind=mesh.bindposes;
            int lf=-1,lt=-1,rf=-1,rt=-1;
            for(int i=0;i<Math.Min(bones.Length,bind.Length);i++)
            {
                if(!bones[i]) continue;
                switch(bones[i].name)
                {
                    case "cf_j_foot_L": lf=i;break;
                    case "cf_j_toes_L": lt=i;break;
                    case "cf_j_foot_R": rf=i;break;
                    case "cf_j_toes_R": rt=i;break;
                }
            }
            if(lf<0 && lt<0 && rf<0 && rt<0) return;
            if(lt>=0) left.up=Pitch(rootFromWorld,bones[lt]);
            if(rt>=0) right.up=Pitch(rootFromWorld,bones[rt]);
            BoneWeight[] weights=mesh.boneWeights;
            if(weights.Length!=mesh.vertexCount) return;
            Vector3[] flat=mesh.vertices;
            if(flat.Length!=weights.Length) return;
            bool plate=all!=null && RearPlate.Mounted(r);
            bool[] cut=all!=null?CutHeel(r,mesh,flat,weights,bind,lf,rf):null;
            if(cut!=null)left.trimmed=right.trimmed=true;
            // Unity 5.6 BakeMesh includes scale, as in Outfit.Sample.Read.
            baked.Clear();
            r.BakeMesh(baked);
            if(baked.vertexCount!=flat.Length) return;
            Vector3[] posed=baked.vertices;
            Matrix4x4 toRoot=rootFromWorld*Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
            for(int i=0;i<flat.Length;i++)
            {
                if(cut!=null && cut[i])continue;
                float y=toRoot.MultiplyPoint3x4(posed[i]).y;
                BoneWeight w=weights[i];
                float l=Weight(w,lf)+Weight(w,lt),rr=Weight(w,rf)+Weight(w,rt);
                bool onLeft=l>rr;
                if(!((onLeft?l:rr)>=.45f && Math.Abs(l-rr)>.15f)) continue;
                int foot=onLeft?lf:rf, toes=onLeft?lt:rt;
                int index=foot>=0?foot:toes;
                if(index<0) continue;
                Vector3 p=bind[index].MultiplyPoint3x4(flat[i]);
                float zFoot=p.z+(foot<0?.107f:0f);
                if(all!=null && Math.Abs(p.x)<.085f && zFoot>=-.075f && zFoot<=.205f) all.Add(y);
                Foot part=onLeft?left:right;
                if(plate){part.MountedPad(p,y);continue;}
                if(all!=null)
                {
                    part.Bound(p,zFoot);
                    if(foot>=0 && Math.Max(l,rr)>.8f)part.wedge.Add(p.x,p.y,zFoot,y);
                }
                if(all!=null && foot>=0 && Math.Max(l,rr)>.8f) part.SampleOuter(p,y,Weight(w,toes));
                part.Add(p,y,foot<0,Weight(w,toes));
                if(Math.Abs(p.x)<.060f) part.Toe(zFoot,Weight(w,toes),y);
            }
        }
        const int VertexBudget=300000;
        static void BakedFeet(SkinnedMeshRenderer r,out Transform lf,out Transform rf)
        {
            lf=rf=null;
            Transform[] bones=r.bones;
            if(bones==null) return;
            foreach(Transform bone in bones)
            {
                if(!bone) continue;
                if(bone.name=="cf_j_foot_L") lf=bone;
                else if(bone.name=="cf_j_foot_R") rf=bone;
            }
        }
        // A GPU-only shoe has no bind-space samples. Check metadata here and
        // let the ordinary standing pass bake it after the pose has settled.
        internal static bool CanSampleBaked(SkinnedMeshRenderer[] rs)
        {
            int remaining=VertexBudget;
            bool found=false;
            foreach(var r in rs)
            {
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                Mesh m=r.sharedMesh;
                if(!m || m.vertexCount<3) continue;
                remaining-=m.vertexCount;
                if(remaining<0) return false;
                if(found || m.isReadable) continue;
                Transform lf,rf;
                BakedFeet(r,out lf,out rf);
                found=lf || rf;
            }
            return found;
        }
        static void SampleBaked(SkinnedMeshRenderer r,Matrix4x4 rootFromWorld,Mesh baked,Foot left,Foot right,Patch all)
        {
            Transform lf,rf;
            BakedFeet(r,out lf,out rf);
            if(!lf && !rf) return;
            baked.Clear();
            r.BakeMesh(baked);
            if(!baked.isReadable || baked.vertexCount<3) return;
            Matrix4x4 world=Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
            Matrix4x4 toRoot=rootFromWorld*world;
            Matrix4x4 toLeft=lf?lf.worldToLocalMatrix*world:Matrix4x4.identity;
            Matrix4x4 toRight=rf?rf.worldToLocalMatrix*world:Matrix4x4.identity;
            Vector3[] verts=baked.vertices;
            for(int i=0;i<verts.Length;i++)
            {
                Vector3 v=verts[i];
                float y=toRoot.MultiplyPoint3x4(v).y;
                Vector3 a=lf?toLeft.MultiplyPoint3x4(v):Vector3.one*10f;
                Vector3 b=rf?toRight.MultiplyPoint3x4(v):Vector3.one*10f;
                bool inL=lf && Math.Abs(a.x)<.090f && a.y>-.185f && a.y<.095f && a.z>=-.155f && a.z<=.265f;
                bool inR=rf && Math.Abs(b.x)<.090f && b.y>-.185f && b.y<.095f && b.z>=-.155f && b.z<=.265f;
                if(!inL && !inR) continue;
                bool onLeft=inL && (!inR || a.sqrMagnitude<=b.sqrMagnitude);
                Vector3 p=onLeft?a:b;
                Foot part=onLeft?left:right;
                float approxToe=p.z>=.095f?1f:0f;
                if(all!=null && Math.Abs(p.x)<.085f && p.z>=-.075f && p.z<=.205f) all.Add(y);
                part.SampleOuter(p,y,approxToe);
                part.Add(p,y,false,approxToe);
                if(Math.Abs(p.x)<.060f) part.Toe(p.z,approxToe,y);
            }
        }
        // A body mesh may be GPU-only after loading. BakeMesh still provides
        // the posed vertices without requiring the source vertex/weight arrays.
        // Keep points below a single ankle, never share samples across feet.
        static bool InFoot(Vector3 p)
        {
            return Math.Abs(p.x)<.060f && p.y>-.110f && p.y<.010f && p.z>=-.060f && p.z<=.190f;
        }
        static bool BareFromPose(SkinnedMeshRenderer skin,Transform root,Mesh baked,Foot left,Foot right)
        {
            Transform lf,rf;
            BakedFeet(skin,out lf,out rf);
            if(!lf || !rf) return false;
            skin.BakeMesh(baked);
            if(baked.vertexCount!=skin.sharedMesh.vertexCount || !baked.isReadable) return false;
            Matrix4x4 world=Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one);
            Matrix4x4 toRoot=root.worldToLocalMatrix*world;
            Matrix4x4 toLeft=lf.worldToLocalMatrix*world,toRight=rf.worldToLocalMatrix*world;
            foreach(Vector3 v in baked.vertices)
            {
                Vector3 a=toLeft.MultiplyPoint3x4(v),b=toRight.MultiplyPoint3x4(v);
                bool l=InFoot(a),r=InFoot(b);
                if(l==r) continue;
                // Bare feet have no separate heel tip. The toe weight of 1
                // keeps the forefoot out of the high-heel candidate filter.
                (l?left:right).Add(l?a:b,toRoot.MultiplyPoint3x4(v).y,false,1f);
            }
            return true;
        }
        // Measure the character's bare-heel sole depth below cf_j_foot in
        // canonical foot-local space (scale = 1, rigid under cf_j_foot, so
        // completely invariant to pose, walking, lying down, and toe bend).
        internal static bool BareDepth(SkinnedMeshRenderer skin,out float depth)
        {
            depth=0f;
            if(!skin || !skin.sharedMesh || skin.sharedMesh.vertexCount<3 || skin.sharedMesh.vertexCount>150000) return false;
            Transform lf=null,rf=null;
            foreach(Transform bone in skin.bones)
            {
                if(!bone) continue;
                if(bone.name=="cf_j_foot_L") lf=bone;
                else if(bone.name=="cf_j_foot_R") rf=bone;
            }
            if(!lf && !rf) return false;
            Mesh baked=new Mesh();
            try
            {
                skin.BakeMesh(baked);
                if(baked.vertexCount!=skin.sharedMesh.vertexCount || !baked.isReadable) return false;
                Matrix4x4 world=Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one);
                Matrix4x4 toLeft=lf?lf.worldToLocalMatrix*world:Matrix4x4.identity;
                Matrix4x4 toRight=rf?rf.worldToLocalMatrix*world:Matrix4x4.identity;
                Patch leftHeel=new Patch(),rightHeel=new Patch();
                foreach(Vector3 v in baked.vertices)
                {
                    if(lf)
                    {
                        Vector3 a=toLeft.MultiplyPoint3x4(v);
                        if(Math.Abs(a.x)<.055f && a.y>-.090f && a.y<.005f && a.z>=-.060f && a.z<=.065f)
                            leftHeel.Add(a.y);
                    }
                    if(rf)
                    {
                        Vector3 b=toRight.MultiplyPoint3x4(v);
                        if(Math.Abs(b.x)<.055f && b.y>-.090f && b.y<.005f && b.z>=-.060f && b.z<=.065f)
                            rightHeel.Add(b.y);
                    }
                }
                float ly,ry;
                bool l=leftHeel.TryHeight(out ly),r=rightHeel.TryHeight(out ry);
                if(!l && !r) return false;
                float y=l && r ? Math.Min(ly,ry) : (l?ly:ry);
                float d=-y;
                if(!(d>=.012f && d<=.055f)) return false;
                depth=d;
                return true;
            }
            catch(UnityException) { return false; }
            finally { UnityEngine.Object.Destroy(baked); }
        }
        internal static bool Bare(SkinnedMeshRenderer skin,Transform root,out float height)
        {
            string unused;
            return Bare(skin,root,out height,out unused);
        }
        internal static bool Bare(SkinnedMeshRenderer skin,Transform root,out float height,out string detail,bool basicMaker=false,bool tilted=false,bool mapIdle=false)
        {
            bool unused;
            return BareCore(skin,root,out height,out detail,basicMaker,tilted,mapIdle,false,0,out unused);
        }
        internal static bool BareIncline(SkinnedMeshRenderer skin,Transform root,out float height,out string detail)
        {
            bool unused;
            return BareCore(skin,root,out height,out detail,true,false,false,true,0,out unused);
        }
        internal static bool MapPad(SkinnedMeshRenderer skin,Transform root,bool idle,int side,out float height,out bool temporary)
        {
            string detail;
            return BareCore(skin,root,out height,out detail,false,false,idle,false,side,out temporary);
        }
        static bool BareCore(SkinnedMeshRenderer skin,Transform root,out float height,out string detail,bool basicMaker,bool tilted,bool mapIdle,bool incline,int supportSide,out bool temporary)
        {
            temporary=false;
            height=0;
            detail="身体网格尚未就绪";
            if(!root || !skin || !skin.sharedMesh || skin.sharedMesh.vertexCount<3) return false;
            if(skin.sharedMesh.vertexCount>150000) { detail="身体网格超过 15 万顶点，保留原高度";return false; }
            Foot l=new Foot(),r=new Foot();
            bool fromPose=!skin.sharedMesh.isReadable;
            var m=new Mesh();
            try
            {
                if(!fromPose) Sample(skin,skin.sharedMesh,root.worldToLocalMatrix,m,l,r,null);
                else if(!BareFromPose(skin,root,m,l,r))
                { detail="无法读取双脚姿态网格，保留原高度";return false; }
            }
            catch(UnityException) { detail="无法采样身体网格，保留原高度";return false; }
            finally { UnityEngine.Object.Destroy(m); }
            if(!l.Read() || !r.Read()) { detail="双脚支撑点不足，保留原高度";return false; }
            if(supportSide==IdleSupport.Both && IdleSupport.ForePads(l.ballY,l.Tilt,r.ballY,r.Tilt))
            {
                temporary=true;
                height=Math.Min(l.ballY,r.ballY);
                detail="待机双前掌";
                return true;
            }
            if(supportSide==1 || supportSide==-1)
            {
                temporary=true;
                var support=supportSide<0?l:r;
                height=support.Floor;
                detail="待机承重脚";
                return IdleSupport.Pad(height,support.Tilt,supportSide<0?r.Floor:l.Floor);
            }
            if(incline)
            {
                // Designer-set plantar flexion on two bare feet. Preserve the
                // original foot rotations and only close a gap at the forefoot.
                height=Math.Min(l.ballY,r.ballY);
                if(height<-.002f || height>.065f || Math.Abs(l.ballY-r.ballY)>.004f ||
                   l.Tilt<.016f || r.Tilt<.016f || l.Tilt>.100f || r.Tilt>.100f ||
                   Math.Abs(l.Tilt-r.Tilt)>.006f)
                { detail="前掌支撑不对称或超出范围，保留原高度";return false; }
                detail="（保留踮脚角度，双侧前掌接地）";
                return true;
            }
            if(tilted && basicMaker)
            {
                height=Math.Min(l.ballY,r.ballY);
                detail="按双侧前掌测量";
                return Mathf.Abs(l.ballY-r.ballY)<.006f && l.heelY>height-.002f && r.heelY>height-.002f;
            }
            if(Math.Abs(l.Floor-r.Floor)>.010f || Math.Abs(l.Tilt)>.016f || Math.Abs(r.Tilt)>.016f)
            { detail="双脚高差或倾斜过大，保留原高度";return false; }
            height=Math.Min(l.Floor,r.Floor);
            // Deep ground penetration is possible on short-leg cards. Accept
            // only two nearly level, equally submerged feet. For elevated
            // map poses the caller must also confirm a stable idle sample.
            bool sunken=height<-.065f && height>=-.18f && Math.Abs(l.Floor-r.Floor)<.006f &&
                         Math.Abs(l.Tilt)<.012f && Math.Abs(r.Tilt)<.012f;
            bool elevated=height>.065f && (basicMaker?height<=.24f:mapIdle && height<=FlagRule.MapElevationLimit) &&
                Math.Abs(l.Floor-r.Floor)<.006f && Math.Abs(l.Tilt)<.012f && Math.Abs(r.Tilt)<.012f;
            if(Math.Abs(height)>.065f && !sunken && !elevated)
            {
                detail=string.Format("偏差 {0:0.0} mm 超出双脚校准范围，保留原高度",height*1000);
                return false;
            }
            detail=sunken?"（双脚深陷）":elevated?"（双脚悬空）":fromPose?"（按姿态网格）":"";
            return true;
        }
        static float Pitch(Matrix4x4 rootFromWorld,Transform toe)
        {
            Vector3 forward=rootFromWorld.MultiplyVector(toe.forward).normalized;
            return Mathf.Asin(Mathf.Clamp(forward.y,-1f,1f))*Mathf.Rad2Deg;
        }

        internal static bool Measure(GameObject shoe,Transform root,out float rear,out float front)
        {
            float unused;
            return Measure(shoe,root,out rear,out front,out unused);
        }
        internal static bool Measure(GameObject shoe,Transform root,out float rear,out float front,out float excess)
        {
            float lowest;
            return Measure(shoe,root,out rear,out front,out excess,out lowest);
        }
        internal static bool Measure(GameObject shoe,Transform root,out float rear,out float front,out float excess,out float lowest)
        {
            bool extended;
            return Measure(shoe,root,out rear,out front,out excess,out lowest,out extended);
        }
        static bool FinishMeasure(Foot left,Foot right,Patch all,bool checkSole,bool steep,
                                  out float rear,out float front,out float excess,out float lowest,out bool extended,out bool rigidToe,int support=0)
        {
            extended=rigidToe=false;
            rear=front=excess=lowest=0;
            bool widePair=left.tread.Present && right.tread.Present && !left.trimmed && !right.trimmed;
            bool l=left.Read(widePair),rOk=right.Read(widePair);
            if(!l && !rOk) return false;
            // Only the live Maker pass knows which leg carries the actor.
            // A missing support mesh must never select the raised shoe.
            if(support==MakerSupport.Both && (!l || !rOk || Math.Abs(left.Floor-right.Floor)>.012f ||
               Math.Abs(left.Tilt-right.Tilt)>.005f))return false;
            if(support==MakerSupport.Left || support==MakerSupport.Right)
            {
                bool useLeft=support==MakerSupport.Left;
                if(!(useLeft?l:rOk))return false;
                Foot planted=useLeft?left:right;
                if(l && rOk && planted.Floor>(useLeft?right:left).Floor+.002f)return false;
                l=useLeft;rOk=!useLeft;
            }
            float lh,lf,rh,rf;
            // On thick sandals the first ground contact of the forefoot can
            // fall into the arch gap. Require bilateral support near the sole.
            if(l && rOk && left.Platform(out lf) && right.Platform(out rf) &&
               Math.Abs(lf-rf)<.008f && Math.Abs(lf-left.ballY)<.015f && Math.Abs(rf-right.ballY)<.015f)
            {
                left.ballY=Math.Min(left.ballY,lf);
                right.ballY=Math.Min(right.ballY,rf);
            }
            if(l && rOk && left.Outer(out lh,out lf) && right.Outer(out rh,out rf) &&
               Math.Abs(lh-rh)<.015f && Math.Abs(lf-rf)<.015f)
            {
                extended=true;
                left.heelY=Math.Min(left.heelY,lh);left.ballY=Math.Min(left.ballY,lf);
                right.heelY=Math.Min(right.heelY,rh);right.ballY=Math.Min(right.ballY,rf);
            }
            else if(l && rOk && left.RearEdge(out lh) && right.RearEdge(out rh) &&
                    Math.Abs(lh-rh)<.005f && Math.Abs(left.ballY-right.ballY)<.005f)
            {
                // A rear projection does not require a matching elongated toe.
                // Demand bilateral evidence and use the long-lever gain.
                extended=true;
                left.heelY=lh;right.heelY=rh;
            }
            // With two planted feet, large opposing corrections are ambiguous.
            // A lifted foot is excluded rather than averaged into the contact.
            if(l && rOk && Math.Abs(left.Floor-right.Floor)<.012f &&
               Math.Abs(left.Tilt-right.Tilt)>.008f) return false;
            // Very long opposing tips may not use standard toe weights.
            // Require agreement at both ends of both feet.
            if(l && rOk && Sole.LongEnds.Pair(left.longEnds,right.longEnds,left.Floor,right.Floor,out lh,out lf))
            {
                rear=lh;front=lf;lowest=Math.Min(rear,front);extended=true;
                float y;
                if(all.TryHeight(out y))lowest=Math.Min(y,lowest);
                return true;
            }
            Foot chosen=l && (!rOk || left.Floor<=right.Floor)?left:right;
            rigidToe=chosen.rigidToe && (!l || !rOk || left.rigidToe==right.rigidToe);
            rear=chosen.heelY;
            front=chosen.ballY;
            if(!all.TryHeight(out lowest)) lowest=Math.Min(rear,front);
            excess=chosen.ToeExcess(false);
            if(l && rOk)
            {
                checkSole=checkSole && !extended && Math.Abs(left.Floor-right.Floor)<.012f;
                excess=Math.Min(left.ToeExcess(checkSole,steep),right.ToeExcess(checkSole,steep));
            }
            return true;
        }
        internal static bool Measure(GameObject shoe,Transform root,out float rear,out float front,out float excess,out float lowest,out bool extended,bool checkSole=false,bool steep=false)
        {
            bool rigidToe;
            return Measure(shoe,root,out rear,out front,out excess,out lowest,out extended,out rigidToe,checkSole,steep);
        }
        internal static bool Measure(GameObject shoe,Transform root,out float rear,out float front,out float excess,out float lowest,out bool extended,out bool rigidToe,bool checkSole=false,bool steep=false,bool deep=false)
        {
            bool pitchSupport,trimmed;
            return Measure(shoe,root,out rear,out front,out excess,out lowest,out extended,out rigidToe,checkSole,steep,deep,out pitchSupport,out trimmed);
        }
        internal enum ContactMode { Sole, BareBall, Decoration, Wedge }
        internal static bool Measure(GameObject shoe,Transform root,out float rear,out float front,out float excess,out float lowest,out bool extended,out bool rigidToe,bool checkSole,bool steep,bool deep,out bool pitchSupport,out bool trimmed)
        {
            ContactMode ignored;float unused;
            return Measure(shoe,root,out rear,out front,out excess,out lowest,out extended,out rigidToe,checkSole,steep,deep,out pitchSupport,out trimmed,false,out ignored,out unused);
        }
        internal static bool Measure(GameObject shoe,Transform root,out float rear,out float front,out float excess,out float lowest,out bool extended,out bool rigidToe,bool checkSole,bool steep,bool deep,out bool pitchSupport,out bool trimmed,bool allowSkin,out ContactMode mode,out float pitch,int support=0)
        {
            pitch=0;
            mode=ContactMode.Sole;
            trimmed=pitchSupport=extended=rigidToe=false;
            rear=front=excess=lowest=0;
            if(!shoe || !root || !shoe.activeInHierarchy) return false;
            var left=new Foot(deep);
            var right=new Foot(deep);
            var all=new Patch();
            Matrix4x4 rootFromWorld=root.worldToLocalMatrix;
            Mesh baked=new Mesh();
            try
            {
                int remaining=VertexBudget;
                foreach(var r in shoe.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if(!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    Mesh m=r.sharedMesh;
                    if(!m || m.vertexCount<3) continue;
                    remaining-=m.vertexCount;
                    if(remaining<0) return false;
                    if(m.isReadable) Sample(r,m,rootFromWorld,baked,left,right,all);
                    else SampleBaked(r,rootFromWorld,baked,left,right,all);
                }
                if(allowSkin && !deep && !left.trimmed && !right.trimmed)
                {
                    float ly,ry,min;
                    bool ornament=(left.bound==0 && right.DorsalOnly) || (right.bound==0 && left.DorsalOnly);
                    bool rearOnly=left.RearOnly(out ly) & right.RearOnly(out ry);
                    if((ornament || (rearOnly && Math.Abs(ly-ry)<.004f)) && all.TryHeight(out min,true))
                    {
                        var owner=shoe.GetComponentInParent<ChaControl>();
                        var body=owner?owner.rendBody as SkinnedMeshRenderer:null;
                        string detail;float skinY;
                        if(ornament)
                        {
                            mode=ContactMode.Decoration;
                            // One upper cannot define a sole for both feet.
                            // Even while IK is settling, never use its strap
                            // to drive both feet through the floor.
                            if(!Bare(body,root,out skinY,out detail,true))return false;
                            rear=front=lowest=skinY;
                            return true;
                        }
                        if(rearOnly && Math.Abs(min-Math.Min(ly,ry))<.003f &&
                           Bare(body,root,out skinY,out detail,true,true) && Math.Abs(skinY-min)<.115f)
                        {
                            mode=ContactMode.BareBall;
                            rear=min;front=skinY;lowest=Math.Min(min,skinY);
                            return true;
                        }
                    }
                }
                // Short soles can expose the ball. Keep the usual closed
                // shoe path free of additional body bakes.
                if(left.Short && right.Short)
                {
                    var c=shoe.GetComponentInParent<ChaControl>();
                    var skin=c?c.rendBody as SkinnedMeshRenderer:null;
                    if(skin && skin.sharedMesh && skin.sharedMesh.vertexCount<=150000)
                    {
                        var l=new Foot();var r=new Foot();
                        baked.Clear();
                        if(skin.sharedMesh.isReadable)Sample(skin,skin.sharedMesh,rootFromWorld,baked,l,r,null);
                        else BareFromPose(skin,root,baked,l,r);
                        if(l.Read() && r.Read() && Math.Abs(l.ballY-r.ballY)<.012f)
                        { left.Exposed(l.ballY);right.Exposed(r.ballY); }
                    }
                }
            }
            finally { UnityEngine.Object.Destroy(baked); }
            bool ok=FinishMeasure(left,right,all,checkSole,steep,out rear,out front,out excess,out lowest,out extended,out rigidToe,support);
            trimmed=left.trimmed || right.trimmed;
            pitchSupport=ok && ((left.trimmed && right.trimmed) || (left.splitBed && right.splitBed));
            float a,b,lh,rh,lf,rf;
            if(ok && allowSkin && !extended && !deep && !pitchSupport && !trimmed && !rigidToe &&
               left.wedge.Read(out a,out lh,out lf) && right.wedge.Read(out b,out rh,out rf) &&
               Math.Abs(a-b)<1 && Math.Abs(lh-rh)<.004f && Math.Abs(lf-rf)<.004f)
            {
                mode=ContactMode.Wedge;
                pitch=(a+b)*.5f;
                rear=Math.Min(lh,rh);front=Math.Min(lf,rf);excess=0;
            }
            return ok;
        }

        // Pose-independent virtual standing measurement built directly from
        // bindposes and Stiletto (angle, toe). Gives Map, ADV, and Free-H
        // sub-millimetre sole refinement and Toe curl without Maker contact.
        internal static bool MeasureVirtual(SkinnedMeshRenderer[] rs,float angle,float toe,
                                            out float rear,out float front,out float excess,out float lowest,out bool extended,
                                            bool checkSole=false,bool steep=false)
        {
            bool rigidToe;
            return MeasureVirtual(rs,angle,toe,out rear,out front,out excess,out lowest,out extended,out rigidToe,checkSole,steep);
        }
        internal static bool MeasureVirtual(SkinnedMeshRenderer[] rs,float angle,float toe,
                                            out float rear,out float front,out float excess,out float lowest,out bool extended,out bool rigidToe,
                                            bool checkSole=false,bool steep=false,bool deep=false)
        {
            bool pitchSupport,trimmed;
            return MeasureVirtual(rs,angle,toe,out rear,out front,out excess,out lowest,out extended,out rigidToe,checkSole,steep,deep,out pitchSupport,out trimmed);
        }
        internal static bool MeasureVirtual(SkinnedMeshRenderer[] rs,float angle,float toe,
                                            out float rear,out float front,out float excess,out float lowest,out bool extended,out bool rigidToe,
                                            bool checkSole,bool steep,bool deep,out bool pitchSupport,out bool trimmed,float footScaleZ=1f)
        {
            trimmed=pitchSupport=extended=rigidToe=false;
            rear=front=excess=lowest=0;
            if(rs==null || rs.Length==0) return false;
            var left=new Foot(deep);
            var right=new Foot(deep);
            var all=new Patch();
            left.up=right.up=-toe;
            Quaternion rotFoot=Quaternion.Euler(angle,0f,0f);
            Quaternion rotToes=Quaternion.Euler(toe-angle,0f,0f);
            // Match MakerPreview's foot scale before rotating the foot and its
            // toe pivot. A parent-space Z offset does not change standing Y.
            Matrix4x4 mFoot=Matrix4x4.TRS(Vector3.zero,rotFoot,new Vector3(1f,1f,footScaleZ));
            int remaining=VertexBudget;
            foreach(var r in rs)
            {
                if(!r || !r.enabled) continue;
                Mesh m=r.sharedMesh;
                if(!m || !m.isReadable || m.vertexCount<3) continue;
                remaining-=m.vertexCount;
                if(remaining<0) return false;
                Transform[] bones=r.bones;
                Matrix4x4[] bind=m.bindposes;
                int lf=-1,lt=-1,rf=-1,rt=-1;
                for(int i=0;i<Math.Min(bones.Length,bind.Length);i++)
                {
                    if(!bones[i]) continue;
                    switch(bones[i].name)
                    {
                        case "cf_j_foot_L": lf=i;break;
                        case "cf_j_toes_L": lt=i;break;
                        case "cf_j_foot_R": rf=i;break;
                        case "cf_j_toes_R": rt=i;break;
                    }
                }
                if(lf<0 && lt<0 && rf<0 && rt<0) continue;
                BoneWeight[] weights=m.boneWeights;
                Vector3[] flat=m.vertices;
                if(weights.Length!=m.vertexCount || flat.Length!=weights.Length) continue;
                bool plate=RearPlate.Mounted(r);
                bool[] cut=deep?null:CutHeel(r,m,flat,weights,bind,lf,rf);
                if(cut!=null)left.trimmed=right.trimmed=true;
                Vector3 pivotL=lf>=0 && lt>=0 ? bind[lf].MultiplyPoint3x4(bind[lt].inverse.MultiplyPoint3x4(Vector3.zero)) : new Vector3(0f,-.0074f,.107f);
                if(!(pivotL.z>.060f && pivotL.z<.15f && Mathf.Abs(pivotL.y)<.04f)) pivotL=new Vector3(0f,-.0074f,.107f);
                Vector3 pivotR=rf>=0 && rt>=0 ? bind[rf].MultiplyPoint3x4(bind[rt].inverse.MultiplyPoint3x4(Vector3.zero)) : new Vector3(0f,-.0074f,.107f);
                if(!(pivotR.z>.060f && pivotR.z<.15f && Mathf.Abs(pivotR.y)<.04f)) pivotR=new Vector3(0f,-.0074f,.107f);
                Matrix4x4 mToesL=mFoot*Matrix4x4.TRS(pivotL,rotToes,Vector3.one);
                Matrix4x4 mToesR=mFoot*Matrix4x4.TRS(pivotR,rotToes,Vector3.one);
                for(int i=0;i<flat.Length;i++)
                {
                    if(cut!=null && cut[i])continue;
                    BoneWeight w=weights[i];
                    float wlF=Weight(w,lf),wlT=Weight(w,lt),wrF=Weight(w,rf),wrT=Weight(w,rt);
                    float l=wlF+wlT,rr=wrF+wrT;
                    bool onLeft=l>rr;
                    float total=onLeft?l:rr;
                    if(!(total>=.45f && Math.Abs(l-rr)>.15f)) continue;
                    int foot=onLeft?lf:rf,toes=onLeft?lt:rt;
                    float wf=(onLeft?wlF:wrF)/total,wt=(onLeft?wlT:wrT)/total;
                    Matrix4x4 mToes=onLeft?mToesL:mToesR;
                    float y;
                    if(foot>=0 && toes>=0)
                    {
                        float yf=mFoot.MultiplyPoint3x4(bind[foot].MultiplyPoint3x4(flat[i])).y;
                        float yt=mToes.MultiplyPoint3x4(bind[toes].MultiplyPoint3x4(flat[i])).y;
                        y=yf*wf+yt*wt;
                    }
                    else if(foot>=0) y=mFoot.MultiplyPoint3x4(bind[foot].MultiplyPoint3x4(flat[i])).y;
                    else y=mToes.MultiplyPoint3x4(bind[toes].MultiplyPoint3x4(flat[i])).y;
                    int index=foot>=0?foot:toes;
                    Vector3 p=bind[index].MultiplyPoint3x4(flat[i]);
                    float zFoot=p.z+(foot<0?.107f:0f);
                    if(Math.Abs(p.x)<.085f && zFoot>=-.075f && zFoot<=.205f) all.Add(y);
                    Foot part=onLeft?left:right;
                    if(plate){part.MountedPad(p,y);continue;}
                    float rawToeW=onLeft?wlT:wrT;
                    if(foot>=0 && total>.8f) part.SampleOuter(p,y,rawToeW);
                    part.Add(p,y,foot<0,rawToeW);
                    if(Math.Abs(p.x)<.060f) part.Toe(zFoot,rawToeW,y);
                }
            }
            if(left.Short && right.Short)
            {
                // The standing toe pad is about 11 mm below the KK toe pivot.
                // Its counter-rotation cancels the ankle pitch in neutral pose.
                float toePad=mFoot.MultiplyPoint3x4(new Vector3(0,-.0074f,.107f)).y-.011f;
                left.Exposed(toePad);right.Exposed(toePad);
            }
            bool ok=FinishMeasure(left,right,all,checkSole,steep,out rear,out front,out excess,out lowest,out extended,out rigidToe);
            trimmed=left.trimmed || right.trimmed;
            pitchSupport=ok && ((left.trimmed && right.trimmed) || (left.splitBed && right.splitBed));
            return ok;
        }
    }
}
