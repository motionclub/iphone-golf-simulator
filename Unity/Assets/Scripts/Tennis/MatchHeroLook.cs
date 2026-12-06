using UnityEngine;
using System.Linq;

namespace GolfArcade.Tennis
{
    /// The look of one match hero (HERO_MAINSTAY): the grey-mannequin male or female body from work/match-anim-set, bald, with the
    /// painted face, and the classic racket on its Hand_Racket socket. Resources/Tennis/Customization/PlayerMale|PlayerFemale
    /// (TennisCustomization.HeroBase) are the only place these two meshes are loaded from.
    ///
    /// Identity only, never stats: the locker / roster skin tone tints the body material and a roster racket colour tints the racket
    /// frame. There is no hair and no headwear on these bodies (the old HeroKit hair, visors, caps and sweatbands were built for the old
    /// head). DRESS_MATCH_HEROES: they wear the White tennis kit (polo, shorts / skort, two socks, two shoes: six extra SkinnedMeshRenderers
    /// named Kit_*, skinned to this rig's own bones, built by MatchHeroKit) and SetKit recolours it per role. The rig is a Generic one whose bones are
    /// named after the humanoid bones; the baked FBX clips play on it as their own transform curves (nothing is retargeted).
    public sealed class MatchHeroLook : MonoBehaviour
    {
        public bool female;
        public bool golfKit;
        /// CLOTHING V2 (work/clothing-v2): the kit renderers carry complete garments built over this body (thickness, finished edges,
        /// their own skin weights, N/M maps in Resources/<Tennis|Golf>/KitsV2/<Sex>/). None of the older garment repairs apply to them:
        /// no tailored-polo / skirt swaps, no hem / coverage / shoe reshaping, no distance-LOD swap. Written by ClothingV2Install.
        public bool kitV2;
        /// The bone names of each kit renderer (parallel to `kit`). Tennis garments follow the body's arm-volume support bones (ArmBlend_*,
        /// made at runtime by HeroArmSkinning, identity bind poses), so their palettes are bound by name once those bones exist.
        [System.Serializable] public sealed class KitBones { public string[] names; }
        public KitBones[] kitV2Bones;
        /// A kit piece built by CLOTHING V2 (its mesh asset is named "KitV2 ..."). Pieces are swapped one at a time: the older repairs keep running for the rest.
        public static bool IsKitV2(Mesh m) => m && m.name.StartsWith("KitV2");
        public static bool IsKitV2(Renderer r) => r is SkinnedMeshRenderer s && IsKitV2(s.sharedMesh);
        SkinnedMeshRenderer KitPiece(string n) => kit?.FirstOrDefault(r => r && r.name == n);
        void BindKitV2()
        {
            if (!kitV2 || kit == null || kitV2Bones == null) return;
            var byName = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            for (int i = 0; i < kit.Length && i < kitV2Bones.Length; i++)
            {
                if (!kit[i] || kitV2Bones[i]?.names == null) continue;
                var bones = kit[i].bones;
                if (bones.Length != kitV2Bones[i].names.Length) continue;
                for (int b = 0; b < bones.Length; b++) if (byName.TryGetValue(kitV2Bones[i].names[b], out var t)) bones[b] = t;
                kit[i].bones = bones;
            }
        }
        /// Skin that a worn V2 garment covers deeply (never visible, work/clothing-v2/py/cover.py) is not drawn, so it can never show
        /// through the cloth in a swing. Per piece: Resources/<Sport>/KitsV2/<Sex>/KitV2_<Sport>_<Sex>_<Tag>_hide.bytes (int32 vertex
        /// triplets of the body). Re-applied when the worn set changes (SetGolfHand). The source body mesh is never modified.
        Mesh kitV2CoverSource; string kitV2CoverKey;
        /// CLOTHING V3 (2026-10-26): the Resources folder of this hero's kit ("Bowling" for the bowling kit heroes); empty = Golf / Tennis by golfKit.
        public string kitSport = "";
        public string KitSportFolder => !string.IsNullOrEmpty(kitSport) ? kitSport : golfKit ? "Golf" : "Tennis";
        static readonly System.Collections.Generic.Dictionary<(Mesh, string), Mesh> kitV2Covered = new System.Collections.Generic.Dictionary<(Mesh, string), Mesh>();
        static long CoverKey(int a, int b, int c)
        {
            if (a > b) (a, b) = (b, a); if (b > c) (b, c) = (c, b); if (a > b) (a, b) = (b, a);
            return ((long)a << 42) | ((long)b << 21) | (long)c;
        }
        void ApplyKitV2Cover()
        {
            if (!kitV2 || !body || kit == null) return;
            if (!kitV2CoverSource) kitV2CoverSource = body.sharedMesh;
            var src = kitV2CoverSource;
            if (!src || !src.isReadable) return;
            string sport = KitSportFolder, sex = female ? "Female" : "Male";
            var worn = kit.Where(r => r && r.enabled).Select(r => r.name).OrderBy(n => n, System.StringComparer.Ordinal).ToArray();
            string key = string.Join("|", worn);
            if (key == kitV2CoverKey) return;
            if (!kitV2Covered.TryGetValue((src, key), out var mesh) || !mesh)
            {
                var hide = new System.Collections.Generic.HashSet<long>();
                foreach (var n in worn)
                {
                    var ta = Resources.Load<TextAsset>($"{sport}/KitsV2/{sex}/KitV2_{sport}_{sex}_{n.Substring(4).Replace("_", "")}_hide");
                    if (!ta) continue;
                    var b = ta.bytes;
                    for (int i = 0; i + 12 <= b.Length; i += 12)
                        hide.Add(CoverKey(System.BitConverter.ToInt32(b, i), System.BitConverter.ToInt32(b, i + 4), System.BitConverter.ToInt32(b, i + 8)));
                }
                mesh = Object.Instantiate(src); mesh.name = src.name + " (kit v2 cover)"; mesh.hideFlags = HideFlags.DontSave;
                // the garments' soft contact shadow on the skin (UV3.x): combined as 1 - prod(1 - c)
                var shade = new float[src.vertexCount];
                foreach (var n in worn)
                {
                    var ta = Resources.Load<TextAsset>($"{sport}/KitsV2/{sex}/KitV2_{sport}_{sex}_{n.Substring(4).Replace("_", "")}_contact");
                    if (!ta) continue;
                    var b = ta.bytes; int count = b.Length / 8;
                    for (int i = 0; i < count; i++)
                    {
                        int v = System.BitConverter.ToInt32(b, i * 4); float c = System.BitConverter.ToSingle(b, count * 4 + i * 4);
                        if (v >= 0 && v < shade.Length) shade[v] = 1 - (1 - shade[v]) * (1 - c);
                    }
                }
                var uv3 = new System.Collections.Generic.List<Vector2>(shade.Length);
                foreach (var c in shade) uv3.Add(new Vector2(c, 0));
                mesh.SetUVs(3, uv3);
                // HERO DEPTH: the whole foot goes under a worn shoe (the hide lists keep the forefoot, which forced the shoes to be a box around it)
                bool[] footVert = null;
                if (HeroShoeShape.Depth && worn.Any(n => n.StartsWith("Kit_Shoe")))
                {
                    var bn = body.bones; var foot = new System.Collections.Generic.HashSet<int>();
                    for (int b = 0; b < bn.Length; b++) if (bn[b] && (bn[b].name.EndsWith("Foot") || bn[b].name.EndsWith("Toes"))) foot.Add(b);
                    var bw = src.boneWeights; footVert = new bool[bw.Length];
                    for (int v = 0; v < bw.Length; v++)
                    {
                        var w = bw[v]; float f = (foot.Contains(w.boneIndex0) ? w.weight0 : 0) + (foot.Contains(w.boneIndex1) ? w.weight1 : 0) + (foot.Contains(w.boneIndex2) ? w.weight2 : 0) + (foot.Contains(w.boneIndex3) ? w.weight3 : 0);
                        footVert[v] = f >= .85f;
                    }
                }
                // CLOTHES REAL (map-polish 11-24): neck skin is never hidden under a collar. Hidden neck triangles opened a saw-tooth hole when the
                // head tilts back (serve), through which the inside of the collar showed. KitTuck still sinks that skin a few mm inside the collar.
                bool[] neckVert = ClothesReal.NeckSkin(body, src);
                for (int sub = 0; sub < src.subMeshCount; sub++)
                {
                    var t = src.GetTriangles(sub); var keep = new System.Collections.Generic.List<int>(t.Length);
                    for (int i = 0; i < t.Length; i += 3)
                        if (footVert != null && footVert[t[i]] && footVert[t[i + 1]] && footVert[t[i + 2]]) continue;
                        else if (neckVert != null && neckVert[t[i]] && neckVert[t[i + 1]] && neckVert[t[i + 2]]) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                        else if (!hide.Contains(CoverKey(t[i], t[i + 1], t[i + 2])) &&
                                 // EVERYDAY 11-23: a triangle of her subdivided fingers is hidden with the authored triangle it came from
                                 !(HeroHandShape.ParentKey(src.vertexCount, t[i], t[i + 1], t[i + 2], CoverKey, out var parent) && hide.Contains(parent))) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                    mesh.SetTriangles(keep, sub, false);
                }
                // KIT TUCK (cloth-rip-1120): skin near the garments' openings sits a few mm inside the cloth, so it cannot poke through in a swing
                KitTuck.Apply(mesh, KitTuck.Offsets(sport, sex, worn.Select(n => n.Substring(4).Replace("_", "")), src.vertexCount));
                kitV2Covered[(src, key)] = mesh;
            }
            body.sharedMesh = mesh; kitV2CoverKey = key;
            { var acc = GetComponent<HeroAccessories>(); if (acc) acc.ReapplyCover(); }   // ACCESSORIES: skin under a glove stays hidden on top of this cover
            if (skinMaterials != null) foreach (var m in skinMaterials) if (m && m.HasProperty("_KitContact")) m.SetFloat("_KitContact", KitContactShadow);
        }
        /// Strength of the garments' contact shadow on the skin (fraction of light removed where a garment blocks the skin's whole sky).
        public const float KitContactShadow = .55f;
        public const string RoleBelt = "Kit_Belt", RoleBuckle = "Kit_Buckle", RoleGlove = "Kit_Glove";
        public const string RoleGolfHead = "Kit_GolfHead", RoleGolfGlove = "Kit_GolfGlove", RoleGolfHardware = "Kit_GolfHardware";
        public void SetGolfHand(bool leftHanded)
        {
            if (!golfKit || kit == null) return;
            foreach (var r in kit) if (r && (r.name == "Kit_Glove_L" || r.name == "Kit_Glove_R"))
                r.enabled = r.name == (leftHanded ? "Kit_Glove_R" : "Kit_Glove_L");
            var acc = GetComponent<HeroAccessories>(); if (acc) acc.SetGolfHand(leftHanded);   // ACCESSORIES: the accessory glove replaces the old kit glove, on the lead hand
            if (kitV2CoverSource) ApplyKitV2Cover();
        }
        public Animator animator;
        /// Racket_Classic: its origin is the centre of the usable grip, +Y runs along the shaft towards the head.
        public Transform racketGrip;
        public SkinnedMeshRenderer body;
        public Renderer face;
        /// The racket frame renderer (the roster colour tints this; strings and grip keep their own colour).
        public Renderer racketFrame;
        /// The string bed measured on the racket mesh, in racketGrip-local metres (written by the prefab builder, MatchHeroBuild).
        public Vector3 stringCentreLocal = new Vector3(0, .403f, 0), stringRightLocal = Vector3.right, stringUpLocal = Vector3.up, stringNormalLocal = Vector3.forward;
        public Color skinTone = new Color(.886f, .627f, .384f, 1);
        /// The rig's bones by HumanBodyBones index (the rig is named after the humanoid bones: Hips, LeftUpperArm, RightIndexProximal ...). The clips play on this
        /// skeleton as Generic transform curves, so nothing is retargeted and no Humanoid Avatar is involved. Written by MatchHeroBuild.
        public Transform[] bones;
        public Transform Bone(HumanBodyBones b) { int i = (int)b; return bones != null && i >= 0 && i < bones.Length ? bones[i] : null; }

        /// The six kit SkinnedMeshRenderers (Kit_Top, Kit_Bottom, Kit_Sock_L/R, Kit_Shoe_L/R) written by MatchHeroKit; their materials are the seven roles below.
        public SkinnedMeshRenderer[] kit;

        // ---- kit colours (DRESS_MATCH_HEROES). Role materials, by exact name; the authored starter palette is the default.
        public const string RoleShirt = "Kit_Shirt", RoleShirtTrim = "Kit_ShirtTrim", RoleShorts = "Kit_Shorts", RoleShortsBand = "Kit_ShortsBand", RoleShoe = "Kit_Shoe", RoleSole = "Kit_Sole", RoleSock = "Kit_Sock";
        public static readonly string[] KitRoles = { RoleShirt, RoleShirtTrim, RoleShorts, RoleShortsBand, RoleShoe, RoleSole, RoleSock };
        /// sRGB albedo of the authored White kit (Std_White_Lit linear 0.84809) and of its black contrast band (Std_Black_Lit linear 0.00271 / 0.00271 / 0.0031), also the floor of a tint.
        public const float KitWhite = 0.9300f, KitBlackR = 0.0350f, KitBlackB = 0.0401f;
        /// A picked colour on a near-white kit material: multiply (a white pick is the authored white), never darker than the authored Black kit so folds and seams still read on a black pick.
        public static Color KitTint(Color pick) => new Color(Mathf.Max(KitWhite * pick.r, KitBlackR), Mathf.Max(KitWhite * pick.g, KitBlackR), Mathf.Max(KitWhite * pick.b, KitBlackB), 1);
        /// The trim / band colour that goes with a shirt / shorts pick: darkened 35 % when the pick is light (luminance >= .5), lightened 35 % toward white when it is dark.
        public static Color KitDerive(Color pick)
        {
            float l = pick.r * .2126f + pick.g * .7152f + pick.b * .0722f;
            return l >= .5f ? new Color(pick.r * .65f, pick.g * .65f, pick.b * .65f, 1) : new Color(pick.r + (1 - pick.r) * .35f, pick.g + (1 - pick.g) * .35f, pick.b + (1 - pick.b) * .35f, 1);
        }
        /// Bald-base pass 2: a shoe's panels (toe cap, heel counter, eyestay) stay close to the picked colour, so a white pick reads as a
        /// clean white sneaker instead of white with heavy grey panels: 7 % darker when the pick is light, 12 % lighter when it is dark.
        public static Color KitShoeTrim(Color pick)
        {
            float l = pick.r * .2126f + pick.g * .7152f + pick.b * .0722f;
            return l >= .5f ? new Color(pick.r * .93f, pick.g * .93f, pick.b * .93f, 1) : new Color(pick.r + (1 - pick.r) * .12f, pick.g + (1 - pick.g) * .12f, pick.b + (1 - pick.b) * .12f, 1);
        }
        public static bool TryParseKitHex(string hex, out Color c)
        {
            c = default;
            if (string.IsNullOrEmpty(hex)) return false;
            return ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out c);
        }

        static readonly Color StarterNavy=new Color(.10f,.17f,.30f,1);
        static readonly Color StarterCream=new Color(.96f,.93f,.85f,1);
        /// Starter appearance only. Explicit saved kit picks still use KitTint and
        /// KitDerive exactly; no clothing ID or persistence schema changes.
        Color StarterShirt=>golfKit ? (female?new Color(.9373f,.5725f,.4980f,1):new Color(.1608f,.7176f,.7294f,1)) : (female?new Color(.7647f,.9020f,.3608f,1):new Color(.8824f,.2980f,.2471f,1));
        Color StarterLower=>golfKit ? StarterNavy : (female?new Color(.96f,.94f,.89f,1):new Color(.17f,.30f,.60f,1));
        Color StarterTrim(string role)=>role==RoleShirt||role==RoleShirtTrim ? StarterShirt*.82f:role==RoleShorts||role==RoleShortsBand ? StarterLower*.82f:role==RoleShoe ? (golfKit||!female?StarterNavy:new Color(.93f,.93f,.94f,1)) /* male pack 13 / 14: navy panels on both male shoes (example colour; picks still derive the trim) */:StarterCream;
        bool StarterColour(string role,out Color colour) {
            colour=default;
            // CLOTHING V2 accessories keep their own colours (picks do not reach them): leather belt, metal buckle, white glove leather.
            if(role==RoleBelt){colour=female?new Color(.93f,.92f,.89f,1):new Color(.36f,.22f,.13f,1);return true;}
            if(role==RoleBuckle){colour=new Color(.72f,.73f,.74f,1);return true;}
            if(role==RoleGlove){colour=new Color(.95f,.95f,.93f,1);return true;}
            if(role==RoleShirt)colour=KitTint(StarterShirt);
            else if(role==RoleShirtTrim)colour=KitTint(StarterShirt*.82f);
            else if(role==RoleShorts)colour=KitTint(StarterLower);
            else if(role==RoleShortsBand)colour=KitTint(StarterLower*.82f);
            else if(role==RoleShoe||role==RoleSock||role==RoleGolfGlove)colour=KitTint(golfKit?StarterCream:new Color(.98f,.97f,.94f,1));
            else if(role==RoleSole)colour=KitTint(new Color(.86f,.87f,.82f,1));
            else return false;
            return true;
        }

        // ---- surface (character / cloth shaders). The prefab's imported materials are flat URP Lit; at Awake each hero's own copies move onto the
        // project's TennisCharacter (body, eyes, face decals, racket frame and strings) and TennisCloth (the kit and the racket grip). Roster tints still land in _BaseColor.
        // HERO_DETAIL: skin = smoothness .2, a very weak soft normal; cloth = a seam / collar / hem map + a tiled weave normal + thread break + a grazing sheen
        // (no highlight dot); the decals, grip and strings are off URP Lit. The maps are set HERE (the material assets stay flat Lit: MatchHeroKitTests checks them).
        public const float SkinSmoothness = .38f, SkinWrap = .25f, SkinRim = .075f, EyeSmoothness = .85f, FrameSmoothness = .72f, FrameRim = .075f;
        /// The skin's normal: a soft break in the light, not pores. Strength on the unpacked slope, and tiles per metre (one 256 px tile = 0.17 m).
        public const float SkinBump = 0f, SkinBumpTile = 6f;
        public const float ClothSmoothness = .10f, ClothBlackSmoothness = .25f, ClothWrap = .34f, ClothRim = .065f;
        public const float GripSmoothness = .05f, StringSmoothness = .15f, DecalWrap = .3f;
        /// The male shirt's UV islands are turned ~41 deg to world-up (measured from Male_Kit.fbx: area-weighted direction of up in UV space, -40..-44 deg); turning the weave by +41 puts its threads
        /// vertical / horizontal on the cloth. The female shirt measures -0.2 deg and the other pieces are axis aligned, so they keep 0.
        public const float MaleShirtWeaveAngle = 41f;
        /// Skin pass 2026-10-12: a reddish-brown edge warmth where the light rolls off, so shadows read warm, not grey (pass 1 had .10/.045/.032, originally .12/.035/.02).
        public static readonly Color SkinSubsurface = new Color(.13f, .05f, .02f, 1);
        /// Skin saturation after the pigment (was .88): the chosen tone stays, the rendered skin reads soft peach rather than orange.
        /// Deep tones keep more of their richness (SkinSaturationFor); the light and mid tones, where the orange showed, get the full .74.
        public const float SkinSaturation = .74f, DeepSkinSaturation = .88f;
        public static float SkinSaturationFor(Color tone)
        {
            float luminance = tone.r * .2126f + tone.g * .7152f + tone.b * .0722f;
            return Mathf.Lerp(DeepSkinSaturation, SkinSaturation, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .45f, luminance)));
        }
        /// Bald-base pass: the tennis shoe loses its boxy toe (HeroShoeShape, kept clear of the foot and sock inside), and the shoes' sole line and
        /// the socks' ribbed cuff get their data (HeroKitEdges + TennisCloth _EdgeLines). Used for the full kit (OwnMaterials) and for the distance
        /// kit (HeroGarmentLOD, the locker export's Distance variant), so a far player and the lobby wear the same shoes as a close-up.
        public Mesh FinishFootwear(SkinnedMeshRenderer r, Mesh mesh)
        {
            if (HeroShoeShape.Depth && r && mesh && IsKitV2(mesh) && r.name.Contains("Shoe"))
            {
                var keptV2 = r.sharedMesh; r.sharedMesh = mesh;
                try { return HeroShoeShape.PrepareV2(r, transform, !female); } finally { r.sharedMesh = keptV2; }
            }
            if (golfKit || IsKitV2(mesh) || !r || !mesh) return mesh;
            string tag = r.name.StartsWith("Kit_") ? r.name.Substring(4).Replace("_", "") : r.name;
            bool shoe = tag.StartsWith("Shoe"), sock = tag.StartsWith("Sock");
            if (!shoe && !sock) return mesh;
            var kept = r.sharedMesh; r.sharedMesh = mesh;   // both helpers measure the renderer's mesh in its own bind space
            try
            {
                if (shoe) r.sharedMesh = HeroShoeShape.Prepare(r, transform, body, kit?.FirstOrDefault(k => k && k.name == (tag.EndsWith("L") ? "Kit_Sock_L" : "Kit_Sock_R")));
                return HeroKitEdges.Prepare(r, transform, shoe ? HeroKitEdges.Shoe : HeroKitEdges.Sock);
            }
            finally { r.sharedMesh = kept; }
        }
        void ApplySkinSaturation(Color tone)
        {
            if (System.Environment.GetEnvironmentVariable("VISUAL_HERO_FILMIC") == "1" || System.Environment.GetEnvironmentVariable("VISUAL_HERO_COLOR") == "1") return;
            foreach (var m in skinMaterials ?? System.Array.Empty<Material>()) if (m && m.HasProperty("_Saturation")) m.SetFloat("_Saturation", SkinSaturationFor(tone));
        }
        /// The shoe sole: darker than the white upper (sRGB), and the roughest thing on the kit.
        public static readonly Color KitSole = new Color(KitWhite, KitWhite, KitWhite, 1);
        static readonly string[] EyeParts = { "Sclera", "Iris", "IrisIn", "Pupil", "Limbal", "Catch" };
        static Shader characterShader, clothShader;
        static Shader CharacterShader => characterShader ? characterShader : characterShader = Resources.Load<Shader>("Tennis/Shaders/TennisCharacter");
        static Shader ClothShader => clothShader ? clothShader : clothShader = Resources.Load<Shader>("Tennis/Shaders/TennisCloth");
        static Texture2D weaveMap, skinBumpMap, fabricAtlas, golfFabricAtlas;
        static Texture2D GolfFabricAtlas => golfFabricAtlas ? golfFabricAtlas : golfFabricAtlas = Resources.Load<Texture2D>("Golf/HeroDetail/Golf_FabricAtlas");
        static Texture2D kitV2Atlas;
        /// CLOTHING V2 fabric atlas (version-2 decoder): twill (0,0), pique (1,0), leather grain (0,1), 1x1 rib (1,1).
        static Texture2D KitV2Atlas => kitV2Atlas ? kitV2Atlas : kitV2Atlas = Resources.Load<Texture2D>("Tennis/KitsV2/KitV2_FabricAtlas");
        static readonly Color BowlingPanel = new Color(.86f, .80f, .68f, 1), BowlingPanelDark = new Color(.13f, .17f, .32f, 1), BowlingShoeSaddle = new Color(.55f, .08f, .08f, 1);
        /// Saddle colour for a bowling shoe colour: deep red on light shoes, cream on dark ones (the rental two-tone look for any pick).
        public static Color BowlingSaddleFor(Color shoe) => (.2126f * shoe.r + .7152f * shoe.g + .0722f * shoe.b) > .45f ? BowlingShoeSaddle : BowlingPanel;
        /// Contrast panel colour for a bowling shirt colour: cream panels on mid / dark shirts, navy on light ones.
        public static Color BowlingPanelFor(Color shirt) => (.2126f * shirt.r + .7152f * shirt.g + .0722f * shirt.b) > .62f ? BowlingPanelDark : BowlingPanel;
        static Texture2D kitV3Atlas;
        /// CLOTHING V3 fabric atlas (4 x 4, built from yarn geometry in Blender): see HeroCloth.hlsl FabricV3 for the cells.
        static Texture2D KitV3Atlas => kitV3Atlas ? kitV3Atlas : kitV3Atlas = Resources.Load<Texture2D>("Tennis/ClothV3/KitV3_FabricAtlas");
        static Texture2D WeaveMap => weaveMap ? weaveMap : weaveMap = Resources.Load<Texture2D>("Tennis/HeroDetail/Cloth_Weave");
        static Texture2D FabricAtlas => fabricAtlas ? fabricAtlas : fabricAtlas = Resources.Load<Texture2D>("Tennis/HeroDetail/Cloth_FabricAtlas");
        static Texture2D neutralPigment;
        /// HeroSkinV2 multiplies the albedo by pigment x2: a linear 0.5 leaves the hero's own albedo unchanged.
        static Texture2D NeutralPigment { get { if (!neutralPigment) { neutralPigment = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = "Hero1130 neutral pigment" }; neutralPigment.SetPixel(0, 0, new Color(.5f, .5f, .5f, 1)); neutralPigment.Apply(); } return neutralPigment; } }
        static Texture2D SkinBumpMap => skinBumpMap ? skinBumpMap : skinBumpMap = Resources.Load<Texture2D>("Tennis/HeroDetail/Skin_Soft_N");

        /// How one kit role looks on TennisCloth. tileMetres = the size of one weave tile (8 threads); the smoothness only widens a faint broad gloss (cloth has no highlight dot).
        struct ClothLook { public float smooth, tileMetres, weaveNormal, thread, sheen; public ClothLook(float s, float t, float n, float th, float sh) { smooth = s; tileMetres = t; weaveNormal = n; thread = th; sheen = sh; } }
        static ClothLook ClothFor(string role)
        {
            switch (role)
            {
                case RoleShirt: return new ClothLook(ClothSmoothness, .026f, 1.0f, .55f, .55f);
                case RoleShirtTrim: return new ClothLook(ClothBlackSmoothness, .022f, .8f, .35f, .25f);   // the dark piping band, a little sleeker than the cloth
                case RoleShorts: return new ClothLook(ClothSmoothness, .029f, 1.0f, .55f, .50f);
                case RoleShortsBand: return new ClothLook(ClothBlackSmoothness, .022f, .8f, .35f, .20f);
                case RoleShoe: return new ClothLook(.12f, .024f, .8f, .45f, .35f);
                case RoleSole: return new ClothLook(.04f, .020f, .25f, 0f, 0f);                          // rubber: its own, rougher, no weave to speak of
                case RoleSock: return new ClothLook(.08f, .020f, .9f, .55f, .70f);
                case "Acc_Cap": return new ClothLook(.10f, .024f, .85f, .50f, .40f);       // ACCESSORIES: caps, gloves and the golf bag (HeroAccessories)
                case "Acc_Glove": return new ClothLook(.16f, .020f, .70f, .40f, .15f);
                case "Acc_Bag": return new ClothLook(.12f, .030f, .90f, .55f, .30f);
                default: return new ClothLook(ClothSmoothness, .026f, 1f, .5f, .5f);
            }
        }

        // Golf has coarser pique/twill construction; preserve distinct leather and rubber.
        static ClothLook GolfClothFor(string role)
        {
            switch (role)
            {
                case RoleShirt: return new ClothLook(.10f, .034f, 1.15f, .80f, .32f);
                case RoleShorts: return new ClothLook(.09f, .032f, .95f, .70f, .24f);
                case RoleShoe: return new ClothLook(.18f, .024f, .70f, .45f, .10f);
                case RoleGolfGlove: return new ClothLook(.18f, .022f, .45f, .35f, .10f);
                case RoleGolfHead: return new ClothLook(.08f, .028f, .80f, .55f, .18f);
                default: return ClothFor(role);
            }
        }


        static void GoalPreviewFinish(Material material, bool top, bool bowling, bool tennis, bool female)
        {
            // Broad textile highlights and a little headroom for saturated locker picks.
            material.SetFloat("_StylePass", 1);
            material.SetFloat("_StyleSmooth", top ? .20f : .14f);
            material.SetFloat("_StyleSpec", top ? .08f : .022f);
            material.SetFloat("_StyleEnv", top ? .035f : .018f);
            material.SetFloat("_StyleAOFloor", .68f);
            material.SetFloat("_StyleRamp", top ? .11f : .075f);
            material.SetFloat("_StyleSheen", .022f);
            material.SetFloat("_StyleValueCap", top ? (bowling ? .54f : .56f) : .68f);
            material.SetFloat("_StyleSat", .79f);
            material.SetFloat("_StyleCool", .27f);
            material.SetFloat("_StyleFill", .105f);
            material.SetFloat("_StyleDewarm", .84f);
            material.SetFloat("_RimStrength", .035f);
            material.SetFloat("_FabricDetail", top ? .72f : .58f);
            material.SetFloat("_FibreShine", .10f);
            material.SetFloat("_Mottle", .036f);
            material.SetFloat("_Exposure", .90f);
            material.SetFloat("_AOStrength", bowling && top ? .33f : .58f);
            material.SetFloat("_NormalStrength", bowling && top ? .65f : .87f);
            if (top && tennis)
            {
                // Keep the hot resort light off the pitch of the polo while
                // letting the smoother performance tank reflect a little more.
                material.SetFloat("_StyleValueCap", female ? .61f : .45f);
                material.SetFloat("_StyleSat", female ? .78f : .67f);
                material.SetFloat("_StyleFill", female ? .13f : .09f);
            }
            material.SetFloat("_MaterialMatte", 1);
        }

        static void TailoredSportCloth(Material material, bool bowling, bool top)
        {
            // Let the baked shoulder, waist and knee folds shade through the woven finish.
            material.SetFloat("_StyleSmooth", top ? (bowling ? .34f : .29f) : .22f);
            material.SetFloat("_StyleSpec", top ? (bowling ? .21f : .17f) : .04f);
            material.SetFloat("_StyleEnv", top ? .09f : .025f);
            material.SetFloat("_StyleAOFloor", top ? .44f : .49f);
            material.SetFloat("_StyleRamp", top ? .11f : .08f);
            material.SetFloat("_StyleSheen", top ? .035f : .012f);
            material.SetFloat("_StyleFill", top ? .16f : .13f);
            material.SetFloat("_RimStrength", top ? .075f : .05f);
            material.SetFloat("_FabricDetail", top ? .82f : .67f);
            material.SetFloat("_FibreShine", top ? .32f : .17f);
            material.SetFloat("_Mottle", bowling ? .145f : .12f);
        }

        /// A copy of an authored flat material on `shader`, keeping its colour (a missing shader leaves the flat copy, never a pink one).
        static Material OnShader(Material source, Shader shader, string name)
        {
            if (!shader) return new Material(source) { name = name };
            var m = new Material(shader) { name = name };
            m.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
            return m;
        }
        static Material SkinSurface(Material m, bool bump)
        {
            if (m.HasProperty("_Smoothness") && m.shader == CharacterShader)
            {
                m.SetFloat("_Smoothness", SkinSmoothness); m.SetFloat("_Wrap", SkinWrap); m.SetFloat("_RimStrength", SkinRim);
                m.SetColor("_Subsurface", SkinSubsurface);
                m.SetFloat("_Saturation", SkinSaturation); m.SetFloat("_SpecularStrength", .95f); m.SetFloat("_EnvironmentStrength", .12f);
                if(System.Environment.GetEnvironmentVariable("VISUAL_HERO_FILMIC")=="1")m.SetFloat("_Saturation",1);
                if(System.Environment.GetEnvironmentVariable("VISUAL_HERO_COLOR")=="1"){
                    m.SetFloat("_Saturation",1.10f);m.SetFloat("_Wrap",.18f);
                    m.SetFloat("_Smoothness",.42f);m.SetFloat("_SpecularStrength",1.25f);
                    m.SetFloat("_RimStrength",.045f);m.SetColor("_Subsurface",new Color(.20f,.045f,.02f));
                }
                if (bump && SkinBump > 0 && SkinBumpMap)
                {
                    // the body has no UVs: the soft normal is projected from the bind-pose position in mesh channel 1 (WithBindPose)
                    m.SetTexture("_BumpMap", SkinBumpMap); m.SetFloat("_BumpScale", SkinBump); m.SetFloat("_BumpTriplanar", 1); m.SetFloat("_BumpTile", SkinBumpTile);
                    m.EnableKeyword("_NORMALMAP");
                }
                else { m.DisableKeyword("_NORMALMAP");m.SetFloat("_BumpScale",0);m.SetFloat("_BumpTriplanar",0); }
            }
            return m;
        }
        static Material EyeSurface(Material m)
        {
            if (m.shader == CharacterShader) {
                // Sclera/iris and existing catchlights keep their authored colours. A restrained
                // corneal highlight gives depth without bleaching the face paint.
                m.SetFloat("_Smoothness", EyeSmoothness); m.SetFloat("_Wrap", .18f);
                m.SetFloat("_RimStrength", 0); m.SetFloat("_Saturation", 1);
                m.SetFloat("_SpecularStrength", .55f); m.SetFloat("_EnvironmentStrength", .5f);
            }
            return m;
        }
        /// The painted brows, lids, lips, nostrils and the seam: stickers on the skin. They keep their own colour and their own (authored) smoothness, light like the skin
        /// light a little wrapped (DecalWrap, no subsurface) and take no weave and no skin normal.
        static Material DecalSurface(Material m, Material source)
        {
            if (m.shader == CharacterShader)
            {
                if (source.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", source.GetFloat("_Smoothness"));
                m.SetFloat("_Wrap", DecalWrap); m.SetFloat("_RimStrength", 0);
                m.SetFloat("_SpecularStrength", .25f); m.SetFloat("_EnvironmentStrength", 0);   // a sticker is lit nearly like the flat Lit paint it was: the skin's wrap + warm subsurface would wash the lips and brows pale
                m.SetFloat("_Saturation", 1);   // "keep their colours": the character shader's skin desaturation is not for paint
            }
            return m;
        }
        static Material FrameSurface(Material m)
        {
            if (m.shader == CharacterShader) { m.SetFloat("_Smoothness", FrameSmoothness); m.SetFloat("_RimStrength", FrameRim); m.SetFloat("_Wrap", .18f); m.SetFloat("_Saturation", 1); m.SetFloat("_SpecularStrength", 1.2f); m.SetFloat("_EnvironmentStrength", .65f); }
            return m;
        }
        /// Racket strings: the character shader, a touch smoother than the grip, no weave and no normal.
        static Material StringsSurface(Material m)
        {
            if (m.shader == CharacterShader) { m.SetFloat("_Smoothness", StringSmoothness); m.SetFloat("_Wrap", .2f); m.SetFloat("_RimStrength", 0); m.SetFloat("_SpecularStrength", .45f); m.SetFloat("_EnvironmentStrength", .1f); m.SetFloat("_Saturation", 1); }
            return m;
        }
        /// Racket grip: cloth, dark, rougher than the shirt. The racket meshes have no UVs, so no weave (it would read one texel).
        static Material GripSurface(Material m)
        {
            if (m.shader == ClothShader)
            {
                m.SetFloat("_Smoothness", GripSmoothness); m.SetFloat("_Wrap", ClothWrap); m.SetFloat("_RimStrength", 0);
                m.SetFloat("_WeaveNormal", 0); m.SetFloat("_WeaveThread", 0); m.SetFloat("_SheenStrength", .15f);
            }
            return m;
        }

        /// ACCESSORIES: a finished accessory piece's cloth material. Same look as a kit V2 garment (TennisCloth, fabric atlas v2, the piece's own N / M maps; B of the
        /// M map mixes the base and the trim colour). `name` is the role ("Acc_Cap (hero)"); `maps` is the Resources path without the _N / _M suffix.
        public Material AccessoryCloth(string name, string maps, float metresPerUv, Color baseColour, Color trimColour)
        {
            var m = new Material(ClothShader ? ClothShader : Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            if (m.shader != ClothShader) return m;
            var cl = ClothFor(name.Replace(" (hero)", ""));
            m.SetColor("_BaseColor", KitTint(baseColour)); m.SetColor("_TrimColor", KitTint(trimColour));
            m.SetFloat("_EdgeLines", 0);
            m.SetFloat("_Smoothness", cl.smooth); m.SetFloat("_Wrap", ClothWrap); m.SetFloat("_RimStrength", ClothRim);
            m.SetFloat("_WeaveNormal", cl.weaveNormal * .8f); m.SetFloat("_WeaveThread", cl.thread * .85f); m.SetFloat("_SheenStrength", cl.sheen);
            m.SetFloat("_WeaveTile", metresPerUv > 0 ? metresPerUv / cl.tileMetres : 60f); m.SetFloat("_WeaveAngle", 0);
            var normal = Resources.Load<Texture2D>(maps + "_N"); var mask = Resources.Load<Texture2D>(maps + "_M");
            if (normal && mask)
            {
                m.SetTexture("_NormalMap", normal); m.SetTexture("_MaskMap", mask);
                if (KitV2Atlas) m.SetTexture("_WeaveMap", KitV2Atlas);
                m.SetFloat("_FabricVersion", 2); m.SetFloat("_UseGarmentMaps", 1); m.SetFloat("_NormalStrength", 1);
                m.SetFloat("_Exposure", golfKit ? 1.05f : .84f);
            }
            else if (WeaveMap) m.SetTexture("_WeaveMap", WeaveMap);
            owned.Add(m);
            return m;
        }

        /// ACCESSORIES: the metal / plastic of an accessory (buckles, zip pulls, club shafts): the racket frame's glossy character surface.
        public Material AccessoryMetal(string name, Color colour)
        {
            var src = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Hidden/InternalErrorShader")) { name = name };
            var m = FrameSurface(OnShader(src, CharacterShader, name));
            m.SetColor("_BaseColor", colour);
            Object.DestroyImmediate(src);
            owned.Add(m);
            return m;
        }

        /// Cloth numbers + maps for one kit role on one kit piece. `tag` = Top, Bottom, ShoeL, ShoeR, SockL, SockR (the seam maps are per piece: left and right unwrap differently).
        Material ClothSurface(Material m, string role, string tag, Mesh mesh, int sub, float scale)
        {
            if (m.shader != ClothShader) return m;
            string clothSides = System.Environment.GetEnvironmentVariable("VISUAL_CLOTH_TWO_SIDED");
            var h1130 = Hero1130Body.MapsFor(mesh);   // ROUND 3: the six heroes' outfit garments carry their own construction maps
            bool v2 = IsKitV2(mesh) || h1130.normal;
            if (tag == "Top" && !v2 && (clothSides == "1" || (golfKit && clothSides != "0")))
                m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            var look = golfKit ? GolfClothFor(role) : ClothFor(role);
            m.SetFloat("_EdgeLines", golfKit ? 0 : tag.StartsWith("Shoe") ? HeroKitEdges.Shoe : tag.StartsWith("Sock") ? HeroKitEdges.Sock : 0);
            m.SetFloat("_Smoothness", look.smooth); m.SetFloat("_Wrap", ClothWrap); m.SetFloat("_RimStrength", ClothRim);
            m.SetFloat("_WeaveNormal", look.weaveNormal); m.SetFloat("_WeaveThread", look.thread); m.SetFloat("_SheenStrength", look.sheen);
            if (WeaveMap) m.SetTexture("_WeaveMap", WeaveMap);
            // one weave tile = tileMetres on the cloth, whatever the unwrap's density: tiles per UV unit = metres per UV / tileMetres
            float mpu = MetresPerUv(mesh, sub, scale);
            m.SetFloat("_WeaveTile", mpu > 0 ? mpu / look.tileMetres : 60f);
            if (!female && tag == "Top" && role == RoleShirt) m.SetFloat("_WeaveAngle", MaleShirtWeaveAngle);
            string garment = v2 ? $"{KitSportFolder}/KitsV2/{(female ? "Female" : "Male")}/KitV2_{KitSportFolder}_{(female ? "Female" : "Male")}_{tag}"
                : golfKit ? $"Golf/HeroDetail/Golf_{(female ? "Female" : "Male")}_{tag}" : $"Tennis/HeroDetail/Kit_{(female ? "Female" : "Male")}_{tag}";
            var normal = h1130.normal ? h1130.normal : Resources.Load<Texture2D>(garment + "_N");
            var mask = h1130.mask ? h1130.mask : Resources.Load<Texture2D>(garment + "_M");
            if (normal && mask)
            {
                m.SetTexture("_NormalMap", normal); m.SetTexture("_MaskMap", mask);
                var atlas = v2 ? KitV2Atlas : golfKit ? GolfFabricAtlas : FabricAtlas;
                if (atlas) m.SetTexture("_WeaveMap", atlas);
                if (golfKit || v2) m.SetFloat("_FabricVersion", 2);
                m.SetFloat("_UseGarmentMaps", 1); m.SetFloat("_NormalStrength", 1);
#if UNITY_EDITOR
                // Capture-only isolation of garment normal-map bake artifacts.
                string topNormalReview = System.Environment.GetEnvironmentVariable("VISUAL_TOP_NORMAL_STRENGTH");
                if (tag == "Top" && float.TryParse(topNormalReview, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float topNormalStrength))
                    m.SetFloat("_NormalStrength", Mathf.Clamp(topNormalStrength, 0, 2));
#endif
                m.SetColor("_TrimColor", new Color(KitBlackR, KitBlackR, KitBlackB, 1));
                m.SetFloat("_WeaveNormal", look.weaveNormal * .8f); m.SetFloat("_WeaveThread", look.thread * .85f);
                // New construction UVs use the fabric atlas at their authored orientation.
                // The legacy 41-degree male correction remains above for old garments.
                m.SetFloat("_WeaveAngle", 0);
                m.SetFloat("_Exposure", tag.StartsWith("Shoe") ? .78f : golfKit ? 1.05f : .84f);
                if (v2) m.SetFloat("_EdgeLines", 0);
                // CLOTHING V3: the Blender yarn atlas, fibre shine and tonal grain (VISUAL_CLOTH_V3=0 keeps the V2 look for A/B).
                if (v2 && KitV3Atlas && System.Environment.GetEnvironmentVariable("VISUAL_CLOTH_V3") != "0")
                {
                    m.SetTexture("_WeaveMap", KitV3Atlas); m.SetFloat("_AtlasVersion", 3);
                    m.SetFloat("_KnitCell", tag.StartsWith("Sock") || (female && !golfKit && tag == "Top") ? 4 : 1);   // jersey tank + socks, pique polos
                    // bowling shirts: rayon (V3 ids, M alpha * 15) with cream contrast panels in the trim channel
                    if (kitSport == "Bowling" && tag == "Top") { m.SetFloat("_FabricVersion", 3); m.SetColor("_TrimColor", KitTint(BowlingPanelFor(m.GetColor("_BaseColor")))); }
                    if (kitSport == "Bowling" && tag.StartsWith("Shoe")) m.SetColor("_TrimColor", KitTint(BowlingShoeSaddle));
                    // female tennis top (ref sheet 09): smooth fine performance jersey, not a chunky knit: finer stitches, flatter relief, less grain
                    if (female && !golfKit && string.IsNullOrEmpty(kitSport) && tag == "Top")
                    { m.SetFloat("_FabricDetail", .45f); m.SetFloat("_WeaveTile", m.GetFloat("_WeaveTile") * 2f); m.SetFloat("_Mottle", .04f); }
                    // STYLE PILOT (clothing-mm clone only, 2026-10-30): fabric finish on every tennis / golf top + bottom of the four heroes:
                    // soft knit sheen (no plastic hot spot), colour headroom (value cap + eased saturation), cool shadow side, fine knit kept
                    // FN7 look (Adnan 10-30: "the best I've seen" -> "implement it to all sports"): every shirt of the tennis, golf and bowling
                    // heroes (male + female) gets the smooth glossy finish; the rebuilt polos (male tennis FN7, male golf G1) also get the deeper
                    // fold shadows their maps were baked for. Plus a garment fill + a counter to the warm venue grade (court lighting for clothes).
                    bool styleEnabled = System.Environment.GetEnvironmentVariable("STYLE_PILOT") != "0";
                    bool styleKit = styleEnabled && tag == "Top";
                    if (styleEnabled && tag == "Bottom")
                    {
                        // bottoms keep their own matte finish; they only get the court lighting for clothes (fill + counter to the warm grade)
                        m.SetFloat("_StylePass", 1); m.SetFloat("_StyleSmooth", .35f); m.SetFloat("_StyleSpec", 0); m.SetFloat("_StyleEnv", 0);
                        m.SetFloat("_StyleAOFloor", .70f); m.SetFloat("_StyleRamp", .06f); m.SetFloat("_StyleSheen", 0); m.SetFloat("_StyleValueCap", 1); m.SetFloat("_StyleSat", 1); m.SetFloat("_StyleCool", 0);
                        m.SetFloat("_StyleFill", .22f); m.SetFloat("_StyleDewarm", .8f);
                        if (female && kitSport == "Bowling") m.SetFloat("_StyleSmooth", .22f);   // PORT step 3: her dark bowling trousers, matte
                        if (HeroShoeShape.Presence) { m.SetFloat("_StyleValueCap", .88f); m.SetFloat("_StyleSat", .94f); m.SetFloat("_StyleCool", .4f); m.SetFloat("_StyleFill", .15f); }
                    }
                    if (styleKit)
                    {
                        bool top = true, rebuilt = !female && kitSport != "Bowling";
                        string sportDir = golfKit ? "Golf" : kitSport == "Bowling" ? "Bowling" : "Tennis", sexDir = female ? "Female" : "Male";
                        m.SetFloat("_StylePass", 1); m.SetFloat("_StyleSmooth", .75f); m.SetFloat("_StyleSpec", .90f); m.SetFloat("_StyleEnv", .55f);
                        m.SetFloat("_StyleAOFloor", rebuilt ? .45f : .70f); m.SetFloat("_StyleRamp", .12f);
                        m.SetFloat("_StyleSheen", 0); m.SetFloat("_StyleValueCap", 1); m.SetFloat("_StyleSat", 1); m.SetFloat("_StyleCool", 0);
                        m.SetFloat("_StyleFill", .30f); m.SetFloat("_StyleDewarm", .8f);
                        if (female && HeroShoeShape.Depth) { m.SetFloat("_StyleSmooth", .50f); m.SetFloat("_StyleSpec", .45f); m.SetFloat("_StyleEnv", .18f); m.SetFloat("_StyleAOFloor", .50f); }
                        // PORT step 3 (12-06, look chat): her bowling top is poplin: matte cloth, not the glossy FN7 shirt finish
                        if (female && kitSport == "Bowling") { m.SetFloat("_StyleSmooth", .30f); m.SetFloat("_StyleSpec", .15f); m.SetFloat("_StyleEnv", .04f); }
                        if (HeroShoeShape.Presence)
                        {
                            // a saturated pick no longer clips to one flat colour: the build under the shirt reads in sun as well as in the studio
                            float Pv(string k, float d) => float.TryParse(System.Environment.GetEnvironmentVariable(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pv) ? pv : d;
                            m.SetFloat("_StyleValueCap", Pv("HERO_CLOTH_CAP", .84f)); m.SetFloat("_StyleSat", Pv("HERO_CLOTH_SAT", .92f)); m.SetFloat("_StyleCool", Pv("HERO_CLOTH_COOL", .5f)); m.SetFloat("_StyleFill", Pv("HERO_CLOTH_FILL", .16f));
                        }
                        m.SetFloat("_RimStrength", .40f); m.SetFloat("_FabricDetail", .12f); m.SetFloat("_Mottle", .01f); m.SetFloat("_FibreShine", .4f); m.SetFloat("_Exposure", golfKit ? 1.0f : .92f);
                        // CLOTH JIGGLE: inertia wobble from each top's looseness map (Resources/<sport>/KitsV2/<sex>/KitV2_<sport>_<sex>_Top_J) + per-hero springs
                        var jig = top && !h1130.normal ? Resources.Load<Texture2D>($"{sportDir}/KitsV2/{sexDir}/KitV2_{sportDir}_{sexDir}_Top_J") : null;   // (looseness map in the classic kit's UVs)
                        if (jig && System.Environment.GetEnvironmentVariable("CLOTH_JIGGLE") != "0")
                        {
                            m.SetTexture("_JiggleMap", jig); m.SetFloat("_JigOn", 1);
                            var cj = GetComponent<ClothJiggle>(); if (!cj) cj = gameObject.AddComponent<ClothJiggle>();
                            cj.material = m;
                        }
                    }
                    if (styleEnabled && (tag == "Top" || tag == "Bottom") && (golfKit || kitSport == "Bowling"))
                        TailoredSportCloth(m, kitSport == "Bowling", tag == "Top");
                    if (styleEnabled && (tag == "Top" || tag == "Bottom"))
                        GoalPreviewFinish(m, tag == "Top", kitSport == "Bowling", !golfKit && string.IsNullOrEmpty(kitSport), female);
                }
            }
            else
            {
                var seams = Resources.Load<Texture2D>(garment);
                if (seams && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", seams);
            }
            if (!v2 && mesh && ((tag == "Top" && mesh.name.StartsWith("TailoredPolo")) || (tag == "Bottom" && mesh.name.StartsWith("TailoredSkirt"))))
            {
                // This source has a newly authored collar: legacy construction-map UVs
                // no longer describe that panel. Shape and neutral fine weave carry it.
                m.SetFloat("_UseGarmentMaps", 0);
                if (WeaveMap) m.SetTexture("_WeaveMap", WeaveMap);
                m.SetFloat("_WeaveTile", mpu > 0 ? mpu / .010f : 120f);
                m.SetFloat("_WeaveAngle", 0); m.SetFloat("_WeaveNormal", .075f);
                m.SetFloat("_WeaveThread", .035f); m.SetFloat("_SheenStrength", .22f);
                m.SetFloat("_Wrap", .26f); m.SetFloat("_RimStrength", .035f);
            }
            if (golfKit) HeroGolfSurfaceFinish.Cloth(m, tag);
            if (h1130.normal) m.SetFloat("_FabricVersion", 3);   // the six heroes' masks: fabric id = alpha x 15 (V3 atlas ids)
            return m;
        }

        // metres per UV unit of a kit submesh = sqrt(3D area / UV area). The unwraps are uniform density (+-25 % across islands), so one number per piece does.
        static readonly System.Collections.Generic.Dictionary<long, float> uvDensity = new System.Collections.Generic.Dictionary<long, float>();
        static float MetresPerUv(Mesh mesh, int sub, float scale)
        {
            if (!mesh || !mesh.isReadable || mesh.subMeshCount == 0) return 0;
            sub = Mathf.Clamp(sub, 0, mesh.subMeshCount - 1);
            long key = ((long)mesh.GetInstanceID() << 4) ^ (uint)sub;
            if (!uvDensity.TryGetValue(key, out float d))
            {
                d = 0;
                var v = mesh.vertices; var uv = mesh.uv; var tri = mesh.GetTriangles(sub);
                if (uv.Length == v.Length)
                {
                    double a3 = 0, a2 = 0;
                    for (int t = 0; t + 2 < tri.Length; t += 3)
                    {
                        int i0 = tri[t], i1 = tri[t + 1], i2 = tri[t + 2];
                        a3 += Vector3.Cross(v[i1] - v[i0], v[i2] - v[i0]).magnitude * .5;
                        Vector2 e1 = uv[i1] - uv[i0], e2 = uv[i2] - uv[i0];
                        a2 += Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * .5;
                    }
                    if (a2 > 1e-9) d = (float)System.Math.Sqrt(a3 / a2);
                }
                uvDensity[key] = d;
            }
            return d * scale;
        }

        // The body mesh has no UVs, so its soft normal needs a mapping that rides on the skin: a copy of the mesh with the BIND-POSE position in channel 1.
        // One copy per source mesh, shared by every hero of that sex. Null if the mesh cannot be read (the skin then keeps its own normal).
        static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> bindPoseMeshes = new System.Collections.Generic.Dictionary<Mesh, Mesh>();
        static Mesh WithBindPose(Mesh src)
        {
            if (!src || !src.isReadable) return null;
            if (bindPoseMeshes.TryGetValue(src, out var copy) && copy) return copy;
            copy = Object.Instantiate(src); copy.name = src.name + " (bind pose)"; copy.hideFlags = HideFlags.DontSave;
            // CHARACTER QUALITY 10-24: the FBX's second UV layer is the skin texture unwrap (SkinUnwrap); it moves to channel 4 before
            // channel 1 takes the bind pose
            var unwrap = new System.Collections.Generic.List<Vector2>(); src.GetUVs(1, unwrap);
            if (unwrap.Count == src.vertexCount && src.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord1) == 2) copy.SetUVs(4, unwrap);
            copy.SetUVs(1, new System.Collections.Generic.List<Vector3>(src.vertices));
            bindPoseMeshes[src] = HeroMeshCache.Track(copy, src); return copy;
        }

        /// CHARACTER QUALITY 10-24: the baked skin set (Resources/Tennis/SkinMaps/<Sex>_skin_pigment / _mask) on a body that carries the
        /// SkinUnwrap layout in channel 4. VISUAL_SKIN_TEX=0 keeps the untextured skin.
        void SkinTextures(Material m, Mesh mesh)
        {
            if (!m || !m.HasProperty("_SkinTex") || System.Environment.GetEnvironmentVariable("VISUAL_SKIN_TEX") == "0") return;
            if (!mesh || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord4)) return;
            string sex = female ? "Female" : "Male";
            var pigment = Resources.Load<Texture2D>("Tennis/SkinMaps/" + sex + "_skin_pigment");
            var mask = Resources.Load<Texture2D>("Tennis/SkinMaps/" + sex + "_skin_mask");
            if (!pigment || !mask) return;
            m.SetTexture("_SkinPigmentMap", pigment); m.SetTexture("_SkinMaskMap", mask); m.SetFloat("_SkinTex", 1);
            if (float.TryParse(System.Environment.GetEnvironmentVariable("VISUAL_SKIN_COOLFILL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cool))
                m.SetFloat("_SkinCoolFill", cool);   // look-dev override of the shader default
        }

        static bool IsEye(Material m)
        {
            if (!m) return false;
            string n = m.name; int cut = n.LastIndexOf('_');
            return cut >= 0 && System.Array.IndexOf(EyeParts, n.Substring(cut + 1).Replace(" (hero)", "")) >= 0;
        }

        Material[] skinMaterials; Material[] faceMaterials; Color authoredSkin;
        bool referenceAnatomy, originalSeam, hero1130;
        public bool IsHero1130 => hero1130;
        /// The racket and accessory part of OwnMaterials for the new bodies (no classic body/face/kit chain: Hero1130Body).
        void FinishHero1130()
        {
            if (racketFrame && racketFrame.sharedMaterial)
            {
                frameMaterial = FrameSurface(OnShader(racketFrame.sharedMaterial, CharacterShader, racketFrame.sharedMaterial.name + " (hero)"));
                frameDefault = frameMaterial.HasProperty("_BaseColor") ? frameMaterial.GetColor("_BaseColor") : Color.white;
                racketFrame.sharedMaterial = frameMaterial; owned.Add(frameMaterial);
            }
            // BASIC HEROES 11-30 (Adnan: "lit by the game itself, not pre-lit"): the skin goes on the game's character shader (TennisCharacter:
            // wrap, subsurface, rim, the triplanar skin normal from the bind pose) with the Tripo colour as albedo, and the garments on the
            // game's cloth shader (TennisCloth weave/sheen, starter colours, tinted through the kit roles). HERO_1130_SHADER=0 = plain URP Lit.
            bool gameShaders = System.Environment.GetEnvironmentVariable("HERO_1130_SHADER") != "0";
            if (gameShaders && body && body.sharedMaterials.Length > 0 && body.sharedMaterials[0])
            {
                var src = body.sharedMaterials[0];
                var bound = WithBindPose(body.sharedMesh); bool bump = bound != null;
                if (bump) body.sharedMesh = bound;
                var skin = SkinSurface(OnShader(src, CharacterShader, src.name.Replace(" (hero)", "") + " (hero skin)"), bump);
                skin.SetTexture("_BaseMap", src.GetTexture("_BaseMap")); skin.SetColor("_BaseColor", Color.white);
                // SIX HEROES 12-01 (Adnan: "one skin shade everywhere and the environment lights the skin"): the hero's own albedo at full colour
                // (the classic 0.74 desaturation greys a real skin texture), a skin-level highlight, and _SceneLit: scene sun, extra lights and
                // SH ambient/probes as they are (no camera-side presentation fill, bounded hero light or camera rim). HERO_1130_SCENELIT=0 = classic hero lighting.
                // SIX HEROES 12-01 ("way more depth"): the game's HeroSkinV2 skin (HeroFaceSkin: pre-integrated scatter, broad + oil GGX lobes,
                // transmission through thin parts, baked AO) with the hero's own sculpt normal (baked from the full-res mesh) under the pore normal.
                var faceSkin = Resources.Load<Shader>("Tennis/Shaders/HeroFaceSkin");
                var macro = src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") : null; var mask = src.HasProperty("_OcclusionMap") ? src.GetTexture("_OcclusionMap") : null;
                if (faceSkin && macro && mask && bump && System.Environment.GetEnvironmentVariable("HERO_1130_SKINV2") != "0")
                {
                    owned.Remove(skin); if (Application.isPlaying) Object.Destroy(skin); else Object.DestroyImmediate(skin);
                    skin = new Material(faceSkin) { name = src.name.Replace(" (hero)", "") + " (hero skin v2)" };
                    skin.SetTexture("_BaseMap", src.GetTexture("_BaseMap")); skin.SetColor("_BaseColor", Color.white);
                    skin.SetFloat("_SkinTex", 1); skin.SetTexture("_SkinPigmentMap", NeutralPigment); skin.SetTexture("_SkinMaskMap", mask);
                    skin.SetTexture("_MacroNormalMap", macro); skin.SetFloat("_MacroScale", float.TryParse(System.Environment.GetEnvironmentVariable("HERO_1130_SCULPT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms) ? ms : 1f);
                    if (SkinBumpMap) { skin.SetTexture("_BumpMap", SkinBumpMap); skin.SetFloat("_BumpScale", .22f); skin.SetFloat("_BumpTriplanar", 1); skin.SetFloat("_BumpTile", 9f); }
                    skin.EnableKeyword("_NORMALMAP");
                    skin.SetFloat("_SceneLit", 1); skin.SetFloat("_Saturation", 1f); skin.SetFloat("_SkinLightChroma", .75f); skin.SetFloat("_SkinCoolFill", .30f);
                    skin.SetFloat("_SkinScatter", .9f); skin.SetFloat("_SkinTransmission", .4f); skin.SetFloat("_SkinAO", 1); skin.SetFloat("_SkinSpecular", 1.3f);
                    skin.SetFloat("_Smoothness", .42f); skin.SetFloat("_SpecularStrength", .7f); skin.SetFloat("_EnvironmentStrength", .12f); skin.SetFloat("_RimStrength", .03f);
                    skin.SetFloat("_Wrap", .22f); skin.SetColor("_Subsurface", SkinSubsurface);
                    Hero1130Body.ApplyFace(skin, female);   // MALE FACES 12-01: per-hero face map (HERO_1130_FACE=0 = off)
                    owned.Add(skin); body.sharedMaterials = Enumerable.Repeat(skin, body.sharedMaterials.Length).ToArray();
                }
                else if (System.Environment.GetEnvironmentVariable("HERO_1130_SCENELIT") != "0" && skin.HasProperty("_SceneLit"))
                { skin.SetFloat("_SceneLit", 1); skin.SetFloat("_Saturation", 1); skin.SetFloat("_SpecularStrength", .6f); skin.SetFloat("_Smoothness", .36f); skin.SetFloat("_RimStrength", .04f); }
                owned.Add(skin); body.sharedMaterials = Enumerable.Repeat(skin, body.sharedMaterials.Length).ToArray();
            }
            foreach (var (part, r) in Hero1130Body.Garments(this))
            {
                if (!r) continue;
                // PORT step 3 (12-06): the dress's undershorts are part of the dress: they take the dress (shirt) colour role
                string role = part == "Top" ? RoleShirt : part == "Bottom" ? (female && Hero1130Body.Worn(this) == "tennis" ? RoleShirt : RoleShorts) : part == "Shoes" ? RoleShoe : part == "Socks" ? RoleSock : null;
                var m = r.sharedMaterial;
                if (gameShaders && role != null)
                {
                    // tag "H1130_*": no classic detail maps (they are cut for the classic garment UVs)
                    // ROUND 3: outfit garments with their own construction maps take the shirt / bottom finish (FN7) like the classic kit
                    string ctag = Hero1130Body.MapsFor(r.sharedMesh).normal && (part == "Top" || part == "Bottom" || part == "Shoes" || part == "Socks") ? part : "H1130_" + part;   // PORT step 2: rebuilt shoes / socks carry maps
                    m = ClothSurface(OnShader(m, ClothShader, role + " (hero)"), role, ctag, r.sharedMesh, 0, r.transform.lossyScale.x);
                    if (ctag == "Shoes" && m.HasProperty("_ShoeZones")) m.SetFloat("_ShoeZones", 1);   // PORT step 2: midsole / outsole / laces / lining finishes from the shoe mask's zone ids
                    if (StarterColour(role, out var starter)) { if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", starter); if (m.HasProperty("_Color")) m.SetColor("_Color", starter); }
                    // ROUND 3: the outfit's trim (collar / cuffs / armholes) starts on the starter shade, not black; SetKit derives it from the pick
                    if (ctag == part && kitSport != "Bowling" && m.HasProperty("_TrimColor")) m.SetColor("_TrimColor", KitTint(StarterTrim(role)));
                    r.sharedMaterial = m;
                }
                // SPORT OUTFITS 12-02: the sport Top/Bottom are single cloth sheets (no inner shell): both sides drawn, so a sleeve, collar or
                // skirt opening shows cloth, not the hidden skin under it (the material is this hero's own copy, Hero1130Body.Apply)
                if (Hero1130Body.Worn(this) != null && (part == "Top" || part == "Bottom") && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0);
                owned.Add(m);
                if (role == null || role == RoleSock) continue;   // socks keep their starter colour (SetKit has no sock pick)
                if (!kitMaterials.TryGetValue(role, out var list)) kitMaterials[role] = list = new System.Collections.Generic.List<Material>();
                list.Add(m); if (!kitAuthored.ContainsKey(role)) kitAuthored[role] = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            }
            if (System.Environment.GetEnvironmentVariable("HERO_1130_SEAT") != "0") HeroRacketSeat.Apply(this);
            HeroAccessories.Setup(this);
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= HeroRimLight.Layer;
        }
        readonly System.Collections.Generic.Dictionary<Material, Color> anatomicalPaint = new();
        Material frameMaterial; Color frameDefault = Color.white;
        // role -> this hero's material(s) for it: one per kit piece that uses the role (the left and right shoe / sock carry their own seam maps), all recoloured together
        readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<Material>> kitMaterials = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<Material>>();
        readonly System.Collections.Generic.Dictionary<string, Material> kitByPiece = new System.Collections.Generic.Dictionary<string, Material>();
        readonly System.Collections.Generic.Dictionary<string, Color> kitAuthored = new System.Collections.Generic.Dictionary<string, Color>();
        readonly System.Collections.Generic.List<UnityEngine.Object> owned = new System.Collections.Generic.List<UnityEngine.Object>();

        /// Kept so the driver and legacy callers read it like the old look (no hands are posed here: the grip is baked into the clips).
        public bool externalAnimation = true;
        public void ApplyHands(int rollStroke, float rollWeight, bool leftGrip) { }

        void Awake()
        {
            OwnMaterials();
            if (!GetComponent<HeroGripPolish>()) gameObject.AddComponent<HeroGripPolish>().look = this;
            if (face && !GetComponent<MatchHeroFacePerformance>()) gameObject.AddComponent<MatchHeroFacePerformance>().look = this;
            if (!golfKit && !GetComponent<HeroGarmentLOD>()) gameObject.AddComponent<HeroGarmentLOD>().look = this;
            KitV2PoseCorrectives.Attach(this);
            FemaleHeroAlive.Attach(this);
            GarmentConstruction.Apply(this, owned);
            PoloCloth.Attach(this, owned);
            KitDetail.Apply(this);
            WrinkleBlend.Attach(this);
            HeroPalmSolve.Attach(this);   // EVERYDAY 11-23: the palm turns through the forearm within its range (empty hands)
            ClothesReal.Attach(this);   // map-polish clothes 11-24: real thread scale + fabric finish, last word on garment materials
        }

        /// This hero's own copies of the shared skin and frame materials, so a tint never reaches the prefab asset or another hero.
        void OwnMaterials()
        {
            if (skinMaterials != null) return;
            hero1130 = Hero1130Body.Apply(this);   // BASIC HEROES 11-30: HERO_1130=1 swaps in the new bodies (classic stays the fallback)
            if (hero1130) { skinMaterials = new Material[0]; FinishHero1130(); return; }
            originalSeam = HeroOriginalSeamAnatomy.Apply(this);
            referenceAnatomy = originalSeam || HeroReferenceAnatomy.Apply(this);
            if (!golfKit && kit != null && !IsKitV2(KitPiece("Kit_Top"))) {
                bool tailoredPolo = System.Environment.GetEnvironmentVariable(female ? "VISUAL_TAILORED_FEMALE_POLO" : "VISUAL_TAILORED_POLO") != "0";
                var fitted=Resources.Load<GameObject>((tailoredPolo ? "Tennis/KitsTailored/" : "Tennis/KitsFitted/")+(female ? "Female":"Male"));
                var src=fitted ? fitted.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.name=="Kit_Top"):null;
                var live=kit.FirstOrDefault(r=>r&&r.name=="Kit_Top");
                if(src&&live){var map=GetComponentsInChildren<Transform>(true).GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());live.sharedMesh=src.sharedMesh;live.bones=src.bones.Select(b=>map[b.name]).ToArray();if(tailoredPolo){live.sharedMaterials=src.sharedMaterials;live.sharedMesh=Object.Instantiate(src.sharedMesh);live.sharedMesh.name="TailoredPolo32 "+(female?"Female":"Male");owned.Add(live.sharedMesh);}}
            }
            if (!golfKit && female && kit != null && !IsKitV2(KitPiece("Kit_Bottom")) && System.Environment.GetEnvironmentVariable("VISUAL_TAILORED_FEMALE_SKIRT") != "0") {
                var source = Resources.Load<GameObject>("Tennis/KitsTailored/FemaleSkirt");
                var src = source ? source.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "Kit_Bottom") : null;
                var live = kit.FirstOrDefault(r => r && r.name == "Kit_Bottom");
                if (src && live) {
                    var bones = GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                    live.sharedMesh = Object.Instantiate(src.sharedMesh); live.sharedMesh.name = "TailoredSkirt33 Female"; owned.Add(live.sharedMesh);
                    live.bones = src.bones.Select(b => bones[b.name]).ToArray(); live.sharedMaterials = src.sharedMaterials;
                }
            }
            if (body)
            {
                // the soft skin normal needs the bind-pose position in mesh channel 1 (the body has no UVs): a shared copy of the body mesh carries it
                body.sharedMesh=HeroHandWeights.Prepare(body,female);
                body.sharedMesh=HeroHandShape.Prepare(body,female);   // 10-19: fuller female fingers and pads (hand reference sheets)
                body.sharedMesh=HeroFingerRig.Prepare(body,female);       // NATURAL FINGERS 11-23: her knuckles spread, fingers shortened, right thumb = left
                body.sharedMesh=HeroArmTransplant.Prepare(body,female);   // EVERYDAY 11-23: her forearm + hand rebuilt from his structure (HANDS_DIAGNOSIS.md)
                body.sharedMesh=HeroHandRemake.Prepare(body,female);      // 11-23: both heroes' hands = the hand-remake reference sculpts (HeroHand_*.json)
                body.sharedMesh=female ? HeroShoulderWeights.Prepare(body) : HeroGarmentAxillaWeights.Prepare(body,false);
                body.sharedMesh=HeroBuild.Prepare(this,body,body.sharedMesh,false);
                if (!referenceAnatomy) {
                    body.sharedMesh=HeroHeadVolume.Prepare(this);
                    body.sharedMesh=HeroSkinNormals.Prepare(body,Bone(HumanBodyBones.Head));
                }
                else if(originalSeam && (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("VISUAL_CHARACTER_NORMALS")) || System.Environment.GetEnvironmentVariable("VISUAL_CHARACTER_NORMALS")=="continuous" || System.Environment.GetEnvironmentVariable("VISUAL_CHARACTER_NORMALS")=="soft"))
                    body.sharedMesh=HeroSkinNormals.Prepare(body,Bone(HumanBodyBones.Head),true);
                if (golfKit) body.sharedMesh=HeroGolfSurfaceFinish.BodyNormals(body);
                body.sharedMesh=HeroBlinkNormalField.Prepare(body.sharedMesh);
                var bound = WithBindPose(body.sharedMesh); bool bump = bound != null;
                if (bump) body.sharedMesh = bound;
                var shared = body.sharedMaterials; skinMaterials = new Material[shared.Length];
                authoredSkin = shared.Length > 0 && shared[0] ? (shared[0].HasProperty("_BaseColor") ? shared[0].GetColor("_BaseColor") : shared[0].color) : skinTone;
                // OriginalSeam FBX retains Blender's linear Base Color values.
                // Unity Color properties and locker picks use sRGB authoring values.
                // Convert this imported default once; later SetSkin picks stay exact.
                if (originalSeam) { authoredSkin = authoredSkin.gamma; skinTone = authoredSkin; }
                for (int i = 0; i < shared.Length; i++)
                {
                    skinMaterials[i] = shared[i] ? SkinSurface(OnShader(shared[i], CharacterShader, shared[i].name + " (hero)"), bump) : null;
                    if (skinMaterials[i]) {
                        if(!referenceAnatomy || originalSeam)HeroHeadSurface.Configure(this,skinMaterials[i]);
                        if(originalSeam){
                            skinMaterials[i].SetColor("_BaseColor", skinMaterials[i].GetColor("_BaseColor").gamma);
                            HeroOriginalSeamAnatomy.ConfigurePigment(skinMaterials[i]);
                            skinMaterials[i].SetFloat("_SkinPigmentUV",System.Environment.GetEnvironmentVariable("VISUAL_CHARACTER_LIP_FINISH")=="0"?1:2);
                        }
                        if (bump) SkinTextures(skinMaterials[i], body.sharedMesh);
                        if(System.Environment.GetEnvironmentVariable("VISUAL_CHARACTER_SKIN_FINISH")=="1" ||
                           (originalSeam && System.Environment.GetEnvironmentVariable("VISUAL_CHARACTER_SKIN_FINISH")!="0"))
                            skinMaterials[i].SetFloat("_SkinFinish",female?2:1);
                        if (golfKit) HeroGolfSurfaceFinish.Skin(skinMaterials[i]);
                        owned.Add(skinMaterials[i]);
                    }
                }
                body.sharedMaterials = skinMaterials;
                ApplySkinSaturation(skinTone);
                HeroForearmTwist.Build(this);
                // Golf keeps its authored torso/shoulder bridge, while both golfers get
                // the same volume-preserving elbow/wrist skinning as the other heroes.
                if(!golfKit || female || System.Environment.GetEnvironmentVariable("GOLF_ARM_VOLUME")!="0")
                    HeroArmSkinning.Build(body, limbOnly:golfKit);
                HeroFingerRig.Attach(this);
                BindKitV2();
                HeroShoulderDeformation.Attach(this);
                MaleFaceFinish.Attach(this);   // male face pass 2026-10-18: eye depth + painted form (no-op for the female)
                ApplyKitV2Cover();
            }
            else skinMaterials = new Material[0];
            if (face)
            {
                // The body supplies the complete head silhouette. Face decals
                // cast redundant layered shadows (47 draws measured in court A/B).
                face.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                // The eyes get the glossy eye surface; every other face material is a painted decal (brows, lids, lips, nostrils, seam) and moves onto the
                // character shader with its own colour, no weave and no skin smoothness.
                var fm = face.sharedMaterials; bool changed = false;
                for (int i = 0; i < fm.Length; i++)
                {
                    if (!fm[i]) continue;
                    var src = fm[i];
                    bool eye = referenceAnatomy ? new[]{"Sclera","Iris","Pupil","Limbal","Catch"}.Any(n=>src.name.Contains(n)) : IsEye(src);
                    fm[i] = eye ? EyeSurface(OnShader(src, CharacterShader, src.name + " (hero)")) : DecalSurface(OnShader(src, CharacterShader, src.name + " (hero)"), src);
                    if (!referenceAnatomy) ConfigureFaceRole(fm[i], src.name);
                    if(originalSeam)HeroOriginalSeamAnatomy.ConfigureFeature(fm[i],src.name);
                    if(src.name.Contains("Face_Lip")&&!src.name.Contains("LipUp")){fm[i].SetFloat("_Smoothness",.42f);fm[i].SetFloat("_SpecularStrength",.45f);}
                    if (FollowsSkin(src.name)) anatomicalPaint[fm[i]] = fm[i].GetColor("_BaseColor");
                    owned.Add(fm[i]); changed = true;
                }
                if (changed) face.sharedMaterials = fm;
                var filter = face.GetComponent<MeshFilter>();
                if (!referenceAnatomy && filter && filter.sharedMesh) {
                    filter.sharedMesh=HeroFaceCraft.Prepare(this,filter.sharedMesh,fm);
                    var rounded=HeroEyeRim.Append(this,filter.sharedMesh);
                    if(rounded){filter.sharedMesh=rounded;owned.Add(rounded);var rim=SkinSurface(OnShader(skinMaterials[0],CharacterShader,"Face_EyelidRim (hero)"),false);rim.SetFloat("_FaceRole",9);rim.SetFloat("_PaintLift",.00005f);owned.Add(rim);fm=fm.Concat(new[]{rim}).ToArray();face.sharedMaterials=fm;}
                    var fitted = HeroLidGeometry.Append(this,filter.sharedMesh,fm);
                    if (fitted) {
                        filter.sharedMesh=fitted;owned.Add(fitted);
                        var lid=SkinSurface(OnShader(skinMaterials[0],CharacterShader,"Face_Closure (hero)"),false);
                        lid.SetVector("_HeadOrigin",Vector4.zero);lid.SetFloat("_FaceRole",5);lid.SetFloat("_PaintLift",.0002f);owned.Add(lid);
                        fm=fm.Concat(new[]{lid}).ToArray();face.sharedMaterials=fm;
                    }
                }
                faceMaterials = fm;
                if (!referenceAnatomy) { ConfigureEyeGeometry(); HeroOriginalMaterial.ConfigureFace(this,faceMaterials); }
            }
            // Bald-base pass: the female golf skirt sits close to the hips (hands visible beside it), garment-only.
            if (golfKit && female && kit != null && !IsKitV2(KitPiece("Kit_Bottom")))
                foreach (var r in kit) if (r && r.name == "Kit_Bottom") r.sharedMesh = HeroGolfSkirtFit.Prepare(this, r);
            HeroGarmentHemWeights.Apply(this);
            if (!IsKitV2(KitPiece("Kit_Top"))) HeroGarmentCoverage.Apply(this);
            if (kit != null)
                foreach (var r in kit)
                {
                    if (!r) continue;
                    string tag = r.name.StartsWith("Kit_") ? r.name.Substring(4).Replace("_", "") : r.name;   // Top, Bottom, ShoeL, ShoeR, SockL, SockR
                    float scale = r.transform.lossyScale.x;
                    r.sharedMesh = FinishFootwear(r, r.sharedMesh);
                    if (!tag.StartsWith("Shoe")) { r.sharedMesh = HeroBuild.Prepare(this, r, r.sharedMesh, true); if (female) r.sharedMesh = HeroStudio.Override(this, r, r.sharedMesh, true); }   // HERO STUDIO: her refitted tops, after her own build
                    else r.sharedMesh = HeroStudio.Override(this, r, r.sharedMesh);   // HERO STUDIO: his rounded toe (shoes take no build)
                    var ms = r.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (!ms[i]) continue;
                        string role = ms[i].name.Replace(" (hero)", "");
                        string key = role + "|" + tag;
                        if (!kitByPiece.TryGetValue(key, out var own))
                        {
                            // CLOTHING V2: the belt buckle is metal (the racket frame's surface), everything else is cloth
                            own = IsKitV2(r) && role == RoleBuckle ? FrameSurface(OnShader(ms[i], CharacterShader, role + " (hero)"))
                                : ClothSurface(OnShader(ms[i], ClothShader, role + " (hero)"), role, tag, r.sharedMesh, i, scale);
                            if(StarterColour(role,out var starter)){if(own.HasProperty("_BaseColor"))own.SetColor("_BaseColor",starter);if(own.HasProperty("_Color"))own.SetColor("_Color",starter);}
                            if(own.HasProperty("_TrimColor"))own.SetColor("_TrimColor",KitTint(StarterTrim(role)));
                            kitByPiece[key] = own; owned.Add(own);
                            if (!kitMaterials.TryGetValue(role, out var list)) kitMaterials[role] = list = new System.Collections.Generic.List<Material>();
                            list.Add(own);
                            if (!kitAuthored.ContainsKey(role)) kitAuthored[role] = own.HasProperty("_BaseColor") ? own.GetColor("_BaseColor") : own.color;
                        }
                        ms[i] = own;
                    }
                    r.sharedMaterials = ms;
                }
            if (racketFrame && racketFrame.sharedMaterial)
            {
                frameMaterial = FrameSurface(OnShader(racketFrame.sharedMaterial, CharacterShader, racketFrame.sharedMaterial.name + " (hero)"));
                frameDefault = frameMaterial.HasProperty("_BaseColor") ? frameMaterial.GetColor("_BaseColor") : Color.white;
                racketFrame.sharedMaterial = frameMaterial; owned.Add(frameMaterial);
            }
            // The rest of the racket: the grip (and butt cap) is cloth, dark and rougher than the shirt; the strings are the character shader, a touch smoother, no weave.
            if (racketGrip)
            {
                Material grip = null, strings = null;
                foreach (var r in racketGrip.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r == racketFrame || r.name == "Collider_Racket") continue;
                    if(r.name=="Racket_StringBed")r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    var ms = r.sharedMaterials; bool changed = false;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (!ms[i]) continue;
                        string n = ms[i].name.Replace(" (Instance)", "");
                        if (n.Contains("Grip")) { if (!grip) { grip = GripSurface(OnShader(ms[i], ClothShader, n + " (hero)")); owned.Add(grip); } ms[i] = grip; changed = true; }
                        else if (n.Contains("Strings")) { if (!strings) { strings = StringsSurface(OnShader(ms[i], CharacterShader, n + " (hero)")); owned.Add(strings); } ms[i] = strings; changed = true; }
                    }
                    if (changed) r.sharedMaterials = ms;
                }
            }
            // Bald-base pass 2: the racket sits deeper in the hand so the fingers and thumb can close round the handle.
            HeroRacketSeat.Apply(this);
            // ACCESSORIES: cap / glove (and, where the game asks, the golf bag) as their own pieces on sockets (HeroAccessories); never part of the body or the kit.
            HeroAccessories.Setup(this);
            // The hero rim light (HeroRimLight) sits on its own rendering layer so it lights the heroes and never the court.
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= HeroRimLight.Layer;
        }

        static bool FollowsSkin(string name) => new[] { "Face_Lip", "Face_LipUp", "Face_Seam", "Face_Nostril", "Face_LidCrease", "Face_LidLower", "Face_BrowSoft" }.Any(n => name.Contains(n));
        static void ConfigureFaceRole(Material m, string name)
        {
            float role = 0, lift = .00015f;
            if (name.Contains("Sclera")) { role = 1; lift = .00008f; }
            else if (new[] { "Iris", "Pupil", "Limbal", "Catch" }.Any(n => name.Contains(n))) { role = 2; lift = name.Contains("Catch") ? .0002f : name.Contains("Pupil") ? .00014f : .00012f; }
            else if ((name.Contains("LidLine") || name.Contains("LidLower") || name.Contains("LidCrease"))) { role = 3; lift = .00012f; }
            else if (name.Contains("Seam")) { role=6;lift=.00008f; }
            else if (name.Contains("LipUp")) { role=7;lift=0; }
            else if (name.Contains("BrowSoft")) { role=8;lift=.00008f; }
            else if (name.Contains("Brow")) { role = 4; lift = name.Contains("BrowSoft") ? .00008f : .00018f; }
            m.SetFloat("_FaceRole", role); m.SetFloat("_PaintLift", lift);
        }
        void ConfigureEyeGeometry()
        {
            var filter = face.GetComponent<MeshFilter>(); if (!filter || !filter.sharedMesh || !filter.sharedMesh.isReadable) return;
            var mesh = filter.sharedMesh; var vertices = mesh.vertices; var normals = mesh.normals; var eyeNormals = new Vector3[2]; var eyeCounts = new int[2];
            HeroFaceBasis.Get(this,out var right,out var up,out _);
            var bounds = new[] { new Bounds(), new Bounds() }; var found = new bool[2];
            var mid = mesh.bounds.center;
            for (int sub = 0; sub < faceMaterials.Length; sub++) if (faceMaterials[sub] && faceMaterials[sub].name.Contains("Sclera"))
                foreach (int i in mesh.GetTriangles(sub)) {
                    int side = Vector3.Dot(vertices[i] - mid, right) < 0 ? 0 : 1;
                    eyeNormals[side] += normals[i]; eyeCounts[side]++;
                    if (!found[side]) { bounds[side] = new Bounds(vertices[i], Vector3.zero); found[side] = true; } else bounds[side].Encapsulate(vertices[i]);
                }
            if (!found[0] || !found[1]) return;
            float Extent(Mesh source,int side,Vector3 axis){float min=float.MaxValue,max=float.MinValue;
                for(int sub=0;sub<faceMaterials.Length;sub++)if(faceMaterials[sub]&&faceMaterials[sub].name.Contains("Sclera"))foreach(int i in source.GetTriangles(sub))if((Vector3.Dot(vertices[i]-mid,right)<0 ? 0:1)==side){float v=Vector3.Dot(vertices[i],axis);min=Mathf.Min(min,v);max=Mathf.Max(max,v);}return max-min;}
            foreach (var m in faceMaterials) if (m) {
                var l = bounds[0].center; var r = bounds[1].center;
                m.SetVector("_EyeL", new Vector4(l.x,l.y,l.z,Extent(mesh,0,up) * .5f)); m.SetVector("_EyeR", new Vector4(r.x,r.y,r.z,Extent(mesh,1,up) * .5f));
                m.SetVector("_EyeNL", new Vector4(eyeNormals[0].normalized.x,eyeNormals[0].normalized.y,eyeNormals[0].normalized.z,Extent(mesh,0,right)*.5f));
                m.SetVector("_EyeNR", new Vector4(eyeNormals[1].normalized.x,eyeNormals[1].normalized.y,eyeNormals[1].normalized.z,Extent(mesh,1,right)*.5f));
                m.SetVector("_FaceUp", up); m.SetVector("_FaceRight", right);
            }
        }
        /// Bounded existing-face deformation shared with the native geometry modifier.
        public void SetFacePerformance(float blink, Vector2 gaze, float browLift = 0)
        {
            OwnMaterials(); if (faceMaterials == null) return;
            if (originalSeam) {
                ApplyOriginalSeamBlink(body, blink);
                if (face is SkinnedMeshRenderer seamFeatures) ApplyOriginalSeamBlink(seamFeatures, blink);
                return;
            }
            int bodyBlink=body&&body.sharedMesh ? body.sharedMesh.GetBlendShapeIndex("Hero_Blink"):-1;
            if(bodyBlink>=0)body.SetBlendShapeWeight(bodyBlink,Mathf.Clamp01(blink)*100);
            if(referenceAnatomy) {
                if(face is SkinnedMeshRenderer features && features.sharedMesh) {
                    int featureBlink=features.sharedMesh.GetBlendShapeIndex("Hero_Blink");
                    if(featureBlink>=0)features.SetBlendShapeWeight(featureBlink,Mathf.Clamp01(blink)*100);
                }
                return;
            }
            gaze = Vector2.ClampMagnitude(gaze, .0018f);
            foreach (var m in faceMaterials) if (m) {
                m.SetFloat("_Blink", Mathf.Clamp01(blink)); m.SetVector("_Gaze", new Vector4(gaze.x, gaze.y, 0, 0));
                m.SetFloat("_BrowLift", Mathf.Clamp(browLift, -.001f, .001f));
            }
        }

        // A physical half-closed target keeps the lid outside the curved eye
        // at mid-blink. Both targets are independent deltas from the open mesh.
        static void ApplyOriginalSeamBlink(SkinnedMeshRenderer skin, float blink)
        {
            if (!skin || !skin.sharedMesh) return;
            float b = Mathf.Clamp01(blink);
            int half = skin.sharedMesh.GetBlendShapeIndex("Hero_Blink_Half");
            int full = skin.sharedMesh.GetBlendShapeIndex("Hero_Blink");
            if (half >= 0) skin.SetBlendShapeWeight(half, Mathf.Max(0, 1 - Mathf.Abs(2 * b - 1)) * 100);
            if (full >= 0) skin.SetBlendShapeWeight(full, (half >= 0 ? Mathf.Max(0, 2 * b - 1) : b) * 100);
        }

        /// The skin tone on the whole body (the face features are painted on top and keep their own colours).
        public void SetSkin(Color tone)
        {
            OwnMaterials(); tone.a = 1; skinTone = tone;
            foreach (var pair in anatomicalPaint) if (pair.Key) {
                var c = pair.Value;
                var relative = new Color(Mathf.Clamp01(tone.r * c.r / Mathf.Max(.01f, authoredSkin.r)), Mathf.Clamp01(tone.g * c.g / Mathf.Max(.01f, authoredSkin.g)), Mathf.Clamp01(tone.b * c.b / Mathf.Max(.01f, authoredSkin.b)), 1);
                float pigment = pair.Key.name.Contains("Seam") ? .18f : pair.Key.name.Contains("LipUp") ? .2f : pair.Key.name.Contains("BrowSoft") ? .45f : 1;
                if(pair.Key.name.Contains("Face_LidLower")||pair.Key.name.Contains("Face_LidCrease"))relative=tone*.96f;
                else if(pair.Key.name.Contains("Face_Lip"))relative=new Color(tone.r*.99f,tone.g*.88f,tone.b*.87f,1);
                relative.a=1;pair.Key.SetColor("_BaseColor", Color.Lerp(tone, relative, pigment));
            }
            foreach (var m in faceMaterials ?? System.Array.Empty<Material>()) if (m) m.SetColor("_FaceSkin", tone);
            ApplySkinSaturation(tone);
            foreach (var m in skinMaterials) if (m) {
                Color pigment = referenceAnatomy && m.name.Contains("NaturalLip") ? new Color(tone.r*.99f,tone.g*.86f,tone.b*.84f,1) : tone;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", pigment); if (m.HasProperty("_Color")) m.SetColor("_Color", pigment);
            }
        }

        /// A roster / locker racket colour on the frame; alpha 0 leaves the classic white frame.
        public void SetRacketColour(Color c)
        {
            OwnMaterials(); if (!frameMaterial) return;
            frameMaterial.SetColor("_BaseColor", c.a > 0 ? new Color(c.r, c.g, c.b, 1) : frameDefault);
        }

        /// Recolour the kit by role from the launch message / locker picks (hex strings without '#'; null or empty returns that group to the starter palette).
        ///   shirt  -> Kit_Shirt, Kit_ShirtTrim (trim derived: darkened 35 % if the pick is light, else lightened 35 %)
        ///   shorts -> Kit_Shorts, Kit_ShortsBand (band derived by the same rule)
        ///   shoes  -> Kit_Shoe   (Kit_Sole and Kit_Sock are never touched)
        /// Every call states the whole look: a group given nothing returns to its authored colour, so re-applying a look after a rebuild is idempotent.
        public void SetKit(string shirtHex, string shortsHex, string shoesHex)
        {
            Color c; var a = new Color(0, 0, 0, 0);
            SetKit(TryParseKitHex(shirtHex, out c) ? c : a, TryParseKitHex(shortsHex, out c) ? c : a, TryParseKitHex(shoesHex, out c) ? c : a);
        }
        /// Same, with colours (alpha 0 = no pick, the TennisLook.Kit / HeroKit.Style convention).
        public void SetKit(Color shirt, Color shorts, Color shoes)
        {
            OwnMaterials();
            void Put(string role, bool picked, Color c)
            {
                if (!kitMaterials.TryGetValue(role, out var list)) return;
                var col = picked ? c : kitAuthored[role]; col.a = 1;
                foreach (var m in list)
                {
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                }
            }
            bool hs = shirt.a > 0, hh = shorts.a > 0, ho = shoes.a > 0;
            Put(RoleShirt, hs, KitTint(shirt)); Put(RoleShirtTrim, hs, KitTint(KitDerive(shirt)));
            Put(RoleShorts, hh, KitTint(shorts)); Put(RoleShortsBand, hh, KitTint(KitDerive(shorts)));
            Put(RoleShoe, ho, KitTint(shoes));
            if (golfKit) { Put(RoleGolfHead, hs, KitTint(shirt)); Put(RoleGolfGlove, hs, KitTint(shirt)); Put(RoleGolfHardware, hh, KitTint(KitDerive(shorts))); }
            void Trim(string role, bool picked, Color pick)
            {
                if (!kitMaterials.TryGetValue(role, out var list)) return;
                var trim = picked ? KitTint(role == RoleShoe ? KitShoeTrim(pick) : KitDerive(pick)) : KitTint(StarterTrim(role));
                // bowling kit: two-tone shirt panels in a real contrast of the shirt colour, saddle shoes with a deep red saddle by default
                if (kitSport == "Bowling" && role == RoleShirt) trim = KitTint(BowlingPanelFor(picked ? pick : kitAuthored[role]));
                if (kitSport == "Bowling" && role == RoleShoe) trim = KitTint(BowlingSaddleFor(picked ? pick : kitAuthored[role]));
                foreach (var m in list) if (m.HasProperty("_TrimColor")) m.SetColor("_TrimColor", trim);
            }
            Trim(RoleShirt, hs, shirt); Trim(RoleShirtTrim, hs, shirt);
            Trim(RoleShorts, hh, shorts); Trim(RoleShortsBand, hh, shorts); Trim(RoleShoe, ho, shoes);
            if (golfKit) { Trim(RoleGolfHead, hs, shirt); Trim(RoleGolfGlove, hs, shirt); }
        }
        /// The colour a kit role currently has on this hero (tests and proofs).
        public bool TryGetKitColour(string role, out Color c)
        {
            OwnMaterials();
            if (kitMaterials.TryGetValue(role, out var list) && list.Count > 0) { var m = list[0]; c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color; return true; }
            c = default; return false;
        }

        void OnDestroy() { foreach (var o in owned) if (o) Destroy(o); owned.Clear(); }
    }
}
