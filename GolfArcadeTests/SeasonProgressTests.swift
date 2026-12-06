import XCTest
@testable import GolfArcade

/// Seasons, daily quests, streaks and the profile that survives a reinstall (PLAN_Season_Progression_1205.md §9 gates).
@MainActor
final class SeasonProgressTests: XCTestCase {
    private func store(at day: Int = 20261208, dir: URL? = nil, defaults: UserDefaults? = nil) -> ProfileStore {
        let s = ProfileStore(directory: dir ?? FileManager.default.temporaryDirectory.appendingPathComponent("season-\(UUID())"),
                             defaults: defaults ?? UserDefaults(suiteName: "season-\(UUID())")!, cloud: nil, scores: nil)
        s.now = { SeasonDay.date(of: day) }
        s.gameCenterID = { nil }
        return s
    }

    // MARK: levels

    func testFlatLevelsThenStars() {
        XCTAssertEqual(LevelProgress(total: 0).level, 1)
        XCTAssertEqual(LevelProgress(total: 9_999).level, 1)
        XCTAssertEqual(LevelProgress(total: 10_000).level, 2)
        XCTAssertEqual(LevelProgress(total: 989_999).level, 99)
        let max = LevelProgress(total: 990_000)
        XCTAssertEqual(max.level, 100); XCTAssertEqual(max.stars, 0)
        let stars = LevelProgress(total: 1_020_500)
        XCTAssertEqual(stars.level, 100); XCTAssertEqual(stars.stars, 3); XCTAssertEqual(stars.into, 500); XCTAssertEqual(stars.text, "100\u{2605}3")
    }

    // MARK: calendar (Adnan 12-05: Season 0 starts Monday 2026-12-07, end not set)

    func testSeasonZeroStartsMondayAndIsOpenEnded() {
        let s0 = SeasonCalendar.seasons[0]
        XCTAssertEqual(s0.id, 0); XCTAssertEqual(s0.startDay, 20261207); XCTAssertNil(s0.endDay)
        XCTAssertEqual(SeasonDay.weekStart(20261207), 20261207, "Season 0 starts on a Monday")
        XCTAssertEqual(SeasonCalendar.current(at: SeasonDay.date(of: 20261205)).id, 0, "this weekend banks into Season 0")
        XCTAssertEqual(SeasonCalendar.current(at: SeasonDay.date(of: 20270615)).id, 0)
        XCTAssertNil(SeasonCalendar.daysLeft(at: SeasonDay.date(of: 20261210)))
        XCTAssertEqual(s0.xpBoard, "motionsports.s0.xp")
    }

    // MARK: daily quests (Adnan 12-05: the same 3 for everyone)

    func testTheSameThreeForEveryoneOneOfEachTier() {
        XCTAssertEqual(DailyQuests.dealt(on: 20261208).map(\.id), DailyQuests.dealt(on: 20261208).map(\.id), "every phone deals the same three")
        var day = 20261207, changed = 0
        var last: [String] = []
        for _ in 0..<365 {
            let q = DailyQuests.dealt(on: day)
            XCTAssertEqual(q.map(\.tier), [0, 1, 2], "\(day)")
            XCTAssertEqual(Set(q.map(\.id)).count, 3, "\(day)")
            XCTAssertLessThanOrEqual(q.filter { $0.sport == .tennis }.count, 1, "at most one tennis quest (\(day))")
            XCTAssertGreaterThanOrEqual(q.filter { $0.sport != .tennis }.count, 2, "two can be done with no TV (\(day))")
            if q.map(\.id) != last { changed += 1 }
            last = q.map(\.id); day = SeasonDay.adding(1, to: day)
        }
        XCTAssertGreaterThan(changed, 300, "the quests change from day to day")
    }

    func testRerollIsPersonalAndNeverTennis() {
        let day = 20261208
        for old in DailyQuests.dealt(on: day) {
            let new = DailyQuests.replacement(for: old, on: day, excluding: DailyQuests.dealt(on: day).map(\.id))
            XCTAssertNotNil(new); XCTAssertEqual(new?.tier, old.tier); XCTAssertNotEqual(new?.sport, .tennis)
            var state = SeasonState(); state.rerolls[day] = old.id + ">" + new!.id
            XCTAssertTrue(DailyQuests.quests(on: day, state: state).contains { $0.id == new!.id })
            XCTAssertFalse(DailyQuests.quests(on: day, state: SeasonState()).contains { $0.id == new!.id }, "someone else's card is unchanged")
        }
    }

    /// Games that move every quest in the catalog.
    private var everything: [QuestEvent] {
        [.tennis(MatchStats(line: "won=1;aces=8;winners=15;longest=30;perfect=15;setsWon=2;setsLost=0"), won: true),
         .golf(GolfRoundStats(line: "toPar=-3;strokes=24;par=27;holes=9;aces=1;eagles=1;birdies=4;coins=30;bounties=3;bountyHoles=3;rough=4;daily=20261208;course=cliffside")),
         .bowling(BowlingGameStats(line: "score=300;strikes=12;spares=7;opens=0;splits=1;streak=12;players=2;rank=1;venue=rooftop")),
         .golf(GolfRoundStats(line: "toPar=0;strokes=3;par=3;holes=3;aces=0;course=holeinone;holeInOne=2600"))]
    }

    func testFinishingTheDayPaysQuestsStreakAndOneSweep() {
        let s = store(); let p = Progression(store: s)
        var lines: [XPLine] = []
        for _ in 0..<6 {
            for e in everything {
                switch e {
                case .tennis(let m, let w): lines += p.award(player: UUID(), stats: m, won: w, score: "", opponent: "", practice: false, difficulty: 0.5).lines
                case .golf(let g): lines += p.awardGolf(player: UUID(), stats: g, dailyFirst: false, streak: 0).lines
                case .bowling(let b): lines += p.awardBowling(player: UUID(), stats: b).lines
                }
            }
        }
        let st = s.seasonState
        XCTAssertTrue(DailyQuests.allDone(on: 20261208, state: st))
        XCTAssertEqual(lines.filter { $0.title.hasPrefix("Daily: ") && $0.detail == "Done" }.count, 3, "each quest pays once")
        XCTAssertEqual(lines.filter { $0.title == "Daily sweep" }.count, 1)
        XCTAssertEqual(lines.filter { $0.title == "Daily Hole in One" && $0.detail == "Today's challenge" }.count, 1, "the Daily Hole in One pays its daily XP once")
        XCTAssertEqual(lines.filter { $0.title == "First win of the day" }.count, 1)
        XCTAssertEqual(st.total, lines.reduce(0) { $0 + $1.xp })
        XCTAssertEqual(s.profile.streak.days, 1)
        XCTAssertEqual(s.profile.career.bowlingHigh, 300); XCTAssertEqual(s.profile.career.dailyBest, 2600)
    }

    func testYesterdaysUnfinishedQuestCarriesOneDay() {
        var state = SeasonState()
        let yesterday = 20261208, today = 20261209
        let active = DailyQuests.active(on: today, state: state)
        XCTAssertEqual(active.count, 6, "today's three and yesterday's three")
        for q in DailyQuests.quests(on: yesterday, state: state) { state.questsDone.insert(DailyQuests.key(yesterday, q.id)) }
        XCTAssertEqual(DailyQuests.active(on: today, state: state).count, 3)
        XCTAssertTrue(DailyQuests.active(on: SeasonDay.adding(2, to: yesterday), state: SeasonState()).allSatisfy { $0.day != yesterday }, "gone the day after")
    }

    // MARK: streak

    func testStreakEarnsAndUsesFreezes() {
        var s = DailyStreak(); var day = 20261207
        for _ in 0..<7 { XCTAssertTrue(s.mark(day)); day = SeasonDay.adding(1, to: day) }
        XCTAssertEqual(s.days, 7); XCTAssertEqual(s.freezes, 1, "a freeze every 7 days")
        XCTAssertFalse(s.mark(SeasonDay.adding(-1, to: day)), "the same day twice pays once")
        day = SeasonDay.adding(1, to: day)                      // one day missed
        XCTAssertEqual(s.current(on: day), 7, "the freeze holds it")
        s.mark(day); XCTAssertEqual(s.days, 8); XCTAssertEqual(s.freezes, 0)
        s.mark(SeasonDay.adding(3, to: day)); XCTAssertEqual(s.days, 1, "two missed days with no freeze end it"); XCTAssertEqual(s.best, 8)
    }

    // MARK: survives a reinstall

    func testTwoPhonesAddUpAndMergingTwiceDoublesNothing() {
        var a = SeasonProfile(owner: "T:1"), b = SeasonProfile(owner: "T:1")
        a.seasons["S0"] = SeasonState(xpByDevice: ["phoneA": 30_000]); b.seasons["S0"] = SeasonState(xpByDevice: ["phoneB": 12_000])
        let m = SeasonProfile.merged(a, b)
        XCTAssertEqual(m.seasons["S0"]?.total, 42_000)
        XCTAssertEqual(SeasonProfile.merged(m, b).seasons["S0"]?.total, 42_000)
        XCTAssertEqual(SeasonProfile.merged(m, m), m)
    }

    func testGameCenterScoreRestoresAWipedPhone() {
        let s = store()
        s.restore((seasonXP: 255_000, careerXP: 400_000), season: SeasonCalendar.seasons[0])
        XCTAssertEqual(s.level.level, 26)
        XCTAssertEqual(s.profile.career.xp, 400_000)
        s.restore((seasonXP: 255_000, careerXP: 400_000), season: SeasonCalendar.seasons[0])
        XCTAssertEqual(s.seasonState.total, 255_000, "restoring twice adds nothing")
    }

    func testLocalProgressJoinsTheFirstGameCenterPlayerAndSurvivesARelaunch() async {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("season-\(UUID())")
        let d = UserDefaults(suiteName: "season-\(UUID())")!
        let s = store(dir: dir, defaults: d); let p = Progression(store: s)
        let r = p.awardBowling(player: UUID(), stats: BowlingGameStats(line: "score=180;strikes=5;spares=3;opens=2;players=1;rank=1"))
        XCTAssertEqual(s.profile.owner, ProfileStore.localOwner)
        s.gameCenterID = { "T:abc" }
        await s.bindToGameCenter()
        XCTAssertEqual(s.profile.owner, "T:abc"); XCTAssertEqual(s.seasonState.total, r.total)
        let relaunch = store(dir: dir, defaults: d)
        XCTAssertEqual(relaunch.profile.owner, "T:abc"); XCTAssertEqual(relaunch.seasonState.total, r.total)
    }

    func testRestedXPDoublesMatchXPAfterDaysAway() {
        let d = UserDefaults(suiteName: "season-\(UUID())")!
        let s = store(at: 20261208, defaults: d)
        XCTAssertEqual(s.takeRested(matchXP: 2_000), 0, "first game: nothing banked")
        s.now = { SeasonDay.date(of: 20261211) }               // 2 full days away
        XCTAssertEqual(s.restedBank, 2 * SeasonTuning.restedPerDay)
        XCTAssertEqual(s.takeRested(matchXP: 2_000), 2_000)
        XCTAssertEqual(s.restedBank, 2 * SeasonTuning.restedPerDay - 2_000)
    }

    func testFlairUnlocksAndTierCatalog() {
        XCTAssertEqual(FlairTier.forLevel(1).index, 0)
        XCTAssertEqual(FlairTier.forLevel(47).name, "Semi-Pro")
        XCTAssertEqual(FlairTier.forLevel(100).index, 10)
        XCTAssertEqual(FlairBanner.all.count, 20)
        XCTAssertEqual(FlairBanner.canonical("strike"), "strike")

        let s = store()
        s.change { p in
            p.seasons["S0"] = SeasonState(xpByDevice: ["a": 490_000])   // Level 50
            p.streak.best = 30
            p.career.bowlingHigh = 300
        }
        XCTAssertTrue(s.profile.flair.contains("first"))
        XCTAssertTrue(s.profile.flair.contains("strike"))
        XCTAssertTrue(s.profile.flair.contains("fire30"))
        XCTAssertTrue(s.profile.flair.contains("perfect"))
        XCTAssertEqual(s.tierIndex, 5)
    }

    func testProfileStoreRerollOncePerDay() {
        let s = store()
        XCTAssertTrue(s.canRerollToday)
        let dealt = DailyQuests.dealt(on: s.today)
        let swapped = s.rerollQuest(id: dealt[0].id)
        XCTAssertNotNil(swapped)
        XCTAssertFalse(s.canRerollToday)
        XCTAssertNil(s.rerollQuest(id: dealt[1].id), "only one reroll per day")
        XCTAssertTrue(DailyQuests.quests(on: s.today, state: s.seasonState).contains { $0.id == swapped!.id })
    }
}
