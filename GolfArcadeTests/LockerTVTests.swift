import XCTest
@testable import GolfArcade

/// The TV locker (LockerTV): Top / Bottom / Shoes / Accessories (clothes, per sport), Body and Emotes, every pick drawn the same way,
/// and each pick applied to the player on the phone.
@MainActor final class LockerTVTests: XCTestCase {
    private func withPlayer(_ body: () -> Void) {
        let s = SportsSession.shared, saved = (s.players, s.playerIndex)
        if s.players.isEmpty { s.players = [Player(name: "Tester", colorIndex: 0)] }
        s.playerIndex = min(s.playerIndex, s.players.count - 1)
        defer { s.players = saved.0; s.playerIndex = saved.1 }
        body()
    }

    func testSectionsAreTopBottomShoesAccessoriesThenBodyAndEmotes() {
        XCTAssertEqual(LockerTV.sections.map(\.id), ["top", "bottom", "shoes", "gear", "accessories", "body", "emotes"])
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
            XCTAssertEqual(LockerTV.state(sport: "tennis", section: "accessories")!.blocks.map(\.key), ["colour:racket", "hat", "face", "back"])
            XCTAssertEqual(LockerTV.state(sport: "golf", section: "accessories")!.blocks.map(\.label), ["CLUB COLOUR", "HAT", "FACE", "ON YOUR BACK"], "clubs live under Accessories now")
            XCTAssertEqual(LockerTV.state(sport: "bowling", section: "accessories")!.blocks.map(\.key), ["hat", "face", "back"])
        }
    }

    /// CANDY CANE on the TV: the GEAR section lists each sport's racket / club / ball picks, and a pick equips it.
    func testGearSectionEquipsCandyCane() {
        withPlayer {
            let s = SportsSession.shared
            XCTAssertEqual(LockerTV.state(sport: "tennis", section: "gear")!.blocks.map(\.key), ["gear:tennis:racket"])
            XCTAssertEqual(LockerTV.state(sport: "golf", section: "gear")!.blocks.map(\.key), ["gear:golf:club", "gear:golf:ball"])
            XCTAssertEqual(LockerTV.state(sport: "bowling", section: "gear")!.blocks.map(\.key), ["gear:bowling:ball"])
            for (key, id, sport, slot) in [("gear:tennis:racket", "racket.candycane", Sport.tennis, LockerSlot.racket),
                                           ("gear:golf:club", "party.candycane", .golf, .club), ("gear:bowling:ball", "bowl.candycane", .bowling, .ball)] {
                XCTAssertTrue(LockerTV.state(sport: sport.rawValue, section: "gear")!.blocks.first { $0.key == key }!.choices.contains { $0.id == id })
                LockerTV.set(key, id)
                XCTAssertEqual(s.players[s.playerIndex].equipped(slot, sport: sport).id, id)
                XCTAssertTrue(LockerTV.state(sport: sport.rawValue, section: "gear")!.blocks.first { $0.key == key }!.choices.first { $0.id == id }!.on)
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
            XCTAssertNil(LockerTV.state(sport: "squash", section: "top")); XCTAssertNil(LockerTV.state(sport: "tennis", section: "hat"))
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
            LockerTV.set("back", "bag"); XCTAssertEqual(s.players[s.playerIndex].backCarry, .bag)
            LockerTV.set("face", "cigar"); XCTAssertEqual(s.players[s.playerIndex].face, .cigar); XCTAssertEqual(s.players[s.playerIndex].face.accessoryID, "cigar")
            LockerTV.set("face", "none"); XCTAssertEqual(s.players[s.playerIndex].face, .nothing); XCTAssertNil(s.players[s.playerIndex].faceValue)
            LockerTV.set("skin", "3"); XCTAssertEqual(LockerTV.state(sport: "tennis", section: "body")!.blocks[0].choices.first { $0.on }?.id, "3")
            LockerTV.set("slot", "2"); LockerTV.set("emote", "victory"); XCTAssertEqual(s.players[s.playerIndex].equippedEmotes[2], "victory")
            LockerTV.emoteSlot = 0
        }
    }
}
