import Foundation

// The player's progress (PLAN_Season_Progression_1205.md §2): owned by the Game Center player (teamPlayerID), kept on the phone,
// in iCloud (CloudKit private DB) and backed up as Game Center scores, so deleting the app loses nothing. Every field merges
// without losing or doubling anything: XP is a counter per install (the total is the sum), sets are unions, bests are maxima.

/// Where a season level stands: 1…100, then stars (every 10,000 XP past 100).
struct LevelProgress: Equatable, Sendable {
    var level: Int
    /// XP into the current level (or into the next star at 100).
    var into: Int
    var stars: Int
    var total: Int

    init(total: Int) {
        let t = max(0, total), per = SeasonTuning.xpPerLevel
        self.total = t
        if t >= SeasonTuning.xpToMax {
            level = SeasonTuning.maxLevel
            let over = t - SeasonTuning.xpToMax
            stars = over / per; into = over % per
        } else {
            level = 1 + t / per; into = t % per; stars = 0
        }
    }
    var fraction: Double { Double(into) / Double(SeasonTuning.xpPerLevel) }
    /// "47", "100", "100★3".
    var text: String { stars > 0 ? "\(level)\u{2605}\(stars)" : "\(level)" }
    /// For the career best: level, then stars.
    var score: Int { level * 1000 + stars }
}

struct DailyStreak: Codable, Equatable, Sendable {
    var days = 0
    /// The last day (yyyymmdd Eastern) a daily was finished; 0 never.
    var lastDay = 0
    var freezes = 0
    var best = 0

    /// The streak as it stands on `day` (a missed day not covered by freezes ends it).
    func current(on day: Int) -> Int {
        guard lastDay > 0 else { return 0 }
        let gap = SeasonDay.daysBetween(lastDay, day)
        return gap <= 1 + freezes ? days : 0
    }

    /// A daily was finished on `day`. Returns true when it is the day's first (the streak bonus is paid then).
    @discardableResult
    mutating func mark(_ day: Int) -> Bool {
        if lastDay == day { return false }
        let gap = lastDay == 0 ? Int.max : SeasonDay.daysBetween(lastDay, day)
        guard gap > 0 else { return false }   // a day already past
        if gap == 1 { days += 1 }
        else if gap != .max && gap - 1 <= freezes { freezes -= gap - 1; days += 1 }   // freezes cover the missed days
        else { days = 1 }
        lastDay = day
        if days % SeasonTuning.freezeEvery == 0 { freezes = min(SeasonTuning.freezesMax, freezes + 1) }
        best = max(best, days)
        return true
    }

    static func merged(_ a: DailyStreak, _ b: DailyStreak) -> DailyStreak {
        var m = a.lastDay != b.lastDay ? (a.lastDay > b.lastDay ? a : b) : (a.days >= b.days ? a : b)
        m.best = max(a.best, b.best, m.days)
        return m
    }
}

/// One season's progress.
struct SeasonState: Codable, Equatable, Sendable {
    /// Season XP each install earned (install id → XP). The season total is the sum.
    var xpByDevice: [String: Int] = [:]
    /// Daily quest progress: "yyyymmdd:questID" → count.
    var quests: [String: Int] = [:]
    /// Finished daily quests: "yyyymmdd:questID".
    var questsDone: Set<String> = []
    /// A day's reroll: yyyymmdd → "oldID>newID" (one a day).
    var rerolls: [Int: String] = [:]
    var sweepDays: Set<Int> = []
    var firstWinDays: Set<Int> = []
    /// Days the Daily Hole in One paid its daily XP.
    var holeInOneDays: Set<Int> = []
    var matches = 0
    var wins = 0
    /// XP banked each day on this install (yyyymmdd → XP; the daily and weekly XP boards). The last `daysKept` days.
    var dayXP: [Int: Int] = [:]
    /// XP from the dailies each day (quests, the Daily Hole in One, streak, sweep: the daily quests board).
    var dailyXP: [Int: Int] = [:]
    /// The Daily Hole in One score that counted each day (the season's daily total board).
    var holeInOneScores: [Int: Int] = [:]

    static let daysKept = 14
    var total: Int { xpByDevice.values.reduce(0, +) }
    var progress: LevelProgress { LevelProgress(total: total) }
    /// The sum of every Daily Hole in One score this season.
    var holeInOneTotal: Int { holeInOneScores.values.reduce(0, +) }
    /// XP from Monday `weekStart` through the six days after.
    func weekXP(from weekStart: Int) -> Int {
        dayXP.filter { SeasonDay.daysBetween(weekStart, $0.key) >= 0 && SeasonDay.daysBetween(weekStart, $0.key) < 7 }.values.reduce(0, +)
    }
    mutating func prune(today: Int) {
        dayXP = dayXP.filter { SeasonDay.daysBetween($0.key, today) < Self.daysKept }
        dailyXP = dailyXP.filter { SeasonDay.daysBetween($0.key, today) < Self.daysKept }
    }

    init(xpByDevice: [String: Int] = [:]) { self.xpByDevice = xpByDevice }
    // (every field optional on the way in: a profile saved by an older build still reads)
    init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        xpByDevice = try c.decodeIfPresent([String: Int].self, forKey: .xpByDevice) ?? [:]
        quests = try c.decodeIfPresent([String: Int].self, forKey: .quests) ?? [:]
        questsDone = try c.decodeIfPresent(Set<String>.self, forKey: .questsDone) ?? []
        rerolls = try c.decodeIfPresent([Int: String].self, forKey: .rerolls) ?? [:]
        sweepDays = try c.decodeIfPresent(Set<Int>.self, forKey: .sweepDays) ?? []
        firstWinDays = try c.decodeIfPresent(Set<Int>.self, forKey: .firstWinDays) ?? []
        holeInOneDays = try c.decodeIfPresent(Set<Int>.self, forKey: .holeInOneDays) ?? []
        matches = try c.decodeIfPresent(Int.self, forKey: .matches) ?? 0
        wins = try c.decodeIfPresent(Int.self, forKey: .wins) ?? 0
        dayXP = try c.decodeIfPresent([Int: Int].self, forKey: .dayXP) ?? [:]
        dailyXP = try c.decodeIfPresent([Int: Int].self, forKey: .dailyXP) ?? [:]
        holeInOneScores = try c.decodeIfPresent([Int: Int].self, forKey: .holeInOneScores) ?? [:]
    }

    static func merged(_ a: SeasonState, _ b: SeasonState) -> SeasonState {
        var m = a
        m.xpByDevice = a.xpByDevice.merging(b.xpByDevice, uniquingKeysWith: max)
        m.quests = a.quests.merging(b.quests, uniquingKeysWith: max)
        m.questsDone = a.questsDone.union(b.questsDone)
        m.rerolls = a.rerolls.merging(b.rerolls) { x, _ in x }
        m.sweepDays = a.sweepDays.union(b.sweepDays)
        m.firstWinDays = a.firstWinDays.union(b.firstWinDays)
        m.holeInOneDays = a.holeInOneDays.union(b.holeInOneDays)
        m.matches = max(a.matches, b.matches); m.wins = max(a.wins, b.wins)
        m.dayXP = a.dayXP.merging(b.dayXP, uniquingKeysWith: max)
        m.dailyXP = a.dailyXP.merging(b.dailyXP, uniquingKeysWith: max)
        m.holeInOneScores = a.holeInOneScores.merging(b.holeInOneScores, uniquingKeysWith: max)
        return m
    }
}

/// What never resets.
struct CareerStats: Codable, Equatable, Sendable {
    var xpByDevice: [String: Int] = [:]
    var matches = 0, wins = 0
    /// LevelProgress.score of the best season.
    var bestLevel = 0
    var dailyBest = 0
    var bowlingHigh = 0, bowlingStrikes = 0
    var tennisLongestRally = 0, tennisAces = 0
    var tennisWins = 0
    var golfAces = 0
    /// Best round to par on each course (GolfCourseChoice raw value → to par).
    var golfBest: [String: Int] = [:]
    /// Match Ticket feats: tennis sets won 6–0, golf holes three under par, days finished #1 among friends on the daily.
    var goldenSets = 0, albatrosses = 0
    var friendsFirst: Set<Int> = []

    var xp: Int { xpByDevice.values.reduce(0, +) }

    init() {}
    // (every field optional on the way in: a profile saved by an older build still reads)
    init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        xpByDevice = try c.decodeIfPresent([String: Int].self, forKey: .xpByDevice) ?? [:]
        matches = try c.decodeIfPresent(Int.self, forKey: .matches) ?? 0
        wins = try c.decodeIfPresent(Int.self, forKey: .wins) ?? 0
        bestLevel = try c.decodeIfPresent(Int.self, forKey: .bestLevel) ?? 0
        dailyBest = try c.decodeIfPresent(Int.self, forKey: .dailyBest) ?? 0
        bowlingHigh = try c.decodeIfPresent(Int.self, forKey: .bowlingHigh) ?? 0
        bowlingStrikes = try c.decodeIfPresent(Int.self, forKey: .bowlingStrikes) ?? 0
        tennisLongestRally = try c.decodeIfPresent(Int.self, forKey: .tennisLongestRally) ?? 0
        tennisAces = try c.decodeIfPresent(Int.self, forKey: .tennisAces) ?? 0
        tennisWins = try c.decodeIfPresent(Int.self, forKey: .tennisWins) ?? 0
        golfAces = try c.decodeIfPresent(Int.self, forKey: .golfAces) ?? 0
        golfBest = try c.decodeIfPresent([String: Int].self, forKey: .golfBest) ?? [:]
        goldenSets = try c.decodeIfPresent(Int.self, forKey: .goldenSets) ?? 0
        albatrosses = try c.decodeIfPresent(Int.self, forKey: .albatrosses) ?? 0
        friendsFirst = try c.decodeIfPresent(Set<Int>.self, forKey: .friendsFirst) ?? []
    }

    static func merged(_ a: CareerStats, _ b: CareerStats) -> CareerStats {
        var m = a
        m.xpByDevice = a.xpByDevice.merging(b.xpByDevice, uniquingKeysWith: max)
        m.matches = max(a.matches, b.matches); m.wins = max(a.wins, b.wins)
        m.bestLevel = max(a.bestLevel, b.bestLevel); m.dailyBest = max(a.dailyBest, b.dailyBest)
        m.bowlingHigh = max(a.bowlingHigh, b.bowlingHigh); m.bowlingStrikes = max(a.bowlingStrikes, b.bowlingStrikes)
        m.tennisLongestRally = max(a.tennisLongestRally, b.tennisLongestRally); m.tennisAces = max(a.tennisAces, b.tennisAces)
        m.golfAces = max(a.golfAces, b.golfAces)
        m.tennisWins = max(a.tennisWins, b.tennisWins)
        m.golfBest = a.golfBest.merging(b.golfBest, uniquingKeysWith: min)
        m.goldenSets = max(a.goldenSets, b.goldenSets); m.albatrosses = max(a.albatrosses, b.albatrosses)
        m.friendsFirst = a.friendsFirst.union(b.friendsFirst)
        return m
    }
}

struct SeasonProfile: Codable, Equatable, Sendable {
    /// The Game Center teamPlayerID, or "local" for progress made before Game Center signed in on this phone.
    var owner: String
    /// Played before Season 0 (the Founding Member banner and title).
    var founder = false
    /// "S0", "S1" … → that season.
    var seasons: [String: SeasonState] = [:]
    var career = CareerStats()
    var streak = DailyStreak()
    /// Flair earned for good (banner/title/badge ids).
    var flair: Set<String> = []
    /// Equipped banner and title ids.
    var banner: String?
    var title: String?
    var updated = Date.distantPast
    /// Head-to-head against other Game Center players, for good (teamPlayerID → record). PLAN §5.
    var rivals: [String: Rival] = [:]
    /// The last matches already counted for head-to-head (match id + opponent), so a result heard twice counts once.
    var h2hSeen: [String] = []

    init(owner: String) { self.owner = owner }
    // (every field optional on the way in: a profile saved by an older build still reads)
    init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        owner = try c.decode(String.self, forKey: .owner)
        founder = try c.decodeIfPresent(Bool.self, forKey: .founder) ?? false
        seasons = try c.decodeIfPresent([String: SeasonState].self, forKey: .seasons) ?? [:]
        career = try c.decodeIfPresent(CareerStats.self, forKey: .career) ?? CareerStats()
        streak = try c.decodeIfPresent(DailyStreak.self, forKey: .streak) ?? DailyStreak()
        flair = try c.decodeIfPresent(Set<String>.self, forKey: .flair) ?? []
        banner = try c.decodeIfPresent(String.self, forKey: .banner)
        title = try c.decodeIfPresent(String.self, forKey: .title)
        updated = try c.decodeIfPresent(Date.self, forKey: .updated) ?? .distantPast
        rivals = try c.decodeIfPresent([String: Rival].self, forKey: .rivals) ?? [:]
        h2hSeen = try c.decodeIfPresent([String].self, forKey: .h2hSeen) ?? []
    }

    /// Head-to-head wins over everyone (the h2h.wins board and friend record).
    var h2hWins: Int { rivals.values.reduce(0) { $0 + $1.total.wins } }

    func season(_ s: Season) -> SeasonState { seasons[s.key] ?? SeasonState() }

    static func merged(_ a: SeasonProfile, _ b: SeasonProfile) -> SeasonProfile {
        var m = a.updated >= b.updated ? a : b      // equipped picks follow the newer copy
        let other = a.updated >= b.updated ? b : a
        m.founder = a.founder || b.founder
        m.seasons = a.seasons.merging(b.seasons, uniquingKeysWith: SeasonState.merged)
        m.career = CareerStats.merged(a.career, b.career)
        m.streak = DailyStreak.merged(a.streak, b.streak)
        m.flair = a.flair.union(b.flair)
        if m.banner == nil { m.banner = other.banner }
        if m.title == nil { m.title = other.title }
        m.rivals = a.rivals.merging(b.rivals, uniquingKeysWith: Rival.merged)
        m.h2hSeen = Array((m.h2hSeen + other.h2hSeen.filter { !m.h2hSeen.contains($0) }).suffix(Rival.seenKept))
        m.updated = max(a.updated, b.updated)
        return m
    }
}

// MARK: head-to-head (PLAN §5)

/// Wins, losses and ties.
struct H2HTally: Codable, Equatable, Sendable {
    var wins = 0, losses = 0, ties = 0
    var games: Int { wins + losses + ties }
    static func + (a: H2HTally, b: H2HTally) -> H2HTally { H2HTally(wins: a.wins + b.wins, losses: a.losses + b.losses, ties: a.ties + b.ties) }
}

/// One result against one player: from this player's side.
enum H2HOutcome: String, Codable, Sendable { case win = "W", loss = "L", tie = "T" }

/// Everything against one other Game Center player. Counted per install like XP (each install only adds to its own tally), so two
/// phones' copies merge without doubling.
struct Rival: Codable, Equatable, Sendable {
    static let seenKept = 200, formKept = 10
    /// Their Game Center name when last met.
    var name = ""
    /// install id → sport ("tennis", "golf", "bowling", "daily") → tally.
    var byDevice: [String: [String: H2HTally]] = [:]
    /// The latest results first: "W", "L", "T" (at most formKept).
    var form: [String] = []
    /// The last day met (yyyymmdd Eastern).
    var lastDay = 0
    /// The last sport met in.
    var lastSport = ""

    func tally(_ sport: String) -> H2HTally { byDevice.values.reduce(H2HTally()) { $0 + ($1[sport] ?? H2HTally()) } }
    var total: H2HTally { byDevice.values.reduce(H2HTally()) { acc, sports in sports.values.reduce(acc, +) } }
    var sports: [String] { Set(byDevice.values.flatMap(\.keys)).sorted() }

    mutating func add(_ o: H2HOutcome, sport: String, device: String, day: Int, name: String) {
        var t = byDevice[device]?[sport] ?? H2HTally()
        switch o { case .win: t.wins += 1; case .loss: t.losses += 1; case .tie: t.ties += 1 }
        byDevice[device, default: [:]][sport] = t
        form = Array(([o.rawValue] + form).prefix(Self.formKept))
        lastDay = max(lastDay, day); lastSport = sport
        if !name.isEmpty { self.name = String(name.prefix(40)) }
    }

    /// Wins (positive) or losses (negative) in a row, from the latest.
    var streak: Int {
        guard let first = form.first, first != "T" else { return 0 }
        let n = form.prefix { $0 == first }.count
        return first == "W" ? n : -n
    }

    /// The bragging label (PLAN §5.1), or nil.
    var tag: String? {
        let t = total, decided = t.wins + t.losses
        if streak >= 5 { return "On a heater" }
        if streak <= -4 { return "Nemesis" }
        if decided >= 10 && Double(t.wins) >= 0.7 * Double(decided) { return "You own them" }
        if decided >= 10 && Double(t.losses) >= 0.7 * Double(decided) { return "Owns you" }
        if t.games >= 10 && abs(t.wins - t.losses) <= 2 { return "Rival" }
        return nil
    }

    /// "You lead Sam 8–4", "Sam leads 7–4", "All square 3–3".
    func line(name override: String? = nil) -> String {
        let t = total, who = override ?? name
        if t.wins > t.losses { return "You lead \(who) \(t.wins)\u{2013}\(t.losses)" }
        if t.losses > t.wins { return "\(who) leads \(t.losses)\u{2013}\(t.wins)" }
        return "All square with \(who) \(t.wins)\u{2013}\(t.losses)"
    }

    static func merged(_ a: Rival, _ b: Rival) -> Rival {
        var m = a.lastDay >= b.lastDay ? a : b          // name, form and last meeting follow the newer copy
        m.byDevice = a.byDevice.merging(b.byDevice) { x, y in
            x.merging(y) { p, q in p.games >= q.games ? p : q }   // each install's tally only grows
        }
        m.lastDay = max(a.lastDay, b.lastDay)
        return m
    }
}
