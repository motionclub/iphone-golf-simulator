import SwiftUI
import XCTest
@testable import GolfArcade

/// 11-30 pause and leave: the pause menu on a controller phone (solo, a Local Play guest, the Leave confirmation), "Paused by" on the
/// other phones, and the handheld layout's pause button, rendered in the simulator (written to $PL_SNAP_DIR for the README).
@MainActor
extension MultiplayerTests {
    func testPauseAndLeaveSnapshots() async throws {
        let s = SportsSession.shared
        let saved = (s.sport, s.golfCourse, s.bowlingVenue, s.ready, s.paused, s.setupStage, s.multiplayerMatchID, s.active)
        defer {
            s.sport = saved.0; s.golfCourse = saved.1; s.bowlingVenue = saved.2; s.ready = saved.3; s.paused = saved.4; s.setupStage = saved.5
            s.debugSetOnlineMatch(saved.6); s.active = saved.7; s.debugPhonePlay(false); s.loading.cancel()
        }
        s.sport = "golf"; s.golfCourse = "cliffside"; s.ready = true; s.paused = true; s.setupStage = .playing
        // (the simulator has no TV: solo shots play handheld, where Resume is live, as it is with a TV)
        s.debugSetOnlineMatch(nil); s.debugPhonePlay(true)
        try await snap(GolfPhoneController(session: s), "00-warmup", sheet: GamePauseMenu(session: s))

        // solo: Resume and Leave match, then the one confirmation (the pause menu is a sheet over the controller)
        try await snap(GolfPhoneController(session: s), "01-pause-menu-solo-golf-handheld", sheet: GamePauseMenu(session: s))
        try await snap(GolfPhoneController(session: s), "02-leave-confirm-solo", sheet: GamePauseMenu(session: s, confirmingLeave: true))

        // a Local Play guest's phone in a two-phone golf game (the case Adnan could not leave)
        s.debugPhonePlay(false)
        let p = try nearbyParty(2); defer { p.close() }
        try start(p, .golf)
        XCTAssertTrue(p.services[1].pauseHoldsEveryone, "Local Play: a pause holds everyone")
        let guest = p.services[1]
        s.debugSetOnlineMatch(guest.lobby?.matchID, seat: 1, controllerOnly: true)
        try await snap(GolfPhoneController(session: s), "03-pause-menu-guest-golf", sheet: GamePauseMenu(session: s, service: guest))
        try await snap(GolfPhoneController(session: s), "04-leave-confirm-guest-golf", sheet: GamePauseMenu(session: s, service: guest, confirmingLeave: true))
        // the host's phone: leaving ends it for everyone, and it says so
        try await snap(GolfPhoneController(session: s), "05-leave-confirm-host-golf", sheet: GamePauseMenu(session: s, service: p.host, confirmingLeave: true))
        // the TV dropped mid-round: Resume waits for it, Connect TV is right there
        s.debugSetOnlineMatch(nil)
        try await snap(GolfPhoneController(session: s), "05b-pause-menu-tv-dropped", sheet: GamePauseMenu(session: s))
        s.debugSetOnlineMatch(guest.lobby?.matchID, seat: 1, controllerOnly: true)

        // the other phone while the guest has it paused: Paused by, Resume for everyone, Leave match
        s.paused = false
        let bea = p.host.lobby!.displayName(of: p.host.lobby!.participants.first { $0.id == "b" }!)
        try await snap(ZStack { GolfPhoneController(session: s); PausedByCard(session: s, service: p.host, who: bea, holds: true) }, "06-paused-by-on-host")
        try await snap(ZStack { GolfPhoneController(session: s); PausedByCard(session: s, service: p.host, who: bea, holds: false) }, "07-paused-by-online-note")

        // tennis: the same menu, with its own options under Resume / Leave match
        s.sport = "tennis"; s.paused = true; s.debugSetOnlineMatch(nil); s.debugPhonePlay(true)
        try await snap(Color.black, "08-pause-menu-solo-tennis", sheet: GamePauseMenu(session: s))

        // handheld (no TV): the pause button on the golf and bowling decks, and the bowling controller with a TV (pause on every turn)
        s.paused = false
        s.sport = "golf"; s.debugPhonePlay(true)
        try await snap(GolfPhoneController(session: s), "09-handheld-golf-pause")
        s.sport = "bowling"; s.bowlingVenue = "rooftop"
        try await snap(BowlingPhoneController(session: s), "10-handheld-bowling-pause")
        s.debugPhonePlay(false)
        try await snap(BowlingPhoneController(session: s), "11-bowling-tv-controller-pause")
        // the pause menu over the handheld bowling deck
        s.paused = true; s.debugPhonePlay(true)
        try await snap(BowlingPhoneController(session: s), "12-pause-menu-handheld-bowling", sheet: GamePauseMenu(session: s))
    }

    /// party(_:) on links that stand for the nearby (Local Play) transport.
    private func nearbyParty(_ count: Int) throws -> Party {
        let bus = Bus(), runtime = Runtime(), host = runtime.service()
        host.setScreen(true); try host.host(using: bus.link("a"), nearby: true); try host.setSharedScreen(true)
        var services = [host], runtimes = [runtime]
        for n in 1..<count {
            let r = Runtime(), g = r.service(); g.setScreen(n == 0)
            try g.connect(using: bus.link(String(UnicodeScalar(97 + n)!)), nearby: true); services.append(g); runtimes.append(r)
        }
        return Party(bus: bus, services: services, runtimes: runtimes)
    }

    private func snap<V: View>(_ view: V, _ name: String, sheet: (some View)? = Optional<EmptyView>.none,
                               size: CGSize = CGSize(width: 402, height: 874)) async throws {
        let folder = URL(fileURLWithPath: ProcessInfo.processInfo.environment["PL_SNAP_DIR"] ?? NSTemporaryDirectory() + "pause-leave", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
        let host = UIHostingController(rootView: view)
        let window = UIWindow(windowScene: scene)
        window.frame = CGRect(origin: .zero, size: size); window.rootViewController = host; window.isHidden = false
        host.view.frame = window.bounds; host.view.layoutIfNeeded()
        if let sheet {
            // as the controllers present it: a full-height sheet over the controller
            let card = UIHostingController(rootView: sheet)
            card.modalPresentationStyle = .pageSheet
            card.sheetPresentationController?.detents = [.large()]
            host.present(card, animated: false)
        }
        try await Task.sleep(for: .seconds(1.2))
        let image = UIGraphicsImageRenderer(size: size).image { _ in window.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
        if name != "00-warmup" { try XCTUnwrap(image.pngData()).write(to: folder.appendingPathComponent("\(name).png")) }
        host.presentedViewController?.dismiss(animated: false)
        window.isHidden = true
    }
}
