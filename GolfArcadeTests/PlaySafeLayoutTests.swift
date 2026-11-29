import SwiftUI
import XCTest
@testable import GolfArcade

/// 11-26 (Adnan: "when you click to skip the tutorial vertically, the skip button is cut off a bit"): the play-safe cards' buttons sit
/// inside the screen and above the home indicator on every phone size, upright and sideways (the old snapshots were 1200 points tall).
@MainActor
final class PlaySafeLayoutTests: XCTestCase {
    private let phones: [(String, CGSize, EdgeInsets)] = [
        ("SE upright", CGSize(width: 375, height: 667), EdgeInsets(top: 20, leading: 0, bottom: 0, trailing: 0)),
        ("mini upright", CGSize(width: 375, height: 812), EdgeInsets(top: 50, leading: 0, bottom: 34, trailing: 0)),
        ("17 Pro upright", CGSize(width: 402, height: 874), EdgeInsets(top: 62, leading: 0, bottom: 34, trailing: 0)),
        ("SE sideways", CGSize(width: 667, height: 375), EdgeInsets(top: 0, leading: 0, bottom: 0, trailing: 0)),
        ("17 Pro sideways", CGSize(width: 874, height: 402), EdgeInsets(top: 0, leading: 62, bottom: 21, trailing: 62)),
    ]
    private var requests: [(String, PlaySafeGate.Request)] {
        [("tutorial", .init(sport: .golf, kind: .tutorial, holding: false, onAccept: {}, onDefer: nil, onSkip: {}, onCancel: {})),
         ("next lesson", .init(sport: .bowling, kind: .lesson, holding: false, onAccept: {}, onDefer: nil, onSkip: {}, onCancel: {}, note: "Golf done. Next up, bowling (2 of 2)")),
         ("tennis lesson", .init(sport: .tennis, kind: .lesson, holding: false, onAccept: {}, onDefer: {}, onSkip: {}, onCancel: {})),
         ("first tennis match", .init(sport: .tennis, kind: .game, holding: true, onAccept: {}, onDefer: nil))]
    }

    func testTheButtonsAreAlwaysOnScreen() async throws {
        let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("playsafe-layout", isDirectory: true)
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { PlaySafeSheet.insetsOverride = nil; PlaySafeGate.tennisGuideSeen = false }
        for (phone, size, insets) in phones {
            for (name, request) in requests {
                PlaySafeSheet.insetsOverride = insets
                PlaySafeGate.tennisGuideSeen = false
                PlaySafeSheet.debugButtonsFrame = .zero
                let host = UIHostingController(rootView: PlaySafeSheet(request: request))
                host.safeAreaRegions = []
                let window = UIWindow(windowScene: scene)
                window.frame = CGRect(origin: .zero, size: size); window.rootViewController = host; window.isHidden = false
                host.view.frame = window.bounds; host.view.layoutIfNeeded()
                try await Task.sleep(for: .milliseconds(400))
                let frame = PlaySafeSheet.debugButtonsFrame
                XCTAssertGreaterThan(frame.height, 0, "\(phone) \(name): the buttons were laid out")
                XCTAssertGreaterThanOrEqual(frame.minY, insets.top - 0.5, "\(phone) \(name): buttons below the top inset \(frame)")
                XCTAssertLessThanOrEqual(frame.maxY, size.height - insets.bottom + 0.5, "\(phone) \(name): buttons above the home indicator \(frame)")
                let image = UIGraphicsImageRenderer(size: size).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
                try image.pngData()?.write(to: folder.appendingPathComponent("\(phone)-\(name).png".replacingOccurrences(of: " ", with: "_")))
                window.isHidden = true
            }
        }
        print("PLAYSAFE_LAYOUT_PROOF \(folder.path)")
    }
}
