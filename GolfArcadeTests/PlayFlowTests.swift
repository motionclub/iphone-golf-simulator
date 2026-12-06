import SwiftUI
import XCTest
@testable import GolfArcade

/// 12-04 PLAY flow (Adnan 12-02): PLAY → how you play (phone only / phone to phone / phone to screen) → sport → modes (Exhibition,
/// Quick Play Online, Play vs Friends + the party modes), with the party's locks. Logic tests, then the proof snapshots
/// (written to $PF_SNAP_DIR, default work/play-menu-redesign/proof).
@MainActor
final class PlayFlowTests: XCTestCase {
    private var flow: PlayFlow { .shared }
    private var performed: [PlayOption.Action] = []
    private var unity: [String] = []
    private var ctx = PlayContext()

    override func setUp() async throws {
        flow.debugReset()
        performed = []; unity = []; ctx = PlayContext(displayConnected: true, pairedScreen: "Court iPad")
        flow.context = { [unowned self] in self.ctx }
        flow.perform = { [unowned self] in self.performed.append($0) }
        PlayFlow.debugUnity = { [unowned self] a, m in self.unity.append(a + ":" + m) }
        UserDefaults.standard.removeObject(forKey: "playflow.off")
    }
    override func tearDown() async throws { flow.debugReset() }

    private func ids(_ list: [PlayOption]) -> [String] { list.map(\.id) }

    // MARK: the three steps

    func testPlayGoesHowYouPlayThenSportThenModes() {
        flow.menuScreenChanged("sport", onboardingDone: true, matchActive: false)
        XCTAssertTrue(flow.open); XCTAssertEqual(flow.step, .device)
        XCTAssertEqual(flow.title, "Choose your screen")
        XCTAssertEqual(ids(flow.options), ["device-phoneOnly", "device-phoneToPhone", "device-phoneToScreen"])
        XCTAssertEqual(unity, ["menuGo:home"], "the menu goes back to Home under the flow")
        flow.choose("device-phoneOnly")
        XCTAssertEqual(flow.step, .sport); XCTAssertEqual(flow.device, .phoneOnly)
        XCTAssertEqual(ids(flow.options), ["sport-daily", "sport-tennis", "sport-golf", "sport-bowling", "sport-training"])
        flow.choose("sport-golf")
        XCTAssertEqual(flow.step, .mode); XCTAssertEqual(flow.sport, .golf); XCTAssertEqual(flow.trail, "Phone only · Golf")
        XCTAssertEqual(ids(flow.options), ["mode-exhibition", "mode-quick", "mode-friends", "mode-elimination"])
        flow.back(); XCTAssertEqual(flow.step, .sport)
        flow.back(); XCTAssertEqual(flow.step, .device)
        flow.back(); XCTAssertFalse(flow.open)
        XCTAssertEqual(unity.last, "menuGo:home")
    }

    /// 12-06: a display that is already connected skips "Connect a display" and goes straight to the sports.
    func testConnectedDisplaySkipsTheConnectStep() {
        ctx = PlayContext(displayConnected: true)
        flow.debugShow(.device, device: .phoneOnly)
        flow.choose("device-phoneToScreen")
        XCTAssertEqual(flow.step, .sport)
    }

    /// 12-06: the phone's arrows move the lit entry on the TV; Select picks it.
    func testRemoteArrowsMoveTheFocusAndSelectChooses() {
        ctx = PlayContext(displayConnected: true)
        flow.debugShow(.sport, device: .phoneToScreen)
        flow.debugResetFocus()
        XCTAssertEqual(flow.focusID, "sport-daily")
        flow.moveFocus("right"); XCTAssertEqual(flow.focusID, "sport-tennis")
        flow.moveFocus("left"); flow.moveFocus("left"); XCTAssertEqual(flow.focusID, "sport-daily")
        flow.moveFocus("down"); XCTAssertEqual(flow.focusID, "sport-training")
        flow.moveFocus("up"); XCTAssertEqual(flow.focusID, "sport-daily")
        flow.moveFocus("right"); flow.chooseFocused()
        XCTAssertEqual(flow.step, .mode)
        XCTAssertEqual(flow.sport, .tennis)
    }

    func testBothCastPathsNeedTheirOwnConnectionAndRecoverToTheRightStep() {
        ctx = PlayContext()
        flow.debugShow(.device, device: .phoneOnly)
        flow.choose("device-phoneToScreen")
        XCTAssertEqual(flow.step, .connection)
        flow.continueAfterConnection()
        XCTAssertEqual(flow.step, .connection)
        ctx.pairedScreen = "Court iPad"
        XCTAssertFalse(flow.screenReady, "a paired iPad can't satisfy the TV path")
        ctx.displayConnected = true
        flow.continueAfterConnection()
        XCTAssertEqual(flow.step, .sport)
        flow.choose("sport-tennis")
        XCTAssertEqual(flow.step, .mode)
        ctx.displayConnected = false
        flow.screenConnectionChanged()
        XCTAssertEqual(flow.step, .connection)
        flow.choose("mode-exhibition")
        XCTAssertTrue(performed.isEmpty)
        ctx.displayConnected = true
        flow.continueAfterConnection()
        XCTAssertEqual(flow.step, .mode)
        XCTAssertEqual(flow.sport, .tennis)

        flow.debugShow(.device)
        ctx.pairedScreen = nil
        flow.choose("device-phoneToPhone")
        XCTAssertEqual(flow.step, .connection)
        XCTAssertFalse(flow.screenReady, "a connected TV can't satisfy the nearby device path")
        flow.continueAfterConnection()
        XCTAssertEqual(flow.step, .connection)
        ctx.pairedScreen = "Court iPad"
        flow.continueAfterConnection()
        flow.choose("sport-tennis")
        XCTAssertEqual(flow.step, .mode)
        XCTAssertEqual(flow.sport, .tennis)
        ctx.pairedScreen = nil
        flow.choose("mode-exhibition")
        XCTAssertEqual(flow.step, .connection, "recheck at the action boundary too")
        XCTAssertTrue(performed.isEmpty)
        flow.back()
        XCTAssertEqual(flow.step, .device)
    }

    func testMatchSetupCannotStartAfterThePairedScreenDisconnects() {
        flow.debugShow(.device)
        flow.choose("device-phoneToPhone")
        flow.continueAfterConnection()
        flow.choose("sport-tennis")
        flow.choose("mode-exhibition")
        XCTAssertFalse(flow.open)
        ctx.pairedScreen = nil
        XCTAssertFalse(flow.ensureSelectedScreenForLaunch())
        XCTAssertTrue(flow.open)
        XCTAssertEqual(flow.step, .connection)
        XCTAssertEqual(flow.sport, .tennis)
        XCTAssertEqual(unity.last, "menuGo:home")
    }

    func testTennisIsLockedOnlyForPhoneOnly() {
        let tennis: (PlayDevice) -> PlayOption? = { device in
            PlayFlow.sports(device, self.ctx).first { $0.id == "sport-tennis" }
        }
        XCTAssertEqual(tennis(.phoneOnly)?.lock, PlayFlow.tennisLock)
        XCTAssertNil(tennis(.phoneToPhone)?.lock)
        XCTAssertNil(tennis(.phoneToScreen)?.lock)
        flow.debugShow(.sport, device: .phoneOnly)
        flow.choose("sport-tennis")
        XCTAssertEqual(flow.step, .sport)
        XCTAssertEqual(flow.notice, PlayFlow.tennisLock)
    }

    func testModesFitTheWayYouPlay() {
        let golfOnly = PlayFlow.modes(.phoneOnly, .golf, ctx)
        XCTAssertEqual(golfOnly.first { $0.id == "mode-exhibition" }?.action, .setup("bay-golf-round"))
        XCTAssertEqual(golfOnly.first { $0.id == "mode-quick" }?.action, .station("bay-golf-online"))
        XCTAssertEqual(golfOnly.first { $0.id == "mode-friends" }?.action, .local(.golf, everyonesPhone: false), "phone only: pass this phone")
        let golfPhones = PlayFlow.modes(.phoneToPhone, .bowling, ctx)
        XCTAssertEqual(ids(golfPhones), ["mode-exhibition", "mode-quick", "mode-friends", "mode-elimination"])
        XCTAssertEqual(golfPhones.first { $0.id == "mode-friends" }?.action, .local(.bowling, everyonesPhone: true))
        XCTAssertEqual(PlayFlow.modes(.phoneToScreen, .bowling, ctx).first { $0.id == "mode-exhibition" }?.action, .setup("bay-bowling-exhibition"))
        let tennis = PlayFlow.modes(.phoneToScreen, .tennis, ctx)
        XCTAssertEqual(ids(tennis), ["mode-exhibition", "mode-quick", "mode-quick-doubles", "mode-friends", "mode-tournament", "mode-tournament-2"])
        XCTAssertEqual(tennis.first { $0.id == "mode-quick-doubles" }?.action, .quickDoubles, "alone: the doubles search")
        XCTAssertEqual(tennis.first { $0.id == "mode-friends" }?.action, .station(HubSession.nearbyBay))
        // every sport offers the three asked-for modes
        for (d, s) in [(PlayDevice.phoneOnly, Sport.golf), (.phoneToPhone, .bowling), (.phoneToScreen, .tennis), (.phoneToScreen, .golf)] {
            let titles = PlayFlow.modes(d, s, ctx).map(\.title)
            for want in ["Exhibition", "Quick Play Online", "Play vs Friends"] { XCTAssertTrue(titles.contains(want), "\(d) \(s) \(want)") }
        }
    }

    func testNewPartyModesWaitForTheirLaunchCalls() {
        XCTAssertEqual(PlayFlow.modes(.phoneOnly, .golf, ctx).first { $0.id == "mode-elimination" }?.lock, "Coming soon")
        XCTAssertEqual(PlayFlow.modes(.phoneToScreen, .tennis, ctx).first { $0.id == "mode-tournament" }?.lock, "Coming soon")
        ctx.elimination = true; ctx.tournament = true
        XCTAssertEqual(PlayFlow.modes(.phoneOnly, .bowling, ctx).first { $0.id == "mode-elimination" }?.action, .elimination(.bowling))
        XCTAssertNil(PlayFlow.modes(.phoneOnly, .bowling, ctx).first { $0.id == "mode-elimination" }?.lock)
        XCTAssertNil(PlayFlow.modes(.phoneToScreen, .tennis, ctx).first { $0.id == "mode-tournament" }?.lock)
    }

    func testElimimationAndTournamentAreWiredToAgentDsModes() throws {
        XCTAssertNotNil(PlayFlowModes.elimination); XCTAssertNotNil(PlayFlowModes.tournament)
        let live = PlayContext.live()
        XCTAssertTrue(live.elimination); XCTAssertTrue(live.tournament)
        // a draw in progress: the entry says where you are
        let play = TennisTournamentPlay.shared, saved = play.current
        defer { if let saved { play.begin(saved) } else { play.abandon() } }
        play.begin(try TennisTournament.create(size: 8, entrants: [.init(id: "me", name: "Adnan")], venue: .local, seed: 7))
        XCTAssertEqual(PlayFlowModes.tournamentLine?.hasPrefix("Continue your draw: "), true)
        if case .vsCPU? = play.nextLaunch() {} else { XCTFail("alone, your next match is against a CPU") }
        ctx.tournament = true
        XCTAssertTrue(PlayFlow.modes(.phoneToScreen, .tennis, ctx).first { $0.id == "mode-tournament" }?.line.hasPrefix("Continue") == true)
        play.abandon()
        XCTAssertNil(PlayFlowModes.tournamentLine)
    }

    // MARK: 12-04 final checks: tournament for 2, the bracket, party quick play

    func testTournamentForTwoDrawAndWhoWonOnTwoPhones() throws {
        let play = TennisTournamentPlay.shared, saved = play.current
        defer { if let saved { play.begin(saved) } else { play.abandon() } }
        play.abandon()
        try PlayFlowModes.ensureDraw(pair: true)
        let draw = try XCTUnwrap(play.current)
        XCTAssertEqual(Set(draw.entrants.filter { !$0.cpu }.map(\.id)), ["me", "p2"], "you and your friend are both in the draw")
        XCTAssertEqual(draw.size, 8); XCTAssertNotNil(draw.nextMatch, "a new draw has a match to show on the bracket")
        // the solo entry starts a draw of its own (one person), and the pair entry starts over from a solo draw
        try PlayFlowModes.ensureDraw(pair: false)
        XCTAssertEqual(play.current?.entrants.filter { !$0.cpu }.count, 1)
        // two phones, one TV: the winner is read by this phone's seat, whichever side of the bracket its player is on
        XCTAssertEqual(TennisTournamentPlay.pairWinner(winnerSeat: 0, localSeat: 0, mine: "me", friend: "p2"), "me")
        XCTAssertEqual(TennisTournamentPlay.pairWinner(winnerSeat: 1, localSeat: 0, mine: "me", friend: "p2"), "p2")
        XCTAssertEqual(TennisTournamentPlay.pairWinner(winnerSeat: 1, localSeat: 1, mine: "me", friend: "p2"), "me", "this phone joined instead of hosting")
        // the two people meeting: either winning moves the bracket on
        for winner in ["me", "p2"] {
            var t = try TennisTournament.create(size: 4, entrants: [.init(id: "me", name: "A"), .init(id: "p2", name: "B")], venue: .local, fillCPU: false, seed: 3)
            let m = try XCTUnwrap(t.nextMatch)
            XCTAssertEqual(t.nextLaunch, .localPair(a: m.a!, b: m.b!))
            t.report(matchID: m.id, winnerID: winner, score: "3–1")
            XCTAssertEqual(t.champion?.id, winner)
        }
    }

    func testBracketFitsTheTVAndStaysReadableOnThePhone() throws {
        let t = try TennisTournament.create(size: 8, entrants: [.init(id: "me", name: "Adnan")], venue: .local, seed: 7)
        let natural = TennisBracketScreen.natural(t)
        let tv = TennisBracketScreen.scale(natural, in: CGSize(width: 1800, height: 800), tv: true)
        XCTAssertGreaterThan(tv, 1.5, "the TV's bracket is large")
        XCTAssertLessThanOrEqual(natural.width * tv, 1800); XCTAssertLessThanOrEqual(natural.height * tv, 800)
        XCTAssertGreaterThanOrEqual(TennisBracketScreen.scale(natural, in: CGSize(width: 390, height: 500), tv: false), 0.85, "a phone scrolls rather than shrink the names")
    }

    func testTennisPartyQuickPlaySaysItIsOneVOne() {
        ctx.partyFriends = 1; ctx.partyQuickMatch = true; ctx.displayConnected = true
        XCTAssertEqual(PlayFlow.modes(.phoneToScreen, .tennis, ctx).first { $0.id == "mode-quick" }?.lock, PlayFlow.tennisPartyQuickLock)
        // 12-05: the party queues together for doubles instead (its people on one side)
        let doubles = PlayFlow.modes(.phoneToScreen, .tennis, ctx).first { $0.id == "mode-quick-doubles" }
        XCTAssertNil(doubles?.lock); XCTAssertEqual(doubles?.action, .partyQuick(.tennis))
        ctx.partyFriends = 2
        XCTAssertNil(PlayFlow.modes(.phoneToScreen, .tennis, ctx).first { $0.id == "mode-quick-doubles" }?.lock, "a party of three: two against one found")
        ctx.partyFriends = 3
        XCTAssertEqual(PlayFlow.modes(.phoneToScreen, .tennis, ctx).first { $0.id == "mode-quick-doubles" }?.lock, PlayFlow.tennisPartyFullLock, "four fill both teams")
        XCTAssertNil(PlayFlow.modes(.phoneToScreen, .golf, ctx).first { $0.id == "mode-quick" }?.lock, "golf and bowling take the party online")
        XCTAssertNil(PlayFlow.modes(.phoneToScreen, .bowling, ctx).first { $0.id == "mode-quick" }?.lock)
    }

    // MARK: the party's locks

    func testFriendsInYourPartyLockSoloButKeepOnlineAndEachOther() {
        ctx.partyFriends = 2; ctx.partyQuickMatch = true
        let sports = PlayFlow.sports(.phoneToScreen, ctx)
        XCTAssertEqual(sports.first { $0.id == "sport-daily" }?.lock, PlayFlow.partyLock)
        XCTAssertEqual(sports.first { $0.id == "sport-training" }?.lock, PlayFlow.partyLock)
        XCTAssertNil(sports.first { $0.id == "sport-golf" }?.lock)
        for device in PlayDevice.allCases {
            let modes = PlayFlow.modes(device, .golf, ctx)
            XCTAssertEqual(modes.first { $0.id == "mode-exhibition" }?.lock, PlayFlow.partyLock, "\(device): solo locked")
            XCTAssertNil(modes.first { $0.id == "mode-quick" }?.lock, "\(device): quick match vs players online stays")
            XCTAssertEqual(modes.first { $0.id == "mode-quick" }?.action, .partyQuick(.golf))
            XCTAssertNil(modes.first { $0.id == "mode-friends" }?.lock, "\(device): playing each other stays")
            XCTAssertEqual(modes.first { $0.id == "mode-friends" }?.action, .station("bay-golf-online"), "the party's own game")
        }
        let tennis = PlayFlow.modes(.phoneToScreen, .tennis, ctx)
        XCTAssertEqual(tennis.first { $0.id == "mode-friends" }?.action, .station("bay-tennis-online"))
        XCTAssertEqual(tennis.first { $0.id == "mode-exhibition" }?.lock, PlayFlow.partyLock)
        // without agent D's party quick match in the build, it says so rather than starting a party game
        ctx.partyQuickMatch = false
        XCTAssertEqual(PlayFlow.modes(.phoneOnly, .golf, ctx).first { $0.id == "mode-quick" }?.lock, "Party quick play: coming soon")
        // a locked press is refused
        flow.debugShow(.mode, device: .phoneOnly, sport: .golf)
        flow.choose("mode-exhibition")
        XCTAssertTrue(flow.open); XCTAssertEqual(flow.notice, PlayFlow.partyLock); XCTAssertTrue(performed.isEmpty)
    }

    func testAGuestOrTheTutorialNeverOpensTheFlow() {
        flow.menuScreenChanged("sport", onboardingDone: false, matchActive: false)
        XCTAssertFalse(flow.open, "the first PLAY is the onboarding's Tutorial, as before")
        ctx.leader = false
        flow.menuScreenChanged("sport", onboardingDone: true, matchActive: false)
        XCTAssertFalse(flow.open, "a guest's phone: the leader picks")
        ctx.leader = true
        flow.menuScreenChanged("sport", onboardingDone: true, matchActive: true)
        XCTAssertFalse(flow.open)
        UserDefaults.standard.set(true, forKey: "playflow.off"); defer { UserDefaults.standard.removeObject(forKey: "playflow.off") }
        flow.menuScreenChanged("sport", onboardingDone: true, matchActive: false)
        XCTAssertFalse(flow.open, "kill switch: the menu's own screens")
    }

    // MARK: picking

    func testPickedModesHandOverAndClose() {
        flow.debugShow(.mode, device: .phoneOnly, sport: .golf)
        flow.choose("mode-exhibition")
        XCTAssertFalse(flow.open); XCTAssertEqual(performed, [.setup("bay-golf-round")])
        flow.debugShow(.mode, device: .phoneToPhone, sport: .golf)
        flow.choose("mode-quick")
        XCTAssertEqual(performed.last, .station("bay-golf-online"))
        // the station's panel closed with no game: back on the modes
        flow.stationClosed(matchActive: false)
        XCTAssertTrue(flow.open); XCTAssertEqual(flow.step, .mode); XCTAssertEqual(flow.sport, .golf)
        flow.choose("mode-quick")
        flow.matchStarted()
        flow.stationClosed(matchActive: false)
        XCTAssertFalse(flow.open, "after a match the flow does not come back by itself")
    }

    func testAGatedSportAsksLessonOrSkipThenShowsItsModes() {
        ctx.lessonFirst = [.bowling]
        XCTAssertEqual(PlayFlow.sports(.phoneOnly, ctx).first { $0.id == "sport-bowling" }?.line, "Lesson first, or skip it")
        flow.debugShow(.sport, device: .phoneOnly)
        flow.choose("sport-bowling")
        XCTAssertEqual(performed, [.sport(.bowling)]); XCTAssertEqual(flow.step, .sport)
        flow.showModes(.bowling)
        XCTAssertEqual(flow.step, .mode); XCTAssertEqual(flow.sport, .bowling)
    }

    func testTheMenusOwnModesScreenOpensTheFlowOnThatSport() {
        flow.menuScreenChanged("modes:bowling", onboardingDone: true, matchActive: false)
        XCTAssertTrue(flow.open); XCTAssertEqual(flow.step, .mode); XCTAssertEqual(flow.sport, .bowling)
        flow.close()
        // Daily Challenges' Back lands on the sport list: step 2 again
        flow.debugShow(.sport, device: .phoneOnly)
        flow.perform = { PlayFlow.run($0) }
        flow.choose("sport-training")
        XCTAssertFalse(flow.open); XCTAssertEqual(unity.last, "menuGo:training")
        flow.menuScreenChanged("sport", onboardingDone: true, matchActive: false)
        XCTAssertEqual(flow.step, .sport)
    }

    func testExhibitionOpensTheTVsOwnSetupAndLocalPlayItsPlayersRow() throws {
        let hub = HubSession.shared
        hub.debugReset(); hub.debugLive()
        var sent: [[String: Any]] = []; hub.debugSent = { sent.append($0) }
        defer { hub.debugReset() }
        PlayFlow.run(.setup("bay-golf-round"))
        XCTAssertEqual(sent.first?["action"] as? String, "menuSetupState")
        XCTAssertTrue((sent.first?["mode"] as? String)?.contains("TEE OFF") == true)
        XCTAssertEqual(unity, ["menuGo:setup"])
        // LOCAL PLAY on one phone: the setup carries how many pass it
        let saved = (MenuSetup.everyonesPhone, MenuSetup.passPlayers); defer { MenuSetup.everyonesPhone = saved.0; MenuSetup.passPlayers = saved.1 }
        PlayFlow.run(.local(.bowling, everyonesPhone: false))
        XCTAssertFalse(MenuSetup.everyonesPhone)
        let rows = try XCTUnwrap(MenuSetup.state("bay-bowling-pass")?.rows)
        XCTAssertEqual(rows.map(\.key), ["phones", "passCount"])
        MenuSetup.set("bay-bowling-pass", "passCount|2")
        XCTAssertEqual(MenuSetup.passPlayers, 4)
        MenuSetup.everyonesPhone = true
        XCTAssertEqual(MenuSetup.state("bay-golf-pass")?.rows.map(\.key), ["phones", "holes"], "everyone's phone: no count to pick")
    }

    /// 12-04 (D's request, Adnan: "best of 3 games instead of a full set"): the exhibition's lengths start with Bo3 games, the default.
    func testExhibitionLengthsOfferBestOfThreeGames() throws {
        let menu = TennisMenu.shared, saved = menu.quickLength; defer { menu.quickLength = saved }
        menu.quickLength = 3   // (TennisMenu's default)
        let row = try XCTUnwrap(MenuSetup.state("bay-tennis-exhibition")?.rows.first { $0.key == "length" })
        XCTAssertEqual(row.choices, ["Bo3 games", "3 games", "1 set", "Bo3 sets"]); XCTAssertEqual(row.value, 0, "best of 3 games by default")
        XCTAssertEqual(TennisMenu.matchLength(menu.quickLength), .bestOfThreeGames)
        MenuSetup.set("bay-tennis-exhibition", "length|3")
        XCTAssertEqual(TennisMenu.matchLength(menu.quickLength), .bestOfThreeSets)
        MenuSetup.set("bay-tennis-exhibition", "length|1")
        XCTAssertEqual(TennisMenu.matchLength(menu.quickLength), .threeGames)
        XCTAssertEqual(MenuSetup.state("bay-tennis-exhibition")?.rows.first { $0.key == "length" }?.value, 1)
    }

    // MARK: proof (simulator snapshots of every step)

    func testSnapshotsOfEveryStep() async throws {
        let phone = CGSize(width: 402, height: 874), side = CGSize(width: 874, height: 402), tv = CGSize(width: 1280, height: 720)
        ctx.elimination = true; ctx.tournament = true   // (agent D's modes are in this build)
        let play = TennisTournamentPlay.shared, saved = play.current
        defer { if let saved { play.begin(saved) } else { play.abandon() } }
        play.abandon()
        // step 1
        ctx.displayConnected = false; ctx.pairedScreen = nil
        flow.debugShow(.device, device: .phoneToScreen)
        try await save(PlayFlowScreen(), "01-step1-compact-phone", CGSize(width: 320, height: 568))
        try await save(PlayFlowScreen(), "01-step1-how-phone-sideways", side)
        try await save(PlayFlowScreen(), "01-step1-how-phone-upright", phone)
        try await save(PlayFlowScreen(tv: true), "01-step1-how-tv", tv)
        try await save(PlayFlowRemote(), "01-step1-how-remote", phone, backdrop: false)
        ctx.displayConnected = false
        flow.debugShow(.connection, device: .phoneToScreen)
        try await save(PlayFlowScreen(), "01-connect-tv-waiting-upright", phone)
        try await save(PlayFlowScreen(), "01-connect-tv-waiting-landscape", side)
        ctx.displayConnected = true
        try await save(PlayFlowScreen(), "01-connect-tv-detected-upright", phone)
        ctx.pairedScreen = nil
        flow.debugShow(.connection, device: .phoneToPhone)
        try await save(PlayFlowScreen(), "01-connect-nearby-waiting-upright", phone)
        ctx.pairedScreen = "Court iPad"
        try await save(PlayFlowScreen(), "01-connect-nearby-detected-upright", phone)
        try await save(NearbyReceiverView(), "01-cast-receiver-waiting", side, backdrop: false)
        // step 2: phone only, tennis greyed
        flow.debugShow(.sport, device: .phoneOnly)
        try await save(PlayFlowScreen(), "02-step2-sport-phoneonly-upright", phone)
        try await save(PlayFlowScreen(), "02-step2-sport-phoneonly-sideways", side)
        flow.choose("sport-tennis")
        try await save(PlayFlowScreen(), "02-step2-sport-phoneonly-tennis-refused", phone)
        flow.debugShow(.sport, device: .phoneToScreen, sport: .tennis)
        try await save(PlayFlowScreen(tv: true), "02-step2-sport-screen-tv", tv)
        try await save(PlayFlowRemote(), "02-step2-sport-screen-remote", phone, backdrop: false)
        try await save(PlayFlowPad(flow: flow), "02-step2-sport-pad", phone, backdrop: false)   // the TV-connected remote: Back bottom right, as on the menu's
        // step 3
        flow.debugShow(.mode, device: .phoneOnly, sport: .golf)
        try await save(PlayFlowScreen(), "03-step3-golf-phoneonly-upright", phone)
        try await save(PlayFlowScreen(), "03-step3-golf-phoneonly-sideways", side)
        flow.debugShow(.mode, device: .phoneToPhone, sport: .bowling)
        try await save(PlayFlowScreen(), "03-step3-bowling-phonetophone-upright", phone)
        flow.debugShow(.mode, device: .phoneToScreen, sport: .tennis)
        try await save(PlayFlowScreen(tv: true), "03-step3-tennis-screen-tv", tv)
        try await save(PlayFlowRemote(), "03-step3-tennis-screen-remote", phone, backdrop: false)
        flow.debugShow(.mode, device: .phoneToPhone, sport: .tennis)
        try await save(PlayFlowScreen(), "03-tennis-paired-phone-upright", phone)
        // the party's locks (two friends in your party)
        ctx.partyFriends = 2; ctx.partyQuickMatch = true; ctx.elimination = true
        flow.debugShow(.sport, device: .phoneToScreen, sport: .golf)
        try await save(PlayFlowScreen(tv: true), "04-party-step2-sport-tv", tv)
        flow.debugShow(.mode, device: .phoneToScreen, sport: .golf)
        try await save(PlayFlowScreen(tv: true), "04-party-step3-golf-tv-solo-locked", tv)
        try await save(PlayFlowRemote(), "04-party-step3-golf-remote-solo-locked", phone, backdrop: false)
        flow.debugShow(.mode, device: .phoneToPhone, sport: .golf)
        flow.choose("mode-exhibition")
        try await save(PlayFlowScreen(), "04-party-step3-golf-phonetophone-refused-upright", phone)
        try await save(PlayFlowScreen(), "04-party-step3-golf-phonetophone-sideways", side)
    }

    private func save<V: View>(_ view: V, _ name: String, _ size: CGSize, backdrop: Bool = true) async throws {
        let folder = URL(fileURLWithPath: ProcessInfo.processInfo.environment["PF_SNAP_DIR"]
                         ?? URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("work/play-menu-redesign/proof").path,
                         isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let plaza = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("GolfArcade/Unity/MenuArt/onboarding-plaza.jpg").path
        let root = ZStack {
            if backdrop, let image = UIImage(contentsOfFile: plaza) {
                // (the menu's line-up behind the flow: the plaza plate, filled the way the menu fills the screen)
                Image(uiImage: image).resizable().scaledToFill().frame(width: size.width, height: size.height).clipped()
            }
            view
        }.frame(width: size.width, height: size.height)
        let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
        let host = UIHostingController(rootView: root)
        host.safeAreaRegions = []
        let window = UIWindow(windowScene: scene)
        window.frame = CGRect(origin: .zero, size: size)
        window.rootViewController = host
        window.windowLevel = .alert + 1
        UIView.performWithoutAnimation {
            window.isHidden = false
            host.view.frame = window.bounds
            host.view.layoutIfNeeded()
        }
        try await Task.sleep(for: .seconds(0.6))
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1
        let image = UIGraphicsImageRenderer(size: size, format: format).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
        try XCTUnwrap(image.pngData()).write(to: folder.appendingPathComponent("\(name).png"))
        window.isHidden = true
    }
}
