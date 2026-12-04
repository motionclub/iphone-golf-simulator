import XCTest
@testable import GolfArcade

/// 11-30 pause and leave (Adnan: "on two phone mode u can't click leave ... it makes no sense rn"): the matrix's key cases.
/// work/pause-leave-1130/README.md has the matrix these come from.
@MainActor
extension MultiplayerTests {
    private func names(_ p: Party, _ id: String) -> String { p.host.lobby!.participants.first { $0.id == id }!.name }

    // MARK: pause and resume, everyone

    /// A player's pause menu is on every phone at once as "Paused by <name>" (not on their own phone), and closing it clears it.
    func testAPausedPlayerShowsAsPausedByOnEveryOtherPhone() throws {
        let p = try party(3); defer { p.close() }
        try start(p, .golf)
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        let b = p.services[1], c = p.services[2]
        b.setMenuPaused(true)
        let bName = p.host.lobby!.displayName(of: p.host.lobby!.participants.first { $0.id == "b" }!)
        XCTAssertEqual(p.host.pausedByOthers, [bName], "the host sees who paused")
        XCTAssertEqual(c.pausedByOthers, [bName], "and so does every other phone")
        XCTAssertEqual(b.pausedByOthers, [], "never on the phone that paused (it has its own pause menu)")
        b.setMenuPaused(false)
        XCTAssertEqual(p.host.pausedByOthers, []); XCTAssertEqual(c.pausedByOthers, [])
    }

    /// Anyone can resume: Resume for everyone reaches every phone through the leader (whoever asks), and names who asked.
    func testResumeForEveryoneReachesEveryPhoneWhoeverAsks() throws {
        let p = try party(3); defer { p.close() }
        try start(p, .golf)
        var heard: [String: [String]] = [:]
        for s in p.services { let id = s.localID; s.onResumeAsked = { heard[id, default: []].append($0) } }
        // a guest asks: the leader and the other phone hear it, the asker does not resume itself
        XCTAssertEqual(p.services[1].localSeat, 1, "a seated guest")
        p.services[1].resumeEveryone()
        let bName = p.host.lobby!.displayName(of: p.host.lobby!.participants.first { $0.id == "b" }!)
        XCTAssertEqual(heard["a"], [bName]); XCTAssertEqual(heard["c"], [bName]); XCTAssertNil(heard["b"])
        XCTAssertEqual(p.services[2].lastResumeAsk, "b")
        // the leader asks
        heard = [:]
        p.host.resumeEveryone()
        XCTAssertNil(heard["a"]); XCTAssertEqual(heard["b"]?.count, 1); XCTAssertEqual(heard["c"]?.count, 1)
    }

    /// Nothing to resume between games: Resume for everyone is only a match's.
    func testResumeForEveryoneIsOnlyForARunningMatch() throws {
        let p = try party(2); defer { p.close() }
        var heard = 0
        p.host.onResumeAsked = { _ in heard += 1 }
        p.services[1].resumeEveryone()
        XCTAssertEqual(heard, 0)
    }

    /// Coming back to the app with the pause menu still open keeps the pause: before, the return lifted everyone's hold while this
    /// phone sat paused, and the game stalled on its turn with no word why (bowling matrix B2).
    func testComingBackToTheAppWithThePauseMenuOpenKeepsThePause() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .bowling)
        let session = SportsSession.shared
        let was = (session.menuPauseVisible, session.paused)
        defer { session.menuPauseVisible = was.0; session.paused = was.1 }
        p.services[1].setForeground(false)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.paused, true)
        session.menuPauseVisible = true; session.paused = true
        p.services[1].setForeground(true)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.paused, true, "still paused: the menu is open")
        session.menuPauseVisible = false; session.paused = false
        p.services[1].setMenuPaused(false)
        XCTAssertNotEqual(p.host.lobby?.participants.first { $0.id == "b" }?.paused, true, "Resume clears it")
    }

    /// The host's own long pause never drops the host from its own game (its player became a CPU for the rest of the game).
    func testAHostsLongPauseNeverDropsItsOwnPlayer() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .golf)
        p.host.setMenuPaused(true)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "a" }?.paused, true)
        p.runtimes[0].time += MultiplayerTuning.awayLimitSeconds + 30
        p.host.update()
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "a" }?.seat, 0, "the host keeps its seat")
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }

    /// Phone casting: the screen phone's pause holds everyone's game (it draws it), and shows as Paused by on the players' phones.
    func testTheCastScreensPauseHoldsEveryonesGame() throws {
        var lobby = MultiplayerLobby(ownerID: "screen", participants: [
            MultiplayerParticipant(id: "screen", name: "TV phone"), MultiplayerParticipant(id: "b", name: "Bea"), MultiplayerParticipant(id: "c", name: "Cy")])
        lobby.sport = .golf; lobby.phase = .playing
        lobby.participants[0].castScreen = true; lobby.participants[0].seat = -1
        lobby.participants[1].seat = 0; lobby.participants[2].seat = 1
        XCTAssertEqual(MultiplayerService.partyHold(lobby, nearby: false, running: true), [], "nobody paused")
        lobby.participants[0].paused = true
        XCTAssertEqual(MultiplayerService.partyHold(lobby, nearby: false, running: true), ["TV phone"], "over data too: the screen draws the game")
        XCTAssertEqual(MultiplayerService.pausedBy(lobby, localID: "b"), ["TV phone"])
        XCTAssertEqual(MultiplayerService.pausedBy(lobby, localID: "screen"), [])
    }

    // MARK: leave

    /// Local Play tennis is one against one: a guest leaving ends the match for both with a clear message (before: the host played
    /// a CPU "until they're back", forever).
    func testAGuestLeavingLocalTennisEndsTheMatchForBoth() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .tennis)
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        let name = names(p, "b")
        p.services[1].leaveGame()
        XCTAssertEqual(p.host.lobby?.phase, .interrupted, "the match is over")
        XCTAssertEqual(p.host.lastError, "\(name) left, so the game ended.")
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "stop" }, "the host's game was stopped (its phone goes back to the menu)")
    }

    /// Local Play bowling: a guest leaving a two-player game ends it (no CPU copy of them); with three, the others bowl on.
    func testAGuestLeavingLocalBowlingEndsATwoPlayerGameOnly() throws {
        let two = try party(2); defer { two.close() }
        try start(two, .bowling)
        two.services[1].leaveGame()
        XCTAssertEqual(two.host.lobby?.phase, .interrupted)
        let three = try party(3); defer { three.close() }
        try start(three, .bowling)
        three.services[2].leaveGame()
        XCTAssertEqual(three.host.lobby?.phase, .playing, "two still bowl")
        XCTAssertEqual(three.host.lobby?.competitors.map(\.id), ["a", "b"])
    }

    /// Local Play golf: a guest leaving is passed and the round goes on, even with the host alone (golf allows it).
    func testAGuestLeavingLocalGolfLetsTheRoundGoOn() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .golf)
        p.services[1].leaveGame()
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "drop" && $0.payload == "b" }, "the host's game drops the golfer")
    }

    /// The host leaving ends every guest's game at once with the host's name (11-27's fix, still true with the new flow).
    func testTheHostLeavingEndsEveryGuestsGameWithAMessage() throws {
        let p = try party(3); defer { p.close() }
        try start(p, .golf)
        let host = names(p, "a")
        p.host.leaveGame()
        for g in p.services.dropFirst() {
            XCTAssertNil(g.lobby, "\(g.localID) left with the host")
            XCTAssertEqual(g.lastError, "\(host) left, so the game ended.")
        }
    }

    /// What Leave match says before it is tapped matches what then happens, for every role.
    func testTheLeaveLineSaysWhatHappensForEveryRole() throws {
        var lobby = MultiplayerLobby(ownerID: "a", participants: [MultiplayerParticipant(id: "a", name: "Ann"), MultiplayerParticipant(id: "b", name: "Bea")])
        lobby.participants[0].seat = 0; lobby.participants[1].seat = 1; lobby.phase = .playing
        func line(_ role: MatchExit.Role, _ sport: MultiplayerSport, party: Bool = false, me: String = "b") -> String {
            lobby.sport = sport
            return MatchExit.consequence(role: role, sport: sport.rawValue, party: party, lobby: lobby, localID: me)
        }
        XCTAssertTrue(line(.solo, .golf).contains("won't be saved"))
        XCTAssertTrue(line(.host, .golf, me: "a").contains("ends for everyone"))
        XCTAssertTrue(line(.castScreen, .bowling, me: "a").contains("ends for everyone"))
        XCTAssertTrue(line(.guest, .tennis).contains("ends for everyone"), "tennis: nobody left to play")
        XCTAssertTrue(line(.guest, .bowling).contains("ends for everyone"), "two bowlers: the game ends")
        XCTAssertTrue(line(.guest, .golf).contains("play on"), "golf goes on")
        XCTAssertTrue(line(.onlineGuest, .golf, party: true).contains("ends for everyone"), "a party ends a two-player game")
        try lobby.add(MultiplayerParticipant(id: "c", name: "Cy")); lobby.participants[2].seat = 2
        XCTAssertTrue(line(.guest, .bowling).contains("play on"), "three bowlers: the others play on")
        XCTAssertTrue(line(.onlineGuest, .golf, party: true).contains("play on"))
        // and the rule the leader applies agrees
        XCTAssertTrue(MultiplayerService.leaveEndsGame(sport: .tennis, competitorsLeft: 1, minimum: 2))
        XCTAssertTrue(MultiplayerService.leaveEndsGame(sport: .bowling, competitorsLeft: 1, minimum: 1))
        XCTAssertFalse(MultiplayerService.leaveEndsGame(sport: .bowling, competitorsLeft: 2, minimum: 2))
        XCTAssertFalse(MultiplayerService.leaveEndsGame(sport: .golf, competitorsLeft: 1, minimum: 2))
    }

    /// The cause of "can't click leave" in two-phone mode: the in-match Leave pill went through the menu's focus grid, which has no
    /// "net-leave" once the menu has left its online screens (a match started from the Plaza). The pill is gone; this keeps the trap
    /// documented so nothing in a match uses menu.tap for leaving again.
    func testMenuTapOfALeaveIDOffTheOnlineScreensDoesNothing() {
        let menu = TennisMenu.shared
        for screen: MenuScreen in [.main, .title] {
            XCTAssertFalse(menu.rows(screen).joined().contains("net-leave"), "not in the \(screen) grid: a tap on it is dropped")
        }
    }
}
