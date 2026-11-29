using System;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.UI
{
    /// The size of the surface a capture is rendering into, while it renders (GameCapture.Save sets it): the
    /// full-screen cards lay out against it instead of against the editor window.
    public static class OffscreenSize
    {
        public static Vector2Int? Override;
        public static int Width(Camera c) => Override?.x ?? c.pixelWidth;
        public static int Height(Camera c) => Override?.y ?? c.pixelHeight;
    }

    /// The ball drops: everything that follows a hole out, in the way the party games do it. The score is stamped across the
    /// screen on a ribbon (BIRDIE!, in gold for an eagle or an ace, sky blue for par, orange for a bogey) with the hole against
    /// par under it (-1, E, +2) and confetti, and the golfer is left in the clear; along the bottom the emotes and NEXT HOLE
    /// with a countdown. No scorecard: the strokes hole by hole are for the round's card at the end. It replaces the shot's
    /// stats panel and the landing badge. The big screen and the phone share it, laid out for each.
    public sealed class HoleOutCard : MonoBehaviour
    {
        public sealed class Data
        {
            /// BIRDIE!, PAR, BOGEY …
            public string Score;
            /// HOLE 2 OF 5  ·  NEEDLE
            public string Eyebrow;
            /// PAR 4  ·  HOLED FROM 14 FT
            public string Detail;
            /// The hole against par (the ribbon's colour and the number under it), the round against par and the holes played.
            public int Strokes, Par, HoleToPar, ToPar, Thru;
            /// The button: NEXT HOLE (or SCORECARD on the last), and what comes up: 3 · THE STEPS · PAR 3 · 148 YD.
            public string NextLabel, NextDetail;
            public string[] Emotes;
        }

        public MapSkin Skin { get; set; } = MapSkin.Golf(null);

        Camera view;
        Canvas canvas;
        CanvasScaler scaler;
        RectTransform root, ribbonWrap, wordRect, scoreRect, stickerWrap, bottomWrap;
        CanvasGroup stickerFade;
        ConfettiGraphic confetti;
        HoldButton next;
        Image countdownFill;
        Text nextLabelText;
        Data data;
        Action proceed;
        Func<int, bool> emote;
        bool portraitBuilt, confettiThrown;
        float shownAt, builtWidth, builtHeight;

        public bool Showing => gameObject.activeSelf;
        public string ScoreWord => data?.Score;
        /// The number under the word: the hole against par (-1, E, +2).
        public string ToParText => data == null ? "" : GolfArcade.Course.Scorecard.FormatToPar(data.HoleToPar);
        public string NextText => nextLabelText ? nextLabelText.text : "";

        public static HoleOutCard Create(Transform parent, Camera camera)
        {
            var go = new GameObject("Hole out card", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = UiKit.Canvas(go);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera; canvas.planeDistance = .5f;
            canvas.sortingOrder = 55; canvas.targetDisplay = camera.targetDisplay;
            var c = go.AddComponent<HoleOutCard>();
            c.view = camera; c.canvas = canvas; c.scaler = go.GetComponent<CanvasScaler>();
            go.SetActive(false);
            return c;
        }

        public void Show(Data card, Action onNext, Func<int, bool> onEmote)
        {
            data = card; proceed = onNext; emote = onEmote;
            shownAt = Time.unscaledTime; confettiThrown = false;
            gameObject.SetActive(true);
            Rebuild(Portrait);
            LateUpdate();
        }

        public void Hide() { gameObject.SetActive(false); }

        bool Portrait => view && (OffscreenSize.Override is Vector2Int o ? o.x < o.y * 1.2f : view.aspect < 1.2f);

        /// Lays the card out against the surface it is being drawn to now (for the offscreen captures).
        public void RefreshLayout() { if (gameObject.activeInHierarchy) LateUpdate(); }

        /// The seconds left before the game goes on by itself (of `total`), as the bar under NEXT HOLE.
        public void SetCountdown(float seconds, float total)
        {
            if (!countdownFill) return;
            countdownFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(seconds / Mathf.Max(0.01f, total)), 1);
        }

        // ---- Frame

        void LateUpdate()
        {
            if (!view || data == null) return;
            bool portrait = Portrait;
            float width = OffscreenSize.Width(view), height = OffscreenSize.Height(view);
            // one canvas unit is a thousandth of the phone's width (or of the big screen's height), whatever the
            // display: the sizing the golf HUD uses, so a capture into a render texture lays out like the glass
            float scale = Mathf.Max(.1f, portrait ? width / 1080f : height / 1080f);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = scale; canvas.scaleFactor = scale;
            canvas.targetDisplay = view.targetDisplay;
            if (portrait != portraitBuilt || !Mathf.Approximately(width, builtWidth) || !Mathf.Approximately(height, builtHeight)) Rebuild(portrait);
            Animate(Time.unscaledTime - shownAt);
        }

        static float Back(float x) { x = Mathf.Clamp01(x) - 1; const float c = 1.70158f; return 1 + (c + 1) * x * x * x + c * x * x; }
        static float Out(float x) { x = 1 - Mathf.Clamp01(x); return 1 - x * x * x; }

        /// The reveal, in beats: the ribbon sweeps in and the word is stamped on it, the score against par pops under it,
        /// confetti flies, the hole is named, then the way on rises.
        void Animate(float t)
        {
            if (GolfArcade.Game.PresentationPolicy.Constrained) t = 10;
            ribbonWrap.anchoredPosition = new Vector2(Mathf.Lerp(88, 0, Out(t / .34f)), 0);
            float stamp = Mathf.Clamp01((t - 0.14f) / 0.36f);
            wordRect.localScale = stamp <= 0 ? Vector3.zero : Vector3.one * Mathf.Lerp(.88f, 1f, Back(stamp));
            scoreRect.localScale = Vector3.one * Mathf.Max(0, Back((t - 0.24f) / 0.4f));
            stickerFade.alpha = Mathf.Clamp01((t - 0.42f) / 0.25f);
            stickerWrap.anchoredPosition = new Vector2(0, Mathf.Lerp(40, 0, Out((t - 0.42f) / 0.3f)));
            bottomWrap.anchoredPosition = new Vector2(0, Mathf.Lerp(-480, 0, Out((t - 0.5f) / 0.5f)));
            if (!confettiThrown && t > 0.2f) { confettiThrown = true; confetti.Burst(portraitBuilt ? 90 : 110, (data.Score ?? "").Length * 31 + data.Strokes); }
        }

        // ---- Building (positions are in canvas units: 1080 across on the phone, 1080 high on the big screen)

        static RectTransform Node(Transform parent, string name)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            return rt;
        }

        static RectTransform Stretched(Transform parent, string name)
        {
            var rt = Node(parent, name);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(.5f, .5f); rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static T Add<T>(Transform parent, string name) where T : Graphic
        {
            var rt = Stretched(parent, name);
            var g = rt.gameObject.AddComponent<T>(); g.raycastTarget = false;
            return g;
        }

        static Image Rounded(Transform parent, string name, Color color, float radius, bool ring = false)
        {
            var img = Club.Paint(parent, name, color, radius, ring); img.raycastTarget = false; return img;
        }

        static void Put(RectTransform rt, Vector2 anchor, Vector2 pivot, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = new Vector2(x, y); rt.sizeDelta = new Vector2(w, h);
        }

        static Text Label(Transform parent, string name, string text, Font face, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var t = Club.Words(parent, name, text, face, size, color, anchor);
            Icons.Fit(t, Mathf.Min(16, size), size);
            return t;
        }

        Color ScoreColor => data.Strokes == 1 || data.HoleToPar <= -2 ? UiKit.Hex("FFE48A")
            : data.HoleToPar > 0 ? UiKit.Hex("FFBE9E") : Skin.Accent;

        void Rebuild(bool portrait)
        {
            portraitBuilt = portrait;
            builtWidth = OffscreenSize.Width(view); builtHeight = OffscreenSize.Height(view);
            if (root) { root.gameObject.SetActive(false); Destroy(root.gameObject); }   // (gone from view at once, not at the frame's end)
            float scale = Mathf.Max(.1f, portrait ? builtWidth / 1080f : builtHeight / 1080f);
            float W = builtWidth / scale;
            float safeTop = 0, safeBottom = 0;
            if (view.targetDisplay == 0 && !view.targetTexture && OffscreenSize.Override == null)
            {
                var safe = Screen.safeArea; var viewport = view.pixelRect;
                safeTop = Mathf.Max(0, viewport.yMax - safe.yMax) / scale;
                safeBottom = Mathf.Max(0, safe.yMin - viewport.yMin) / scale;
            }
            root = Stretched(transform, "Card");
            var topLeft = new Vector2(0, 1); var bottomMid = new Vector2(.5f, 0);

            // The TV leaves the golfer clear on the left. The narrow layout leaves the middle of the picture open.
            float colW = portrait ? W - 88 : Mathf.Min(770, W * .48f);
            float colX = portrait ? (W - colW) / 2 : W - colW - 70;
            confetti = Add<ConfettiGraphic>(root, "Confetti");
            ribbonWrap = Stretched(root, "Result reveal");

            const float resultH = 214;
            float resultTop = portrait ? 98 + safeTop : 82;
            var result = Node(ribbonWrap, "Hole result");
            Put(result, topLeft, topLeft, colX, -resultTop, colW, resultH);
            Skin.CardSurface(result, "Result surface", 40);
            var eyebrow = BrandUi.Box(result, "Hole label", 24, 12, colW - 48, 46);
            Label(eyebrow, "Hole", data.Eyebrow, BrandUi.SemiBold, 34, Skin.Cream, TextAnchor.MiddleLeft);
            float scoreWidth = colW * .23f;
            wordRect = BrandUi.Box(result, "Score", 24, 52, colW - scoreWidth - 54, 112);
            Label(wordRect, "Result", data.Score, BrandUi.ExtraBoldItalic, portrait ? 90 : 78, ScoreColor, TextAnchor.MiddleLeft);
            scoreRect = BrandUi.Box(result, "To par", colW - scoreWidth - 20, 52, scoreWidth, 112);
            Label(scoreRect, "Number", ToParText, BrandUi.ExtraBold, 76, ScoreColor, TextAnchor.MiddleRight);

            stickerWrap = Stretched(root, "Hole detail");
            stickerFade = stickerWrap.gameObject.AddComponent<CanvasGroup>();
            var detailBox = Node(stickerWrap, "Detail");
            Put(detailBox, topLeft, topLeft, colX + 24, -(resultTop + 161), colW - 48, 38);
            Label(detailBox, "Detail", data.Detail, BrandUi.Medium, 28, Skin.Cream, TextAnchor.MiddleLeft);

            // ---- the emotes and the way on, rising together
            bottomWrap = Stretched(root, "Bottom");
            int n = data.Emotes?.Length ?? 0;
            float eh = portrait ? 76 : 64, gap = portrait ? 16 : 12, ctaH = portrait ? 156 : 136, space = portrait ? 36 : 40;
            float rowW = portrait ? W - 88 : colW;
            RectTransform emotesAt, ctaAt;
            if (portrait)
            {
                float ctaBottom = (Hud.ReservedBottom > 0 ? 174 : 80) + safeBottom;
                ctaAt = Node(bottomWrap, "Next place"); Put(ctaAt, bottomMid, new Vector2(.5f, 0), 0, ctaBottom, rowW, ctaH);
                emotesAt = Node(bottomWrap, "Emotes place"); Put(emotesAt, bottomMid, new Vector2(.5f, 0), 0, ctaBottom + ctaH + space, rowW, eh);
            }
            else
            {
                float bottom = 70;
                ctaAt = Node(bottomWrap, "Next place"); Put(ctaAt, new Vector2(0, 0), new Vector2(0, 0), colX, bottom, colW, ctaH);
                emotesAt = Node(bottomWrap, "Emotes place"); Put(emotesAt, new Vector2(0, 0), new Vector2(0, 0), colX, bottom + ctaH + space, colW, eh);
            }
            Color nextInk = Skin.Ink;
            next = Skin.Action(ctaAt, "Next hole", true, ctaH, out var face);
            var nextRt = (RectTransform)next.transform; nextRt.anchorMin = Vector2.zero; nextRt.anchorMax = Vector2.one; nextRt.offsetMin = nextRt.offsetMax = Vector2.zero;
            // the label over the hole that is coming up over the countdown, each in its own band of the slab
            bool detail = !string.IsNullOrEmpty(data.NextDetail);
            float subBand = detail ? (portrait ? 46 : 38) : 0, barBand = portrait ? 34 : 28;
            nextLabelText = Label(face, "Label", data.NextLabel + "  ▸", BrandUi.ExtraBoldItalic, portrait ? 62 : 50, nextInk);
            nextLabelText.rectTransform.offsetMin = new Vector2(0, subBand + barBand); nextLabelText.rectTransform.offsetMax = new Vector2(0, -4);
            if (detail)
            {
                var sub = Label(face, "Next hole", data.NextDetail, BrandUi.SemiBold, portrait ? 32 : 26, new Color(nextInk.r, nextInk.g, nextInk.b, .78f));
                sub.rectTransform.offsetMin = new Vector2(0, barBand); sub.rectTransform.offsetMax = new Vector2(0, -(ctaH - barBand - subBand));
                Icons.Fit(sub, 14, portrait ? 32 : 26);
            }
            var track = Rounded(face, "Countdown track", new Color(0, 0, 0, .16f), 6);
            track.rectTransform.anchorMin = new Vector2(.08f, 0); track.rectTransform.anchorMax = new Vector2(.92f, 0); track.rectTransform.pivot = new Vector2(.5f, 0);
            track.rectTransform.sizeDelta = new Vector2(0, 9); track.rectTransform.anchoredPosition = new Vector2(0, portrait ? 16 : 13);
            countdownFill = Rounded(track.transform, "Time left", nextInk, 6);
            countdownFill.rectTransform.anchorMin = Vector2.zero; countdownFill.rectTransform.anchorMax = Vector2.one; countdownFill.rectTransform.offsetMin = countdownFill.rectTransform.offsetMax = Vector2.zero;
            next.Pressed = () => proceed?.Invoke();
            FocusItem.Mark(next, true);
            // the emotes: three outlined pills the golfer performs on the spot
            float ew = (rowW - gap * (n - 1)) / Mathf.Max(1, n);
            for (int i = 0; i < n; i++)
            {
                int choice = i;
                var b = Skin.Action(emotesAt, "Emote " + (i + 1), false, eh, out var ef);
                var brt = (RectTransform)b.transform; Put(brt, topLeft, topLeft, i * (ew + gap), 0, ew, eh);
                Label(ef, "Name", data.Emotes[i].ToUpperInvariant(), BrandUi.SemiBold, portrait ? 32 : 26, Skin.Ink);
                b.Pressed = () => emote?.Invoke(choice);
                FocusItem.Mark(b, false);
            }
        }
    }
}
