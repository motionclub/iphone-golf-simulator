import Foundation

// PROGRESSION TAB (Adnan 12-05: "make sure theres a progression/achievements tab at the top of the menu, and when ppl click their
// character they can click a button to get auto sent to this page, and their level is displayed").
// The menu's PROGRESSION screen (Unity MenuHud.Progress.cs) asks with "menuProgress"; equipping a Match Ticket sends
// "menuFlairEquip" <id>; every answer is "menuProgressState" with this JSON. The same state gives the TV your level for the
// name chip and your plate over your hero.

@MainActor
enum ProgressionMenu {
    struct Ticket: Encodable { var id, name, eyebrow, condition, paper: String; var unlocked: Bool; var season: Bool }
    struct Stop: Encodable { var level: Int; var name: String; var reached: Bool }
    struct State: Encodable {
        var level: Int, stars: Int, into: Int, per: Int, tier: Int
        var tierName: String, season: String, title: String
        var totalXP: Int, careerXP: Int, streak: Int, bestStreak: Int
        var banner: String, unlocked: Int
        var next: String
        var stops: [Stop]
        var tickets: [Ticket]
    }

    static func state(_ store: ProfileStore = .shared) -> State {
        let lv = store.level, p = store.profile
        let tier = FlairTier.forLevel(lv.level)
        let tickets = FlairBanner.all.map {
            Ticket(id: $0.id, name: $0.name, eyebrow: $0.eyebrow, condition: $0.condition, paper: $0.paperHex,
                   unlocked: FlairCatalog.isUnlocked($0.id, in: p), season: $0.isSeason)
        }
        let nextTier = FlairTier.all.first { $0.minLevel > lv.level }
        let next = nextTier.map { "\($0.name) badge at Level \($0.minLevel)" }
            ?? "Every 10,000 XP adds a \u{2605}"
        return State(level: lv.level, stars: lv.stars, into: lv.into, per: SeasonTuning.xpPerLevel, tier: tier.index,
                     tierName: tier.name, season: store.season.name.uppercased(), title: FlairTier.title(level: lv.level, stars: lv.stars),
                     totalXP: lv.total, careerXP: p.career.xp, streak: p.streak.current(on: store.today), bestStreak: max(p.streak.best, p.streak.days),
                     banner: store.equippedBanner, unlocked: tickets.filter(\.unlocked).count,
                     next: next,
                     stops: FlairTier.all.map { Stop(level: $0.minLevel, name: $0.name, reached: lv.level >= $0.minLevel) },
                     tickets: tickets)
    }

    static func json(_ store: ProfileStore = .shared) -> String {
        guard let data = try? JSONEncoder().encode(state(store)) else { return "{}" }
        return String(decoding: data, as: UTF8.self)
    }

    /// Equip an unlocked ticket as the player's banner (boards, versus, plaza). Returns whether it changed.
    @discardableResult
    static func equip(_ id: String, store: ProfileStore = .shared) -> Bool {
        let id = FlairBanner.canonical(id)
        guard FlairBanner.byID[id] != nil, FlairCatalog.isUnlocked(id, in: store.profile), store.profile.banner != id else { return false }
        store.change { $0.banner = id }
        return true
    }
}
