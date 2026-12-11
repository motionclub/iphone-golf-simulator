import XCTest
import SwiftUI
@testable import GolfArcade

/// Baseball (PLAN_Baseball.md): playable, its Plaza rows, the state line Unity sends the controller, a finished game's XP,
/// and the online lobby's rules (one against one, Harbor Park, a TV on every phone).
@MainActor final class BaseballMenuTests: XCTestCase {
    func testBaseballIsPlayable() {
        XCTAssertTrue(Sport.baseball.playable)
        XCTAssertEqual(Sport.baseball.icon, "figure.baseball")
        XCTAssertFalse(GameTips.tips(for: .baseball).isEmpty)
    }

    func testThePlazaRowsAreRouted() {
        for bay in ["bay-baseball-play", "bay-baseball-home", "bay-baseball-pass", "bay-baseball-online"] { XCTAssertNotNil(HubSession.route(bay), bay) }
        XCTAssertEqual(HubSession.benchSport("bay-baseball-online"), .baseball)
        XCTAssertTrue(HubSession.partyBays.contains("bay-baseball-online"))
        XCTAssertTrue(HubSession.soloStations.contains("bay-baseball-play"))
        XCTAssertTrue(HubSession.soloStations.contains("bay-baseball-home"))
    }

    func testTheStateLineReadsEveryField() {
        let s = BaseballControllerState("windup|pitch|3|0|2|3|2|5|4|6|Gulls|Parrots|1|Perfect|81||Kai|0.42")
        XCTAssertEqual(s.phase, "windup"); XCTAssertTrue(s.pitching); XCTAssertTrue(s.inWindup); XCTAssertFalse(s.canThrow)
        XCTAssertEqual(s.inning, 3); XCTAssertFalse(s.top); XCTAssertEqual(s.outs, 2); XCTAssertEqual(s.balls, 3); XCTAssertEqual(s.strikes, 2)
        XCTAssertTrue(s.on(1)); XCTAssertFalse(s.on(2)); XCTAssertTrue(s.on(3))
        XCTAssertEqual(s.awayRuns, 4); XCTAssertEqual(s.homeRuns, 6); XCTAssertEqual(s.pitch, 1); XCTAssertEqual(s.grade, "Perfect")
        XCTAssertEqual(s.batter, "Kai"); XCTAssertEqual(s.meter, "0.42")
        XCTAssertTrue(BaseballControllerState("prepitch|pitch|1|1|0|0|0|0|0|0|A|B|0||||Bo|").canThrow)
        XCTAssertEqual(BaseballControllerState("short|line").phase, "intro", "a short line leaves the defaults")
    }

    func testTheArcadeFieldsAreRead() {
        // batting in the bottom half (the home side's stars), a super armed, half charged, the dive prompt up
        let s = BaseballControllerState("pitch|bat|2|0|1|1|1|0|2|3|Gulls|Parrots|0|Good|92||Mo|||0.75|2.50|1|0.50|dive")
        XCTAssertEqual(s.starsAway, 0.75); XCTAssertEqual(s.starsHome, 2.5); XCTAssertTrue(s.armed); XCTAssertEqual(s.charge, 0.5); XCTAssertEqual(s.clutch, "dive")
        XCTAssertEqual(s.myStars, 2.5); XCTAssertTrue(s.canSuper)
        // pitching in the top half spends the home side's stars; under one star there is no super
        let p = BaseballControllerState("prepitch|pitch|1|1|0|0|0|0|0|0|A|B|0||||Bo|||0.5|0.9|0|0|")
        XCTAssertEqual(p.myStars, 0.9); XCTAssertFalse(p.canSuper); XCTAssertEqual(p.clutch, "")
        XCTAssertEqual(BaseballControllerState("prepitch|pitch|1|1|0|0|0|0|0|0|A|B|0||||Bo|").starsHome, 0, "an older line has no meters")
    }

    func testAFinishedGameIsCountedAndPaid() {
        let stats = BaseballGameStats(line: "runs=5;allowed=0;won=1;tie=0;hits=3;homers=1;rbi=4;atbats=5;strikeouts=6;innings=3;walkoff=0;team=Gulls;opponent=Parrots")
        XCTAssertTrue(stats.won); XCTAssertEqual(stats.hits, 3); XCTAssertEqual(stats.homers, 1); XCTAssertEqual(stats.opponent, "Parrots")
        let lines = Progression.baseballBreakdown(stats).map(\.title)
        XCTAssertEqual(lines.first, "Game played")
        for title in ["Win", "Hits", "Home runs", "Runs batted in", "Strikeouts thrown", "Shutout"] { XCTAssertTrue(lines.contains(title), title) }
        let loss = BaseballGameStats(line: "runs=1;allowed=4;won=0;innings=3")
        XCTAssertFalse(loss.won)
        XCTAssertFalse(Progression.baseballBreakdown(loss).map(\.title).contains("Win"))
    }

    func testTheOnlineLobbyIsOneAgainstOneAtHarborPark() {
        XCTAssertTrue(MultiplayerSport.baseball.headToHead)
        XCTAssertEqual(MultiplayerSport.baseball.onlineBay, "bay-baseball-online")
        XCTAssertTrue(MultiplayerLobby.validVenue("harbor", sport: .baseball))
        XCTAssertFalse(MultiplayerLobby.validVenue("resort", sport: .baseball))
    }

    /// Pictures of the phone's baseball controller (MENU_SNAP_DIR, default tmp/baseball-controller): pitching, the windup, batting with
    /// a super ready, watching, and the clutch prompt. Lines: phase|role|inning|top|outs|balls|strikes|bases|awayRuns|homeRuns|away|
    /// home|pitch|grade|mph|sticker|batter|meter|passTo|starsAway|starsHome|armed|charge|clutch.
    func testControllerSnapshots() async throws {
        let session = SportsSession.shared
        let lines = [
            ("pitch", "prepitch|pitch|2|1|1|2|1|3|2|1|Gulls|Parrots|1|Perfect|91||Kai|||1.25|2.0|0|0|"),
            ("windup", "windup|pitch|2|1|1|2|1|3|2|1|Gulls|Parrots|0||||Kai|0.6||1.25|2.0|1|0|"),
            ("bat", "pitch|bat|3|0|2|3|2|5|4|6|Gulls|Parrots|2|Good|84||Mo|||2.0|1.5|1|0.6|"),
            ("bat-result", "result|bat|3|0|2|1|1|5|4|6|Gulls|Parrots|2|Good|84|HOME RUN!|Mo|||2.0|1.5|0|0|"),
            ("watch", "result|watch|1|1|0|0|1|0|0|0|Gulls|Parrots|0||||Ira|||1|1|0|0|"),
        ]
        for (name, line) in lines {
            session.baseballState = line
            try await snap(BaseballPhoneController(session: session), "baseball-\(name)")
        }
        session.baseballState = ""
    }

    private func snap<V: View>(_ view: V, _ name: String, size: CGSize = CGSize(width: 402, height: 874)) async throws {
        let folder = URL(fileURLWithPath: ProcessInfo.processInfo.environment["MENU_SNAP_DIR"] ?? NSTemporaryDirectory() + "baseball-controller", isDirectory: true)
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
