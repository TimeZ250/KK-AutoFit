using System;

namespace KKAutoFit
{
    // Residuals belong to a single Maker stance, never to the shoe profile.
    // Sample the unmodified support ankle each frame and the skinned sole only
    // while a stationary contact is converging.
    internal struct MakerSupport
    {
        internal const int Left=-1, Right=1, Both=2;
        internal int Side;
        internal float Lift,Pitch;
        string clip;
        int last,start,next,attempts;
        float anchor,forward,second,secondForward,targetLift,targetPitch,firstFloor,firstTilt;
        bool pending,confirmed,done,raised;
        internal bool Forefoot;
        internal bool Busy { get { return Side!=0 && !done; } }

        internal static int Candidate(float hips,float l,float r,float kl,float kr,float ul,float ur,float scale,
                                      bool toeStand=false)
        {
            float foot=Math.Min(l,r);
            if(!(scale>=.55f && scale<=1.8f && hips-foot>=.63f*scale &&
                 foot>=-.08f && foot<=.105f*scale))return 0;
            if(Math.Abs(l-r)<=.015f)
                return Math.Min(kl-l,kr-r)>=.26f*scale && Math.Min(ul,ur)>(toeStand?.72f:.93f) ? Both : 0;
            if(hips-foot<.70f*scale || Math.Min(kl,kr)<.18f*scale)return 0;
            if(l<r)return kl-l>=.28f*scale && ul>.94f?Left:0;
            return kr-r>=.28f*scale && ur>.94f?Right:0;
        }

        internal void Track(string action,int frame,int side,float l,float r,float lf,float rf,bool automatic,
                            float leftToe=1,float rightToe=1)
        {
            float y=side==Right?r:l, slope=side==Right?rf:lf;
            if(string.IsNullOrEmpty(action)) { this=new MakerSupport();return; }
            bool same=clip==action && frame>=last && frame-last<=2;
            if(side==0)
            {
                // In a continuing upright animation, losing the support
                // classification for a frame must not snap the body to zero.
                float carry=same && automatic?Lift:0;
                if(frame!=last)carry+=Bound(-carry,.004f);
                this=new MakerSupport { clip=action,last=frame,Lift=carry };
                return;
            }
            bool single=side!=Both && Math.Abs(l-r)>.12f;
            // A pitched foot with a horizontal toe is deliberate ball contact.
            // Preserve the animation's arch, even when both heels are high.
            bool tip=(side!=Right && lf<-.07f && Math.Abs(leftToe)<.08f) ||
                     (side!=Left && rf<-.07f && Math.Abs(rightToe)<.08f);
            if(!same || Side!=side || raised!=single)
            {
                float carry=same && automatic?Lift:0;
                this=new MakerSupport { clip=action,Side=side,start=frame,last=frame,next=frame+6,
                    Lift=carry,targetLift=Bound(carry,single?.075f:.040f),
                    anchor=y,forward=slope,second=r,secondForward=rf,raised=single,Forefoot=tip };
            }
            // A manual edit must move the displayed pose by exactly the
            // requested amount. Freeze the current residual until the pose changes.
            if(!automatic) { done=true;last=frame;return; }
            if(last==frame)return;
            last=frame;
            if(Math.Abs(y-anchor)>.004f || Math.Abs(slope-forward)>.045f || Forefoot!=tip ||
               (side==Both && (Math.Abs(r-second)>.004f || Math.Abs(rf-secondForward)>.045f)))
            {
                // Wait for the same foot to settle again. Dropping the previous
                // height in one frame is visible as a jump in breathing loops.
                anchor=y;forward=slope;second=r;secondForward=rf;Forefoot=tip;
                Recheck();next=frame+6;
                targetPitch=tip?0:Pitch;targetLift=Lift;
            }
            if(done)return;
            Lift+=Bound(targetLift-Lift,.004f);
            Pitch+=Bound(targetPitch-Pitch,1f);
            if(frame-start>66)done=true;
        }

        static float Bound(float n,float max) { return Math.Max(-max,Math.Min(max,n)); }
        internal void Recheck()
        {
            attempts=0;start=last;next=start+3;
            pending=confirmed=done=false;
        }
        internal bool TakeSample(int frame)
        {
            if(!Busy || frame!=last || frame<next || Math.Abs(Lift-targetLift)>.00001f ||
               Math.Abs(Pitch-targetPitch)>.01f)return false;
            next=frame+3;
            if(++attempts>7) { done=true;return false; }
            return true;
        }
        internal void Observe(bool valid,float rear,float front,float lowest,bool extended,float angle)
        {
            float floor=Math.Min(rear,front),tilt=front-rear;
            // A visibly raised second leg permits a larger translation of
            // the supporting foot. Reject ornaments and steep toe stands.
            float limit=raised?.075f:.040f;
            if(!valid || !((Math.Abs(tilt)<=.030f || (Forefoot && tilt<0 && tilt>=-.09f)) && floor-lowest<=.006f &&
                            Math.Abs(Lift-floor)<=limit))
            {
                pending=false;
                if(!confirmed && attempts<3)return;
                done=true;return;
            }
            if(!confirmed)
            {
                if(!pending || Math.Abs(floor-firstFloor)>.002f || Math.Abs(tilt-firstTilt)>.002f)
                { pending=true;firstFloor=floor;firstTilt=tilt;return; }
                confirmed=true;
            }
            float change=Math.Abs(tilt)<.0008f?0:Bound(tilt*(extended?210f:410f),4f);
            targetPitch=Forefoot?0:Bound(Pitch+change,raised?13f:5f);
            targetPitch=Math.Max(Pose.MinSupportAngle-angle,Math.Min(Pose.MaxAngle-angle,targetPitch));
            // The measurement already includes the current correction.
            targetLift=Bound(Lift-Math.Min(floor,lowest),limit);
            if(Math.Abs(targetPitch-Pitch)<.08f && Math.Abs(targetLift-Lift)<.0006f)done=true;
        }
    }
}
