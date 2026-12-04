using System;
using System.Collections.Generic;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Hub.Menu
{
    /// LOCKER on the TV (Adnan 11-19: "clubs, mirror and emotes should not be phone only … all locker stuff should look the same … top,
    /// bottom, shoes, accessories … sport subsections"). Left: the sections as a word rail (TOP · BOTTOM · SHOES · ACCESSORIES · BODY ·
    /// EMOTES). Right: a SPORT row (tennis · golf · bowling) and then the section's picks, every one drawn the same way: a block with a small
    /// label over swatches (colours, skin tones) or word tiles (the rest). The phone describes the picks (menuLockerState, LockerTV.swift)
    /// and applies each one (menuLockerSet "key|value"), then the look reaches the hero (hubLook). Nothing opens on the phone.
    public sealed partial class MenuHud
    {
        [Serializable] public sealed class LockerChoice { public string id, label, hex; public bool on; }
        [Serializable] public sealed class LockerBlock { public string key, label, kind; public LockerChoice[] choices; }
        [Serializable] public sealed class LockerRef { public string id, label; }
        [Serializable] public sealed class LockerState { public string sport, section, title; public LockerRef[] sports, sections; public LockerBlock[] blocks; }

        static readonly (string id, string label)[] LockerSections =
        {
            // 12-02 (Adnan: "change accessories to be for equipment, not hats and whats on the back"): GEAR and ACCESSORIES became EQUIPMENT
            // then (Adnan: the visor should be "equippable like it should be in the locker"): HAT first, head to toe
            ("hat", "HAT"), ("top", "TOP"), ("bottom", "BOTTOM"), ("shoes", "SHOES"), ("equipment", "EQUIPMENT"), ("body", "BODY"), ("emotes", "EMOTES"),
        };
        static readonly (string id, string label)[] LockerSports = { ("tennis", "TENNIS"), ("golf", "GOLF"), ("bowling", "BOWLING") };

        string lockerSport = "tennis", lockerSection = "hat", lockerBuiltFor;
        LockerState locker;
        RectTransform lockerPanel, lockerBlocks, lockerSportRow; Text lockerWait, lockerSportHint;
        readonly List<(MenuItem item, Word word, string id)> lockerRail = new List<(MenuItem, Word, string)>();
        readonly List<(Segment seg, string id)> lockerSportTabs = new List<(Segment, string)>();
        readonly List<MenuItem> lockerTiles = new List<MenuItem>();
        readonly List<(string block, string choice, Action<bool> paint)> lockerViews = new List<(string, string, Action<bool>)>();

        sealed class LockerSwatch { public RectTransform art; public GameObject ring; public bool on; public float k;
            public void Size() { float s = Mathf.Max(on ? 1.08f : 1, 1 + .1f * k); art.localScale = new Vector3(s, s, 1); } }

        // 12-02 (Adnan: "make sure its more clear to select the specific sport … should be a bigger part of the screen. also make stuff under
        // sport and the white boxes easier to read and click"): a wider panel (still clear of the hero, x 800–1120), the sport row as big
        // tiles with a line saying what the sport changes, and bigger, solid word tiles. Upright the panel sits beside the rail (LockerUprightX).
        const float LockerW = 580, LockerX = RightEdge - LockerW, LockerTop = 236;
        const float LockerUprightX = PortraitW - Left - LockerW;
        const float SportLabelH = 34, SportH = 92, SportHintH = 64;
        /// Where the picks start: under the sport row, or at the top for the sections every sport shares (Body, Emotes).
        float LockerBlocksTop => LockerSportShown ? LockerTop + SportLabelH + 6 + SportH + 10 + SportHintH + 18 : LockerTop;
        bool LockerSportShown => lockerSection != "body" && lockerSection != "emotes";

        void BuildLocker(RectTransform r)
        {
            Heading(r, "Locker", 720);
            // the sections as a word rail (mock .rail)
            var group = new List<MenuItem>(); float y = ListTop;
            foreach (var (id, label) in LockerSections)
            {
                string section = id;
                y += WordItem(r, "lk-" + id, label, Title(label), null, Left, y, RailSize, () => SelectLockerSection(section), group) + 16;
                lockerRail.Add((group[group.Count - 1], (Word)group[group.Count - 1].view, id));
            }
            // the right panel: the sport row on top, the section's blocks under it
            lockerPanel = BrandUi.Box(r, "Panel", LockerX, 0, LockerW, 1080);
            lockerSportRow = BrandUi.Box(lockerPanel, "Sport", 0, LockerTop, LockerW, SportLabelH + 6 + SportH + 10 + SportHintH);
            BrandUi.Word(BrandUi.Box(lockerSportRow, "Sport label", 4, 0, LockerW, SportLabelH), "Text", "CHOOSE A SPORT", BrandUi.SemiBold, 28, BrandColors.Gold);
            const float SportGap = 12;
            float cw = (LockerW - (LockerSports.Length - 1) * SportGap) / LockerSports.Length;
            for (int i = 0; i < LockerSports.Length; i++)
            {
                string sport = LockerSports[i].id;
                var seg = MakeSegment(lockerSportRow, "lk-sport-" + sport, LockerSports[i].label, i * (cw + SportGap), SportLabelH + 6, cw, SportH, 36, () => SelectLockerSport(sport));
                lockerSportTabs.Add((seg, sport));
            }
            lockerSportHint = BrandUi.Label(BrandUi.Box(lockerSportRow, "Hint", 4, SportLabelH + 6 + SportH + 10, LockerW - 8, SportHintH), "Text", "", BrandUi.Medium, 26,
                                            new Color(.902f, .925f, .973f), TextAnchor.UpperLeft);
            lockerBlocks = BrandUi.Box(lockerPanel, "Blocks", 0, 0, LockerW, 1080);
            lockerWait = BrandUi.Word(BrandUi.Box(lockerPanel, "Wait", 6, LockerTop + 230, LockerW, 40), "Text", "Opening your locker...", BrandUi.MediumItalic, 30, BrandColors.White);
            PaintLockerNav();
        }

        /// A word tile in the setup screen's skewed-segment look (the picked one white on a gold edge). Registered as a menu item of the screen being built.
        Segment MakeSegment(RectTransform parent, string id, string text, float x, float y, float w, float h, int size, Action activate, string screen = null)
        {
            var box = BrandUi.Box(parent, text, x, y, w, h);
            var face = BrandUi.Fill(box, "Face");
            var seg = new Segment { ink = .84f, rest = 1f, edgeRest = .42f };   // 12-02: solid tile, full-white word, a clear edge
            seg.fill = BrandUi.Slant(face, "Fill", BrandUi.Ink(.58f));
            seg.on = BrandUi.Slant(face, "On", BrandColors.White);
            seg.edge = BrandUi.Slant(face, "Edge", BrandUi.WhiteA(.16f)); float lean = -(h / 2 - 2) * Mathf.Tan(14 * Mathf.Deg2Rad);
            seg.edge.rectTransform.offsetMin = new Vector2(lean, 0); seg.edge.rectTransform.offsetMax = new Vector2(lean, -(h - 4));
            seg.label = BrandUi.Word(face, "Text", text, BrandUi.BoldItalic, size, BrandColors.White, TextAnchor.MiddleCenter);
            // a long name shrinks to its tile (one line) instead of running past the slanted edges
            float room = w - 30;
            if (seg.label.preferredWidth > room) seg.label.fontSize = Mathf.Max(18, Mathf.FloorToInt(size * room / seg.label.preferredWidth));
            seg.Paint();
            string prev = buildingFor; buildingFor = screen ?? Locker;
            var it = Item(box, face, id, text, activate, 0);
            buildingFor = prev;
            it.glow = g => { bool on = g > .35f; if (seg.lit != on) { seg.lit = on; seg.Paint(); } };
            return seg;
        }

        void PaintLockerNav()
        {
            foreach (var (item, word, id) in lockerRail) { bool on = id == lockerSection; if (word.picked != on) { word.picked = on; word.Paint(); } }
            foreach (var (seg, id) in lockerSportTabs) { bool on = id == lockerSport; if (seg.picked != on) { seg.picked = on; seg.Paint(); } }
            // the sport row only where the sport changes something; it says what (the clothes' colours are one pick for every sport)
            if (lockerSportRow)
            {
                bool shown = LockerSportShown;
                if (lockerSportRow.gameObject.activeSelf != shown) lockerSportRow.gameObject.SetActive(shown);
                string sport = Title(LockerSportLabel(lockerSport));
                lockerSportHint.text = lockerSection == "equipment" ? "Each sport has its own equipment. Showing your " + sport.ToLowerInvariant() + " gear."
                    : lockerSection == "hat" ? (lockerSport == "tennis" ? "Hats are worn for tennis only. Showing your tennis kit." : "Hats are worn for tennis only. Pick Tennis to choose one.")
                    : "Your colours carry to every sport. Showing your " + sport.ToLowerInvariant() + " kit.";
            }
        }
        static string LockerSportLabel(string id) { foreach (var (s, label) in LockerSports) if (s == id) return label; return id.ToUpperInvariant(); }
        /// The locker screen opened: ask the phone what is on show.
        void OpenLocker() { PaintLockerNav(); if (world) world.ShowKit(lockerSport); Send("menuLocker", lockerSport + "|" + lockerSection); }
        void SelectLockerSection(string id) { if (!Leader || id == lockerSection) return; lockerSection = id; PaintLockerNav(); Send("menuLocker", lockerSport + "|" + lockerSection); }
        /// Test / capture hook: the section and sport on show, as a leader's press would set them.
        public void ShowLocker(string sport, string section) { lockerSport = sport; MenuPoses.Sport = sport; lockerSection = section; PaintLockerNav(); if (world) world.ShowKit(sport); Send("menuLocker", lockerSport + "|" + lockerSection); }
        public string LockerSection => lockerSection;
        public string LockerSport => lockerSport;
        /// MENU POSES 12-04: the sport the menu's heroes are dressed and posed for (the locker's last pick).
        public string MenuSport => lockerSport;
        void SelectLockerSport(string id) { if (!Leader || id == lockerSport) return; lockerSport = id; MenuPoses.Sport = id; PaintLockerNav(); if (world) world.ShowKit(id); Send("menuLocker", lockerSport + "|" + lockerSection); }

        /// The phone's description of the picks on show (menuLockerState): rebuilt when the shape changes, otherwise only the lit picks move.
        public void SetLocker(string json)
        {
            LockerState s;
            try { s = JsonUtility.FromJson<LockerState>(json); } catch (Exception) { return; }
            if (s == null || s.blocks == null || s.sport != lockerSport || s.section != lockerSection) return;   // (an answer to a pick since changed)
            locker = s;
            string shape = s.sport + "|" + s.section + "|" + LockerBlocksTop;
            foreach (var b in s.blocks) shape += "|" + b.key + ":" + (b.choices?.Length ?? 0);
            if (shape != lockerBuiltFor) { lockerBuiltFor = shape; BuildLockerBlocks(s); }
            RefreshLocker();
        }

        const float BlockLabelH = 34, BlockGap = 30;
        void BuildLockerBlocks(LockerState s)
        {
            // the old picks go (their items too); the new ones are built as the Locker screen's
            if (screenItems.TryGetValue(Locker, out var items)) items.RemoveAll(lockerTiles.Contains);
            if (hovered != null && lockerTiles.Contains(hovered)) SetHovered(null);
            lockerTiles.Clear(); lockerViews.Clear();
            for (int c = lockerBlocks.childCount - 1; c >= 0; c--) Destroy(lockerBlocks.GetChild(c).gameObject);
            lockerWait.gameObject.SetActive(false);
            string prev = buildingFor; buildingFor = Locker;
            float y = LockerBlocksTop;
            // (a section with more than three blocks gets smaller swatches, seven across, so it still fits)
            bool compact = s.blocks.Length > 3;
            float blockGap = compact ? 22 : BlockGap;
            foreach (var block in s.blocks)
            {
                BrandUi.Word(BrandUi.Box(lockerBlocks, block.label + " label", 4, y, LockerW, BlockLabelH), "Text", block.label ?? "", BrandUi.SemiBold, 28, BrandColors.Gold);
                y += BlockLabelH + 8;
                int n = block.choices?.Length ?? 0;
                if (block.kind == "colour")
                {
                    float Cell = compact ? 66 : 92, Gap = compact ? 16 : 30; int perRow = compact ? 7 : 5;
                    for (int i = 0; i < n; i++)
                    {
                        var choice = block.choices[i];
                        int col = i % perRow, row = i / perRow;
                        var box = BrandUi.Box(lockerBlocks, choice.label, 6 + col * (Cell + Gap), y + row * (Cell + Gap), Cell, Cell);
                        var face = BrandUi.Fill(box, "Face");
                        var sw = new LockerSwatch();
                        var ring = BrandUi.Fill(face, "Ring"); sw.ring = ring.gameObject;
                        BrandUi.Slant(ring, "Gold", BrandColors.Gold, 10, -10); BrandUi.Slant(ring, "Gap", BrandUi.Ink(.85f), 10, -5);
                        sw.art = BrandUi.Fill(face, "Art");
                        BrandUi.Skewed(BrandUi.DropShadow(sw.art, 0), 10).color = BrandUi.Ink(.35f);
                        BrandUi.Slant(sw.art, "Edge", BrandUi.WhiteA(.4f), 10);
                        bool kit = string.IsNullOrEmpty(choice.hex);
                        BrandUi.Slant(sw.art, "Colour", kit ? BrandUi.Ink(.75f) : BrandColors.FromHex("#" + choice.hex), 10, 3);
                        if (kit) BrandUi.Word(sw.art, "Kit", "KIT", BrandUi.ExtraBold, 24, BrandColors.White, TextAnchor.MiddleCenter);
                        string key = block.key, id = choice.id;
                        var it = Item(box, face, "lk-" + key + "-" + id, choice.label, () => PickLocker(key, id), 0);
                        it.glow = k => { sw.k = k; sw.Size(); };
                        lockerTiles.Add(it);
                        lockerViews.Add((key, id, on => { sw.on = on; sw.ring.SetActive(on); sw.Size(); }));
                    }
                    int rows = (n + perRow - 1) / perRow;
                    y += rows * (Cell + Gap) + blockGap - Gap;
                }
                else
                {
                    // word tiles: two across for a pair (Boy / Girl), else three (a long list wraps onto more rows); tall enough to hit easily
                    int across = n <= 2 ? Mathf.Max(1, n) : 3;
                    float TileGap = 14;
                    float cw = (LockerW - (across - 1) * TileGap) / across, h = compact ? 60 : n > 6 ? 66 : 74;
                    for (int i = 0; i < n; i++)
                    {
                        var choice = block.choices[i];
                        int col = i % across, row = i / across;
                        string key = block.key, id = choice.id;
                        var seg = MakeSegment(lockerBlocks, "lk-" + key + "-" + id, choice.label, col * (cw + TileGap), y + row * (h + TileGap), cw, h, n > 6 ? 28 : 32, () => PickLocker(key, id));
                        lockerTiles.Add(screenItems[Locker][screenItems[Locker].Count - 1]);
                        lockerViews.Add((key, id, on => { if (seg.picked != on) { seg.picked = on; seg.Paint(); } }));
                    }
                    int rows = (n + across - 1) / across;
                    y += rows * (h + TileGap) + blockGap - TileGap;
                }
            }
            buildingFor = prev;
        }

        void RefreshLocker()
        {
            if (locker?.blocks == null) return;
            foreach (var (block, choice, paint) in lockerViews)
                foreach (var b in locker.blocks)
                    if (b.key == block) foreach (var c in b.choices) if (c.id == choice) paint(c.on);
        }

        void PickLocker(string key, string id)
        {
            if (!Leader || locker?.blocks == null) return;
            // lit at once; the phone's answer (menuLockerState) confirms it
            foreach (var b in locker.blocks)
                if (b.key == key) foreach (var c in b.choices) c.on = c.id == id;
            RefreshLocker();
            Send("menuLockerSet", key + "|" + id);
        }

        /// The player's look as the phone has it (start / hubLook). The locker's own picks come with menuLockerState, so nothing is kept here.
        public void SetLook(string shirt, string shorts, string accent, string racket) { }
    }
}
