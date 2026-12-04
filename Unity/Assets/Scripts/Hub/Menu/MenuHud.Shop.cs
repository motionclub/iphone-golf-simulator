using System;
using System.Collections.Generic;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace GolfArcade.Hub.Menu
{
    /// ITEM SHOP (12-03, Adnan: "they have to 'purchase' it in the item shop aka just click claim, then they get it in their locker, same
    /// with cigar"; then "reference the fortnite item shop for how it should look, it should also display what the items look like and their
    /// effects in game"). The structure of a battle-royale item shop in our own look:
    ///   SHOP PAGE : a section heading over a row of big item tiles (the first one wide, featured), each on its own colour with the item's
    ///               cut-out render (work/candy-cane-cosmetics/shop/shop_renders.py), a name and type band, a NEW ribbon and a FREE / OWNED tag.
    ///               The page covers the plaza; no hero stands in it.
    ///   DETAIL    : picking a tile opens the item: the in-game clip of its effect looping big (Resources/Shop/fx_*.mp4), the item itself,
    ///               what it does in game, and one big button: CLAIM (free), then EQUIP IN LOCKER. Back closes it.
    /// Upright with no TV the tiles go two by two and the detail stacks (clip, item and name, words, button).
    /// The phone owns the claims (ItemShop in LockerCatalog.swift): opening the screen asks for them ("menuShop"), CLAIM sends
    /// "menuShopClaim" id, and every answer is "menuShopState".
    public sealed partial class MenuHud
    {
        [Serializable] public sealed class ShopItem { public string id, name, kind, picture, about, note; public bool claimed; }
        [Serializable] public sealed class ShopState { public ShopItem[] items; public int unclaimed; }

        /// The offers as the phone lists them (built before its answer; it fills names, words and claims in). Colours: the tile's top and foot.
        sealed class ShopOffer
        {
            public string id, name, kind, picture, fx, about, note, section; public Color top, foot;
        }
        static readonly ShopOffer[] ShopOffers =
        {
            new ShopOffer { id = "racket.candycane", name = "Candy Cane Racket", kind = "TENNIS RACKET", picture = "item_racket_candycane", fx = "fx_racket_candycane", section = "equipment",
                about = "A frozen candy rope trails every shot you hit, out to the net, and each hit bursts into peppermint sparkles.",
                note = "Looks only: plays exactly like the standard racket.", top = Hex("F0475C"), foot = Hex("6E0C22") },
            new ShopOffer { id = "party.candycane", name = "Candy Cane Club", kind = "GOLF CLUB", picture = "item_club_candycane", fx = "fx_club_candycane", section = "equipment",
                about = "Your swing leaves a candy-stripe trail behind the ball, and a present pops up where it stops, then bursts open.",
                note = "Looks only: plays exactly like the standard clubs.", top = Hex("37C478"), foot = Hex("0B4434") },
            new ShopOffer { id = "bowl.candycane", name = "Candy Cane Ball", kind = "BOWLING BALL", picture = "item_bowl_candycane", fx = "fx_bowl_candycane", section = "equipment",
                about = "Bowl a giant candy cane down the lane. It frosts the boards as it rolls, and a present bursts open at the pins.",
                note = "Looks only: rolls exactly like the club ball.", top = Hex("58C2F5"), foot = Hex("13357F") },
            new ShopOffer { id = "cigar", name = "Cigar", kind = "FACE ITEM", picture = "item_cigar", fx = "fx_cigar", section = "body",
                about = "A big cartoon cigar that really smokes: your player lights it, puffs away and taps off the ash.",
                note = "Worn on your player in the Plaza and the menu.", top = Hex("F0AE45"), foot = Hex("5E2A0C") },
        };
        static Color Hex(string s) { ColorUtility.TryParseHtmlString("#" + s, out var c); return c; }

        sealed class ShopTile
        {
            public ShopOffer offer; public RectTransform box, face, art, band; public RawImage pic; public Text name, kind, price; public Image priceBack, ring;
            public GameObject ribbon; public MenuItem item; public bool claimed;
        }
        readonly List<ShopTile> shopTiles = new List<ShopTile>();
        RectTransform shopPage, shopGrid, shopDetail, shopHead, detailClipBox, detailArtBox, detailWords; Text shopNote, detailName, detailKind, detailAbout, detailNote, detailButtonText, detailCrumb;
        RawImage detailClip, detailArt; GolfArcade.Tennis.UiGradient detailArtGrad; Image detailArtBack, detailButtonBack, detailButtonRing; RectTransform detailButton; MenuItem detailItem;
        VideoPlayer shopVideo; RenderTexture shopVideoRT;
        ShopState shop; ShopOffer detailFor;
        public bool ShopDetailOpen => detailFor != null;
        public string ShopDetailId => detailFor?.id;

        void BuildShop(RectTransform r)
        {
            shopPage = BrandUi.Box(r, "Shop page", 0, 0, 1920, 1080);
            var dim = BrandUi.Layer(shopPage, "Dim", Color.white);   // (the gradient multiplies the image's colour)
            GolfArcade.Tennis.UiGradient.On(dim, new Color(.04f, .11f, .32f, .985f), new Color(.01f, .035f, .13f, 1f));

            // ---- the shop page: heading, the section, the tiles
            shopGrid = BrandUi.Fill(shopPage, "Grid");
            shopHead = BrandUi.Box(shopGrid, "Head", 0, 0, 1920, 300);
            BrandUi.Word(BrandUi.Box(shopHead, "Title", Left, 150, 900, 110), "Text", "ITEM SHOP", BrandUi.ExtraBoldItalic, 92, BrandColors.White);
            var section = BrandUi.Box(shopHead, "Section", Left + 4, 252, 900, 44);
            BrandUi.Word(BrandUi.Box(section, "Name", 0, 0, 420, 44), "Text", "PEPPERMINT PARTY", BrandUi.ExtraBoldItalic, 34, BrandColors.Gold);
            shopNote = BrandUi.Word(BrandUi.Box(section, "Note", 360, 4, 560, 40), "Text", "ALL FREE · CLAIM THEM FOR YOUR LOCKER", BrandUi.SemiBold, 26, BrandUi.WhiteA(.85f));
            foreach (var o in ShopOffers) shopTiles.Add(MakeShopTile(shopGrid, o));

            // ---- the detail: the clip, the item, its words, the button
            shopDetail = BrandUi.Fill(shopPage, "Detail");
            detailCrumb = BrandUi.Word(BrandUi.Box(shopDetail, "Crumb", Left + 4, 160, 900, 40), "Text", "ITEM SHOP  /  PEPPERMINT PARTY", BrandUi.SemiBold, 26, BrandColors.Gold);
            detailClipBox = BrandUi.Box(shopDetail, "Clip", 0, 0, 1076, 605);
            BrandUi.Layer(detailClipBox, "Frame", Color.white);
            detailClip = BrandUi.Box(detailClipBox, "Video", 6, 6, 1064, 593).gameObject.AddComponent<RawImage>(); detailClip.raycastTarget = false; detailClip.color = Color.black;
            var live = BrandUi.Box(detailClipBox, "In game", 0, -50, 220, 50);   // a tab on the clip's top edge (clear of the game's own HUD in it)
            BrandUi.Slant(live, "Back", BrandColors.Gold);
            BrandUi.Word(live, "Text", "IN GAME", BrandUi.ExtraBoldItalic, 26, BrandColors.NavyInk, TextAnchor.MiddleCenter);
            detailArtBox = BrandUi.Box(shopDetail, "Item", 0, 0, 300, 300);
            detailArtBack = BrandUi.Layer(detailArtBox, "Back", Color.white);
            detailArtGrad = GolfArcade.Tennis.UiGradient.On(detailArtBack, Color.white, Color.white);
            GolfArcade.Tennis.UiGradient.On(BrandUi.Layer(detailArtBox, "Shine", Color.white), BrandUi.WhiteA(.22f), BrandUi.WhiteA(0));
            detailArt = BrandUi.Box(detailArtBox, "Render", 0, 0, 300, 300).gameObject.AddComponent<RawImage>(); detailArt.raycastTarget = false;
            var edge = BrandUi.Layer(detailArtBox, "Edge", Color.clear).gameObject.AddComponent<Outline>(); edge.effectColor = Color.white; edge.effectDistance = new Vector2(4, -4);
            detailWords = BrandUi.Box(shopDetail, "Words", 0, 0, 640, 600);
            detailName = BrandUi.Word(BrandUi.Box(detailWords, "Name", 0, 0, 640, 96), "Text", "", BrandUi.ExtraBoldItalic, 76, BrandColors.White);
            detailKind = BrandUi.Word(BrandUi.Box(detailWords, "Kind", 4, 96, 640, 40), "Text", "", BrandUi.SemiBold, 30, BrandColors.Gold);
            detailAbout = BrandUi.Label(BrandUi.Box(detailWords, "About", 4, 156, 636, 200), "Text", "", BrandUi.Medium, 34, new Color(.93f, .95f, .99f), TextAnchor.UpperLeft);
            detailAbout.horizontalOverflow = HorizontalWrapMode.Wrap; detailAbout.verticalOverflow = VerticalWrapMode.Overflow; detailAbout.lineSpacing = .96f;
            detailNote = BrandUi.Label(BrandUi.Box(detailWords, "Note", 4, 366, 636, 40), "Text", "", BrandUi.MediumItalic, 26, BrandUi.WhiteA(.7f), TextAnchor.UpperLeft);
            detailNote.horizontalOverflow = HorizontalWrapMode.Wrap;
            detailButton = BrandUi.Box(detailWords, "Button", 0, 450, 560, 108);
            var face = BrandUi.Fill(detailButton, "Face");
            detailButtonBack = BrandUi.Slant(face, "Fill", BrandColors.Gold);
            detailButtonRing = BrandUi.Slant(face, "Ring", Color.clear);
            var ringOutline = detailButtonRing.gameObject.AddComponent<Outline>(); ringOutline.effectColor = Color.white; ringOutline.effectDistance = new Vector2(5, -5);
            detailButtonText = BrandUi.Word(face, "Text", "CLAIM · FREE", BrandUi.ExtraBoldItalic, 48, BrandColors.NavyInk, TextAnchor.MiddleCenter);
            detailItem = Item(detailButton, face, "shop-claim", "Claim", ShopButton, 0);
            detailItem.glow = g => { bool on = g > .35f; detailButtonRing.color = on ? BrandUi.WhiteA(.001f) : Color.clear; ringOutline.enabled = on; };
            ringOutline.enabled = false;
            shopDetail.gameObject.SetActive(false);

            shopVideoRT = new RenderTexture(640, 360, 0) { name = "Shop clip" };
            shopVideo = shopPage.gameObject.AddComponent<VideoPlayer>();
            shopVideo.playOnAwake = false; shopVideo.isLooping = true; shopVideo.audioOutputMode = VideoAudioOutputMode.None;
            shopVideo.renderMode = VideoRenderMode.RenderTexture; shopVideo.targetTexture = shopVideoRT; shopVideo.skipOnDrop = true;
            detailClip.texture = shopVideoRT;
            LayoutShop();
            PaintShop();
        }

        ShopTile MakeShopTile(RectTransform parent, ShopOffer o)
        {
            var t = new ShopTile { offer = o };
            t.box = BrandUi.Box(parent, "Tile " + o.id, 0, 0, 400, 620);
            t.face = BrandUi.Fill(t.box, "Face");
            var back = BrandUi.Layer(t.face, "Back", Color.white); GolfArcade.Tennis.UiGradient.On(back, o.top, o.foot);
            var shine = BrandUi.Layer(t.face, "Shine", Color.white); GolfArcade.Tennis.UiGradient.On(shine, BrandUi.WhiteA(.28f), BrandUi.WhiteA(0));
            ((RectTransform)shine.transform).anchorMin = new Vector2(0, .45f);
            t.art = BrandUi.Box(t.face, "Art", 0, 0, 400, 400);
            t.pic = t.art.gameObject.AddComponent<RawImage>(); t.pic.raycastTarget = false; t.pic.texture = Resources.Load<Texture2D>("Shop/" + o.picture);
            t.band = BrandUi.Box(t.face, "Band", 0, 0, 400, 150);
            BrandUi.Layer(t.band, "Ink", BrandUi.Ink(.78f));
            t.name = BrandUi.Word(BrandUi.Box(t.band, "Name", 22, 14, 360, 58), "Text", o.name, BrandUi.ExtraBoldItalic, 44, BrandColors.White);
            t.kind = BrandUi.Word(BrandUi.Box(t.band, "Kind", 24, 72, 300, 34), "Text", o.kind, BrandUi.SemiBold, 24, BrandColors.Gold);
            var price = BrandUi.Box(t.band, "Price", 0, 0, 160, 50);
            t.priceBack = BrandUi.Slant(price, "Back", BrandColors.Gold);
            t.price = BrandUi.Word(price, "Text", "FREE", BrandUi.ExtraBoldItalic, 30, BrandColors.NavyInk, TextAnchor.MiddleCenter);
            var ribbon = BrandUi.Box(t.face, "New", 18, 18, 120, 46); t.ribbon = ribbon.gameObject;
            BrandUi.Slant(ribbon, "Back", BrandColors.Gold);
            BrandUi.Word(ribbon, "Text", "NEW!", BrandUi.ExtraBoldItalic, 30, BrandColors.NavyInk, TextAnchor.MiddleCenter);
            t.ring = BrandUi.Layer(t.face, "Ring", Color.clear);
            var ol = t.ring.gameObject.AddComponent<Outline>(); ol.effectColor = Color.white; ol.effectDistance = new Vector2(6, -6); ol.enabled = false;
            var frame = BrandUi.Layer(t.face, "Frame", Color.clear).gameObject.AddComponent<Outline>(); frame.effectColor = BrandUi.WhiteA(.35f); frame.effectDistance = new Vector2(2, -2);
            string id = o.id;
            t.item = Item(t.box, t.face, "shop-item-" + o.id, o.name, () => OpenShopDetail(id), 0);
            t.item.glow = g => { bool on = g > .35f; t.ring.color = on ? BrandUi.WhiteA(.001f) : Color.clear; ol.enabled = on; t.face.localScale = Vector3.one * (1 + .03f * g); };
            return t;
        }

        /// Where everything sits: on the TV the tiles in one row (the first wide) and the detail side by side; upright two by two and stacked.
        void LayoutShop()
        {
            if (!shopPage) return;
            bool up = fitted.upright && fitted.w > 0;
            float w = up ? fitted.w : 1920, h = up ? fitted.h : 1080, top = up ? fitted.top : 0;
            shopPage.sizeDelta = new Vector2(w, h);
            shopHead.anchoredPosition = new Vector2(0, -(up ? top + 40 : 0));
            if (!up)
            {
                // one row: the featured tile 560 wide, three of 380, 24 apart, x 64..1856
                float x = Left, y = 330, th = 600;
                for (int i = 0; i < shopTiles.Count; i++) { float tw = i == 0 ? 560 : 380; PlaceTile(shopTiles[i], x, y, tw, th); x += tw + 24; }
                Place((RectTransform)detailCrumb.transform.parent, Left + 4, 168, 900, 40);
                Place(detailClipBox, 780, 266, 1076, 605);
                Place(detailArtBox, Left, 226, 210, 210); Place(detailArt.rectTransform, 0, 0, 210, 210);
                Place(detailWords, Left, 452, 680, 500);
                detailName.fontSize = 72; LayoutWords(680, 32, 100);
            }
            else
            {
                float tw = (w - 2 * Left - 24) / 2, th = tw * 1.22f, y = top + 400;
                for (int i = 0; i < shopTiles.Count; i++) PlaceTile(shopTiles[i], Left + (i % 2) * (tw + 24), y + (i / 2) * (th + 24), tw, th);
                Place((RectTransform)detailCrumb.transform.parent, Left + 4, top + 206, w - 2 * Left, 40);
                float cw = w - 2 * Left; Place(detailClipBox, Left, top + 300, cw, cw * 9 / 16);
                float y2 = top + 300 + cw * 9 / 16 + 36;
                Place(detailArtBox, Left, y2, 240, 240); Place(detailArt.rectTransform, 0, 0, 240, 240);
                Place(detailWords, Left, y2 + 264, cw, 700);
                detailName.fontSize = 72; LayoutWords(cw, 36, 120);
            }
            var clip = detailClip.rectTransform; clip.sizeDelta = detailClipBox.sizeDelta - new Vector2(12, 12);
        }
        static void Place(RectTransform rt, float x, float y, float w, float h) { rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(w, h); }
        void LayoutWords(float w, float aboutSize, float buttonH)
        {
            Place((RectTransform)detailName.transform.parent, 0, 0, w, 92);
            Place((RectTransform)detailKind.transform.parent, 4, 88, w, 40);
            detailAbout.fontSize = Mathf.RoundToInt(aboutSize);
            Place((RectTransform)detailAbout.transform.parent, 4, 138, w - 8, 170);
            Place((RectTransform)detailNote.transform.parent, 4, 300, w - 8, 40);
            Place(detailButton, 0, 384, Mathf.Min(600, w), buttonH);
        }
        void PlaceTile(ShopTile t, float x, float y, float w, float h)
        {
            Place(t.box, x, y, w, h);
            float band = Mathf.Clamp(h * .24f, 120, 150), art = Mathf.Min(w * (t == shopTiles[0] && w > 500 ? .98f : 1.02f), h - band - 6);
            Place(t.art, (w - art) / 2, (h - band - art) / 2 + 4, art, art);
            Place(t.band, 0, h - band, w, band);
            Place((RectTransform)t.name.transform.parent, 20, 12, w - 40, band * .42f);
            t.name.fontSize = w > 500 ? 48 : 40;
            Shrink(t.name, w - 40);
            Place((RectTransform)t.kind.transform.parent, 22, band * .5f, w - 200, band * .26f);
            Place((RectTransform)t.price.transform.parent, w - 168, band - 66, 150, 50);
        }
        static void Shrink(Text t, float room) { if (t.preferredWidth > room) t.fontSize = Mathf.Max(16, Mathf.FloorToInt(t.fontSize * room / t.preferredWidth)); }

        /// The shop screen opened: back to the tiles, and ask the phone which offers are claimed.
        void OpenShop()
        {
            if (detailFor != null) CloseShopDetail(false);
            LayoutShop();
            Send("menuShop", "");
        }

        void OpenShopDetail(string id)
        {
            if (!Leader) return;
            ShowShopDetail(id);
        }
        /// Test / capture hook too: the item's page, as a leader's pick would open it.
        public void ShowShopDetail(string id)
        {
            var o = Array.Find(ShopOffers, x => x.id == id); if (o == null) return;
            detailFor = o;
            shopGrid.gameObject.SetActive(false); shopDetail.gameObject.SetActive(true);
            var tex = Resources.Load<Texture2D>("Shop/" + o.picture);
            detailArt.texture = tex;
            detailArtGrad.Top = o.top; detailArtGrad.Bottom = o.foot; detailArtBack.SetVerticesDirty();
            var clip = Resources.Load<VideoClip>("Shop/" + o.fx);
            detailClip.color = clip ? Color.white : Color.black;
            if (clip) { shopVideo.Stop(); shopVideo.clip = clip; shopVideo.Play(); }
            PaintShop();
            SetHovered(detailItem);
        }
        public void CloseShopDetail(bool focusTile = true)
        {
            var was = detailFor; detailFor = null;
            if (shopVideo) shopVideo.Stop();
            if (shopDetail) shopDetail.gameObject.SetActive(false);
            if (shopGrid) shopGrid.gameObject.SetActive(true);
            if (focusTile && was != null) { var t = shopTiles.Find(x => x.offer == was); if (t != null) SetHovered(t.item); }
        }

        /// CLAIM (free) on an unclaimed item; once claimed the button takes you to the item in the Locker.
        void ShopButton()
        {
            if (!Leader || detailFor == null) return;
            var t = shopTiles.Find(x => x.offer == detailFor);
            if (t != null && !t.claimed) { Send("menuShopClaim", detailFor.id); return; }
            string section = detailFor.section, sport = detailFor.id == "party.candycane" ? "golf" : detailFor.id == "bowl.candycane" ? "bowling" : lockerSport;
            CloseShopDetail(false);
            Go(Locker); ShowLocker(section == "body" ? lockerSport : sport, section);
        }

        /// The phone's answer (menuShopState): names, words, and which are claimed.
        public void SetShop(string json)
        {
            ShopState s;
            try { s = JsonUtility.FromJson<ShopState>(json); } catch (Exception) { return; }
            if (s?.items == null) return;
            shop = s; PaintShop();
        }
        /// Test / capture hook: how many offers the screen shows as claimed.
        public int ShopClaimedCount { get { int n = 0; foreach (var t in shopTiles) if (t.claimed) n++; return n; } }

        void PaintShop()
        {
            int unclaimed = 0;
            foreach (var t in shopTiles)
            {
                ShopItem item = null;
                if (shop?.items != null) foreach (var it in shop.items) if (it.id == t.offer.id) item = it;
                bool sold = shop == null || item != null;
                if (t.box.gameObject.activeSelf != sold) t.box.gameObject.SetActive(sold);   // the phone no longer sells it
                if (!sold) continue;
                if (item != null && !string.IsNullOrEmpty(item.name)) t.name.text = item.name;
                t.claimed = item != null && item.claimed;
                if (!t.claimed) unclaimed++;
                t.price.text = t.claimed ? "OWNED" : "FREE";
                t.priceBack.color = t.claimed ? BrandColors.Success : BrandColors.Gold;
                t.price.color = t.claimed ? BrandColors.White : BrandColors.NavyInk;
                t.ribbon.SetActive(!t.claimed);
            }
            if (shopNote) shopNote.text = shop == null || unclaimed > 0 ? "ALL FREE · CLAIM THEM FOR YOUR LOCKER" : "ALL CLAIMED · FIND THEM IN YOUR LOCKER";
            if (detailFor != null)
            {
                var o = detailFor; var t = shopTiles.Find(x => x.offer == o);
                ShopItem item = null; if (shop?.items != null) foreach (var it in shop.items) if (it.id == o.id) item = it;
                detailName.text = item != null && !string.IsNullOrEmpty(item.name) ? item.name : o.name;
                Shrink(detailName, detailWords.sizeDelta.x);
                detailKind.text = (item != null && !string.IsNullOrEmpty(item.kind) ? item.kind : o.kind) + "   ·   PEPPERMINT PARTY";
                detailAbout.text = item != null && !string.IsNullOrEmpty(item.about) ? item.about : o.about;
                detailNote.text = item != null && !string.IsNullOrEmpty(item.note) ? item.note : o.note;
                bool owned = t != null && t.claimed;
                detailButtonText.text = owned ? "EQUIP IN LOCKER" : "CLAIM  ·  FREE";
                detailButtonBack.color = owned ? BrandColors.White : BrandColors.Gold;
                detailItem.label = owned ? "Equip in locker" : "Claim";
            }
        }
    }
}
