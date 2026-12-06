using System;
using System.Collections.Generic;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Hub.Menu
{
    /// LEADERBOARDS — SUNLIT CLUBHOUSE TOURNAMENT SLIP (SEASONS 12-05 redesign, proof: 5_tv_leaderboards_screen.jpg).
    /// PLAY → Daily Challenges → LEADERBOARDS. Left: clean navigation rail over the plaza. Right: floating warm-ivory
    /// Tournament Slip with a deep championship-navy header band, Friends/World/Around me switcher, crisp sunlit rows
    /// featuring compact enamel level pins, calling-card swatches, gold-highlighted local player row, and W/L form pips.
    public sealed partial class MenuHud
    {
        public const string Boards = "boards";
        const int BoardsRows = 10;
        const float BoardsRowH = 60, BoardsPanelW = 736;

        static readonly Color SlipPaper = new Color(1f, 0.992f, 0.973f, 0.98f);         // #FFFDF8
        static readonly Color SlipRowMe = new Color(1f, 0.969f, 0.863f, 1f);            // #FFF7DC
        static readonly Color SlipRule  = new Color(0.867f, 0.827f, 0.749f, 1f);        // #DDD3BF
        static readonly Color SlipMuted = new Color(0.32f, 0.38f, 0.49f, 1f);           // slate ink

        [Serializable] sealed class BoardsTab { public string id, title; }
        [Serializable]
        sealed class BoardsRow
        {
            public string a, b, c, d;
            public bool me;
            public int level, stars, tier;
            public string banner, tag, form;
            public bool crown, trophy;
        }
        [Serializable]
        sealed class BoardsState
        {
            public string tab, scope, scopeText, boardText, title, sub, note, state;
            public int boardCount;
            public BoardsTab[] tabs; public BoardsRow[] rows;
        }

        sealed class BoardRowView
        {
            public RectTransform box, badgeRoot, nameBox;
            public Image bg, outline, goldRail;
            public RawImage swatch, badgePlate;
            public Text a, b, c, d, badgeNum;
        }

        BoardsState boards;
        readonly List<(string id, MenuItem item)> boardsTabs = new List<(string, MenuItem)>();
        MenuItem boardsScope, boardsNext;
        Text boardsTitle, boardsSub, boardsNote;
        readonly List<(string id, Image bg, Text label)> boardsScopePills = new List<(string, Image, Text)>();
        readonly List<BoardRowView> boardsRows = new List<BoardRowView>();

        static readonly (string id, string title)[] BoardsTabList =
        {
            ("daily", "DAILY"), ("weekly", "WEEKLY XP"), ("season", "SEASON 0"), ("alltime", "ALL-TIME"), ("sport", "SPORT RECORDS"),
            ("records", "FRIEND RECORDS"), ("rivals", "RIVALS"),
        };

        /// The phone's description of the Leaderboards screen.
        public void SetBoards(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            BoardsState b;
            try { b = JsonUtility.FromJson<BoardsState>(json); } catch { return; }
            if (b == null) return;
            boards = b;
            PaintBoards();
        }

        void BuildBoards(RectTransform r)
        {
            Heading(r, "Leaderboards", 760);
            var group = new List<MenuItem>(); float y = ListTop - 20;
            boardsTabs.Clear();
            foreach (var (id, title) in BoardsTabList)
            {
                string tab = id;
                y += WordItem(r, "boards-" + id, title, title, null, Left, y, 40, () => Send("menuBoardTab", tab), group);
                boardsTabs.Add((id, group[group.Count - 1]));
            }
            y += 18;
            y += WordItem(r, "boards-scope", "FRIENDS", "Friends, World or Around me", "Select: World · Around me", Left, y, 40, () => Send("menuBoardScope", ""), group) + 4;
            boardsScope = group[group.Count - 1];
            WordItem(r, "boards-next", "NEXT BOARD", "Next board", "Daily XP · today", Left, y, 40, () => Send("menuBoardNext", ""), group);
            boardsNext = group[group.Count - 1];

            // Floating Sunlit Warm-Ivory Tournament Slip right of the hero (matches proof 5_tv_leaderboards_screen.jpg)
            float panelX = 1920 - 60 - BoardsPanelW;
            float panelH = 126 + BoardsRows * BoardsRowH + 22;
            var panel = BrandUi.Box(r, "Board", panelX, PreviewSetupY - 48, BoardsPanelW, panelH);
            BrandUi.DropShadow(panel, 18);

            var clip = BrandUi.Fill(panel, "Clip");
            var paper = clip.gameObject.AddComponent<Image>();
            paper.color = SlipPaper; paper.raycastTarget = false; BrandUi.Round(paper, 18);
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = true;

            // Championship navy header band
            var header = BrandUi.Box(clip, "Header", 0, 0, BoardsPanelW, 104);
            BrandUi.Layer(header, "Fill", BrandColors.NavyInk);
            var goldRule = BrandUi.Box(header, "GoldRule", 0, 100, BoardsPanelW, 4).gameObject.AddComponent<Image>();
            goldRule.color = BrandColors.Gold; goldRule.raycastTarget = false;

            boardsTitle = BrandUi.Word(BrandUi.Box(header, "Title", 26, 16, BoardsPanelW - 300, 44), "Text", "", BrandUi.ExtraBoldItalic, 36, BrandColors.White);
            boardsSub = BrandUi.Word(BrandUi.Box(header, "Sub", 26, 62, BoardsPanelW - 56, 28), "Text", "", BrandUi.SemiBold, 19, BrandColors.Gold);

            // Scope pills top-right inside navy header
            boardsScopePills.Clear();
            var pillWrap = BrandUi.Box(header, "ScopePills", BoardsPanelW - 274, 20, 250, 36);
            BrandUi.Layer(pillWrap, "PillTrack", new Color(1f, 1f, 1f, 0.10f), 0, 9);
            var scopeSpec = new (string id, string lbl, float x, float w)[]
            {
                ("friends", "Friends", 3, 76), ("world", "World", 81, 68), ("around", "Around me", 151, 96)
            };
            foreach (var (sid, slbl, sx, sw) in scopeSpec)
            {
                var pbox = BrandUi.Box(pillWrap, "Scope-" + sid, sx, 3, sw, 30);
                var pbg = BrandUi.Layer(pbox, "Bg", Color.clear, 0, 7);
                var ptxt = BrandUi.Label(pbox, "Lbl", slbl, BrandUi.SemiBold, 15, BrandColors.N300, TextAnchor.MiddleCenter);
                ptxt.resizeTextForBestFit = false;
                foreach (var sh in ptxt.GetComponents<Shadow>()) sh.enabled = false;
                boardsScopePills.Add((sid, pbg, ptxt));
            }

            // Clean outer navy hairline around slip
            var slipRim = BrandUi.Layer(panel, "Rim", BrandColors.NavyInk, 0, 18, BrandUi.Ring);
            slipRim.raycastTarget = false;

            boardsRows.Clear();
            float rowW = BoardsPanelW - 44;
            float rowH = BoardsRowH - 8;
            for (int i = 0; i < BoardsRows; i++)
            {
                var box = BrandUi.Box(clip, "Row " + i, 22, 118 + i * BoardsRowH, rowW, rowH);
                var bg = BrandUi.Layer(box, "Bg", SlipPaper, 0, 10);
                var outline = BrandUi.Layer(box, "Border", SlipRule, 0, 10, BrandUi.Ring);
                var rail = BrandUi.Box(box, "GoldRail", 0, 4, 5, rowH - 8).gameObject.AddComponent<Image>();
                rail.color = BrandColors.Gold; rail.raycastTarget = false; rail.gameObject.SetActive(false);

                var a = BrandUi.Label(BrandUi.Box(box, "A", 12, 0, 52, rowH), "Text", "", BrandUi.ExtraBoldItalic, 20, SlipMuted, TextAnchor.MiddleCenter);
                a.resizeTextForBestFit = false; foreach (var s in a.GetComponents<Shadow>()) s.enabled = false;

                var (badgeRoot, badgePlate, badgeNum) = BuildFlairMiniBadge(box, 68, (rowH - 36) / 2f, 36);

                var nameBox = BrandUi.Box(box, "B", 114, 4, 310, 26);
                var b = BrandUi.Label(nameBox, "Text", "", BrandUi.SemiBold, 22, BrandColors.NavyInk, TextAnchor.MiddleLeft);
                foreach (var s in b.GetComponents<Shadow>()) s.enabled = false;

                var c = BrandUi.Label(BrandUi.Box(box, "C", 114, 28, 320, 20), "Text", "", BrandUi.Medium, 15, SlipMuted, TextAnchor.MiddleLeft);
                foreach (var s in c.GetComponents<Shadow>()) s.enabled = false;

                // Crisp calling-card art swatch on the right before score (matches proof 5_tv_leaderboards_screen.jpg)
                var swBox = BrandUi.Box(box, "Swatch", rowW - 266, (rowH - 30) / 2f, 96, 30);
                var swBg = swBox.gameObject.AddComponent<Image>(); swBg.color = BrandColors.NavyInk; swBg.raycastTarget = false; BrandUi.Round(swBg, 7);
                swBox.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                var swatch = BrandUi.Fill(swBox, "Img").gameObject.AddComponent<RawImage>();
                swatch.raycastTarget = false; swatch.gameObject.SetActive(false);

                var d = BrandUi.Label(BrandUi.Box(box, "D", rowW - 162, 0, 148, rowH), "Text", "", BrandUi.ExtraBoldItalic, 24, BrandColors.NavyInk, TextAnchor.MiddleRight);
                d.resizeTextForBestFit = false; foreach (var s in d.GetComponents<Shadow>()) s.enabled = false;

                boardsRows.Add(new BoardRowView
                {
                    box = box, bg = bg, outline = outline, goldRail = rail,
                    badgeRoot = badgeRoot, badgePlate = badgePlate, badgeNum = badgeNum,
                    nameBox = nameBox, swatch = swatch, a = a, b = b, c = c, d = d
                });
            }
            boardsNote = BrandUi.Label(BrandUi.Box(clip, "Note", 28, 134, BoardsPanelW - 56, 120), "Text", "", BrandUi.MediumItalic, 24, SlipMuted, TextAnchor.UpperLeft);
            foreach (var s in boardsNote.GetComponents<Shadow>()) s.enabled = false;
        }

        void PaintBoards()
        {
            if (boardsTitle == null) return;
            var b = boards;
            string tab = b?.tab ?? "daily";
            foreach (var (id, item) in boardsTabs)
                if (item.view is Word w) { bool on = id == tab; if (w.picked != on) { w.picked = on; w.Paint(); } }
            bool listed = tab != "records" && tab != "rivals";
            boardsScope.hit.gameObject.SetActive(listed);
            boardsNext.hit.gameObject.SetActive(listed && b != null && b.boardCount > 1);
            if (b != null && boardsScope.view is Word sw)
            {
                string label = (b.scopeText ?? "Friends").ToUpperInvariant();
                string next = b.scope == "friends" ? "World · Around me" : b.scope == "world" ? "Around me · Friends" : "Friends · World";
                if (sw.label.text != label) { sw.label.text = label; FitWord(boardsScope); sw.Paint(); }
                SetSub(boardsScope, "Select: " + next);
            }
            if (b != null) SetSub(boardsNext, b.boardText ?? "");

            string scopeId = b?.scope ?? "friends";
            foreach (var (sid, pbg, ptxt) in boardsScopePills)
            {
                pbg.transform.parent.parent.gameObject.SetActive(listed);
                bool on = sid == scopeId;
                pbg.color = on ? SlipPaper : Color.clear;
                ptxt.color = on ? BrandColors.NavyInk : BrandColors.N300;
            }

            boardsTitle.text = b?.title ?? "Leaderboards";
            boardsSub.text = b?.sub ?? "";
            var rows = b?.rows ?? new BoardsRow[0];
            float rowH = BoardsRowH - 8;
            for (int i = 0; i < boardsRows.Count; i++)
            {
                var rv = boardsRows[i];
                bool on = i < rows.Length; rv.box.gameObject.SetActive(on);
                if (!on) continue;
                var e = rows[i];

                rv.bg.color = e.me ? SlipRowMe : SlipPaper;
                rv.outline.color = e.me ? BrandColors.Gold : SlipRule;
                rv.goldRail.gameObject.SetActive(e.me);

                var bnTex = LoadFlairBanner(e.banner);
                rv.swatch.texture = bnTex;
                rv.swatch.gameObject.SetActive(bnTex != null);
                rv.swatch.transform.parent.gameObject.SetActive(bnTex != null);

                PaintFlairMiniBadge(rv.badgeRoot, rv.badgePlate, rv.badgeNum, e.level, e.tier);

                bool hasBadge = e.level > 0;
                float textX = hasBadge ? 114f : 72f;
                string detail = e.c ?? "";
                if (!string.IsNullOrEmpty(e.form))
                {
                    string rich = FormatFormRich(e.form);
                    detail = string.IsNullOrEmpty(detail) ? rich : detail + "   " + rich;
                }

                rv.a.text = e.a ?? "";
                rv.a.color = (e.crown || e.trophy || e.me) ? BrandColors.GoldDeep : SlipMuted;
                rv.b.text = e.b ?? "";
                rv.c.text = detail;
                rv.d.text = e.d ?? "";
                rv.d.color = e.me ? BrandColors.GoldDeep : BrandColors.NavyInk;

                rv.nameBox.anchoredPosition = new Vector2(textX, string.IsNullOrEmpty(detail) ? -(rowH - 26f) / 2f : -4f);
                ((RectTransform)rv.c.transform.parent).anchoredPosition = new Vector2(textX, -28f);
            }
            boardsNote.gameObject.SetActive(rows.Length == 0);
            boardsNote.text = b == null ? "Loading…" : b.note ?? "";
        }

        /// The Leaderboards screen opened: draw what we have and ask the phone for a fresh board.
        void EnterBoards()
        {
            PaintBoards();
            Send("menuBoardLoad", "");
        }

        /// From the Daily Challenges screen: today's Daily Hole in One, friends first.
        void OpenDailyBoards()
        {
            Send("menuBoardOpen", "daily|friends");
            boardsBack = Daily;
            Go(Boards);
        }
    }
}
