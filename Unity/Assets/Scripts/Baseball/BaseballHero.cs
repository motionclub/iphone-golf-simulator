using GolfArcade.Hub;
using GolfArcade.Tennis;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// A ballplayer: the standard match hero in the golf kit (polo, belt, trousers, cap, batting gloves: a ball uniform in the team's
    /// colours; PLAN_Baseball.md D5), walking and running on its own clips (HubHeroAnimator) with the baseball moves posed in code on
    /// top: two-bone IK for the arms and legs, hip and chest turns, the feet planted and pivoting on the balls of the feet, the hands
    /// turned to the bat, the ball and the glove's pocket, keyed per move (the bat-led swing, the pitching delivery, the catcher's
    /// squat, the fielder's ready crouch and catches by height, the crow-hop throw, the layout dive and the get-up, the leap at the
    /// wall, the umpire's calls). The pose is applied inside the animator's pass (AfterPose), before the skin and garment passes, so
    /// the arms and the shirt deform for the baseball pose. Positions are in the hero's own frame (+z ahead, +x right), scaled to the
    /// hero's hip height.
    [DefaultExecutionOrder(950)]   // after HubHeroAnimator (900) when it is missing and the pose runs in LateUpdate
    public sealed partial class BaseballHero : MonoBehaviour
    {
        public enum Move { Free, Batter, Pitcher, Catcher, Fielder, Umpire }

        public MatchHeroLook Look { get; private set; }
        public HubHeroAnimator Anim { get; private set; }
        public bool Female { get; private set; }
        public Move Mode = Move.Free;

        // ---- what the game drives each frame
        /// Batter: swing progress (-1 = in the stance; 0 load .. .5 contact .. 1 finish), the ball height to meet.
        public float Swing = -1, MeetHeight = .85f;
        /// (12-10) The batter's bat follows the player's phone in the stance: how far it is tipped toward the plate (+) or back (-)
        /// and down (+) or up (-), -1..1 (0 = the stance's own waggle); and the bunt, 0 (swinging stance) .. 1 (squared, bat out
        /// level over the plate).
        public Vector2 BatWiggle; public float Bunt;
        /// Pitcher: time into the delivery (s; < 0 = in the set), see BaseballPitch.Windup.
        public float Delivery = -1;
        /// Fielders and the catcher: where the glove goes (null = the ready spot), and a throw in progress (0..1, < 0 none; the
        /// ball leaves the hand at ThrowRelease).
        public Vector3? GloveAt;
        public float Throwing = -1;
        public const float ThrowRelease = .54f, TossRelease = .7f;
        /// Fielders: how deep the ready crouch is (0 stand .. 1 crouch).
        public float Ready;
        /// Where the eyes go (null = straight ahead), how far the head may turn (degrees) and how much of the way it goes.
        public Vector3? LookAt;
        public float LookLimit = 70, LookShare = .7f;
        /// The ball rides in the right hand (pitcher before the release, fielders after a catch).
        public bool HoldsBall;
        public Transform BallInHand;
        /// A clutch catch. Dive: 0..1 from the plant to laid out flat on the grass (the root is moved by the game), DiveRise 0..1
        /// back up to the feet. Lift: metres off the ground (the leap at the wall), LeapT 0..1 through the jump (crouch, up, land).
        public float Dive, DiveRise, Lift, LeapT;
        /// The umpire's signal: "strike", "out", "safe" ("" none) and how far into it (seconds).
        public string Signal = ""; public float SignalT;

        public GameObject Bat, Glove;
        Transform hips, spine, chest, upperChest, head, neck;
        Transform lUpper, lLower, lHand, rUpper, rLower, rHand;
        Transform lThigh, lShin, lFoot, rThigh, rShin, rFoot, lToes, rToes;
        Transform[][] fingersL, fingersR;
        Transform rIdx, rLit, rMid, lIdx, lLit, lMid;
        float scale = 1, ankle = .08f;
        /// The leg (hip joint to the ground, in pose units) and the arm (shoulder to wrist, metres) the captured moves are sized to.
        float legU = .92f, armLen = .55f;

        // ---- movement (runners, fielders): the game sets a goal and a speed; the legs walk/run on the clips
        Vector3 goal; float goalSpeed, yaw, targetYaw, speed; bool moving;
        public bool Arrived => !moving;
        public Vector3 Position => transform.position;
        /// The head bone (the TV's portrait camera frames it), null before the rig is found.
        public Transform HeadBone => head;
        /// Ground speed (m/s) the legs are animating at.
        public float Speed => speed;

        /// Which of the six heroes this is (Hero1130Body ids, e.g. "black_female"); null = this phone's own pick for that sex.
        public string HeroId { get; private set; }

        /// Which of the heroes' sport outfits is the ball uniform.
        public static string UniformSport = "bowling";

        public static BaseballHero Spawn(Transform parent, bool female, string name, string heroId = null)
        {
            var root = new GameObject(name);
            root.AddComponent<GolfArcade.CharacterLod.HeroLodExempt>();   // full detail, as the bowlers: the kit bodies' LOD copies show holes
            root.transform.SetParent(parent, false);
            var prefab = Resources.Load<GameObject>(GolfArcade.Game.HeroAssets.GolfKitPrefab(female));   // polo, belt, trousers, cap, gloves
            if (!prefab) prefab = TennisCustomization.HeroBase(female);
            if (!prefab) { Debug.LogError("[Baseball] match hero prefab missing: " + TennisCustomization.HeroPath(female)); return null; }
            // MIXED HEROES 12-07: MatchHeroLook builds the body in Awake (Hero1130Body.Apply reads Hero1130Body.Id), so the hero is
            // picked for exactly this instantiate and the test / global pick is put back right after
            var forced = Hero1130Body.ForceId; var forcedSport = Hero1130Body.ForceSport;
            if (!string.IsNullOrEmpty(heroId)) Hero1130Body.ForceId = heroId;
            // (12-11 c, "make the characters way more polished") the ball uniform: the six heroes' bowling set is a short-sleeved
            // button jersey and long trousers (in the team colours), where the golf set put the women in skirts and sleeveless tops
            if (string.IsNullOrEmpty(forcedSport) && string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("HERO_1130_SPORT"))) Hero1130Body.ForceSport = UniformSport;
            GameObject go;
            try { go = Instantiate(prefab, root.transform, false); }
            finally { Hero1130Body.ForceId = forced; Hero1130Body.ForceSport = forcedSport; }
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
            var hero = root.AddComponent<BaseballHero>();
            hero.Female = female; hero.HeroId = heroId;
            hero.Look = go.GetComponent<MatchHeroLook>();
            if (hero.Look && hero.Look.racketGrip) foreach (var r in hero.Look.racketGrip.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            // the kit's own cap (Kit_Head) is the ball cap: no second cap or golf glove from the accessories
            if (hero.Look) { var acc = HeroAccessories.For(hero.Look); acc.Unequip(AccessorySlot.Headwear); acc.Unequip(AccessorySlot.Glove); acc.SetCarry(false); }
            hero.Anim = HubHeroAnimator.Attach(go);
            if (hero.Anim) { hero.Anim.GameTime = true; hero.Anim.SyncGait = true; hero.Anim.MaxRunRate = 2.3f; hero.Anim.AfterPose += hero.PoseNow; }
            hero.Bind();
            hero.FitHelmet();
            return hero;
        }

        /// Team colours: the jersey (and the cap and gloves with it), the trousers, the shoes; the skin.
        public void Dress(Color shirt, Color pants, Color shoes, Color? skin)
        {
            if (helmetMat) helmetMat.SetColor("_BaseColor", shirt);
            if (!Look) return;
            Look.SetKit(shirt, pants, shoes);
            if (skin.HasValue) Look.SetSkin(skin.Value);
        }

        // ---- the batting helmet (batters and runners), worn in place of the kit's cap: fitted to the cap once, in the bind pose
        GameObject helmet; Renderer cap; Material helmetMat;
        public void WearHelmet(bool on)
        {
            if (helmet) helmet.SetActive(on);
            if (cap) cap.enabled = !on || !helmet;
        }

        void FitHelmet()
        {
            if (!head) return;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == "Kit_Head") cap = r;
            // the six heroes (Hero1130Body) hide the classic kit: no cap, so the shell is sized on the head itself (the body's skin above the neck)
            if (Look && Look.IsHero1130) cap = null;
            SkinnedMeshRenderer shellOn = cap as SkinnedMeshRenderer;
            if (!shellOn && Look && Look.IsHero1130 && neck) shellOn = Look.body;
            // the cap's extent in the hero's frame: the shell spans its width, sits on its crown and its back
            float rx = .095f * scale; var centre = transform.InverseTransformPoint(head.position) + Vector3.up * .1f * scale;
            if (shellOn is SkinnedMeshRenderer smr)
            {
                var baked = new Mesh(); smr.BakeMesh(baked, true);
                Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                float above = smr == cap ? float.NegativeInfinity : transform.InverseTransformPoint(head.position).y - .02f * scale;
                foreach (var v in baked.vertices) { var p = transform.InverseTransformPoint(smr.transform.position + smr.transform.rotation * v); if (p.y < above) continue; lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                Destroy(baked);
                if (hi.x > lo.x)
                {
                    rx = (hi.x - lo.x) * .5f;
                    centre = new Vector3((lo.x + hi.x) * .5f, hi.y - rx * 1.06f, lo.z + rx * 1.15f);
                }
            }
            helmet = new GameObject("BattingHelmet");
            helmet.AddComponent<MeshFilter>().sharedMesh = BaseballArt.HelmetMesh();
            helmetMat = BaseballArt.Lit(new Color(.10f, .15f, .30f), .85f);
            helmet.AddComponent<MeshRenderer>().sharedMaterial = helmetMat;
            helmet.transform.SetPositionAndRotation(transform.TransformPoint(centre), transform.rotation);
            helmet.transform.localScale = Vector3.one * rx;
            helmet.transform.SetParent(head, true);
            helmet.SetActive(false);
        }

        void Bind()
        {
            if (!Look) return;
            Transform B(HumanBodyBones b) => Look.Bone(b);
            hips = B(HumanBodyBones.Hips); spine = B(HumanBodyBones.Spine); chest = B(HumanBodyBones.Chest); upperChest = B(HumanBodyBones.UpperChest);
            neck = B(HumanBodyBones.Neck); head = B(HumanBodyBones.Head);
            lUpper = B(HumanBodyBones.LeftUpperArm); lLower = B(HumanBodyBones.LeftLowerArm); lHand = B(HumanBodyBones.LeftHand);
            rUpper = B(HumanBodyBones.RightUpperArm); rLower = B(HumanBodyBones.RightLowerArm); rHand = B(HumanBodyBones.RightHand);
            lClav = B(HumanBodyBones.LeftShoulder); rClav = B(HumanBodyBones.RightShoulder);
            lThigh = B(HumanBodyBones.LeftUpperLeg); lShin = B(HumanBodyBones.LeftLowerLeg); lFoot = B(HumanBodyBones.LeftFoot);
            rThigh = B(HumanBodyBones.RightUpperLeg); rShin = B(HumanBodyBones.RightLowerLeg); rFoot = B(HumanBodyBones.RightFoot);
            lToes = B(HumanBodyBones.LeftToes); rToes = B(HumanBodyBones.RightToes);
            rIdx = B(HumanBodyBones.RightIndexProximal); rLit = B(HumanBodyBones.RightLittleProximal); rMid = B(HumanBodyBones.RightMiddleProximal);
            lIdx = B(HumanBodyBones.LeftIndexProximal); lLit = B(HumanBodyBones.LeftLittleProximal); lMid = B(HumanBodyBones.LeftMiddleProximal);
            fingersL = Fingers(true); fingersR = Fingers(false);
            if (hips) scale = Mathf.Clamp(transform.InverseTransformPoint(hips.position).y / .98f, .8f, 1.2f);
            if (lFoot) ankle = Mathf.Clamp(transform.InverseTransformPoint(lFoot.position).y, .04f, .14f);
            if (lThigh && lShin && lFoot) legU = ((lShin.position - lThigh.position).magnitude + (lFoot.position - lShin.position).magnitude + ankle) / scale;
            if (lUpper && lLower && lHand) armLen = (lLower.position - lUpper.position).magnitude + (lHand.position - lLower.position).magnitude;
            MeasureFeet();
        }

        Transform[][] Fingers(bool left)
        {
            HumanBodyBones[,] ids = left
                ? new[,] { { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal }, { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal }, { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal }, { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal } }
                : new[,] { { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal }, { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal }, { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal }, { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal } };
            var f = new Transform[4][];
            for (int i = 0; i < 4; i++) f[i] = new[] { Look.Bone(ids[i, 0]), Look.Bone(ids[i, 1]), Look.Bone(ids[i, 2]) };
            return f;
        }

        // ------------------------------------------------------------------ movement
        public void Place(Vector3 at, float facingYaw)
        {
            transform.position = at; goal = at; moving = false; speed = 0;
            yaw = targetYaw = facingYaw; yawVel = 0; transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (Anim) Anim.ResetFootTracking();
        }

        /// Runs (or walks) to `to` at up to `top` m/s, then turns to `faceYaw` (NaN: keeps facing the way it ran).
        public void RunTo(Vector3 to, float top, float faceYaw = float.NaN)
        {
            goal = new Vector3(to.x, 0, to.z); goalSpeed = top; moving = (goal - Flat(transform.position)).sqrMagnitude > .0004f;
            targetYaw = float.IsNaN(faceYaw) ? (moving ? Yaw(goal - Flat(transform.position)) : yaw) : faceYaw;
            faceAfter = faceYaw;
        }
        float faceAfter = float.NaN;

        /// Puts the hero exactly here this frame, moving at `groundSpeed` (the play's timeline drives runners and fielders).
        public void Drive(Vector3 at, float facingYaw, float groundSpeed)
        {
            moving = false; goal = Flat(at);
            transform.position = Flat(at) + Vector3.up * Lift; speed = groundSpeed;
            yaw = TurnToward(yaw, facingYaw, Time.deltaTime); targetYaw = facingYaw;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            driven = true;
        }
        bool driven;

        public void Face(float facingYaw) { targetYaw = facingYaw; }

        /// (12-11 c) Turns ease in and out (a damped turn, quicker standing than at a run) instead of a constant snap.
        float yawVel;
        float TurnToward(float from, float to, float dt)
        {
            float smooth = Mathf.Lerp(.07f, .16f, Mathf.InverseLerp(1, 7, speed));
            return Mathf.SmoothDampAngle(from, to, ref yawVel, smooth, 900, dt);
        }
        public static float Yaw(Vector3 dir) => Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        public bool Emote(string id) => Anim && Anim.Play(id);

        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0) return;
            if (moving)
            {
                var to = goal - Flat(transform.position); float d = to.magnitude;
                speed = Mathf.MoveTowards(speed, d < .6f ? Mathf.Min(goalSpeed, d * 3) : goalSpeed, 9 * dt);
                transform.position += d > 1e-4f ? to / d * Mathf.Min(d, speed * dt) : Vector3.zero;
                if (d > .05f) targetYaw = Yaw(to);
                if (d <= .01f) { moving = false; speed = 0; if (!float.IsNaN(faceAfter)) targetYaw = faceAfter; }
            }
            else if (!driven) speed = Mathf.MoveTowards(speed, 0, 8 * dt);
            driven = false;
            yaw = TurnToward(yaw, targetYaw, dt);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            // the legs' clip blend follows the ground speed smoothly (a runner set going at full speed eases into the run cycle)
            animSpeed = Mathf.MoveTowards(animSpeed, speed, 16 * dt);
            if (Anim) Anim.Tick(animSpeed, dt);
        }
        float animSpeed;

        // ------------------------------------------------------------------ poses
        /// One frame of a move: targets in the hero's frame (metres at a 0.98 m hip height), turns in degrees, weights 0..1.
        public struct Pose
        {
            public Vector3 Hips; public float HipsYaw, HipsRoll, ChestYaw, ChestPitch, ChestRoll;
            public Vector3 FootL, FootR, KneeL, KneeR;
            public Vector3 HandL, HandR, ElbowL, ElbowR;
            public float Legs, ArmL, ArmR, Body;
            /// The whole body tipped forward about the hips (degrees): a dive.
            public float Lean;
            /// The heel up off the ground (degrees, the foot pivoting on its ball; below 0 the toes come up, off the ground only) and
            /// the toes turned (degrees about up, + to the right).
            public float HeelL, HeelR, ToeL, ToeR;
            /// Which way each hand's fingers and palm face (hero frame) and how much of the way the hand turns there (the glove's
            /// pocket faces the ball; the throwing hand shows the ball back, then whips it through).
            public Vector3 FingersL, PalmL, FingersR, PalmR; public float AimL, AimR;
            /// A hand's place as a reach from its own shoulder (hero frame, in arm lengths) and how much of the way that wins over
            /// HandL/HandR: a captured arm keeps its shape on any hero's shoulders and arms.
            public Vector3 ReachL, ReachR; public float ShoulderL, ShoulderR;

            /// a * wa + b * wb, every field (the weights of a blend or a spline).
            public static Pose Add(in Pose a, float wa, in Pose b, float wb) => new Pose
            {
                Hips = a.Hips * wa + b.Hips * wb, HipsYaw = a.HipsYaw * wa + b.HipsYaw * wb, HipsRoll = a.HipsRoll * wa + b.HipsRoll * wb, ChestYaw = a.ChestYaw * wa + b.ChestYaw * wb,
                ChestPitch = a.ChestPitch * wa + b.ChestPitch * wb, ChestRoll = a.ChestRoll * wa + b.ChestRoll * wb,
                FootL = a.FootL * wa + b.FootL * wb, FootR = a.FootR * wa + b.FootR * wb, KneeL = a.KneeL * wa + b.KneeL * wb, KneeR = a.KneeR * wa + b.KneeR * wb,
                HandL = a.HandL * wa + b.HandL * wb, HandR = a.HandR * wa + b.HandR * wb, ElbowL = a.ElbowL * wa + b.ElbowL * wb, ElbowR = a.ElbowR * wa + b.ElbowR * wb,
                Legs = a.Legs * wa + b.Legs * wb, ArmL = a.ArmL * wa + b.ArmL * wb, ArmR = a.ArmR * wa + b.ArmR * wb, Body = a.Body * wa + b.Body * wb,
                Lean = a.Lean * wa + b.Lean * wb,
                HeelL = a.HeelL * wa + b.HeelL * wb, HeelR = a.HeelR * wa + b.HeelR * wb, ToeL = a.ToeL * wa + b.ToeL * wb, ToeR = a.ToeR * wa + b.ToeR * wb,
                FingersL = a.FingersL * wa + b.FingersL * wb, PalmL = a.PalmL * wa + b.PalmL * wb, FingersR = a.FingersR * wa + b.FingersR * wb, PalmR = a.PalmR * wa + b.PalmR * wb,
                AimL = a.AimL * wa + b.AimL * wb, AimR = a.AimR * wa + b.AimR * wb,
                ReachL = a.ReachL * wa + b.ReachL * wb, ReachR = a.ReachR * wa + b.ReachR * wb, ShoulderL = a.ShoulderL * wa + b.ShoulderL * wb, ShoulderR = a.ShoulderR * wa + b.ShoulderR * wb,
            };
            public static Pose Lerp(in Pose a, in Pose b, float t) => Add(a, 1 - t, b, t);
            /// A weighted sum of four poses (the spline's weights add up to 1); the weights stay within 0..1.
            public static Pose Sum(in Pose a, float wa, in Pose b, float wb, in Pose c, float wc, in Pose d, float wd) =>
                Add(Add(a, wa, b, wb), 1, Add(c, wc, d, wd), 1).Clamped();
            public Pose Clamped()
            {
                var p = this;
                p.Legs = Mathf.Clamp01(p.Legs); p.ArmL = Mathf.Clamp01(p.ArmL); p.ArmR = Mathf.Clamp01(p.ArmR); p.Body = Mathf.Clamp01(p.Body);
                p.AimL = Mathf.Clamp01(p.AimL); p.AimR = Mathf.Clamp01(p.AimR);
                p.ShoulderL = Mathf.Clamp01(p.ShoulderL); p.ShoulderR = Mathf.Clamp01(p.ShoulderR);
                return p;
            }
            /// The same pose with its weights off: blending toward it hands the body back to the clips.
            public Pose Released() { var p = this; p.Legs = p.ArmL = p.ArmR = p.Body = 0; p.Lean = p.HipsRoll = 0; p.AimL = p.AimR = 0; return p; }
        }

        /// The weights of the four keys around `t` for a smooth curve through all of them (Catmull-Rom on the key times, eased in and
        /// out at the first and last key): a move flows through its keys instead of stopping at each one.
        static void Spline(float[] times, float t, out int i0, out int i1, out int i2, out int i3, out float w0, out float w1, out float w2, out float w3)
        {
            int n = times.Length;
            if (t <= times[0] || n == 1) { i0 = i1 = i2 = i3 = 0; w0 = w2 = w3 = 0; w1 = 1; return; }
            if (t >= times[n - 1]) { i0 = i1 = i2 = i3 = n - 1; w0 = w2 = w3 = 0; w1 = 1; return; }
            int k = 1; while (k < n - 1 && t > times[k]) k++;
            i1 = k - 1; i2 = k; i0 = Mathf.Max(0, i1 - 1); i3 = Mathf.Min(n - 1, i2 + 1);
            float h = Mathf.Max(1e-4f, times[i2] - times[i1]), u = (t - times[i1]) / h, u2 = u * u, u3 = u2 * u;
            float h00 = 2 * u3 - 3 * u2 + 1, h10 = u3 - 2 * u2 + u, h01 = -2 * u3 + 3 * u2, h11 = u3 - u2;
            float a = i1 > 0 ? h10 * h / Mathf.Max(1e-4f, times[i2] - times[i0]) : 0;
            float b = i2 < n - 1 ? h11 * h / Mathf.Max(1e-4f, times[i3] - times[i1]) : 0;
            w0 = -a; w1 = h00 - b; w2 = h01 + a; w3 = b;
        }

        static Pose Keyed(Pose[] keys, float[] times, float t)
        {
            Spline(times, t, out int i0, out int i1, out int i2, out int i3, out float w0, out float w1, out float w2, out float w3);
            return Pose.Sum(keys[i0], w0, keys[i1], w1, keys[i2], w2, keys[i3], w3);
        }

        static Pose P(Vector3 hips, float hy, float cy, float cp, Vector3 fl, Vector3 fr, Vector3 hl, Vector3 hr, float cr = 0) => new Pose
        {
            Hips = hips, HipsYaw = hy, ChestYaw = cy, ChestPitch = cp, ChestRoll = cr, FootL = fl, FootR = fr, HandL = hl, HandR = hr,
            KneeL = new Vector3(-.2f, 0, 1), KneeR = new Vector3(.2f, 0, 1), ElbowL = new Vector3(-.4f, -1, -.3f), ElbowR = new Vector3(.4f, -1, -.3f),
            Legs = 1, ArmL = 1, ArmR = 1, Body = 1,
            FingersL = new Vector3(0, -1, .2f), PalmL = new Vector3(1, 0, 0), FingersR = new Vector3(0, -1, .2f), PalmR = new Vector3(-1, 0, 0),
        };
        static Pose Aim(Pose p, bool left, Vector3 fingers, Vector3 palm, float w = 1)
        {
            if (left) { p.FingersL = fingers; p.PalmL = palm; p.AimL = w; } else { p.FingersR = fingers; p.PalmR = palm; p.AimR = w; }
            return p;
        }
        static Pose Feet(Pose p, float heelL, float heelR, float toeL, float toeR) { p.HeelL = heelL; p.HeelR = heelR; p.ToeL = toeL; p.ToeR = toeR; return p; }
        static Pose Knees(Pose p, Vector3 l, Vector3 r) { p.KneeL = l; p.KneeR = r; return p; }
        static Pose Elbows(Pose p, Vector3 l, Vector3 r) { p.ElbowL = l; p.ElbowR = r; return p; }

        // ---- the batter (right-handed): the hero faces the plate (+z), the pitcher is on his left (-x), the catcher on his right (+x).
        // The body is a captured swing (BaseballHero.Mocap). THE BAT AND THE HANDS (12-08) are keyed in the CHEST's frame (origin
        // between the shoulders, x toward the right shoulder, y up, z out of the chest), so they turn with the captured body instead of
        // hanging in the hero's frame while the trunk turns away under them (the capture's own wrists drift 15-35 cm apart and point no
        // bat, so they are not used). The path is a real swing's: hands by the back shoulder, the barrel up and back; the load takes them
        // back; the launch slots the back elbow and the hands go down and inside while the barrel lags flat behind; at contact the arms
        // are out in front of the chest, the barrel square over the plate; extension toward the pitcher; the roll-over carries the
        // barrel across to the left and up, to a high two-handed finish over the front shoulder. Both hands then grip the handle for
        // real (GripBat), the elbows toward the keyed poles (also chest frame).
        struct BatKey
        {
            public Vector3 Grip, Dir, ElbowL, ElbowR;
            /// An offset of the grip in the hero's frame (pose units): the pitch's height and the plate zone.
            public Vector3 GripOff;
            public BatKey(Vector3 g, Vector3 d, Vector3 el, Vector3 er) { Grip = g; Dir = d.normalized; ElbowL = el; ElbowR = er; GripOff = Vector3.zero; }
            public static BatKey Lerp(in BatKey a, in BatKey b, float k) => new BatKey(Vector3.Lerp(a.Grip, b.Grip, k), Vector3.Slerp(a.Dir, b.Dir, k), Vector3.Lerp(a.ElbowL, b.ElbowL, k), Vector3.Lerp(a.ElbowR, b.ElbowR, k))
            { GripOff = Vector3.Lerp(a.GripOff, b.GripOff, k) };
        }
        static readonly float[] SwingTimes = { 0, .20f, .28f, .40f, .45f, .5f, .60f, .70f, .78f, 1f };
        // the top (right) hand's grip in metres from between the shoulders, the bat's heading (knob -> barrel), the elbows' poles
        static readonly BatKey[] SwingBat =
        {
            new BatKey(new Vector3(.14f, -.08f, .20f), new Vector3(.25f, .85f, -.45f), new Vector3(-.2f, -1, .4f), new Vector3(1, -.6f, -.2f)),       // stance: hands by the back shoulder
            new BatKey(new Vector3(.20f, -.06f, .14f), new Vector3(.30f, .85f, -.42f), new Vector3(-.2f, -1, .4f), new Vector3(1, -.5f, -.3f)),       // load: hands back
            new BatKey(new Vector3(.20f, -.07f, .14f), new Vector3(.32f, .83f, -.45f), new Vector3(-.2f, -1, .4f), new Vector3(1, -.6f, -.3f)),       // stride lands, hands still back
            new BatKey(new Vector3(.14f, -.20f, .20f), new Vector3(.60f, .55f, -.58f), new Vector3(-.3f, -1, .3f), new Vector3(.5f, -1, 0)),          // launch: the back elbow slots
            new BatKey(new Vector3(.04f, -.30f, .30f), new Vector3(.78f, .42f, -.46f), new Vector3(-.4f, -1, .2f), new Vector3(.3f, -1, .1f)),        // hands inside, the barrel lags above them
            new BatKey(new Vector3(.04f, -.34f, .40f), new Vector3(.95f, -.12f, .25f), new Vector3(-.6f, -1, 0), new Vector3(.3f, -1, -.1f)),         // contact: out front, square
            new BatKey(new Vector3(0, -.26f, .48f), new Vector3(.41f, -.05f, .91f), new Vector3(-.4f, -1, .1f), new Vector3(.2f, -1, .2f)),           // extension toward the pitcher
            new BatKey(new Vector3(-.08f, -.12f, .40f), new Vector3(-.55f, .45f, .70f), new Vector3(-.8f, -1, 0), new Vector3(-.2f, -1, .5f)),        // roll-over, across to the left
            new BatKey(new Vector3(-.15f, 0, .30f), new Vector3(-.60f, .60f, -.10f), new Vector3(-1, -.6f, 0), new Vector3(-.4f, -.6f, 1)),           // up round the front shoulder
            new BatKey(new Vector3(-.20f, .12f, .18f), new Vector3(.25f, .45f, -.85f), new Vector3(-1, -.5f, -.2f), new Vector3(-.3f, -.4f, 1)),      // finish: high, over the front shoulder
        };
        // ---- the catcher: down in the squat behind the plate on the balls of the feet, the mitt up as a target, the bare hand tucked
        // behind the right knee
        static Pose Squat(Vector3 glove)
        {
            var p = P(new Vector3(0, -.50f, -.04f), 0, 0, 16, new Vector3(-.32f, 0, .02f), new Vector3(.32f, 0, .02f), glove, new Vector3(.26f, .46f, -.04f));
            p = Feet(Knees(p, new Vector3(-.7f, 0, 1), new Vector3(.7f, 0, 1)), 18, 18, -18, 18);
            p.ElbowL = new Vector3(-.8f, -.6f, 0); p.ElbowR = new Vector3(1, .2f, -.4f);
            // the mitt open to the pitcher: fingers up for a pitch above the knees, down below them
            float up = Mathf.InverseLerp(.35f, .6f, glove.y);
            p = Aim(p, true, Vector3.Lerp(new Vector3(0, -1, .4f), new Vector3(-.2f, 1, .2f), up), new Vector3(0, 0, 1));
            p = Aim(p, false, new Vector3(0, -1, 0), new Vector3(-1, 0, 0), .7f);
            return p;
        }

        /// The catcher's toss back to the mound (k 0..1, the ball out at TossRelease): up out of the squat, the arm back, a lob.
        static Pose TossPose(Vector3 glove, float k)
        {
            var squat = Squat(glove);
            var rise = P(new Vector3(0, -.30f, 0), 40, 50, 14, squat.FootL, squat.FootR, new Vector3(-.10f, 1.0f, .32f), new Vector3(.32f, 1.32f, -.22f));
            rise = Aim(Feet(Knees(rise, squat.KneeL, squat.KneeR), 10, 10, -10, 20), false, new Vector3(0, 1, -.3f), new Vector3(.2f, 0, -1));
            rise.ElbowR = new Vector3(1, .2f, -.5f);
            var release = P(new Vector3(0, -.28f, .05f), -5, -15, 20, squat.FootL, squat.FootR, new Vector3(-.20f, .95f, .30f), new Vector3(.14f, 1.30f, .58f));
            release = Aim(Feet(Knees(release, squat.KneeL, squat.KneeR), 10, 10, -10, 18), false, new Vector3(0, .6f, 1), new Vector3(0, -.2f, 1));
            return Keyed(new[] { squat, rise, release }, new[] { 0, .35f, TossRelease }, Mathf.Clamp(k, 0, TossRelease));
        }

        // ---- fielders: the ready crouch (feet wide, hands out low, the glove open to the plate), then the glove to the ball (by its
        // height: a scoop with the fingers down for a grounder, two hands at the chest, fingers up and reaching over the head for a fly)
        static Pose ReadyCrouch(float k)
        {
            var stand = P(Vector3.zero, 0, 0, 2, new Vector3(-.16f, 0, 0), new Vector3(.16f, 0, 0), new Vector3(-.28f, .95f, .12f), new Vector3(.28f, .95f, .10f));
            stand.ArmL = stand.ArmR = 0; stand.Legs = 0; stand.Body = 0;
            stand = Aim(stand, true, new Vector3(-.2f, .3f, 1), new Vector3(0, .3f, 1), 0);
            var crouch = P(new Vector3(0, -.22f, -.04f), 0, 0, 30, new Vector3(-.37f, 0, .05f), new Vector3(.37f, 0, .03f), new Vector3(-.19f, .62f, .48f), new Vector3(.19f, .62f, .45f));
            crouch = Feet(Knees(crouch, new Vector3(-.5f, 0, 1), new Vector3(.5f, 0, 1)), 8, 8, -14, 14);
            crouch = Elbows(crouch, new Vector3(-1, -.4f, -.2f), new Vector3(1, -.4f, -.2f));
            crouch = Aim(crouch, true, new Vector3(-.25f, .35f, 1), new Vector3(0, .35f, 1), .9f);
            crouch = Aim(crouch, false, new Vector3(.2f, .2f, 1), new Vector3(-.4f, .4f, .4f), .5f);
            return Pose.Lerp(stand, crouch, Mathf.Clamp01(k));
        }

        /// Reaching for the ball at `g` (hero frame), from the ready crouch.
        static Pose CatchPose(Vector3 g)
        {
            float h = g.y;
            float low = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, 1.0f, h));     // a grounder
            float high = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.45f, 2.0f, h));      // over the head
            float up = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.75f, 1.15f, h));         // fingers up above the belt
            var p = ReadyCrouch(1);
            p.Hips = new Vector3(Mathf.Clamp(g.x * .25f, -.12f, .12f), -.08f - .36f * low + .06f * high, -.03f - .05f * low);
            p.ChestPitch = 10 + 50 * low - 14 * high;
            p.ChestYaw = Mathf.Clamp(g.x * 35, -30, 30); p.HipsYaw = p.ChestYaw * .4f;
            p.FootL = new Vector3(-.36f - .08f * low, 0, .08f); p.FootR = new Vector3(.34f + .08f * low, 0, -.02f);
            p = Feet(p, 6 + 18 * high, 6 + 18 * high, -16, 16);
            p.HandL = g;
            p.ElbowL = Vector3.Lerp(Vector3.Lerp(new Vector3(-1, .2f, -.4f), new Vector3(-1, -.8f, -.3f), up), new Vector3(-1, -.2f, .2f), high);
            // the throwing hand comes over to cover the pocket (above it on a grounder: the alligator)
            p.HandR = g + Vector3.Lerp(new Vector3(.10f, .13f, -.02f), new Vector3(.12f, -.02f, -.05f), up);
            p.ElbowR = new Vector3(1, -.6f, -.2f);
            p = Aim(p, true, Vector3.Lerp(new Vector3(0, -1, .45f), new Vector3(-.15f, 1, .25f), up), new Vector3(0, .25f + .4f * high, 1));
            p = Aim(p, false, Vector3.Lerp(new Vector3(0, -.4f, 1), new Vector3(0, 1, .2f), up), new Vector3(-1, -.1f, .2f), .8f);
            return p;
        }

        /// The throw (+z = where the ball goes, the ball out at ThrowRelease): captured (the stride, the arm cocked high behind the
        /// head with the glove at the target, through and out in front, the back leg kicking through).
        Pose ThrowPose(float t) => Captured(ThrowCap, Mathf.Clamp01(t));

        // ---- the umpire: set behind the catcher (hands on the knees), then the calls: the strike punch-out, the out hammer, the safe sweep
        static Pose UmpireSet(float k)
        {
            var stand = P(Vector3.zero, 0, 0, 2, new Vector3(-.18f, 0, 0), new Vector3(.18f, 0, 0), new Vector3(-.26f, .92f, .06f), new Vector3(.26f, .92f, .06f));
            stand.ArmL = stand.ArmR = 0; stand.Legs = 0; stand.Body = 0;
            var set = P(new Vector3(0, -.30f, -.06f), 0, 0, 26, new Vector3(-.36f, 0, .02f), new Vector3(.34f, 0, -.04f), new Vector3(-.24f, .62f, .30f), new Vector3(.24f, .62f, .30f));
            set = Feet(Knees(set, new Vector3(-.6f, 0, 1), new Vector3(.6f, 0, 1)), 0, 0, -12, 12);
            set.ElbowL = new Vector3(-1, -.4f, 0); set.ElbowR = new Vector3(1, -.4f, 0);
            set = Aim(Aim(set, true, new Vector3(0, -1, .2f), new Vector3(0, 0, -1), .7f), false, new Vector3(0, -1, .2f), new Vector3(0, 0, -1), .7f);
            return Pose.Lerp(stand, set, Mathf.Clamp01(k));
        }

        static Pose UmpireCall(string kind, float t)
        {
            var up = P(new Vector3(0, -.02f, 0), 0, 0, 2, new Vector3(-.18f, 0, 0), new Vector3(.18f, 0, 0), new Vector3(-.24f, .95f, .12f), new Vector3(.26f, .95f, .12f));
            up.ArmL = 0;
            Pose a, b, c;
            switch (kind)
            {
                case "strike":
                    // the fist comes up by the ear, then punches out to the side with a turn
                    a = up; a.HandR = new Vector3(.30f, 1.58f, .05f); a.ElbowR = new Vector3(1, -.6f, -.3f); a.HipsYaw = -6; a.ChestYaw = -14;
                    b = a; b.HandR = new Vector3(.78f, 1.48f, .18f); b.ElbowR = new Vector3(.4f, -1, -.4f); b.HipsYaw = 14; b.ChestYaw = 30; b.FootR = new Vector3(.36f, 0, .05f); b.ToeR = 30;
                    b = Aim(b, false, new Vector3(1, 0, .2f), new Vector3(0, -1, 0), .8f);
                    c = b; c.HandR = new Vector3(.74f, 1.44f, .16f);
                    break;
                case "out":
                    a = up; a.HandR = new Vector3(.22f, 1.92f, .14f); a.ElbowR = new Vector3(1, .2f, -.3f);
                    b = a; b.HandR = new Vector3(.30f, 1.24f, .32f); b.ChestPitch = 14; b.ElbowR = new Vector3(1, -.5f, 0);
                    c = b;
                    break;
                default:   // safe: the arms cross low, then sweep out flat
                    a = up; a.ArmL = 1; a.HandL = new Vector3(.10f, 1.18f, .30f); a.HandR = new Vector3(-.10f, 1.22f, .32f); a.ChestPitch = 10;
                    b = a; b.HandL = new Vector3(-.82f, 1.36f, .06f); b.HandR = new Vector3(.82f, 1.36f, .06f); b.ChestPitch = 4; b.ElbowL = new Vector3(0, -1, -.3f); b.ElbowR = new Vector3(0, -1, -.3f);
                    b = Aim(Aim(b, true, new Vector3(-1, 0, 0), new Vector3(0, -1, 0)), false, new Vector3(1, 0, 0), new Vector3(0, -1, 0));
                    c = b;
                    break;
            }
            return Keyed(new[] { UmpireSet(1), a, b, c }, new[] { 0, .25f, .45f, 1.2f }, t);
        }

        /// The layout dive (+z = the way he dives; the game moves the root so the glove meets the ball DiveGloveReach ahead of it):
        /// k 0 .. .3 the plant and push, .65 flying flat with the glove out front, 1 laid out on the grass with the hips a body's
        /// length ahead of the root; then rise 0..1, the captured get-up: the push, the hips back over the knees, a foot under,
        /// standing on the root (where the feet were), so nothing slides when the move hands back.
        static readonly float[] DiveTimes = { 0, .3f, .65f, 1 };
        Pose DivePose(float k, float rise)
        {
            // laid out as the get-up starts, the glove arm out along the grass to the ball
            var flat = Captured(GetUpCap, 0);
            flat.HandL = new Vector3(-.10f, .12f, BaseballPlay.DiveGloveReach / scale); flat.ShoulderL = 0; flat.ElbowL = new Vector3(-1, .3f, 0);
            flat = Aim(flat, true, new Vector3(0, 0, 1), new Vector3(.3f, .4f, 1));
            if (rise > 0)
            {
                // the glove arm comes back in to push up
                var up = Captured(GetUpCap, rise);
                float w = 1 - Mathf.SmoothStep(0, 1, rise / .3f);
                up.HandL = Vector3.Lerp(up.HandL, flat.HandL, w); up.ShoulderL *= 1 - w; up.ElbowL = Vector3.Lerp(up.ElbowL, flat.ElbowL, w);
                up.FingersL = Vector3.Lerp(up.FingersL, flat.FingersL, w); up.PalmL = Vector3.Lerp(up.PalmL, flat.PalmL, w);
                return up;
            }
            var start = ReadyCrouch(.4f); start.Legs = start.Body = start.ArmL = start.ArmR = 1;
            var plant = P(new Vector3(0, -.24f, .20f), 0, 0, 20, new Vector3(-.12f, 0, .30f), new Vector3(.14f, .14f, -.30f), new Vector3(-.16f, .95f, .85f), new Vector3(.30f, .95f, -.05f));
            plant.Lean = 25; plant = Feet(Knees(plant, new Vector3(-.2f, 0, 1), new Vector3(.2f, -.3f, 1)), 0, 50, -5, 10);
            plant = Aim(plant, true, new Vector3(0, -.3f, 1), new Vector3(0, .2f, 1));
            var fly = P(new Vector3(.04f, -.48f, .66f), 0, 0, -6, new Vector3(-.12f, .40f, -.36f), new Vector3(.18f, .50f, -.30f), new Vector3(-.12f, .58f, 1.65f), new Vector3(.26f, .52f, 1.30f));
            fly.Lean = 74; fly = Feet(Elbows(Knees(fly, new Vector3(0, -1, -.2f), new Vector3(0, -1, -.2f)), new Vector3(-1, .3f, 0), new Vector3(1, .3f, 0)), 70, 70, 0, 0);
            fly = Aim(fly, true, new Vector3(0, 0, 1), new Vector3(.3f, .3f, 1));
            return Keyed(new[] { start, plant, fly, flat }, DiveTimes, Mathf.Clamp01(k));
        }

        /// The batter's contact pose follows the pitch's height (Wii: the bat always meets the ball's level).
        Pose BatterPose(out BatKey bat)
        {
            float s = !float.IsNaN(ForcedSwing) ? ForcedSwing : Swing < 0 ? 0 : Mathf.Clamp01(Swing);
            // back to the stance after a swing (or a take): the body and the bat blend there, never rewinding through the swing
            if (s < swingShown - .04f && float.IsNaN(ForcedSwing) && shownValid)
            {
                blendFrom = shown; blendT = 0; blendDur = .45f;
                batFrom = batShown; batBlendT = 0;
            }
            swingShown = s;
            FitSwing();
            var body = Captured(SwingCap, s);
            body.Hips += swingShift; body.FootL += swingShift; body.FootR += swingShift;
            body.ArmL = body.ArmR = 0; body.AimL = body.AimR = 0;   // GripBat poses the arms and turns the hands
            bat = KeyedBat(s);
            bat.GripOff = swingZone * Zone(s);
            if (Swing >= 0 || !float.IsNaN(ForcedSwing))
            {
                // around contact the hands meet the pitch's height; a low pitch also tips the barrel down and the body down with it
                float near = 1 - Mathf.Clamp01(Mathf.Abs(s - .5f) / .2f);
                float dy = Mathf.Clamp(MeetHeight - .88f, -.4f, .3f) * near;
                bat.GripOff += new Vector3(0, dy * .75f, 0);
                bat.Dir = (bat.Dir + new Vector3(0, dy * .8f, 0)).normalized;
                body.Hips.y += Mathf.Min(0, dy) * .3f;
                body.ChestRoll += Mathf.Min(0, dy) * 25;
            }
            else
            {
                // the stance's small waggle of the bat and a rock of the weight; a player's phone moves the bat itself (BatWiggle)
                float w = Mathf.Sin(Time.time * 2.4f), r = Mathf.Sin(Time.time * 1.2f);
                // (12-11, Wii Sports) the phone's bat floats free: bigger moves, the hands carried with it
                float own = BatWiggle.sqrMagnitude > .0004f ? .15f : 1;
                bat.Dir = (bat.Dir + new Vector3(.06f * w * own + 1.0f * BatWiggle.x, -1.0f * BatWiggle.y, -.04f * w * own - .45f * BatWiggle.x)).normalized;
                bat.GripOff += new Vector3(.012f * r, .008f * w * own - .1f * BatWiggle.y, .08f * BatWiggle.x);
                body.Hips.x += .012f * r;
            }
            if (Bunt > 0)
            {
                // squared to bunt: the body turned open to the pitcher (the swing's contact pose, the stride in), knees bent, the
                // bat out in front at the chest, level across the plate with the barrel a touch up (the contact key's line raised);
                // BatWiggle.x angles it toward first (+) or third (-), BatWiggle.y tips the barrel
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Bunt));
                var open = Captured(SwingCap, .5f);
                open.Hips += swingShift; open.FootL += swingShift; open.FootR += swingShift;
                open.ArmL = open.ArmR = 0; open.AimL = open.AimR = 0;
                open.Hips.y -= .06f;
                body = Pose.Lerp(body, open, k);
                var bunt = KeyedBat(.5f);
                bunt.Grip += new Vector3(.02f, .16f, .04f);
                bunt.Dir = (new Vector3(bunt.Dir.x, 0, bunt.Dir.z).normalized + new Vector3(0, .18f - .25f * BatWiggle.y, 0) + new Vector3(0, 0, .3f * BatWiggle.x)).normalized;
                bunt.GripOff = swingZone * Zone(.5f) + new Vector3(0, Mathf.Clamp(MeetHeight - .88f, -.3f, .25f) * .6f * (Swing >= 0 ? 1 : 0), 0);
                bat = BatKey.Lerp(bat, bunt, k);
            }
            return body;
        }
        // the barrel's heading and pitch at each key, unwrapped so the sweep round the body is one continuous turn
        static float[] batYaw, batPitch;
        static BatKey KeyedBat(float t)
        {
            if (batYaw == null)
            {
                batYaw = new float[SwingBat.Length]; batPitch = new float[SwingBat.Length];
                for (int i = 0; i < SwingBat.Length; i++)
                {
                    var d = SwingBat[i].Dir;
                    float y = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    if (i > 0) y = batYaw[i - 1] + Mathf.DeltaAngle(batYaw[i - 1], y);
                    batYaw[i] = y; batPitch[i] = Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) * Mathf.Rad2Deg;
                }
            }
            Spline(SwingTimes, t, out int i0, out int i1, out int i2, out int i3, out float w0, out float w1, out float w2, out float w3);
            var k0 = SwingBat[i0]; var k1 = SwingBat[i1]; var k2 = SwingBat[i2]; var k3 = SwingBat[i3];
            var grip = k0.Grip * w0 + k1.Grip * w1 + k2.Grip * w2 + k3.Grip * w3;
            float yaw = (batYaw[i0] * w0 + batYaw[i1] * w1 + batYaw[i2] * w2 + batYaw[i3] * w3) * Mathf.Deg2Rad;
            float pitch = (batPitch[i0] * w0 + batPitch[i1] * w1 + batPitch[i2] * w2 + batPitch[i3] * w3) * Mathf.Deg2Rad;
            return new BatKey(grip, new Vector3(Mathf.Cos(pitch) * Mathf.Sin(yaw), Mathf.Sin(pitch), Mathf.Cos(pitch) * Mathf.Cos(yaw)),
                k0.ElbowL * w0 + k1.ElbowL * w1 + k2.ElbowL * w2 + k3.ElbowL * w3, k0.ElbowR * w0 + k1.ElbowR * w1 + k2.ElbowR * w2 + k3.ElbowR * w3);
        }
        /// Proof tools: hold the batter at this point of the swing (NaN: the game drives it).
        public float ForcedSwing = float.NaN;

        /// Where the top hand's grip point sits on the handle (metres from the knob) and the gap to the bottom hand's.
        const float TopGripFromKnob = .135f, HandGap = .085f;

        /// Both hands on the handle, for real: each hand's grip point (the middle of the palm at the base of the fingers) goes to its
        /// place on the handle, the hand turned so the bat runs across it with the index finger toward the barrel and the wrist
        /// carrying on from the forearm; the arm reaches it by IK (twice, as the forearm's line settles), the elbows toward the key's
        /// poles. The bat is then placed in the top hand where it really ended up, so it never floats off the hands.
        void GripBat(BatKey key)
        {
            if (!rHand || !lHand || !Bat) return;
            // the chest's frame from where the shoulders really are this frame
            Vector3 cx = transform.right, cz = transform.forward, co = W(new Vector3(0, 1.4f, 0));
            if (rUpper && lUpper)
            {
                co = (rUpper.position + lUpper.position) * .5f;
                var r = Vector3.ProjectOnPlane(rUpper.position - lUpper.position, transform.up);
                if (r.sqrMagnitude > 1e-6f) { cx = r.normalized; cz = Vector3.Cross(cx, transform.up); }
            }
            Vector3 C(Vector3 v) => cx * v.x + transform.up * v.y + cz * v.z;
            var dir = C(key.Dir).normalized;
            var top = co + C(key.Grip) * scale + transform.TransformDirection(key.GripOff) * scale;
            dir = AcrossArms(dir, top);
            top = Reachable(top, dir);
            var bottom = top - dir * (HandGap * scale);
            Vector3 poleR = C(key.ElbowR), poleL = C(key.ElbowL);
            Grip(false, top, dir, poleR);
            Grip(true, bottom, dir, poleL);
            // a hand still short of the handle (its grip turned the wrist past the arm's reach) brings the bat to it: the whole bat
            // shifts by the miss and both hands take it again
            for (int k = 0; k < 3; k++)
            {
                var miss = (GripPoint(false) - top) + (GripPoint(true) - bottom);
                if (miss.sqrMagnitude < 4e-6f * scale * scale) break;
                top += miss; bottom += miss;
                Grip(false, top, dir, poleR);
                Grip(true, bottom, dir, poleL);
            }
            Bat.SetActive(true);
            var held = GripPoint(false);
            var upHint = Vector3.Cross(dir, transform.TransformDirection(Vector3.right)); if (upHint.sqrMagnitude < 1e-4f) upHint = transform.up;
            Bat.transform.SetPositionAndRotation(held - dir * (TopGripFromKnob * scale), Quaternion.LookRotation(dir, upHint));
        }

        /// The handle placed where both arms really reach it: each hand's grip point between a bent-arm minimum and 97% of the arm
        /// stretched straight (shoulder -> elbow -> wrist, plus the wrist to the grip point), so no arm is pulled long, folded flat or
        /// left short of the bat. The two reach spheres are met by moving the handle (alternate projections).
        /// The bat crosses the hands (12-08): a handle running along an arm's own line (the keyed finish with the captured hands out in
        /// front) leaves the hand no way to close round it, so the wrist rolls over and the fingers splay. The bat is turned off both
        /// arms' lines (shoulder to hand) to at least 50 degrees, away from them, as a wrist cocks.
        Vector3 AcrossArms(Vector3 dir, Vector3 top)
        {
            if (!rUpper || !lUpper) return dir;
            for (int k = 0; k < 2; k++)
            {
                foreach (var sh in new[] { rUpper.position, lUpper.position })
                {
                    var arm = (top - sh).normalized;
                    float a = Vector3.Angle(arm, dir);
                    if (a >= 50) continue;
                    var axis = Vector3.Cross(arm, dir);
                    if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(arm, transform.up);
                    dir = Quaternion.AngleAxis(50 - a, axis.normalized) * dir;
                }
            }
            return dir.normalized;
        }

        Vector3 Reachable(Vector3 top, Vector3 dir)
        {
            if (!rUpper || !lUpper || !rLower || !lLower) return top;
            var gap = dir * (HandGap * scale);
            float Max(bool left)
            {
                Transform u = left ? lUpper : rUpper, l = left ? lLower : rLower, h = left ? lHand : rHand;
                // (the grip sits off the wrist across the arm's line, so it adds less than its length to the reach)
                return ((l.position - u.position).magnitude + (h.position - l.position).magnitude) * .95f + (GripPoint(left) - h.position).magnitude * .55f;
            }
            float maxR = Max(false), maxL = Max(true), minR = maxR * .42f, minL = maxL * .42f;
            static Vector3 Clamp(Vector3 p, Vector3 c, float lo, float hi)
            {
                var d = p - c; float m = d.magnitude; return m < 1e-5f ? p : c + d / m * Mathf.Clamp(m, lo, hi);
            }
            for (int i = 0; i < 32; i++)
            {
                top = Clamp(top, rUpper.position, minR, maxR);
                var b = top - gap; top += Clamp(b, lUpper.position, minL, maxL) - b;
            }
            return Clamp(top, rUpper.position, minR, maxR);
        }

        void Grip(bool left, Vector3 grip, Vector3 along, Vector3 pole)
        {
            Transform upper = left ? lUpper : rUpper, lower = left ? lLower : rLower, hand = left ? lHand : rHand;
            BendClavicle(left, grip);
            for (int pass = 0; pass < 2; pass++)
            {
                // the hand carries on from the forearm (no bent wrist), turned square to the handle
                var fore = pass == 0 ? grip - upper.position : hand.position - lower.position;
                var e1 = fore - Vector3.Dot(fore, along) * along;
                if (e1.sqrMagnitude < 1e-6f) e1 = Vector3.Cross(along, transform.up);
                e1.Normalize();
                var want = HandRotation(left, e1, along);
                var offset = want * Quaternion.Inverse(hand.rotation) * (GripPoint(left) - hand.position);
                TwoBone(upper, lower, hand, grip - offset, pole);
                if (pass == 1) ShareTwist(lower, hand, want);
                hand.rotation = want;
            }
        }

        // THE COLLARBONES (12-08): a hand reaching across the chest or far out carries its shoulder with it (the collarbone swings
        // forward / up), as a real arm does; without it the whole reach bent at the shoulder joint and the skin there bulged.
        Transform lClav, rClav; Quaternion lClavWas, rClavWas, lClavSet, rClavSet; bool lClavBent, rClavBent;
        void BendClavicle(bool left, Vector3 grip)
        {
            Transform clav = left ? lClav : rClav, upper = left ? lUpper : rUpper;
            if (!clav || !upper) return;
            var arm = upper.position - clav.position; var want = grip - clav.position;
            if (arm.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-8f) return;
            var full = Quaternion.FromToRotation(arm, want);
            full.ToAngleAxis(out float ang, out var axis);
            if (ang > 180) ang -= 360;
            float turn = Mathf.Clamp(ang * .3f, -22, 22);
            if (left) { lClavWas = clav.localRotation; lClavBent = true; } else { rClavWas = clav.localRotation; rClavBent = true; }
            clav.rotation = Quaternion.AngleAxis(turn, axis) * clav.rotation;
            if (left) lClavSet = clav.localRotation; else rClavSet = clav.localRotation;
        }
        /// Puts a collarbone back as the clips left it, unless a clip has since posed it again.
        void UnbendClavicles()
        {
            if (lClavBent && lClav) { if (lClav.localRotation == lClavSet) lClav.localRotation = lClavWas; lClavBent = false; }
            if (rClavBent && rClav) { if (rClav.localRotation == rClavSet) rClav.localRotation = rClavWas; rClavBent = false; }
        }

        /// Half of the hand's turn about the forearm goes into the forearm itself (it pronates), so the wrist never wrings the skin.
        static void ShareTwist(Transform lower, Transform hand, Quaternion want, float share = .5f)
        {
            if (!lower || !hand) return;
            var axis = hand.position - lower.position; if (axis.sqrMagnitude < 1e-8f) return;
            var twist = Twist(want * Quaternion.Inverse(hand.rotation), axis.normalized);
            var keep = hand.rotation;
            lower.rotation = Quaternion.Slerp(Quaternion.identity, twist, share) * lower.rotation;
            hand.rotation = keep;
        }
        /// The part of q that turns about `axis` (swing-twist).
        static Quaternion Twist(Quaternion q, Vector3 axis)
        {
            var r = new Vector3(q.x, q.y, q.z); var p = Vector3.Dot(r, axis) * axis;
            var t = new Quaternion(p.x, p.y, p.z, q.w);
            float m = Mathf.Sqrt(t.x * t.x + t.y * t.y + t.z * t.z + t.w * t.w);
            if (m < 1e-6f) return Quaternion.identity;
            return new Quaternion(t.x / m, t.y / m, t.z / m, t.w / m);
        }

        /// The hand's world rotation that puts its knuckle line (wrist -> middle knuckle) along `e1` and its knuckles across (little ->
        /// index) along `across`.
        Quaternion HandRotation(bool left, Vector3 e1, Vector3 across)
        {
            Transform hand = left ? lHand : rHand, mid = left ? lMid : rMid, idx = left ? lIdx : rIdx, lit = left ? lLit : rLit;
            var c1 = (mid.position - hand.position).normalized; var ca = idx.position - lit.position;
            return Quaternion.LookRotation(e1, across) * Quaternion.Inverse(Quaternion.LookRotation(c1, ca)) * hand.rotation;
        }

        /// Turns a hand so its fingers point along `fingers` and its palm faces `palm` (hero frame), `w` of the way.
        void AimHand(bool left, Vector3 fingers, Vector3 palm, float w)
        {
            if (w <= .001f || fingers.sqrMagnitude < 1e-6f || palm.sqrMagnitude < 1e-6f) return;
            Transform hand = left ? lHand : rHand, lower = left ? lLower : rLower, mid = left ? lMid : rMid;
            if (!hand || !mid) return;
            var f = transform.TransformDirection(fingers).normalized;
            var pw = transform.TransformDirection(palm); pw -= Vector3.Dot(pw, f) * f;
            if (pw.sqrMagnitude < 1e-6f) return; pw.Normalize();
            var c1 = (mid.position - hand.position).normalized; var pn = Palm(left); pn -= Vector3.Dot(pn, c1) * c1;
            if (pn.sqrMagnitude < 1e-6f) return; pn.Normalize();
            var want = Quaternion.LookRotation(f, pw) * Quaternion.Inverse(Quaternion.LookRotation(c1, pn)) * hand.rotation;
            want = Quaternion.Slerp(hand.rotation, want, Mathf.Clamp01(w));
            ShareTwist(lower, hand, want);
            hand.rotation = want;
        }

        /// The middle of the grip: on the palm side, at the base of the fingers.
        Vector3 GripPoint(bool left)
        {
            // HERO GRIPS (as bowling / golf on the six 12-01 heroes): the handle's axis on the hand the hero really has, the palm-side skin
            // at the root of the fingers (the racket's seat) plus the handle's radius
            var seat = Seat(left);
            if (seat != null) { var h = left ? lHand : rHand; return h.TransformPoint(seat.Pocket(HeroGripSeat.RacketA, 0)) + h.TransformDirection(seat.normal).normalized * (BaseballArt.BatRadius(TopGripFromKnob) + HeroGripSeat.RacketClear); }
            Transform hand = left ? lHand : rHand, mid = left ? lMid : rMid;
            var toKnuckle = mid.position - hand.position;
            return hand.position + toKnuckle * .82f + Palm(left) * (.024f * scale);
        }

        /// The six heroes' measured hands (HeroGripSeat, per body mesh), null on the classic heroes (their palm is found below).
        HeroGripSeat.Hand Seat(bool left) => Look && Look.IsHero1130 && HeroGripSeat.On ? HeroGripSeat.Of(Look.body, left) : null;

        // the palm side of each hand, found once from the hand itself (in the hand bone's own axes)
        Vector3 palmLocalL, palmLocalR; bool palmFoundL, palmFoundR;
        /// The palm's normal (world). The relaxed idle curls the fingers a little toward the palm; failing that, the thumb sits on the
        /// palm side of the knuckle plane.
        Vector3 Palm(bool left)
        {
            var hand = left ? lHand : rHand;
            var seat = Seat(left); if (seat != null) return hand.TransformDirection(seat.normal).normalized;
            if (!(left ? palmFoundL : palmFoundR))
            {
                Transform mid = left ? lMid : rMid, idx = left ? lIdx : rIdx, lit = left ? lLit : rLit;
                var e1 = (mid.position - hand.position).normalized;
                var n = Vector3.Cross(e1, idx.position - lit.position).normalized;
                var midTip = Look.Bone(left ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal);
                var thumb = Look.Bone(left ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate);
                float curl = midTip ? Vector3.Dot(midTip.position - mid.position, n) : 0;
                float thumbSide = thumb ? Vector3.Dot(thumb.position - hand.position, n) : 0;
                float vote = Mathf.Abs(curl) > .004f ? curl : thumbSide;
                var palm = vote >= 0 ? n : -n;
                var local = hand.InverseTransformDirection(palm);
                if (left) { palmLocalL = local; palmFoundL = true; } else { palmLocalR = local; palmFoundR = true; }
            }
            return hand.TransformDirection(left ? palmLocalL : palmLocalR).normalized;
        }

        /// Where the bat's sweet spot is now (world): the ball meets it here.
        public Vector3 SweetSpot => Bat ? Bat.transform.position + Bat.transform.forward * (BaseballArt.BatLength * .78f) : transform.position + Vector3.up;

        // ------------------------------------------------------------------ applying a pose
        // Smooth hand-offs: whenever the move changes (a mode, a throw starting or ending, the glove going out, the bat let go,
        // the batter settling back into the stance) the body blends from the pose it last showed to the new one instead of snapping.
        Pose shown; bool shownValid; int lastSig = -1;
        Pose blendFrom; float blendT = 1, blendDur = .2f;
        BatKey batShown, batFrom; float batBlendT = 1; float swingShown;
        Vector3 gloveSm, gloveVel, lookSm, lookVel; bool gloveSmValid, lookSmValid;
        float stillW = 1;
        // the feet as they stand flat in the idle (relative to the root), how far the ball of each foot is ahead of the ankle
        Quaternion footFlatL = Quaternion.identity, footFlatR = Quaternion.identity; float ballL = .12f, ballR = .12f; bool feetFromIdle;

        int Signature(bool batPose) => (int)Mode * 1000 + (Throwing >= 0 ? 100 : 0) + (GloveAt.HasValue ? 10 : 0) + (batPose ? 1 : 0)
            + (Dive > 0 || DiveRise > 0 ? 20000 : 0) + (LeapT > 0 ? 40000 : 0) + (Signal.Length > 0 ? 80000 : 0);

        void LateUpdate() { if (!Anim) PoseNow(); }

        /// The whole baseball pose for this frame, over what the clips left (inside the animator's pass when there is one).
        void PoseNow()
        {
            if (!Look || !hips) return;
            float dt = Time.deltaTime;
            UnbendClavicles();
            // the feet's flat turn, from the first frame standing still on the idle (the bind pose's until then)
            if (!feetFromIdle && speed < .05f && Anim && !Anim.ActionActive) { MeasureFeet(); feetFromIdle = true; }
            Pose pose; bool has = true; BatKey bat = default; bool batPose = false;
            // the glove's target, smoothed (a ball or a mitt target that jumps would snap the arm)
            if (GloveAt.HasValue)
            {
                if (!gloveSmValid) { gloveSm = GloveAt.Value; gloveVel = Vector3.zero; gloveSmValid = true; }
                gloveSm = Vector3.SmoothDamp(gloveSm, GloveAt.Value, ref gloveVel, .045f, 80, Mathf.Max(dt, 1e-4f));
            }
            else gloveSmValid = false;
            switch (Mode)
            {
                case Move.Batter: pose = BatterPose(out bat); batPose = Bat; LookLimit = 100; LookShare = .95f; break;
                case Move.Pitcher:
                    {
                        if (Throwing >= 0) pose = ThrowPose(Throwing);
                        else if (Delivery < 0) pose = GloveAt.HasValue ? CatchPose(LocalGlove(new Vector3(-.2f, 1.2f, .4f), 1)) : Captured(DeliveryCap, 0);
                        else pose = Captured(DeliveryCap, Delivery);
                        break;
                    }
                case Move.Catcher:
                    {
                        var g = LocalGlove(new Vector3(-.05f, .78f, .45f), 1.1f);
                        pose = Throwing >= 0 ? TossPose(g, Throwing) : Squat(g);
                        break;
                    }
                case Move.Fielder:
                    {
                        // running hands the body to the run cycle; settling eases back into the crouch
                        stillW = Mathf.MoveTowards(stillW, speed > 1.2f ? 0 : 1, dt * 4);
                        pose = ReadyCrouch(Ready);
                        if (GloveAt.HasValue)
                        {
                            var g = LocalGlove(pose.HandL, 1);
                            pose = CatchPose(g);
                            // on the run the legs stay on the clip; the arms reach regardless
                            pose.Legs *= stillW; pose.Body = Mathf.Max(.45f, stillW);
                        }
                        else if (Throwing < 0) { pose.Legs *= stillW; pose.Body *= stillW; pose.ArmR *= stillW; pose.ArmL *= stillW; pose.AimL *= stillW; pose.AimR *= stillW; }
                        if (Throwing >= 0) pose = ThrowPose(Throwing);
                        // (laid out or up the wall, the glove goes straight to the ball: the standing shoulder's reach does not apply)
                        if (Dive > 0 || DiveRise > 0) { pose = DivePose(Dive, DiveRise); if (GloveAt.HasValue && DiveRise <= 0) pose.HandL = Local(gloveSmValid ? gloveSm : GloveAt.Value); }
                        else if (LeapT > 0)
                        {
                            pose = Captured(LeapCap, LeapT);
                            if (GloveAt.HasValue && LeapT > .25f && LeapT < .75f) { pose.HandL = LocalGlove(pose.HandL, 1.3f); pose.ShoulderL = 0; }
                        }
                        break;
                    }
                case Move.Umpire: pose = Signal.Length > 0 ? UmpireCall(Signal, SignalT) : UmpireSet(Ready); LookLimit = 60; LookShare = .6f; break;
                default: has = false; pose = default; break;
            }
            if (Mode != Move.Batter && Mode != Move.Umpire) { LookLimit = 70; LookShare = .7f; }

            // a change of move: blend from what was shown (a throw hands back slowly: the body walks back over its feet)
            int sig = Signature(batPose);
            if (sig != lastSig)
            {
                bool endThrow = (lastSig % 1000) / 100 == 1 && Throwing < 0;
                if (lastSig != -1 && shownValid) { blendFrom = shown; blendT = 0; blendDur = Mode == Move.Free ? .3f : endThrow ? .35f : Throwing >= 0 ? .12f : .2f; }
                lastSig = sig;
            }
            if (!has && shownValid) pose = blendFrom.Released();
            if (blendT < 1)
            {
                blendT = Mathf.Min(1, blendT + dt / blendDur);
                pose = Pose.Lerp(blendFrom, pose, Mathf.SmoothStep(0, 1, blendT));
                has = true;
            }
            if (has) Apply(pose);
            shown = pose; shownValid = has;
            if (batPose)
            {
                if (batBlendT < 1)
                {
                    batBlendT = Mathf.Min(1, batBlendT + dt / .45f);
                    float k = Mathf.SmoothStep(0, 1, batBlendT);
                    bat = BatKey.Lerp(batFrom, bat, k);
                }
                batShown = bat;
                GripBat(bat);
                // the arms as the grip left them, so letting go of the bat blends from there
                shown.HandL = Local(lHand.position); shown.HandR = Local(rHand.position);
                shown.ElbowL = bat.ElbowL; shown.ElbowR = bat.ElbowR; shown.ArmL = shown.ArmR = 1; shown.AimL = shown.AimR = 0;
            }
            Fist(false, batPose ? 1f : HoldsBall ? .75f : 0);
            Fist(true, batPose ? 1f : 0);
            PlaceGlove();
            if (HoldsBall && BallInHand && rHand)
            {
                Frame(rHand, rMid, rIdx, rLit, out var e1, out var palm);
                BallInHand.position = rHand.position + e1 * (.075f * scale) + palm * .035f;
            }
            if (LookAt.HasValue && head)
            {
                if (!lookSmValid) { lookSm = LookAt.Value; lookVel = Vector3.zero; lookSmValid = true; }
                lookSm = Vector3.SmoothDamp(lookSm, LookAt.Value, ref lookVel, .07f, 400, Mathf.Max(dt, 1e-4f));
                LookToward(lookSm);
            }
            else lookSmValid = false;
        }

        /// The feet as the idle stands them (flat on the ground): their turn relative to the root and the ball of the foot's reach.
        void MeasureFeet()
        {
            if (!lFoot || !rFoot) return;
            var inv = Quaternion.Inverse(transform.rotation);
            footFlatL = inv * lFoot.rotation; footFlatR = inv * rFoot.rotation;
            if (lToes) ballL = Mathf.Clamp(Vector3.Dot(lToes.position - lFoot.position, transform.forward) / scale, .06f, .18f);
            if (rToes) ballR = Mathf.Clamp(Vector3.Dot(rToes.position - rFoot.position, transform.forward) / scale, .06f, .18f);
        }

        Vector3 Local(Vector3 world) => transform.InverseTransformPoint(world) / scale;

        Vector3 W(Vector3 local) => transform.TransformPoint(local * scale);
        Vector3 LocalGlove(Vector3 fallback, float reach)
        {
            if (!GloveAt.HasValue) return fallback;
            var l = transform.InverseTransformPoint(gloveSmValid ? gloveSm : GloveAt.Value) / scale;
            // no further than the arm reaches from the left shoulder
            var shoulder = new Vector3(-.18f, 1.38f, 0);
            var d = l - shoulder;
            if (d.magnitude > reach * .62f) l = shoulder + d.normalized * reach * .62f;
            return l;
        }

        void Apply(in Pose p)
        {
            var up = transform.up;
            Vector3 flWas = lFoot ? lFoot.position : Vector3.zero, frWas = rFoot ? rFoot.position : Vector3.zero;
            Quaternion flRot = lFoot ? lFoot.rotation : Quaternion.identity, frRot = rFoot ? rFoot.rotation : Quaternion.identity;
            if (p.Body > 0)
            {
                hips.position += transform.TransformDirection(p.Hips * scale) * p.Body;
                if (p.HipsRoll != 0) hips.rotation = Quaternion.AngleAxis(p.HipsRoll * p.Body, transform.forward) * hips.rotation;
                if (p.Lean != 0) hips.rotation = Quaternion.AngleAxis(p.Lean * p.Body, transform.right) * hips.rotation;
                hips.rotation = Quaternion.AngleAxis(p.HipsYaw * p.Body, up) * hips.rotation;
                // the twist above the hips spreads over the spine; the lean forward is about the chest's own side axis
                float twist = (p.ChestYaw - p.HipsYaw) * p.Body;
                var side = Quaternion.AngleAxis(p.ChestYaw * p.Body, up) * transform.right;
                Transform[] chain = { spine, chest, upperChest };
                int n = 0; foreach (var b in chain) if (b) n++;
                foreach (var b in chain)
                {
                    if (!b) continue;
                    b.rotation = Quaternion.AngleAxis(twist / n, up) * b.rotation;
                    b.rotation = Quaternion.AngleAxis(p.ChestPitch * p.Body / n, side) * b.rotation;
                    if (p.ChestRoll != 0) b.rotation = Quaternion.AngleAxis(p.ChestRoll * p.Body / n, Quaternion.AngleAxis(p.ChestYaw, up) * transform.forward) * b.rotation;
                }
            }
            if (p.Legs > 0)
            {
                PlaceFoot(true, p.FootL, p.HeelL, p.ToeL, p.KneeL, p.Legs, flWas, flRot, p.HipsYaw * p.Body);
                PlaceFoot(false, p.FootR, p.HeelR, p.ToeR, p.KneeR, p.Legs, frWas, frRot, p.HipsYaw * p.Body);
            }
            if (p.ArmL > 0 && lHand) TwoBone(lUpper, lLower, lHand, Vector3.Lerp(lHand.position, HandTarget(lUpper, p.HandL, p.ReachL, p.ShoulderL), p.ArmL), transform.TransformDirection(p.ElbowL));
            if (p.ArmR > 0 && rHand) TwoBone(rUpper, rLower, rHand, Vector3.Lerp(rHand.position, HandTarget(rUpper, p.HandR, p.ReachR, p.ShoulderR), p.ArmR), transform.TransformDirection(p.ElbowR));
            AimHand(true, p.FingersL, p.PalmL, p.AimL * Mathf.Max(p.ArmL, .5f));
            AimHand(false, p.FingersR, p.PalmR, p.AimR * Mathf.Max(p.ArmR, .5f));
        }

        /// Where a hand goes: its spot in the hero's frame, or (`fromShoulder` of the way) its reach out of its own shoulder.
        Vector3 HandTarget(Transform upper, Vector3 at, Vector3 reach, float fromShoulder)
        {
            var w = W(at);
            if (fromShoulder <= 0 || !upper) return w;
            return Vector3.Lerp(w, upper.position + transform.TransformDirection(reach) * armLen, fromShoulder);
        }

        /// A foot to its spot: `at` is the ankle's ground point (y = how high the ball of the foot is off the ground), turned `toe`
        /// degrees and with the heel `heel` degrees up. It turns about the ball of the foot (the batter's back foot squashes the bug,
        /// a foot in the air hangs from its toes down). The knee bends toward `knee`; the foot is laid flat (then turned) instead of
        /// riding the shin.
        void PlaceFoot(bool left, Vector3 at, float heel, float toe, Vector3 knee, float w, Vector3 wasPos, Quaternion wasRot, float hipsYaw)
        {
            Transform thigh = left ? lThigh : rThigh, shin = left ? lShin : rShin, foot = left ? lFoot : rFoot;
            if (!thigh || !shin || !foot) return;
            var up = transform.up; var fwd0 = transform.forward;
            var fwd = Quaternion.AngleAxis(toe, up) * fwd0;
            var side = Vector3.Cross(up, fwd).normalized;
            // (toes up only with the foot off the ground: a planted foot never digs its heel in)
            if (heel < 0) heel *= Mathf.SmoothStep(0, 1, at.y / .06f);
            var heelTurn = Quaternion.AngleAxis(heel, side);
            var ground = W(new Vector3(at.x, 0, at.z)) + up * (at.y * scale);
            var ankleUp = up * ankle;
            float b = (left ? ballL : ballR) * scale;
            var ball = ground + fwd0 * b;               // where the foot pivots
            var target = ball + heelTurn * (ankleUp - fwd * b);
            var reach = Vector3.Lerp(wasPos, target, w);
            TwoBone(thigh, shin, foot, reach, KneePole(thigh.position, reach, transform.TransformDirection(knee), toe, hipsYaw));
            var flat = heelTurn * Quaternion.AngleAxis(toe, up) * transform.rotation * (left ? footFlatL : footFlatR);
            foot.rotation = Quaternion.Slerp(foot.rotation, flat, w);
        }

        /// Where a knee may point (12-08): the pose's knee where it says something, kept between the toes and the pelvis. A thigh only
        /// turns so far in its hip, so a knee aimed off that heading (a straight leg, where the knee's side off the hip-ankle line is
        /// noise) gave the back leg a half turn's twist at the finish, the trousers wrung round it.
        Vector3 KneePole(Vector3 hip, Vector3 ankle, Vector3 knee, float toe, float hipsYaw)
        {
            var up = transform.up;
            var axis = (ankle - hip).normalized;
            var heading = Quaternion.AngleAxis(Mathf.LerpAngle(toe, hipsYaw, .5f), up) * transform.forward;
            var h = heading - Vector3.Dot(heading, axis) * axis;
            if (h.sqrMagnitude < 1e-6f) return knee;
            h.Normalize();
            var k = knee - Vector3.Dot(knee, axis) * axis;
            float m = k.magnitude;
            if (m < 1e-4f) return h;
            k /= m;
            // the pose's own knee: trusted as the leg bends (its side off the line grows) and as it agrees with the heading
            float wk = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, .3f, m)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.0f, .7f, Vector3.Dot(k, h)));
            var pole = Vector3.Slerp(h, k, wk);
            return pole;
        }

        /// Two-bone IK (D. Holden's analytic solve): the chain a-b-c reaches `target` with the middle joint bent toward `pole`.
        public static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
        {
            if (!a || !b || !c) return;
            Vector3 pa = a.position, pb = b.position, pc = c.position;
            float lab = (pb - pa).magnitude, lcb = (pc - pb).magnitude;
            if (lab < 1e-4f || lcb < 1e-4f) return;
            float lat = Mathf.Clamp((target - pa).magnitude, .01f, lab + lcb - .001f);
            float acab0 = Angle(pc - pa, pb - pa), babc0 = Angle(pa - pb, pc - pb);
            float acab1 = Mathf.Acos(Mathf.Clamp((lcb * lcb - lab * lab - lat * lat) / (-2 * lab * lat), -1, 1));
            float babc1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lcb * lcb) / (-2 * lab * lcb), -1, 1));
            var axis0 = Vector3.Cross(pc - pa, pb - pa);
            if (axis0.sqrMagnitude < 1e-8f) axis0 = Vector3.Cross(pc - pa, pole);
            if (axis0.sqrMagnitude < 1e-8f) return;
            axis0.Normalize();
            var r0 = Quaternion.AngleAxis((acab1 - acab0) * Mathf.Rad2Deg, axis0);
            var r1 = Quaternion.AngleAxis((babc1 - babc0) * Mathf.Rad2Deg, axis0);
            var aOld = a.rotation; var bOld = b.rotation;
            a.rotation = r0 * aOld;
            b.rotation = r0 * r1 * bOld;
            // point the chain at the target
            var r2 = Quaternion.FromToRotation(c.position - pa, target - pa);
            a.rotation = r2 * a.rotation;
            // turn it about the shoulder/hip -> target line so the elbow/knee points at the pole
            var axis = (target - pa).normalized;
            var mid = b.position - pa; mid -= Vector3.Dot(mid, axis) * axis;
            var want = pole - Vector3.Dot(pole, axis) * axis;
            if (mid.sqrMagnitude > 1e-6f && want.sqrMagnitude > 1e-6f)
                a.rotation = Quaternion.FromToRotation(mid, want) * a.rotation;
        }
        static float Angle(Vector3 x, Vector3 y) => Mathf.Acos(Mathf.Clamp(Vector3.Dot(x.normalized, y.normalized), -1, 1));

        /// The hand's frame from its bones: e1 toward the knuckles, palm = the palm's normal (Palm).
        void Frame(Transform hand, Transform mid, Transform idx, Transform lit, out Vector3 e1, out Vector3 palm)
        {
            e1 = mid ? (mid.position - hand.position).normalized : hand.forward;
            palm = Palm(hand == lHand);
        }

        // the fingers as the clips left them (restored when a grip lets go, in case no clip keys them)
        Quaternion[][] fingerRestL, fingerRestR; bool curledL, curledR;
        /// Curls the fingers round a grip (k 0..1): each joint bends toward the palm about the axis across the knuckles.
        void Fist(bool left, float k)
        {
            var fingers = left ? fingersL : fingersR; var hand = left ? lHand : rHand; var mid = left ? lMid : rMid;
            if (fingers == null || !hand || !mid) return;
            ref var rest = ref (left ? ref fingerRestL : ref fingerRestR);
            ref bool curled = ref (left ? ref curledL : ref curledR);
            if (rest == null)
            {
                rest = new Quaternion[fingers.Length][];
                for (int i = 0; i < fingers.Length; i++) { rest[i] = new Quaternion[fingers[i].Length]; for (int j = 0; j < fingers[i].Length; j++) if (fingers[i][j]) rest[i][j] = fingers[i][j].localRotation; }
            }
            if (k <= 0) { if (curled) { Restore(fingers, rest); curled = false; } return; }
            Restore(fingers, rest);   // from the clip's own pose each frame (the curl must not add up when no clip keys the fingers)
            curled = true;
            var e1 = (mid.position - hand.position).normalized;
            var axis = Vector3.Cross(e1, Palm(left)).normalized;   // + about this turns a finger toward the palm
            float[] bend = { 52, 72, 48 };
            foreach (var f in fingers)
                for (int j = 0; j < f.Length; j++)
                    if (f[j]) f[j].rotation = Quaternion.AngleAxis(k * bend[Mathf.Min(j, 2)], axis) * f[j].rotation;
        }
        static void Restore(Transform[][] fingers, Quaternion[][] rest)
        {
            for (int i = 0; i < fingers.Length; i++) for (int j = 0; j < fingers[i].Length; j++) if (fingers[i][j]) fingers[i][j].localRotation = rest[i][j];
        }

        void PlaceGlove()
        {
            if (!Glove || !lHand) return;
            // a batter holds the bat with both hands: never a fielder's glove on the lead hand while he has a bat
            if (Bat) { if (Glove.activeSelf) Glove.SetActive(false); return; }
            Frame(lHand, lMid, lIdx, lLit, out var e1, out var palm);
            // the glove opens along the fingers with its pocket on the palm side
            Glove.transform.SetPositionAndRotation(lHand.position + e1 * (.05f * scale) + palm * .02f, Quaternion.LookRotation(e1, -palm));
        }

        void LookToward(Vector3 target)
        {
            var from = head.position;
            var facing = Quaternion.AngleAxis(Vector3.SignedAngle(transform.forward, Flat(head.forward).sqrMagnitude > .1f ? Flat(head.forward) : transform.forward, Vector3.up), Vector3.up) * transform.forward;
            var want = (target - from).normalized;
            var turn = Quaternion.FromToRotation(facing, want);
            turn.ToAngleAxis(out float ang, out var ax);
            if (ang > 180) ang -= 360;
            ang = Mathf.Clamp(ang, -LookLimit, LookLimit) * LookShare;
            if (neck) neck.rotation = Quaternion.AngleAxis(ang * .35f, ax) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(ang * .65f, ax) * head.rotation;
        }
    }
}
