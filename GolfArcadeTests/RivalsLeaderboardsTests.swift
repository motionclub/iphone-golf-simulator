import XCTest
@testable import GolfArcade

/// Head-to-head and the boards (PLAN_Season_Progression_1205.md §5–§6).
@MainActor
final class RivalsLeaderboardsTests: XCTestCase {
    private func store() -> ProfileStore {
        let s = ProfileStore(directory: FileManager.default.temporaryDirectory.appendingPathComponent("rivals-\(UUID())"),
                             defaults: UserDefaults(suiteName: "rivals-\(UUID())")!, cloud: nil, scores: nil)
        s.now = { SeasonDay.date(of: 20261208) }
        s.gameCenterID = { nil }
        return s
    }
    private func p(_ id: String, seat: Int, gc: String?, bot: Bool = false, guest: Bool = false) -> MultiplayerParticipant {
        var x = MultiplayerParticipant(id: id, name: "N" + id, seat: seat)
        x.gcID = gc; if bot { x.bot = true; x.controllerID = "me" }; if guest { x.controllerID = "me" }
        return x
    }

    func testTennisSinglesAndDoublesSkipTeammates() {
        let people = [p("me", seat: 0, gc: "G:me"), p("o", seat: 1, gc: "G:o")]
        XCTAssertEqual(Rivals.results(payload: #"{"sport":"tennis","reason":"complete","winner":0}"#, participants: people, localID: "me", myGC: "G:me", doubles: false),
                       [H2HResult(gcID: "G:o", name: "No", outcome: .win)])
        XCTAssertEqual(Rivals.results(payload: #"{"sport":"tennis","reason":"complete","winner":1}"#, participants: people, localID: "me", myGC: "G:me", doubles: false).first?.outcome, .loss)
        XCTAssertTrue(Rivals.results(payload: #"{"sport":"tennis","reason":"interrupted","winner":0}"#, participants: people, localID: "me", myGC: "G:me", doubles: false).isEmpty)
        let four = people + [p("mate", seat: 2, gc: "G:mate"), p("o2", seat: 3, gc: "G:o2")]
        let r = Rivals.results(payload: #"{"sport":"tennis","winner":1}"#, participants: four, localID: "me", myGC: "G:me", doubles: true)
        XCTAssertEqual(Set(r.map(\.gcID)), ["G:o", "G:o2"], "a teammate isn't an opponent")
        XCTAssertTrue(r.allSatisfy { $0.outcome == .loss })
    }

    func testGolfPairsByTotalAndBotsGuestsAndSignedOutDontCount() {
        let people = [p("me", seat: 0, gc: "G:me"), p("a", seat: 1, gc: "G:a"), p("b", seat: 2, gc: "G:b"), p("c", seat: 3, gc: "G:c"),
                      p("bot", seat: 4, gc: "G:bot", bot: true), p("g", seat: 5, gc: "G:g", guest: true), p("x", seat: 6, gc: nil)]
        let payload = #"{"sport":"golf","winner":1,"golfers":[{"seat":0,"total":30},{"seat":1,"total":28},{"seat":2,"total":30},{"seat":3,"total":20,"dnf":true}]}"#
        let r = Dictionary(uniqueKeysWithValues: Rivals.results(payload: payload, participants: people, localID: "me", myGC: "G:me", doubles: false).map { ($0.gcID, $0.outcome) })
        XCTAssertEqual(r, ["G:a": .loss, "G:b": .tie, "G:c": .win])
        XCTAssertTrue(Rivals.results(payload: payload, participants: people, localID: "me", myGC: nil, doubles: false).isEmpty, "signed out: nothing")
    }

    func testBowlingKnowsOnlyTheWinner() {
        let people = [p("me", seat: 0, gc: "G:me"), p("a", seat: 1, gc: "G:a"), p("b", seat: 2, gc: "G:b")]
        XCTAssertEqual(Rivals.results(payload: #"{"sport":"bowling","winner":0}"#, participants: people, localID: "me", myGC: "G:me", doubles: false).count, 2)
        XCTAssertEqual(Rivals.results(payload: #"{"sport":"bowling","winner":2}"#, participants: people, localID: "me", myGC: "G:me", doubles: false), [H2HResult(gcID: "G:b", name: "Nb", outcome: .loss)])
    }

    func testAResultHeardTwiceCountsOnceAndTagsFollow() {
        let s = store(); let rivals = Rivals(store: s)
        for i in 0..<5 { rivals.record([H2HResult(gcID: "G:sam", name: "Sam", outcome: .win)], sport: "tennis", matchID: "m\(i)") }
        rivals.record([H2HResult(gcID: "G:sam", name: "Sam", outcome: .win)], sport: "tennis", matchID: "m4")
        let sam = s.profile.rivals["G:sam"]!
        XCTAssertEqual(sam.total.wins, 5); XCTAssertEqual(sam.streak, 5); XCTAssertEqual(sam.tag, "On a heater")
        XCTAssertEqual(rivals.postGameLine, "You now lead Sam 5\u{2013}0")
        XCTAssertEqual(s.profile.h2hWins, 5)
        rivals.recordDaily(Leaderboards.dailyResults(mine: 2000, friends: [BoardEntry(rank: 1, playerID: "G:sam", name: "Sam", score: 2400, me: false)]), day: 20261207)
        rivals.recordDaily([H2HResult(gcID: "G:sam", name: "Sam", outcome: .loss)], day: 20261207)
        XCTAssertEqual(s.profile.rivals["G:sam"]!.tally("daily"), H2HTally(wins: 0, losses: 1, ties: 0), "one daily result a day")
    }

    func testRivalsFromTwoPhonesAddUpAndMergeTwiceDoublesNothing() {
        var a = Rival(), b = Rival()
        a.add(.win, sport: "golf", device: "A", day: 20261208, name: "Sam")
        b.add(.loss, sport: "golf", device: "B", day: 20261209, name: "Sam")
        let m = Rival.merged(a, b)
        XCTAssertEqual(m.total, H2HTally(wins: 1, losses: 1, ties: 0))
        XCTAssertEqual(Rival.merged(m, b), m)
    }

    func testAnOlderSavedProfileStillReads() throws {
        let old = #"{"owner":"T:1","founder":true,"seasons":{"S0":{"xpByDevice":{"a":50000},"quests":{},"questsDone":[],"rerolls":{},"sweepDays":[],"firstWinDays":[],"holeInOneDays":[],"matches":3,"wins":1}},"career":{"xpByDevice":{"a":50000},"matches":3,"wins":1,"bestLevel":6000,"dailyBest":0,"bowlingHigh":0,"bowlingStrikes":0,"tennisLongestRally":0,"tennisAces":0,"golfAces":0},"streak":{"days":1,"lastDay":20261207,"freezes":0,"best":1},"flair":[]}"#
        let p = try JSONDecoder().decode(SeasonProfile.self, from: Data(old.utf8))
        XCTAssertEqual(p.season(SeasonCalendar.seasons[0]).total, 50_000); XCTAssertTrue(p.rivals.isEmpty); XCTAssertTrue(p.founder)
    }

    func testBoardValuesAndText() {
        var prof = SeasonProfile(owner: "T:1")
        prof.career.bowlingHigh = 237; prof.career.golfBest["cliffside"] = -3; prof.career.bestLevel = 100_003
        var st = SeasonState(); st.dayXP = [20261207: 40_000, 20261208: 12_000, 20261201: 99_999]; st.dailyXP = [20261208: 5_000]; st.holeInOneScores = [20261207: 2000, 20261208: 2500]
        prof.seasons["S0"] = st
        let v = ProgressBoards.values(prof, season: SeasonCalendar.seasons[0], day: 20261208)
        XCTAssertEqual(v[ProgressBoards.bowlingHigh], 237)
        XCTAssertEqual(v[ProgressBoards.weeklyXP], 52_000, "Monday 12-07 onward only")
        XCTAssertEqual(v[ProgressBoards.dailyQuests], 5_000)
        XCTAssertEqual(v["motionsports.s0.dailytotal"], 4_500)
        XCTAssertEqual(v[ProgressBoards.golfBest("cliffside")], 997)
        XCTAssertEqual(ProgressBoards.text(997, .toPar), "\u{2212}3")
        XCTAssertEqual(ProgressBoards.text(100_003, .level), "Lv 100\u{2605}3")
        XCTAssertNil(v[ProgressBoards.tennisAces], "nothing sent for a zero")
    }

    func testRivalsTabJSON() {
        let s = store(); let rivals = Rivals(store: s)
        rivals.record([H2HResult(gcID: "G:sam", name: "Sam", outcome: .loss)], sport: "bowling", matchID: "b1")
        let boards = Leaderboards(store: s, rivals: rivals, source: GameCenterLeaderboardSource()); boards.changed = {}
        boards.handle("menuBoardTab", "rivals")
        let json = boards.json()
        XCTAssertTrue(json.contains("\"tab\":\"rivals\"")); XCTAssertTrue(json.contains("Bowling 0\u{2013}1") || json.contains("Bowling 0\\u2013")); XCTAssertTrue(json.contains("Sam"))
        XCTAssertTrue(json.contains("\"banner\":\"strike\""))
        XCTAssertTrue(json.contains("\"form\":\"L\""))
    }
}
