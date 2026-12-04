using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GolfArcade.Game;
using GolfArcade.Hub;
using GolfArcade.Hub.Menu;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.Tests
{
    /// LOCKER + SHOP 12-02 (Adnan: accessories are equipment, the sport pick bigger and clearer, the tiles easier to read and hit; the
    /// Clubhouse tab is a Shop). The locker is fed the picks the phone describes (LockerTV.swift's shape) and filmed on the TV (1920×1080)
    /// and on an upright phone with no TV. With LOCKER_OUT unset only the checks run.
    public class MenuLockerFilm
    {
        static string Out => Environment.GetEnvironmentVariable("LOCKER_OUT");
        GameObject host;
        [TearDown] public void Clean() { HubWorld.EditorDriven = false; HubWorld.PhoneOnly = false; if (host) Object.DestroyImmediate(host); }

        static void Size(int w, int h)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "locker " + w + "x" + h);
#endif
        }

        IEnumerator Boot(bool phoneOnly)
        {
            AudioListener.volume = 0; LogAssert.ignoreFailingMessages = true;
            var old = HubWorld.Find(); if (old) Object.DestroyImmediate(old.gameObject);
            yield return null;
            HubWorld.EditorDriven = true;
            host = new GameObject("NativeSportsSession"); Object.DontDestroyOnLoad(host);
            var bridge = host.AddComponent<NativeSportsSession>();
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "menu-locker", action = "start", sport = "hub", menu = true, leader = true, phoneOnly = phoneOnly,
                                                                                 playerName = "Adnan", female = false, touch = true, shirt = "E8505B", shorts = "24345E", accent = "FFFFFF", back = "racket_back" }));
            for (int i = 0; i < 1500 && !bridge.Ready; i++) yield return null;
            var hub = HubWorld.Find(); Assert.IsNotNull(hub?.Hud, "menu mode");
            hub.StartArrival();
            for (float t = 0; t < 2.5f; t += Time.unscaledDeltaTime) yield return null;
        }

        IEnumerator Shot(string name)
        {
            for (int i = 0; i < 20; i++) yield return null;
            yield return new WaitForEndOfFrame();
            if (string.IsNullOrEmpty(Out)) yield break;
            Directory.CreateDirectory(Out);
            var t = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Out, name + ".png"), t.EncodeToPNG());
            Debug.Log($"[MenuLocker] {name} {t.width}x{t.height}");
            Object.Destroy(t);
        }

        // ---- the phone's answers (LockerTV.state), as JSON
        static MenuHud.LockerChoice C(string id, string label, bool on = false, string hex = "") => new MenuHud.LockerChoice { id = id, label = label, hex = hex, on = on };
        static MenuHud.LockerBlock Words(string key, string label, params MenuHud.LockerChoice[] c) => new MenuHud.LockerBlock { key = key, label = label, kind = "text", choices = c };
        static readonly (string name, string hex)[] Palette = { ("White", "F2F2F0"), ("Sky", "3FA9F5"), ("Navy", "1E2A6E"), ("Lime", "9EE63A"), ("Sun", "FFC233"), ("Coral", "FF6B4A"),
            ("Crimson", "E0243C"), ("Violet", "8A4FFF"), ("Teal", "1FB5A8"), ("Pink", "FF5FA2"), ("Charcoal", "2E3138"), ("Sand", "E3CFA4") };
        static string State(string sport, string section)
        {
            var blocks = new List<MenuHud.LockerBlock>();
            switch (section)
            {
                case "equipment":
                    if (sport == "tennis") blocks.Add(Words("gear:tennis:racket", "RACKET", C("standard", "Standard", true), C("racket.candycane", "Candy Cane")));
                    if (sport == "golf")
                    {
                        blocks.Add(Words("gear:golf:club", "CLUB", C("party.hockey", "Icebreaker"), C("party.slugger", "Home Run"), C("party.balloon", "Pop Hound"), C("party.candy", "Sugar Rush"),
                                         C("party.candycane", "Candy Cane", true), C("standard", "Standard")));
                        blocks.Add(Words("gear:golf:ball", "BALL", C("standard", "Classic", true), C("ball.orbit", "Orbit"), C("ball.melon", "Watermelon"), C("ball.checker", "Race Day"), C("ball.sunset", "Sunset")));
                    }
                    if (sport == "bowling") blocks.Add(Words("gear:bowling:ball", "BALL", C("standard", "Club Ball", true), C("bowl.candycane", "Candy Cane")));
                    break;
                case "hat":
                    if (sport == "tennis") blocks.Add(Words("hat", "HAT", C("none", "No hat"), C("visor", "Tennis visor", true)));   // (tennis only)
                    break;
                case "top":
                    var cs = new List<MenuHud.LockerChoice> { C("kit", "Kit") };
                    cs.AddRange(Palette.Select(p => C(p.hex, p.name, p.name == "Coral", p.hex)));
                    blocks.Add(new MenuHud.LockerBlock { key = "colour:shirt", label = sport == "tennis" ? "POLO COLOUR" : "SHIRT COLOUR", kind = "colour", choices = cs.ToArray() });
                    break;
                case "body":
                    blocks.Add(new MenuHud.LockerBlock { key = "skin", label = "SKIN TONE", kind = "colour", choices = new[] { "F3D3B8", "E8B996", "D29B72", "B07850", "8A5636", "5E3A24" }.Select((h, i) => C(i.ToString(), "Tone " + (i + 1), i == 2, h)).ToArray() });
                    blocks.Add(Words("body", "PLAYER", C("boy", "Boy", true), C("girl", "Girl")));
                    blocks.Add(Words("hand", "PLAYS", C("right", "Right", true), C("left", "Left")));
                    blocks.Add(Words("face", "FACE", C("none", "None"), C("cigar", "Cigar", true)));   // ITEM SHOP 12-03: once the cigar is claimed
                    break;
                default:
                    blocks.Add(Words("slot", "EMOTE SLOT", C("0", "Slot 1", true), C("1", "Slot 2"), C("2", "Slot 3")));
                    blocks.Add(Words("emote", "PICK AN EMOTE", new[] { "Scuba", "Thrust", "Spike", "Wave", "Bring It", "Push-ups", "Jump for Joy", "Fist Pump", "Stomp", "Slump", "Shock", "Victory", "Defeat" }
                        .Select((n, i) => C("e" + i, n, i == 3)).ToArray()));
                    break;
            }
            return JsonUtility.ToJson(new MenuHud.LockerState { sport = sport, section = section, title = section, blocks = blocks.ToArray() });
        }

        // ---- ITEM SHOP 12-03: the phone's answer (ItemShop.json), with `claimed` ids claimed
        static readonly string[] Offers = { "racket.candycane", "party.candycane", "bowl.candycane", "cigar" };
        static string ShopJson(params string[] claimed)
        {
            var items = new[] { ("Candy Cane Racket", "TENNIS RACKET", "item_racket_candycane"), ("Candy Cane Club", "GOLF CLUB", "item_club_candycane"),
                                ("Candy Cane Ball", "BOWLING BALL", "item_bowl_candycane"), ("Cigar", "FACE ITEM", "item_cigar") }
                .Select((o, i) => new MenuHud.ShopItem { id = Offers[i], name = o.Item1, kind = o.Item2, picture = o.Item3, claimed = claimed.Contains(Offers[i]) }).ToArray();
            return JsonUtility.ToJson(new MenuHud.ShopState { items = items, unclaimed = items.Count(x => !x.claimed) });
        }
        static void CheckShop(MenuHud hud, string what, bool tv, List<string> fails)
        {
            var frame = ((RectTransform)hud.Canvas.transform.GetChild(0)).rect;
            foreach (var o in Offers)
            {
                string id = "shop-item-" + o;
                if (!hud.TryRect(id, out var r)) { fails.Add($"{what}: no tile for {o}"); continue; }
                if (r.height < 60) fails.Add($"{what}: {id} only {r.height:0} tall");
                if (r.yMin < 0 || r.yMax > frame.height || r.xMin < 0 || r.xMax > frame.width) fails.Add($"{what}: {id} outside the frame {r}");
            }
        }
        /// An item's page: the clip, the item and its words, and the button inside the frame; Back closes it.
        IEnumerator ShopPage(MenuHud hud, string id, string shot, List<string> fails)
        {
            hud.ShowShopDetail(id);
            for (float t = 0; t < 2.2f; t += Time.unscaledDeltaTime) yield return null;   // (the clip starts)
            if (hud.ShopDetailId != id) fails.Add($"{shot}: page for {id} did not open");
            var frame = ((RectTransform)hud.Canvas.transform.GetChild(0)).rect;
            if (!hud.TryRect("shop-claim", out var r)) fails.Add($"{shot}: no claim button");
            else if (r.yMin < 0 || r.yMax > frame.height - 70 || r.height < 80) fails.Add($"{shot}: claim button {r}");
            foreach (var o in Offers) if (hud.TryCentre("shop-item-" + o, out _)) fails.Add($"{shot}: tile {o} still showing under the page");
            yield return Shot(shot);
        }

        IEnumerator Locker(MenuHud hud, string sport, string section)
        {
            hud.ShowLocker(sport, section); hud.SetLocker(State(sport, section));
            for (float t = 0; t < .6f; t += Time.unscaledDeltaTime) yield return null;
        }

        /// What every layout must hold: the sport row only where the sport changes something, no hat / back / racket-colour picks, every
        /// pick on screen and inside the frame, the tiles big enough to hit, and nothing over the hero (TV: x 800–1120).
        static readonly string[] Rail = { "lk-hat", "lk-top", "lk-bottom", "lk-shoes", "lk-equipment", "lk-body", "lk-emotes" };
        static void Check(MenuHud hud, string what, bool tv, List<string> fails)
        {
            bool sportRow = hud.LockerSection != "body" && hud.LockerSection != "emotes";
            foreach (var s in new[] { "tennis", "golf", "bowling" })
                if (hud.TryCentre("lk-sport-" + s, out _) != sportRow) fails.Add($"{what}: sport tile {s} shown {!sportRow}");
            var canvasRT = (RectTransform)hud.Canvas.transform.GetChild(0);
            var frame = canvasRT.rect;
            foreach (var id in hud.VisibleIds())
            {
                if (!id.StartsWith("lk-") || Rail.Contains(id)) continue;   // (the section rail is the screen's own list)
                if (id.StartsWith("lk-back") || id.Contains("colour:racket")) fails.Add($"{what}: {id} is still offered");   // (the cigar's FACE pick is back: claimed in the shop)
                if (!hud.TryRect(id, out var r)) continue;
                if (r.height < 60 && !id.StartsWith("lk-colour") && !id.StartsWith("lk-skin")) fails.Add($"{what}: {id} only {r.height:0} tall");
                if (r.yMin < 0 || r.yMax > frame.height || r.xMin < 0 || r.xMax > frame.width) fails.Add($"{what}: {id} outside the frame {r}");
                if (tv && r.xMin < 1120 && r.xMax > 800) fails.Add($"{what}: {id} over the hero {r}");
            }
        }

        [UnityTest, Timeout(900000)] public IEnumerator LockerAndShopOnTheTv()
        {
            Size(1920, 1080);
            yield return Boot(false);
            var hud = HubWorld.Find().Hud; var fails = new List<string>();
            hud.Go(MenuHud.Locker); yield return null;
            foreach (var (sport, section) in new[] { ("tennis", "hat"), ("golf", "hat"), ("golf", "equipment"), ("tennis", "equipment"), ("bowling", "equipment"), ("tennis", "top"), ("tennis", "body"), ("tennis", "emotes") })
            {
                yield return Locker(hud, sport, section);
                Check(hud, $"tv {sport} {section}", true, fails);
                yield return Shot($"tv_{sport}_{section}");
            }
            hud.Go(MenuHud.Shop); yield return null; for (float t = 0; t < .8f; t += Time.unscaledDeltaTime) yield return null;
            Assert.AreEqual(MenuHud.Shop, hud.Screen);
            Assert.IsTrue(hud.TryCentre("tab-" + MenuHud.Shop, out _), "SHOP is a tab");
            Assert.IsFalse(hud.TryCentre("tab-clubhouse", out _), "no Clubhouse tab");
            Assert.IsFalse(hud.TryCentre("shelf-trophies", out _) || hud.TryCentre("screen-howto", out _), "no Trophies or How to Play rows");
            hud.SetShop(ShopJson()); for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            CheckShop(hud, "tv shop", true, fails);
            Assert.AreEqual(0, hud.ShopClaimedCount);
            yield return Shot("tv_shop");
            foreach (var o in Offers) yield return ShopPage(hud, o, "tv_shop_" + o.Replace('.', '_'), fails);
            hud.Back(); yield return null;
            Assert.IsFalse(hud.ShopDetailOpen, "Back closes the item's page"); Assert.AreEqual(MenuHud.Shop, hud.Screen, "and stays in the shop");
            hud.SetShop(ShopJson("racket.candycane", "cigar")); for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            Assert.AreEqual(2, hud.ShopClaimedCount, "the claimed ones read OWNED");
            yield return Shot("tv_shop_claimed");
            yield return ShopPage(hud, "cigar", "tv_shop_cigar_owned", fails);
            hud.Back(); yield return null;
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        [UnityTest, Timeout(900000)] public IEnumerator LockerOnAnUprightPhone()
        {
            Size(590, 1278);
            yield return Boot(true);
            var hud = HubWorld.Find().Hud; var fails = new List<string>();
            hud.Go(MenuHud.Locker); yield return null;
            foreach (var (sport, section) in new[] { ("tennis", "hat"), ("golf", "equipment"), ("tennis", "top"), ("tennis", "body"), ("tennis", "emotes") })
            {
                yield return Locker(hud, sport, section);
                Check(hud, $"upright {sport} {section}", false, fails);
                yield return Shot($"upright_{sport}_{section}");
            }
            hud.Go(MenuHud.Shop); for (float t = 0; t < .8f; t += Time.unscaledDeltaTime) yield return null;
            hud.SetShop(ShopJson("party.candycane")); for (float t = 0; t < .4f; t += Time.unscaledDeltaTime) yield return null;
            CheckShop(hud, "upright shop", false, fails);
            yield return Shot("upright_shop");
            yield return ShopPage(hud, "party.candycane", "upright_shop_club", fails);
            hud.Back(); yield return null;
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
