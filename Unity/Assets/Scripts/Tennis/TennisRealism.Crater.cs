using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Tennis
{
    /// The crater made real: the toy cone and its blob smoke are replaced by a real stratovolcano (eroded concave cone,
    /// branching gullies, a glowing summit crater, one long active lava river and short ones with cooled black halos, on
    /// the rock photo graded basalt/ash/scoria: the golf session's RealVolcano shader) with a billowing ash column lit
    /// from below and volcanic lightning (its VolcanoPlume); the lava lake takes the real crust (GolfLava _RealCrust:
    /// drifting black plates, glowing seams); the crater walls, ledges and keel are photographed basalt; the deck is honed
    /// basalt; embers are small orange sparks, not yellow dots that read as balls.
    public sealed partial class TennisRealism
    {
        partial void CraterParts()
        {
            CraterVolcano();
            CraterRock();
            CraterLake();
            CraterEmbers();
        }

        void CraterSweep()
        {
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                var n = r.name;
                if (n == "Majestic volcano cone" || n == "Majestic ash plume" || n.StartsWith("Majestic lightning")) r.enabled = false;
            }
        }

        // ----------------------------------------------------------------------- the volcano
        void CraterVolcano()
        {
            // Majestic's cone stands at (4,-46,168), radius 118, height 82 (MajesticVolcano.Build): the real one replaces it
            var foot = new Vector3(4, -52, 172);
            float R = 150, H = 100;
            var face = new Vector3(0, 0, -11) - foot; face.y = 0; face.Normalize();
            var go = Cone("Real volcano", foot, R, H, face, 260, 110, 3, 1);
            go.transform.SetParent(root, true);
            var crater = foot + Vector3.up * H * .985f;
            var plume = new GameObject("Real ash column").AddComponent<GolfArcade.Course.VolcanoPlume>();
            plume.transform.position = Vector3.zero; owned.Add(plume.gameObject);
            plume.Init(crater, R * .07f, H * 2.8f, new Vector3(.75f, 0, .35f).normalized, R * 1.1f, 90, 34f, new Color(.27f, .25f, .25f), 1.1f, .95f);
            Debug.Log("[TennisRealism] crater: real volcano + ash column");
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        static float Around(float a, float v, float freq, float seed)
        {
            float u = a / (Mathf.PI * 2);
            float n0 = Mathf.PerlinNoise(u * freq + seed, v), n1 = Mathf.PerlinNoise((u - 1) * freq + seed, v);
            return Mathf.Lerp(n0, n1, u);
        }

        /// The golf session's stratovolcano (MagmaBackdrop.Cone), rebuilt here in metres: vertex colour r = hot lava,
        /// g = cooled flow, b = oxidised scoria, a = crater glow (what RealVolcano.shader reads).
        GameObject Cone(string name, Vector3 foot, float R, float H, Vector3 face, int seg, int rings, int flows, int craterGlow)
        {
            float sc = .075f, depth = H * .085f;
            var v = new Vector3[(seg + 1) * (rings + 1)]; var c = new Color[v.Length]; var uv = new Vector2[v.Length];
            float faceA = Mathf.Atan2(face.z, face.x);
            var rng = new System.Random(911);
            float R01() => (float)rng.NextDouble();
            var flowA = new float[flows]; var flowLen = new float[flows]; var flowPhase = new float[flows];
            for (int f = 0; f < flows; f++)
            {
                flowA[f] = faceA + (f - (flows - 1) * .5f) * .42f + (R01() - .5f) * .2f;
                flowLen[f] = f == 0 ? .6f + R01() * .2f : .18f + R01() * .3f; flowPhase[f] = R01() * 10;
            }
            float seed = R01() * 50;
            for (int j = 0; j <= rings; j++)
            {
                float s = Mathf.Pow(j / (float)rings, 1.25f);
                for (int k = 0; k <= seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2;
                    float h, r = s * R;
                    if (s < sc) { float q = s / sc; h = H - depth * (1 - q * q); }
                    else
                    {
                        float t = (s - sc) / (1 - sc);
                        h = H * (.55f * Mathf.Pow(1 - t, 3.2f) + .45f * Mathf.Pow(1 - t, 1.6f));
                        h += H * .012f * Mathf.Exp(-Mathf.Pow((s - sc) / .012f, 2));
                        float freq = Mathf.Lerp(26, 64, t);
                        float ridge = 1 - Mathf.Abs(Around(a, s * 3.2f, freq, seed) * 2 - 1);
                        float ridge2 = 1 - Mathf.Abs(Around(a, s * 6f + 3, freq * 2.1f, seed + 9) * 2 - 1);
                        float gully = Mathf.Pow(ridge, 5) * .65f + Mathf.Pow(ridge2, 6) * .35f;
                        float gDepth = H * .11f * Smooth(.0f, .2f, t) * (1 - Smooth(.7f, 1f, t)) * Mathf.Lerp(1.2f, .6f, t);
                        h -= gully * gDepth;
                        h += H * .05f * (Around(a, s * 1.3f, 5, seed + 21) - .5f) * Smooth(.1f, .5f, t);
                        r *= 1 + .14f * (Around(a, .3f, 2.3f, seed + 61) - .5f) + .06f * (Around(a, s * 2f, 7, seed + 33) - .5f) + .025f * (Around(a, s * 7f, 23, seed + 41) - .5f);
                        h += H * .09f * Mathf.Exp(-Mathf.Pow((t - .38f) / .1f, 2)) * Mathf.Pow(Mathf.Max(0, Mathf.Cos(a - seed)), 3);
                        if (t > .88f) h -= H * .04f * (t - .88f) / .12f;
                    }
                    var col = new Color(0, 0, 0, 0);
                    if (s < sc) col.a = craterGlow * Mathf.Lerp(1, .2f, s / sc);
                    col.b = Mathf.Clamp01((1 - Smooth(.1f, .3f, s)) * .7f + (Around(a, s * 4, 9, seed + 55) - .55f) * .5f) * (s > sc ? 1 : .4f);
                    for (int f = 0; f < flows; f++)
                    {
                        if (s < sc) continue;
                        float t = (s - sc) / (1 - sc);
                        float fa = flowA[f] + .16f * Mathf.Sin(t * 9 + flowPhase[f]) + .08f * Mathf.Sin(t * 23 + flowPhase[f] * 2);
                        float d = Mathf.DeltaAngle(a * Mathf.Rad2Deg, fa * Mathf.Rad2Deg) * Mathf.Deg2Rad * Mathf.Max(r, 1);
                        float w = R * (.0035f + .011f * t);
                        float alive = 1 - Smooth(flowLen[f] - .12f, flowLen[f], t);
                        float hot = Mathf.Exp(-(d * d) / (w * w)) * alive * Mathf.Lerp(1, .55f, t) * (f == 0 ? 1 : 1 - Smooth(.15f, .45f, t));
                        float cool = Mathf.Exp(-(d * d) / (w * w * 7)) * (1 - Smooth(flowLen[f] + .05f, flowLen[f] + .25f, t));
                        col.r = Mathf.Max(col.r, hot); col.g = Mathf.Max(col.g, cool * .9f);
                        h += H * .004f * cool;
                    }
                    if (s > sc)
                    {
                        float old = Mathf.Pow(Mathf.Max(0, Around(a, s * 1.6f, 18, seed + 71) - .62f) / .38f, 1.5f) * Smooth(.1f, .3f, s) * (1 - Smooth(.7f, .95f, s));
                        col.g = Mathf.Max(col.g, old * .85f);
                    }
                    int ix = j * (seg + 1) + k;
                    v[ix] = new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r); c[ix] = col; uv[ix] = new Vector2(k / (float)seg, s);
                }
            }
            var tri = new int[seg * rings * 6]; int q2 = 0;
            for (int j = 0; j < rings; j++)
                for (int k = 0; k < seg; k++)
                {
                    int a0 = j * (seg + 1) + k, a1 = a0 + 1, b0 = a0 + seg + 1, b1 = b0 + 1;
                    tri[q2++] = a0; tri[q2++] = a1; tri[q2++] = b0; tri[q2++] = a1; tri[q2++] = b1; tri[q2++] = b0;
                }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = v; mesh.colors = c; mesh.uv = uv; mesh.triangles = tri;
            mesh.RecalculateNormals();
            var nn = mesh.normals;
            for (int j = 0; j <= rings; j++) { int a0 = j * (seg + 1), a1 = a0 + seg; var m = (nn[a0] + nn[a1]).normalized; nn[a0] = nn[a1] = m; }
            mesh.normals = nn; mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject(name); go.transform.position = foot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = new Material(Resources.Load<Shader>("Course/Shaders/RealVolcano")) { name = "Real volcano (tennis)" }; owned.Add(mat);
            mat.SetTexture("_RockMap", Resources.Load<Texture2D>("MapPolish/WildRock_C"));
            mat.SetTexture("_RockNormal", Resources.Load<Texture2D>("MapPolish/WildRock_N"));
            mat.SetFloat("_Scale", .014f);
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            return go;
        }

        // ----------------------------------------------------------------------- rock, deck, lake, embers
        void CraterRock()
        {
            // basalt photo, graded dark (the Poly Haven rock scan already in the project as WildRock)
            var basalt = PhotoMat("Real crater basalt", "WildRock", new Color(.233f, .146f, .084f), new Color(.085f, .076f, .074f), .09f, .18f, 1.2f);
            basalt.SetFloat("_Variation", .35f);
            var deck = PhotoMat("Real honed basalt deck", "WildRock", new Color(.233f, .146f, .084f), new Color(.06f, .056f, .06f), .6f, .45f, .6f);
            deck.SetFloat("_TopOnly", 1);
            // the crater walls are hundreds of metres: the same basalt at a larger repeat, a touch of oxidised red
            var wall = PhotoMat("Real crater walls", "WildRock", new Color(.233f, .146f, .084f), new Color(.11f, .085f, .078f), .025f, .15f, 1.4f);
            wall.SetFloat("_Variation", .5f);
            int n = 0;
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                string nm = r.name; Material to = null;
                string mn = r.sharedMaterial ? r.sharedMaterial.name : "";
                if (nm == "Ledge rocks" || nm == "Rock keel" || mn.StartsWith("Volcanic")) to = basalt;
                else if (nm.StartsWith("Bowl ")) to = wall;
                else if (nm == "Obsidian deck" || nm == "Channel kerbs") to = deck;
                if (!to) continue;
                var mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = to; r.sharedMaterials = mats; n++;
            }
            Debug.Log($"[TennisRealism] crater: {n} rock meshes on photographed basalt");
        }

        void CraterLake()
        {
            var shader = Resources.Load<Shader>("Course/Shaders/GolfLava");
            if (!shader) return;
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name != "Lava lake" || !r.sharedMaterial) continue;
                var old = r.sharedMaterial;
                var m = new Material(shader) { name = "Real lava lake crust" }; owned.Add(m);
                // the golf lava photo maps (its own Lava_C/E/N): the tennis crust texture was a regular Voronoi cell pattern
                var lc = Resources.Load<Texture2D>("Course/Look/Lava_C"); var le = Resources.Load<Texture2D>("Course/Look/Lava_E"); var ln = Resources.Load<Texture2D>("Course/Look/Lava_N");
                if (lc) m.SetTexture("_BaseMap", lc); else if (old.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", old.GetTexture("_BaseMap"));
                if (le) m.SetTexture("_EmissionMap", le); else if (old.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", old.GetTexture("_EmissionMap"));
                if (ln) m.SetTexture("_BumpMap", ln);
                m.SetFloat("_WorldUV", 1); m.SetFloat("_WorldTile", .042f); m.SetFloat("_PlateScale", 30);
                m.SetFloat("_RealCrust", 1); if (m.HasProperty("_HotBoost")) m.SetFloat("_HotBoost", 2.2f);
                r.sharedMaterial = m;
                var flow = r.GetComponent<TennisVenueFx.LavaFlow>(); if (flow) flow.enabled = false;
            }
        }

        void CraterEmbers()
        {
            foreach (var ps in arena.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.name == "Lava fountain")
                {
                    // spatter, not glowing beach balls: smaller clots that cool orange to dark red
                    var fm = ps.main; fm.startSize = new ParticleSystem.MinMaxCurve(.35f, 1.1f);
                    var col = ps.colorOverLifetime; col.enabled = true; var gr = new Gradient();
                    gr.SetKeys(new[] { new GradientColorKey(new Color(1f, .62f, .25f), 0), new GradientColorKey(new Color(.95f, .28f, .05f), .3f), new GradientColorKey(new Color(.35f, .05f, .02f), 1) },
                               new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.85f, .6f), new GradientAlphaKey(0, 1) });
                    col.color = gr;
                    var fr = ps.GetComponent<ParticleSystemRenderer>(); if (fr) { fr.renderMode = ParticleSystemRenderMode.Stretch; fr.velocityScale = .05f; fr.lengthScale = 1.2f; }
                    ps.Clear(true); ps.Play(true);
                    continue;
                }
                if (ps.name != "Embers") continue;
                var main = ps.main;
                main.startSize = new ParticleSystem.MinMaxCurve(.04f, .11f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .42f, .10f), new Color(.9f, .22f, .04f));
                var em = ps.emission; em.rateOverTimeMultiplier *= .5f;
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                if (pr && pr.sharedMaterial) { var m = new Material(pr.sharedMaterial) { name = "Real embers" }; owned.Add(m); if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(1.6f, .55f, .12f, 1)); pr.sharedMaterial = m; pr.maxParticleSize = .02f; }
                ps.Clear(true); ps.Play(true);
            }
        }
    }
}
