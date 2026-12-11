using System.Collections.Generic;
using GolfArcade.Bowling;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Baseball
{
    /// Harbor Park (PLAN_Baseball.md D7): a seaside club ballpark built in code on the real dimensions (Diamond). Mown grass and a
    /// clay infield painted into two textures (the whole park, and a fine one for the infield and its chalk), the mound, plate and
    /// bags, a padded navy wall with distance markers and yellow foul poles, grandstands down both lines with the game's instanced
    /// fans, bleachers and a scoreboard beyond the wall, palms and the coast panorama behind. The afternoon sun comes from behind
    /// the plate so both the batter's and the pitcher's views are lit from the front.
    public static class BaseballField
    {
        public sealed class Park
        {
            public Transform Root;
            public Text Scoreboard, ScoreboardInning;
            public Majestic.MajesticCrowd Crowd;
            public Light Sun;
        }

        static readonly Color Navy = new Color(.09f, .14f, .30f), Cream = new Color(.93f, .89f, .79f), Gold = new Color(.96f, .76f, .22f);
        static readonly Color GrassA = new Color(.24f, .50f, .20f), GrassB = new Color(.33f, .63f, .27f), Clay = new Color(.70f, .45f, .28f), Track = new Color(.62f, .43f, .30f);
        /// (12-11) the ballpark green of the outfield wall and the low walls (was the club navy)
        static readonly Color WallGreen = new Color(.08f, .26f, .17f);

        public static Park Build(Transform parent, Camera camera)
        {
            var park = new Park();
            var root = new GameObject("Harbor Park").transform; root.SetParent(parent, false); park.Root = root;
            Ground(root);
            Infield(root);
            Mound(root);
            Bags(root);
            Wall(root);
            Stands(root, park);
            Beyond(root, park);
            SkyDome(root, "Environment/LuminousCoast/ArchipelagoSky", 520, -150, 250);

            BowlingVenue.Ambient(new Color(.58f, .70f, .92f), new Color(.80f, .76f, .66f), new Color(.42f, .46f, .30f));
            RenderSettings.fog = false;
            park.Sun = BowlingClubLanes.Key(root, new Color(1f, .91f, .78f), 1.55f, new Vector3(48, 22, 0), .72f);
            BowlingClubLanes.Post(root, camera, new BowlingClubLanes.PostLook
            {
                BloomThreshold = 1.2f, BloomIntensity = .35f, BloomScatter = .55f, BloomTint = new Color(1f, .95f, .88f),
                Exposure = .15f, Contrast = 10, Saturation = 16, Temperature = 6, Vignette = .16f, VignetteColor = new Color(.08f, .10f, .18f),
            });
            return park;
        }

        // ------------------------------------------------------------------ the ground
        /// The whole park, 25 cm a pixel: mown grass (diagonal bands), clay, the warning track, foul ground.
        static void Ground(Transform root)
        {
            const float x0 = -150, x1 = 150, z0 = -45, z1 = 160;
            const int w = 1024, h = 704;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "ParkGround", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            var px = new Color32[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float x = Mathf.Lerp(x0, x1, (i + .5f) / w), z = Mathf.Lerp(z0, z1, (j + .5f) / h);
                    px[j * w + i] = GroundColour(x, z);
                }
            tex.SetPixels32(px); tex.Apply(true);
            var mat = BaseballArt.Lit(Color.white, .12f, tex);
            Quad(root, "Ground", new Vector3((x0 + x1) / 2, 0, (z0 + z1) / 2), new Vector2(x1 - x0, z1 - z0), mat);
        }

        static Color32 GroundColour(float x, float z)
        {
            float d = Mathf.Sqrt(x * x + z * z), spray = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
            bool fair = z > 0 && Mathf.Abs(spray) <= 45;
            float fence = Diamond.Fence(spray);
            if (z > 0 && Mathf.Abs(spray) <= 52 && d > fence - 4.6f && d < fence + .3f) return Shade(Track, x, z, .05f);
            if (d > fence + .3f && Mathf.Abs(spray) <= 52) return Shade(new Color(.20f, .40f, .18f), x, z, .03f);   // the batter's-eye lawn and bullpens
            if (Diamond.Dirt(x, z)) return Shade(Clay, x, z, .06f);
            // (12-11) mown grass in straight bands: out in the outfield they run toward centre field, on the infield across it
            float k;
            if (fair && d > 36) k = Mathf.Repeat(x / 5.2f, 2) < 1 ? 0 : 1;
            else if (fair || d < 45) k = Mathf.Repeat(z / 3.2f, 2) < 1 ? .15f : .85f;
            else k = .4f;
            return Shade(Color.Lerp(GrassA, GrassB, k), x, z, .04f);
        }

        static Color32 Shade(Color c, float x, float z, float amount)
        {
            float n = Mathf.PerlinNoise(x * .35f + 31, z * .35f + 17) - .5f + (Mathf.PerlinNoise(x * 2.1f, z * 2.1f) - .5f) * .5f;
            return (Color32)(c * (1 + n * amount * 2));
        }

        /// The infield at 6 cm a pixel: crisp clay edges, the base paths, the chalk lines, the batter's and catcher's boxes.
        static void Infield(Transform root)
        {
            const float x0 = -34, x1 = 34, z0 = -14, z1 = 48;
            const int w = 1088, h = 992;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "Infield", wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            var px = new Color32[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float x = Mathf.Lerp(x0, x1, (i + .5f) / w), z = Mathf.Lerp(z0, z1, (j + .5f) / h);
                    Color32 c = GroundColour(x, z);
                    if (Chalk(x, z)) c = new Color32(244, 243, 236, 255);
                    px[j * w + i] = c;
                }
            tex.SetPixels32(px); tex.Apply(true);
            var mat = BaseballArt.Lit(Color.white, .14f, tex);
            Quad(root, "Infield", new Vector3((x0 + x1) / 2, .004f, (z0 + z1) / 2), new Vector2(x1 - x0, z1 - z0), mat);
        }

        static bool Chalk(float x, float z)
        {
            const float lw = .038f;   // half of a 3 in line
            // foul lines from the plate's back point
            float ax = Mathf.Abs(x);
            if (z > 0 && Mathf.Abs(ax - z) / 1.414f < lw && z < 48) return true;
            // the batter's boxes (4 ft x 6 ft, 6 in off the plate) and the catcher's box
            foreach (float side in new[] { -1f, 1f })
            {
                float inner = Diamond.PlateHalfWidth + .152f, outer = inner + 1.219f;
                float zf = Diamond.PlateDepth / 2 + .914f, zb = Diamond.PlateDepth / 2 - .914f;
                if (Outline(side * x, z, inner, outer, zb, zf, lw)) return true;
            }
            if (Outline(x, z, -.54f, .54f, -2.44f, zbMin(), lw) && z < -.3f) return true;
            // the running lane's outer line, the last half of the way to first
            if (x > 0 && z > 0) { float along = (x + z) / 1.414f, off = (x - z) / 1.414f; if (along > 13.7f && along < 27f && Mathf.Abs(off - .914f) < lw) return true; }
            return false;
        }
        static float zbMin() => Diamond.PlateDepth / 2 - .914f;
        static bool Outline(float x, float z, float xa, float xb, float za, float zb, float lw)
        {
            bool inX = x > xa - lw && x < xb + lw, inZ = z > za - lw && z < zb + lw;
            if (!inX || !inZ) return false;
            return Mathf.Abs(x - xa) < lw || Mathf.Abs(x - xb) < lw || Mathf.Abs(z - za) < lw || Mathf.Abs(z - zb) < lw;
        }

        static GameObject Quad(Transform root, string name, Vector3 centre, Vector2 size, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var mesh = new Mesh { name = name };
            var hx = size.x / 2; var hz = size.y / 2;
            mesh.vertices = new[] { new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(-hx, 0, hz), new Vector3(hx, 0, hz) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            go.transform.localPosition = centre;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // ------------------------------------------------------------------ the mound, the plate, the bags
        static void Mound(Transform root)
        {
            const int rings = 14, seg = 40;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float cz = Diamond.RubberZ - .4f;
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s <= seg; s++)
                {
                    float rad = Diamond.MoundRadius * r / rings, a = s * Mathf.PI * 2 / seg;
                    float x = Mathf.Sin(a) * rad, z = cz + Mathf.Cos(a) * rad;
                    v.Add(new Vector3(x, Diamond.Ground(x, z) + .006f, z)); uv.Add(new Vector2(x, z) * .5f);
                }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int a = r * (seg + 1) + s, b = a + seg + 1;
                    t.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            var mesh = new Mesh { name = "Mound" }; mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Mound"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = BaseballArt.Lit(Clay * 1.02f, .1f);
            Box(root, "Rubber", new Vector3(0, Diamond.MoundHeight + .012f, Diamond.RubberZ + .076f), new Vector3(.61f, .03f, .152f), 0, BaseballArt.Lit(Color.white, .3f, null, null, "chalkwhite"));
        }

        static void Bags(Transform root)
        {
            var white = BaseballArt.Lit(new Color(.97f, .97f, .95f), .35f, null, null, "chalkwhite");
            // home plate: the 17 in pentagon, its point at the origin toward the catcher
            float hw = Diamond.PlateHalfWidth, d = Diamond.PlateDepth;
            var outline = new[] { new Vector3(0, 0, 0), new Vector3(-hw, 0, d - hw), new Vector3(-hw, 0, d), new Vector3(hw, 0, d), new Vector3(hw, 0, d - hw) };
            var pv = new List<Vector3>(); var pt = new List<int>();
            pv.Add(new Vector3(0, .012f, d * .6f));
            foreach (var p in outline) pv.Add(p + Vector3.up * .012f);
            for (int i = 0; i < 5; i++) { pt.Add(0); pt.Add(1 + (i + 1) % 5); pt.Add(1 + i); }
            var plate = new Mesh { name = "Plate" }; plate.SetVertices(pv); plate.SetTriangles(pt, 0); plate.RecalculateNormals();
            var go = new GameObject("HomePlate"); go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = plate; go.AddComponent<MeshRenderer>().sharedMaterial = white;
            for (int b = 1; b <= 3; b++)
                Box(root, "Base" + b, Diamond.Base(b) + Vector3.up * .05f, new Vector3(.381f, .1f, .381f), 45, white);
        }

        public static GameObject Box(Transform root, string name, Vector3 centre, Vector3 size, float yaw, Material mat, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = centre; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = BaseballArt.Primitive(PrimitiveType.Cube);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // ------------------------------------------------------------------ the wall, the poles, the markers
        static void Wall(Transform root)
        {
            var pad = new List<CombineInstance>(); var cap = new List<CombineInstance>();
            var cube = BaseballArt.Primitive(PrimitiveType.Cube);
            const int seg = 72;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.Lerp(-49, 49, i / (float)seg), a1 = Mathf.Lerp(-49, 49, (i + 1) / (float)seg);
                var p0 = Diamond.At(Diamond.Fence(a0) + .3f, a0); var p1 = Diamond.At(Diamond.Fence(a1) + .3f, a1);
                var mid = (p0 + p1) / 2; float len = (p1 - p0).magnitude + .05f; var rot = Quaternion.LookRotation(p1 - p0);
                pad.Add(BaseballArt.Part(cube, mid + Vector3.up * Diamond.WallHeight / 2, rot, new Vector3(.5f, Diamond.WallHeight, len)));
                cap.Add(BaseballArt.Part(cube, mid + Vector3.up * (Diamond.WallHeight + .06f), rot, new Vector3(.56f, .12f, len)));
            }
            BaseballArt.Combine(root, "OutfieldWall", pad, BaseballArt.Lit(WallGreen, .25f));
            // (12-11) bright boards along the wall's face (plain colour panels, no names)
            {
                var boards = new List<CombineInstance>[4]; for (int b = 0; b < 4; b++) boards[b] = new List<CombineInstance>();
                for (int i = 0; i < 26; i++)
                {
                    float a0 = Mathf.Lerp(-44, 44, i / 26f), a1 = Mathf.Lerp(-44, 44, (i + .82f) / 26f);
                    if (Mathf.Abs((a0 + a1) / 2) < 4) continue;   // the centre-field distance marker
                    var p0 = Diamond.At(Diamond.Fence(a0) + .02f, a0); var p1 = Diamond.At(Diamond.Fence(a1) + .02f, a1);
                    boards[i % 4].Add(BaseballArt.Part(cube, (p0 + p1) / 2 + Vector3.up * 2.35f, Quaternion.LookRotation(p1 - p0), new Vector3(.06f, .9f, (p1 - p0).magnitude)));
                }
                var colours = new[] { new Color(.96f, .76f, .22f), new Color(.93f, .89f, .79f), new Color(.86f, .30f, .22f), new Color(.26f, .52f, .86f) };
                for (int b = 0; b < 4; b++) BaseballArt.Combine(root, "WallBoards" + b, boards[b], BaseballArt.Lit(colours[b], .35f));
            }
            BaseballArt.Combine(root, "WallCap", cap, BaseballArt.Lit(Gold, .45f));
            // foul poles
            foreach (float s in new[] { -45f, 45f })
            {
                var at = Diamond.At(Diamond.Fence(s) + .3f, s);
                var pole = Box(root, "FoulPole", at + Vector3.up * 11, new Vector3(.22f, 22, .22f), 0, BaseballArt.Lit(Gold, .5f, null, null, "pole"));
                Box(root, "FoulScreen", at + Vector3.up * 13 + (s < 0 ? Vector3.right : Vector3.left) * .5f, new Vector3(.9f, 14, .04f), s < 0 ? -45 : 45, BaseballArt.Lit(new Color(Gold.r, Gold.g, Gold.b), .3f, null, null, "pole"));
            }
            // distance markers painted on the pads
            foreach (var (deg, label) in new[] { (-44f, "330"), (-22f, "375"), (0f, "400"), (22f, "375"), (44f, "330") })
            {
                // flat against the pad: the fence is not a circle, so its face turns away from the radius between the lines and centre
                var along = Diamond.At(Diamond.Fence(deg + .5f), deg + .5f) - Diamond.At(Diamond.Fence(deg - .5f), deg - .5f);
                var outward = Vector3.Cross(along, Vector3.up).normalized;
                var at = Diamond.At(Diamond.Fence(deg) + .3f, deg);
                if (Vector3.Dot(outward, at) < 0) outward = -outward;
                Sign(root, label, at - outward * .28f + Vector3.up * 1.7f, Quaternion.LookRotation(outward), 2.4f, 1.2f, Color.clear, Color.white, 96);
            }
            // low walls along the foul lines in front of the stands, and the backstop
            var low = new List<CombineInstance>();
            foreach (float s in new[] { -1f, 1f })
            {
                var a = new Vector3(s * 16, 0, -10); var b = Diamond.At(Diamond.Fence(45) + .3f, s * 45) + new Vector3(s * 9, 0, -9);
                low.Add(BaseballArt.Part(cube, (a + b) / 2 + Vector3.up * .7f, Quaternion.LookRotation(b - a), new Vector3(.3f, 1.4f, (b - a).magnitude)));
            }
            low.Add(BaseballArt.Part(cube, new Vector3(0, 1.2f, -17.5f), Quaternion.identity, new Vector3(30, 2.4f, .4f)));
            for (int s = -1; s <= 1; s += 2) low.Add(BaseballArt.Part(cube, new Vector3(s * 15.5f, .7f, -13.7f), Quaternion.Euler(0, s * 45, 0), new Vector3(.3f, 1.4f, 10.6f)));
            BaseballArt.Combine(root, "FieldWalls", low, BaseballArt.Lit(WallGreen, .25f));
            // the backstop net
            var net = BaseballArt.Lit(new Color(.15f, .15f, .17f, 1), .2f);
            Box(root, "BackstopNet", new Vector3(0, 6.5f, -17.4f), new Vector3(30, 8, .02f), 0, net, false).GetComponent<MeshRenderer>().sharedMaterial = NetMaterial();
        }

        static Material NetMaterial()
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, true) { name = "Net", wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[32 * 32];
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) px[y * 32 + x] = x % 16 < 2 || y % 16 < 2 ? new Color32(30, 30, 34, 200) : new Color32(0, 0, 0, 0);
            tex.SetPixels32(px); tex.Apply(true);
            var m = BaseballArt.Lit(Color.white, .1f, tex, new Vector2(60, 16));
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .3f); m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = 2450;
            return m;
        }

        /// A painted sign: a world-space canvas with one line of text.
        public static Text Sign(Transform root, string text, Vector3 at, Quaternion facing, float width, float height, Color back, Color ink, int size)
        {
            var go = new GameObject("Sign " + text);
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(at, facing);
            var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform; rt.sizeDelta = new Vector2(width * 100, height * 100); go.transform.localScale = Vector3.one * .01f;
            if (back.a > 0) { var img = new GameObject("Back").AddComponent<Image>(); img.transform.SetParent(go.transform, false); img.color = back; var irt = img.rectTransform; irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one; irt.offsetMin = irt.offsetMax = Vector2.zero; }
            var t = new GameObject("Text").AddComponent<Text>(); t.transform.SetParent(go.transform, false);
            t.font = MotionClub.Brand.BrandFonts.ExtraBoldItalic(GolfArcade.UI.UiKit.Display); t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.color = ink; t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            var trt = t.rectTransform; trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            return t;
        }

        // ------------------------------------------------------------------ the stands
        static void Stands(Transform root, Park park)
        {
            var seatsMat = BaseballArt.Lit(Color.white, .2f, StandTexture(), new Vector2(1, 1));
            var structure = BaseballArt.Lit(Cream, .25f);
            var risers = new List<CombineInstance>(); var concrete = new List<CombineInstance>();
            var cube = BaseballArt.Primitive(PrimitiveType.Cube);
            var fans = new List<(Vector3, float)>();
            var rng = new System.Random(11);
            const int rows = 14;
            // three sections: behind the plate, and down each line to the corners
            void Section(Vector3 a, Vector3 b, Vector3 outward, int fanRows)
            {
                var along = (b - a); float len = along.magnitude; var dir = along / len;
                var rot = Quaternion.LookRotation(dir);
                for (int r = 0; r < rows; r++)
                {
                    float off = 1.4f + r * .9f, y = 1.1f + r * .48f;
                    var c = (a + b) / 2 + outward * off;
                    risers.Add(BaseballArt.Part(cube, c + Vector3.up * (y / 2), rot, new Vector3(.9f, y, len)));
                    if (r < fanRows)
                        for (float s = 1.2f; s < len - 1.2f; s += 1.9f + (float)rng.NextDouble() * 1.6f)
                            if (rng.NextDouble() < .55)
                            {
                                var seat = a + dir * s + outward * off + Vector3.up * y;
                                fans.Add((seat, BaseballHero.Yaw(-outward)));
                            }
                }
                concrete.Add(BaseballArt.Part(cube, (a + b) / 2 + outward * (1.4f + rows * .9f + .4f) + Vector3.up * (rows * .48f + 3.2f), rot, new Vector3(.8f, 6.5f, len)));
            }
            var behind = new Vector3(0, 0, -1);
            Section(new Vector3(-14, 0, -18.5f), new Vector3(14, 0, -18.5f), behind, 6);
            foreach (float s in new[] { -1f, 1f })
            {
                var outward = new Vector3(s * .707f, 0, -.707f);
                var a = new Vector3(s * 17, 0, -11.5f); var b = Diamond.At(96, s * 45) + outward * 9.5f;
                Section(a, b, outward, 4);
                // the corner pieces round to the plate
                var c0 = new Vector3(s * 14, 0, -18.5f);
                Section(c0, a, (new Vector3(s, 0, -1)).normalized, 3);
            }
            WorldUv(BaseballArt.Combine(root, "Grandstand", risers, seatsMat), 2.6f);
            BaseballArt.Combine(root, "GrandstandBack", concrete, structure);
            // a roof over the stands behind the plate
            Box(root, "Roof", new Vector3(0, 13.6f, -27), new Vector3(46, .4f, 13), 0, BaseballArt.Lit(Navy, .3f));
            for (int i = -2; i <= 2; i++) Box(root, "RoofPost", new Vector3(i * 10, 6.8f, -31.5f), new Vector3(.4f, 13.6f, .4f), 0, structure);
            // the closest rows get the game's spectators (a few hundred at most: the rest are the painted crowd)
            if (fans.Count > 260) fans.RemoveRange(260, fans.Count - 260);
            park.Crowd = Majestic.MajesticCrowd.Build(root, fans, lod: true);
        }

        /// Re-maps a combined mesh's UVs to metres (tops by x/z, sides along their face), so a texture keeps its size on long pieces.
        static void WorldUv(GameObject go, float metres)
        {
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices; var n = mesh.normals; var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i]; var nn = n[i];
                if (Mathf.Abs(nn.y) > .5f) uv[i] = new Vector2(p.x, p.z) / metres;
                else { var t = new Vector3(nn.z, 0, -nn.x); uv[i] = new Vector2(Vector3.Dot(p, t), p.y) / metres; }
            }
            mesh.uv = uv;
        }

        /// The seats: rows of cream and navy, speckled with a painted crowd in summer colours.
        static Texture2D StandTexture()
        {
            const int w = 256, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "Stands", wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[w * h];
            var rng = new System.Random(5);
            Color[] shirts = { new Color(.95f, .95f, .92f), new Color(.15f, .25f, .55f), new Color(.92f, .35f, .25f), new Color(.98f, .78f, .25f), new Color(.30f, .65f, .55f), new Color(.85f, .55f, .70f) };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color c = (y / 16) % 2 == 0 ? Navy * 1.15f : Navy * .9f;
                    px[y * w + x] = c;
                }
            for (int i = 0; i < 1800; i++)
            {
                int cx = rng.Next(w), cy = rng.Next(h); var c = shirts[rng.Next(shirts.Length)];
                for (int dy = -2; dy <= 3; dy++) for (int dx = -1; dx <= 1; dx++) { int xx = (cx + dx + w) % w, yy = (cy + dy + h) % h; px[yy * w + xx] = dy > 1 ? new Color(.75f, .55f, .42f) : c; }
            }
            tex.SetPixels32(px); tex.Apply(true);
            return tex;
        }

        // ------------------------------------------------------------------ beyond the wall
        static void Beyond(Transform root, Park park)
        {
            // bleachers in left and right field
            var cube = BaseballArt.Primitive(PrimitiveType.Cube);
            var bleach = new List<CombineInstance>();
            foreach (float s in new[] { -1f, 1f })
                for (int r = 0; r < 12; r++)
                    for (int k = 0; k < 9; k++)
                    {
                        float deg = s * (10 + k * 4.4f), dist = Diamond.Fence(deg) + 3 + r * .9f;
                        var at = Diamond.At(dist, deg);
                        bleach.Add(BaseballArt.Part(cube, at + Vector3.up * (.4f + r * .45f), Quaternion.Euler(0, deg, 0), new Vector3(8.4f, .8f + r * .9f, .9f)));
                    }
            WorldUv(BaseballArt.Combine(root, "Bleachers", bleach, BaseballArt.Lit(Color.white, .2f, StandTexture())), 2.6f);
            // the scoreboard in centre, on two legs, over the batter's-eye lawn
            var sbAt = new Vector3(0, 0, 138);
            Box(root, "ScoreboardLegL", sbAt + new Vector3(-8, 6, 0), new Vector3(.8f, 12, .8f), 0, BaseballArt.Lit(Cream, .3f));
            Box(root, "ScoreboardLegR", sbAt + new Vector3(8, 6, 0), new Vector3(.8f, 12, .8f), 0, BaseballArt.Lit(Cream, .3f));
            Box(root, "ScoreboardFrame", sbAt + new Vector3(0, 17, .3f), new Vector3(28, 12, .6f), 0, BaseballArt.Lit(Cream, .35f));
            Box(root, "ScoreboardFace", sbAt + new Vector3(0, 17, -.05f), new Vector3(26.6f, 10.6f, .1f), 0, BaseballArt.Lit(Navy * .8f, .5f));
            Sign(root, "HARBOR PARK", sbAt + new Vector3(0, 21, -.15f), Quaternion.LookRotation(Vector3.forward), 24, 2.2f, Color.clear, Gold, 150);
            park.Scoreboard = Sign(root, "", sbAt + new Vector3(0, 16.4f, -.15f), Quaternion.LookRotation(Vector3.forward), 25, 5.5f, Color.clear, Color.white, 110);
            park.Scoreboard.lineSpacing = .95f;
            park.ScoreboardInning = Sign(root, "", sbAt + new Vector3(0, 12.6f, -.15f), Quaternion.LookRotation(Vector3.forward), 25, 1.8f, Color.clear, new Color(1, .85f, .4f), 90);
            // light towers
            foreach (var at in new[] { new Vector3(-62, 0, 105), new Vector3(62, 0, 105), new Vector3(-48, 0, -14), new Vector3(48, 0, -14) })
            {
                Box(root, "LightTower", at + Vector3.up * 20, new Vector3(.9f, 40, .9f), 0, BaseballArt.Lit(Cream, .3f));
                Box(root, "LightBank", at + Vector3.up * 40.5f, new Vector3(7, 3.4f, .6f), BaseballHero.Yaw(-at), BaseballArt.Lit(new Color(.95f, .95f, .9f), .7f));
            }
            // palms behind the outfield, the harbour beyond
            var trunk = new List<CombineInstance>(); var leaves = new List<CombineInstance>();
            var rng = new System.Random(3);
            for (int i = 0; i < 22; i++)
            {
                float deg = Mathf.Lerp(-58, 58, i / 21f) + (float)(rng.NextDouble() - .5) * 4;
                var at = Diamond.At(Diamond.Fence(deg) + 16 + (float)rng.NextDouble() * 14, deg);
                if (Mathf.Abs(at.x) < 15 && at.z > 120) continue;   // the scoreboard
                BowlingVenue.Palm(trunk, leaves, at, 11 + (float)rng.NextDouble() * 6, (float)(rng.NextDouble() - .5) * 10, (float)rng.NextDouble() * 360, i);
            }
            BaseballArt.Combine(root, "PalmTrunks", trunk, BaseballArt.Lit(new Color(.50f, .38f, .26f), .2f));
            BaseballArt.Combine(root, "PalmLeaves", leaves, BaseballArt.Lit(new Color(.20f, .45f, .22f), .25f));
            // the harbour: a calm sea out to the horizon beyond the park
            Quad(root, "Harbour", new Vector3(0, -.4f, 420), new Vector2(1400, 520), BaseballArt.Lit(new Color(.18f, .42f, .58f), .85f));
        }

        static void SkyDome(Transform root, string panorama, float radius, float bottom, float top)
        {
            var tex = Resources.Load<Texture2D>(panorama);
            if (!tex) return;
            const int seg = 64;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2;
                var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * radius;
                v.Add(d + Vector3.up * bottom); uv.Add(new Vector2(i / (float)seg * 2, 0));
                v.Add(d + Vector3.up * top); uv.Add(new Vector2(i / (float)seg * 2, 1));
            }
            for (int i = 0; i < seg; i++) { int a = i * 2; tri.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 }); }
            var mesh = new Mesh { name = "SkyDome" }; mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            var go = new GameObject("SkyDome"); go.transform.SetParent(root, false); go.transform.localPosition = new Vector3(0, 0, 40);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }
    }
}
