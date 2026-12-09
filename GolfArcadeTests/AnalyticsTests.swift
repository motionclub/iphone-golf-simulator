import XCTest
@testable import GolfArcade

@MainActor final class AnalyticsTests: XCTestCase {
    /// 12-07: the game's stall count (NativeSportsSession "stalls") becomes match_performance fields; junk pairs are dropped.
    func testStallLineBecomesPerformanceFields() {
        let f = SportsSession.stallFields("unity_stalls=12;stall_render=4;stall_at=Flight:7,Address:2;broken;=x;gc_per_min=1.5")
        XCTAssertEqual(f["unity_stalls"], "12"); XCTAssertEqual(f["stall_render"], "4")
        XCTAssertEqual(f["stall_at"], "Flight:7,Address:2"); XCTAssertEqual(f["gc_per_min"], "1.5")
        XCTAssertEqual(f.count, 4)
        XCTAssertTrue(SportsSession.stallFields("").isEmpty)
    }
    func testEventWritesExactlyOneLocalDiagnosticsLine() async throws {
        let event = "analytics_test_\(UUID().uuidString)"
        Analytics.clearEvents(); Analytics.track(event, ["step": "account", "result": "guest"])
        XCTAssertEqual(Analytics.events.count, 1)
        let line = try XCTUnwrap(Analytics.events.first)
        XCTAssertTrue(line.contains("analytics \(event) t="))
        XCTAssertTrue(line.contains("step=account")); XCTAssertTrue(line.contains("result=guest"))
        let url = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask)[0].appendingPathComponent("SportsDiagnostics.log")
        var lines: [Substring] = []
        for _ in 0..<50 {
            lines = ((try? String(contentsOf: url, encoding: .utf8)) ?? "").split(separator: "\n").filter { $0.contains(event) }
            if !lines.isEmpty { break }; try await Task.sleep(for: .milliseconds(20))
        }
        XCTAssertEqual(lines.count, 1); XCTAssertTrue(lines.first?.contains(line) == true)
    }
    func testEventsAreMonotonicBoundedAndEscaped() {
        Analytics.clearEvents(); let before = Analytics.secondsSinceInstall
        for _ in 0..<205 { Analytics.track("bounded", ["text": "two words\nnext"]) }
        XCTAssertEqual(Analytics.events.count, 200)
        XCTAssertGreaterThanOrEqual(Analytics.secondsSinceInstall, before)
        XCTAssertTrue(Analytics.events.allSatisfy { !$0.contains("\n") && $0.contains("text=two%20words%0Anext") })
    }
    func testTelemetryEventCarriesTelemetryDeckShape() throws {
        let telemetry = Telemetry.shared
        telemetry.testAppID = "TEST-APP"; telemetry.discardQueue()
        defer { telemetry.discardQueue(); telemetry.testAppID = nil }
        Analytics.track("match_start", ["sport": "golf", "seconds": "12"])
        let event = try XCTUnwrap(telemetry.queued.last)
        XCTAssertEqual(event["appID"] as? String, "TEST-APP")
        XCTAssertEqual(event["type"] as? String, "match_start")
        XCTAssertEqual(event["isTestMode"] as? String, "true")
        XCTAssertEqual(event["floatValue"] as? Double, 12)
        XCTAssertEqual((event["clientUser"] as? String)?.count, 64)   // a SHA-256 hash, never the raw ID
        XCTAssertFalse((event["sessionID"] as? String ?? "").isEmpty)
        let payload = try XCTUnwrap(event["payload"] as? [String: String])
        XCTAssertEqual(payload["sport"], "golf")
        XCTAssertEqual(payload["TelemetryDeck.Device.operatingSystem"], "iOS")
        XCTAssertNotNil(payload["TelemetryDeck.AppInfo.version"])
        XCTAssertTrue(JSONSerialization.isValidJSONObject(telemetry.queued))
    }
    func testNothingQueuesWhenSharingIsOff() {
        let telemetry = Telemetry.shared, was = Analytics.sharing
        telemetry.testAppID = "TEST-APP"; telemetry.discardQueue(); Analytics.sharing = false
        defer { Analytics.sharing = was; telemetry.discardQueue(); telemetry.testAppID = nil }
        Analytics.track("match_start")
        XCTAssertTrue(telemetry.queued.isEmpty)
    }
}
