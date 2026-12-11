using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The baseball props, made in code like the bowling ones: the bat (a lathe of a real 33 in profile), the ball (white leather
    /// with red seams), the fielder's glove, the catcher's mitt, and the shared materials.
    public static class BaseballArt
    {
        public static readonly Color Ash = new Color(.80f, .62f, .40f), Stain = new Color(.30f, .16f, .09f), Leather = new Color(.55f, .33f, .16f), Lace = new Color(.30f, .17f, .08f),
            Chalk = new Color(.97f, .97f, .95f), Dirt = new Color(.71f, .47f, .30f), Grass = new Color(.28f, .55f, .24f), Navy = new Color(.10f, .15f, .30f),
            Cream = new Color(.95f, .91f, .82f), Brass = new Color(.82f, .64f, .30f), Seam = new Color(.80f, .10f, .10f);

        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        public static Material Lit(Color color, float smooth = .2f, Texture tex = null, Vector2? tiling = null, string key = null)
        {
            if (key != null && cache.TryGetValue(key, out var m0) && m0) return m0;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color);
            if (tex) { m.SetTexture("_BaseMap", tex); if (tiling.HasValue) m.SetTextureScale("_BaseMap", tiling.Value); }
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0);
            if (key != null) cache[key] = m;
            return m;
        }
        public static Material Unlit(Color color)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", color);
            return m;
        }
        /// See-through and tinted by vertex colour (trails that fade along their length; GolfArcade/ParticleSoft is always included).
        public static Material Glow()
        {
            var s = Shader.Find("GolfArcade/ParticleSoft");
            return s ? new Material(s) : Unlit(Color.white);
        }

        // ------------------------------------------------------------------ the bat
        public const float BatLength = .84f;
        /// The bat's radius along its length from the knob (metres): knob, thin handle, taper, barrel, rounded end.
        public static float BatRadius(float s)
        {
            float u = s / BatLength;
            if (u < .02f) return Mathf.Lerp(.026f, .028f, u / .02f);
            if (u < .045f) return Mathf.Lerp(.028f, .0125f, (u - .02f) / .025f);
            if (u < .38f) return Mathf.Lerp(.0125f, .0145f, (u - .045f) / .335f);
            if (u < .72f) return Mathf.Lerp(.0145f, .0325f, Mathf.SmoothStep(0, 1, (u - .38f) / .34f));
            if (u < .975f) return .0325f + .001f * Mathf.Sin((u - .72f) * 12f);
            return Mathf.Lerp(.033f, .012f, Mathf.Pow((u - .975f) / .025f, 2));
        }

        static Mesh batMesh;
        /// The bat mesh: along +z from the knob (0) to the end (BatLength); the end is cupped.
        public static Mesh BatMesh()
        {
            if (batMesh) return batMesh;
            const int rings = 48, sides = 14;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= rings; i++)
            {
                float s = BatLength * i / rings, r = BatRadius(s);
                float dr = (BatRadius(Mathf.Min(BatLength, s + .01f)) - BatRadius(Mathf.Max(0, s - .01f))) / .02f;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2 / sides;
                    var radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                    v.Add(radial * r + Vector3.forward * s);
                    n.Add((radial - Vector3.forward * dr).normalized);
                    uv.Add(new Vector2(k / (float)sides, s / BatLength));
                }
            }
            for (int i = 0; i < rings; i++)
                for (int k = 0; k < sides; k++)
                {
                    int a = i * (sides + 1) + k, b = a + sides + 1;
                    t.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            // caps
            int c0 = v.Count; v.Add(Vector3.zero); n.Add(Vector3.back); uv.Add(Vector2.zero);
            int c1 = v.Count; v.Add(Vector3.forward * BatLength); n.Add(Vector3.forward); uv.Add(Vector2.one);
            for (int k = 0; k < sides; k++) { t.AddRange(new[] { c0, k + 1, k }); int e = rings * (sides + 1); t.AddRange(new[] { c1, e + k, e + k + 1 }); }
            batMesh = new Mesh { name = "Bat" };
            batMesh.SetVertices(v); batMesh.SetNormals(n); batMesh.SetUVs(0, uv); batMesh.SetTriangles(t, 0);
            batMesh.RecalculateBounds();
            return batMesh;
        }

        static Texture2D batTex;
        static Texture2D BatTexture()
        {
            if (batTex) return batTex;
            const int w = 32, h = 256;
            batTex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "BatGrain", wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float u = y / (float)h;
                // two-tone wood: a natural handle, the barrel stained dark from the taper on (the colours read on a phone and a TV)
                float stain = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.50f, .58f, u));
                for (int x = 0; x < w; x++)
                {
                    float grain = .90f + .10f * Mathf.PerlinNoise(x * .45f, u * 6f) + .05f * Mathf.Sin(u * 140f + Mathf.PerlinNoise(x * .3f, u * 3) * 6);
                    Color c = Color.Lerp(Ash, Stain, stain) * grain;
                    if (u > .05f && u < .30f) c = new Color(.09f, .09f, .10f) * (.9f + .1f * Mathf.PerlinNoise(x * .8f, u * 60));   // grip tape
                    if (u > .80f && u < .86f && x > 10 && x < 22) c = Brass;          // the brand stamp
                    if (u > .985f) c = Stain * .7f;                                    // the cupped end
                    c.a = 1; px[y * w + x] = c;
                }
            }
            batTex.SetPixels(px); batTex.Apply(true);
            return batTex;
        }

        public static GameObject Bat(Transform parent)
        {
            var go = new GameObject("Bat");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = BatMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = Lit(Color.white, .5f, BatTexture(), null, "bat");
            return go;
        }

        // ------------------------------------------------------------------ the ball
        static Texture2D ballTex;
        /// White leather with the two red seams (the figure-eight drawn in the sphere's own UVs).
        static Texture2D BallTexture()
        {
            if (ballTex) return ballTex;
            const int w = 256, h = 128;
            ballTex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "BaseballSkin", wrapMode = TextureWrapMode.Repeat };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float lon = x / (float)w * Mathf.PI * 2, lat = (y / (float)h - .5f) * Mathf.PI;
                    var p = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    // the seam: the tennis-ball curve (a cos t + b cos 3t, a sin t - b sin 3t, 2 sqrt(ab) sin 2t), a + b = 1, on the unit sphere
                    float best = 9;
                    for (int i = 0; i < 64; i++)
                    {
                        float a = i / 64f * Mathf.PI * 2;
                        var q = new Vector3(.6f * Mathf.Cos(a) + .4f * Mathf.Cos(3 * a), .6f * Mathf.Sin(a) - .4f * Mathf.Sin(3 * a), .98f * Mathf.Sin(2 * a));
                        best = Mathf.Min(best, (p - q).sqrMagnitude);
                    }
                    float seam = Mathf.Sqrt(best);
                    var c = Chalk * (.96f + .04f * Mathf.PerlinNoise(x * .3f, y * .3f));
                    if (seam < .045f) c = Color.Lerp(Seam, Chalk, Mathf.Abs(Mathf.Sin(seam * 300 + lon * 40)) * .25f);
                    px[y * w + x] = c;
                }
            ballTex.SetPixels(px); ballTex.Apply(true);
            return ballTex;
        }

        public static GameObject Ball(Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Baseball";
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * BaseballFlight.Radius * 2;
            go.GetComponent<MeshRenderer>().sharedMaterial = Lit(Color.white, .35f, BallTexture(), null, "ball");
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            // a soft streak behind it, so a 7 cm ball reads on a TV across the room (Wii's trail)
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = .12f; trail.minVertexDistance = .05f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0, .05f), new Keyframe(1, 0));
            trail.material = Glow();
            trail.colorGradient = new Gradient { colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, alphaKeys = new[] { new GradientAlphaKey(.55f, 0), new GradientAlphaKey(0, 1) } };
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.emitting = false;
            return go;
        }

        // ------------------------------------------------------------------ gloves
        static Mesh gloveMesh, mittMesh;
        /// A fielder's glove: a cupped leather pad with four finger stalls and a thumb, opening along +z, palm toward -y.
        public static Mesh GloveMesh(bool catcher)
        {
            if (catcher && mittMesh) return mittMesh;
            if (!catcher && gloveMesh) return gloveMesh;
            var parts = new List<CombineInstance>();
            var sphere = Primitive(PrimitiveType.Sphere);
            var capsule = Primitive(PrimitiveType.Capsule);
            if (catcher)
            {
                parts.Add(Part(sphere, new Vector3(0, 0, .06f), Quaternion.identity, new Vector3(.27f, .09f, .27f)));
                parts.Add(Part(sphere, new Vector3(0, -.025f, .06f), Quaternion.identity, new Vector3(.22f, .05f, .22f)));
            }
            else
            {
                parts.Add(Part(sphere, new Vector3(0, 0, .05f), Quaternion.identity, new Vector3(.16f, .06f, .18f)));
                for (int i = 0; i < 4; i++)
                {
                    float x = -.055f + i * .037f;
                    parts.Add(Part(capsule, new Vector3(x, .005f, .17f - Mathf.Abs(i - 1.5f) * .012f), Quaternion.Euler(90, 0, 0), new Vector3(.04f, .07f, .035f)));
                }
                parts.Add(Part(capsule, new Vector3(-.10f, .0f, .06f), Quaternion.Euler(90, -35, 0), new Vector3(.045f, .065f, .04f)));
                parts.Add(Part(sphere, new Vector3(-.035f, -.02f, .16f), Quaternion.identity, new Vector3(.07f, .015f, .06f)));   // the web
            }
            var m = new Mesh { name = catcher ? "CatcherMitt" : "Glove" };
            m.CombineMeshes(parts.ToArray(), true, true);
            m.RecalculateBounds();
            if (catcher) mittMesh = m; else gloveMesh = m;
            return m;
        }

        public static GameObject Glove(Transform parent, bool catcher)
        {
            var go = new GameObject(catcher ? "Mitt" : "Glove");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = GloveMesh(catcher);
            go.AddComponent<MeshRenderer>().sharedMaterial = Lit(catcher ? new Color(.22f, .13f, .08f) : Leather, .38f, null, null, catcher ? "mitt" : "glove");
            return go;
        }

        // ------------------------------------------------------------------ the batting helmet
        static Mesh helmetMesh;
        /// A batting helmet for a unit head (radius 1 about its centre, +z the face, +y up): a glossy shell down over the ears and the
        /// back of the head, open at the face, a short bill, and the flap down over the left ear (the ear a right-handed batter shows
        /// the pitcher). A shell with an inside, so it reads from any side.
        public static Mesh HelmetMesh()
        {
            if (helmetMesh) return helmetMesh;
            const int az = 48, lat = 14;
            var v = new List<Vector3>(); var t = new List<int>();
            // how far down the shell comes (degrees from the crown) at each heading (0 = the face, -90 the left ear)
            float Rim(float a)
            {
                float d = Mathf.Abs(Mathf.DeltaAngle(0, a));
                float rim = d < 50 ? Mathf.Lerp(72, 82, d / 50) : d < 120 ? Mathf.Lerp(82, 112, Mathf.SmoothStep(0, 1, (d - 50) / 70)) : Mathf.Lerp(112, 104, (d - 120) / 60);
                float flap = Mathf.Clamp01(1 - Mathf.Abs(Mathf.DeltaAngle(-92, a)) / 38);
                return rim + 26 * Mathf.SmoothStep(0, 1, flap);
            }
            Vector3 Shell(float a, float l, float r)
            {
                float ar = a * Mathf.Deg2Rad, lr = l * Mathf.Deg2Rad;
                var d = new Vector3(Mathf.Sin(lr) * Mathf.Sin(ar), Mathf.Cos(lr), Mathf.Sin(lr) * Mathf.Cos(ar));
                return Vector3.Scale(d, new Vector3(1, 1.02f, 1.1f)) * r;
            }
            for (int side = 0; side < 2; side++)   // 0 outside, 1 inside
            {
                int o = v.Count; float r = side == 0 ? 1.06f : .98f;
                for (int i = 0; i <= az; i++)
                {
                    float a = -180 + 360f * i / az, rim = Rim(a);
                    for (int j = 0; j <= lat; j++) v.Add(Shell(a, rim * j / lat, r));
                }
                for (int i = 0; i < az; i++)
                    for (int j = 0; j < lat; j++)
                    {
                        int a0 = o + i * (lat + 1) + j, b0 = a0 + lat + 1;
                        if (side == 0) t.AddRange(new[] { a0, a0 + 1, b0, a0 + 1, b0 + 1, b0 });
                        else t.AddRange(new[] { a0, b0, a0 + 1, a0 + 1, b0, b0 + 1 });
                    }
            }
            // the rim: outside edge to inside edge
            int inner = (az + 1) * (lat + 1);
            for (int i = 0; i < az; i++)
            {
                int a0 = i * (lat + 1) + lat, b0 = a0 + lat + 1;
                t.AddRange(new[] { a0, a0 + inner, b0, b0, a0 + inner, b0 + inner });
            }
            // the bill: a short curved visor over the face
            int bo = v.Count; const int bn = 12;
            for (int i = 0; i <= bn; i++)
            {
                float a = -58 + 116f * i / bn;
                var root = Shell(a, Rim(a) - 2, 1.04f);
                var dir = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), -.18f, Mathf.Cos(a * Mathf.Deg2Rad)).normalized;
                float len = .42f * Mathf.Cos(a * Mathf.Deg2Rad * .9f);
                v.Add(root); v.Add(root + dir * len); v.Add(root + Vector3.down * .05f); v.Add(root + dir * len + Vector3.down * .04f);
            }
            for (int i = 0; i < bn; i++)
            {
                int a0 = bo + i * 4, b0 = a0 + 4;
                t.AddRange(new[] { a0, a0 + 1, b0, a0 + 1, b0 + 1, b0 });             // top
                t.AddRange(new[] { a0 + 2, b0 + 2, a0 + 3, a0 + 3, b0 + 2, b0 + 3 }); // underside
                t.AddRange(new[] { a0 + 1, a0 + 3, b0 + 1, a0 + 3, b0 + 3, b0 + 1 }); // front edge
            }
            helmetMesh = new Mesh { name = "BattingHelmet" };
            helmetMesh.SetVertices(v); helmetMesh.SetTriangles(t, 0);
            helmetMesh.RecalculateNormals(); helmetMesh.RecalculateBounds();
            return helmetMesh;
        }

        static readonly Dictionary<PrimitiveType, Mesh> primitives = new Dictionary<PrimitiveType, Mesh>();
        public static Mesh Primitive(PrimitiveType type)
        {
            if (primitives.TryGetValue(type, out var m) && m) return m;
            var go = GameObject.CreatePrimitive(type);
            m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            primitives[type] = m;
            return m;
        }
        public static CombineInstance Part(Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale) =>
            new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rot, scale) };

        public static GameObject Combine(Transform parent, string name, List<CombineInstance> parts, Material mat, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}
