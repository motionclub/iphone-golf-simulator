import SwiftUI
import XCTest
@testable import GolfArcade

/// 12-04: the full-screen How to Play Golf lessons, every lesson on the phone and the TV (pictures in GG_SNAP_DIR).
@MainActor
final class GolfGuideSnapshotTests: XCTestCase {
    func testGolfGuideLessonsRenderWithTheirMedia() async throws {
        let menu = TennisMenu.shared
        menu.debugShow(.settings, row: 1, column: 0, tab: .guide)
        menu.tap(GuideDeck.golf.rowID)
        XCTAssertEqual(menu.guideDeck, .golf)
        XCTAssertEqual(GuideDeck.golf.cards.count, 9)
        try await save(IslandGuideScreen(menu: menu, compact: true, golf: false), "warmup")  // the first video layer needs a moment
        for (i, lesson) in GolfGuideLesson.all.enumerated() {
            XCTAssertEqual(menu.howToPage, i)
            XCTAssertNotNil(lesson.media(tv: false), "\(lesson.id) phone media is bundled")
            XCTAssertNotNil(lesson.media(tv: true), "\(lesson.id) TV media is bundled")
            try await save(IslandGuideScreen(menu: menu, compact: true, golf: false), String(format: "phone-%02d", i + 1))
            try await save(IslandGuideScreen(menu: menu, compact: false, golf: false), String(format: "tv-%02d", i + 1), size: CGSize(width: 1280, height: 720))
            menu.tap("nextPage")
        }
        try await save(IslandGuideScreen(menu: menu, compact: true, golf: false), "phone-se-09", size: CGSize(width: 375, height: 667))
        menu.tap("back")
        XCTAssertEqual(menu.screen, .settings)
    }

    private func save<V: View>(_ view: V, _ name: String, size: CGSize = CGSize(width: 402, height: 874)) async throws {
        let folder = URL(fileURLWithPath: ProcessInfo.processInfo.environment["GG_SNAP_DIR"] ?? NSTemporaryDirectory() + "golf-guide", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
        let host = UIHostingController(rootView: view)
        let window = UIWindow(windowScene: scene)
        window.frame = CGRect(origin: .zero, size: size); window.rootViewController = host; window.isHidden = false
        host.view.frame = window.bounds; host.view.layoutIfNeeded()
        try await Task.sleep(for: .seconds(1.6))
        let image = UIGraphicsImageRenderer(size: size).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
        try XCTUnwrap(image.pngData()).write(to: folder.appendingPathComponent("\(name).png"))
        window.isHidden = true
    }
}
