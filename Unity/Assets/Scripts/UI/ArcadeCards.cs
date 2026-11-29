using System;
using System.Collections.Generic;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.UI
{
    /// The HUD's icons: white silhouettes (Resources/UI/Icons, cut from one Higgsfield sheet —
    /// blender/previews/ui_options/icons_sheet.png) tinted where they're used.
    public static class Icons
    {
        /// Shrinks `text` to fit its box, from `max` down to `min` points (best fit only works
        /// on wrapped, truncated text).
        public static void Fit(Text text, int min, int max)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = min; text.resizeTextMaxSize = max;
        }

        static readonly Dictionary<string, Sprite> cache = new();

        public static Sprite Get(string name)
        {
            if (cache.TryGetValue(name, out var s)) return s;
            var tex = Resources.Load<Texture2D>($"UI/Icons/{name}");
            // (the events' own icons are painted in code: EventIcons)
            s = tex ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f)) : EventIcons.Paint(name);
            cache[name] = s;
            return s;
        }

        public static Image Place(Transform parent, string name, Color color, Vector2 anchor, Vector2 pos, float size)
        {
            var img = new GameObject($"Icon {name}").AddComponent<Image>();
            img.transform.SetParent(parent, false);
            img.sprite = Get(name); img.color = color; img.raycastTarget = false; img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(size, size);
            return img;
        }
    }

    /// The yardage card, top left under the scoreboard (the user's pick, option A "Arcade"):
    /// the distance huge with a red flag, the club in hand on a yellow pill, and three rows — how
    /// far it plays (uphill adds), the wind with its arrow, and the lie. On the green the rows
    /// read the putt instead: slope, break, lie.
    public sealed class YardageCard
    {
        public const float Width = 460, Height = 430;
        public readonly RectTransform Root;
        readonly Text number, unit, caption, club;
        readonly Image clubIcon;
        readonly Row[] rows = new Row[3];

        sealed class Row
        {
            public Image Icon, Arrow;
            public Text Label, Value, Note;
        }

        static readonly Color RowFill = new(0.10f, 0.24f, 0.66f, 1f);
        static readonly Color NoteGreen = UiKit.Hex("7CF07A");

        public YardageCard(Transform parent, Vector2 topLeft, Sprite arrow)
        {
            Root = UiKit.Pill(parent, "Shot card", UiKit.ArcadeBlue, new Vector2(0, 1), Vector2.zero, new Vector2(Width, Height), out var fill, 5f, false);
            Root.pivot = new Vector2(0, 1); Root.anchoredPosition = topLeft;
            foreach (var img in Root.GetComponentsInChildren<Image>()) img.sprite = UiKit.RoundedLarge;
            var f = fill.rectTransform;

            number = UiKit.Label(f, "Distance", 124, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, 0), new Vector2(300, 140), UiKit.Display);
            number.rectTransform.pivot = new Vector2(0, 1); number.color = Color.white;
            unit = UiKit.Label(f, "Unit", 40, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(140, 46), UiKit.Display);
            unit.rectTransform.pivot = new Vector2(0, 1); unit.color = Color.white;
            caption = UiKit.Label(f, "Caption", 30, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(170, 40), UiKit.Display);
            caption.rectTransform.pivot = new Vector2(0, 1); caption.color = Color.white;
            Icons.Place(f, "flag", UiKit.Hex("E8352F"), new Vector2(1, 1), new Vector2(-52, -58), 78);

            var pill = UiKit.Pill(f, "Club pill", UiKit.ArcadeYellow, new Vector2(0.5f, 1), new Vector2(0, -176), new Vector2(Width - 44, 62), out var pillFill, 3f);
            clubIcon = Icons.Place(pillFill.transform, "iron", UiKit.ArcadeInk, new Vector2(0, 0.5f), new Vector2(38, 0), 44);
            club = UiKit.Label(pillFill.transform, "Club", 34, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, new Vector2(72, 0), Vector2.zero, UiKit.Display, false);
            club.rectTransform.offsetMax = new Vector2(-12, 0); club.color = UiKit.ArcadeInk;
            Icons.Fit(club, 20, 34);

            for (int i = 0; i < rows.Length; i++)
            {
                var r = rows[i] = new Row();
                var bar = UiKit.Pill(f, $"Row {i}", RowFill, new Vector2(0.5f, 1), new Vector2(0, -250 - i * 64), new Vector2(Width - 44, 56), out var barFill, 2.5f);
                var bt = barFill.transform;
                r.Icon = Icons.Place(bt, "wind", Color.white, new Vector2(0, 0.5f), new Vector2(34, 0), 36);
                r.Label = UiKit.Label(bt, "Label", 27, TextAnchor.MiddleLeft, new Vector2(0, 0), new Vector2(0, 1), new Vector2(66, 0), new Vector2(200, 0), UiKit.Display, false);
                r.Label.rectTransform.pivot = new Vector2(0, 0.5f); r.Label.color = Color.white;
                r.Value = UiKit.Label(bt, "Value", 30, TextAnchor.MiddleRight, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-96, 0), new Vector2(240, 0), UiKit.Display, false);
                r.Value.rectTransform.pivot = new Vector2(1, 0.5f); r.Value.color = Color.white;
                r.Note = UiKit.Label(bt, "Note", 26, TextAnchor.MiddleRight, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-18, 0), new Vector2(76, 0), UiKit.Display, false);
                r.Note.rectTransform.pivot = new Vector2(1, 0.5f); r.Note.color = NoteGreen;
                r.Arrow = new GameObject("Arrow").AddComponent<Image>();
                r.Arrow.transform.SetParent(bt, false);
                r.Arrow.sprite = arrow; r.Arrow.color = Color.white; r.Arrow.raycastTarget = false;
                var at = r.Arrow.rectTransform; at.anchorMin = at.anchorMax = new Vector2(1, 0.5f); at.anchoredPosition = new Vector2(-50, 0); at.sizeDelta = new Vector2(34, 34);
                r.Arrow.enabled = false;
            }
        }

        public void SetDistance(double amount, string unitText, string captionText)
        {
            number.text = $"{amount:F0}";
            unit.text = unitText.ToUpperInvariant();
            caption.text = captionText.ToUpperInvariant();
            float x = 20 + Mathf.Min(300, number.preferredWidth) + 12;
            unit.rectTransform.anchoredPosition = new Vector2(x, -54);
            caption.rectTransform.anchoredPosition = new Vector2(x, -96);
        }

        public void SetClub(string text, bool putter)
        {
            club.text = text.ToUpperInvariant();
            clubIcon.sprite = Icons.Get(putter ? "putter" : "iron");
        }

        /// A row: its icon, label and value; `note` in green at the end (the uphill yards), or
        /// an arrow turned `arrowDegrees` (the wind) — one or the other.
        public void SetRow(int i, string icon, string label, string value, string note = null, float? arrowDegrees = null)
        {
            var r = rows[i];
            r.Icon.sprite = Icons.Get(icon);
            r.Label.text = label.ToUpperInvariant();
            r.Value.text = value.ToUpperInvariant();
            r.Note.text = note ?? "";
            r.Arrow.enabled = arrowDegrees.HasValue && note == null;
            if (arrowDegrees.HasValue) r.Arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, -arrowDegrees.Value);
            // with nothing at the end the value takes the room
            r.Value.rectTransform.anchoredPosition = new Vector2(note == null && !arrowDegrees.HasValue ? -22 : -96, 0);
        }
    }

    /// After the strike (option A): the grade on a badge, the shape on a pill, six tiles —
    /// swing speed, backswing, tempo, face, carry, total — and a little top-down picture of the
    /// ball's line bending away from the straight one to the flag. Carry and total fill in as
    /// the ball comes down and runs out; the line draws as it flies.
    public sealed class SwingCard : MonoBehaviour
    {
        public const float Width = 440, Height = 700;
        RectTransform root, curvePanel;
        Image badge;
        Text grade, shape;
        readonly List<(Image icon, Text title, Text value)> tiles = new();
        readonly List<Image> line = new(), edge = new(), aim = new();
        RectTransform flag, ball;
        static readonly Color Fairway = UiKit.Hex("5DBB4A"), FairwayLight = UiKit.Hex("78CF5C");

        public static SwingCard Create(Transform parent, float margin)
        {
            var root = UiKit.Pill(parent, "Swing card", UiKit.ArcadeBlue, new Vector2(1, 1), Vector2.zero, new Vector2(Width, Height), out var fill, 5f, false);
            root.pivot = new Vector2(1, 1); root.anchoredPosition = new Vector2(-margin, -margin);
            foreach (var img in root.GetComponentsInChildren<Image>()) img.sprite = UiKit.RoundedLarge;
            var c = root.gameObject.AddComponent<SwingCard>();
            c.root = root;
            var f = fill.rectTransform;
            var badgeRoot = UiKit.Pill(f, "Grade", UiKit.ArcadeYellow, new Vector2(0.5f, 1), new Vector2(0, -58), new Vector2(Width - 44, 82), out c.badge, 4f);
            Icons.Place(c.badge.transform, "star", UiKit.ArcadeInk, new Vector2(0, 0.5f), new Vector2(46, 0), 46);
            c.grade = UiKit.Chunky(c.badge.transform, "Word", 46, UiKit.ArcadeInk, new Color(1, 1, 1, 0.0f), 0f);
            c.grade.rectTransform.offsetMin = new Vector2(40, 0);
            var shapeRoot = UiKit.Pill(f, "Shape", UiKit.Hex("2A84E6"), new Vector2(0.5f, 1), new Vector2(0, -140), new Vector2(230, 56), out var shapeFill, 3f);
            c.shape = UiKit.Label(shapeFill.transform, "Shape", 30, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, UiKit.Display, false);
            c.shape.color = Color.white;
            const float tw = (Width - 44 - 12) / 2f, th = 98;
            for (int i = 0; i < 6; i++)
            {
                float x = (i % 2 == 0 ? -1 : 1) * (tw / 2 + 6), y = -186 - (i / 2) * (th + 12) - th / 2;
                var tile = UiKit.Panel(f, $"Tile {i}", Color.white, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(x, y), new Vector2(tw, th));
                tile.sprite = UiKit.RoundedLarge; tile.rectTransform.pivot = new Vector2(0.5f, 0.5f); tile.raycastTarget = false;
                var disc = UiKit.Panel(tile.transform, "Disc", UiKit.ArcadeBlue, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(38, 0), new Vector2(54, 54));
                disc.sprite = UiKit.Circle; disc.type = Image.Type.Simple; disc.raycastTarget = false; disc.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                var icon = Icons.Place(disc.transform, "speed", Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, 36);
                var title = UiKit.Label(tile.transform, "Title", 19, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(1, 1), new Vector2(72, -14), new Vector2(-80, 26), UiKit.Display, false);
                title.rectTransform.pivot = new Vector2(0, 1); title.rectTransform.sizeDelta = new Vector2(-80, 26); title.color = UiKit.ArcadeBlue;
                Icons.Fit(title, 12, 19);
                var value = UiKit.Label(tile.transform, "Value", 31, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(1, 1), new Vector2(72, -42), new Vector2(-80, 44), UiKit.Display, false);
                value.rectTransform.pivot = new Vector2(0, 1); value.rectTransform.sizeDelta = new Vector2(-80, 44); value.color = UiKit.ArcadeInk;
                Icons.Fit(value, 18, 31);
                c.tiles.Add((icon, title, value));
            }
            // the ball's line from above
            var panel = UiKit.Panel(f, "Curve", Fairway, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22 + 80), new Vector2(Width - 44, 160));
            panel.sprite = UiKit.RoundedLarge; panel.rectTransform.pivot = new Vector2(0.5f, 0.5f); panel.raycastTarget = false;
            var stripe = UiKit.Panel(panel.transform, "Fairway", FairwayLight, new Vector2(0, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(-40, 70));
            stripe.sprite = UiKit.RoundedLarge; stripe.raycastTarget = false;
            c.curvePanel = panel.rectTransform;
            c.flag = Icons.Place(panel.transform, "flag", UiKit.Hex("E8352F"), new Vector2(0.5f, 0.5f), Vector2.zero, 40).rectTransform;
            var b = UiKit.Panel(panel.transform, "Ball", Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 18));
            b.sprite = UiKit.Circle; b.type = Image.Type.Simple; b.raycastTarget = false;
            c.ball = b.rectTransform;
            root.gameObject.SetActive(false);
            return c;
        }

        public void Show(string gradeText, Color gradeColor, string shapeText, (string icon, string title, string value)[] items)
        {
            gameObject.SetActive(true);
            grade.text = gradeText; badge.color = gradeColor;
            shape.text = shapeText;
            for (int i = 0; i < tiles.Count; i++)
            {
                bool on = i < items.Length;
                tiles[i].title.transform.parent.gameObject.SetActive(on);
                if (!on) continue;
                tiles[i].icon.sprite = Icons.Get(items[i].icon);
                tiles[i].title.text = items[i].title.ToUpperInvariant();
                tiles[i].value.text = items[i].value.ToUpperInvariant();
            }
            SetCurve(null, 0, 0, 0);
        }

        public void SetTile(int i, string value) { if (i < tiles.Count) tiles[i].value.text = value.ToUpperInvariant(); }

        public void Hide() => gameObject.SetActive(false);

        /// The line so far: `points` are (along the aim, right of it) in yards from the ball; the
        /// first `count` have been flown. `reach` is how far down the aim the picture spans and
        /// `target` how far down it the flag stands (where a straight one would have come down).
        public void SetCurve(IList<Vector2> points, int count, float reach, float target)
        {
            var size = curvePanel.rect.size;
            float halfW = size.x / 2 - 34, halfH = size.y / 2 - 24;
            reach = Mathf.Max(reach, 1f);
            float widest = 6f;
            if (points != null) foreach (var p in points) widest = Mathf.Max(widest, Mathf.Abs(p.y));
            // across is stretched to show the bend (a 10-yard fade has to read), within the panel
            float across = Mathf.Min(halfH / widest, 2.2f * (2 * halfW) / reach);
            Vector2 At(Vector2 p) => new(-halfW + 2 * halfW * Mathf.Clamp01(p.x / reach), -Mathf.Clamp(p.y * across, -halfH, halfH));
            // the straight line to the flag, dashed
            int dashes = 14;
            for (int i = 0; i < dashes; i++)
            {
                var a = new Vector2(-halfW + 2 * halfW * (target / reach) * i / dashes, 0);
                var b = new Vector2(-halfW + 2 * halfW * (target / reach) * (i + 0.55f) / dashes, 0);
                Stretch(Bar(aim, i, new Color(1, 1, 1, 0.55f)), a, b, 4f);
            }
            for (int i = dashes; i < aim.Count; i++) aim[i].gameObject.SetActive(false);
            flag.anchoredPosition = new Vector2(-halfW + 2 * halfW * Mathf.Clamp01(target / reach) + 12, 18);
            int n = 0;
            if (points != null)
                for (int i = 1; i < Mathf.Min(count, points.Count); i++, n++)
                {
                    var a = At(points[i - 1]); var b = At(points[i]);
                    Stretch(Bar(edge, n, new Color(UiKit.ArcadeInk.r, UiKit.ArcadeInk.g, UiKit.ArcadeInk.b, 0.6f)), a, b, 10f);
                    Stretch(Bar(line, n, Color.white), a, b, 6f);
                }
            for (int i = n; i < line.Count; i++) { line[i].gameObject.SetActive(false); edge[i].gameObject.SetActive(false); }
            foreach (var l in line) l.transform.SetAsLastSibling();
            ball.SetAsLastSibling(); flag.SetAsLastSibling();
            ball.anchoredPosition = points != null && count > 0 ? At(points[Mathf.Min(count, points.Count) - 1]) : new Vector2(-halfW, 0);
        }

        Image Bar(List<Image> pool, int i, Color c)
        {
            while (pool.Count <= i)
            {
                var img = UiKit.Panel(curvePanel, "Line", Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one, false);
                img.raycastTarget = false; pool.Add(img);
            }
            pool[i].color = c; pool[i].gameObject.SetActive(true);
            return pool[i];
        }

        static void Stretch(Image bar, Vector2 a, Vector2 b, float thickness)
        {
            var rt = bar.rectTransform;
            var d = b - a;
            rt.anchoredPosition = (a + b) / 2; rt.sizeDelta = new Vector2(d.magnitude + thickness * 0.6f, thickness);
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }
    }

    /// The venue's scorebook for handheld rounds, multiplayer rounds, and Daily Hole in One.
    public sealed class RoundCard
    {
        public readonly RectTransform Root;
        public HoldButton PlayAgain { get; private set; }
        public HoldButton Menu { get; private set; }
        public HoldButton NextHole { get; private set; }

        public struct Highlight { public string Icon, Title, Value; }
        public struct Row
        {
            public string Name;
            public Color Color;
            public int?[] Strokes;
            /// A contest may supply points or measurements in place of strokes.
            public string[] Cells;
        }

        const float Width = 1160, Inset = 28, Inner = Width - 2 * Inset;
        static readonly Vector2 Center = new(.5f, .5f);

        public RoundCard(Transform parent, string title, string headline, int[] holes, int[] pars, int?[] strokes,
            int total, int toPar, Highlight[] highlights, bool nextHole, Row[] players = null, string againLabel = null,
            bool showTotal = true, MapSkin skin = null, bool showRoundActions = true)
        {
            skin ??= MapSkin.Golf(null);
            players ??= new[] { new Row { Name = string.IsNullOrEmpty(MapSkin.LocalName) ? "Player" : MapSkin.LocalName, Color = skin.Accent, Strokes = strokes } };
            Root = BrandUi.Layer(parent, "Scorecard", new Color(.025f, .07f, .12f, .38f)).rectTransform;
            var fit = Club.Box(Root, "Scorebook fit", Center, Center, Center, Vector2.zero, new Vector2(Width, 0));
            var sheet = Club.Fill(fit, "Round card");
            skin.CardSurface(sheet, "Scorebook", 44, true);
            var header = BrandUi.Box(sheet, "Header", Inset, Inset, Inner, 132);
            skin.CardSurface(header, "Header surface", 28);
            TextAt(header, "Title", title.ToUpperInvariant(), 26, 10, Inner - 52, 42, 29, BrandUi.SemiBold, skin.Cream);
            TextAt(header, "Headline", headline ?? ToParWords(toPar), 26, 43, Inner - 52, 76, 65, BrandUi.ExtraBoldItalic, skin.Accent);

            float y = Inset + 158;
            // Cap each group at nine holes so values remain legible on an upright phone.
            for (int from = 0; from < holes.Length; from += 9)
            {
                int count = Math.Min(9, holes.Length - from);
                DrawTable(sheet, skin, y, from, count, holes, pars, players);
                y += 46 + players.Length * 58 + 52 + 18;
            }

            if (players.Length == 1 && showTotal)
            {
                var totals = BrandUi.Box(sheet, "Total", Inset, y, Inner, 62);
                Club.Paint(totals, "Fill", Color.Lerp(skin.Cream, skin.Frame, .55f), 18);
                TextAt(totals, "Strokes", $"{total} strokes", 20, 0, Inner / 2, 62, 38, BrandUi.ExtraBold, skin.Ink);
                TextAt(totals, "To par", GolfArcade.Course.Scorecard.FormatToPar(toPar), Inner / 2, 0,
                    Inner / 2 - 20, 62, 38, BrandUi.ExtraBold, skin.Ink, TextAnchor.MiddleRight);
                y += 78;
            }

            if (highlights != null && highlights.Length > 0)
            {
                const float gap = 12, height = 100;
                int columns = Math.Min(3, highlights.Length);
                float width = (Inner - (columns - 1) * gap) / columns;
                for (int i = 0; i < highlights.Length; i++)
                {
                    var item = highlights[i];
                    var tile = BrandUi.Box(sheet, "Highlight " + i, Inset + i % columns * (width + gap), y + i / columns * (height + gap), width, height);
                    Club.Paint(tile, "Fill", Color.Lerp(skin.Cream, skin.Top, .09f), 18);
                    Icons.Place(tile, item.Icon, skin.Ink, new Vector2(0, .5f), new Vector2(38, 0), 34);
                    TextAt(tile, "Label", item.Title.ToUpperInvariant(), 68, 7, width - 78, 36, 24, BrandUi.SemiBold, skin.Ink);
                    TextAt(tile, "Value", item.Value, 68, 40, width - 78, 52, 37, BrandUi.ExtraBold, skin.Ink);
                }
                y += ((highlights.Length + columns - 1) / columns) * (height + gap);
            }
            if (nextHole)
            {
                NextHole = Button("Next hole", "Next hole", Inset, Inner, true);
                y += 84;
            }
            if (showRoundActions)
            {
                float half = (Inner - 14) / 2;
                PlayAgain = Button("Play again", againLabel ?? "Play again", Inset, half, !nextHole);
                Menu = Button("Main menu", "Main menu", Inset + half + 14, half, false);
                y += 84;
            }
            fit.sizeDelta = new Vector2(Width, y + Inset);
            fit.gameObject.AddComponent<RoundCardFit>().Apply();
            Club.Enter(sheet, 0);

            HoldButton Button(string name, string label, float x, float w, bool primary)
            {
                const float height = 70;
                var slot = BrandUi.Box(sheet, name + " slot", x, y, w, height);
                var button = skin.Action(slot, name, primary, height, out var face);
                ((RectTransform)button.transform).sizeDelta = new Vector2(w, height);
                TextAt(face, "Title", label, 16, 0, w - 32, height, 38, BrandUi.ExtraBoldItalic, skin.Ink, TextAnchor.MiddleCenter);
                FocusItem.Mark(button, primary);
                return button;
            }
        }

        static void DrawTable(Transform sheet, MapSkin skin, float y, int from, int count, int[] holes, int[] pars, Row[] players)
        {
            const float nameW = 228, headH = 46, parH = 52, rowH = 58;
            float cellW = (Inner - nameW) / count;
            var table = BrandUi.Box(sheet, "Hole scores", Inset, y, Inner, headH + parH + players.Length * rowH);
            Club.Paint(table, "Paper", Color.Lerp(skin.Cream, Color.white, .45f), 19);
            var headings = BrandUi.Box(table, "Column headings", 0, 0, Inner, headH);
            Club.Paint(headings, "Tint", Color.Lerp(skin.Cream, skin.Top, .17f), 16);
            TextAt(headings, "Hole", "HOLE", 22, 0, nameW - 22, headH, 25, BrandUi.SemiBold, skin.Ink);
            TextAt(table, "Par", "PAR", 22, headH, nameW - 22, parH, 25, BrandUi.SemiBold, skin.Ink);
            for (int c = 0; c < count; c++)
            {
                float x = nameW + c * cellW;
                Cell(headings, holes[from + c].ToString(), x, 0, headH, 26, BrandUi.SemiBold);
                Cell(table, pars[from + c].ToString(), x, headH, parH, 29, BrandUi.Medium);
            }
            for (int r = 0; r < players.Length; r++)
            {
                var player = players[r];
                var row = BrandUi.Box(table, "Player " + r, 0, headH + parH + r * rowH, Inner, rowH);
                if (r % 2 == 0) Club.Paint(row, "Tint", Color.Lerp(skin.Cream, skin.Top, .08f), 12);
                var mark = BrandUi.Box(row, "Player color", 14, 14, 7, 30);
                Club.Paint(mark, "Color", player.Color, 4);
                TextAt(row, "Player", player.Name, 32, 0, nameW - 40, rowH, 34, BrandUi.SemiBold, skin.Ink);
                for (int c = 0; c < count; c++)
                {
                    int i = from + c;
                    float x = nameW + c * cellW;
                    string value = "–";
                    if (player.Cells != null)
                    {
                        if (i < player.Cells.Length) value = player.Cells[i] ?? "–";
                    }
                    else if (player.Strokes != null && i < player.Strokes.Length && player.Strokes[i] is int n)
                    {
                        int delta = n - pars[i];
                        float badge = Mathf.Min(cellW - 10, 44);
                        if (delta != 0)
                        {
                            var chip = BrandUi.Box(row, "To par marker", x + (cellW - badge) / 2, 8, badge, 42);
                            Club.Paint(chip, "Tint", delta < 0 ? Color.Lerp(skin.Cream, skin.Accent, .48f) : UiKit.Hex("FFD2BF"), delta < 0 ? 21 : 11);
                        }
                        value = n.ToString();
                    }
                    Cell(row, value, x, 0, rowH, 33, BrandUi.ExtraBold);
                }
            }

            void Cell(Transform parent, string value, float x, float top, float height, int size, Font font) =>
                TextAt(parent, "Cell", value, x + 3, top, cellW - 6, height, size, font, skin.Ink, TextAnchor.MiddleCenter);
        }

        static Text TextAt(Transform root, string name, string text, float x, float y, float w, float h, int size, Font font,
            Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var label = Club.Words(BrandUi.Box(root, name, x, y, w, h), "Text", text, font, size, color, align);
            Icons.Fit(label, Mathf.Min(15, size), size);
            return label;
        }

        public static string ToParWords(int toPar) => toPar == 0 ? "Even par" : toPar < 0 ? $"{-toPar} under par" : $"{toPar} over par";
        public void Destroy()
        {
            if (!Root) return;
            Root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(Root.gameObject);
        }
    }

    sealed class RoundCardFit : MonoBehaviour
    {
        Canvas canvas;
        void LateUpdate() => Apply();

        internal void Apply()
        {
            var content = (RectTransform)transform;
            var area = (RectTransform)content.parent;
            var size = area.rect.size;
            if (OffscreenSize.Override is Vector2Int capture)
            {
                if (!canvas) canvas = GetComponentInParent<Canvas>();
                if (canvas) size = (Vector2)capture / Mathf.Max(.1f, canvas.scaleFactor);
            }
            if (size.x <= 0 || size.y <= 0) return;
            // Handheld has its own SwiftUI action at the bottom and a clear lane for the unlock at the top.
            bool portrait = size.x < size.y;
            bool handheld = Hud.ReservedBottom > 0 && portrait;
            float margin = handheld ? 166 : portrait ? 36 : size.y * .22f;
            float width = portrait ? size.x - 52 : size.x * .64f;
            float scale = Mathf.Clamp(Mathf.Min(width / content.rect.width,
                (size.y - 2 * margin) / content.rect.height), .1f, 2f);
            content.localScale = Vector3.one * scale;
        }
    }

    /// A card arriving: in from a little under its size with an overshoot, over a quarter of a
    /// second.
    sealed class CardPop : MonoBehaviour
    {
        public float Size = 1f;
        float start = -1;

        void OnEnable() { start = Time.unscaledTime; Tick(); }
        void Update() => Tick();

        void Tick()
        {
            float u = Mathf.Clamp01((Time.unscaledTime - start) / 0.28f);
            float s = Mathf.Lerp(0.82f, 1f, 1f - Mathf.Pow(1f - u, 3f)) + 0.06f * Mathf.Sin(u * Mathf.PI);
            transform.localScale = Vector3.one * s * Size;
            if (u >= 1) { transform.localScale = Vector3.one * Size; enabled = false; }
        }
    }
}
