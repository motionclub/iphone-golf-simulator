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
            if (look && look.golfKit) return;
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
        public static void ApplyFreeHand(MatchHeroLook hero,float dt)
        {
            if(!hero||hero.golfKit||!hero.racketGrip||System.Environment.GetEnvironmentVariable("HERO_FREE_HAND")=="0")return;
            var hand=hero.Bone(HumanBodyBones.LeftHand);if(!hand)return;
            var rest=Rest(hero);
            // off the racket: farther than a hand's length from the handle / throat line
            var g=hero.racketGrip;var axis=g.up.normalized;var d=hand.position-g.position;float along=Mathf.Clamp(Vector3.Dot(d,axis),-.05f,.35f*Mathf.Abs(g.lossyScale.y));
            float off=Mathf.InverseLerp(.10f,.17f,(d-axis*along).magnitude);
            // a fist stays a fist
            float curl=0;int n=0;
            foreach(string digit in new[]{"Index","Middle","Ring","Little"}){
                var p=Bone(hero,true,digit,"Proximal");var m=Bone(hero,true,digit,"Intermediate");var t=Bone(hero,true,digit,"Distal");if(!p||!m||!t)continue;
                curl+=Vector3.Angle(p.position-hand.position,m.position-p.position)+Vector3.Angle(m.position-p.position,t.position-m.position);n++;
            }
            if(n>0&&curl/n>140)off=0;
            float target=off*RelaxWeight;
            if(!freeWeight.TryGetValue(hero,out var w))w=target;
            w=Mathf.MoveTowards(w,target,(dt>0?dt:1f/60)/.15f);freeWeight[hero]=w;
            if(w<=.001f)return;
            foreach(string digit in new[]{"Index","Middle","Ring","Little","Thumb"})
                for(int j=0;j<3;j++){
                    if(!rest.TryGetValue("Left"+digit+WrapJoints[j],out var r))continue;
                    float angle=(digit=="Thumb"?RelaxThumb:RelaxCurl)[j]+(digit=="Little"?6:digit=="Ring"?3:0);   // the outer fingers curl a little more, as in a loose hand
                    var relaxed=r.local*Quaternion.AngleAxis(CurlSign(hero,true)*angle,r.hinge);
                    r.bone.localRotation=Quaternion.Slerp(r.bone.localRotation,relaxed,w);
                }
            // a loose hand fans its fingers only slightly: pull each finger's spread toward a small fan round the middle finger
            // (index -6, ring +5, little +10 deg in the palm plane), about the palm normal only, so the curl above is kept
            if(!rest.TryGetValue("LeftMiddleProximal",out var mid)||!rest.TryGetValue("LeftMiddleIntermediate",out var midI))return;
            var pn=hand.TransformDirection(mid.palmNormal).normalized;
            var dm=Vector3.ProjectOnPlane(midI.bone.position-mid.bone.position,pn);
            foreach(var (digit,fan) in new[]{("Index",-6f),("Ring",5f),("Little",10f)}){
                if(!rest.TryGetValue("Left"+digit+"Proximal",out var p)||!rest.TryGetValue("Left"+digit+"Intermediate",out var pi))continue;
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
            if(GolfGripV2){var rest=Rest(hero);foreach(var f in WrapDigitNames)foreach(var j in WrapJoints)if(rest.TryGetValue("Right"+f+j,out var rj)&&rj.bone)rj.bone.localRotation=rj.local;}
            WrapDigits(hero,false,origin,axis,handle.radius*scale,handle.start*scale,handle.end*scale);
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
        void OnDestroy(){if(look){curlSign.Remove((look,true));curlSign.Remove((look,false));flexSign.Remove((look,true));flexSign.Remove((look,false));golfData.Remove(look);restData.Remove(look);wrapMemory.Remove((look,false));wrapMemory.Remove((look,true));golfShaft.Remove(look);handles.Remove(look);}}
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
        public static float GolfShaftAngle=50,GolfTurnLimit=30,GolfOverlap=.012f;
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
        static void ArmTo(MatchHeroLook hero,bool left,Vector3 wrist,Quaternion rotation)
        {
            var upper=hero.Bone(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);var lower=hero.Bone(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
            if(!upper||!lower||!hand)return;
            var shoulder=upper.position;var elbow=lower.position;float a=Vector3.Distance(shoulder,elbow),b=Vector3.Distance(elbow,hand.position);
            var dir=wrist-shoulder;float d=Mathf.Clamp(dir.magnitude,Mathf.Abs(a-b)+1e-4f,a+b-1e-4f);dir.Normalize();
            var pole=Vector3.ProjectOnPlane(elbow-shoulder,dir);if(pole.sqrMagnitude<1e-10f)pole=Vector3.ProjectOnPlane(upper.forward,dir);pole.Normalize();
            float run=(a*a-b*b+d*d)/(2*d);var target=shoulder+dir*run+pole*Mathf.Sqrt(Mathf.Max(0,a*a-run*run));
            upper.rotation=Quaternion.FromToRotation(elbow-shoulder,target-shoulder)*upper.rotation;
            lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,(shoulder+dir*d)-lower.position)*lower.rotation;
            hand.rotation=rotation;
        }
        static void GolfHandsOnGrip(MatchHeroLook hero,GolfGripData data,int active,Vector3 along,float scale)
        {
            var end=data.ends[active];
            Vector3 localAxis=Mathf.Abs(end.x)>Mathf.Abs(end.y)&&Mathf.Abs(end.x)>Mathf.Abs(end.z) ? Vector3.right*Mathf.Sign(end.x) : Mathf.Abs(end.y)>Mathf.Abs(end.z) ? Vector3.up*Mathf.Sign(end.y):Vector3.forward*Mathf.Sign(end.z);
            var shaft=GolfShaft(hero,data,active,localAxis);var axis=along.normalized;var origin=data.grip.position;
            var clubPosition=data.grip.position;var clubRotation=data.grip.rotation;
            // 1. the shaft diagonally across each hand
            foreach(bool left in new[]{true,false}){
                var hand=hero.Bone(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);var mid=Bone(hero,left,"Middle","Proximal");if(!hand||!mid)continue;
                var n=hand.TransformDirection(PalmLocal(hero,left)).normalized;var u=Vector3.ProjectOnPlane(mid.position-hand.position,n).normalized;
                var a=Vector3.ProjectOnPlane(axis,n);if(a.sqrMagnitude<.04f||u.sqrMagnitude<.5f)continue;a.Normalize();if(Vector3.Dot(a,u)<0)a=-a;
                float phi=Vector3.SignedAngle(a,u,n);float want=Mathf.Clamp(GolfShaftAngle-Mathf.Abs(phi),0,GolfTurnLimit);if(want<.1f)continue;
                var centre=(hand.position+mid.position)*.5f;var c=origin+axis*Vector3.Dot(centre-origin,axis);
                var turn=Quaternion.AngleAxis((phi>=0?1:-1)*want,n);
                ArmTo(hero,left,c+turn*(hand.position-c),turn*hand.rotation);
            }
            // 2. the trail hand's little finger just past the lead index knuckle (overlap)
            {
                var leadIndex=Bone(hero,true,"Index","Proximal");var trailLittle=Bone(hero,false,"Little","Proximal");var trail=hero.Bone(HumanBodyBones.RightHand);
                if(leadIndex&&trailLittle&&trail){
                    float s=Vector3.Dot(leadIndex.position-origin,axis)+GolfOverlap*scale-Vector3.Dot(trailLittle.position-origin,axis);
                    s=Mathf.Clamp(s,-.08f*scale,.08f*scale);
                    if(Mathf.Abs(s)>.001f*scale)ArmTo(hero,false,trail.position+axis*s,trail.rotation);
                }
            }
            // 2b. each hand lifted clear of the shaft: where the finger roots (proximal phalanges) or the palm already sink into the grip the
            //     wrap can only open the fingers (it never passes through), which left the trail hand flat under the shaft
            {
                var rest=Rest(hero);float rad=shaft.radius*scale;
                foreach(bool left in new[]{true,false}){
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
            {
                var rest=Rest(hero);
                foreach(var side in new[]{"Left","Right"})foreach(var f in WrapDigitNames)foreach(var j in WrapJoints)if(rest.TryGetValue(side+f+j,out var rj)&&rj.bone)rj.bone.localRotation=rj.local;
            }
            // 3. fingers and thumbs closed on the shaft
            WrapDigits(hero,true,origin,axis,shaft.radius*scale,(shaft.top-.01f)*scale,shaft.bottom*scale);
            WrapDigits(hero,false,origin,axis,shaft.radius*scale,(shaft.top-.01f)*scale,shaft.bottom*scale);
            data.grip.SetPositionAndRotation(clubPosition,clubRotation);
#if UNITY_EDITOR
            if(System.Environment.GetEnvironmentVariable("GRIP_DEBUG")=="1"&&Time.frameCount%20==0)foreach(bool left in new[]{true,false})if(wrapMemory.TryGetValue((hero,left),out var mem)){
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
        static void WrapDigits(MatchHeroLook hero,bool left,Vector3 origin,Vector3 axis,float radius,float start,float end)
        {
            var rest=Rest(hero);string prefix=left?"Left":"Right";
            if(!wrapMemory.TryGetValue((hero,left),out var memory))wrapMemory[(hero,left)]=memory=new float[1+WrapDigitNames.Length*3];
            bool solved=memory[0]>.5f;
            // Rest's hinges come from a mirrored palm normal: +angle curls a LEFT finger and opens a RIGHT one (see ApplyFist).
            // The solver works in flexion (positive = curl toward the palm) and turns it into hinge angles here.
            float flex=FlexSign(hero,left);   // (11-24: FlexSign, the palm read from the hand) chat 4: measured per hero and hand (the male right hand curled the wrong way: fingers peeled off the handle)
            // In play the fingers move smoothly: every other frame reuses the previous answer (sampling tools always solve).
            if(solved&&Application.isPlaying&&((Time.frameCount+hero.GetInstanceID())&1)==1){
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
