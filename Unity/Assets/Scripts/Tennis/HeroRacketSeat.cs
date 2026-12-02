using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// Bald-base pass 2 (2026-10-12): how the racket sits in the hand, so the fingers can close round the handle with the thumb over it.
    ///
    /// The clips key Hand_Racket and Racket_Classic (and the racket's parts) every frame, so the seat is not a transform: the racket's own
    /// meshes (frame, grip, butt cap, strings, collider) move by Offset inside Racket_Classic, and the string-bed centre the gameplay uses
    /// (MatchHeroLook.stringCentreLocal, read by HeroTennisDriver's contact model) moves with them. The visible racket stays the gameplay
    /// racket; the hand, arm, swings and their timing are untouched. Offsets are racket-local metres, before the 1.3x match scale.
    public static class HeroRacketSeat
    {
        /// RACKET GRIP 2026-11-12: her seat moved 12 mm (z .005 -> .017): her palm rests on the handle without sinking in and her thumb reaches
        /// it (seat sweep, work/anim-review-1112). His is unchanged: with the finger wrap able to open, his fingers close round the handle where it is.
        public static Vector3 Offset(bool female) => female ? new Vector3(-.005f, 0, .017f) : new Vector3(.015f, 0, -.015f);
        static readonly Dictionary<(Mesh, Vector3), Mesh> cache = new();

        /// SEAT FROM THE PALM (11-24, Adnan: "they are just never holding the thing in their hands and gripping with their fingers"): the fixed
        /// offsets above were tuned on the old palms; with the remade hands the handle sat beside the palm, out of the fingers' reach. The seat
        /// is now measured on the hand the hero really has: the palm's surface (the palm-side fifth of the skin weighted to the right hand,
        /// between the wrist and the knuckles) in the hand's own space, and the racket moved across its handle until the handle's axis runs a
        /// handle radius (+1 mm) off that surface, i.e. resting in the palm. Only a translation: the racket's angle in the hand, the swings and
        /// the string bed the gameplay uses (moved with it) are unchanged. HERO_RACKET_SEAT=fixed (Editor) uses the old offsets.
        static Vector3? PalmSeat(MatchHeroLook hero)
        {
#if UNITY_EDITOR
            if (System.Environment.GetEnvironmentVariable("HERO_RACKET_SEAT") == "fixed") return null;
#endif
            var body = hero.body; var mesh = body ? body.sharedMesh : null; if (!mesh || !mesh.isReadable) return null;
            var bones = body.bones; var bind = mesh.bindposes; var hand = hero.Bone(HumanBodyBones.RightHand); if (!hand) return null;
            int Ix(string n) => System.Array.FindIndex(bones, b => b && b.name == n);
            int ih = Ix("RightHand"), ii = Ix("RightIndexProximal"), im = Ix("RightMiddleProximal"), il = Ix("RightLittleProximal");
            if (ih < 0 || ii < 0 || im < 0 || il < 0 || ih >= bind.Length) return null;
            Vector3 J(int b) => bind[ih].MultiplyPoint3x4(bind[b].inverse.GetColumn(3));   // a joint, in the hand bone's own space
            Vector3 w0 = J(ih), mid = J(im); var axis = (mid - w0).normalized; var across = Vector3.ProjectOnPlane(J(ii) - J(il), axis).normalized;
            var palmN = Vector3.Cross(axis, across).normalized; float plen = (mid - w0).magnitude, span = Vector3.Dot(J(ii) - J(il), across);
            // 11-24 (grip pass): which side is the palm is read from the hand itself, not from the cross product's handedness (that put the
            // handle on the BACK of the hand, out of the fingers' reach): fingers only bend toward the palm, so the bound (relaxed) middle and
            // ring fingers' end joints sit on the palm side of the knuckle line.
            float side = 0;
            {
                foreach (var f in new[] { "RightMiddleDistal", "RightRingDistal", "RightIndexDistal" }) { int k = Ix(f); if (k >= 0 && k < bind.Length) side += Vector3.Dot(J(k) - J(im), palmN); }
                if (side < 0) palmN = -palmN;
            }
            var pts = new List<Vector3>(); var v = mesh.vertices; var w = mesh.boneWeights;
            for (int i = 0; i < v.Length && i < w.Length; i++)
            {
                var bw = w[i]; float hw = (bw.boneIndex0 == ih ? bw.weight0 : 0) + (bw.boneIndex1 == ih ? bw.weight1 : 0) + (bw.boneIndex2 == ih ? bw.weight2 : 0) + (bw.boneIndex3 == ih ? bw.weight3 : 0);
                if (hw < .5f) continue; var p = bind[ih].MultiplyPoint3x4(v[i]); float a = Vector3.Dot(p - w0, axis) / plen;
                if (a < .3f || a > .85f) continue; float c = Vector3.Dot(p - (w0 + mid) * .5f, across); if (Mathf.Abs(c) > span * .55f) continue;
                pts.Add(p);
            }
            if (pts.Count < 20) return null;
            pts.Sort((x, y) => Vector3.Dot(y, palmN).CompareTo(Vector3.Dot(x, palmN)));
            var surf = Vector3.zero; int n = Mathf.Max(5, pts.Count / 5); for (int i = 0; i < n; i++) surf += pts[i]; surf /= n;
            // the handle as it hangs in the hand now (its clip-keyed place under the hand), in the hand bone's space
            var grip = hero.racketGrip; var toHand = hand.worldToLocalMatrix * grip.localToWorldMatrix;
            float radius = .0173f; var centre = Vector2.zero;
            foreach (var filter in grip.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name != "Grip" || !filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                var toGrip = grip.worldToLocalMatrix * filter.transform.localToWorldMatrix; var q = new List<Vector3>(); foreach (var x in filter.sharedMesh.vertices) q.Add(toGrip.MultiplyPoint3x4(x));
                if (q.Count == 0) break; foreach (var x in q) centre += new Vector2(x.x, x.z); centre /= q.Count;
                var sizes = new List<float>(); foreach (var x in q) sizes.Add((new Vector2(x.x, x.z) - centre).magnitude); sizes.Sort(); radius = sizes[(int)(sizes.Count * .95f)]; break;
            }
            var o = toHand.MultiplyPoint3x4(new Vector3(centre.x, 0, centre.y)); var hAxis = toHand.MultiplyVector(Vector3.up).normalized; float r = radius * toHand.MultiplyVector(Vector3.right).magnitude;
            var goal = surf + palmN * (r + .001f);
            // HERO GRIPS 12-01: the new heroes' palm-side "top fifth" is the thumb pad, so the handle sat in the thumb's root and the fingers
            // closed into a fist beside it (wrap log: every finger at its limit, untouched; thumb 6-13 mm inside). The handle goes across
            // the root of the fingers instead, a handle radius off the palm skin there (HeroGripSeat.Pocket), where the fingers close on it.
            if (hero.IsHero1130 && HeroGripSeat.On && HeroGripSeat.Of(body, false) is { } seat)
            {
                goal = seat.Pocket(HeroGripSeat.RacketA, HeroGripSeat.RacketC) + seat.normal * (r + HeroGripSeat.RacketClear);
                // and no palm skin more than 1.5 mm inside the handle (the heel and the thumb pad stand prouder than the pocket)
                for (int it = 0; it < 4; it++)
                {
                    float pen = 0; foreach (var q in seat.palm) pen = Mathf.Max(pen, r - Vector3.ProjectOnPlane(q - goal, hAxis).magnitude);
                    if (pen <= .0015f) break; goal += seat.normal * (pen - .0015f);
                }
                Debug.Log($"[HeroRacketSeat] {(hero.female ? "female" : "male")} 12-01 seat: pocket a {HeroGripSeat.RacketA:0.00} c {HeroGripSeat.RacketC:0.00}, handle {Vector3.Angle(hAxis, seat.across):0} deg to the knuckle line, {Vector3.Angle(hAxis, seat.normal):0} deg to the palm normal");
            }
            var t = Vector3.ProjectOnPlane(goal - o, hAxis);
            var local = toHand.inverse.MultiplyVector(t);
            Debug.Log($"[HeroRacketSeat] {(hero.female ? "female" : "male")}: palm seat moves the handle {t.magnitude * 1000:0} mm (palm side {side * 1000:0.0} mm, normal {palmN.ToString("F2")}) (racket-local {local.x:0.000},{local.y:0.000},{local.z:0.000})");
            return local;
        }

        public static void Apply(MatchHeroLook hero)
        {
            if (!hero || hero.golfKit || !hero.racketGrip) return;
            var offset = PalmSeat(hero) ?? Offset(hero.female);
            if (offset.sqrMagnitude < 1e-12f) return;
            bool frameMoved = false;
            foreach (var filter in hero.racketGrip.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh; if (!mesh || !mesh.isReadable) continue;
                // the offset in this part's own space (its transform under the racket is keyed constant by the clips)
                var local = filter.transform.InverseTransformVector(hero.racketGrip.TransformVector(offset));
                var key = (mesh, new Vector3(Mathf.Round(local.x * 1e5f), Mathf.Round(local.y * 1e5f), Mathf.Round(local.z * 1e5f)));
                if (!cache.TryGetValue(key, out var seated) || !seated)
                {
                    seated = Object.Instantiate(mesh); seated.name = mesh.name + " (seated)"; seated.hideFlags = HideFlags.DontSave;
                    var v = mesh.vertices; for (int i = 0; i < v.Length; i++) v[i] += local;
                    seated.vertices = v; seated.RecalculateBounds(); cache[key] = seated;
                }
                filter.sharedMesh = seated; if (filter.transform == hero.racketGrip) frameMoved = true;
                if (filter.TryGetComponent<MeshCollider>(out var collider) && collider.sharedMesh == mesh) collider.sharedMesh = seated;
            }
            if (frameMoved) hero.stringCentreLocal += offset;   // only if the strings really moved: visible racket = gameplay racket
        }
    }
}
