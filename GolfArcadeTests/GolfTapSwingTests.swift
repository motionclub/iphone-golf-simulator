import XCTest
@testable import GolfArcade

/// Tap to swing on the phone: a tap starts the swing at once, a second tap before contact cancels it.
/// Unity owns the swing; GolfTapSwing keeps the finger's side and the feels.
final class GolfTapSwingTests: XCTestCase {
    func testTapStartsOnlyWhenTheShotIsLinedUp() {
        var tap = GolfTapSwing()
        XCTAssertNil(tap.tap(canArm: false, now: 0), "no swing before Ready or outside Aim")
        XCTAssertEqual(tap.face, .tap)
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        XCTAssertEqual(tap.face, .swinging, "the button answers the touch before Unity does")
    }

    func testSecondTapCancelsAndIsFeltOnceUnityHasReset() {
        var tap = GolfTapSwing()
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: true, unityState: 2, now: 0.1))
        XCTAssertEqual(tap.tap(canArm: true, now: 0.5), .cancel)
        XCTAssertEqual(tap.face, .tap)
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: true, unityState: 2, now: 0.6), "Unity may still be in its grace for contact")
        XCTAssertEqual(tap.observe(phase: "Aim", shotReady: true, unityState: 0, now: 0.7), .reset)
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: true, unityState: 0, now: 0.8), "the reset is felt once")
        XCTAssertEqual(tap.tap(canArm: true, now: 1), .start, "tap again to swing again")
    }

    func testAReportFromBeforeTheTapIsNotAReset() {
        var tap = GolfTapSwing()
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: true, unityState: 0, now: 0.05), "Unity has not answered yet")
        XCTAssertEqual(tap.face, .swinging)
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: true, unityState: 2, now: 0.1))
        XCTAssertEqual(tap.face, .swinging)
    }

    func testAStrikeEndsTheSwingWithNoReset() {
        var tap = GolfTapSwing()
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        _ = tap.observe(phase: "Aim", shotReady: true, unityState: 2, now: 0.1)
        XCTAssertNil(tap.observe(phase: "Flight", shotReady: false, unityState: 0, now: 1), "contact is not a reset")
        XCTAssertEqual(tap.face, .tap)
        XCTAssertNil(tap.tap(canArm: false, now: 1.1), "a tap in flight does nothing")
    }

    func testACancelThatStillMakesContactIsNotAReset() {
        var tap = GolfTapSwing()
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        _ = tap.observe(phase: "Aim", shotReady: true, unityState: 2, now: 0.1)
        XCTAssertEqual(tap.tap(canArm: true, now: 0.5), .cancel)
        XCTAssertNil(tap.observe(phase: "Flight", shotReady: false, unityState: 0, now: 0.6), "struck inside the grace")
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: true, unityState: 0, now: 5), "the next shot starts clean")
    }

    func testUnityEndingTheSwingResetsUntilTappedAgain() {
        // a new aim, a club change or a swing left alone ends it in Unity
        var tap = GolfTapSwing()
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        _ = tap.observe(phase: "Aim", shotReady: true, unityState: 2, now: 0.1)
        XCTAssertEqual(tap.observe(phase: "Aim", shotReady: true, unityState: 0, now: 3), .reset)
        XCTAssertEqual(tap.face, .tap, "the button asks to be tapped again")
        XCTAssertEqual(tap.tap(canArm: true, now: 3.1), .start)
    }

    func testATapUnityNeverAnswersFreesTheButton() {
        var tap = GolfTapSwing()
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: true, unityState: 0, now: GolfTapSwing.answerSeconds + 0.1), "no buzz for a tap that never took")
        XCTAssertEqual(tap.face, .tap)
    }

    func testLeavingAimOrReadyDropsTheSwing() {
        var tap = GolfTapSwing()
        XCTAssertEqual(tap.tap(canArm: true, now: 0), .start)
        _ = tap.observe(phase: "Aim", shotReady: true, unityState: 2, now: 0.1)
        XCTAssertNil(tap.observe(phase: "Aim", shotReady: false, unityState: 0, now: 0.2), "paused back behind Ready: no buzz")
        XCTAssertEqual(tap.face, .tap)
        XCTAssertEqual(tap.tap(canArm: true, now: 0.3), .start, "a stale swing never blocks the next tap")
    }
}

/// 11-30, Adnan: "Return to the classic joystick instead of the trackpad": the thumb's angle from the stick's centre is the aim.
final class GolfAimStickTests: XCTestCase {
    private let c = GolfAimStick.padCentre
    private func read(_ dx: CGFloat, _ dy: CGFloat, reach: CGFloat = GolfAimStick.padReach) -> GolfAimStick.Reading? {
        GolfAimStick.read(CGPoint(x: c.x + dx, y: c.y + dy), centre: c, reach: reach)
    }
    func testUpTheScreenIsUpTheCourse() throws {
        let r = try XCTUnwrap(read(0, -30))
        XCTAssertEqual(r.across, 0, accuracy: 1e-9); XCTAssertEqual(r.forward, 1, accuracy: 1e-9)
        let down = try XCTUnwrap(read(0, 40))
        XCTAssertEqual(down.forward, -1, accuracy: 1e-9, "pulled back aims down the course (the classic stick turns all the way)")
    }
    func testTheAimIsTheThumbsAngleNotHowFarItWent() throws {
        let near = try XCTUnwrap(read(12, -12)), far = try XCTUnwrap(read(200, -200))
        XCTAssertEqual(near.across, far.across, accuracy: 1e-9); XCTAssertEqual(near.forward, far.forward, accuracy: 1e-9)
        XCTAssertEqual(near.across, 1 / 2.squareRoot(), accuracy: 1e-9)
        let left = try XCTUnwrap(read(-25, 0))
        XCTAssertEqual(left.across, -1, accuracy: 1e-9); XCTAssertEqual(left.forward, 0, accuracy: 1e-9)
    }
    func testAbsoluteNotRelative() throws {
        // the trackpad nudged the last aim by the finger's movement; the stick sends the same aim for the same spot every time
        XCTAssertEqual(read(30, -10), read(30, -10))
        XCTAssertNotEqual(try XCTUnwrap(read(30, -10)).across, try XCTUnwrap(read(-30, -10)).across)
    }
    func testTheKnobFollowsTheThumbUpTo48Points() throws {
        XCTAssertEqual(try XCTUnwrap(read(24, 0)).knob.width, 24, accuracy: 1e-9)
        XCTAssertEqual(try XCTUnwrap(read(0, 300)).knob.height, 48, accuracy: 1e-9, "stops at the pad's rim")
        // the TV panel's bigger stick: the thumb travels further for the same knob
        let panel = try XCTUnwrap(read(GolfAimStick.panelReach / 2, 0, reach: GolfAimStick.panelReach))
        XCTAssertEqual(panel.knob.width, 24, accuracy: 1e-9)
    }
    func testTheMiddleLeavesTheAimAlone() {
        XCTAssertNil(read(0, 0)); XCTAssertNil(read(6, -7), "still on the knob")
        XCTAssertNotNil(read(0, -11))
    }
    func testAerialButtonGoesUpAndBack() {
        XCTAssertEqual(GolfAimStick.toggledLook(0), 1)
        XCTAssertEqual(GolfAimStick.toggledLook(1), 0)
        XCTAssertEqual(GolfAimStick.toggledLook(0.3), 1, "part way up (the TV's own stick) goes the rest of the way")
    }
}
