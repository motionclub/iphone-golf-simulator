using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// HER FINGER SKELETON (2026-11-23, Adnan: "make them look somewhat real"). Her rig's knuckles sit only 56-59 % as far apart as his while
    /// her finger bones are 90-106 % of his length, and her two thumbs differ (right thumb bone 1.34x his, left 0.93x): any hand that bends
    /// on those joints is long, thin and spread like a spider's. Her clips key every finger bone's position only as the bind value (two equal
    /// keys), so the joints can be moved without fighting any motion:
    ///   - her four knuckles spread from the middle finger's across the palm (KnuckleSpread), each finger moving whole;
    ///   - each finger's middle and end joints brought in (FingerLength);
    ///   - the right thumb's joints placed where the left's are, in the hand's own frame (wrist forward, across toward the thumb, palm).
    /// Prepare gives the body mesh matching bind poses (and moves her own finger skin with them); the component re-places the joints every
    /// frame right after the animation, before every hand layer. Female only, and only with her rebuilt forearm + hand (HeroArmTransplant).
    /// FEMALE_FINGER_RIG=0 (Editor) switches it off.
    [DefaultExecutionOrder(-500)]
    public sealed class HeroFingerRig : MonoBehaviour
    {
        public static float KnuckleSpread = 1.4f, FingerLength = .92f;
        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };
        static readonly string[] Segs = { "Proximal", "Intermediate", "Distal" };

        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                if (float.TryParse(Environment.GetEnvironmentVariable("FEMALE_KNUCKLE_SPREAD"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k)) KnuckleSpread = k;
                if (float.TryParse(Environment.GetEnvironmentVariable("FEMALE_FINGER_LENGTH"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var l)) FingerLength = l;
                return Environment.GetEnvironmentVariable("FEMALE_FINGER_RIG") != "0" && HeroArmTransplant.Enabled;
#else
                return true;
#endif
            }
        }

        /// Per mesh: the bone (palette index) -> its new bind head (mesh space), and the result mesh.
        static readonly Dictionary<Mesh, (Mesh made, Dictionary<string, Vector3> heads)> cache = new Dictionary<Mesh, (Mesh, Dictionary<string, Vector3>)>();

        public static Mesh Prepare(SkinnedMeshRenderer body, bool female)
        {
            var src = body ? body.sharedMesh : null;
            if (!female || !Enabled || !src || !src.isReadable || src.name.Contains("(finger rig)")) return src;
            if (cache.TryGetValue(src, out var c) && c.made) return c.made;
            var bones = body.bones; var bind = src.bindposes;
            var index = new Dictionary<string, int>(); for (int i = 0; i < bones.Length; i++) if (bones[i] && !index.ContainsKey(bones[i].name)) index[bones[i].name] = i;
            bool Has(string n) => index.TryGetValue(n, out var i) && i < bind.Length;
            Vector3 H(string n) => bind[index[n]].inverse.GetColumn(3);
            var heads = new Dictionary<string, Vector3>();
            foreach (var side in new[] { "Left", "Right" })
            {
                string Hd = side + "Hand"; if (!Has(Hd) || !Has(side + "MiddleProximal") || !Has(side + "IndexProximal") || !Has(side + "LittleProximal")) continue;
                Vector3 w = H(Hd), mid = H(side + "MiddleProximal");
                var axis = (mid - w).normalized; var across = Vector3.ProjectOnPlane(H(side + "IndexProximal") - H(side + "LittleProximal"), axis).normalized;
                foreach (var f in Fingers)
                {
                    string p = side + f + "Proximal"; if (!Has(p)) continue;
                    var d = H(p) - mid; var shift = across * (Vector3.Dot(d, across) * (KnuckleSpread - 1));
                    var head = H(p) + shift; heads[p] = head;
                    var prev = H(p);
                    for (int j = 1; j < 3; j++)
                    {
                        string b = side + f + Segs[j]; if (!Has(b)) break;
                        var hb = H(b); head = head + (hb - prev) * FingerLength; heads[b] = head; prev = hb;
                    }
                }
            }
            // the right thumb where the left's is, in each hand's own frame
            Matrix4x4? Frame(string side)
            {
                if (!Has(side + "Hand") || !Has(side + "MiddleProximal") || !Has(side + "IndexProximal") || !Has(side + "LittleProximal")) return null;
                Vector3 w = H(side + "Hand"); var axis = (H(side + "MiddleProximal") - w).normalized;
                var across = Vector3.ProjectOnPlane(H(side + "IndexProximal") - H(side + "LittleProximal"), axis).normalized; var palm = Vector3.Cross(axis, across);
                var m = Matrix4x4.identity; m.SetColumn(0, axis); m.SetColumn(1, across); m.SetColumn(2, palm); m.SetColumn(3, new Vector4(w.x, w.y, w.z, 1)); return m;
            }
            var fl = Frame("Left"); var fr = Frame("Right");
            if (fl.HasValue && fr.HasValue)
            {
                float scale = (H("RightMiddleProximal") - H("RightHand")).magnitude / Mathf.Max(1e-5f, (H("LeftMiddleProximal") - H("LeftHand")).magnitude);
                foreach (var sg in Segs)
                {
                    string l = "LeftThumb" + sg, r = "RightThumb" + sg; if (!Has(l) || !Has(r)) continue;
                    var local = fl.Value.inverse.MultiplyPoint3x4(H(l));
                    local.z = -local.z;   // (the palm axis is axis x across: it flips between the hands; forward and toward-the-thumb do not)
                    heads[r] = fr.Value.MultiplyPoint3x4(local * scale);
                }
            }
            if (heads.Count == 0) return src;
            var made = Instantiate(src); made.name = src.name + " (finger rig)"; made.hideFlags = HideFlags.DontSave;
            var nb = (Matrix4x4[])bind.Clone(); var delta = new Dictionary<int, Vector3>();
            foreach (var kv in heads) { int i = index[kv.Key]; var d = kv.Value - H(kv.Key); delta[i] = d; nb[i] = bind[i] * Matrix4x4.Translate(-d); }
            made.bindposes = nb;
            // her own finger skin moves with its joints (it is replaced by the rebuilt hand, but stays consistent if that is off)
            var v = src.vertices; var bw = src.boneWeights;
            if (bw.Length == v.Length)
                for (int k = 0; k < v.Length; k++)
                {
                    var x = bw[k]; Vector3 m = Vector3.zero;
                    if (x.weight0 > 0 && delta.TryGetValue(x.boneIndex0, out var d0)) m += d0 * x.weight0;
                    if (x.weight1 > 0 && delta.TryGetValue(x.boneIndex1, out var d1)) m += d1 * x.weight1;
                    if (x.weight2 > 0 && delta.TryGetValue(x.boneIndex2, out var d2)) m += d2 * x.weight2;
                    if (x.weight3 > 0 && delta.TryGetValue(x.boneIndex3, out var d3)) m += d3 * x.weight3;
                    v[k] += m;
                }
            made.vertices = v; made.RecalculateBounds();
            cache[src] = (made, heads);
            Debug.Log($"[HeroFingerRig] female: {heads.Count} finger joints moved (knuckles x{KnuckleSpread}, fingers x{FingerLength}, right thumb = left)");
            return made;
        }

        public MatchHeroLook look;
        readonly List<(Transform bone, Vector3 local)> place = new List<(Transform, Vector3)>();

        public static void Attach(MatchHeroLook look)
        {
            if (!look || !look.body || look.GetComponent<HeroFingerRig>()) return;   // (11-23: both heroes: the remade hands move the thumb joints too)
            var mesh = look.body.sharedMesh; if (!mesh || (!mesh.name.Contains("(finger rig)") && !mesh.name.Contains("(hand remake)"))) return;
            var rig = look.gameObject.AddComponent<HeroFingerRig>(); rig.look = look; rig.Build();
        }

        /// Each moved joint's local position under its parent at the new bind (bind[parent] maps mesh space to the parent's space).
        void Build()
        {
            place.Clear();
            var body = look.body; var mesh = body.sharedMesh; var bones = body.bones; var bind = mesh.bindposes;
            HashSet<string> moved = null;
            foreach (var kv in cache) if (kv.Value.made == mesh || mesh.name.StartsWith(kv.Value.made ? kv.Value.made.name : "\u0000")) { moved = new HashSet<string>(kv.Value.heads.Keys); break; }
            foreach (var kv in HeroHandRemake.Moved) if (mesh.name.StartsWith(kv.Key)) { moved ??= new HashSet<string>(); moved.UnionWith(kv.Value); }
            if (moved == null) return;
            for (int i = 0; i < bones.Length && i < bind.Length; i++)
            {
                var b = bones[i]; if (!b || !moved.Contains(b.name) || !b.parent) continue;
                int pi = Array.IndexOf(bones, b.parent); if (pi < 0 || pi >= bind.Length) continue;
                place.Add((b, bind[pi].MultiplyPoint3x4(bind[i].inverse.GetColumn(3))));
            }
        }

        void LateUpdate() => Place();
        void Place()
        {
            // (the list is only filled for joints the body mesh really moved)
            foreach (var (bone, local) in place) if (bone) bone.localPosition = local;
        }
        /// Right after a driver evaluates its clips (they key the old joint positions): HubHeroAnimator, GolferView, HeroTennisDriver.
        public static void Apply(MatchHeroLook look)
        {
            if (!look) return;
            var rig = look.GetComponent<HeroFingerRig>(); if (rig) rig.Place();
            var own = look.GetComponent<Hero1130Rest>(); if (own) own.Restore();   // BASIC HEROES 11-30: the new bodies' own joints
        }
    }
}
