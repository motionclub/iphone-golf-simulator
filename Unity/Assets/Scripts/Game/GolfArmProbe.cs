using System.Collections.Generic;
using UnityEngine;
using GolfArcade.Tennis;

namespace GolfArcade.Game
{
    /// GOLF ELBOWS 12-02 (Adnan: "the elbow should not go through the body"): how deep each arm's centre line is inside the body
    /// (the clearance proxy's torso, pelvis, neck and head capsules, garments on). The shipped HeroClearance measures and solves only the
    /// hands and forearms; the upper arm and the elbow were never checked. > 0 = the bone line is through the body; + ArmRadius = skin overlap.
    public static class GolfArmProbe
    {
        public const float ArmRadius = .04f;
        public struct Result
        {
            public float lUpper, lFore, rUpper, rFore; public string where;
            public float Worst => Mathf.Max(Mathf.Max(lUpper, lFore), Mathf.Max(rUpper, rFore));
            public override string ToString() => $"L upper {lUpper * 100:0.0} fore {lFore * 100:0.0} | R upper {rUpper * 100:0.0} fore {rFore * 100:0.0} cm ({where})";
        }
        static readonly Dictionary<MatchHeroLook, HeroClearanceProxy> proxies = new Dictionary<MatchHeroLook, HeroClearanceProxy>();
        public static HeroClearanceProxy ProxyOf(MatchHeroLook look)
        {
            if (!look) return null;
            if (!proxies.TryGetValue(look, out var p) || p == null) { p = new HeroClearanceProxy(look); proxies[look] = p; lookOf[p] = look; }
            return p != null && p.Ready ? p : null;
        }
        /// HAIR AS SOFT (Adnan 12-02): the head is solved against the scalp; the hair volume (a garment layer of the head proxy) may be pressed
        /// up to HairSoft before it counts (an arm beside a big curl is not an arm through the head).
        public static float HairSoft = float.TryParse(System.Environment.GetEnvironmentVariable("GOLF_HAIR_SOFT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hs) ? hs : .04f;
        /// Both arms' centre lines against the head alone: the deepest point under the scalp, and the deepest point inside the hair volume (m).
        public static void HeadDepths(MatchHeroLook look, out float scalp, out float hair)
        {
            scalp = hair = -1; var proxy = ProxyOf(look); if (proxy == null) return;
            foreach (bool left in new[] { true, false })
            {
                var ua = look.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = look.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hd = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); if (!ua || !la || !hd) continue;
                for (int i = 0; i <= 16; i++)
                {
                    float t = i / 16f; var p = t < .5f ? Vector3.Lerp(ua.position, la.position, Mathf.Lerp(.45f, 1, t * 2)) : Vector3.Lerp(la.position, hd.position, (t - .5f) * 2);
                    foreach (var c in proxy.capsules)
                    {
                        if (c == null || c.part != HeroClearanceProxy.Part.Head) continue;
                        scalp = Mathf.Max(scalp, CapDepth(proxy, c, p, out _)); hair = Mathf.Max(hair, HeroClearanceProxy.Depth(c, p, true, out _));
                    }
                }
            }
        }
        public static float CapDepth(HeroClearanceProxy.Capsule c, Vector3 p, out Vector3 push)
        {
            if (c.part != HeroClearanceProxy.Part.Head) return HeroClearanceProxy.Depth(c, p, true, out push);
            float scalp = HeroClearanceProxy.Depth(c, p, false, out var pushScalp), hair = HeroClearanceProxy.Depth(c, p, true, out var pushHair) - HairSoft;
            if (scalp >= hair) { push = pushScalp; return scalp; } push = pushHair; return hair;
        }
        /// SOFT HAIR 12-03: with GolfSoftHair on a hero (its hair yields to the arms), the head counts only inside the skull too (proxy AND skull sphere).
        static readonly Dictionary<HeroClearanceProxy, MatchHeroLook> lookOf = new Dictionary<HeroClearanceProxy, MatchHeroLook>();
        public static float CapDepth(HeroClearanceProxy proxy, HeroClearanceProxy.Capsule c, Vector3 p, out Vector3 push)
        {
            float d = CapDepth(c, p, out push);
            if (c.part != HeroClearanceProxy.Part.Head || proxy == null || !lookOf.TryGetValue(proxy, out var look) || !look || !GolfSoftHair.Active.TryGetValue(look, out var soft) || !soft) return d;
            soft.Skull(out var centre, out float radius); var off = p - centre; float skull = radius - off.magnitude;
            if (skull < d) { d = skull; push = off.sqrMagnitude > 1e-10f ? off.normalized : push; }
            return d;
        }
        /// The face's forward in the head bone's space (bind pose), for GolfSoftHair.
        public static bool FaceForward(MatchHeroLook look, Transform head, out Vector3 local) => FaceLocal(look, head, out local);
        static bool IsBody(HeroClearanceProxy.Capsule c) => c != null && (c.part == HeroClearanceProxy.Part.Torso || c.part == HeroClearanceProxy.Part.Pelvis || c.part == HeroClearanceProxy.Part.Neck || c.part == HeroClearanceProxy.Part.Head);
        /// CLUB ACROSS THE FACE: how close the shaft passes in front of the face (m): the distance from a point 10 cm in front of the face to the
        /// shaft segment, when that closest shaft point is in front of the face plane; +inf when the shaft is behind the head / beside it.
        public static float ClubFace(MatchHeroLook look, Vector3 a, Vector3 b)
        {
            var hb = look ? look.Bone(HumanBodyBones.Head) : null; if (!hb || !FaceLocal(look, hb, out var faceLocal)) return float.PositiveInfinity;
            var head = hb.position; var fwd = hb.rotation * faceLocal; var p = head + fwd * .10f;
            var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); var q = a + ab * t;
            if (Vector3.Dot(q - head, fwd) < .02f) return float.PositiveInfinity;
            return Vector3.Distance(p, q);
        }
        /// The face's forward in the head bone's space, from the body's bind pose (heel -> toe = the model's front at bind; hips -> head = up).
        static readonly Dictionary<Transform, Vector3> faceCache = new Dictionary<Transform, Vector3>();
        static bool FaceLocal(MatchHeroLook look, Transform head, out Vector3 local)
        {
            if (faceCache.TryGetValue(head, out local)) return true;
            SkinnedMeshRenderer smr = null;
            foreach (var s in look.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!s.sharedMesh || s.bones == null) continue;
                int i = System.Array.IndexOf(s.bones, head); if (i < 0 || i >= s.sharedMesh.bindposes.Length) continue;
                smr = s; if (s == look.body) break;
            }
            if (!smr) return false;
            var bp = smr.sharedMesh.bindposes; var bones = smr.bones;
            Matrix4x4? Bind(Transform b) { if (!b) return null; int i = System.Array.IndexOf(bones, b); return i >= 0 && i < bp.Length ? bp[i].inverse : (Matrix4x4?)null; }
            Vector3 P(Matrix4x4 m) => m.GetColumn(3);
            var hbm = Bind(head).Value;
            Vector3 up = smr.transform.InverseTransformDirection(look.transform.up);
            var hips = Bind(look.Bone(HumanBodyBones.Hips)); if (hips.HasValue) up = (P(hbm) - P(hips.Value)).normalized;
            Vector3 fwd = smr.transform.InverseTransformDirection(look.transform.forward);
            var lf = Bind(look.Bone(HumanBodyBones.LeftFoot)); var lt = Bind(look.Bone(HumanBodyBones.LeftToes)); var rf = Bind(look.Bone(HumanBodyBones.RightFoot)); var rt = Bind(look.Bone(HumanBodyBones.RightToes));
            if (lf.HasValue && lt.HasValue && rf.HasValue && rt.HasValue) { var toe = Vector3.ProjectOnPlane((P(lt.Value) - P(lf.Value)) + (P(rt.Value) - P(rf.Value)), up); if (toe.sqrMagnitude > 1e-8f) fwd = toe.normalized; }
            fwd = Vector3.ProjectOnPlane(fwd, up).normalized;
            var rb = Quaternion.LookRotation(hbm.GetColumn(2), hbm.GetColumn(1));
            local = (Quaternion.Inverse(rb) * fwd).normalized; faceCache[head] = local; return true;
        }
        /// The deepest body depth (m, > 0 inside) of one world point.
        public static float BodyDepth(HeroClearanceProxy proxy, Vector3 p)
        {
            float worst = -1;
            foreach (var c in proxy.capsules) { if (!IsBody(c)) continue; float d = CapDepth(proxy, c, p, out _); if (d > worst) worst = d; }
            return worst;
        }
        /// Deepest centre-line point of the segment a -> b (from share t0 of the way) inside the body.
        public static float Segment(HeroClearanceProxy proxy, Vector3 a, Vector3 b, float t0, out string where)
        {
            float worst = -1; where = "";
            for (int i = 0; i <= 8; i++)
            {
                var p = Vector3.Lerp(a, b, Mathf.Lerp(t0, 1, i / 8f));
                foreach (var c in proxy.capsules)
                {
                    if (!IsBody(c)) continue;
                    float d = CapDepth(proxy, c, p, out _);
                    if (d > worst) { worst = d; where = c.name; }
                }
            }
            return worst;
        }
        public static Result Measure(MatchHeroLook look)
        {
            var r = new Result { lUpper = -1, lFore = -1, rUpper = -1, rFore = -1, where = "" };
            var proxy = ProxyOf(look); if (proxy == null) return r;
            proxy.Refresh();
            string w, best = ""; float worst = -1;
            foreach (bool left in new[] { true, false })
            {
                var ua = look.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var la = look.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hd = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (!ua || !la || !hd) continue;
                float up = Segment(proxy, ua.position, la.position, .45f, out w); if (up > worst) { worst = up; best = (left ? "L upper>" : "R upper>") + w; }
                float fo = Segment(proxy, la.position, hd.position, 0, out w); if (fo > worst) { worst = fo; best = (left ? "L fore>" : "R fore>") + w; }
                if (left) { r.lUpper = up; r.lFore = fo; } else { r.rUpper = up; r.rFore = fo; }
            }
            r.where = best; return r;
        }
    }
}
