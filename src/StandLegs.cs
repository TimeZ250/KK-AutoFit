using UnityEngine;

namespace KKAutoFit
{
    // Only the neutral Maker pose. No bone lengths, IK weights, ABMX entries or
    // saved coordinates are changed. Both legs share one vertical displacement.
    internal sealed class StandLegs
    {
        sealed class Leg
        {
            internal Transform thigh,knee,end;
            internal float flex,room;
            Vector3 target,pole,start;
            float upper,lower;
            Quaternion thigh0,knee0,end0,axis,thigh1,knee1,end1;
            internal void Bind(Transform waist,string side)
            {
                thigh=waist?waist.Find("cf_j_thigh00_"+side):null;
                knee=thigh?thigh.Find("cf_j_leg01_"+side):null;
                end=knee?knee.Find("cf_j_leg03_"+side):null;
            }
            internal bool Ready { get { return thigh && knee && end; } }
            // A failed two-bone solve can put both ankles level with the
            // pelvis and both knees above it in the neutral Maker clip.
            internal bool Folded(Vector3 up)
            {
                var a=knee.position-thigh.position;
                var b=end.position-knee.position;
                float length=a.magnitude+b.magnitude;
                flex=Vector3.Angle(a,b);
                return length>.45f && length<1.6f && flex>95f &&
                    Vector3.Dot(a,up)>length*.12f && Vector3.Dot(a+b,up)>-length*.10f;
            }
            internal void Unfold(Transform basis,Vector3 inward)
            {
                thigh0=thigh.localRotation;knee0=knee.localRotation;end0=end.localRotation;
                Vector3 down=-basis.up+inward*.045f;
                // Start in the rig's neutral axes to avoid inheriting a 180
                // degree twist from the folded solution. Keep all bone scales.
                thigh.rotation=basis.rotation;
                Point(thigh,knee,down+basis.forward*.020f);
                knee.rotation=basis.rotation;
                Point(knee,end,down-basis.forward*.050f);
                end.rotation=Quaternion.LookRotation(basis.forward-inward*.036f-basis.up*.013f,basis.up);
            }
            internal bool Measure(Vector3 up,Vector3 forward)
            {
                target=end.position;start=thigh.position;
                var a=knee.position-thigh.position;
                var b=target-knee.position;
                upper=a.magnitude;
                lower=b.magnitude;
                if(upper<.08f || lower<.08f || Vector3.Dot(-a,up)<upper*.7f || Vector3.Dot(-b,up)<lower*.7f) return false;
                flex=Vector3.Angle(a,b);
                if(!(flex>4.5f && flex<79f)) return false;
                var line=a+b;
                pole=Vector3.ProjectOnPlane(a,line).normalized;
                if(Vector3.Dot(pole,forward)<.65f) return false;
                axis=end.rotation;
                thigh0=thigh.localRotation;knee0=knee.localRotation;end0=end.localRotation;
                return true;
            }
            // Remeasure after rotation. In a scaled hierarchy the effective
            // world length of a segment changes as the parent turns.
            internal bool Reach(Vector3 up,float goal)
            {
                Vector3 line=target-start;
                upper=(knee.position-thigh.position).magnitude;
                lower=(end.position-knee.position).magnitude;
                float d2=upper*upper+lower*lower+2*upper*lower*Mathf.Cos(goal*Mathf.Deg2Rad);
                room=Mathf.Sqrt(d2-Vector3.ProjectOnPlane(line,up).sqrMagnitude)+Vector3.Dot(line,up);
                return room>=0 && room<(upper+lower)*.245f;
            }
            internal bool Straighten()
            {
                Vector3 line=target-thigh.position;
                float d=line.magnitude;
                if(d<.05f) return false;
                Vector3 along=line/d;
                float mid=(upper*upper-lower*lower+d*d)/(2*d);
                float r2=upper*upper-mid*mid;
                if(!(r2>0)) return false;
                Vector3 aim=along*mid+Vector3.ProjectOnPlane(pole,along).normalized*Mathf.Sqrt(r2);
                Point(thigh,knee,aim);
                Point(knee,end,target-knee.position);
                end.rotation=axis;
                return true;
            }
            // Solve in the joint parent's scaled coordinate system. A pure
            // world-space rotation can miss by centimetres on long-leg cards.
            static void Point(Transform joint,Transform child,Vector3 goal)
            {
                Transform p=joint.parent;
                Vector3 from=p.InverseTransformVector(child.position-joint.position);
                joint.localRotation=Quaternion.FromToRotation(from,p.InverseTransformVector(goal))*joint.localRotation;
            }
            internal Vector3 Residual { get { return target-end.position; } }
            internal float Bend { get { return Vector3.Angle(knee.position-thigh.position,end.position-knee.position); } }
            internal void Remember() { thigh1=thigh.localRotation;knee1=knee.localRotation;end1=end.localRotation; }
            static void Restore(Transform t,Quaternion old,Quaternion applied,bool rollback)
            {
                if(t && (rollback || Mathf.Abs(Quaternion.Dot(t.localRotation,applied))>.9999998f)) t.localRotation=old;
            }
            internal bool Overwritten()
            {
                return (thigh && Mathf.Abs(Quaternion.Dot(thigh.localRotation,thigh1))<.99999f) ||
                       (knee && Mathf.Abs(Quaternion.Dot(knee.localRotation,knee1))<.99999f) ||
                       (end && Mathf.Abs(Quaternion.Dot(end.localRotation,end1))<.99999f);
            }
            internal void Undo(bool rollback)
            {
                Restore(thigh,thigh0,thigh1,rollback);
                Restore(knee,knee0,knee1,rollback);
                Restore(end,end0,end1,rollback);
            }
        }

        readonly Leg left=new Leg(),right=new Leg();
        Transform root,hips;
        Vector3 previous,raised;
        bool applied;
        int frame=-1;
        float before,after;
        internal bool Active { get { return applied; } }
        internal string Status
        {
            get { return frame>=Time.frameCount-1 && before>0 ?
                string.Format("基本站姿 · 平均屈膝 {0:F1}° → {1:F1}°",before,after):""; }
        }
        internal void Clear()
        {
            Undo();root=hips=null;left.Bind(null,"L");right.Bind(null,"R");before=0;
        }
        internal void Undo()
        {
            frame=-1;
            if(!applied) return;
            applied=false;
            left.Undo(false);right.Undo(false);
            if(hips && (hips.localPosition-raised).sqrMagnitude<1e-12f) hips.localPosition=previous;
        }
        bool WasOverwritten()
        {
            if(!applied || frame!=Time.frameCount) return false;
            return (hips && (hips.localPosition-raised).sqrMagnitude>1e-8f) || left.Overwritten() || right.Overwritten();
        }
        // Independent of shoe recognition. IK and the late fallback can both
        // reach this entry, but a given skeleton is solved once per frame
        // unless another LateUpdate (e.g. KKABMX) overwrote it in between.
        internal static void Apply(ChaControl c)
        {
            if(!FitPlugin.Straight.Value || !c || !c.loadEnd || !c.objBodyBone) return;
            var ctl=c.GetComponent<FitController>();
            if(ctl && !ctl.Paused && ctl.enabled && (ctl.Legs.frame!=Time.frameCount || ctl.Legs.WasOverwritten()) && ctl.Bare.Basic(c.animBody))
                ctl.Legs.Run(c.objBodyBone.transform,c.transform);
        }
        void Run(Transform body,Transform basis)
        {
            if(frame==Time.frameCount && !WasOverwritten()) return;
            Undo();frame=Time.frameCount;before=0;
            if(root!=body || !hips || !left.Ready || !right.Ready)
            {
                root=body;
                hips=root.Find("cf_j_root/cf_n_height/cf_j_hips");
                if(!hips && root.parent) hips=root.parent.Find("cf_j_root/cf_n_height/cf_j_hips");
                if(!hips) return;
                var waist=hips.Find("cf_j_waist01/cf_j_waist02");
                left.Bind(waist,"L");right.Bind(waist,"R");
            }
            if(!left.Ready || !right.Ready) return;
            Vector3 up=basis.up,forward=basis.forward;
            if(left.Folded(up) && right.Folded(up) && Mathf.Abs(left.flex-right.flex)<22f &&
               GameContext.Maker)
            {
                Vector3 across=Vector3.ProjectOnPlane(right.thigh.position-left.thigh.position,up);
                if(across.magnitude<.06f || across.magnitude>.36f) return;
                previous=hips.localPosition;
                left.Unfold(basis,across.normalized);
                right.Unfold(basis,-across.normalized);
                try
                {
                    float l=basis.InverseTransformPoint(left.end.position).y;
                    float r=basis.InverseTransformPoint(right.end.position).y;
                    if(!(Mathf.Abs(l-r)<.012f && Mathf.Abs(l-.075f)<.80f &&
                        left.Bend<8f && right.Bend<8f))return;
                    hips.position+=basis.TransformVector(Vector3.up*(.075f-(l+r)*.5f));
                    raised=hips.localPosition;
                    left.Remember();right.Remember();
                    before=(left.flex+right.flex)*.5f;after=(left.Bend+right.Bend)*.5f;
                    applied=true;
                }
                finally
                {
                    if(!applied) {hips.localPosition=previous;left.Undo(true);right.Undo(true);}
                }
                return;
            }
            if(!left.Measure(up,forward) || !right.Measure(up,forward) || Mathf.Abs(left.flex-right.flex)>4f) return;
            float flex=Mathf.Min(left.flex,right.flex);
            // Blend into the correction near the lower threshold. The neutral
            // idle animation may repeatedly cross it while breathing.
            float goal=Mathf.Lerp(flex,4f,Mathf.SmoothStep(0,1,(flex-5f)/5f));
            if(flex-goal<.02f) return;
            previous=hips.localPosition;
            Vector3 baseHips=hips.position;
            try
            {
                for(int pass=0;pass<6;pass++)
                {
                    if(!left.Reach(up,goal) || !right.Reach(up,goal) || Mathf.Abs(left.room-right.room)>.006f) return;
                    float rise=Mathf.Min(left.room,right.room);
                    if(!(rise>0))return;
                    if(pass!=0){left.Undo(true);right.Undo(true);}
                    hips.position=baseHips+up*rise;
                    if(!left.Straighten() || !right.Straighten())return;
                    if(left.Residual.sqrMagnitude<4e-8f && right.Residual.sqrMagnitude<4e-8f)break;
                }
                if(!(left.Residual.sqrMagnitude<.000001f && right.Residual.sqrMagnitude<.000001f &&
                     left.Bend<=left.flex+.05f && right.Bend<=right.flex+.05f && left.Bend<14 && right.Bend<14)) return;
                raised=hips.localPosition;
                left.Remember();right.Remember();
                before=(left.flex+right.flex)*.5f;after=(left.Bend+right.Bend)*.5f;
                applied=true;
            }
            finally
            {
                if(!applied) { hips.localPosition=previous;left.Undo(true);right.Undo(true); }
            }
        }
    }
}
