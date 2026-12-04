using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Game
{
    /// PEPPERMINT PARTY (12-03, tennis): a frozen Christmas rope trailing the ball. A real tube (not a camera-facing ribbon):
    /// red, white and evergreen strands twisted together, rimed with frost, laid behind the ball on the hitter's side of the net only.
    ///   trail  : a short length (MaxLength) right behind the ball, its head on the ball, thickening out of its tail
    ///   sealed : the ball crosses the net plane (or comes back off the tape): the rope ends exactly there, frozen, for Hold
    ///   retract: the tail zips up into the net end, the rope shattering into ice as it goes, and it is gone
    /// Looks only: no collider, nothing reads it.
    public sealed class FrozenRope : MonoBehaviour
    {
        public const float MaxLength = 4.6f, Hold = .18f, Retract = 9f, MaxGrow = 2.5f;
        const int Sides = 10; const float Step = .06f, Taper = .35f;

        Transform ball; float radius, netZ, side, born, sealedAt = -1, tail, speed, shardAcc;
        Action<Vector3, Vector3> glint; Action<Vector3, Vector3, float> shatter;
        readonly List<Vector3> pts = new List<Vector3>(); readonly List<float> along = new List<float>();
        Mesh mesh; Vector3 prevBall;
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>(); readonly List<int> tri = new List<int>();
        readonly List<Vector3> ring = new List<Vector3>(); readonly List<float> ringS = new List<float>();

        public bool Sealed => sealedAt >= 0;

        /// A rope after `ball`, `radius` thick, on the side of the net (z = `netZ`) where `sideSign` (the hitter's z sign) points.
        /// `glint(pos, dir)` sparkles along it; `shatter(pos, dir, size)` bursts ice where it breaks up.
        public static FrozenRope Spawn(Transform parent, Transform ball, float radius, float netZ, float sideSign, Material mat,
            Action<Vector3, Vector3> glint, Action<Vector3, Vector3, float> shatter)
        {
            var go = new GameObject("Frozen rope"); go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            var r = go.AddComponent<FrozenRope>();
            r.ball = ball; r.radius = radius; r.netZ = netZ; r.side = Mathf.Sign(sideSign == 0 ? -1 : sideSign); r.born = Time.time;
            r.glint = glint; r.shatter = shatter;
            r.mesh = new Mesh { name = "Frozen rope" }; r.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = r.mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (ball) { r.Add(ball.position); r.prevBall = ball.position; }
            return r;
        }

        /// Ends the rope where it is (the rival struck it back first, the point ended).
        public void Seal() { if (!Sealed) { sealedAt = Time.time; ball = null; } }

        float Length => along.Count == 0 ? 0 : along[along.Count - 1];

        void Add(Vector3 p)
        {
            along.Add(pts.Count == 0 ? 0 : along[along.Count - 1] + (p - pts[pts.Count - 1]).magnitude);
            pts.Add(p);
        }

        void LateUpdate()
        {
            float now = Time.time, dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3? head = null;
            if (!Sealed)
            {
                if (!ball || !ball.gameObject.activeInHierarchy || now - born > MaxGrow) Seal();
                else
                {
                    var p = ball.position; var last = pts[pts.Count - 1];
                    speed = Mathf.Lerp(speed, (p - prevBall).magnitude / dt, .5f); prevBall = p;
                    if (side * (p.z - netZ) <= 0)
                    {
                        // over the net: finish exactly on the net plane and freeze there
                        float t = Mathf.Abs(last.z - p.z) > 1e-5f ? (netZ - last.z) / (p.z - last.z) : 1;
                        Add(Vector3.Lerp(last, p, Mathf.Clamp01(t))); Seal();
                    }
                    else if (pts.Count > 2 && side * (p.z - last.z) > .03f) Seal();   // back off the tape toward the hitter
                    else
                    {
                        if ((p - last).sqrMagnitude > Step * Step)
                        {
                            int k = Mathf.Min(12, Mathf.CeilToInt((p - last).magnitude / Step));
                            for (int i = 1; i <= k; i++) Add(Vector3.Lerp(last, p, i / (float)k));
                            if (glint != null && Length - tail > .3f) for (int i = 0; i < Mathf.Min(k, 4); i++)
                            {
                                var q = At(Mathf.Lerp(tail, Length, UnityEngine.Random.value), out var dir);
                                glint(q + UnityEngine.Random.onUnitSphere * radius * 1.1f, dir);
                            }
                        }
                        else head = p;   // the head always sits on the ball
                        tail = Mathf.Max(tail, Length - MaxLength);
                    }
                }
            }
            if (Sealed && now - sealedAt > Hold)
            {
                // the tail zips up into the net end, breaking into ice as it goes
                float before = tail;
                tail = Mathf.Min(Length, tail + Retract * dt);   // a steady zip (a serve crosses the court in a few frames)
                shardAcc += tail - before;
                while (shardAcc > .16f && shatter != null) { shardAcc -= .16f; var q = At(tail, out var dir); shatter(q, dir, radius); }
                if (tail >= Length - .02f)
                {
                    if (shatter != null && pts.Count > 0) { var q = At(Length, out var dir); shatter(q, dir, radius * 1.5f); }
                    Destroy(gameObject); return;
                }
            }
            Trim();
            Build(head);
        }

        /// Drops the points behind the tail (keeping the one just before it).
        void Trim()
        {
            int drop = 0; while (drop + 1 < pts.Count - 1 && along[drop + 1] < tail) drop++;
            if (drop > 0) { pts.RemoveRange(0, drop); along.RemoveRange(0, drop); }
        }

        Vector3 At(float s, out Vector3 dir)
        {
            dir = Vector3.forward;
            if (pts.Count == 1) return pts[0];
            int i = 1; while (i < pts.Count - 1 && along[i] < s) i++;
            float seg = Mathf.Max(1e-5f, along[i] - along[i - 1]);
            dir = (pts[i] - pts[i - 1]) / seg;
            return Vector3.Lerp(pts[i - 1], pts[i], Mathf.Clamp01((s - along[i - 1]) / seg));
        }

        /// The tube from the tail to the head: rings on a parallel-transported frame, thickening out of the tail, round at the head.
        /// UV u runs around ×1, v along in twist pitches (absolute, so the twist does not crawl as the tail moves).
        void Build(Vector3? head)
        {
            mesh.Clear();
            ring.Clear(); ringS.Clear();
            ring.Add(At(tail, out _)); ringS.Add(tail);
            for (int i = 0; i < pts.Count; i++) if (along[i] > tail + .005f) { ring.Add(pts[i]); ringS.Add(along[i]); }
            if (head.HasValue && (head.Value - ring[ring.Count - 1]).sqrMagnitude > 1e-6f) { ringS.Add(ringS[ringS.Count - 1] + (head.Value - ring[ring.Count - 1]).magnitude); ring.Add(head.Value); }
            if (ring.Count < 2) return;
            v.Clear(); n.Clear(); uv.Clear(); tri.Clear();
            float end = ringS[ringS.Count - 1], pitch = radius * 7f;
            Vector3 t0 = (ring[1] - ring[0]).normalized; if (t0.sqrMagnitude < 1e-8f) t0 = Vector3.forward;
            Vector3 normal = Vector3.Cross(t0, Mathf.Abs(t0.y) < .9f ? Vector3.up : Vector3.right).normalized;
            for (int i = 0; i < ring.Count; i++)
            {
                Vector3 t = i == 0 ? t0 : i == ring.Count - 1 ? (ring[i] - ring[i - 1]).normalized : (ring[i + 1] - ring[i - 1]).normalized;
                if (t.sqrMagnitude < 1e-8f) t = t0;
                normal = Vector3.ProjectOnPlane(normal, t); if (normal.sqrMagnitude < 1e-8f) normal = Vector3.Cross(t, Vector3.up); normal.Normalize();
                var bin = Vector3.Cross(t, normal);
                float s = ringS[i];
                float r = radius * Smooth(Mathf.Clamp01((s - tail) / Taper)) * Mathf.Sqrt(Mathf.Clamp01((end - s) / (radius * 1.2f) + .15f));
                for (int k = 0; k <= Sides; k++)
                {
                    float a = k / (float)Sides * Mathf.PI * 2;
                    var dir = normal * Mathf.Cos(a) + bin * Mathf.Sin(a);
                    v.Add(ring[i] + dir * r); n.Add(dir); uv.Add(new Vector2(k / (float)Sides, s / pitch));
                }
            }
            int row = Sides + 1;
            for (int i = 0; i < ring.Count - 1; i++)
                for (int k = 0; k < Sides; k++)
                {
                    int a = i * row + k, b = a + 1, c = a + row + 1, d = a + row;
                    tri.Add(a); tri.Add(d); tri.Add(c); tri.Add(a); tri.Add(c); tri.Add(b);
                }
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
        }

        static float Smooth(float x) => x * x * (3 - 2 * x);
    }
}
