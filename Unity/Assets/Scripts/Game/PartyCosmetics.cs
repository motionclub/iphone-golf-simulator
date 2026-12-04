using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Game
{
    /// Offline, cosmetic-only party gear. IDs are allowlisted before resource lookup.
    public static class PartyCosmetics
    {
        public static readonly string[] Clubs = { "party.hockey", "party.slugger", "party.balloon", "party.candy", "party.candycane" };
        /// CANDY CANE (11-30): a tennis racket skin and a bowling ball skin. Looks only: the standard racket's grip, seat and string-bed
        /// centre (the hit) and the standard ball's mesh, holes and physics radius stay exactly as they are (HeroRacketSkin, BowlingArt.Skin).
        public static readonly string[] Rackets = { "racket.candycane" };
        public static readonly string[] BowlingBalls = { "bowl.candycane" };
        public static string RacketSkin = "standard", BowlingBallSkin = "standard";
        public static string ValidRacket(string id) => Array.IndexOf(Rackets, id) >= 0 ? id : "standard";
        public static string ValidBowlingBall(string id) => Array.IndexOf(BowlingBalls, id) >= 0 ? id : "standard";
        public static readonly string[] Balls = { "ball.orbit", "ball.melon", "ball.checker", "ball.sunset" };
        public static readonly string[] Extras = { "extra.mint", "extra.neon", "extra.caramel" };
        public static string ClubSkin = "standard", BallSkin = "standard", AccessorySkin = "standard";
        public static string ValidClub(string id) => Array.IndexOf(Clubs, id) >= 0 ? id : "standard";
        public static string ValidBall(string id) => Array.IndexOf(Balls, id) >= 0 ? id : "standard";
        public static string ValidExtra(string id) => Array.IndexOf(Extras, id) >= 0 ? id : "standard";
        public static Texture2D BallTexture(string id) => ValidBall(id) == "standard" ? Texture2D.whiteTexture : Resources.Load<Texture2D>("Cosmetics/" + id.Replace('.', '_'));
        public static (Color, Color)? ExtraColours(string id) => id switch {
            "extra.mint" => (Hex("23C8A5"), Hex("173247")),
            "extra.neon" => (Hex("7748CB"), Hex("EFFF62")),
            "extra.caramel" => (Hex("BA783F"), Hex("FFF0D6")),
            _ => null
        };
        public static SkinnedMeshRenderer ContactReference(bool female, string renderer) {
            var asset = Resources.Load<GameObject>("Golf/Equipment/" + (female ? "Female" : "Male"));
            if (!asset) return null;
            foreach (var r in asset.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == renderer) return r;
            return null;
        }
        static Color Hex(string s) { ColorUtility.TryParseHtmlString("#" + s, out var c); return c; }
        [Serializable] sealed class MaterialSpec { public string name,texture; public float[] color;public float metallic,roughness; }
        [Serializable] sealed class MaterialCatalog { public MaterialSpec[] materials; }
        static MaterialCatalog definitions;
        static readonly Dictionary<string, Material> materials = new();
        public static Material MaterialFor(Material source)
        {
            if (!source || !source.name.StartsWith("Party_")) return null;
            string name = source.name.Split('.')[0];
            if (materials.TryGetValue(name, out var cached) && cached) return cached;
            definitions ??= JsonUtility.FromJson<MaterialCatalog>(Resources.Load<TextAsset>("Cosmetics/materials").text);
            var spec = Array.Find(definitions.materials, d => d.name == name);
            if (spec == null) return null;
            var color = new Color(spec.color[0],spec.color[1],spec.color[2],1);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, color = color };
            m.SetColor("_BaseColor", color); m.SetFloat("_Metallic", spec.metallic); m.SetFloat("_Smoothness", 1 - spec.roughness);
            if (!string.IsNullOrEmpty(spec.texture)) {
                var detail = Resources.Load<Texture2D>("Cosmetics/Cosmetic_" + spec.texture);
                if (detail) { detail.wrapModeU=TextureWrapMode.Repeat; detail.wrapModeV=TextureWrapMode.Repeat; }
                m.SetTexture("_BaseMap", detail);
            }
            materials[name] = m; return m;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { ClubSkin = BallSkin = AccessorySkin = RacketSkin = BowlingBallSkin = "standard"; }

        static readonly Dictionary<string, Mesh> meshes = new();
        /// A cosmetic mesh stored as Resources/<path>.bytes ("CCM1": counts, float3 positions, float3 normals, float2 uvs, int indices), already
        /// in the frame it is drawn in (work/candy-cane-cosmetics/tools/ccmesh.py). Built once, readable; null when missing or malformed.
        public static Mesh CosmeticMesh(string path)
        {
            if (meshes.TryGetValue(path, out var cached) && cached) return cached;
            var asset = Resources.Load<TextAsset>(path); if (!asset) return null;
            var b = asset.bytes;
            if (b.Length < 12 || b[0] != 'C' || b[1] != 'C' || b[2] != 'M' || b[3] != '1') return null;
            int vc = BitConverter.ToInt32(b, 4), ic = BitConverter.ToInt32(b, 8);
            if (vc <= 0 || ic <= 0 || ic % 3 != 0 || b.Length != 12 + vc * 32 + ic * 4) return null;
            var f = new float[vc * 8]; Buffer.BlockCopy(b, 12, f, 0, vc * 32);
            var idx = new int[ic]; Buffer.BlockCopy(b, 12 + vc * 32, idx, 0, ic * 4);
            var pos = new Vector3[vc]; var nrm = new Vector3[vc]; var uv = new Vector2[vc];
            for (int i = 0; i < vc; i++) { pos[i] = new Vector3(f[3 * i], f[3 * i + 1], f[3 * i + 2]); nrm[i] = new Vector3(f[vc * 3 + 3 * i], f[vc * 3 + 3 * i + 1], f[vc * 3 + 3 * i + 2]); uv[i] = new Vector2(f[vc * 6 + 2 * i], f[vc * 6 + 2 * i + 1]); }
            var m = new Mesh { name = path.Substring(path.LastIndexOf('/') + 1), indexFormat = vc > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.vertices = pos; m.normals = nrm; m.uv = uv; m.triangles = idx; m.RecalculateBounds(); m.RecalculateTangents();
            meshes[path] = m; return m;
        }
    }
}
