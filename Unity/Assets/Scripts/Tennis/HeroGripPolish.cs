using UnityEngine;

namespace GolfArcade.Tennis
{
    /// Shared finger refinement. Golf preserves the closed authored grip and
    /// relaxes the arms around it without changing the club trajectory or bind rig.
    [DefaultExecutionOrder(1160), DisallowMultipleComponent]
    public sealed class HeroGripPolish : MonoBehaviour
    {
        public MatchHeroLook look;
        void LateUpdate() {
            if (!look) look=GetComponent<MatchHeroLook>();
            // Golf evaluates grip synchronously once per source pose.
            // Re-canonicalizing digits on an already rolled hand breaks that grip.
            // HERO GRIPS 12-01: the new heroes' hands are seated on the club once more here, last in the frame (after every LateUpdate that moves
            // the body: the clubs hang from the root, so a later shift of the body carried the hands off them)
            if (look && look.golfKit) { SeatGolfHands(look); return; }
            ApplyGrip(look);
            ApplyFreeHand(look,Time.deltaTime);
        }
        // (11-22: the name → bone lookup is cached: a string join and Enum.TryParse ran about a dozen times a frame per hero)
        static readonly System.Collections.Generic.Dictionary<(bool, string, string), int> boneIds = new System.Collections.Generic.Dictionary<(bool, string, string), int>();
        static Transform Bone(MatchHeroLook hero, bool left, string finger, string joint)
        {
            var key=(left,finger,joint);
            if(!boneIds.TryGetValue(key,out int id))
                boneIds[key]=id=System.Enum.TryParse<HumanBodyBones>((left ? "Left":"Right")+finger+joint,out var parsed) ? (int)parsed : -1;
            return id>=0 ? hero.Bone((HumanBodyBones)id):null;
        }
        /// Shared by reaction authoring: true anatomical hinge axes, including differently
        /// rolled intermediate/distal joints. Strength zero preserves the sampled pose.
        public static void ApplyFist(MatchHeroLook hero,bool left,float strength,float palmHeight=.68f)
        {
            if(!hero||strength<=0)return;
            if(HeroAuthoredHandPose.ApplyFist(hero,left,strength))return;
            // Keep the authored wrist pose: finger closure must not rotate the wrist seam.
            var rest=Rest(hero,palmHeight);var hand=hero.Bone(left ? HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            if(!hand)return;float w=Mathf.Clamp01(strength);string prefix=left ? "Left":"Right";
            string[] joints={"Proximal","Intermediate","Distal"};float[] curl={90,110,65};
            foreach(string digit in new[]{"Index","Middle","Ring","Little"}){
                var chain=new RestJoint[3];bool complete=true;
                for(int j=0;j<3;j++)if(!rest.TryGetValue(prefix+digit+joints[j],out chain[j])){complete=false;break;}
                if(!complete)continue;var original=new[]{chain[0].bone.localRotation,chain[1].bone.localRotation,chain[2].bone.localRotation};
                var angles=new[]{80f,100f,50f};
                void Set(int j,float a){angles[j]=a;chain[j].bone.localRotation=chain[j].local*Quaternion.AngleAxis(a,chain[j].hinge);}
                var target=hand.TransformPoint(chain[0].palmTarget);
                Vector3 Tip()=>chain[2].bone.TransformPoint(chain[2].tip);
                float Cost(){float e=(Tip()-target).sqrMagnitude;return e+1e-10f*((angles[0]-80)*(angles[0]-80)+(angles[1]-100)*(angles[1]-100)+(angles[2]-50)*(angles[2]-50));}
                // Complete three-joint anatomical search avoids the folded-chain local
                // minimum of a single-joint CCD pass. Pads target the real palm skin.
                var bestAngles=new float[3];float bestError=float.PositiveInfinity;
                for(float a=0;a<=100;a+=10){Set(0,a);for(float b=0;b<=140;b+=10){Set(1,b);for(float c=0;c<=80;c+=10){Set(2,c);float e=Cost();if(e<bestError){bestError=e;System.Array.Copy(angles,bestAngles,3);}}}}
                for(int j=0;j<3;j++)Set(j,bestAngles[j]);
                for(int pass=0;pass<4;pass++)for(int j=2;j>=0;j--){
                    float best=angles[j],error=float.PositiveInfinity,limit=j==0?105:j==1?140:85;
                    float lo=Mathf.Max(0,angles[j]-12),hi=Mathf.Min(limit,angles[j]+12);
                    for(float a=lo;a<=hi;a+=1){Set(j,a);float e=Cost();if(e<error){error=e;best=a;}}Set(j,best);
                }
                for(int j=0;j<3;j++)chain[j].bone.localRotation=Quaternion.Slerp(original[j],chain[j].bone.localRotation,w);
            }
            if(hero.body.sharedMesh.name.Contains("(continuous hands)"))ApplyThumbOpposition(hero,left,w);
        }
        static void ApplyThumbOpposition(MatchHeroLook hero,bool left,float strength)
        {
            var rest=Rest(hero);string prefix=left ? "Left":"Right";
            if(!rest.TryGetValue(prefix+"ThumbProximal",out var p)||!rest.TryGetValue(prefix+"ThumbIntermediate",out var m)||!rest.TryGetValue(prefix+"ThumbDistal",out var d))return;
            var hand=hero.Bone(left ? HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            var index=Bone(hero,left,"Index","Proximal");var middle=Bone(hero,left,"Middle","Proximal");var little=Bone(hero,left,"Little","Proximal");if(!hand||!index||!middle||!little)return;
            var palm=hand.TransformVector(p.palmNormal).normalized;
            var indexMid=Bone(hero,left,"Index","Intermediate");var target=Vector3.Lerp(index.position,indexMid.position,.65f)+palm*.008f;
            var old=new[]{p.bone.localRotation,m.bone.localRotation,d.bone.localRotation};p.bone.localRotation=p.local;
            float distance=Vector3.Distance(target,p.bone.position),best=float.PositiveInfinity,ma=0,da=0;
            // First choose joint flexion that makes the real thumb tip's basal
            // radius match the knuckle target; then oppose the basal pivot in 3D.
            for(float a=0;a<=140;a+=10)for(float b=0;b<=110;b+=10){
                m.bone.localRotation=m.local*Quaternion.AngleAxis(a,m.hinge);d.bone.localRotation=d.local*Quaternion.AngleAxis(b,d.hinge);
                float radius=Vector3.Distance(d.bone.TransformPoint(d.tip),p.bone.position);float e=(radius-distance)*(radius-distance); // geometric contact only
                if(e<best){best=e;ma=a;da=b;}
            }
            m.bone.localRotation=m.local*Quaternion.AngleAxis(ma,m.hinge);d.bone.localRotation=d.local*Quaternion.AngleAxis(da,d.hinge);
            var from=d.bone.TransformPoint(d.tip)-p.bone.position;var to=target-p.bone.position;
            if(from.sqrMagnitude>1e-8f&&to.sqrMagnitude>1e-8f){
                var turn=Matrix4x4.Translate(p.bone.position)*Matrix4x4.Rotate(Quaternion.FromToRotation(from,to))*Matrix4x4.Translate(-p.bone.position);var local=p.bone.parent.worldToLocalMatrix*turn*p.bone.localToWorldMatrix;Vector3 x=local.GetColumn(0),y=local.GetColumn(1),z=local.GetColumn(2);var scale=new Vector3(x.magnitude,y.magnitude,z.magnitude);if(Vector3.Dot(Vector3.Cross(x,y),z)<0)scale.x=-scale.x;p.bone.localPosition=local.GetColumn(3);p.bone.localRotation=Quaternion.LookRotation(z/scale.z,y/scale.y);p.bone.localScale=scale;
            }
            p.bone.localRotation=Quaternion.Slerp(old[0],p.bone.localRotation,strength);m.bone.localRotation=Quaternion.Slerp(old[1],m.bone.localRotation,strength);d.bone.localRotation=Quaternion.Slerp(old[2],d.bone.localRotation,strength);
        }
        /// Chat 4 (2026-10-17): the off hand when it is not on the racket. The clips carry one stiff finger pose for it (a claw with straight
        /// knuckles and bent tips, or a flat splayed paddle; left curl frozen at 63-68 deg in every run frame). Real players keep that hand
        /// soft (REFERENCES.md: t2hmOyh61_M, f7aHe4JHz3c, n1ilKdCCnpw - the off hand reaches out loose during the take-back and folds in on
        /// the finish), so its fingers ease toward a relaxed athletic curl. Fists (curl > 140 deg, the point emotes) and the hand on the
        /// racket are left alone; the serve's tossing hand is left to the toss.
        static readonly float[] RelaxCurl={22,32,16}, RelaxThumb={10,14,8};
        public const float RelaxWeight=.8f;
        static readonly System.Collections.Generic.Dictionary<MatchHeroLook,float> freeWeight=new();
#if UNITY_EDITOR
        static bool FreeHandOff=>System.Environment.GetEnvironmentVariable("HERO_FREE_HAND")=="0";
#else
        const bool FreeHandOff=false;
#endif
        static readonly string[] FourFingers={"Index","Middle","Ring","Little"};
        static readonly (string digit,float fan)[] LooseFan={("Index",-6f),("Ring",5f),("Little",10f)};
        public static void ApplyFreeHand(MatchHeroLook hero,float dt)
        {
            if(!hero||hero.golfKit||!hero.racketGrip||FreeHandOff)return;   // (PERF 12-04: the environment was read every frame per hero on the phone)
            var hand=hero.Bone(HumanBodyBones.LeftHand);if(!hand)return;
            var rest=Rest(hero);
            // off the racket: farther than a hand's length from the handle / throat line
            var g=hero.racketGrip;var axis=g.up.normalized;var d=hand.position-g.position;float along=Mathf.Clamp(Vector3.Dot(d,axis),-.05f,.35f*Mathf.Abs(g.lossyScale.y));
            float off=Mathf.InverseLerp(.10f,.17f,(d-axis*along).magnitude);
            // a fist stays a fist
            float curl=0;int n=0;
            foreach(string digit in FourFingers){
                var p=Bone(hero,true,digit,"Proximal");var m=Bone(hero,true,digit,"Intermediate");var t=Bone(hero,true,digit,"Distal");if(!p||!m||!t)continue;
                curl+=Vector3.Angle(p.position-hand.position,m.position-p.position)+Vector3.Angle(m.position-p.position,t.position-m.position);n++;
            }
            if(n>0&&curl/n>140)off=0;
            float target=off*RelaxWeight;
            if(!freeWeight.TryGetValue(hero,out var w))w=target;
            w=Mathf.MoveTowards(w,target,(dt>0?dt:1f/60)/.15f);freeWeight[hero]=w;
            if(w<=.001f)return;
            var leftDigits=Digits(hero,true);
            for(int f=0;f<WrapDigitNames.Length;f++){string digit=WrapDigitNames[f];
                for(int j=0;j<3;j++){
                    var r=leftDigits[f*3+j];if(r==null)continue;
                    float angle=(digit=="Thumb"?RelaxThumb:RelaxCurl)[j]+(digit=="Little"?6:digit=="Ring"?3:0);   // the outer fingers curl a little more, as in a loose hand
                    var relaxed=r.local*Quaternion.AngleAxis(CurlSign(hero,true)*angle,r.hinge);
                    r.bone.localRotation=Quaternion.Slerp(r.bone.localRotation,relaxed,w);
                }}
            // a loose hand fans its fingers only slightly: pull each finger's spread toward a small fan round the middle finger
            // (index -6, ring +5, little +10 deg in the palm plane), about the palm normal only, so the curl above is kept
            if(!rest.TryGetValue("LeftMiddleProximal",out var mid)||!rest.TryGetValue("LeftMiddleIntermediate",out var midI))return;
            var pn=hand.TransformDirection(mid.palmNormal).normalized;
            var dm=Vector3.ProjectOnPlane(midI.bone.position-mid.bone.position,pn);
            foreach(var (digit,fan) in LooseFan){
                int fi=digit=="Index"?0:digit=="Ring"?2:3;var p=leftDigits[fi*3];var pi=leftDigits[fi*3+1];if(p==null||pi==null)continue;
                var df=Vector3.ProjectOnPlane(pi.bone.position-p.bone.position,pn);if(df.sqrMagnitude<1e-8f||dm.sqrMagnitude<1e-8f)continue;
                float current=Vector3.SignedAngle(dm,df,pn);float side=Mathf.Sign(current==0?fan:current);
                float want=Mathf.Abs(fan)*side;   // keep each finger on its own side of the middle finger
                p.bone.rotation=Quaternion.AngleAxis((want-current)*w,pn)*p.bone.rotation;
            }
        }
        static void Turn(Transform bone,Vector3 direction,Vector3 palm,float degrees)
        {
            var axis=Vector3.Cross(direction.normalized,palm).normalized;
            if(axis.sqrMagnitude>.5f)bone.rotation=Quaternion.AngleAxis(degrees,axis)*bone.rotation;
        }
        /// One sampled pose in, one corrected pose out. Export uses this exact helper before
        /// skinning every base/clip sample, so the native locker gets the same grip.
        public static void ApplyGrip(MatchHeroLook hero)
        {
            if(!hero)return;
            if(hero.golfKit){ApplyGolfGrip(hero);return;}
            if(!hero.racketGrip)return;
            var hand=hero.Bone(HumanBodyBones.RightHand);if(!hand)return;
            var grip=hero.racketGrip;
            if(Vector3.Distance(hand.position,grip.position)>.145f)return; // released prop
            // Bald-base pass 2026-10-12: the fingers and thumb close on the real handle instead of lying straight across it
            // (the old radial nudge assumed a 17 mm handle before the 1.3x racket scale, i.e. 22 mm, and skipped tips already inside it).
            // The handle's own centre is measured on the Grip mesh, so a re-seated racket (HeroRacketSeat) is followed.
            var handle=Handle(hero);float scale=Mathf.Abs(grip.lossyScale.x);
            var axis=grip.up.normalized;var origin=grip.TransformPoint(new Vector3(handle.centre.x,0,handle.centre.y));
            // GRIP PASS 11-24: the wrap starts from the remade hand's own relaxed shape, not the clips' finger keys (authored on the old hands:
            // his index stayed straight along the handle, already touching it, so the wrap could not curl it round)
            if(GolfGripV2){foreach(var rj in Digits(hero,false))if(rj!=null&&rj.bone)rj.bone.localRotation=rj.local;}
            WrapDigits(hero,false,origin,axis,handle.radius*scale,handle.start*scale,handle.end*scale);
            if(hero.IsHero1130&&HeroGripSeat.On){
                ThumbOnto(hero,false,origin,axis,handle.radius*scale,handle.start*scale,handle.end*scale);
                // HERO GRIPS 12-01 (reference: the two-handed backhand, both hands stacked on the handle): the left hand on the handle closes
                // on it too, eased in from 5 cm off the handle to 2 cm, so it never pops (the clips kept its classic-hand fingers, open on it)
                var lh=hero.Bone(HumanBodyBones.LeftHand);var lm=Bone(hero,true,"Middle","Proximal");
                if(lh&&lm){
                    var c=(lh.position+lm.position)*.5f-origin;float t=Vector3.Dot(c,axis);float ext=handle.end*scale+.05f*scale;
                    float gap=(c-axis*t).magnitude-handle.radius*scale;
                    float w=t>handle.start*scale-.02f*scale&&t<ext?1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.02f*scale,.05f*scale,gap)):0;
                    if(w>.001f){
                        var rest=Rest(hero);var bones=new System.Collections.Generic.List<(Transform b,Quaternion q)>();
                        foreach(var f in WrapDigitNames)foreach(var j in WrapJoints)if(rest.TryGetValue("Left"+f+j,out var rj)&&rj.bone){bones.Add((rj.bone,rj.bone.localRotation));rj.bone.localRotation=rj.local;}
                        WrapDigits(hero,true,origin,axis,handle.radius*scale,handle.start*scale,ext);
                        ThumbOnto(hero,true,origin,axis,handle.radius*scale,handle.start*scale,ext);
                        if(w<.999f)foreach(var (b,q) in bones)b.localRotation=Quaternion.Slerp(q,b.localRotation,w);
                    }
                }
            }
        }
        /// LEAD PALM 12-01: the lead fingers wrapped on the shaft from their rest shape (as the seat's step 3 will), and how far (metres) the
        /// index / middle fingertips then stay off the grip surface (the larger of the two); used to choose how to clear the lead palm.
        static float LeadFingerGap(MatchHeroLook hero,Vector3 origin,Vector3 axis,float radius,float start,float end)
        {
            var rest=Rest(hero);foreach(var rj in Digits(hero,true))if(rj!=null&&rj.bone)rj.bone.localRotation=rj.local;
            WrapDigits(hero,true,origin,axis,radius,start,end);
            float worst=0;
            foreach(var f in new[]{"Index","Middle"}){
                if(!rest.TryGetValue("Left"+f+"Distal",out var d)||d.skin==null)continue;var m=d.bone.localToWorldMatrix;float best=float.PositiveInfinity;
                foreach(var q in d.skin){var v=m.MultiplyPoint3x4(q)-origin;float t=Vector3.Dot(v,axis);best=Mathf.Min(best,(v-axis*t).magnitude-radius);}
                worst=Mathf.Max(worst,best);
            }
            return worst;
        }
        /// HERO GRIPS 12-01: how deep (metres) the palm skin (HeroGripSeat's palm points) sits inside a cylinder.
        static float PalmDepth(Transform hand,HeroGripSeat.Hand hs,Vector3 origin,Vector3 axis,float radius,float start,float end,float band=-1)
        {
            if(Fast){
                // PERF 12-04: the same maximum (radius - the nearest palm point's distance from the axis), one square root instead of one per point
                var w=hand.localToWorldMatrix;float m00=w.m00,m01=w.m01,m02=w.m02,m10=w.m10,m11=w.m11,m12=w.m12,m20=w.m20,m21=w.m21,m22=w.m22;
                float tx=w.m03-origin.x,ty=w.m13-origin.y,tz=w.m23-origin.z,ax=axis.x,ay=axis.y,az=axis.z,best=float.MaxValue;
                var palm=hs.palm;var pa=hs.pa;
                for(int i=0;i<palm.Length;i++){
                    if(band>=0&&Mathf.Abs(pa[i]-band)>.18f)continue;
                    var q=palm[i];float vx=m00*q.x+m01*q.y+m02*q.z+tx,vy=m10*q.x+m11*q.y+m12*q.z+ty,vz=m20*q.x+m21*q.y+m22*q.z+tz;
                    float t=vx*ax+vy*ay+vz*az;if(t<start||t>end)continue;
                    float rx=vx-ax*t,ry=vy-ay*t,rz=vz-az*t,r2=rx*rx+ry*ry+rz*rz;if(r2<best)best=r2;
                }
                return radius>0&&best<radius*radius?radius-Mathf.Sqrt(best):0;
            }
            float pen=0;var m=hand.localToWorldMatrix;
            for(int i=0;i<hs.palm.Length;i++){var q=hs.palm[i];if(band>=0&&Mathf.Abs(hs.pa[i]-band)>.18f)continue;/* (golf: the band round the pocket; the heel pad rests over the other hand) */var v=m.MultiplyPoint3x4(q)-origin;float t=Vector3.Dot(v,axis);if(t<start||t>end)continue;pen=Mathf.Max(pen,radius-(v-axis*t).magnitude);}
            return pen;
        }
        /// HERO GRIPS 12-01 (reference: the thumb wraps over the handle / lies down the shaft): the new heroes' thumb hinges (WrapDigits' bind
        /// axes) swing it past the handle, so it rested in the air 50 mm off. Each thumb joint, base first, turns about the axis that carries
        /// it straight toward the handle's centre line, in 2 degree steps, until its skin is within 1 mm of the surface (never inside).
        static void ThumbOntoSlow(MatchHeroLook hero,bool left,Vector3 origin,Vector3 axis,float radius,float start,float end)
        {
            var rest=Rest(hero);string prefix=left?"Left":"Right";var joints=new RestJoint[3];
            for(int j=0;j<3;j++)if(!rest.TryGetValue(prefix+"Thumb"+WrapJoints[j],out joints[j])||joints[j].skin==null||joints[j].skin.Length==0)return;
            float Sdf(Vector3 p){var v=p-origin;float t=Vector3.Dot(v,axis);float radial=(v-axis*t).magnitude-radius;float cap=t<start?start-t:t>end?t-end:0;return cap>0?Mathf.Sqrt(Mathf.Max(radial,0)*Mathf.Max(radial,0)+cap*cap):radial;}
            float Min(int from){float best=float.PositiveInfinity;for(int k=from;k<3;k++){var m=joints[k].bone.localToWorldMatrix;foreach(var q in joints[k].skin)best=Mathf.Min(best,Sdf(m.MultiplyPoint3x4(q)));}return best;}
            // the tip pad is what must reach the handle (the thumb's root next to the palm never moves); the whole thumb only guards against sinking in
            float Pad(){var m=joints[2].bone.localToWorldMatrix;float best=float.PositiveInfinity;foreach(var q in joints[2].skin)best=Mathf.Min(best,Sdf(m.MultiplyPoint3x4(q)));return best;}
            float[] limit={60,80,100};
            for(int pass=0;pass<3;pass++)for(int j=0;j<3;j++){
                if(Pad()<=.001f)break;
                var b=joints[j].bone;var tip=j<2?joints[j+1].bone.position:b.TransformPoint(joints[2].tip);var dir=tip-b.position;
                var v=b.position-origin;var toAxis=-(v-axis*Vector3.Dot(v,axis));var ax=Vector3.Cross(dir,toAxis);if(ax.sqrMagnitude<1e-12f)continue;ax.Normalize();
                var from=b.rotation;float bestA=0,bestD=Pad();
                for(float a=2;a<=limit[j];a+=2){
                    b.rotation=Quaternion.AngleAxis(a,ax)*from;
                    if(Min(j)<-.0035f)break;   // would pass into the handle (2.5 mm of soft press allowed: 1.2 stopped the turned lead thumb 4-5 mm short)
                    float d=Pad();if(d<bestD){bestD=d;bestA=a;}
                    if(d<=.001f)break;
                }
                b.rotation=Quaternion.AngleAxis(bestA,ax)*from;
#if UNITY_EDITOR
                if(System.Environment.GetEnvironmentVariable("GRIP_WRAP_LOG")=="1"&&Time.frameCount%30==0)Debug.Log($"[ThumbLog] {(hero.female?"F":"M")} {prefix} joint {j}: turned {bestA:0} deg, pad {bestD*1000:0.0} mm");
#endif
            }
        }
        /// Baked supporting fingers for the reference two-handed backhand.
        public static void ApplySupportGrip(MatchHeroLook hero)
        {
            if(!hero||hero.golfKit||!hero.racketGrip)return;
            var hand=hero.Bone(HumanBodyBones.LeftHand);var upper=hero.Bone(HumanBodyBones.RightUpperArm);var lower=hero.Bone(HumanBodyBones.RightLowerArm);
            if(!hand||!upper||!lower)return;float scale=Vector3.Distance(upper.position,lower.position)/.2383f;
            var goal=hero.racketGrip.position+hero.racketGrip.TransformDirection(hero.stringUpLocal)*(.105f*scale);
            if(Vector3.Distance(hand.TransformPoint(new Vector3(0,.075f*scale,0)),goal)>.035f)return;
            var digits=new System.Collections.Generic.List<Transform>();var original=new System.Collections.Generic.List<Quaternion>();
            foreach(string digit in new[]{"Index","Middle","Ring","Little"})foreach(string joint in new[]{"Proximal","Intermediate","Distal"}){
                var bone=Bone(hero,true,digit,joint);if(bone){digits.Add(bone);original.Add(bone.localRotation);}
            }
            FitDigits(hero,true,hero.racketGrip.position,hero.racketGrip.up.normalized,.017f*Mathf.Abs(hero.racketGrip.lossyScale.x),.006f,24,32);
            for(int i=0;i<digits.Count;i++)digits[i].localRotation=Quaternion.RotateTowards(original[i],digits[i].localRotation,10);
        }
        sealed class GolfGripData { public Transform grip;public SkinnedMeshRenderer[] clubs;public Vector3[] ends;public GolfWristResult[] wrists = new GolfWristResult[2];public Transform[] solvedBones;public Matrix4x4[] solvedPose; }
        sealed class GolfWristResult {
            public Vector3 shoulder, elbow, wrist, grip, shaft;
            public Quaternion upperRotation, lowerRotation, handRotation;
        }
        static readonly System.Collections.Generic.Dictionary<MatchHeroLook,GolfGripData> golfData=new();
        sealed class RestJoint { public Transform bone;public Quaternion local;public Vector3 hinge,tip,palmTarget,palmNormal;public Vector3[] skin;public int[] skinBin; }
        static readonly System.Collections.Generic.Dictionary<MatchHeroLook,System.Collections.Generic.Dictionary<string,RestJoint>> restData=new();
        void OnDestroy(){if(look){curlSign.Remove((look,true));curlSign.Remove((look,false));flexSign.Remove((look,true));flexSign.Remove((look,false));golfData.Remove(look);restData.Remove(look);wrapMemory.Remove((look,false));wrapMemory.Remove((look,true));golfShaft.Remove(look);handles.Remove(look);digitJoints.Remove((look,false));digitJoints.Remove((look,true));}}
        static System.Collections.Generic.Dictionary<string,RestJoint> Rest(MatchHeroLook hero,float palmHeight=.68f)
        {
            if(restData.TryGetValue(hero,out var found))return found;
            var result=new System.Collections.Generic.Dictionary<string,RestJoint>();
            hero.body.sharedMesh=HeroHandWeights.Prepare(hero.body,hero.female);
            var body=hero.body;var bind=body.sharedMesh.bindposes;var palette=body.bones;
            var matrix=new System.Collections.Generic.Dictionary<Transform,Matrix4x4>();
            for(int i=0;i<palette.Length;i++)matrix[palette[i]]=bind[i].inverse;
            foreach(bool left in new[]{false,true}){
                var hand=hero.Bone(left ? HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
                var index=Bone(hero,left,"Index","Proximal");var little=Bone(hero,left,"Little","Proximal");var middle=Bone(hero,left,"Middle","Proximal");
                if(!hand||!index||!little||!middle||!matrix.ContainsKey(hand))continue;
                Vector3 P(Transform b)=>matrix[b].GetColumn(3);
                var toHand=matrix[hand].inverse;
                Vector3 H(Transform b)=>toHand.MultiplyPoint3x4(P(b));
                var palm=Vector3.Cross((H(index)-H(little)).normalized,H(middle).normalized).normalized; // actual single-joint evaluated proof: left flexion is the opposite old sign
                foreach(string digit in new[]{"Index","Middle","Ring","Little","Thumb"})foreach(string joint in new[]{"Proximal","Intermediate","Distal"}){
                    var b=Bone(hero,left,digit,joint);if(!b||!matrix.ContainsKey(b)||!matrix.ContainsKey(b.parent))continue;
                    var next=joint=="Proximal" ? Bone(hero,left,digit,"Intermediate"):joint=="Intermediate" ? Bone(hero,left,digit,"Distal"):null;
                    var fingerToHand=toHand*matrix[b];
                    var direction=next ? H(next)-H(b):fingerToHand.MultiplyVector(Vector3.up);
                    var axis=Vector3.Cross(direction.normalized,palm).normalized;
                    var record=new RestJoint{bone=b,palmNormal=palm,local=(matrix[b.parent].inverse*matrix[b]).rotation,hinge=fingerToHand.inverse.MultiplyVector(axis).normalized};
                    var proximal=Bone(hero,left,digit,"Proximal");
                    var proximalPoint=H(proximal);var proximalMid=Bone(hero,left,digit,"Intermediate");var flexionAxis=Vector3.Cross((H(proximalMid)-proximalPoint).normalized,palm).normalized;var palmAim=proximalPoint+Vector3.ProjectOnPlane(Vector3.up*(proximalPoint.y*(palmHeight-1)),flexionAxis);var palmPoints=new System.Collections.Generic.List<Vector3>();float bestPlane=float.PositiveInfinity;
                    int handPalette=System.Array.IndexOf(palette,hand);var bodyVertices=body.sharedMesh.vertices;var bodyWeights=body.sharedMesh.boneWeights;
                    for(int v=0;v<bodyWeights.Length;v++){var bw=bodyWeights[v];float amount=(bw.boneIndex0==handPalette?bw.weight0:0)+(bw.boneIndex1==handPalette?bw.weight1:0)+(bw.boneIndex2==handPalette?bw.weight2:0)+(bw.boneIndex3==handPalette?bw.weight3:0);if(amount<.8f)continue;var h=bind[handPalette].MultiplyPoint3x4(bodyVertices[v]);float distance=Vector3.ProjectOnPlane(h-palmAim,palm).sqrMagnitude;if(distance<bestPlane){bestPlane=distance;}palmPoints.Add(h);}
                    var surface=palmAim;float front=float.NegativeInfinity;foreach(var h in palmPoints)if(Vector3.ProjectOnPlane(h-palmAim,palm).sqrMagnitude<bestPlane+.000004f&&Vector3.Dot(h,palm)>front){surface=h;front=Vector3.Dot(h,palm);}
                    record.palmTarget=surface-flexionAxis*Vector3.Dot(surface-proximalPoint,flexionAxis)+palm*(hero.female?.0035f:.0040f);
                    if(joint=="Distal"){
                        int indexInPalette=System.Array.IndexOf(palette,b);var vertices=body.sharedMesh.vertices;var weights=body.sharedMesh.boneWeights;var tips=new System.Collections.Generic.List<Vector3>();float max=0;
                        for(int v=0;v<weights.Length;v++){var w=weights[v];float weight=(w.boneIndex0==indexInPalette?w.weight0:0)+(w.boneIndex1==indexInPalette?w.weight1:0)+(w.boneIndex2==indexInPalette?w.weight2:0)+(w.boneIndex3==indexInPalette?w.weight3:0);
                            if(weight<.4f)continue;var point=bind[indexInPalette].MultiplyPoint3x4(vertices[v]);tips.Add(point);max=Mathf.Max(max,point.magnitude);}
                        var sum=Vector3.zero;int count=0;foreach(var point in tips)if(point.magnitude>max*.8f){sum+=point;count++;}
                        record.tip=count>0 ? sum/count:Vector3.up*.018f;
                    }
                    record.skin=SkinSamples(body,System.Array.IndexOf(palette,b),out record.skinBin);
                    result[b.name]=record;
                }
            }
            restData[hero]=result;return result;
        }
        static float GolfRollPower8(float value)
        {
            float squared = value * value; squared *= squared; return squared * squared;
        }
        // Pose-local Gauss-Newton step, smoothly bounded before solving the arm.
        // No angle search, previous-frame state, or final feasibility rejection.
        static void ApplyGolfWristRoll(MatchHeroLook hero, GolfGripData data, bool left, Vector3 axis, float scale)
        {
            var upper = hero.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var lower = hero.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var hand = hero.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var middle = Bone(hero, left, "Middle", "Proximal");
            if (!upper || !lower || !hand || !middle || scale < .0001f) return;
            var shoulder = upper.position; var handRotation = hand.rotation;
            var clubPosition = data.grip.position; var clubRotation = data.grip.rotation;
            // Model metres keep the bound independent of the locker/game scale.
            var e = (lower.position - shoulder) / scale;
            var h = (hand.position - shoulder) / scale;
            var c = (clubPosition - shoulder) / scale;
            var palm = (middle.position - hand.position).normalized;
            axis.Normalize();
            float a = e.magnitude, b = (h - e).magnitude, d = h.magnitude;
            if (a <= 0 || b <= 0 || d <= 0) return;
            var forward = h / d; float along = Vector3.Dot(e, forward);
            var pole = e - forward * along; float radius = pole.magnitude;
            float margin = Mathf.Min(a + b - d, d - Mathf.Abs(a - b));
            // At a degenerate arm the continuous safe roll tends to zero.
            if (margin <= 0 || radius <= 0) return;
            var normal = pole / radius; var forearm = (h - e) / b;
            float originalAngle = Vector3.Angle(forearm, palm);
            float activation = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(35, 50, originalAngle));
            var handDerivative = Vector3.Cross(axis, h - c);
            float distanceDerivative = Vector3.Dot(forward, handDerivative);
            var forwardDerivative = (handDerivative - forward * distanceDerivative) / d;
            float alongDerivative = .5f * (1 - (a * a - b * b) / (d * d)) * distanceDerivative;
            float radiusDerivative = -along * alongDerivative / Mathf.Max(radius, 1e-12f);
            var elbowDerivative = forward * alongDerivative + forwardDerivative * along + normal * radiusDerivative
                - forward * (radius * Vector3.Dot(normal, forwardDerivative));
            var forearmDerivative = (handDerivative - elbowDerivative) / b;
            var palmDerivative = Vector3.Cross(axis, palm);
            float gradient = Vector3.Dot(forearmDerivative, palm) + Vector3.Dot(forearm, palmDerivative);
            float rawRoll = gradient / ((forearmDerivative - palmDerivative).sqrMagnitude + .12f + 15.23f * elbowDerivative.sqrMagnitude);

            // Every wrist on this orbit stays within q0 of its source. Over that
            // ball, sensitivity bounds elbow displacement / wrist displacement.
            // See continuous-review/CONTINUITY.md for the geometric derivation.
            float q0 = .5f * margin, dMin = d - q0, dMax = d + q0;
            float lMin = (a * a - b * b + dMin * dMin) / (2 * dMin);
            float lMax = (a * a - b * b + dMax * dMax) / (2 * dMax);
            float rMin = Mathf.Sqrt(Mathf.Max(1e-24f, Mathf.Min(a * a - lMin * lMin, a * a - lMax * lMax)));
            float lPrime = Mathf.Max(Mathf.Abs(.5f * (1 - (a * a - b * b) / (dMin * dMin))),
                Mathf.Abs(.5f * (1 - (a * a - b * b) / (dMax * dMax))));
            float sensitivity = a * (1 / Mathf.Sqrt(d * d - q0 * q0) + lPrime / rMin);
            float radial = Vector3.Cross(axis, h - c).magnitude;
            const float limit = .04f;
            float rate0 = 4 / Mathf.PI, rate1 = radial / limit, rate2 = radial / q0, rate3 = radial * sensitivity / limit;
            float rate = Mathf.Max(Mathf.Max(rate0, rate1), Mathf.Max(rate2, rate3));
            float rollCap = 1 / (rate * Mathf.Pow(GolfRollPower8(rate0 / rate) + GolfRollPower8(rate1 / rate)
                + GolfRollPower8(rate2 / rate) + GolfRollPower8(rate3 / rate), .125f));
            float roll = rollCap * (float)System.Math.Tanh(rawRoll / rollCap) * activation;
            var turn = Quaternion.AngleAxis(roll * Mathf.Rad2Deg, axis);
            var targetHand = c + turn * (h - c);
            float targetDistance = targetHand.magnitude;
            var targetForward = targetHand / targetDistance;
            float targetAlong = (a * a - b * b + targetDistance * targetDistance) / (2 * targetDistance);
            // Transport the source elbow plane: projecting the old elbow into
            // each trial plane created a second discontinuity near straight arms.
            var cross = Vector3.Cross(forward, targetForward);
            var targetNormal = normal + Vector3.Cross(cross, normal)
                + Vector3.Cross(cross, Vector3.Cross(cross, normal)) / (1 + Vector3.Dot(forward, targetForward));
            var targetElbow = targetForward * targetAlong
                + targetNormal * Mathf.Sqrt(Mathf.Max(0, a * a - targetAlong * targetAlong));
            var bestElbow = shoulder + targetElbow * scale;
            var bestWrist = shoulder + targetHand * scale;
            if (System.Environment.GetEnvironmentVariable("VISUAL_GOLF_WRIST_AUDIT") == "1")
                Debug.Log($"[GolfWristRoll] {(hero.female ? "Female" : "Male")} {(left ? "Left" : "Right")} angle={originalAngle:F3} roll={roll * Mathf.Rad2Deg:F3} scale={scale:F6} wristDelta={(targetHand-h).magnitude * scale:F6} elbowDelta={(targetElbow-e).magnitude * scale:F6} axis={axis:F6}");
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, bestElbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, bestWrist - lower.position) * lower.rotation;
            hand.SetPositionAndRotation(bestWrist, turn * handRotation);
            // The sampled digit local transforms are untouched. Preserve the
            // club explicitly, including rigs that parent it beneath a hand.
            data.grip.SetPositionAndRotation(clubPosition, clubRotation);
        }
        // Swing the elbow on its two-bone reach circle toward the palm axis.
        // Hands, fingers and club stay pinned; segment lengths remain unchanged.
        // Smooth torque/caps avoid frame-to-frame angle-search switches.
        static void RelaxGolfElbow(MatchHeroLook hero, GolfGripData data, bool left, float scale)
        {
            var upper=hero.Bone(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
            var lower=hero.Bone(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
            var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            var middle=Bone(hero,left,"Middle","Proximal");
            if(!upper||!lower||!hand||!middle||scale<.0001f)return;
            var shoulder=upper.position;var wrist=hand.position;var elbow=lower.position;
            var forward=(wrist-shoulder).normalized;var palm=(middle.position-wrist).normalized;
            var centre=shoulder+forward*Vector3.Dot(elbow-shoulder,forward);
            var radial=elbow-centre;float radius=radial.magnitude;
            if(radius<.00001f)return;
            var desired=Vector3.ProjectOnPlane(-palm,forward);
            float projection=desired.magnitude;if(projection<.00001f)return;
            desired/=projection;var normal=radial/radius;
            float activation=Mathf.SmoothStep(0,1,Mathf.InverseLerp(30,55,Vector3.Angle(wrist-elbow,palm)));
            float torque=Vector3.Dot(Vector3.Cross(normal,desired),forward)/(1.3f+Vector3.Dot(normal,desired));
            // <=45 degrees and <=80 mm of elbow travel in model metres.
            float angleRate=1/.785398f,travelRate=radius/(.08f*scale);
            float rate=Mathf.Max(angleRate,travelRate);
            float cap=1/(rate*Mathf.Pow(GolfRollPower8(angleRate/rate)+GolfRollPower8(travelRate/rate),.125f));
            float turn=cap*(float)System.Math.Tanh(2*torque/cap)*activation*projection;
            var target=centre+Quaternion.AngleAxis(turn*Mathf.Rad2Deg,forward)*radial;
            var handRotation=hand.rotation;var clubPosition=data.grip.position;var clubRotation=data.grip.rotation;
            upper.rotation=Quaternion.FromToRotation(elbow-shoulder,target-shoulder)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,wrist-lower.position)*lower.rotation;
            hand.SetPositionAndRotation(wrist,handRotation);
            data.grip.SetPositionAndRotation(clubPosition,clubRotation);
        }
        // Carry the closed hand around the shaft, retaining every finger's
        // cylinder radius and station. Fit the wrist and elbow together instead
        // of leaving a sharply cocked wrist after the torso clearance solve.
        static void FitFemaleGolfWrist(MatchHeroLook hero,GolfGripData data,bool left,Vector3 shaft,float scale)
        {
            var upper=hero.Bone(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
            var lower=hero.Bone(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
            var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            var middle=Bone(hero,left,"Middle","Proximal");if(!upper||!lower||!hand||!middle)return;
            var shoulder=upper.position;var wrist=hand.position;var elbow=lower.position;var rotation=hand.rotation;
            var origin=data.grip.position;var clubRotation=data.grip.rotation;var palm=(middle.position-wrist).normalized;
            float a=Vector3.Distance(shoulder,elbow),b=Vector3.Distance(elbow,wrist);
            float Cost(float degrees) {
                var turn=Quaternion.AngleAxis(degrees,shaft);var target=origin+turn*(wrist-origin);var direction=target-shoulder;float d=direction.magnitude;
                float violation=Mathf.Max(0,d-(a+b-.00002f))+Mathf.Max(0,Mathf.Abs(a-b)+.00002f-d);
                d=Mathf.Clamp(d,Mathf.Abs(a-b)+.00002f,a+b-.00002f);direction.Normalize();
                float along=(a*a-b*b+d*d)/(2*d),radius=Mathf.Sqrt(Mathf.Max(0,a*a-along*along));var p=turn*palm;
                float cosine=((d-along)*Vector3.Dot(direction,p)+radius*Vector3.ProjectOnPlane(p,direction).magnitude)/b;
                float excess=Mathf.Max(0,Mathf.Acos(Mathf.Clamp(cosine,-1,1))-35*Mathf.Deg2Rad);
                return excess*excess+degrees*degrees*.000008f+violation*violation*100000/(scale*scale);
            }
            float best=0,cost=Cost(0);for(int angle=-90;angle<=90;angle+=5){float c=Cost(angle);if(c<cost){best=angle;cost=c;}}
            float lo=Mathf.Max(-90,best-5),hi=Mathf.Min(90,best+5);
            for(int i=0;i<16;i++){float x=Mathf.Lerp(lo,hi,1f/3),y=Mathf.Lerp(lo,hi,2f/3);if(Cost(x)<Cost(y))hi=y;else lo=x;}
            var roll=Quaternion.AngleAxis((lo+hi)*.5f,shaft);var destination=origin+roll*(wrist-origin);var axis=(destination-shoulder).normalized;float distance=Vector3.Distance(destination,shoulder);
            float run=(a*a-b*b+distance*distance)/(2*Mathf.Max(distance,.00001f));float height=Mathf.Sqrt(Mathf.Max(0,a*a-run*run));
            var oldPole=Vector3.ProjectOnPlane(elbow-shoulder,axis).normalized;var desired=-Vector3.ProjectOnPlane(roll*palm,axis).normalized;
            if(oldPole.sqrMagnitude<.1f)oldPole=Vector3.ProjectOnPlane(upper.forward,axis).normalized;
            float flex=Vector3.Angle(destination-(shoulder+axis*run+oldPole*height),roll*palm);
            var pole=desired.sqrMagnitude>.1f?Vector3.Slerp(oldPole,desired,Mathf.SmoothStep(0,1,Mathf.InverseLerp(35,65,flex))).normalized:oldPole;
            var targetElbow=shoulder+axis*run+pole*height;
            upper.rotation=Quaternion.FromToRotation(elbow-shoulder,targetElbow-shoulder)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,destination-lower.position)*lower.rotation;
            hand.SetPositionAndRotation(destination,roll*rotation);data.grip.SetPositionAndRotation(origin,clubRotation);
        }
        public static void ApplyGolfGrip(MatchHeroLook hero)
        {
            if(!hero||!hero.golfKit)return;
            if(!golfData.TryGetValue(hero,out var data)){
                data=new GolfGripData();foreach(var t in hero.GetComponentsInChildren<Transform>(true))if(t.name=="Club"){data.grip=t;break;}
                if(!data.grip)return;
                var all=hero.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                data.clubs=System.Array.FindAll(all,r=>r.name.StartsWith("CLUB_"));data.ends=new Vector3[data.clubs.Length];
                for(int k=0;k<data.clubs.Length;k++){
                    var r=data.clubs[k];int b=System.Array.FindIndex(r.bones,t=>t==data.grip);if(b<0)continue;
                    foreach(var v in r.sharedMesh.vertices){var point=r.sharedMesh.bindposes[b].MultiplyPoint3x4(v);if(point.sqrMagnitude>data.ends[k].sqrMagnitude)data.ends[k]=point;}
                }
                data.solvedBones = new[] {
                    hero.Bone(HumanBodyBones.LeftUpperArm), hero.Bone(HumanBodyBones.LeftLowerArm), hero.Bone(HumanBodyBones.LeftHand),
                    hero.Bone(HumanBodyBones.RightUpperArm), hero.Bone(HumanBodyBones.RightLowerArm), hero.Bone(HumanBodyBones.RightHand), data.grip };
                // The sampler can rewrite digit channels while the arm is unchanged.
                // Cache the complete grip output, not only its seven rigid anchors.
                var complete = new System.Collections.Generic.List<Transform>(data.solvedBones);
                foreach(bool left in new[]{false,true})
                    foreach(string digit in new[]{"Thumb","Index","Middle","Ring","Little"})
                        foreach(string joint in new[]{"Proximal","Intermediate","Distal"}) {
                            var bone=Bone(hero,left,digit,joint);if(bone)complete.Add(bone);
                        }
                data.solvedBones=complete.ToArray();
                golfData[hero]=data;
            }
            int active=System.Array.FindIndex(data.clubs,r=>r&&r.gameObject.activeInHierarchy);if(active<0)return;
            // Apply once to each sampled pose, including synchronous scrubbing/export.
            if (data.solvedPose != null) {
                bool same = true;
                for (int bone=0;bone<data.solvedBones.Length && same;bone++) {
                    if (!data.solvedBones[bone]) { same=false;break; }
                    var matrix=data.solvedBones[bone].localToWorldMatrix;
                    for(int k=0;k<16;k++) if(Mathf.Abs(matrix[k]-data.solvedPose[bone][k])>1e-6f) { same=false;break; }
                }
                // Covers repeated export/sample calls too, before any digit reset.
                if(same)return;
            }
            // The golf clip already closes all five digits around the handle.
            // Canonical rest curls and radial CCD discarded its fan and opened
            // the grip. Carry the authored digit transforms through the arm solve.
            float scale=Mathf.Abs(hero.transform.lossyScale.x);var end=data.ends[active];
            // The head's toe protrudes from the shaft. Fit to the shaft's dominant grip-
            // local axis, not a diagonal from the grip to the farthest head corner.
            Vector3 localAxis=Mathf.Abs(end.x)>Mathf.Abs(end.y)&&Mathf.Abs(end.x)>Mathf.Abs(end.z) ? Vector3.right*Mathf.Sign(end.x) : Mathf.Abs(end.y)>Mathf.Abs(end.z) ? Vector3.up*Mathf.Sign(end.y):Vector3.forward*Mathf.Sign(end.z);
            var along=data.grip.TransformVector(localAxis).normalized;
            // Roll the rigid hand/subtree around the real shaft before elbow relaxation.
            // Every authored pad keeps its shaft station and cylinder radius.
            // Both heroes use the continuous solvers. The female used to take FitFemaleGolfWrist, a per-frame angle search whose answer
            // switches between frames: the forearms flipped up to 115 degrees in one frame through the backswing and downswing (2026-10-19).
            // FEMALE_GOLF_WRIST_SEARCH=1 brings the old search back for comparison in the Editor.
#if UNITY_EDITOR
            if(hero.female && System.Environment.GetEnvironmentVariable("FEMALE_GOLF_WRIST_SEARCH")=="1") {FitFemaleGolfWrist(hero,data,false,along,scale);FitFemaleGolfWrist(hero,data,true,along,scale);}
            else
#endif
            {
                ApplyGolfWristRoll(hero, data, false, along, scale);
                ApplyGolfWristRoll(hero, data, true, along, scale);
                RelaxGolfElbow(hero, data, false, scale);
                RelaxGolfElbow(hero, data, true, scale);
            }
            if(GolfGripV2)GolfHandsOnGrip(hero,data,active,along,scale);
            data.solvedPose ??= new Matrix4x4[data.solvedBones.Length];
            for(int bone=0;bone<data.solvedBones.Length;bone++)if(data.solvedBones[bone])data.solvedPose[bone]=data.solvedBones[bone].localToWorldMatrix;
        }
        /// HERO GRIPS 12-01: GolferView calls this last (after the clearance tracks and arm limits, which were baked / tuned on the classic
        /// bodies and moved the new heroes' hands 7-20 cm off the club): the hands onto the shaft and the fingers closed on it once more.
        public static void SeatGolfHands(MatchHeroLook hero)
        {
            if(!hero||!hero.golfKit||!hero.IsHero1130||!HeroGripSeat.On||!GolfGripV2)return;
            if(!golfData.TryGetValue(hero,out var data)||!data.grip)return;
            int active=System.Array.FindIndex(data.clubs,r=>r&&r.gameObject.activeInHierarchy);if(active<0)return;
            float scale=Mathf.Abs(hero.transform.lossyScale.x);var end=data.ends[active];
            Vector3 localAxis=Mathf.Abs(end.x)>Mathf.Abs(end.y)&&Mathf.Abs(end.x)>Mathf.Abs(end.z) ? Vector3.right*Mathf.Sign(end.x) : Mathf.Abs(end.y)>Mathf.Abs(end.z) ? Vector3.up*Mathf.Sign(end.y):Vector3.forward*Mathf.Sign(end.z);
            GolfHandsOnGrip(hero,data,active,data.grip.TransformVector(localAxis).normalized,scale);
        }
        // ---- GOLF GRIP V2 (11-24) --------------------------------------------------------------------------------------------------
        // Adnan: "they arent holding the golf club ... properly, search up how they should properly be holding them" (GRIP_REFERENCE.md,
        // work/everyday-audit-1123/grip-1124: the overlapping / Vardon grip). Measured in play (golfer/grip.csv): at address both hands lay
        // almost along the shaft (12-26 deg between the hand's long axis and the shaft, a pencil hold), the trail hand's little finger sat
        // ~4 cm below the lead hand's index knuckle (no overlap), and the remade hands' fingers kept the old clip's curl, open on the shaft.
        //   1. each hand turns about its own palm normal, round the point where the shaft crosses it, until the shaft runs diagonally across
        //      the fingers (GolfShaftAngle; only ever opened toward it, at most GolfTurnLimit), and the arm follows (two-bone, elbow plane kept);
        //   2. the trail (right) hand slides along the shaft until its little-finger knuckle sits just past the lead index knuckle (overlap);
        //   3. both hands' fingers and thumbs close on the shaft (WrapDigits, flexing toward the real palm: FlexSign).
        // The club, its path and the ball are untouched. GOLF_GRIP_V2=0 (Editor) switches it off.
        public static float GolfShaftAngle=50,GolfTurnLimit=30,GolfOverlap=.012f,GolfLeadStation=.085f,GolfLeadCross=55,GolfTrailCross=65,GolfLeadTopGap=.015f,GolfLeadSlackFrom=.88f,GolfLeadSlackTo=.95f;
        public static bool GolfGripV2
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("GOLF_GRIP_V2")!="0";
#else
                return true;
#endif
            }
        }
        static readonly System.Collections.Generic.Dictionary<MatchHeroLook,(float radius,float top,float bottom)> golfShaft=new();
        /// The club's grip as a cylinder round the shaft axis, measured once on the club mesh near the hands: radius (90th percentile of the
        /// skin points 0-25 cm from the club bone along the shaft) and the grip's top end, in model metres.
        static (float radius,float top,float bottom) GolfShaft(MatchHeroLook hero,GolfGripData data,int active,Vector3 localAxis)
        {
            if(golfShaft.TryGetValue(hero,out var found))return found;
            var r=data.clubs[active];int b=System.Array.FindIndex(r.bones,t=>t==data.grip);var result=(radius:.0125f,top:-.02f,bottom:.27f);
            if(b>=0&&r.sharedMesh&&r.sharedMesh.isReadable){
                var sizes=new System.Collections.Generic.List<float>();float lo=float.MaxValue;
                foreach(var v in r.sharedMesh.vertices){var p=r.sharedMesh.bindposes[b].MultiplyPoint3x4(v);float a=Vector3.Dot(p,localAxis);lo=Mathf.Min(lo,a);if(a>-.05f&&a<.25f)sizes.Add((p-localAxis*a).magnitude);}
                if(sizes.Count>8){sizes.Sort();result=(sizes[(int)(sizes.Count*.9f)],lo,.27f);}
            }
            golfShaft[hero]=result;Debug.Log($"[HeroGripPolish] {(hero.female?"female":"male")} golf grip: radius {result.radius*1000:0.0} mm, top {result.top*1000:0} mm");return result;
        }
        /// The palm normal in the hand bone's space (pointing out of the palm), read from the bound relaxed finger curl (see FlexSign).
        static readonly System.Collections.Generic.Dictionary<(MatchHeroLook,bool),Vector3> palmLocal=new();
        static Vector3 PalmLocal(MatchHeroLook hero,bool left)
        {
            if(palmLocal.TryGetValue((hero,left),out var n0))return n0;
            string s=left?"Left":"Right";var n=Vector3.forward;var body=hero.body;var mesh=body?body.sharedMesh:null;var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            if(mesh&&hand){
                var bones=body.bones;var bind=mesh.bindposes;int Ix(string x)=>System.Array.FindIndex(bones,t=>t&&t.name==x);
                int ih=System.Array.IndexOf(bones,hand),im=Ix(s+"MiddleProximal"),ii=Ix(s+"IndexProximal"),il=Ix(s+"LittleProximal");
                if(ih>=0&&im>=0&&ii>=0&&il>=0&&ih<bind.Length){
                    Vector3 J(int k)=>bind[ih].MultiplyPoint3x4(bind[k].inverse.GetColumn(3));
                    var axis=(J(im)-J(ih)).normalized;n=Vector3.Cross(axis,Vector3.ProjectOnPlane(J(ii)-J(il),axis).normalized).normalized;
                    float side=0;foreach(var f in new[]{"IndexDistal","MiddleDistal","RingDistal"}){int k=Ix(s+f);if(k>=0&&k<bind.Length)side+=Vector3.Dot(J(k)-J(im),n);}
                    if(side<0)n=-n;
                }
            }
            palmLocal[(hero,left)]=n;return n;
        }
        /// Moves the hand (wrist position + rotation) and swings the forearm and upper arm to it, keeping the elbow on its side.
        /// GOLF ADDRESS 12-01 off (GOLF_ADDRESS_1201=0, Editor only): ArmTo re-projects the old elbow (the old behaviour, before/after films).
        static bool GolferAddressFix => GolfArcade.Game.GolferView.AddressFix;
        static void ArmTo(MatchHeroLook hero,bool left,Vector3 wrist,Quaternion rotation,float forearmRoll=0f)
        {
            var upper=hero.Bone(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);var lower=hero.Bone(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            if(!upper||!lower||!hand)return;
            var shoulder=upper.position;var elbow=lower.position;float a=Vector3.Distance(shoulder,elbow),b=Vector3.Distance(elbow,hand.position);
            var dir=wrist-shoulder;float d=Mathf.Clamp(dir.magnitude,Mathf.Abs(a-b)+1e-4f,a+b-1e-4f);dir.Normalize();
            // GOLF ADDRESS 12-01: the elbow plane is carried from the arm's present line onto the new one (as ApplyGolfWristRoll transports it),
            // not the old elbow re-projected onto the new line: near a straight arm a few cm of wrist change put the old elbow on the other side
            // of the new line, and the elbow flipped. The male lead elbow turned up and out at address ("inverted") each time the waggle moved
            // the club a hair, and the seat put his lead hand 6-12 cm elsewhere with it.
            var from=hand.position-shoulder;Vector3 pole=default;
            if(GolferAddressFix&&from.sqrMagnitude>1e-10f){from.Normalize();var off=Vector3.ProjectOnPlane(elbow-shoulder,from);if(off.sqrMagnitude>1e-10f)pole=Vector3.ProjectOnPlane(Quaternion.FromToRotation(from,dir)*off,dir);}
            else pole=Vector3.ProjectOnPlane(elbow-shoulder,dir);
            if(pole.sqrMagnitude<1e-10f)pole=Vector3.ProjectOnPlane(upper.forward,dir);pole.Normalize();
            float run=(a*a-b*b+d*d)/(2*d);var target=shoulder+dir*run+pole*Mathf.Sqrt(Mathf.Max(0,a*a-run*run));
            upper.rotation=Quaternion.FromToRotation(elbow-shoulder,target-shoulder)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,(shoulder+dir*d)-lower.position)*lower.rotation;
            if(forearmRoll>0f){
                // LEAD PALM 12-01: the roll this asks of the hand is carried by the forearm (pronation), not the wrist skin: swing-twist
                // split of the hand's change about the forearm axis, forearmRoll of it turned on the lower arm (its axis passes through the wrist)
                var fa=(hand.position-lower.position).normalized;var delta=rotation*Quaternion.Inverse(hand.rotation);
                var v=new Vector3(delta.x,delta.y,delta.z);var pr=fa*Vector3.Dot(v,fa);var tw=new Quaternion(pr.x,pr.y,pr.z,delta.w);
                float m=Mathf.Sqrt(tw.x*tw.x+tw.y*tw.y+tw.z*tw.z+tw.w*tw.w);
                if(m>1e-6f){tw=new Quaternion(tw.x/m,tw.y/m,tw.z/m,tw.w/m);tw.ToAngleAxis(out float ang,out Vector3 ax);if(ang>180f)ang-=360f;
                    lower.rotation=Quaternion.AngleAxis(ang*forearmRoll,ax)*lower.rotation;}
            }
            hand.rotation=rotation;
        }
        /// LEAD PALM 12-01: `share` of the hand's twist on its forearm (relative to the bind pose's hand-in-forearm turn, about the forearm's
        /// axis) is turned onto the forearm; the hand's world turn is kept, so only the wrist's twist shrinks.
        public static float GolfForearmShare=.6f;
        static readonly System.Collections.Generic.Dictionary<(Mesh,bool),Quaternion> bindHandInFore=new();
        static void ForearmCarriesTwist(MatchHeroLook hero,bool left,float share)
        {
            var lo=hero.Bone(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);var hd=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);if(!lo||!hd||share<=0)return;
            var mesh=hero.body?hero.body.sharedMesh:null;if(!mesh)return;
            if(!bindHandInFore.TryGetValue((mesh,left),out var bindRel)){
                var bones=hero.body.bones;var bind=mesh.bindposes;int il=System.Array.IndexOf(bones,lo),ih=System.Array.IndexOf(bones,hd);if(il<0||ih<0)return;
                bindRel=(bind[il]*bind[ih].inverse).rotation;bindHandInFore[(mesh,left)]=bindRel;
            }
            var keep=hd.rotation;var d=Quaternion.Inverse(bindRel)*(Quaternion.Inverse(lo.rotation)*hd.rotation);   // the hand's turn on the forearm beyond the bind's
            var axisH=hd.InverseTransformDirection(hd.position-lo.position).normalized;
            float tw=Mathf.DeltaAngle(0,2*Mathf.Atan2(Vector3.Dot(new Vector3(d.x,d.y,d.z),axisH),d.w)*Mathf.Rad2Deg);
            var fa=(hd.position-lo.position).normalized;
            lo.rotation=Quaternion.AngleAxis(tw*share,fa)*lo.rotation;hd.rotation=keep;
        }
        /// LEAD PALM 12-01: the lead (left) palm faces the trail side on the grip (back of the hand to the target). GOLF_LEAD_PALM=0 = the old side.
#if UNITY_EDITOR
        static bool GolfLeadPalmToTrail{get{var e=System.Environment.GetEnvironmentVariable("GOLF_LEAD_PALM");return e!="0"&&e!="twist";}}
#else
        const bool GolfLeadPalmToTrail=true;   // (PERF 12-04: the environment was read ~10 times per solve on the phone, a string each time)
#endif
        /// The forearm carries the hands' twist (ForearmCarriesTwist); GOLF_LEAD_PALM=twist keeps this without the palm side change.
#if UNITY_EDITOR
        static bool GolfForearmTwist=>System.Environment.GetEnvironmentVariable("GOLF_LEAD_PALM")!="0";
#else
        const bool GolfForearmTwist=true;
#endif
        static void GolfHandsOnGrip(MatchHeroLook hero,GolfGripData data,int active,Vector3 along,float scale)
        {
            var end=data.ends[active];
            Vector3 localAxis=Mathf.Abs(end.x)>Mathf.Abs(end.y)&&Mathf.Abs(end.x)>Mathf.Abs(end.z) ? Vector3.right*Mathf.Sign(end.x) : Mathf.Abs(end.y)>Mathf.Abs(end.z) ? Vector3.up*Mathf.Sign(end.y):Vector3.forward*Mathf.Sign(end.z);
            var shaft=GolfShaft(hero,data,active,localAxis);var axis=along.normalized;var origin=data.grip.position;
            var clubPosition=data.grip.position;var clubRotation=data.grip.rotation;
            // 1. the shaft diagonally across each hand
            foreach(bool left in LeftThenRight){
                var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);var mid=Bone(hero,left,"Middle","Proximal");if(!hand||!mid)continue;
                var n=hand.TransformDirection(PalmLocal(hero,left)).normalized;var u=Vector3.ProjectOnPlane(mid.position-hand.position,n).normalized;
                var a=Vector3.ProjectOnPlane(axis,n);if(a.sqrMagnitude<.04f||u.sqrMagnitude<.5f)continue;a.Normalize();if(Vector3.Dot(a,u)<0)a=-a;
                float phi=Vector3.SignedAngle(a,u,n);float want=Mathf.Clamp(GolfShaftAngle-Mathf.Abs(phi),0,GolfTurnLimit);if(want<.1f)continue;
                var centre=(hand.position+mid.position)*.5f;var c=origin+axis*Vector3.Dot(centre-origin,axis);
                var turn=Quaternion.AngleAxis((phi>=0?1:-1)*want,n);
                ArmTo(hero,left,c+turn*(hand.position-c),turn*hand.rotation);
            }
            // 1b. HERO GRIPS 12-01 (Adnan: "they dont hold anything they hold the air"): the clips key the classic arms; the new heroes' arms and
            //     hands are other lengths, so their hands arrived 7-20 cm off the club (work/hero-grips-1201, golf_grips.csv). Each arm now brings its
            //     hand's pocket (HeroGripSeat: lead diagonally through the palm, trail in the fingers) onto the shaft, the hand's turn kept; the
            //     lead pocket sits GolfLeadStation below the butt, the trail hand below it (the overlap step then slides it into place).
            if(hero.IsHero1130&&HeroGripSeat.On){
                float rad=shaft.radius*scale;
                // first each hand turns (about its pocket) so its palm faces the shaft and the shaft crosses the fingers diagonally (the new hands sit
                // at another roll on their bones: with the clip's turn the shaft ran along the fingers, which touched it with their tips, splayed)
                foreach(bool left in LeftThenRight){
                    var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);var mid=Bone(hero,left,"Middle","Proximal");var hs=HeroGripSeat.Of(hero.body,left);if(!hand||!mid||hs==null)continue;
                    var n=HeroGripSeat.Normal(hand,hs);var u=(mid.position-hand.position).normalized;
                    var n2=Vector3.ProjectOnPlane(n,axis);
                    // LEAD PALM 12-01 (Adnan: "the left arm in golf is supinated the wrong way"): the clip's roll on the new hands put the lead palm
                    // on the target side of the shaft, so seating it kept the forearm turned palm-up. A golfer's lead palm faces the trail side
                    // (the back of the left hand toward the target): take that side from the shoulder line instead of the clip's palm.
                    if(left&&GolfLeadPalmToTrail){
                        var ls=hero.Bone(HumanBodyBones.LeftUpperArm);var rs=hero.Bone(HumanBodyBones.RightUpperArm);var le=hero.Bone(HumanBodyBones.LeftLowerArm);
                        if(ls&&rs&&le){
                            var want=Vector3.ProjectOnPlane(rs.position-ls.position,axis);
                            // only while the lead arm has slack: as it straightens toward full reach (impact) the palm eases back to the clip's side,
                            // which the straight arm reaches (forced, the pocket ended 13-19 mm off the shaft at impact: 9/10 -> 6/10 contacts)
                            float ext=Vector3.Distance(ls.position,hand.position)/Mathf.Max(1e-4f,Vector3.Distance(ls.position,le.position)+Vector3.Distance(le.position,hand.position));
                            float w=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(GolfLeadSlackFrom,GolfLeadSlackTo,ext));
                            if(want.sqrMagnitude>1e-6f&&n2.sqrMagnitude>1e-6f)n2=Vector3.Slerp(n2.normalized,want.normalized,w);
                        }
                    }
                    if(n2.sqrMagnitude<.04f)continue;n2.Normalize();
                    var a=Vector3.Dot(axis,u)<0?-axis:axis;var s1=Vector3.Cross(n2,a).normalized;float sg=Vector3.Dot(u,s1)>=0?1:-1;
                    float th=(left?GolfLeadCross:GolfTrailCross)*Mathf.Deg2Rad;var u2=(Mathf.Cos(th)*a+Mathf.Sin(th)*sg*s1).normalized;
                    var q=Quaternion.LookRotation(u2,n2)*Quaternion.Inverse(Quaternion.LookRotation(u,Vector3.ProjectOnPlane(n,u)));
                    var P=hand.TransformPoint(hs.Pocket(left?HeroGripSeat.GolfLeadA:HeroGripSeat.GolfTrailA,left?HeroGripSeat.GolfLeadC:0));
                    ArmTo(hero,left,P+q*(hand.position-P),q*hand.rotation,left&&GolfLeadPalmToTrail?.7f:0f);
                }
                for(int pass=0;pass<3;pass++)foreach(bool left in LeftThenRight){
                    var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);var hs=HeroGripSeat.Of(hero.body,left);if(!hand||hs==null)continue;
                    var p=HeroGripSeat.AxisPoint(hand,hs,left?HeroGripSeat.GolfLeadA:HeroGripSeat.GolfTrailA,left?HeroGripSeat.GolfLeadC:0,rad,HeroGripSeat.GolfClear*scale);
                    float t=Vector3.Dot(p-origin,axis);bool rolled=false;
                    {
                        // each hand's station: the lead pocket GolfLeadStation below the butt, the trail hand its own place below it; or the nearest
                        // one its arm reaches (the arms hang nearly straight at address, and the finish crosses them)
                        float lo,hi;
                        if(left){
                            t=(shaft.top+GolfLeadStation)*scale;
                            // LEAD PALM 12-01: the lead hand by its TOP edge (its skin nearest the butt) GolfLeadTopGap below the butt, as a golfer's sits;
                            // the pocket alone put the turned hand ~8 cm low (the hand hangs on the other side of its pocket once the palm faces the trail side)
                            if(GolfLeadPalmToTrail){
                                var m=hand.localToWorldMatrix;float top=float.MaxValue;foreach(var q in hs.palm)top=Mathf.Min(top,Vector3.Dot(m.MultiplyPoint3x4(q)-p,axis));
                                if(top<float.MaxValue)t=Mathf.Clamp((shaft.top+GolfLeadTopGap)*scale-top,(shaft.top+.03f)*scale,(shaft.top+.12f)*scale);
                            }
                            lo=t;hi=t+.035f*scale;   // (never up past its place: the reach search had slid the hand 13 mm off the butt at impact)
                        }
                        else{
                            lo=(shaft.top+GolfLeadStation+.025f)*scale;hi=(shaft.top+.25f)*scale;
                            // nominal: the overlap (the trail little finger just past the lead index knuckle), done here so the reach search sees it
                            var leadIndex=Bone(hero,true,"Index","Proximal");var trailLittle=Bone(hero,false,"Little","Proximal");
                            if(leadIndex&&trailLittle)t=Vector3.Dot(leadIndex.position-origin,axis)+GolfOverlap*scale+Vector3.Dot(p-trailLittle.position,axis);
                            t=Mathf.Clamp(t,lo,hi);
                        }
                        var ua=hero.Bone(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);var la=hero.Bone(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
                        if(ua&&la){
                            float reach=Vector3.Distance(ua.position,la.position)+Vector3.Distance(la.position,hand.position)-.003f*scale;
                            float Over(float tt)=>Vector3.Distance(ua.position,hand.position+(origin+axis*tt-p))-reach;
                            if(Over(t)>0){float bestT=t,bestO=Over(t);for(float tt=lo;tt<=hi;tt+=.005f*scale){float o=Over(tt);if(o<=0&&(bestO>0||Mathf.Abs(tt-t)<Mathf.Abs(bestT-t))){bestT=tt;bestO=o;}else if(bestO>0&&o<bestO){bestT=tt;bestO=o;}}t=bestT;}
                            if(Over(t)>0){
                                // still out of reach: the hand rolls round the shaft (as a trail hand does through the finish) to where the arm reaches
                                var A=origin+axis*t;var w0=hand.position+(A-p);float bestR=0,bestO=Over(t);
                                for(float r=-90;r<=90;r+=5){var w=A+Quaternion.AngleAxis(r,axis)*(w0-A);float o=Vector3.Distance(ua.position,w)-reach;if(o<bestO-1e-5f||(o<=0&&bestO<=0&&Mathf.Abs(r)<Mathf.Abs(bestR))){bestO=o;bestR=r;}}
                                var qr=Quaternion.AngleAxis(bestR,axis);var W=A+qr*(w0-A);
                                // and if it still falls short, the shoulder comes forward (the clavicle turns, up to 3 cm), as a golfer's do at address
                                var sh=hero.Bone(left?HumanBodyBones.LeftShoulder:HumanBodyBones.RightShoulder);
                                float over=Vector3.Distance(ua.position,W)-reach;
                                if(sh&&over>0){
                                    var arm=ua.position-sh.position;var want=W-sh.position;float move=Mathf.Min(over,.03f*scale);
                                    var ax2=Vector3.Cross(arm,want);if(ax2.sqrMagnitude>1e-12f&&arm.magnitude>1e-4f){
                                        var keepU=ua.rotation;var keepL=la.rotation;var keepH=hand.rotation;
                                        sh.rotation=Quaternion.AngleAxis(Mathf.Asin(Mathf.Clamp01(move/arm.magnitude))*Mathf.Rad2Deg,ax2.normalized)*sh.rotation;
                                        ua.rotation=keepU;la.rotation=keepL;hand.rotation=keepH;
                                    }
                                }
                                ArmTo(hero,left,W,qr*hand.rotation);rolled=true;
                            }
                        }
                    }
                    if(!rolled)ArmTo(hero,left,hand.position+(origin+axis*t-p),hand.rotation);
#if UNITY_EDITOR
                    if(left&&pass==2&&System.Environment.GetEnvironmentVariable("LEAD_SEAT_LOG")=="1"){var pk=HeroGripSeat.AxisPoint(hand,hs,HeroGripSeat.GolfLeadA,HeroGripSeat.GolfLeadC,rad,HeroGripSeat.GolfClear*scale);var rv=Vector3.ProjectOnPlane(pk-origin,axis).magnitude;
                        var ua0=hero.Bone(HumanBodyBones.LeftUpperArm);var la0=hero.Bone(HumanBodyBones.LeftLowerArm);float reach0=Vector3.Distance(ua0.position,la0.position)+Vector3.Distance(la0.position,hand.position);
                        if(rv>.006f*scale)Debug.Log($"[LeadSeatLog] f{Time.frameCount} pocket off {rv/scale*1000:0} mm, rolled {rolled}, t {t/scale*1000:0} mm, shoulder-pocket {Vector3.Distance(ua0.position,pk)/scale*1000:0} mm, arm reach {reach0/scale*1000:0} mm");}
#endif   // (LEAD PALM 12-01: a rolled hand no longer skips the palm check below)
                    // the palm skin never sinks into the grip by more than 1.5 mm (the pocket is a hollow; the heel and the thumb pad stand prouder)
                    float pen=PalmDepth(hand,hs,origin,axis,rad,(shaft.top-.01f)*scale,shaft.bottom*scale,left?-1:HeroGripSeat.GolfTrailA);   // (LEAD PALM 12-01: the lead hand's whole palm, its heel included, stays out of the grip; the band is for the trail hand, whose heel rests over the lead thumb)
                    if(pen>.0015f*scale){
                        var w0=hand.position;var r0=hand.rotation;
                        var away=Vector3.ProjectOnPlane(-HeroGripSeat.Normal(hand,hs),axis).normalized;ArmTo(hero,left,hand.position+away*(pen-.0015f*scale),hand.rotation);
                        // LEAD PALM 12-01: the turned lead hand's heel can cut the grip deep while its pocket is on it; pushing the whole hand out can then
                        // leave the fingers unable to close (palm -12 mm / index 32 mm frames round impact). On the last pass the push is checked by
                        // wrapping the lead fingers: if the index / middle tips stay > 6 mm off, the hand instead turns about its palm normal through the
                        // pocket (the angle the shaft crosses the palm, +-25 deg; the pocket stays on the shaft) to the turn that sinks it least, then is
                        // pushed out what is left (<= 3 mm), and whichever of the two grips better is kept.
                        if(left&&GolfLeadPalmToTrail&&pass==2){
                            float gA=LeadFingerGap(hero,origin,axis,rad,(shaft.top-.01f)*scale,shaft.bottom*scale);
                            if(gA>.006f*scale){
                                var wA=hand.position;var rA=hand.rotation;
                                ArmTo(hero,left,w0,r0);
                                var pp=HeroGripSeat.AxisPoint(hand,hs,HeroGripSeat.GolfLeadA,HeroGripSeat.GolfLeadC,rad,HeroGripSeat.GolfClear*scale);var nn=HeroGripSeat.Normal(hand,hs);
                                var w1=hand.position;var r1=hand.rotation;float bestPen=PalmDepth(hand,hs,origin,axis,rad,(shaft.top-.01f)*scale,shaft.bottom*scale),bestA=0;
                                for(float a=-25;a<=25;a+=5){if(a==0)continue;var qa=Quaternion.AngleAxis(a,nn);hand.SetPositionAndRotation(pp+qa*(w1-pp),qa*r1);float pa=PalmDepth(hand,hs,origin,axis,rad,(shaft.top-.01f)*scale,shaft.bottom*scale);if(pa<bestPen-.0002f*scale){bestPen=pa;bestA=a;}}
                                hand.SetPositionAndRotation(w1,r1);
                                if(bestA!=0){var qb=Quaternion.AngleAxis(bestA,nn);ArmTo(hero,left,pp+qb*(w1-pp),qb*r1);}
                                float rest=PalmDepth(hand,hs,origin,axis,rad,(shaft.top-.01f)*scale,shaft.bottom*scale);
                                if(rest>.0015f*scale){var aw=Vector3.ProjectOnPlane(-HeroGripSeat.Normal(hand,hs),axis).normalized;ArmTo(hero,left,hand.position+aw*Mathf.Min(rest-.0015f*scale,.003f*scale),hand.rotation);}
                                float gB=LeadFingerGap(hero,origin,axis,rad,(shaft.top-.01f)*scale,shaft.bottom*scale);
                                if(gB>=gA)ArmTo(hero,left,wA,rA);
                            }
                        }
                    }
                }
#if UNITY_EDITOR
                if(System.Environment.GetEnvironmentVariable("GRIP_WRAP_LOG")=="1"&&Time.frameCount%30==0)foreach(bool left in LeftThenRight){
                    var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);var hs=HeroGripSeat.Of(hero.body,left);if(!hand||hs==null)continue;
                    var p=HeroGripSeat.AxisPoint(hand,hs,left?HeroGripSeat.GolfLeadA:HeroGripSeat.GolfTrailA,left?HeroGripSeat.GolfLeadC:0,rad,HeroGripSeat.GolfClear*scale);var v=p-origin;
                    Debug.Log($"[GolfSeatLog] {(hero.female?"F":"M")} {(left?"lead":"trail")} pocket off the shaft axis {(v-axis*Vector3.Dot(v,axis)).magnitude/scale*1000:0} mm at {Vector3.Dot(v,axis)/scale*1000:0} mm");
                }
#endif
            }
            // 2. the trail hand's little finger just past the lead index knuckle (overlap) (HERO GRIPS 12-01: the new heroes' in 1b, reach-aware)
            if(!(hero.IsHero1130&&HeroGripSeat.On)){
                var leadIndex=Bone(hero,true,"Index","Proximal");var trailLittle=Bone(hero,false,"Little","Proximal");var trail=hero.Bone(HumanBodyBones.RightHand);
                if(leadIndex&&trailLittle&&trail){
                    float s=Vector3.Dot(leadIndex.position-origin,axis)+GolfOverlap*scale-Vector3.Dot(trailLittle.position-origin,axis);
                    s=Mathf.Clamp(s,-.08f*scale,.08f*scale);
                    if(Mathf.Abs(s)>.001f*scale)ArmTo(hero,false,trail.position+axis*s,trail.rotation);
                }
            }
            // 2b. each hand lifted clear of the shaft: where the finger roots (proximal phalanges) or the palm already sink into the grip the
            //     wrap can only open the fingers (it never passes through), which left the trail hand flat under the shaft
            if(!(hero.IsHero1130&&HeroGripSeat.On)){   // (HERO GRIPS 12-01: the new heroes' palms are kept out of the grip in 1b; their clip-curled finger roots lifted the hand 3 cm off)
                var rest=Rest(hero);float rad=shaft.radius*scale;
                foreach(bool left in LeftThenRight){
                    var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);var mid=Bone(hero,left,"Middle","Proximal");if(!hand||!mid)continue;
                    float worst=0;string prefix=left?"Left":"Right";
                    void Check(Vector3 p){var v=p-origin;float t=Vector3.Dot(v,axis);if(t<(shaft.top-.01f)*scale||t>shaft.bottom*scale)return;worst=Mathf.Max(worst,rad-(v-axis*t).magnitude);}
                    foreach(var f in new[]{"Index","Middle","Ring","Little"})if(rest.TryGetValue(prefix+f+"Proximal",out var rj)&&rj.skin!=null){var m=rj.bone.localToWorldMatrix;foreach(var q in rj.skin)Check(m.MultiplyPoint3x4(q));}
                    if(worst<=0)continue;
                    var centre=(hand.position+mid.position)*.5f;var out0=Vector3.ProjectOnPlane(centre-origin,axis);if(out0.sqrMagnitude<1e-8f)continue;
                    ArmTo(hero,left,hand.position+out0.normalized*(worst+.0015f*scale),hand.rotation);
                }
            }
            data.grip.SetPositionAndRotation(clubPosition,clubRotation);
            // 2c. the wrap starts from the hand's own relaxed shape (the remade hands' bound pose), not from the golf clip's finger keys: those
            //     were authored for the old hands and left his trail fingers lying along the shaft, touching it everywhere, so nothing could close
            // PERF 12-04: the fingers and thumbs are closed by the frame's LAST seat only (HeroGripPolish.LateUpdate). The seats before it in
            // the same frame (GolferView's pose pass) reset and closed them too, and each later seat threw that away: 2c starts every wrap
            // from the rest shape, so the result is the same. The arm steps above and the forearm twist below still run in every seat.
            bool fingers=!(Fast&&FingersLater&&hero.IsHero1130&&HeroGripSeat.On);
            if(fingers){
                foreach(bool left in LeftThenRight)foreach(var rj in Digits(hero,left))if(rj!=null&&rj.bone)rj.bone.localRotation=rj.local;
            // 3. fingers and thumbs closed on the shaft
            WrapDigits(hero,true,origin,axis,shaft.radius*scale,(shaft.top-.01f)*scale,shaft.bottom*scale);
            WrapDigits(hero,false,origin,axis,shaft.radius*scale,(shaft.top-.01f)*scale,shaft.bottom*scale);
            if(hero.IsHero1130&&HeroGripSeat.On){ThumbOnto(hero,true,origin,axis,shaft.radius*scale,(shaft.top-.01f)*scale,shaft.bottom*scale);ThumbOnto(hero,false,origin,axis,shaft.radius*scale,(shaft.top-.01f)*scale,shaft.bottom*scale);}
            }
            // LEAD PALM 12-01 (Adnan: "the left arm in golf is supinated the wrong way"): the seated hands sat 80-165 degrees twisted on their
            // forearms (the clips' forearm turn is the classic arm's; the new hands sit at another roll), which reads as a forearm turned
            // palm-up under a hand that faces the right way. GolfForearmShare of each hand's twist (vs its bind turn, about the forearm axis)
            // goes onto the forearm (pronation / supination); the hand keeps its exact place and turn on the club.
            if(hero.IsHero1130&&HeroGripSeat.On&&GolfForearmTwist)foreach(bool left in LeftThenRight)ForearmCarriesTwist(hero,left,GolfForearmShare);
            data.grip.SetPositionAndRotation(clubPosition,clubRotation);
#if UNITY_EDITOR
            if(System.Environment.GetEnvironmentVariable("GRIP_DEBUG")=="1"&&Time.frameCount%20==0)foreach(bool left in LeftThenRight)if(wrapMemory.TryGetValue((hero,left),out var mem)){
                var sb=new System.Text.StringBuilder($"[GripDebug] f{Time.frameCount} {(left?"L":"R")} flex{FlexSign(hero,left):+0;-0}");
                for(int f=0;f<WrapDigitNames.Length;f++){sb.Append($" {WrapDigitNames[f]}:{mem[1+f*3]:0}/{mem[2+f*3]:0}/{mem[3+f*3]:0}");}
                var hb=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);var mp=Bone(hero,left,"Middle","Proximal");var cc=(hb.position+mp.position)*.5f-origin;float tt=Vector3.Dot(cc,axis);
                sb.Append($" palmCentreRadius {(cc-axis*tt).magnitude*1000:0} mm at {tt*1000:0} mm, scale {scale:0.000}");
                Debug.Log(sb.ToString());
            }
#endif
        }

        // ---- finger wrap (bald-base pass 2026-10-12) ---------------------------------------------------------------------------
        // Each finger's (and the thumb's) three flexion hinges, the anatomical axes measured in Rest, close on the handle like a grasp
        // (WrapDigits): no skin sample inside the handle, inside anatomical limits, checked on the finger's own skin samples with
        // closed-form hinge rotations (no transform writes until the answer is applied). A function of the pose alone (every solve
        // closes from the clip's own curl, never from a previous answer), so the game, the turnaround and the locker export get the
        // same grip for the same frame; in play the answer is reused on alternate frames.
        static readonly System.Collections.Generic.Dictionary<(MatchHeroLook,bool),float[]> wrapMemory=new();   // (11-24: per hand, golf wraps both)
        struct HandleShape { public float radius,start,end; public Vector2 centre; }
        static readonly System.Collections.Generic.Dictionary<MatchHeroLook,HandleShape> handles=new();
        static readonly string[] WrapDigitNames={"Index","Middle","Ring","Little","Thumb"};
        static readonly string[] WrapJoints={"Proximal","Intermediate","Distal"};
        /// Absolute flexion limits from the bind pose, degrees (finger MCP, PIP, DIP; thumb base, middle, tip). The thumb closes over
        /// the far side from the fingers.
        static readonly float[] WrapLimit={95,110,85},ThumbLimit={55,75,80};
        const float WrapTolerance=.0012f;   // soft skin may press 1.2 mm into the wrap before it counts as passing through
        const float GraspStep=2;   // degrees per closing step
        /// RACKET GRIP 2026-11-12: a racket-hand finger may open by its real bend, and a thumb that misses the handle rests lightly curled.
        /// GRIP_WRAP_V2=0 (Editor) brings the old wrap back for A/B films.
        static bool WrapV2
        {
            get
            {
#if UNITY_EDITOR
                return System.Environment.GetEnvironmentVariable("GRIP_WRAP_V2")!="0";
#else
                return true;
#endif
            }
        }

        /// The handle in unscaled racket-grip space, measured once on the Grip mesh: its centre line (x, z), its outer radius (95th
        /// percentile) and its start / end along +Y (fallback: the classic racket's measured 17.3 mm over -99..+99 mm, centred).
        static HandleShape Handle(MatchHeroLook hero)
        {
            if(handles.TryGetValue(hero,out var found))return found;
            var result=new HandleShape{radius=.0173f,start=-.099f,end=.099f};
            foreach(var filter in hero.racketGrip.GetComponentsInChildren<MeshFilter>(true)){
                if(filter.name!="Grip"||!filter.sharedMesh||!filter.sharedMesh.isReadable)continue;
                var toGrip=hero.racketGrip.worldToLocalMatrix*filter.transform.localToWorldMatrix;var points=new System.Collections.Generic.List<Vector3>();
                foreach(var v in filter.sharedMesh.vertices)points.Add(toGrip.MultiplyPoint3x4(v));
                if(points.Count==0)break;
                var centre=Vector2.zero;float lo=float.MaxValue,hi=float.MinValue;
                foreach(var q in points){centre+=new Vector2(q.x,q.z);lo=Mathf.Min(lo,q.y);hi=Mathf.Max(hi,q.y);}
                centre/=points.Count;var sizes=new System.Collections.Generic.List<float>();foreach(var q in points)sizes.Add((new Vector2(q.x,q.z)-centre).magnitude);sizes.Sort();
                result=new HandleShape{radius=sizes[(int)(sizes.Count*.95f)],start=lo,end=hi,centre=centre};
                break;
            }
            handles[hero]=result;return result;
        }

        const int WrapBins=5;
        /// Up to 40 skin points of one finger bone in its own space, spread round its cross-section in WrapBins stations along its length.
        static Vector3[] SkinSamples(SkinnedMeshRenderer body,int bone,out int[] bins)
        {
            bins=System.Array.Empty<int>();
            if(bone<0)return System.Array.Empty<Vector3>();
            var mesh=body.sharedMesh;var weights=mesh.boneWeights;var vertices=mesh.vertices;var bind=mesh.bindposes[bone];
            var points=new System.Collections.Generic.List<Vector3>();
            for(int v=0;v<weights.Length;v++){var w=weights[v];float amount=(w.boneIndex0==bone?w.weight0:0)+(w.boneIndex1==bone?w.weight1:0)+(w.boneIndex2==bone?w.weight2:0)+(w.boneIndex3==bone?w.weight3:0);if(amount>=.5f)points.Add(bind.MultiplyPoint3x4(vertices[v]));}
            if(points.Count==0)return System.Array.Empty<Vector3>();
            float lo=float.MaxValue,hi=float.MinValue;foreach(var p in points){lo=Mathf.Min(lo,p.y);hi=Mathf.Max(hi,p.y);}
            const int Bins=WrapBins,Rays=8;var best=new int[Bins*Rays];var score=new float[Bins*Rays];for(int i=0;i<best.Length;i++){best[i]=-1;score[i]=float.MinValue;}
            for(int i=0;i<points.Count;i++){
                var p=points[i];int bin=Mathf.Clamp((int)((p.y-lo)/Mathf.Max(hi-lo,1e-5f)*Bins),0,Bins-1);
                for(int r=0;r<Rays;r++){float a=r*Mathf.PI*2/Rays;float d=p.x*Mathf.Cos(a)+p.z*Mathf.Sin(a);int k=bin*Rays+r;if(d>score[k]){score[k]=d;best[k]=i;}}
            }
            var picked=new System.Collections.Generic.List<Vector3>();var station=new System.Collections.Generic.List<int>();
            for(int k=0;k<best.Length;k++){int i=best[k];if(i>=0&&!picked.Contains(points[i])){picked.Add(points[i]);station.Add(k/Rays);}}
            bins=station.ToArray();return picked.ToArray();
        }

        static float Twist(Quaternion q,Vector3 axis)
        {
            float angle=2*Mathf.Atan2(Vector3.Dot(new Vector3(q.x,q.y,q.z),axis),q.w)*Mathf.Rad2Deg;
            return Mathf.DeltaAngle(0,angle);
        }

        /// +1 when a positive turn about Rest's hinge curls the fingers of this hand, -1 when it opens them (chat 4, 2026-10-17).
        /// Racket hand: measured on its rest pose, the turn that brings the index fingertip nearer the palm target (Rest's own palm skin
        /// point) closes it. The old fixed -1 opened the male racket fingers to 61 deg in play; this test closes them (94 deg, wrapped on the
        /// handle in the hand close-ups) and keeps the female's. Off hand: Rest's own convention (+1), which gave a relaxed curl on both
        /// heroes in play (the tip test and a clip-pose test both flattened the male off hand, a handle test opened the male racket hand).
        static readonly System.Collections.Generic.Dictionary<(MatchHeroLook,bool),float> curlSign=new();
        public static float CurlSign(MatchHeroLook hero,bool left)
        {
            if(left)return 1;
            if(curlSign.TryGetValue((hero,false),out var known))return known;
            var rest=Rest(hero);float sign=-1;
            if(rest.TryGetValue("RightIndexProximal",out var a)&&rest.TryGetValue("RightIndexIntermediate",out var b)&&rest.TryGetValue("RightIndexDistal",out var c)){
                var hand=hero.Bone(HumanBodyBones.RightHand);
                var saved=new[]{a.bone.localRotation,b.bone.localRotation,c.bone.localRotation};
                a.bone.localRotation=a.local;b.bone.localRotation=b.local;c.bone.localRotation=c.local;
                float D()=>Vector3.Distance(c.bone.TransformPoint(c.tip),hand.TransformPoint(a.palmTarget));
                a.bone.localRotation=a.local*Quaternion.AngleAxis(25,a.hinge);float dp=D();a.bone.localRotation=a.local*Quaternion.AngleAxis(-25,a.hinge);float dn=D();
                a.bone.localRotation=saved[0];b.bone.localRotation=saved[1];c.bone.localRotation=saved[2];
                if(Mathf.Abs(dp-dn)>1e-4f)sign=dp<dn?1:-1;
            }
            curlSign[(hero,false)]=sign;return sign;
        }
        /// GRIP PASS 11-24 (Adnan: "they arent holding the golf club or tennis racket properly"): the direction that FLEXES a finger, for the
        /// grip wrap only. CurlSign judges it by Rest's palm target, and Rest's palm normal is a cross product whose handedness puts that
        /// target on the BACK of the remade hands: the wrap bent the racket fingers backward (a claw) and never met the handle in the palm.
        /// Here the palm side is read from the hand itself (fingers only bend toward the palm, so the bound, relaxed end joints of the
        /// index/middle/ring fingers lie on the palm side of the knuckles), and the sign is the one that carries the index fingertip toward
        /// it. Rest, CurlSign and everything else that uses them (fists, the free hand) are unchanged. HERO_GRIP_FLEX=old (Editor) = CurlSign.
        static readonly System.Collections.Generic.Dictionary<(MatchHeroLook,bool),float> flexSign=new();
        public static float FlexSign(MatchHeroLook hero,bool left)
        {
#if UNITY_EDITOR
            if(System.Environment.GetEnvironmentVariable("HERO_GRIP_FLEX")=="old")return CurlSign(hero,left);
#endif
            if(flexSign.TryGetValue((hero,left),out var known))return known;
            string s=left?"Left":"Right";var rest=Rest(hero);float sign=CurlSign(hero,left);
            var body=hero.body;var mesh=body?body.sharedMesh:null;var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            if(mesh&&hand&&rest.TryGetValue(s+"IndexProximal",out var a)&&rest.TryGetValue(s+"IndexIntermediate",out var b)&&rest.TryGetValue(s+"IndexDistal",out var c)){
                var bones=body.bones;var bind=mesh.bindposes;int Ix(string n)=>System.Array.FindIndex(bones,t=>t&&t.name==n);
                int ih=System.Array.IndexOf(bones,hand),im=Ix(s+"MiddleProximal"),ii=Ix(s+"IndexProximal"),il=Ix(s+"LittleProximal");
                if(ih>=0&&im>=0&&ii>=0&&il>=0&&ih<bind.Length){
                    Vector3 J(int k)=>bind[ih].MultiplyPoint3x4(bind[k].inverse.GetColumn(3));
                    var axis=(J(im)-J(ih)).normalized;var across=Vector3.ProjectOnPlane(J(ii)-J(il),axis).normalized;var n=Vector3.Cross(axis,across).normalized;
                    float side=0;foreach(var f in new[]{"IndexDistal","MiddleDistal","RingDistal"}){int k=Ix(s+f);if(k>=0&&k<bind.Length)side+=Vector3.Dot(J(k)-J(im),n);}
                    if(side<0)n=-n;
                    var saved=new[]{a.bone.localRotation,b.bone.localRotation,c.bone.localRotation};
                    a.bone.localRotation=a.local;b.bone.localRotation=b.local;c.bone.localRotation=c.local;
                    float P()=>Vector3.Dot(hand.InverseTransformPoint(c.bone.TransformPoint(c.tip))-J(ii),n);
                    a.bone.localRotation=a.local*Quaternion.AngleAxis(25,a.hinge);float dp=P();a.bone.localRotation=a.local*Quaternion.AngleAxis(-25,a.hinge);float dn=P();
                    a.bone.localRotation=saved[0];b.bone.localRotation=saved[1];c.bone.localRotation=saved[2];
                    if(Mathf.Abs(dp-dn)>1e-4f)sign=dp>dn?1:-1;
                    Debug.Log($"[HeroGripPolish] {(hero.female?"female":"male")} {s}: grip flex sign {sign:+0;-0} (CurlSign {CurlSign(hero,left):+0;-0}, palm side {side*1000:0} mm)");
                }
            }
            flexSign[(hero,left)]=sign;return sign;
        }
        // ---- PERF 12-04 (60 fps audit, work/perf-1204) ---------------------------------------------------------------------------------
        // The golf seat cost 5.6 ms a call in the Editor and ran 3-5 times a frame per golfer (golf's main thread: 19 ms at address, 31 in
        // the downswing, 88-113 with eight golfers playing at once). Same grip, cheaper: the finger wrap's test is one composed turn per
        // phalanx with plain float maths and stops at the first skin point inside; the thumb's sweep turns its skin points in maths instead
        // of writing the bone and reading it back per step; the joints are looked up once, not by building their names; nothing is allocated
        // per call; and the fingers close once a frame (FingersLater). GRIP_FAST=0 (Editor) = the code as it was, for comparison.
        public static bool Fast=System.Environment.GetEnvironmentVariable("GRIP_FAST")!="0";
        /// Set by GolferView round its own Update / LateUpdate pose passes: HeroGripPolish.LateUpdate will seat this golfer's hands once
        /// more this frame, so these seats leave the fingers to it.
        public static bool FingersLater;
        static readonly bool[] LeftThenRight={true,false};
        static readonly System.Collections.Generic.Dictionary<(MatchHeroLook,bool),RestJoint[]> digitJoints=new();
        /// One hand's 15 finger joints (WrapDigitNames x WrapJoints; null where the rig has none).
        static RestJoint[] Digits(MatchHeroLook hero,bool left)
        {
            if(digitJoints.TryGetValue((hero,left),out var found))return found;
            var rest=Rest(hero);string prefix=left?"Left":"Right";var result=new RestJoint[WrapDigitNames.Length*3];
            for(int f=0;f<WrapDigitNames.Length;f++)for(int j=0;j<3;j++)rest.TryGetValue(prefix+WrapDigitNames[f]+WrapJoints[j],out result[f*3+j]);
            digitJoints[(hero,left)]=result;return result;
        }
        // scratch (main thread only, never re-entered)
        static readonly Vector3[] wPivot=new Vector3[3],wHinge=new Vector3[3];static readonly float[] wLo=new float[3],wHi=new float[3],wDelta=new float[3];
        static readonly bool[] wMoving=new bool[3];static readonly Vector3[][] wSkin={new Vector3[48],new Vector3[48],new Vector3[48]};static readonly int[] wCount=new int[3];
        /// Is phalanx `seg` inside the handle (beyond the soft-contact tolerance) for the flexion changes `d`? The same test as the old
        /// Depth(seg,d)>0; points, pivots and the handle are relative to the handle's origin (small numbers).
        static bool Sinks(int seg,float[] d,Vector3 axis,float radius,float start,float end)
        {
            var q=Quaternion.AngleAxis(d[0],wHinge[0]);var t=wPivot[0]-q*wPivot[0];
            if(seg>=1){var q1=Quaternion.AngleAxis(d[1],wHinge[1]);t+=q*(wPivot[1]-q1*wPivot[1]);q*=q1;}
            if(seg==2){var q2=Quaternion.AngleAxis(d[2],wHinge[2]);t+=q*(wPivot[2]-q2*wPivot[2]);q*=q2;}
            float limit=radius-WrapTolerance;if(limit<=0)return false;float limit2=limit*limit;
            float x=q.x,y=q.y,z=q.z,w=q.w,x2=x+x,y2=y+y,z2=z+z,xx=x*x2,yy=y*y2,zz=z*z2,xy=x*y2,xz=x*z2,yz=y*z2,wx=w*x2,wy=w*y2,wz=w*z2;
            float m00=1-(yy+zz),m01=xy-wz,m02=xz+wy,m10=xy+wz,m11=1-(xx+zz),m12=yz-wx,m20=xz-wy,m21=yz+wx,m22=1-(xx+yy);
            float tx=t.x,ty=t.y,tz=t.z,ax=axis.x,ay=axis.y,az=axis.z,lo=start-.004f,hi=end+.004f;
            var src=wSkin[seg];int n=wCount[seg];
            for(int i=0;i<n;i++){
                var p=src[i];float vx=m00*p.x+m01*p.y+m02*p.z+tx,vy=m10*p.x+m11*p.y+m12*p.z+ty,vz=m20*p.x+m21*p.y+m22*p.z+tz;
                float along=vx*ax+vy*ay+vz*az;if(along<lo||along>hi)continue;
                float rx=vx-ax*along,ry=vy-ay*along,rz=vz-az*along;
                if(rx*rx+ry*ry+rz*rz<limit2)return true;
            }
            return false;
        }
        static void WrapDigits(MatchHeroLook hero,bool left,Vector3 origin,Vector3 axis,float radius,float start,float end)
        {
            if(!Fast){WrapDigitsSlow(hero,left,origin,axis,radius,start,end);return;}
            var digits=Digits(hero,left);
            if(!wrapMemory.TryGetValue((hero,left),out var memory))wrapMemory[(hero,left)]=memory=new float[1+WrapDigitNames.Length*3];
            bool solved=memory[0]>.5f;
            float flex=FlexSign(hero,left);
            if(solved&&Application.isPlaying&&!(hero.golfKit&&hero.IsHero1130&&HeroGripSeat.On)&&((Time.frameCount+hero.GetInstanceID())&1)==1){
                for(int f=0;f<WrapDigitNames.Length;f++)for(int j=0;j<3;j++){var rj=digits[f*3+j];if(rj!=null)rj.bone.localRotation*=Quaternion.AngleAxis(flex*memory[1+f*3+j],rj.hinge);}
                return;
            }
            var hb=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);bool v2=WrapV2;
            var lo=wLo;var hi=wHi;var delta=wDelta;var moving=wMoving;
            for(int f=0;f<WrapDigitNames.Length;f++){
                RestJoint j0=digits[f*3],j1=digits[f*3+1],j2=digits[f*3+2];
                if(j0==null||j1==null||j2==null||j0.skin==null||j1.skin==null||j2.skin==null||j0.skin.Length==0||j1.skin.Length==0||j2.skin.Length==0)continue;
                bool thumb=f==4;
                Vector3 p0=j0.bone.position,p1=j1.bone.position,p2=j2.bone.position;
                for(int j=0;j<3;j++){
                    var joint=j==0?j0:j==1?j1:j2;var b=joint.bone;wPivot[j]=(j==0?p0:j==1?p1:p2)-origin;wHinge[j]=b.TransformDirection(joint.hinge).normalized*flex;
                    float current=flex*Twist(Quaternion.Inverse(joint.local)*b.localRotation,joint.hinge);
                    lo[j]=Mathf.Max(-35,(thumb?-25:-10)-current);
                    if(!thumb&&v2){
                        Vector3 a0=j==0?(hb?p0-hb.position:Vector3.zero):j==1?p1-p0:p2-p1;
                        Vector3 a1=j==0?p1-p0:j==1?p2-p1:j2.bone.TransformPoint(j2.tip)-p2;
                        if(a0.sqrMagnitude>1e-10f&&a1.sqrMagnitude>1e-10f)lo[j]=Mathf.Max(-90,Mathf.Min(lo[j],-(Vector3.Angle(a0,a1)+10)));
                    }
                    hi[j]=Mathf.Max(lo[j],Mathf.Min(110,(thumb?ThumbLimit:WrapLimit)[j]-current));
                    var m=b.localToWorldMatrix;var skin=joint.skin;
                    if(wSkin[j].Length<skin.Length)wSkin[j]=new Vector3[skin.Length];
                    var dst=wSkin[j];wCount[j]=skin.Length;
                    for(int i=0;i<skin.Length;i++)dst[i]=m.MultiplyPoint3x4(skin[i])-origin;
                }
                int slot=1+f*3;delta[0]=delta[1]=delta[2]=0;
                for(int guard=0;guard<60;guard++){
                    int hit=-1;for(int seg=0;seg<3;seg++)if(Sinks(seg,delta,axis,radius,start,end)){hit=seg;break;}
                    if(hit<0)break;
                    int open=hit;while(open>0&&delta[open]<=lo[open]+.01f)open--;
                    if(delta[open]<=lo[open]+.01f)break;
                    delta[open]=Mathf.Max(lo[open],delta[open]-GraspStep);
                }
                moving[0]=moving[1]=moving[2]=true;bool touched=false;
                for(int step=0;step<120;step++){
                    bool advanced=false;
                    for(int j=0;j<3;j++){
                        if(!moving[j])continue;
                        float was=delta[j];delta[j]=Mathf.Min(hi[j],was+GraspStep);
                        if(delta[j]<=was+1e-4f){moving[j]=false;continue;}
                        int hit=-1;for(int seg=j;seg<3;seg++)if(Sinks(seg,delta,axis,radius,start,end)){hit=seg;break;}
                        if(hit<0){advanced=true;continue;}
                        delta[j]=was;
                        touched=true;
                        if(hit==j)for(int k=0;k<=j;k++)moving[k]=false;
                    }
                    if(!advanced)break;
                }
                if(v2&&thumb&&!touched&&!Sinks(0,delta,axis,radius,start,end))for(int j=0;j<3;j++)delta[j]=Mathf.Max(lo[j],delta[j]*.35f);
                float b0=delta[0],b1=delta[1],b2=delta[2];
                memory[slot]=b0;memory[slot+1]=b1;memory[slot+2]=b2;
                j0.bone.localRotation*=Quaternion.AngleAxis(flex*b0,j0.hinge);
                j1.bone.localRotation*=Quaternion.AngleAxis(flex*b1,j1.hinge);
                j2.bone.localRotation*=Quaternion.AngleAxis(flex*b2,j2.hinge);
            }
            memory[0]=1;
        }
        static readonly Vector3[][] tSkin={new Vector3[48],new Vector3[48],new Vector3[48]};static readonly int[] tCount=new int[3];
        static readonly RestJoint[] tJoints=new RestJoint[3];static readonly float[] ThumbTurnLimit={60,80,100};
        /// ThumbOnto with each 2 degree step turned in maths (the thumb's skin points about the joint) instead of written to the bone and
        /// read back; the bone is written once per joint with the chosen turn. Same search, same stops.
        static void ThumbOnto(MatchHeroLook hero,bool left,Vector3 origin,Vector3 axis,float radius,float start,float end)
        {
            if(!Fast){ThumbOntoSlow(hero,left,origin,axis,radius,start,end);return;}
            var digits=Digits(hero,left);var joints=tJoints;
            for(int j=0;j<3;j++){joints[j]=digits[12+j];if(joints[j]==null||joints[j].skin==null||joints[j].skin.Length==0)return;}
            float ax=axis.x,ay=axis.y,az=axis.z;
            for(int pass=0;pass<3;pass++)for(int j=0;j<3;j++){
                // the thumb as it stands now, relative to the handle's origin
                for(int k=j;k<3;k++){
                    var m=joints[k].bone.localToWorldMatrix;var skin=joints[k].skin;if(tSkin[k].Length<skin.Length)tSkin[k]=new Vector3[skin.Length];
                    var dst=tSkin[k];tCount[k]=skin.Length;for(int i=0;i<skin.Length;i++)dst[i]=m.MultiplyPoint3x4(skin[i])-origin;
                }
                float pad0=float.PositiveInfinity;
                {
                    var src=tSkin[2];int n=tCount[2];
                    for(int i=0;i<n;i++){var v=src[i];float t=v.x*ax+v.y*ay+v.z*az;float rx=v.x-ax*t,ry=v.y-ay*t,rz=v.z-az*t;float radial=Mathf.Sqrt(rx*rx+ry*ry+rz*rz)-radius;float cap=t<start?start-t:t>end?t-end:0;
                        float sd=cap>0?Mathf.Sqrt(Mathf.Max(radial,0)*Mathf.Max(radial,0)+cap*cap):radial;if(sd<pad0)pad0=sd;}
                }
                if(pad0<=.001f)break;
                var b=joints[j].bone;var bp=b.position;var tip=j<2?joints[j+1].bone.position:b.TransformPoint(joints[2].tip);var dir=tip-bp;
                var vb=bp-origin;var toAxis=-(vb-axis*Vector3.Dot(vb,axis));var turnAxis=Vector3.Cross(dir,toAxis);if(turnAxis.sqrMagnitude<1e-12f)continue;turnAxis.Normalize();
                var from=b.rotation;float bestA=0,bestD=pad0;float inner=radius-.0035f,inner2=inner>0?inner*inner:-1;
                for(float a=2;a<=ThumbTurnLimit[j];a+=2){
                    var q=Quaternion.AngleAxis(a,turnAxis);var t0=vb-q*vb;
                    float x=q.x,y=q.y,z=q.z,w=q.w,x2=x+x,y2=y+y,z2=z+z,xx=x*x2,yy=y*y2,zz=z*z2,xy=x*y2,xz=x*z2,yz=y*z2,wx=w*x2,wy=w*y2,wz=w*z2;
                    float m00=1-(yy+zz),m01=xy-wz,m02=xz+wy,m10=xy+wz,m11=1-(xx+zz),m12=yz-wx,m20=xz-wy,m21=yz+wx,m22=1-(xx+yy);
                    bool through=false;float d=float.PositiveInfinity;
                    for(int k=j;k<3&&!through;k++){
                        var src=tSkin[k];int n=tCount[k];
                        for(int i=0;i<n;i++){
                            var p=src[i];float vx=m00*p.x+m01*p.y+m02*p.z+t0.x,vy=m10*p.x+m11*p.y+m12*p.z+t0.y,vz=m20*p.x+m21*p.y+m22*p.z+t0.z;
                            float t=vx*ax+vy*ay+vz*az;float rx=vx-ax*t,ry=vy-ay*t,rz=vz-az*t,r2=rx*rx+ry*ry+rz*rz;
                            bool capped=t<start||t>end;
                            if(!capped&&inner2>0&&r2<inner2){through=true;break;}   // would pass into the handle (the old Min(j)<-.0035)
                            if(k==2){
                                float radial=Mathf.Sqrt(r2)-radius;float cap=t<start?start-t:t>end?t-end:0;
                                float sd=cap>0?Mathf.Sqrt(Mathf.Max(radial,0)*Mathf.Max(radial,0)+cap*cap):radial;if(sd<d)d=sd;
                            }
                        }
                    }
                    if(through)break;
                    if(d<bestD){bestD=d;bestA=a;}
                    if(d<=.001f)break;
                }
                b.rotation=Quaternion.AngleAxis(bestA,turnAxis)*from;
            }
        }
        static void WrapDigitsSlow(MatchHeroLook hero,bool left,Vector3 origin,Vector3 axis,float radius,float start,float end)
        {
            var rest=Rest(hero);string prefix=left?"Left":"Right";
            if(!wrapMemory.TryGetValue((hero,left),out var memory))wrapMemory[(hero,left)]=memory=new float[1+WrapDigitNames.Length*3];
            bool solved=memory[0]>.5f;
            // Rest's hinges come from a mirrored palm normal: +angle curls a LEFT finger and opens a RIGHT one (see ApplyFist).
            // The solver works in flexion (positive = curl toward the palm) and turns it into hinge angles here.
            float flex=FlexSign(hero,left);   // (11-24: FlexSign, the palm read from the hand) chat 4: measured per hero and hand (the male right hand curled the wrong way: fingers peeled off the handle)
            // In play the fingers move smoothly: every other frame reuses the previous answer (sampling tools always solve).
            // (HERO GRIPS 12-01: not for the new golfers: their hands turn on the shaft through the swing, so a reused answer left the fingers
            // 19-45 mm off the grip on alternate frames round impact; a racket is rigid in the hand, so tennis keeps the reuse)
            if(solved&&Application.isPlaying&&!(hero.golfKit&&hero.IsHero1130&&HeroGripSeat.On)&&((Time.frameCount+hero.GetInstanceID())&1)==1){
                for(int f=0;f<WrapDigitNames.Length;f++)for(int j=0;j<3;j++)
                    if(rest.TryGetValue(prefix+WrapDigitNames[f]+WrapJoints[j],out var rj))rj.bone.localRotation*=Quaternion.AngleAxis(flex*memory[1+f*3+j],rj.hinge);
                return;
            }
            var joints=new RestJoint[3];var pivot=new Vector3[3];var hinge=new Vector3[3];var lo=new float[3];var hi=new float[3];
            var world=new Vector3[3][];
            for(int f=0;f<WrapDigitNames.Length;f++){
                bool complete=true;
                for(int j=0;j<3;j++)if(!rest.TryGetValue(prefix+WrapDigitNames[f]+WrapJoints[j],out joints[j])||joints[j].skin==null||joints[j].skin.Length==0){complete=false;break;}
                if(!complete)continue;
                for(int j=0;j<3;j++){
                    var b=joints[j].bone;pivot[j]=b.position;hinge[j]=b.TransformDirection(joints[j].hinge).normalized*flex;
                    float current=flex*Twist(Quaternion.Inverse(joints[j].local)*b.localRotation,joints[j].hinge);
                    bool thumb=WrapDigitNames[f]=="Thumb";
                    lo[j]=Mathf.Max(-35,(thumb?-25:-10)-current);
                    // RACKET GRIP 2026-11-12: the floor above is counted from the bind pose, and a bind hand that is already curled (his) left
                    // no room to open: his fingers stayed up to 15 mm inside the handle. A finger may also open as far as its real bend now
                    // allows (straight, plus 10 degrees), measured on the bones.
                    if(!thumb&&WrapV2){
                        var hb=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
                        Vector3 a0=j==0?(hb?joints[0].bone.position-hb.position:Vector3.zero):j==1?joints[1].bone.position-joints[0].bone.position:joints[2].bone.position-joints[1].bone.position;
                        Vector3 a1=j==0?joints[1].bone.position-joints[0].bone.position:j==1?joints[2].bone.position-joints[1].bone.position:joints[2].bone.TransformPoint(joints[2].tip)-joints[2].bone.position;
                        if(a0.sqrMagnitude>1e-10f&&a1.sqrMagnitude>1e-10f)lo[j]=Mathf.Max(-90,Mathf.Min(lo[j],-(Vector3.Angle(a0,a1)+10)));
                    }
                    hi[j]=Mathf.Max(lo[j],Mathf.Min(110,(thumb?ThumbLimit:WrapLimit)[j]-current));
                    var m=b.localToWorldMatrix;var skin=joints[j].skin;
                    if(world[j]==null||world[j].Length!=skin.Length)world[j]=new Vector3[skin.Length];
                    for(int i=0;i<skin.Length;i++)world[j][i]=m.MultiplyPoint3x4(skin[i]);
                }
                // How deep phalanx `seg` sits inside the handle (beyond the soft-contact tolerance) for the flexion changes `d` (degrees).
                float Depth(int seg,float[] d)
                {
                    var q0=Quaternion.AngleAxis(d[0],hinge[0]);var q1=Quaternion.AngleAxis(d[1],hinge[1]);var q2=Quaternion.AngleAxis(d[2],hinge[2]);
                    float worst=0;var src=world[seg];
                    for(int i=0;i<src.Length;i++){
                        var p=src[i];
                        if(seg==2)p=pivot[2]+q2*(p-pivot[2]);
                        if(seg>=1)p=pivot[1]+q1*(p-pivot[1]);
                        p=pivot[0]+q0*(p-pivot[0]);
                        var v=p-origin;float along=Vector3.Dot(v,axis);
                        if(along<start-.004f||along>end+.004f)continue;
                        float inside=radius-WrapTolerance-(v-axis*along).magnitude;if(inside>worst)worst=inside;
                    }
                    return worst;
                }
                // A grasp, as a motion: start from the clip's own curl (opened first if it already sinks into the handle), then every
                // joint closes in small steps; when a phalanx meets the handle, its joint and the joints before it stop and the joints
                // beyond it keep closing. With the handle across the finger roots that wraps the finger round it; nothing passes through.
                int slot=1+f*3;
                var delta=new float[3];
                for(int guard=0;guard<60;guard++){
                    int hit=-1;for(int seg=0;seg<3;seg++)if(Depth(seg,delta)>0){hit=seg;break;}
                    if(hit<0)break;
                    int open=hit;while(open>0&&delta[open]<=lo[open]+.01f)open--;
                    if(delta[open]<=lo[open]+.01f)break;
                    delta[open]=Mathf.Max(lo[open],delta[open]-GraspStep);
                }
                // A joint stops for good only when its own phalanx touches (and so do the joints before it); if a phalanx further out is
                // in the way it waits while the outer joints keep curling, which carries the fingertip round the handle instead of hooking.
                var moving=new[]{true,true,true};bool touched=false;
                for(int step=0;step<120;step++){
                    bool advanced=false;
                    for(int j=0;j<3;j++){
                        if(!moving[j])continue;
                        float was=delta[j];delta[j]=Mathf.Min(hi[j],was+GraspStep);
                        if(delta[j]<=was+1e-4f){moving[j]=false;continue;}
                        int hit=-1;for(int seg=j;seg<3;seg++)if(Depth(seg,delta)>0){hit=seg;break;}
                        if(hit<0){advanced=true;continue;}
                        delta[j]=was;
                        touched=true;
                        if(hit==j)for(int k=0;k<=j;k++)moving[k]=false;
                    }
                    if(!advanced)break;
                }
                // RACKET GRIP 2026-11-12: a thumb that never meets the handle closed to its limits, tucked into the hand; it stays lightly curled instead
                if(WrapV2&&WrapDigitNames[f]=="Thumb"&&!touched&&Depth(0,delta)<=0)for(int j=0;j<3;j++)delta[j]=Mathf.Max(lo[j],delta[j]*.35f);
#if UNITY_EDITOR
                if(System.Environment.GetEnvironmentVariable("GRIP_WRAP_LOG")=="1"&&Time.frameCount%30==0){var d0=new float[3];Debug.Log($"[WrapLog] {(hero.female?"F":"M")} {prefix}{WrapDigitNames[f]} startDepth {Depth(0,d0)*1000:0.0}/{Depth(1,d0)*1000:0.0}/{Depth(2,d0)*1000:0.0} mm lo {lo[0]:0}/{lo[1]:0}/{lo[2]:0} hi {hi[0]:0}/{hi[1]:0}/{hi[2]:0} delta {delta[0]:0}/{delta[1]:0}/{delta[2]:0} touched {touched} flex {flex:+0;-0} r {radius*1000:0.0}");}
#endif
                float b0=delta[0],b1=delta[1],b2=delta[2];
                memory[slot]=b0;memory[slot+1]=b1;memory[slot+2]=b2;
                joints[0].bone.localRotation*=Quaternion.AngleAxis(flex*b0,joints[0].hinge);
                joints[1].bone.localRotation*=Quaternion.AngleAxis(flex*b1,joints[1].hinge);
                joints[2].bone.localRotation*=Quaternion.AngleAxis(flex*b2,joints[2].hinge);
            }
            memory[0]=1;
        }

        static void FitDigits(MatchHeroLook hero,bool left,Vector3 origin,Vector3 axis,float radius,float padding,float proximalLimit,float distalLimit)
        {
            foreach(string digit in new[]{"Index","Middle","Ring","Little"})
            {
                var p=Bone(hero,left,digit,"Proximal");var m=Bone(hero,left,digit,"Intermediate");var d=Bone(hero,left,digit,"Distal");
                if(!p||!m||!d)continue;
                float length=Mathf.Max(.009f,Vector3.Distance(m.position,d.position)*.75f);
                Vector3 Tip()=>d.position+d.up*length;
                var originalTip=Tip();var delta=originalTip-origin;float along=Vector3.Dot(delta,axis);
                var radial=delta-axis*along;if(radial.magnitude<radius+padding)continue;
                var target=origin+axis*along+radial.normalized*(radius+padding);
                var chain=new[]{p,m,d};var total=new float[3];
                for(int pass=0;pass<3;pass++)for(int j=2;j>=0;j--)
                {
                    var b=chain[j];var finger=j<2 ? chain[j+1].position-b.position:d.up*length;
                    var centre=origin+axis*Vector3.Dot(b.position-origin,axis);
                    var hinge=Vector3.Cross(finger.normalized,(centre-b.position).normalized).normalized;
                    if(hinge.sqrMagnitude<.5f)continue;
                    var from=Vector3.ProjectOnPlane(Tip()-b.position,hinge);var to=Vector3.ProjectOnPlane(target-b.position,hinge);
                    if(from.sqrMagnitude<1e-8f||to.sqrMagnitude<1e-8f)continue;
                    float request=Vector3.SignedAngle(from,to,hinge);
                    float next=Mathf.Clamp(total[j]+request,-15,j==0 ? proximalLimit:distalLimit);
                    b.rotation=Quaternion.AngleAxis(next-total[j],hinge)*b.rotation;total[j]=next;
                }
            }
        }
    }
}
