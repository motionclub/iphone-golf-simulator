using System.Linq;
using UnityEngine;

namespace GolfArcade.Game
{
    /// Two-handed driver finish and shaft clearance around the measured head envelope.
    /// Both arms solve to one shared grip. Feet, torso turn and impact stay authored.
    public sealed class GolfSwingClearance
    {
        /// GOLF ELBOWS 12-02 (work/menu-poses-1202/golf-elbows): elbows kept out of the hero's real body (clearance proxy), per-side elbow
        /// preference from the reference finishes, the same search on the held post-shot finish, a flatter finish shaft. GOLF_ELBOWS_1202=0 = before.
        public static bool Fix1202 = System.Environment.GetEnvironmentVariable("GOLF_ELBOWS_1202") != "0";
        readonly HeroGolfer hero;
        readonly Transform head, grip;
        readonly Vector3 centre;
        readonly float radius;
        readonly Vector3 driveReleaseShaft;
        readonly (GameObject node, Vector3 end)[] clubs;
        public GolfSwingClearance(HeroGolfer hero)
        {
            this.hero = hero; head = hero.Bones["Head"]; grip = hero.Bones["Club"];
            // Authored Drive shaft at F076 (2.50 s), in model space. Anchoring the
            // direction here prevents the changing source pose from flipping the blend.
            // (Re-measured for the 2026-10-12 swing fix: work/swing-fix/scripts/release_shaft.py.)
            bool female = hero.Root.GetComponent<GolfArcade.Tennis.MatchHeroLook>().female;
            driveReleaseShaft = female ? new Vector3(-.2134009f, .8788473f, .4267172f)
                                      : new Vector3(-.2184253f, .8734274f, .4352183f);
            var body = hero.Part("Body"); var mesh = body.sharedMesh;
            int h = System.Array.FindIndex(body.bones, b => b == head);
            var vertices = mesh.vertices; var weights = mesh.boneWeights;
            var bounds = new Bounds(); bool first = true;
            for (int i = 0; i < vertices.Length; i++)
            {
                var w = weights[i];
                if (!(w.boneIndex0 == h && w.weight0 > .6f || w.boneIndex1 == h && w.weight1 > .6f)) continue;
                var p = mesh.bindposes[h].MultiplyPoint3x4(vertices[i]);
                if (first) { bounds = new Bounds(p, Vector3.zero); first = false; } else bounds.Encapsulate(p);
            }
            centre = bounds.center;
            radius = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z) + .075f;
            clubs = hero.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.StartsWith("CLUB_")).Select(r =>
            {
                int b = System.Array.FindIndex(r.bones, t => t == grip);
                Vector3 far = Vector3.zero;
                foreach (var v in r.sharedMesh.vertices)
                {
                    var p = r.sharedMesh.bindposes[b].MultiplyPoint3x4(v);
                    if (p.sqrMagnitude > far.sqrMagnitude) far = p;
                }
                return (r.gameObject, far);
            }).ToArray();
        }
        /// Continue the driver's release into a wrap behind the head. The authored
        /// impact is untouched; a smooth blend begins only after the arms extend through it.
        /// `weight` is how much of the pose on screen is this clip time's (a crossfade leaving the finish behind fades the wrap out with it).
        public void ApplyDriveFollowThrough(float clipTime, float weight = 1f) => ApplyFollowThrough("Drive", clipTime, 138 / 60f, weight);

        /// GOLF FINISHES 12-02 (Adnan: "fix the golf swings for everything below a driver and above a putter, they finish their swings with the
        /// club in front of their face, when they should finish it behind the back like the driver"): the wrap behind the head for every full
        /// swing. Per clip, from its own impact: when the wrap blends in and how the shaft lies at the finish (the shorter the club, the more
        /// upright and the less wrapped, as tour finishes are). Only after impact; the driver keeps its own measured timing.
        public struct Wrap { public float start, end, elbowEnd, down, back; }
        public static bool WrapFor(string clip, float impact, out Wrap w)
        {
            w = default;
            switch (clip)
            {
                case "Drive": w = new Wrap { start = 2.50f, end = 3.02f, elbowEnd = 2.63f, down = Fix1202 ? .34f : .65f, back = Fix1202 ? .22f : .12f }; return true;
                case "IronSwing": if (!Fix1202) return false; w = new Wrap { start = impact + .18f, end = impact + .85f, elbowEnd = impact + .36f, down = .46f, back = .20f }; return true;
                case "HalfSwing": if (!Fix1202) return false; w = new Wrap { start = impact + .16f, end = impact + .80f, elbowEnd = impact + .34f, down = .56f, back = .17f }; return true;
                default: return false;
            }
        }
        // the clip's own shaft at the moment the wrap starts (model space): the blend's anchor, so it starts exactly where the clip is (no pop)
        Vector3 releaseLocal; bool releaseKnown; string releaseClip;
        public void ApplyFollowThrough(string clipName, float clipTime, float impact, float weight = 1f)
        {
            if (!WrapFor(clipName, impact, out var wrap)) return;
            // (re-armed only by a new swing on the clip's own clock: when a crossfade leaves the finish, the new clip restarts its clock while the
            // fading finish still calls in on the ghost's; re-capturing there took the wrapped finish as the release and the club jumped)
            if (weight >= 1 && (clipName != releaseClip || clipTime < wrap.start - .02f)) { releaseKnown = false; releaseClip = clipName; shallow = 0; }
            float progress = Mathf.InverseLerp(wrap.start, wrap.end, clipTime);
            if (progress <= 0 || weight <= 0) return;
            // Continue with momentum, then decelerate into the held finish. (GOLF FINISHES 12-02: the shorter swings ease in as well; their window is
            // short, and the drive's curve, full speed at its first frame, jolted the club 0.18 s after impact)
            float travel = clipName == "Drive" ? progress * (2 - progress) : progress * progress * (3 - 2 * progress);
            var club = clubs.FirstOrDefault(c => c.node.activeSelf);
            if (!club.node) return;
            var left = hero.Bones["LeftHand"]; var rightHand = hero.Bones["RightHand"];
            var leftUpper = hero.Bones["LeftUpperArm"]; var rightUpper = hero.Bones["RightUpperArm"];
            var across = (rightUpper.position - leftUpper.position).normalized;
            var up = hero.Root.transform.up;
            var forward = Vector3.ProjectOnPlane(head.forward, up).normalized;
            across = Vector3.ProjectOnPlane(across, forward).normalized;
            float scale = Mathf.Abs(hero.Root.transform.lossyScale.x);
            var headCentre = head.TransformPoint(centre);
            var originalGrip = grip.position; var originalRotation = grip.rotation;
            var shaft = grip.TransformVector(club.end).normalized;
            // GOLF ELBOWS 12-02 (Adnan's finish photos: the shaft lies flatter across the back, club head about shoulder / upper-back height): .65 down -> .34
            // SHALLOWER WRAP (pass 2, big-hair heroes): when the finish puts the trail arm into the head volume (the Hero1130 hair is part of the head:
            // hispanic_female's curls took the forearm 6-11 cm in), the club lies less far back and the hands finish further to the lead side, by
            // the lead ear instead of behind the skull. `shallow` eases up from the guard's measured head contact; 0 for everyone else.
            float sh = Fix1202 && !Legacy ? shallow : 0;
            var finishShaft = (across - up * wrap.down - forward * (wrap.back * (1 - .9f * sh))).normalized;
            // A spherical Bezier travels up and behind the head before the shaft
            // lowers. A shortest-rotation blend to the finish cuts through the torso.
            if (!releaseKnown) { releaseLocal = clipName == "Drive" ? driveReleaseShaft : hero.Root.transform.InverseTransformVector(shaft).normalized; releaseKnown = true; }
            var releaseShaft = hero.Root.transform.TransformVector(releaseLocal).normalized;
            var overheadShaft = (up * .9f + across * .35f - forward * .65f).normalized;
            var desiredShaft = SphericalArc(releaseShaft, overheadShaft, finishShaft, travel);
            var turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(shaft, desiredShaft), weight);

            // Carry the hands around the lead side at their radial distance from
            // the head, rather than translating them through the shoulder/chest.
            var fromHead = originalGrip - headCentre;
            var startRadial = Vector3.ProjectOnPlane(fromHead, up);
            var finishRadial = -across * ((.24f + .16f * sh) * scale) - forward * ((radius + .035f) * (1 - .8f * sh) * scale);
            var radialDirection = SphericalArc(startRadial.normalized, -across, finishRadial.normalized, travel);
            float radialDistance = Mathf.Lerp(startRadial.magnitude, finishRadial.magnitude, travel);
            float height = Mathf.Lerp(Vector3.Dot(fromHead, up), .065f * scale, travel);
            var targetGrip = Vector3.Lerp(originalGrip, headCentre + radialDirection * radialDistance + up * height, weight);
            var leftOffset = turn * (left.position - originalGrip);
            var rightOffset = turn * (rightHand.position - originalGrip);
            var leftRotation = turn * left.rotation; var rightRotation = turn * rightHand.rotation;
            float Reach(string side) => Vector3.Distance(hero.Bones[side + "UpperArm"].position, hero.Bones[side + "LowerArm"].position) + Vector3.Distance(hero.Bones[side + "LowerArm"].position, hero.Bones[side + "Hand"].position) - .002f * scale;
            float elbowBlend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(wrap.start, wrap.elbowEnd, clipTime)) * weight;
            float FlexedReach(string side)
            {
                float a = Vector3.Distance(hero.Bones[side + "UpperArm"].position, hero.Bones[side + "LowerArm"].position);
                float b = Vector3.Distance(hero.Bones[side + "LowerArm"].position, hero.Bones[side + "Hand"].position);
                // Reserve enough reach for a bent elbow instead of locking the arm straight.
                float bent = Mathf.Sqrt(a*a + b*b + 2*a*b*Mathf.Cos(38*Mathf.Deg2Rad));
                return Mathf.Lerp(Reach(side), bent, elbowBlend);
            }
            float leftReach = FlexedReach("Left"), rightReach = FlexedReach("Right");
            // Keep one common grip inside both arm reach spheres.
            for (int i = 0; i < 8; i++)
            {
                var delta = targetGrip + leftOffset - leftUpper.position;
                if (delta.magnitude > leftReach) targetGrip -= delta.normalized * (delta.magnitude - leftReach);
                delta = targetGrip + rightOffset - rightUpper.position;
                if (delta.magnitude > rightReach) targetGrip -= delta.normalized * (delta.magnitude - rightReach);
            }
            SolveTo("Left", targetGrip + leftOffset, leftRotation, elbowBlend);
            SolveTo("Right", targetGrip + rightOffset, rightRotation, elbowBlend);
            grip.SetPositionAndRotation(targetGrip, turn * originalRotation);
        }

        // Move a single rigid grip along a clearance arc. The arms follow the hands, rather
        // than turning both upper arms about a shoulder-line hinge.
        Transform postSpace;
        bool postStartKnown;
        Vector3 postStart, postClub, postShaft;
        Quaternion postClubRotation;
        readonly Vector3[] postHandOffset = new Vector3[2];
        readonly Quaternion[] postHandRotation = new Quaternion[2];
        readonly Quaternion[] postUpperRotation = new Quaternion[2], postLowerRotation = new Quaternion[2], postWristRelative = new Quaternion[2];
        readonly Vector3[] postUpperVector = new Vector3[2], postLowerVector = new Vector3[2];
        readonly int[] postTransportFrame = new int[2];
        readonly float[] postTwist = new float[2], postTwistVelocity = new float[2], postTwistTarget = new float[2];
        // Slerp takes the shortest way, which flips side once the pose underneath has turned more than 180 deg away
        // from the held one (the club spun ~45 deg in one frame on the next address). Keep the side used last frame.
        readonly Quaternion[] blendRelative = new Quaternion[3]; readonly bool[] blendKnown = new bool[3];
        Quaternion Blend(Quaternion under, Quaternion over, float t, int slot)
        {
            var rel = over * Quaternion.Inverse(under);
            if (blendKnown[slot] && Quaternion.Dot(rel, blendRelative[slot]) < 0) rel = new Quaternion(-rel.x, -rel.y, -rel.z, -rel.w);
            blendRelative[slot] = rel; blendKnown[slot] = true;
            rel.ToAngleAxis(out float angle, out var axis);
            if (float.IsNaN(axis.x) || axis.sqrMagnitude < 1e-8f) return over;
            return Quaternion.AngleAxis(angle * t, axis) * under;
        }
        bool postHeld; readonly Vector3[] heldTarget = new Vector3[2]; readonly Quaternion[] heldRotation = new Quaternion[2];
        Vector3 heldClub; Quaternion heldClubRotation;
        Quaternion postTurnLocal = Quaternion.identity, postTurnBase = Quaternion.identity;
        Vector3 postDesiredLocal, postDesiredBase; int postTurnFrame = -1;
        public void CapturePostShotStart()
        {
            if (postStartKnown) return;
            postSpace = hero.Bones["Chest"];
            var left = hero.Bones["LeftHand"]; var right = hero.Bones["RightHand"];
            var centre = (left.position + right.position) * .5f;
            postStart = postSpace.InverseTransformPoint(centre);
            postClub = postSpace.InverseTransformPoint(grip.position);
            postClubRotation = Quaternion.Inverse(postSpace.rotation) * grip.rotation;
            var active = clubs.FirstOrDefault(c => c.node.activeSelf); if (!active.node) return;
            postShaft = postSpace.InverseTransformDirection(grip.TransformVector(active.end).normalized);
            postTurnLocal = postTurnBase = Quaternion.identity; postDesiredLocal = postDesiredBase = postShaft; postTurnFrame = -1;
            var sides = new[] { "Left", "Right" };
            for(int i=0;i<2;i++)
            {
                var hand=hero.Bones[sides[i]+"Hand"]; var upper=hero.Bones[sides[i]+"UpperArm"]; var elbow=hero.Bones[sides[i]+"LowerArm"];
                postHandOffset[i]=postSpace.InverseTransformDirection(hand.position-centre);
                postHandRotation[i]=Quaternion.Inverse(postSpace.rotation)*hand.rotation;
                postUpperRotation[i]=Quaternion.Inverse(postSpace.rotation)*upper.rotation;
                postLowerRotation[i]=Quaternion.Inverse(postSpace.rotation)*elbow.rotation;
                postWristRelative[i]=Quaternion.Inverse(elbow.rotation)*hand.rotation;
                postUpperVector[i]=postSpace.InverseTransformDirection(elbow.position-upper.position);
                postLowerVector[i]=postSpace.InverseTransformDirection(hand.position-elbow.position);
                postTransportFrame[i]=Time.frameCount;
                postTwist[i]=postTwistVelocity[i]=postTwistTarget[i]=0;
                restingBend[i]=Vector3.ProjectOnPlane(elbow.position-upper.position,hand.position-upper.position).normalized;
                restingBendKnown[i]=true; restingBendFrame[i]=Time.frameCount;
            }
            postStartKnown=true;
        }
        /// `weight`: progress along the lowering (0 = held finish, 1 = rest). `fade`: how much of the
        /// post-shot pose is on screen; leaving it (the next address) blends out from where the club is,
        /// rather than running the arc backwards (the club used to whip back over the shoulder).
        public void LowerPostShotGrip(float weight, float fade = 1)
        {
            if (weight <= 0 || fade <= 0 || !postStartKnown || !postSpace) return;
            var active = clubs.FirstOrDefault(c => c.node.activeSelf); if (!active.node) return;
            var left = hero.Bones["LeftHand"]; var right = hero.Bones["RightHand"];
            var lu = hero.Bones["LeftUpperArm"]; var ru = hero.Bones["RightUpperArm"];
            var middle = (lu.position + ru.position) * .5f;
            var up = (middle - hero.Bones["Hips"].position).normalized;
            var across = (ru.position - lu.position).normalized;
            var front = Vector3.Cross(across, up).normalized;
            float scale = Mathf.Abs(hero.Root.transform.lossyScale.x);
            var start = postSpace.TransformPoint(postStart);
            // 11-19 review: the hands drop out to the lead side first and finish just lead of the
            // chest line, so the shaft never has to cross in front of the face on its way down.
            var end = middle + (front * .26f - up * .30f - across * .06f) * scale;
            var c0 = start + (-across * .08f - up * .10f + front * .06f) * scale;
            var c1 = end + (front * .06f - across * .08f + up * .14f) * scale;
            float v = 1 - weight;
            var target = start * (v*v*v) + c0 * (3*v*v*weight) + c1 * (3*v*weight*weight) + end * (weight*weight*weight);
            // The hands themselves stay outside the head envelope (a half finish starts them by the chin and the
            // path drew them in); faded in over the first part so a finish already inside it does not jump.
            {
                var headCentre = head.TransformPoint(centre); var fromHead = target - headCentre;
                float keep = radius * Mathf.Abs(head.lossyScale.x) + .01f * scale;
                if (fromHead.magnitude < keep && fromHead.sqrMagnitude > 1e-8f)
                    target = Vector3.Lerp(target, headCentre + fromHead.normalized * keep, Mathf.Clamp01(weight * 8));
            }
            var shaft = postSpace.TransformDirection(postShaft).normalized;
            float length = grip.TransformVector(active.end).magnitude;
            var world = hero.Root.transform.up;
            // Rest: the club hangs out to the lead side and ahead, its head just above the turf and
            // clear of both shoes (the old rest pointed straight ahead, onto the lead foot).
            var restFlat = Vector3.ProjectOnPlane(front * .6f - across * .8f, world).normalized;
            var gripEnd = end + (postSpace.TransformPoint(postClub) - start);
            float drop = Vector3.Dot(gripEnd - hero.Root.transform.position, world) - .075f * scale;
            float pitch = Mathf.Asin(Mathf.Clamp(drop / Mathf.Max(length, .01f), .35f, .95f));
            var rest = (restFlat * Mathf.Cos(pitch) - world * Mathf.Sin(pitch)).normalized;
            // A wrapped finish (shaft behind the neck, pointing to the trail side) comes back around
            // behind the lead shoulder; a short finish lowers directly. Never over the face.
            // `away` (up, back, lead side) biases every arc off the face and keeps the midpoint stable
            // when the finish shaft and the rest are nearly opposite (a bare shaft + rest flips there).
            var away = (world * .55f - front * .55f - across * .6f).normalized;
            var mid = (shaft + rest + away * .6f).normalized;
            float wrap = Mathf.Clamp01(Vector3.Dot(shaft, across) * 1.5f + Vector3.Dot(shaft, -front));
            var control = Vector3.Slerp(mid, away, wrap).normalized;
            var offset = postSpace.TransformPoint(postClub) - start;
            // GOLF FINISHES 12-02: the lowering's wider head margin eases in over its first eighth (as the hands' keep below does): a wrapped finish
            // sits clear at Apply()'s margin but inside this wider one, and "clearance wins over the rate limit" snapped the club ~17 deg in one frame
            float clearIn = Fix1202 ? Mathf.Clamp01(weight * 8) : 1;
            Vector3 Clear(Vector3 from, Vector3 dir) { var c = ClearOfHead(from, dir, length, away); return clearIn >= 1 ? c : Vector3.Slerp(dir, c, clearIn).normalized; }
            var arc = SphericalArc(shaft, control, rest, weight);
            var desired = Clear(target + offset, arc);
            // again from where the grip really is once the club is turned (it sits a few cm from the hands' centre)
            desired = Clear(target + Quaternion.FromToRotation(shaft, desired) * offset, desired);
            // Accumulate the club's turn frame to frame (chest space) instead of one shortest rotation
            // from the finish: on a long arc that rotation's axis swings and rolls the wrists.
            if (postTurnFrame != Time.frameCount) { postTurnBase = postTurnLocal; postDesiredBase = postDesiredLocal; postTurnFrame = Time.frameCount; }
            // ...and never faster than a relaxed hand turns the club (the arc's peak is ~2-3 deg a frame at 60 Hz).
            var desiredLocal = Vector3.RotateTowards(postDesiredBase, postSpace.InverseTransformDirection(desired), 220f * Mathf.Deg2Rad * Mathf.Clamp(Time.deltaTime, 1f / 120, .05f), 0).normalized;
            // clearance wins over the rate limit: re-clear the limited direction (no-op when it is already clear)
            {
                var limited = postSpace.TransformDirection(desiredLocal);
                var cleared = Clear(target + Quaternion.FromToRotation(shaft, limited) * offset, limited);
                // GOLF FINISHES 12-02: the safety net turns the club at most 4 deg a frame (a wrapped wedge finish lowers past the head, and the
                // full re-clear snapped it ~20 deg in one frame); the arc above is already cleared, so this only takes the snap out
                if (Fix1202) cleared = Vector3.RotateTowards(limited, cleared, 4f * Mathf.Deg2Rad, 0).normalized;
                desiredLocal = postSpace.InverseTransformDirection(cleared);
            }
            postTurnLocal = Quaternion.FromToRotation(postDesiredBase, desiredLocal) * postTurnBase; postDesiredLocal = desiredLocal;
            var turn = postSpace.rotation * postTurnLocal * Quaternion.Inverse(postSpace.rotation);
            var clubPosition = target + turn * (postSpace.TransformPoint(postClub) - start);
            var clubRotation = turn * postSpace.rotation * postClubRotation;
            // Rigid offsets retain the palms' relative position on the shaft.
            var targets = new[] { target + turn*postSpace.TransformDirection(postHandOffset[0]), target + turn*postSpace.TransformDirection(postHandOffset[1]) };
            var rotations = new[] { turn*postSpace.rotation*postHandRotation[0], turn*postSpace.rotation*postHandRotation[1] };
            // (the gameplay root: the model under it is re-yawed when the address crossfade lands)
            var rootT = hero.Root.transform.parent ? hero.Root.transform.parent : hero.Root.transform;
            if (fade >= 1) postHeld = false;
            else if (!postHeld)
            {
                blendKnown[0] = blendKnown[1] = blendKnown[2] = false;
                // Leaving: keep the club where it is relative to the golfer (the torso under it is crossfading to
                // address, and following that turn lifted the club), then blend out to the pose underneath.
                postHeld = true;
                for (int i = 0; i < 2; i++) { heldTarget[i] = rootT.InverseTransformPoint(targets[i]); heldRotation[i] = Quaternion.Inverse(rootT.rotation) * rotations[i]; }
                heldClub = rootT.InverseTransformPoint(clubPosition); heldClubRotation = Quaternion.Inverse(rootT.rotation) * clubRotation;
            }
            if (postHeld)
            {
                for (int i = 0; i < 2; i++) { targets[i] = rootT.TransformPoint(heldTarget[i]); rotations[i] = rootT.rotation * heldRotation[i]; }
                clubPosition = rootT.TransformPoint(heldClub); clubRotation = rootT.rotation * heldClubRotation;
            }
            if (fade < 1)
            {
                targets[0] = Vector3.Lerp(left.position, targets[0], fade); targets[1] = Vector3.Lerp(right.position, targets[1], fade);
                rotations[0] = Blend(left.rotation, rotations[0], fade, 0); rotations[1] = Blend(right.rotation, rotations[1], fade, 1);
                clubPosition = Vector3.Lerp(grip.position, clubPosition, fade); clubRotation = Blend(grip.rotation, clubRotation, fade, 2);
                weight *= fade;
            }
            var sides = new[] { "Left", "Right" };
            Vector3 reachShift = Vector3.zero;
            for (int i = 0; i < 8; i++) for (int side = 0; side < 2; side++)
            {
                var upper = hero.Bones[sides[side]+"UpperArm"]; var lower = hero.Bones[sides[side]+"LowerArm"]; var hand = hero.Bones[sides[side]+"Hand"];
                float reach = Vector3.Distance(upper.position,lower.position) + Vector3.Distance(lower.position,hand.position) - .02f*scale*weight;
                var delta = targets[side] + reachShift - upper.position;
                if (delta.magnitude > reach) reachShift -= delta.normalized*(delta.magnitude-reach);
            }
            for (int side = 0; side < 2; side++)
            {
                SolveTo(sides[side], targets[side]+reachShift, rotations[side], weight, true);
            }
            clubPosition += reachShift;
            grip.SetPositionAndRotation(clubPosition, clubRotation);
            // Reuse the shared reach constraint and final safety ordering.
            RelaxPostShotElbows(weight, Vector3.zero);
        }

        // Keep the lowered two-handed grip, but let elbows settle clear of the shirt instead
        // of rigidly carrying the behind-the-head elbow plane down through the torso.
        readonly Vector3[] restingBend = new Vector3[2];
        readonly bool[] restingBendKnown = new bool[2];
        readonly int[] restingBendFrame = new int[2];
        public void ResetPostShotElbows() { restingBendKnown[0] = restingBendKnown[1] = false; postStartKnown = false; postHeld = false; }
        readonly Vector3[] restingGrip = new Vector3[2];
        readonly Quaternion[] restingHandRotation = new Quaternion[2];
        Vector3 restingClubPosition; Quaternion restingClubRotation;
        int restingGripFrame = -1;
        public void RelaxPostShotElbows(float weight, Vector3 shift, bool final = false)
        {
            if (weight <= 0 || final && restingGripFrame != Time.frameCount) return;
            var left = hero.Bones["LeftHand"]; var right = hero.Bones["RightHand"];
            var targets = final ? new[] { restingGrip[0], restingGrip[1] } : new[] { left.position, right.position };
            var clubPosition = final ? restingClubPosition : grip.position;
            var clubRotation = final ? restingClubRotation : grip.rotation;
            float scale = Mathf.Abs(hero.Root.transform.lossyScale.x);
            var sides = new[] { "Left", "Right" };
            // Constrain one shared grip inside both reach spheres, leaving elbows softly bent.
            for (int i = 0; i < 8; i++) for (int side = 0; side < 2; side++)
            {
                var upper = hero.Bones[sides[side] + "UpperArm"]; var lower = hero.Bones[sides[side] + "LowerArm"]; var hand = hero.Bones[sides[side] + "Hand"];
                float reach = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position) - .02f * scale * weight;
                var delta = targets[side] + shift - upper.position;
                if (delta.magnitude > reach) shift -= delta.normalized * (delta.magnitude - reach);
            }
            for (int side = 0; side < 2; side++)
            {
                var hand = hero.Bones[sides[side] + "Hand"];
                SolveTo(sides[side], targets[side] + shift, final ? restingHandRotation[side] : hand.rotation, Mathf.Clamp01(weight), true, final);
            }
            grip.SetPositionAndRotation(clubPosition + shift, clubRotation);
            if (!final)
            {
                restingGrip[0] = left.position; restingGrip[1] = right.position;
                restingHandRotation[0] = left.rotation; restingHandRotation[1] = right.rotation;
                restingClubPosition = grip.position; restingClubRotation = grip.rotation;
                restingGripFrame = Time.frameCount;
            }
        }

        static Vector3 SphericalArc(Vector3 start, Vector3 control, Vector3 end, float t)
        {
            return Vector3.Slerp(Vector3.Slerp(start, control, t), Vector3.Slerp(control, end, t), t).normalized;
        }

        /// The post-shot lowering runs after Apply(), so it needs its own head check: turn `shaft`
        /// (a direction from `from`) out of the cone the head envelope makes, with the same
        /// C1 feather as Apply() and a little more room, since this is a slow, close pass.
        Vector3 ClearOfHead(Vector3 from, Vector3 shaft, float length, Vector3 away)
        {
            var toHead = head.TransformPoint(centre) - from;
            float distance = toHead.magnitude, safe = (radius + .04f) * Mathf.Abs(head.lossyScale.x);
            if (distance <= safe || distance > length + safe) return shaft;
            // (asin is steep as the hands near the head; the caller rate-limits the club's turn for that)
            float angle = Vector3.Angle(toHead, shaft), cone = Mathf.Asin(Mathf.Min(.999f, safe / distance)) * Mathf.Rad2Deg;
            const float feather = 24;   // wide: a soft entry keeps the hands' turn rate low
            if (angle >= cone + feather) return shaft;
            float target = angle < cone - feather ? cone : angle + Mathf.Pow(cone + feather - angle, 2) / (4 * feather);
            // Leave the cone on the shaft's own side of the head; when the shaft points almost at the
            // head that side is undefined (it flipped frame to frame), so fade in the `away` side.
            var axisHead = toHead / distance;
            var side = Vector3.ProjectOnPlane(shaft, axisHead);
            var fallback = Vector3.ProjectOnPlane(away, axisHead).normalized;
            side += fallback * Mathf.Max(0, .35f - side.magnitude);
            if (side.sqrMagnitude < 1e-8f) return shaft;
            return (axisHead * Mathf.Cos(target * Mathf.Deg2Rad) + side.normalized * Mathf.Sin(target * Mathf.Deg2Rad)).normalized;
        }

        /// GOLF FINISHES 12-02 (pass 2): set by GolferView after impact (+.15 s): the head-cone turn is then rate-limited, both in and out.
        public bool ConeLimited { get; set; }
        /// GOLF FINISHES 12-03 (per hero): install 1's finish behaviour exactly (no cone-release limit, install 1's rescue ramps and push direction, no
        /// lowering cap, no shallower wrap). Set by GolferView for the heroes in GOLF_LEGACY_FINISH_HEROES (default hispanic_female: update 2 took her
        /// full-wedge follow-through from 1 frame / 0.4 cm to 5 / 4.2 cm of arm in her hair-inclusive head volume).
        public bool Legacy { get; set; }
        static readonly bool NoConeLimit = System.Environment.GetEnvironmentVariable("GOLF_CONE_LIMIT") == "0";   // (A/B diagnostics)
        float coneApplied, coneBase; Vector3 coneAxis; int coneFrame = -1;
        public void Apply()
        {
            foreach (var club in clubs)
            {
                if (!club.node.activeSelf) continue;
                Vector3 shaft = grip.TransformVector(club.end), toHead = head.TransformPoint(centre) - grip.position;
                float length = toHead.magnitude, safe = radius * Mathf.Abs(head.lossyScale.x);
                float want = 0; Vector3 axis = Vector3.zero;
                if (length > safe && length <= shaft.magnitude + safe)
                {
                    // GOLF FINISHES 12-02: faded out over the last 12 cm before the head leaves the club's reach (a hard cut there snapped a wedge's
                    // shorter shaft mid follow-through: the clearance switched off in one frame)
                    float reach = Fix1202 ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(shaft.magnitude + safe - .12f * Mathf.Abs(head.lossyScale.x), shaft.magnitude + safe, length)) : 1;
                    float angle = Vector3.Angle(toHead, shaft), cone = Mathf.Asin(safe / length) * Mathf.Rad2Deg;
                    const float feather = 12;
                    if (angle < cone + feather)
                    {
                        // C1-continuous approach to the exclusion cone, with positive clearance inside it.
                        float target = angle < cone - feather ? cone : angle + Mathf.Pow(cone + feather - angle, 2) / (4 * feather);
                        axis = Vector3.Cross(toHead, shaft);
                        if (axis.sqrMagnitude < .00001f) axis = Vector3.Cross(toHead, head.forward);
                        axis.Normalize(); want = (target - angle) * reach;
                    }
                }
                float amount = want;
                if (Fix1202 && ConeLimited && !NoConeLimit && !Legacy)
                {
                    // GOLF FINISHES 12-02 (pass 2): after impact the turn LETS GO at most 4 deg a frame (240 deg/s); it still clears at once (rate-limiting the rise
                    // too let hispanic_female's lead arm lag 4 cm into her head early in a wedge follow-through). Hands up by the ear, a full
                    // wedge's finish crossed the head's own radius (inside it the correction is off, just outside it the cone is ~90 deg): the club
                    // snapped in one frame (77.9 cm/frame^2 at the tip). A turn about a new axis waits until the old one has let go.
                    if (coneFrame != Time.frameCount) { coneBase = coneApplied; coneFrame = Time.frameCount; }
                    float dt = Application.isPlaying ? Mathf.Clamp(Time.deltaTime, 1f / 120, .05f) : 1f / 60;
                    if (coneBase > .01f && (want <= 0 || Vector3.Dot(axis, coneAxis) < .5f)) { want = 0; axis = coneAxis; }
                    amount = want >= coneBase ? want : Mathf.MoveTowards(coneBase, want, 240f * dt);   // (clears at once, as before; only lets go gradually)
                    if (amount > .01f && want > 0) coneAxis = axis; else axis = coneAxis;
                }
                else { coneFrame = Time.frameCount; coneBase = want; if (want > 0) coneAxis = axis; }
                coneApplied = amount;
                if (amount <= (Fix1202 && ConeLimited && !NoConeLimit && !Legacy ? .01f : 0) || axis == Vector3.zero) return;
                var turn = Quaternion.AngleAxis(amount, axis);
                Solve("Left", turn); Solve("Right", turn);
                grip.rotation = turn * grip.rotation;
                return;
            }
        }

        /// GOLF ELBOWS 12-02 (Adnan: "the elbow should not go through the body"; measured: the trail upper arm 2.4-3.2 cm inside the chest / neck
        /// at the finish, the shipped clearance checks only hands and forearms): the last arm pass of the frame. Each arm swivels about its own
        /// shoulder-wrist line (the wrist is on the line, so the hands, the grip and the club never move; the hand keeps its turn) to the angle
        /// with the least arm-in-body depth against the hero's real body (clearance proxy, garments on), preferring the references' elbows
        /// (lead elbow down beside the lead shoulder, trail elbow forward-down across the chest) and the smallest turn; rate-limited (no pop).
        readonly float[] elbowSwivel = new float[2]; int elbowFrame = -1;
        public string ElbowInfo { get; private set; } = "";
        /// The active club's grip point and its far end (head), world (diagnostics: club-across-the-face and smoothness logs).
        public bool ClubLine(out Vector3 gripPoint, out Vector3 tip)
        {
            gripPoint = tip = default; var club = clubs.FirstOrDefault(c => c.node.activeSelf); if (!club.node) return false;
            gripPoint = grip.position; tip = grip.TransformPoint(club.end); return true;
        }
        /// `finish`: the driver's follow-through / held finish (after impact, presentation only): when no swivel clears an arm, the grip
        /// (both hands + the club, as one) may also move up to FinishGripPush away from the chest, toward the lead side and up.
        public static float FinishGripPush = .30f, FinishShoulderForward = 25f;
        /// GOLF DRIVER FINISH 12-04b (work/perf-1204 runs F_drive_*, G_drive_*): on the women the finish rescue ended one of two ways from run to run:
        /// the trail upper arm left 5 cm deep in the chest (the push never helped, so it stayed small), or the hands thrown straight up over the
        /// head (30 cm of push). Cause: the grip was pushed along the body's own push-out direction at the deepest point, and for the upper arm
        /// just under the shoulder that is the top of the chest volume, i.e. UP; and the search took every step whether or not it helped.
        /// Now (a) the push keeps only a little of any upward part (FinishPushUp of it): the grip goes forward off the chest, as a golfer's
        /// hands finish in front of the lead shoulder; (b) the search returns the best point it passed (least arm left in the body, a small
        /// cost per cm of push), never the end of the path. GOLF_FINISH_1204=0 = the 12-03 rescue.
        public static bool Finish1204 = System.Environment.GetEnvironmentVariable("GOLF_FINISH_1204") != "0";
        public static float FinishPushUp = .2f, FinishPushCost = .15f;
        /// (with the push going forward, 18 cm is the most a finish needs (30 cm forward reads as a shove), and the trail shoulder may come
        /// forward 40 deg, the natural way the arm gets across the chest. Measured on white_female's drive, held finish: arm skin at the chest's
        /// surface (0 +- 2 mm) with the hands beside the head, against 5 cm in or the hands overhead before. In the lowering the push keeps
        /// 12 cm, the reach the 12-03 lowering had.)
        public static float FinishGripPush1204 = .18f, FinishShoulderForward1204 = 40f;
        float GripPushMax(float rescueScale) => Finish1204 && !Legacy ? Mathf.Lerp(Mathf.Min(.12f, FinishGripPush1204), FinishGripPush1204, Mathf.InverseLerp(.4f, 1f, rescueScale)) : FinishGripPush * rescueScale;
        float ShoulderMax => Finish1204 && !Legacy ? Mathf.Lerp(FinishShoulderForward, FinishShoulderForward1204, held) : FinishShoulderForward;
        // 1 in the held finish, 0 once the club is lowered: the 12-04 push direction, push cost and early stop belong to the held finish only. In the
        // lowering they left the lead forearm against the belly (6-7 cm by the probe) in 4 of 5 test swings; the 12-02 rules cleared it there.
        float held = 1;
        /// (PERF 12-04: an arm the rescue cannot clear ran all 80 passes of the search every frame of the finish and the post-shot wait, each pass a
        /// 51-angle swivel search per arm: tens of ms a frame. The search stops once this many passes in a row have not improved on the best.)
        public static int FinishGiveUp = 10;
        /// (the elbow's swivel prefers to stay where it is: cost per degree away from the swivel applied last frame, 0 = off. A/B diagnostics.)
        public static float SwivelStay = 0f;
        /// (diagnostics for the probes: what the finish rescue wanted and applied this frame, and each arm's applied swivel)
        public float NeedPush { get; private set; } public float NeedProtract { get; private set; } public float PushNow => pushState; public float ProtractNow => protractState; public float SwivelNow(int side) => elbowSwivel[side];
        static readonly float PushTurn = float.TryParse(System.Environment.GetEnvironmentVariable("GOLF_PUSH_TURN"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pt) ? pt : 90f;
        float pushState, protractState, pushVel, protractVel; Vector3 pushDirLocal; bool pushDirKnown;
        static readonly float RescueEase = float.TryParse(System.Environment.GetEnvironmentVariable("GOLF_RESCUE_EASE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var re) ? re : .03f;   // s
        static readonly float RescueRise = float.TryParse(System.Environment.GetEnvironmentVariable("GOLF_RESCUE_RISE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rr) ? rr : .72f;   // m/s (deg/s = x 166.7): install 1's rate (1.8 cleared more residual frames but grew a pre-existing hand step)
        /// The way out of the body at the deepest arm point (the proxy's own push), in the hero's root space; Vector3.zero when clear.
        Vector3 DeepestPush()
        {
            var look = hero.Root.GetComponent<GolfArcade.Tennis.MatchHeroLook>(); var proxy = GolfArmProbe.ProxyOf(look); if (proxy == null) return Vector3.zero;
            proxy.Refresh(); float worst = 0; Vector3 dir = Vector3.zero;
            foreach (var side in new[] { "Left", "Right" })
            {
                var S = hero.Bones[side + "UpperArm"].position; var E = hero.Bones[side + "LowerArm"].position; var W = hero.Bones[side + "Hand"].position;
                for (int i = 0; i <= 8; i++)
                    foreach (var p in new[] { Vector3.Lerp(S, E, Mathf.Lerp(.45f, 1, i / 8f)), Vector3.Lerp(E, W, i / 8f) })
                        foreach (var c in proxy.capsules)
                        {
                            if (c == null || !(c.part == GolfArcade.Tennis.HeroClearanceProxy.Part.Torso || c.part == GolfArcade.Tennis.HeroClearanceProxy.Part.Pelvis || c.part == GolfArcade.Tennis.HeroClearanceProxy.Part.Neck || c.part == GolfArcade.Tennis.HeroClearanceProxy.Part.Head)) continue;
                            float d = GolfArmProbe.CapDepth(proxy, c, p, out var push);
                            if (d > worst) { worst = d; dir = push; }
                        }
            }
            return worst > 0 ? hero.Root.transform.InverseTransformDirection(dir).normalized : Vector3.zero;
        }
        /// GOLF POST-SHOT 12-03 (outfit agent's live film: white_male's lowered arms sank 1-4 cm of skin into the chest; the centre-line gate never saw it):
        /// in the post-shot lowering and rest the arms are kept SURFACE-clear by this margin (m, eased in along the lowering). GOLF_POST_MARGIN overrides.
        static readonly float PostMargin = float.TryParse(System.Environment.GetEnvironmentVariable("GOLF_POST_MARGIN"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pm) ? pm : .01f;
        float surfaceMargin;
        /// GOLF DRIVER FINISH 12-04 (arms through the chest at the end of the drive, game + menu pose): after impact the arms are also kept this far
        /// (m) off the TORSO capsules only (neck, head + pelvis keep the plain margin, so the wrap behind the head is unchanged). The finish rescue
        /// (shoulder forward + grip push) sees the bigger chest volume through KeepElbowsOutOnce's leftover, so it pushes the elbows / grip further
        /// forward and away from the chest. GOLF_FINISH_CHEST_MARGIN overrides; 0 = off (12-03 behaviour).
        public static float FinishChestMargin = float.TryParse(System.Environment.GetEnvironmentVariable("GOLF_FINISH_CHEST_MARGIN"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fcm) ? fcm : 0f;   // 12-04: off by default (Adnan: ignore the driver finish)
        float chestMargin; bool finishNow;
        static float ChestDepth(GolfArcade.Tennis.HeroClearanceProxy proxy, Vector3 p)
        {
            float worst = -1;
            foreach (var c in proxy.capsules)
                if (c != null && c.part == GolfArcade.Tennis.HeroClearanceProxy.Part.Torso) worst = Mathf.Max(worst, GolfArmProbe.CapDepth(proxy, c, p, out _));
            return worst;
        }
        float shallow; static readonly bool NoShallow = System.Environment.GetEnvironmentVariable("GOLF_SHALLOW_WRAP") != "1";   // DORMANT until it passes its gates (GOLF_SHALLOW_WRAP=1: on)
        public float Shallow => shallow;
        /// The trail arm's deepest point inside the head volume (m, > 0 inside; hair included: it is part of the head).
        float TrailHeadDepth()
        {
            var look = hero.Root.GetComponent<GolfArcade.Tennis.MatchHeroLook>(); var proxy = GolfArmProbe.ProxyOf(look); if (proxy == null) return -1;
            var S = hero.Bones["RightUpperArm"].position; var E = hero.Bones["RightLowerArm"].position; var W = hero.Bones["RightHand"].position; float worst = -1;
            for (int i = 0; i <= 8; i++)
                foreach (var p in new[] { Vector3.Lerp(S, E, Mathf.Lerp(.45f, 1, i / 8f)), Vector3.Lerp(E, W, i / 8f) })
                    foreach (var c in proxy.capsules)
                        if (c != null && c.part == GolfArcade.Tennis.HeroClearanceProxy.Part.Head) worst = Mathf.Max(worst, GolfArmProbe.CapDepth(proxy, c, p, out _));
            return worst;
        }
        public void KeepElbowsOut(bool finish = false, float rescueScale = 1)
        {
            if (!Fix1202) return;
            ElbowInfo = "";
            finishNow = finish; held = Finish1204 && !Legacy ? Mathf.InverseLerp(.4f, 1f, rescueScale) : 0;
            if (!finish) { pushState = protractState = pushVel = protractVel = 0; pushDirKnown = false; surfaceMargin = chestMargin = 0; KeepElbowsOutOnce(true); return; }
            chestMargin = Legacy ? 0 : FinishChestMargin;
            // (rescueScale 1 -> .4 over the lowering's first .35: the margin comes in on the same eased curve, arm radius + 0 -> + PostMargin)
            surfaceMargin = PostMargin * Mathf.Clamp01((1 - rescueScale) / .6f);
            if (Legacy) rescueScale = 1;   // (her post-shot lowering stays install 1's; her head contacts there are hair: GolfSoftHair)
            // GOLF FINISHES 12-02: the finish rescue is found on a dry run (the pose restored after) and applied as a held amount that rises at once to
            // what the pose needs but lets go slowly: re-searched from zero every frame, its 1.5 cm / 3 deg steps flipped between neighbours and the
            // held finish jittered (the club tip's acceleration doubled in the held 7-iron finish).
            var snap = Snapshot();
            KeepElbowsOutOnce(false);
            // option (a): the grip rides out the way the body pushes the arm (the turned chest's own out-of-body direction), smoothed so it cannot jitter
            var outLocal = DeepestPush();
            // (pass 2: turned at most PushTurn deg/s (90: 1.5 deg a frame), not 15 % a frame: at 30 cm of push a 15 % slerp let the direction swing ~27 deg in one frame when the
            // deepest contact moved from the chest to the head, a 27-35 cm one-frame hand jump in black_female's driver finish)
            if (outLocal != Vector3.zero)
            {
                float ddt = Application.isPlaying ? Mathf.Clamp(Time.deltaTime, 0, .05f) : .05f;
                pushDirLocal = !pushDirKnown ? outLocal : Legacy ? Vector3.Slerp(pushDirLocal, outLocal, .15f).normalized : Vector3.RotateTowards(pushDirLocal, outLocal, PushTurn * Mathf.Deg2Rad * ddt, 0).normalized; pushDirKnown = true;
            }
            FinishRescue(out float needPush, out float needProtract, GripPushMax(rescueScale)); NeedPush = needPush; NeedProtract = needProtract;
            Restore(snap);
            float dt = Application.isPlaying ? Mathf.Clamp(Time.deltaTime, 0, .05f) : .05f;
            // rises fast but never in one jump (an instant rise moved the hands 15-25 cm in a frame when the post-shot watch turned the body), lets go slowly
            // (3 cm / 5 deg a frame at most: the tip's acceleration stays ~3 cm/frame^2, far under the 15-25 cm single-frame pops of an instant rise)
            // GOLF FINISHES 12-02 (pass 2): in the post-shot lowering the rescue's grip push keeps 40 % of its reach (12 cm; `rescueScale` eases there
            // along the lowering's own curve) and the trail shoulder may still come forward its full 25 deg (that takes the upper arm off the chest's
            // side without straightening the arm). At its full 30 cm it pushed her lowered hands until the arms were straight, and the straight arm's
            // undefined elbow plane flipped: a 21 cm one-frame hand jump in her wedge's lowering. With no rescue the trail upper arm sank 3 cm into
            // her chest in the 5-iron's lowering.
            pushState = Mathf.Min(pushState, GripPushMax(rescueScale));
            // (pass 2: the rise eases in and out, critically damped, instead of a constant-speed ramp that stopped dead at its target: at 1.8 m/s
            // that stop kicked the club tip 40 cm/frame^2 in black_female's driver finish; at the installed .72 m/s the arm stayed 0.3 cm in)
            if (Legacy)
            {
                pushState = needPush > pushState ? Mathf.MoveTowards(pushState, needPush, .72f * dt) : Mathf.MoveTowards(pushState, needPush, .03f * dt);
                protractState = needProtract > protractState ? Mathf.MoveTowards(protractState, needProtract, 120f * dt) : Mathf.MoveTowards(protractState, needProtract, 6f * dt);
            }
            else
            {
            if (needPush > pushState) pushState = Mathf.SmoothDamp(pushState, needPush, ref pushVel, RescueEase, RescueRise, dt);
            else { pushState = Mathf.MoveTowards(pushState, needPush, .03f * dt); pushVel = 0; }
            if (needProtract > protractState) protractState = Mathf.SmoothDamp(protractState, needProtract, ref protractVel, RescueEase, RescueRise * 166.7f, dt);
            else { protractState = Mathf.MoveTowards(protractState, needProtract, 6f * dt); protractVel = 0; }
            }
            ApplyFinishOffsets(protractState, pushState);
            KeepElbowsOutOnce(true);
            // (rises only, within a swing: the held finish keeps the shape it found; ~.17 s to the full shallower wrap)
            if (!NoShallow && !Legacy && rescueScale >= .999f && TrailHeadDepth() > 0) shallow = Mathf.MoveTowards(shallow, 1, 6f * dt);
            if (pushState > 0 || protractState > 0) ElbowInfo += $"grip moved {pushState * 100:0.0} cm, trail shoulder forward {protractState:0} deg; ";
        }
        // the trail shoulder forward and the grip away from the chest in steps until no swivel leaves an arm inside (dry run)
        void FinishRescue(out float pushed, out float protracted, float maxPush)
        {
            pushed = protracted = 0; float bestCost = float.MaxValue, bestPush = 0, bestProtract = 0; int bestPass = 0;
            for (int pass = 0; pass < 80; pass++)
            {
                float left = KeepElbowsOutOnce(false);
                if (Finish1204 && !Legacy) { float cost = left + pushed * FinishPushCost * held; if (cost < bestCost - 1e-5f) { bestCost = cost; bestPush = pushed; bestProtract = protracted; bestPass = pass; } else if (held > .999f && pass - bestPass >= FinishGiveUp) break; }
                if (left <= 0) break;
                if (pass % 2 == 0 && protracted < ShoulderMax) { float st = Mathf.Min(1.5f, ShoulderMax - protracted); ApplyFinishOffsets(st, 0); protracted += st; continue; }
                if (pushed < maxPush - 1e-4f) { float st = Mathf.Min(.0075f, maxPush - pushed); ApplyFinishOffsets(0, st); pushed += st; continue; }
                if (protracted >= ShoulderMax) break;
                if (pushed >= maxPush - 1e-4f && pass % 2 == 1) { float st = Mathf.Min(1.5f, ShoulderMax - protracted); ApplyFinishOffsets(st, 0); protracted += st; }
            }
            if (Finish1204 && !Legacy && bestCost < float.MaxValue) { pushed = bestPush; protracted = bestProtract; }
        }
        void ApplyFinishOffsets(float protractDeg, float push)
        {
            var lh = hero.Bones["LeftHand"]; var rh = hero.Bones["RightHand"]; var ua = hero.Bones["RightUpperArm"];
            if (protractDeg > 0 && hero.Bones.TryGetValue("RightShoulder", out var sh) && sh)
            {
                Vector3 lp = lh.position, rp = rh.position; Quaternion lr = lh.rotation, rr = rh.rotation;
                var pel = hero.Bones["Hips"].position; var upv = (ua.position - pel).normalized;
                var lS = hero.Bones["LeftUpperArm"].position; var fr = Vector3.Cross(Vector3.ProjectOnPlane(ua.position - lS, upv).normalized, upv).normalized;
                var axis = Vector3.Cross(ua.position - sh.position, fr);
                if (axis.sqrMagnitude > 1e-10f) sh.rotation = Quaternion.AngleAxis(protractDeg, axis.normalized) * sh.rotation;
                SolveTo("Left", lp, lr); SolveTo("Right", rp, rr);
            }
            if (push > 0)
            {
                var lS = hero.Bones["LeftUpperArm"].position; var rS = ua.position; var pelvis = hero.Bones["Hips"].position;
                var up = ((lS + rS) * .5f - pelvis).normalized; var across = Vector3.ProjectOnPlane(rS - lS, up).normalized; var front = Vector3.Cross(across, up).normalized;
                var fixedDir = (front * .7f - across * .35f + up * .25f).normalized;
                var outDir = pushDirKnown ? hero.Root.transform.TransformDirection(pushDirLocal) : fixedDir;
                if (Finish1204 && !Legacy)
                {
                    // forward off the chest, not up over the head: the level part of the body's push, with a little of its upward part
                    float upPart = Vector3.Dot(outDir, up); var level = outDir - up * upPart;
                    if (Vector3.Dot(level, front) < 0) level -= front * (2 * Vector3.Dot(level, front));   // (never back into the chest)
                    var heldDir = level.sqrMagnitude > .04f ? (level.normalized + up * Mathf.Clamp(upPart, -FinishPushUp, FinishPushUp)).normalized : fixedDir;
                    outDir = held >= 1 ? heldDir : Vector3.Slerp(outDir, heldDir, held).normalized;
                }
                var d = (outDir * .7f + fixedDir * .3f).normalized * push * Mathf.Abs(hero.Root.transform.lossyScale.x);
                Vector3 lt = lh.position + d, rt = rh.position + d; Quaternion lr = lh.rotation, rr = rh.rotation;
                grip.position += d; SolveTo("Left", lt, lr); SolveTo("Right", rt, rr);
            }
        }
        struct Snap { public Vector3 gp; public Quaternion gr; public Transform[] t; public Quaternion[] r; }
        Snap Snapshot()
        {
            var names = new[] { "RightShoulder", "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm", "RightLowerArm", "RightHand" };
            var list = new System.Collections.Generic.List<Transform>(); foreach (var n in names) if (hero.Bones.TryGetValue(n, out var b) && b) list.Add(b);
            var sn = new Snap { gp = grip.position, gr = grip.rotation, t = list.ToArray(), r = new Quaternion[list.Count] };
            for (int i = 0; i < sn.t.Length; i++) sn.r[i] = sn.t[i].localRotation; return sn;
        }
        void Restore(Snap sn) { for (int i = 0; i < sn.t.Length; i++) sn.t[i].localRotation = sn.r[i]; grip.SetPositionAndRotation(sn.gp, sn.gr); }
        float KeepElbowsOutOnce(bool first)
        {
            float leftOver = 0;
            var look = hero.Root.GetComponent<GolfArcade.Tennis.MatchHeroLook>();
            var proxy = GolfArmProbe.ProxyOf(look); if (proxy == null) return 0;
            proxy.Refresh();
            float scale = Mathf.Abs(hero.Root.transform.lossyScale.x), r = GolfArmProbe.ArmRadius * scale;
            var lS = hero.Bones["LeftUpperArm"].position; var rS = hero.Bones["RightUpperArm"].position; var pelvis = hero.Bones["Hips"].position;
            var up = ((lS + rS) * .5f - pelvis).normalized; var across = Vector3.ProjectOnPlane(rS - lS, up).normalized; var front = Vector3.Cross(across, up).normalized;
            float dt = Application.isPlaying ? Mathf.Clamp(Time.deltaTime, 0, .05f) : .05f; bool fresh = elbowFrame != Time.frameCount - 1 && elbowFrame != Time.frameCount; elbowFrame = Time.frameCount;
            for (int s = 0; s < 2; s++)
            {
                string side = s == 0 ? "Left" : "Right";
                var upper = hero.Bones[side + "UpperArm"]; var lower = hero.Bones[side + "LowerArm"]; var hand = hero.Bones[side + "Hand"];
                Vector3 S = upper.position, E = lower.position, W = hand.position, axis = (W - S).normalized;
                if ((W - S).sqrMagnitude < 1e-6f) continue;
                var outward = s == 0 ? -across : across;
                var pref = Vector3.ProjectOnPlane(s == 0 ? outward * .55f - up * .8f + front * .2f : front * .75f - up * .55f + outward * .15f, axis).normalized;
                float Pen(Vector3 elbow)
                {
                    float sum = 0;
                    for (int i = 0; i <= 6; i++)
                    {
                        var pu = Vector3.Lerp(S, elbow, Mathf.Lerp(.45f, 1, i / 6f)); var pf = Vector3.Lerp(elbow, W, i / 6f);
                        float d = GolfArmProbe.BodyDepth(proxy, pu) + r + surfaceMargin;
                        if (chestMargin > 0) d = Mathf.Max(d, ChestDepth(proxy, pu) + r + chestMargin * scale);
                        if (d > 0) sum += d;
                        d = GolfArmProbe.BodyDepth(proxy, pf) + r + surfaceMargin;
                        if (chestMargin > 0) d = Mathf.Max(d, ChestDepth(proxy, pf) + r + chestMargin * scale);
                        if (d > 0) sum += d;
                    }
                    return sum;
                }
                var offE = E - S;
                float Cost(float deg, out float pen)
                {
                    var e = S + Quaternion.AngleAxis(deg, axis) * offE; pen = Pen(e);
                    var dir = Vector3.ProjectOnPlane(e - S, axis).normalized;
                    return pen * 40 + (1 - Vector3.Dot(dir, pref)) * .03f + Mathf.Abs(deg) * .0004f + (first && SwivelStay > 0 ? Mathf.Abs(deg - elbowSwivel[s]) * SwivelStay : 0);
                }
                float pen0; float c0 = Cost(0, out pen0);
                float best = 0, bestC = c0, bestPen = pen0;
                // only an arm in the body is turned (a clear arm eases back to the clip's own elbow)
                // GOLF DRIVER FINISH 12-04b: in the finish the swivel is a full circle. Her two clear elbow places were neighbours over the top
                // (about +145 and -140 deg), but the search stopped at +-150 and the elbow travelled between them through zero, i.e. through
                // the chest, at 300 deg/s: the trail arm 7-12 cm deep for .2-.5 s just after impact and again as the arms started down.
                bool circle = Finish1204 && !Legacy && finishNow;
                if (pen0 > 0) for (int a = circle ? -180 : -150; a <= (circle ? 174 : 150); a += 6) { float c = Cost(a, out float pa); if (c < bestC) { bestC = c; best = a; bestPen = pa; } }
                float applied;
                if (!first || fresh) applied = best;
                else if (!circle) applied = Mathf.MoveTowards(elbowSwivel[s], best, 300f * dt);
                else
                {
                    float cur = elbowSwivel[s]; Cost(cur, out float penCur);
                    // (as clear where it is as the best place found: stay, do not cross the body for a few mm)
                    if (pen0 > 0 && penCur <= bestPen + .004f) { best = cur; bestPen = penCur; }
                    float arc = Mathf.DeltaAngle(cur, best);
                    if (Mathf.Abs(arc) > 24f)
                    {
                        // the way round that keeps the arm out of the body
                        float longArc = arc > 0 ? arc - 360 : arc + 360;
                        float PathPen(float deg) { float worst = 0; int n = Mathf.CeilToInt(Mathf.Abs(deg) / 12f); for (int k = 1; k < n; k++) { Cost(cur + deg * k / n, out float pk); if (pk > worst) worst = pk; } return worst; }
                        if (PathPen(longArc) < PathPen(arc) - .01f) arc = longArc;
                    }
                    // (an elbow that is in the body where it stands gets out fast)
                    float rate = penCur > bestPen + .01f ? 900f : 300f;
                    applied = Mathf.DeltaAngle(0, cur + Mathf.Sign(arc) * Mathf.Min(Mathf.Abs(arc), rate * dt));
                }
                if (first) elbowSwivel[s] = applied;
                if (bestPen > 0 && Mathf.Abs(Mathf.DeltaAngle(applied, best)) < .5f) leftOver = Mathf.Max(leftOver, bestPen);
                if (Mathf.Abs(applied) < .01f) continue;
                var keep = hand.rotation;
                upper.rotation = Quaternion.AngleAxis(applied, axis) * upper.rotation;   // the forearm and the hand ride along; the wrist is on the axis
                hand.rotation = keep;
                ElbowInfo += $"{side[0]} swivel {applied:0} deg (depth sum {pen0 * 100:0.0} -> {bestPen * 100:0.0} cm); ";
            }
            return leftOver;
        }

        public void SeparateHands()
        {
            var club = clubs.FirstOrDefault(c => c.node.activeSelf);
            if (!club.node) return;
            var left = hero.Bones["LeftHand"]; var right = hero.Bones["RightHand"];
            float scale = Mathf.Abs(hero.Root.transform.lossyScale.x);
            // Use the shaft's principal axis, excluding the offset club-head toe.
            var end = club.end;
            Vector3 localAxis = Mathf.Abs(end.x) > Mathf.Abs(end.y) && Mathf.Abs(end.x) > Mathf.Abs(end.z)
                ? Vector3.right * Mathf.Sign(end.x) : Mathf.Abs(end.y) > Mathf.Abs(end.z)
                ? Vector3.up * Mathf.Sign(end.y) : Vector3.forward * Mathf.Sign(end.z);
            var shaft = grip.TransformVector(localAxis).normalized;
            float along = Vector3.Dot(right.position - left.position, shaft);
            // (GOLF GRIP V2 11-24: the overlapping grip brings the wrists ~6 cm apart along the shaft; 7.2 cm pushed the trail hand off it)
            float minimum = GolfArcade.Tennis.HeroGripPolish.GolfGripV2 ? .05f : .072f;
            float separation = minimum * scale;
            if (Mathf.Abs(along) >= separation || Vector3.Distance(left.position, right.position) > .11f * scale) return;
            var leftRotation = left.rotation; var rightRotation = right.rotation;
            var clubPosition = grip.position; var clubRotation = grip.rotation;
            var shift = shaft * ((separation - Mathf.Abs(along)) * .5f * (along < 0 ? -1 : 1));
            // Slide along the shaft only; retain each palm’s radius and side of the grip.
            SolveTo("Left", left.position - shift, leftRotation, 1);
            SolveTo("Right", right.position + shift, rightRotation, 1);
            grip.SetPositionAndRotation(clubPosition, clubRotation);
        }
        void Solve(string side, Quaternion turn)
        {
            var hand = hero.Bones[side + "Hand"];
            var target = grip.position + turn * (hand.position - grip.position);
            var rotation = turn * hand.rotation;
            SolveTo(side, target, rotation);
        }
        Vector3 BendAroundTorso(string side, Vector3 shoulder, Vector3 wrist, Vector3 elbowCentre,
            float elbowRadius, Vector3 wristAxis, Vector3 authoredBend, float blend, bool relaxed)
        {
            var left = hero.Bones["LeftUpperArm"].position;
            var right = hero.Bones["RightUpperArm"].position;
            var shoulderMid = (left + right) * .5f;
            var pelvis = hero.Bones["Hips"].position;
            var up = (shoulderMid - pelvis).normalized;
            var across = Vector3.ProjectOnPlane(right - left, up).normalized;
            var front = Vector3.Cross(across, up).normalized;
            float scale = Mathf.Abs(hero.Root.transform.lossyScale.x);
            var torsoCentre = (pelvis + shoulderMid) * .5f;
            float width = Vector3.Distance(left, right) * .52f + .025f * scale;
            float depth = .155f * scale;
            float height = Vector3.Distance(pelvis, shoulderMid) * .5f + .075f * scale;
            var outward = side == "Left" ? -across : across;
            // GOLF ELBOWS 12-02: the reference finishes fold the lead elbow DOWN beside the lead shoulder and point the trail elbow forward-down
            // across the front of the chest, both outside the body (the old preference pointed both forward-up-out)
            var want = !Fix1202 ? (relaxed ? front * .5f + outward * .8f - up : front + outward * .3f + up * .3f)
                : side == "Left" ? outward * .55f - up * .8f + front * .2f : front * .75f - up * .55f + outward * .15f;
            var preferred = Vector3.ProjectOnPlane(want, wristAxis).normalized;
            if (preferred.sqrMagnitude < .1f) preferred = authoredBend;
            if (relaxed && !Fix1202) return Vector3.Slerp(authoredBend, preferred, blend).normalized;   // (the held post-shot finish had no body check at all)
            var reference = Vector3.Slerp(authoredBend, preferred, blend * .8f).normalized;

            // GOLF ELBOWS 12-02: the hero's own body (the clearance proxy: torso, pelvis, neck, head, garments on) instead of the fixed ellipsoid
            // (15.5 cm deep, sized from the shoulders), which the Hero1130 bodies overflow: an elbow "outside" it sat inside the chest.
            var proxy = Fix1202 ? GolfArmProbe.ProxyOf(hero.Root.GetComponent<GolfArcade.Tennis.MatchHeroLook>()) : null;
            if (proxy != null) proxy.Refresh();
            float Penetration(Vector3 point)
            {
                if (proxy != null) { float d = GolfArmProbe.BodyDepth(proxy, point) + GolfArmProbe.ArmRadius * scale; if (d <= 0) return 0; float k = d / (.05f * scale); return k * k; }
                var p = point - torsoCentre;
                float x = Vector3.Dot(p, across) / width;
                float y = Vector3.Dot(p, up) / height;
                float z = Vector3.Dot(p, front) / depth;
                float inside = Mathf.Max(0, 1 - x*x - y*y - z*z);
                return inside*inside;
            }
            float Cost(float degrees)
            {
                var direction = Quaternion.AngleAxis(degrees, wristAxis) * reference;
                var elbow = elbowCentre + direction * elbowRadius;
                float penetration = 0;
                // Both segments matter: an elbow outside the chest can still leave
                // the upper arm or forearm cutting through it.
                for (int i = 1; i <= 4; i++)
                {
                    penetration += Penetration(Vector3.Lerp(shoulder, elbow, i / 4f));
                    penetration += Penetration(Vector3.Lerp(elbow, wrist, i / 5f));
                }
                return penetration * 100 + (1-Vector3.Dot(direction, preferred))*.25f + degrees*degrees*.000006f;
            }
            float bestAngle = 0, bestCost = Cost(0);
            for (int angle = -170; angle <= 170; angle += 10)
            {
                float cost = Cost(angle);
                if (cost < bestCost) { bestCost = cost; bestAngle = angle; }
            }
            // Refine within the selected interval so elbows do not move in 10-degree steps.
            float lower = bestAngle-10, upper = bestAngle+10;
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.Lerp(lower, upper, 1f/3), b = Mathf.Lerp(lower, upper, 2f/3);
                if (Cost(a) < Cost(b)) upper = b; else lower = a;
            }
            var clearBend = Quaternion.AngleAxis((lower+upper)*.5f, wristAxis) * reference;
            return Vector3.Slerp(authoredBend, clearBend, blend).normalized;
        }

        void SolveTo(string side, Vector3 target, Quaternion rotation, float elbowBlend = 0, bool relaxed = false, bool smooth = false)
        {
            var upper = hero.Bones[side + "UpperArm"]; var lower = hero.Bones[side + "LowerArm"]; var hand = hero.Bones[side + "Hand"];
            Vector3 root = upper.position, delta = target - root;
            float a = Vector3.Distance(root, lower.position), b = Vector3.Distance(lower.position, hand.position);
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a-b)+.0001f, a+b-.0001f);
            var forward = delta.normalized;
            var bend = Vector3.ProjectOnPlane(lower.position-root, forward).normalized;
            if (bend.sqrMagnitude < .1f) bend = Vector3.ProjectOnPlane(upper.forward, forward).normalized;
            float along = (a*a-b*b+d*d)/(2*d);
            float elbowRadius = Mathf.Sqrt(Mathf.Max(0, a*a-along*along));
            var elbowCentre = root + forward*along;
            if (elbowBlend > 0 && elbowRadius > .0001f)
                bend = BendAroundTorso(side, root, target, elbowCentre, elbowRadius, forward, bend, elbowBlend, relaxed);
            if (smooth)
            {
                int index = side == "Left" ? 0 : 1;
                if (restingBendKnown[index]) bend = Vector3.ProjectOnPlane(Vector3.RotateTowards(restingBend[index], bend, (restingBendFrame[index] == Time.frameCount ? 0 : 180f * Mathf.Deg2Rad * Mathf.Min(Time.deltaTime, .05f)), 0), forward).normalized;
                restingBend[index] = bend; restingBendKnown[index] = true; restingBendFrame[index] = Time.frameCount;
            }
            var elbow = elbowCentre + bend*elbowRadius;
            if (smooth && postStartKnown)
            {
                // Parallel-transport the captured finish's bone frames. Reusing each freshly
                // evaluated swing frame's roll makes the shoulder/forearm torque against the IK.
                int sideIndex = side == "Left" ? 0 : 1;
                upper.rotation = Quaternion.FromToRotation(postSpace.TransformDirection(postUpperVector[sideIndex]), elbow-root) * postSpace.rotation * postUpperRotation[sideIndex];
                lower.rotation = Quaternion.FromToRotation(postSpace.TransformDirection(postLowerVector[sideIndex]), target-lower.position) * postSpace.rotation * postLowerRotation[sideIndex];
                var axis = (hand.position-lower.position).normalized;
                var neutralHand = lower.rotation * postWristRelative[sideIndex];
                var difference = rotation * Quaternion.Inverse(neutralHand);
                var axial = Vector3.Dot(new Vector3(difference.x,difference.y,difference.z),axis);
                if (postTransportFrame[sideIndex] != Time.frameCount)
                {
                    // Incremental transport has no antipodal flip when a forearm travels far
                    // from its starting direction. Keep the untwisted frame for the next tick.
                    postUpperRotation[sideIndex]=Quaternion.Inverse(postSpace.rotation)*upper.rotation;
                    postLowerRotation[sideIndex]=Quaternion.Inverse(postSpace.rotation)*lower.rotation;
                    postUpperVector[sideIndex]=postSpace.InverseTransformDirection(elbow-root);
                    postLowerVector[sideIndex]=postSpace.InverseTransformDirection(target-lower.position);
                    if (axial*axial+difference.w*difference.w > 1e-8f)
                    {
                        float raw=2*Mathf.Atan2(axial,difference.w)*Mathf.Rad2Deg;
                        postTwistTarget[sideIndex]+=Mathf.DeltaAngle(postTwistTarget[sideIndex],raw);
                    }
                    postTwist[sideIndex]=Mathf.SmoothDamp(postTwist[sideIndex],postTwistTarget[sideIndex]*.8f,ref postTwistVelocity[sideIndex],.16f,180f,Mathf.Min(Time.deltaTime,.05f));
                    postTransportFrame[sideIndex]=Time.frameCount;
                }
                lower.rotation=Quaternion.AngleAxis(postTwist[sideIndex],axis)*lower.rotation;
            }
            else
            {
                upper.rotation = Quaternion.FromToRotation(lower.position-root, elbow-root)*upper.rotation;
                lower.rotation = Quaternion.FromToRotation(hand.position-lower.position, target-lower.position)*lower.rotation;
            }
            hand.rotation = rotation;
        }
    }
}
