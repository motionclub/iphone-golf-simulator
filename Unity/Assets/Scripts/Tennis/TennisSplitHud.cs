using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Tennis
{
    /// 12-05 (PLAN_SplitScreen_Tennis_1205.md, step 2): what the two halves of a shared TV have in common, drawn once across the whole
    /// screen, as the motion tennis games do (Switch Sports, Mario Tennis Fever / Aces):
    ///  - one score bug on the seam at the top, each player's side in their colour and on their half;
    ///  - shared banners across the full width (rival left / back, rejoining, PLAY);
    ///  - each half's player name in its top outer corner and a thin strip of their colour along its bottom edge,
    ///    so nobody asks "which one am I?".
    /// Before, each half had a whole single-player HUD squeezed into it: two scoreboards, two copies of every banner. Each half's
    /// TennisHud now keeps only what is that player's own (serve meter, swing cue, shot grade, live cues): TennisHud.SplitSide.
    /// Step 3: an ace or winner cuts in on the scorer's half only (CutIn: their colour round the half, the call across its foot)
    /// while the other half stays live; the banner stays up when a game or the match goes full screen.
    public sealed class TennisSplitHud : MonoBehaviour
    {
        public static readonly Color LeftColor = new(.84f, .94f, .27f), RightColor = new(1f, .62f, .42f);
        const float BugWidth = 500, BugHeight = 50, BugTop = 14, Rim = 5;
        const float BannerHold = 3f;

        Font font;
        CanvasGroup group;
        RectTransform bug, strip, banner, halves;
        readonly CutInParts[] cutIns = new CutInParts[2];
        int cutInSide = -1; float cutInAt = -9;
        Text stripText, bannerTitle, bannerSub;
        Graphic[] bannerGraphics;
        readonly Side[] sides = new Side[2];
        string shownStrip;
        float bannerAt = -9, bannerShownFor = BannerHold;
        string bannerKey;

        sealed class Side
        {
            public Text name, games, points, tag;
            public Image ball;
            public string shownName, shownGames, shownPoints;
            public float popAt = -9;
        }

        sealed class CutInParts { public GameObject root; public Text title, detail; }

        /// The canvas's root (tests: one score bug on screen).
        public RectTransform ScoreBug => bug;
        public bool Visible
        {
            get => group && group.alpha > 0;
            set { if (group) group.alpha = value ? 1 : 0; }
        }
        /// The two scores as drawn (tests): left player's points, right player's points.
        public string LeftPoints => sides[0]?.points.text;
        public string RightPoints => sides[1]?.points.text;
        public string BannerText => banner && banner.gameObject.activeSelf ? bannerTitle.text : "";
        /// The half an ace or winner is cut in on (-1: none), and its call (tests).
        public int CutInSide => cutInSide;
        public string CutInTitle => cutInSide >= 0 ? cutIns[cutInSide].title.text : "";

        public static TennisSplitHud Create(int display, string left, string right)
        {
            var canvas = new GameObject("Tennis split HUD (shared)").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 7; canvas.targetDisplay = display;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720);
            var hud = canvas.gameObject.AddComponent<TennisSplitHud>();
            hud.Build(canvas, left, right);
            return hud;
        }

        void Build(Canvas canvas, string left, string right)
        {
            font = GolfArcade.UI.GlassKit.ClearStyle ? GolfArcade.UI.MapSkin.Bold : Resources.Load<Font>("Tennis/UI/Fonts/Rubik-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = (RectTransform)canvas.transform;
            // (everything but the banner is the halves': hidden while one camera fills the screen; the banner stays up)
            halves = new GameObject("Halves").AddComponent<RectTransform>(); halves.SetParent(root, false);
            halves.anchorMin = Vector2.zero; halves.anchorMax = Vector2.one; halves.offsetMin = halves.offsetMax = Vector2.zero;
            group = halves.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false; group.alpha = 0;
            var top = root; root = halves;
            var skin = GolfArcade.UI.MapSkin.Tennis;
            var accent = GolfArcade.UI.ThemeService.Current.accent;

            // the score bug, on the seam at the top: [tab NAME ● games POINTS | POINTS games ● NAME tab]
            var face = skin.Panel("Score bug", root, new Vector2(.5f, 1), new Vector2(BugWidth, BugHeight), new Vector2(0, -BugTop - Rim - BugHeight / 2), Rim, .93f);
            bug = (RectTransform)face.transform.parent.parent;
            var faceRt = face.rectTransform;
            Fill("Seam", faceRt, new Vector2(.5f, .5f), new Vector2(3, BugHeight - 10), Vector2.zero, new Color(TennisHud.Navy.r, TennisHud.Navy.g, TennisHud.Navy.b, .8f));
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1; var color = i == 0 ? LeftColor : RightColor;
                var side = sides[i] = new Side();
                Fill(i == 0 ? "Left tab" : "Right tab", faceRt, new Vector2(.5f, .5f), new Vector2(8, BugHeight - 12), new Vector2(s * (BugWidth / 2 - 10), 0), color);
                side.name = Word(faceRt, "Name", 19, new Vector2(.5f, .5f), new Vector2(s * 160, 0), new Vector2(150, 40), color, i == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, 2f);
                side.ball = Fill("Server ball", faceRt, new Vector2(.5f, .5f), new Vector2(14, 14), new Vector2(s * 82, 0), LeftColor);
                side.ball.sprite = Ball(); side.ball.color = Color.white;
                side.games = Word(faceRt, "Games", 22, new Vector2(.5f, .5f), new Vector2(s * 60, 0), new Vector2(34, 40), Color.white, TextAnchor.MiddleCenter, 2f);
                side.points = Word(faceRt, "Points", 28, new Vector2(.5f, .5f), new Vector2(s * 24, 0), new Vector2(46, 40), accent, TextAnchor.MiddleCenter, 2.2f);

                // the half's own player: name in its top outer corner, its colour along its bottom edge
                var tag = Fill(i == 0 ? "Left name tag" : "Right name tag", root, new Vector2(i, 1), new Vector2(210, 36), new Vector2(-s * 125, -32), color);
                tag.sprite = GolfArcade.UI.GlassKit.RoundRect; tag.type = Image.Type.Sliced; tag.pixelsPerUnitMultiplier = 2.4f;
                var tagShadow = tag.gameObject.AddComponent<Shadow>(); tagShadow.effectColor = new Color(.015f, .03f, .06f, .35f); tagShadow.effectDistance = new Vector2(0, -3);
                side.tag = Word(tag.rectTransform, "Name", 20, new Vector2(.5f, .5f), Vector2.zero, new Vector2(196, 34), TennisHud.Navy, TextAnchor.MiddleCenter, 0);
                var edge = Fill(i == 0 ? "Left edge" : "Right edge", root, Vector2.zero, Vector2.zero, Vector2.zero, new Color(color.r, color.g, color.b, .9f)).rectTransform;
                edge.anchorMin = new Vector2(i * .5f, 0); edge.anchorMax = new Vector2(i * .5f + .5f, 0); edge.pivot = new Vector2(.5f, 0); edge.sizeDelta = new Vector2(0, 6); edge.anchoredPosition = Vector2.zero;
            }

            // the match state under the bug: DEUCE, BREAK POINT, MATCH POINT, 2ND SERVE, TIEBREAK, sets
            var stripImg = Fill("Match state", root, new Vector2(.5f, 1), new Vector2(190, 26), new Vector2(0, -BugTop - BugHeight - Rim * 2 - 18), new Color(.84f, .94f, .27f, .95f));
            stripImg.sprite = GolfArcade.UI.GlassKit.RoundRect; stripImg.type = Image.Type.Sliced; stripImg.pixelsPerUnitMultiplier = 2.4f;
            strip = stripImg.rectTransform;
            stripText = Word(strip, "Text", 16, new Vector2(.5f, .5f), Vector2.zero, new Vector2(184, 24), TennisHud.Navy, TextAnchor.MiddleCenter, 0);
            strip.gameObject.SetActive(false);

            // an ace or winner, cut in on the scorer's half: their colour round the half, the call across its foot
            for (int i = 0; i < 2; i++)
            {
                var color = i == 0 ? LeftColor : RightColor;
                var part = cutIns[i] = new CutInParts();
                var area = new GameObject(i == 0 ? "Left cut-in" : "Right cut-in").AddComponent<RectTransform>(); area.SetParent(root, false);
                area.anchorMin = new Vector2(i * .5f, 0); area.anchorMax = new Vector2(i * .5f + .5f, 1); area.offsetMin = area.offsetMax = Vector2.zero;
                part.root = area.gameObject;
                foreach (var (min, max, size) in new[] { (new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 8)), (new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 8)),
                                                         (new Vector2(0, 0), new Vector2(0, 1), new Vector2(8, 0)), (new Vector2(1, 0), new Vector2(1, 1), new Vector2(8, 0)) })
                {
                    var bar = Fill("Frame", area, Vector2.zero, Vector2.zero, Vector2.zero, color).rectTransform;
                    bar.anchorMin = min; bar.anchorMax = max; bar.pivot = new Vector2(min.x == max.x ? min.x : .5f, min.y == max.y ? min.y : .5f);
                    bar.sizeDelta = size; bar.anchoredPosition = Vector2.zero;
                }
                part.title = Word(area, "Call", 76, new Vector2(.5f, 0), new Vector2(0, 205), new Vector2(620, 90), color, TextAnchor.MiddleCenter, 3.5f);
                part.detail = Word(area, "Who", 24, new Vector2(.5f, 0), new Vector2(0, 152), new Vector2(620, 34), Color.white, TextAnchor.MiddleCenter, 2f);
                area.gameObject.SetActive(false);
            }

            // one banner across both halves (and across the whole screen when one camera fills it)
            root = top;
            var band = Fill("Banner", root, new Vector2(.5f, 1), Vector2.zero, Vector2.zero, new Color(TennisHud.NavyDeep.r, TennisHud.NavyDeep.g, TennisHud.NavyDeep.b, .72f));
            banner = band.rectTransform; banner.anchorMin = new Vector2(0, 1); banner.anchorMax = new Vector2(1, 1); banner.pivot = new Vector2(.5f, 1);
            banner.sizeDelta = new Vector2(0, 112); banner.anchoredPosition = new Vector2(0, -122);
            bannerTitle = Word(banner, "Title", 50, new Vector2(.5f, .5f), new Vector2(0, 14), new Vector2(1200, 64), Color.white, TextAnchor.MiddleCenter, 3f);
            bannerSub = Word(banner, "Detail", 22, new Vector2(.5f, .5f), new Vector2(0, -32), new Vector2(1200, 30), LeftColor, TextAnchor.MiddleCenter, 2f);
            bannerGraphics = banner.GetComponentsInChildren<Graphic>(true);
            banner.gameObject.SetActive(false);

            SetNames(left, right);
        }

        static Sprite ballSprite;
        static Sprite Ball()
        {
            if (ballSprite) return ballSprite;
            const int n = 32; float r = n * .5f;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Split HUD ball" };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x + .5f - r) * (x + .5f - r) + (y + .5f - r) * (y + .5f - r)) / r;
                var c = d > .82f ? TennisHud.Navy : Color.Lerp(new Color(.93f, 1f, .35f), new Color(.62f, .82f, .08f), d);
                c.a = Mathf.Clamp01((1 - d) * r);
                t.SetPixel(x, y, c);
            }
            t.Apply();
            return ballSprite = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
        }

        static Image Fill(string name, RectTransform parent, Vector2 anchor, Vector2 size, Vector2 pos, Color color)
        {
            var img = new GameObject(name).AddComponent<Image>();
            img.transform.SetParent(parent, false); img.color = color; img.raycastTarget = false;
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(.5f, .5f); rt.sizeDelta = size; rt.anchoredPosition = pos;
            return img;
        }

        // Lettering at twice the size, drawn at half scale (crisp on a TV), at one fixed size: best fit grows the font atlas mid-rally,
        // which froze tennis for a second on 11-25 (TennisHud.RallyLabel). The glyphs go in the atlas now, while the match loads.
        Text Word(RectTransform parent, string name, int size, Vector2 anchor, Vector2 pos, Vector2 box, Color color, TextAnchor align, float stroke)
        {
            var t = new GameObject(name).AddComponent<Text>();
            t.transform.SetParent(parent, false);
            t.font = font; t.fontSize = size * 2; t.color = color; t.alignment = align; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.resizeTextForBestFit = false;
            var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(.5f, .5f); rt.sizeDelta = box * 2; rt.anchoredPosition = pos;
            rt.localScale = Vector3.one * .5f;
            if (stroke > 0)
            {
                var navy = TennisHud.Navy;
                var a = t.gameObject.AddComponent<Outline>(); a.effectColor = navy; a.effectDistance = new Vector2(stroke * 2, -stroke * 2);
                var b = t.gameObject.AddComponent<Outline>(); b.effectColor = navy; b.effectDistance = new Vector2(-stroke * 2, stroke * 2);
            }
            if (font) font.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789'·–-&.!", size * 2, t.fontStyle);
            return t;
        }

        /// A name cut to what its box holds at the fixed size (no best fit: see Word).
        /// A team ("ADNAN & DEX") too long keeps both names, each cut alike ("ALEX & BO"), never one and a dangling "&".
        static string Fit(string name, int max)
        {
            name = (name ?? "").ToUpperInvariant();
            if (name.Length <= max) return name;
            int amp = name.IndexOf(" & ", System.StringComparison.Ordinal);
            if (amp > 0)
            {
                int each = Mathf.Max(1, (max - 3) / 2);
                string a = name.Substring(0, amp), b = name.Substring(amp + 3);
                return (a.Length > each ? a.Substring(0, each) : a) + " & " + (b.Length > each ? b.Substring(0, each) : b);
            }
            return name.Substring(0, max - 1).TrimEnd() + ".";
        }

        public void SetNames(string left, string right)
        {
            for (int i = 0; i < 2; i++)
            {
                string n = i == 0 ? left : right;
                if (sides[i] == null || sides[i].shownName == n) continue;
                sides[i].shownName = n;
                sides[i].name.text = Fit(n, 11);
                sides[i].tag.text = Fit(n, 14);
            }
        }

        /// The score from the left player's side (TennisGame.Match on the TV phone): theirs on the left half, the other player's on the right.
        public void Refresh(TennisMatch m, bool secondServe)
        {
            if (sides[0] == null) return;
            TennisHud.Points(m, out string left, out string right);
            SetScore(sides[0], m.PlayerGames, left);
            SetScore(sides[1], m.OpponentGames, right);
            sides[0].ball.enabled = !m.Complete && m.PlayerServes;
            sides[1].ball.enabled = !m.Complete && !m.PlayerServes;
            string s = m.Complete ? null : TennisGame.IsMatchPoint(m) ? "MATCH POINT" : TennisHud.IsBreakPoint(m) ? "BREAK POINT" : secondServe ? "2ND SERVE"
                : m.Tiebreak ? "TIEBREAK" : m.PlayerPoints == m.OpponentPoints && m.PlayerPoints >= 3 ? "DEUCE"
                : m.MultiSet && m.PlayerSets + m.OpponentSets > 0 ? $"SETS {m.PlayerSets}–{m.OpponentSets}" : null;
            if (s != shownStrip) { shownStrip = s; strip.gameObject.SetActive(s != null); if (s != null) stripText.text = s; }
        }

        static void SetScore(Side side, int games, string points)
        {
            string g = games.ToString();
            bool up = side.shownPoints != null && (side.shownPoints != points && points != "0" || side.shownGames != g);
            if (side.shownGames != g) { side.shownGames = g; side.games.text = g; }
            if (side.shownPoints != points) { side.shownPoints = points; side.points.text = points; }
            if (up) side.popAt = HudClock.Now;
        }

        /// A banner across both halves. Both halves' HUDs pass on the same notice (they were each told), so a repeat of the banner
        /// showing is not shown again.
        public void Banner(string title, string detail)
        {
            string key = (title ?? "") + "|" + (detail ?? "");
            if (key == bannerKey && HudClock.Now - bannerAt < bannerShownFor) return;
            bannerKey = key; bannerAt = HudClock.Now; bannerShownFor = BannerHold;
            bannerTitle.text = (title ?? "").ToUpperInvariant(); bannerSub.text = (detail ?? "").ToUpperInvariant();
            banner.gameObject.SetActive(true);
        }

        /// An ace or winner cut in on one half (0 left, 1 right; -1 ends it): the scorer's colour round that half and the call across
        /// its foot. TennisGame turns that half's camera onto the scorer for as long.
        public void CutIn(int side, string title, string detail)
        {
            if (side == cutInSide && (side < 0 || cutIns[side].title.text == (title ?? "").ToUpperInvariant())) return;
            for (int i = 0; i < 2; i++) if (cutIns[i] != null) cutIns[i].root.SetActive(i == side);
            cutInSide = side; cutInAt = HudClock.Now;
            if (side < 0 || cutIns[side] == null) return;
            cutIns[side].title.text = (title ?? "").ToUpperInvariant(); cutIns[side].detail.text = (detail ?? "").ToUpperInvariant();
        }

        /// The line between the halves: dark navy, 4 px, never a bright line (the motion tennis games' seam), with a short tab of each
        /// player's colour either side of it near the top. Restyles a divider image that spans the TV's height.
        public static void StyleSeam(Image line)
        {
            if (!line) return;
            line.color = new Color(TennisHud.NavyDeep.r, TennisHud.NavyDeep.g, TennisHud.NavyDeep.b, .96f);
            line.rectTransform.sizeDelta = new Vector2(4, 0);
            for (int i = 0; i < 2; i++)
            {
                var tab = Fill(i == 0 ? "Left seam tab" : "Right seam tab", line.rectTransform, new Vector2(.5f, 1), new Vector2(3, 90), Vector2.zero, i == 0 ? LeftColor : RightColor).rectTransform;
                tab.pivot = new Vector2(i == 0 ? 1 : 0, 1);
                // (below the score bug and its match-state pill, which sit on the seam at the top)
                tab.anchoredPosition = new Vector2(i == 0 ? -2 : 2, -(BugTop + BugHeight + Rim * 2 + 40));
            }
        }

        /// 12-05 (step 4): navy bars above and below the halves on a display narrower than 4:3 (TennisSplitCamera.BarFraction), a
        /// layer of the seam's canvas drawn under every HUD (over the cameras' picture). Starts hidden.
        public static RectTransform[] Letterbox(Transform canvas)
        {
            // (on a layer of their own under every HUD: on the seam's canvas they covered each half's dots, rally count, shot grade and
            // swing cue, which sit in the bars' bands at the top and bottom of the screen)
            var layer = new GameObject("Bars").AddComponent<RectTransform>(); layer.SetParent(canvas, false);
            layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one; layer.offsetMin = layer.offsetMax = Vector2.zero;
            var under = layer.gameObject.AddComponent<Canvas>(); under.overrideSorting = true; under.sortingOrder = -10;
            var bars = new RectTransform[2];
            for (int i = 0; i < 2; i++)
            {
                var bar = new GameObject(i == 0 ? "Top bar" : "Bottom bar").AddComponent<Image>();
                bar.transform.SetParent(layer, false); bar.raycastTarget = false; bar.color = TennisHud.NavyDeep;
                bars[i] = bar.rectTransform; bars[i].offsetMin = bars[i].offsetMax = Vector2.zero;
                bar.gameObject.SetActive(false);
            }
            return bars;
        }
        public static void SetLetterbox(RectTransform[] bars, float fraction)
        {
            if (bars == null) return;
            bool on = fraction > .001f;
            for (int i = 0; i < 2; i++)
            {
                if (!bars[i]) continue;
                if (bars[i].gameObject.activeSelf != on) bars[i].gameObject.SetActive(on);
                if (!on) continue;
                bars[i].anchorMin = new Vector2(0, i == 0 ? 1 - fraction : 0); bars[i].anchorMax = new Vector2(1, i == 0 ? 1 : fraction);
                bars[i].offsetMin = bars[i].offsetMax = Vector2.zero;
            }
        }

        void LateUpdate()
        {
            if (!group) return;
            float now = HudClock.Now;
            if (group.alpha > 0) foreach (var side in sides)
            {
                if (side == null) continue;
                float t = (now - side.popAt) / .3f;
                side.points.rectTransform.localScale = Vector3.one * .5f * (t >= 0 && t < 1 ? 1 + .35f * Mathf.Sin(t * Mathf.PI) : 1);
            }
            if (cutInSide >= 0 && cutIns[cutInSide] != null)
            {
                float t = Mathf.Clamp01((now - cutInAt) / .22f);
                cutIns[cutInSide].title.rectTransform.localScale = Vector3.one * .5f * (1 + .6f * (1 - t) * (1 - t));
            }
            if (banner.gameObject.activeSelf)
            {
                float age = now - bannerAt;
                if (age > bannerShownFor) banner.gameObject.SetActive(false);
                else
                {
                    float a = Mathf.Clamp01(Mathf.Min(age, bannerShownFor - age) / .2f);
                    banner.localScale = new Vector3(1, Mathf.Lerp(.6f, 1, a), 1);
                    foreach (var g in bannerGraphics) g.canvasRenderer.SetAlpha(a);
                }
            }
        }
    }
}
