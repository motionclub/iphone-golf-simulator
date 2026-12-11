using GolfArcade.UI;
using MotionClub.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Baseball
{
    /// The baseball TV HUD (PLAN_Baseball.md §6, §12), arcade style in the MotionClub brand, drawn by the game camera so captures
    /// include it:
    ///   * the scoreboard, top left: each team's colour block, its stars and its runs; the inning arrow, the bases on a little
    ///     diamond and the count as lights (B three, S two, O two);
    ///   * the matchup strip, bottom left: the batter's number in his team's colour, his name, the pitch just thrown; it swings in
    ///     with today's line for a new batter (the walk-up);
    ///   * the pitcher's tools (MLB The Show): the pitch list, the strike zone with the target, the meter with the yellow line;
    ///   * big words that drop in letter by letter (HOME RUN! over a turning sunburst, BALL on a slanted ribbon), the cut-in for a
    ///     super move (the hero's face in a band of speed lines with the move's name), the VS card and PLAY BALL! at the opening,
    ///     the letterbox for the cinematic shots (the scoreboard steps aside), the burst at the bat on a square hit;
    ///   * the clutch ring, the charge bar, the line score at a change of sides and at the end.
    public sealed partial class BaseballHud
    {
        static readonly Vector2 Reference = new Vector2(1920, 1080);
        static readonly Vector2 TL = new Vector2(0, 1), BL = new Vector2(0, 0), BR = new Vector2(1, 0), C = new Vector2(.5f, .5f);
        static Font Display => BrandFonts.ExtraBoldItalic(UiKit.Display);
        static Font Number => BrandFonts.ExtraBold(UiKit.Display);
        static Font Label => BrandFonts.SemiBold(UiKit.Ui);
        static Font Body => BrandFonts.Medium(UiKit.Body);
        static Color Navy => new Color(BrandColors.NavyDeep.r, BrandColors.NavyDeep.g, BrandColors.NavyDeep.b, .94f);
        static readonly Color Off = new Color(1, 1, 1, .16f);
        static readonly Color BallGreen = new Color(.36f, .88f, .46f), StrikeYellow = new Color(1f, .80f, .2f), OutRed = new Color(1f, .33f, .30f);

        readonly BaseballGame game;
        readonly Camera cam;
        readonly RectTransform root;
        readonly BaseballPortrait portrait;
        // the scoreboard
        readonly CanvasGroup chrome;
        readonly RectTransform bug;
        readonly Text[] teamName = new Text[2], teamRuns = new Text[2];
        readonly Image[] teamBlock = new Image[2], batMark = new Image[2];
        readonly Image[,] gems = new Image[2, BaseballGame.MaxStars];
        readonly float[] runsPop = { -9, -9 }; readonly int[] runsShown = { -1, -1 };
        readonly Text inning; readonly Image upArrow, downArrow;
        readonly Image[] bases = new Image[3];
        readonly Image[] ballDots = new Image[3], strikeDots = new Image[2], outDots = new Image[2];
        readonly float[] dotPop = new float[7]; readonly bool[] dotOn = new bool[7];
        // the matchup strip
        readonly RectTransform strip;
        readonly Image stripBlock; readonly Text stripNumber, stripName, stripLine, stripTab;
        // the pitcher's tools
        readonly GameObject pitchMenu, meter, zone;
        readonly Image[] pitchBacks = new Image[4];
        readonly Text[] pitchRows = new Text[4]; bool rowsMotion, rowsSet;
        readonly GameObject yellowLine;
        readonly RectTransform meterFill, meterMark, meterRelease, meterOver, targetRing;
        readonly RectTransform[] zoneEdges = new RectTransform[4];
        /// (12-11) The batter's hot (red) and cold (blue) cells, faint inside the zone once they are known (BaseballZones).
        readonly Image[] zoneCells = new Image[9];
        readonly Text gradeText;
        // words and boards
        readonly BaseballHudWord sticker, callout, title;
        readonly Text playLine, subLine, potg;
        readonly GameObject subPlate, finalBoard;
        string shownSticker = "";
        // the arcade layer
        readonly GameObject badgePlate, chargeBar, clutchRing;
        readonly Text badge, clutchLabel;
        readonly RectTransform chargeFill, ringOuter, ringInner;
        readonly Image flash, impact;
        float impactShown = -9;

        Text T(Transform parent, string name, Font f, int size, Color c, TextAnchor a, Vector2 anchor, Vector2 pos, Vector2 box, bool shadow = true)
        {
            var t = UiKit.Label(parent, name, size, a, anchor, anchor, pos, box, f, false);
            t.color = c; t.raycastTarget = false;
            if (shadow) { var s = t.gameObject.AddComponent<Shadow>(); s.effectColor = BrandColors.TextUnderlay; s.effectDistance = new Vector2(0, -Mathf.Max(1, size / 30f)); }
            return t;
        }
        /// Text centred on `pos`.
        Text TC(Transform parent, string name, Font f, int size, Color c, Vector2 anchor, Vector2 pos, Vector2 box, bool shadow = true)
        {
            var t = T(parent, name, f, size, c, TextAnchor.MiddleCenter, anchor, pos, box, shadow);
            t.rectTransform.pivot = C; t.rectTransform.anchoredPosition = pos; return t;
        }
        static Image Box(Transform parent, string name, Color c, Vector2 anchor, Vector2 pos, Vector2 size, bool rounded = true)
        {
            var i = UiKit.Panel(parent, name, c, anchor, anchor, pos, size, rounded); i.raycastTarget = false; return i;
        }
        /// A sprite centred on `pos`.
        static Image Sprite(Transform parent, string name, Sprite s, Color c, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var i = Box(parent, name, c, anchor, pos, size, false); i.sprite = s; i.type = Image.Type.Simple;
            i.rectTransform.pivot = C; i.rectTransform.anchoredPosition = pos; return i;
        }
        static RectTransform Group(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = anchor; r.anchoredPosition = pos; r.sizeDelta = size; return r;
        }

        /// A brand plate: drop shadow, white rim, fill (pivot at `anchor`).
        static Image Plate(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color fill)
        {
            Box(parent, name + "Shadow", BrandColors.Shadow, anchor, pos + new Vector2(0, -9), size);
            Box(parent, name + "Rim", BrandColors.White, anchor, pos, size);
            var inset = new Vector2(anchor.x > .5f ? -5 : anchor.x < .5f ? 5 : 0, anchor.y > .5f ? -5 : anchor.y < .5f ? 5 : 0);
            return Box(parent, name, fill, anchor, pos + inset, size - Vector2.one * 10);
        }

        public BaseballHud(Camera camera, BaseballGame g)
        {
            game = g; cam = camera;
            var go = new GameObject("BaseballHud");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .5f;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = Reference; scaler.matchWidthOrHeight = .5f;
            root = (RectTransform)go.transform;
            portrait = BaseballPortrait.Create(g.transform);

            // ---- the letterbox (under everything else)
            BuildLetterbox();

            // ---- the chrome (the scoreboard and the strip step aside for the cinematic shots)
            var chromeRt = Group(root, "Chrome", BL, Vector2.zero, Vector2.zero); chromeRt.anchorMin = Vector2.zero; chromeRt.anchorMax = Vector2.one;
            chrome = chromeRt.gameObject.AddComponent<CanvasGroup>(); chrome.blocksRaycasts = false;

            // ---- the scoreboard
            bug = Group(chromeRt, "Scoreboard", TL, new Vector2(36, -30), new Vector2(690, 168));
            Plate(bug, "BugPlate", TL, Vector2.zero, new Vector2(690, 168), Navy);
            for (int t = 0; t < 2; t++)
            {
                float y = -16 - t * 70, cy = y - 30;
                batMark[t] = Sprite(bug, "BatMark" + t, UiKit.Circle, BrandColors.Gold, TL, new Vector2(28, cy), new Vector2(14, 14));
                teamBlock[t] = Box(bug, "TeamBlock" + t, g.TeamShirt[t], TL, new Vector2(42, y), new Vector2(140, 60));
                teamName[t] = TC(bug, "Team" + t, Display, 40, BrandColors.White, TL, new Vector2(112, cy), new Vector2(140, 60));
                for (int s = 0; s < BaseballGame.MaxStars; s++)
                    gems[t, s] = Sprite(bug, $"Star{t}_{s}", BaseballHudArt.Star, Off, TL, new Vector2(212 + s * 30, cy), new Vector2(28, 28));
                teamRuns[t] = TC(bug, "Runs" + t, Number, 56, BrandColors.White, TL, new Vector2(346, cy + 2), new Vector2(96, 64));
            }
            Box(bug, "Divider", new Color(1, 1, 1, .18f), TL, new Vector2(400, -18), new Vector2(3, 132), false);
            upArrow = Sprite(bug, "Up", BaseballHudArt.Triangle, BrandColors.Gold, TL, new Vector2(436, -48), new Vector2(24, 20));
            downArrow = Sprite(bug, "Down", BaseballHudArt.Triangle, BrandColors.Gold, TL, new Vector2(436, -120), new Vector2(24, 20)); downArrow.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
            inning = TC(bug, "Inning", Number, 46, BrandColors.White, TL, new Vector2(436, -84), new Vector2(56, 50));
            // the diamond: base paths, then the bases
            var dc = new Vector2(512, -84);
            var pts = new[] { dc + new Vector2(0, -36), dc + new Vector2(36, 0), dc + new Vector2(0, 36), dc + new Vector2(-36, 0) };
            for (int i = 0; i < 4; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % 4];
                var line = Box(bug, "Path" + i, new Color(1, 1, 1, .22f), TL, (a + b) / 2, new Vector2((b - a).magnitude, 3), false);
                line.rectTransform.pivot = C; line.rectTransform.anchoredPosition = (a + b) / 2;
                line.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
            }
            var home = Sprite(bug, "Home", null, new Color(1, 1, 1, .5f), TL, pts[0], new Vector2(14, 14)); home.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            for (int b = 0; b < 3; b++)
            {
                bases[b] = Sprite(bug, "Base" + (b + 1), null, Off, TL, pts[b + 1], new Vector2(26, 26));
                bases[b].rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            }
            // the count lights
            string[] heads = { "B", "S", "O" };
            for (int row = 0; row < 3; row++)
            {
                float y = -40 - row * 44;
                TC(bug, "CountHead" + row, Number, 30, BrandColors.N300, TL, new Vector2(588, y), new Vector2(30, 40), false).text = heads[row];
                var lights = row == 0 ? ballDots : row == 1 ? strikeDots : outDots;
                for (int d = 0; d < lights.Length; d++) lights[d] = Sprite(bug, $"Light{row}_{d}", UiKit.Circle, Off, TL, new Vector2(618 + d * 26, y), new Vector2(20, 20));
            }

            // ---- the matchup strip (bottom left)
            strip = Group(chromeRt, "Matchup", BL, new Vector2(36, 36), new Vector2(700, 118));
            var tab = Box(strip, "Tab", BrandColors.Gold, BL, new Vector2(126, 106), new Vector2(210, 36));
            stripTab = T(tab.transform, "TabText", Display, 24, BrandColors.NavyInk, TextAnchor.MiddleCenter, BL, Vector2.zero, new Vector2(210, 36), false);
            stripTab.text = "AT BAT";
            Plate(strip, "StripPlate", BL, Vector2.zero, new Vector2(700, 118), Navy);
            stripBlock = Box(strip, "StripBlock", g.TeamShirt[0], BL, new Vector2(10, 10), new Vector2(98, 98));
            stripNumber = T(strip, "StripNumber", Display, 60, BrandColors.White, TextAnchor.MiddleCenter, BL, new Vector2(10, 10), new Vector2(98, 98));
            stripName = T(strip, "StripName", Display, 44, BrandColors.White, TextAnchor.MiddleLeft, BL, new Vector2(128, 54), new Vector2(560, 54));
            stripLine = T(strip, "StripLine", Label, 26, BrandColors.N300, TextAnchor.MiddleLeft, BL, new Vector2(130, 16), new Vector2(560, 38), false);
            stripLine.supportRichText = true;

            // ---- the pitch list (bottom right)
            pitchMenu = Group(root, "PitchMenu", BL, Vector2.zero, Reference).gameObject;
            for (int i = 0; i < 4; i++)
            {
                var d = BaseballPitch.Arsenal[i];
                float y = 40 + (3 - i) * 74;
                pitchBacks[i] = Box(pitchMenu.transform, "PitchBack" + i, Navy, BR, new Vector2(-40, y), new Vector2(460, 64));
                Box(pitchMenu.transform, "PitchChip" + i, d.Colour, BR, new Vector2(-410, y + 10), new Vector2(70, 44));
                T(pitchMenu.transform, "PitchShort" + i, Display, 28, BrandColors.NavyInk, TextAnchor.MiddleCenter, BR, new Vector2(-410, y + 10), new Vector2(70, 44), false).text = d.Short;
                var row = T(pitchMenu.transform, "PitchName" + i, Label, 28, BrandColors.White, TextAnchor.MiddleLeft, BR, new Vector2(-56, y + 10), new Vector2(330, 44));
                row.supportRichText = true; pitchRows[i] = row;
            }

            // ---- the meter (right edge)
            var mr = Group(root, "Meter", new Vector2(1, .5f), new Vector2(-60, 150), new Vector2(70, 460)); mr.pivot = new Vector2(1, .5f);
            meter = mr.gameObject;
            Box(mr, "MeterShadow", BrandColors.Shadow, BL, new Vector2(0, -10), new Vector2(70, 460));
            Box(mr, "MeterBorder", BrandColors.White, BL, Vector2.zero, new Vector2(70, 460));
            Box(mr, "MeterWell", BrandColors.NavyInk, BL, new Vector2(5, 5), new Vector2(60, 450));
            meterFill = Box(mr, "MeterFill", BrandColors.Glow, BL, new Vector2(5, 5), new Vector2(60, 0), false).rectTransform;
            meterOver = Box(mr, "MeterOver", BrandColors.Error, BL, new Vector2(5, 455), new Vector2(60, 0), false).rectTransform;
            yellowLine = Box(mr, "YellowLine", BrandColors.Gold, BL, new Vector2(-8, 5 + 450 * LineY - 4), new Vector2(86, 8), false).gameObject;
            Box(mr, "TopLine", BrandColors.White, BL, new Vector2(0, 5 + 450 - 2), new Vector2(70, 4), false);
            meterMark = Box(mr, "MeterMark", BrandColors.White, BL, new Vector2(-14, 0), new Vector2(98, 10), false).rectTransform;
            meterRelease = Box(mr, "MeterRelease", BrandColors.Error, BL, new Vector2(-22, 0), new Vector2(114, 6), false).rectTransform;
            gradeText = T(mr, "Grade", Display, 34, BrandColors.Gold, TextAnchor.MiddleRight, BL, new Vector2(-260, 0), new Vector2(240, 50));

            // ---- the strike zone and the target
            zone = Group(root, "Zone", C, Vector2.zero, Reference).gameObject;
            for (int i = 0; i < 9; i++) { zoneCells[i] = Box(zone.transform, "ZoneCell" + i, Color.clear, C, Vector2.zero, new Vector2(10, 10), false); zoneCells[i].rectTransform.pivot = C; }
            for (int e = 0; e < 4; e++) { zoneEdges[e] = Box(zone.transform, "ZoneEdge" + e, new Color(1, 1, 1, .7f), C, Vector2.zero, new Vector2(4, 4), false).rectTransform; zoneEdges[e].pivot = C; }
            var ring = Sprite(zone.transform, "Target", UiKit.Ring, BrandColors.Gold, C, Vector2.zero, new Vector2(56, 56));
            targetRing = ring.rectTransform;

            // ---- the burst at the bat and the flash
            impact = Sprite(root, "Impact", BaseballHudArt.Sunburst, new Color(1, 1, 1, 0), C, Vector2.zero, new Vector2(700, 700));
            flash = Box(root, "Flash", new Color(1, 1, 1, 0), C, Vector2.zero, Reference * 1.2f, false); flash.rectTransform.pivot = C; flash.rectTransform.anchoredPosition = Vector2.zero;

            // ---- the VS card and the cut-in
            BuildVs();
            BuildCutIn();

            // ---- big words, the play's line, the boards
            sticker = new BaseballHudWord(root, "Sticker", new Vector2(0, 150), 128);
            callout = new BaseballHudWord(root, "Callout", new Vector2(0, 330), 104);
            title = new BaseballHudWord(root, "Title", new Vector2(0, 200), 118);
            playLine = TC(root, "PlayLine", Body, 36, BrandColors.White, new Vector2(.5f, 0), new Vector2(0, 200), new Vector2(1120, 50));
            var sp = Group(root, "Sub", C, new Vector2(0, 92), new Vector2(980, 64)); sp.pivot = C; subPlate = sp.gameObject;
            Plate(sp, "SubPlate", C, Vector2.zero, new Vector2(980, 64), Navy);
            subLine = TC(sp, "SubLine", Label, 32, BrandColors.White, C, Vector2.zero, new Vector2(960, 60), false);
            var fb = Group(root, "Final", C, Vector2.zero, Reference); fb.pivot = C; finalBoard = fb.gameObject;
            Plate(fb, "FinalPlate", C, new Vector2(0, -150), new Vector2(1120, 200), Navy);
            potg = TC(fb, "PlayerOfTheGame", Label, 32, BrandColors.Gold, C, new Vector2(0, -290), new Vector2(1120, 50));

            // ---- the super badge and the charge (over and under the strip)
            badgePlate = Group(chromeRt, "SuperBadge", BL, new Vector2(350, 162), new Vector2(400, 60)).gameObject;
            Plate(badgePlate.transform, "BadgePlate", BL, Vector2.zero, new Vector2(400, 60), new Color(.88f, .30f, .06f, .97f));
            badge = T(badgePlate.transform, "Badge", Display, 30, BrandColors.White, TextAnchor.MiddleCenter, BL, new Vector2(5, 5), new Vector2(390, 50));
            chargeBar = Group(chromeRt, "Charge", BL, new Vector2(36, 12), new Vector2(700, 16)).gameObject;
            Box(chargeBar.transform, "ChargeWell", BrandColors.NavyInk, BL, Vector2.zero, new Vector2(700, 16));
            chargeFill = Box(chargeBar.transform, "ChargeFill", BrandColors.Gold, BL, Vector2.zero, new Vector2(0, 16)).rectTransform;

            // ---- the clutch ring: closes on the fielder; press DIVE / LEAP as it meets the inner ring
            clutchRing = Group(root, "Clutch", C, Vector2.zero, Reference).gameObject;
            ringInner = Sprite(clutchRing.transform, "Inner", UiKit.Ring, BrandColors.White, C, Vector2.zero, new Vector2(110, 110)).rectTransform;
            ringOuter = Sprite(clutchRing.transform, "Outer", UiKit.Ring, BrandColors.Gold, C, Vector2.zero, new Vector2(300, 300)).rectTransform;
            clutchLabel = TC(clutchRing.transform, "ClutchLabel", Display, 72, BrandColors.Gold, C, Vector2.zero, new Vector2(600, 100));
            var cl = clutchLabel.gameObject.AddComponent<Outline>(); cl.effectColor = BrandColors.NavyInk; cl.effectDistance = new Vector2(4, -4);
        }

        /// The yellow line's height on the meter (The Show: near the bottom, after the meter tops out and falls back).
        public const float LineY = .14f;
        /// Where the meter's marker is `t` seconds into the windup: up to the top, then down through the yellow line.
        public static float MeterAt(float t)
        {
            if (t <= BaseballPitch.MeterTop) return Mathf.Clamp01(t / BaseballPitch.MeterTop);
            float fall = (t - BaseballPitch.MeterTop) / (BaseballPitch.Windup - BaseballPitch.MeterTop);
            return Mathf.Max(0, 1 - fall * (1 - LineY));
        }

        public void Update(double now)
        {
            var r = game.Rules; if (r == null) return;
            var flow = game.Flow;
            Scoreboard(r);
            Matchup(r, flow);
            PitcherTools(flow);
            Words(r, flow);
            ArcadeLayer();
            ShowLetterbox();
            TickVs();
            TickCutIn();
        }

        // ---------------------------------------------------------------- the scoreboard
        void Scoreboard(BaseballRules r)
        {
            float now = BaseballHudArt.Now;
            for (int t = 0; t < 2; t++)
            {
                teamName[t].text = game.TeamShort[t]; teamBlock[t].color = game.TeamShirt[t];
                if (runsShown[t] != r.Runs[t]) { if (runsShown[t] >= 0) runsPop[t] = now; runsShown[t] = r.Runs[t]; teamRuns[t].text = r.Runs[t].ToString(); }
                float pa = now - runsPop[t];
                teamRuns[t].rectTransform.localScale = Vector3.one * (pa < .45f ? 1 + .6f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(pa / .45f)) : 1);
                teamRuns[t].color = pa < 1.2f ? BrandColors.Gold : BrandColors.White;
                bool up = r.Batting == t;
                batMark[t].enabled = up;
                if (up) batMark[t].rectTransform.localScale = Vector3.one * (1 + .15f * Mathf.Sin(now * 5));
                float stars = game.Stars[t];
                for (int s = 0; s < BaseballGame.MaxStars; s++)
                {
                    float fill = Mathf.Clamp01(stars - s);
                    gems[t, s].color = fill >= 1 ? BrandColors.Gold : Color.Lerp(Off, new Color(1f, .85f, .4f, .55f), fill);
                    float pulse = fill >= 1 && game.CanSuper(t) ? 1 + .1f * Mathf.Sin(now * 6 + s) : .85f + .15f * fill;
                    gems[t, s].rectTransform.localScale = Vector3.one * pulse;
                    gems[t, s].rectTransform.localRotation = Quaternion.Euler(0, 0, fill >= 1 ? Mathf.Sin(now * 2 + s) * 8 : 0);
                }
            }
            upArrow.color = r.Top ? BrandColors.Gold : Off; downArrow.color = r.Top ? Off : BrandColors.Gold;
            inning.text = r.Inning.ToString();
            for (int b = 0; b < 3; b++) bases[b].color = r.On(b + 1) ? BrandColors.Gold : Off;
            Light(0, ballDots, r.BallsCount, BallGreen);
            Light(3, strikeDots, r.StrikesCount, StrikeYellow);
            Light(5, outDots, r.Outs, OutRed);
        }

        void Light(int first, Image[] dots, int count, Color on)
        {
            for (int d = 0; d < dots.Length; d++)
            {
                bool lit = d < count;
                if (lit && !dotOn[first + d]) dotPop[first + d] = BaseballHudArt.Now;
                dotOn[first + d] = lit;
                dots[d].color = lit ? on : Off;
                float a = BaseballHudArt.Now - dotPop[first + d];
                dots[d].rectTransform.localScale = Vector3.one * (lit && a < .3f ? BaseballHudArt.Back(a / .3f, 3) * (1 + .3f * (1 - a / .3f)) : 1);
            }
        }

        // ---------------------------------------------------------------- the matchup strip
        float stripIn = -9; int stripKey = -1;
        void Matchup(BaseballRules r, BaseballGame.Phase flow)
        {
            int team = r.Batting, slot = r.Batter[team];
            var member = game.Lineup[team][slot];
            int key = team * 16 + slot;
            bool walk = flow == BaseballGame.Phase.PrePitch && game.WalkUp && game.PhaseTime < BaseballGame.WalkUpTime + .4f;
            if (key != stripKey) { stripKey = key; stripIn = BaseballHudArt.Now; }
            stripBlock.color = game.TeamShirt[team];
            stripNumber.text = (slot + 1).ToString();
            stripName.text = member.Name.ToUpperInvariant();
            bool pitched = flow == BaseballGame.Phase.Pitch || flow == BaseballGame.Phase.Play || flow == BaseballGame.Phase.Result;
            if (walk) stripLine.text = $"{game.TeamNames[team].ToUpperInvariant()}  ·  {game.GameLine(team, slot)}";
            else if (pitched && game.LastPitch.mph > 0)
                stripLine.text = $"<color=#F5C542>{game.LastPitch.mph:0} MPH</color>  {BaseballPitch.Of(game.LastPitch.Type).Name.ToUpperInvariant()}{(game.LastPitch.super ? "  ·  " + BaseballPitch.SuperName(game.LastPitch.Type) : "")}";
            else stripLine.text = $"{game.TeamNames[r.Fielding].ToUpperInvariant()} PITCHING  ·  {game.GameLine(team, slot)}";
            // swings in from the left (and bigger) for a new batter
            float k = BaseballHudArt.Back((BaseballHudArt.Now - stripIn) / .35f, 1.6f);
            strip.anchoredPosition = new Vector2(Mathf.LerpUnclamped(-760, 36, k), 36);
            float big = walk ? 1.12f : 1;
            strip.localScale = Vector3.one * Mathf.Lerp(strip.localScale.x, big, 1 - Mathf.Exp(-BaseballHudArt.Dt * 8));
            stripTab.text = walk ? "NOW BATTING" : "AT BAT";
        }

        // ---------------------------------------------------------------- the pitcher's tools
        void PitcherTools(BaseballGame.Phase flow)
        {
            pitchMenu.SetActive(game.PitchMenuShown);
            // motion play: each pitch's row teaches its throw, and lights up once the throw has made it
            bool motionPitch = game.MotionPitching;
            if (!rowsSet || rowsMotion != motionPitch)
            {
                rowsSet = true; rowsMotion = motionPitch;
                for (int i = 0; i < 4; i++)
                {
                    var d = BaseballPitch.Arsenal[i];
                    pitchRows[i].text = motionPitch ? $"<size=26>{d.Name}</size>\n<size=21><color=#C9D3EA>{BaseballPitch.Motion((PitchType)i)}</color></size>"
                                                    : $"{d.Name}  <size=22><color=#B7C2DC>{d.MinMph:0}–{d.MaxMph:0}</color></size>";
                    pitchRows[i].verticalOverflow = VerticalWrapMode.Overflow; pitchRows[i].lineSpacing = motionPitch ? .85f : 1;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                // (12-10) a pitch tapped on the phone lights up straight away, as Wii Sports' held buttons do
                bool on = (int)game.Selected == i && (!motionPitch || game.MeterThrown || game.PickedPitch == i);
                pitchBacks[i].color = on ? new Color(BrandColors.Royal.r, BrandColors.Royal.g, BrandColors.Royal.b, .97f) : new Color(BrandColors.NavyDeep.r, BrandColors.NavyDeep.g, BrandColors.NavyDeep.b, .82f);
                pitchBacks[i].rectTransform.localScale = Vector3.one * (on ? 1.04f : 1);
            }
            float mt = game.MeterNow;
            bool meterOn = game.HumanPitching && (flow == BaseballGame.Phase.Windup || (flow == BaseballGame.Phase.Pitch && mt >= 0));
            meter.SetActive(meterOn);
            yellowLine.SetActive(!motionPitch);
            meterMark.gameObject.SetActive(!motionPitch);
            if (meterOn && motionPitch)
            {
                // motion play: the meter is the arm's speed, live, held at the throw's; THROW! once the pitcher is set at the top
                bool thrown = game.MeterThrown;
                float fill = Mathf.Clamp01(thrown ? game.MeterEffort / 1.25f : game.ArmSpeed / 1.25f);
                meterFill.sizeDelta = new Vector2(60, 450 * fill);
                meterOver.sizeDelta = new Vector2(60, thrown ? 60 * Mathf.Clamp01((game.MeterEffort - 1) * 4) : 0);
                meterRelease.gameObject.SetActive(thrown);
                meterRelease.anchoredPosition = new Vector2(-22, 5 + 450 * fill - 3);
                gradeText.text = flow == BaseballGame.Phase.Pitch ? GradeWord(game.LastPitch.Grade) : game.SetAtTop ? "THROW!" : "";
                gradeText.rectTransform.anchoredPosition = new Vector2(-260, 5 + 450 * fill - 22);
            }
            else if (meterOn)
            {
                float m = MeterAt(Mathf.Max(0, flow == BaseballGame.Phase.Windup ? mt : BaseballPitch.Windup + .3f));
                meterMark.anchoredPosition = new Vector2(-14, 5 + 450 * m - 5);
                meterFill.sizeDelta = new Vector2(60, 450 * (flow == BaseballGame.Phase.Windup ? Mathf.Clamp01(mt / BaseballPitch.MeterTop) : 1));
                bool thrown = game.MeterThrown;
                meterRelease.gameObject.SetActive(thrown && mt >= 0);
                if (thrown && mt >= 0)
                {
                    float rel = MeterAt(mt - game.DisplayLatency);
                    meterRelease.anchoredPosition = new Vector2(-22, 5 + 450 * rel - 3);
                    meterOver.sizeDelta = new Vector2(60, 60 * Mathf.Clamp01((game.MeterEffort - 1) * 4));
                }
                else meterOver.sizeDelta = new Vector2(60, 0);
                gradeText.text = flow == BaseballGame.Phase.Pitch ? GradeWord(game.LastPitch.Grade) : "";
                gradeText.rectTransform.anchoredPosition = new Vector2(-260, meterRelease.anchoredPosition.y - 22);
            }
            bool zoneOn = (game.ShowsTarget && (flow == BaseballGame.Phase.PrePitch || flow == BaseballGame.Phase.Windup)) || (game.BatterView && flow == BaseballGame.Phase.Pitch);
            zone.SetActive(zoneOn && !game.Cinematic);
            if (zone.activeSelf) DrawZone();
        }

        // ---------------------------------------------------------------- words and boards
        void Words(BaseballRules r, BaseballGame.Phase flow)
        {
            float pt = game.PhaseTime;
            bool board = flow == BaseballGame.Phase.Switch || flow == BaseballGame.Phase.GameOver;
            bool intro = flow == BaseballGame.Phase.Intro;
            // the sticker: the call or the play (big moments burst, the rest ride a ribbon)
            string s = board || intro ? "" : game.Sticker;
            if (s != shownSticker)
            {
                shownSticker = s;
                if (s.Length == 0) sticker.Hide();
                else sticker.Set(s, StickerColour(s), BigMoment(s) ? BaseballHudWord.Style.Burst : BaseballHudWord.Style.Ribbon);
            }
            sticker.Root.anchoredPosition = new Vector2(0, game.Cinematic ? 300 : 150);   // over the faces on a close shot
            sticker.Tick();
            // the callout (ROCKET!, SUPER SWING!, WHAT A CATCH!): pops, holds 1.4 s (a cut-in says it instead)
            float age = BaseballHudArt.Now - game.CalloutAt;
            if (age < 1.4f && game.Callout.Length > 0 && !CutInBusy) { if (callout.Text != game.Callout) callout.Set(game.Callout, new Color(1f, .55f, .12f), BaseballHudWord.Style.Burst); }
            else callout.Hide();
            callout.Tick();
            // the title: PLAY BALL!, TOP 2, the winners
            string ttl = "", sub = ""; Color tc = BrandColors.Gold; var ts = BaseballHudWord.Style.Ribbon;
            if (intro && pt > 5.0f) { ttl = "PLAY BALL!"; ts = BaseballHudWord.Style.Burst; sub = $"{game.TeamNames[0]} at {game.TeamNames[1]}  ·  {r.Innings} innings"; }
            else if (flow == BaseballGame.Phase.Switch && pt > .25f) { ttl = (r.Top ? "TOP " : "BOTTOM ") + r.Inning; tc = BrandColors.White; sub = $"{game.TeamNames[r.Batting]} batting  ·  {game.TeamNames[0]} {r.Runs[0]}, {game.TeamNames[1]} {r.Runs[1]}"; }
            else if (flow == BaseballGame.Phase.GameOver) { ttl = game.Sticker; ts = BaseballHudWord.Style.Burst; sub = $"{game.TeamNames[0]} {r.Runs[0]}  ·  {game.TeamNames[1]} {r.Runs[1]}"; }
            if (ttl.Length > 0) title.Set(ttl, tc, ts); else title.Hide();
            title.Tick();
            subPlate.SetActive(sub.Length > 0);
            subLine.text = sub;
            // the end: after a few seconds the boards make way (up and down) for the winners on the mound
            float away = flow == BaseballGame.Phase.GameOver ? Mathf.SmoothStep(0, 1, (pt - 3.5f) / .6f) : 0;
            title.Root.anchoredPosition = new Vector2(0, 200 + 230 * away);
            ((RectTransform)subPlate.transform).anchoredPosition = new Vector2(0, 80 + 230 * away);
            finalBoard.SetActive(board);
            if (board) FillLineScore();
            ((RectTransform)finalBoard.transform).anchoredPosition = new Vector2(0, -190 * away);
            potg.text = flow == BaseballGame.Phase.GameOver ? game.PlayerOfTheGame : "";
            playLine.text = !intro && !board && flow == BaseballGame.Phase.Result ? game.PlayText : "";
        }

        static bool BigMoment(string s) =>
            s.Contains("HOME RUN") || s.Contains("GRAND SLAM") || s.Contains("WALK-OFF") || s.Contains("STRIKEOUT") || s.Contains("CALLED THIRD") ||
            s.Contains("DOUBLE PLAY") || s.Contains("TRIPLE") || s.Contains("ROBBED") || s.Contains("CATCH") || s.Contains("WIN");

        // ---------------------------------------------------------------- the arcade layer
        void ArcadeLayer()
        {
            var flow = game.Flow;
            bool live = flow == BaseballGame.Phase.PrePitch || flow == BaseballGame.Phase.Windup || flow == BaseballGame.Phase.Pitch;
            string b = game.Chase == BaseballGame.ChaseState.Running ? "CATCH IT!" : !live ? "" : game.BatterSuper ? "SUPER SWING READY" : game.HumanPitching && game.SuperArmed ? (game.MotionPitching && !game.MeterThrown ? "SUPER PITCH" : BaseballPitch.SuperName(game.Selected)) + " READY" : "";
            badgePlate.SetActive(b.Length > 0);
            if (b.Length > 0) { badge.text = b; badgePlate.transform.localScale = Vector3.one * (1 + .04f * Mathf.Sin(BaseballHudArt.Now * 8)); }
            bool charging = game.HumanBatting && game.Charge > 0 && live;
            chargeBar.SetActive(charging);
            if (charging) { chargeFill.sizeDelta = new Vector2(700 * game.Charge, 16); chargeFill.GetComponent<Image>().color = game.Charge >= 1 ? (Mathf.Repeat(BaseballHudArt.Now * 6, 1) < .5f ? BrandColors.White : BrandColors.Gold) : BrandColors.Gold; }
            // the clutch ring (this player's dive)
            string prompt = game.ClutchPrompt;
            var spot = game.ClutchSpot;
            clutchRing.SetActive(prompt.Length > 0 && spot.HasValue);
            if (clutchRing.activeSelf)
            {
                var sp = cam.WorldToScreenPoint(spot.Value + Vector3.up * .5f);
                if (sp.z > 0)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)clutchRing.transform, sp, cam, out var at);
                    ringInner.anchoredPosition = ringOuter.anchoredPosition = at;
                    ringOuter.sizeDelta = Vector2.one * Mathf.Lerp(110, 360, game.ClutchRing);
                    clutchLabel.rectTransform.anchoredPosition = at + new Vector2(0, 230);
                    clutchLabel.text = prompt == "leap" ? "LEAP!" : prompt == "throw" ? "THROW!" : "DIVE!";
                    clutchLabel.rectTransform.localScale = Vector3.one * (1 + .08f * Mathf.Sin(BaseballHudArt.Now * 14));
                }
            }
            // the burst at the bat and a short flash on a square hit
            float f = BaseballHudArt.Now - game.FlashAt;
            if (f >= 0 && f < .5f && impactShown != game.FlashAt)
            {
                impactShown = game.FlashAt;
                var sp = cam.WorldToScreenPoint(game.ImpactAt);
                if (sp.z > 0 && RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, cam, out var at)) impact.rectTransform.anchoredPosition = at;
                else impact.rectTransform.anchoredPosition = Vector2.zero;
            }
            float ia = BaseballHudArt.Now - impactShown;
            impact.color = new Color(1, .97f, .8f, ia >= 0 && ia < .32f ? (1 - ia / .32f) * .9f : 0);
            impact.rectTransform.localScale = Vector3.one * (.25f + 1.6f * BaseballHudArt.Out(ia / .32f));
            impact.rectTransform.localRotation = Quaternion.Euler(0, 0, ia * 90);
            flash.color = new Color(1, 1, 1, f >= 0 && f < .09f ? (1 - f / .09f) * .3f : 0);
        }

        // ---------------------------------------------------------------- the line score: a grid of cells (team, each inning, R, H)
        Text[,] cells; int cellCols;
        void FillLineScore()
        {
            var r = game.Rules;
            int n = Mathf.Max(r.Innings, r.Line[0].Count), cols = n + 3;
            if (cells == null || cellCols != cols)
            {
                if (cells != null) foreach (var c in cells) if (c) Object.Destroy(c.gameObject);
                cells = new Text[3, cols]; cellCols = cols;
                float w = 1040f / (cols + 1.5f);
                for (int row = 0; row < 3; row++)
                    for (int col = 0; col < cols; col++)
                    {
                        float x = -520 + (col == 0 ? 0 : (col + 1.5f) * w) + (col == 0 ? 1.25f * w : w * .5f);
                        float y = -90 - row * 54;
                        var t = T(finalBoard.transform, $"Cell{row}_{col}", row == 0 ? Label : Number, row == 0 ? 26 : 38, row == 0 ? BrandColors.N300 : BrandColors.White,
                            col == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, C, new Vector2(x, y), new Vector2(col == 0 ? 2.5f * w : w, 50), row > 0);
                        cells[row, col] = t;
                    }
            }
            cells[0, 0].text = "";
            for (int i = 0; i < n; i++) cells[0, i + 1].text = (i + 1).ToString();
            cells[0, n + 1].text = "R"; cells[0, n + 2].text = "H";
            for (int t = 0; t < 2; t++)
            {
                cells[t + 1, 0].text = game.TeamNames[t].ToUpperInvariant();
                cells[t + 1, 0].color = Color.Lerp(game.TeamShirt[t], Color.white, .6f);
                for (int i = 0; i < n; i++)
                    cells[t + 1, i + 1].text = t == 1 && r.Over && r.Top && i == r.Line[1].Count - 1 ? "X" : i < r.Line[t].Count && (t == 0 || i < r.Line[1].Count - 1 || !r.Top || r.Over) ? r.Line[t][i].ToString() : "";
                cells[t + 1, n + 1].text = r.Runs[t].ToString(); cells[t + 1, n + 2].text = r.Hits[t].ToString();
                cells[t + 1, n + 1].color = BrandColors.Gold;
            }
        }

        static string GradeWord(ReleaseGrade g) => g switch { ReleaseGrade.Perfect => "PERFECT!", ReleaseGrade.Good => "GOOD", ReleaseGrade.Ok => "OK", _ => "MISSED" };

        static Color StickerColour(string s)
        {
            if (s.Contains("HOME RUN") || s.Contains("GRAND SLAM") || s.Contains("WALK-OFF") || s.Contains("CATCH") || s.Contains("ROBBED")) return BrandColors.Gold;
            if (s.Contains("STRIKE") || s.Contains("OUT") || s.Contains("DOUBLE PLAY") || s.Contains("MISS")) return OutRed;
            if (s.Contains("SINGLE") || s.Contains("DOUBLE") || s.Contains("TRIPLE") || s.Contains("WALK")) return BallGreen;
            return BrandColors.White;
        }

        /// The line score: inning by inning, then R and H.
        public static string LineScore(BaseballGame g)
        {
            var r = g.Rules; int n = Mathf.Max(r.Innings, r.Line[0].Count);
            var sb = new System.Text.StringBuilder("        ");
            for (int i = 1; i <= n; i++) sb.Append(i.ToString().PadLeft(4));
            sb.Append("      R   H\n");
            for (int t = 0; t < 2; t++)
            {
                sb.Append(g.TeamShort[t].PadRight(8));
                // the home team's unplayed last half (they already led) is an X
                for (int i = 0; i < n; i++) sb.Append((t == 1 && r.Over && r.Top && i == r.Line[1].Count - 1 ? "X" : i < r.Line[t].Count ? r.Line[t][i].ToString() : "-").PadLeft(4));
                sb.Append($"   {r.Runs[t],3} {r.Hits[t],3}");
                if (t == 0) sb.Append('\n');
            }
            return sb.ToString();
        }

        void DrawZone()
        {
            float hw = Diamond.PlateHalfWidth + BaseballFlight.Radius;
            var a = Screen(new Vector3(-hw, Diamond.ZoneBottom, Diamond.JudgeZ)); var b = Screen(new Vector3(hw, Diamond.ZoneBottom, Diamond.JudgeZ));
            var c = Screen(new Vector3(hw, Diamond.ZoneTop, Diamond.JudgeZ)); var d = Screen(new Vector3(-hw, Diamond.ZoneTop, Diamond.JudgeZ));
            Edge(zoneEdges[0], a, b); Edge(zoneEdges[1], b, c); Edge(zoneEdges[2], c, d); Edge(zoneEdges[3], d, a);
            var zones = game.ZonesKnown ? game.BatterZones : null;
            for (int i = 0; i < 9; i++)
            {
                int z = zones != null ? zones[i] : 0;
                zoneCells[i].color = z == BaseballZones.Hot ? new Color(1f, .22f, .16f, .55f) : z == BaseballZones.Cold ? new Color(.25f, .55f, 1f, .5f) : Color.clear;
                if (z == 0) continue;
                // the cell's corners on the plate's plane (row by row from the top, across from the catcher's left)
                int row = i / 3, col = i % 3;
                float x0 = -hw + 2 * hw * col / 3f, x1 = -hw + 2 * hw * (col + 1) / 3f;
                float y1 = Diamond.ZoneTop - (Diamond.ZoneTop - Diamond.ZoneBottom) * row / 3f, y0 = Diamond.ZoneTop - (Diamond.ZoneTop - Diamond.ZoneBottom) * (row + 1) / 3f;
                var p0 = Screen(new Vector3(x0, y0, Diamond.JudgeZ)); var p1 = Screen(new Vector3(x1, y1, Diamond.JudgeZ));
                zoneCells[i].rectTransform.anchoredPosition = (p0 + p1) / 2;
                zoneCells[i].rectTransform.sizeDelta = new Vector2(Mathf.Abs(p1.x - p0.x), Mathf.Abs(p1.y - p0.y));
            }
            targetRing.gameObject.SetActive(game.ShowsTarget);
            if (game.ShowsTarget)
            {
                var t = Screen(game.Target);
                targetRing.anchoredPosition = t;
                float px = (Screen(game.Target + Vector3.right * .05f) - t).magnitude;
                targetRing.sizeDelta = Vector2.one * Mathf.Clamp(px * 2.4f, 26, 120);
                targetRing.GetComponent<Image>().color = game.MotionPitching && !game.MeterThrown ? BrandColors.Gold : BaseballPitch.Of(game.Selected).Colour;
            }
        }

        Vector2 Screen(Vector3 world)
        {
            var sp = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)zone.transform, sp, cam, out var local);
            return local;
        }

        static void Edge(RectTransform e, Vector2 a, Vector2 b)
        {
            e.anchoredPosition = (a + b) / 2;
            e.sizeDelta = new Vector2((b - a).magnitude + 4, 4);
            e.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
        }
    }
}
