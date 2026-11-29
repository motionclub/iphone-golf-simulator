using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish 11-24 pass 2 (cliffside session): motion and contact on the Cliffside holes.
    ///   gulls     a flock of real herring gulls (body, head, yellow bill, tail, two-jointed wings with black tips) that flap in
    ///             bursts and glide on a slight dihedral, banking round the coast; the Majestic kit's triangle gulls go
    ///   spray     white water thrown up where the swell hits the stacks and the cliff foot, every few seconds
    ///   contact   soft shadow draped on the ground under every bush, tree, stack on land, boulder and the lighthouse
    ///             (ambient occlusion where things meet the ground; one mesh per 120 yd cell)
    ///   toys      the cartoon whale and the toy sailboats of the Majestic life layer go (the backdrop's real sailboats stay)
    /// GOLF_CLIFFSIDE_LIFE=0 turns all of it off; GOLF_CONTACT_AO=0 only the contact shadows.
    public sealed class CliffsideLife : MonoBehaviour
    {
        public static bool Enabled => System.Environment.GetEnvironmentVariable("GOLF_CLIFFSIDE_LIFE") != "0";
        public static readonly List<(Vector3 centre, float radius, float strength)> Occluders = new();

        sealed class Gull { public Transform t, wl, wr, wlo, wro; public float phase, radius, speed, height; public Vector3 home; }
        readonly List<Gull> gulls = new();
        readonly List<(ParticleSystem ps, float next)> sprays = new();
        static Material white, grey, black, yellow, blob;
        static Texture2D falloff;
        readonly List<Mesh> owned = new();

        public static CliffsideLife Attach(Transform parent, Hole hole)
        {
            if (!Enabled || hole == null) return null;
            var go = new GameObject("Cliffside life"); go.transform.SetParent(parent, false);
            var me = go.AddComponent<CliffsideLife>(); me.Build(hole); return me;
        }

        void Build(Hole hole)
        {
            HideToys();
            var hv = HoleView.Current; if (!hv) return;
            Vector3 tee = HoleView.ToWorld(hole.Tee), pin = HoleView.ToWorld(hole.Pin);
            Gulls(tee, pin, hole.Number);
            CliffsideGround.Begin(gameObject);
            try { Spray(tee, pin); } finally { CliffsideGround.End(); }
            CliffsideGround.Begin(gameObject);
            try { if (System.Environment.GetEnvironmentVariable("GOLF_CONTACT_AO") != "0") Contact(); } finally { CliffsideGround.End(); }
        }

        static void HideToys()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && (r.name == "Majestic whale" || r.name == "Majestic sailboat" || r.name == "Majestic gull")) r.enabled = false;
        }

        // ---------------------------------------------------------------- gulls
        static Material Lit(string n, Color c, float s)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Cliffside gull " + n, enableInstancing = true };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", s); return m;
        }
        Mesh Lathe(float len, float rad, float[] prof, string name)
        {
            // an ellipsoid-ish body along +Z: prof = radius fraction at evenly spaced stations
            const int A = 10; var v = new List<Vector3>(); var t = new List<int>();
            for (int k = 0; k < prof.Length; k++)
            {
                float z = Mathf.Lerp(-len * .5f, len * .5f, k / (float)(prof.Length - 1));
                for (int a = 0; a < A; a++) { float ang = a * Mathf.PI * 2 / A; v.Add(new Vector3(Mathf.Cos(ang) * rad * prof[k], Mathf.Sin(ang) * rad * prof[k] * .9f, z)); }
            }
            for (int k = 0; k < prof.Length - 1; k++) for (int a = 0; a < A; a++) { int a1 = (a + 1) % A, i0 = k * A + a, i1 = k * A + a1, j0 = i0 + A, j1 = i1 + A; t.Add(i0); t.Add(j0); t.Add(i1); t.Add(i1); t.Add(j0); t.Add(j1); }
            var m = new Mesh { name = name }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); owned.Add(m); return m;
        }
        Mesh Wing(float span, float rootChord, float tipChord, float sweep, string name)
        {
            // a thin cambered wing panel from x=0 to x=span (two-sided: both windings)
            var v = new List<Vector3> { new(0, 0, rootChord * .4f), new(0, 0, -rootChord * .6f), new(span, .02f, tipChord * .3f - sweep), new(span, .02f, -tipChord * .7f - sweep), new(span * .5f, .03f, (rootChord + tipChord) * .2f - sweep * .5f) };
            var t = new List<int> { 0, 4, 1, 1, 4, 3, 4, 2, 3, 0, 1, 4, 1, 3, 4, 4, 3, 2 };
            var m = new Mesh { name = name }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); owned.Add(m); return m;
        }
        static GameObject Part(Transform parent, Mesh mesh, Material mat, Vector3 at)
        {
            var go = new GameObject(mesh.name); go.transform.SetParent(parent, false); go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; return go;
        }
        void Gulls(Vector3 tee, Vector3 pin, int hole)
        {
            // a herring gull: 0.6 m long, 1.4 m span (yards ~ metres here); built once, instanced as children
            var body = Lathe(.62f, .085f, new[] { .15f, .75f, 1f, .95f, .7f, .35f, .1f }, "gull body");
            var head = Lathe(.12f, .055f, new[] { .4f, 1f, .9f, .4f }, "gull head");
            var bill = Lathe(.07f, .016f, new[] { 1f, .8f, .3f }, "gull bill");
            var inner = Wing(.34f, .19f, .16f, .02f, "gull inner wing"); var outer = Wing(.36f, .16f, .07f, .09f, "gull outer wing"); var tip = Wing(.12f, .07f, .03f, .04f, "gull wing tip");
            var rnd = new System.Random(900 + hole); float R() => (float)rnd.NextDouble();
            // pass 2 cost: one vertex-coloured material (the Majestic dressing shader), 5 renderers a gull
            Mesh Tint(Mesh m, Color c) { var cs = new Color[m.vertexCount]; for (int i = 0; i < cs.Length; i++) cs[i] = c; m.colors = cs; return m; }
            Mesh Merge(string n, params (Mesh m, Vector3 at, Vector3 scale)[] parts)
            {
                var ci = new CombineInstance[parts.Length];
                for (int i = 0; i < parts.Length; i++) ci[i] = new CombineInstance { mesh = parts[i].m, transform = Matrix4x4.TRS(parts[i].at, Quaternion.identity, parts[i].scale) };
                var m = new Mesh { name = n }; m.CombineMeshes(ci, true, true); m.RecalculateBounds(); owned.Add(m); return m;
            }
            var wcol = new Color(.93f, .93f, .92f); var gcol = new Color(.55f, .58f, .62f); var kcol = new Color(.04f, .04f, .045f);
            var bodyAll = Merge("gull body", (Tint(body, wcol), Vector3.zero, Vector3.one), (Tint(head, wcol), new Vector3(0, .05f, .36f), Vector3.one), (Tint(bill, new Color(.95f, .75f, .15f)), new Vector3(0, .04f, .46f), Vector3.one));
            Tint(inner, gcol); Tint(outer, gcol); Tint(tip, kcol);
            var innerL = Merge("gull inner wing L", (inner, Vector3.zero, new Vector3(-1, 1, 1))); var innerR = Merge("gull inner wing R", (inner, Vector3.zero, Vector3.one));
            var outerL = Merge("gull outer wing L", (outer, Vector3.zero, new Vector3(-1, 1, 1)), (tip, new Vector3(-.3f, .01f, -.1f), new Vector3(-1, 1, 1)));
            var outerR = Merge("gull outer wing R", (outer, Vector3.zero, Vector3.one), (tip, new Vector3(.3f, .01f, -.1f), Vector3.one));
            foreach (var m in new[] { innerL, innerR, outerL, outerR }) { m.RecalculateNormals(); }
            var dress = GolfArcade.Majestic.MajesticMesh.Dressing();
            var g = (pin - tee); g.y = 0; g.Normalize(); var right = Vector3.Cross(Vector3.up, g);
            for (int i = 0; i < 7; i++)
            {
                var root = new GameObject("Cliffside gull").transform; root.SetParent(transform, false);
                Part(root, bodyAll, dress, Vector3.zero);
                Transform W(float s)
                {
                    var shoulder = new GameObject(s < 0 ? "wing L" : "wing R").transform; shoulder.SetParent(root, false); shoulder.localPosition = new Vector3(s * .05f, .03f, .05f);
                    Part(shoulder, s < 0 ? innerL : innerR, dress, Vector3.zero);
                    var elbow = new GameObject("outer").transform; elbow.SetParent(shoulder, false); elbow.localPosition = new Vector3(s * .34f, 0, -.01f);
                    Part(elbow, s < 0 ? outerL : outerR, dress, Vector3.zero);
                    return shoulder;
                }
                var gl = new Gull { t = root, wl = W(-1), wr = W(1), phase = R() * 20, radius = 25 + R() * 45, speed = .14f + R() * .1f, height = 14 + R() * 26 };
                gl.wlo = gl.wl.Find("outer"); gl.wro = gl.wr.Find("outer");
                // circling over the coast between the tee and the green, out over the water on the side
                gl.home = Vector3.Lerp(tee, pin, .3f + R() * .6f) + right * ((R() < .5f ? -1 : 1) * (30 + R() * 50));
                root.localScale = Vector3.one * (1.25f + R() * .25f);   // yards-scaled scene reads them a touch small otherwise
                gulls.Add(gl);
            }
        }

        void Update()
        {
            float t = Time.time;
            foreach (var gl in gulls)
            {
                if (!gl.t) continue;
                float a = t * gl.speed + gl.phase;
                var p = gl.home + new Vector3(Mathf.Cos(a) * gl.radius, gl.height + Mathf.Sin(t * .31f + gl.phase) * 3f, Mathf.Sin(a) * gl.radius * .7f);
                var dir = p - gl.t.position;
                float bank = -18f * Mathf.Sign(gl.speed);
                if (dir.sqrMagnitude > 1e-5f) gl.t.rotation = Quaternion.Slerp(gl.t.rotation, Quaternion.LookRotation(dir.normalized) * Quaternion.Euler(0, 0, bank), .15f);
                gl.t.position = p;
                // flap in bursts (~3 Hz), glide between them with the wings up a little and the hands swept back
                float cycle = Mathf.Repeat(t * .25f + gl.phase, 1f); bool flapping = cycle < .35f;
                float flap = flapping ? Mathf.Sin(t * 19f + gl.phase) : 0;
                float shoulder = flapping ? flap * 38f : 8f + Mathf.Sin(t * 1.3f + gl.phase) * 2f;
                float hand = flapping ? flap * 22f - 6f : -4f;
                gl.wl.localRotation = Quaternion.Euler(0, 0, -shoulder); gl.wr.localRotation = Quaternion.Euler(0, 0, shoulder);
                if (gl.wlo) gl.wlo.localRotation = Quaternion.Euler(0, flapping ? 0 : -12, -hand); if (gl.wro) gl.wro.localRotation = Quaternion.Euler(0, flapping ? 0 : 12, hand);
            }
            for (int i = 0; i < sprays.Count; i++)
            {
                var (ps, next) = sprays[i]; if (!ps || t < next) continue;
                // tinted to the weather: under a weather the global _MajSkyRefl (what wet surfaces mirror) is set; otherwise
                // the ambient sky. White water in a storm is grey, not cotton-white.
                var main = ps.main; main.startColor = new ParticleSystem.MinMaxGradient(SprayTint(.8f), SprayTint(.55f));
                ps.Emit(Random.Range(40, 70)); sprays[i] = (ps, t + Random.Range(2.5f, 6.5f));
            }
        }

        static readonly int SkyRefl = Shader.PropertyToID("_MajSkyRefl");
        static Color SprayTint(float alpha)
        {
            var refl = Shader.GetGlobalVector(SkyRefl); Color c;
            if (refl.x + refl.y + refl.z > .02f)
            {
                // _MajSkyRefl carries the weather sky's darkened exposure (~.2-.3 in a storm): lift it so white water stays lighter
                // than the sea round it, never under .45 luminance
                c = Color.Lerp(new Color(refl.x, refl.y, refl.z) * 2.2f, new Color(.82f, .85f, .88f), .35f);
                float l = c.r * .3f + c.g * .59f + c.b * .11f; if (l < .45f) c *= .45f / Mathf.Max(l, .001f);
            }
            else { var a = RenderSettings.ambientSkyColor; float l = a.r * .3f + a.g * .59f + a.b * .11f; c = Color.Lerp(Color.white, a, .25f) * Mathf.Clamp(.75f + l * .5f, .7f, 1.05f); }
            c.a = alpha; return c;
        }

        // ---------------------------------------------------------------- spray
        void Spray(Vector3 tee, Vector3 pin)
        {
            Material mat = null;
            foreach (var r in Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r.sharedMaterial && r.sharedMaterial.name.Contains("dust")) { mat = new Material(r.sharedMaterial) { name = "Cliffside sea spray" }; break; }
            if (!mat) return;
            var spots = new List<Vector3>();
            var stacks = GameObject.Find("Cliffside real stacks");
            if (stacks) foreach (Transform s in stacks.transform) { var r = s.GetComponent<Renderer>(); if (r && r.bounds.min.y < 1) spots.Add(new Vector3(r.bounds.center.x, 0, r.bounds.center.z) + (tee - r.bounds.center).normalized * Mathf.Min(r.bounds.extents.x, r.bounds.extents.z) * .8f); }
            // the cliff foot: where the sea meets the course model's cliff along the hole, every ~45 yd, both sides
            var g = (pin - tee); g.y = 0; float len = g.magnitude; g /= Mathf.Max(len, 1); var right = Vector3.Cross(Vector3.up, g);
            for (float d = 30; d < len; d += 45)
                foreach (float s in new[] { -1f, 1f })
                {
                    var c = tee + g * d;
                    for (float o = 10; o < 140; o += 4)
                    {
                        var p = c + right * s * o;
                        if (!CliffsideGround.Height(p, out _)) { spots.Add(new Vector3(p.x, 0, p.z) - right * s * 1.5f); break; }   // first sea point outward = the foot
                    }
                }
            int n = 0;
            foreach (var spot in spots)
            {
                if (n >= 14) break;
                var go = new GameObject("Cliffside sea spray"); go.transform.SetParent(transform, false); go.transform.position = spot;
                var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main; main.loop = false; main.playOnAwake = false; main.duration = 1; main.maxParticles = 80;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.9f, 1.9f); main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 10f);
                main.startSize = new ParticleSystem.MinMaxCurve(.35f, 1.3f); main.gravityModifier = .9f; main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 160;   // pass 4: streaks of white water thrown up, not soft cotton-ball puffs
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1, 1, 1, .75f), new Color(.92f, .95f, .97f, .55f));
                main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                var em = ps.emission; em.enabled = false;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 22; sh.radius = 2.5f; go.transform.rotation = Quaternion.Euler(-90, 0, 0);
                var col = ps.colorOverLifetime; col.enabled = true; var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .12f), new GradientAlphaKey(.6f, .5f), new GradientAlphaKey(0, 1) }); col.color = grad;
                var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .7f, 1, 2.2f));   // streaks spread into mist as they fall
                var pr = go.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = mat; pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = .09f; pr.lengthScale = 1.6f;
                sprays.Add((ps, Time.time + Random.Range(.2f, 3f))); n++;
            }
            Debug.Log($"[CliffsideLife] {gulls.Count} gulls, {n} sea-spray spots");
        }

        // ---------------------------------------------------------------- contact shadows
        void Contact()
        {
            var sh = Resources.Load<Shader>("Tennis/Shaders/TennisShadowBlob"); if (!sh) return;
            if (!falloff)
            {
                const int S = 64; falloff = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "Cliffside contact falloff", wrapMode = TextureWrapMode.Clamp };
                var px = new Color[S * S];
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float dx = (x + .5f) / S * 2 - 1, dy = (y + .5f) / S * 2 - 1; float r = Mathf.Sqrt(dx * dx + dy * dy); float a = Mathf.Clamp01(1 - r); a = a * a * (3 - 2 * a); px[y * S + x] = new Color(a, a, a, a); }
                falloff.SetPixels(px); falloff.Apply(false, true);
            }
            if (!blob) { blob = new Material(sh) { name = "Cliffside contact shadow" }; blob.SetTexture("_MainTex", falloff); blob.SetFloat("_UseVertexFade", 1); blob.SetFloat("_Strength", .62f); }
            var occ = new List<(Vector3, float, float)>(Occluders);
            var stacks = GameObject.Find("Cliffside real stacks");
            if (stacks) foreach (Transform s in stacks.transform) { var r = s.GetComponent<Renderer>(); if (r) occ.Add((new Vector3(r.bounds.center.x, r.bounds.min.y + 3, r.bounds.center.z), Mathf.Max(r.bounds.extents.x, r.bounds.extents.z) * 1.15f, .8f)); }
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.sharedMaterial) continue; var n = r.sharedMaterial.name;
                if (r.name == "Real sea stack blocks" || (n.StartsWith("LK_ROCK") && r.bounds.size.magnitude < 25)) occ.Add((r.bounds.center, Mathf.Max(r.bounds.extents.x, r.bounds.extents.z) * 1.3f, .7f));
                else if (r.name == "Lighthouse tower" || r.name == "Keeper's cottage") occ.Add((new Vector3(r.bounds.center.x, r.bounds.min.y + 1, r.bounds.center.z), Mathf.Max(r.bounds.extents.x, r.bounds.extents.z) * 1.6f, .55f));
            }
            var cells = new Dictionary<Vector2Int, (List<Vector3> v, List<Vector2> uv, List<Color> c, List<int> i)>();
            int blobs = 0; const int N = 4;   // a 5 x 5 vertex grid draped on the ground
            foreach (var (c, rad, str) in occ)
            {
                if (rad < .4f || rad > 40) continue;
                if (!CliffsideGround.Height(c, out float gy0, c.y + 6, c.y - 30)) continue;   // on land only
                var hit0 = new RaycastHit { point = new Vector3(c.x, gy0, c.z) };
                var key = new Vector2Int(Mathf.FloorToInt(c.x / 120), Mathf.FloorToInt(c.z / 120));
                if (!cells.TryGetValue(key, out var cell)) cells[key] = cell = (new List<Vector3>(), new List<Vector2>(), new List<Color>(), new List<int>());
                int o = cell.v.Count; float R = rad * 1.25f;
                for (int y = 0; y <= N; y++)
                    for (int x = 0; x <= N; x++)
                    {
                        var p = new Vector3(c.x + (x / (float)N * 2 - 1) * R, hit0.point.y, c.z + (y / (float)N * 2 - 1) * R);
                        if (CliffsideGround.Height(p, out float gy, hit0.point.y + 8, hit0.point.y - 12)) p.y = gy;
                        cell.v.Add(p + Vector3.up * .04f); cell.uv.Add(new Vector2(x / (float)N, y / (float)N)); cell.c.Add(new Color(1, 1, 1, str));
                    }
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { int a = o + y * (N + 1) + x; cell.i.Add(a); cell.i.Add(a + N + 1); cell.i.Add(a + 1); cell.i.Add(a + 1); cell.i.Add(a + N + 1); cell.i.Add(a + N + 2); }
                blobs++;
            }
            foreach (var kv in cells)
            {
                var m = new Mesh { name = "Cliffside contact shadows", indexFormat = IndexFormat.UInt32 };
                m.SetVertices(kv.Value.v); m.SetUVs(0, kv.Value.uv); m.SetColors(kv.Value.c); m.SetTriangles(kv.Value.i, 0); m.RecalculateBounds(); owned.Add(m);
                var go = new GameObject("Cliffside contact shadows"); go.transform.SetParent(transform, false); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = blob;
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off;
            }
            Debug.Log($"[CliffsideLife] {blobs} contact shadows in {cells.Count} cells");
        }

        void OnDestroy() { foreach (var m in owned) if (m) Destroy(m); }
    }
}

namespace GolfArcade.Course
{
    /// Ground height from the hole's own render meshes (turf, sand, rock, cliffs) on a scratch layer, so the answer does not
    /// depend on which physics colliders a course happens to carry. Begin, query, End.
    public static class CliffsideGround
    {
        const int Layer = 29;
        static readonly List<GameObject> probes = new();
        public static void Begin(GameObject model)
        {
            End();
            var root = model ? model.transform.root : null;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (!r.enabled || !m || !m.shader) continue;
                string s = m.shader.name; if (s != "GolfArcade/GolfGround" && s != "GolfArcade/GolfRock" && !s.StartsWith("GolfArcade/DreamCoast") && s != "GolfArcade/DreamSurface") continue;
                if (r.name.StartsWith("Real sea stack") || r.name.StartsWith("Lighthouse")) continue;
                if (r.name.StartsWith("Dream catalogue") || (r.transform.parent && r.transform.parent.name.StartsWith("ROCK_NEEDLE"))) continue;   // toy rocks being rebuilt
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || r.bounds.size.x > 2000) continue;
                var g = new GameObject("CLIFFSIDE_GROUND_PROBE") { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
                g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale;
                g.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; probes.Add(g);
            }
            Physics.SyncTransforms();
        }
        /// The highest ground under (x, z) between `below` and `above`; false over the sea / nothing.
        public static bool Height(Vector3 at, out float y, float above = 300, float below = -5)
        {
            y = 0;
            if (Physics.Raycast(new Vector3(at.x, above, at.z), Vector3.down, out var h, above - below, 1 << Layer, QueryTriggerInteraction.Ignore)) { y = h.point.y; return y > .5f; }
            return false;
        }
        public static void End() { foreach (var g in probes) if (g) Object.DestroyImmediate(g); probes.Clear(); Physics.SyncTransforms(); }
    }
}
