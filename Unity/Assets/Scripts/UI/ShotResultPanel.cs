using System;
using System.Collections.Generic;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.UI
{
    /// Shot figures and actions on the active course's material.
    public sealed class ShotResultPanel : MonoBehaviour
    {
        const float Width = 456, Height = 340;
        static readonly Vector2 TopRight = Vector2.one;
        RectTransform summary, footer, timer;
        Text quality, distance, carry, extra, detail, countdown, prompt;
        Image summaryFace, timerFace, progress, gradeMark;
        CanvasGroup summaryFade;
        Camera view;
        Canvas canvas;
        CanvasScaler scaler;
        HoldButton next;
        Text nextTitle;
        readonly HoldButton[] emotes = new HoldButton[3];
        readonly Text[] emoteTitles = new Text[3];
        MapSkin skin;
        float elapsed, targetDistance;
        string distanceUnit = "yd";
        bool countDistance;

        void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            if (countDistance)
            {
                float fraction = Game.PresentationPolicy.Constrained ? 1 : 1 - Mathf.Pow(1 - Mathf.Clamp01(elapsed / .65f), 3);
                distance.text = $"{targetDistance * fraction:F0} {distanceUnit}";
            }
        }

        void LateUpdate()
        {
            bool portrait = view.aspect < 1.2f;
            scaler.referenceResolution = portrait ? new Vector2(1080, 1920) : new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = portrait ? 0 : 1;
            float reveal = Game.PresentationPolicy.Constrained ? 1 : Mathf.Clamp01(elapsed / .32f);
            float safeTop = portrait && view.targetDisplay == 0 && !view.targetTexture
                ? Mathf.Max(0, view.pixelRect.yMax - Screen.safeArea.yMax) / Mathf.Max(.1f, canvas.scaleFactor) : 0;
            summary.localScale = Vector3.one * (portrait ? .94f : 1);
            summary.anchoredPosition = new Vector2(-38 + (1 - reveal) * 56, -38 - safeTop);
            summaryFade.alpha = reveal;
            footer.anchorMin = footer.anchorMax = footer.pivot = portrait ? new Vector2(.5f, 0) : new Vector2(1, 0);
            footer.anchoredPosition = portrait ? new Vector2(0, Hud.ReservedBottom > 0 ? 170 : 64) : new Vector2(-38, 40);
            footer.localScale = Vector3.one * (portrait ? 1.35f : 1);
        }

        public static ShotResultPanel Create(Transform parent, Camera camera)
        {
            var go = new GameObject("Shot result", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = UiKit.Canvas(go);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = .5f;
            canvas.sortingOrder = 50;
            canvas.targetDisplay = camera.targetDisplay;
            var panel = go.AddComponent<ShotResultPanel>();
            panel.view = camera;
            panel.canvas = canvas;
            panel.scaler = go.GetComponent<CanvasScaler>();
            panel.Build();
            go.SetActive(false);
            return panel;
        }

        void Build()
        {
            var map = MapSkin.Golf(null);
            summary = Club.Box(transform, "Shot summary", TopRight, TopRight, TopRight, new Vector2(-38, -38), new Vector2(Width, Height));
            summaryFace = map.CardSurface(summary, "Summary surface", 36);
            summaryFade = summary.gameObject.AddComponent<CanvasGroup>();
            gradeMark = Club.Paint(BrandUi.Box(summary, "Contact marker", 24, 23, 12, 37), "Fill", map.Accent, 6);
            quality = Label(summary, "Contact", 46, 18, 380, 46, 32, BrandUi.SemiBold);
            distance = Label(summary, "Distance", 25, 64, 405, 96, 78, BrandUi.ExtraBold);
            carry = Label(summary, "Carry", 25, 164, 405, 64, 30, BrandUi.Medium);
            extra = Label(summary, "Roll and apex", 25, 228, 405, 36, 25, BrandUi.SemiBold);
            var rule = BrandUi.Box(summary, "Rule", 25, 270, 406, 2);
            Club.Paint(rule, "Fill", new Color(1, 1, 1, .32f));
            detail = Label(summary, "Remaining", 25, 276, 405, 48, 34, BrandUi.SemiBold);

            footer = Club.Box(transform, "Shot actions", new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-38, 40), new Vector2(Width, 184));
            prompt = Label(footer, "Emote prompt", 0, 0, Width, 34, 23, BrandUi.SemiBold, TextAnchor.MiddleCenter);
            for (int i = 0; i < emotes.Length; i++)
            {
                emotes[i] = AddAction(map, "Emote", i * 154, 40, 148, 52, false, out emoteTitles[i]);
            }
            next = AddAction(map, "Next shot", 0, 107, Width, 74, true, out nextTitle);
            timer = BrandUi.Box(footer, "Countdown", 0, 104, Width, 77);
            timerFace = map.CardSurface(timer, "Countdown surface", 28);
            countdown = Label(timer, "Next player countdown", 18, 5, Width - 36, 48, 29, BrandUi.SemiBold, TextAnchor.MiddleCenter);
            var track = BrandUi.Box(timer, "Countdown track", 24, 58, Width - 48, 7);
            Club.Paint(track, "Track", new Color(1, 1, 1, .27f), 4);
            progress = Club.Paint(track, "Time left", map.Accent, 4);
            ApplySkin(map);
        }

        HoldButton AddAction(MapSkin map, string name, float x, float y, float width, float height, bool primary, out Text text)
        {
            var slot = BrandUi.Box(footer, name + " slot", x, y, width, height);
            var button = map.Action(slot, name, primary, height, out var face);
            ((RectTransform)button.transform).sizeDelta = new Vector2(width, height);
            text = Label(face, "Title", 6, 0, width - 12, height, primary ? 34 : 26, BrandUi.ExtraBoldItalic, TextAnchor.MiddleCenter);
            FocusItem.Mark(button, primary);
            return button;
        }

        static Text Label(Transform parent, string name, float x, float y, float w, float h, int size, Font font,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = Club.Words(BrandUi.Box(parent, name, x, y, w, h), "Text", "", font, size, Color.white, align);
            Icons.Fit(t, 16, size);
            return t;
        }

        public void ApplySkin(MapSkin map)
        {
            if (skin == map) return;
            skin = map;
            skin.DressCard(summaryFace);
            skin.DressCard(timerFace);
            quality.color = distance.color = carry.color = extra.color = countdown.color = skin.Cream;
            detail.color = progress.color = skin.Accent;
            prompt.color = skin.Cream;
            if (!prompt.TryGetComponent<Outline>(out var outline)) outline = prompt.gameObject.AddComponent<Outline>();
            outline.effectColor = skin.Ink;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            skin.DressAction(next, true);
            nextTitle.color = skin.Ink;
            for (int i = 0; i < emotes.Length; i++)
            {
                skin.DressAction(emotes[i], false);
                emoteTitles[i].color = skin.Ink;
            }
        }

        public void Show(string grade, Color gradeColor, string outcome, (string icon, string title, string value)[] tiles,
            string remainingText, IList<Vector2> path, float reach, float target, string nextLabel, string[] emoteLabels,
            Action proceed, Func<int, bool> emote)
        {
            elapsed = 0;
            countDistance = false;
            extra.text = "";
            gradeMark.color = gradeColor;
            quality.text = grade.TrimEnd('!') + " CONTACT";
            distance.text = tiles.Length > 5 ? tiles[5].value : "—";
            carry.text = $"{outcome.ToUpperInvariant()}  ·  CARRY {(tiles.Length > 4 ? tiles[4].value : "—")}";
            detail.text = remainingText;
            next.gameObject.SetActive(true);
            nextTitle.text = nextLabel;
            next.Pressed = proceed;
            timer.gameObject.SetActive(false);

            bool offered = emoteLabels != null && emoteLabels.Length >= emotes.Length;
            prompt.text = offered ? "CHOOSE AN EMOTE" : "";
            for (int i = 0; i < emotes.Length; i++)
            {
                int choice = i;
                emotes[i].gameObject.SetActive(offered);
                if (!offered) continue;
                emoteTitles[i].text = emoteLabels[i];
                emotes[i].Pressed = () => emote?.Invoke(choice);
            }
            gameObject.SetActive(true);
            LateUpdate();
        }

        public void ShowGolf(string player, string outcome, double carryYards, double rollYards, double apexYards,
            double remainingYards, bool putt, bool holed)
        {
            Show(player, skin.Accent, outcome, Array.Empty<(string, string, string)>(),
                holed ? "HOLED!" : remainingYards < 10 ? $"{remainingYards * 3:F1} ft to pin" : $"{remainingYards:F0} yd to pin",
                null, 0, 0, "", null, null, null);
            quality.text = player.ToUpperInvariant() + " · " + outcome;
            carry.text = putt ? "PUTT" : $"CARRY  {carryYards:F0} yd";
            AnimateStats(carryYards + rollYards, rollYards, apexYards, putt);
            prompt.text = "REACT ON YOUR PHONE";
        }

        public void AnimateStats(double total, double roll, double apex, bool putt)
        {
            targetDistance = (float)(total * (putt ? 3 : 1));
            distanceUnit = putt ? "ft" : "yd";
            countDistance = true;
            extra.text = putt ? "" : $"ROLL  {roll:F0} yd     APEX  {apex:F0} yd";
        }

        public void SetCountdown(float seconds, string label)
        {
            next.gameObject.SetActive(false);
            timer.gameObject.SetActive(true);
            countdown.text = $"{label} IN {Mathf.CeilToInt(Mathf.Max(0, seconds))}";
            progress.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(seconds / 3), 1);
        }
    }
}
