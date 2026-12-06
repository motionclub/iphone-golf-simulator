using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Game
{
    /// FROSTBITE PEPPERMINT: what the candy cane gear does to the ball and the pins. Looks only: it reads positions the game already
    /// decided and never moves a ball or a pin, so flight, bounce, pinfall and scoring are untouched.
    /// PEPPERMINT PARTY (12-03 v2, Adnan: "make it higher quality + more dramatic, like maybe a present exploding, or golf being
    /// something different with the trail. lets get creative"):
    ///   golf:    contact: a flash, a frost ring and a spray of real 3D candy off the crook; flight: a candy-cane HELIX (a red and a
    ///            white candy strand twisting round the ball's path) shedding tumbling peppermints and sugar glints; landing: a wrapped
    ///            present pops out of the turf, trembles and BLOWS UP (lid rockets off, sides fly, a fountain of candy and confetti,
    ///            streamers, a shockwave) on a giant peppermint stamped on the grass
    ///   tennis:  the contact spray, a short helix after the ball, a peppermint stamped where it bounces with a candy pop
    ///   bowling: a peppermint ribbon down the lane; the first pin hit: a hit-stop (BowlingGame), a flash, a shockwave, a camera
    ///            shake and candy off the deck; touched pins frost over and burst into confetti and candy as they fall; a STRIKE: a
    ///            giant present rises out of the deck and explodes (a spare: a smaller one)
    /// One per scene (In), built from code: the candy meshes and the present (CandyFxKit, PeppermintPresent), the soft particle shader
    /// the game ships (ShotEffects.ParticleMaterial) and textures drawn here.
    public sealed class FrostbiteFx : MonoBehaviour
    {
        public const string Club = "party.candycane", Racket = "racket.candycane", BowlingBall = "bowl.candycane";
        static readonly Color Red = CandyFxKit.Red, White = new Color(.97f, .98f, 1f), Mint = new Color(.30f, .92f, .76f), Ice = CandyFxKit.Ice;
        static readonly Color[] Party = { CandyFxKit.Red, White, CandyFxKit.Mint, CandyFxKit.Gold, CandyFxKit.Pink, CandyFxKit.Red };

        static FrostbiteFx instance;
        public static FrostbiteFx In(Transform scene)
        {
            if (instance) return instance;
            var go = new GameObject("Frostbite FX");
            if (scene) go.transform.SetParent(scene, false);
            instance = go.AddComponent<FrostbiteFx>();
            instance.Build();
            return instance;
        }

        ParticleSystem sparkles, puffs, rings, shards, glows, canes, mints, wraps, confetti, streamers;
        Transform groundPlane;
        TrailRenderer ribbon, helixA, helixB;
        Transform follow; Func<float> width; Vector3 lastAt, followOffset; bool following, helix; float sparkleSpacing = .2f;
        Vector3 helixN; float helixTheta, shedAcc; Vector3 helixLast;
        readonly List<SplatMark> splats = new List<SplatMark>();
        sealed class SplatMark { public MeshRenderer r; public Material m; public float born, life, size; public bool on; public int kind; public Color tint; }
        const int FrostMark = 0, SwirlMark = 1, ShockMark = 2;

        // ------------------------------------------------------------------ candy

        /// Real 3D candy thrown from `at`: mini canes, peppermints and wrapped candies tumbling, bouncing on the ground at `groundY`.
        /// `dir` biases the throw (zero = all round), `speed` m/s, `scale` = a candy's size in metres.
        public void Candy(Vector3 at, Vector3 dir, int count, float speed, float scale, float groundY, float up = .6f)
        {
            groundPlane.position = new Vector3(at.x, groundY, at.z);
            for (int i = 0; i < count; i++)
            {
                var ps = (i % 5) switch { 0 => canes, 1 => mints, 2 => mints, _ => wraps };
                var v = (UnityEngine.Random.onUnitSphere * .8f + dir + Vector3.up * up).normalized * speed * UnityEngine.Random.Range(.45f, 1.1f);
                ps.Emit(new ParticleSystem.EmitParams
                {
                    position = at + UnityEngine.Random.insideUnitSphere * scale * .6f, velocity = v,
                    startSize = scale * (ps == canes ? 1.5f : ps == mints ? .85f : 1.05f) * UnityEngine.Random.Range(.8f, 1.2f),
                    startColor = ps == wraps ? Party[UnityEngine.Random.Range(0, Party.Length)] : Color.white,
                    rotation3D = new Vector3(UnityEngine.Random.Range(0, 360f), UnityEngine.Random.Range(0, 360f), UnityEngine.Random.Range(0, 360f)),
                    angularVelocity3D = UnityEngine.Random.insideUnitSphere * 720f,
                    startLifetime = UnityEngine.Random.Range(1.6f, 2.4f),
                }, 1);
            }
        }

        /// Confetti slips and curling streamers.
        public void Confetti(Vector3 at, int count, float speed, float scale, float groundY, int streamerCount = 0)
        {
            groundPlane.position = new Vector3(at.x, groundY, at.z);
            for (int i = 0; i < count; i++)
                confetti.Emit(new ParticleSystem.EmitParams
                {
                    position = at + UnityEngine.Random.insideUnitSphere * scale * 2, velocity = (UnityEngine.Random.onUnitSphere + Vector3.up * .9f).normalized * speed * UnityEngine.Random.Range(.4f, 1.15f),
                    startSize = scale * UnityEngine.Random.Range(.7f, 1.2f), startColor = Party[UnityEngine.Random.Range(0, Party.Length)],
                    rotation3D = new Vector3(UnityEngine.Random.Range(0, 360f), UnityEngine.Random.Range(0, 360f), UnityEngine.Random.Range(0, 360f)),
                    angularVelocity3D = UnityEngine.Random.insideUnitSphere * 900f, startLifetime = UnityEngine.Random.Range(1.8f, 3f),
                }, 1);
            for (int i = 0; i < streamerCount; i++)
                streamers.Emit(new ParticleSystem.EmitParams
                {
                    position = at + UnityEngine.Random.insideUnitSphere * scale, velocity = (UnityEngine.Random.onUnitSphere * .7f + Vector3.up).normalized * speed * UnityEngine.Random.Range(.7f, 1.25f),
                    startSize = scale * .55f, startColor = Party[i % Party.Length], startLifetime = UnityEngine.Random.Range(1.1f, 1.7f),
                }, 1);
        }

        /// A burst of light: a bright additive bloom and a ring.
        public void Flash(Vector3 at, float size, Color tint)
        {
            glows.Emit(new ParticleSystem.EmitParams { position = at, startSize = size, startColor = new Color(1, 1, 1, .95f), startLifetime = .22f }, 1);
            glows.Emit(new ParticleSystem.EmitParams { position = at, startSize = size * 1.8f, startColor = new Color(tint.r, tint.g, tint.b, .55f), startLifetime = .38f }, 1);
        }

        /// The camera kicks for a moment (the game's own camera; looks only).
        public static void Shake(float amount, float seconds) => CandyShake.Add(amount, seconds);

        // ------------------------------------------------------------------ contact

        /// The cane meets the ball at `at`: a flash, a frost ring, ice sparkles and a spray of candy along `forward`. `size` = about the
        /// ball's drawn size.
        public void Contact(Vector3 at, Vector3 forward, float size, float power = 1f, bool ring = true)
        {
            power = Mathf.Clamp(power, .4f, 1.6f);
            Flash(at, size * 7f * power, Mint);
            if (ring)   // (tennis: no circle round the ball)
            {
                rings.Emit(new ParticleSystem.EmitParams { position = at, startColor = new Color(Ice.r, Ice.g, Ice.b, .95f), startSize = size * 9f * power, startLifetime = .38f }, 1);
                rings.Emit(new ParticleSystem.EmitParams { position = at, startColor = new Color(Red.r, Red.g, Red.b, .8f), startSize = size * 5.5f * power, startLifetime = .3f }, 1);
            }
            int n = Mathf.RoundToInt(26 * power);
            for (int i = 0; i < n; i++)
            {
                var v = (UnityEngine.Random.onUnitSphere + forward.normalized * .6f).normalized * UnityEngine.Random.Range(1.2f, 4.2f) * size * 12f;
                sparkles.Emit(new ParticleSystem.EmitParams
                {
                    position = at, velocity = v, startSize = size * UnityEngine.Random.Range(.9f, 2.0f),
                    startColor = i % 4 == 0 ? Mint : White, startLifetime = UnityEngine.Random.Range(.35f, .7f), rotation = UnityEngine.Random.Range(0, 360f),
                }, 1);
            }
            Candy(at, forward.normalized * .9f, Mathf.RoundToInt(9 * power), size * 40f, size * 1.6f, at.y - 3f, .3f);
        }

        // ------------------------------------------------------------------ after the ball

        /// The trail follows `ball` until StopFollow. `ribbonWidth` is read every frame (golf: the drawn ball grows with distance),
        /// `seconds` = how long it trails. `flat`: a peppermint ribbon on the ground `under` below the ball's centre (bowling: the lane).
        /// `twist`: the candy-cane helix (golf, tennis): a red and a white candy strand twisting round the path, shedding peppermints.
        public void Follow(Transform ball, Func<float> ribbonWidth, float seconds, bool flat = false, float under = 0, bool twist = false)
        {
            follow = ball; width = ribbonWidth; following = ball; followOffset = Vector3.down * under; helix = twist && !flat;
            ribbon.alignment = flat ? LineAlignment.TransformZ : LineAlignment.View;
            ribbon.transform.rotation = flat ? Quaternion.LookRotation(Vector3.up, Vector3.forward) : Quaternion.identity;
            ribbon.Clear(); ribbon.time = seconds;
            foreach (var h in new[] { helixA, helixB }) { h.Clear(); h.time = seconds; h.emitting = false; }
            if (ball) { ribbon.transform.position = ball.position + followOffset; lastAt = helixLast = ball.position; }
            ribbon.emitting = following && !helix;
            helixN = Vector3.zero; helixTheta = 0; shedAcc = 0;
        }

        /// The ball is down or struck back: the trail stops growing and fades out behind it.
        public void StopFollow() { following = false; follow = null; ribbon.emitting = false; helixA.emitting = helixB.emitting = false; }

        void LateUpdate()
        {
            if (following && follow && follow.gameObject.activeInHierarchy)
            {
                var at = follow.position; float w = Mathf.Max(.02f, width != null ? width() : .1f);
                if (helix) Twist(at, w);
                else
                {
                    ribbon.transform.position = at + followOffset;
                    ribbon.widthMultiplier = w;
                    ribbon.textureScale = new Vector2(1f / (w * 3.2f), 1f);
                }
                float dist = (at - lastAt).magnitude; sparkleSpacing = w * 1.1f;
                int n = Mathf.Min(24, Mathf.FloorToInt(dist / sparkleSpacing));
                for (int i = 0; i < n; i++)
                {
                    var p = Vector3.Lerp(lastAt, at, (i + UnityEngine.Random.value) / Mathf.Max(1, n)) + UnityEngine.Random.insideUnitSphere * w * (helix ? 1.6f : .9f);
                    sparkles.Emit(new ParticleSystem.EmitParams
                    {
                        position = p, velocity = Vector3.down * w * .8f + UnityEngine.Random.insideUnitSphere * w * .5f,
                        startSize = w * UnityEngine.Random.Range(.55f, 1.15f), startColor = UnityEngine.Random.value < .2f ? Mint : White,
                        startLifetime = UnityEngine.Random.Range(.5f, 1.1f), rotation = UnityEngine.Random.Range(0, 360f),
                    }, 1);
                }
                if (n > 0) lastAt = at;
            }
            else if (following) StopFollow();
            WatchRest();
            float now = Time.time;
            foreach (var s in splats)
            {
                if (!s.on) continue;
                float age = (now - s.born) / s.life;
                if (age >= 1) { s.on = false; s.r.enabled = false; continue; }
                var c = s.tint;
                if (s.kind == ShockMark)
                {
                    s.r.transform.localScale = Vector3.one * s.size * 2 * Mathf.Lerp(.15f, 1f, 1 - (1 - age) * (1 - age));
                    c.a *= 1 - age;
                }
                else
                {
                    float grow = s.kind == SwirlMark ? Elastic(Mathf.Clamp01((now - s.born) / .3f)) : Mathf.SmoothStep(.25f, 1f, Mathf.Clamp01((now - s.born) / .14f));
                    s.r.transform.localScale = Vector3.one * s.size * 2 * grow;
                    c.a *= age < .65f ? 1 : 1 - (age - .65f) / .35f;
                }
                s.m.color = c;
            }
        }

        static float Elastic(float x) => x >= 1 ? 1 : 1 - Mathf.Pow(2, -9 * x) * Mathf.Cos(x * Mathf.PI * 2.4f);

        /// The helix: the two strands' points between last frame's ball and this one's, a full turn every `7 w` of travel, round a frame
        /// carried along the path (so the twist does not flip), each strand a candy tube; peppermints shed off the strands.
        void Twist(Vector3 at, float w)
        {
            var seg = at - helixLast; float len = seg.magnitude;
            float r = w * 1.05f, pitch = w * 8f;
            helixA.widthMultiplier = helixB.widthMultiplier = w * .5f;
            if (len < 1e-5f) return;
            var dir = seg / len;
            if (helixN == Vector3.zero || Mathf.Abs(Vector3.Dot(helixN, dir)) > .98f) helixN = Vector3.Cross(dir, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.Cross(dir, Vector3.up).normalized : Vector3.right;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / (pitch / 20f)), 1, 120);
            Vector3 pa = at, pb = at;
            for (int i = 1; i <= steps; i++)
            {
                var c = Vector3.Lerp(helixLast, at, i / (float)steps);
                helixN = Vector3.ProjectOnPlane(helixN, dir).normalized;
                var b2 = Vector3.Cross(dir, helixN);
                helixTheta += len / steps / pitch * Mathf.PI * 2;
                var o = (Mathf.Cos(helixTheta) * helixN + Mathf.Sin(helixTheta) * b2) * r;
                pa = c + o; pb = c - o;
                helixA.AddPosition(pa); helixB.AddPosition(pb);
                shedAcc += len / steps;
                if (shedAcc > pitch * .45f)
                {
                    shedAcc = 0;
                    var from = UnityEngine.Random.value < .5f ? pa : pb;
                    (UnityEngine.Random.value < .6f ? mints : wraps).Emit(new ParticleSystem.EmitParams
                    {
                        position = from, velocity = (from - c).normalized * w * 4f + Vector3.down * w * 2f,
                        startSize = w * UnityEngine.Random.Range(.9f, 1.4f), startColor = Party[UnityEngine.Random.Range(0, Party.Length)],
                        rotation3D = new Vector3(UnityEngine.Random.Range(0, 360f), UnityEngine.Random.Range(0, 360f), UnityEngine.Random.Range(0, 360f)),
                        angularVelocity3D = UnityEngine.Random.insideUnitSphere * 540f, startLifetime = UnityEngine.Random.Range(.9f, 1.4f),
                    }, 1);
                }
            }
            helixA.transform.position = pa; helixB.transform.position = pb;
            helixA.emitting = helixB.emitting = true;
            helixLast = at;
        }

        // ------------------------------------------------------------------ coming down

        SplatMark Mark(int kind, Vector3 at, float radius, float seconds, Color tint)
        {
            var s = splats.Find(x => !x.on);
            if (s == null)
            {
                var go = new GameObject("Candy mark"); go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = Quad();
                var r = go.AddComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                var m = new Material(ShotEffects.ParticleMaterial()) { name = "Candy mark" };
                r.sharedMaterial = m; s = new SplatMark { r = r, m = m }; splats.Add(s);
            }
            s.kind = kind; s.tint = tint;
            s.m.mainTexture = kind == SwirlMark ? CandyFxKit.Swirl() : kind == ShockMark ? RingTexture() : SplatTexture();
            s.on = true; s.r.enabled = true; s.born = Time.time; s.life = seconds; s.size = radius;
            s.r.transform.SetPositionAndRotation(at + Vector3.up * (.02f + .002f * splats.IndexOf(s)), Quaternion.Euler(90, UnityEngine.Random.Range(0, 360f), 0));
            s.r.transform.localScale = Vector3.zero;
            return s;
        }

        /// A frost splat on the ground at `at` (radius ~ a few drawn balls).
        public void Splat(Vector3 at, float radius, float seconds)
        {
            Mark(FrostMark, at, radius, seconds, White);
            for (int i = 0; i < 14; i++)
            {
                var dir = Quaternion.Euler(0, i * 360f / 14 + UnityEngine.Random.Range(-8f, 8f), 0) * Vector3.forward;
                shards.Emit(new ParticleSystem.EmitParams
                {
                    position = at + Vector3.up * radius * .05f, velocity = (dir * UnityEngine.Random.Range(1.2f, 2.6f) + Vector3.up * UnityEngine.Random.Range(1.5f, 3.2f)) * radius,
                    startSize = radius * UnityEngine.Random.Range(.12f, .22f), startColor = i % 3 == 0 ? Mint : Ice, startLifetime = UnityEngine.Random.Range(.4f, .7f),
                }, 1);
            }
        }

        /// A shockwave ring racing out over the ground.
        public void Shockwave(Vector3 at, float radius, Color tint) => Mark(ShockMark, at, radius, .55f, tint);

        /// Golf: the ball comes down at `at`: a giant peppermint stamped on the turf, a shockwave and a candy pop; then, where the ball
        /// comes to rest (`ball`, its centre `drop` above the ground; the camera looks there), a present pops up and explodes.
        /// `radius` ~ a few drawn balls (the present is about as big across).
        public void Land(Vector3 at, float radius, Vector3 facing, Transform ball = null, float drop = 0)
        {
            Mark(SwirlMark, at, radius * 1.15f, 3.4f, Color.white);
            Shockwave(at, radius * 2.2f, new Color(1, 1, 1, .9f));
            Candy(at + Vector3.up * radius * .1f, Vector3.zero, 10, radius * 3f, radius * .35f, at.y, 1.4f);
            if (!ball) { Present(at, radius * 1.1f, facing, 1f); return; }
            restBall = ball; restDrop = drop; restSize = radius * 1.1f; restFacing = facing; restLast = ball.position; restStill = 0; restSince = Time.time;
        }
        Transform restBall; float restDrop, restSize, restStill, restSince; Vector3 restFacing, restLast;
        void WatchRest()
        {
            if (!restBall) return;
            var p = restBall.position; float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            // as the roll dies away, or .45 s after landing at the latest (the game cuts to the next shot ~1 s after the ball stops)
            restStill = (p - restLast).magnitude / dt < 1.6f ? restStill + dt : 0; restLast = p;
            if (restStill > .05f || Time.time - restSince > .45f || !restBall.gameObject.activeInHierarchy)
            {
                var at = p - Vector3.up * restDrop; restBall = null;
                Present(at, restSize, restFacing, 1f, 3f);   // boom ~.32 s after the pop: on screen well before the cut
            }
        }

        /// Tennis: a frozen Christmas rope after `ball`, from the racket to the net (z = `netZ`) and no further; it hangs there frozen,
        /// then shatters into ice. `sideSign` = the sign of the hitter's z. The previous rope, if still growing, ends where it is.
        public FrozenRope Rope(Transform ball, float radius, float netZ, float sideSign)
        {
            if (rope && !rope.Sealed) rope.Seal();
            var mat = CandyFxKit.Candy("Frozen rope", CandyFxKit.RopeTile(), .95f, .22f);
            return rope = FrozenRope.Spawn(transform, ball, radius, netZ, sideSign, mat,
                (p, d) => sparkles.Emit(new ParticleSystem.EmitParams
                {
                    position = p, velocity = UnityEngine.Random.onUnitSphere * .25f + Vector3.up * .15f,
                    startSize = radius * UnityEngine.Random.Range(.8f, 1.7f), startColor = UnityEngine.Random.value < .3f ? Ice : White,
                    startLifetime = UnityEngine.Random.Range(.35f, .8f), rotation = UnityEngine.Random.Range(0, 360f),
                }, 1),
                (p, d, r) =>
                {
                    for (int i = 0; i < 5; i++)
                        shards.Emit(new ParticleSystem.EmitParams
                        {
                            position = p + UnityEngine.Random.insideUnitSphere * r,
                            velocity = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(.8f, 2.2f) + Vector3.up * 1.1f,
                            startSize = r * UnityEngine.Random.Range(.6f, 1.3f), startColor = i % 3 == 0 ? Ice : i % 3 == 1 ? White : CandyFxKit.Evergreen,
                            startLifetime = UnityEngine.Random.Range(.4f, .75f),
                        }, 1);
                    sparkles.Emit(new ParticleSystem.EmitParams { position = p, velocity = Vector3.up * .4f, startSize = r * 2.4f, startColor = White, startLifetime = .35f }, 1);
                });
        }
        FrozenRope rope;

        /// Tennis: the ball bounces at `at`: a peppermint stamped on the court and a little candy pop.
        public void Bounce(Vector3 at, float radius)
        {
            Mark(SwirlMark, at, radius, 1.7f, Color.white);
            Shockwave(at, radius * 2f, new Color(1, 1, 1, .8f));
            Candy(at + Vector3.up * .05f, Vector3.zero, 5, 2.4f, .06f, at.y, 1.6f);
        }

        /// A wrapped present `size` across at `at`: it pops up, trembles and explodes. `power` scales the blast.
        public PeppermintPresent Present(Vector3 at, float size, Vector3 facing, float power, float tempo = 1)
        {
            float groundY = at.y;
            return PeppermintPresent.Spawn(transform, at, size, facing, (c, s) =>
            {
                Flash(c, s * 4.5f * power, CandyFxKit.Gold);
                Shockwave(new Vector3(c.x, groundY, c.z), s * 3.2f * power, new Color(1f, .95f, .8f, .95f));
                Candy(c, Vector3.zero, Mathf.RoundToInt(70 * power), 6.5f * Mathf.Sqrt(s) * power, s * .16f, groundY, 1.3f);
                Confetti(c, Mathf.RoundToInt(220 * power), 6f * Mathf.Sqrt(s) * power, s * .07f, groundY, Mathf.RoundToInt(26 * power));
                for (int i = 0; i < 90 * power; i++)
                    sparkles.Emit(new ParticleSystem.EmitParams
                    {
                        position = c + UnityEngine.Random.insideUnitSphere * s * .3f,
                        velocity = (UnityEngine.Random.onUnitSphere + Vector3.up * .8f).normalized * UnityEngine.Random.Range(2f, 7f) * Mathf.Sqrt(s),
                        startSize = s * UnityEngine.Random.Range(.04f, .09f), startColor = i % 3 == 0 ? CandyFxKit.Gold : White, startLifetime = UnityEngine.Random.Range(.6f, 1.2f), rotation = UnityEngine.Random.Range(0, 360f),
                    }, 1);
                for (int i = 0; i < 14; i++)
                    puffs.Emit(new ParticleSystem.EmitParams
                    {
                        position = c + UnityEngine.Random.insideUnitSphere * s * .35f, velocity = Vector3.up * s * 1.2f + UnityEngine.Random.insideUnitSphere * s * 2f,
                        startSize = s * UnityEngine.Random.Range(.5f, .9f), startColor = new Color(1f, .97f, .95f, .5f), startLifetime = UnityEngine.Random.Range(.6f, 1.1f),
                    }, 1);
                Shake(.06f * power * Mathf.Clamp(s, .5f, 1.5f), .45f);
            }, tempo);
        }

        /// The shot or the point is over: the trail goes now (the marks fade on their own).
        /// Stops the trails and removes any present. `particles`: also wipe the candy still flying (golf's cut to the next address).
        public void Clear(bool particles = false)
        {
            StopFollow(); ribbon.Clear(); helixA.Clear(); helixB.Clear(); restBall = null;
            foreach (var p in GetComponentsInChildren<PeppermintPresent>(true)) Destroy(p.gameObject);   // (golf: no wrapping paper at the next address,
            if (particles) foreach (var ps in GetComponentsInChildren<ParticleSystem>(true)) ps.Clear(false);
            if (particles) foreach (var r in GetComponentsInChildren<FrozenRope>(true)) Destroy(r.gameObject);   //  which is where the ball stopped, nor candy)
        }

        // ------------------------------------------------------------------ bowling

        readonly Dictionary<GameObject, float> frosted = new Dictionary<GameObject, float>();
        readonly List<GameObject> frostedOrder = new List<GameObject>();
        // (12-04 lag fix: a pin's renderers are found once, when it frosts, and its colours are written only until the frost is full)
        readonly Dictionary<GameObject, Renderer[]> frostedRenderers = new Dictionary<GameObject, Renderer[]>();
        readonly HashSet<GameObject> frostedDone = new HashSet<GameObject>();
        MaterialPropertyBlock block;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), ColorId = Shader.PropertyToID("_Color"), EmissionId = Shader.PropertyToID("_EmissionColor");

        /// The ball meets the first pin at `at` on the lane at `laneY`: a flash, a shockwave over the deck, a kick and candy off the pins.
        public void BallHit(Vector3 at, float laneY)
        {
            Flash(at, 1.6f, Mint);
            Shockwave(new Vector3(at.x, laneY, at.z), 1.6f, new Color(.85f, 1f, .95f, .9f));
            Candy(at + Vector3.up * .15f, Vector3.forward * .4f, 18, 3.2f, .07f, laneY, 1.1f);
            Shake(.045f, .3f);
        }

        /// A pin the candy cane ball (or a pin it sent flying) touched: it frosts over in a quarter second, with a cold puff round its base.
        public void FrostPin(GameObject pin, Vector3 at)
        {
            if (!pin || frosted.ContainsKey(pin)) return;
            frosted[pin] = Time.time; frostedOrder.Add(pin);
            if (!frostedRenderers.ContainsKey(pin)) frostedRenderers[pin] = pin.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < 6; i++)
                puffs.Emit(new ParticleSystem.EmitParams
                {
                    position = at + UnityEngine.Random.insideUnitSphere * .06f, velocity = Vector3.up * .4f + UnityEngine.Random.insideUnitSphere * .3f,
                    startSize = UnityEngine.Random.Range(.12f, .2f), startColor = new Color(.9f, .97f, 1f, .6f), startLifetime = UnityEngine.Random.Range(.4f, .7f),
                }, 1);
            for (int i = 0; i < 6; i++)
                sparkles.Emit(new ParticleSystem.EmitParams
                {
                    position = at + UnityEngine.Random.insideUnitSphere * .08f, velocity = UnityEngine.Random.insideUnitSphere * .9f,
                    startSize = UnityEngine.Random.Range(.03f, .06f), startColor = White, startLifetime = UnityEngine.Random.Range(.3f, .6f),
                }, 1);
        }

        /// A frosted pin going down: it bursts into ice shards, confetti and candy. `laneY` = the deck's surface.
        public void Shatter(Vector3 at, Vector3 push, float laneY = float.NaN)
        {
            float gy = float.IsNaN(laneY) ? at.y - .2f : laneY;
            for (int i = 0; i < 12; i++)
                shards.Emit(new ParticleSystem.EmitParams
                {
                    position = at + UnityEngine.Random.insideUnitSphere * .07f,
                    velocity = push * .35f + UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(1f, 2.6f) + Vector3.up * 1.4f,
                    startSize = UnityEngine.Random.Range(.025f, .06f), startColor = i % 3 == 0 ? Mint : i % 3 == 1 ? White : Ice,
                    startLifetime = UnityEngine.Random.Range(.5f, .9f),
                }, 1);
            Confetti(at, 26, 2.6f, .035f, gy, 2);
            Candy(at, push.normalized * .3f, 4, 2.2f, .06f, gy, 1f);
        }

        /// A strike (or a spare, `size` smaller): a present rises out of the deck and explodes.
        public void StrikeBurst(Vector3 deck, float size = 1.05f, float power = 1.25f)
        {
            Present(deck, size, Vector3.back, power);
            for (int i = 0; i < 16; i++)
                puffs.Emit(new ParticleSystem.EmitParams
                {
                    position = deck + new Vector3(UnityEngine.Random.Range(-.5f, .5f), UnityEngine.Random.Range(.05f, .3f), UnityEngine.Random.Range(-.4f, .4f)),
                    velocity = Vector3.up * UnityEngine.Random.Range(.4f, 1.0f) + UnityEngine.Random.insideUnitSphere * .6f,
                    startSize = UnityEngine.Random.Range(.3f, .6f), startColor = new Color(.9f, .97f, 1f, .45f), startLifetime = UnityEngine.Random.Range(.6f, 1.1f),
                }, 1);
        }

        /// A new rack (or a new ball): every pin back to its own colours.
        public void ResetPins()
        {
            foreach (var pin in frostedOrder)
                if (pin) foreach (var r in pin.GetComponentsInChildren<Renderer>(true)) r.SetPropertyBlock(null);
            frosted.Clear(); frostedOrder.Clear(); frostedDone.Clear();
        }

        void Update()
        {
            if (frostedOrder.Count == 0) return;
            block ??= new MaterialPropertyBlock();
            foreach (var pin in frostedOrder)
            {
                if (!pin || frostedDone.Contains(pin)) continue;
                float u = Mathf.Clamp01((Time.time - frosted[pin]) / .25f);
                var c = Color.Lerp(Color.white, new Color(.70f, .90f, 1.05f), u);
                foreach (var r in frostedRenderers[pin])
                {
                    if (!r) continue;
                    r.GetPropertyBlock(block); block.SetColor(BaseColorId, c); block.SetColor(ColorId, c);
                    block.SetColor(EmissionId, new Color(.10f, .22f, .30f) * u); r.SetPropertyBlock(block);
                }
                if (u >= 1) frostedDone.Add(pin);   // fully frosted: the block stays as written
            }
        }

        // ------------------------------------------------------------------ warming up (12-04, "on the collision of the pins with the candy cane it lags")

        bool warmed;
        /// Call when the match loads, not at the first hit: everything the first impact used to make or draw for the first time on
        /// its own frame happens here instead. Measured in the editor (work/final-1204/candy-cane-lag): the first candy cane impact
        /// cost a 631 ms and a 228 ms frame (each effect material's first draw: its shader variant and pipeline state are made then)
        /// and the first roll 1.7 s (Build). After this: the shockwave marks exist, the camera's kick is on the camera, the present's
        /// paper, lid and bow are built, and every effect material has been drawn once, too small to see, in front of the camera.
        public void Prewarm()
        {
            if (warmed) return; warmed = true;
            var a = Mark(ShockMark, transform.position, .0002f, .01f, Color.clear); var b = Mark(ShockMark, transform.position, .0002f, .01f, Color.clear);
            a.on = b.on = false; a.r.enabled = b.r.enabled = false;
            PeppermintPresent.Preload();
            CandyShake.Ready();
            StartCoroutine(WarmDraw());
        }

        System.Collections.IEnumerator WarmDraw()
        {
            Camera cam = null;
            for (int i = 0; i < 900 && !(cam = Camera.main); i++) yield return null;
            if (!cam) yield break;
            // the present's pieces are plain mesh renderers on the candy shader: one of them stands in for all
            var piece = new GameObject("Candy warm-up"); piece.transform.SetParent(transform, false); piece.transform.localScale = Vector3.one * .0003f;
            piece.AddComponent<MeshFilter>().sharedMesh = CandyFxKit.Panel();
            var pr = piece.AddComponent<MeshRenderer>(); pr.sharedMaterial = PeppermintPresent.SideMaterial; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var clear = new Color(1, 1, 1, 0); const float tiny = .0003f;
            for (int f = 0; f < 5; f++)
            {
                if (Camera.main) cam = Camera.main;
                if (!cam) break;
                var p = cam.transform.position + cam.transform.forward * Mathf.Max(1.5f, cam.nearClipPlane * 4);
                piece.transform.position = p;
                if (!following)
                {
                    groundPlane.position = p + Vector3.down * 50;
                    foreach (var ps in new[] { sparkles, puffs, rings, shards, glows, streamers })
                        ps.Emit(new ParticleSystem.EmitParams { position = p, velocity = Vector3.up * .4f, startSize = tiny, startColor = clear, startLifetime = .15f }, 1);
                    foreach (var ps in new[] { canes, mints, wraps, confetti })
                        ps.Emit(new ParticleSystem.EmitParams { position = p, velocity = Vector3.zero, startSize = tiny, startColor = Color.white, startLifetime = .15f }, 1);
                    foreach (var t in new[] { ribbon, helixA, helixB })
                    { t.widthMultiplier = tiny; t.AddPosition(p); t.AddPosition(p + cam.transform.right * .002f * (f + 1)); }
                    var m = Mark(ShockMark, p, tiny, .12f, clear); m.r.transform.rotation = cam.transform.rotation;
                }
                yield return null;
            }
            Destroy(piece);
            if (!following) { ribbon.Clear(); helixA.Clear(); helixB.Clear(); }
        }

        // ------------------------------------------------------------------ building

        void Build()
        {
            sparkles = System("Frost sparkles", StarTexture(), ParticleSystemRenderMode.Billboard, -.4f, twinkle: true);
            puffs = System("Frost puffs", ShotEffects.Soft(), ParticleSystemRenderMode.Billboard, .15f, grow: true);
            rings = System("Frost rings", RingTexture(), ParticleSystemRenderMode.Billboard, 0, ring: true);
            shards = System("Ice shards", StarTexture(), ParticleSystemRenderMode.Stretch, -9f);
            var sr = shards.GetComponent<ParticleSystemRenderer>(); sr.velocityScale = .03f; sr.lengthScale = 2.2f;
            glows = System("Candy flash", ShotEffects.Soft(), ParticleSystemRenderMode.Billboard, 0, ring: true);
            var add = Shader.Find("GolfArcade/ParticleAdd");
            if (add) glows.GetComponent<ParticleSystemRenderer>().sharedMaterial = new Material(add) { name = "Candy flash", mainTexture = ShotEffects.Soft() };

            groundPlane = new GameObject("Candy ground").transform; groundPlane.SetParent(transform, false);
            canes = MeshSystem("Candy canes", CandyFxKit.MiniCane(), CandyFxKit.Candy("Mini cane", CandyFxKit.CaneTile()));
            mints = MeshSystem("Peppermints", CandyFxKit.Peppermint(), CandyFxKit.Candy("Peppermint", CandyFxKit.Swirl()));
            wraps = MeshSystem("Wrapped candy", CandyFxKit.Wrapped(), CandyFxKit.Candy("Wrapped candy", CandyFxKit.Wrap(), .95f, .15f));
            confetti = MeshSystem("Confetti", CandyFxKit.Confetti(), CandyFxKit.Candy("Confetti", null, .5f, .25f), flutter: true);

            streamers = System("Streamers", StarTexture(), ParticleSystemRenderMode.Billboard, -2.2f);
            var tr = streamers.trails; tr.enabled = true; tr.ratio = 1; tr.lifetime = .45f; tr.minVertexDistance = .015f; tr.inheritParticleColor = true;
            tr.sizeAffectsWidth = true; tr.dieWithParticles = true; tr.textureMode = ParticleSystemTrailTextureMode.Stretch;
            tr.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .15f), new Keyframe(.15f, 1f), new Keyframe(1, .6f)));
            var nz = streamers.noise; nz.enabled = true; nz.strength = 2.2f; nz.frequency = 1.4f; nz.scrollSpeed = .6f; nz.quality = ParticleSystemNoiseQuality.Medium;
            var sren = streamers.GetComponent<ParticleSystemRenderer>();
            sren.trailMaterial = new Material(ShotEffects.ParticleMaterial()) { name = "Streamer", mainTexture = CandyFxKit.RibbonTube() };

            var rg = new GameObject("Peppermint ribbon"); rg.transform.SetParent(transform, false);
            ribbon = rg.AddComponent<TrailRenderer>();
            ribbon.emitting = false; ribbon.time = 1f; ribbon.minVertexDistance = .03f; ribbon.alignment = LineAlignment.View;
            ribbon.textureMode = LineTextureMode.Tile; ribbon.numCapVertices = 4;
            ribbon.widthCurve = new AnimationCurve(new Keyframe(0, 1f), new Keyframe(.7f, .7f), new Keyframe(1, .15f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(1f, 0), new GradientAlphaKey(.85f, .5f), new GradientAlphaKey(0, 1) });
            ribbon.colorGradient = g;
            ribbon.sharedMaterial = new Material(ShotEffects.ParticleMaterial()) { name = "Peppermint ribbon", mainTexture = RibbonTexture() };
            ribbon.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; ribbon.receiveShadows = false;

            helixA = Strand("Candy helix red", CandyFxKit.Red);
            helixB = Strand("Candy helix white", White);
        }

        TrailRenderer Strand(string name, Color c)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var t = go.AddComponent<TrailRenderer>();
            t.emitting = false; t.time = 1f; t.minVertexDistance = .01f; t.alignment = LineAlignment.View; t.numCapVertices = 6; t.numCornerVertices = 2;
            t.textureMode = LineTextureMode.Stretch;
            t.widthCurve = new AnimationCurve(new Keyframe(0, 1f), new Keyframe(.6f, .8f), new Keyframe(1, .1f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(1f, 0), new GradientAlphaKey(.95f, .6f), new GradientAlphaKey(0, 1) });
            t.colorGradient = g;
            t.sharedMaterial = new Material(ShotEffects.ParticleMaterial()) { name = name, mainTexture = CandyFxKit.RibbonTube() };
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; t.receiveShadows = false;
            return t;
        }

        /// 3D candy as mesh particles: tumbling, falling with gravity, bouncing off the ground plane, shrinking away at the end.
        ParticleSystem MeshSystem(string name, Mesh mesh, Material mat, bool flutter = false)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.startSpeed = 0; main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.startRotation3D = true;
            main.gravityModifier = flutter ? .32f : 1f;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .3f), new Keyframe(.06f, 1f), new Keyframe(.82f, 1f), new Keyframe(1, 0)));
            var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.drag = flutter ? 3.2f : .25f; drag.multiplyDragByParticleSize = false;
            if (flutter) { var nz = ps.noise; nz.enabled = true; nz.strength = .8f; nz.frequency = 1.6f; nz.scrollSpeed = .4f; nz.quality = ParticleSystemNoiseQuality.Low; }
            var col = ps.collision; col.enabled = true; col.type = ParticleSystemCollisionType.Planes; col.SetPlane(0, groundPlane);
            col.bounce = flutter ? .05f : .42f; col.dampen = flutter ? .9f : .3f; col.lifetimeLoss = 0; col.radiusScale = .35f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = mesh; r.sharedMaterial = mat;
            r.alignment = ParticleSystemRenderSpace.World;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        ParticleSystem System(string name, Texture2D tex, ParticleSystemRenderMode mode, float gravity, bool twinkle = false, bool grow = false, bool ring = false)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.startSpeed = 0; main.maxParticles = 1500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      ring ? new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.8f, .4f), new GradientAlphaKey(0, 1) }
                           : new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.9f, .6f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true;
            if (ring) size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .25f), new Keyframe(.35f, .85f), new Keyframe(1, 1.15f)));
            else if (grow) size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .5f), new Keyframe(.4f, 1f), new Keyframe(1, 1.35f)));
            else if (twinkle) size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(.2f, .55f), new Keyframe(.4f, 1.1f), new Keyframe(.6f, .6f), new Keyframe(.8f, .95f), new Keyframe(1, 0)));
            else size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, .4f));
            var force = ps.forceOverLifetime; force.enabled = gravity != 0; force.y = gravity;
            var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.drag = twinkle ? 2.5f : .6f; drag.multiplyDragByParticleSize = false;
            if (twinkle) { var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f); }
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(ShotEffects.ParticleMaterial()) { name = name, mainTexture = tex };
            r.renderMode = mode; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.minParticleSize = 0; r.maxParticleSize = 3;
            ps.Play();
            return ps;
        }

        static Mesh quad;
        static Mesh Quad()
        {
            if (quad) return quad;
            quad = new Mesh { name = "Frost quad" };
            quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 }; quad.RecalculateNormals(); quad.RecalculateBounds();
            return quad;
        }

        // ------------------------------------------------------------------ textures

        static Texture2D star, ringTex, ribbonTex, splatTex;
        static Texture2D Make(int w, int h, Func<float, float, Color> f, TextureWrapMode wrapU = TextureWrapMode.Clamp)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapModeU = wrapU, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((x + .5f) / w, (y + .5f) / h);
            t.SetPixels(px); t.Apply(true, true); return t;
        }

        /// A four-point ice glint with a soft core.
        static Texture2D StarTexture() => star ? star : star = Make(64, 64, (u, v) =>
        {
            float x = (u - .5f) * 2, y = (v - .5f) * 2, d = Mathf.Sqrt(x * x + y * y);
            float core = Mathf.Clamp01(1 - d * 2.2f); core *= core;
            float spikes = Mathf.Max(Mathf.Clamp01(1 - Mathf.Abs(x) * 9) * Mathf.Clamp01(1 - Mathf.Abs(y)), Mathf.Clamp01(1 - Mathf.Abs(y) * 9) * Mathf.Clamp01(1 - Mathf.Abs(x)));
            float a = Mathf.Clamp01(core + spikes * .9f + Mathf.Clamp01(1 - d) * .15f);
            return new Color(1, 1, 1, a);
        });

        static Texture2D RingTexture() => ringTex ? ringTex : ringTex = Make(128, 128, (u, v) =>
        {
            float x = (u - .5f) * 2, y = (v - .5f) * 2, d = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Exp(-Mathf.Pow((d - .78f) / .09f, 2)) + .25f * Mathf.Exp(-Mathf.Pow((d - .62f) / .05f, 2));
            float ang = Mathf.Atan2(y, x); a *= .75f + .25f * Mathf.Abs(Mathf.Cos(ang * 6));   // a six-fold frost edge
            return new Color(1, 1, 1, Mathf.Clamp01(a) * (d < 1 ? 1 : 0));
        });

        /// The peppermint ribbon: diagonal red bands, each with a mint pinstripe, on white, soft at both edges (u = along, v = across).
        static Texture2D RibbonTexture() => ribbonTex ? ribbonTex : ribbonTex = Make(128, 32, (u, v) =>
        {
            float phase = Mathf.Repeat(u + v * .35f, 1f);
            Color c = phase < .46f ? Red : (phase > .56f && phase < .64f) ? Mint : White;
            float edge = Mathf.Clamp01((.5f - Mathf.Abs(v - .5f)) / .14f);
            c.a = edge * edge * (3 - 2 * edge);
            return c;
        }, TextureWrapMode.Repeat);

        /// A frost splat seen from above: an icy disc with six frost ferns reaching out past it.
        static Texture2D SplatTexture() => splatTex ? splatTex : splatTex = Make(256, 256, (u, v) =>
        {
            float x = (u - .5f) * 2, y = (v - .5f) * 2, d = Mathf.Sqrt(x * x + y * y), ang = Mathf.Atan2(y, x);
            float n = Mathf.PerlinNoise(u * 9, v * 9);
            float disc = Mathf.Clamp01((.52f + .1f * n - d) / .12f);
            float fern = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 3 + n * .6f)), 18) * Mathf.Clamp01((.98f - d) / .3f);
            float twig = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 12 + d * 9)), 30) * Mathf.Clamp01((.8f - d) / .3f) * .6f;
            float a = Mathf.Clamp01(disc * (.55f + .3f * n) + fern + twig);
            var c = Color.Lerp(new Color(.78f, .93f, 1f), Color.white, Mathf.Clamp01(fern + twig + (1 - d)));
            c.a = a;
            return c;
        });
    }

    /// The game camera's kick (PEPPERMINT PARTY): an offset added after every camera script has placed the camera, taken back next
    /// frame if nothing else moved it. Looks only.
    [DefaultExecutionOrder(31000)]
    public sealed class CandyShake : MonoBehaviour
    {
        float amount, until, length; Vector3 applied, placed; bool has;
        /// The kick's component is put on the camera now (match load), not on the frame of the first hit.
        public static void Ready() { var cam = Camera.main; if (cam && !cam.GetComponent<CandyShake>()) cam.gameObject.AddComponent<CandyShake>(); }
        public static void Add(float amount, float seconds)
        {
            var cam = Camera.main; if (!cam) return;
            var s = cam.GetComponent<CandyShake>(); if (!s) s = cam.gameObject.AddComponent<CandyShake>();
            s.amount = Mathf.Max(s.amount * Mathf.Clamp01((s.until - Time.time) / Mathf.Max(.01f, s.length)), amount);
            s.length = seconds; s.until = Time.time + seconds;
        }
        void LateUpdate()
        {
            if (has && transform.position == placed) transform.position -= applied;
            has = false;
            float left = until - Time.time; if (left <= 0) return;
            float k = amount * left / Mathf.Max(.01f, length);
            applied = new Vector3(Mathf.PerlinNoise(Time.time * 31, 0) - .5f, Mathf.PerlinNoise(0, Time.time * 29) - .5f, Mathf.PerlinNoise(Time.time * 23, 7) - .5f) * 2 * k;
            transform.position += applied; placed = transform.position; has = true;
        }
    }
}
