import Foundation
import SwiftUI

/// Tennis match lengths (12-04, Adnan: "for tennis we are going to best of 3 games instead of a full set, and local play and tournaments
/// can customize this stuff but online play is only bo3 games"). Online is always `.bestOfThreeGames`; local play and tournaments pick.
enum TennisMatchLength: Int, Codable, CaseIterable, Sendable {
    /// First to 2 games (sets 1, games 2): the online length.
    case bestOfThreeGames
    /// First to 3 games (the old "3 games").
    case threeGames
    /// A set to 6 (tiebreak at 6-6).
    case oneSet
    /// Best of 3 sets.
    case bestOfThreeSets
    static let online: TennisMatchLength = .bestOfThreeGames
    var title: String {
        switch self { case .bestOfThreeGames: "Best of 3 games"; case .threeGames: "First to 3 games"; case .oneSet: "1 set"; case .bestOfThreeSets: "Best of 3 sets" }
    }
    /// Unity's TennisMatch: sets to win, and games a set (a short set, under 6, is first to that many games).
    var sets: Int { self == .bestOfThreeSets ? 2 : 1 }
    var games: Int { switch self { case .bestOfThreeGames: 2; case .threeGames: 3; case .oneSet, .bestOfThreeSets: 6 } }
}

/// A single-elimination tennis tournament of 4, 8 or 16 (12-04, Adnan: "you can set up tournaments up to 16 ppl, see how smash bros does
/// this"). Smash-style: an entrants list, random seeding into a standard bracket (1 v 16, 8 v 9, ...), byes for the top seeds when
/// the bracket is not full and no CPUs fill it, and the bracket as data for the view. Every match is a normal 1v1 tennis match through
/// the usual launch paths; CPU-vs-CPU matches are played out at once (simulated).
struct TennisTournament: Codable, Equatable, Sendable {
    enum Venue: String, Codable, Sendable {
        /// On this phone/TV: people and CPUs (CPUs fill the empty places).
        case local
        /// A friends' party (Game Center or the hub): people only (tennis has no online bots), byes fill the bracket.
        case friends
        /// Online lobby: as friends.
        case online
        var allowsCPU: Bool { self == .local }
        /// Online and friends' matches are always best of 3 games.
        var fixedLength: TennisMatchLength? { self == .local ? nil : .online }
    }
    struct Entrant: Codable, Hashable, Sendable, Identifiable {
        /// A person: their lobby participant id (friends/online) or any id unique in the tournament (local). A CPU: "cpu-<n>".
        var id: String
        var name: String
        var cpu = false
        /// A CPU's rival (TennisCampaign.draw index: the face and style) and difficulty (TennisMenu.trainingLevels index).
        var cpuRound: Int? = nil
        var cpuLevel: Int? = nil
        /// Its seed in the bracket (1 = top), set at create.
        var seed = 0
    }
    struct Match: Codable, Equatable, Sendable, Identifiable {
        var id: Int
        var round: Int
        var slot: Int
        var a: String?
        var b: String?
        /// The winner's entrant id once played (a bye: the one who was there).
        var winner: String?
        var score: String?
        /// Decided without a match: a bye, or two CPUs simulated.
        var bye = false
        var simulated = false
        var done: Bool { winner != nil }
        /// Neither side can still arrive (an empty first-round place, or a match whose feeders were both empty).
        var empty = false
    }
    enum Failure: Error, Equatable { case badSize, tooMany, tooFew, duplicateID }
    enum Launch: Equatable {
        /// A person against a CPU on this phone: TennisMenu.begin(launch).
        case vsCPU(MenuLaunch, player: String, cpu: String)
        /// Two people in the lobby (friends/online): TennisTournamentPlay.launchPartyMatch(...).
        case party(a: String, b: String)
        /// Two people on this phone/TV (local): the local two-player tennis path.
        case localPair(a: String, b: String)
    }

    static let sizes = [4, 8, 16]
    var id = UUID().uuidString
    var size: Int
    var venue: Venue
    var length: TennisMatchLength
    var entrants: [Entrant]
    var rounds: [[Match]]
    var seedValue: UInt64

    /// A new bracket. `entrants`: the people (and any CPUs picked) in sign-up order; with `fillCPU` (local only) CPUs take the empty
    /// places, otherwise the top seeds get byes. Seeding is random (from `seed`).
    @MainActor static func create(size: Int, entrants: [Entrant], venue: Venue = .local, length: TennisMatchLength = .bestOfThreeGames,
                       fillCPU: Bool = true, seed: UInt64? = nil) throws -> TennisTournament {
        guard sizes.contains(size) else { throw Failure.badSize }
        guard entrants.count <= size else { throw Failure.tooMany }
        guard Set(entrants.map(\.id)).count == entrants.count else { throw Failure.duplicateID }
        let people = entrants.filter { !$0.cpu }
        guard !people.isEmpty, entrants.count >= 2 || venue.allowsCPU && fillCPU else { throw Failure.tooFew }
        var rng = SplitMix(seed ?? UInt64.random(in: 1...UInt64.max))
        var field = venue.allowsCPU ? entrants : people
        if venue.allowsCPU && fillCPU {
            var n = 0
            while field.count < size { field.append(cpu(n, avoiding: field)); n += 1 }
        }
        guard field.count >= 2 else { throw Failure.tooFew }
        // random seeding
        field = field.shuffled(using: &rng)
        for i in field.indices { field[i].seed = i + 1 }
        // first round: standard bracket order, seed s meets seed size+1-s; a missing seed is a bye
        let order = bracketOrder(size)
        var first: [Match] = []
        for slot in 0..<(size / 2) {
            func at(_ seed: Int) -> String? { seed <= field.count ? field[seed - 1].id : nil }
            first.append(Match(id: slot, round: 0, slot: slot, a: at(order[2 * slot]), b: at(order[2 * slot + 1])))
        }
        var rounds = [first]
        var nextID = first.count
        var count = size / 4
        while count >= 1 {
            rounds.append((0..<count).map { slot in defer { nextID += 1 }; return Match(id: nextID, round: rounds.count, slot: slot) })
            count /= 2
        }
        var t = TennisTournament(size: size, venue: venue, length: venue.fixedLength ?? length, entrants: field, rounds: rounds, seedValue: rng.next())
        t.settle()
        return t
    }

    /// Seeds in bracket order (size 8: 1 8 4 5 2 7 3 6), so the top seeds meet last.
    static func bracketOrder(_ size: Int) -> [Int] {
        var order = [1]
        while order.count < size {
            let n = order.count * 2
            order = order.flatMap { [$0, n + 1 - $0] }
        }
        return order
    }
    /// A CPU entrant: TennisCampaign's rivals in turn, a mix of difficulties.
    @MainActor static func cpu(_ n: Int, avoiding taken: [Entrant] = []) -> Entrant {
        let draw = TennisCampaign.draw
        let names = Set(taken.map(\.name))
        let round = n % max(1, draw.count)
        var name = draw.isEmpty ? "CPU \(n + 1)" : draw[round].name
        if names.contains(name) { name += " \(n / max(1, draw.count) + 2)" }
        return Entrant(id: "cpu-\(n)", name: name, cpu: true, cpuRound: round, cpuLevel: [1, 0, 2, 1][n % 4])
    }

    // MARK: the bracket as data

    var roundTitles: [String] {
        rounds.indices.map { r in
            switch rounds.count - r { case 1: "Final"; case 2: "Semifinals"; case 3: "Quarterfinals"; default: "Round of \(rounds[r].count * 2)" }
        }
    }
    func entrant(_ id: String?) -> Entrant? { id.flatMap { id in entrants.first { $0.id == id } } }
    var matches: [Match] { rounds.flatMap { $0 } }
    var champion: Entrant? { entrant(rounds.last?.first?.winner) }
    var isComplete: Bool { champion != nil }
    /// The next match to play: the first undecided one with both players known (people in it: CPU-vs-CPU are already simulated).
    var nextMatch: Match? { matches.first { !$0.done && !$0.empty && $0.a != nil && $0.b != nil } }
    /// Where each person stands: still in, or knocked out in which round.
    func isOut(_ id: String) -> Bool { matches.contains { $0.done && ($0.a == id || $0.b == id) && $0.winner != id } }

    /// What to launch for `nextMatch`.
    @MainActor var nextLaunch: Launch? {
        guard let m = nextMatch, let a = entrant(m.a), let b = entrant(m.b) else { return nil }
        if a.cpu != b.cpu {
            let (person, cpu) = a.cpu ? (b, a) : (a, b)
            var launch = MenuLaunch(mode: .exhibition, round: cpu.cpuRound ?? 0)
            let levels = TennisMenu.trainingLevels
            launch.difficulty = levels[min(max(0, cpu.cpuLevel ?? 1), levels.count - 1)].difficulty
            launch.sets = length.sets; launch.games = length.games
            return .vsCPU(launch, player: person.id, cpu: cpu.id)
        }
        return venue == .local ? .localPair(a: a.id, b: b.id) : .party(a: a.id, b: b.id)
    }

    // MARK: results

    /// A match is over: its winner (an entrant in it) and the score. Moves the winner on, simulates any CPU-vs-CPU matches that follow.
    mutating func report(matchID: Int, winnerID: String, score: String) {
        guard let (r, s) = locate(matchID), !rounds[r][s].done, rounds[r][s].a == winnerID || rounds[r][s].b == winnerID else { return }
        rounds[r][s].winner = winnerID; rounds[r][s].score = score
        settle()
    }
    /// A local person-vs-CPU match came back (TennisMenu's MatchResult): `won` is the person's.
    mutating func reportLocal(won: Bool, score: String) {
        guard let m = nextMatch, let a = entrant(m.a), let b = entrant(m.b), a.cpu != b.cpu else { return }
        let person = a.cpu ? b : a, cpu = a.cpu ? a : b
        report(matchID: m.id, winnerID: won ? person.id : cpu.id, score: score)
    }

    private func locate(_ id: Int) -> (Int, Int)? {
        for r in rounds.indices { if let s = rounds[r].firstIndex(where: { $0.id == id }) { return (r, s) } }
        return nil
    }
    /// Winners into the next round, byes through, empty places marked, CPU-vs-CPU played out; repeated until nothing changes.
    private mutating func settle() {
        var changed = true
        var rng = SplitMix(seedValue &+ UInt64(matches.filter(\.done).count))
        while changed {
            changed = false
            for r in rounds.indices {
                for s in rounds[r].indices {
                    var m = rounds[r][s]
                    if r > 0 {
                        let feedA = rounds[r - 1][2 * s], feedB = rounds[r - 1][2 * s + 1]
                        if m.a == nil, let w = feedA.winner { m.a = w }
                        if m.b == nil, let w = feedB.winner { m.b = w }
                        m.empty = feedA.empty && feedB.empty
                        // one feeder empty: the other's winner has a bye
                        if !m.done, feedA.empty != feedB.empty, let only = m.a ?? m.b { m.winner = only; m.bye = true }
                    } else if !m.done {
                        if m.a == nil && m.b == nil { m.empty = true }
                        else if m.a == nil || m.b == nil { m.winner = m.a ?? m.b; m.bye = true }
                    }
                    if !m.done, !m.empty, let a = entrant(m.a), let b = entrant(m.b), a.cpu, b.cpu {
                        let (w, score) = Self.simulate(a, b, length: length, rng: &rng)
                        m.winner = w.id; m.score = score; m.simulated = true
                    }
                    if m != rounds[r][s] { rounds[r][s] = m; changed = true }
                }
            }
        }
    }
    /// Two CPUs: the tougher one is likelier to win (60/40 a level apart), a believable score at the tournament's length.
    static func simulate(_ a: Entrant, _ b: Entrant, length: TennisMatchLength, rng: inout SplitMix) -> (Entrant, String) {
        let edge = Double((a.cpuLevel ?? 1) - (b.cpuLevel ?? 1)) * 0.1
        let aWins = Double(rng.next() % 10_000) / 10_000 < 0.5 + edge
        let loserGames = Int(rng.next() % UInt64(max(1, length.games)))
        let sets = length.sets
        let score = sets > 1 ? "\(sets)–\(Int(rng.next() % UInt64(sets)))" : "\(length.games)–\(min(loserGames, length.games - 1))"
        return (aWins ? a : b, score)
    }
}

/// A small seeded generator (the bracket's draw and CPU results are repeatable from the tournament's seed).
struct SplitMix: RandomNumberGenerator, Sendable {
    private var state: UInt64
    init(_ seed: UInt64) { state = seed }
    mutating func next() -> UInt64 {
        state &+= 0x9E37_79B9_7F4A_7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
        z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
        return z ^ (z >> 31)
    }
}

/// The tournament being played, kept between launches (UserDefaults), and the glue to the usual launch paths.
@MainActor
final class TennisTournamentPlay: ObservableObject {
    static let shared = TennisTournamentPlay()
    static let storeKey = "tennis.tournament.v1"
    @Published private(set) var current: TennisTournament?
    /// The party match running now (friends/online): its tournament match and who sat in seat 0 / 1.
    private(set) var partyMatch: (id: Int, a: String, b: String)?
    /// 12-04: `partyMatch` is a local two-phones-one-TV match: `a` is this phone's player and `b` the friend, whichever seat each has.
    private(set) var pairLocal = false
    /// 12-04: a tournament match just ended (win or loss): the bracket shows once the menu is back (TennisBracketOverlay.matchEnded).
    var bracketDue = false
    private let defaults: UserDefaults

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        current = Self.load(defaults)
        MultiplayerService.shared.resultListeners["tennisTournament"] = { [weak self] payload in self?.partyResult(payload) }
    }
    static func load(_ defaults: UserDefaults = .standard) -> TennisTournament? {
        defaults.data(forKey: storeKey).flatMap { try? JSONDecoder().decode(TennisTournament.self, from: $0) }
    }
    private func save() {
        if let current, let data = try? JSONEncoder().encode(current) { defaults.set(data, forKey: Self.storeKey) } else { defaults.removeObject(forKey: Self.storeKey) }
    }

    /// Starts (and saves) a tournament: CPU-vs-CPU matches are already settled.
    func begin(_ t: TennisTournament) { current = t; partyMatch = nil; pairLocal = false; bracketDue = false; save() }
    func abandon() { current = nil; partyMatch = nil; pairLocal = false; bracketDue = false; save() }
    /// Another game was picked from the menu: a two-phone tournament match that never started is not waiting any more (an ordinary
    /// nearby match played next must not count for the draw).
    func disarmPair() { if pairLocal { partyMatch = nil; pairLocal = false } }
    func nextLaunch() -> TennisTournament.Launch? { current?.nextLaunch }

    /// Friends/online: seat the two for the next match (everyone else watches) and start the party's ready check.
    func launchPartyMatch() throws {
        guard let m = current?.nextMatch, let a = m.a, let b = m.b else { return }
        try MultiplayerService.shared.seatTournamentMatch(a, b)
        partyMatch = (m.id, a, b); pairLocal = false
    }
    /// Local, two people on one TV (`.localPair`): the two-phones-one-TV nearby tennis lobby (TennisMenu "partyLocalTennis") at the
    /// tournament's length. This phone hosts in seat 0 (`a`), the friend's phone joins in seat 1 (`b`); the result comes back like a
    /// party match's (`partyResult`). The nearby lobby takes 1, 3 or 6 games: best of 3 games is played as first to 3.
    /// 12-04 fix: the lobby itself is the menu's own nearby tennis bench (HubSession.useNearbyBench: its panel, Cancel, the friend's
    /// Join banner), opened by the caller. This only remembers which match it is for and who is who: this phone's player is "me",
    /// on whichever side of the bracket; the result is read by this phone's seat (`partyResult`), so it is right whoever hosts.
    func launchLocalPair() {
        guard let t = current, let m = t.nextMatch, case let .localPair(a, b)? = t.nextLaunch else { return }
        let mine = b == "me" ? b : a, friend = mine == a ? b : a
        partyMatch = (m.id, mine, friend); pairLocal = true
        let service = MultiplayerService.shared
        if service.nearbyPhones, service.isOwner, service.lobby?.phase == .lobby, service.lobby?.sport == .tennis {
            try? service.configure(.tennis, venue: service.lobby?.venue, sets: t.length.sets, games: t.length.games == 2 ? 3 : t.length.games)
        }
    }
    /// A local match's result (TennisMenu's MatchResult, for the person-vs-CPU match that was launched).
    func record(_ result: MatchResult) {
        guard current != nil else { return }
        current?.reportLocal(won: result.won, score: result.score); bracketDue = true; save()
    }
    /// A local two-person match: who won.
    func recordLocalPair(winnerID: String, score: String) {
        guard let m = current?.nextMatch else { return }
        current?.report(matchID: m.id, winnerID: winnerID, score: score); save()
    }
    /// A party match's result from Unity (winner = seat 0 or 1).
    private func partyResult(_ payload: String) {
        guard let pm = partyMatch, let data = payload.data(using: .utf8),
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any], (json["sport"] as? String ?? "tennis") == "tennis",
              let winner = json["winner"] as? Int, winner == 0 || winner == 1 else { return }
        var winnerID = winner == 0 ? pm.a : pm.b
        if pairLocal {
            // two phones, one TV: only the nearby singles match this was set up for, and by this phone's own seat (it may host or join)
            let service = MultiplayerService.shared, seat = service.localSeat
            guard service.nearbyPhones, let lobby = service.lobby, lobby.doubles != true, seat == 0 || seat == 1 else { return }
            winnerID = Self.pairWinner(winnerSeat: winner, localSeat: seat, mine: pm.a, friend: pm.b)
            // the friend's own name in the draw from now on (it was "Player 2")
            if let friend = lobby.participants.first(where: { $0.id != service.localID && !$0.isGuest && $0.seat >= 0 }),
               let i = current?.entrants.firstIndex(where: { $0.id == pm.b }) {
                let name = String(lobby.displayName(of: friend).prefix(20))
                if !name.isEmpty, current?.entrants.contains(where: { $0.name == name }) == false { current?.entrants[i].name = name }
            }
        }
        current?.report(matchID: pm.id, winnerID: winnerID, score: json["score"] as? String ?? "")
        partyMatch = nil; pairLocal = false; bracketDue = true; save()
    }
    /// Two phones, one TV: the winning seat as an entrant: this phone's player when it is this phone's seat, the friend otherwise.
    nonisolated static func pairWinner(winnerSeat: Int, localSeat: Int, mine: String, friend: String) -> String { winnerSeat == localSeat ? mine : friend }
}

/// The bracket, drawn: a column per round, a box per match (winner bold, the score, BYE / CPU marks), the champion at the end.
struct TennisBracketView: View {
    let tournament: TennisTournament
    var highlight: String? = nil
    init(_ tournament: TennisTournament, highlight: String? = nil) { self.tournament = tournament; self.highlight = highlight }

    var body: some View {
        let rows = tournament.rounds.first?.count ?? 1
        let boxH: CGFloat = 54, gap: CGFloat = 10
        let height = CGFloat(rows) * (boxH + gap)
        HStack(alignment: .top, spacing: 18) {
            ForEach(Array(tournament.rounds.enumerated()), id: \.offset) { r, round in
                VStack(spacing: 6) {
                    Text(tournament.roundTitles[r].uppercased()).font(.system(size: 13, weight: .heavy)).foregroundStyle(.white.opacity(0.7))
                    VStack(spacing: 0) {
                        ForEach(round) { m in
                            box(m).frame(height: boxH).frame(maxHeight: .infinity)
                        }
                    }.frame(height: height)
                }.frame(width: 190)
            }
            VStack(spacing: 8) {
                Text("CHAMPION").font(.system(size: 13, weight: .heavy)).foregroundStyle(.white.opacity(0.7))
                Spacer()
                Text(tournament.champion?.name ?? "?").font(.system(size: 22, weight: .black)).foregroundStyle(Color(red: 1, green: 0.82, blue: 0.2))
                Image(systemName: "trophy.fill").font(.system(size: 34)).foregroundStyle(Color(red: 1, green: 0.82, blue: 0.2))
                Spacer()
            }.frame(width: 150, height: height + 20)
        }
        .padding(20)
        .background(LinearGradient(colors: [Color(red: 0.07, green: 0.16, blue: 0.33), Color(red: 0.03, green: 0.08, blue: 0.2)], startPoint: .top, endPoint: .bottom))
    }

    private func box(_ m: TennisTournament.Match) -> some View {
        let next = tournament.nextMatch?.id == m.id
        return VStack(spacing: 2) {
            line(m.a, m)
            line(m.b, m)
        }
        .padding(.horizontal, 8).padding(.vertical, 4)
        .background(RoundedRectangle(cornerRadius: 8).fill(m.empty ? Color.white.opacity(0.04) : Color.white.opacity(0.12)))
        .overlay(RoundedRectangle(cornerRadius: 8).stroke(next ? Color(red: 1, green: 0.82, blue: 0.2) : .clear, lineWidth: 2))
    }
    private func line(_ id: String?, _ m: TennisTournament.Match) -> some View {
        let e = tournament.entrant(id)
        let won = id != nil && m.winner == id
        return HStack(spacing: 4) {
            Text(e.map { "\($0.seed)" } ?? "").font(.system(size: 10, weight: .bold)).foregroundStyle(.white.opacity(0.5)).frame(width: 16, alignment: .trailing)
            Text(e?.name ?? (m.round == 0 || m.bye ? "BYE" : "—")).font(.system(size: 14, weight: won ? .heavy : .regular))
                .foregroundStyle(id != nil && id == highlight ? Color(red: 0.45, green: 0.85, blue: 1) : won ? .white : .white.opacity(m.done ? 0.45 : 0.85))
                .lineLimit(1)
            if e?.cpu == true { Text("CPU").font(.system(size: 9, weight: .bold)).foregroundStyle(.white.opacity(0.45)) }
            Spacer(minLength: 0)
            if won, let score = m.score { Text(score).font(.system(size: 11, weight: .bold)).foregroundStyle(.white.opacity(0.8)) }
        }
    }
}
