using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKAutoFit
{
    // Straightens tilted stiletto posts and un-pre-tilted rigid block heels on
    // a runtime mesh copy, never touching card data or source assets.
    internal sealed class HeelPost
    {
        SkinnedMeshRenderer renderer;
        Mesh original,copy;
        internal bool Ready { get { return renderer && copy && original; } }
        // A regenerated swept heel is only valid while both matching toe plates are shown.
        internal bool RequiresToePlate { get; private set; }
        internal string Status="";
        bool tried,measured;
        internal void Clear()
        {
            Display(false);
            if(copy)UnityEngine.Object.Destroy(copy);
            copy=original=null;renderer=null;Status="";tried=measured=RequiresToePlate=false;
        }
        internal void Display(bool show)
        {
            if(!Ready)return;
            if(show && renderer.sharedMesh==original)Outfit.Assign(renderer,copy);
            else if(!show && renderer.sharedMesh==copy)Outfit.Assign(renderer,original);
        }
        static float Weight(BoneWeight w,int b)
        {
            if(b<0) return 0f;
            float s=0f;
            if(w.boneIndex0==b) s+=w.weight0;
            if(w.boneIndex1==b) s+=w.weight1;
            if(w.boneIndex2==b) s+=w.weight2;
            if(w.boneIndex3==b) s+=w.weight3;
            return s;
        }
        static float Smooth(float edge0,float edge1,float x)
        {
            if(Mathf.Abs(edge1-edge0)<1e-6f) return x>=edge1?1f:0f;
            float t=Mathf.Clamp01((x-edge0)/(edge1-edge0));
            return t*t*(3f-2f*t);
        }
        sealed class Strip
        {
            internal readonly List<int> cap=new List<int>();
            internal float shift,width;
            internal Vector3 delta;
            internal bool Read(int foot,Matrix4x4 toRoot,Vector3 forward,Vector3[] v,BoneWeight[] weights,int[] indices)
            {
                if(foot<0)return false;
                float low=float.MaxValue;
                for(int i=0;i<v.Length;i++)
                    if(Weight(weights[i],foot)>=.95f)
                        low=Mathf.Min(low,toRoot.MultiplyPoint3x4(v[i]).y);
                if(!(Mathf.Abs(low)<.004f))return false;
                Vector3 right=Vector3.Cross(Vector3.up,forward);
                bool[] bottom=new bool[v.Length];
                Vector3 lo=Vector3.one*10,hi=-lo;
                for(int i=0;i<v.Length;i++)
                {
                    if(Weight(weights[i],foot)<.95f)continue;
                    var w=toRoot.MultiplyPoint3x4(v[i]);
                    if(w.y>low+.009f)continue;
                    var p=new Vector3(Vector3.Dot(right,w),w.y,Vector3.Dot(forward,w));
                    bottom[i]=true;cap.Add(i);lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
                }
                width=hi.x-lo.x;
                if(cap.Count<5 || width<.003f || width>.024f || hi.z-lo.z>.024f)return false;
                var ends=new HashSet<int>();
                for(int i=0;i+2<indices.Length;i+=3)
                {
                    if(!bottom[indices[i]] && !bottom[indices[i+1]] && !bottom[indices[i+2]])continue;
                    for(int k=i;k<i+3;k++)if(!bottom[indices[k]])ends.Add(indices[k]);
                }
                if(ends.Count<4)return false;
                Vector3 topLo=Vector3.one*10,topHi=-topLo;
                foreach(int j in ends)
                {
                    if(Weight(weights[j],foot)<.9f)continue;
                    var w=toRoot.MultiplyPoint3x4(v[j]);
                    if(w.y-low<.025f || w.y-low>.125f)return false;
                    var p=new Vector3(Vector3.Dot(right,w),w.y,Vector3.Dot(forward,w));
                    topLo=Vector3.Min(topLo,p);topHi=Vector3.Max(topHi,p);
                }
                if(topHi.x-topLo.x>.045f || topHi.z-topLo.z>.05f)return false;
                float center=(hi.z+lo.z)*.5f;
                float height=(topHi.y+topLo.y)*.5f-low;
                // Aim just inside the post's footprint along the foot's own
                // horizontal axis, leaving vertical or forward-swept heels alone.
                float lean=(topHi.z+topLo.z)*.5f-center;
                if(!(lean>.003f && lean<height*.55f))return false;
                float inset=Mathf.Max(0,(topHi.z-topLo.z)-(hi.z-lo.z))*.32f;
                shift=Mathf.Min(lean+inset,Mathf.Min(.018f,height*.30f));
                delta=toRoot.inverse.MultiplyVector(forward*shift);
                return delta.sqrMagnitude<.0025f;
            }
        }

        // Detects an independent heel post or chunky block heel whose bottom
        // face was sculpted flat at 0 deg and therefore tilts forward-down once
        // the ankle pitches. Decouples bottom-face leveling (vertical shear)
        // from back-wall verticality alignment (horizontal shear) so block and
        // tapered heels sit flush on y=0 without ever over-leaning forward.
        sealed class Block
        {
            internal float fixDeg,width,span,zShift,levelSlope;
            internal float zMid,yTop,yRigid,lowHeel,zCut,snapY;
            internal Vector3 forward,anchor;
            internal Matrix4x4 invRoot;
            internal readonly List<int> indices=new List<int>();
            internal readonly List<float> weights=new List<float>();
            internal readonly List<float> hFracs=new List<float>();
            internal readonly List<float> rzList=new List<float>();

            const int Bins=80;
            const float BinStart=-.12f,BinStep=.004f;

            internal bool Read(int foot,int toes,int otherFoot,int otherToes,
                               Vector3 footForward,Vector3 footAnchor,Matrix4x4 toRoot,
                               Vector3[] posedRoot,BoneWeight[] bw,int[] tris,float ankleAngle,bool levelOnly)
            {
                if(foot<0) return false;
                forward=footForward;
                Vector3 right=Vector3.Cross(Vector3.up,forward);
                anchor=footAnchor;
                int n=posedRoot.Length;
                float[] rx=new float[n],rz=new float[n],wy=new float[n];
                byte[] kind=new byte[n]; // 1=onFoot, 2=pureHeelBone
                float[] binMin=new float[Bins];
                for(int b=0;b<Bins;b++) binMin[b]=float.MaxValue;
                lowHeel=float.MaxValue;
                float lowBall=float.MaxValue;
                int heelLowBin=-1,ballLowBin=-1;

                for(int i=0;i<n;i++)
                {
                    float wf=Weight(bw[i],foot),wt=Weight(bw[i],toes);
                    float wOther=Weight(bw[i],otherFoot)+Weight(bw[i],otherToes);
                    if(wf+wt<.50f || wOther>=.15f) continue;
                    Vector3 d=posedRoot[i]-anchor;
                    float x=Vector3.Dot(right,d),z=Vector3.Dot(forward,d),y=posedRoot[i].y;
                    rx[i]=x;rz[i]=z;wy[i]=y;
                    bool pure=wf>=.85f && wt<.10f;
                    kind[i]=(byte)(pure?2:1);
                    if(Mathf.Abs(x)>.078f || y>0.15f || y<-.03f) continue;
                    int bi=(int)Mathf.Floor((z-BinStart)/BinStep);
                    if(bi<0 || bi>=Bins)continue;
                    if(y<binMin[bi]) binMin[bi]=y;
                    if(pure && z<=.045f && y<lowHeel) { lowHeel=y;heelLowBin=bi; }
                    if(z>=.065f && y<lowBall) { lowBall=y;ballLowBin=bi; }
                }
                if(heelLowBin<0 || ballLowBin<0 || Mathf.Abs(lowHeel)>.008f || Mathf.Abs(lowBall)>.010f) return false;
                // Find the rearmost grounded forefoot bin to bound the arch span.
                int frontStart=ballLowBin;
                for(int b=ballLowBin;b>=heelLowBin+4;b--)
                    if(binMin[b]<lowBall+.008f) frontStart=b;
                    else if(binMin[b]<1f && binMin[b]>lowBall+.015f) break;
                if(frontStart<=heelLowBin+5) return false;

                // A small heel has a lower arch. Require a gap with no grounded
                // vertices as well as a measurable slope on its contact face.
                float archY=0f;
                int archBin=-1;
                for(int b=heelLowBin+1;b<frontStart;b++)
                    if(binMin[b]<1f && binMin[b]>archY) { archY=binMin[b];archBin=b; }
                if(archBin<0 || archY<lowHeel+.012f) return false;

                // Locate the front edge of the heel column where underside climbs into arch.
                float climbGate=lowHeel+Mathf.Min(.018f,(archY-lowHeel)*.45f);
                int cutBin=heelLowBin;
                for(int b=heelLowBin;b<frontStart;b++)
                {
                    if(binMin[b]<climbGate) cutBin=b;
                    else if(b>heelLowBin) break;
                }
                zCut=BinStart+(cutBin+1)*BinStep;
                float frontZ=BinStart+frontStart*BinStep;
                if(zCut>frontZ-.010f || (archY<lowHeel+.026f && zCut>frontZ-.022f)) return false;

                // Measure ONLY the lowest 40% of the heel height (max 16 mm) so
                // the sloping underside of the arch can never pollute the bottom normal.
                float maxBotY=lowHeel+Mathf.Clamp((archY-lowHeel)*.40f,.009f,.016f);
                float sumNy=0f,sumNz=0f,totalArea=0f;
                int faces=0;
                float bxLo=10f,bxHi=-10f,bzLo=10f,bzHi=-10f;
                var botVerts=new HashSet<int>();
                for(int i=0;i+2<tris.Length;i+=3)
                {
                    int a=tris[i],b=tris[i+1],c=tris[i+2];
                    if(kind[a]!=2 || kind[b]!=2 || kind[c]!=2) continue;
                    if(rz[a]>zCut+.004f || rz[b]>zCut+.004f || rz[c]>zCut+.004f) continue;
                    if(wy[a]>maxBotY || wy[b]>maxBotY || wy[c]>maxBotY) continue;
                    Vector3 cr=Vector3.Cross(posedRoot[b]-posedRoot[a],posedRoot[c]-posedRoot[a]);
                    float area=cr.magnitude;
                    if(area<1e-8f) continue;
                    Vector3 un=cr/area;
                    if(un.y>-.62f) continue;
                    float nz=Vector3.Dot(un,forward);
                    sumNy+=un.y*area;
                    sumNz+=nz*area;
                    totalArea+=area;
                    faces++;
                    botVerts.Add(a);botVerts.Add(b);botVerts.Add(c);
                }
                bool tiltedBottom=false;
                if(totalArea>=.000010f && botVerts.Count>=3)
                {
                    float meanLen=Mathf.Sqrt(sumNy*sumNy+sumNz*sumNz);
                    if(meanLen/totalArea>=.85f)
                    {
                        foreach(int vi in botVerts)
                        {
                            if(rx[vi]<bxLo) bxLo=rx[vi];
                            if(rx[vi]>bxHi) bxHi=rx[vi];
                            if(rz[vi]<bzLo) bzLo=rz[vi];
                            if(rz[vi]>bzHi) bzHi=rz[vi];
                        }
                        width=bxHi-bxLo;
                        span=bzHi-bzLo;
                        float alphaDeg=Mathf.Atan2(-sumNz,-sumNy)*Mathf.Rad2Deg;
                        if(width>=.003f && width<=.070f && span>=.005f && span<=.065f &&
                           alphaDeg>=5.0f && alphaDeg<=ankleAngle+7f && alphaDeg<=26f)
                        {
                            // Compare the centroids of the two end bands. A
                            // rounded edge or one seam vertex is not a plane.
                            float backY=0,frontY=0,backZ=0,frontSumZ=0;
                            int backCount=0,frontCount=0;
                            float zBackCut=bzLo+span*.30f,zFrontCut=bzHi-span*.30f;
                            foreach(int vi in botVerts)
                            {
                                if(rz[vi]<=zBackCut) { backY+=wy[vi];backZ+=rz[vi];backCount++; }
                                if(rz[vi]>=zFrontCut) { frontY+=wy[vi];frontSumZ+=rz[vi];frontCount++; }
                            }
                            if(backCount>0 && frontCount>0)
                            {
                                float lift=backY/backCount-frontY/frontCount;
                                float run=frontSumZ/frontCount-backZ/backCount;
                                float envDeg=Mathf.Atan2(lift,Mathf.Max(.003f,run))*Mathf.Rad2Deg;
                                bool compact=faces>=6 && meanLen>=totalArea*.99f &&
                                    width>=.010f && span>=.010f && Mathf.Abs(envDeg-alphaDeg)<2f;
                                if(levelOnly && ((!compact && (width<.012f || span<.015f)) || totalArea<.000025f ||
                                   botVerts.Count<4 || Mathf.Abs(envDeg-alphaDeg)>4f))return false;
                                if(lift>=.0010f && envDeg>=4.0f)
                                {
                                    fixDeg=Mathf.Clamp(Mathf.Min(alphaDeg,envDeg+2.5f),4.5f,Mathf.Min(ankleAngle+2f,24f));
                                    levelSlope=Mathf.Clamp(Mathf.Tan(fixDeg*Mathf.Deg2Rad),0f,.45f);
                                    zMid=(bzLo+bzHi)*.5f;
                                    tiltedBottom=true;
                                }
                            }
                        }
                    }
                }
                // A preset author may have deliberately swept the post.
                // Only flatten a measured block face, preserving its outline.
                if(levelOnly && !tiltedBottom)return false;

                // Measure back-wall & centerline lean across the heel column.
                float botBackZ=float.MaxValue,botFrontZ=-10f,botXLo=10f,botXHi=-10f;
                float topBackZ=float.MaxValue,topFrontZ=-10f;
                for(int i=0;i<n;i++)
                {
                    if(kind[i]!=2 || rz[i]>zCut+.004f) continue;
                    if(wy[i]<=lowHeel+.012f)
                    {
                        if(rz[i]<botBackZ) botBackZ=rz[i];
                        if(rz[i]>botFrontZ) botFrontZ=rz[i];
                        if(rx[i]<botXLo) botXLo=rx[i];
                        if(rx[i]>botXHi) botXHi=rx[i];
                    }
                    if(wy[i]>=archY-.012f && wy[i]<=archY+.008f)
                    {
                        if(rz[i]<topBackZ) topBackZ=rz[i];
                        if(rz[i]>topFrontZ) topFrontZ=rz[i];
                    }
                }
                float backLean=(botBackZ<1f && topBackZ<1f)?(topBackZ-botBackZ):0f;
                float postH=archY-lowHeel;

                // Multi-ring narrow stiletto fallback: straightens backward-leaning
                // posts (e.g. Chitose SSR2) even when Strip skips intermediate rings
                // or the tip area is tiny.
                if(!tiltedBottom)
                {
                    float bwTip=botXHi-botXLo,bzTip=botFrontZ-botBackZ;
                    float ctrLean=(botBackZ<1f && topBackZ<1f)?((topBackZ+topFrontZ)*.5f-(botBackZ+botFrontZ)*.5f):0f;
                    float leanDeg=Mathf.Atan2(backLean,Mathf.Max(.020f,postH))*Mathf.Rad2Deg;
                    if(!(postH>=.030f && bwTip>=.002f && bwTip<=.024f && bzTip>=.002f && bzTip<=.024f &&
                         backLean>=.005f && ctrLean>=.006f && leanDeg>=6.5f && leanDeg<=32f))
                        return false;
                    width=bwTip;span=bzTip;
                    fixDeg=leanDeg;
                    levelSlope=0f;
                    zMid=(botBackZ+botFrontZ)*.5f;
                    zShift=Mathf.Min(backLean,Mathf.Min(.020f,postH*.34f));
                }
                else if(!levelOnly)
                {
                    zShift=backLean>.003f?Mathf.Min(backLean,.018f):0f;
                    if(span>=.020f && width>=.020f && ankleAngle<19f)
                        zShift=-Mathf.Min(.008f,Mathf.Min(postH,.030f)*levelSlope);
                }

                // Hinge smoothly at arch seat height so the upper has zero seam cracks.
                yTop=Mathf.Clamp(archY+.010f,lowHeel+.028f,lowHeel+.115f);
                if(levelOnly)yTop=Mathf.Min(yTop,lowHeel+Mathf.Clamp(Mathf.Max(width,span)*.8f,.028f,.045f));
                yRigid=Mathf.Max(lowHeel+.018f,yTop-.016f);
                // The blend starts past the last supported triangle so its
                // front edge and any coincident seam copies stay coplanar.
                float rigidZ=tiltedBottom?Mathf.Max(zCut-.002f,bzHi):zCut-.002f;
                float fadeZ=Mathf.Max(zCut+.010f,rigidZ+.006f);

                float heightSpan=Mathf.Max(.020f,yTop-lowHeel);
                float minLeveledY=float.MaxValue;
                for(int i=0;i<n;i++)
                {
                    if(kind[i]!=2) continue;
                    if(wy[i]>=yTop || rz[i]>=fadeZ) continue;
                    float blend=Smooth(fadeZ,rigidZ,rz[i]);
                    float wv=Smooth(yTop,yRigid,wy[i])*blend;
                    if(wv<=.001f) continue;
                    float hf=Mathf.Clamp01((yTop-wy[i])/heightSpan)*blend;
                    indices.Add(i);
                    weights.Add(wv);
                    hFracs.Add(hf);
                    rzList.Add(rz[i]);
                    if(wv>.85f)
                    {
                        float y2=wy[i]+(rz[i]-zMid)*levelSlope*wv;
                        if(y2<minLeveledY) minLeveledY=y2;
                    }
                }
                if(indices.Count<6 || minLeveledY>1f) return false;
                snapY=Mathf.Clamp(-minLeveledY,-.012f,.012f);
                invRoot=toRoot.inverse;
                return true;
            }

            internal void Apply(Vector3[] verts,Vector3[] normals)
            {
                Vector3 rightAxis=Vector3.Cross(Vector3.up,forward);
                bool hasNormals=normals!=null && normals.Length==verts.Length;
                for(int k=0;k<indices.Count;k++)
                {
                    int i=indices[k];
                    float w=weights[k];
                    float dz=zShift*hFracs[k];
                    float dy=(rzList[k]-zMid)*levelSlope*w+snapY*w;
                    Vector3 dRoot=forward*dz+Vector3.up*dy;
                    verts[i]+=invRoot.MultiplyVector(dRoot);
                    if(hasNormals && w>.15f)
                    {
                        Quaternion q=Quaternion.AngleAxis(-fixDeg*w,rightAxis);
                        Vector3 nRoot=invRoot.inverse.MultiplyVector(normals[i]);
                        Vector3 nRot=invRoot.MultiplyVector(q*nRoot);
                        if(nRot.sqrMagnitude>1e-8f) normals[i]=nRot.normalized;
                    }
                }
            }
        }

        // A projecting ornament behind a block heel can be the only thing
        // touching the floor. Require a planar heel cap suspended above it,
        // with an empty gap between the two near the ground, on BOTH feet.
        sealed class RaisedCap
        {
            internal float height,span,width;
            readonly List<int> cap=new List<int>(),detail=new List<int>();
            internal bool Read(int foot,Vector3 origin,Vector3 forward,Vector3[] posed,BoneWeight[] weights,int[] triangles)
            {
                float low=1f,last=-1f;
                Vector3 across=Vector3.Cross(Vector3.up,forward);
                for(int j=0;j<posed.Length;j++)
                {
                    if(posed[j].y>.002f || Weight(weights[j],foot)<.995f)continue;
                    float z=Vector3.Dot(posed[j]-origin,forward);
                    last=Mathf.Max(last,z);low=Mathf.Min(low,posed[j].y);
                    detail.Add(j);
                }
                if(detail.Count<3 || last>-.043f || last<-.098f || low<-.005f)return false;
                float x0=1f,x1=-1f,z0=1f,z1=-1f,y0=1f,y1=-1f;
                for(int j=0;j<posed.Length;j++)
                {
                    if(posed[j].y>.016f || Weight(weights[j],foot)<.995f)continue;
                    Vector3 d=posed[j]-origin;
                    float z=Vector3.Dot(d,forward);
                    if(z<last+.014f || z>.014f)continue;
                    float x=Vector3.Dot(d,across);
                    x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);
                    z0=Mathf.Min(z0,z);z1=Mathf.Max(z1,z);
                    y0=Mathf.Min(y0,posed[j].y);y1=Mathf.Max(y1,posed[j].y);
                    cap.Add(j);
                }
                span=z1-z0;width=x1-x0;height=y1;
                if(cap.Count<5 || cap.Count>128 || span<.016f || span>.045f ||
                   width<.007f || width>.044f || y0<.003f || y1-y0>.009f || z0>-.014f)return false;
                bool[] inCap=new bool[posed.Length];
                foreach(int j in cap)
                {
                    float t=(Vector3.Dot(posed[j]-origin,forward)-z0)/span;
                    if(Mathf.Abs(posed[j].y-Mathf.Lerp(y0,y1,t))>.0016f)return false;
                    inCap[j]=true;
                }
                float area=0f;
                for(int i=0;i+2<triangles.Length;i+=3)
                {
                    int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                    if(inCap[a] && inCap[b] && inCap[c])
                        area+=.5f*Mathf.Abs(Vector3.Cross(posed[b]-posed[a],posed[c]-posed[a]).y);
                }
                return area>width*span*.3f;
            }
            internal void Apply(Vector3[] v,Vector3[] posed,Matrix4x4 map)
            {
                var up=map.inverse.MultiplyVector(Vector3.up);
                foreach(int j in cap)v[j]-=up*posed[j].y;
                foreach(int j in detail)if(posed[j].y<0f)v[j]-=up*posed[j].y;
            }
        }

        // Two degenerate cases have no ordinary block heel. A toe-mounted
        // platform leaves just a thin, strongly swept original stem below
        // the arch. Some tall stems are pulled into a hook by toe weights.
        // Work in a disposable mesh, after both contacts have converged.
        sealed class Stem
        {
            internal float depth,tip,seat,reach;
            readonly List<int> lower=new List<int>();
            int foot;
            Matrix4x4 map;
            Vector3 axis;
            float minRigid;
            internal bool Read(int f,int t,Matrix4x4 matrix,Vector3 forward,Vector3 anchor,
                Vector3[] verts,Vector3[] posed,BoneWeight[] weights,bool plate)
            {
                if(f<0 || t<0)return false;
                foot=f;map=matrix;axis=forward;
                float z0=1f,z1=-1f,x0=1f,x1=-1f,low=1f,toe=0f,ball=1f;
                Vector3 across=Vector3.Cross(Vector3.up,axis);
                int count=0;
                minRigid=1f;
                for(int j=0;j<verts.Length;j++)
                {
                    float wf=Weight(weights[j],f),wt=Weight(weights[j],t);
                    if(wf+wt<.985f)continue;
                    float y=posed[j].y;
                    var d=posed[j]-anchor;
                    float z=Vector3.Dot(d,axis);
                    if(z>.020f && wt>.6f)ball=Mathf.Min(ball,y);
                    if(y>.009f || wf<.65f || (!plate && z>.002f))continue;
                    float x=Vector3.Dot(d,across);
                    z0=Mathf.Min(z0,z);z1=Mathf.Max(z1,z);
                    x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);
                    toe=Mathf.Max(toe,wt);low=Mathf.Min(low,y);
                    count++;
                }
                if(count<6 || Mathf.Abs(low)>.004f || z1-z0>.022f ||
                   x1-x0<.0015f || x1-x0>.016f)return false;
                tip=(z0+z1)*.5f;
                if(plate)
                {
                    if(tip<.031f || tip>.090f || ball<.035f || ball>.16f)return false;
                }
                else if(tip<-.046f || tip>.001f || toe<.105f || Mathf.Abs(ball)>.005f)return false;
                float h=1f;
                for(int j=0;j<verts.Length;j++)
                {
                    float wf=Weight(weights[j],f),wt=Weight(weights[j],t);
                    if(wf+wt<.985f || wf<.64f)continue;
                    float y=posed[j].y;
                    float z=Vector3.Dot(posed[j]-anchor,axis);
                    if(plate)
                    {
                        if(y<.014f)
                        {
                            if(Mathf.Abs(z-tip)>.014f)return false;
                            lower.Add(j);
                        }
                        else if(y<h){h=y;seat=z;}
                    }
                    else if(y<anchor.y*.59f && z<.002f)
                    {
                        if(Mathf.Abs(z-tip)>.026f)return false;
                        lower.Add(j);
                        minRigid=Mathf.Min(minRigid,map.MultiplyPoint3x4(verts[j]).y);
                        depth=Mathf.Max(depth,y);
                    }
                }
                if(plate)
                {
                    depth=h;
                    reach=tip-seat;
                    // There must be a distinct, empty section between the
                    // tip and its attachment. Never move a wedge or boot.
                    return h>.036f && h<.135f && Mathf.Abs(seat)<.032f &&
                        reach>.028f && reach<h*1.35f && lower.Count>=6;
                }
                if(lower.Count<16 || depth<=.025f || depth<anchor.y*.39f || Mathf.Abs(minRigid)>=.020f)return false;
                // Compare the continuous section height across the two feet.
                // A ring can fall either side of the cut as the stance settles.
                // Using the last vertex as the endpoint would move the blend
                // by a complete ring and reject otherwise identical posts.
                depth=anchor.y*.59f;
                return true;
            }

            // A coarse stiletto can have just one narrow ring between the
            // cap and the seat. Straightening the cap alone leaves a hard
            // corner. Require two distinct, rigid one-ring neighbourhoods
            // and a flared seat on both feet before rebuilding that strip.
            byte[] level;
            float shift,center;
            Matrix4x4 inverse;
            bool ReadSeat(Vector3[] posed,BoneWeight[] weights,int[] tris)
            {
                level=new byte[posed.Length];
                foreach(int i in lower)level[i]=1;
                Vector3 side=Vector3.Cross(Vector3.up,axis);
                Vector3 neck=Vector3.zero,size=Vector3.zero;
                float high=0;
                int boundary=0;
                for(int ring=1;ring<=2;ring++)
                {
                    for(int i=0;i<tris.Length;i+=3)
                    {
                        if(level[tris[i]]!=ring && level[tris[i+1]]!=ring && level[tris[i+2]]!=ring)continue;
                        for(int k=i;k<i+3;k++)if(level[tris[k]]==0)level[tris[k]]=(byte)(ring+1);
                    }
                    Vector3 lo=Vector3.one*10,hi=-lo;
                    int count=0;
                    for(int i=0;i<level.Length;i++)if(level[i]==ring+1)
                    {
                        if(Weight(weights[i],foot)<.97f)return false;
                        Vector3 p=posed[i];
                        Vector3 v=new Vector3(Vector3.Dot(p,side),p.y,Vector3.Dot(p,axis));
                        lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);count++;
                    }
                    if(count<6 || count>96)return false;
                    boundary+=count;
                    Vector3 span=hi-lo,mid=(lo+hi)*.5f;
                    if(ring==1)
                    {
                        if(Mathf.Abs(lo.y-depth)>.003f || span.y>.015f || span.x>.021f || span.z>.021f)return false;
                        high=hi.y;neck=mid;size=span;
                    }
                    else
                    {
                        if(lo.y<high+.006f || hi.y>depth+.065f || span.y>.016f ||
                           span.x<size.x*1.8f || span.z<size.z*1.8f || span.x>.073f || span.z>.078f ||
                           Mathf.Abs(mid.x-neck.x)>.008f || mid.z>neck.z-.007f || mid.z<neck.z-.034f)return false;
                        shift=Mathf.Max(-.018f,(mid.z-neck.z)*.65f);
                    }
                }
                // A single strip has roughly one triangle per boundary
                // vertex. Reject loose ends and excessive duplicate faces
                // before subdividing, keeping even damaged meshes bounded.
                int faces=0;
                var joined=new HashSet<int>();
                for(int i=0;i<tris.Length;i+=3)
                {
                    int a=tris[i],b=tris[i+1],c=tris[i+2];
                    if(level[a]<2 || level[b]<2 || level[c]<2 ||
                       (level[a]==level[b] && level[b]==level[c]))continue;
                    if(++faces>boundary*2)return false;
                    joined.Add(a);joined.Add(b);joined.Add(c);
                }
                if(joined.Count!=boundary || faces<boundary/2)return false;
                // The low point used by Read is on the rear of the ring.
                // Keep the shaft centred under its new neck, not that edge.
                center=neck.z;
                inverse=map.inverse;
                return true;
            }
            void AlignSeat(Vector3[] v,Vector3[] posed)
            {
                float bottom=0;
                foreach(int i in lower)bottom+=Vector3.Dot(posed[i],axis);
                float move=center+shift+depth*.02f-bottom/lower.Count;
                for(int i=0;i<level.Length;i++)
                {
                    if(level[i]==1)v[i]+=inverse.MultiplyVector(axis*move);
                    if(level[i]==2)v[i]+=inverse.MultiplyVector(axis*shift);
                }
            }

            sealed class Flare
            {
                const int Steps=6;
                readonly List<Vector3> v;
                readonly List<Vector2> uv;
                readonly List<Vector4> tangent;
                readonly List<BoneWeight> skin;
                readonly List<int> indices=new List<int>();
                readonly Dictionary<long,int> edges=new Dictionary<long,int>();
                internal Flare(Mesh m,Vector3[] verts,BoneWeight[] weights)
                {
                    v=new List<Vector3>(verts);uv=new List<Vector2>(m.uv);
                    tangent=new List<Vector4>(m.tangents);
                    skin=new List<BoneWeight>(weights);
                }
                // Sample the same shared edge once. Use a quarter ellipse
                // in the posed vertical plane, retaining the original rim.
                int Edge(Stem s,int a,int b,int k)
                {
                    if(k==Steps)return b;
                    if(s.level[a]==3){int j=a;a=b;b=j;k=Steps-k;}
                    long key=((long)a<<32)|((long)b<<8)|(uint)k;
                    int index;
                    if(edges.TryGetValue(key,out index))return index;
                    index=v.Count;edges.Add(key,index);
                    float u=(float)k/Steps,angle=u*Mathf.PI*.5f;
                    float radial=1-Mathf.Cos(angle),vertical=Mathf.Sin(angle);
                    Vector3 d=v[b]-v[a],up=s.inverse.MultiplyVector(Vector3.up*s.map.MultiplyVector(d).y);
                    v.Add(v[a]+d*radial+up*(vertical-radial));
                    uv.Add(Vector2.Lerp(uv[a],uv[b],u));
                    if(tangent.Count>0)tangent.Add(Vector4.Lerp(tangent[a],tangent[b],u));
                    skin.Add(new BoneWeight{boneIndex0=s.foot,weight0=1});
                    return index;
                }
                void Triangle(int a,int b,int c){indices.Add(a);indices.Add(b);indices.Add(c);}
                internal void Add(Stem l,Stem r,int a,int b,int c)
                {
                    Stem s=l.level[a]==2 || l.level[b]==2 || l.level[c]==2?l:r;
                    var t=s.level;
                    if(t[a]<2 || t[b]<2 || t[c]<2 || (t[a]==t[b] && t[b]==t[c]))
                    {Triangle(a,b,c);return;}
                    // Rotate cyclically to put the lone neck/rim vertex
                    // at the apex without changing triangle winding.
                    if(t[a]==t[b]){int j=c;c=b;b=a;a=j;}
                    else if(t[a]==t[c]){int j=a;a=b;b=c;c=j;}
                    int p=a,q=a;
                    for(int k=1;k<=Steps;k++)
                    {
                        int x=Edge(s,a,b,k),y=Edge(s,a,c,k);
                        Triangle(p,x,y);
                        if(k>1)Triangle(p,y,q);
                        p=x;q=y;
                    }
                }
                internal void Finish(HeelPost owner,SkinnedMeshRenderer r,Mesh m,Stem left,Stem right)
                {
                    // Leave authored normals on the shoe body and cap.
                    var n=m.normals;
                    int count=n.Length;
                    Array.Resize(ref n,v.Count);
                    var smooth=new bool[v.Count];
                    for(int i=0;i<v.Count;i++)
                    {
                        smooth[i]=i>=count || left.level[i]==2 || right.level[i]==2;
                        if(smooth[i])n[i]=Vector3.zero;
                    }
                    for(int i=0;i<indices.Count;i+=3)
                    {
                        int a=indices[i],b=indices[i+1],c=indices[i+2];
                        if(!smooth[a] && !smooth[b] && !smooth[c])continue;
                        Vector3 normal=Vector3.Cross(v[b]-v[a],v[c]-v[a])*100000f;
                        if(smooth[a])n[a]+=normal;
                        if(smooth[b])n[b]+=normal;
                        if(smooth[c])n[c]+=normal;
                    }
                    for(int i=0;i<n.Length;i++)if(smooth[i])n[i]=n[i].normalized;
                    owner.Install(r,m,v.ToArray(),n,"前掌挂件 · 已回正跟柱并平滑连接鞋身");
                    Mesh dst=owner.copy;
                    dst.uv=uv.ToArray();
                    if(tangent.Count>0)dst.tangents=tangent.ToArray();
                    dst.boneWeights=skin.ToArray();dst.triangles=indices.ToArray();
                    dst.RecalculateBounds();
                }
            }
            internal static bool SmoothPair(HeelPost owner,SkinnedMeshRenderer renderer,Mesh m,Stem l,Stem r,
                Vector3[] verts,Vector3[] posed,BoneWeight[] weights)
            {
                if(m.subMeshCount!=1 || m.blendShapeCount!=0 || m.uv.Length!=verts.Length ||
                   m.normals.Length!=verts.Length || m.colors32.Length!=0 ||
                   m.uv2.Length!=0 || m.uv3.Length!=0 || m.uv4.Length!=0)return false;
                var tris=m.triangles;
                if(!l.ReadSeat(posed,weights,tris) || !r.ReadSeat(posed,weights,tris) ||
                   Mathf.Abs(l.shift-r.shift)>.003f)return false;
                l.AlignSeat(verts,posed);r.AlignSeat(verts,posed);
                var flare=new Flare(m,verts,weights);
                for(int i=0;i<tris.Length;i+=3)flare.Add(l,r,tris[i],tris[i+1],tris[i+2]);
                flare.Finish(owner,renderer,m,l,r);
                return true;
            }
            internal void Apply(Vector3[] verts,Vector3[] posed,BoneWeight[] weights)
            {
                Matrix4x4 inv=map.inverse;
                foreach(int j in lower)
                {
                    float y=posed[j].y;
                    float blend=1f-Smooth(depth*.55f,depth,y);
                    if(blend<=0)continue;
                    Vector3 rigid=map.MultiplyPoint3x4(verts[j]);
                    rigid.y-=minRigid*blend;
                    Vector3 goal=Vector3.Lerp(posed[j],rigid,blend);
                    verts[j]=inv.MultiplyPoint3x4(goal);
                    weights[j]=new BoneWeight{boneIndex0=foot,weight0=1};
                }
            }

            // Some rigid platforms carry toe weights on the footbed and
            // even on the heel tip. Counter-rotating that surface along with
            // the toes folds the upper onto itself. Test its original shape
            // under the ankle transform before touching either side.
            float bearing,run;
            internal float roll;
            // A separate narrow heel may already be vertical. If the forefoot
            // is a thick rigid platform, toe counter-rotation can rock it back
            // onto one edge without changing either of the two contact minima.
            internal bool Platform(FootFrame frame,Vector3[] verts,Vector3[] posed,BoneWeight[] weights,out float ground)
            {
                foot=frame.foot;map=frame.map;axis=frame.forward;
                if(!RigidBox(verts,weights,frame.toes,frame.origin,out ground) ||
                   ground<-.002f || run<.035f || bearing<.04f)return false;
                Vector3 side=Vector3.Cross(Vector3.up,axis);
                float heelLo=1f,heelHi=-1f,heelY=1f,ball=1f,rim=1f,rigid=1f;
                float left=1f,right=-1f;
                int n=0,tip=0;
                for(int i=0;i<verts.Length;i++)
                {
                    float wf=Weight(weights[i],foot),wt=Weight(weights[i],frame.toes);
                    if(wf+wt<.995f)continue;
                    var p=map.MultiplyPoint3x4(verts[i]);
                    float x=Vector3.Dot(p-frame.origin,side),z=Vector3.Dot(p-frame.origin,axis);
                    if(wf>.98f && z<.018f && p.y<.009f)
                    {
                        heelY=Mathf.Min(heelY,p.y);heelLo=Mathf.Min(heelLo,x);heelHi=Mathf.Max(heelHi,x);n++;
                    }
                    if(wt<.65f || p.y>ground+.012f)continue;
                    if(z<bearing+run*.35f)
                    {
                        left=Mathf.Min(left,x);right=Mathf.Max(right,x);
                        ball=Mathf.Min(ball,posed[i].y);
                    }
                    else if(z>=bearing+run*.76f)
                    { tip++;rim=Mathf.Min(rim,posed[i].y);rigid=Mathf.Min(rigid,p.y); }
                }
                return n>=3 && heelHi-heelLo>.002f && heelHi-heelLo<.025f && Mathf.Abs(heelY)<.005f &&
                    right-left>.035f && tip>=3 && Mathf.Abs(ball)<.005f &&
                    rim-ball>.014f && rim-ball<.045f && rigid-ground<.009f && rim-ball>rigid-ground+.01f;
            }
            internal bool RigidBox(Vector3[] verts,BoneWeight[] weights,int toes,Vector3 origin,out float ground)
            {
                ground=1f;
                float top=-1f,end=0f,zMin=1f;
                int count=0;
                for(int j=0;j<verts.Length;j++)
                {
                    float wt=Weight(weights[j],toes);
                    if(wt<.65f || wt+Weight(weights[j],foot)<.995f)continue;
                    Vector3 p=map.MultiplyPoint3x4(verts[j]);
                    float z=Vector3.Dot(p-origin,axis);
                    if(z<.012f)continue;
                    count++;
                    if(p.y<ground) {ground=p.y;bearing=z;}
                    top=Mathf.Max(top,p.y);
                    zMin=Mathf.Min(zMin,z);end=Mathf.Max(end,z);
                }
                if(count<60 || end<=.060f || end>=.180f || Mathf.Abs(ground)>=.012f ||
                   top-ground<=.045f || top-ground>=.115f || end-zMin<=.035f)return false;
                float length=end-bearing,rim=1f,lever=0;
                if(length<.019f || bearing<.023f)return false;
                run=length;
                // Find the ledge behind the turned-up lip. Pitch the whole
                // toe box around its bearing line, never compress the sole.
                int support=0;
                for(int j=0;j<verts.Length;j++)
                {
                    if(Weight(weights[j],toes)<.65f)continue;
                    Vector3 p=map.MultiplyPoint3x4(verts[j]);
                    float dz=Vector3.Dot(p-origin,axis)-bearing;
                    if(dz<length*.71f || dz>length*.91f)continue;
                    support++;
                    if(p.y<rim){rim=p.y;lever=dz;}
                }
                if(support>=8 && lever>.014f && rim-ground>.003f && rim-ground<.024f)
                    roll=Mathf.Clamp(Mathf.Atan2(rim-ground-.001f,lever),0f,16f*Mathf.Deg2Rad);
                if(roll>0)
                {
                    float low=1f;
                    for(int j=0;j<verts.Length;j++)
                    {
                        if(Weight(weights[j],foot)+Weight(weights[j],toes)<.995f)continue;
                        Vector3 p=map.MultiplyPoint3x4(verts[j]);
                        float z=Vector3.Dot(p-origin,axis);
                        if(z<.015f)continue;
                        low=Mathf.Min(low,Turn(p,z).y);
                    }
                    if(Mathf.Abs(low)>.012f)return false;
                    ground=low;
                }
                return true;
            }
            // Keep distances between vertically aligned upper and outsole
            // samples intact. A rotation about the floor alone pulls the
            // rim forward, increasing the rake of an already slanted wall.
            Vector3 Turn(Vector3 p,float z)
            {
                float angle=roll*Smooth(bearing-run*.08f,bearing+run*.68f,z);
                return p+axis*(run*.68f*Mathf.Sin(angle))-Vector3.up*((z-bearing)*Mathf.Tan(angle));
            }
            internal void SetRigid(Vector3[] verts,Vector3[] normals,BoneWeight[] weights,int toes,Vector3 origin,float ground)
            {
                Matrix4x4 inverse=map.inverse;
                for(int j=0;j<verts.Length;j++)
                {
                    if(Weight(weights[j],foot)+Weight(weights[j],toes)<.995f)continue;
                    Vector3 p=map.MultiplyPoint3x4(verts[j]);
                    float z=Vector3.Dot(p-origin,axis);
                    if(z<.002f)continue;
                    p=Turn(p,z);
                    p.y-=ground*Smooth(.002f,bearing,z);
                    if(normals.Length==verts.Length && roll>0)
                    {
                        float t=Mathf.Clamp01(((z-bearing)/run+.08f)/.76f);
                        float a=roll*t*t*(3f-2f*t),da=6f*roll*t*(1f-t)/(.76f*run);
                        float c=Mathf.Cos(a),dz=1f+.68f*run*c*da;
                        float dy=-Mathf.Tan(a)-(z-bearing)*da/(c*c);
                        Vector3 n=map.MultiplyVector(normals[j]);
                        float along=Vector3.Dot(n,axis);
                        normals[j]=inverse.MultiplyVector(n+axis*((along-dy*n.y)/dz-along)).normalized;
                    }
                    verts[j]=inverse.MultiplyPoint3x4(p);
                    weights[j]=new BoneWeight{boneIndex0=foot,weight0=1};
                }
            }

        }
        struct FootFrame
        {
            internal readonly int foot,toes;
            internal readonly Matrix4x4 map;
            internal readonly Vector3 forward,origin;
            internal FootFrame(int foot,int toes,Matrix4x4 map,Vector3 forward,Vector3 origin)
            {
                this.foot=foot;this.toes=toes;this.map=map;this.forward=forward;this.origin=origin;
            }
        }
        bool RepairStems(SkinnedMeshRenderer r,Mesh m,FootFrame a,FootFrame b,
            Vector3[] verts,Vector3[] posed,BoneWeight[] weights,bool plate)
        {
            Stem left=new Stem(),right=new Stem();
            bool okL=left.Read(a.foot,a.toes,a.map,a.forward,a.origin,verts,posed,weights,plate);
            bool okR=right.Read(b.foot,b.toes,b.map,b.forward,b.origin,verts,posed,weights,plate);
            if(!okL || !okR ||
               Mathf.Abs(left.depth-right.depth)>.009f || Mathf.Abs(left.tip-right.tip)>.005f ||
               Mathf.Abs(left.reach-right.reach)>.006f)return false;
            // A swept heel needs the neck and the cap to move together.
            // Don't shift the cap alone if the two seats cannot be verified.
            if(plate)
            {
                RequiresToePlate=Stem.SmoothPair(this,r,m,left,right,verts,posed,weights);
                return RequiresToePlate;
            }
            left.Apply(verts,posed,weights);right.Apply(verts,posed,weights);
            float gl,gr;
            if(left.RigidBox(verts,weights,a.toes,a.origin,out gl) && right.RigidBox(verts,weights,b.toes,b.origin,out gr) &&
               Mathf.Abs(gl-gr)<.004f && Mathf.Abs(left.roll-right.roll)<.06f)
            {
                Vector3[] normals=m.normals;
                left.SetRigid(verts,normals,weights,a.toes,a.origin,gl);
                right.SetRigid(verts,normals,weights,b.toes,b.origin,gr);
                Install(r,m,verts,normals,string.Format("细跟厚底 · 整体校平前掌 {0:0.#}°",left.roll*Mathf.Rad2Deg));
                copy.boneWeights=weights;
                return true;
            }
            Install(r,m,verts,null,"细跟 · 已隔离脚趾对跟柱的牵拉");
            copy.boneWeights=weights;
            return true;
        }

        // Both the Maker and virtual standing poses must use the same priority.
        // Test the rigid cap first (including the 46..55 degree overlap with stems).
        // In Maker this also avoids baking the mesh if the rigid test succeeds.
        bool RepairPair(SkinnedMeshRenderer r,Mesh m,FootFrame a,FootFrame b,
            Vector3[] verts,BoneWeight[] weights,float ankleAngle,bool levelOnly,bool plate,
            Vector3[] posed,Mesh baked,Transform root)
        {
            var indices=m.triangles;
            string prefix=root?"基本站姿 · ":"";
            if(!levelOnly && !plate && ankleAngle>=25f && ankleAngle<=55f)
            {
                Strip left=new Strip(),right=new Strip();
                if(left.Read(a.foot,a.map,a.forward,verts,weights,indices) &&
                   right.Read(b.foot,b.map,b.forward,verts,weights,indices) &&
                   Mathf.Abs(left.shift-right.shift)<=.003f && Mathf.Abs(left.width-right.width)<=.003f)
                {
                    foreach(int i in left.cap)verts[i]+=left.delta;
                    foreach(int i in right.cap)verts[i]+=right.delta;
                    Install(r,m,verts,null,prefix+"已按两侧细跟的连接面回正");
                    return true;
                }
            }
            if(posed==null)
            {
                baked.Clear();
                r.BakeMesh(baked);
                if(baked.vertexCount!=verts.Length)return false;
                posed=baked.vertices;
                Matrix4x4 toRoot=root.worldToLocalMatrix*Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
                for(int i=0;i<posed.Length;i++)posed[i]=toRoot.MultiplyPoint3x4(posed[i]);
            }
            if(!levelOnly && a.toes>=0 && b.toes>=0 && (plate || ankleAngle>=46f) &&
               RepairStems(r,m,a,b,verts,posed,weights,plate))return true;
            if(plate || ankleAngle>55f)return false;
            if(!levelOnly && a.toes>=0 && b.toes>=0 && ankleAngle>=20f && ankleAngle<46f)
            {
                var l=new Stem();var h=new Stem();
                float gl,gr;
                if(l.Platform(a,verts,posed,weights,out gl) && h.Platform(b,verts,posed,weights,out gr) &&
                   Mathf.Abs(gl-gr)<.003f && Mathf.Abs(l.roll-h.roll)<.04f)
                {
                    Vector3[] normals=m.normals;
                    l.SetRigid(verts,normals,weights,a.toes,a.origin,gl);
                    h.SetRigid(verts,normals,weights,b.toes,b.origin,gr);
                    Install(r,m,verts,normals,prefix+"已校平厚底前掌，保留跟柱");
                    copy.boneWeights=weights;
                    return true;
                }
            }

            if(!levelOnly)
            {
                RaisedCap left=new RaisedCap(),right=new RaisedCap();
                if(left.Read(a.foot,a.origin,a.forward,posed,weights,indices) &&
                   right.Read(b.foot,b.origin,b.forward,posed,weights,indices) &&
                   Mathf.Abs(left.height-right.height)<.0025f && Mathf.Abs(left.span-right.span)<.003f &&
                   Mathf.Abs(left.width-right.width)<.003f)
                {
                    left.Apply(verts,posed,a.map);
                    right.Apply(verts,posed,b.map);
                    Install(r,m,verts,null,prefix+"已区分后跟底面与突出鞋饰");
                    return true;
                }
            }
            Block bl=new Block(),br=new Block();
            if(bl.Read(a.foot,a.toes,b.foot,b.toes,a.forward,a.origin,a.map,posed,weights,indices,ankleAngle,levelOnly) &&
               br.Read(b.foot,b.toes,a.foot,a.toes,b.forward,b.origin,b.map,posed,weights,indices,ankleAngle,levelOnly) &&
               Mathf.Abs(bl.fixDeg-br.fixDeg)<=5f && Mathf.Abs(bl.width-br.width)<=.008f)
            {
                var normals=m.normals;
                bl.Apply(verts,normals);
                br.Apply(verts,normals);
                float avg=.5f*(bl.fixDeg+br.fixDeg);
                Install(r,m,verts,normals,string.Format(prefix+"已将歪斜鞋跟回正 {0:0.#}°",avg));
                return true;
            }
            return false;
        }

        internal void Prepare(GameObject shoe,Transform root,float ankleAngle=35f,bool levelOnly=false,bool plate=false)
        {
            if(measured || Ready || !shoe || !root)return;
            measured=true;
            var baked=new Mesh();
            try
            {
                foreach(var r in shoe.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if(!r || !r.enabled)continue;
                    Mesh m=r.sharedMesh;
                    if(!m || !m.isReadable || m.vertexCount>24000)continue;
                    Transform[] bones=r.bones;
                    var bind=m.bindposes;
                    int lf=-1,rf=-1,lt=-1,rt=-1;
                    for(int i=0;i<bones.Length && i<bind.Length;i++)if(bones[i])
                    {
                        switch(bones[i].name)
                        {
                            case "cf_j_foot_L": lf=i;break;
                            case "cf_j_foot_R": rf=i;break;
                            case "cf_j_toes_L": lt=i;break;
                            case "cf_j_toes_R": rt=i;break;
                        }
                    }
                    if(lf<0 || rf<0)continue;
                    var weights=m.boneWeights;
                    if(weights.Length!=m.vertexCount)continue;
                    Matrix4x4 lToRoot=root.worldToLocalMatrix*bones[lf].localToWorldMatrix*bind[lf];
                    Matrix4x4 rToRoot=root.worldToLocalMatrix*bones[rf].localToWorldMatrix*bind[rf];
                    var left=new FootFrame(lf,lt,lToRoot,FootForward(root,bones[lf]),root.InverseTransformPoint(bones[lf].position));
                    var right=new FootFrame(rf,rt,rToRoot,FootForward(root,bones[rf]),root.InverseTransformPoint(bones[rf].position));
                    if(RepairPair(r,m,left,right,m.vertices,weights,ankleAngle,levelOnly,plate,null,baked,root))return;
                }
            }
            finally { UnityEngine.Object.Destroy(baked); }
        }

        // Pose-independent virtual standing heel straightener for MainGame Map,
        // ADV dialogue, Free-H, and Studio. Reconstructs the exact Stiletto
        // standing pose from bindposes so tilted block heels and stilettos are
        // straightened once at load time regardless of current animation pose.
        internal void PrepareVirtual(GameObject shoe,float ankleAngle,float toeAngle=0f,bool levelOnly=false)
        {
            if(tried || Ready || !shoe) return;
            tried=true;
            Quaternion rotFoot=Quaternion.Euler(ankleAngle,0f,0f);
            Quaternion rotToes=Quaternion.Euler(toeAngle-ankleAngle,0f,0f);
            Matrix4x4 mFoot=Matrix4x4.TRS(Vector3.zero,rotFoot,Vector3.one);
            foreach(var r in shoe.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if(!r || !r.enabled) continue;
                Mesh m=r.sharedMesh;
                if(!m || !m.isReadable || m.vertexCount>24000) continue;
                Transform[] bones=r.bones;
                var bind=m.bindposes;
                int lf=-1,rf=-1,lt=-1,rt=-1;
                for(int i=0;i<bones.Length && i<bind.Length;i++) if(bones[i])
                {
                    switch(bones[i].name)
                    {
                        case "cf_j_foot_L": lf=i;break;
                        case "cf_j_foot_R": rf=i;break;
                        case "cf_j_toes_L": lt=i;break;
                        case "cf_j_toes_R": rt=i;break;
                    }
                }
                if(lf<0 || rf<0) continue;
                var weights=m.boneWeights;
                var verts=m.vertices;
                if(weights.Length!=verts.Length) continue;
                Vector3 pivotL=lt>=0?bind[lf].MultiplyPoint3x4(bind[lt].inverse.MultiplyPoint3x4(Vector3.zero)):new Vector3(0f,-.0074f,.107f);
                if(!(pivotL.z>.060f && pivotL.z<.15f && Mathf.Abs(pivotL.y)<.04f)) pivotL=new Vector3(0f,-.0074f,.107f);
                Vector3 pivotR=rt>=0?bind[rf].MultiplyPoint3x4(bind[rt].inverse.MultiplyPoint3x4(Vector3.zero)):new Vector3(0f,-.0074f,.107f);
                if(!(pivotR.z>.060f && pivotR.z<.15f && Mathf.Abs(pivotR.y)<.04f)) pivotR=new Vector3(0f,-.0074f,.107f);
                Matrix4x4 mToesL=mFoot*Matrix4x4.TRS(pivotL,rotToes,Vector3.one);
                Matrix4x4 mToesR=mFoot*Matrix4x4.TRS(pivotR,rotToes,Vector3.one);
                Vector3[] posedVirtual=new Vector3[verts.Length];
                float lowL=float.MaxValue,lowR=float.MaxValue;
                for(int i=0;i<verts.Length;i++)
                {
                    BoneWeight w=weights[i];
                    float wlF=Weight(w,lf),wlT=Weight(w,lt),wrF=Weight(w,rf),wrT=Weight(w,rt);
                    float l=wlF+wlT,rr=wrF+wrT;
                    bool onLeft=l>=rr;
                    float total=onLeft?l:rr;
                    if(total<.45f) continue;
                    int foot=onLeft?lf:rf,toes=onLeft?lt:rt;
                    float wf=(onLeft?wlF:wrF)/total,wt=(onLeft?wlT:wrT)/total;
                    Matrix4x4 mToes=onLeft?mToesL:mToesR;
                    Vector3 pf=mFoot.MultiplyPoint3x4(bind[foot].MultiplyPoint3x4(verts[i]));
                    Vector3 p=toes>=0 && wt>.001f ? pf*wf+mToes.MultiplyPoint3x4(bind[toes].MultiplyPoint3x4(verts[i]))*wt : pf;
                    posedVirtual[i]=p;
                    if(Mathf.Abs(p.x)<.075f && p.z>=-.08f && p.z<=.21f && p.y>-.22f && p.y<.08f)
                    {
                        if(onLeft) { if(p.y<lowL) lowL=p.y; }
                        else { if(p.y<lowR) lowR=p.y; }
                    }
                }
                if(lowL>1f || lowR>1f || Mathf.Abs(lowL-lowR)>.015f) continue;
                float shiftY=-Mathf.Min(lowL,lowR);
                for(int i=0;i<posedVirtual.Length;i++) posedVirtual[i].y+=shiftY;
                Matrix4x4 grounded=Matrix4x4.TRS(new Vector3(0f,shiftY,0f),rotFoot,Vector3.one);
                Matrix4x4 lToRoot=grounded*bind[lf];
                Matrix4x4 rToRoot=grounded*bind[rf];

                Vector3 origin=new Vector3(0f,shiftY,0f);
                var left=new FootFrame(lf,lt,lToRoot,Vector3.forward,origin);
                var right=new FootFrame(rf,rt,rToRoot,Vector3.forward,origin);
                if(RepairPair(r,m,left,right,verts,weights,ankleAngle,levelOnly,false,posedVirtual,null,null))
                {
                    Display(true);
                    return;
                }
            }
        }

        void Install(SkinnedMeshRenderer r,Mesh m,Vector3[] verts,Vector3[] normals,string status)
        {
            renderer=r;original=m;copy=UnityEngine.Object.Instantiate(m);
            copy.hideFlags=HideFlags.DontSave;copy.name=m.name;
            copy.vertices=verts;
            if(normals!=null && normals.Length==verts.Length) copy.normals=normals;
            copy.RecalculateBounds();
            Status=status;
        }

        static Vector3 FootForward(Transform root,Transform foot)
        {
            Vector3 f=root.InverseTransformDirection(foot.forward);
            f.y=0;
            return f.sqrMagnitude>.025f ? f.normalized : Vector3.forward;
        }
    }
}
