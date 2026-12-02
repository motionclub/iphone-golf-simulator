import Foundation

// RETENTION NOTIFICATIONS (Adnan 2026-12-01): local notifications, planned from what this phone knows (no server). Research and the
// rules behind every number here: work/notifications-1201/README.md.
//
//   • Daily Challenge is live: the day's 3 shots, at the hour this player usually plays.
//   • Daily Challenge ends soon: 3 hours before 12 midnight Eastern (when the challenge and its world board start over), moved
//     earlier into the player's waking hours when that lands at night where they are.
//   • Come back: every few days after the last game (2, 4, 7, 11, 16, 23 days), the last one says we'll stop; then nothing until
//     they play again.
//
// Rules: only between 9 AM and 9 PM local; at most 2 a day while the player is active and 1 once they have been away 2+ days;
// daily reminders only on the day of the last game and the day after (a player away longer gets the come-back line, which names
// the challenge); a player who hasn't played the Daily Challenge in 7 days gets only the "ends soon" one. Everything is rebuilt
// each time the app opens or closes, so a game played cancels what it made pointless.

/// What the plan is made from (RetentionNotifications builds it from the game's own stores; tests build it by hand).
struct RetentionState: Equatable, Sendable {
    var now: Date
    /// The last finished or started game (nil: never played; the install date stands in).
    var lastPlayed: Date?
    var installedAt: Date
    /// Minutes after local midnight of recent game starts (newest last): the "usual" hour.
    var playMinutes: [Int] = []
    /// Daily Challenge days (yyyymmdd Eastern) this player has finished.
    var dailyDays: Set<Int> = []
    /// The last Daily Challenge total, for "beat your 2,140".
    var dailyLastTotal: Int?
    var dailyOn = true
    var comebackOn = true
    var playerName: String = ""
}

struct PlannedNotification: Equatable, Sendable {
    enum Kind: String, Sendable { case dailyLive = "daily.live", dailyEnding = "daily.ending", comeback = "comeback" }
    var kind: Kind
    var fireAt: Date
    var title: String
    var body: String
    /// Where a tap goes: "daily" (the Daily Challenges screen) or "home".
    var route: String
    /// Stable per notification (the same plan rebuilt keeps the same ids).
    var id: String { "motion.\(kind.rawValue).\(Int(fireAt.timeIntervalSince1970))" }
}

enum RetentionPlan {
    /// Waking hours, local (minutes after midnight): nothing is sent outside them.
    static let windowStart = 9 * 60, windowEnd = 21 * 60
    /// With no history yet: 6 PM.
    static let defaultMinute = 18 * 60
    /// The "ends soon" warning, before 12 midnight Eastern.
    static let endingLead: TimeInterval = 3 * 3600
    /// Days after the last game for each come-back line ("every few days"); after the last one, silence until they play.
    static let comebackDays = [2, 4, 7, 11, 16, 23]
    /// Nothing right after the player left the app: a live reminder needs 3 hours, the ending warning 1.
    static let liveGap: TimeInterval = 3 * 3600, endingGap: TimeInterval = 3600
    /// Live and ending on one day must be this far apart, or only the ending one goes.
    static let pairGap: TimeInterval = 3 * 3600
    /// Past this many days without a Daily Challenge, only the "ends soon" warning is sent.
    static let dailyLapse = 7

    // MARK: the plan

    static func plan(_ s: RetentionState, local: Calendar = .current) -> [PlannedNotification] {
        var out: [PlannedNotification] = []
        let anchor = s.lastPlayed ?? s.installedAt
        let anchorDay = local.startOfDay(for: anchor)
        let minute = usualMinute(s.playMinutes)

        // Daily Challenge reminders: for each challenge day starting today, on the local day of the last game and the one after.
        if s.dailyOn {
            let eastern = DailyHoleInOne.eastern
            let today = DailyHoleInOne.day(of: s.now)
            let recentDaily = recentDaily(s.dailyDays, now: s.now)
            let streak = streak(s.dailyDays, now: s.now)
            var start = eastern.startOfDay(for: s.now)
            for _ in 0..<3 {
                let end = eastern.date(byAdding: .day, value: 1, to: start) ?? start.addingTimeInterval(86400)
                let day = DailyHoleInOne.day(of: start)
                defer { start = end }
                if day == today && s.dailyDays.contains(day) { continue }
                // the warning: 3 h before the end, pulled into waking hours
                guard let ending = latestAllowed(atOrBefore: end.addingTimeInterval(-endingLead), local: local),
                      ending > start, ending >= s.now.addingTimeInterval(endingGap), activeDay(ending, anchorDay: anchorDay, local: local) else { continue }
                let hoursLeft = max(1, Int((end.timeIntervalSince(ending) / 3600).rounded()))
                out.append(dailyEnding(at: ending, hoursLeft: hoursLeft, streak: day == today ? streak : 0, s: s, local: local))
                // the live reminder: the usual hour, on the challenge's first local day that has it, well before the warning
                guard recentDaily, let live = firstAt(minute: minute, onOrAfter: max(start, s.now.addingTimeInterval(liveGap)), local: local),
                      live < end, live <= ending.addingTimeInterval(-pairGap), activeDay(live, anchorDay: anchorDay, local: local) else { continue }
                out.append(dailyLive(at: live, streak: streak, s: s))
            }
        }

        // Come back: every few days after the last game, at the usual hour.
        if s.comebackOn {
            for (i, days) in comebackDays.enumerated() {
                guard let day = local.date(byAdding: .day, value: days, to: anchorDay),
                      let at = firstAt(minute: minute, onOrAfter: day, local: local), at > s.now.addingTimeInterval(liveGap) else { continue }
                // (planned from the usual minute on that local day; firstAt never moves it to the next day for a day start)
                guard local.isDate(at, inSameDayAs: day) else { continue }
                out.append(comeback(stage: i, at: at, s: s))
            }
        }
        return cap(out.sorted { $0.fireAt < $1.fireAt }, anchorDay: anchorDay, local: local)
    }

    /// Daily reminders only on the day of the last game and the day after (a player away longer gets the come-back lines).
    private static func activeDay(_ date: Date, anchorDay: Date, local: Calendar) -> Bool {
        let d = local.dateComponents([.day], from: anchorDay, to: local.startOfDay(for: date)).day ?? 0
        return d <= 1
    }

    /// At most 2 a local day (1 once away 2+ days), 3 hours apart.
    private static func cap(_ list: [PlannedNotification], anchorDay: Date, local: Calendar) -> [PlannedNotification] {
        var kept: [PlannedNotification] = []
        for n in list {
            let sameDay = kept.filter { local.isDate($0.fireAt, inSameDayAs: n.fireAt) }
            let away = (local.dateComponents([.day], from: anchorDay, to: local.startOfDay(for: n.fireAt)).day ?? 0) >= 2
            if sameDay.count >= (away ? 1 : 2) { continue }
            if let last = sameDay.last, n.fireAt.timeIntervalSince(last.fireAt) < pairGap { continue }
            kept.append(n)
        }
        return kept
    }

    // MARK: time

    /// The player's usual minute: the median of their recent starts, kept in waking hours (6 PM with no history).
    static func usualMinute(_ minutes: [Int]) -> Int {
        guard !minutes.isEmpty else { return defaultMinute }
        let sorted = minutes.sorted()
        let median = sorted[sorted.count / 2]
        return min(max(median, windowStart), windowEnd - 30)
    }

    /// The first time at `minute` past local midnight at or after `date`.
    static func firstAt(minute: Int, onOrAfter date: Date, local: Calendar) -> Date? {
        let dayStart = local.startOfDay(for: date)
        guard let same = local.date(byAdding: .minute, value: minute, to: dayStart) else { return nil }
        if same >= date { return same }
        return local.date(byAdding: .day, value: 1, to: dayStart).flatMap { local.date(byAdding: .minute, value: minute, to: $0) }
    }

    /// `date` if it is in waking hours, else the last waking minute before it (9 PM that evening, or the evening before).
    static func latestAllowed(atOrBefore date: Date, local: Calendar) -> Date? {
        let dayStart = local.startOfDay(for: date)
        let m = local.dateComponents([.minute], from: dayStart, to: date).minute ?? 0
        if m >= windowStart && m <= windowEnd { return date }
        if m > windowEnd { return local.date(byAdding: .minute, value: windowEnd, to: dayStart) }
        return local.date(byAdding: .day, value: -1, to: dayStart).flatMap { local.date(byAdding: .minute, value: windowEnd, to: $0) }
    }

    // MARK: the Daily Challenge record

    /// Finished the Daily Challenge within the last 7 days (counting today).
    static func recentDaily(_ days: Set<Int>, now: Date) -> Bool {
        let eastern = DailyHoleInOne.eastern
        var date = now
        for _ in 0..<dailyLapse {
            if days.contains(DailyHoleInOne.day(of: date)) { return true }
            date = eastern.date(byAdding: .day, value: -1, to: date) ?? date
        }
        return false
    }

    /// Days in a row finished, through today (or through yesterday when today isn't done: the streak still alive today).
    static func streak(_ days: Set<Int>, now: Date) -> Int {
        let eastern = DailyHoleInOne.eastern
        var date = now
        if !days.contains(DailyHoleInOne.day(of: date)) { date = eastern.date(byAdding: .day, value: -1, to: date) ?? date }
        var n = 0
        while days.contains(DailyHoleInOne.day(of: date)) {
            n += 1
            date = eastern.date(byAdding: .day, value: -1, to: date) ?? date
        }
        return n
    }

    // MARK: words (short, one emoji at most, no app name: Apple's notification guidance)

    static func dailyLive(at: Date, streak: Int, s: RetentionState) -> PlannedNotification {
        let title = "Today's Daily Challenge is live ⛳"
        let body: String
        if streak >= 2 { body = "Day \(streak + 1) of your streak is waiting. Three shots, one try." }
        else if let last = s.dailyLastTotal, last > 0 { body = "Three new shots, same for the whole world. Can you beat your \(last.formatted())?" }
        else { body = "Three shots at a moved pin, the same for everyone in the world. One try." }
        return PlannedNotification(kind: .dailyLive, fireAt: at, title: title, body: body, route: "daily")
    }

    static func dailyEnding(at: Date, hoursLeft: Int, streak: Int, s: RetentionState, local: Calendar) -> PlannedNotification {
        let left = hoursLeft == 1 ? "1 hour" : "\(hoursLeft) hours"
        let title = "\(left) left on today's Daily Challenge"
        let body = streak >= 2
            ? "Your \(streak)-day streak ends if you skip today. Three shots is all it takes."
            : "Three shots, one try, and the world board resets at midnight Eastern."
        return PlannedNotification(kind: .dailyEnding, fireAt: at, title: title, body: body, route: "daily")
    }

    /// One line per stage, the last a goodbye (Duolingo's "we'll stop" message is one of its best).
    static let comebackLines: [(title: String, body: String)] = [
        ("Your clubs are getting dusty 🏌️", "A quick round takes five minutes. Today's Daily Challenge is waiting too."),
        ("Rally time? 🎾", "Grab your phone, find a TV and swing. Your court's been quiet for a few days."),
        ("The lanes miss you 🎳", "A week without a strike. Ten frames, friends optional."),
        ("New day, new Daily Challenge", "Everyone in the world gets the same three shots. Where would you rank?"),
        ("Game night?", "Golf, tennis and bowling, all from your phone. Bring a friend."),
        ("We'll stop the reminders here", "No more nudges from us. Your clubs, racket and ball will be right where you left them."),
    ]

    static func comeback(stage: Int, at: Date, s: RetentionState) -> PlannedNotification {
        let line = comebackLines[min(stage, comebackLines.count - 1)]
        var title = line.title
        if stage == 0, !s.playerName.isEmpty { title = "\(s.playerName), your clubs are getting dusty 🏌️" }
        // the challenge lines open on it; the others open the menu
        let route = stage == 0 || stage == 3 ? "daily" : "home"
        return PlannedNotification(kind: .comeback, fireAt: at, title: title, body: line.body, route: route)
    }
}
