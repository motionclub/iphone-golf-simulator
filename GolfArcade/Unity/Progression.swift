import SwiftUI

// Player progression: every finished match earns XP ("rep"), XP fills a level bar, and a level
// gives a reward (the reward list is empty for now; the hook and the animation are in place).

/// What Unity reports when a match ends (the "matchStats" event: "key=value;...").
struct MatchStats: Equatable {
    var won = false
    var pointsWon = 0, pointsLost = 0, aces = 0, winners = 0
    var longest = 0, perfect = 0, great = 0
    var setsWon = 0, setsLost = 0, gamesWon = 0, gamesLost = 0
    var hits = 0, seconds = 0

    init(won: Bool = false) { self.won = won }
    init(line: String) {
        for pair in line.split(separator: ";") {
            let kv = pair.split(separator: "=", maxSplits: 1).map(String.init)
            guard kv.count == 2, let d = Double(kv[1]) else { continue }
            let v = Int(d.rounded())
            switch kv[0] {
            case "won": won = v == 1
            case "pointsWon": pointsWon = v; case "pointsLost": pointsLost = v
            case "aces": aces = v; case "winners": winners = v
            case "longest": longest = v; case "perfect": perfect = v; case "great": great = v
            case "setsWon": setsWon = v; case "setsLost": setsLost = v
            case "gamesWon": gamesWon = v; case "gamesLost": gamesLost = v
            case "hits": hits = v; case "seconds": seconds = v
            default: break
            }
        }
    }
}

/// How much XP each level asks for (PLAN_Season_Progression_1205.md §3.2): a flat 10,000 a level, 1 to 100 each season, then
/// stars. The tier names follow the badge tiers (§7.1).
enum LevelCurve {
    static let maxLevel = SeasonTuning.maxLevel
    /// XP to climb from `level` to the next one: the same every level.
    static func needed(_ level: Int) -> Int { SeasonTuning.xpPerLevel }
    static func rank(_ level: Int) -> String {
        switch level {
        case ..<10: "Rookie"
        case 10..<20: "Club Player"
        case 20..<30: "Regular"
        case 30..<40: "Contender"
        case 40..<50: "Semi-Pro"
        case 50..<60: "Pro"
        case 60..<70: "All-Star"
        case 70..<80: "Elite"
        case 80..<90: "Legend"
        case 90..<100: "Icon"
        default: "Champion"
        }
    }
}


/// One line of the post-match XP breakdown.
struct XPLine: Identifiable, Equatable {
    let id: Int
    var title: String
    var detail: String
    var xp: Int
}

/// Everything the post-match screen shows: the result, the XP earned and where it took the level.
struct PostMatchSummary: Equatable {
    var won: Bool
    var score: String
    var opponent: String
    var stats: MatchStats
    var lines: [XPLine]
    var total: Int
    var practice = false
    var startLevel: Int, startXP: Int
    var endLevel: Int, endXP: Int
    var levelsGained: [Int] { endLevel > startLevel ? Array((startLevel + 1)...endLevel) : [] }
    /// A golf round's (its card, coins and bounties), and the daily forecast streak it kept; nil for tennis.
    var golf: GolfRoundStats? = nil
    /// A bowling game's line (score, strikes, spares...); nil for the other sports.
    var bowling: BowlingGameStats? = nil
    var streak = 0
}

/// What Unity reports when a golf round ends (the "golfRound" event: "key=value;..."): the card,
/// and what the round's rings and bounties paid (Unity: GolfGame.Challenges.cs).
struct GolfRoundStats: Equatable {
    var toPar = 0, strokes = 0, par = 0, holes = 0
    var aces = 0, eagles = 0, birdies = 0, pars = 0
    var albatrosses = 0
    var coins = 0, rings = 0, bounties = 0, bountyHoles = 0
    /// Holes played in a storm or fog, twists dealt, and the day's forecast round (yyyymmdd) or 0.
    var rough = 0, twists = 0, daily = 0
    /// The Daily Hole in One's points (out of 3000), or 0 for any other round.
    var holeInOne = 0
    var course = ""

    init() {}
    init(line: String) {
        for pair in line.split(separator: ";") {
            let kv = pair.split(separator: "=", maxSplits: 1).map(String.init)
            guard kv.count == 2 else { continue }
            if kv[0] == "course" { course = kv[1]; continue }
            guard let v = Int(kv[1]) else { continue }
            switch kv[0] {
            case "toPar": toPar = v; case "strokes": strokes = v; case "par": par = v; case "holes": holes = v
            case "aces": aces = v; case "eagles": eagles = v; case "birdies": birdies = v; case "pars": pars = v
            case "coins": coins = v; case "rings": rings = v; case "bounties": bounties = v; case "bountyHoles": bountyHoles = v
            case "rough": rough = v; case "twists": twists = v; case "daily": daily = v
            case "holeInOne": holeInOne = v
            case "albatrosses": albatrosses = v
            default: break
            }
        }
    }

    /// "−2", "E", "+3".
    var toParText: String { Self.text(toPar: toPar) }
    static func text(toPar: Int) -> String { toPar == 0 ? "E" : toPar < 0 ? "\u{2212}\(-toPar)" : "+\(toPar)" }
    var courseTitle: String {
        GolfCourseChoice(rawValue: MultiplayerLobby.golfRoundParts(course).course) == nil ? "the course" : GolfCourseChoice.venueTitle(course)
    }
}

/// What Unity reports when a bowling game ends (the "bowlingGame" event: "key=value;...", BowlingGame.Summary) for the phone's
/// own player.
struct BowlingGameStats: Equatable {
    var score = 0, strikes = 0, spares = 0, opens = 0, gutters = 0, splits = 0, streak = 0, players = 1, rank = 1
    var venue = ""

    init() {}
    init(line: String) {
        for pair in line.split(separator: ";") {
            let kv = pair.split(separator: "=", maxSplits: 1).map(String.init)
            guard kv.count == 2 else { continue }
            if kv[0] == "venue" { venue = kv[1]; continue }
            guard let v = Int(kv[1]) else { continue }
            switch kv[0] {
            case "score": score = v; case "strikes": strikes = v; case "spares": spares = v; case "opens": opens = v
            case "gutters": gutters = v; case "splits": splits = v; case "streak": streak = v; case "players": players = v; case "rank": rank = v
            default: break
            }
        }
    }
    /// A win: first of several bowlers, or a solo game of 150 or more.
    var won: Bool { players > 1 ? rank == 1 : score >= 150 }
    var venueTitle: String { BowlingVenueChoice.resolve(venue)?.title ?? "the lanes" }
    /// The streak's name: Double, Turkey, Hambone...
    static func streakName(_ n: Int) -> String? {
        switch n { case 2: "Double"; case 3: "Turkey"; case 4: "Hambone"; case 5..<6: "Five-bagger"; case 6..<9: "Six-pack"; case 9..<12: "Golden Turkey"; case 12...: "Perfect game"; default: nil }
    }
}

/// What Unity reports when a baseball game ends (the "baseballGame" event: "key=value;...", BaseballGame.Summary) for the
/// phone's own player: their team's runs and the other's, and what they did at the plate and on the mound.
struct BaseballGameStats: Equatable {
    var runs = 0, allowed = 0, hits = 0, homers = 0, rbi = 0, atBats = 0, strikeouts = 0, innings = 0
    var won = false, tie = false, walkOff = false
    var team = "", opponent = ""

    init() {}
    init(line: String) {
        for pair in line.split(separator: ";") {
            let kv = pair.split(separator: "=", maxSplits: 1).map(String.init)
            guard kv.count == 2 else { continue }
            switch kv[0] {
            case "team": team = kv[1]; continue
            case "opponent": opponent = kv[1]; continue
            default: break
            }
            guard let v = Int(kv[1]) else { continue }
            switch kv[0] {
            case "runs": runs = v; case "allowed": allowed = v; case "hits": hits = v; case "homers": homers = v; case "rbi": rbi = v
            case "atbats": atBats = v; case "strikeouts": strikeouts = v; case "innings": innings = v
            case "won": won = v != 0; case "tie": tie = v != 0; case "walkoff": walkOff = v != 0
            default: break
            }
        }
    }
    var scoreText: String { "\(runs)\u{2013}\(allowed)" }
}

@MainActor @Observable
final class Progression {
    static let shared = Progression(store: .shared)

    /// Where progress lives (the Game Center player's season profile: phone + iCloud + Game Center).
    @ObservationIgnored let store: ProfileStore

    init(store: ProfileStore) {
        self.store = store
        if store === ProfileStore.shared { store.start(); Rivals.shared.install() }
    }

    /// How a baseball game went, in XP: the game, the result, every hit and home run, runs driven in, strikeouts thrown.
    static func baseballBreakdown(_ b: BaseballGameStats) -> [XPLine] {
        var rows: [(String, String, Int)] = []
        rows.append(("Game played", "\(b.innings) inning\(b.innings == 1 ? "" : "s")", 60))
        if b.won { rows.append((b.walkOff ? "Walk-off win" : "Win", b.scoreText, b.walkOff ? 120 : 80)) }
        else if b.tie { rows.append(("Tie game", b.scoreText, 30)) }
        if b.hits > 0 { rows.append(("Hits", "\u{00D7} \(b.hits)", 12 * b.hits)) }
        if b.homers > 0 { rows.append(("Home runs", "\u{00D7} \(b.homers)", 40 * b.homers)) }
        if b.rbi > 0 { rows.append(("Runs batted in", "\u{00D7} \(b.rbi)", 10 * b.rbi)) }
        if b.strikeouts > 0 { rows.append(("Strikeouts thrown", "\u{00D7} \(b.strikeouts)", 10 * b.strikeouts)) }
        if b.allowed == 0 && b.innings > 0 { rows.append(("Shutout", "No runs allowed", 90)) }
        return rows.filter { $0.2 > 0 }.enumerated().map { XPLine(id: $0.offset, title: $0.element.0, detail: $0.element.1, xp: $0.element.2) }
    }

    func awardBaseball(player: UUID, stats: BaseballGameStats) -> PostMatchSummary {
        let r = bank(base: Self.baseballBreakdown(stats), event: nil, won: stats.won)
        track(r.total, won: stats.won, sport: "baseball", start: r.start, end: r.end)
        return PostMatchSummary(won: stats.won, score: "\(stats.scoreText)  \u{00B7}  \(stats.hits) hit\(stats.hits == 1 ? "" : "s")", opponent: stats.opponent.isEmpty ? "Harbor Park" : stats.opponent,
                                stats: MatchStats(won: stats.won), lines: r.lines, total: r.total, practice: false,
                                startLevel: r.start.level, startXP: r.start.into, endLevel: r.end.level, endXP: r.end.into)
    }

    /// How a bowling game went, in XP: the game, the score's band, every strike and spare, the best strike run, splits picked up,
    /// clean frames and beating friends. Every line is a reason the player can see and chase.
    static func bowlingBreakdown(_ b: BowlingGameStats) -> [XPLine] {
        var rows: [(String, String, Int)] = []
        rows.append(("Game bowled", "\(b.score) pins", 60))
        if b.score >= 300 { rows.append(("PERFECT GAME", "300", 500)) }
        else if b.score >= 200 { rows.append(("200 club", "\(b.score)", 120)) }
        else if b.score >= 150 { rows.append(("Over 150", "\(b.score)", 60)) }
        else if b.score >= 100 { rows.append(("Triple digits", "\(b.score)", 30)) }
        if b.strikes > 0 { rows.append(("Strikes", "\u{00D7} \(b.strikes)", 15 * b.strikes)) }
        if b.spares > 0 { rows.append(("Spares", "\u{00D7} \(b.spares)", 8 * b.spares)) }
        if b.streak >= 2, let name = BowlingGameStats.streakName(b.streak) { rows.append((name, "\(b.streak) in a row", 20 * b.streak)) }
        if b.splits > 0 { rows.append(("Splits picked up", "\u{00D7} \(b.splits)", 40 * b.splits)) }
        if b.opens == 0 { rows.append(("Clean game", "No open frames", 80)) }
        if b.players > 1 && b.rank == 1 { rows.append(("Top of the sheet", "Beat \(b.players - 1)", 60)) }
        return rows.filter { $0.2 > 0 }.enumerated().map { XPLine(id: $0.offset, title: $0.element.0, detail: $0.element.1, xp: $0.element.2) }
    }

    /// How a match went, in XP. Every line is a reason the player can see and chase.
    static func breakdown(stats: MatchStats, won: Bool, practice: Bool, difficulty: Double) -> [XPLine] {
        var rows: [(String, String, Int)] = []
        rows.append(("Match played", "", 60))
        rows.append(won ? ("Victory", "", 120) : ("Good effort", "", 30))
        if won && difficulty > 0.05 {
            rows.append((difficulty >= 0.7 ? "Tough opponent" : "Rival strength", "", Int((120 * difficulty * 0.6).rounded())))
        }
        if stats.setsWon + stats.setsLost > 1 && stats.setsWon > 0 { rows.append(("Sets won", "× \(stats.setsWon)", stats.setsWon * 25)) }
        if stats.aces > 0 { rows.append(("Aces", "× \(stats.aces)", min(stats.aces, 8) * 12)) }
        if stats.winners > 0 { rows.append(("Winners", "× \(stats.winners)", min(stats.winners, 15) * 6)) }
        if stats.longest > 6 { rows.append(("Longest rally", "\(stats.longest) shots", min((stats.longest - 6) * 2, 30))) }
        if stats.perfect > 0 { rows.append(("Perfect timing", "× \(stats.perfect)", min(stats.perfect * 3, 45))) }
        if stats.pointsWon > 0 { rows.append(("Points won", "\(stats.pointsWon)", min(stats.pointsWon, 40))) }
        if won && stats.gamesLost == 0 && stats.setsLost == 0 { rows.append(("Shutout", "", 60)) }
        // A practice match earns half of every line.
        return rows.filter { $0.2 > 0 }.enumerated().map {
            XPLine(id: $0.offset, title: $0.element.0, detail: $0.element.1, xp: practice ? max(1, $0.element.2 / 2) : $0.element.2)
        }
    }

    /// How a golf round went, in XP: the round, the score, every birdie, the coins its rings and
    /// bounties paid, the weather braved, and the day's forecast round (the first finish each day)
    /// with its streak. Every line is a reason the player can see and chase.
    static func golfBreakdown(_ g: GolfRoundStats, dailyFirst: Bool, streak: Int) -> [XPLine] {
        var rows: [(String, String, Int)] = []
        // the Daily Hole in One: its points, not a card against par
        if g.course == "holeinone" {
            rows.append(("Daily Hole in One", "\(g.holeInOne.formatted()) / 3,000 pts", 60 + g.holeInOne / 25))
            if g.aces > 0 { rows.append(("Hole in one!", "\u{00D7} \(g.aces)", 150 * g.aces)) }
            return rows.filter { $0.2 > 0 }.enumerated().map { XPLine(id: $0.offset, title: $0.element.0, detail: $0.element.1, xp: $0.element.2) }
        }
        rows.append(("Round played", "\(g.holes) holes", 30 + 10 * max(1, g.holes)))
        if g.toPar < 0 { rows.append(("Under par", g.toParText, min(160, 40 * -g.toPar))) }
        else if g.toPar == 0 { rows.append(("Level par", "", 30)) }
        if g.aces > 0 { rows.append(("Hole in one!", "\u{00D7} \(g.aces)", 150 * g.aces)) }
        if g.eagles > 0 { rows.append(("Eagles", "\u{00D7} \(g.eagles)", 60 * g.eagles)) }
        if g.birdies > 0 { rows.append(("Birdies", "\u{00D7} \(g.birdies)", 25 * g.birdies)) }
        if g.coins > 0 { rows.append(("Coins", "\(g.coins)", min(150, (g.coins + 1) / 2))) }
        if g.bounties > 0 { rows.append(("Bounties", "\(g.bounties)/\(g.bountyHoles)", 20 * g.bounties)) }
        if g.bountyHoles > 1 && g.bounties == g.bountyHoles { rows.append(("Every bounty", "Clean sweep", 60)) }
        if g.rough > 0 { rows.append(("Braved the weather", "\(g.rough) hole\(g.rough == 1 ? "" : "s")", 15 * g.rough)) }
        if dailyFirst {
            rows.append(("Daily forecast", "First round today", 150))
            if streak > 1 { rows.append(("Day streak", "\(streak) days", 20 * min(streak, 7))) }
        }
        return rows.filter { $0.2 > 0 }.enumerated().map { XPLine(id: $0.offset, title: $0.element.0, detail: $0.element.1, xp: $0.element.2) }
    }

    /// The season level as the old screens read it. Progress belongs to this phone's Game Center player, so every local profile
    /// on the phone shows (and adds to) the same season (Adnan 12-05: each phone earns for its own Game Center player).
    struct Entry: Codable, Equatable {
        var level = 1
        var xp = 0          // into the current level (or the next star at 100)
        var totalXP = 0     // this season
        var matches = 0
        var wins = 0
        var stars = 0
    }

    func entry(for player: UUID) -> Entry {
        let s = store.seasonState, lp = s.progress
        return Entry(level: lp.level, xp: lp.into, totalXP: lp.total, matches: s.matches, wins: s.wins, stars: lp.stars)
    }

    // MARK: banking a game

    /// Bank a finished game: its match lines (times SeasonTuning.matchScale), rested XP, first win of the day, the Daily Hole in One,
    /// daily quests moved or finished, the day's streak and the sweep. Returns every line, and the level before and after.
    private func bank(base: [XPLine], event: QuestEvent?, won: Bool, holeInOne: Int? = nil, countsAsMatch: Bool = true,
                      career: (inout CareerStats) -> Void = { _ in }) -> (lines: [XPLine], total: Int, start: LevelProgress, end: LevelProgress) {
        let scaled = base.map { XPLine(id: $0.id, title: $0.title, detail: $0.detail, xp: $0.xp * SeasonTuning.matchScale) }
        let matchXP = scaled.reduce(0) { $0 + $1.xp }
        let rested = countsAsMatch ? store.takeRested(matchXP: matchXP) : 0
        let season = store.season, day = store.today, device = store.deviceID
        let store = self.store
        return store.change { p in
            var s = p.season(season)
            let start = s.progress
            var extra: [(String, String, Int)] = []
            var dailyDone = false
            if rested > 0 { extra.append(("Rested XP", "2\u{00D7} match XP", rested)) }
            if won && countsAsMatch && !s.firstWinDays.contains(day) {
                s.firstWinDays.insert(day); extra.append(("First win of the day", "", SeasonTuning.firstWinOfDay))
            }
            if let score = holeInOne, !s.holeInOneDays.contains(day) {
                s.holeInOneDays.insert(day); dailyDone = true
                extra.append(("Daily Hole in One", "Today's challenge", SeasonTuning.holeInOnePlay))
                let bonus = SeasonTuning.holeInOneScoreMax * max(0, min(DailyHoleInOne.maxTotal, score)) / DailyHoleInOne.maxTotal
                if bonus > 0 { extra.append(("Score bonus", "\(score.formatted()) / 3,000", bonus)) }
            }
            if let event {
                for (d, q) in DailyQuests.active(on: day, state: s) {
                    let k = DailyQuests.key(d, q.id)
                    guard !s.questsDone.contains(k) else { continue }
                    let moved = q.measure(event)
                    guard moved > 0 else { continue }
                    let reached = min(q.target, (s.quests[k] ?? 0) + moved)
                    s.quests[k] = reached
                    if reached >= q.target {
                        s.questsDone.insert(k); dailyDone = true
                        extra.append(("Daily: " + q.title, d == day ? "Done" : "Done (yesterday's)", SeasonTuning.dailyQuest))
                    }
                }
            }
            if dailyDone && p.streak.mark(day) {
                let days = p.streak.days
                if days > 1 { extra.append(("Day streak", "\(days) days", SeasonTuning.streakPerDay * min(days, SeasonTuning.streakDaysCap))) }
            }
            if !s.sweepDays.contains(day) && s.holeInOneDays.contains(day) && DailyQuests.allDone(on: day, state: s) {
                s.sweepDays.insert(day); extra.append(("Daily sweep", "All of today's challenges", SeasonTuning.sweep))
            }
            let raw = matchXP + extra.reduce(0) { $0 + $1.2 }
            let total = store.capped(raw)
            s.xpByDevice[device, default: 0] += total
            // the day's and week's XP boards, and the daily XP board (what the dailies paid: not match XP, rested or first win)
            s.dayXP[day, default: 0] += total
            let fromDailies = extra.filter { !["Rested XP", "First win of the day"].contains($0.0) }.reduce(0) { $0 + $1.2 }
            if fromDailies > 0 { s.dailyXP[day, default: 0] += min(fromDailies, total) }
            if let score = holeInOne { s.holeInOneScores[day] = max(s.holeInOneScores[day] ?? 0, score) }
            s.prune(today: day)
            p.career.xpByDevice[device, default: 0] += total
            if countsAsMatch {
                s.matches += 1; p.career.matches += 1
                if won { s.wins += 1; p.career.wins += 1 }
            }
            career(&p.career)
            p.career.bestLevel = max(p.career.bestLevel, s.progress.score)
            p.seasons[season.key] = s
            let all = scaled + extra.map { XPLine(id: 0, title: $0.0, detail: $0.1, xp: $0.2) }
            let lines = all.enumerated().map { XPLine(id: $0.offset, title: $0.element.title, detail: $0.element.detail, xp: $0.element.xp) }
            return (lines, total, start, s.progress)
        }
    }

    private func track(_ total: Int, won: Bool, sport: String, start: LevelProgress, end: LevelProgress) {
        Analytics.track("xp_awarded", ["xp": String(total), "won": String(won), "sport": sport, "level": String(end.level)])
        // a record may have changed hands once the stats are up (ProfileStore pushes 2 s after a change)
        if store === ProfileStore.shared {
            Task { try? await Task.sleep(for: .seconds(6)); Leaderboards.shared.checkRecords() }
        }
        if end.level > start.level || end.stars > start.stars { Analytics.track("level_up", ["level": end.text]) }
        // the TV's Daily Challenges screen shows quest progress: tell it
        if store === ProfileStore.shared { DailyHoleInOne.shared.changed() }
    }

    func awardBowling(player: UUID, stats: BowlingGameStats) -> PostMatchSummary {
        let r = bank(base: Self.bowlingBreakdown(stats), event: .bowling(stats), won: stats.won) { c in
            c.bowlingHigh = max(c.bowlingHigh, stats.score); c.bowlingStrikes = max(c.bowlingStrikes, stats.strikes)
        }
        track(r.total, won: stats.won, sport: "bowling", start: r.start, end: r.end)
        return PostMatchSummary(won: stats.won, score: "\(stats.score)  \u{00B7}  \(stats.strikes) strike\(stats.strikes == 1 ? "" : "s")", opponent: stats.venueTitle,
                                stats: MatchStats(won: stats.won), lines: r.lines, total: r.total, practice: false,
                                startLevel: r.start.level, startXP: r.start.into, endLevel: r.end.level, endXP: r.end.into, bowling: stats)
    }

    /// A golf round. The day's forecast round no longer pays its own line ("Finish today's forecast round" is a daily quest). The
    /// Daily Hole in One pays its daily XP (play + score bonus) on the day's first finish.
    func awardGolf(player: UUID, stats: GolfRoundStats, dailyFirst: Bool, streak: Int) -> PostMatchSummary {
        let hio = stats.course == "holeinone"
        let firstHIO = hio && !store.seasonState.holeInOneDays.contains(store.today)
        var base = Self.golfBreakdown(stats, dailyFirst: false, streak: 0)
        if firstHIO { base.removeAll { $0.title == "Daily Hole in One" } }
        let won = !hio && stats.toPar <= 0
        let r = bank(base: base, event: .golf(stats), won: won, holeInOne: firstHIO ? stats.holeInOne : nil) { c in
            c.golfAces += stats.aces
            c.albatrosses += stats.albatrosses
            if hio { c.dailyBest = max(c.dailyBest, stats.holeInOne) }
            else if stats.holes > 0, let course = GolfCourseChoice(rawValue: MultiplayerLobby.currentGolfVenue(MultiplayerLobby.golfRoundParts(stats.course).course)) {
                c.golfBest[course.rawValue] = min(c.golfBest[course.rawValue] ?? .max, stats.toPar)
            }
        }
        track(r.total, won: won, sport: "golf", start: r.start, end: r.end)
        return PostMatchSummary(won: hio ? stats.holeInOne > 0 : stats.toPar <= 0,
                                score: hio ? "\(stats.holeInOne.formatted()) / 3,000" : "\(stats.toParText)  \u{00B7}  \(stats.strokes) strokes",
                                opponent: stats.courseTitle, stats: MatchStats(won: won), lines: r.lines, total: r.total, practice: false,
                                startLevel: r.start.level, startXP: r.start.into, endLevel: r.end.level, endXP: r.end.into, golf: stats,
                                streak: store.profile.streak.current(on: store.today))
    }

    /// A tutorial's reward, once per sport: the first fills level 2 (and the white headband), the others pay a little.
    @discardableResult
    func awardTutorial(player: UUID, sport: Sport, store onboarding: OnboardingStore = OnboardingFlow.shared.store) -> Int {
        guard sport.playable, !onboarding.rewardClaimed(sport) else { return 0 }
        let first = !onboarding.anyRewardClaimed
        let lp = store.level
        let amount = first ? (lp.level < 2 ? max(0, SeasonTuning.xpPerLevel - lp.into) : 0) : 50 * SeasonTuning.matchScale
        let item = first ? "white-headband" : nil
        // claimed first: a launch cut between the two writes can lose this small reward, never pay it twice
        onboarding.markReward(sport, xp: amount, item: item)
        let device = store.deviceID, season = store.season
        store.change { p in
            var s = p.season(season)
            s.xpByDevice[device, default: 0] += amount
            p.career.xpByDevice[device, default: 0] += amount
            p.seasons[season.key] = s
        }
        Analytics.track("reward_claimed", ["sport": sport.rawValue, "item": item ?? "none", "level": String(store.level.level)])
        return amount
    }

    func award(player: UUID, stats: MatchStats, won: Bool, score: String, opponent: String, practice: Bool, difficulty: Double) -> PostMatchSummary {
        let r = bank(base: Self.breakdown(stats: stats, won: won, practice: practice, difficulty: difficulty), event: .tennis(stats, won: won), won: won) { c in
            c.tennisLongestRally = max(c.tennisLongestRally, stats.longest); c.tennisAces = max(c.tennisAces, stats.aces)
            if won && !practice { c.tennisWins += 1 }
            // Golden Set ticket: a set won without dropping a game
            if won && !practice && stats.gamesLost == 0 && stats.gamesWon >= 6 { c.goldenSets += 1 }
        }
        track(r.total, won: won, sport: "tennis", start: r.start, end: r.end)
        return PostMatchSummary(won: won, score: score, opponent: opponent, stats: stats, lines: r.lines, total: r.total, practice: practice,
                                startLevel: r.start.level, startXP: r.start.into, endLevel: r.end.level, endXP: r.end.into)
    }
}



// MARK: - The day's forecast round

/// Golf's daily forecast: one round a day, the same for everyone — the day's course and
/// each hole's weather dealt from the date, with the same dice as Unity's (Course/RoundEvents.cs:
/// Dice, Mix, WeatherFor), so the course screen can show the forecast before it is played.
/// Unity's ChallengeTests.TheDiceAreTheAppsDice holds the numbers both must agree on.
enum GolfForecast {
    /// SplitMix64 from a seed, as RoundEvents' Dice.
    struct Dice {
        var state: UInt64
        init(_ seed: Int) { state = UInt64(UInt32(truncatingIfNeeded: seed)) }
        mutating func bits() -> UInt64 {
            state &+= 0x9E3779B97F4A7C15
            var z = state
            z = (z ^ (z >> 30)) &* 0xBF58476D1CE4E5B9
            z = (z ^ (z >> 27)) &* 0x94D049BB133111EB
            return z ^ (z >> 31)
        }
        /// In [0, 1).
        mutating func nextDouble() -> Double { Double(bits() >> 11) * (1.0 / 9007199254740992.0) }
        mutating func next(_ n: Int) -> Int { n <= 0 ? 0 : min(n - 1, Int(nextDouble() * Double(n))) }
    }

    static func mix(_ seed: Int, _ hole: Int, _ salt: Int) -> Int {
        let s = UInt64(UInt32(truncatingIfNeeded: seed)), h = UInt64(UInt32(truncatingIfNeeded: hole)), t = UInt64(UInt32(truncatingIfNeeded: salt))
        var z = (s &* 0x9E3779B97F4A7C15) ^ (h &* 0xC2B2AE3D27D4EB4F) ^ (t &* 0x165667B19E3779F9)
        z = (z ^ (z >> 30)) &* 0xBF58476D1CE4E5B9
        z = (z ^ (z >> 27)) &* 0x94D049BB133111EB
        z ^= z >> 31
        return Int(z & 0x7FFFFFFF)
    }

    /// Unity's Weather, in its order.
    enum Weather: Int { case clear, gusty, rain, storm, fog
        var icon: String {
            switch self { case .clear: "sun.max.fill"; case .gusty: "wind"; case .rain: "cloud.rain.fill"; case .storm: "cloud.bolt.rain.fill"; case .fog: "cloud.fog.fill" }
        }
        func title(magma: Bool) -> String {
            switch self {
            case .clear: magma ? "Clear" : "Sunshine"; case .gusty: "Gusty"; case .rain: magma ? "Ashfall" : "Rain"
            case .storm: magma ? "Eruption" : "Thunderstorm"; case .fog: magma ? "Volcanic Smoke" : "Sea Fog"
            }
        }
    }

    /// RoundEvents.WeatherFor: a hole's weather as it starts.
    static func weather(_ seed: Int, hole: Int, hurricane: Bool) -> Weather {
        func raw(_ index: Int) -> Weather {
            let u = Double(mix(seed, index, 0x574541)) / 2147483648.0
            return u < 0.25 ? .clear : u < 0.5 ? .gusty : u < 0.75 ? .rain : u < 0.9 ? .fog : .storm
        }
        let condition = raw(hole)
        if condition == .storm && ((hole > 0 && raw(hole - 1) == .storm) || (hole > 1 && raw(hole - 2) == .storm)) { return .rain }
        return condition
    }

    /// Today as yyyymmdd: the round's seed.
    static func today(_ date: Date = Date()) -> Int {
        let c = Calendar.current.dateComponents([.year, .month, .day], from: date)
        return (c.year ?? 2026) * 10000 + (c.month ?? 1) * 100 + (c.day ?? 1)
    }
    static func date(of day: Int) -> Date {
        Calendar.current.date(from: DateComponents(year: day / 10000, month: day / 100 % 100, day: day % 100)) ?? Date()
    }
    /// The course the day's round is played on: each in turn.
    static func course(for day: Int) -> GolfCourseChoice {
        let n = Calendar.current.ordinality(of: .day, in: .era, for: date(of: day)) ?? 0
        let all = GolfCourseChoice.allCases
        return all[n % all.count]
    }
    static func holes(on course: GolfCourseChoice) -> Int { Int(course.card.split(separator: " ").first ?? "") ?? 3 }

    /// The day's round as the course screen shows it.
    struct Day: Equatable {
        var day: Int, course: GolfCourseChoice, weather: [Weather]
        init(_ day: Int) {
            // (no twists dealt since 10-27, Unity's RoundEvents.DealTwists: the day is its course and its weather)
            self.day = day; course = GolfForecast.course(for: day)
            weather = (0..<GolfForecast.holes(on: course)).map { GolfForecast.weather(day, hole: $0, hurricane: false) }
        }
        /// The roughest weather on the day's holes, for the card's headline.
        var headline: String {
            let magma = course == .magma
            for w in [Weather.storm, .fog, .rain, .gusty] where weather.contains(w) { return w.title(magma: magma) }
            return Weather.clear.title(magma: magma)
        }
    }
}

/// The days the forecast round was finished, and its best score each day: the streak is the run of
/// days up to today (or yesterday, while today's is still to play).
@MainActor @Observable
final class DailyGolf {
    static let shared = DailyGolf()
    private static let key = "golf.daily.v1"
    private(set) var best: [Int: Int]
    private init() {
        if let data = UserDefaults.standard.data(forKey: Self.key), let saved = try? JSONDecoder().decode([Int: Int].self, from: data) { best = saved } else { best = [:] }
    }
    private func save() { if let data = try? JSONEncoder().encode(best) { UserDefaults.standard.set(data, forKey: Self.key) } }

    func played(_ day: Int) -> Bool { best[day] != nil }

    /// Consecutive days finished, counting back from `day` (or the day before, when `day` isn't done yet).
    func streak(through day: Int = GolfForecast.today()) -> Int {
        var date = GolfForecast.date(of: day)
        if !played(day) { date = Calendar.current.date(byAdding: .day, value: -1, to: date) ?? date }
        var n = 0
        while played(GolfForecast.today(date)) {
            n += 1
            date = Calendar.current.date(byAdding: .day, value: -1, to: date) ?? date
        }
        return n
    }

    /// A forecast round finished: whether it was the day's first (the bonus is paid once a day), and the streak with it.
    @discardableResult
    func record(day: Int, toPar: Int) -> (first: Bool, streak: Int) {
        let first = best[day] == nil
        best[day] = min(best[day] ?? toPar, toPar)
        save()
        return (first, streak(through: day))
    }
}
