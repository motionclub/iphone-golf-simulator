using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfArcade.Course
{
    /// Tee design prototypes (map-polish 11-23), GOLF_TEE_STYLE:
    ///   markers  1: small carved-stone tee markers with a brass cap instead of the two 42 cm yellow balls
    ///   pad      1+2: plus a level, crisply mown tee pad (narrow tee-box stripes, a bevelled edge, divot scars)
    ///   cliff    1+2+5: plus a Cliffside terrace: limestone paving round the pad and a timber post-and-rope rail
    /// Built once, the first time the camera is at the tee. Scenery only: no colliders, the hole plays the same.
    /// GOLF_TEE_STILLS=<dir> also writes two close views of the tee.
    public sealed class GolfTeeDesign : MonoBehaviour
    {
        public static string Style => System.Environment.GetEnvironmentVariable("GOLF_TEE_STYLE") ?? "";
        bool built; int stillIn = -1;
        Vector3 mid, right, fwd; float spread;
        readonly List<Object> owned = new();

        void LateUpdate()
        {
            var cam = Camera.main;
            if (!built)
            {
                if (!cam) return;
                var L = GameObject.Find("Tee marker L"); var R = GameObject.Find("Tee marker R");
                if (!L || !R) return;
                var m = (L.transform.position + R.transform.position) * .5f;
                if ((cam.transform.position - m).magnitude > 30) return;   // wait for the tee camera
                built = true;
                Build(L, R, cam);
                if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GOLF_TEE_STILLS"))) stillIn = 8;
                return;
            }
            if (stillIn > 0 && --stillIn == 0) Stills(cam);
        }

        float Ground(Vector3 p, float fallback)
        {
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 12, Vector3.down, 40f))
                if (!h.collider.isTrigger && h.collider.GetComponent<Rigidbody>() == null) return h.point.y;
            return fallback;
        }

        Material Lit(string name, Color c, float smooth, float metal = 0, Texture tex = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (tex) m.SetTexture("_BaseMap", tex);
            owned.Add(m); return m;
        }

        GameObject Box(string name, Vector3 pos, Quaternion rot, Vector3 scale, Material m, PrimitiveType type = PrimitiveType.Cube)
        {
            var g = GameObject.CreatePrimitive(type); g.name = name;
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, true);
            g.transform.SetPositionAndRotation(pos, rot); g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        void Build(GameObject L, GameObject R, Camera cam)
        {
            string s = Style;
            bool pad = s.Contains("pad") || s.Contains("cliff"), cliff = s.Contains("cliff");
            var lp = L.transform.position; var rp = R.transform.position;
            mid = (lp + rp) * .5f;
            right = rp - lp; right.y = 0; spread = right.magnitude; right /= spread;
            fwd = Vector3.Cross(right, Vector3.up);
            var look = cam.transform.forward; look.y = 0;
            if (Vector3.Dot(fwd, look) < 0) fwd = -fwd;
            var rot = Quaternion.LookRotation(fwd);
            float baseY = mid.y - .2f;
            var rng = new System.Random(12);
            float R01() => (float)rng.NextDouble();

            // 1. stone tee markers: 20 cm carved limestone blocks with a brass cap, sitting in the turf
            var scan = Resources.Load<Texture2D>("Course/Resort/ReferenceCliff02_C");   // the grey limestone scan (the coastal one is orange sandstone)
            var stone = Lit("Tee marker limestone", new Color(2.1f, 2.05f, 1.95f), .2f, 0, scan);
            stone.SetTextureScale("_BaseMap", new Vector2(.12f, .12f)); stone.SetTextureOffset("_BaseMap", new Vector2(.31f, .47f));
            var brass = Lit("Tee marker brass", new Color(.86f, .66f, .34f), .55f, .35f);   // part-metal: a full metal reads black without a reflection probe
            foreach (var mk in new[] { L, R })
            {
                var p = mk.transform.position; float y = Ground(p, baseY);
                mk.SetActive(false);
                Box("Tee marker stone", new Vector3(p.x, y + .065f, p.z), rot * Quaternion.Euler(0, 8, 0), new Vector3(.22f, .13f, .22f), stone);
                Box("Tee marker cap", new Vector3(p.x, y + .133f, p.z), rot, new Vector3(.13f, .006f, .13f), brass, PrimitiveType.Cylinder);
            }
            if (!pad) { Debug.Log("[TeeDesign] markers"); return; }

            // 2. the tee pad: level, tee-box stripes (narrow, along the line of play), a bevel, divots
            Material fairway = null, rough = null;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || m.shader.name != "GolfArcade/GolfGround") continue;
                    if (!fairway && m.name.Contains("Fairway")) fairway = m;
                    if (!rough && m.name.Contains("Rough")) rough = m;
                }
            var top = fairway ? new Material(fairway) { name = "Tee pad cut" } : Lit("Tee pad cut", new Color(.25f, .45f, .2f), .1f);
            owned.Add(top);
            if (fairway)
            {
                top.SetFloat("_FollowCourse", 0);
                top.SetVector("_StripeDirection", new Vector4(right.x, 0, right.z, 0));
                top.SetFloat("_StripeWidth", .9f); top.SetFloat("_Bands", .10f);
                top.SetColor("_BaseColor", top.GetColor("_BaseColor") * new Color(.93f, .97f, .98f));
            }
            var side = top;   // the bevel is the same cut: the edge reads from its light, not a painted border
            float halfW = spread * .5f + 1.8f, back = 7.5f, ahead = 1.6f, bevel = .7f;
            var centre = mid + fwd * ((ahead - back) * .5f);
            float padY = Ground(centre, baseY) + .045f;
            var mesh = new Mesh { name = "Tee pad" };
            var v = new List<Vector3>(); var t0 = new List<int>(); var t1 = new List<int>(); var nrm = new List<Vector3>();
            Vector3 P(float x, float z) => centre + right * x + fwd * z;
            // top: a flat quad grid (tee boxes are level)
            int nx = 10, nz = 8;
            for (int j = 0; j <= nz; j++) for (int i = 0; i <= nx; i++)
            {
                var p = P(-halfW + 2 * halfW * i / nx, -(back + ahead) * .5f + (back + ahead) * j / nz); p.y = padY;
                v.Add(p); nrm.Add(Vector3.up);
            }
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
                t0.AddRange(new[] { a, c, b, b, c, d });
            }
            // bevel: a sloped skirt down to the surrounding ground, in rough
            var ring = new List<(Vector3 inner, Vector3 outer)>();
            float hz = (back + ahead) * .5f;
            var corners = new[] { new Vector2(-halfW, -hz), new Vector2(halfW, -hz), new Vector2(halfW, hz), new Vector2(-halfW, hz) };
            for (int k = 0; k < 4; k++)
            {
                var c0 = corners[k]; var c1 = corners[(k + 1) % 4];
                var outward = new Vector2(c1.y - c0.y, -(c1.x - c0.x)).normalized;
                for (int q = 0; q <= 6; q++)
                {
                    var c = Vector2.Lerp(c0, c1, q / 6f);
                    var inner = P(c.x, c.y); inner.y = padY;
                    var corner = q == 0 || q == 6 ? (c0 + c1 == Vector2.zero ? outward : outward) : outward;
                    var o = P(c.x + corner.x * bevel, c.y + corner.y * bevel); o.y = Ground(o, baseY) - .01f;
                    ring.Add((inner, o));
                }
            }
            int s0 = v.Count;
            foreach (var (inner, outer) in ring) { v.Add(inner); v.Add(outer); nrm.Add(Vector3.up); nrm.Add(Vector3.up); }
            for (int k = 0; k + 1 < ring.Count; k++)
            {
                if ((k + 1) % 7 == 0) continue;   // side ends
                int a = s0 + k * 2, b = a + 1, c = a + 2, d = a + 3;
                t1.AddRange(new[] { a, b, c, c, b, d, a, c, b, c, d, b });   // both windings: the skirt reads from any side
            }
            mesh.SetVertices(v); mesh.SetNormals(nrm); mesh.subMeshCount = 2; mesh.SetTriangles(t0, 0); mesh.SetTriangles(t1, 1);
            mesh.RecalculateBounds(); owned.Add(mesh);
            var go = new GameObject("Tee pad"); go.transform.SetParent(transform, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { top, side }; mr.shadowCastingMode = ShadowCastingMode.Off;
            // divot scars and sand-and-seed patches, mostly just behind the markers where players tee off
            var soil = Lit("Divot soil", new Color(.30f, .22f, .15f), .05f);
            var seed = Lit("Divot sand and seed", new Color(.70f, .63f, .47f), .05f);
            seed.SetColor("_BaseColor", new Color(.58f, .56f, .40f));   // sand-and-seed mix, greening over
            for (int n = 0; n < 18; n++)
            {
                float x = (R01() * 2 - 1) * (spread * .5f - .4f), z = -R01() * R01() * 3.4f - .5f;
                var p = mid + right * x + fwd * z; p.y = padY - .0015f;
                bool sand = R01() < .55f;
                Box(sand ? "Divot fill" : "Divot", p, rot * Quaternion.Euler(0, R01() * 30 - 15, 0),
                    new Vector3(.05f + R01() * .03f, .002f, .09f + R01() * .05f), sand ? seed : soil, PrimitiveType.Cylinder);
            }
            if (!cliff) { Debug.Log("[TeeDesign] markers + pad"); return; }

            // 5. Cliffside terrace: pale limestone paving round the back and sides of the pad, and a timber
            //    post-and-rope rail on the sea side
            var paving = Lit("Tee terrace limestone", new Color(2.3f, 2.25f, 2.1f), .22f, 0, scan);
            paving.SetTextureScale("_BaseMap", new Vector2(.22f, .22f));
            float ringIn = halfW + bevel + .15f;
            void Slab(float x, float z, float w, float d)
            {
                var p = centre + right * x + fwd * z; p.y = Ground(p, baseY) + .035f;
                Box("Paving slab", p, rot * Quaternion.Euler(R01() * 1.2f - .6f, R01() * 2 - 1, R01() * 1.2f - .6f), new Vector3(w - .05f, .07f, d - .05f), paving);
            }
            // a flagstone terrace behind the tee (where players wait), running bond, three rows deep
            for (int row = 0; row < 3; row++)
            {
                float zb = -hz - bevel - .15f - row * .66f - .33f, shift = row % 2 == 0 ? 0 : .5f;
                for (float x = -ringIn - .5f + shift; x < ringIn + .5f; x += 1.0f) Slab(x + .5f, zb, 1.0f, .66f);
            }
            var timber = Lit("Rail timber", new Color(.34f, .25f, .17f), .22f);
            var rope = Lit("Rail rope", new Color(.70f, .62f, .47f), .1f);
            // the post-and-rope rail along the back of the terrace (the gallery keeps its own rope)
            float railZ = -hz - bevel - .15f - 3 * .66f - .35f;
            Vector3 prev = default; bool first = true;
            for (float x = -ringIn - .4f; x <= ringIn + .45f; x += 2.2f)
            {
                var p = centre + right * x + fwd * railZ; float y = Ground(p, baseY);
                Box("Rail post", new Vector3(p.x, y + .45f, p.z), rot, new Vector3(.12f, .9f, .12f), timber);
                var topP = new Vector3(p.x, y + .82f, p.z);
                if (!first)
                    foreach (float drop in new[] { 0f, .36f })
                    {
                        var a = prev - Vector3.up * drop; var b = topP - Vector3.up * drop;
                        var c = (a + b) * .5f - Vector3.up * .06f;   // a little sag
                        foreach (var (u, w) in new[] { (a, c), (c, b) })
                            Box("Rail rope", (u + w) * .5f, Quaternion.FromToRotation(Vector3.up, (w - u).normalized), new Vector3(.035f, (w - u).magnitude * .5f, .035f), rope, PrimitiveType.Cylinder);
                    }
                prev = topP; first = false;
            }
            Debug.Log("[TeeDesign] markers + pad + cliff terrace");
        }

        void Stills(Camera main)
        {
            var dir = System.Environment.GetEnvironmentVariable("GOLF_TEE_STILLS");
            if (!main || string.IsNullOrEmpty(dir)) return;
            System.IO.Directory.CreateDirectory(dir);
            var go = new GameObject("Tee still camera"); var cam = go.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 }; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            void Shot(string name, Vector3 from, Vector3 at, float fov)
            {
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov; cam.aspect = 16 / 9f;
                cam.targetTexture = rt; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = was; cam.targetTexture = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
            }
            var ground = mid - Vector3.up * .2f;
            Shot("tee_wide", ground - fwd * 11f + right * 6f + Vector3.up * 4.2f, ground - fwd * 1.5f, 50);
            Shot("tee_back", ground - fwd * 17f - right * 3f + Vector3.up * 2.6f, ground + fwd * 2f, 52);
            Shot("tee_marker", ground + right * (spread * .5f + 1.6f) - fwd * 1.4f + Vector3.up * .75f, ground + right * spread * .5f, 34);
            Destroy(go); rt.Release(); Destroy(rt); Destroy(tex);
            Debug.Log("[TeeDesign] stills written to " + dir);
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); }
    }
}
