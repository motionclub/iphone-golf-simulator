using GolfArcade.UI;
using MotionClub.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Baseball
{
    /// The HUD's show pieces (PLAN_Baseball.md §12): the letterbox for the cinematic shots, the VS card at the opening and the
    /// super move's cut-in (the hero's face from the portrait camera in a slanted band of speed lines, the move's name beside it).
    public sealed partial class BaseballHud
    {
        // ---------------------------------------------------------------- the letterbox
        RectTransform barTop, barBottom; float bars;
        const float BarHeight = 96;

        void BuildLetterbox()
        {
            RectTransform Bar(string name, bool top)
            {
                var img = UiKit.Panel(root, name, new Color(.01f, .02f, .06f, 1), new Vector2(0, top ? 1 : 0), new Vector2(1, top ? 1 : 0), Vector2.zero, new Vector2(0, 0), false);
                img.raycastTarget = false;
                var r = img.rectTransform; r.pivot = new Vector2(.5f, top ? 1 : 0); r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(0, 0);
                return r;
            }
            barTop = Bar("BarTop", true); barBottom = Bar("BarBottom", false);
        }

        void ShowLetterbox()
        {
            bool on = game.Cinematic;
            bars = Mathf.MoveTowards(bars, on ? 1 : 0, BaseballHudArt.Dt / .3f);
            float h = BarHeight * BaseballHudArt.Out(bars);
            barTop.sizeDelta = new Vector2(0, h); barBottom.sizeDelta = new Vector2(0, h);
            // the scoreboard and the strip step aside (fade and slide) while the bars are in
            float away = Mathf.SmoothStep(0, 1, bars);
            chrome.alpha = 1 - away;
            bug.anchoredPosition = new Vector2(36 - 300 * away, -30 + 0);
        }

        // ---------------------------------------------------------------- the VS card (the opening's line-up)
        RectTransform vsRoot, vsLeft, vsRight, vsMid;
        Text vsAway, vsHome, vsAwayTag, vsHomeTag, vsWord;
        Image vsBurst;

        void BuildVs()
        {
            vsRoot = Group(root, "Vs", new Vector2(.5f, .5f), Vector2.zero, Reference);
            RectTransform Side(string name, bool left, out Text team, out Text tag)
            {
                var r = Group(vsRoot, name, C, Vector2.zero, new Vector2(1180, 230));
                r.localRotation = Quaternion.Euler(0, 0, 6);
                var shadow = Box(r, "Shadow", BrandColors.Shadow, C, new Vector2(0, -12), new Vector2(1180, 230), false); shadow.rectTransform.pivot = C; shadow.rectTransform.anchoredPosition = new Vector2(0, -12);
                var rim = Box(r, "Rim", BrandColors.White, C, Vector2.zero, new Vector2(1180, 230), false); rim.rectTransform.pivot = C; rim.rectTransform.anchoredPosition = Vector2.zero;
                var fill = Box(r, "Fill", Color.white, C, Vector2.zero, new Vector2(1180, 212), false); fill.rectTransform.pivot = C; fill.rectTransform.anchoredPosition = Vector2.zero;
                fill.name = "TeamFill";
                var lines = new GameObject("Lines", typeof(RectTransform)).AddComponent<RawImage>(); lines.transform.SetParent(r, false);
                lines.texture = BaseballHudArt.SpeedLines; lines.color = new Color(1, 1, 1, .22f); lines.raycastTarget = false;
                lines.rectTransform.sizeDelta = new Vector2(1180, 212);
                team = TC(r, "Team", Display, 104, BrandColors.White, C, new Vector2(left ? 120 : -120, 14), new Vector2(900, 130));
                tag = TC(r, "Tag", Label, 30, BrandColors.Gold, C, new Vector2(left ? 120 : -120, -70), new Vector2(900, 44), false);
                var o = team.gameObject.AddComponent<Outline>(); o.effectColor = BrandColors.NavyInk; o.effectDistance = new Vector2(5, -5);
                return r;
            }
            vsLeft = Side("Away", true, out vsAway, out vsAwayTag);
            vsRight = Side("Home", false, out vsHome, out vsHomeTag);
            vsMid = Group(vsRoot, "Mid", C, new Vector2(0, -10), new Vector2(300, 300)); vsMid.pivot = C; vsMid.anchoredPosition = new Vector2(0, -10);
            vsBurst = Sprite(vsMid, "Burst", BaseballHudArt.Sunburst, new Color(1f, .85f, .35f, .7f), C, Vector2.zero, new Vector2(620, 620));
            Sprite(vsMid, "Disc", UiKit.Circle, BrandColors.NavyInk, C, Vector2.zero, new Vector2(230, 230));
            Sprite(vsMid, "DiscRim", UiKit.RingOf(230, 12), BrandColors.Gold, C, Vector2.zero, new Vector2(230, 230));
            vsWord = UiKit.Chunky(vsMid, "VsWord", 120, BrandColors.Gold, BrandColors.NavyInk, 5);
            vsWord.text = "VS";
            vsRoot.gameObject.SetActive(false);
        }

        void TickVs()
        {
            const float From = 2.8f, To = 5.0f;
            float t = game.Flow == BaseballGame.Phase.Intro ? game.PhaseTime : -1;
            bool on = t >= From && t < To + .25f;
            vsRoot.gameObject.SetActive(on);
            if (!on) return;
            float a = t - From, outK = Mathf.Clamp01((t - To) / .25f);
            vsLeft.Find("TeamFill").GetComponent<Image>().color = game.TeamShirt[0];
            vsRight.Find("TeamFill").GetComponent<Image>().color = game.TeamShirt[1];
            vsAway.text = game.TeamNames[0].ToUpperInvariant(); vsHome.text = game.TeamNames[1].ToUpperInvariant();
            vsAwayTag.text = "VISITORS  ·  " + LineupLine(0); vsHomeTag.text = "HOME  ·  " + LineupLine(1);
            float kl = BaseballHudArt.Back(a / .32f, 1.5f), kr = BaseballHudArt.Back((a - .12f) / .32f, 1.5f);
            vsLeft.anchoredPosition = new Vector2(Mathf.LerpUnclamped(-1900, -360, kl) - 1600 * outK, 170);
            vsRight.anchoredPosition = new Vector2(Mathf.LerpUnclamped(1900, 360, kr) + 1600 * outK, -190);
            float km = BaseballHudArt.Back((a - .3f) / .3f, 2.2f) * (1 - outK);
            vsMid.localScale = Vector3.one * Mathf.Max(0, km);
            vsBurst.rectTransform.localRotation = Quaternion.Euler(0, 0, BaseballHudArt.Now * 30);
            // the speed lines stream
            foreach (var raw in vsRoot.GetComponentsInChildren<RawImage>()) raw.uvRect = new Rect(BaseballHudArt.Now * 1.4f * (raw.transform.parent == vsLeft ? 1 : -1), 0, 2.3f, 1);
        }

        string LineupLine(int team)
        {
            string p = game.Player[team];
            return string.IsNullOrEmpty(p) ? "COMPUTER" : p.ToUpperInvariant();
        }

        // ---------------------------------------------------------------- the cut-in (a super move)
        RectTransform cutRoot, cutBand;
        Image cutFill; RawImage cutLines, cutFace; Text cutTitle, cutTag;
        float cutAt = -9; const float CutTime = 1.15f;
        bool cutFromRight;

        public bool CutInBusy => BaseballHudArt.Now - cutAt < CutTime;

        void BuildCutIn()
        {
            cutRoot = Group(root, "CutIn", C, Vector2.zero, Reference); cutRoot.pivot = C; cutRoot.anchoredPosition = Vector2.zero;
            cutBand = Group(cutRoot, "Band", C, new Vector2(0, 40), new Vector2(2800, 330)); cutBand.pivot = C; cutBand.anchoredPosition = new Vector2(0, 40);
            cutBand.localRotation = Quaternion.Euler(0, 0, -7);
            var shadow = Box(cutBand, "Shadow", BrandColors.Shadow, C, new Vector2(0, -16), new Vector2(2800, 330), false); shadow.rectTransform.pivot = C; shadow.rectTransform.anchoredPosition = new Vector2(0, -16);
            var rim = Box(cutBand, "Rim", BrandColors.White, C, Vector2.zero, new Vector2(2800, 330), false); rim.rectTransform.pivot = C; rim.rectTransform.anchoredPosition = Vector2.zero;
            cutFill = Box(cutBand, "Fill", BrandColors.Royal, C, Vector2.zero, new Vector2(2800, 306), false); cutFill.rectTransform.pivot = C; cutFill.rectTransform.anchoredPosition = Vector2.zero;
            cutLines = new GameObject("Lines", typeof(RectTransform)).AddComponent<RawImage>(); cutLines.transform.SetParent(cutBand, false);
            cutLines.texture = BaseballHudArt.SpeedLines; cutLines.color = new Color(1, 1, 1, .35f); cutLines.raycastTarget = false;
            cutLines.rectTransform.sizeDelta = new Vector2(2800, 306);
            // the face: a window in the band (straight in the band's frame), the portrait camera's picture filling it
            var window = Group(cutBand, "FaceWindow", C, new Vector2(-470, 0), new Vector2(560, 306)); window.pivot = C; window.anchoredPosition = new Vector2(-470, 0);
            window.gameObject.AddComponent<RectMask2D>();
            var frameBack = Box(window, "FaceBack", BrandColors.NavyInk, C, Vector2.zero, new Vector2(560, 306), false); frameBack.rectTransform.pivot = C; frameBack.rectTransform.anchoredPosition = Vector2.zero;
            cutFace = new GameObject("Face", typeof(RectTransform)).AddComponent<RawImage>(); cutFace.transform.SetParent(window, false);
            cutFace.texture = portrait ? portrait.Texture : null; cutFace.raycastTarget = false;
            cutFace.rectTransform.sizeDelta = new Vector2(560, 560f * BaseballPortrait.Height / BaseballPortrait.Width);
            cutFace.rectTransform.localRotation = Quaternion.Euler(0, 0, 7);   // upright on the screen
            cutFace.rectTransform.localScale = Vector3.one * 1.12f;
            var edgeL = Box(cutBand, "FaceEdgeL", BrandColors.White, C, new Vector2(-750, 0), new Vector2(10, 306), false); edgeL.rectTransform.pivot = C; edgeL.rectTransform.anchoredPosition = new Vector2(-750, 0);
            var edgeR = Box(cutBand, "FaceEdgeR", BrandColors.White, C, new Vector2(-190, 0), new Vector2(10, 306), false); edgeR.rectTransform.pivot = C; edgeR.rectTransform.anchoredPosition = new Vector2(-190, 0);
            cutTag = TC(cutBand, "Tag", Display, 34, BrandColors.NavyInk, C, new Vector2(180, 92), new Vector2(560, 50), false);
            var tagBack = Box(cutBand, "TagBack", BrandColors.Gold, C, new Vector2(180, 92), new Vector2(360, 50)); tagBack.rectTransform.pivot = C; tagBack.rectTransform.anchoredPosition = new Vector2(180, 92);
            tagBack.transform.SetSiblingIndex(cutTag.transform.GetSiblingIndex());
            cutTitle = UiKit.Chunky(cutBand, "Title", 132, BrandColors.Gold, BrandColors.NavyInk, 6);
            cutTitle.rectTransform.anchorMin = cutTitle.rectTransform.anchorMax = C; cutTitle.rectTransform.sizeDelta = new Vector2(1300, 170);
            cutTitle.rectTransform.anchoredPosition = new Vector2(330, -30);
            cutRoot.gameObject.SetActive(false);
        }

        /// A super move's cut-in: `hero`'s face, the move's `name` ("ROCKET!") and what it is ("SUPER PITCH"), in `team`'s colour.
        public void CutIn(BaseballHero hero, string name, string what, int team, bool fromRight)
        {
            cutAt = BaseballHudArt.Now; cutFromRight = fromRight;
            cutFill.color = Color.Lerp(game.TeamShirt[Mathf.Clamp(team, 0, 1)], BrandColors.NavyInk, .15f);
            cutTitle.text = name; cutTag.text = what;
            cutFace.enabled = hero;
            if (hero && portrait) portrait.Show(hero, CutTime + .1f, fromRight ? -1 : 1);
        }

        void TickCutIn()
        {
            float a = BaseballHudArt.Now - cutAt;
            bool on = a >= 0 && a < CutTime;
            cutRoot.gameObject.SetActive(on);
            if (!on) return;
            float inK = BaseballHudArt.Out(a / .16f), outK = Mathf.Clamp01((a - (CutTime - .2f)) / .2f);
            float dir = cutFromRight ? 1 : -1;
            cutBand.anchoredPosition = new Vector2(Mathf.Lerp(3000 * dir, 0, inK) - 3000 * dir * outK * outK, 40);
            cutLines.uvRect = new Rect(BaseballHudArt.Now * 2.2f * dir, 0, 5.5f, 1);
            float tp = BaseballHudArt.Back((a - .12f) / .25f, 2.6f);
            cutTitle.rectTransform.localScale = Vector3.one * Mathf.Max(0, tp) * (1 + .03f * Mathf.Sin(BaseballHudArt.Now * 18));
            cutTag.transform.parent.localScale = Vector3.one;
        }
    }
}
