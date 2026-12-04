import XCTest
@testable import GolfArcade

/// The TV locker (LockerTV): Top / Bottom / Shoes / Accessories (clothes, per sport), Body and Emotes, every pick drawn the same way,
/// and each pick applied to the player on the phone.
@MainActor final class LockerTVTests: XCTestCase {
    /// `claimed`: the shop items this phone has claimed during the test (ItemShop); the player starts with no face item.
    private func withPlayer(claimed: [String] = [], _ body: () -> Void) {
        let s = SportsSession.shared, saved = (s.players, s.playerIndex), shop = ItemShop.defaults.stringArray(forKey: ItemShop.key)
        if s.players.isEmpty { s.players = [Player(name: "Tester", colorIndex: 0)] }
        s.playerIndex = min(s.playerIndex, s.players.count - 1)
        s.players[s.playerIndex].face = .nothing
        ItemShop.resetForTesting(); claimed.forEach { ItemShop.claim($0) }
        defer { s.players = saved.0; s.playerIndex = saved.1; ItemShop.defaults.set(shop, forKey: ItemShop.key) }
        body()
    }

    /// 12-02: Accessories became Equipment (the racket / club / ball); no hats or back picks in the locker.
    func testSectionsAreTopBottomShoesEquipmentThenBodyAndEmotes() {
        XCTAssertEqual(LockerTV.sections.map(\.id), ["hat", "top", "bottom", "shoes", "equipment", "body", "emotes"])
        XCTAssertEqual(LockerTV.sports.map(\.id), ["tennis", "golf", "bowling"])
    }

    func testClothesBlocksAreColourSwatchesPerSport() {
        withPlayer {
            let top = LockerTV.state(sport: "tennis", section: "top")!
            XCTAssertEqual(top.blocks.map(\.key), ["colour:shirt"]); XCTAssertEqual(top.blocks[0].kind, "colour")
            XCTAssertEqual(top.blocks[0].choices.count, 1 + Outfit.palette.count, "the kit's own colour, then the palette")
            XCTAssertEqual(top.blocks[0].choices.filter(\.on).count, 1, "one pick lit")
            XCTAssertEqual(LockerTV.state(sport: "tennis", section: "bottom")!.blocks[0].label, "SHORTS COLOUR")
            XCTAssertEqual(LockerTV.state(sport: "golf", section: "bottom")!.blocks[0].label, "PANTS COLOUR", "shorts and pants are one Bottom")
            XCTAssertEqual(LockerTV.state(sport: "bowling", section: "shoes")!.blocks.map(\.key), ["colour:accent"])
            XCTAssertNil(LockerTV.state(sport: "tennis", section: "accessories"), "no Accessories section any more")
            XCTAssertNil(LockerTV.state(sport: "tennis", section: "gear"), "Gear is Equipment now")
        }
    }

    /// 12-02: the visor is the HAT section's pick (no hat by default), on the tennis page only (Adnan: "visor can only play for tennis");
    /// the old saves map ("tennis" cap = the visor, "sport" / "golf" = none); no face, back or racket-colour picks anywhere.
    func testHatSectionPicksTheVisorAndNothingElseIsWorn() {
        withPlayer {
            let s = SportsSession.shared
            for sport in ["tennis", "golf", "bowling"] {
                let hat = LockerTV.state(sport: sport, section: "hat")!.blocks
                if sport == "tennis" {
                    XCTAssertEqual(hat.map(\.key), ["hat"])
                    XCTAssertEqual(hat[0].choices.map(\.id), ["none", "visor"]); XCTAssertEqual(hat[0].choices.map(\.label), ["No hat", "Tennis visor"])
                } else { XCTAssertTrue(hat.isEmpty, "\(sport): hats are tennis only") }
                for section in LockerTV.sections.map(\.id) {
                    let keys = LockerTV.state(sport: sport, section: section)!.blocks.map(\.key)
                    XCTAssertFalse(keys.contains { ["face", "back", "colour:racket"].contains($0) }, "\(sport) \(section): \(keys)")
                }
            }
            XCTAssertEqual(HatChoice.allCases.map(\.accessoryID), ["none", "tennis_visor"])
            var p = s.players[s.playerIndex]
            p.hatValue = nil; XCTAssertEqual(p.hat, .bare, "no hat until one is picked")
            p.hatValue = "sport"; XCTAssertEqual(p.hat, .bare, "the old sport default is no hat")
            p.hatValue = "tennis"; XCTAssertEqual(p.hat, .visor, "an old tennis-cap save wears the visor")
            p.hatValue = "golf"; XCTAssertEqual(p.hat, .bare)
            LockerTV.set("hat", "visor"); XCTAssertEqual(s.players[s.playerIndex].hat, .visor)
            XCTAssertTrue(LockerTV.state(sport: "tennis", section: "hat")!.blocks[0].choices.first { $0.id == "visor" }!.on)
            LockerTV.set("hat", "none"); XCTAssertEqual(s.players[s.playerIndex].hat, .bare)
            LockerTV.set("hat", "nonsense"); XCTAssertEqual(s.players[s.playerIndex].hat, .bare, "a bad value changes nothing")
            let before = s.players[s.playerIndex]
            LockerTV.set("face", "cigar"); LockerTV.set("back", "none")
            XCTAssertEqual(s.players[s.playerIndex].face, before.face); XCTAssertEqual(s.players[s.playerIndex].backCarry, before.backCarry)
        }
    }

    /// 12-02 (Adnan: "make sure the color of the racket cannot be changed anymore"): a racket / club colour, saved or sent, is never shown.
    func testRacketColourIsFixed() {
        withPlayer {
            let s = SportsSession.shared
            var p = s.players[s.playerIndex]
            p.setOutfitHex("racket", "FF6B4A"); p.racket = 2
            XCTAssertNil(p.outfitHex("racket"), "the racket keeps its own colour")
            XCTAssertEqual(p.outfitHex("shirt") == nil, p.look["shirt"] == nil && p.shirt == nil, "other slots unchanged")
            XCTAssertFalse(LockerCatalog.items(sport: .tennis, slot: .racket).contains(where: \.tintable))
            XCTAssertFalse(LockerCatalog.items(sport: .golf, slot: .club).contains(where: \.tintable))
        }
    }

    /// CANDY CANE on the TV: the EQUIPMENT section lists each sport's racket / club / ball picks, and a pick equips it.
    func testEquipmentSectionEquipsCandyCane() {
        withPlayer(claimed: ItemShop.offers.map(\.id)) {
            let s = SportsSession.shared
            XCTAssertEqual(LockerTV.state(sport: "tennis", section: "equipment")!.blocks.map(\.key), ["gear:tennis:racket"])
            XCTAssertEqual(LockerTV.state(sport: "golf", section: "equipment")!.blocks.map(\.key), ["gear:golf:club", "gear:golf:ball"])
            XCTAssertEqual(LockerTV.state(sport: "bowling", section: "equipment")!.blocks.map(\.key), ["gear:bowling:ball"])
            for (key, id, sport, slot) in [("gear:tennis:racket", "racket.candycane", Sport.tennis, LockerSlot.racket),
                                           ("gear:golf:club", "party.candycane", .golf, .club), ("gear:bowling:ball", "bowl.candycane", .bowling, .ball)] {
                XCTAssertTrue(LockerTV.state(sport: sport.rawValue, section: "equipment")!.blocks.first { $0.key == key }!.choices.contains { $0.id == id })
                LockerTV.set(key, id)
                XCTAssertEqual(s.players[s.playerIndex].equipped(slot, sport: sport).id, id)
                XCTAssertTrue(LockerTV.state(sport: sport.rawValue, section: "equipment")!.blocks.first { $0.key == key }!.choices.first { $0.id == id }!.on)
            }
            LockerTV.set("gear:golf:club", "not.a.club")
            XCTAssertEqual(s.players[s.playerIndex].equipped(.club, sport: .golf).id, "party.candycane", "an unknown id changes nothing")
        }
    }

    func testMirrorAndEmotesAreOnTheTVToo() {
        withPlayer {
            let body = LockerTV.state(sport: "tennis", section: "body")!
            XCTAssertEqual(body.blocks.map(\.key), ["skin", "body", "hand"])
            XCTAssertEqual(body.blocks[0].choices.count, LockerColor.skinPresets.count)
            let emotes = LockerTV.state(sport: "tennis", section: "emotes")!
            XCTAssertEqual(emotes.blocks.map(\.key), ["slot", "emote"]); XCTAssertEqual(emotes.blocks[1].choices.count, EmoteCatalog.ids.count)
            XCTAssertNil(LockerTV.state(sport: "squash", section: "top")); XCTAssertNil(LockerTV.state(sport: "tennis", section: "accessories"))
            XCTAssertNotNil(LockerTV.json(sport: "golf", section: "emotes"))
        }
    }

    func testPicksAreSavedToThePlayer() {
        withPlayer {
            let s = SportsSession.shared
            LockerTV.set("colour:shirt", "FF6B4A"); XCTAssertEqual(s.players[s.playerIndex].outfitHex("shirt"), "FF6B4A")
            XCTAssertTrue(LockerTV.state(sport: "tennis", section: "top")!.blocks[0].choices.first { $0.id == "FF6B4A" }!.on)
            LockerTV.set("colour:shirt", "kit"); XCTAssertNil(s.players[s.playerIndex].look["shirt"])
            LockerTV.set("colour:shirt", "nonsense"); XCTAssertNil(s.players[s.playerIndex].look["shirt"], "a bad value changes nothing")
            LockerTV.set("body", "girl"); XCTAssertTrue(s.players[s.playerIndex].standardFemale)
            LockerTV.set("hand", "left"); XCTAssertEqual(s.players[s.playerIndex].handedness, .left)
            LockerTV.set("skin", "3"); XCTAssertEqual(LockerTV.state(sport: "tennis", section: "body")!.blocks[0].choices.first { $0.on }?.id, "3")
            LockerTV.set("slot", "2"); LockerTV.set("emote", "victory"); XCTAssertEqual(s.players[s.playerIndex].equippedEmotes[2], "victory")
            LockerTV.emoteSlot = 0
        }
    }

    /// ITEM SHOP 12-03: the Candy Cane gear and the cigar are claimed (free) in the shop before the locker lists them; a claim is for
    /// every player on this phone, once; an item someone already wears stays listed.
    func testShopClaimPutsItemsInTheLocker() {
        withPlayer {
            let s = SportsSession.shared
            XCTAssertEqual(ItemShop.offers.map(\.id), ["racket.candycane", "party.candycane", "bowl.candycane", "cigar"])
            XCTAssertEqual(ItemShop.unclaimedCount, 4)
            for sport in ["tennis", "golf", "bowling"] { s.players[s.playerIndex].equip(LockerCatalog.item(id: nil, sport: Sport(rawValue: sport)!, slot: sport == "bowling" ? .ball : sport == "golf" ? .club : .racket), sport: Sport(rawValue: sport)!) }
            @MainActor func listed(_ sport: String, _ key: String, _ id: String) -> Bool {
                LockerTV.state(sport: sport, section: "equipment")!.blocks.first { $0.key == key }!.choices.contains { $0.id == id }
            }
            XCTAssertFalse(listed("tennis", "gear:tennis:racket", "racket.candycane"), "not in the locker before it is claimed")
            XCTAssertFalse(listed("golf", "gear:golf:club", "party.candycane")); XCTAssertFalse(listed("bowling", "gear:bowling:ball", "bowl.candycane"))
            XCTAssertTrue(listed("golf", "gear:golf:club", "party.hockey"), "the other party gear stays free")
            LockerTV.set("gear:tennis:racket", "racket.candycane")
            XCTAssertEqual(s.players[s.playerIndex].equipped(.racket, sport: .tennis).id, "standard", "an unclaimed item cannot be picked")
            XCTAssertFalse(LockerTV.state(sport: "tennis", section: "body")!.blocks.contains { $0.key == "face" }, "no cigar pick before the claim")
            LockerTV.set("face", "cigar"); XCTAssertEqual(s.players[s.playerIndex].face, .nothing)

            XCTAssertTrue(ItemShop.claim("racket.candycane")); XCTAssertFalse(ItemShop.claim("racket.candycane"), "claimed once")
            XCTAssertFalse(ItemShop.claim("not.an.item"))
            XCTAssertEqual(ItemShop.unclaimedCount, 3)
            XCTAssertTrue(listed("tennis", "gear:tennis:racket", "racket.candycane"), "claimed: in the locker")
            LockerTV.set("gear:tennis:racket", "racket.candycane")
            XCTAssertEqual(s.players[s.playerIndex].equipped(.racket, sport: .tennis).id, "racket.candycane")
            XCTAssertTrue(ItemShop.claim("cigar"))
            let face = LockerTV.state(sport: "golf", section: "body")!.blocks.first { $0.key == "face" }
            XCTAssertEqual(face?.choices.map(\.id), ["none", "cigar"]); XCTAssertEqual(face?.label, "FACE")
            LockerTV.set("face", "cigar"); XCTAssertEqual(s.players[s.playerIndex].face, .cigar)
            XCTAssertTrue(LockerTV.state(sport: "tennis", section: "body")!.blocks.first { $0.key == "face" }!.choices.first { $0.id == "cigar" }!.on)
            LockerTV.set("face", "none"); XCTAssertEqual(s.players[s.playerIndex].face, .nothing)

            // the TV shop's description: every offer, claimed or not
            let json = ItemShop.json()!
            let state = try! JSONSerialization.jsonObject(with: Data(json.utf8)) as! [String: Any]
            let items = state["items"] as! [[String: Any]]
            XCTAssertEqual(items.map { $0["id"] as! String }, ItemShop.offers.map(\.id))
            XCTAssertEqual(items.map { $0["claimed"] as! Bool }, [true, false, false, true])
            XCTAssertEqual(state["unclaimed"] as? Int, 2)
            ItemShop.claim("party.candycane"); ItemShop.claim("bowl.candycane")
            XCTAssertEqual(ItemShop.unclaimedCount, 0, "the loading screens' shop notice goes once all are claimed")
        }
    }

    /// Something already worn before the shop (an old save) stays on the shelf, lit, even unclaimed.
    func testWornShopItemStaysListed() {
        withPlayer {
            let s = SportsSession.shared
            s.players[s.playerIndex].equip(LockerCatalog.item(id: "bowl.candycane", sport: .bowling, slot: .ball), sport: .bowling)
            let ball = LockerTV.state(sport: "bowling", section: "equipment")!.blocks.first { $0.key == "gear:bowling:ball" }!
            XCTAssertTrue(ball.choices.first { $0.id == "bowl.candycane" }?.on == true)
        }
    }
}
