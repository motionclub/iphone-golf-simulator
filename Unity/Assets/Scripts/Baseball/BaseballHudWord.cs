using System.Collections.Generic;
using GolfArcade.UI;
using MotionClub.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Baseball
{
    /// A big arcade word on the TV (PLAN_Baseball.md §12): its letters drop in one after another and bounce into place, chunky with
    /// a heavy navy outline. A burst word ("HOME RUN!", "STRIKEOUT!") has a sunburst turning behind it and its letters bob; a ribbon
    /// word ("BALL", "FOUL") sits on a slanted band that slides in. A new word replaces the old; Hide fades it out.
    public sealed class BaseballHudWord
    {
        public enum Style { Burst, Ribbon }
        readonly RectTransform root;
        readonly CanvasGroup group;
        readonly Image burst, burst2, ribbon, ribbonTop, ribbonBottom;
        readonly List<Text> letters = new List<Text>();
        readonly List<float> lx = new List<float>();
        readonly int size;
        string shown = ""; float at = -9, hiddenAt = -9; Style style; float width;

        public string Text => shown;
        public RectTransform Root => root;

        public BaseballHudWord(Transform parent, string name, Vector2 pos, int fontSize)
        {
            size = fontSize;
            root = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
            root.anchoredPosition = pos; root.sizeDelta = new Vector2(10, 10);
            group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            burst2 = Plain(root, "Burst2", BaseballHudArt.Sunburst);
            burst = Plain(root, "Burst", BaseballHudArt.Sunburst);
            ribbon = Plain(root, "Ribbon", null);
            ribbonTop = Plain(ribbon.transform, "RibbonTop", null); ribbonBottom = Plain(ribbon.transform, "RibbonBottom", null);
            root.gameObject.SetActive(false);
        }

        static Image Plain(Transform parent, string name, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.sprite = sprite; img.raycastTarget = false;
            var r = img.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            return img;
        }

        Text Letter(int i)
        {
            while (letters.Count <= i)
            {
                var t = UiKit.Label(root, "L" + letters.Count, size, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(size * 1.2f, size * 1.4f), BrandFonts.ExtraBoldItalic(UiKit.Display), false);
                t.rectTransform.pivot = new Vector2(.5f, .5f); t.raycastTarget = false;
                float w = Mathf.Max(3, size / 22f);
                var o = t.gameObject.AddComponent<Outline>(); o.effectColor = BrandColors.NavyInk; o.effectDistance = new Vector2(w, -w);
                var o2 = t.gameObject.AddComponent<Outline>(); o2.effectColor = BrandColors.NavyInk; o2.effectDistance = new Vector2(-w, w);
                var d = t.gameObject.AddComponent<Shadow>(); d.effectColor = new Color(BrandColors.NavyInk.r, BrandColors.NavyInk.g, BrandColors.NavyInk.b, .8f); d.effectDistance = new Vector2(w * .6f, -w * 2.4f);
                letters.Add(t); lx.Add(0);
            }
            return letters[i];
        }

        /// Shows `text` (restarts the drop-in when it changes); "" hides it.
        public void Set(string text, Color colour, Style how)
        {
            if (string.IsNullOrEmpty(text)) { Hide(); return; }
            if (text == shown && hiddenAt < 0) return;
            shown = text; style = how; at = BaseballHudArt.Now; hiddenAt = -1;
            root.gameObject.SetActive(true); group.alpha = 1;
            // lay the letters out by their own widths (a little tighter than the font: arcade type is packed)
            float x = 0; int n = text.Length;
            for (int i = 0; i < Mathf.Max(n, letters.Count); i++)
            {
                if (i >= n) { if (i < letters.Count) letters[i].gameObject.SetActive(false); continue; }
                var t = Letter(i); t.gameObject.SetActive(true);
                t.text = text[i].ToString(); t.color = colour;
                float w = text[i] == ' ' ? size * .32f : t.preferredWidth * .9f;
                lx[i] = x + w / 2; x += w;
            }
            width = x;
            for (int i = 0; i < n; i++) lx[i] -= width / 2;
            var light = Color.Lerp(colour, Color.white, .45f);
            burst.gameObject.SetActive(how == Style.Burst); burst2.gameObject.SetActive(how == Style.Burst);
            burst.color = new Color(light.r, light.g, light.b, .45f); burst2.color = new Color(colour.r, colour.g, colour.b, .25f);
            float bs = Mathf.Clamp(width * 1.15f, size * 3.2f, 1100);
            burst.rectTransform.sizeDelta = Vector2.one * bs; burst2.rectTransform.sizeDelta = Vector2.one * bs * 1.25f;
            ribbon.gameObject.SetActive(how == Style.Ribbon);
            ribbon.color = new Color(BrandColors.NavyDeep.r, BrandColors.NavyDeep.g, BrandColors.NavyDeep.b, .92f);
            ribbon.rectTransform.sizeDelta = new Vector2(width + size * 2.4f, size * 1.25f);
            ribbon.rectTransform.localRotation = Quaternion.Euler(0, 0, 3);
            foreach (var edge in new[] { ribbonTop, ribbonBottom })
            {
                var r = edge.rectTransform; r.anchorMin = new Vector2(0, edge == ribbonTop ? 1 : 0); r.anchorMax = new Vector2(1, edge == ribbonTop ? 1 : 0);
                r.pivot = new Vector2(.5f, edge == ribbonTop ? 0 : 1); r.sizeDelta = new Vector2(0, Mathf.Max(6, size / 12f)); r.anchoredPosition = Vector2.zero;
                edge.color = colour;
            }
            Tick();
        }

        public void Hide()
        {
            if (shown.Length == 0 || hiddenAt >= 0) return;
            hiddenAt = BaseballHudArt.Now;
        }

        /// Clears it at once (no fade).
        public void Clear() { shown = ""; hiddenAt = -1; root.gameObject.SetActive(false); }

        public void Tick()
        {
            if (shown.Length == 0) return;
            float now = BaseballHudArt.Now, age = now - at;
            if (hiddenAt >= 0)
            {
                float h = (now - hiddenAt) / .22f;
                group.alpha = 1 - h; root.localScale = Vector3.one * (1 + .15f * h);
                if (h >= 1) { Clear(); return; }
            }
            else root.localScale = Vector3.one;
            int n = shown.Length;
            for (int i = 0; i < n; i++)
            {
                var t = letters[i]; float d = age - i * .035f;
                float k = Mathf.Clamp01(d / .24f);
                float s = d <= 0 ? 0 : BaseballHudArt.Back(k, 2.4f);
                float bob = style == Style.Burst && k >= 1 ? Mathf.Sin(now * 6 + i * .55f) * size * .04f : 0;
                t.rectTransform.anchoredPosition = new Vector2(lx[i], (1 - BaseballHudArt.Out(k)) * size * 1.1f + bob);
                t.rectTransform.localScale = Vector3.one * s;
                t.rectTransform.localRotation = Quaternion.Euler(0, 0, (1 - k) * (i % 2 == 0 ? 14 : -14));
            }
            if (style == Style.Burst)
            {
                float p = BaseballHudArt.Back(Mathf.Clamp01(age / .3f), 1.4f);
                burst.rectTransform.localScale = Vector3.one * p; burst2.rectTransform.localScale = Vector3.one * p;
                burst.rectTransform.localRotation = Quaternion.Euler(0, 0, now * 24); burst2.rectTransform.localRotation = Quaternion.Euler(0, 0, -now * 14);
            }
            else
            {
                float k = BaseballHudArt.Out(age / .18f);
                ribbon.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-2600, 0, k), 0);
            }
        }
    }
}
