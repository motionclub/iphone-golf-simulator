import Foundation

// DAILY QUESTS (Adnan 2026-12-05: "the same 3 for everyone"): three quests a day — one easy, one medium, one spicy — dealt from the
// Eastern date, so every phone in the world gets the same three, like the Daily Hole in One. Each pays SeasonTuning.dailyQuest.
// At most one is tennis-only (tennis needs a TV), so two can always be done on the phone alone. One personal reroll a day swaps a
// quest for another of the same tier that isn't tennis. Yesterday's unfinished quests still count until tonight.

/// A finished game, as quests see it.
enum QuestEvent: Sendable {
    case tennis(MatchStats, won: Bool)
    case golf(GolfRoundStats)
    case bowling(BowlingGameStats)

    var won: Bool {
        switch self {
        case .tennis(_, let won): won
        case .golf(let g): g.course != "holeinone" && g.toPar <= 0
        case .bowling(let b): b.won
        }
    }
}

struct QuestDef: Sendable {
    enum Sport: String, Sendable { case any, golf, bowling, tennis }
    let id: String
    let title: String
    let sport: Sport
    /// 0 easy, 1 medium, 2 spicy.
    let tier: Int
    let target: Int
    /// How far one game moves it (0 = not at all).
    let measure: @Sendable (QuestEvent) -> Int
}

enum DailyQuests {
    static let perDay = 3

    // MARK: the catalog (PLAN §4.2)

    private static func golf(_ f: @escaping @Sendable (GolfRoundStats) -> Int) -> @Sendable (QuestEvent) -> Int {
        { if case .golf(let g) = $0, g.course != "holeinone" { return f(g) }; return 0 }
    }
    private static func holeInOne(_ f: @escaping @Sendable (GolfRoundStats) -> Int) -> @Sendable (QuestEvent) -> Int {
        { if case .golf(let g) = $0, g.course == "holeinone" { return f(g) }; return 0 }
    }
    private static func bowling(_ f: @escaping @Sendable (BowlingGameStats) -> Int) -> @Sendable (QuestEvent) -> Int {
        { if case .bowling(let b) = $0 { return f(b) }; return 0 }
    }
    private static func tennis(_ f: @escaping @Sendable (MatchStats, Bool) -> Int) -> @Sendable (QuestEvent) -> Int {
        { if case .tennis(let s, let won) = $0 { return f(s, won) }; return 0 }
    }

    static let catalog: [QuestDef] = [
        // any sport
        QuestDef(id: "any.play3", title: "Play 3 games", sport: .any, tier: 0, target: 3, measure: { _ in 1 }),
        QuestDef(id: "any.play5", title: "Play 5 games", sport: .any, tier: 1, target: 5, measure: { _ in 1 }),
        QuestDef(id: "any.win2", title: "Win 2 games", sport: .any, tier: 1, target: 2, measure: { $0.won ? 1 : 0 }),
        QuestDef(id: "any.win4", title: "Win 4 games", sport: .any, tier: 2, target: 4, measure: { $0.won ? 1 : 0 }),
        // golf
        QuestDef(id: "golf.round", title: "Finish a golf round", sport: .golf, tier: 0, target: 1, measure: golf { _ in 1 }),
        QuestDef(id: "golf.coins", title: "Collect 20 coins on the course", sport: .golf, tier: 0, target: 20, measure: golf { $0.coins }),
        QuestDef(id: "golf.forecast", title: "Finish today's forecast round", sport: .golf, tier: 0, target: 1, measure: golf { $0.daily > 0 ? 1 : 0 }),
        QuestDef(id: "golf.birdies3", title: "Make 3 birdies", sport: .golf, tier: 1, target: 3, measure: golf { $0.birdies + $0.eagles + $0.aces }),
        QuestDef(id: "golf.bounty", title: "Land 2 bounties", sport: .golf, tier: 1, target: 2, measure: golf { $0.bounties }),
        QuestDef(id: "golf.weather", title: "Play 3 holes in rough weather", sport: .golf, tier: 1, target: 3, measure: golf { $0.rough }),
        QuestDef(id: "golf.underpar", title: "Finish a round under par", sport: .golf, tier: 2, target: 1, measure: golf { $0.toPar < 0 ? 1 : 0 }),
        QuestDef(id: "golf.eagle", title: "Make an eagle or better", sport: .golf, tier: 2, target: 1, measure: golf { $0.eagles + $0.aces }),
        // Daily Hole in One
        QuestDef(id: "hio.1500", title: "Score 1,500 in the Daily Hole in One", sport: .golf, tier: 1, target: 1, measure: holeInOne { $0.holeInOne >= 1500 ? 1 : 0 }),
        QuestDef(id: "hio.2200", title: "Score 2,200 in the Daily Hole in One", sport: .golf, tier: 2, target: 1, measure: holeInOne { $0.holeInOne >= 2200 ? 1 : 0 }),
        // bowling
        QuestDef(id: "bowl.game", title: "Bowl a game", sport: .bowling, tier: 0, target: 1, measure: bowling { _ in 1 }),
        QuestDef(id: "bowl.spares6", title: "Make 6 spares", sport: .bowling, tier: 0, target: 6, measure: bowling { $0.spares }),
        QuestDef(id: "bowl.150", title: "Bowl a 150 game", sport: .bowling, tier: 1, target: 1, measure: bowling { $0.score >= 150 ? 1 : 0 }),
        QuestDef(id: "bowl.turkey", title: "Roll a Turkey (3 strikes in a row)", sport: .bowling, tier: 1, target: 1, measure: bowling { $0.streak >= 3 ? 1 : 0 }),
        QuestDef(id: "bowl.strikes8", title: "Roll 8 strikes", sport: .bowling, tier: 1, target: 8, measure: bowling { $0.strikes }),
        QuestDef(id: "bowl.200", title: "Bowl a 200 game", sport: .bowling, tier: 2, target: 1, measure: bowling { $0.score >= 200 ? 1 : 0 }),
        QuestDef(id: "bowl.clean", title: "Bowl a clean game (no open frames)", sport: .bowling, tier: 2, target: 1, measure: bowling { $0.opens == 0 ? 1 : 0 }),
        QuestDef(id: "bowl.split", title: "Pick up a split", sport: .bowling, tier: 2, target: 1, measure: bowling { $0.splits }),
        // tennis
        QuestDef(id: "ten.match", title: "Play a tennis match", sport: .tennis, tier: 0, target: 1, measure: tennis { _, _ in 1 }),
        QuestDef(id: "ten.perfect10", title: "Hit 10 perfect-timed shots", sport: .tennis, tier: 0, target: 10, measure: tennis { s, _ in s.perfect }),
        QuestDef(id: "ten.winners8", title: "Hit 8 winners", sport: .tennis, tier: 0, target: 8, measure: tennis { s, _ in s.winners }),
        QuestDef(id: "ten.win", title: "Win a tennis match", sport: .tennis, tier: 1, target: 1, measure: tennis { _, w in w ? 1 : 0 }),
        QuestDef(id: "ten.aces5", title: "Serve 5 aces", sport: .tennis, tier: 1, target: 5, measure: tennis { s, _ in s.aces }),
        QuestDef(id: "ten.rally15", title: "Play a 15-shot rally", sport: .tennis, tier: 1, target: 1, measure: tennis { s, _ in s.longest >= 15 ? 1 : 0 }),
        QuestDef(id: "ten.straight", title: "Win a match without dropping a set", sport: .tennis, tier: 2, target: 1, measure: tennis { s, w in w && s.setsLost == 0 ? 1 : 0 }),
        QuestDef(id: "ten.rally25", title: "Play a 25-shot rally", sport: .tennis, tier: 2, target: 1, measure: tennis { s, _ in s.longest >= 25 ? 1 : 0 }),
    ]
    static let byID: [String: QuestDef] = Dictionary(uniqueKeysWithValues: catalog.map { ($0.id, $0) })

    // MARK: the day's three

    /// The day's three quests for everyone (easy, medium, spicy), before any reroll. Deterministic from the Eastern date.
    static func dealt(on day: Int) -> [QuestDef] {
        var dice = GolfForecast.Dice(GolfForecast.mix(day, 0, 0x51_7E57))
        var picked: [QuestDef] = []
        for tier in 0..<perDay {
            var pool = catalog.filter { $0.tier == tier }
            // shuffle with the day's dice
            for i in stride(from: pool.count - 1, to: 0, by: -1) { pool.swapAt(i, dice.next(i + 1)) }
            let usedSports = Set(picked.map(\.sport)).subtracting([.any])
            let tennisTaken = picked.contains { $0.sport == .tennis }
            let fresh = pool.first { q in
                !(q.sport == .tennis && tennisTaken) && (q.sport == .any || !usedSports.contains(q.sport))
            }
            picked.append(fresh ?? pool[0])
        }
        return picked
    }

    /// What the reroll swaps `old` for on `day`: same tier, not tennis, not already in the day's set. Deterministic too.
    static func replacement(for old: QuestDef, on day: Int, excluding taken: [String]) -> QuestDef? {
        var dice = GolfForecast.Dice(GolfForecast.mix(day, old.tier, 0x2E_2011))
        var pool = catalog.filter { $0.tier == old.tier && $0.sport != .tennis && $0.id != old.id && !taken.contains($0.id) }
        for i in stride(from: pool.count - 1, to: 0, by: -1) { pool.swapAt(i, dice.next(i + 1)) }
        return pool.first
    }

    /// The day's three for this player, after their reroll.
    static func quests(on day: Int, state: SeasonState) -> [QuestDef] {
        var list = dealt(on: day)
        if let swap = state.rerolls[day] {
            let parts = swap.split(separator: ">").map(String.init)
            if parts.count == 2, let i = list.firstIndex(where: { $0.id == parts[0] }), let q = byID[parts[1]] { list[i] = q }
        }
        return list
    }

    static func key(_ day: Int, _ id: String) -> String { "\(day):\(id)" }

    /// Every quest that still counts today: today's three, then yesterday's unfinished.
    static func active(on day: Int, state: SeasonState) -> [(day: Int, quest: QuestDef)] {
        let yesterday = SeasonDay.adding(-1, to: day)
        let today = quests(on: day, state: state).map { (day: day, quest: $0) }
        let carried = quests(on: yesterday, state: state).filter { !state.questsDone.contains(key(yesterday, $0.id)) }.map { (day: yesterday, quest: $0) }
        return today + carried
    }

    /// Whether all of today's three are done.
    static func allDone(on day: Int, state: SeasonState) -> Bool {
        quests(on: day, state: state).allSatisfy { state.questsDone.contains(key(day, $0.id)) }
    }
}

/// One quest as the TV's Daily Challenges screen draws it (MenuHud.Daily.cs: DailyQuestRow).
struct DailyQuestRow: Encodable, Equatable {
    var id: String
    var title: String
    var progress: Int
    var target: Int
    var xp: Int
    var done: Bool
    /// Yesterday's, still open until tonight.
    var carried: Bool

    @MainActor static func rows(_ store: ProfileStore = .shared) -> [DailyQuestRow] {
        let day = store.today, state = store.seasonState
        return DailyQuests.active(on: day, state: state).map { d, q in
            let k = DailyQuests.key(d, q.id)
            return DailyQuestRow(id: q.id, title: q.title, progress: state.quests[k] ?? 0, target: q.target, xp: SeasonTuning.dailyQuest,
                                 done: state.questsDone.contains(k), carried: d != day)
        }
    }
}
