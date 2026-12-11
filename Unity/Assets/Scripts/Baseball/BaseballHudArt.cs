using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The baseball HUD's drawn shapes (PLAN_Baseball.md §12), made once in code: the sunburst behind the big words, a five-point
    /// star for the star meters, a triangle for the inning arrow and the speed lines that streak through a cut-in.
    public static class BaseballHudArt
    {
        static Sprite sunburst, star, triangle, glow; static Texture2D speedLines;

        /// Seconds for the TV's show pieces (cut-ins, big words, hit-stop): unscaled, so slow motion does not slow them; in a recorded
        /// film (a capture frame rate) they step with the frames like everything else.
        public static float Now => Time.captureDeltaTime > 0 ? Time.frameCount * Time.captureDeltaTime : Time.unscaledTime;
        public static float Dt => Time.captureDeltaTime > 0 ? Time.captureDeltaTime : Time.unscaledDeltaTime;

        static Sprite Make(int n, System.Func<float, float, float> alpha, int samples = 3)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float a = 0;
                    for (int sy = 0; sy < samples; sy++)
                        for (int sx = 0; sx < samples; sx++)
                            a += alpha(((x + (sx + .5f) / samples) / n) * 2 - 1, ((y + (sy + .5f) / samples) / n) * 2 - 1);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a / (samples * samples))));
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }

        /// Eighteen rays out of the middle, fading towards the edge.
        public static Sprite Sunburst => sunburst ??= Make(256, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y); if (r > 1) return 0;
            float a = Mathf.Atan2(y, x) / (2 * Mathf.PI) * 18;
            float ray = Mathf.Abs(a - Mathf.Floor(a) - .5f) < .24f ? 1 : 0;
            return ray * Mathf.Pow(1 - r, .8f) * Mathf.Clamp01(r * 6);
        }, 2);

        /// A soft round glow (for the impact flash at the bat).
        public static Sprite Glow => glow ??= Make(128, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); return Mathf.Pow(Mathf.Clamp01(1 - r), 2); }, 1);

        /// A five-point star.
        public static Sprite Star => star ??= Make(64, (x, y) =>
        {
            // inside a star: the point's angle folded into one of ten sectors, against the edge between an outer and inner vertex
            float r = Mathf.Sqrt(x * x + y * y) / .96f; float ang = Mathf.Atan2(x, y);
            float sector = Mathf.PI / 5; float a = Mathf.Repeat(ang, 2 * sector); if (a > sector) a = 2 * sector - a;
            const float outer = 1f, inner = .45f;
            // the edge from the outer vertex (angle 0) to the inner (angle sector), in polar form
            var p0 = new Vector2(0, outer); var p1 = new Vector2(Mathf.Sin(sector) * inner, Mathf.Cos(sector) * inner);
            var q = new Vector2(Mathf.Sin(a) * r, Mathf.Cos(a) * r);
            var e = p1 - p0; var n = new Vector2(e.y, -e.x).normalized;
            return Vector2.Dot(q - p0, n) >= 0 ? 1 : 0;
        }, 4);

        /// A triangle pointing up.
        public static Sprite Triangle => triangle ??= Make(32, (x, y) => (y > -.8f && Mathf.Abs(x) < (.8f - y) * .62f) ? 1 : 0, 4);

        /// Horizontal streaks (tiled; scroll its uv for speed).
        public static Texture2D SpeedLines
        {
            get
            {
                if (speedLines) return speedLines;
                const int w = 512, h = 128;
                speedLines = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[w * h];
                var rng = new System.Random(7);
                for (int line = 0; line < 46; line++)
                {
                    int y0 = rng.Next(h), thick = 1 + rng.Next(3), len = 60 + rng.Next(300), x0 = rng.Next(w);
                    for (int dy = 0; dy < thick; dy++)
                        for (int dx = 0; dx < len; dx++)
                        {
                            int x = (x0 + dx) % w, y = (y0 + dy) % h;
                            float a = Mathf.Sin(Mathf.PI * dx / len) * (.5f + .5f * (float)rng.NextDouble());
                            var c = px[y * w + x]; px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.Max(c.a, 255 * a));
                        }
                }
                speedLines.SetPixels32(px); speedLines.Apply(false, true);
                return speedLines;
            }
        }

        /// Overshooting ease out (0..1 -> 0..1, past 1 on the way).
        public static float Back(float k, float s = 1.9f) { k = Mathf.Clamp01(k) - 1; return 1 + k * k * ((s + 1) * k + s); }
        public static float Out(float k) { k = Mathf.Clamp01(k); return 1 - (1 - k) * (1 - k) * (1 - k); }
    }
}
