using System.Collections.Generic;
using UnityEngine;
using GolfArcade.Tennis;

namespace GolfArcade.Game
{
    /// SOFT HAIR 12-03 (Adnan, via coordinator: "make the hair YIELD instead of the arm dodging"). On the Hero1130 bodies the hair is welded
    /// into the body mesh (one island with the head), so the clearance proxy's head is the hair's outside. In golf this keeps the body drawing
    /// a copy of its mesh in which the hair vertices inside either arm (bone line + arm radius + 1 cm, smooth 2 cm falloff) are pushed out
    /// around it, the way real curls part around a forearm; and the arm clearance then measures the head against the SKULL (GolfArmProbe).
    /// Hair = head-skinned vertices (> .6, as GolfSwingClearance's head sphere) farther than SkullRadius from the skull centre, which sits
    /// SkullBack behind the front-most head vertex (the nose tip) along the face's forward. Heroes with little hair out there get nothing.
    /// The copy is only drawn while an arm is in the hair; otherwise the body's own mesh is back. GOLF_SOFT_HAIR=0: off.
    [DefaultExecutionOrder(1190)]
    public sealed class GolfSoftHair : MonoBehaviour
    {
        static readonly string[] Heroes = (System.Environment.GetEnvironmentVariable("GOLF_SOFT_HAIR_HEROES") ?? "hispanic_female").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries);
        public static bool Off => System.Environment.GetEnvironmentVariable("GOLF_SOFT_HAIR") == "0";
        const float SkullBack = .10f, SkullRadius = .115f, Falloff = .02f, Margin = .01f;
        const int MinHairVertices = 300; const float MinReach = .20f, Cell = .03f;
        MatchHeroLook look; SkinnedMeshRenderer body; Transform head;
        Mesh source, copy; Vector3[] baseVerts, work; int[] hair; Vector3[] hairLocal; Matrix4x4 headToMesh;
        Vector3 skullCentre; float hairReach; bool drawn;
        public int HairCount => hair == null ? 0 : hair.Length;
        public float LastMs { get; private set; }
        public int LastMoved { get; private set; }
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(); readonly List<int> movedNow = new List<int>(), movedLast = new List<int>(); readonly HashSet<int> seen = new HashSet<int>(), movedSet = new HashSet<int>();
        static long Key(Vector3 p) => Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
        static long Key(int x, int y, int z) => ((long)(x + 512) << 20) | ((long)(y + 512) << 10) | (long)(z + 512);
        public static readonly Dictionary<MatchHeroLook, GolfSoftHair> Active = new Dictionary<MatchHeroLook, GolfSoftHair>();

        public static GolfSoftHair Attach(MatchHeroLook look)
        {
            if (Off || !look || !look.body) return null;
            // 12-03 ON by default for hispanic_female (driver 88->5 frames, 7-iron 63->0, wedge ->0); GOLF_SOFT_HAIR_HEROES= (empty) turns it off (proof: proof2/golf_softhair_*)
            var name = look.body.sharedMesh ? look.body.sharedMesh.name : ""; bool listed = false;
            foreach (var id in Heroes) if (name.Contains("Hero1130_" + id.Trim() + "_")) listed = true;
            if (!listed) return null;
            var h = look.GetComponent<GolfSoftHair>() ?? look.gameObject.AddComponent<GolfSoftHair>();
            h.look = look; if (!h.Build()) { Destroy(h); return null; }
            Active[look] = h; return h;
        }

        bool Build()
        {
            body = look.body; head = look.Bone(HumanBodyBones.Head); source = body ? body.sharedMesh : null;
            if (!head || !source || !source.isReadable) return false;
            int hi = System.Array.IndexOf(body.bones, head); if (hi < 0 || hi >= source.bindposes.Length) return false;
            if (!GolfArmProbe.FaceForward(look, head, out var face)) return false;
            var bind = source.bindposes[hi]; headToMesh = bind.inverse;
            var v = source.vertices; var w = source.boneWeights;
            var heads = new List<int>(); var local = new List<Vector3>(); float front = float.NegativeInfinity; Vector3 nose = Vector3.zero;
            for (int i = 0; i < v.Length; i++)
            {
                var bw = w[i]; float hw = (bw.boneIndex0 == hi ? bw.weight0 : 0) + (bw.boneIndex1 == hi ? bw.weight1 : 0) + (bw.boneIndex2 == hi ? bw.weight2 : 0) + (bw.boneIndex3 == hi ? bw.weight3 : 0);
                if (hw <= .6f) continue;
                var p = bind.MultiplyPoint3x4(v[i]); heads.Add(i); local.Add(p);
                float f = Vector3.Dot(p, face); if (f > front) { front = f; nose = p; }
            }
            if (heads.Count == 0) return false;
            skullCentre = nose - face * SkullBack;
            var hs = new List<int>(); var hl = new List<Vector3>(); hairReach = 0;
            for (int k = 0; k < heads.Count; k++)
            {
                float d = Vector3.Distance(local[k], skullCentre);
                if (d <= SkullRadius) continue;
                hs.Add(heads[k]); hl.Add(local[k]); hairReach = Mathf.Max(hairReach, d);
            }
            Debug.Log($"[SoftHair] {source.name}: {heads.Count} head vertices, {hs.Count} hair beyond {SkullRadius * 100:0} cm of the skull centre (reach {hairReach * 100:0} cm)");
            if (hs.Count < MinHairVertices || hairReach < MinReach) return false;   // (short hair: nothing to yield)
            hair = hs.ToArray(); hairLocal = hl.ToArray(); baseVerts = v; work = (Vector3[])v.Clone();
            // a 3 cm grid of the hair (head space) so a frame visits only the cells near the arms
            grid.Clear();
            for (int k = 0; k < hairLocal.Length; k++) { var key = Key(hairLocal[k]); if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>(); l.Add(k); }
            if (copy) Destroy(copy);
            copy = Instantiate(source); copy.name = source.name + " (soft hair)"; copy.hideFlags = HideFlags.DontSave; copy.MarkDynamic();   // (made here, not on first contact: no spike)
            return true;
        }

        /// The skull, in world space (centre, radius), for the arm clearance (GolfArmProbe.CapDepth).
        public void Skull(out Vector3 centre, out float radius)
        {
            centre = head.TransformPoint(skullCentre); radius = SkullRadius * Mathf.Abs(head.lossyScale.x);
        }

        void LateUpdate()
        {
            if (!look || !body || !head || hair == null) return;
            // a new mesh from another system (outfit cut, visor hair): start again from it
            if (body.sharedMesh != source && body.sharedMesh != copy) { Restore(); if (!Build()) { enabled = false; return; } }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            float s = Mathf.Max(1e-4f, Mathf.Abs(head.lossyScale.x));
            float R = (GolfArmProbe.ArmRadius + Margin) / s, F = Falloff / s, reach = hairReach + R + F;
            // both arms' bone lines (upper arm from .3 of the way out, forearm to the wrist) in head space
            var segs = new List<(Vector3 a, Vector3 b)>(4);
            foreach (bool left in new[] { true, false })
            {
                var ua = look.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = look.Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hd = look.Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); if (!ua || !la || !hd) continue;
                Vector3 S = head.InverseTransformPoint(Vector3.Lerp(ua.position, la.position, .3f)), E = head.InverseTransformPoint(la.position), W = head.InverseTransformPoint(hd.position);
                if (SegDist(skullCentre, S, E, out _) < reach) segs.Add((S, E));
                if (SegDist(skullCentre, E, W, out _) < reach) segs.Add((E, W));
            }
            int moved = 0; movedNow.Clear(); movedSet.Clear(); seen.Clear();
            foreach (var (a, b) in segs)
            {
                var lo = Vector3.Min(a, b) - Vector3.one * (R + F); var hi = Vector3.Max(a, b) + Vector3.one * (R + F);
                int x0 = Mathf.FloorToInt(lo.x / Cell), y0 = Mathf.FloorToInt(lo.y / Cell), z0 = Mathf.FloorToInt(lo.z / Cell), x1 = Mathf.FloorToInt(hi.x / Cell), y1 = Mathf.FloorToInt(hi.y / Cell), z1 = Mathf.FloorToInt(hi.z / Cell);
                for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++)
                    if (grid.TryGetValue(Key(x, y, z), out var list)) foreach (int k in list) seen.Add(k);
            }
            foreach (int k in seen)
            {
                var p = hairLocal[k]; var q = p;
                foreach (var (a, b) in segs)
                {
                    float d = SegDist(q, a, b, out var c); if (d >= R + F) continue;
                    // C1 ease onto the capsule: untouched at R + F, on R and beyond for the deepest
                    float to = d <= R - F ? R : d + (R + F - d) * (R + F - d) / (4 * F);
                    var dir = d > 1e-6f ? (q - c) / d : (q - skullCentre).normalized;
                    q = c + dir * to;
                }
                if ((q - p).sqrMagnitude > 1e-10f) { int i = hair[k]; work[i] = baseVerts[i] + headToMesh.MultiplyVector(q - p); movedNow.Add(i); movedSet.Add(i); moved++; }
            }
            // last frame's moved vertices that are free again go home
            foreach (int i in movedLast) if (!movedSet.Contains(i)) work[i] = baseVerts[i];
            movedLast.Clear(); movedLast.AddRange(movedNow);
            if (moved > 0)
            {
                copy.SetVertices(work, 0, work.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices | UnityEngine.Rendering.MeshUpdateFlags.DontNotifyMeshUsers);
                if (!drawn) { body.sharedMesh = copy; drawn = true; }
            }
            else if (drawn) Restore();
            LastMoved = moved; LastMs = (float)sw.Elapsed.TotalMilliseconds;
        }

        void Restore()
        {
            if (drawn && body && body.sharedMesh == copy) body.sharedMesh = source;
            drawn = false;
            if (work != null) foreach (int i in movedLast) work[i] = baseVerts[i];
            movedLast.Clear();
        }

        static float SegDist(Vector3 p, Vector3 a, Vector3 b, out Vector3 closest)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
            closest = a + ab * t; return Vector3.Distance(p, closest);
        }

        void OnDestroy() { Restore(); if (look) Active.Remove(look); if (copy) Destroy(copy); }
    }
}
