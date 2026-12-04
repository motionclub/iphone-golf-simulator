using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// TENNIS VISOR 12-02 (work/tennis-visor-1202): the six heroes' tennis visor (HeroAccessories item "tennis_visor", slot Headwear).
    /// One visor per hero, fitted offline to that hero's own head + hair (py/visor.py: the band is the elastic hull of the head + hair section,
    /// the brim leaves its bottom edge at the front and clears the brows) and stored in Head-bone space in
    /// Resources/Accessories/Hero1130/tennis_visor/<id>.bytes. The piece is a SkinnedMeshRenderer bound 100 % to Head (identity bind pose),
    /// two submeshes: base (band face, brim top) and trim (sweatband, rolled edges, brim underside), both on the accessory cloth look.
    /// Big hair (black_female's afro): the same file lists the hair vertices the band holds in and where they go (a smooth radial squash of the
    /// hair layer, puffing back out above and below the band); HeroVisorHair applies it to a copy of the body mesh while the visor is worn.
    public static class HeroVisor
    {
        public const string Item = "tennis_visor", Renderer = "Acc_Visor";

        public sealed class Data
        {
            public Mesh mesh; public int bodyVertices;
            public int[] hairIndex; public Vector3[] hairFrom, hairTo;
        }
        static readonly Dictionary<string, Data> cache = new Dictionary<string, Data>();

        /// The Hero1130 id this hero's body was built from ("white_male" ...), from its body mesh name (Hero1130_<id>_Mesh, plus any suffix).
        public static string HeroId(MatchHeroLook look)
        {
            if (!look || !look.IsHero1130 || !look.body) return null;
            var m = look.body.sharedMesh;
            string n = m ? m.name : "";
            const string pre = "Hero1130_";
            int a = n.IndexOf(pre, StringComparison.Ordinal), b = n.IndexOf("_Mesh", StringComparison.Ordinal);
            if (a >= 0 && b > a + pre.Length) return n.Substring(a + pre.Length, b - a - pre.Length);
            return Hero1130Body.Id(look.female);
        }

        public static Data Load(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (cache.TryGetValue(id, out var d) && d != null && d.mesh) return d;
            var ta = Resources.Load<TextAsset>($"Accessories/Hero1130/{Item}/{id}");
            if (!ta) { Debug.LogWarning($"[HeroVisor] no visor data for {id}"); return null; }
            var b = ta.bytes; int o = 0;
            if (b.Length < 20 || b[0] != 'V' || b[1] != 'I' || b[2] != 'S' || b[3] != '1') { Debug.LogWarning($"[HeroVisor] bad visor data for {id}"); return null; }
            o = 4;
            int I() { int v = BitConverter.ToInt32(b, o); o += 4; return v; }
            float F() { float v = BitConverter.ToSingle(b, o); o += 4; return v; }
            Vector3 V3() => new Vector3(F(), F(), F());
            int nv = I(), nBase = I(), nTrim = I(); d = new Data { bodyVertices = I() };
            var pos = new Vector3[nv]; var nrm = new Vector3[nv]; var uv = new Vector2[nv];
            for (int i = 0; i < nv; i++) pos[i] = V3();
            for (int i = 0; i < nv; i++) nrm[i] = V3();
            for (int i = 0; i < nv; i++) uv[i] = new Vector2(F(), F());
            var tBase = new int[nBase * 3]; for (int i = 0; i < tBase.Length; i++) tBase[i] = I();
            var tTrim = new int[nTrim * 3]; for (int i = 0; i < tTrim.Length; i++) tTrim[i] = I();
            int nh = I(); d.hairIndex = new int[nh]; d.hairFrom = new Vector3[nh]; d.hairTo = new Vector3[nh];
            for (int i = 0; i < nh; i++) d.hairIndex[i] = I();
            for (int i = 0; i < nh; i++) d.hairFrom[i] = V3();
            for (int i = 0; i < nh; i++) d.hairTo[i] = V3();
            var mesh = new Mesh { name = $"Acc_Visor_{id}" };
            if (nv > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = pos; mesh.normals = nrm; mesh.uv = uv;
            mesh.subMeshCount = 2; mesh.SetTriangles(tBase, 0); mesh.SetTriangles(tTrim, 1);
            var w = new BoneWeight[nv]; for (int i = 0; i < nv; i++) w[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1 };
            mesh.boneWeights = w; mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            d.mesh = mesh; cache[id] = d;
            return d;
        }

        /// Builds the visor renderer on `look` (null when this hero has no visor fit). Skinned to Head only.
        public static SkinnedMeshRenderer Build(MatchHeroLook look, out Data data)
        {
            data = null;
            var id = HeroId(look); if (id == null) return null;
            data = Load(id); if (data == null) return null;
            var body = look.body; Transform head = null;
            foreach (var t in look.GetComponentsInChildren<Transform>(true)) if (t.name == "Head") { head = t; break; }
            if (!head) return null;
            var go = new GameObject(Renderer);
            go.transform.SetParent(body.transform.parent, false);
            go.transform.localPosition = body.transform.localPosition; go.transform.localRotation = body.transform.localRotation; go.transform.localScale = body.transform.localScale;
            go.layer = body.gameObject.layer;
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = data.mesh; smr.bones = new[] { head }; smr.rootBone = head;
            smr.localBounds = new Bounds(Vector3.zero, Vector3.one * .6f); smr.updateWhenOffscreen = body.updateWhenOffscreen; smr.quality = SkinQuality.Bone1;
            smr.shadowCastingMode = body.shadowCastingMode; smr.receiveShadows = body.receiveShadows;
            smr.lightProbeUsage = body.lightProbeUsage; smr.reflectionProbeUsage = body.reflectionProbeUsage;
            smr.motionVectorGenerationMode = body.motionVectorGenerationMode; smr.skinnedMotionVectors = body.skinnedMotionVectors;
            smr.renderingLayerMask = body.renderingLayerMask | HeroRimLight.Layer;
            if (data.hairIndex.Length > 0) HeroVisorHair.For(look).Set(data);
            return smr;
        }

        /// Takes the hair squeeze off again (the visor came off).
        public static void Remove(MatchHeroLook look)
        {
            if (!look) return;
            var h = look.GetComponent<HeroVisorHair>(); if (h) h.Clear();
        }
    }

    /// The hair under the visor's band (big hair only): keeps the body drawing a copy of its current mesh with the listed hair vertices moved in,
    /// re-derived whenever another system gives the body a new mesh (outfit cut, LOD-independent; same vertex order as the Hero1130 asset).
    [DefaultExecutionOrder(150)]
    public sealed class HeroVisorHair : MonoBehaviour
    {
        MatchHeroLook look; HeroVisor.Data data;
        static readonly Dictionary<Mesh, Mesh> derived = new Dictionary<Mesh, Mesh>();
        static readonly Dictionary<Mesh, Mesh> sourceOf = new Dictionary<Mesh, Mesh>();
        /// meshes another system derived from a squeezed one (their hair is already in): left as they are
        static readonly HashSet<Mesh> passed = new HashSet<Mesh>();
        public static bool Off => Environment.GetEnvironmentVariable("VISOR_HAIR") == "0";

        public static HeroVisorHair For(MatchHeroLook look)
        {
            var h = look.GetComponent<HeroVisorHair>(); if (!h) h = look.gameObject.AddComponent<HeroVisorHair>();
            h.look = look; return h;
        }
        public void Set(HeroVisor.Data d) { data = d; enabled = true; Refresh(); }
        public void Clear()
        {
            data = null;
            if (look && look.body && look.body.sharedMesh && sourceOf.TryGetValue(look.body.sharedMesh, out var src) && src) look.body.sharedMesh = src;
            enabled = false;
        }
        void LateUpdate() => Refresh();
        void Refresh()
        {
            if (data == null || Off || !look || !look.body) return;
            var cur = look.body.sharedMesh; if (!cur || sourceOf.ContainsKey(cur) || passed.Contains(cur)) return;
            if (!derived.TryGetValue(cur, out var m) || !m)
            {
                m = Derive(cur, out bool already);
                if (already) { passed.Add(cur); return; }
                if (!m) { data = null; enabled = false; return; }
                derived[cur] = m; sourceOf[m] = cur;
            }
            look.body.sharedMesh = m;
        }
        Mesh Derive(Mesh src, out bool already)
        {
            already = false;
            if (!src.isReadable || src.vertexCount != data.bodyVertices) { Debug.LogWarning($"[HeroVisor] hair squeeze skipped: {src.name} has {src.vertexCount} vertices, the fit has {data.bodyVertices}"); return null; }
            var v = src.vertices;
            int bad = 0, done = 0;
            for (int i = 0; i < data.hairIndex.Length; i++)
            {
                int k = data.hairIndex[i];
                if ((v[k] - data.hairTo[i]).sqrMagnitude <= 1e-6f) done++;
                if ((v[k] - data.hairFrom[i]).sqrMagnitude > 1e-6f) bad++;
                v[k] += data.hairTo[i] - data.hairFrom[i];
            }
            if (done > data.hairIndex.Length * 9 / 10) { already = true; return null; }   // re-derived by another system from the squeezed mesh
            if (bad > data.hairIndex.Length / 20) { Debug.LogWarning($"[HeroVisor] hair squeeze skipped: {bad} of {data.hairIndex.Length} hair vertices are not where the fit saw them ({src.name})"); return null; }
            var m = Instantiate(src); m.name = src.name + " (visor hair)"; m.hideFlags = HideFlags.DontSave;
            m.vertices = v; m.RecalculateBounds();
            return m;
        }
        void OnDestroy() { if (look && look.body && look.body.sharedMesh && sourceOf.TryGetValue(look.body.sharedMesh, out var src) && src) look.body.sharedMesh = src; }
    }
}
