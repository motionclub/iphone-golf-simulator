import SwiftUI
import UIKit

// FLAIR CATALOG — Royal Blue Ticket Stubs + Match Tickets (work/Progression Designs, selected 12-05).
// Single source of truth for the 11 level tiers, the 20 Match Ticket banners, titles and unlock rules.
// Art: iOS bundle GolfArcade/Resources/Flair/flair-badge-<stop>[-compact].png + flair-ticket-<id>.png,
//      Unity Resources/Flair/Badges/tier_<0..10>[_sm].png + Banners/<id>.png (same pixels).
// The level number and every ticket's words are live text over blank art (spec: royal-badge.js, rewards.css).

struct FlairTier: Equatable, Sendable {
    let index: Int          // 0...10 (Unity Resources/Flair/Badges/tier_<index>)
    let minLevel: Int       // also the art's stop: flair-badge-<minLevel>.png
    let name: String
    let numberHex: String   // the live numeral's colour on this tier's face
    let faceHex: String     // the face colour (fallback while art loads)

    static let all: [FlairTier] = [
        FlairTier(index: 0,  minLevel: 1,   name: "Rookie",      numberHex: "FFF4DF", faceHex: "0B2878"),
        FlairTier(index: 1,  minLevel: 10,  name: "Club Player", numberHex: "FFFFFF", faceHex: "003EB8"),
        FlairTier(index: 2,  minLevel: 20,  name: "Regular",     numberHex: "FFFFFF", faceHex: "1F62D6"),
        FlairTier(index: 3,  minLevel: 30,  name: "Contender",   numberHex: "FFFFFF", faceHex: "003EB8"),
        FlairTier(index: 4,  minLevel: 40,  name: "Semi-Pro",    numberHex: "78BEFF", faceHex: "0B2878"),
        FlairTier(index: 5,  minLevel: 50,  name: "Pro",         numberHex: "FFFFFF", faceHex: "1F62D6"),
        FlairTier(index: 6,  minLevel: 60,  name: "All-Star",    numberHex: "FFFFFF", faceHex: "003EB8"),
        FlairTier(index: 7,  minLevel: 70,  name: "Elite",       numberHex: "FFF4DF", faceHex: "0B2878"),
        FlairTier(index: 8,  minLevel: 80,  name: "Legend",      numberHex: "F5C542", faceHex: "003EB8"),
        FlairTier(index: 9,  minLevel: 90,  name: "Icon",        numberHex: "FFFFFF", faceHex: "0B2878"),
        FlairTier(index: 10, minLevel: 100, name: "Champion",    numberHex: "F5C542", faceHex: "003EB8"),
    ]

    static func forLevel(_ level: Int) -> FlairTier {
        var picked = all[0]
        for t in all where level >= t.minLevel { picked = t }
        return picked
    }

    /// "Pro", "Champion", "Champion ★3".
    static func title(level: Int, stars: Int) -> String {
        let t = forLevel(level)
        return t.index == 10 && stars > 0 ? "\(t.name) \u{2605}\(stars)" : t.name
    }
}

struct FlairBanner: Identifiable, Equatable, Sendable {
    /// Art key (flair-ticket-<id>.png on iOS, Resources/Flair/Banners/<id> in Unity) and `SeasonProfile.banner`.
    let id: String
    let name: String
    let eyebrow: String
    let condition: String
    /// The ticket's paper colour: its eyebrow is printed in it.
    let paperHex: String
    let isSeason: Bool

    static let defaultID = "first"

    static let all: [FlairBanner] = [
        // Season 0 prints
        FlairBanner(id: "first",      name: "First Serve",      eyebrow: "SEASON 0",  condition: "Season 0 \u{00B7} Level 1",   paperHex: "F6FA79", isSeason: true),
        FlairBanner(id: "baseline",   name: "Baseline",         eyebrow: "SEASON 0",  condition: "Season 0 \u{00B7} Level 10",  paperHex: "FFD6C8", isSeason: true),
        FlairBanner(id: "fairway",    name: "Fairway",          eyebrow: "SEASON 0",  condition: "Season 0 \u{00B7} Level 25",  paperHex: "DCF8BB", isSeason: true),
        FlairBanner(id: "strike",     name: "Strike Zone",      eyebrow: "SEASON 0",  condition: "Season 0 \u{00B7} Level 50",  paperHex: "E0FA9D", isSeason: true),
        FlairBanner(id: "night",      name: "Night Match",      eyebrow: "SEASON 0",  condition: "Season 0 \u{00B7} Level 75",  paperHex: "F5BCFF", isSeason: true),
        FlairBanner(id: "champion",   name: "Season Champion",  eyebrow: "SEASON 0",  condition: "Season 0 \u{00B7} Level 100", paperHex: "FFF0A6", isSeason: true),
        // Evergreen feats
        FlairBanner(id: "founder",    name: "Founding Member",  eyebrow: "EVERGREEN", condition: "Played before Season 0",              paperHex: "F9CA74", isSeason: false),
        FlairBanner(id: "fire7",      name: "On Fire",          eyebrow: "STREAK",    condition: "7-day streak",                        paperHex: "FFB97F", isSeason: false),
        FlairBanner(id: "fire30",     name: "Inferno",          eyebrow: "STREAK",    condition: "30-day streak",                       paperHex: "FFD770", isSeason: false),
        FlairBanner(id: "fire100",    name: "Blue Flame",       eyebrow: "STREAK",    condition: "100-day streak",                      paperHex: "8FF0FF", isSeason: false),
        FlairBanner(id: "fire365",    name: "Year on Fire",     eyebrow: "STREAK",    condition: "365-day streak",                      paperHex: "F4C1FF", isSeason: false),
        FlairBanner(id: "ace",        name: "Hole-in-One Club", eyebrow: "GOLF",      condition: "Ace the Daily Hole in One",           paperHex: "D4FA9B", isSeason: false),
        FlairBanner(id: "perfect",    name: "Perfect 300",      eyebrow: "BOWLING",   condition: "Bowl a perfect game",                 paperHex: "FFB8EC", isSeason: false),
        FlairBanner(id: "golden",     name: "Golden Set",       eyebrow: "TENNIS",    condition: "Win a tennis set 6\u{2013}0",         paperHex: "FFDC7B", isSeason: false),
        FlairBanner(id: "albatross",  name: "Albatross",        eyebrow: "GOLF",      condition: "Score three under par on a hole",     paperHex: "ADEFF0", isSeason: false),
        FlairBanner(id: "rival",      name: "Rival",            eyebrow: "RIVALRY",   condition: "Beat the same friend 10 times",       paperHex: "FFC0C9", isSeason: false),
        FlairBanner(id: "slayer",     name: "Giant Slayer",     eyebrow: "RIVALRY",   condition: "Beat a player 30+ levels higher",     paperHex: "AAE8FA", isSeason: false),
        FlairBanner(id: "topDaily",   name: "Daily Top 1%",     eyebrow: "PLACING",   condition: "Finish a daily in the world top 1%",  paperHex: "EDC9FF", isSeason: false),
        FlairBanner(id: "topFriends", name: "Club Favorite",    eyebrow: "PLACING",   condition: "Finish #1 among friends 10 times",    paperHex: "D5FDB1", isSeason: false),
        FlairBanner(id: "topSeason",  name: "Season Top 1%",    eyebrow: "PLACING",   condition: "Finish a season in the world top 1%", paperHex: "FFE2A3", isSeason: false),
    ]

    static let byID: [String: FlairBanner] = Dictionary(uniqueKeysWithValues: all.map { ($0.id, $0) })

    /// Ids written by the 12-05 first flair pass (profiles in iCloud may hold them).
    static let legacy: [String: String] = [
        "s0-first-serve": "first", "s0-baseline": "baseline", "s0-fairway": "fairway", "s0-strike-zone": "strike",
        "s0-night-match": "night", "s0-champion": "champion", "ever-founder": "founder", "ever-streak-7": "fire7",
        "ever-streak-30": "fire30", "ever-streak-100": "fire100", "ever-hio": "ace", "ever-perfect-300": "perfect",
        "ever-top-1": "topDaily", "ever-rival": "rival",
    ]

    static func canonical(_ id: String) -> String { legacy[id] ?? id }

    static func banner(id: String?) -> FlairBanner {
        if let id, let b = byID[canonical(id)] { return b }
        return all[0]
    }
}

enum FlairCatalog {
    /// Evaluates permanent banner & title unlocks from the profile and keeps a valid equipped banner.
    static func evaluateUnlocks(profile: inout SeasonProfile, season: Season) {
        // older ids → the Match Ticket ids
        for old in profile.flair where FlairBanner.legacy[old] != nil { profile.flair.insert(FlairBanner.canonical(old)) }
        if let b = profile.banner { profile.banner = FlairBanner.canonical(b) }

        let level = profile.season(season).progress.level
        let c = profile.career
        let bestStreak = max(profile.streak.best, profile.streak.days)

        profile.flair.insert("first")
        if level >= 10 { profile.flair.insert("baseline") }
        if level >= 25 { profile.flair.insert("fairway") }
        if level >= 50 { profile.flair.insert("strike") }
        if level >= 75 { profile.flair.insert("night") }
        if level >= 100 { profile.flair.insert("champion"); profile.flair.insert("title.s0champion") }

        if profile.founder { profile.flair.insert("founder"); profile.flair.insert("title.founder") }
        if bestStreak >= 7 { profile.flair.insert("fire7") }
        if bestStreak >= 30 { profile.flair.insert("fire30"); profile.flair.insert("title.dailydevotee") }
        if bestStreak >= 100 { profile.flair.insert("fire100") }
        if bestStreak >= 365 { profile.flair.insert("fire365") }
        if c.golfAces > 0 { profile.flair.insert("ace") }
        if c.bowlingHigh >= 300 { profile.flair.insert("perfect") }
        if c.goldenSets > 0 { profile.flair.insert("golden") }
        if c.albatrosses > 0 { profile.flair.insert("albatross") }
        if profile.rivals.values.contains(where: { $0.total.wins >= 10 }) { profile.flair.insert("rival") }
        if c.friendsFirst.count >= 10 { profile.flair.insert("topFriends") }
        // slayer + topDaily are inserted where they happen (Rivals.record, Leaderboards.settleDaily); topSeason at season end

        if profile.banner == nil || FlairBanner.byID[profile.banner!] == nil {
            profile.banner = autoBanner(level: level, founder: profile.founder)
        }
    }

    private static func autoBanner(level: Int, founder: Bool) -> String {
        if level >= 100 { return "champion" }
        if level >= 75 { return "night" }
        if level >= 50 { return "strike" }
        if level >= 25 { return "fairway" }
        if level >= 10 { return "baseline" }
        return founder ? "founder" : FlairBanner.defaultID
    }

    /// Best equipped banner id (always a real ticket).
    static func resolvedBanner(for profile: SeasonProfile, season: Season) -> String {
        if let id = profile.banner, FlairBanner.byID[FlairBanner.canonical(id)] != nil { return FlairBanner.canonical(id) }
        return autoBanner(level: profile.season(season).progress.level, founder: profile.founder)
    }

    static func isUnlocked(_ id: String, in profile: SeasonProfile) -> Bool {
        profile.flair.contains(id) || profile.flair.contains { FlairBanner.legacy[$0] == id }
    }
}

// MARK: - Art

enum FlairArt {
    @MainActor private static var cache: [String: UIImage] = [:]

    @MainActor static func image(_ name: String) -> UIImage? {
        if let hit = cache[name] { return hit }
        guard let path = Bundle.main.path(forResource: name, ofType: "png"), let img = UIImage(contentsOfFile: path) else { return nil }
        cache[name] = img
        return img
    }

    @MainActor static func badge(level: Int, compact: Bool) -> UIImage? {
        image("flair-badge-\(FlairTier.forLevel(level).minLevel)" + (compact ? "-compact" : ""))
    }

    @MainActor static func ticket(_ id: String) -> UIImage? { image("flair-ticket-\(FlairBanner.canonical(id))") }
}

// MARK: - SwiftUI views

/// Royal Blue Ticket Stub with its live numeral (royal-badge.js): numeral centre at 35 % / 50 %, italic 800 Kanit,
/// size × .39 (.31 at Champion), compact art under 48 pt at × .46 (.36); stars chip at the foot past level 100.
struct LevelBadgeView: View {
    let level: Int
    var stars: Int = 0
    var size: CGFloat = 38

    private var tier: FlairTier { FlairTier.forLevel(level) }
    private var compact: Bool { size < 48 }

    var body: some View {
        let champ = tier.index == 10
        let scale: CGFloat = compact ? (champ ? 0.36 : 0.46) : (champ ? 0.31 : 0.39)
        ZStack(alignment: .topLeading) {
            if let img = FlairArt.badge(level: level, compact: compact) {
                Image(uiImage: img).resizable().interpolation(.high).frame(width: size, height: size)
            } else {
                RoundedRectangle(cornerRadius: size * 0.2).fill(Color(hex: tier.faceHex)).frame(width: size, height: size)
            }
            Text("\(level)")
                .font(MotionBrand.font(.extraBoldItalic, size * scale))
                .tracking(-0.028 * size * scale)
                .foregroundStyle(Color(hex: tier.numberHex))
                .lineLimit(1).minimumScaleFactor(0.5)
                .frame(width: size * 0.56)
                .position(x: size * 0.35, y: size * 0.5)
            if stars > 0 && !compact {
                Text("\u{2605}\(stars)")
                    .font(MotionBrand.font(.extraBold, size * 0.11))
                    .foregroundStyle(Color(hex: "061A4B"))
                    .padding(.horizontal, size * 0.04).padding(.vertical, size * 0.01)
                    .background(Color(hex: "F5C542"), in: Capsule())
                    .overlay(Capsule().strokeBorder(Color(hex: "061A4B"), lineWidth: max(1, size * 0.012)))
                    .position(x: size * 0.35, y: size * 0.87)
            }
        }
        .frame(width: size, height: size)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Level \(level)\(stars > 0 ? ", \(stars) stars" : ""), \(tier.name)")
    }
}

/// A Match Ticket: blank 840×244 plate, live eyebrow (paper colour) + italic name + condition on the left field.
struct TicketBannerView: View {
    let id: String
    var width: CGFloat = 280
    var locked = false

    var body: some View {
        let b = FlairBanner.banner(id: id)
        let h = width * 244 / 840
        ZStack(alignment: .leading) {
            if let img = FlairArt.ticket(b.id) {
                Image(uiImage: img).resizable().frame(width: width, height: h)
            } else {
                RoundedRectangle(cornerRadius: h * 0.12).fill(Color(hex: "0B2878"))
            }
            VStack(alignment: .leading, spacing: h * 0.03) {
                Text(b.eyebrow).font(MotionBrand.font(.extraBold, h * 0.08)).tracking(h * 0.008).foregroundStyle(Color(hex: b.paperHex))
                Spacer(minLength: 0)
                Text(b.name).font(MotionBrand.font(.extraBoldItalic, h * 0.2)).foregroundStyle(Color(hex: "FFF9F2"))
                    .lineLimit(1).minimumScaleFactor(0.5).frame(maxWidth: .infinity, alignment: .leading)
                Text(b.condition).font(MotionBrand.font(.medium, h * 0.085)).foregroundStyle(Color(hex: "FFF8EC"))
                    .lineLimit(1).minimumScaleFactor(0.6).frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.leading, h * 0.12).padding(.vertical, h * 0.11)
            .frame(width: width * 0.445, height: h, alignment: .leading)   // the plate's blank field ends at ~44.5 %
        }
        .frame(width: width, height: h)
        .clipShape(RoundedRectangle(cornerRadius: h * 0.08, style: .continuous))
        .saturation(locked ? 0 : 1).opacity(locked ? 0.45 : 1)
        .overlay(alignment: .topTrailing) {
            if locked {
                Image(systemName: "lock.fill").font(.system(size: h * 0.12, weight: .bold)).foregroundStyle(.white)
                    .padding(h * 0.08)
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(b.name) ticket, \(b.condition)\(locked ? ", locked" : "")")
    }
}

/// The Royal XP rail: 10 segments, track 153A8B, fill 78BEFF, navy ticks.
struct RoyalXPRail: View {
    var fraction: Double
    var height: CGFloat = 10

    var body: some View {
        GeometryReader { g in
            let w = g.size.width
            ZStack(alignment: .leading) {
                Capsule().fill(Color(hex: "153A8B"))
                Capsule().fill(Color(hex: "78BEFF")).frame(width: max(0, min(1, fraction)) * w)
                HStack(spacing: 0) {
                    ForEach(1..<10, id: \.self) { _ in
                        Spacer(minLength: 0)
                        Rectangle().fill(Color(hex: "061A4B").opacity(0.44)).frame(width: max(1, height * 0.18))
                    }
                    Spacer(minLength: 0)
                }
            }
            .clipShape(Capsule())
            .overlay(Capsule().strokeBorder(Color(hex: "78BEFF").opacity(0.27), lineWidth: 1))
        }
        .frame(height: height)
    }
}

/// The level-up transaction (PROGRESSION_MOTION.md): fill from the old fraction, hold the full bar 165 ms, swap the badge at the
/// boundary with a scale-up (320 ms, 510 ms at Champion), carry the rest, repeat per level; Reduced Motion shows the end.
struct AnimatedXPAward: View {
    let startLevel: Int
    let startXP: Int
    let endLevel: Int
    let endXP: Int
    var badgeSize: CGFloat = 56
    var railHeight: CGFloat = 12
    var compactText = false

    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var shownLevel: Int
    @State private var fraction: Double
    @State private var pop = false
    @State private var started = false

    private let perLevel = Double(SeasonTuning.xpPerLevel)

    /// Starts on the final state (what a still render or Reduced Motion shows); appearing replays the transaction from the start.
    init(startLevel: Int, startXP: Int, endLevel: Int, endXP: Int, badgeSize: CGFloat = 56, railHeight: CGFloat = 12, compactText: Bool = false) {
        self.startLevel = startLevel; self.startXP = startXP; self.endLevel = endLevel; self.endXP = endXP
        self.badgeSize = badgeSize; self.railHeight = railHeight; self.compactText = compactText
        _shownLevel = State(initialValue: endLevel)
        _fraction = State(initialValue: Double(endXP) / Double(SeasonTuning.xpPerLevel))
    }

    var body: some View {
        HStack(spacing: badgeSize * 0.22) {
            LevelBadgeView(level: max(1, shownLevel), size: badgeSize)
                .scaleEffect(pop ? 1.14 : 1)
            VStack(alignment: .leading, spacing: railHeight * 0.5) {
                HStack(alignment: .firstTextBaseline) {
                    Text("Level \(max(1, shownLevel))").font(MotionBrand.font(.extraBoldItalic, railHeight * 1.6)).foregroundStyle(.white)
                    Spacer(minLength: 4)
                    Text(FlairTier.forLevel(shownLevel).name.uppercased()).font(MotionBrand.font(.extraBold, railHeight * 0.85))
                        .tracking(0.6).foregroundStyle(Color(hex: "78BEFF"))
                }
                RoyalXPRail(fraction: fraction, height: railHeight)
                HStack {
                    Text("\(Int(fraction * perLevel).formatted()) / \(Int(perLevel).formatted()) XP")
                    Spacer(minLength: 4)
                    Text("To Level \(max(1, shownLevel) + 1)")
                }
                .font(MotionBrand.font(.semiBold, railHeight * 0.95)).foregroundStyle(Color.white.opacity(0.75))
            }
        }
        .onAppear(perform: run)
    }

    private func run() {
        guard !started else { return }
        started = true
        let endFrac = Double(endXP) / perLevel
        if reduceMotion || endLevel < startLevel {
            shownLevel = endLevel; fraction = endFrac; return
        }
        shownLevel = startLevel; fraction = Double(startXP) / perLevel
        Task { @MainActor in
            try? await Task.sleep(for: .milliseconds(250))
            var lv = startLevel
            while lv < endLevel {
                withAnimation(.easeInOut(duration: 0.55)) { fraction = 1 }
                try? await Task.sleep(for: .milliseconds(550 + 165))
                lv += 1
                let champ = lv >= 100
                shownLevel = lv; fraction = 0
                withAnimation(.spring(response: champ ? 0.26 : 0.16, dampingFraction: 0.55)) { pop = true }
                try? await Task.sleep(for: .milliseconds(champ ? 255 : 160))
                withAnimation(.easeOut(duration: champ ? 0.255 : 0.16)) { pop = false }
                try? await Task.sleep(for: .milliseconds(champ ? 255 : 160))
            }
            withAnimation(.easeOut(duration: 0.46)) { fraction = endFrac }
        }
    }
}

/// Post-game social callout rows (TV post-match design 16): "✦ NEW FRIEND RECORD …", "RIVAL UPDATE You now lead …".
struct PostGameFlairCallout: View {
    let text: String
    let cq: CGFloat

    private var rows: [(label: String, body: String)] {
        text.components(separatedBy: "  \u{00B7}  ").map { line in
            if line.uppercased().hasPrefix("NEW FRIEND RECORD") {
                return ("\u{2726} NEW FRIEND RECORD", String(line.dropFirst("NEW FRIEND RECORD".count)).trimmingCharacters(in: .whitespaces.union(.punctuationCharacters)))
            }
            return ("RIVAL UPDATE", line)
        }
    }

    var body: some View {
        VStack(spacing: 0.6 * cq) {
            ForEach(Array(rows.enumerated()), id: \.offset) { _, row in
                HStack(spacing: 1.0 * cq) {
                    Text(row.label)
                        .font(MotionBrand.font(.extraBold, 1.1 * cq)).tracking(0.6)
                        .foregroundStyle(Color(hex: "061A4B"))
                        .padding(.horizontal, 0.7 * cq).padding(.vertical, 0.35 * cq)
                        .background(Color(hex: "F5C542"), in: RoundedRectangle(cornerRadius: 0.45 * cq, style: .continuous))
                    Text(row.body)
                        .font(MotionBrand.font(.semiBold, 1.5 * cq)).foregroundStyle(.white)
                        .lineLimit(1).minimumScaleFactor(0.6)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                .padding(.horizontal, 1.2 * cq).padding(.vertical, 0.75 * cq)
                .background(Color(hex: "0B2878").opacity(0.94), in: RoundedRectangle(cornerRadius: 0.8 * cq, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 0.8 * cq, style: .continuous).strokeBorder(Color(hex: "78BEFF").opacity(0.3), lineWidth: 0.12 * cq))
            }
        }
    }
}
