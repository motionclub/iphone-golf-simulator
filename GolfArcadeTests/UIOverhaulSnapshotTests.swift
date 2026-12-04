import SwiftUI
import XCTest
@testable import GolfArcade

/// UI OVERHAUL 11-15 ("UI overhaul.zip" → 01 Current UI): every map's skin is complete, and the phone's controllers and loading
/// screens render in it (written to $UO_SNAP_DIR for the proof boards next to the design boards).
@MainActor
final class UIOverhaulSnapshotTests: XCTestCase {
    func testEveryMapHasItsSculptedPiecesAndLoadingArt() {
        XCTAssertEqual(MapSkin.all.count, 9)   // 2026-11-21: three open-air bowling alleys replace the four indoor ones
        for skin in MapSkin.all {
            // the open-air bowling alleys (11-21) have no sculpted pieces yet: their HUD draws plain plates in the map's colours
            if skin.sport != .bowling {
                XCTAssertNotNil(skin.titleImage, "\(skin.id) title")
                XCTAssertNotNil(skin.plateImage, "\(skin.id) plate")
            }
            if skin.sport == .tennis { XCTAssertNotNil(skin.eventImage, "\(skin.id) point banner") }
            for art in skin.loadingArt { XCTAssertNotNil(MapSkin.image(art), art) }
            // map names stand alone: no sport words in a title
            for word in ["TENNIS", "GOLF", "BOWLING"] { XCTAssertFalse(skin.title.uppercased().contains(word)) }
        }
        XCTAssertEqual(MapSkin.of(sport: "golf", venue: "wildisles+9").id, "golf-wildisles")
        XCTAssertEqual(MapSkin.of(sport: "bowling", venue: "magma").id, "bowling-crater")
        XCTAssertEqual(MapSkin.of(sport: "tennis", venue: "nowhere").id, "tennis-resort")
    }

    func testControllerAndLoadingSnapshots() async throws {
        let s = SportsSession.shared, menu = TennisMenu.shared
        let saved = (s.sport, s.tennisVenue, s.golfCourse, s.bowlingVenue, s.ready, s.paused, s.setupStage, s.tennisPhase)
        let savedName = s.players.indices.contains(s.playerIndex) ? s.players[s.playerIndex].name : nil
        if let _ = savedName { s.players[s.playerIndex].name = "Adnan" }
        defer {
            s.sport = saved.0; s.tennisVenue = saved.1; s.golfCourse = saved.2; s.bowlingVenue = saved.3; s.ready = saved.4; s.paused = saved.5
            s.setupStage = saved.6; s.tennisPhase = saved.7; s.loading.cancel(); s.timingPrompt = false
            if let savedName { s.players[s.playerIndex].name = savedName }
        }
        let start = LoadingModel.clockNow
        for skin in MapSkin.all {
            let venue = String(skin.id.split(separator: "-", maxSplits: 1)[1])
            s.sport = skin.sport.rawValue
            switch skin.sport { case .tennis: s.tennisVenue = venue; case .golf: s.golfCourse = venue; case .bowling: s.bowlingVenue = venue }
            // loading at 68 % (board 11)
            menu.debugShow(.loading, launch: MenuLaunch(sport: skin.sport == .golf ? .golf : .tennis, mode: skin.sport == .golf ? .round : .exhibition))
            s.loading.begin(now: start); s.loading.reach(0.68)
            s.loading.tick(now: start.addingTimeInterval(LoadingModel.firstTipDelay + 0.1))
            try await save(LoadingScreen(menu: menu, compact: false), "loading-\(skin.id)-tv", size: CGSize(width: 1280, height: 720))
            try await save(LoadingScreen(menu: menu, compact: true), "loading-\(skin.id)-phone")
            s.loading.cancel()
            s.ready = true; s.paused = false; s.setupStage = .playing
            switch skin.sport {
            case .tennis:
                s.tennisPhase = "serve"
                try await save(TennisRacketController(session: s), "controller-\(skin.id)-serve")
                s.tennisPhase = "rally"; s.stamina = 0.82
                try await save(TennisRacketController(session: s), "controller-\(skin.id)-rally")
                s.setupStage = .ready
                try await save(TennisRacketController(session: s), "controller-\(skin.id)-ready")
                s.setupStage = .playing
            case .golf:
                var r = GolfControllerReading.waiting
                r.hole = 1; r.name = "Hole 1"; r.par = 4; r.yards = 416; r.wind = 0; r.clubIndex = 0; r.clubName = "Driver"; r.clubYards = 240
                s.golfController = r; s.golfPhase = "Aim"; s.golfShotReady = true
                try await save(GolfPhoneController(session: s), "controller-\(skin.id)")
            case .bowling:
                s.bowlingState = "Setup|Adnan|4|1|20|Good|17.2|5|300|0|1|0|0"
                try await save(BowlingPhoneController(session: s), "controller-\(skin.id)")
            }
        }
    }

    /// 11-16: phone-only (handheld) decks in every golf and bowling skin, the Daily Challenge's loading in the map UI (DAILY
    /// CHALLENGE on the course plate, no old gold header), and the golf lesson wearing its real map (Cliffside), not the last pick.
    func testHandheldDailyAndLessonSnapshots() async throws {
        let s = SportsSession.shared, menu = TennisMenu.shared
        let saved = (s.sport, s.golfCourse, s.bowlingVenue, s.ready, s.paused, s.setupStage)
        let savedName = s.players.indices.contains(s.playerIndex) ? s.players[s.playerIndex].name : nil
        if savedName != nil { s.players[s.playerIndex].name = "Adnan" }
        defer {
            s.sport = saved.0; s.golfCourse = saved.1; s.bowlingVenue = saved.2; s.ready = saved.3; s.paused = saved.4; s.setupStage = saved.5
            s.loading.cancel(); s.debugPhonePlay(false); LessonCenter.shared.end()
            if let savedName { s.players[s.playerIndex].name = savedName }
        }
        let start = LoadingModel.clockNow
        // the Daily Challenge loading (TV + phone)
        s.sport = "golf"; s.golfCourse = "cliffside"
        var daily = MenuLaunch(sport: .golf, mode: .round); daily.holeInOne = 20261116
        menu.debugShow(.loading, launch: daily)
        s.loading.begin(now: start); s.loading.reach(0.68); s.loading.tick(now: start.addingTimeInterval(LoadingModel.firstTipDelay + 0.1))
        try await save(LoadingScreen(menu: menu, compact: false), "loading-golf-daily-tv", size: CGSize(width: 1280, height: 720))
        try await save(LoadingScreen(menu: menu, compact: true), "loading-golf-daily-phone")
        s.loading.cancel()
        // the golf lesson on Cliffside whatever course was picked last
        s.golfCourse = "magma"; LessonCenter.shared.begin(.golf)
        XCTAssertEqual(s.shownGolfCourse, "cliffside"); XCTAssertEqual(MapSkin.current.id, "golf-cliffside")
        menu.debugShow(.loading, launch: MenuLaunch(sport: .golf, mode: .tutorial))
        s.loading.begin(now: start); s.loading.reach(0.4)
        try await save(LoadingScreen(menu: menu, compact: true), "loading-golf-lesson-phone")
        s.loading.cancel(); LessonCenter.shared.end()
        XCTAssertEqual(s.shownGolfCourse, "magma")
        // handheld decks
        s.debugPhonePlay(true); s.ready = true; s.paused = false; s.setupStage = .playing
        for skin in MapSkin.all where skin.sport != .tennis {
            let venue = String(skin.id.split(separator: "-", maxSplits: 1)[1])
            s.sport = skin.sport.rawValue
            if skin.sport == .golf {
                s.golfCourse = venue
                var r = GolfControllerReading.waiting
                r.hole = 1; r.name = "Hole 1"; r.par = 4; r.yards = 416; r.wind = 0; r.clubIndex = 0; r.clubName = "Driver"; r.clubYards = 240
                s.golfController = r; s.golfPhase = "Aim"; s.golfShotReady = true
                try await save(GolfPhoneController(session: s), "handheld-controller-\(skin.id)")
            } else {
                s.bowlingVenue = venue
                s.bowlingState = "Setup|Adnan|4|1|20|Good|17.2|5|300|0|1|0|0"
                try await save(BowlingPhoneController(session: s), "handheld-controller-\(skin.id)")
            }
        }
    }

    /// 11-24, Adnan: the phone with no TV loads sideways ("include this for loading screens as well")
    func testPhoneLoadingSideways() async throws {
        let s = SportsSession.shared, menu = TennisMenu.shared
        let saved = (s.sport, s.golfCourse)
        defer { s.sport = saved.0; s.golfCourse = saved.1; s.loading.cancel() }
        for (sport, venue) in [("golf", "cliffside"), ("bowling", "beachcourt")] {
            s.sport = sport; if sport == "golf" { s.golfCourse = venue } else { s.bowlingVenue = venue }
            menu.debugShow(.loading, launch: MenuLaunch(sport: sport == "golf" ? .golf : .tennis, mode: sport == "golf" ? .round : .exhibition))
            let start = LoadingModel.clockNow
            s.loading.begin(now: start); s.loading.reach(0.55)
            s.loading.tick(now: start.addingTimeInterval(LoadingModel.firstTipDelay + 0.1))
            try await save(SidewaysAwareLoading(menu: menu), "loading-sideways-\(sport)", size: CGSize(width: 874, height: 402))
            s.loading.cancel()
        }
    }

    /// 11-30, Adnan: "Return to the classic joystick instead of the trackpad": the stick on the TV controller (over the phone's hole
    /// map) and on the handheld deck, aiming a little right, plus a putt. UO_SNAP_DIR saves them for work/golf-joystick-1130.
    func testGolfJoystickSnapshots() async throws {
        let s = SportsSession.shared
        let saved = (s.sport, s.golfCourse, s.ready, s.paused, s.setupStage, s.golfControllerMap)
        defer { s.sport = saved.0; s.golfCourse = saved.1; s.ready = saved.2; s.paused = saved.3; s.setupStage = saved.4; s.golfControllerMap = saved.5; s.debugPhonePlay(false) }
        s.sport = "golf"; s.golfCourse = "cliffside"; s.ready = true; s.paused = false; s.setupStage = .playing
        // a stand-in for the hole map Unity renders (sea, fairway, green): the real one arrives over the bridge
        s.golfControllerMap = UIGraphicsImageRenderer(size: CGSize(width: 300, height: 420)).image { c in
            UIColor(red: 0.16, green: 0.55, blue: 0.75, alpha: 1).setFill(); c.fill(CGRect(x: 0, y: 0, width: 300, height: 420))
            UIColor(red: 0.30, green: 0.66, blue: 0.27, alpha: 1).setFill(); UIBezierPath(roundedRect: CGRect(x: 70, y: 40, width: 150, height: 360), cornerRadius: 70).fill()
            UIColor(red: 0.45, green: 0.80, blue: 0.36, alpha: 1).setFill(); UIBezierPath(ovalIn: CGRect(x: 95, y: 50, width: 100, height: 80)).fill()
        }
        var r = GolfControllerReading.waiting
        r.hole = 9; r.name = "Hole 9"; r.par = 4; r.yards = 388; r.wind = 9; r.windDegrees = 70; r.aimDegrees = 12
        r.clubIndex = 0; r.clubName = "Driver"; r.clubYards = 240
        r.direction = .init(x: 0.21, y: 0.98); r.ball = .init(x: 0.5, y: 0.08); r.pin = .init(x: 0.48, y: 0.78); r.landing = .init(x: 0.58, y: 0.62)
        r.path = (1...12).map { i in let t = Double(i) / 13; return .init(x: 0.5 + 0.08 * t, y: 0.08 + 0.54 * t) }
        s.golfController = r; s.golfPhase = "Aim"; s.golfShotReady = true
        s.debugPhonePlay(false)
        // (the first window a test run draws can come out half laid out: draw it once to settle)
        try await save(GolfPhoneController(session: s), "golf-joystick-tv")
        try await save(GolfPhoneController(session: s), "golf-joystick-tv")
        s.debugPhonePlay(true)
        try await save(GolfPhoneController(session: s), "golf-joystick-handheld")
        // a putt: the stick aims along the ball → pin map, the meter marks on it
        r.clubIndex = 9; r.clubName = "Putter"; r.clubYards = 30; r.yards = 9; r.wind = 0; r.aimDegrees = -4
        r.direction = .init(x: -0.07, y: 1); r.path = nil; r.landing = nil
        r.targets = [.init(x: 0.5, y: 0.3), .init(x: 0.5, y: 0.45), .init(x: 0.5, y: 0.6), .init(x: 0.5, y: 0.75)]; r.targetLabels = ["8 ft", "16 ft", "24 ft", "32 ft"]
        s.golfController = r
        s.debugPhonePlay(false)
        try await save(GolfPhoneController(session: s), "golf-joystick-tv-putt")
    }

    /// 11-24, Adnan: "it needs to show the direction of the wind on the trackpad": both golf pads with a 9 mph crosswind.
    func testGolfPadWindSnapshots() async throws {
        let s = SportsSession.shared
        let saved = (s.sport, s.golfCourse, s.ready, s.paused, s.setupStage)
        defer { s.sport = saved.0; s.golfCourse = saved.1; s.ready = saved.2; s.paused = saved.3; s.setupStage = saved.4; s.debugPhonePlay(false) }
        s.sport = "golf"; s.golfCourse = "cliffside"; s.ready = true; s.paused = false; s.setupStage = .playing
        var r = GolfControllerReading.waiting
        r.hole = 9; r.name = "Hole 9"; r.par = 4; r.yards = 388; r.wind = 9; r.windDegrees = 70; r.aimDegrees = 8
        r.clubIndex = 0; r.clubName = "Driver"; r.clubYards = 240
        s.golfController = r; s.golfPhase = "Aim"; s.golfShotReady = true
        s.debugPhonePlay(false)
        try await save(GolfPhoneController(session: s), "golf-pad-wind-tv")
        s.debugPhonePlay(true)
        try await save(GolfPhoneController(session: s), "golf-pad-wind-handheld")
    }

    /// ITEM SHOP 12-03: the boot screen and the match loading screen say there is a new item shop with free items to claim, on the TV
    /// and on an upright phone, until every free item is claimed.
    func testShopNewsOnTheLoadingScreens() async throws {
        let s = SportsSession.shared, menu = TennisMenu.shared
        let saved = (s.sport, s.tennisVenue), shop = ItemShop.defaults.stringArray(forKey: ItemShop.key)
        defer { s.sport = saved.0; s.tennisVenue = saved.1; s.loading.cancel(); ItemShop.defaults.set(shop, forKey: ItemShop.key) }
        ItemShop.resetForTesting()
        XCTAssertEqual(ItemShop.unclaimedCount, ItemShop.offers.count)
        try await save(HubLoadingScreen(hub: .shared), "shop-news-boot-tv", size: CGSize(width: 1280, height: 720))
        try await save(HubLoadingScreen(hub: .shared, upright: CGSize(width: 402, height: 874)), "shop-news-boot-phone")
        s.sport = "tennis"; s.tennisVenue = "resort"
        menu.debugShow(.loading, launch: MenuLaunch(sport: .tennis, mode: .exhibition))
        let start = LoadingModel.clockNow
        s.loading.begin(now: start); s.loading.reach(0.68); s.loading.tick(now: start.addingTimeInterval(LoadingModel.firstTipDelay + 0.1))
        try await save(LoadingScreen(menu: menu, compact: false), "shop-news-match-tv", size: CGSize(width: 1280, height: 720))
        try await save(LoadingScreen(menu: menu, compact: true), "shop-news-match-phone")
        ItemShop.offers.forEach { ItemShop.claim($0.id) }
        XCTAssertEqual(ItemShop.unclaimedCount, 0)
        try await save(LoadingScreen(menu: menu, compact: false), "shop-news-match-tv-all-claimed", size: CGSize(width: 1280, height: 720))
    }

    private func save<V: View>(_ view: V, _ name: String, size: CGSize = CGSize(width: 402, height: 874)) async throws {
        let folder = URL(fileURLWithPath: ProcessInfo.processInfo.environment["UO_SNAP_DIR"] ?? NSTemporaryDirectory() + "ui-overhaul", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
        let host = UIHostingController(rootView: view)
        let window = UIWindow(windowScene: scene)
        window.frame = CGRect(origin: .zero, size: size); window.rootViewController = host; window.isHidden = false
        host.view.frame = window.bounds; host.view.layoutIfNeeded()
        try await Task.sleep(for: .seconds(0.8))
        let image = UIGraphicsImageRenderer(size: size).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
        try XCTUnwrap(image.pngData()).write(to: folder.appendingPathComponent("\(name).png"))
        window.isHidden = true
    }
}
