import XCTest
@testable import GolfArcade

/// The TV picture's log (TVLinkMonitor.swift). 11-30: Unity reports the Graphics preset it set up on the TV; nothing adapts it.
@MainActor
final class TVLinkMonitorTests: XCTestCase {
    func testUnitysReportIsRead() {
        let monitor = TVLinkMonitor.shared
        monitor.receive("high|attach|60|1080|airplay|[LG] webOS TV UP7070PUD")
        XCTAssertEqual(monitor.quality, "high")
        XCTAssertEqual(monitor.reason, "attach")
        XCTAssertEqual(monitor.fps, 60)
        XCTAssertEqual(monitor.drawnLines, 1080)
        XCTAssertEqual(monitor.kind, "airplay")
        XCTAssertEqual(monitor.tvName, "[LG] webOS TV UP7070PUD", "a name with spaces survives")
        monitor.receive("broken")
        XCTAssertEqual(monitor.quality, "high", "a malformed report changes nothing")
        monitor.receive("low|preset|60|720|cable|Living Room|TV")
        XCTAssertEqual(monitor.drawnLines, 720)
        XCTAssertEqual(monitor.tvName, "Living Room|TV", "the name is the rest of the line")
    }
}
