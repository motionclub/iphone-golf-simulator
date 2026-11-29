import XCTest
@testable import GolfArcade

/// The phone's side of the TV link (2026-11-26): which AirPlay TV the network check times, when its Wi-Fi counts as dropping out,
/// and which tip the player gets.
@MainActor
final class TVLinkMonitorTests: XCTestCase {
    func testTheRouteNameFindsTheTVsBonjourName() {
        XCTAssertTrue(TVLinkMonitor.sameTV("[LG] webOS TV UP7070PUD", "[LG] webOS TV UP7070PUD"))
        XCTAssertTrue(TVLinkMonitor.sameTV("[LG] webOS TV UP7070PUD", "[lg] webos tv up7070pud "), "case and spaces")
        XCTAssertTrue(TVLinkMonitor.sameTV("Living Room Apple TV", "Living Room"), "a route name iOS shortened")
        XCTAssertFalse(TVLinkMonitor.sameTV("Adnan’s MacBook Air", "[LG] webOS TV UP7070PUD"))
        XCTAssertFalse(TVLinkMonitor.sameTV("", "Living Room"))
    }

    func testTheLGsDropoutsCountAsUnstableAndAQuietLinkAsSteady() {
        // measured 11-26: a third of the pings to the LG over 150 ms, steady over two minutes and during an AirPlay stream
        XCTAssertTrue(TVLinkMonitor.verdict(share: 0.33, was: nil))
        XCTAssertFalse(TVLinkMonitor.verdict(share: 0.0, was: true))
        // in between, the last verdict holds (no flapping on one slow sample)
        XCTAssertTrue(TVLinkMonitor.verdict(share: 0.10, was: true))
        XCTAssertFalse(TVLinkMonitor.verdict(share: 0.10, was: false))
        XCTAssertFalse(TVLinkMonitor.verdict(share: 0.10, was: nil))
    }

    func testTheMostFixableCauseIsTheTip() {
        XCTAssertEqual(TVLinkMonitor.cause(level: "lean", reason: "network", kind: "airplay", networkUnstable: true), .network)
        XCTAssertEqual(TVLinkMonitor.cause(level: "light", reason: "thermal", kind: "airplay", networkUnstable: false), .warm)
        XCTAssertEqual(TVLinkMonitor.cause(level: "steady30", reason: "waits", kind: "airplay", networkUnstable: false), .thirty)
        XCTAssertEqual(TVLinkMonitor.cause(level: "lean", reason: "waits", kind: "airplay", networkUnstable: nil), .slowTV)
        XCTAssertNil(TVLinkMonitor.cause(level: "guarded", reason: "waits", kind: "airplay", networkUnstable: false), "a small step needs no tip")
        XCTAssertNil(TVLinkMonitor.cause(level: "lean", reason: "waits", kind: "cable", networkUnstable: nil), "a cable is already the advice")
    }

    func testEveryTipNamesAFix() {
        for cause in [TVLinkMonitor.Tip.Cause.network, .warm, .thirty, .slowTV] {
            let tip = TVLinkMonitor.tip(for: cause)
            XCTAssertFalse(tip.title.isEmpty)
            XCTAssertFalse(tip.detail.isEmpty)
            XCTAssertEqual(tip.id, cause.rawValue)
        }
        XCTAssertTrue(TVLinkMonitor.tip(for: .network).detail.contains("network cable"))
        XCTAssertTrue(TVLinkMonitor.tip(for: .thirty).detail.contains("Apple TV"))
    }

    func testUnitysReportIsRead() {
        let monitor = TVLinkMonitor.shared
        monitor.receive("lean|waits|60|720|1080|airplay|[LG] webOS TV UP7070PUD")
        XCTAssertEqual(monitor.level, "lean")
        XCTAssertEqual(monitor.fps, 60)
        XCTAssertEqual(monitor.drawnLines, 720)
        XCTAssertEqual(monitor.streamLines, 1080)
        XCTAssertEqual(monitor.kind, "airplay")
        XCTAssertEqual(monitor.tvName, "[LG] webOS TV UP7070PUD", "a name with spaces survives")
        monitor.receive("broken")
        XCTAssertEqual(monitor.level, "lean", "a malformed report changes nothing")
    }
}
