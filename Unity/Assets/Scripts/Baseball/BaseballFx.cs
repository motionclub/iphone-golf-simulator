using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The arcade's effects (PLAN_Baseball.md §10), built from plain meshes and unlit colours so nothing needs a particle shader in the
    /// build: sparks off the bat, fireworks over the scoreboard, confetti for a win, and the swing's swoosh and the super pitches' and
    /// swings' fire on the trails. A small pool of bits, each flying, falling and shrinking on game time (they slow with the play).
    public sealed class BaseballFx : MonoBehaviour
    {
        struct Bit { public Transform T; public Renderer R; public MeshFilter F; public Vector3 V, Spin; public float Age, Life, Size, Drag, Gravity; public bool Live; }
        readonly List<Bit> bits = new List<Bit>();
        readonly Dictionary<int, Material> mats = new Dictionary<int, Material>();
        Mesh cube, sphere;
        const int Pool = 220;
        int next;

        public static readonly Color Spark = new Color(1f, .93f, .62f), Fire = new Color(1f, .45f, .08f), Gold = new Color(1f, .80f, .22f);
        public static readonly Color[] Party = { new Color(1f, .32f, .30f), new Color(.30f, .66f, 1f), new Color(1f, .84f, .25f), new Color(.42f, .90f, .50f), new Color(.85f, .45f, 1f), Color.white };

        public static BaseballFx Create(Transform parent)
        {
            var go = new GameObject("BaseballFx"); go.transform.SetParent(parent, false);
            var fx = go.AddComponent<BaseballFx>();
            fx.cube = BaseballArt.Primitive(PrimitiveType.Cube); fx.sphere = BaseballArt.Primitive(PrimitiveType.Sphere);
            return fx;
        }

        Material Mat(Color c)
        {
            int key = (Mathf.RoundToInt(c.r * 31) << 10) | (Mathf.RoundToInt(c.g * 31) << 5) | Mathf.RoundToInt(c.b * 31);
            if (!mats.TryGetValue(key, out var m) || !m) mats[key] = m = BaseballArt.Unlit(c);
            return m;
        }

        int Take()
        {
            if (bits.Count < Pool)
            {
                var go = new GameObject("Bit", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                var r = go.GetComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                bits.Add(new Bit { T = go.transform, R = r, F = go.GetComponent<MeshFilter>() });
                return bits.Count - 1;
            }
            int i = next; next = (next + 1) % Pool;
            return i;
        }

        void Emit(Vector3 at, Vector3 v, Color c, float size, float life, float gravity, float drag, bool round)
        {
            int i = Take(); var b = bits[i];
            b.T.gameObject.SetActive(true);
            b.F.sharedMesh = round ? sphere : cube;
            b.R.sharedMaterial = Mat(c);
            b.T.position = at; b.T.localScale = Vector3.one * size; b.T.rotation = Random.rotation;
            b.V = v; b.Spin = Random.insideUnitSphere * 720; b.Age = 0; b.Life = life; b.Size = size; b.Gravity = gravity; b.Drag = drag; b.Live = true;
            bits[i] = b;
        }

        /// Sparks off the bat at contact: `power` 0..1 (a super swing: big and on fire).
        public void Contact(Vector3 at, Vector3 toward, float power, bool super)
        {
            int n = Mathf.RoundToInt(Mathf.Lerp(10, 28, power)) + (super ? 22 : 0);
            for (int k = 0; k < n; k++)
            {
                var dir = (toward.normalized * .8f + Random.insideUnitSphere).normalized;
                float sp = Random.Range(3f, 9f) * (.6f + power) * (super ? 1.4f : 1);
                Emit(at, dir * sp, super && k % 2 == 0 ? Fire : Spark, Random.Range(.022f, .045f) * (super ? 1.5f : 1), Random.Range(.25f, .55f), 4, 2.5f, true);
            }
            // the shockwave off the bat (two for a super swing)
            var cam = Camera.main; var face = cam ? cam.transform.forward : Vector3.forward;
            Shockwave(at, face, super ? Fire : Color.white, .6f + 1.0f * power, .3f);
            if (super) Shockwave(at, face, Gold, 1.8f, .45f);
        }

        /// A firework: a shell bursting at `at` in one colour (and a few of another).
        public void Firework(Vector3 at, int seed)
        {
            var r = new System.Random(seed);
            var c1 = Party[r.Next(Party.Length)]; var c2 = Party[r.Next(Party.Length)];
            for (int k = 0; k < 46; k++)
            {
                var dir = Random.onUnitSphere; dir.y = Mathf.Abs(dir.y) * .8f + .1f;
                Emit(at, dir * Random.Range(15f, 23f), k % 5 == 0 ? c2 : c1, Random.Range(.8f, 1.3f), Random.Range(1.2f, 1.8f), 3.5f, 1.4f, true);
            }
            var cam = Camera.main; Shockwave(at, cam ? cam.transform.forward : Vector3.forward, c1, 26, .6f);
        }

        /// Confetti over a spot (the winners on the mound).
        public void Confetti(Vector3 at, int count)
        {
            for (int k = 0; k < count; k++)
            {
                var v = new Vector3(Random.Range(-3f, 3f), Random.Range(4f, 8f), Random.Range(-3f, 3f));
                Emit(at + Random.insideUnitSphere * 2, v, Party[k % Party.Length], Random.Range(.06f, .11f), Random.Range(2.2f, 3.2f), 2.2f, 2.8f, false);
            }
        }

        /// A puff of dirt or grass (a dive landing, a slide).
        public void Dust(Vector3 at, Color c)
        {
            for (int k = 0; k < 14; k++)
                Emit(at + Vector3.up * .05f, new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(.6f, 2f), Random.Range(-1.6f, 1.6f)), c, Random.Range(.08f, .16f), Random.Range(.4f, .8f), 3, 3, true);
        }

        /// Embers off a super pitch or a super-hit ball as it flies.
        public void Ember(Vector3 at, Color c)
        {
            Emit(at + Random.insideUnitSphere * .05f, Random.insideUnitSphere * .8f + Vector3.up * .3f, c, Random.Range(.03f, .06f), Random.Range(.25f, .45f), 0, 1, false);
        }

        // ---------------------------------------------------------------- shockwaves: a ring flying out from a point, facing the camera
        struct Wave { public Transform T; public Mesh M; public Color C; public float Age, Life, Size; public bool Live, Flat; }
        readonly List<Wave> waves = new List<Wave>();
        static Material waveMat;

        static Mesh RingMesh()
        {
            const int n = 48; var m = new Mesh { name = "Shockwave" };
            var v = new Vector3[n * 2]; var tri = new List<int>();
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n; var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                v[i * 2] = d * .78f; v[i * 2 + 1] = d;
                int a0 = i * 2, a1 = i * 2 + 1, b0 = (i + 1) % n * 2, b1 = (i + 1) % n * 2 + 1;
                tri.AddRange(new[] { a0, a1, b1, a0, b1, b0, a0, b1, a1, a0, b0, b1 });   // both faces
            }
            m.vertices = v; m.colors = new Color[n * 2]; m.SetTriangles(tri, 0); m.RecalculateBounds();
            return m;
        }

        /// A ring from `at` growing to `size` metres across over `life` seconds (game time), fading as it goes.
        public void Shockwave(Vector3 at, Vector3 facing, Color c, float size, float life) => Wave_(at, facing, c, size, life, false);
        /// A ring spreading flat on the ground (the star-power aura round a hero with a super move ready).
        public void GroundRing(Vector3 at, Color c, float size, float life) => Wave_(at + Vector3.up * .03f, Vector3.down, c, size, life, true);

        void Wave_(Vector3 at, Vector3 facing, Color c, float size, float life, bool flat)
        {
            int i = waves.FindIndex(w => !w.Live);
            if (i < 0)
            {
                if (waves.Count >= 12) i = 0;
                else
                {
                    var go = new GameObject("Wave", typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(transform, false);
                    var r = go.GetComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    if (!waveMat) waveMat = BaseballArt.Glow();
                    r.sharedMaterial = waveMat;
                    var mesh = RingMesh(); go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    waves.Add(new Wave { T = go.transform, M = mesh });
                    i = waves.Count - 1;
                }
            }
            var wv = waves[i];
            wv.T.gameObject.SetActive(true); wv.T.position = at; wv.T.rotation = Quaternion.LookRotation(facing);
            wv.C = c; wv.Age = 0; wv.Life = life; wv.Size = size; wv.Live = true; wv.Flat = flat;
            waves[i] = wv; PaintWave(wv, 0);
        }

        static void PaintWave(in Wave w, float k)
        {
            float a = (1 - k) * (1 - k);
            var cols = new Color[w.M.vertexCount];
            for (int j = 0; j < cols.Length; j++) cols[j] = new Color(w.C.r, w.C.g, w.C.b, j % 2 == 0 ? a * .35f : a);
            w.M.colors = cols;
            float s = w.Size * .5f * (.15f + .85f * (1 - (1 - k) * (1 - k) * (1 - k)));
            w.T.localScale = Vector3.one * s;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < waves.Count; i++)
            {
                var w = waves[i]; if (!w.Live) continue;
                w.Age += dt; float k = w.Age / w.Life;
                if (k >= 1) { w.Live = false; w.T.gameObject.SetActive(false); waves[i] = w; continue; }
                PaintWave(w, k); waves[i] = w;
                var cam = Camera.main; if (cam && !w.Flat) w.T.rotation = Quaternion.LookRotation(cam.transform.forward);   // always square to the camera
            }
            for (int i = 0; i < bits.Count; i++)
            {
                var b = bits[i]; if (!b.Live) continue;
                b.Age += dt;
                if (b.Age >= b.Life) { b.Live = false; b.T.gameObject.SetActive(false); bits[i] = b; continue; }
                b.V += Vector3.down * b.Gravity * dt; b.V *= Mathf.Max(0, 1 - b.Drag * dt);
                b.T.position += b.V * dt;
                b.T.rotation = Quaternion.Euler(b.Spin * dt) * b.T.rotation;
                float k = b.Age / b.Life;
                b.T.localScale = Vector3.one * b.Size * (k < .7f ? 1 : 1 - (k - .7f) / .3f);
                bits[i] = b;
            }
        }

        // ---------------------------------------------------------------- trails
        /// The swing's swoosh off the bat's barrel (white; gold when charged; fire for a super swing).
        public static TrailRenderer SwingTrail(Transform bat)
        {
            var tip = new GameObject("Swoosh"); tip.transform.SetParent(bat, false);
            tip.transform.localPosition = new Vector3(0, 0, BaseballArt.BatLength * .9f);
            var t = tip.AddComponent<TrailRenderer>();
            t.time = .12f; t.minVertexDistance = .03f;
            t.widthCurve = new AnimationCurve(new Keyframe(0, .08f), new Keyframe(1, 0));
            t.material = BaseballArt.Glow();
            Tint(t, Color.white, .08f);
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; t.emitting = false;
            return t;
        }

        /// A trail's colour (faded out along its length: a streak, not a blade) and its width at the head.
        public static void Tint(TrailRenderer t, Color c, float width)
        {
            if (!t) return;
            t.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                alphaKeys = new[] { new GradientAlphaKey(.6f, 0), new GradientAlphaKey(.25f, .4f), new GradientAlphaKey(0, 1) },
            };
            t.widthCurve = new AnimationCurve(new Keyframe(0, width), new Keyframe(1, 0));
        }

        /// The ball's trail colour for a pitch (a super pitch's own colour) or a batted ball (fire off a super swing).
        public static Color TrailColour(in BaseballPitch.Thrown p) => !p.super ? Color.white : p.Type switch
        {
            PitchType.Fastball => Fire,
            PitchType.Curveball => new Color(.35f, .75f, 1f),
            PitchType.Slider => new Color(.85f, .40f, 1f),
            _ => new Color(.45f, 1f, .55f),
        };
    }
}
