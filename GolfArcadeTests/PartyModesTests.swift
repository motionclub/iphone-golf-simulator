import XCTest
import SwiftUI
@testable import GolfArcade

/// 12-04 party modes: elimination golf / bowling launch (bots to eight, the mode on the wire), online tennis best of 3 games, and
/// tennis tournaments (brackets of 4/8/16, seeding, byes, CPU fill, simulation, persistence, the bracket view).
extension MultiplayerTests {
    func testEliminationGolfWithBotsIsEightOnFiveHolesWithTheModeOnTheWire() throws {
        let r = Runtime(), host = r.service(); defer { host.leave() }
        try host.playPartyModeWithBots(.eliminationGolf, venue: PartyModes.golfVenue("wildisles"))
        XCTAssertEqual(host.lobby?.phase, .loading)
        XCTAssertEqual(host.lobby?.competitors.count, 8); XCTAssertEqual(host.lobby?.bots.count, 7)
        let config = try XCTUnwrap(r.configurations.last)
        XCTAssertTrue(config.valid())
        XCTAssertEqual(config.mode, "eliminationGolf")
        XCTAssertEqual(config.venue, "wildisles+5", "five holes from the course")
        XCTAssertEqual(config.together, true, "the bots table plays everyone at once")
        let json = String(decoding: try JSONEncoder().encode(config), as: UTF8.self)
        XCTAssertTrue(json.contains("\"mode\":\"eliminationGolf\""), "Unity's NetworkConfiguration.mode")
    }
    func testEliminationGolfInTurnsWhenAsked() throws {
        let r = Runtime(), host = r.service(); defer { host.leave() }
        try host.playPartyModeWithBots(.eliminationGolf, venue: "cliffside", together: false)
        XCTAssertNil(try XCTUnwrap(r.configurations.last).together)
        XCTAssertEqual(r.configurations.last?.venue, "cliffside+5")
    }
    func testEliminationBowlingWithBotsIsEightOnOneLane() throws {
        let r = Runtime(), host = r.service(); defer { host.leave() }
        try host.playPartyModeWithBots(.eliminationBowling, venue: "crater")
        let config = try XCTUnwrap(r.configurations.last)
        XCTAssertTrue(config.valid()); XCTAssertEqual(config.sport, "bowling"); XCTAssertEqual(config.mode, "eliminationBowling")
        XCTAssertEqual(config.participants.filter { $0.seat >= 0 }.count, 8)
        XCTAssertNil(config.together)
    }
    /// A friends' lobby: the leader picks the mode, both ready, and the start fills six bots; golf with friends stays in turns.
    func testALobbyPlaysThePartyModeItsLeaderPicksAndBotsFillToEight() throws {
        let p = try party(2); defer { p.close() }
        try p.host.setPartyMode(.eliminationGolf)
        XCTAssertEqual(p.host.lobby?.sport, .golf); XCTAssertEqual(p.host.lobby?.mode, "eliminationGolf")
        XCTAssertEqual(p.host.lobby?.venue, "cliffside+5", "online rules keep elimination's five holes (not nine)")
        XCTAssertEqual(p.services[1].lobby?.mode, "eliminationGolf", "every phone sees the mode")
        for s in p.services where s.localSeat >= 0 { try s.setReady(true) }
        try p.host.startMatch()
        let config = try XCTUnwrap(p.runtimes[0].configurations.last)
        XCTAssertEqual(config.mode, "eliminationGolf")
        XCTAssertEqual(config.participants.filter { $0.seat >= 0 }.count, 8, "two friends and six bots")
        XCTAssertEqual(config.participants.filter(\.isBot).count, 6)
        XCTAssertNil(config.together, "friends' golf stays turn-based")
        XCTAssertTrue(config.valid())
    }
    func testChangingSportDropsTheModeAndClearingItRestoresTheUsualGame() throws {
        let p = try party(2); defer { p.close() }
        try p.host.setPartyMode(.eliminationBowling)
        XCTAssertEqual(p.host.lobby?.sport, .bowling)
        try p.host.configure(.golf)
        XCTAssertNil(p.host.lobby?.mode, "a bowling mode is not golf's")
        try p.host.setPartyMode(.eliminationGolf); try p.host.setPartyMode(nil)
        XCTAssertNil(p.host.lobby?.mode)
    }
    /// An older build in the game (no partyModesOK): the usual game, never a half-understood one.
    func testAnOlderBuildInTheLobbyPlaysTheUsualGame() throws {
        var lobby = MultiplayerLobby(ownerID: "a", sport: .golf, venue: "cliffside+5", participants: [
            MultiplayerParticipant(id: "a", name: "A", seat: 0, ready: true), MultiplayerParticipant(id: "b", name: "B", seat: 1, ready: true)])
        lobby.mode = PartyMode.eliminationGolf.rawValue
        lobby.participants[0].partyModesOK = true
        XCTAssertNil(PartyModes.modeForMatch(lobby), "b is on an older build")
        lobby.participants[1].partyModesOK = true
        XCTAssertEqual(PartyModes.modeForMatch(lobby), .eliminationGolf)
        lobby.sport = .bowling
        XCTAssertNil(PartyModes.modeForMatch(lobby), "a golf mode in a bowling lobby")
    }
    /// 12-04 (Adnan: "online play is only bo3 games"): online tennis is first to 2 games, whatever the host asks.
    func testOnlineTennisIsBestOfThreeGames() throws {
        let p = try party(2); defer { p.close() }
        try p.host.configure(.tennis, venue: "resort", sets: 3, games: 6)
        XCTAssertEqual(p.host.lobby?.sets, 1); XCTAssertEqual(p.host.lobby?.games, 2, "best of 3 games")
        XCTAssertEqual(p.services[1].lobby?.games, 2)
        XCTAssertTrue(p.host.lobby!.valid())
        XCTAssertEqual(TennisMatchLength.online.sets, 1); XCTAssertEqual(TennisMatchLength.online.games, 2)
        // a player on a build from before keeps it to first to 3 games (the shortest that build knows)
        var old = try XCTUnwrap(p.host.lobby); old.participants[1].partyModesOK = nil
        XCTAssertFalse(old.canPlayPartyModes)
    }
    func testLocalTennisKeepsItsLength() throws {
        let host = MultiplayerService(sendToRuntime: { _ in true }, pollRuntime: { nil }, clock: { Date().timeIntervalSince1970 })
        host.onMatchRequested = { _ in }; defer { host.leave() }
        try host.host(using: SharedPhoneTransport(), sharedPhone: true)
        try host.configure(.tennis, venue: "resort", sets: 2, games: 6)
        XCTAssertEqual(host.lobby?.sets, 2); XCTAssertEqual(host.lobby?.games, 6)
    }
}

@MainActor
final class TennisTournamentTests: XCTestCase {
    func people(_ n: Int) -> [TennisTournament.Entrant] { (0..<n).map { .init(id: "p\($0)", name: ["Adnan", "Sam", "Lea", "Max", "Ivy", "Rae", "Jo", "Kit", "Ana", "Ben", "Cy", "Di", "Ed", "Flo", "Gus", "Hal"][$0]) } }

    func testBracketOrderPutsTheTopSeedsApart() {
        XCTAssertEqual(TennisTournament.bracketOrder(4), [1, 4, 2, 3])
        XCTAssertEqual(TennisTournament.bracketOrder(8), [1, 8, 4, 5, 2, 7, 3, 6])
        XCTAssertEqual(Set(TennisTournament.bracketOrder(16)), Set(1...16))
    }
    func testSizesAndRoundsAndTitles() throws {
        for (size, rounds) in [(4, 2), (8, 3), (16, 4)] {
            let t = try TennisTournament.create(size: size, entrants: people(2), seed: 7)
            XCTAssertEqual(t.rounds.count, rounds); XCTAssertEqual(t.entrants.count, size, "CPUs fill the empty places")
            XCTAssertEqual(t.rounds.map(\.count).reduce(0, +), size - 1)
            XCTAssertEqual(t.roundTitles.last, "Final")
        }
        XCTAssertEqual(try TennisTournament.create(size: 16, entrants: people(2), seed: 1).roundTitles, ["Round of 16", "Quarterfinals", "Semifinals", "Final"])
        XCTAssertThrowsError(try TennisTournament.create(size: 6, entrants: people(2)))
        XCTAssertThrowsError(try TennisTournament.create(size: 4, entrants: people(5)))
        XCTAssertThrowsError(try TennisTournament.create(size: 4, entrants: [people(1)[0], people(1)[0]]))
    }
    func testSeedingIsRandomButRepeatableFromTheSeed() throws {
        let a = try TennisTournament.create(size: 16, entrants: people(16), seed: 42), b = try TennisTournament.create(size: 16, entrants: people(16), seed: 42)
        let c = try TennisTournament.create(size: 16, entrants: people(16), seed: 43)
        XCTAssertEqual(a.rounds, b.rounds); XCTAssertNotEqual(a.entrants.map(\.id), c.entrants.map(\.id))
        XCTAssertEqual(Set(a.entrants.map(\.seed)), Set(1...16))
    }
    func testCPUvsCPUIsSimulatedAtOnceAndPeopleGetTheirMatches() throws {
        let t = try TennisTournament.create(size: 8, entrants: people(2), seed: 5)
        let firstRound = t.rounds[0]
        for m in firstRound {
            let both = [t.entrant(m.a)!, t.entrant(m.b)!]
            if both.allSatisfy(\.cpu) { XCTAssertTrue(m.simulated); XCTAssertNotNil(m.winner); XCTAssertFalse(m.score?.isEmpty ?? true) }
            else { XCTAssertNil(m.winner, "a person's match is played") }
        }
        let next = try XCTUnwrap(t.nextMatch)
        let seats: [String?] = [next.a, next.b], people: Set<String> = ["p0", "p1"]
        XCTAssertTrue(seats.contains { $0.map(people.contains) ?? false })
    }
    func testFriendsTournamentHasByesAndNoCPUsAndIsBestOfThreeGames() throws {
        let t = try TennisTournament.create(size: 8, entrants: people(5), venue: .friends, length: .oneSet, seed: 3)
        XCTAssertEqual(t.length, .bestOfThreeGames, "online/friends: always best of 3 games")
        XCTAssertFalse(t.entrants.contains(where: \.cpu), "no tennis bots online")
        XCTAssertEqual(t.rounds[0].filter(\.bye).count, 3, "seeds 1-3 get byes (5 of 8)")
        for m in t.rounds[0] where m.bye { XCTAssertTrue([1, 2, 3].contains(t.entrant(m.winner)!.seed)) }
        guard case .party(let a, let b)? = t.nextLaunch else { return XCTFail("a party match next") }
        XCTAssertNotEqual(a, b)
    }
    func testFourInSixteenGetsEmptyMatchesAndByesAllTheWay() throws {
        var t = try TennisTournament.create(size: 16, entrants: people(4), venue: .online, seed: 9)
        XCTAssertEqual(t.rounds[0].filter(\.empty).count, 4, "8v9-type places with nobody")
        var played = 0
        while let m = t.nextMatch { t.report(matchID: m.id, winnerID: m.a!, score: "2–0"); played += 1 }
        XCTAssertEqual(played, 3, "four people: three matches decide it")
        XCTAssertNotNil(t.champion)
    }
    func testAFullLocalTournamentPlaysToAChampionWithLocalResults() throws {
        var t = try TennisTournament.create(size: 16, entrants: people(1), length: .threeGames, seed: 11)
        var launches = 0
        while let launch = t.nextLaunch {
            guard case .vsCPU(let menu, let player, _) = launch else { return XCTFail("one person: always against a CPU") }
            XCTAssertEqual(player, "p0"); XCTAssertEqual(menu.mode, .exhibition); XCTAssertEqual(menu.games, 3); XCTAssertEqual(menu.sets, 1)
            t.reportLocal(won: true, score: "3–1"); launches += 1
        }
        XCTAssertEqual(launches, 4, "four rounds to win sixteen")
        XCTAssertEqual(t.champion?.id, "p0")
        XCTAssertTrue(t.isComplete)
    }
    func testLosingKnocksYouOutAndTheRestIsSimulated() throws {
        var t = try TennisTournament.create(size: 8, entrants: people(1), seed: 2)
        t.reportLocal(won: false, score: "1–2")
        XCTAssertTrue(t.isOut("p0"))
        XCTAssertNil(t.nextMatch, "only CPUs left: played out at once")
        XCTAssertNotNil(t.champion); XCTAssertNotEqual(t.champion?.id, "p0")
    }
    func testTwoPeopleLocallyGetALocalPair() throws {
        var t = try TennisTournament.create(size: 4, entrants: people(4), seed: 1)
        guard case .localPair(let a, let b)? = t.nextLaunch else { return XCTFail() }
        t.report(matchID: t.nextMatch!.id, winnerID: "nobody", score: "")   // (not in the match: ignored)
        XCTAssertEqual(t.nextLaunch, .localPair(a: a, b: b))
    }
    func testPersistsAndPartyResultsAreRecorded() throws {
        let defaults = try XCTUnwrap(UserDefaults(suiteName: "TennisTournamentTests")); defaults.removePersistentDomain(forName: "TennisTournamentTests")
        let play = TennisTournamentPlay(defaults: defaults)
        play.begin(try TennisTournament.create(size: 4, entrants: people(3), seed: 4))
        XCTAssertNotNil(TennisTournamentPlay.load(defaults), "saved")
        play.record(MatchResult(won: true, score: "2–0", round: 0))
        let again = TennisTournamentPlay(defaults: defaults)
        XCTAssertEqual(again.current, play.current, "the same bracket after a relaunch")
        play.abandon(); XCTAssertNil(TennisTournamentPlay.load(defaults))
    }

    /// Proof: the bracket view drawn for an 8-player local tournament part-way through, and a finished 16 (PNG into work/party-modes-1204/proof).
    func testBracketViewRendersForProof() throws {
        var eight = try TennisTournament.create(size: 8, entrants: people(3), length: .bestOfThreeGames, seed: 21)
        if let m = eight.nextMatch { eight.report(matchID: m.id, winnerID: m.a!, score: "2–1") }
        var sixteen = try TennisTournament.create(size: 16, entrants: people(5), venue: .friends, seed: 8)
        while let m = sixteen.nextMatch { sixteen.report(matchID: m.id, winnerID: m.b ?? m.a!, score: "2–0") }
        let dir = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("work/party-modes-1204/proof")
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        for (name, t) in [("bracket_8_local_in_progress", eight), ("bracket_16_friends_champion", sixteen)] {
            let renderer = ImageRenderer(content: TennisBracketView(t, highlight: "p0").environment(\.colorScheme, .dark))
            renderer.scale = 2
            let image = try XCTUnwrap(renderer.uiImage, "the bracket draws")
            XCTAssertGreaterThan(image.size.width, 500)
            try image.pngData()?.write(to: dir.appendingPathComponent(name + ".png"))
        }
    }
}
