using System;
using System.Collections.Generic;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Hub.Menu
{
    /// PROGRESSION TAB (Adnan 12-05: "make sure theres a progression/achievements tab at the top of the menu, and when ppl click their
    /// character they can click a button to get auto sent to this page, and their level is displayed"). Royal Blue season hub from
    /// work/Progression Designs (season-hub.html): the season card (Ticket Stub badge, level, tier, the 10-segment XP rail, what's next),
    /// the 11-stop badge track, LEADERBOARDS and DAILY CHALLENGES, and the Match Ticket collection (Season 0 prints / feats) — picking an
    /// unlocked ticket equips it as your banner. Covers the plaza like the shop; upright with no TV it stacks.
    /// The phone owns the data (ProgressionMenu.swift): entering asks "menuProgress", equipping sends "menuFlairEquip" id, every answer is
    /// "menuProgressState". The same state puts your level on the name chip and on your plate over your hero.
    public sealed partial class MenuHud
    {
        public const string Progress = "progress";

        [Serializable] public sealed class ProgressTicket { public string id, name, eyebrow, condition, paper; public bool unlocked, season; }
        [Serializable] public sealed class ProgressStop { public int level; public string name; public bool reached; }
        [Serializable] public sealed class ProgressState
        {
            public int level, stars, into, per = 10000, tier, totalXP, careerXP, streak, bestStreak, unlocked;
            public string tierName, season, title, banner, next;
            public ProgressStop[] stops; public ProgressTicket[] tickets;
        }

        /// The tickets as built before the phone answers (FlairCatalog.swift order); the phone's answer fills unlocked + equipped.
        static readonly (string id, string name, string eyebrow, string condition, string paper, bool season)[] TicketSpec =
        {
            ("first", "First Serve", "SEASON 0", "Season 0 · Level 1", "F6FA79", true), ("baseline", "Baseline", "SEASON 0", "Season 0 · Level 10", "FFD6C8", true),
            ("fairway", "Fairway", "SEASON 0", "Season 0 · Level 25", "DCF8BB", true), ("strike", "Strike Zone", "SEASON 0", "Season 0 · Level 50", "E0FA9D", true),
            ("night", "Night Match", "SEASON 0", "Season 0 · Level 75", "F5BCFF", true), ("champion", "Season Champion", "SEASON 0", "Season 0 · Level 100", "FFF0A6", true),
            ("founder", "Founding Member", "EVERGREEN", "Played before Season 0", "F9CA74", false), ("fire7", "On Fire", "STREAK", "7-day streak", "FFB97F", false),
            ("fire30", "Inferno", "STREAK", "30-day streak", "FFD770", false), ("fire100", "Blue Flame", "STREAK", "100-day streak", "8FF0FF", false),
            ("fire365", "Year on Fire", "STREAK", "365-day streak", "F4C1FF", false), ("ace", "Hole-in-One Club", "GOLF", "Ace the Daily Hole in One", "D4FA9B", false),
            ("perfect", "Perfect 300", "BOWLING", "Bowl a perfect game", "FFB8EC", false), ("golden", "Golden Set", "TENNIS", "Win a tennis set 6–0", "FFDC7B", false),
            ("albatross", "Albatross", "GOLF", "Score three under par on a hole", "ADEFF0", false), ("rival", "Rival", "RIVALRY", "Beat the same friend 10 times", "FFC0C9", false),
            ("slayer", "Giant Slayer", "RIVALRY", "Beat a player 30+ levels higher", "AAE8FA", false), ("topDaily", "Daily Top 1%", "PLACING", "Finish a daily in the world top 1%", "EDC9FF", false),
            ("topFriends", "Club Favorite", "PLACING", "Finish #1 among friends 10 times", "D5FDB1", false), ("topSeason", "Season Top 1%", "PLACING", "Finish a season in the world top 1%", "FFE2A3", false),
        };

        sealed class TicketView
        {
            public string id; public bool season, unlocked, equipped;
            public RectTransform box, face; public RawImage plate; public Image ring, dim; public Text eyebrow, name, cond, tag; public RectTransform tagBox;
            public MenuItem item; public CanvasGroup fade;
        }
        readonly List<TicketView> ticketViews = new List<TicketView>();
        readonly List<(RectTransform root, RawImage plate, Text num, Text name)> trackStops = new List<(RectTransform, RawImage, Text, Text)>();
        RectTransform progPage, progHead, progCard, progTrack, progButtons, progSections, progGrid;
        (RectTransform root, RawImage plate, Text num) progBadge;
        Text progLevel, progTier, progXP, progToNext, progNext, progStats, progCollected, progKicker;
        RectTransform progRailFill; readonly List<Image> progRailSegs = new List<Image>(); float progRailW = 640;
        readonly List<(string id, MenuItem item, Text label, RectTransform ul)> progSectionTabs = new List<(string, MenuItem, Text, RectTransform)>();
        string progSection = "season";
        ProgressState progress;
        float progEnteredAt = -10, progRailFrom, progRailTo;
        /// Your season level as the phone last said (0 until it does): the name chip and your plate show it.
        public int MyLevel => progress?.level ?? 0;
        /// Where Back from Leaderboards goes (Daily Challenges, or here when it was opened from here).
        string boardsBack = Daily;

        const float TicketW = 340, TicketH = 99;

        void BuildProgress(RectTransform r)
        {
            progPage = BrandUi.Box(r, "Progress page", 0, 0, 1920, 1080);
            var dim = BrandUi.Layer(progPage, "Dim", Color.white);
            GolfArcade.Tennis.UiGradient.On(dim, new Color(.0f, .2f, .58f, .985f), new Color(.02f, .07f, .24f, 1f));

            progHead = BrandUi.Box(progPage, "Head", 0, 0, 1920, 300);
            progKicker = BrandUi.Word(BrandUi.Box(progHead, "Kicker", Left + 4, 132, 900, 40), "Text", "MOTION SPORTS · SEASON 0", BrandUi.ExtraBoldItalic, 28, BrandColors.Gold);
            BrandUi.Word(BrandUi.Box(progHead, "Title", Left, 166, 1100, 110), "Text", "PROGRESSION", BrandUi.ExtraBoldItalic, 92, BrandColors.White);

            // ---- the season card
            progCard = BrandUi.Box(progPage, "Season card", Left, 300, 700, 330);
            var cardBack = BrandUi.Layer(progCard, "Back", BrandColors.NavyInk, 0, 18); cardBack.color = new Color(.024f, .1f, .29f, .94f);
            BrandUi.Layer(progCard, "Edge", new Color(.47f, .75f, 1f, .3f), 0, 18, BrandUi.Ring);
            progBadge = BuildFlairMiniBadge(progCard, 26, 26, 196);
            progLevel = BrandUi.Word(BrandUi.Box(progCard, "Level", 244, 36, 440, 84), "Text", "LEVEL 1", BrandUi.ExtraBoldItalic, 72, BrandColors.White);
            progTier = BrandUi.Word(BrandUi.Box(progCard, "Tier", 248, 122, 440, 40), "Text", "ROOKIE", BrandUi.ExtraBold, 30, BrandColors.Glow);
            progStats = BrandUi.Word(BrandUi.Box(progCard, "Stats", 248, 166, 440, 34), "Text", "", BrandUi.SemiBold, 24, BrandUi.WhiteA(.78f));
            var rail = BrandUi.Box(progCard, "Rail", 30, 240, progRailW, 22);
            BrandUi.Layer(rail, "Track", Hex("153A8B"), 0, 11);
            progRailFill = BrandUi.Box(rail, "Fill", 0, 0, 0, 22);
            BrandUi.Layer(progRailFill, "Glow", Hex("78BEFF"), 0, 11);
            for (int i = 1; i < 10; i++) { var tick = BrandUi.Layer(BrandUi.Box(rail, "Tick " + i, progRailW * i / 10f - 1.5f, 0, 3, 22), "Fill", new Color(.024f, .1f, .29f, .44f)); progRailSegs.Add(tick); }
            BrandUi.Layer(rail, "Edge", new Color(.47f, .75f, 1f, .27f), 0, 11, BrandUi.Ring);
            progXP = BrandUi.Word(BrandUi.Box(progCard, "XP", 30, 270, 400, 36), "Text", "", BrandUi.SemiBold, 24, BrandColors.White);
            progToNext = BrandUi.Word(BrandUi.Box(progCard, "To next", 370, 270, 300, 36), "Text", "", BrandUi.SemiBold, 24, BrandUi.WhiteA(.7f), TextAnchor.MiddleRight);
            progNext = BrandUi.Word(BrandUi.Box(progCard, "Next", 248, 200, 440, 32), "Text", "", BrandUi.MediumItalic, 22, BrandColors.Gold);

            // ---- the badge track: 11 stops
            progTrack = BrandUi.Box(progPage, "Track", Left, 650, 700, 96);
            for (int i = 0; i < 11; i++)
            {
                int lv = i == 0 ? 1 : i * 10;
                var (root, plate, num) = BuildFlairMiniBadge(progTrack, i * 63.6f, 0, 58);
                var nm = BrandUi.Label(BrandUi.Box(progTrack, "Stop " + i, i * 63.6f - 10, 60, 78, 30), "Text", "", BrandUi.SemiBold, 14, BrandUi.WhiteA(.7f), TextAnchor.UpperCenter);
                PaintFlairMiniBadge(root, plate, num, lv, TierForLevel(lv));
                trackStops.Add((root, plate, num, nm));
            }

            // ---- links
            progButtons = BrandUi.Box(progPage, "Links", Left, 770, 700, 90);
            ProgButton(progButtons, "prog-boards", "LEADERBOARDS", 0, 340, () => { boardsBack = Progress; Send("menuBoardLoad", ""); Go(Boards); });
            ProgButton(progButtons, "prog-daily", "DAILY CHALLENGES", 360, 340, () => Go(Daily));

            // ---- the tickets: two sections
            progSections = BrandUi.Box(progPage, "Sections", 796, 300, 1060, 60);
            float sx = 0;
            foreach (var (id, title) in new[] { ("season", "SEASON 0 PRINTS"), ("feats", "FEATS") })
            {
                var box = BrandUi.Box(progSections, "Section " + id, sx, 0, 10, 56);
                var face = BrandUi.Fill(box, "Face");
                var label = BrandUi.Word(BrandUi.Box(face, "Label", 10, 0, 10, 56), "Text", title, BrandUi.ExtraBoldItalic, 30, BrandUi.WhiteA(.62f));
                float w = label.preferredWidth + 22; box.sizeDelta = new Vector2(w, 56);
                var ul = BrandUi.Box(face, "Underline", 4, 48, w - 8, 6); BrandUi.Slant(ul, "Gold", BrandColors.Gold, 20); ul.pivot = new Vector2(0, .5f);
                ul.anchoredPosition = new Vector2(4, -51); ul.localScale = new Vector3(0, 1, 1);
                string sid = id;
                var it = Item(box, face, "prog-section-" + id, title, () => { progSection = sid; PaintProgress(); progEnteredAt = Time.unscaledTime; }, 0);
                it.glow = k => { if (progSection == sid) return; ul.localScale = new Vector3(k, 1, 1); label.color = BrandUi.WhiteA(Mathf.Lerp(.62f, 1, k)); };
                progSectionTabs.Add((id, it, label, ul));
                sx += w + 30;
            }
            progCollected = BrandUi.Word(BrandUi.Box(progSections, "Collected", 560, 8, 500, 44), "Text", "", BrandUi.SemiBold, 24, BrandUi.WhiteA(.8f), TextAnchor.MiddleRight);
            progGrid = BrandUi.Box(progPage, "Tickets", 796, 376, 1060, 600);
            foreach (var spec in TicketSpec) ticketViews.Add(MakeTicket(progGrid, spec));

            LayoutProgress();
            PaintProgress();
        }

        void ProgButton(RectTransform parent, string id, string word, float x, float w, Action go)
        {
            var box = BrandUi.Box(parent, id, x, 0, w, 84);
            var face = BrandUi.Fill(box, "Face");
            var edge = BrandUi.Slant(face, "Edge", BrandUi.WhiteA(.7f), 12);
            var fill = BrandUi.Slant(face, "Fill", BrandColors.Royal, 12, 4);
            var label = BrandUi.Word(face, "Text", word, BrandUi.ExtraBoldItalic, 32, BrandColors.White, TextAnchor.MiddleCenter);
            var it = Item(box, face, id, word, go, 0);
            it.glow = k => { edge.color = Color.Lerp(BrandUi.WhiteA(.7f), BrandColors.Gold, k); fill.color = Color.Lerp(BrandColors.Royal, BrandColors.Gold, k); label.color = Color.Lerp(BrandColors.White, BrandColors.NavyInk, k); };
        }

        TicketView MakeTicket(RectTransform parent, (string id, string name, string eyebrow, string condition, string paper, bool season) s)
        {
            var t = new TicketView { id = s.id, season = s.season };
            t.box = BrandUi.Box(parent, "Ticket " + s.id, 0, 0, TicketW, TicketH);
            t.face = BrandUi.Fill(t.box, "Face");
            var clip = BrandUi.Fill(t.face, "Clip");
            var back = clip.gameObject.AddComponent<Image>(); back.color = BrandColors.NavyDeep; back.raycastTarget = false; BrandUi.Round(back, 10);
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            t.plate = BrandUi.Fill(clip, "Plate").gameObject.AddComponent<RawImage>(); t.plate.raycastTarget = false;
            t.plate.texture = LoadFlairBanner(s.id);
            t.eyebrow = BrandUi.Word(BrandUi.Box(t.face, "Eyebrow", 16, 10, 200, 20), "Text", s.eyebrow, BrandUi.ExtraBold, 15, Hex(s.paper));
            t.name = BrandUi.Word(BrandUi.Box(t.face, "Name", 14, 30, 200, 38), "Text", s.name, BrandUi.ExtraBoldItalic, 27, Hex("FFF9F2"));
            t.cond = BrandUi.Word(BrandUi.Box(t.face, "Condition", 16, 68, 210, 22), "Text", s.condition, BrandUi.Medium, 15, Hex("FFF8EC"));
            // one line each, shrunk to the ticket's blank left field (a wrapped name ran into the eyebrow and condition)
            FitOneLine(t.name, TicketW * .445f - 22); FitOneLine(t.cond, TicketW * .445f - 20);   // the plate's blank field ends at ~44.5 %
            t.dim = BrandUi.Layer(t.face, "Locked", new Color(.02f, .05f, .16f, .62f), 0, 10);
            t.tagBox = BrandUi.Box(t.face, "Tag", TicketW - 128, TicketH - 34, 118, 26);
            BrandUi.Layer(t.tagBox, "Back", BrandColors.Gold, 0, 6);
            t.tag = BrandUi.Label(t.tagBox, "Text", "EQUIPPED", BrandUi.ExtraBold, 15, BrandColors.NavyInk, TextAnchor.MiddleCenter);
            t.ring = BrandUi.Layer(t.face, "Ring", BrandColors.Gold, 0, 10, BrandUi.Ring); t.ring.enabled = false;
            string id = s.id;
            t.item = Item(t.box, t.face, "ticket-" + s.id, s.name, () => EquipTicket(id), 0);
            var ring = t.ring;
            t.item.glow = k => { if (!t.equipped) { ring.enabled = k > .3f; ring.color = Color.Lerp(BrandUi.WhiteA(.6f), BrandColors.White, k); } };
            t.fade = t.face.gameObject.AddComponent<CanvasGroup>();
            return t;
        }

        static void FitOneLine(Text t, float width)
        {
            t.resizeTextForBestFit = false; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            float w = t.preferredWidth;
            if (w > width) t.fontSize = Mathf.Max(10, Mathf.FloorToInt(t.fontSize * width / w));
        }

        void EquipTicket(string id)
        {
            var t = ticketViews.Find(v => v.id == id);
            if (t == null || !t.unlocked || t.equipped) return;
            Send("menuFlairEquip", id);
        }

        void EnterProgress()
        {
            progEnteredAt = Time.unscaledTime;
            if (progress != null) progRailFrom = 0;
            Send("menuProgress", "");
            PaintProgress();
        }

        /// The phone's answer (ProgressionMenu.json).
        public void SetProgress(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            ProgressState p;
            try { p = JsonUtility.FromJson<ProgressState>(json); } catch { return; }
            if (p == null) return;
            progress = p;
            SetChipName(localName);
            if (progPage) PaintProgress();
        }

        void PaintProgress()
        {
            if (!progPage) return;
            var p = progress;
            int level = p != null ? Mathf.Max(1, p.level) : 1, tier = TierForLevel(level);
            progKicker.text = "MOTION SPORTS · " + (string.IsNullOrEmpty(p?.season) ? "SEASON 0" : p.season);
            PaintFlairMiniBadge(progBadge.root, progBadge.plate, progBadge.num, level, tier);
            progLevel.text = "LEVEL " + level;
            progTier.text = (p?.title ?? TierNames[tier]).ToUpperInvariant();
            int per = p != null && p.per > 0 ? p.per : 10000, into = p?.into ?? 0;
            progRailTo = Mathf.Clamp01(into / (float)per);
            progXP.text = into.ToString("N0") + " / " + per.ToString("N0") + " XP";
            progToNext.text = level >= 100 ? "To ★" + ((p?.stars ?? 0) + 1) : "To Level " + (level + 1);
            progNext.text = p?.next ?? "";
            progStats.text = p == null ? "" : $"{p.streak}-day streak  ·  {p.careerXP:N0} career XP";
            for (int i = 0; i < trackStops.Count; i++)
            {
                var (root, plate, num, nm) = trackStops[i];
                int lv = i == 0 ? 1 : i * 10; bool reached = level >= lv;
                plate.color = reached ? Color.white : new Color(.45f, .5f, .62f, .55f);
                num.color = reached ? FlairBadgeInk(TierForLevel(lv)) : BrandUi.WhiteA(.5f);
                nm.text = TierNames[TierForLevel(lv)];
                nm.color = reached ? BrandColors.White : BrandUi.WhiteA(.5f);
            }
            int unlocked = 0;
            foreach (var t in ticketViews)
            {
                var pt = p?.tickets != null ? Array.Find(p.tickets, x => x.id == t.id) : null;
                t.unlocked = pt != null ? pt.unlocked : t.id == "first";
                t.equipped = (p?.banner ?? "first") == t.id;
                if (t.unlocked) unlocked++;
                bool show = t.season == (progSection == "season");
                if (t.box.gameObject.activeSelf != show) t.box.gameObject.SetActive(show);
                t.dim.enabled = !t.unlocked;
                t.plate.color = t.unlocked ? Color.white : new Color(.55f, .58f, .66f, 1f);
                t.tagBox.gameObject.SetActive(t.equipped || !t.unlocked);
                t.tag.text = t.equipped ? "EQUIPPED" : "LOCKED";
                t.ring.enabled = t.equipped; if (t.equipped) t.ring.color = BrandColors.Gold;
            }
            progCollected.text = unlocked + " / " + ticketViews.Count + " COLLECTED  ·  SELECT ONE TO EQUIP";
            foreach (var (id, _, label, ul) in progSectionTabs)
            {
                bool on = id == progSection;
                label.color = on ? BrandColors.White : BrandUi.WhiteA(.62f); ul.localScale = new Vector3(on ? 1 : 0, 1, 1);
            }
            LayoutTickets();
        }

        void LayoutProgress()
        {
            if (!progPage) return;
            bool up = fitted.upright && fitted.w > 0;
            float w = up ? fitted.w : 1920, h = up ? fitted.h : 1080, top = up ? fitted.top : 0;
            progPage.sizeDelta = new Vector2(w, h);
            progHead.anchoredPosition = new Vector2(0, -(up ? top + 40 : 0));
            if (!up)
            {
                Place(progCard, Left, 300, 700, 330); Place(progTrack, Left, 650, 700, 96); Place(progButtons, Left, 770, 700, 90);
                Place(progSections, 796, 300, 1060, 60); Place(progGrid, 796, 376, 1060, 600);
            }
            else
            {
                float cw = w - 2 * Left, y = top + 330;
                Place(progCard, Left, y, cw, 330); y += 350;
                Place(progTrack, Left + (cw - 700) / 2, y, 700, 96); y += 110;
                Place(progButtons, Left + (cw - 700) / 2, y, 700, 90); y += 110;
                Place(progSections, Left, y, cw, 60); y += 76;
                Place(progGrid, Left, y, cw, h - y);
            }
            LayoutTickets();
        }

        void LayoutTickets()
        {
            if (!progGrid) return;
            float gw = progGrid.sizeDelta.x;
            int cols = Mathf.Max(1, Mathf.FloorToInt((gw + 14) / (TicketW + 14)));
            float gap = cols > 1 ? (gw - cols * TicketW) / (cols - 1) : 0;
            int n = 0;
            foreach (var t in ticketViews)
            {
                if (!t.box.gameObject.activeSelf) continue;
                Place(t.box, (n % cols) * (TicketW + gap), (n / cols) * (TicketH + 14), TicketW, TicketH);
                n++;
            }
        }

        /// Every frame on the Progression screen: the rail fills from empty (460 ms) and the visible tickets lift in (285 ms, 26 ms apart).
        void UpdateProgress()
        {
            if (Screen != Progress || !progPage) return;
            float t = Time.unscaledTime - progEnteredAt;
            if (t > 1.2f) return;   // still once it lands (idle views stay still)
            float k = Mathf.Clamp01(t / .46f); k = 1 - (1 - k) * (1 - k) * (1 - k);
            progRailFill.sizeDelta = new Vector2(progRailW * Mathf.Lerp(progRailFrom, progRailTo, k), 22);
            int n = 0;
            foreach (var v in ticketViews)
            {
                if (!v.box.gameObject.activeSelf) continue;
                float u = Mathf.Clamp01((t - .12f - n * .026f) / .285f); u = 1 - (1 - u) * (1 - u);
                v.face.anchoredPosition = new Vector2(0, -18 * (1 - u));
                v.fade.alpha = u;
                n++;
            }
        }
    }
}
