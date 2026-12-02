import XCTest
@testable import GolfArcade

/// Notifications plan (RetentionPlan) and the review prompt (ReviewPrompter), 2026-12-01.
@MainActor
final class RetentionTests: XCTestCase {
    private func cal(_ tz: String) -> Calendar { var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: tz)!; return c }
    private func date(_ tz: String, _ y: Int, _ mo: Int, _ d: Int, _ h: Int, _ mi: Int = 0) -> Date {
        cal(tz).date(from: DateComponents(year: y, month: mo, day: d, hour: h, minute: mi))!
    }
    private func local(_ d: Date, _ tz: String) -> (day: Int, hour: Int, minute: Int) {
        let c = cal(tz).dateComponents([.day, .hour, .minute], from: d); return (c.day!, c.hour!, c.minute!)
    }
    private func state(now: Date, lastPlayed: Date?, daily: Set<Int> = [], minutes: [Int] = []) -> RetentionState {
        RetentionState(now: now, lastPlayed: lastPlayed, installedAt: now.addingTimeInterval(-30 * 86400), playMinutes: minutes, dailyDays: daily)
    }

    // MARK: the plan

    /// New York, played this morning, no daily yet: live at 6 PM, the warning at 9 PM ("3 hours left"); tomorrow the same.
    func testEasternPlayerGetsLiveAndEnding() {
        let ny = "America/New_York", now = date(ny, 2026, 12, 2, 10)
        let plan = RetentionPlan.plan(state(now: now, lastPlayed: now, daily: [20261130, 20261201]), local: cal(ny))
        let daily = plan.filter { $0.kind != .comeback }
        XCTAssertEqual(daily.map(\.kind), [.dailyLive, .dailyEnding, .dailyLive, .dailyEnding])
        XCTAssertEqual(local(daily[0].fireAt, ny).hour, 18)
        XCTAssertEqual(local(daily[1].fireAt, ny).hour, 21)
        XCTAssertTrue(daily[1].title.hasPrefix("3 hours left"))
        XCTAssertTrue(daily[0].body.contains("Day 3"), daily[0].body)
        XCTAssertTrue(daily[1].body.contains("2-day streak"), daily[1].body)
    }

    /// Los Angeles: the challenge ends at 9 PM Pacific, so the warning comes at 6 PM and the live reminder must be 3 h before it.
    func testPacificWarningIsBeforeNineLocal() {
        let la = "America/Los_Angeles", now = date(la, 2026, 12, 2, 8)
        let plan = RetentionPlan.plan(state(now: now, lastPlayed: now, daily: [20261201], minutes: [12 * 60]), local: cal(la))
        let today = plan.filter { local($0.fireAt, la).day == 2 }
        XCTAssertEqual(today.map(\.kind), [.dailyLive, .dailyEnding])
        XCTAssertEqual(local(today[1].fireAt, la).hour, 18)
        XCTAssertEqual(local(today[0].fireAt, la).hour, 12)
    }

    /// London: midnight Eastern is 5 AM; 3 h before is 2 AM, so the warning moves to 9 PM the evening before, saying 8 hours.
    func testLondonWarningPulledIntoWakingHours() {
        let ldn = "Europe/London", now = date(ldn, 2026, 12, 2, 10)
        let plan = RetentionPlan.plan(state(now: now, lastPlayed: now), local: cal(ldn))
        let ending = plan.first { $0.kind == .dailyEnding }!
        XCTAssertEqual(local(ending.fireAt, ldn).hour, 21)
        XCTAssertEqual(local(ending.fireAt, ldn).day, 2)
        XCTAssertTrue(ending.title.hasPrefix("8 hours left"), ending.title)
        for n in plan { let h = local(n.fireAt, ldn); XCTAssertTrue(h.hour >= 9 && (h.hour < 21 || (h.hour == 21 && h.minute == 0)), "\(n.kind) at \(h)") }
    }

    /// Today's challenge already played: nothing about today, tomorrow's still planned.
    func testPlayedTodayCancelsToday() {
        let ny = "America/New_York", now = date(ny, 2026, 12, 2, 10)
        let plan = RetentionPlan.plan(state(now: now, lastPlayed: now, daily: [20261202]), local: cal(ny))
        XCTAssertFalse(plan.contains { local($0.fireAt, ny).day == 2 })
        XCTAssertTrue(plan.contains { $0.kind == .dailyLive && local($0.fireAt, ny).day == 3 })
    }

    /// No daily reminders past the day after the last game; come-back lines every few days, one a day at most, ending with goodbye.
    func testComebackCadenceAndStop() {
        let ny = "America/New_York", now = date(ny, 2026, 12, 2, 20)
        let plan = RetentionPlan.plan(state(now: now, lastPlayed: now), local: cal(ny))
        let comeback = plan.filter { $0.kind == .comeback }
        let days = comeback.map { cal(ny).dateComponents([.day], from: cal(ny).startOfDay(for: now), to: cal(ny).startOfDay(for: $0.fireAt)).day! }
        XCTAssertEqual(days, RetentionPlan.comebackDays)
        XCTAssertTrue(comeback.last!.title.contains("stop"))
        XCTAssertFalse(plan.contains { $0.kind != .comeback && $0.fireAt > date(ny, 2026, 12, 4, 0) })
        let perDay = Dictionary(grouping: plan) { cal(ny).startOfDay(for: $0.fireAt) }
        for (day, list) in perDay where day >= date(ny, 2026, 12, 4, 0) { XCTAssertEqual(list.count, 1) }
    }

    /// A player who hasn't done the daily in a week gets only the warning; the live one needs a recent daily.
    func testLapsedDailyOnlyWarning() {
        let ny = "America/New_York", now = date(ny, 2026, 12, 2, 9)
        let plan = RetentionPlan.plan(state(now: now, lastPlayed: now, daily: [20261120]), local: cal(ny))
        XCTAssertFalse(plan.contains { $0.kind == .dailyLive })
        XCTAssertTrue(plan.contains { $0.kind == .dailyEnding })
    }

    /// Switches off: nothing of that kind.
    func testSwitches() {
        let ny = "America/New_York", now = date(ny, 2026, 12, 2, 9)
        var s = state(now: now, lastPlayed: now, daily: [20261201]); s.dailyOn = false
        XCTAssertTrue(RetentionPlan.plan(s, local: cal(ny)).allSatisfy { $0.kind == .comeback })
        s.dailyOn = true; s.comebackOn = false
        XCTAssertTrue(RetentionPlan.plan(s, local: cal(ny)).allSatisfy { $0.kind != .comeback })
    }

    /// Nothing right after the player leaves: at 7 PM Eastern a 6 PM habit can't fire today; the 9 PM warning still can.
    func testNothingRightAfterPlaying() {
        let ny = "America/New_York", now = date(ny, 2026, 12, 2, 19)
        let plan = RetentionPlan.plan(state(now: now, lastPlayed: now), local: cal(ny))
        XCTAssertTrue(plan.allSatisfy { $0.fireAt >= now.addingTimeInterval(3600) })
        XCTAssertEqual(plan.first?.kind, .dailyEnding)
        XCTAssertTrue(plan.count <= 64 - 10, "well under iOS's 64 pending")
    }

    func testStreakAndUsualMinute() {
        let now = date("America/New_York", 2026, 12, 2, 12)
        XCTAssertEqual(RetentionPlan.streak([20261130, 20261201], now: now), 2)
        XCTAssertEqual(RetentionPlan.streak([20261130, 20261201, 20261202], now: now), 3)
        XCTAssertEqual(RetentionPlan.streak([20261129], now: now), 0)
        XCTAssertEqual(RetentionPlan.usualMinute([]), 18 * 60)
        XCTAssertEqual(RetentionPlan.usualMinute([23 * 60, 22 * 60, 23 * 60]), 21 * 60 - 30)
        XCTAssertEqual(RetentionPlan.usualMinute([7 * 60]), 9 * 60)
    }

    // MARK: the review prompt

    private func prompter() -> (ReviewPrompter, () -> Int) {
        let d = UserDefaults(suiteName: "review-\(UUID().uuidString)")!
        let p = ReviewPrompter(defaults: d)
        var shown = 0
        p.present = { shown += 1 }
        p.quiet = { true }
        p.offerNotifications = { false }
        p.sleep = { _ in await Task.yield() }
        p.version = { "1.0.9" }
        return (p, { shown })
    }
    private func settle() async { for _ in 0..<300 { await Task.yield() } }

    /// After a finished game, at most once a week: the same session never twice; a new session inside the week waits; a week later asks.
    func testOnceAWeek() async {
        let (p, shown) = prompter()
        var clock = Date(timeIntervalSince1970: 1_800_000_000)
        p.now = { clock }
        p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 1)
        p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 1, "second game, same session")
        clock += 2 * 86400; p.appBecameActive(away: 2 * 86400); p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 1, "a new session two days later: inside the week")
        clock += 3 * 3600; p.appBecameActive(away: 3 * 3600); p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 1)
        clock += 5 * 86400; p.appBecameActive(away: 5 * 86400); p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 2, "a week after the first")
        p.appBecameActive(away: 60); p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 2, "a minute away is the same session")
        XCTAssertEqual(p.requests, 2)
    }

    /// The notifications card takes the first moment; the review waits for the next game.
    func testNotificationsCardFirst() async {
        let (p, shown) = prompter()
        var offers = 1
        p.offerNotifications = { defer { offers -= 1 }; return offers > 0 }
        p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 0); XCTAssertFalse(p.askedThisSession)
        p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 1)
    }

    /// Waits for a quiet menu (a card or post-game panel up: not yet).
    func testWaitsForQuietMenu() async {
        let (p, shown) = prompter()
        var quiet = false
        p.quiet = { quiet }
        p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 0); XCTAssertTrue(p.pending)
        quiet = true; await settle()
        XCTAssertEqual(shown(), 1); XCTAssertFalse(p.pending)
    }

    /// Rated from Settings for this version: no more prompts.
    func testRatedVersionStops() async {
        let (p, shown) = prompter()
        p.defaults.set("1.0.9", forKey: "review.ratedVersion.v1")
        p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 0)
        p.version = { "1.1.0" }
        p.gameFinished(); await settle()
        XCTAssertEqual(shown(), 1, "a new version asks again")
    }
}
