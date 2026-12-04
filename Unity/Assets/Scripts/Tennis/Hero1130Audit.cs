#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace GolfArcade.Tennis
{
    /// RIP AUDIT 12-02 (work/sport-outfits-install-1202, editor only): counts what a viewer would see of skin that belongs under the clothes.
    /// Two renders per view, the hero alone (layer mask), flat ids + linear eye depth (Editor/Hero1130Audit/Hero1130Audit.shader):
    ///   A: body as the game draws it (skin, MARGIN = skin drawn under the cloth near its openings) + the body triangles the game hides
    ///      under the outfit (HOLE) + garments + everything else;  B: garments only (depth).
    ///   poke = MARGIN pixels with cloth 0..4 cm behind them along the view ray (skin out through the cloth)
    ///   hole = HOLE pixels (the hidden skin on screen = in the game, a see-through gap in the cloth / body)
    /// Blobs = 4-connected groups of >= MinBlob pixels. Hero ids from Hero1130Body (IdOf / MasksOf / Garments).
    public sealed class Hero1130Audit : IDisposable
    {
        public const float Bg = 0, Other = .1f, Skin = .25f, Margin = .5f, Hole = .75f, Garm = 1f;
        public int MinBlob = 3;
        public float PokeDepth = .04f;
        public struct Result { public int poke, pokeBlobs, hole, holeBlobs, reveal, heroPx, enclosed, enclosedBlobs; public int worstX, worstY; }
        readonly int res; readonly Camera cam; readonly RenderTexture rt; readonly Texture2D tex;
        readonly Material vcol, hole, garm, other, lining;
        readonly Dictionary<SkinnedMeshRenderer, Mesh> liningMesh = new Dictionary<SkinnedMeshRenderer, Mesh>();
        readonly Dictionary<MatchHeroLook, Mesh> auditMesh = new Dictionary<MatchHeroLook, Mesh>();

        public Hero1130Audit(int res = 512)
        {
            this.res = res;
            var sh = Shader.Find("Hidden/Hero1130Audit"); if (!sh) throw new Exception("Hidden/Hero1130Audit shader missing");
            Material M(float id, bool vc) { var m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave }; m.SetFloat("_AuditId", id); m.SetFloat("_UseVCol", vc ? 1 : 0); return m; }
            vcol = M(Skin, true); hole = M(Hole, false); garm = M(Garm, false); other = M(Other, false); lining = M(Garm, false); lining.SetFloat("_Lining", 1);
            cam = new GameObject("Hero1130Audit cam") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>(); cam.enabled = false;
            var d = cam.gameObject.AddComponent<UniversalAdditionalCameraData>(); d.renderPostProcessing = false; d.antialiasing = AntialiasingMode.None; d.renderShadows = false;
            cam.allowMSAA = false; cam.allowHDR = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.nearClipPlane = .03f; cam.farClipPlane = 30; cam.cullingMask = 1 << 31; cam.aspect = 1;
            rt = new RenderTexture(res, res, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { antiAliasing = 1, filterMode = FilterMode.Point };
            tex = new Texture2D(res, res, TextureFormat.RGBAFloat, false, true);
        }

        /// body copy: the drawn triangles (vertex colour: skin / margin) + submesh 1 = the triangles the outfit hides
        Mesh AuditMesh(MatchHeroLook look)
        {
            if (auditMesh.TryGetValue(look, out var m) && m) return m;
            var cur = look.body.sharedMesh; string id = Hero1130Body.IdOf(look);
            var full = id != null ? Resources.Load<Mesh>($"Hero1130/{id}/Hero1130_{id}_Mesh") : null;
            var drawn = new List<int>(); for (int s = 0; s < cur.subMeshCount; s++) drawn.AddRange(cur.GetTriangles(s));
            var drawnSet = new HashSet<(int, int, int)>(); for (int k = 0; k < drawn.Count; k += 3) drawnSet.Add(Key(drawn[k], drawn[k + 1], drawn[k + 2]));
            var hid = new List<int>();
            if (full && full.vertexCount == cur.vertexCount)
                for (int s = 0; s < full.subMeshCount; s++) { var t = full.GetTriangles(s); for (int k = 0; k < t.Length; k += 3) if (!drawnSet.Contains(Key(t[k], t[k + 1], t[k + 2]))) { hid.Add(t[k]); hid.Add(t[k + 1]); hid.Add(t[k + 2]); } }
            // margin = drawn skin within 2 rings of hidden skin, or tucked (the outfit's covered-but-drawn band)
            var (hidden, tuckIdx) = Hero1130Body.MasksOf(look);
            var mark = new bool[cur.vertexCount];
            if (hidden != null) foreach (var i in hidden) if (i < mark.Length) mark[i] = true;
            foreach (var i in hid) mark[i] = true;
            var adj = new List<int>[cur.vertexCount];
            for (int k = 0; k < drawn.Count; k += 3) for (int j = 0; j < 3; j++) { int a = drawn[k + j], b = drawn[k + (j + 1) % 3]; (adj[a] ??= new List<int>()).Add(b); (adj[b] ??= new List<int>()).Add(a); }
            var ring = (bool[])mark.Clone();
            for (int r = 0; r < 2; r++) { var nx = (bool[])ring.Clone(); for (int i = 0; i < ring.Length; i++) if (ring[i] && adj[i] != null) foreach (var j in adj[i]) nx[j] = true; ring = nx; }
            if (tuckIdx != null) foreach (var i in tuckIdx) if (i < ring.Length) ring[i] = true;
            var col = new Color[cur.vertexCount]; for (int i = 0; i < col.Length; i++) col[i] = new Color(ring[i] ? Margin : Skin, 0, 0, 1);
            m = Object.Instantiate(cur); m.name = cur.name + " (audit)"; m.hideFlags = HideFlags.HideAndDontSave; m.colors = col;
            m.subMeshCount = 2; m.SetTriangles(drawn, 0, false); m.SetTriangles(hid, 1, false);
            auditMesh[look] = m; return m;
        }
        static (int, int, int) Key(int a, int b, int c) { if (a > b) (a, b) = (b, a); if (b > c) (b, c) = (c, b); if (a > b) (a, b) = (b, a); return (a, b, c); }

        /// BAND 12-02: a garment copy whose submesh 1 = its LINING triangles (normal pointing at the nearest skin: the inner layer of a
        /// solidified shell). Without it, looking into a shell's sleeve / sock / leg opening, the far wall's lining faces the camera and the
        /// arm or leg correctly coming out of the opening counted as skin through the cloth. Single-layer garments have no lining: unchanged.
        Mesh LiningMesh(SkinnedMeshRenderer g, SkinnedMeshRenderer body)
        {
            if (liningMesh.TryGetValue(g, out var lm)) return lm;
            var gm = new Mesh(); g.BakeMesh(gm, true); var bm = new Mesh(); body.BakeMesh(bm, true);
            var gw = g.transform.localToWorldMatrix; var bw = body.transform.localToWorldMatrix;
            var gv = gm.vertices; var gn = gm.normals; var bv = bm.vertices; var bn = bm.normals;
            const float cell = .02f; var grid = new Dictionary<Vector3Int, List<int>>();
            Vector3Int K(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
            var bwp = new Vector3[bv.Length]; for (int i = 0; i < bv.Length; i++) { bwp[i] = bw.MultiplyPoint3x4(bv[i]); var k = K(bwp[i]); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(); l.Add(i); }
            var inner = new bool[gv.Length];
            for (int i = 0; i < gv.Length && i < gn.Length; i++)
            {
                var p = gw.MultiplyPoint3x4(gv[i]); var k = K(p); int best = -1; float bd = float.MaxValue;
                for (int r = 1; r <= 3 && best < 0; r++)
                    for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) for (int z = -r; z <= r; z++)
                        if (grid.TryGetValue(new Vector3Int(k.x + x, k.y + y, k.z + z), out var l)) foreach (var j in l) { float d = (bwp[j] - p).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                if (best >= 0) inner[i] = Vector3.Dot(gw.MultiplyVector(gn[i]).normalized, bw.MultiplyVector(bn[best]).normalized) < -.2f;
            }
            var src = g.sharedMesh; var outer = new List<int>(); var lin = new List<int>();
            for (int s = 0; s < src.subMeshCount; s++) { var t = src.GetTriangles(s); for (int k = 0; k + 2 < t.Length; k += 3) { int c = (inner[t[k]] ? 1 : 0) + (inner[t[k + 1]] ? 1 : 0) + (inner[t[k + 2]] ? 1 : 0); var dst = c >= 2 ? lin : outer; dst.Add(t[k]); dst.Add(t[k + 1]); dst.Add(t[k + 2]); } }
            Object.DestroyImmediate(gm); Object.DestroyImmediate(bm);
            if (lin.Count == 0) { liningMesh[g] = null; return null; }
            lm = Object.Instantiate(src); lm.name = src.name + " (audit lining)"; lm.hideFlags = HideFlags.HideAndDontSave;
            lm.subMeshCount = 2; lm.SetTriangles(outer, 0, false); lm.SetTriangles(lin, 1, false);
            liningMesh[g] = lm; return lm;
        }

        public Result Measure(MatchHeroLook look, Vector3 eye, Vector3 at, float fov, string visPng = null)
        {
            var root = look.transform;
            var rends = root.GetComponentsInChildren<Renderer>(false).Where(r => r && r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer) && !(r is TrailRenderer) && !(r is LineRenderer)).ToArray();
            var garments = new HashSet<Renderer>(Hero1130Body.Garments(look).Select(g => (Renderer)g.r).Where(r => r));
            var body = look.body; var am = AuditMesh(look);
            var layers = rends.ToDictionary(r => r, r => r.gameObject.layer);
            var mats = rends.ToDictionary(r => r, r => r.sharedMaterials);
            var bodyMesh = body.sharedMesh;
            var gMeshes = new Dictionary<SkinnedMeshRenderer, Mesh>();
            try
            {
                foreach (var r in rends)
                {
                    int n = Mathf.Max(1, r.sharedMaterials.Length);
                    if (r == body) { body.sharedMesh = am; r.sharedMaterials = new[] { vcol, hole }; }
                    else if (garments.Contains(r) && r is SkinnedMeshRenderer sg && LiningMesh(sg, body) is Mesh lm && lm)
                    { gMeshes[sg] = sg.sharedMesh; sg.sharedMesh = lm; sg.sharedMaterials = new[] { garm, lining }; }
                    else r.sharedMaterials = Enumerable.Repeat(garments.Contains(r) ? garm : other, n).ToArray();
                }
                cam.transform.position = eye; cam.transform.LookAt(at); cam.fieldOfView = fov;
                foreach (var r in rends) r.gameObject.layer = 31;
                var A = RenderPixels();
                foreach (var r in rends) r.gameObject.layer = garments.Contains(r) ? 31 : 30;
                var B = RenderPixels();
                // C: what the game draws (the hidden triangles left out): a hole is hidden skin on screen with nothing of the game's own
                // geometry close behind it (the dress inside the waist sits right behind its hidden skin: not a hole)
                body.sharedMesh = bodyMesh; body.sharedMaterials = Enumerable.Repeat(vcol, Mathf.Max(1, bodyMesh.subMeshCount)).ToArray();
                foreach (var r in rends) r.gameObject.layer = 31;
                var C = RenderPixels();
                var res0 = Count(A, B, C, visPng);
                return res0;
            }
            finally
            {
                foreach (var kv in layers) kv.Key.gameObject.layer = kv.Value;
                foreach (var kv in gMeshes) kv.Key.sharedMesh = kv.Value;
                foreach (var kv in mats) kv.Key.sharedMaterials = kv.Value;
                body.sharedMesh = bodyMesh;
            }
        }

        Color[] RenderPixels()
        {
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            var a = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, res, res), 0, 0); tex.Apply(false); RenderTexture.active = a;
            return tex.GetPixels();
        }

        public float HoleDepth = .03f;
        Result Count(Color[] A, Color[] B, Color[] C, string visPng)
        {
            int n = res * res; var poke = new bool[n]; var holeM = new bool[n]; var r = new Result();
            for (int i = 0; i < n; i++)
            {
                float id = A[i].r, d = A[i].g;
                if (id < .05f) continue;
                r.heroPx++;
                if (id > .62f && id < .87f)
                {
                    float cd = C[i].r > .05f ? C[i].g : float.MaxValue;
                    if (cd - d > HoleDepth) { holeM[i] = true; r.hole++; }
                    continue;
                }
                if (id > .45f && id <= .62f)
                {
                    float gd = B[i].r > .5f ? B[i].g : 0; bool outer = B[i].b > .5f;
                    if (gd > 0 && outer && gd - d > 0 && gd - d < PokeDepth) { poke[i] = true; r.poke++; } else r.reveal++;
                }
            }
            // enclosed: skin (any) whose 4-connected blob touches nothing but garment pixels = seen through a gap in the cloth
            var skinM = new bool[n]; for (int i = 0; i < n; i++) { float id = A[i].r; skinM[i] = id > .17f && id <= .62f; }
            r.enclosedBlobs = EnclosedBlobs(skinM, A, out r.enclosed);
            r.pokeBlobs = Blobs(poke, out var px1, out var py1); r.holeBlobs = Blobs(holeM, out var px2, out var py2);
            r.worstX = r.pokeBlobs > 0 ? px1 : px2; r.worstY = r.pokeBlobs > 0 ? py1 : py2;
            if (visPng != null && (r.pokeBlobs > 0 || r.holeBlobs > 0 || r.enclosedBlobs > 0))
            {
                var vis = new Texture2D(res, res, TextureFormat.RGB24, false); var px = new Color32[n];
                for (int i = 0; i < n; i++)
                {
                    float id = A[i].r;
                    px[i] = poke[i] ? new Color32(255, 0, 0, 255) : holeM[i] ? new Color32(255, 0, 255, 255) : id < .05f ? new Color32(30, 30, 30, 255) :
                            id > .87f ? new Color32(60, 110, 200, 255) : id > .37f ? new Color32(230, 190, 120, 255) : id > .17f ? new Color32(210, 170, 150, 255) : new Color32(90, 90, 90, 255);
                }
                vis.SetPixels32(px); vis.Apply(); Directory.CreateDirectory(Path.GetDirectoryName(visPng)); File.WriteAllBytes(visPng, vis.EncodeToPNG()); Object.DestroyImmediate(vis);
            }
            return r;
        }

        int EnclosedBlobs(bool[] m, Color[] A, out int px)
        {
            int n = res, count = 0; px = 0; var seen = new bool[m.Length]; var q = new Stack<int>(); var members = new List<int>();
            for (int s = 0; s < m.Length; s++)
            {
                if (!m[s] || seen[s]) continue;
                members.Clear(); q.Push(s); seen[s] = true; bool enclosed = true;
                while (q.Count > 0)
                {
                    int i = q.Pop(); members.Add(i); int x = i % n, y = i / n;
                    foreach (var j in new[] { x > 0 ? i - 1 : -1, x < n - 1 ? i + 1 : -1, y > 0 ? i - n : -1, y < n - 1 ? i + n : -1 })
                    {
                        if (j < 0) { enclosed = false; continue; }
                        if (m[j]) { if (!seen[j]) { seen[j] = true; q.Push(j); } }
                        else if (A[j].r <= .87f) enclosed = false;   // a neighbour that is not garment (background, other, hole)
                    }
                    if (members.Count > 400) enclosed = false;   // big skin areas are limbs, never a gap
                }
                if (enclosed && members.Count >= MinBlob) { count++; px += members.Count; }
            }
            return count;
        }

        int Blobs(bool[] m, out int bx, out int by)
        {
            int n = res, count = 0, best = 0; bx = by = -1; var seen = new bool[m.Length]; var q = new Stack<int>();
            for (int s = 0; s < m.Length; s++)
            {
                if (!m[s] || seen[s]) continue;
                int size = 0, sx = 0, sy = 0; q.Push(s); seen[s] = true;
                while (q.Count > 0)
                {
                    int i = q.Pop(); size++; sx += i % n; sy += i / n; int x = i % n, y = i / n;
                    if (x > 0 && m[i - 1] && !seen[i - 1]) { seen[i - 1] = true; q.Push(i - 1); }
                    if (x < n - 1 && m[i + 1] && !seen[i + 1]) { seen[i + 1] = true; q.Push(i + 1); }
                    if (y > 0 && m[i - n] && !seen[i - n]) { seen[i - n] = true; q.Push(i - n); }
                    if (y < n - 1 && m[i + n] && !seen[i + n]) { seen[i + n] = true; q.Push(i + n); }
                }
                if (size >= MinBlob) { count++; if (size > best) { best = size; bx = sx / size; by = sy / size; } }
            }
            return count;
        }

        public void Dispose()
        {
            foreach (var m in auditMesh.Values) if (m) Object.DestroyImmediate(m);
            foreach (var m in liningMesh.Values) if (m) Object.DestroyImmediate(m);
            foreach (var m in new[] { vcol, hole, garm, other, lining }) if (m) Object.DestroyImmediate(m);
            if (cam) Object.DestroyImmediate(cam.gameObject); if (rt) { rt.Release(); Object.DestroyImmediate(rt); } if (tex) Object.DestroyImmediate(tex);
        }
    }
}
#endif
