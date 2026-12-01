import XCTest

/// (testNativeMenuHasNoScanGateAndExplainsMissingUnity drove the classic "Sports Arcade" form, which left the app 2026-11-15.)
final class SportsNavigationTests:XCTestCase {}


extension SportsNavigationTests {
    @MainActor func testGolfControllerOnlyAfterLoadingAndReady() {
        let app = XCUIApplication()
        for flag in ["-golfControllerNotReady", "-golfControllerLoading"] {
            app.launchArguments = ["-golfControllerDesign", flag]; app.launch()
            XCTAssertFalse(app.buttons["golf-club-next"].waitForExistence(timeout: 3), "Controller must be absent: \(flag)")
            XCTAssertFalse(app.descendants(matching: .any)["golf-course-preview"].exists)
            app.terminate()
        }
        app.launchArguments = ["-golfControllerDesign"]; app.launch()
        XCTAssertTrue(app.buttons["golf-club-next"].waitForExistence(timeout: 5))
        XCTAssertTrue(app.descendants(matching: .any)["golf-course-preview"].exists)
    }
    @MainActor func testGolfPauseProvidesSettingsResumeAndLeaveWithoutCalibration() {
        let app = XCUIApplication(); app.launchArguments = ["-golfControllerDesign"]; app.launch()
        XCTAssertTrue(app.buttons["golf-club-next"].waitForExistence(timeout: 5))
        XCTAssertTrue(app.buttons["golf-club-next"].isEnabled)
        XCTAssertTrue(app.buttons["golf-club-previous"].isEnabled)
        XCTAssertTrue(app.descendants(matching: .any)["golf-aim-joystick"].exists)
        app.buttons["golf-pause"].tap()
        XCTAssertTrue(app.buttons["pause-resume"].waitForExistence(timeout: 3))
        XCTAssertTrue(app.buttons["controller-exit"].exists)
        XCTAssertTrue(app.switches["Sound"].exists)
        XCTAssertTrue(app.switches["Haptics"].exists)
        XCTAssertFalse(app.staticTexts["golf-calibration-status"].exists)
        app.buttons["pause-resume"].tap()
        XCTAssertTrue(app.buttons["golf-club-next"].isEnabled)
    }
}
