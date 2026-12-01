import XCTest
@testable import GolfArcade

/// Settings → Display → Quality and Frame rate (2026-11-30): always 60 fps; the preset is auto-picked from the phone's model until the
/// player picks one, and their pick persists and wins. Unity's GameGraphicsTests checks the same table rows (GameGraphics.AutoFor).
final class GraphicsSettingsTests: XCTestCase {
    private var defaults: UserDefaults!
    private let suite = "GraphicsSettingsTests"

    override func setUp() {
        super.setUp()
        UserDefaults().removePersistentDomain(forName: suite)
        defaults = UserDefaults(suiteName: suite)
    }

    override func tearDown() {
        UserDefaults().removePersistentDomain(forName: suite)
        super.tearDown()
    }

    func testFrameRateIsAlwaysSixty() {
        XCTAssertEqual(GraphicsSettings.fps, 60)
    }

    func testTheFirstLoadPickFollowsThePhonesModel() {
        let rows: [(String, GraphicsQuality, String)] = [
            ("iPhone18,2", .ultra, "17 Pro Max (A19 Pro, the measured phone)"),
            ("iPhone18,1", .ultra, "17 Pro"),
            ("iPhone19,1", .ultra, "a newer phone"),
            ("iPhone18,4", .high, "Air (A19 Pro, 5-core GPU)"),
            ("iPhone18,3", .high, "17 (A19)"),
            ("iPhone17,1", .high, "16 Pro (A18 Pro)"),
            ("iPhone17,2", .high, "16 Pro Max (A18 Pro)"),
            ("iPhone17,3", .medium, "16 (A18)"),
            ("iPhone16,2", .medium, "15 Pro Max (A17 Pro)"),
            ("iPhone15,4", .medium, "15 (A16)"),
            ("iPhone15,2", .medium, "14 Pro (A16)"),
            ("iPhone17,5", .low, "16e (A18, 4-core GPU)"),
            ("iPhone14,7", .low, "14 (A15)"),
            ("iPhone14,5", .low, "13 (A15, 4-core GPU)"),
            ("iPhone13,2", .low, "12 (A14)"),
            ("iPhone12,1", .low, "11 (A13)"),
            ("iPhone11,8", .low, "XR (A12)"),
            ("arm64", .high, "the simulator"),
            ("MacBookAir10,1", .high, "a Mac"),
            ("", .high, "nothing"),
        ]
        for (model, quality, name) in rows {
            XCTAssertEqual(GraphicsSettings.autoQuality(model: model), quality, "\(model) \(name)")
        }
    }

    func testPresetsDrawAt1080AtMost() {
        XCTAssertEqual(GraphicsQuality.low.lines, 720)
        XCTAssertEqual(GraphicsQuality.medium.lines, 900)
        XCTAssertEqual(GraphicsQuality.high.lines, 1080)
        XCTAssertEqual(GraphicsQuality.ultra.lines, 1080)
        XCTAssertEqual(GraphicsSettings.choices, ["auto", "low", "medium", "high", "ultra"])
    }

    func testAFreshInstallIsAutoAndUsesTheTable() {
        XCTAssertEqual(GraphicsSettings.storedChoice(defaults), "auto")
        XCTAssertEqual(GraphicsSettings.resolved(choice: "auto", model: "iPhone16,1"), .medium)
        XCTAssertEqual(GraphicsSettings.resolved(choice: "auto", model: "iPhone18,2"), .ultra)
        XCTAssertEqual(GraphicsSettings.title(choice: "auto", model: "iPhone18,2"), "Auto · Ultra")
    }

    func testThePlayersChoicePersistsAndWins() {
        GraphicsSettings.store("high", in: defaults)
        let reopened = UserDefaults(suiteName: suite)!   // (the next launch)
        XCTAssertEqual(GraphicsSettings.storedChoice(reopened), "high")
        XCTAssertEqual(GraphicsSettings.resolved(choice: GraphicsSettings.storedChoice(reopened), model: "iPhone12,1"), .high,
                       "an old phone the table puts on Low keeps the player's High")
        XCTAssertEqual(GraphicsSettings.resolved(choice: "low", model: "iPhone18,2"), .low, "and a fast phone keeps the player's Low")
        GraphicsSettings.store("auto", in: defaults)
        XCTAssertEqual(GraphicsSettings.storedChoice(defaults), "auto", "Auto again goes back to the table")
    }

    func testAnUnknownStoredValueReadsAsAuto() {
        defaults.set("sharp", forKey: GraphicsSettings.key)
        XCTAssertEqual(GraphicsSettings.storedChoice(defaults), "auto")
        GraphicsSettings.store("4k", in: defaults)
        XCTAssertEqual(defaults.string(forKey: GraphicsSettings.key), "auto")
    }

    func testAFasterChipNeverGetsALowerPreset() {
        let fastestFirst = ["iPhone18,2", "iPhone18,4", "iPhone17,1", "iPhone18,3", "iPhone17,3", "iPhone16,1", "iPhone15,4",
                            "iPhone17,5", "iPhone14,7", "iPhone14,5", "iPhone13,2", "iPhone12,1", "iPhone11,8"]
        let order = GraphicsQuality.allCases
        for (faster, slower) in zip(fastestFirst, fastestFirst.dropFirst()) {
            let a = order.firstIndex(of: GraphicsSettings.autoQuality(model: faster))!
            let b = order.firstIndex(of: GraphicsSettings.autoQuality(model: slower))!
            XCTAssertLessThanOrEqual(b, a, "\(slower) after \(faster)")
        }
    }
}
