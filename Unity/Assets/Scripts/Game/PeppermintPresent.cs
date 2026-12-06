using System;
using UnityEngine;

namespace GolfArcade.Game
{
    /// PEPPERMINT PARTY (12-03): a wrapped present that pops up out of the ground, trembles, and blows apart. Red snowflake paper, a
    /// mint-and-gold ribbon, a bow. Its beats:
    ///   pop     (0 .. Pop):            rises out of the ground with an elastic overshoot, squashing as it lands
    ///   tremble (Pop .. Boom):         wobbles harder and harder, the lid rattling and lifting, light leaking from the seam
    ///   boom    (Boom):                `burst` is called (FrostbiteFx throws the candy, confetti, flash and shake); the lid rockets up
    ///                                  spinning, the four sides fly out and tumble, the floor stays
    ///   debris  (Boom .. Boom + Rest): the pieces fall, bounce on the ground and settle, then shrink away
    /// Looks only (no colliders, no physics bodies): it never touches the ball, a pin or the score.
    public sealed class PeppermintPresent : MonoBehaviour
    {
        public const float Pop = .34f, Boom = .95f, Rest = 2.4f;
        float size, born, ground, tempo = 1, boomAt; Action<Vector3, float> burst; bool boomed;
        Transform body, lid, bowT; readonly Transform[] sides = new Transform[4];
        readonly Vector3[] vel = new Vector3[6], spin = new Vector3[6]; readonly Transform[] parts = new Transform[6];

        /// A present `size` metres across standing on the ground at `at`, facing `facing` (horizontal). `burst(centre, size)` fires at the boom.
        /// `tempo` > 1 hurries the pop and the tremble (golf: the game cuts to the next shot soon after the ball stops).
        public static PeppermintPresent Spawn(Transform parent, Vector3 at, float size, Vector3 facing, Action<Vector3, float> burst, float tempo = 1)
        {
            var go = new GameObject("Peppermint present");
            go.transform.SetParent(parent, false);
            facing.y = 0; if (facing.sqrMagnitude < 1e-4f) facing = Vector3.forward;
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.normalized) * Quaternion.Euler(0, 20, 0));
            var p = go.AddComponent<PeppermintPresent>();
            p.size = size; p.born = Time.time; p.ground = at.y; p.burst = burst; p.tempo = Mathf.Max(.25f, tempo);
            p.Build();
            return p;
        }

        static Material side, top, ribbon;
        Transform Piece(string name, Mesh mesh, Material mat, Transform parent)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return g.transform;
        }

        /// The present's paper, lid and bow (two 256 px drawn textures, three meshes, three materials) made now, at match load, so
        /// the frame a strike spawns it on only puts seven renderers together (12-04 lag fix).
        public static void Preload()
        {
            if (!side) side = CandyFxKit.Candy("Present paper side", CandyFxKit.PaperSide(), .7f, .1f);
            if (!top) top = CandyFxKit.Candy("Present paper lid", CandyFxKit.PaperLid(), .7f, .1f);
            if (!ribbon) ribbon = CandyFxKit.Candy("Present ribbon", null, .9f, .15f);
            CandyFxKit.Panel(); CandyFxKit.Lid(); CandyFxKit.Bow();
        }
        public static Material SideMaterial { get { Preload(); return side; } }

        void Build()
        {
            Preload();
            body = new GameObject("Body").transform; body.SetParent(transform, false); body.localScale = Vector3.one * size;
            var floor = Piece("Floor", CandyFxKit.Panel(), side, body); floor.localPosition = new Vector3(0, .03f, 0); floor.localRotation = Quaternion.Euler(90, 0, 0);
            parts[0] = floor;
            for (int i = 0; i < 4; i++)
            {
                var q = Quaternion.Euler(0, i * 90, 0);
                var s = Piece("Side " + i, CandyFxKit.Panel(), side, body);
                s.localRotation = q; s.localPosition = q * new Vector3(0, .5f, .47f);
                sides[i] = s; parts[1 + i] = s;
            }
            lid = Piece("Lid", CandyFxKit.Lid(), top, body); lid.localPosition = new Vector3(0, .9f, 0); parts[5] = lid;
            bowT = Piece("Bow", CandyFxKit.Bow(), ribbon, lid); bowT.localPosition = new Vector3(0, .2f, 0); bowT.localScale = Vector3.one * .9f;
            foreach (var r in bowT.GetComponentsInChildren<MeshRenderer>()) { var b = new MaterialPropertyBlock(); b.SetColor("_Color", CandyFxKit.Mint); r.SetPropertyBlock(b); }
            body.localScale = Vector3.zero;
        }

        static float Elastic(float x) => x >= 1 ? 1 : 1 - Mathf.Pow(2, -9 * x) * Mathf.Cos(x * Mathf.PI * 2.6f);

        void Update()
        {
            float t = (Time.time - born) * tempo;
            if (!boomed)
            {
                // the pop: up out of the ground, an elastic overshoot, squashing on the way in
                float u = Mathf.Clamp01(t / Pop), e = Elastic(u);
                float squash = 1 + .22f * Mathf.Sin(Mathf.Clamp01(t / (Pop * 1.4f)) * Mathf.PI * 2) * (1 - Mathf.Clamp01(t / (Pop * 1.6f)));
                // the tremble: faster and harder until the boom, the lid rattling up on its seam
                float w = Mathf.Clamp01((t - Pop) / (Boom - Pop));
                float shake = w * w * .07f;
                float s = size * e;
                body.localScale = new Vector3(s / Mathf.Sqrt(squash), s * squash, s / Mathf.Sqrt(squash)) * (1 + w * .1f);
                body.localPosition = new Vector3(Mathf.Sin(t * 61) * shake * size * .4f, 0, Mathf.Cos(t * 53) * shake * size * .4f);
                body.localRotation = Quaternion.Euler(Mathf.Sin(t * 47) * shake * 60, Mathf.Sin(t * 29) * shake * 40, Mathf.Cos(t * 41) * shake * 60);
                lid.localPosition = new Vector3(0, .9f + w * w * (.05f + .04f * Mathf.Abs(Mathf.Sin(t * 70))), 0);
                lid.localRotation = Quaternion.Euler(Mathf.Sin(t * 83) * w * 9, 0, Mathf.Cos(t * 77) * w * 9);
                if (t >= Boom) Explode();
                return;
            }
            float dt = Time.deltaTime, g = 9.81f * Mathf.Max(1, size);
            float tb = Time.time - boomAt;
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i]; if (!p) continue;
                if (i == 0) continue;   // the floor stays
                vel[i] += Vector3.down * g * dt;
                p.position += vel[i] * dt;
                p.rotation = Quaternion.Euler(spin[i] * dt) * p.rotation;
                float floorY = ground + size * .03f;
                if (p.position.y < floorY && vel[i].y < 0)
                {
                    p.position = new Vector3(p.position.x, floorY, p.position.z);
                    vel[i] = new Vector3(vel[i].x * .55f, -vel[i].y * .32f, vel[i].z * .55f); spin[i] *= .5f;
                }
            }
            float gone = Mathf.Clamp01((tb - (Rest - .45f)) / .45f);
            if (gone > 0) foreach (var p in parts) if (p) p.localScale = Vector3.one * (1 - gone) * (p == parts[0] || p.parent == body ? 1 : size);
            if (tb >= Rest) Destroy(gameObject);
        }

        void Explode()
        {
            boomed = true; boomAt = Time.time;
            body.localScale = Vector3.one * size; body.localPosition = Vector3.zero; body.localRotation = Quaternion.identity;
            var centre = transform.position + Vector3.up * size * .55f;
            // the flying pieces leave the body for the world, keeping their place and their size
            for (int i = 1; i < parts.Length; i++)
            {
                var p = parts[i]; var at = p.position; var rot = p.rotation;
                p.SetParent(transform, true); p.SetPositionAndRotation(at, rot); p.localScale = Vector3.one * size;
                var outDir = Vector3.ProjectOnPlane(at - transform.position, Vector3.up).normalized;
                if (i == 5) { vel[i] = (Vector3.up * 7.5f + UnityEngine.Random.insideUnitSphere * 1.2f) * Mathf.Sqrt(size) * 1.25f; spin[i] = new Vector3(UnityEngine.Random.Range(-500, 500), UnityEngine.Random.Range(-720, 720), UnityEngine.Random.Range(-500, 500)); }
                else { vel[i] = (outDir * UnityEngine.Random.Range(3.2f, 4.6f) + Vector3.up * UnityEngine.Random.Range(2.6f, 4f)) * Mathf.Sqrt(size) * 1.2f; spin[i] = Vector3.Cross(Vector3.up, outDir) * UnityEngine.Random.Range(300, 620) + UnityEngine.Random.insideUnitSphere * 120; }
            }
            burst?.Invoke(centre, size);
        }
    }
}
