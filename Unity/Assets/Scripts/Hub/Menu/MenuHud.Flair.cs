using System.Collections.Generic;
using GolfArcade.Tennis;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Hub.Menu
{
    /// FLAIR ART LOADER & REUSABLE ROW PIECES — Royal Blue Ticket Stubs + Match Tickets (work/Progression Designs, 12-05).
    /// Badges: Resources/Flair/Badges/tier_0..10[_sm] (live numeral at 35 % / 50 %, italic 800 Kanit, per-tier colour).
    /// Banners: Resources/Flair/Banners/<id> — the 20 blank 840×244 Match Ticket plates (FlairCatalog.swift ids).
    public sealed partial class MenuHud
    {
        static readonly Dictionary<string, Texture2D> flairBanners = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Texture2D> flairBadges = new Dictionary<string, Texture2D>();

        internal static Texture2D LoadFlairBanner(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (LegacyBanner.TryGetValue(id, out var canon)) id = canon;
            if (flairBanners.TryGetValue(id, out var tex)) return tex;
            tex = Resources.Load<Texture2D>("Flair/Banners/" + id);
            flairBanners[id] = tex;
            return tex;
        }

        internal static Texture2D LoadFlairBadge(int tier, bool compact = true)
        {
            int idx = Mathf.Clamp(tier, 0, 10);
            string key = compact ? $"tier_{idx}_sm" : $"tier_{idx}";
            if (flairBadges.TryGetValue(key, out var tex)) return tex;
            tex = Resources.Load<Texture2D>("Flair/Badges/" + key) ?? Resources.Load<Texture2D>($"Flair/Badges/tier_{idx}");
            flairBadges[key] = tex;
            return tex;
        }

        /// Ids from the first 12-05 flair pass → Match Ticket ids (mirrors FlairBanner.legacy in Swift).
        static readonly Dictionary<string, string> LegacyBanner = new Dictionary<string, string>
        {
            {"s0-first-serve","first"},{"s0-baseline","baseline"},{"s0-fairway","fairway"},{"s0-strike-zone","strike"},
            {"s0-night-match","night"},{"s0-champion","champion"},{"ever-founder","founder"},{"ever-streak-7","fire7"},
            {"ever-streak-30","fire30"},{"ever-streak-100","fire100"},{"ever-hio","ace"},{"ever-perfect-300","perfect"},
            {"ever-top-1","topDaily"},{"ever-rival","rival"},
        };

        static readonly string[] BadgeNumberHex =
            { "FFF4DF", "FFFFFF", "FFFFFF", "FFFFFF", "78BEFF", "FFFFFF", "FFFFFF", "FFF4DF", "F5C542", "FFFFFF", "F5C542" };

        /// The live numeral's colour on each Royal Blue tier.
        internal static Color FlairBadgeInk(int tier)
        {
            ColorUtility.TryParseHtmlString("#" + BadgeNumberHex[Mathf.Clamp(tier, 0, 10)], out var c);
            return c;
        }

        internal static readonly string[] TierNames =
            { "Rookie", "Club Player", "Regular", "Contender", "Semi-Pro", "Pro", "All-Star", "Elite", "Legend", "Icon", "Champion" };

        internal static int TierForLevel(int level)
        {
            if (level >= 100) return 10;
            return Mathf.Clamp(level / 10, 0, 9);
        }

        /// Formats a W/L/T form string ("WLLWW") with MotionSports semantic rich-text colors for crisp TV legibility.
        internal static string FormatFormRich(string form)
        {
            if (string.IsNullOrEmpty(form)) return "";
            var sb = new System.Text.StringBuilder(form.Length * 24);
            for (int i = 0; i < form.Length; i++)
            {
                if (i > 0) sb.Append(" ");
                char c = form[i];
                if (c == 'W') sb.Append("<color=#34C77B>W</color>");
                else if (c == 'L') sb.Append("<color=#FF5A5F>L</color>");
                else sb.Append("<color=#B7C2DC>").Append(c).Append("</color>");
            }
            return sb.ToString();
        }

        /// Builds a clipped horizontal banner strip with a left-to-right deep-navy readability scrim and an optional gold focus rail.
        internal static (RawImage banner, Image accentRail, Image outline) BuildFlairRowBackdrop(RectTransform row, float radius = 10f)
        {
            var clip = BrandUi.Fill(row, "Clip");
            var bg = clip.gameObject.AddComponent<Image>();
            bg.color = new Color(0.028f, 0.095f, 0.27f, 0.92f);
            bg.raycastTarget = false;
            BrandUi.Round(bg, radius);
            var mask = clip.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            var raw = BrandUi.Fill(clip, "Banner").gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.color = new Color(1f, 1f, 1f, 0.92f);
            raw.gameObject.SetActive(false);

            // Silky left-to-right readability scrim (darkest left behind rank + badge + name, open right for 3D focal art)
            var scrimL = BrandUi.Fill(clip, "ScrimL").gameObject.AddComponent<Image>();
            scrimL.raycastTarget = false;
            HGradient.On(scrimL, new Color(0.02f, 0.07f, 0.20f, 0.92f), new Color(0.02f, 0.07f, 0.20f, 0.34f));

            var scrimR = BrandUi.Fill(clip, "ScrimR").gameObject.AddComponent<Image>();
            scrimR.raycastTarget = false;
            scrimR.rectTransform.anchorMin = new Vector2(0.68f, 0f);
            HGradient.On(scrimR, new Color(0.02f, 0.07f, 0.20f, 0f), new Color(0.02f, 0.07f, 0.20f, 0.78f));

            var rail = BrandUi.Box(clip, "GoldRail", 0, 0, 5, row.sizeDelta.y).gameObject.AddComponent<Image>();
            rail.color = BrandColors.Gold;
            rail.raycastTarget = false;
            rail.gameObject.SetActive(false);

            var outline = BrandUi.Layer(row, "Border", new Color(1f, 1f, 1f, 0.13f), 0, radius, BrandUi.Ring);
            outline.raycastTarget = false;
            return (raw, rail, outline);
        }

        /// Builds a Ticket Stub level badge (sprite + live numeral centred at 35 % across, 50 % down).
        internal static (RectTransform root, RawImage plate, Text num) BuildFlairMiniBadge(Transform parent, float x, float y, float size)
        {
            var box = BrandUi.Box(parent, "Badge", x, y, size, size);
            var plate = BrandUi.Fill(box, "Plate").gameObject.AddComponent<RawImage>();
            plate.raycastTarget = false;
            var num = BrandUi.Label(box, "Num", "", BrandUi.ExtraBoldItalic, size * 0.46f, BrandColors.White, TextAnchor.MiddleCenter);
            var nr = num.rectTransform;
            nr.anchorMin = nr.anchorMax = new Vector2(0.35f, 0.5f);
            nr.pivot = new Vector2(0.5f, 0.5f);
            nr.anchoredPosition = Vector2.zero;
            nr.sizeDelta = new Vector2(size * 0.6f, size * 0.6f);
            num.resizeTextForBestFit = false;
            num.horizontalOverflow = HorizontalWrapMode.Overflow;
            num.verticalOverflow = VerticalWrapMode.Overflow;
            foreach (var s in num.GetComponents<Shadow>()) s.enabled = false;
            box.gameObject.SetActive(false);
            return (box, plate, num);
        }

        internal static void PaintFlairMiniBadge(RectTransform root, RawImage plate, Text num, int level, int tier)
        {
            bool show = level > 0;
            root.gameObject.SetActive(show);
            if (!show) return;
            tier = TierForLevel(level);
            float size = root.sizeDelta.x;
            bool compact = size < 48f * 2f; // TV canvas is ~2× phone points: compact art below ~96 px
            var tex = LoadFlairBadge(tier, compact);
            plate.texture = tex;
            plate.color = tex != null ? Color.white : BrandColors.Royal;
            num.text = level.ToString();
            float k = compact ? (tier == 10 ? 0.36f : 0.46f) : (tier == 10 ? 0.31f : 0.39f);
            num.fontSize = Mathf.RoundToInt(size * k);
            num.color = FlairBadgeInk(tier);
        }
    }
}
