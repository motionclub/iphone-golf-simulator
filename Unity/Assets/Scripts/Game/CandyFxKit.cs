using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Game
{
    /// PEPPERMINT PARTY (12-03, Adnan: "make it higher quality + more dramatic, like maybe a present exploding ... lets get creative"):
    /// the pieces the candy cane gear's effects are made of, built from code once: low-poly 3D candy for mesh particles (a mini candy
    /// cane, a peppermint disc, a wrapped candy, a confetti slip), the exploding present's parts (side panel, lid, bow) and their
    /// textures, and the glossy hard-candy material (Resources/CandyCane/CandyFx.shader). Every mesh is centred on its pivot and about a
    /// unit across, so a particle's size is the candy's size in metres.
    public static class CandyFxKit
    {
        public static readonly Color Red = new Color(.84f, .05f, .11f), White = new Color(.97f, .97f, .95f), Mint = new Color(.10f, .78f, .62f),
            Gold = new Color(1f, .76f, .22f), Pink = new Color(1f, .42f, .66f), Ice = new Color(.72f, .93f, 1f);

        // ------------------------------------------------------------------ materials

        static Shader shader;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        /// The hard-candy material on `tex` (null = plain white, tinted by vertex / particle colour).
        public static Material Candy(string name, Texture2D tex, float gloss = .85f, float emit = .12f)
        {
            if (mats.TryGetValue(name, out var m) && m) return m;
            shader ??= Resources.Load<Shader>("CandyCane/CandyFx");
            if (!shader) { Debug.LogError("[CandyFxKit] CandyCane/CandyFx shader missing"); shader = Shader.Find("Universal Render Pipeline/Lit"); }
            m = new Material(shader) { name = name, mainTexture = tex ? tex : Texture2D.whiteTexture };
            m.SetFloat("_Gloss", gloss); m.SetFloat("_Emit", emit);
            mats[name] = m; return m;
        }

        // ------------------------------------------------------------------ meshes

        static Mesh miniCane, peppermint, wrapped, confetti, panel, lid, bow;

        sealed class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
            public int Add(Vector3 p, Vector3 nn, Vector2 u) { v.Add(p); n.Add(nn); uv.Add(u); return v.Count - 1; }
            public void Quad(int a, int b, int c, int d) { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
            public Mesh Make(string name, bool recenter = true)
            {
                var m = new Mesh { name = name };
                if (recenter)
                {
                    var b = new Bounds(v[0], Vector3.zero); foreach (var p in v) b.Encapsulate(p);
                    float s = 1f / Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    for (int i = 0; i < v.Count; i++) v[i] = (v[i] - b.center) * s;
                }
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
            }
            /// A tube swept along `path` (radius per point), u round it, v = arc length / pitch. Closed with flat caps.
            public void Tube(IList<Vector3> path, Func<int, float> radius, int sides, float pitch)
            {
                int start = v.Count; float s = 0;
                Vector3 prevN = Vector3.zero;
                for (int i = 0; i < path.Count; i++)
                {
                    var tg = (path[Mathf.Min(path.Count - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
                    if (i > 0) s += (path[i] - path[i - 1]).magnitude;
                    var nn = prevN == Vector3.zero ? Vector3.Cross(tg, Mathf.Abs(tg.y) < .9f ? Vector3.up : Vector3.right).normalized : Vector3.ProjectOnPlane(prevN, tg).normalized;
                    prevN = nn; var bb = Vector3.Cross(tg, nn);
                    for (int k = 0; k <= sides; k++)
                    {
                        float a = k * Mathf.PI * 2 / sides; var dir = Mathf.Cos(a) * nn + Mathf.Sin(a) * bb;
                        Add(path[i] + dir * radius(i), dir, new Vector2((float)k / sides, s / pitch));
                    }
                }
                int ring = sides + 1;
                for (int i = 0; i < path.Count - 1; i++) for (int k = 0; k < sides; k++)
                    { int a = start + i * ring + k; Quad(a, a + ring, a + ring + 1, a + 1); }
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : path.Count - 1; var tg = (path[e == 0 ? 1 : i] - path[e == 0 ? 0 : i - 1]).normalized * (e == 0 ? -1 : 1);
                    int c = Add(path[i] + tg * radius(i) * .5f, tg, new Vector2(.5f, 0));
                    int b0 = v.Count;
                    for (int k = 0; k <= sides; k++) { var p = v[start + i * ring + k]; Add(p, tg, new Vector2(.37f, 0)); }
                    for (int k = 0; k < sides; k++) { if (e == 0) { t.Add(c); t.Add(b0 + k + 1); t.Add(b0 + k); } else { t.Add(c); t.Add(b0 + k); t.Add(b0 + k + 1); } }
                }
            }
            /// A box (centre, size) with every face mapped 0..1.
            public void Box(Vector3 c, Vector3 size)
            {
                var h = size * .5f;
                void Face(Vector3 nn, Vector3 u, Vector3 w)
                {
                    var o = c + Vector3.Scale(nn, h);
                    var du = Vector3.Scale(u, h); var dw = Vector3.Scale(w, h);
                    int a = Add(o - du - dw, nn, new Vector2(0, 0)), b = Add(o + du - dw, nn, new Vector2(1, 0)), cc = Add(o + du + dw, nn, new Vector2(1, 1)), d = Add(o - du + dw, nn, new Vector2(0, 1));
                    Quad(a, d, cc, b);
                }
                Face(Vector3.forward, Vector3.right, Vector3.up); Face(Vector3.back, Vector3.left, Vector3.up);
                Face(Vector3.right, Vector3.back, Vector3.up); Face(Vector3.left, Vector3.forward, Vector3.up);
                Face(Vector3.up, Vector3.right, Vector3.forward); Face(Vector3.down, Vector3.right, Vector3.back);
            }
        }

        /// A J-shaped mini candy cane (the frost tile texture: two red bands with a mint pinstripe a turn).
        public static Mesh MiniCane()
        {
            if (miniCane) return miniCane;
            var path = new List<Vector3>();
            for (int i = 0; i <= 16; i++) path.Add(new Vector3(0, -.5f + i * .7f / 16, 0));
            for (int i = 1; i <= 14; i++) { float a = Mathf.PI * i / 14; path.Add(new Vector3(.16f - .16f * Mathf.Cos(a), .2f + .16f * Mathf.Sin(a), 0)); }
            for (int i = 1; i <= 4; i++) path.Add(new Vector3(.32f, .2f - i * .035f, 0));
            var b = new Builder(); b.Tube(path, _ => .055f, 10, .32f);
            return miniCane = b.Make("Mini candy cane");
        }

        /// A peppermint disc: a lozenge revolved round Y, its top and bottom mapped flat onto the swirl texture.
        public static Mesh Peppermint()
        {
            if (peppermint) return peppermint;
            var b = new Builder(); const int seg = 28;
            // profile: from the top centre out round the rounded rim to the bottom centre
            var prof = new List<Vector2>();
            prof.Add(new Vector2(0, .14f));
            for (int i = 0; i <= 8; i++) { float a = Mathf.PI * .5f * (1 - i / 8f); prof.Add(new Vector2(.42f + .08f * Mathf.Cos(a), .06f + .08f * Mathf.Sin(a))); }
            for (int i = 0; i <= 8; i++) { float a = -Mathf.PI * .5f * (i / 8f); prof.Add(new Vector2(.42f + .08f * Mathf.Cos(a), -.06f + .08f * Mathf.Sin(a))); }
            prof.Add(new Vector2(0, -.14f));
            int rows = prof.Count;
            for (int r = 0; r < rows; r++)
            {
                var p = prof[r];
                var pn = r == 0 ? Vector2.up : r == rows - 1 ? Vector2.down : (prof[Mathf.Min(rows - 1, r + 1)] - prof[r - 1]);
                if (r > 0 && r < rows - 1) pn = new Vector2(pn.y, -pn.x).normalized;
                for (int k = 0; k <= seg; k++)
                {
                    float a = k * Mathf.PI * 2 / seg, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var pos = new Vector3(p.x * ca, p.y, p.x * sa);
                    b.Add(pos, new Vector3(pn.x * ca, pn.y, pn.x * sa).normalized, new Vector2(.5f + pos.x, .5f + pos.z));
                }
            }
            for (int r = 0; r < rows - 1; r++) for (int k = 0; k < seg; k++) { int a = r * (seg + 1) + k; b.Quad(a, a + 1, a + seg + 2, a + seg + 1); }
            return peppermint = b.Make("Peppermint disc");
        }

        /// A wrapped candy: a glossy oval body along X and two pleated twists flaring out of its ends (tinted by the particle colour).
        public static Mesh Wrapped()
        {
            if (wrapped) return wrapped;
            var b = new Builder(); const int seg = 20;
            float Radius(float x, float a)
            {
                float ax = Mathf.Abs(x);
                if (ax <= .3f) return .24f * Mathf.Sqrt(Mathf.Max(0, 1 - (x / .32f) * (x / .32f))) + .012f;
                float u = (ax - .3f) / .32f;   // the twist: pinched, then flaring out, pleated
                return Mathf.Lerp(.045f, .23f, u * u) * (1 + .18f * u * Mathf.Cos(a * 8));
            }
            const int cols = 36; float x0 = -.62f, x1 = .62f;
            for (int i = 0; i <= cols; i++)
            {
                float x = Mathf.Lerp(x0, x1, i / (float)cols);
                for (int k = 0; k <= seg; k++)
                {
                    float a = k * Mathf.PI * 2 / seg; float r = Radius(x, a);
                    float dx = .002f; float slope = (Radius(x + dx, a) - Radius(x - dx, a)) / (2 * dx);
                    var dir = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a));
                    var nn = (dir - Vector3.right * slope).normalized;
                    b.Add(new Vector3(x, 0, 0) + dir * r, nn, new Vector2(i / (float)cols, k / (float)seg));
                }
            }
            for (int i = 0; i < cols; i++) for (int k = 0; k < seg; k++) { int a = i * (seg + 1) + k; b.Quad(a, a + seg + 1, a + seg + 2, a + 1); }
            return wrapped = b.Make("Wrapped candy");
        }

        /// A confetti slip (two-sided in the candy shader), a little curled.
        public static Mesh Confetti()
        {
            if (confetti) return confetti;
            var b = new Builder();
            for (int i = 0; i <= 4; i++)
            {
                float y = -.5f + i / 4f, z = .08f * Mathf.Sin(i / 4f * Mathf.PI);
                b.Add(new Vector3(-.22f, y, z), Vector3.back, new Vector2(0, i / 4f)); b.Add(new Vector3(.22f, y, z), Vector3.back, new Vector2(1, i / 4f));
            }
            for (int i = 0; i < 4; i++) b.Quad(i * 2, i * 2 + 2, i * 2 + 3, i * 2 + 1);
            return confetti = b.Make("Confetti", false);
        }

        /// The present's side panel: a slab 1 wide, 1 tall, 0.06 thick, its outside face (+Z) mapped to the paper-and-ribbon texture.
        public static Mesh Panel()
        {
            if (panel) return panel;
            var b = new Builder(); b.Box(Vector3.zero, new Vector3(1, 1, .06f));
            return panel = b.Make("Present panel", false);
        }

        /// The present's lid: 1.08 square, 0.2 tall, its origin at the bottom centre.
        public static Mesh Lid()
        {
            if (lid) return lid;
            var b = new Builder(); b.Box(new Vector3(0, .1f, 0), new Vector3(1.08f, .2f, 1.08f));
            return lid = b.Make("Present lid", false);
        }

        /// The bow: two flat ribbon loops leaning out either way, two tails and a knot, its origin at the bottom centre (about 0.7 across).
        public static Mesh Bow()
        {
            if (bow) return bow;
            var b = new Builder();
            void Loop(float lean, float yaw)
            {
                var path = new List<Vector3>();
                for (int i = 0; i <= 28; i++)
                {
                    float a = i / 28f * Mathf.PI * 2;
                    var p = new Vector3(.17f * Mathf.Sin(a) + .17f, .11f - .11f * Mathf.Cos(a), 0);
                    p = Quaternion.Euler(0, yaw, lean) * p; path.Add(p + Vector3.up * .03f);
                }
                b.Tube(path, _ => .034f, 8, .25f);
            }
            Loop(28, 0); Loop(28, 180); Loop(18, 90); Loop(18, 270);
            var tail = new List<Vector3>(); for (int i = 0; i <= 8; i++) tail.Add(new Vector3(i * .04f, .02f - i * .004f, .03f * Mathf.Sin(i * .9f)));
            b.Tube(tail, i => .026f, 6, .25f);
            var tail2 = new List<Vector3>(); foreach (var p in tail) tail2.Add(new Vector3(-p.x, p.y, -p.z)); b.Tube(tail2, i => .026f, 6, .25f);
            var knot = new List<Vector3>(); for (int i = 0; i <= 6; i++) knot.Add(new Vector3(0, i * .012f, 0)); b.Tube(knot, i => .06f, 10, .25f);
            return bow = b.Make("Present bow", false);
        }

        // ------------------------------------------------------------------ textures

        static Texture2D swirl, paperSide, paperLid, wrapTex, ribbonTube, caneTile;
        static Texture2D Make(int w, int h, Func<float, float, Color> f, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = wrap, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((x + .5f) / w, (y + .5f) / h);
            t.SetPixels(px); t.Apply(true, true); return t;
        }

        static Texture2D ropeTile;
        /// The frozen Christmas rope (FrozenRope): three plies, red, white and evergreen, twisted (u around the tube, v along it in
        /// twist pitches; repeats both ways), dark in the lay between plies, rimed with frost that gathers in the grooves.
        public static Texture2D RopeTile() => ropeTile ? ropeTile : ropeTile = Make(128, 128, (u, v) =>
        {
            float t = Mathf.Repeat(u + v, 1) * 3; int ply = Mathf.FloorToInt(t) % 3; float f = t - Mathf.Floor(t);
            Color c = ply == 0 ? Red : ply == 1 ? White : Evergreen;
            float round = Mathf.Sqrt(Mathf.Sin(f * Mathf.PI));                 // each ply is round: dark in the lay, bright on the crown
            c *= .5f + .5f * round;
            // fine fibres along each ply
            c *= .9f + .1f * Mathf.Sin((u - v * 2) * Mathf.PI * 2 * 18);
            // rime: frost crystals, thickest in the grooves, sparse on the crowns
            float h = Hash(Mathf.Floor(u * 128), Mathf.Floor(v * 128)), groove = 1 - round;
            float frost = Step(.5f, .95f, groove) * .75f + (h > .9f - groove * .25f ? .85f : 0);
            c = Color.Lerp(c, new Color(.88f, .96f, 1f), Mathf.Clamp01(frost));
            c = Color.Lerp(c, Ice, .14f);                                       // the whole rope a touch icy
            c.a = 1; return c;
        }, TextureWrapMode.Repeat);
        public static readonly Color Evergreen = new Color(.1f, .52f, .26f);
        static float Hash(float x, float y) { float h = Mathf.Sin(x * 127.1f + y * 311.7f) * 43758.5453f; return h - Mathf.Floor(h); }

        /// The candy cane tile the gear wears (two red bands with a mint pinstripe), repeating.
        public static Texture2D CaneTile()
        {
            if (caneTile) return caneTile;
            caneTile = Resources.Load<Texture2D>("Cosmetics/Cosmetic_candycane");
            if (caneTile) { caneTile.wrapMode = TextureWrapMode.Repeat; return caneTile; }
            return caneTile = Make(64, 64, (u, v) => { float p = Mathf.Repeat(2 * u + 2 * v, 1); return p < .43f ? Red : p > .495f && p < .575f ? Mint : White; }, TextureWrapMode.Repeat);
        }

        /// A peppermint seen from above: eight curved red wedges round a white centre, a white rim.
        public static Texture2D Swirl() => swirl ? swirl : swirl = Make(256, 256, (u, v) =>
        {
            float x = (u - .5f) * 2.1f, y = (v - .5f) * 2.1f, r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x) / (Mathf.PI * 2);
            float wedge = Mathf.Repeat(a * 8 + r * .9f, 1);
            Color c = Color.Lerp(Red, White, Step(.42f, .58f, Mathf.Abs(wedge - .5f) * 2));   // red wedge centres, soft edges
            c = Color.Lerp(White, c, Step(.12f, .2f, r));     // white centre
            c = Color.Lerp(c, White, Step(.82f, .87f, r));    // white rim
            c.a = 1 - Step(.94f, .99f, r);                    // round: clear outside the rim (decals)
            return c;
        });
        /// GLSL-style smoothstep (Mathf.SmoothStep interpolates between its first two arguments instead).
        static float Step(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        static Color Paper(float u, float v)
        {
            // glossy red wrapping paper with white snowflake dots on a staggered grid
            float gu = u * 6, gv = v * 6; float row = Mathf.Floor(gv); gu += row % 2 * .5f;
            float dx = Mathf.Repeat(gu, 1) - .5f, dy = Mathf.Repeat(gv, 1) - .5f, d = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
            float flake = Mathf.Clamp01((.07f - d) / .02f) + Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 3)), 40) * Mathf.Clamp01((.16f - d) / .04f);
            return Color.Lerp(new Color(.78f, .04f, .10f), White, Mathf.Clamp01(flake));
        }
        static Color Band(float x, Color under)
        {
            // the ribbon: mint with white edges and a gold centre line, 0.16 wide about 0.5
            float d = Mathf.Abs(x - .5f);
            if (d > .085f) return under;
            if (d > .07f) return White;
            if (d < .008f) return Gold;
            return Mint;
        }
        /// A side panel's outside: the paper with the ribbon running up its middle.
        public static Texture2D PaperSide() => paperSide ? paperSide : paperSide = Make(256, 256, (u, v) => { var c = Band(u, Paper(u, v)); c.a = 1; return c; });
        /// The lid's top: the paper with the ribbon crossing it both ways.
        public static Texture2D PaperLid() => paperLid ? paperLid : paperLid = Make(256, 256, (u, v) => { var c = Band(v, Band(u, Paper(u, v))); c.a = 1; return c; });
        /// A wrapped candy's foil: near white, a soft sheen band along it (the particle colour tints it).
        public static Texture2D Wrap() => wrapTex ? wrapTex : wrapTex = Make(64, 64, (u, v) =>
        {
            float sheen = Mathf.Pow(Mathf.Abs(Mathf.Cos((v + u * .2f) * Mathf.PI * 4)), 6) * .25f;
            var c = Color.Lerp(new Color(.86f, .86f, .86f), Color.white, sheen); c.a = 1; return c;
        }, TextureWrapMode.Repeat);
        /// A candy tube seen side on (a trail): bright core, shaded edges, soft alpha at the very edge (u along, v across).
        public static Texture2D RibbonTube() => ribbonTube ? ribbonTube : ribbonTube = Make(8, 64, (u, v) =>
        {
            float d = Mathf.Abs(v - .5f) * 2;
            float shade = Mathf.Lerp(1f, .55f, d * d);
            float spec = Mathf.Exp(-Mathf.Pow((v - .36f) / .06f, 2)) * .6f;
            var c = new Color(shade + spec, shade + spec, shade + spec, Mathf.Clamp01((1 - d) / .12f));
            return c;
        });
    }
}
