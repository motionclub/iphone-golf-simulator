import Foundation

// SEASONS (Adnan 2026-12-05, PLAN_Season_Progression_1205.md): a season level 1–100 that starts over each season, no item rewards
// (the badges, banners and titles are the brag). Season 0 starts Monday 2026-12-07 at 12 midnight Eastern; its end is not set yet
// (an open season runs until an end is written here). Every season starts at the weekly reset, Monday 12 midnight Eastern, the same
// clock as the Daily Hole in One board and the daily quests.

struct Season: Equatable, Sendable {
    /// 0, 1, 2 … (Game Center boards: motionsports.s<id>.xp).
    let id: Int
    let name: String
    /// First day (yyyymmdd, Eastern).
    let startDay: Int
    /// Last day (yyyymmdd, Eastern), inclusive; nil while the end is not set.
    let endDay: Int?

    var key: String { "S\(id)" }
    var xpBoard: String { "motionsports.s\(id).xp" }
    var dailyTotalBoard: String { "motionsports.s\(id).dailytotal" }
    func contains(day: Int) -> Bool { day >= startDay && (endDay.map { day <= $0 } ?? true) }
}

enum SeasonCalendar {
    /// Every season, oldest first. To end Season 0, give it an endDay (a Sunday) and add Season 1 starting the Monday after.
    static let seasons: [Season] = [
        Season(id: 0, name: "Season 0", startDay: 20261207, endDay: nil),
    ]

    /// The season running on an Eastern day: nil before Season 0 (and between seasons, if there is ever a gap).
    static func season(on day: Int) -> Season? { seasons.last { $0.contains(day: day) } }
    static func season(at date: Date) -> Season? { season(on: SeasonDay.day(of: date)) }
    static func season(id: Int) -> Season? { seasons.first { $0.id == id } }
    /// Before Season 0 starts, XP is banked into it (so nothing played this weekend is lost).
    static func current(at date: Date = Date()) -> Season {
        let day = SeasonDay.day(of: date)
        return season(on: day) ?? seasons.last { $0.startDay <= day } ?? seasons[0]
    }
    /// Days left (nil while the end is not set).
    static func daysLeft(at date: Date = Date()) -> Int? {
        let s = current(at: date)
        guard let end = s.endDay else { return nil }
        return max(0, SeasonDay.daysBetween(SeasonDay.day(of: date), end))
    }
}

/// Eastern-time days (yyyymmdd), one clock for the whole world: dailies, the Daily Hole in One board and seasons all turn over
/// at 12 midnight Eastern.
enum SeasonDay {
    static var eastern: Calendar {
        var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "America/New_York")!; return c
    }
    static func day(of date: Date) -> Int {
        let c = eastern.dateComponents([.year, .month, .day], from: date)
        return (c.year ?? 2026) * 10000 + (c.month ?? 1) * 100 + (c.day ?? 1)
    }
    static func date(of day: Int) -> Date {
        eastern.date(from: DateComponents(year: day / 10000, month: day / 100 % 100, day: day % 100, hour: 12)) ?? Date()
    }
    static func adding(_ days: Int, to day: Int) -> Int { Self.day(of: eastern.date(byAdding: .day, value: days, to: date(of: day)) ?? date(of: day)) }
    /// Whole days from a to b (b later: positive).
    static func daysBetween(_ a: Int, _ b: Int) -> Int {
        eastern.dateComponents([.day], from: date(of: a), to: date(of: b)).day ?? 0
    }
    /// The Monday that starts the week of `day` (weeklies and seasons turn over then).
    static func weekStart(_ day: Int) -> Int {
        let wd = eastern.component(.weekday, from: date(of: day))   // 1 = Sunday … 2 = Monday
        return adding(-((wd + 5) % 7), to: day)
    }
}

/// Every XP number in one place (PLAN §3.3). Tuning is done here only.
enum SeasonTuning {
    static let xpPerLevel = 10_000
    static let maxLevel = 100
    /// Season XP to reach level 100 (99 level-ups).
    static var xpToMax: Int { xpPerLevel * (maxLevel - 1) }
    /// Match XP: the existing breakdown lines times this.
    static let matchScale = 5
    static let firstWinOfDay = 1_500
    static let dailyQuest = 2_500
    static let holeInOnePlay = 2_500
    static let holeInOneScoreMax = 2_500
    static let sweep = 3_000
    static let streakPerDay = 250, streakDaysCap = 7
    static let freezeEvery = 7, freezesMax = 2
    /// Rested XP: each full day away banks this, up to `restedDaysCap` days; match XP pays double while the bank lasts.
    static let restedPerDay = 15_000, restedDaysCap = 4
    /// Sanity cap on one day's season XP (client-side XP: bragging only, PLAN §10.5).
    static let dailyCap = 400_000
}
