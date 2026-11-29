using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// map-polish wildisles2 (11-24): the Wild Isles far island made real. The kit's TwinFallsIsle (a smooth two-tier
    /// cake, pale-green blobs, a temple on top and two flat white strips for falls; MajesticHoleKit puts one 650-720 yd off
    /// every Wild Isles tee and one right behind hole 19's green) is hidden, and in its place stands a tropical table
    /// island built the way they are: a jungle-topped plateau ringed by sheer fluted cliffs, a vegetated ledge halfway,
    /// a second cliff band, then a talus apron and a pale waterline. Twin falls drop from a notch in the rim to the ledge
    /// and again to the sea, as white aerated streaks racing down (RealFalls), with spray boiling off their feet (RealMist).
    /// The rock is the Wild Isles rock scan, the canopy the leaf scan over a crown-and-gap pattern (RealIsland), and it
    /// carries its own aerial perspective toward the photographed horizon. Visual only: nothing here has a collider.
    /// GOLF_WILD_BACKDROP=0 keeps the kit island.
    public sealed class WildIslesBackdrop : MonoBehaviour
    {
        public Hole hole;
        float started; bool built;
        readonly List<Object> owned = new();

        public static void Attach(GameObject model, Hole hole)
        {
            if (System.Environment.GetEnvironmentVariable("GOLF_WILD_BACKDROP") == "0" || !WildIslesRealism.Enabled) return;
            var b = model.GetComponent<WildIslesBackdrop>() ?? model.AddComponent<WildIslesBackdrop>();
            b.hole = hole; b.started = Time.realtimeSinceStartup;
        }

        void Update()
        {
            if (built) return;
            var kits = new List<GameObject>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name == "Majestic TwinFallsIsle") kits.Add(t.gameObject);
            if (kits.Count == 0 && Time.realtimeSinceStartup - started < 8f) return;
            built = true;
            Vector3 tee = HoleView.ToWorld(hole.Tee);
            if (kits.Count == 0) Debug.Log("[WildBackdrop] no kit island on this hole");
            foreach (var kit in kits) Replace(kit, tee);
            var dir = System.Environment.GetEnvironmentVariable("GOLF_BACKDROP_STILLS");
            if (!string.IsNullOrEmpty(dir) && islands.Count > 0) { var st = gameObject.AddComponent<IslandStills>(); st.dir = dir; st.tee = tee; st.isl = islands[0]; }
        }

        readonly List<(Vector3 foot, float R, float H)> islands = new();

        void Replace(GameObject kit, Vector3 tee)
        {
            var bounds = new Bounds(); bool any = false;
            foreach (var r in kit.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("_LOD2") || r.name.Contains("Impostor")) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!any) return;
            foreach (var lg in kit.GetComponentsInChildren<LODGroup>(true)) lg.enabled = false;
            foreach (var r in kit.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var foot = new Vector3(bounds.center.x, kit.transform.position.y, bounds.center.z);
            // the kit's bounds include the temple on top: a real table island is broader than it is tall
            float R = Mathf.Max(bounds.size.x, bounds.size.z) * .5f * 1.35f, H = (bounds.max.y - foot.y) * .56f;
            var toTee = tee - foot; toTee.y = 0; var face = toTee.normalized;
            Debug.Log($"[WildBackdrop] island at {foot} radius {R:F0} yd, height {H:F0} yd, {toTee.magnitude:F0} yd from the tee");
            Island(foot, R, H, face);
            islands.Add((foot, R, H));
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        static float Around(float a, float v, float freq, float seed)
        {
            float u = a / (Mathf.PI * 2);
            float n0 = Mathf.PerlinNoise(u * freq + seed, v), n1 = Mathf.PerlinNoise((u - 1) * freq + seed, v);
            return Mathf.Lerp(n0, n1, u);
        }

        // radial profile: where each zone ends (fraction of R), per angle
        struct Rim { public float plateau, cliff1, ledge, cliff2, apron; }

        void Island(Vector3 foot, float R, float H, Vector3 face)
        {
            int seg = 300, rings = 110;
            float faceA = Mathf.Atan2(face.z, face.x);
            float seed = (foot.x * .013f + foot.z * .007f) % 50;
            float[] fallA = { faceA - .055f, faceA + .07f };
            float fallW = .022f;   // radians half-width of a fall's notch
            Rim RimAt(float a)
            {
                float lobe = .10f * (Around(a, .2f, 3, seed) - .5f) + .05f * (Around(a, 1.1f, 7, seed + 3) - .5f);
                float flute = .022f * (Around(a, 2.3f, 70, seed + 9) - .5f) + .012f * (Around(a, 4.1f, 150, seed + 13) - .5f);
                var r = new Rim();
                r.plateau = .30f + lobe + flute;
                r.cliff1 = r.plateau + .075f + .03f * Around(a, 5.5f, 20, seed + 5);
                r.ledge = r.cliff1 + .10f + .05f * (Around(a, 6.1f, 9, seed + 17) - .3f) + flute * .6f;
                r.cliff2 = r.ledge + .085f + .03f * Around(a, 7.3f, 25, seed + 23);
                r.apron = r.cliff2 + .19f + .05f * (Around(a, 8.2f, 6, seed + 29) - .5f);
                return r;
            }
            float FallNear(float a)
            {
                float best = 0;
                foreach (var f in fallA) { float d = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, f * Mathf.Rad2Deg) * Mathf.Deg2Rad); best = Mathf.Max(best, Mathf.Exp(-(d * d) / (fallW * fallW))); }
                return best;
            }
            float lipH = H * .965f, ledgeH = H * .56f, ledgeLow = H * .49f, baseH = H * .07f;
            var v = new Vector3[(seg + 1) * (rings + 1)]; var c = new Color[v.Length];
            for (int j = 0; j <= rings; j++)
            {
                float s = j / (float)rings;
                for (int k = 0; k <= seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2;
                    var rim = RimAt(a); float fall = FallNear(a);
                    float h; var col = new Color(0, 0, 0, 0);
                    if (s <= rim.plateau)
                    {
                        float t = s / rim.plateau;
                        // the top is not a table: karst knobs and a ridge rise out of the jungle
                        float knob = Mathf.Pow(Mathf.PerlinNoise(Mathf.Cos(a) * t * 2.2f + seed, Mathf.Sin(a) * t * 2.2f + 7), 2.2f);
                        h = lipH + H * .05f * (1 - t * t) + H * .30f * knob * Smooth(.15f, .7f, 1 - t) + H * .03f * (Mathf.PerlinNoise(a * 3 + seed, t * 4) - .5f);
                        h -= H * .025f * fall * Smooth(.55f, 1f, t);   // the river channel to the lip
                        col.a = 1;
                    }
                    else if (s <= rim.cliff1)
                    {
                        float t = (s - rim.plateau) / (rim.cliff1 - rim.plateau);
                        // sheer face with a slight overhang near the top and a steep foot
                        float drop = Mathf.Pow(t, .55f);
                        h = Mathf.Lerp(lipH - H * .025f * fall, ledgeH, drop);
                        col.b = 1; col.r = fall * (1 - t * .2f);
                    }
                    else if (s <= rim.ledge)
                    {
                        float t = (s - rim.cliff1) / (rim.ledge - rim.cliff1);
                        h = Mathf.Lerp(ledgeH, ledgeLow, t) + H * .015f * (Around(a, s * 9, 30, seed + 41) - .5f);
                        h -= H * .012f * fall;   // the plunge pool and the stream across the ledge
                        col.a = .6f; col.r = fall * .5f;
                    }
                    else if (s <= rim.cliff2)
                    {
                        float t = (s - rim.ledge) / (rim.cliff2 - rim.ledge);
                        h = Mathf.Lerp(ledgeLow, baseH, Mathf.Pow(t, .6f));
                        col.b = 1; col.r = fall;
                    }
                    else if (s <= rim.apron)
                    {
                        float t = (s - rim.cliff2) / (rim.apron - rim.cliff2);
                        h = Mathf.Lerp(baseH, H * .004f, Mathf.Pow(t, .7f)) + H * .02f * (Around(a, s * 5, 18, seed + 51) - .5f) * (1 - t);
                        col.a = .4f * (1 - t); col.g = Smooth(.6f, .95f, t);
                    }
                    else
                    {
                        float t = (s - rim.apron) / Mathf.Max(.001f, 1 - rim.apron);
                        h = Mathf.Lerp(H * .004f, -H * .08f, t); col.g = 1;
                    }
                    // fluting on the faces: vertical grooves push the wall in and out a little
                    float r = s * R;
                    int ix = j * (seg + 1) + k;
                    v[ix] = new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r); c[ix] = col;
                }
            }
            var tri = new int[seg * rings * 6]; int q = 0;
            for (int j = 0; j < rings; j++)
                for (int k = 0; k < seg; k++)
                {
                    int a0 = j * (seg + 1) + k, a1 = a0 + 1, b0 = a0 + seg + 1, b1 = b0 + 1;
                    tri[q++] = a0; tri[q++] = a1; tri[q++] = b0; tri[q++] = a1; tri[q++] = b1; tri[q++] = b0;
                }
            // rings are spaced in s, but the cliffs sit in narrow s bands: remap each angle's vertices so that every zone
            // gets rings in proportion to its slope length (otherwise a 30 yd cliff is one quad tall)
            Respace(v, c, seg, rings);
            var mesh = new Mesh { name = "Wild island", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = v; mesh.colors = c; mesh.triangles = tri;
            mesh.RecalculateNormals();
            var nn = mesh.normals;
            for (int j = 0; j <= rings; j++) { int a0 = j * (seg + 1), a1 = a0 + seg; var m = (nn[a0] + nn[a1]).normalized; nn[a0] = nn[a1] = m; }
            mesh.normals = nn; mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Wild island"); go.transform.SetPositionAndRotation(foot, Quaternion.identity);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            var mat = IslandMaterial();
            if (hole != null && (hole.Number == 17 || hole.Number == 18)) { mat = new Material(mat) { name = "Wild island " + hole.Number }; WildIslesRealism.Regional(mat); owned.Add(mat); }
            mr.sharedMaterial = mat;
            owned.Add(go);
            // pass 3 LOD: past ~500 yd (every tee view) a quarter-resolution copy: same silhouette, 1/4 the triangles
            {
                int s2 = seg / 2, r2 = rings / 2; var fv = new Vector3[(s2 + 1) * (r2 + 1)]; var fc = new Color[fv.Length]; var fn = new Vector3[fv.Length];
                for (int j = 0; j <= r2; j++) for (int k = 0; k <= s2; k++) { int src = Mathf.Min(rings, j * 2) * (seg + 1) + Mathf.Min(seg, k * 2), dst = j * (s2 + 1) + k; fv[dst] = v[src]; fc[dst] = c[src]; fn[dst] = nn[src]; }
                var ft = new int[s2 * r2 * 6]; int fq = 0;
                for (int j = 0; j < r2; j++) for (int k = 0; k < s2; k++) { int a0 = j * (s2 + 1) + k, a1 = a0 + 1, b0 = a0 + s2 + 1, b1 = b0 + 1; ft[fq++] = a0; ft[fq++] = a1; ft[fq++] = b0; ft[fq++] = a1; ft[fq++] = b1; ft[fq++] = b0; }
                var far = new Mesh { name = "Wild island (far)", indexFormat = IndexFormat.UInt32 }; far.vertices = fv; far.colors = fc; far.normals = fn; far.triangles = ft; far.RecalculateBounds(); owned.Add(far);
                var fgo = new GameObject("Wild island far"); fgo.transform.SetParent(go.transform, false); fgo.AddComponent<MeshFilter>().sharedMesh = far;
                var fr = fgo.AddComponent<MeshRenderer>(); fr.shadowCastingMode = ShadowCastingMode.Off; fr.receiveShadows = false; fr.sharedMaterial = mat;
                var lg = go.AddComponent<LODGroup>(); lg.SetLODs(new[] { new LOD(.9f, new Renderer[] { mr }), new LOD(.001f, new Renderer[] { fr }) }); lg.RecalculateBounds();
            }

            // the falls: lip -> ledge, ledge edge -> sea
            foreach (var fa in fallA)
            {
                var rim = RimAt(fa); var dirOut = new Vector3(Mathf.Cos(fa), 0, Mathf.Sin(fa));
                float w = R * .034f;
                Fall(foot, dirOut, rim.plateau * R, lipH - H * .03f, rim.cliff1 * R, ledgeH - H * .01f, w);
                Fall(foot, dirOut, rim.ledge * R, ledgeLow - H * .012f, rim.cliff2 * R, baseH * .4f, w * 1.25f);
                Mist(foot + dirOut * (rim.cliff1 * R + 3) + Vector3.up * (ledgeH - H * .01f), w * 1.1f, H * .16f);
                Mist(foot + dirOut * (rim.cliff2 * R + 4) + Vector3.up * (baseH * .3f), w * 1.5f, H * .22f);
            }
        }

        /// Even out each spoke: vertex j sits at arc-length j/rings along the spoke's profile, not at s = j/rings.
        static void Respace(Vector3[] v, Color[] c, int seg, int rings)
        {
            var len = new float[rings + 1]; var src = new Vector3[rings + 1]; var srcC = new Color[rings + 1];
            for (int k = 0; k <= seg; k++)
            {
                len[0] = 0;
                for (int j = 0; j <= rings; j++) { src[j] = v[j * (seg + 1) + k]; srcC[j] = c[j * (seg + 1) + k]; }
                for (int j = 1; j <= rings; j++)
                {
                    var d = src[j] - src[j - 1];
                    len[j] = len[j - 1] + Mathf.Sqrt(d.x * d.x + d.z * d.z + 1.6f * d.y * d.y);
                }
                float total = len[rings]; int seek = 0;
                for (int j = 0; j <= rings; j++)
                {
                    // mix arc-length (cliffs get rings) with the original spacing (the plateau keeps some)
                    float want = Mathf.Lerp(j / (float)rings * total, len[j], .25f);
                    while (seek < rings - 1 && len[seek + 1] < want) seek++;
                    float t = Mathf.Clamp01((want - len[seek]) / Mathf.Max(1e-4f, len[seek + 1] - len[seek]));
                    v[j * (seg + 1) + k] = Vector3.Lerp(src[seek], src[seek + 1], t); c[j * (seg + 1) + k] = Color.Lerp(srcC[seek], srcC[seek + 1], t);
                }
            }
        }

        void Fall(Vector3 foot, Vector3 dirOut, float rTop, float hTop, float rBottom, float hBottom, float w)
        {
            int n = 28; var side = Vector3.Cross(Vector3.up, dirOut);
            var verts = new Vector3[(n + 1) * 2]; var uv = new Vector2[verts.Length]; var uv2 = new Vector2[verts.Length]; var nrm = new Vector3[verts.Length];
            float drop = hTop - hBottom;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n; float yd = drop * t;
                float off = 1.2f + Mathf.Min(drop * .08f, 1.1f * Mathf.Sqrt(yd));   // the sheet leaves the lip and arcs out as it falls
                float r = Mathf.Lerp(rTop, Mathf.Max(rTop, rBottom * .98f), t * t) + off;
                float half = w * (.65f + .7f * t);
                var p = foot + dirOut * r + Vector3.up * (hTop - yd);
                verts[i * 2] = p - side * half; verts[i * 2 + 1] = p + side * half;
                uv[i * 2] = new Vector2(0, yd); uv[i * 2 + 1] = new Vector2(1, yd);
                uv2[i * 2] = uv2[i * 2 + 1] = new Vector2(drop, 0);
                nrm[i * 2] = nrm[i * 2 + 1] = dirOut;
            }
            var tri = new int[n * 6]; int q = 0;
            for (int i = 0; i < n; i++) { int a = i * 2; tri[q++] = a; tri[q++] = a + 2; tri[q++] = a + 1; tri[q++] = a + 1; tri[q++] = a + 2; tri[q++] = a + 3; }
            var mesh = new Mesh { name = "Wild island fall" }; mesh.vertices = verts; mesh.uv = uv; mesh.uv2 = uv2; mesh.normals = nrm; mesh.triangles = tri; mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Wild island fall"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = FallMaterial(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            owned.Add(go);
        }

        void Mist(Vector3 at, float size, float rise)
        {
            int n = 22; var rng = new System.Random((int)(at.x * 7 + at.z * 13));
            var verts = new Vector3[n * 4]; var uv = new Vector2[n * 4]; var uv2 = new Vector2[n * 4]; var uv3 = new Vector2[n * 4]; var tri = new int[n * 6];
            Vector2[] corners = { new(-1, -1), new(1, -1), new(-1, 1), new(1, 1) };
            for (int i = 0; i < n; i++)
            {
                var p = at + new Vector3((float)rng.NextDouble() - .5f, 0, (float)rng.NextDouble() - .5f) * size;
                for (int k = 0; k < 4; k++)
                {
                    verts[i * 4 + k] = p; uv[i * 4 + k] = corners[k];
                    uv2[i * 4 + k] = new Vector2(i / (float)n, size * (.8f + (float)rng.NextDouble() * .6f));
                    uv3[i * 4 + k] = new Vector2(rise * (.6f + (float)rng.NextDouble() * .6f), size * 1.5f);
                }
                int b = i * 4; tri[i * 6] = b; tri[i * 6 + 1] = b + 2; tri[i * 6 + 2] = b + 1; tri[i * 6 + 3] = b + 1; tri[i * 6 + 4] = b + 2; tri[i * 6 + 5] = b + 3;
            }
            var mesh = new Mesh { name = "Wild island mist" }; mesh.vertices = verts; mesh.uv = uv; mesh.uv2 = uv2; mesh.SetUVs(2, uv3); mesh.triangles = tri;
            mesh.bounds = new Bounds(at + Vector3.up * rise * .5f, new Vector3(size * 6, rise * 2 + size * 4, size * 6)); owned.Add(mesh);
            var go = new GameObject("Wild island mist"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = MistMaterial(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            owned.Add(go);
        }

        static Material islandMat, fallMat, mistMat;
        static readonly Vector3 RockMean = new(.2302f, .1437f, .0825f), LeafMean = new(.3125f, .2302f, .1017f);
        internal static Material IslandMaterial()
        {
            if (islandMat) return islandMat;
            islandMat = new Material(Resources.Load<Shader>("Course/Shaders/RealIsland")) { name = "Wild island" }; islandMat.SetFloat("_FarStart", 1100);
            islandMat.SetTexture("_RockMap", Resources.Load<Texture2D>("MapPolish/WildRock_C"));
            islandMat.SetTexture("_RockNormal", Resources.Load<Texture2D>("MapPolish/WildRock_N"));
            islandMat.SetTexture("_LeafMap", Resources.Load<Texture2D>("MapPolish/WildLeaves_C"));
            // grey limestone karst; deep tropical canopy (linear gains on the scans' means)
            islandMat.SetColor("_RockTint", new Color(.30f / RockMean.x, .285f / RockMean.y, .25f / RockMean.z).gamma);   // pale weathered limestone
            islandMat.SetColor("_LeafTint", new Color(.062f / LeafMean.x, .11f / LeafMean.y, .035f / LeafMean.z).gamma);   // sunlit tropical canopy
            return islandMat;
        }
        static Material FallMaterial() => fallMat ? fallMat : fallMat = new Material(Resources.Load<Shader>("Course/Shaders/RealFalls")) { name = "Wild island fall" };
        static Material MistMaterial() => mistMat ? mistMat : mistMat = new Material(Resources.Load<Shader>("Course/Shaders/RealMist")) { name = "Wild island mist" };

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }

        /// GOLF_BACKDROP_STILLS=<dir>: review stills of the island from the tee line, closer, and from the side.
        sealed class IslandStills : MonoBehaviour
        {
            public string dir; public Vector3 tee; public (Vector3 foot, float R, float H) isl; int frame;
            void LateUpdate()
            {
                if (++frame != 90) return;
                System.IO.Directory.CreateDirectory(dir);
                var cam = new GameObject("island stills cam").AddComponent<Camera>(); cam.enabled = false; cam.farClipPlane = 6000; cam.clearFlags = CameraClearFlags.Skybox;
                var target = isl.foot + Vector3.up * isl.H * .5f; var away = tee - isl.foot; away.y = 0; away.Normalize();
                void Shot(string name, Vector3 from, float fov)
                {
                    cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from)); cam.fieldOfView = fov;
                    var rt = RenderTexture.GetTemporary(1280, 720, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                    var tx = new Texture2D(1280, 720, TextureFormat.RGB24, false); var was = RenderTexture.active; RenderTexture.active = rt; tx.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tx.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tx.EncodeToJPG(90)); Destroy(tx);
                }
                Shot("island_tee_tele", tee + Vector3.up * 3, 12);
                Shot("island_close", isl.foot + away * isl.R * 2.4f + Vector3.up * isl.H * .4f, 40);
                var side = Vector3.Cross(Vector3.up, away);
                Shot("island_side", isl.foot + (away + side).normalized * isl.R * 3f + Vector3.up * isl.H * .5f, 40);
                Destroy(cam.gameObject);
                Debug.Log("[WildBackdrop] stills in " + dir);
            }
        }
    }
}
