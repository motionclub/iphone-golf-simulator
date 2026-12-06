import SwiftUI
import XCTest
@testable import GolfArcade

/// Still renders of the Royal Blue progression pieces (work/Progression Designs) for the proof folder.
/// Runs only with TEST_RUNNER_PROOF_OUT set (xcodebuild passes it to the test as PROOF_OUT).
@MainActor
final class ProgressionRenderProof: XCTestCase {
    private func save<V: View>(_ view: V, _ name: String, width: CGFloat) throws {
        guard let dir = ProcessInfo.processInfo.environment["PROOF_OUT"], !dir.isEmpty else { throw XCTSkip("PROOF_OUT not set") }
        let r = ImageRenderer(content: view.frame(width: width).padding(24).background(Color(hex: "0B2878")))
        r.scale = 2
        guard let img = r.uiImage, let data = img.pngData() else { return XCTFail("no render: \(name)") }
        try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        try data.write(to: URL(fileURLWithPath: dir).appendingPathComponent(name + ".png"))
    }

    func testRenderPieces() throws {
        // 1: all 11 Ticket Stubs with live numerals, big and compact, + Champion stars
        let levels = [1, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100]
        try save(VStack(alignment: .leading, spacing: 18) {
            HStack(spacing: 10) { ForEach(levels, id: \.self) { LevelBadgeView(level: $0 == 100 ? 100 : $0 + 7, size: 88) } }
            HStack(spacing: 10) { ForEach(levels, id: \.self) { LevelBadgeView(level: $0 == 100 ? 100 : $0 + 7, size: 40) } }
            HStack(spacing: 16) {
                LevelBadgeView(level: 100, stars: 3, size: 120)
                VStack(alignment: .leading) {
                    Text(FlairTier.title(level: 100, stars: 3)).font(MotionBrand.font(.extraBoldItalic, 28)).foregroundStyle(.white)
                    Text(FlairTier.all.map(\.name).joined(separator: " · ")).font(MotionBrand.font(.medium, 13)).foregroundStyle(.white.opacity(0.8))
                }
            }
        }, "01_badges", width: 1060)

        // 2: the 20 Match Tickets (two locked)
        try save(LazyVGrid(columns: [GridItem(.fixed(320)), GridItem(.fixed(320)), GridItem(.fixed(320))], spacing: 12) {
            ForEach(FlairBanner.all) { b in TicketBannerView(id: b.id, width: 320, locked: b.id == "topSeason" || b.id == "albatross") }
        }, "02_tickets", width: 1000)

        // 3: phone Home pill + results card + controller XP
        let summary = PostMatchSummary(won: true, score: "6–2  6–4", opponent: "Jordan", stats: MatchStats(won: true),
                                       lines: [XPLine(id: 0, title: "Match", detail: "", xp: 2500), XPLine(id: 1, title: "Win", detail: "", xp: 1250),
                                               XPLine(id: 2, title: "First win of the day", detail: "", xp: 500)],
                                       total: 4250, practice: false, startLevel: 47, startXP: 6200, endLevel: 48, endXP: 450)
        try save(VStack(alignment: .leading, spacing: 24) {
            IslandProfilePill(player: nil)
            ClubVictorySummary(won: true, score: "6–2  6–4", summary: summary, compact: true)
                .padding(18).background(Color.white, in: RoundedRectangle(cornerRadius: 22))
        }, "03_phone_pill_results", width: 420)

        // 4: the TV post-match season card + callouts as the sheet shows them
        try save(VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 12) {
                HStack(alignment: .firstTextBaseline) {
                    Text("LEVEL UP").font(MotionBrand.font(.extraBold, 15)).tracking(3).foregroundStyle(Color(hex: "78BEFF"))
                    Spacer()
                    Text("+4,250 XP").font(MotionBrand.font(.extraBoldItalic, 40)).foregroundStyle(Color(hex: "F5C542"))
                }
                AnimatedXPAward(startLevel: 47, startXP: 6200, endLevel: 48, endXP: 450, badgeSize: 92, railHeight: 15)
            }
            .foregroundStyle(.white).padding(20)
            .background(Color(hex: "061A4B"), in: RoundedRectangle(cornerRadius: 14))
            PostGameFlairCallout(text: "NEW FRIEND RECORD: you took Bowling high game from Sam (224 → 237)  ·  You now lead Jordan 12–3", cq: 12)
        }, "04_tv_postmatch_card", width: 900)
    }
}
