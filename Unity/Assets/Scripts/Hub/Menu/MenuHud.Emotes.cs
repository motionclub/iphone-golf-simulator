using System.Collections.Generic;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;
using GolfArcade.Tennis;

namespace GolfArcade.Hub.Menu
{
    /// 11-25 (Adnan: "add emotes to the lobby so ppl can emote, make them click their character to do it ... when not airplayed they click
    /// and get choices and when airplayed they can hover on their character and click select to emote"). On Home, an invisible item over your
    /// own hero (slot 0): tapped on the phone, or lit with the pointer / arrows and Select on the TV, it opens your three equipped emotes
    /// beside the hero; picking one plays it there.
    public sealed partial class MenuHud
    {
        /// The player's three equipped emotes (the hub's start message); the defaults until it arrives.
        public static string[] EquippedEmotes = TennisEmotes.Defaults;

        RectTransform heroHot; MenuItem heroItem; Text heroHint;
        readonly List<(RectTransform box, MenuItem item, Text label)> emoteTiles = new List<(RectTransform, MenuItem, Text)>();
        bool emotePickerOpen;
        // 12-05 (Adnan: "when ppl click their character they can click a button to get auto sent to this page, and their level is displayed"):
        // under the emotes, a gold PROGRESSION button with your level that goes to the Progression tab (MenuHud.Progress.cs)
        RectTransform progressTile; MenuItem progressTileItem; Text progressTileLabel;
        const float HeroHotW = 230, HeroHotH = 560, EmoteTileW = 250, EmoteTileH = 66;

        void BuildHeroEmotes()
        {
            heroHot = BrandUi.Box(chrome, "My hero", 0, 0, HeroHotW, HeroHotH);
            var face = BrandUi.Box(heroHot, "Face", 0, 0, HeroHotW, HeroHotH);
            heroHint = BrandUi.Word(BrandUi.Box(heroHot, "Hint", -35, -50, HeroHotW + 70, 40), "Text", "EMOTE", BrandUi.BoldItalic, 28, new Color(1, 1, 1, 0), TextAnchor.MiddleCenter);
            heroItem = Item(heroHot, face, "my-hero", "Emote", ToggleEmotePicker, 0);
            heroItem.glow = k => { var c = BrandColors.Gold; c.a = Mathf.Clamp01(k * 1.4f); heroHint.color = c; };
            heroHot.gameObject.SetActive(false);
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                var box = BrandUi.Box(chrome, "Emote " + i, 0, 0, EmoteTileW, EmoteTileH);
                var tileFace = BrandUi.Fill(box, "Face");
                var edge = BrandUi.Slant(tileFace, "Edge", BrandUi.WhiteA(.7f), 10);
                var fill = BrandUi.Slant(tileFace, "Fill", BrandUi.Ink(.82f), 10, 4);
                var label = BrandUi.Word(tileFace, "Text", "", BrandUi.BoldItalic, 28, BrandColors.White, TextAnchor.MiddleCenter);
                var it = Item(box, tileFace, "emote-" + i, "Emote", () => PlayMenuEmote(n), 0);
                it.glow = k => { edge.color = Color.Lerp(BrandUi.WhiteA(.7f), BrandColors.Gold, k); fill.color = Color.Lerp(BrandUi.Ink(.82f), BrandUi.Ink(.95f), k); };
                box.gameObject.SetActive(false);
                emoteTiles.Add((box, it, label));
            }
            progressTile = BrandUi.Box(chrome, "Progression", 0, 0, EmoteTileW + 40, EmoteTileH + 8);
            var pFace = BrandUi.Fill(progressTile, "Face");
            var pEdge = BrandUi.Slant(pFace, "Edge", BrandColors.White, 10);
            var pFill = BrandUi.Slant(pFace, "Fill", BrandColors.Gold, 10, 4);
            progressTileLabel = BrandUi.Word(pFace, "Text", "PROGRESSION ›", BrandUi.ExtraBoldItalic, 28, BrandColors.NavyInk, TextAnchor.MiddleCenter);
            progressTileItem = Item(progressTile, pFace, "hero-progression", "Progression", () => { CloseEmotePicker(); Go(Progress); }, 0);
            progressTileItem.glow = k => { pEdge.color = Color.Lerp(BrandColors.White, BrandColors.NavyInk, k); pFill.color = Color.Lerp(BrandColors.Gold, BrandColors.White, k); };
            progressTile.gameObject.SetActive(false);
        }

        void ToggleEmotePicker()
        {
            emotePickerOpen = !emotePickerOpen;
            var ids = EquippedEmotes ?? TennisEmotes.Defaults;
            for (int i = 0; i < emoteTiles.Count; i++)
            {
                var (box, _, label) = emoteTiles[i];
                bool on = emotePickerOpen && i < ids.Length;
                if (on) label.text = TennisEmotes.Name(ids[i]).ToUpperInvariant();
                box.gameObject.SetActive(on);
            }
            if (progressTile)
            {
                progressTileLabel.text = MyLevel > 0 ? "LV " + MyLevel + "  ·  PROGRESSION ›" : "PROGRESSION ›";
                progressTile.gameObject.SetActive(emotePickerOpen);
            }
            if (emotePickerOpen && emoteTiles.Count > 0) SetHovered(emoteTiles[0].item);
        }

        void PlayMenuEmote(int slot)
        {
            var ids = EquippedEmotes ?? TennisEmotes.Defaults;
            if (slot < ids.Length && world && world.Player && TennisEmotes.TryClip(ids[slot], out var clip)) world.Player.PlayEmote(clip.ToString());
            CloseEmotePicker();
            if (heroItem != null) SetHovered(heroItem);
        }

        void CloseEmotePicker()
        {
            if (!emotePickerOpen) return;
            emotePickerOpen = false;
            foreach (var (box, _, _) in emoteTiles) box.gameObject.SetActive(false);
            if (progressTile) progressTile.gameObject.SetActive(false);
        }

        /// Every frame: the hero's item over your hero on Home (sized by its distance), the emote tiles beside it while open.
        void UpdateHeroEmotes()
        {
            if (heroHot == null) return;
            bool show = Screen == Home && !phoneOpen && world && world.Camera && stage && stage.TryHead(0, out _);
            Vector3 vp = default;
            if (show) { stage.TryHead(0, out var head); vp = world.Camera.WorldToViewportPoint(head); show = vp.z > 0; }
            if (heroHot.gameObject.activeSelf != show) heroHot.gameObject.SetActive(show);
            if (!show) { CloseEmotePicker(); return; }
            var p = ViewToFrame(vp);
            float s = Mathf.Clamp(4.7f / Mathf.Max(.1f, vp.z), .6f, 1.25f);
            heroHot.anchorMin = heroHot.anchorMax = Vector2.zero; heroHot.pivot = new Vector2(.5f, 1);
            heroHot.anchoredPosition = p + new Vector2(0, 40 * s); heroHot.localScale = new Vector3(s, s, 1);
            if (!emotePickerOpen) return;
            float w = canvasRT.rect.width;
            for (int i = 0; i < emoteTiles.Count; i++)
            {
                var (box, _, _) = emoteTiles[i];
                if (!box.gameObject.activeSelf) continue;
                box.anchorMin = box.anchorMax = Vector2.zero; box.pivot = new Vector2(0, .5f);
                float x = Mathf.Min(p.x + HeroHotW * .55f * s, w - EmoteTileW - 24);
                box.anchoredPosition = new Vector2(x, p.y - 40 * s - i * (EmoteTileH + 18));
            }
            if (progressTile && progressTile.gameObject.activeSelf)
            {
                progressTile.anchorMin = progressTile.anchorMax = Vector2.zero; progressTile.pivot = new Vector2(0, .5f);
                float x = Mathf.Min(p.x + HeroHotW * .55f * s, w - EmoteTileW - 64);
                progressTile.anchoredPosition = new Vector2(x, p.y - 40 * s - emoteTiles.Count * (EmoteTileH + 18) - 6);
            }
        }
    }
}
