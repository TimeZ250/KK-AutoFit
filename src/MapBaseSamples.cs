using System;

namespace KKAutoFit
{
    // A planted foot in a staggered idle can establish a small correction
    // for that action alone. Never turn it into a reusable rig offset.
    internal struct IdleSupport
    {
        string action;
        int side, last, count, tries;
        float initial;
        internal bool Live { get { return count>=3; } }
        internal static int Candidate(float hips,float l,float r,float kl,float kr,float ul,float ur,float scale)
        {
            float diff=Math.Abs(l-r), foot=Math.Min(l,r);
            if(!(diff>.015f && diff<=.045f && foot>=.012f && foot<=.065f &&
                 scale>=.55f && scale<=1.8f && hips-foot>=.68f*scale &&
                 Math.Min(kl-l,kr-r)>=.30f*scale && Math.Min(ul,ur)>.9f &&
                 (l<r?ul:ur)>.995f))return 0;
            return l<r?-1:1;
        }
        // Both forefeet can be planted while one heel is slightly raised.
        // Only used if the existing level-foot check rejected the tilt.
        internal const int Both=2;
        internal static bool ForePose(float hips,float l,float r,float kl,float kr,float ul,float ur,float scale)
        {
            float foot=Math.Min(l,r);
            return Math.Abs(l-r)<=.015f && foot>=.012f && foot<=.065f &&
                   scale>=.55f && scale<=1.8f && hips-foot>=.68f*scale &&
                   Math.Min(kl-l,kr-r)>=.30f*scale && Math.Min(ul,ur)>.94f && Math.Max(ul,ur)>.985f;
        }
        internal static bool ForePads(float l,float lt,float r,float rt)
        {
            float hi=Math.Max(lt,rt),lo=Math.Min(lt,rt);
            return Math.Abs(l-r)<=.002f && Math.Min(l,r)>=.003f && Math.Max(l,r)<=.022f &&
                   lo>=0 && lo<=.012f && hi>.016f && hi<=.024f;
        }
        internal static bool Pad(float support,float tilt,float other)
        {
            return support>=.003f && support<=.022f && Math.Abs(tilt)<=.005f &&
                   other>=support-.002f && other<=support+.050f;
        }
        internal bool Current(string key,int frame)
        {
            return action==key && !string.IsNullOrEmpty(key) && frame>=last && frame-last<=24;
        }
        internal bool SameFoot(int candidate) { return Live && candidate==side; }
        internal bool Maintain(string key,int frame)
        {
            if(!Live || !Current(key,frame) || frame-last>2)return false;
            last=frame;
            return true;
        }
        internal bool Begin(string key,int foot,int frame)
        {
            if(foot==0 || string.IsNullOrEmpty(key))return false;
            if(!Current(key,frame) || side!=foot) { count=tries=0;action=key;side=foot; }
            if(last==frame && tries!=0)return false;
            last=frame;
            return ++tries<=6;
        }
        internal bool Confirm(bool valid,float y)
        {
            if(!valid){count=0;return false;}
            if(count==0 || Math.Abs(y-initial)>.002f){count=0;initial=y;}
            return ++count>=3;
        }
    }

    // MapBaseLift persists across animations. Never learn a large offset from
    // one frame, two different actions, or samples separated by a long gap.
    internal struct MapBaseSamples
    {
        string action;
        int lastFrame,count;
        float first;
        internal bool Confirm(string clip,int frame,float y)
        {
            if(y<=.065f) { count=0;return true; }
            if(!FlagRule.MapIdle(clip) || !(y<=FlagRule.MapElevationLimit))
            { count=0;return false; }
            if(count==0 || action!=clip || frame<=lastFrame || frame-lastFrame>24 || Math.Abs(first-y)>.003f)
            { count=0;first=y; }
            action=clip;lastFrame=frame;
            return ++count>=3;
        }
    }
}
