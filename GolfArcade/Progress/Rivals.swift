import Foundation
import GameKit
import Observation

// HEAD-TO-HEAD (PLAN_Season_Progression_1205.md §5; Adnan 12-05: "h2h tracking permanently", "h2h tracking for daily challenges").
// Every finished match between Game Center players counts, in every mode (online, a friends' party, nearby phones, a shared TV):
// each phone writes its own side into its profile's rivals (SeasonProfile.rivals), which lives in iCloud with the rest of the
// profile. Bots, pass-the-phone guests, cast screens and spectators never count. In a party game of several players each pair gets a
// result by finish order ("beat 3" is 3 wins). The daily challenge is settled the next day against every friend who played it
// (Leaderboards.settleDailyH2H).
//
// The one hook for all three sports is the network "result" packet every phone receives at the end of a match
// (MultiplayerService.resultListeners): its winner is a lobby seat, and golf adds every player's total. Each phone tells the others
// its Game Center id in its hello (MultiplayerParticipant.gcID), because the transports' own ids differ (a launch UUID nearby, the
// gamePlayerID online, the teamPlayerID in a party).

/// One opponent's result from a finished match.
struct H2HResult: Equatable, Sendable {
    var gcID: String
    var name: String
    var outcome: H2HOutcome
    /// Their season level when the match was played (0 = unknown).
    var level = 0
}

@MainActor @Observable
final class Rivals {
    static let shared = Rivals(store: .shared)

    @ObservationIgnored let store: ProfileStore
    /// What the last match did to head-to-head ("You now lead Sam 8–4"), for the post-game sheets; with when it was set.
    private(set) var lastLines: [String] = []
    private(set) var lastAt = Date.distantPast
    /// Seams for tests.
    @ObservationIgnored var now: () -> Date = { Date() }

    init(store: ProfileStore) { self.store = store }

    /// Listens for every match's result (once, from Progression.shared).
    func install(_ service: MultiplayerService = .shared) {
        service.resultListeners["rivals"] = { [weak self] payload in
            guard let self else { return }
            let config = service.matchConfiguration
            let people = config?.participants ?? service.lobby?.participants ?? []
            let doubles = config?.doubles ?? service.lobby?.doubles ?? false
            let matchID = config?.matchID ?? service.lobby?.matchID ?? ""
            let results = Self.results(payload: payload, participants: people, localID: service.localID,
                                       myGC: GKLocalPlayer.local.isAuthenticated ? GKLocalPlayer.local.teamPlayerID : nil, doubles: doubles)
            self.record(results, sport: Self.sport(payload), matchID: matchID)
        }
    }

    /// The post-game line, while it is fresh (the sheets of the match that made it).
    var postGameLine: String? {
        guard !lastLines.isEmpty, now().timeIntervalSince(lastAt) < 600 else { return nil }
        return lastLines.joined(separator: "  \u{00B7}  ")
    }

    // MARK: working out who beat whom

    nonisolated static func sport(_ payload: String) -> String {
        guard let data = payload.data(using: .utf8), let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return "tennis" }
        return json["sport"] as? String ?? "tennis"
    }

    /// This phone's result against each other Game Center player in the match, from the network result packet.
    nonisolated static func results(payload: String, participants: [MultiplayerParticipant], localID: String, myGC: String?, doubles: Bool) -> [H2HResult] {
        guard let myGC, !myGC.isEmpty, let data = payload.data(using: .utf8),
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              (json["reason"] as? String ?? "complete") == "complete",
              let me = participants.first(where: { $0.id == localID }), me.seat >= 0, !me.isCastScreen else { return [] }
        let sport = json["sport"] as? String ?? "tennis"
        let winner = json["winner"] as? Int ?? -1
        let others = participants.filter {
            $0.id != localID && $0.seat >= 0 && !$0.isGuest && !$0.isBot && !$0.isCastScreen
                && !($0.gcID ?? "").isEmpty && $0.gcID != myGC
        }
        var out: [H2HResult] = []
        for o in others {
            let outcome: H2HOutcome?
            switch sport {
            case "golf":
                // lower total wins; a player who didn't finish loses to one who did
                let golfers = (json["golfers"] as? [[String: Any]]) ?? []
                func line(_ seat: Int) -> (total: Int, dnf: Bool)? {
                    guard let g = golfers.first(where: { $0["seat"] as? Int == seat }) else { return nil }
                    return (g["total"] as? Int ?? 0, g["dnf"] as? Bool ?? false)
                }
                if let a = line(me.seat), let b = line(o.seat) {
                    if a.dnf && b.dnf { outcome = nil }
                    else if a.dnf { outcome = .loss } else if b.dnf { outcome = .win }
                    else { outcome = a.total < b.total ? .win : a.total > b.total ? .loss : .tie }
                } else {
                    outcome = winner == me.seat ? .win : winner == o.seat ? .loss : nil
                }
            case "bowling":
                // the packet names the winner only: the winner beat everyone, nobody else's pair is known
                outcome = winner == me.seat ? .win : winner == o.seat ? .loss : nil
            default:
                // tennis: sides are seat % 2 (singles seats are 0 and 1); a teammate isn't an opponent
                guard winner >= 0 else { outcome = nil; break }
                if o.seat % 2 == me.seat % 2 { outcome = nil; break }
                outcome = me.seat % 2 == winner % 2 ? .win : .loss
            }
            if let outcome { out.append(H2HResult(gcID: o.gcID!, name: o.name, outcome: outcome, level: o.level ?? 0)) }
        }
        _ = doubles
        return out
    }

    // MARK: writing it down

    /// Count a match's results (each opponent once per match, however often the result is heard).
    func record(_ results: [H2HResult], sport: String, matchID: String) {
        guard !results.isEmpty else { return }
        let day = store.today, device = store.deviceID
        let myLevel = store.level.level
        let match = matchID.isEmpty ? "\(sport)-\(Int(now().timeIntervalSince1970 / 60))" : matchID
        let lines: [String] = store.change { p in
            var lines: [String] = []
            for r in results {
                let key = match + ":" + r.gcID
                guard !p.h2hSeen.contains(key) else { continue }
                p.h2hSeen = Array((p.h2hSeen + [key]).suffix(Rival.seenKept))
                var rival = p.rivals[r.gcID] ?? Rival()
                rival.add(r.outcome, sport: sport, device: device, day: day, name: r.name)
                p.rivals[r.gcID] = rival
                lines.append(Self.after(rival))
                // Giant Slayer ticket
                if r.outcome == .win && r.level >= myLevel + 30 { p.flair.insert("slayer") }
            }
            return lines
        }
        if !lines.isEmpty { lastLines = lines; lastAt = now() }
        Analytics.track("h2h_recorded", ["sport": sport, "opponents": String(results.count)])
    }

    /// The daily challenge against a friend (Leaderboards.settleDailyH2H): counted once a day per friend.
    func recordDaily(_ results: [H2HResult], day: Int) {
        guard !results.isEmpty else { return }
        let device = store.deviceID
        store.change { p in
            for r in results {
                let key = "daily-\(day):" + r.gcID
                guard !p.h2hSeen.contains(key) else { continue }
                p.h2hSeen = Array((p.h2hSeen + [key]).suffix(Rival.seenKept))
                var rival = p.rivals[r.gcID] ?? Rival()
                rival.add(r.outcome, sport: "daily", device: device, day: day, name: r.name)
                p.rivals[r.gcID] = rival
            }
        }
    }

    /// "You now lead Sam 8–4", "Sam leads 7–4", "All square with Sam 3–3".
    nonisolated static func after(_ r: Rival) -> String {
        let t = r.total
        if t.wins > t.losses { return "You now lead \(r.name) \(t.wins)\u{2013}\(t.losses)" }
        return r.line()
    }

    /// The rivals, most games first.
    var sorted: [(id: String, rival: Rival)] {
        store.profile.rivals.map { (id: $0.key, rival: $0.value) }
            .sorted { $0.rival.total.games != $1.rival.total.games ? $0.rival.total.games > $1.rival.total.games : $0.rival.lastDay > $1.rival.lastDay }
    }

    /// The record against one player, for a versus card ("Sam leads 7–4 · last 5: W L L W W"), or nil before they've met.
    func versusLine(gcID: String) -> String? {
        guard let r = store.profile.rivals[gcID], r.total.games > 0 else { return nil }
        let form = r.form.prefix(5).joined(separator: " ")
        return r.line() + (form.isEmpty ? "" : "  \u{00B7}  last \(min(5, r.form.count)): \(form)")
    }
}
