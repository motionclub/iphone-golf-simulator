using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.UI
{
    /// A landing, turn or course event in a compact venue panel over the picture.
    public sealed class LandingBadge : MonoBehaviour
    {
        public enum Kind { Green, Fairway, Rough, Bunker, Water, OutOfBounds, Holed, Putt, Turn, Ice, Lava, Event }

        public Color TurnColor = Color.white;
        public Color EventColor = Color.white;
        public string EventIcon = "wind";
        public float Size = 1f;

        RectTransform root, symbol, detailRow, statsRow;
        Image face, disc, icon;
        CanvasGroup group;
        Text word, fallback, detail, stats;
        float shownAt, holdFor;

        public static LandingBadge Create(Transform parent)
        {
            var go = new GameObject("Landing badge", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var badge = go.AddComponent<LandingBadge>();
            badge.root = (RectTransform)go.transform;
            badge.group = go.AddComponent<CanvasGroup>();
            badge.group.blocksRaycasts = false;
            var top = new Vector2(.5f, 1);
            badge.root.anchorMin = badge.root.anchorMax = badge.root.pivot = top;
            badge.root.anchoredPosition = new Vector2(0, -192);
            badge.root.sizeDelta = new Vector2(660, 188);
            var map = MapSkin.Golf(null);
            badge.face = map.CardSurface(badge.root, "Message surface", 36);
            badge.symbol = BrandUi.Box(badge.root, "Medallion", 22, 20, 72, 72);
            badge.disc = Club.Paint(badge.symbol, "Fill", map.Cream, 36);
            badge.icon = Icons.Place(badge.symbol, "flag", map.Ink, new Vector2(.5f, .5f), Vector2.zero, 46);
            badge.fallback = Club.Words(badge.symbol, "Symbol", "!", BrandUi.ExtraBold, 40, map.Ink, TextAnchor.MiddleCenter);
            badge.word = badge.AddLine("Word", 110, 16, 526, 65, 56, BrandUi.ExtraBoldItalic);
            badge.detail = badge.AddLine("Detail", 110, 81, 526, 46, 30, BrandUi.Medium);
            badge.stats = badge.AddLine("Stats", 110, 127, 526, 36, 27, BrandUi.SemiBold);
            badge.detailRow = (RectTransform)badge.detail.transform.parent;
            badge.statsRow = (RectTransform)badge.stats.transform.parent;
            badge.ApplySkin(map);
            go.SetActive(false);
            return badge;
        }

        Text AddLine(string name, float x, float top, float w, float h, int size, Font font)
        {
            var label = Club.Words(BrandUi.Box(root, name, x, top, w, h), "Text", "", font, size, Color.white, TextAnchor.MiddleLeft);
            Icons.Fit(label, 16, size);
            return label;
        }

        public void ApplySkin(MapSkin skin)
        {
            skin.DressCard(face);
            word.color = detail.color = stats.color = skin.Cream;
            icon.color = fallback.color = skin.Ink;
        }

        public void Show(Kind kind, string wordText, string detailText, string statsText, float seconds = 2.4f)
        {
            var (iconName, color, symbolText) = kind switch
            {
                Kind.Green or Kind.Putt => ("flag", UiKit.Hex("BBEEA1"), ""),
                Kind.Fairway => ("ball", UiKit.Hex("BCEBFD"), ""),
                Kind.Rough => ("grass", UiKit.Hex("B8E798"), ""),
                Kind.Bunker => ("ball", UiKit.Hex("FFE9AE"), ""),
                Kind.Water => ("rain", UiKit.Hex("BCEBFD"), ""),
                Kind.OutOfBounds => ((string)null, UiKit.Hex("FFD4C2"), "!"),
                Kind.Turn => ("swing", Color.Lerp(TurnColor, Color.white, .65f), ""),
                Kind.Ice => ("snowflake", UiKit.Hex("D0F3FF"), ""),
                Kind.Lava => ("flame", UiKit.Hex("FFD2B3"), ""),
                Kind.Event => (EventIcon, Color.Lerp(EventColor, Color.white, .65f), ""),
                _ => ("trophy", UiKit.Hex("FFE48A"), ""),
            };
            disc.color = color;
            icon.sprite = iconName == null ? null : Icons.Get(iconName);
            icon.enabled = icon.sprite;
            fallback.text = symbolText;
            word.text = wordText.ToUpperInvariant();
            detail.text = detailText ?? "";
            stats.text = statsText ?? "";
            detailRow.gameObject.SetActive(!string.IsNullOrEmpty(detailText));
            statsRow.gameObject.SetActive(!string.IsNullOrEmpty(statsText));
            if (!detailRow.gameObject.activeSelf)
                statsRow.anchoredPosition = new Vector2(110, -81);
            else statsRow.anchoredPosition = new Vector2(110, -127);
            root.sizeDelta = new Vector2(660, statsRow.gameObject.activeSelf && detailRow.gameObject.activeSelf ? 174
                : statsRow.gameObject.activeSelf || detailRow.gameObject.activeSelf ? 138 : 106);
            shownAt = Time.unscaledTime;
            holdFor = seconds;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Tick();
        }

        public void Hide() => gameObject.SetActive(false);

        void Update() => Tick();

        void Tick()
        {
            float t = Time.unscaledTime - shownAt;
            if (t > holdFor + .3f) { Hide(); return; }
            float inFraction = Mathf.Clamp01(t / .28f), outFraction = Mathf.Clamp01((t - holdFor) / .3f);
            float zoom = Mathf.Lerp(.88f, 1f, 1 - Mathf.Pow(1 - inFraction, 3));
            root.localScale = Vector3.one * (zoom * (1 - .18f * outFraction) * Size);
            root.anchoredPosition = new Vector2(0, -192 + 22 * (1 - inFraction) + 24 * outFraction);
            group.alpha = Mathf.Min(inFraction * 2f, 1 - outFraction);
        }
    }
}
