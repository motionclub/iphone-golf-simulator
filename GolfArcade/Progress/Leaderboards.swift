import Foundation
import GameKit
import Observation

// LEADERBOARDS (PLAN_Season_Progression_1205.md §6; Adnan 12-05: "a global leaderboard for the daily challenges, as well as friend
// leaderboards and friend record holding"). Every board is a Game Center leaderboard (App Store Connect ids below); this phone
// submits its own stats after each game (ProfileStore.push → ProgressScores.submitStats) and reads boards for the TV's Leaderboards
// screen (MenuHud.Boards.cs): Friends, World or Around me, by tab (Daily · Weekly · Season · All-time · Sport), plus Friend
// Records (who among your friends holds each record) and Rivals (head-to-head, Rivals.swift).

// MARK: the boards

enum ProgressBoards {
    static let careerXP = "motionsports.career.xp"
    static let dailyHoleInOne = DailyHoleInOne.leaderboardID
    static let dailyQuests = "motionsports.daily.quests"
    static let weeklyXP = "motionsports.weekly.xp"
    static let dailyBest = "motionsports.daily.best"
    static let bestStreak = "motionsports.daily.beststreak"
    static let bestLevel = "motionsports.career.bestlevel"
    static let h2hWins = "motionsports.h2h.wins"
    static let tennisWins = "motionsports.tennis.wins"
    static let tennisRally = "motionsports.tennis.longestrally"
    static let tennisAces = "motionsports.tennis.aces"
    static let golfAces = "motionsports.golf.aces"
    static let bowlingHigh = "motionsports.bowling.high"
    static let bowlingStrikes = "motionsports.bowling.strikes"
    static func golfBest(_ course: String) -> String { "motionsports.golf.best.\(course)" }
    /// Boards Game Center starts over by itself (App Store Connect: recurring).
    static let recurring: Set<String> = [dailyHoleInOne, dailyQuests, weeklyXP]
    /// Golf to-par goes up as 1000 + to par (a board's scores are counted from zero; low order in App Store Connect).
    static let golfParOffset = 1000

    /// Everything this phone's player puts on the boards now (board id → score). The season XP board and career XP go up with the
    /// restore backup (GameCenterProgressScores.submit); the Daily Hole in One goes up when it's played (DailyHoleInOne).
    static func values(_ p: SeasonProfile, season: Season, day: Int) -> [String: Int] {
        let s = p.season(season), c = p.career
        var v: [String: Int] = [
            dailyQuests: s.dailyXP[day] ?? 0,
            weeklyXP: s.weekXP(from: SeasonDay.weekStart(day)),
            season.dailyTotalBoard: s.holeInOneTotal,
            dailyBest: c.dailyBest,
            bestStreak: p.streak.best,
            bestLevel: c.bestLevel,
            h2hWins: p.h2hWins,
            tennisWins: c.tennisWins,
            tennisRally: c.tennisLongestRally,
            tennisAces: c.tennisAces,
            golfAces: c.golfAces,
            bowlingHigh: c.bowlingHigh,
            bowlingStrikes: c.bowlingStrikes,
        ]
        for (course, toPar) in c.golfBest { v[golfBest(course)] = golfParOffset + toPar }
        return v.filter { $0.value > 0 }
    }

    enum Format: Sendable { case number, xp, level, toPar, points }

    struct Board: Sendable, Equatable {
        let id: String
        let title: String
        let format: Format
        static func == (a: Board, b: Board) -> Bool { a.id == b.id }
    }

    /// The Leaderboards screen's tabs and their boards, in order.
    static func tabs(season: Season) -> [(id: String, title: String, boards: [Board])] {
        [("daily", "Daily", [Board(id: dailyHoleInOne, title: "Daily Hole in One · today", format: .points),
                             Board(id: dailyQuests, title: "Daily XP · today", format: .xp)]),
         ("weekly", "Weekly", [Board(id: weeklyXP, title: "XP this week", format: .xp)]),
         ("season", "Season", [Board(id: season.xpBoard, title: "\(season.name) XP", format: .xp),
                               Board(id: season.dailyTotalBoard, title: "\(season.name) Daily Hole in One total", format: .points)]),
         ("alltime", "All-time", [Board(id: careerXP, title: "Career XP", format: .xp),
                                  Board(id: bestLevel, title: "Best season level", format: .level),
                                  Board(id: dailyBest, title: "Best Daily Hole in One", format: .points),
                                  Board(id: bestStreak, title: "Longest daily streak", format: .number),
                                  Board(id: h2hWins, title: "Head-to-head wins", format: .number)]),
         ("sport", "Sport", [Board(id: tennisWins, title: "Tennis wins", format: .number),
                             Board(id: tennisRally, title: "Longest tennis rally", format: .number),
                             Board(id: tennisAces, title: "Tennis aces in a match", format: .number)]
                            + GolfCourseChoice.allCases.map { Board(id: golfBest($0.rawValue), title: "Best round · \($0.title)", format: .toPar) }
                            + [Board(id: golfAces, title: "Golf aces", format: .number),
                               Board(id: bowlingHigh, title: "Bowling high game", format: .number),
                               Board(id: bowlingStrikes, title: "Most strikes in a game", format: .number)])]
    }

    /// Friend Records (PLAN §6.2): each record, its board, and this player's own value.
    static func records(_ p: SeasonProfile) -> [(board: Board, mine: Int)] {
        let c = p.career
        return [(Board(id: dailyBest, title: "Best Daily Hole in One", format: .points), c.dailyBest),
                (Board(id: bestStreak, title: "Longest daily streak", format: .number), p.streak.best),
                (Board(id: bestLevel, title: "Highest season level", format: .level), c.bestLevel),
                (Board(id: bowlingHigh, title: "Bowling high game", format: .number), c.bowlingHigh),
                (Board(id: bowlingStrikes, title: "Most strikes in a game", format: .number), c.bowlingStrikes)]
            + GolfCourseChoice.allCases.map { (Board(id: golfBest($0.rawValue), title: "Best round · \($0.title)", format: .toPar),
                                               c.golfBest[$0.rawValue].map { golfParOffset + $0 } ?? 0) }
            + [(Board(id: golfAces, title: "Most golf aces", format: .number), c.golfAces),
               (Board(id: tennisRally, title: "Longest tennis rally", format: .number), c.tennisLongestRally),
               (Board(id: tennisAces, title: "Most tennis aces in a match", format: .number), c.tennisAces),
               (Board(id: h2hWins, title: "Most head-to-head wins", format: .number), p.h2hWins)]
    }

    nonisolated static func text(_ score: Int, _ format: Format) -> String {
        switch format {
        case .number, .points: return score.formatted()
        case .xp: return score.formatted() + " XP"
        case .level:
            let level = score / 1000, stars = score % 1000
            return stars > 0 ? "Lv \(level)\u{2605}\(stars)" : "Lv \(level)"
        case .toPar: return GolfRoundStats.text(toPar: score - golfParOffset)
        }
    }
}

// MARK: reading boards

enum BoardScope: String, CaseIterable, Sendable {
    case friends, world, around
    var title: String { switch self { case .friends: "Friends"; case .world: "World"; case .around: "Around me" } }
}

/// One row of a board.
struct BoardEntry: Equatable, Sendable {
    var rank: Int
    var playerID: String
    var name: String
    var score: Int
    var me: Bool
}

struct BoardPage: Sendable {
    var entries: [BoardEntry]
    var local: BoardEntry?
    var players: Int
}

/// Game Center, behind a protocol so the logic runs in tests.
protocol LeaderboardSource: Sendable {
    func load(_ id: String, scope: BoardScope, size: Int) async throws -> BoardPage
    /// Yesterday's occurrence of a recurring board, friends (and you) only.
    func previousFriends(_ id: String) async throws -> BoardPage
    /// Yesterday's occurrence, world scope: your rank (local) and how many played (players).
    func previousWorld(_ id: String) async throws -> BoardPage
}

extension LeaderboardSource {
    func previousWorld(_ id: String) async throws -> BoardPage { BoardPage(entries: [], local: nil, players: 0) }
}

struct GameCenterLeaderboardSource: LeaderboardSource {
    private func board(_ id: String) async throws -> GKLeaderboard {
        guard GKLocalPlayer.local.isAuthenticated else { throw HoleInOneLeaderboardError.signedOut }
        guard let board = try await GKLeaderboard.loadLeaderboards(IDs: [id]).first else { throw HoleInOneLeaderboardError.missing }
        return board
    }
    private func page(_ board: GKLeaderboard, _ players: GKLeaderboard.PlayerScope, _ range: NSRange) async throws -> BoardPage {
        let me = GKLocalPlayer.local.teamPlayerID
        let (local, entries, total) = try await board.loadEntries(for: players, timeScope: .allTime, range: range)
        func row(_ e: GKLeaderboard.Entry) -> BoardEntry {
            BoardEntry(rank: e.rank, playerID: e.player.teamPlayerID, name: e.player.displayName, score: e.score, me: e.player.teamPlayerID == me)
        }
        return BoardPage(entries: entries.map(row), local: local.map(row), players: total)
    }

    func load(_ id: String, scope: BoardScope, size: Int) async throws -> BoardPage {
        let b = try await board(id)
        switch scope {
        case .friends: return try await page(b, .friendsOnly, NSRange(location: 1, length: max(1, size)))
        case .world: return try await page(b, .global, NSRange(location: 1, length: max(1, size)))
        case .around:
            let first = try await page(b, .global, NSRange(location: 1, length: 1))
            guard let rank = first.local?.rank else { return first }
            let start = max(1, rank - size / 2)
            return try await page(b, .global, NSRange(location: start, length: max(1, size)))
        }
    }

    func previousFriends(_ id: String) async throws -> BoardPage {
        let b = try await board(id)
        let previous: GKLeaderboard? = try await b.loadPreviousOccurrence()
        guard let previous else { return BoardPage(entries: [], local: nil, players: 0) }
        return try await page(previous, .friendsOnly, NSRange(location: 1, length: 100))
    }

    func previousWorld(_ id: String) async throws -> BoardPage {
        let b = try await board(id)
        let previous: GKLeaderboard? = try await b.loadPreviousOccurrence()
        guard let previous else { return BoardPage(entries: [], local: nil, players: 0) }
        return try await page(previous, .global, NSRange(location: 1, length: 1))
    }
}

// MARK: the TV's Leaderboards screen

/// One row as the TV draws it (MenuHud.Boards.cs: BoardsRow): rank/mark, main words, detail, score, plus flair art metadata
/// (level badge tier, banner strip key, rival tag, W/L form pips, crown/trophy indicators).
struct BoardRowOut: Codable, Equatable, Sendable {
    var a: String
    var b: String
    var c: String
    var d: String
    var me: Bool
    var level: Int = 0
    var stars: Int = 0
    var tier: Int = 0
    var banner: String = ""
    var tag: String = ""
    var form: String = ""
    var crown: Bool = false
    var trophy: Bool = false
}

@MainActor @Observable
final class Leaderboards {
    static let shared = Leaderboards(store: .shared, rivals: .shared, source: GameCenterLeaderboardSource())
    static let rows = 10
    static let tabIDs = ["daily", "weekly", "season", "alltime", "sport", "records", "rivals"]

    @ObservationIgnored let store: ProfileStore
    @ObservationIgnored let rivals: Rivals
    @ObservationIgnored var source: LeaderboardSource
    @ObservationIgnored var defaults: UserDefaults = .standard
    /// Called whenever there's something new to draw (HubSession sends it to the TV).
    @ObservationIgnored var changed: @MainActor () -> Void = { HubSession.shared.sendBoards() }

    private(set) var tab = "daily"
    private(set) var scope = BoardScope.friends
    private var boardIndex: [String: Int] = [:]
    private(set) var state = "idle"        // idle, loading, live, signedOut, unavailable
    private(set) var page: BoardPage?
    private(set) var records: [BoardRowOut] = []
    /// New friend records this phone's player just set ("NEW FRIEND RECORD: you took Bowling high game from Sam (224 → 237)").
    private(set) var notices: [String] = []
    private(set) var noticesAt = Date.distantPast
    private var loadID = 0

    init(store: ProfileStore, rivals: Rivals, source: LeaderboardSource) {
        self.store = store; self.rivals = rivals; self.source = source
    }

    var season: Season { store.season }
    var tabs: [(id: String, title: String, boards: [ProgressBoards.Board])] { ProgressBoards.tabs(season: season) }
    var board: ProgressBoards.Board? {
        guard let t = tabs.first(where: { $0.id == tab }), !t.boards.isEmpty else { return nil }
        return t.boards[min(t.boards.count - 1, boardIndex[tab] ?? 0)]
    }

    // MARK: the TV's picks

    /// "menuBoardTab daily", "menuBoardScope", "menuBoardNext", "menuBoardLoad".
    func handle(_ action: String, _ value: String) {
        switch action {
        case "menuBoardTab": if Self.tabIDs.contains(value) { tab = value }
        case "menuBoardScope":
            if let s = BoardScope(rawValue: value) { scope = s }
            else { let all = BoardScope.allCases; scope = all[((all.firstIndex(of: scope) ?? 0) + 1) % all.count] }
        case "menuBoardNext":
            if let t = tabs.first(where: { $0.id == tab }), !t.boards.isEmpty { boardIndex[tab] = ((boardIndex[tab] ?? 0) + 1) % t.boards.count }
        case "menuBoardOpen":
            // "daily|friends": a screen that opens a board (the Daily screen's Friends board)
            let parts = value.split(separator: "|").map(String.init)
            if let t = parts.first, Self.tabIDs.contains(t) { tab = t; boardIndex[t] = 0 }
            if parts.count > 1, let s = BoardScope(rawValue: parts[1]) { scope = s }
        default: break
        }
        Task { await load() }
    }

    func load() async {
        loadID += 1; let id = loadID
        switch tab {
        case "rivals": state = "live"; changed(); return
        case "records":
            state = "loading"; changed()
            await loadRecords()
            guard id == loadID else { return }
            state = "live"
        default:
            guard let board else { return }
            state = "loading"; page = nil; changed()
            do {
                let p = try await source.load(board.id, scope: scope, size: Self.rows)
                guard id == loadID else { return }
                page = p; state = "live"
            } catch HoleInOneLeaderboardError.signedOut {
                guard id == loadID else { return }
                state = "signedOut"
            } catch {
                guard id == loadID else { return }
                NSLog("[Leaderboards] %@ unavailable: %@", board.id, String(describing: error)); state = "unavailable"
            }
        }
        changed()
        if tab == "daily" { await settleDailyH2H() }
    }

    // MARK: friend records (PLAN §6.2)

    private static let holdersKey = "season.records.holders.v1"

    /// Who among your friends holds each record. When you just took one from a friend, it's a notice for the post-game sheets.
    func loadRecords() async {
        var rows: [BoardRowOut] = []
        var holders = (defaults.dictionary(forKey: Self.holdersKey) as? [String: String]) ?? [:]   // board → "playerID|name|score"
        var fresh: [String] = []
        for (board, mine) in ProgressBoards.records(store.profile) {
            var top: BoardEntry?
            do { top = try await source.load(board.id, scope: .friends, size: 1).entries.first } catch { top = nil }
            let holderMe = top.map(\.me) ?? (mine > 0)
            let score = top?.score ?? mine
            let name = top.map { $0.me ? "You" : $0.name } ?? (mine > 0 ? "You" : "\u{2014}")
            let myLv = store.level
            let holderBanner = holderMe ? store.equippedBanner : Self.recordBanner(board.id)
            rows.append(BoardRowOut(a: holderMe && score > 0 ? "\u{2605}" : "", b: board.title, c: name == "You" ? "Held by you" : name == "\u{2014}" ? "Not set yet" : "Held by \(name)",
                                    d: score > 0 ? ProgressBoards.text(score, board.format) : "\u{2014}", me: holderMe && score > 0,
                                    level: holderMe ? myLv.level : 0, stars: holderMe ? myLv.stars : 0, tier: holderMe ? FlairTier.forLevel(myLv.level).index : 0,
                                    banner: score > 0 ? holderBanner : "", trophy: holderMe && score > 0))
            if let top {
                let before = holders[board.id]?.split(separator: "|", omittingEmptySubsequences: false).map(String.init)
                if top.me, let before, before.count == 3, before[0] != top.playerID, !before[0].isEmpty {
                    fresh.append("NEW FRIEND RECORD: you took \(board.title) from \(before[1]) (\(ProgressBoards.text(Int(before[2]) ?? 0, board.format)) \u{2192} \(ProgressBoards.text(top.score, board.format)))")
                }
                holders[board.id] = "\(top.playerID)|\(top.name)|\(top.score)"
            }
        }
        defaults.set(holders, forKey: Self.holdersKey)
        records = rows
        if !fresh.isEmpty { notices = fresh; noticesAt = Date() }
    }

    /// After a game's stats are on the boards: a fresh look at the records, for "NEW FRIEND RECORD" on the post-game sheets.
    func checkRecords() { Task { await loadRecords(); if tab == "records" { changed() } } }

    // MARK: the daily challenge, head to head (PLAN §5.2)

    private static let settledKey = "season.dailyh2h.settled.v1"

    /// Yesterday's Daily Hole in One against every friend who played it too: a win, loss or tie each, once.
    func settleDailyH2H() async {
        let yesterday = SeasonDay.adding(-1, to: store.today)
        guard defaults.integer(forKey: Self.settledKey) < yesterday else { return }
        guard let page = try? await source.previousFriends(ProgressBoards.dailyHoleInOne) else { return }
        defer { defaults.set(yesterday, forKey: Self.settledKey) }
        guard let mine = page.local?.score ?? page.entries.first(where: \.me)?.score else { return }
        let results = Self.dailyResults(mine: mine, friends: page.entries.filter { !$0.me })
        rivals.recordDaily(results, day: yesterday)
        // Match Tickets: Club Favorite (#1 among friends, 10 days) and Daily Top 1% (world)
        let firstAmongFriends = !results.isEmpty && results.allSatisfy { $0.outcome == .win }
        let world = try? await source.previousWorld(ProgressBoards.dailyHoleInOne)
        let top1 = world.flatMap { w in w.local.map { Self.isTopPercent(rank: $0.rank, players: w.players) } } ?? false
        if firstAmongFriends || top1 {
            store.change { p in
                if firstAmongFriends { p.career.friendsFirst.insert(yesterday) }
                if top1 { p.flair.insert("topDaily") }
            }
        }
    }

    /// World top 1 % (a board of fewer than 100 players has no top 1 %).
    nonisolated static func isTopPercent(rank: Int, players: Int) -> Bool {
        players >= 100 && rank >= 1 && Double(rank) <= Double(players) * 0.01
    }

    nonisolated static func dailyResults(mine: Int, friends: [BoardEntry]) -> [H2HResult] {
        friends.filter { !$0.playerID.isEmpty }.map {
            H2HResult(gcID: $0.playerID, name: $0.name, outcome: mine > $0.score ? .win : mine < $0.score ? .loss : .tie)
        }
    }

    // MARK: the post-game line

    /// Head-to-head and new friend records from the game just played, for the post-game sheets.
    var postGameNote: String? {
        let records = Date().timeIntervalSince(noticesAt) < 600 ? notices : []
        let all = (rivals.postGameLine.map { [$0] } ?? []) + records
        return all.isEmpty ? nil : all.joined(separator: "  \u{00B7}  ")
    }

    // MARK: what the TV draws

    func json() -> String {
        struct Tab: Encodable { var id: String; var title: String }
        struct Payload: Encodable {
            var tab: String; var tabs: [Tab]; var scope: String; var scopeText: String; var boardText: String; var boardCount: Int
            var title: String; var sub: String; var note: String; var state: String; var rows: [BoardRowOut]
        }
        var rows: [BoardRowOut] = [], title = "", sub = "", note = ""
        let allTabs = tabs.map { Tab(id: $0.id, title: $0.title) } + [Tab(id: "records", title: "Friend Records"), Tab(id: "rivals", title: "Rivals")]
        let boardCount = tabs.first { $0.id == tab }?.boards.count ?? 0
        switch tab {
        case "records":
            title = "Friend Records"; sub = "Who among your friends holds each record"
            rows = records
            if rows.isEmpty { note = state == "loading" ? "Loading your friends' records\u{2026}" : "No records yet. Play a game!" }
        case "rivals":
            title = "Rivals"; sub = "Head-to-head against everyone you've played"
            rows = rivals.sorted.prefix(Self.rows).map { id, r in
                let t = r.total
                let sports = r.sports.map { s in
                    let st = r.tally(s); return "\(Self.sportTitle(s)) \(st.wins)\u{2013}\(st.losses)"
                }.joined(separator: " \u{00B7} ")
                return BoardRowOut(a: r.streak >= 3 ? "W\(r.streak)" : r.streak <= -3 ? "L\(-r.streak)" : "",
                                   b: r.name + (r.tag.map { "  \u{00B7}  " + $0 } ?? ""), c: sports,
                                   d: "\(t.wins)\u{2013}\(t.losses)" + (t.ties > 0 ? "\u{2013}\(t.ties)" : ""), me: r.tag == "On a heater",
                                   banner: Self.rivalBanner(r), tag: r.tag ?? "", form: r.form.prefix(5).joined())
            }
            if rows.isEmpty { note = "Play a friend (online, nearby or on one TV) to start a head-to-head record." }
        default:
            guard let board else { break }
            title = board.title
            let myLv = store.level, myBanner = store.equippedBanner
            if let p = page {
                rows = p.entries.prefix(Self.rows).map { e in
                    let lv = e.me ? myLv.level : 0
                    let st = e.me ? myLv.stars : 0
                    let bn = e.me ? myBanner : Self.boardBanner(board.id, rank: e.rank)
                    return BoardRowOut(a: "#\(e.rank.formatted())", b: e.me ? "You" : e.name, c: "", d: ProgressBoards.text(e.score, board.format), me: e.me,
                                       level: lv, stars: st, tier: lv > 0 ? FlairTier.forLevel(lv).index : 0, banner: bn, crown: e.rank == 1)
                }
                // you, pinned at the bottom when you're below the rows shown
                if let me = p.local, !rows.contains(where: \.me) {
                    if rows.count >= Self.rows { rows.removeLast() }
                    rows.append(BoardRowOut(a: "#\(me.rank.formatted())", b: "You", c: "", d: ProgressBoards.text(me.score, board.format), me: true,
                                            level: myLv.level, stars: myLv.stars, tier: FlairTier.forLevel(myLv.level).index, banner: myBanner, crown: me.rank == 1))
                }
                if let me = p.local, scope != .friends, p.players > 0 {
                    sub = "#\(me.rank.formatted()) of \(p.players.formatted())  \u{00B7}  Top \(DailyHoleInOne.top(rank: me.rank, players: p.players))%"
                } else if scope == .friends {
                    sub = "\(p.entries.count) friend\(p.entries.count == 1 ? "" : "s") on this board"
                }
                if rows.isEmpty { note = scope == .friends ? "None of your friends are on this board yet." : "No scores yet. Be the first!" }
            } else {
                switch state {
                case "signedOut": note = "Sign in to Game Center to see the leaderboards."
                case "unavailable": note = "This leaderboard isn't reachable right now."
                default: note = "Loading\u{2026}"
                }
            }
        }
        let p = Payload(tab: tab, tabs: allTabs, scope: scope.rawValue, scopeText: scope.title, boardText: board?.title ?? "", boardCount: boardCount,
                        title: title, sub: sub, note: note, state: state, rows: rows)
        guard let data = try? JSONEncoder().encode(p), let text = String(data: data, encoding: .utf8) else { return "{}" }
        return text
    }

    nonisolated static func sportTitle(_ s: String) -> String {
        switch s { case "tennis": "Tennis"; case "golf": "Golf"; case "bowling": "Bowling"; case "daily": "Daily"; default: s.capitalized }
    }

    nonisolated static func recordBanner(_ boardID: String) -> String {
        if boardID.contains("bowling") { return "perfect" }
        if boardID.contains("golf") { return "fairway" }
        if boardID.contains("tennis") { return "first" }
        if boardID.contains("streak") { return "fire30" }
        if boardID.contains("h2h") { return "rival" }
        if boardID.contains("daily") { return "ace" }
        return "champion"
    }

    nonisolated static func boardBanner(_ boardID: String, rank: Int) -> String {
        if rank == 1 { return "champion" }
        if boardID.contains("daily") { return rank <= 3 ? "ace" : "night" }
        if boardID.contains("bowling") { return "strike" }
        if boardID.contains("golf") { return "fairway" }
        if boardID.contains("tennis") { return "first" }
        return rank <= 3 ? "topDaily" : "night"
    }

    nonisolated static func rivalBanner(_ r: Rival) -> String {
        if r.tag == "On a heater" { return "fire7" }
        if r.tag == "Nemesis" { return "fire30" }
        if r.tag == "Rival" { return "rival" }
        switch r.lastSport {
        case "golf", "daily": return "fairway"
        case "bowling": return "strike"
        default: return "night"
        }
    }
}
