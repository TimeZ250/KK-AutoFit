using System;
using System.Collections.Generic;
using System.Globalization;

namespace KKAutoFit
{
    // Per-shoe Maker trim in degrees, millimetres and percent. 0 is neutral.
    // Kept separate from Stiletto's own values to avoid fighting its editor.
    internal struct ShoeTrim
    {
        internal float Turn,Roll,FootZ,ToeY,Length;
        internal bool Neutral { get { return Turn==0 && Roll==0 && FootZ==0 && ToeY==0 && Length==0; } }
        internal string Store()
        {
            return Neutral?"":string.Format(CultureInfo.InvariantCulture,"~{0:R},{1:R},{2:R},{3:R},{4:R}",Turn,Roll,FootZ,ToeY,Length);
        }
        internal static bool Read(string s,out Pose pose,out ShoeTrim trim)
        {
            bool unused;
            return Read(s,out pose,out trim,out unused);
        }
        internal static bool Read(string s,out Pose pose,out ShoeTrim trim,out bool normalized)
        {
            trim=new ShoeTrim();
            normalized=false;
            if(string.IsNullOrEmpty(s)) { pose=new Pose(); return false; }
            if(s.EndsWith("@s",StringComparison.Ordinal))
            {
                normalized=true;
                s=s.Substring(0,s.Length-2);
            }
            string[] parts=s.Split('~');
            if(!Pose.TryLoad(parts[0],out pose)) return false;
            if(parts.Length==1) return true;
            if(parts.Length!=2) return false;
            string[] values=parts[1].Split(',');
            if(values.Length!=5) return false;
            float[] v=new float[5];
            for(int i=0;i<5;i++) if(!float.TryParse(values[i],NumberStyles.Float,CultureInfo.InvariantCulture,out v[i])) return false;
            if(!(Math.Abs(v[0])<=15 && Math.Abs(v[1])<=12 && Math.Abs(v[2])<=12 &&
                 Math.Abs(v[3])<=10 && v[4]>=-20 && v[4]<=30)) return false;
            trim.Turn=v[0];trim.Roll=v[1];trim.FootZ=v[2];trim.ToeY=v[3];trim.Length=v[4];
            return true;
        }
        internal static string StoreProfile(Pose pose,ShoeTrim trim,float footScale)
        {
            Pose saved=pose;
            bool norm=false;
            if(footScale>=.5f && footScale<=2.2f)
            {
                float h=(float)Math.Round(pose.Height/footScale,4);
                if(h>=-.05f && h<=pose.HeightLimit) { saved.Height=h; norm=true; }
            }
            return saved.Store()+trim.Store()+(norm?"@s":"");
        }
    }

    internal struct Pose
    {
        // Positive Toe reduces the counter-rotation of the toes, independently of pitch.
        internal float Height, Angle, Leg, Toe;
        internal bool Deep;
        internal Pose(float height, float angle, float leg, float toe=0) { Height = height; Angle = angle; Leg = leg; Toe=toe; Deep=false; }
        internal bool Close(Pose p)
        {
            return Math.Abs(p.Height-Height)<0.00008f && Math.Abs(p.Angle-Angle)<0.05f &&
                   Math.Abs(p.Leg-Leg)<0.05f && Math.Abs(p.Toe-Toe)<.05f;
        }
        internal bool IsZero { get { return Close(new Pose()); } }
        internal const float MaxAngle=70f;
        internal const float MinSupportAngle=-15f;
        internal const float MaxHeight=.19f;
        internal float HeightLimit { get { return Deep ? .26f : MaxHeight; } }
        internal bool Valid { get { return Height >= -.05f && Height <= HeightLimit && Angle >= MinSupportAngle && Angle <= MaxAngle && Leg >= -30 && Leg <= 30 && Toe>=-12 && Toe<=22; } }
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.##}°   {1:0.#} mm   压趾 {2:0.##}°", Angle, Height*1000f, Toe);
        }
        internal string Store()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R}", Height,Angle,Leg,Toe)+(Deep?",D":"");
        }
        internal static bool TryLoad(string value, out Pose result)
        {
            result = new Pose();
            if (string.IsNullOrEmpty(value)) return false;
            string[] a=value.Split(',');
            float h,x,l,t=0;
            bool deep=a.Length==5 && a[4]=="D";
            if ((a.Length!=3 && a.Length!=4 && !deep) || !Parse(a[0],out h) || !Parse(a[1],out x) || !Parse(a[2],out l) ||
                (a.Length>=4 && !Parse(a[3],out t))) return false;
            result=new Pose(h,x,l,t);
            result.Deep=deep;
            return result.Valid;
        }
        static bool Parse(string s,out float x) { return float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out x); }
    }

    // Reference pose coefficients for ankle rotation and equal, opposite toe rotation.
    // They are independent of the current animation, camera and world position.
    internal sealed class Sole
    {
        // A wide tread can extend back into the same interval as a forward
        // stiletto tip. Only reclassify a shallow, two-sided patch if it has
        // independent neighbours of similar depth on both sides of the arch.
        internal struct WideTread
        {
            float rear,front,mid,left,right;
            int n;
            internal void Add(float x,float y,float z,float toe)
            {
                if(z>=-.060f && z<=.025f)rear=Math.Min(rear,y);
                if(z>=.090f && z<=.190f)front=Math.Min(front,y);
                if(!HeelCandidate(z,y,toe))return;
                n++;mid=Math.Min(mid,y);
                if(x<-.025f)left=Math.Min(left,y);
                if(x>.025f)right=Math.Min(right,y);
            }
            internal bool Present
            {
                get {return n>=6 && mid>-.060f && left-mid<.003f && right-mid<.003f &&
                    Math.Abs(rear-mid)<.008f && Math.Abs(front-mid)<.008f;}
            }
        }
        internal struct LongEnds
        {
            int rearCount,frontCount;
            float rear,front;
            float rearMinX,rearMaxX,frontMinZ,frontMaxZ;
            ulong frontColumns;
            internal void Add(float x,float y,float z,float height)
            {
                if(Math.Abs(x)>.106f || !(y<-.018f && y>-.205f))return;
                if(z<-.100f && z>-.22f)
                {
                    if(rearCount==0)rearMinX=rearMaxX=x;
                    rearMinX=Math.Min(rearMinX,x);rearMaxX=Math.Max(rearMaxX,x);
                    if(rearCount++==0 || height<rear)rear=height;
                }
                if(z>.192f && z<.30f)
                {
                    if(frontCount==0)frontMinZ=frontMaxZ=z;
                    frontMinZ=Math.Min(frontMinZ,z);frontMaxZ=Math.Max(frontMaxZ,z);
                    // One bit per 4 mm in bind space. Repeated seam vertices
                    // at the same claw tip cannot fill the gaps between tips.
                    frontColumns|=1UL<<(int)(32.5f+x*250f);
                    if(frontCount++==0 || height<front)front=height;
                }
            }
            bool Claws()
            {
                // A narrow rear spur and a single distant row of separated
                // points may project below a complete heel and ball pad.
                if(rearMaxX-rearMinX>.018f || frontMinZ<.225f || frontMaxZ-frontMinZ>.004f)return false;
                int tips=0,start=0,last=-6;
                ulong columns=frontColumns;
                for(int i=0;columns!=0;i++,columns>>=1)
                {
                    if((columns&1UL)==0)continue;
                    // Allow two adjacent columns per tip, with at least
                    // five empty columns between tips. Keep continuous lips.
                    if(i-last>=6) {tips++;start=i;}
                    else if(i-start>1)return false;
                    last=i;
                }
                return tips>=3;
            }
            bool Supports(float floor)
            {
                return rearCount>=6 && frontCount>=6 && floor-rear>.012f && floor-front>.012f &&
                    floor-Math.Min(rear,front)<.085f && Math.Abs(rear-front)<.025f;
            }
            internal static bool Pair(LongEnds l,LongEnds r,float lFloor,float rFloor,out float heel,out float tip)
            {
                heel=Math.Min(l.rear,r.rear);tip=Math.Min(l.front,r.front);
                return l.Supports(lFloor) && r.Supports(rFloor) &&
                       Math.Abs(l.rear-r.rear)<.004f && Math.Abs(l.front-r.front)<.004f &&
                       !(l.Claws() && r.Claws());
            }
        }
        // On a continuous wedge, the sloping arch is not a heel tip.
        // Require two intermediate stations close to the same load plane.
        internal struct Wedge
        {
            struct End
            {
                internal float y,z,height;
                bool seen;
                internal void Add(float depth,float along,float h)
                {
                    if(depth<y || (depth==y && along<z)) {y=depth;z=along;}
                    if(!seen || h<height)height=h;
                    seen=true;
                }
            }
            End heel,arch,mid,tip;
            float min;
            internal void Add(float x,float y,float z,float h)
            {
                if(Math.Abs(x)>.056f || y>-.018f || z<-.065f || z>.190f)return;
                min=Math.Min(min,y);
                if(z<.014f)heel.Add(y,z,h);
                else if(z>=.024f && z<.060f)arch.Add(y,z,h);
                else if(z>=.068f && z<.095f)mid.Add(y,z,h);
                else if(z>=.130f)tip.Add(y,z,h);
            }
            internal bool Read(out float pitch,out float rear,out float front)
            {
                pitch=0;rear=heel.height;front=tip.height;
                if(heel.y>-.06f || heel.y<-.115f || heel.y>min+.003f || tip.y>=-.018f ||
                   tip.z-heel.z<.115f || arch.y>=-.035f || mid.y>=-.035f)return false;
                float k=(tip.y-heel.y)/(tip.z-heel.z);
                if(k<.18f || k>.39f || Math.Abs(arch.y-heel.y-k*(arch.z-heel.z))>.004f ||
                   Math.Abs(mid.y-heel.y-k*(mid.z-heel.z))>.004f)return false;
                pitch=(float)(Math.Atan(k)*180/Math.PI);
                return true;
            }
        }
        struct Point
        {
            internal float a,b,c;
            internal Point(float a0,float b0,float c0) { a=a0;b=b0;c=c0; }
        }
        readonly List<Point> heel=new List<Point>(), toe=new List<Point>(), extension=new List<Point>();
        internal int Count { get { return heel.Count+toe.Count+extension.Count; } }
        internal string Reason="鞋底采样不足";
        internal bool Flat,Low,Extended,RigidToe,Deep;
        // The KK toe pivot in the ankle's bind space, used when a renderer
        // omits the ankle from its bone palette.
        const float ToeY=-.0074f,ToeZ=.107f;
        sealed class ToeMount
        {
            internal readonly List<Point> rear=new List<Point>(),ball=new List<Point>();
            internal readonly List<float> seat=new List<float>();
            internal int count,foreSeat;
        }
        ToeMount mount;
        float otherLow=float.MaxValue;

        // A rocker platform can have a broad flat bed ending just behind
        // the normal ball region. Its bevel is not the load-bearing surface.
        // Four supported bands spanning at least 70 mm distinguish this from
        // an isolated heel tip. Use the same test for bind and posed samples.
        internal struct LevelBed
        {
            static float PosedMinimum(float low,float posed,float y,float height)
            {
                // Compare fixed 0.1 mm bind-height bins. An epsilon relative to
                // the last sample would still depend on order for near-ties.
                // All admitted heights are negative. Keep the unrounded bind
                // minima for the width and planarity checks below.
                if((int)(.5f-10000f*y)==(int)(.5f-10000f*low))
                    return Math.Min(posed,height);
                return y<low?height:posed;
            }
            struct Band
            {
                internal float low,mid,high,posed;
                internal void Add(float y,float height)
                {
                    // All admitted samples are negative, so zero is empty.
                    posed=PosedMinimum(low,posed,y,height);
                    if(y<low) { high=mid;mid=low;low=y; }
                    else if(y<mid) { high=mid;mid=y; }
                    else if(y<high)high=y;
                }
            }
            // A block heel can be separated from the platform by an open
            // arch. Require cross-sections with support on both sides of the
            // foot. Duplicated seam vertices or a narrow stiletto cannot
            // supply the missing width, even on a very dense model.
            struct Section
            {
                float left,right,posedL,posedR;
                internal void Add(float x,float y,float height)
                {
                    if(x<=-.007f) { posedL=PosedMinimum(left,posedL,y,height);left=Math.Min(left,y); }
                    if(x>= .007f) { posedR=PosedMinimum(right,posedR,y,height);right=Math.Min(right,y); }
                }
                internal bool On(float plane)
                {
                    return Math.Abs(left-plane)<=.0015f && Math.Abs(right-plane)<=.0015f;
                }
                internal float Posed { get { return Math.Min(posedL,posedR); } }
            }
            Band back,arch,mid,edge;
            Section heelBack,heelFront,ballBack,ballFront;
            internal void Add(float z,float y,float height,float x=0)
            {
                if(!(y<-.045f && y>-.18f))return;
                if(z>=-.055f && z<=.005f)back.Add(y,height);
                else if(z>=.015f && z<=.040f)arch.Add(y,height);
                else if(z>=.045f && z<=.065f)mid.Add(y,height);
                else if(z>=.076f && z<=.107f)edge.Add(y,height);
                if(z>=-.055f && z<=-.015f)heelBack.Add(x,y,height);
                else if(z>=-.004f && z<=.014f)heelFront.Add(x,y,height);
                else if(z>=.045f && z<=.065f)ballBack.Add(x,y,height);
                else if(z>=.076f && z<=.107f)ballFront.Add(x,y,height);
            }
            internal bool Read(out float rear,out float front)
            {
                bool split;
                return Read(out rear,out front,out split);
            }
            internal bool Read(out float rear,out float front,out bool split)
            {
                split=false;
                rear=back.posed;front=edge.posed;
                float low=Math.Min(Math.Min(back.low,arch.low),Math.Min(mid.low,edge.low));
                float high=Math.Max(Math.Max(back.high,arch.high),Math.Max(mid.high,edge.high));
                if(high<0 && high-low<=.002f)return true;
                if(low>=0 || arch.low<low+.005f || !heelBack.On(low) || !heelFront.On(low) ||
                   !ballBack.On(low) || !ballFront.On(low))return false;
                // Never let the rear edge of a thick platform stand in for
                // the heel. Its forward edge can also look like a heel tip.
                rear=Math.Min(heelBack.Posed,heelFront.Posed);
                front=Math.Min(ballBack.Posed,ballFront.Posed);
                split=true;
                return true;
            }
        }
        LevelBed bed;

        // The ball is already supported. Only the distal part can turn.
        // On short toe boxes, fade in the steep-heel estimate over one
        // 6 mm sample band instead of jumping to the 22 degree cap.
        internal static float SteepToeExcess(int last,float rise,float ordinary)
        {
            float span=Math.Max(.044f,Math.Min(.055f,.006f*last));
            float degrees=(float)(Math.Atan2(rise-.0035f,span)*180/Math.PI);
            float correction=Math.Max(0f,Math.Min(22f,degrees));
            if(last>=6)return correction;
            float blend=Math.Max(0f,Math.Min(1f,(rise-.021f)/.006f));
            return ordinary+(correction-ordinary)*blend;
        }

        // Some platforms have the entire forefoot block on the toe bone.
        // Its load-bearing face can slope down even before any toe roll.
        // Sample both sides of the pivot, excluding the upturned front lip.
        struct ToeBed
        {
            struct Strip
            {
                internal int count;
                internal float y,z;
                internal void Add(float pos,float height)
                {
                    if(height<y) { y=height;z=pos; }
                    count++;
                }
            }
            Strip back,mid,front;
            internal void Add(float z,float y)
            {
                if(y>=-.052f || y<-.145f)return;
                if(z>=.070f && z<.084f)back.Add(z,y);
                else if(z>=.095f && z<.110f)mid.Add(z,y);
                else if(z>=.120f && z<=.135f)front.Add(z,y);
            }
            internal float Roll(float ball)
            {
                if(back.count<6 || mid.count<6 || front.count<6 ||
                   Math.Abs(ball-front.y)>.0025f || front.z-back.z<.040f)return 0;
                float slope=(front.y-back.y)/(front.z-back.z);
                if(slope>-.08f || slope<-.20f ||
                   Math.Abs(mid.y-back.y-slope*(mid.z-back.z))>.0016f)return 0;
                return (float)Math.Round(Math.Atan(slope)*180/Math.PI,2);
            }
        }
        ToeBed toeBed;

        // A short sandal can stop before the toe joint. In this case the
        // only mesh in the conventional ball window is a raised strap.
        internal struct ShortBed
        {
            int count,cap;
            float first,last;
            bool covered;
            internal bool Add(float z,float y,float toe)
            {
                if(z>=.090f && z<=.190f)
                {
                    cap++;
                    if(y<=0)covered=true;
                }
                if(!(z>.065f && z<.090f && y<-.015f && y>-.045f && toe<.25f))return false;
                if(count++==0)first=last=z;
                first=Math.Min(first,z);last=Math.Max(last,z);
                return true;
            }
            internal bool Present { get { return !covered && cap>=3 && count>=12 && last-first>=.005f && last>=.076f; } }
        }
        ShortBed shortBed;
        List<Point> sandal;

        // Keep extreme platforms out of the ordinary ankle/toe search.
        // Each of the four supports must span a patch at the FINAL pitch,
        // including the counter-rotation of the toe around its own pivot.
        internal static int DeepPart(float x,float y,float z,float toe)
        {
            if(!(Math.Abs(x)<.085f && y<-.170f && y>-.270f))return -1;
            if(z>=-.060f && z<.090f && toe<.35f)return 0;
            if(z>=.090f && z<=.190f && toe>=.35f)return 1;
            return -1;
        }
        struct DeepPoint
        {
            internal float x,a,b,c,d;
        }
        sealed class Support
        {
            internal readonly List<DeepPoint> points=new List<DeepPoint>();
            internal float low;
            internal float Bottom(float cos,float sin)
            {
                low=float.MaxValue;
                foreach(DeepPoint p in points)low=Math.Min(low,p.a*cos-p.b*sin+p.c);
                return low;
            }
            internal bool Wide(float cos,float sin,out float center)
            {
                int count=0;
                float minX=1,maxX=-1,minZ=1,maxZ=-1;
                foreach(DeepPoint p in points)
                {
                    if(p.a*cos-p.b*sin+p.c>low+.003f)continue;
                    float z=p.a*sin+p.b*cos+p.d;
                    minX=Math.Min(minX,p.x);maxX=Math.Max(maxX,p.x);
                    minZ=Math.Min(minZ,z);maxZ=Math.Max(maxZ,z);
                    count++;
                }
                center=(minZ+maxZ)*.5f;
                return count>=5 && maxX-minX>=.007f && maxZ-minZ>=.003f;
            }
        }
        Support[] deep;
        internal void AddDeep(int side,int part,float x,float a,float b,float c,float d)
        {
            if(deep==null)deep=new[]{new Support(),new Support(),new Support(),new Support()};
            deep[side*2+part].points.Add(new DeepPoint { x=x,a=a,b=b,c=c,d=d });
        }
        bool SolveDeep(float floorDepth,out Pose pose)
        {
            pose=new Pose();
            foreach(Support p in deep)if(p.points.Count<5)return false;
            float angle=0,center=0,best=float.MaxValue;
            for(int i=0;i<=64;i++)
            {
                if(i==46)center=angle;
                float trial=i<=45?i:center+(i-55)*.1f;
                if(trial<0 || trial>45)continue;
                double rad=trial*Math.PI/180;
                float c=(float)Math.Cos(rad),s=(float)Math.Sin(rad);
                float lo=1f,hi=-1f;
                foreach(Support p in deep)
                {
                    float level=p.Bottom(c,s);
                    lo=Math.Min(lo,level);hi=Math.Max(hi,level);
                }
                if(hi-lo<best) { best=hi-lo;angle=trial; }
            }
            if(best>.004f)return false;
            double a=angle*Math.PI/180;
            float cos=(float)Math.Cos(a),sin=(float)Math.Sin(a);
            float lowest=0;
            for(int i=0;i<4;i+=2)
            {
                float rear,front;
                Support h=deep[i],f=deep[i+1];
                lowest=Math.Min(lowest,Math.Min(h.Bottom(cos,sin),f.Bottom(cos,sin)));
                if(!h.Wide(cos,sin,out rear) || !f.Wide(cos,sin,out front) || front-rear<.075f)return false;
            }
            if(lowest>-.185f)return false;
            Pose fit=new Pose((float)Math.Round(-lowest-floorDepth,4),(float)Math.Round(angle,2),0);
            fit.Deep=true;
            if(!fit.Valid)return false;
            pose=fit;Deep=true;Flat=angle<.5f;
            return true;
        }

        // A few shoes are rigidly skinned to the toe joint from heel to tip.
        // Retain the normal samples too: a separate toe cap on a conventional
        // shoe must not be treated as a second, independently pitched sole.
        internal void AddToeOnly(float x,float y,float z,float normalY)
        {
            int before=Count;
            Add(z+ToeZ,ToeY,ToeZ,y,1f);
            if(Count==before)return;
            AddToeSupport(x,y,z,normalY);
            mount.count++;
        }
        internal void AddToeSupport(float x,float y,float z,float normalY)
        {
            if(mount==null)mount=new ToeMount();
            if(!(Math.Abs(x)<.067f && z>=-.167f && z<=.083f))return;
            if(z+ToeZ>=.090f)
            {
                if(normalY>.4f && Math.Abs(x)<.025f && y>-.024f && y<-.003f)mount.foreSeat++;
                if(y<.025f)mount.ball.Add(new Point(y,z,0));
                return;
            }
            if(z+ToeZ>.065f)return;
            mount.rear.Add(new Point(y,z,0));
            // The inside of the heel seat constrains the missing ankle
            // transform. Estimate its pitch from upward-facing points near
            // the centre of the KK heel pad (about 16.5 mm below the ankle).
            if(!(z<-.075f && normalY>.4f && Math.Abs(x)<.021f))return;
            double span=Math.Sqrt(y*y+z*z);
            if(span<.090 || span>.122)return;
            double pitch=Math.Atan2(y,-z)+Math.Asin((.0165+ToeY)/span);
            mount.seat.Add((float)(pitch*180/Math.PI));
        }

        bool SolveToeMount(float floorDepth,out Pose pose)
        {
            pose=new Pose();
            if(mount==null || mount.rear.Count<12 ||
               mount.ball.Count<12 || mount.seat.Count<8)return false;
            mount.seat.Sort();
            int n=mount.seat.Count;
            float pitch=mount.seat[n/2];
            if(!(pitch>=3f && pitch<=42f) || mount.seat[4*n/5]-mount.seat[n/5]>7f)return false;
            // Rotation at the toe is Toe - Angle. With the ankle's Angle
            // applied, only Toe tilts this sole. Angle moves its pivot.
            float[] scratch=new float[3];
            float h=Bottom(mount.rear,1,0,scratch),f=Bottom(mount.ball,1,0,scratch);
            // Thick level platforms can have ankle-bound straps and a rigid
            // toe-bound bed. Require both inside surfaces and no competing
            // lower support before raising the heel inside that bed.
            if(Math.Abs(h-f)<.0008f && h<-.040f && pitch>=12f && mount.foreSeat>=8 && otherLow>-.023f)
            {
                double rad=pitch*Math.PI/180;
                double lift=ToeZ*Math.Sin(rad)-ToeY*Math.Cos(rad)-Math.Min(h,f)-floorDepth;
                if(lift<0 || lift>Pose.MaxHeight)return false;
                pose=new Pose((float)Math.Round(lift,4),(float)Math.Round(pitch,2),0);
                RigidToe=true;
                return true;
            }
            if(mount.count!=Count)return false;
            if(!(h<-.027f && h>-.15f && f<-.006f && f>-.080f && f-h>.005f))return false;
            float lo=0f,hi=22f,toe=0;
            for(int i=0;i<11;i++)
            {
                toe=(lo+hi)*.5f;
                double rad=toe*Math.PI/180;
                float c=(float)Math.Cos(rad),s=(float)Math.Sin(rad);
                h=Bottom(mount.rear,c,s,scratch);
                f=Bottom(mount.ball,c,s,scratch);
                if(h<f)lo=toe;else hi=toe;
            }
            if(Math.Abs(h-f)>.0005f)return false;
            float angle=(float)Math.Round(pitch+toe,2);
            double a=angle*Math.PI/180;
            double depth=ToeZ*Math.Sin(a)-ToeY*Math.Cos(a)-Math.Min(h,f);
            Pose fit=new Pose((float)Math.Round(Math.Max(0,depth-floorDepth),4),angle,0,(float)Math.Round(toe,2));
            if(!fit.Valid)return false;
            pose=fit;RigidToe=true;Low=angle<15f;
            return true;
        }
        // Some steep shoes have the heel tip pointing forward in the unposed
        // mesh. Include this strip only for deep, ankle-bound clusters.
        internal static bool HeelCandidate(float z,float y,float toeWeight)
        {
            // Deep stiletto tips can reach the toe pivot while still being
            // driven by the ankle. Keep the actual toe-weighted platform separate.
            return z>.065f && y>-.18f && ((z<.090f && y<-.045f && toeWeight<.15f) ||
                   (z<.107f && y<-.078f && toeWeight<.27f));
        }
        internal void Add(float z,float a,float b,float c,float toeWeight=0,float x=0)
        {
            if (!(a>-.19f && a<.08f && b>-.09f && b<.23f && c>-.15f && c<.15f)) return;
            if(shortBed.Add(z,a+c,toeWeight))
            {
                if(sandal==null)sandal=new List<Point>();
                sandal.Add(new Point(a,b,c));
            }
            if(toeWeight<.995f && z>=-.060f && z<=.190f)otherLow=Math.Min(otherLow,a+c);
            if(toeWeight<.35f && a+c<-.045f && Math.Abs(x)<.067f)bed.Add(z,a+c,a+c,x);
            if(toeWeight>=.97f)toeBed.Add(z,a+c);
            if (z>=-.060f && z<=.065f) heel.Add(new Point(a,b,c));
            else if(HeelCandidate(z,a+c,toeWeight)) extension.Add(new Point(a,b,c));
            else if (z>=.090f && z<=.190f) toe.Add(new Point(a,b,c));
        }

        float Rear(float cos,float sin,float[] scratch)
        {
            float h=Bottom(heel,cos,sin,scratch);
            if(!Extended) return h;
            float a=float.MaxValue,b=a,c=a;
            foreach(var p in extension)
            {
                float y=cos*p.a-sin*p.b+p.c;
                if(y<a) {c=b;b=a;a=y;}
                else if(y<b) {c=b;b=y;}
                else if(y<c) c=y;
            }
            return c-a<=.004f ? Math.Min(h,b) : h;
        }

        // The bottom 0.5th percentile ignores isolated vertices. Keep only the
        // lowest k samples and reuse the same scratch space for each candidate.
        static float Bottom(List<Point> pts, float cos, float sin, float[] low)
        {
            int k=Math.Min(low.Length,1+pts.Count/200);
            for(int j=0;j<k;j++) low[j]=float.MaxValue;
            for(int i=0;i<pts.Count;i++)
            {
                Point p=pts[i];
                float y=cos*p.a-sin*p.b+p.c;
                if(y>=low[k-1]) continue;
                int j=k-1;
                while(j>0 && y<low[j-1]) { low[j]=low[j-1];j--; }
                low[j]=y;
            }
            return low[k-1];
        }

        internal bool Solve(float floorDepth, out Pose pose)
        {
            pose=new Pose();Flat=Low=Extended=RigidToe=Deep=false;Reason="鞋底采样不足";
            if (floorDepth<.02f || floorDepth>.06f) return false;
            if (deep!=null && SolveDeep(floorDepth,out pose))return true;
            List<Point> ball=shortBed.Present?sandal:toe;
            if (heel.Count<12 || ball.Count<12) return false;
            if(mount!=null && SolveToeMount(floorDepth,out pose))return true;
            float[] scratch=new float[48];
            Extended=extension.Count>=3;
            float rawHeel=Bottom(heel,1,0,scratch);
            float back=Rear(1,0,scratch),front=Bottom(ball,1,0,scratch);
            float bedRear,bedFront;
            if(front>back+.002f && bed.Read(out bedRear,out bedFront) &&
               Math.Abs(back-Math.Min(bedRear,bedFront))<=.002f)
            {
                Extended=false;
                back=front=Math.Min(back,Math.Min(bedRear,bedFront));
            }
            if(Extended && back>=rawHeel-.002f)
            {
                // A forward-shifted steep heel tip may sit slightly above the
                // rear sole at 0 deg yet drop decisively lower once pitched.
                const float c45=0.70710678f;
                float h45=Bottom(heel,c45,c45,scratch);
                float r45=Rear(c45,c45,scratch);
                if(!(r45<h45-.005f && back<rawHeel+.004f)) Extended=false;
                else back=Math.Min(back,rawHeel);
            }
            // A flat shoe still needs a height check in the real standing pose.
            // Keep it neutral outside Maker rather than guessing a negative lift.
            Reason="鞋型特殊，可用站姿校准";
            if(back>-.016f || front>-.009f || back<-.18f || front<-.16f || back-front>.008f) return false;
            if(Math.Abs(back-front)<.002f)
            {
                Flat=true;
                float lift=-Math.Min(back,front)-floorDepth;
                if(lift>.002f) pose.Height=(float)Math.Round(lift,4);
                return pose.Valid;
            }
            double best=double.MaxValue;
            float angle=0, depth=0, residual=0;
            float center=0;
            int max=Extended?68:48;
            for (int i=0;i<=max+19;i++)
            {
                if(i==max+1) center=angle;
                float sample=i<=max ? i : center+(i-max-10f)*.1f;
                if(sample<0 || sample>max) continue;
                double rad=sample*Math.PI/180;
                float cos=(float)Math.Cos(rad),sin=(float)Math.Sin(rad);
                float h=Rear(cos,sin,scratch),f=Bottom(ball,cos,sin,scratch);
                float error=Math.Abs(h-f);
                double cost=error + sample*.000025;
                if(cost<best) { best=cost;angle=sample;depth=-Math.Min(h,f);residual=error; }
            }
            if (residual>.007f || depth-floorDepth>.155f || angle<.5f) return false;
            Low=angle<15;
            if (Low && residual>.0025f) return false;
            pose=new Pose((float)Math.Round(Math.Max(0,depth-floorDepth),4),(float)Math.Round(angle,2),0);
            if(angle>=30f)pose.Toe=toeBed.Roll(front);
            return pose.Valid;
        }
    }
    internal static class ShapeLimit
    {
        internal static float Clamp(float baseline,float target,float delta)
        {
            if(float.IsNaN(baseline)||float.IsInfinity(baseline)) return target;
            if(float.IsNaN(target)||float.IsInfinity(target)) return baseline;
            return Math.Max(baseline-delta,Math.Min(target,baseline+delta));
        }
    }

    // Pure classification helpers for resolving Stiletto 1.3 action flags when
    // MainGame Map, ADV dialogue, or Free-H clips are unconfigured (0,0,0,0,0).
    internal static class FlagRule
    {
        internal const byte Active=1;
        internal const byte Height=2;
        internal const byte Toe=4;
        internal const byte Ankle=8;
        internal const byte Knee=16;
        internal const byte Stand=Active|Height|Toe|Ankle;   // 1,1,1,1,0
        internal const byte Pose=Active|Toe|Ankle;           // 1,0,1,1,0
        internal const byte ToeOnly=Active|Toe;              // 1,0,1,0,0

        internal static byte Pack(bool act,bool hgt,bool toe,bool ank,bool knee)
        {
            return (byte)((act?Active:0)|(hgt?Height:0)|(toe?Toe:0)|(ank?Ankle:0)|(knee?Knee:0));
        }

        internal static bool IsHController(string path)
        {
            if(string.IsNullOrEmpty(path)) return false;
            return path.StartsWith("kh",StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("h_",StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsMapController(string path)
        {
            if(string.IsNullOrEmpty(path)) return false;
            if(path=="c-2") return true;
            if(path.Length>=2 && path.Length<=4 && (path[0]=='c' || path[0]=='C'))
            {
                bool digits=true;
                for(int i=1;i<path.Length;i++) if(path[i]<'0' || path[i]>'9') { digits=false;break; }
                if(digits) return true;
            }
            return path.StartsWith("cf_adv",StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("cm_adv",StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("cf_manken",StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("cf_Event",StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("cf_suiei",StringComparison.OrdinalIgnoreCase);
        }

        static bool ContainsIgnoreCase(string s,string token)
        {
            return !string.IsNullOrEmpty(s) && s.IndexOf(token,StringComparison.OrdinalIgnoreCase)>=0;
        }

        internal static bool IsNonStandingClip(string clip)
        {
            return ContainsIgnoreCase(clip,"suiei") || ContainsIgnoreCase(clip,"neru") ||
                   ContainsIgnoreCase(clip,"sleep") || ContainsIgnoreCase(clip,"swim") ||
                   ContainsIgnoreCase(clip,"bath") ||
                   string.Equals(clip,"f_undou_00_03",StringComparison.OrdinalIgnoreCase);
        }

        static bool IsStandingMapClip(string clip)
        {
            if(string.IsNullOrEmpty(clip)) return false;
            return clip.StartsWith("Stand",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("Idle",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_tachi",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_aruki",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_hasiru",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_defense",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_action",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_cheer",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_undou",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("f_manken",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("m_adv_tachi",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("m_aruki",StringComparison.OrdinalIgnoreCase) ||
                   clip.StartsWith("m_hasiru",StringComparison.OrdinalIgnoreCase);
        }

        // Pure posture classifier in character-root coordinates (pre-lift).
        // Separates standing on floor from kneeling, sitting on floor, lying,
        // riding, or carried poses without ever lifting non-standing H poses.
        internal static bool IsStandingPosture(float hipsY,float lFootY,float rFootY,
                                               float lKneeY,float rKneeY,float lUpY,float rUpY,
                                               float footScale,bool wasStanding)
        {
            float fs=footScale<.55f?.55f:(footScale>1.8f?1.8f:footScale);
            float minFoot=Math.Min(lFootY,rFootY);
            float maxFoot=Math.Max(lFootY,rFootY);
            float hipHeight=hipsY-minFoot;
            float minKneeSpan=Math.Min(lKneeY-lFootY,rKneeY-rFootY);
            float maxKneeSpan=Math.Max(lKneeY-lFootY,rKneeY-rFootY);
            float minUp=Math.Min(lUpY,rUpY);
            float maxUp=Math.Max(lUpY,rUpY);

            if(hipHeight<(wasStanding?.50f:.56f)*fs) return false;
            if(hipsY<(wasStanding?.44f:.50f)*fs) return false;
            if(maxKneeSpan<(wasStanding?.24f:.28f)*fs) return false;
            if(minKneeSpan<(wasStanding?.14f:.18f)*fs) return false;
            if(minFoot>(wasStanding?.16f:.12f)*fs || minFoot<-.22f) return false;
            if(maxFoot>(wasStanding?.30f:.22f)*fs) return false;
            if(maxUp<(wasStanding?.42f:.52f) || minUp<(wasStanding?.20f:.32f)) return false;
            return true;
        }

        // Also recognizes upright single-leg standing poses (e.g. one leg raised
        // or kicked while the planted foot remains flat on the floor), without
        // ever lifting sitting, kneeling, lying, or mid-air jumping poses.
        internal static bool IsStandingOrSingleLeg(float hipsY,float lFootY,float rFootY,
                                                   float lKneeY,float rKneeY,float lUpY,float rUpY,
                                                   float footScale,bool wasStanding)
        {
            if(IsStandingPosture(hipsY,lFootY,rFootY,lKneeY,rKneeY,lUpY,rUpY,footScale,wasStanding)) return true;
            float fs=footScale<.55f?.55f:(footScale>1.8f?1.8f:footScale);
            if(hipsY<(wasStanding?.72f:.78f)*fs) return false;
            bool leftPlanted=lFootY>=-.20f && lFootY<=(wasStanding?.16f:.14f)*fs &&
                             (lKneeY-lFootY)>=(wasStanding?.25f:.28f)*fs &&
                             lUpY>=(wasStanding?.65f:.72f) && rKneeY>=.18f*fs;
            bool rightPlanted=rFootY>=-.20f && rFootY<=(wasStanding?.16f:.14f)*fs &&
                              (rKneeY-rFootY)>=(wasStanding?.25f:.28f)*fs &&
                              rUpY>=(wasStanding?.65f:.72f) && lKneeY>=.18f*fs;
            return leftPlanted || rightPlanted;
        }

        // The actor root is not a floor plane. Both ankles must be high AND
        // both legs folded before suppressing lift from an existing H preset.
        // Leave extended legs on raised surfaces and single-leg support alone.
        internal static bool FoldedInAir(float hipsY,float lFootY,float rFootY,float lKneeY,float rKneeY,
                                         float footScale,bool held)
        {
            float fs=Math.Max(.55f,Math.Min(1.8f,footScale));
            float lowest=Math.Min(lFootY,rFootY);
            return lowest>(held?.26f:.35f)*fs &&
                   hipsY-lowest<(held?.52f:.46f)*fs &&
                   Math.Max(lKneeY-lFootY,rKneeY-rFootY)<(held?.33f:.28f)*fs;
        }

        // Caps additive ankle pitch on non-basic poses when the animation itself
        // already points that foot strongly downward (tiptoe/ballet), preventing
        // over-extension while keeping flat/dorsiflexed feet at full poseAngle.
        internal static float ClampPoseAnkle(float animAnkleX,float poseAngle)
        {
            // The ceiling already gives the animation up to 12 degrees of
            // free pitch. A separate 15-degree gate made the correction snap.
            if(poseAngle<=0f || animAnkleX<=0f) return poseAngle;
            float ceiling=Math.Min(KKAutoFit.Pose.MaxAngle,poseAngle+12f);
            float room=Math.Max(0f,ceiling-animAnkleX);
            return Math.Min(poseAngle,room);
        }

        // Walking and action clips may also carry a standing flag. A larger
        // downward correction is only safe to learn in a stationary clip.
        internal static bool MapIdle(string clip)
        {
            return !string.IsNullOrEmpty(clip) && !IsNonStandingClip(clip) &&
                   !ContainsIgnoreCase(clip,"jump") && !ContainsIgnoreCase(clip,"fall") &&
                   (clip.StartsWith("Stand",StringComparison.OrdinalIgnoreCase) ||
                    clip.StartsWith("Idle",StringComparison.OrdinalIgnoreCase) ||
                    clip.StartsWith("f_tachi",StringComparison.OrdinalIgnoreCase) ||
                    clip.StartsWith("m_adv_tachi",StringComparison.OrdinalIgnoreCase));
        }
        internal const float MapElevationLimit=.14f;
        // Stricter level-standing gate for caching MainGame MapBaseLift.
        internal static bool IsLevelStanding(float hipsY,float lFootY,float rFootY,
                                             float lKneeY,float rKneeY,float lUpY,float rUpY,
                                             float footScale,bool allowElevated=false)
        {
            float fs=footScale<.55f?.55f:(footScale>1.8f?1.8f:footScale);
            float minFoot=Math.Min(lFootY,rFootY);
            if(hipsY-minFoot<.56f*fs) return false;
            if(Math.Min(lKneeY-lFootY,rKneeY-rFootY)<.25f*fs) return false;
            if(Math.Abs(lFootY-rFootY)>.015f) return false;
            if(Math.Min(lUpY,rUpY)<.62f) return false;
            // Test the ankle here. Contact checks the actual sole separately.
            return minFoot>=-.20f && (minFoot<=.13f*fs ||
                (allowElevated && minFoot<=MapElevationLimit+.055f*fs));
        }

        // Inferred poses use the same continuous falloff in every scene.
        // A configured action bypasses this path and keeps its full weight.
        internal static byte NonStanding(float pitch,out float weight)
        {
            const float start=22f,end=44f;
            if(pitch>=end) { weight=0f;return ToeOnly; }
            weight=1f;
            if(pitch>start)
            {
                float t=(end-pitch)/(end-start);
                weight=t*t*(3f-2f*t);
            }
            return Pose;
        }

        internal static byte Resolve(string pathName,string clipName,bool isHScene,
                                     Dictionary<string,byte> clipIndex,Dictionary<string,byte> hCtrlIndex,
                                     bool isStanding,float anklePitchDeg,out float ankleWeight)
        {
            ankleWeight=1f;
            string path=pathName??"";
            string clip=clipName??"";
            if(clip.Length==0) return 0;
            bool isH=isHScene || IsHController(path);
            if(isH)
            {
                byte sibling;
                // A sibling is only a hint. Never import lift or knee bend
                // from a standing animation into an unsupported pose.
                if(hCtrlIndex!=null && path.Length>0 && hCtrlIndex.TryGetValue(path,out sibling) &&
                   (sibling&Active)!=0 && (isStanding || (sibling&(Height|Knee))==0))
                    return sibling;
                return isStanding?Stand:NonStanding(anklePitchDeg,out ankleWeight);
            }
            if(IsNonStandingClip(clip) || path.StartsWith("cf_suiei",StringComparison.OrdinalIgnoreCase))
                return NonStanding(anklePitchDeg,out ankleWeight);
            byte matched;
            if(clipIndex!=null && clipIndex.TryGetValue(clip,out matched) && (matched&Active)!=0)
                return matched;
            if(clipIndex!=null && clip.Length>2 &&
               (clip.EndsWith("_S",StringComparison.Ordinal) || clip.EndsWith("_L",StringComparison.Ordinal)))
            {
                string med=clip.Substring(0,clip.Length-2)+"_M";
                if(clipIndex.TryGetValue(med,out matched) && (matched&Active)!=0)
                    return matched;
            }
            return IsStandingMapClip(clip) || isStanding?Stand:NonStanding(anklePitchDeg,out ankleWeight);
        }
    }
}
