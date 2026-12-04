import SwiftUI
import XCTest
@testable import GolfArcade

/// 12-04 PLAY flow (Adnan 12-02): PLAY → how you play (phone only / phone to phone / phone to screen) → sport → modes (Exhibition,
/// Quick Play Online, Play vs Friends + the party modes), with the party's locks. Logic tests, then the proof snapshots
/// (written to $PF_SNAP_DIR, default work/play-flow-1204/proof).
@MainActor
final class PlayFlowTests: XCTestCase {
    private var flow: PlayFlow { .shared }
    private var performed: [PlayOption.Action] = []
    private var unity: [String] = []
    private var ctx = PlayContext()

    override func setUp() async throws {
        flow.debugReset()
        performed = []; unity = []; ctx = PlayContext(displayConnected: true)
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
        XCTAssertEqual(flow.title, "How are you playing?")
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

    func testArrowsWrapAndSelectPressesTheLitEntry() {
        flow.debugShow(.device, device: .phoneToScreen)
        XCTAssertEqual(flow.lit?.id, "device-phoneToScreen", "the last way you played is lit")
        flow.move("down"); XCTAssertEqual(flow.lit?.id, "device-phoneOnly")
        flow.move("up"); flow.move("up"); XCTAssertEqual(flow.lit?.id, "device-phoneToPhone")
        flow.select(); XCTAssertEqual(flow.step, .sport); XCTAssertEqual(flow.device, .phoneToPhone)
        XCTAssertEqual(flow.lit?.enabled, true, "the lit sport is never a locked one")
    }

    func testTennisIsGreyedWithoutABigScreen() {
        for device in [PlayDevice.phoneOnly, .phoneToPhone] {
            let tennis = PlayFlow.sports(device, ctx).first { $0.id == "sport-tennis" }
            XCTAssertEqual(tennis?.lock, PlayFlow.tennisLock, device.rawValue)
        }
        XCTAssertNil(PlayFlow.sports(.phoneToScreen, ctx).first { $0.id == "sport-tennis" }?.lock)
        flow.debugShow(.sport, device: .phoneOnly)
        flow.choose("sport-tennis")
        XCTAssertEqual(flow.step, .sport, "refused"); XCTAssertEqual(flow.notice, PlayFlow.tennisLock); XCTAssertEqual(flow.refusals, 1)
        // a screen picked but not connected yet: tennis modes wait for it
        ctx.displayConnected = false
        XCTAssertTrue(PlayFlow.modes(.phoneToScreen, .tennis, ctx).allSatisfy { $0.lock == "Connect your TV or laptop first" })
    }

    func testModesFitTheWayYouPlay() {
        let golfOnly = PlayFlow.modes(.phoneOnly, .golf, ctx)
        XCTAssertEqual(golfOnly.first { $0.id == "mode-exhibition" }?.action, .setup("bay-golf-round"))
        XCTAssertEqual(golfOnly.first { $0.id == "mode-quick" }?.action, .station("bay-golf-online"))
        XCTAssertEqual(golfOnly.first { $0.id == "mode-friends" }?.action, .local(.golf, everyonesPhone: false), "phone only: pass this phone")
        let golfPhones = PlayFlow.modes(.phoneToPhone, .bowling, ctx)
        XCTAssertEqual(ids(golfPhones), ["mode-exhibition", "mode-quick", "mode-friends", "mode-cast", "mode-elimination"])
        XCTAssertEqual(golfPhones.first { $0.id == "mode-friends" }?.action, .local(.bowling, everyonesPhone: true))
        XCTAssertEqual(golfPhones.first { $0.id == "mode-cast" }?.action, .station("bay-bowling-cast"))
        XCTAssertEqual(PlayFlow.modes(.phoneToScreen, .bowling, ctx).first { $0.id == "mode-exhibition" }?.action, .setup("bay-bowling-exhibition"))
        let tennis = PlayFlow.modes(.phoneToScreen, .tennis, ctx)
        XCTAssertEqual(ids(tennis), ["mode-exhibition", "mode-quick", "mode-friends", "mode-tournament"])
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
        XCTAssertEqual(PlayFlow.modes(.phoneToPhone, .golf, ctx).first { $0.id == "mode-cast" }?.lock, PlayFlow.partyLock)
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
        flow.choose("mode-cast")
        XCTAssertEqual(performed.last, .station("bay-golf-cast"))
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
        flow.debugShow(.device, device: .phoneToScreen)
        try await save(PlayFlowScreen(), "01-step1-how-phone-upright", phone)
        try await save(PlayFlowScreen(), "01-step1-how-phone-sideways", side)
        try await save(PlayFlowScreen(tv: true), "01-step1-how-tv", tv)
        try await save(PlayFlowRemote(), "01-step1-how-remote", phone, backdrop: false)
        // step 2: phone only, tennis greyed
        flow.debugShow(.sport, device: .phoneOnly)
        try await save(PlayFlowScreen(), "02-step2-sport-phoneonly-upright", phone)
        try await save(PlayFlowScreen(), "02-step2-sport-phoneonly-sideways", side)
        flow.choose("sport-tennis")
        try await save(PlayFlowScreen(), "02-step2-sport-phoneonly-tennis-refused", phone)
        flow.debugShow(.sport, device: .phoneToScreen, sport: .tennis)
        try await save(PlayFlowScreen(tv: true), "02-step2-sport-screen-tv", tv)
        try await save(PlayFlowRemote(), "02-step2-sport-screen-remote", phone, backdrop: false)
        // step 3
        flow.debugShow(.mode, device: .phoneOnly, sport: .golf)
        try await save(PlayFlowScreen(), "03-step3-golf-phoneonly-upright", phone)
        try await save(PlayFlowScreen(), "03-step3-golf-phoneonly-sideways", side)
        flow.debugShow(.mode, device: .phoneToPhone, sport: .bowling)
        try await save(PlayFlowScreen(), "03-step3-bowling-phonetophone-upright", phone)
        flow.debugShow(.mode, device: .phoneToScreen, sport: .tennis)
        try await save(PlayFlowScreen(tv: true), "03-step3-tennis-screen-tv", tv)
        try await save(PlayFlowRemote(), "03-step3-tennis-screen-remote", phone, backdrop: false)
        // the party's locks (two friends in your party)
        ctx.partyFriends = 2; ctx.partyQuickMatch = true; ctx.elimination = true
        flow.debugShow(.sport, device: .phoneToScreen, sport: .golf)
        try await save(PlayFlowScreen(tv: true), "04-party-step2-sport-tv", tv)
        flow.debugShow(.mode, device: .phoneToScreen, sport: .golf, focus: 0)
        try await save(PlayFlowScreen(tv: true), "04-party-step3-golf-tv-solo-locked", tv)
        try await save(PlayFlowRemote(), "04-party-step3-golf-remote-solo-locked", phone, backdrop: false)
        flow.debugShow(.mode, device: .phoneToPhone, sport: .golf)
        flow.choose("mode-exhibition")
        try await save(PlayFlowScreen(), "04-party-step3-golf-phonetophone-refused-upright", phone)
        try await save(PlayFlowScreen(), "04-party-step3-golf-phonetophone-sideways", side)
    }

    private func save<V: View>(_ view: V, _ name: String, _ size: CGSize, backdrop: Bool = true) async throws {
        let folder = URL(fileURLWithPath: ProcessInfo.processInfo.environment["PF_SNAP_DIR"]
                         ?? URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("work/play-flow-1204/proof").path,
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
        window.frame = CGRect(origin: .zero, size: size); window.rootViewController = host; window.isHidden = false
        host.view.frame = window.bounds; host.view.layoutIfNeeded()
        try await Task.sleep(for: .seconds(0.6))
        let image = UIGraphicsImageRenderer(size: size).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
        try XCTUnwrap(image.pngData()).write(to: folder.appendingPathComponent("\(name).png"))
        window.isHidden = true
    }
}
