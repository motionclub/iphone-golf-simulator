import UIKit
import XCTest
@testable import GolfArcade

/// Two phones joining one party, in-process (10-27: on build 13 the joiner's own phone ended the match 1.2–1.5 s after its hello, every
/// time, whichever phone hosted). Each phone is a real MultiplayerService wired to its own real GameCenterTransport, exactly as the
/// app wires them; only the GKMatch underneath is an in-memory pair (PartyMatchLink) with seeded, shuffled timing:
/// - the other player can already be in the match when it is handed over, or arrive later, and `.connected` can come twice;
/// - packets arrive late but reliably and in order, as GKMatch's reliable mode delivers them;
/// - the joiner may still have an idle lobby of its own, and a party remembered from yesterday.
/// The joiner then runs the real attach → onPartyConnected → bind → hello → lobby path for 5 s of game time. Neither phone may hang up
/// or leave, and both lobbies must list both players, connected. Game Center's matchmaking and turn records are not in here: they need
/// two phones (work/party-join-2026-10-26/TWO_PHONE_TEST.md).
@MainActor
final class PartyJoinHarnessTests: XCTestCase {
    /// SplitMix64: a run repeats exactly from its seed.
    struct Seeded { var s: UInt64; mutating func next() -> UInt64 { s &+= 0x9E3779B97F4A7C15; var z = s; z = (z ^ (z >> 30)) &* 0xBF58476D1CE4E5B9; z = (z ^ (z >> 27)) &* 0x94D049BB133111EB; return z ^ (z >> 31) }
        mutating func unit() -> Double { Double(next() >> 11) / Double(1 << 53) }
        mutating func chance(_ p: Double) -> Bool { unit() < p } }

    /// The network: events wait for the test clock.
    @MainActor final class Net {
        var time = 0.0, order = 0
        var queue: [(at: Double, order: Int, run: () -> Void)] = []
        func at(_ t: Double, _ run: @escaping () -> Void) { order += 1; queue.append((t, order, run)) }
        func flush() {
            while let i = queue.indices.filter({ queue[$0].at <= time }).min(by: { (queue[$0].at, queue[$0].order) < (queue[$1].at, queue[$1].order) }) {
                let e = queue.remove(at: i); e.run()
            }
        }
    }
    /// One phone's end of the match.
    @MainActor final class Link: PartyMatchLink {
        let me: String; let net: Net
        weak var other: Link?
        weak var gc: GameCenterTransport?
        var present: [String] = [], expected = 1, hungUp = false, lastArrival = 0.0, delay: () -> Double = { 0.05 }
        init(_ me: String, net: Net) { self.me = me; self.net = net }
        var playerIDs: [String] { hungUp ? [] : present }
        var expectedPlayerCount: Int { hungUp ? 0 : expected }
        func send(_ data: Data, to ids: [String]?, reliable: Bool) throws {
            guard !hungUp, let other, present.contains(other.me), ids?.contains(other.me) ?? true else { return }
            lastArrival = max(lastArrival, net.time + delay())   // (reliable: in order)
            let from = me
            net.at(lastArrival) { [weak other] in guard let other, !other.hungUp, let gc = other.gc else { return }; gc.received(data, from: from, on: other) }
        }
        func finish() {}
        func hangUp() {
            guard !hungUp else { return }
            hungUp = true
            let gone = me
            net.at(net.time + 0.02) { [weak other] in
                guard let other, let gc = other.gc else { return }
                other.present.removeAll { $0 == gone }; gc.playerChanged(gone, connected: false, on: other)
            }
        }
        /// The other player shows up in this end's match (and, sometimes, Apple says so twice).
        func arrive(_ id: String, twice: Bool) {
            if !present.contains(id) { present.append(id) }
            expected = 0
            gc?.playerChanged(id, connected: true, on: self)
            if twice { gc?.playerChanged(id, connected: true, on: self) }
        }
    }
    /// An idle lobby of the joiner's own (a party of one) that it must leave for the friend's.
    final class Idle: PartyTransport {
        let localID: String; init(_ id: String) { localID = id }
        var peers: [String] { [] }
        var onData: ((Data, String) -> Void)?, onPeersChanged: (() -> Void)?, onError: ((Error) -> Void)?
        func send(_ data: Data, to peers: [String]?, reliable: Bool) throws {}
        func disconnect() {}
    }
    @MainActor final class Flags { var hostDone = false, joinerDone = false, host = false, joiner = false, notes: [String] = [] }
    struct Phone { let id: String; let gc: GameCenterTransport; let service: MultiplayerService; let clock: () -> Double }
    private var clock = 100.0
    private func phone(_ id: String, _ name: String) -> Phone {
        let gc = GameCenterTransport(); gc.localIDOverride = id
        let service = MultiplayerService(sendToRuntime: { _ in true }, pollRuntime: { nil }, clearRuntime: {}, clock: { [unowned self] in clock })
        service.debugUseGameCenter(gc); service.setIdentity(name: name)
        return Phone(id: id, gc: gc, service: service, clock: { [unowned self] in clock })
    }

    struct Outcome: CustomStringConvertible {
        var seed: UInt64, hostHungUp = false, joinerHungUp = false, hostLeaves: [String] = [], joinerLeaves: [String] = []
        var hostLists: [String] = [], joinerLists: [String] = [], attached = (host: false, joiner: false), notes: [String] = []
        var ok: Bool { !hostHungUp && !joinerHungUp && hostLeaves.isEmpty && joinerLeaves.isEmpty && attached.host && attached.joiner
            && hostLists == ["H", "J"] && joinerLists == ["H", "J"] }
        var description: String { "seed \(seed): hung up host=\(hostHungUp) joiner=\(joinerHungUp), leaves host=\(hostLeaves) joiner=\(joinerLeaves), attached=\(attached), host lists \(hostLists), joiner lists \(joinerLists) \(notes)" }
    }

    /// One join, in one ordering. `crossed`: the phone that had invited first is the joiner (both invited each other; the tie-break
    /// made the other one host), which in the app means the joiner's own lobby or search is left right before connecting.
    private func join(seed: UInt64) async -> Outcome {
        var rng = Seeded(s: seed)
        var out = Outcome(seed: seed)
        clock = 100
        let saved = GameCenterTransport.connectPollMilliseconds
        GameCenterTransport.connectPollMilliseconds = 1
        defer { GameCenterTransport.connectPollMilliseconds = saved; UserDefaults.standard.removeObject(forKey: "party.lastLeader") }
        let host = phone("H", "Ann"), joiner = phone("J", "Bea")
        defer { host.service.leave("test over"); joiner.service.leave("test over") }
        let net = Net()
        let hl = Link("H", net: net), jl = Link("J", net: net)
        hl.other = jl; jl.other = hl; hl.gc = host.gc; jl.gc = joiner.gc
        let slow = rng.chance(0.3)
        hl.delay = { [weak net] in 0.01 + 0.2 * Double((net?.order ?? 0) % 7) / 7 * (slow ? 3 : 1) }
        jl.delay = hl.delay
        // yesterday's party, and an idle lobby of the joiner's own
        if rng.chance(0.5) { UserDefaults.standard.set("Z", forKey: "party.lastLeader"); UserDefaults.standard.set(Date().timeIntervalSince1970, forKey: "party.lastLeaderAt") }
        if rng.chance(0.5) { try? joiner.service.host(using: Idle("J")) }
        // when each side sees the other in its match (before the hand-over, or up to 1.5 s after), and whether .connected comes twice
        let hostSees = rng.chance(0.3) ? -1 : rng.unit() * 1.5, joinerSees = rng.chance(0.3) ? -1 : rng.unit() * 1.5
        let hostTwice = rng.chance(0.4), joinerTwice = rng.chance(0.4)
        let joinerStartsAt = rng.unit() * 1.0
        if hostSees < 0 { hl.present = ["J"]; hl.expected = 0 } else { net.at(hostSees) { hl.arrive("J", twice: hostTwice) } }
        if joinerSees < 0 { jl.present = ["H"]; jl.expected = 0 } else { net.at(joinerStartsAt + joinerSees) { jl.arrive("H", twice: joinerTwice) } }
        out.notes = ["hostSees \(String(format: "%.2f", hostSees))", "joinerSees \(String(format: "%.2f", joinerSees))", "joinerStarts \(String(format: "%.2f", joinerStartsAt))", "twice \(hostTwice)/\(joinerTwice)"]

        let hostLeavesBefore = host.service.debugLeaves.count
        let f = Flags()
        var joinerStarted = false
        Task { do { try await host.gc.debugAttachParty(hl, leader: "H", need: ["J"]); f.host = true } catch { f.notes.append("host attach: \(error.localizedDescription)") }; f.hostDone = true }
        // 5 s of game time after the joiner starts, in 10 ms steps; each step lets the attach loops run
        var t = 0.0
        while t < joinerStartsAt + 5 {
            t += 0.01; net.time = t; clock = 100 + t
            if !joinerStarted, t >= joinerStartsAt {
                joinerStarted = true
                let joinerLeavesBefore = joiner.service.debugLeaves.count
                _ = joiner.gc.canAcceptParty?(false)
                out.notes.append("idle lobby left: \(joiner.service.debugLeaves.count > joinerLeavesBefore)")
                Task { do { try await joiner.gc.debugAttachParty(jl, leader: "H", need: ["H"]); f.joiner = true } catch { f.notes.append("joiner attach: \(error.localizedDescription)") }; f.joinerDone = true }
            }
            net.flush()
            host.service.update(); joiner.service.update()
            for _ in 0..<3 { await Task.yield() }
            if !(f.hostDone && (f.joinerDone || !joinerStarted)) { try? await Task.sleep(for: .milliseconds(2)) }
        }
        out.attached = (f.host, f.joiner); out.notes += f.notes
        let idleLeave = out.notes.contains("idle lobby left: true") ? 1 : 0
        out.hostHungUp = hl.hungUp; out.joinerHungUp = jl.hungUp
        out.hostLeaves = Array(host.service.debugLeaves.dropFirst(hostLeavesBefore))
        out.joinerLeaves = Array(joiner.service.debugLeaves.dropFirst(idleLeave))
        out.hostLists = host.service.lobby?.participants.filter(\.connected).map(\.id).sorted() ?? []
        out.joinerLists = joiner.service.lobby?.participants.filter(\.connected).map(\.id).sorted() ?? []
        return out
    }

    /// A few hundred orderings of one join; every one must end with both phones in one party.
    func testTheJoinerNeverDropsAJustConnectedPartyInAnyOrdering() async {
        var failures: [Outcome] = []
        for seed in UInt64(1)...UInt64(240) {
            let o = await join(seed: seed)
            if !o.ok { failures.append(o) }
        }
        XCTAssertTrue(failures.isEmpty, "\(failures.count)/240 orderings dropped or never met:\n" + failures.prefix(8).map(\.description).joined(separator: "\n"))
    }

    // MARK: what goes wrong, and the fix (10-27)

    /// Two phones, connected, through the real attach (no lobby timing): the host's and the joiner's links.
    private func connected(_ net: Net) async -> (host: Phone, joiner: Phone, hl: Link, jl: Link) {
        let host = phone("H", "Ann"), joiner = phone("J", "Bea")
        let hl = Link("H", net: net), jl = Link("J", net: net)
        hl.other = jl; jl.other = hl; hl.gc = host.gc; jl.gc = joiner.gc
        hl.present = ["J"]; hl.expected = 0; jl.present = ["H"]; jl.expected = 0
        let saved = GameCenterTransport.connectPollMilliseconds; GameCenterTransport.connectPollMilliseconds = 1
        defer { GameCenterTransport.connectPollMilliseconds = saved }
        try? await host.gc.debugAttachParty(hl, leader: "H", need: ["J"])
        try? await joiner.gc.debugAttachParty(jl, leader: "H", need: ["H"])
        return (host, joiner, hl, jl)
    }

    /// A party meets in its leader's group, worked out from the leader's id: the same on both phones and every launch, and never the
    /// group of another leader's party, so two phones can never both host one match (10-27's symptom, below). It used to be a random
    /// number that each phone kept or renewed on its own.
    func testEveryPhoneMeetsInTheLeadersOwnGroup() {
        XCTAssertEqual(PartyGroup.of("H"), PartyGroup.of("H"))
        XCTAssertNotEqual(PartyGroup.of("H"), PartyGroup.of("J"))
        let gc = GameCenterTransport(); gc.localIDOverride = "H"
        XCTAssertEqual(gc.hostGroup(), PartyGroup.of("H"), "a phone's own party meets in its own group")
    }

    /// Invite friends (11-30): Game Center's own invite screen on the host makes the match; the friend's phone took the invite from
    /// Messages (player(_:didAccept:) → GKMatchmaker.match(for:) → the same attach, for the sender's party). Both end in ONE party,
    /// led by the phone that invited, each lobby listing both.
    func testGameCenterInviteScreenMatchIsTheHostsParty() async {
        let net = Net()
        let host = phone("H", "Ann"), friend = phone("J", "Bea")
        defer { host.service.leave("test over"); friend.service.leave("test over") }
        let hl = Link("H", net: net), jl = Link("J", net: net)
        hl.other = jl; jl.other = hl; hl.gc = host.gc; jl.gc = friend.gc
        hl.present = ["J"]; hl.expected = 0; jl.present = ["H"]; jl.expected = 0
        GameCenterTransport.connectPollMilliseconds = 1
        defer { GameCenterTransport.connectPollMilliseconds = 200 }
        host.gc.debugInvitedMatch(hl)
        try? await friend.gc.debugAttachParty(jl, leader: "H", need: ["H"])
        for _ in 0..<300 { net.time += 0.01; clock += 0.01; net.flush(); host.service.update(); friend.service.update(); await Task.yield() }
        XCTAssertFalse(hl.hungUp || jl.hungUp, "nobody hung up")
        XCTAssertTrue(host.service.isOwner, "the phone that invited leads"); XCTAssertFalse(friend.service.isOwner)
        XCTAssertEqual(host.service.lobby?.id, friend.service.lobby?.id, "one party")
        XCTAssertEqual(host.service.lobby?.participants.map(\.id).sorted(), ["H", "J"])
        XCTAssertEqual(friend.service.lobby?.participants.map(\.id).sorted(), ["H", "J"])
    }

    /// Signed out, Game Center's invite screen never shows (the Game Center sign-in comes first, in ClubHub.inviteFriends).
    func testInviteScreenNeedsGameCenter() {
        let gc = GameCenterTransport(); gc.localIDOverride = "H"; gc.signedIn = { false }
        XCTAssertThrowsError(try gc.presentInviteScreen(on: UIViewController(), message: "hi")) {
            XCTAssertEqual($0.localizedDescription, "Sign in to Game Center first.")
        }
        XCTAssertFalse(gc.inviteScreenUp)
    }

    /// Invite friends works from inside a game (Adnan, 12-01: "no button preventing ppl from inviting/joining friends in game"): the
    /// only thing between the tap and Apple's invite screen is Game Center itself, never "Return to the Plaza".
    func testInviteFriendsIsNotBlockedInAGame() {
        let session = SportsSession.shared, was = session.active
        session.active = true; defer { session.active = was }
        let p = phone("H", "Ann"); p.gc.signedIn = { false }
        defer { p.service.leave("test over") }
        XCTAssertThrowsError(try p.service.presentGameCenterInvites(message: "hi")) {
            XCTAssertFalse($0.localizedDescription.contains("Plaza"), $0.localizedDescription)
        }
    }

    /// The symptom, replayed: two phones that both bring each other in (one shared group) are both hosts. Each lobby lists the other,
    /// but neither phone takes the other's lobby, so neither is in a party with the other ("joined your party", nobody appears).
    func testTwoHostsInOneMatchNeverMakeOneParty() async {
        let net = Net()
        let a = phone("H", "Ann"), b = phone("J", "Bea")
        defer { a.service.leave("test over"); b.service.leave("test over") }
        let al = Link("H", net: net), bl = Link("J", net: net)
        al.other = bl; bl.other = al; al.gc = a.gc; bl.gc = b.gc
        al.present = ["J"]; al.expected = 0; bl.present = ["H"]; bl.expected = 0
        GameCenterTransport.connectPollMilliseconds = 1
        defer { GameCenterTransport.connectPollMilliseconds = 200 }
        try? await a.gc.debugAttachParty(al, leader: "H", need: ["J"])
        try? await b.gc.debugAttachParty(bl, leader: "J", need: ["H"])
        for _ in 0..<300 { net.time += 0.01; clock += 0.01; net.flush(); a.service.update(); b.service.update(); await Task.yield() }
        XCTAssertTrue(a.service.isOwner && b.service.isOwner, "both host")
        XCTAssertNotEqual(a.service.lobby?.id, b.service.lobby?.id, "two lobbies: the friends are never in one party")
    }

    /// The harness does see a drop: a leader whose found match holds someone it never invited hangs that match up.
    func testTheHarnessSeesADropWhenThereIsOne() async {
        let net = Net()
        let host = phone("H", "Ann"), stranger = phone("X", "Xi")
        defer { host.service.leave("test over"); stranger.service.leave("test over") }
        let hl = Link("H", net: net), xl = Link("X", net: net)
        hl.other = xl; xl.other = hl; hl.gc = host.gc; xl.gc = stranger.gc
        hl.present = ["X"]; hl.expected = 0
        GameCenterTransport.connectPollMilliseconds = 1
        defer { GameCenterTransport.connectPollMilliseconds = 200 }
        // the leader invited J; Game Center put X in its group's match
        do { try await host.gc.debugAttachParty(hl, leader: "H", need: ["J"]); XCTFail("a stranger's match is never the party's") } catch {}
        XCTAssertTrue(hl.hungUp, "caught: the leader hung up")
        XCTAssertNil(host.service.lobby)
    }

    // MARK: together in the Plaza, then a game that starts on both phones

    /// A phone with its Plaza: HubSession (the menu, live, no Unity) feeding what it would send Unity into `sent`.
    @MainActor final class Plaza {
        let hub = HubSession(); var sent: [[String: Any]] = []
        let session: String
        init(_ p: Phone) {
            session = "hub-" + p.id
            hub.partyService = p.service
            hub.debugLive(session: session); hub.debugMenu(); hub.debugArrived()
            hub.debugSent = { [unowned self] in sent.append($0) }
            hub.uptime = p.clock
            p.service.onJoinedParty = { [unowned hub] in hub.joinedParty(host: $0) }
        }
        /// Unity's pose (the menu sends one a second): where my hero stands.
        func pose(x: Double) { hub.receive(["type": "hubPose", "session": session, "message": "plaza|\(x)|0|0|0|0||"]) }
        /// The TV connects mid-join: the plaza boots again on it.
        func reboot() { hub.debugBoot(session: session); hub.receive(["type": "ready", "session": session, "message": ""]) ; hub.debugArrived() }
        /// The friend in this phone's Unity, from the last hubRemote for them since `from`.
        func remote(_ id: String, since from: Int = 0) -> [String: Any]? {
            for m in sent.dropFirst(from).reversed() where m["action"] as? String == "hubRemote" {
                if let text = m["remote"] as? String, let r = (try? JSONSerialization.jsonObject(with: Data(text.utf8))) as? [String: Any], r["id"] as? String == id { return r }
            }
            return nil
        }
    }

    struct RunResult: CustomStringConvertible {
        var seed: UInt64, sport: MultiplayerSport, problems: [String] = []
        var description: String { "seed \(seed) \(sport.rawValue): \(problems.joined(separator: "; "))" }
    }

    /// One whole evening: join (seeded ordering), both heroes in both Plazas (through a reboot of the joiner's Plaza), then the leader
    /// starts `sport`, the guest taps Ready, both load (and set up, for tennis) and play one match with 2 competitors. `reform`: the
    /// party first drops (the joiner's signal goes) and is formed again in a new match.
    private func evening(seed: UInt64, sport: MultiplayerSport, reform: Bool = false) async -> RunResult {
        var rng = Seeded(s: seed)
        var r = RunResult(seed: seed, sport: sport)
        clock = 100
        GameCenterTransport.connectPollMilliseconds = 1
        defer { GameCenterTransport.connectPollMilliseconds = 200 }
        let host = phone("H", "Ann"), joiner = phone("J", "Bea")
        // (online tennis is played on a TV on each phone; golf and bowling need none)
        host.service.setScreen(true); joiner.service.setScreen(sport == .tennis || rng.chance(0.5))
        var configs: [String: [MultiplayerMatchConfiguration]] = ["H": [], "J": []]
        host.service.onMatchRequested = { configs["H", default: []].append($0) }; joiner.service.onMatchRequested = { configs["J", default: []].append($0) }
        host.service.onReturnToLobby = {}; joiner.service.onReturnToLobby = {}
        let hp = Plaza(host), jp = Plaza(joiner)
        defer { host.service.leave("test over"); joiner.service.leave("test over"); hp.hub.debugReset(); jp.hub.debugReset() }
        let net = Net()
        var t = 0.0
        func step(_ seconds: Double, poses: Bool = true) async {
            let end = t + seconds
            while t < end {
                t += 0.01; net.time = t; clock = 100 + t
                net.flush(); host.service.update(); joiner.service.update()
                hp.hub.debugPartyTick(); jp.hub.debugPartyTick()
                if poses, Int((t * 100).rounded()) % 50 == 0 { hp.pose(x: 0); jp.pose(x: 3) }
                await Task.yield()
                if Int((t * 100).rounded()) % 10 == 0 { try? await Task.sleep(for: .milliseconds(1)) }
            }
        }
        func connect(_ hl: Link, _ jl: Link) async -> Bool {
            hl.other = jl; jl.other = hl; hl.gc = host.gc; jl.gc = joiner.gc
            let f = Flags()
            let hostSees = rng.unit() * 1.0, joinerSees = rng.unit() * 1.0, twice = rng.chance(0.4)
            net.at(t + hostSees) { hl.arrive("J", twice: twice) }; net.at(t + joinerSees) { jl.arrive("H", twice: !twice) }
            Task { do { try await host.gc.debugAttachParty(hl, leader: "H", need: ["J"]); f.host = true } catch { f.notes.append("host attach: \(error.localizedDescription)") }; f.hostDone = true }
            _ = joiner.gc.canAcceptParty?(false)
            Task { do { try await joiner.gc.debugAttachParty(jl, leader: "H", need: ["H"]); f.joiner = true } catch { f.notes.append("joiner attach: \(error.localizedDescription)") }; f.joinerDone = true }
            var waited = 0.0
            while !(f.hostDone && f.joinerDone), waited < 3 { await step(0.05); waited += 0.05 }
            if !(f.host && f.joiner) { r.problems.append("never connected \(f.notes)") }
            return f.host && f.joiner
        }
        var hl = Link("H", net: net), jl = Link("J", net: net)
        guard await connect(hl, jl) else { return r }
        await step(3)
        if reform {
            // the joiner's signal goes: the party drops on both phones, then they meet again in a new match
            jl.hangUp(); await step(2)
            hl = Link("H", net: net); jl = Link("J", net: net)
            guard await connect(hl, jl) else { r.problems.append("never re-formed"); return r }
            await step(3)
            func info(_ svc: MultiplayerService, _ hub: HubSession) -> String {
                "lobby \(svc.lobby?.id.prefix(4) ?? "nil") owner \(svc.lobby?.ownerID ?? "-") rev \(svc.lobby?.revision ?? -1) phase \(svc.lobby?.phase.rawValue ?? "-") parts \(svc.lobby?.participants.map { "\($0.id):\($0.connected)" } ?? []) isParty \(svc.isParty) peers \(svc.partyMembers.map(\.id)) hubParty \(hub.party != nil) leaves \(svc.debugLeaves)"
            }
            r.problems.append("[re-formed: host \(info(host.service, hp.hub)) | joiner \(info(joiner.service, jp.hub))]")
        }
        // 1. together: each Plaza has the other's hero, in their look and name, beside them
        func checkPlaza(_ when: String, since h: Int = 0, _ j: Int = 0) {
            for (plaza, other, name) in [(hp, "J", "Bea"), (jp, "H", "Ann")] {
                guard let remote = plaza.remote(other, since: plaza === hp ? h : j) else { r.problems.append("\(when): \(plaza.session) has no hero for \(other)"); continue }
                if remote["name"] as? String != name { r.problems.append("\(when): \(other)'s hero has name \(remote["name"] ?? "nil")") }
                if remote["place"] as? String != "plaza" { r.problems.append("\(when): \(other)'s hero not in the plaza") }
            }
            for (svc, label) in [(host.service, "host"), (joiner.service, "joiner")] {
                let ids = svc.lobby?.participants.filter(\.connected).map(\.id).sorted() ?? []
                if ids != ["H", "J"] { r.problems.append("\(when): \(label)'s lobby lists \(ids)") }
            }
        }
        checkPlaza("after join")
        // the TV connects mid-party: the joiner's Plaza boots again and the friend must come back
        let hMark = hp.sent.count, jMark = jp.sent.count
        jp.reboot(); await step(3)
        checkPlaza("after the plaza rebooted", since: hMark, jMark)
        if !host.service.debugLeaves.isEmpty || !joiner.service.debugLeaves.filter({ $0 != "test over" }).isEmpty && !reform {
            r.problems.append("left: host \(host.service.debugLeaves) joiner \(joiner.service.debugLeaves)")
        }
        // 2. a game: the leader starts it, the guest taps Ready, both load and play
        do { try host.service.configure(sport); try host.service.startPartyGame() } catch { r.problems.append("start: \(error.localizedDescription)"); return r }
        await step(1)
        guard joiner.service.partyReadyCheck else { r.problems.append("the guest never got the ready check"); return r }
        do { try joiner.service.setReady(true) } catch { r.problems.append("ready: \(error.localizedDescription)"); return r }
        await step(1)
        guard configs["H"]?.count == 1, configs["J"]?.count == 1 else { r.problems.append("launch configs host \(configs["H"]?.count ?? 0) guest \(configs["J"]?.count ?? 0)"); return r }
        if configs["H"]?.first?.matchID != configs["J"]?.first?.matchID { r.problems.append("different matches") }
        host.service.runtimeLoaded(); await step(rng.unit()); joiner.service.runtimeLoaded()
        await step(1)
        if sport == .tennis { host.service.runtimeCalibrated(); joiner.service.runtimeCalibrated() }
        await step(8, poses: false)
        for (svc, label) in [(host.service, "host"), (joiner.service, "guest")] {
            guard let lobby = svc.lobby else { r.problems.append("\(label) has no lobby"); continue }
            if lobby.phase != .playing { r.problems.append("\(label) phase \(lobby.phase.rawValue)") }
            if lobby.competitors.count != 2 { r.problems.append("\(label) competitors \(lobby.competitors.map(\.id))") }
        }
        if hl.hungUp || jl.hungUp { r.problems.append("a phone hung up (host \(hl.hungUp) joiner \(jl.hungUp))") }
        return r
    }

    func testTogetherInThePlazaThenAGameStartsOnBothPhones() async {
        var failures: [RunResult] = []
        var seed: UInt64 = 1000
        for sport in [MultiplayerSport.golf, .tennis, .bowling] {
            for _ in 0..<20 { seed += 1; let r = await evening(seed: seed, sport: sport); if !r.problems.isEmpty { failures.append(r) } }
            seed += 1; let r = await evening(seed: seed, sport: sport, reform: true); if r.problems.contains(where: { !$0.hasPrefix("[re-formed") }) { failures.append(r) }
        }
        XCTAssertTrue(failures.isEmpty, "\(failures.count)/63 evenings went wrong:\n" + failures.prefix(10).map(\.description).joined(separator: "\n"))
    }

    /// Tennis needs a TV on each phone: a leader who starts it with a friend who has none is told why at once (it used to start a ready
    /// check that never ended). Fails on the 10-26 code: startPartyGame did not throw.
    func testTennisWithoutATVIsRefusedInWordsNotAnEndlessReadyCheck() async {
        let net = Net()
        let (host, joiner, _, _) = await connected(net)
        defer { host.service.leave("test over"); joiner.service.leave("test over") }
        host.service.setScreen(true); joiner.service.setScreen(false)
        for _ in 0..<300 { net.time += 0.01; clock += 0.01; net.flush(); host.service.update(); joiner.service.update(); await Task.yield() }
        XCTAssertEqual(host.service.lobby?.participants.count, 2)
        try? host.service.configure(.tennis)
        XCTAssertThrowsError(try host.service.startPartyGame()) { XCTAssertTrue($0.localizedDescription.contains("must connect a TV"), $0.localizedDescription) }
        XCTAssertFalse(host.service.partyReadyCheck)
        try? host.service.configure(.golf)
        XCTAssertNoThrow(try host.service.startPartyGame(), "golf needs no TV")
    }

    /// The party drops (the joiner's signal goes) and is formed again in a new match: Plaza and game as on a first join.
    func testADroppedPartyReformsWholly() async {
        let r = await evening(seed: 1021, sport: .golf, reform: true)
        XCTAssertTrue(r.problems.allSatisfy { $0.hasPrefix("[re-formed") }, r.description)
        print("REFORM-STATE", r.description)
    }
}

// MARK: - the party link, end to end (2026-10-27)

/// Phones meeting through Game Center's matchmaking, in memory: each phone is the real GameCenterTransport and MultiplayerService, wired
/// as the app wires them, and only Game Center underneath is faked (`Server`: searches in one group meet, a match's players see each
/// other connect and drop, Apple can end a match). The cases are the ones from the field: Apple ending the match under both phones
/// (GameCenterFoundation.FastSyncTransportError error 4), one phone's match dying (the background), the app closed and opened again
/// on the joiner's and on the leader's phone, a Join that starts before the leader knows about it, a phone that leaves on purpose,
/// and a third player dropping and coming back.
@MainActor
final class PartyLinkHarnessTests: XCTestCase {
    /// Game Center: searches in one group meet; a match's players see each other connect and drop.
    @MainActor final class Server {
        @MainActor final class Room { var links: [String: RoomLink] = [:] }
        @MainActor final class RoomLink: PartyMatchLink {
            let me: String; let room: Room; weak var gc: GameCenterTransport?
            var hungUp = false
            /// 12-02: one-way delay in the test clock's seconds (0: at once), and that clock.
            var delay = 0.0, now: () -> Double = { 0 }
            init(_ me: String, _ room: Room, _ gc: GameCenterTransport?) { self.me = me; self.room = room; self.gc = gc }
            var playerIDs: [String] { hungUp ? [] : room.links.keys.filter { $0 != me }.sorted() }
            var expectedPlayerCount: Int { 0 }
            func send(_ data: Data, to ids: [String]?, reliable: Bool) throws {
                // (what iOS 26 throws for a match Apple has ended)
                guard !hungUp else { throw NSError(domain: "GameCenterFoundation.FastSyncTransportError", code: 4) }
                for (id, other) in room.links where id != me && (ids?.contains(id) ?? true) {
                    let from = me, due = now() + delay, delayed = delay > 0, clock = now
                    Task { @MainActor in
                        while delayed, clock() < due { try? await Task.sleep(for: .milliseconds(1)) }
                        if !other.hungUp, let gc = other.gc { gc.received(data, from: from, on: other) }
                    }
                }
            }
            func finish() {}
            func hangUp() {
                guard !hungUp else { return }
                hungUp = true; room.links[me] = nil
                let gone = me
                for other in room.links.values { Task { @MainActor in if !other.hungUp, let gc = other.gc { gc.playerChanged(gone, connected: false, on: other) } } }
            }
        }
        struct Search { let id: String; let group: UInt32; let into: RoomLink?; weak var gc: GameCenterTransport?; let done: CheckedContinuation<PartyMatchLink?, Error> }
        private var searches: [Search] = []
        private(set) var rooms: [Room] = []
        private(set) var groups: [UInt32] = []
        var offline: Set<String> = []

        func search(_ id: String, _ group: UInt32, into: RoomLink?, _ gc: GameCenterTransport?) async throws -> PartyMatchLink? {
            groups.append(group)
            return try await withCheckedThrowingContinuation { c in searches.append(Search(id: id, group: group, into: into, gc: gc, done: c)); pair() }
        }
        func cancel(_ id: String) {
            let mine = searches.filter { $0.id == id }
            searches.removeAll { $0.id == id }
            for s in mine { s.done.resume(throwing: CancellationError()) }
        }
        private func pair() {
            while let (a, b) = nextPair() {
                searches.removeAll { $0.id == a.id || $0.id == b.id }
                if let adder = [a, b].first(where: { $0.into != nil }), let finder = [a, b].first(where: { $0.into == nil }) {
                    let room = adder.into!.room, existing = Array(room.links.values)
                    let link = RoomLink(finder.id, room, finder.gc)
                    room.links[finder.id] = link
                    finder.done.resume(returning: link); adder.done.resume(returning: nil)
                    for other in existing { Task { @MainActor in if !other.hungUp, let gc = other.gc { gc.playerChanged(finder.id, connected: true, on: other) } } }
                } else {
                    let room = Room(); rooms.append(room)
                    let la = RoomLink(a.id, room, a.gc), lb = RoomLink(b.id, room, b.gc)
                    room.links = [a.id: la, b.id: lb]
                    a.done.resume(returning: la); b.done.resume(returning: lb)
                }
            }
        }
        private func nextPair() -> (Search, Search)? {
            for (i, a) in searches.enumerated() where !offline.contains(a.id) {
                for b in searches[(i + 1)...] where b.group == a.group && b.id != a.id && !offline.contains(b.id) && (a.into == nil || b.into == nil) {
                    return (a, b)
                }
            }
            return nil
        }
        /// Apple ends a match under everyone in it (error 4 on each phone): no goodbyes, every send fails.
        func end(_ room: Room) -> [GameCenterTransport] {
            let gcs = room.links.values.compactMap(\.gc)
            for l in room.links.values { l.hungUp = true }
            room.links = [:]
            return gcs
        }
        /// The phone's app started again and Game Center put the new one straight back into its match, before the others heard it go:
        /// the same player, a new app (packet numbers from 1, no lobby). Nobody is told anything.
        func reopenInPlace(_ id: String, _ gc: GameCenterTransport) -> RoomLink? {
            guard let room = rooms.first(where: { $0.links[id] != nil }) else { return nil }
            room.links[id]!.hungUp = true
            let link = RoomLink(id, room, gc); room.links[id] = link
            return link
        }
        /// A quick match Game Center paired from its public queue (not a party group): each phone gets its link.
        func pairQuick(_ a: String, _ ga: GameCenterTransport, _ b: String, _ gb: GameCenterTransport) -> (RoomLink, RoomLink) {
            let room = Room(); rooms.append(room)
            let la = RoomLink(a, room, ga), lb = RoomLink(b, room, gb)
            room.links = [a: la, b: lb]
            return (la, lb)
        }
        /// The app on this phone is closed: its matches drop it, its searches stop.
        func close(_ id: String) {
            offline.insert(id); cancel(id)
            for room in rooms { room.links[id]?.hangUp() }
        }
    }
    @MainActor final class Maker: PartyMatchmaker {
        let id: String; let server: Server; weak var gc: GameCenterTransport?
        init(_ id: String, _ server: Server) { self.id = id; self.server = server }
        func find(group: UInt32, min: Int, max: Int) async throws -> PartyMatchLink {
            guard let link = try await server.search(id, group, into: nil, gc) else { throw CancellationError() }
            return link
        }
        func add(to match: PartyMatchLink, group: UInt32, min: Int, max: Int) async throws {
            _ = try await server.search(id, group, into: match as? Server.RoomLink, gc)
        }
        func cancel() { server.cancel(id) }
    }
    struct Phone { let id: String; let gc: GameCenterTransport; let service: MultiplayerService }

    private var clock = 100.0
    private var phones: [Phone] = []
    private var restore: [() -> Void] = []
    override func setUp() async throws {
        let store = UserDefaults(suiteName: "party-link-\(UUID())")!
        let saved = (PartyMemory.defaults, GameCenterTransport.searchSeconds, GameCenterTransport.connectSeconds,
                     GameCenterTransport.connectPollMilliseconds, GameCenterTransport.retryUnit)
        PartyMemory.defaults = store
        // (the phones are in the Plaza: other suites leave ClubHub's shared context in a match or onboarding)
        let context = ClubHub.shared.context
        ClubHub.shared.context = { ClubHubContext() }
        restore.append { ClubHub.shared.context = context }
        GameCenterTransport.searchSeconds = 1; GameCenterTransport.connectSeconds = 2
        GameCenterTransport.connectPollMilliseconds = 2; GameCenterTransport.retryUnit = 0.05
        restore.append({ PartyMemory.defaults = saved.0; GameCenterTransport.searchSeconds = saved.1; GameCenterTransport.connectSeconds = saved.2
                     GameCenterTransport.connectPollMilliseconds = saved.3; GameCenterTransport.retryUnit = saved.4 })
    }
    override func tearDown() async throws {
        for p in phones { p.service.leave("test over"); p.gc.signedIn = { false }; (p.gc.matchmaker as? Maker)?.cancel() }
        phones = []
        restore.forEach { $0() }; restore = []
    }
    /// One phone's Unity, as the lobby sees it: what reached the game, what the game sends, and the matches it was asked to load.
    @MainActor final class Bridge {
        var received: [MultiplayerPacket] = [], outgoing: [String] = [], launches: [MultiplayerMatchConfiguration] = []
        /// The game sends a packet of `kind` for the running match (Unity fills in only these fields).
        func send(_ kind: String, match: String, payload: String, reliable: Bool = true) {
            let p = MultiplayerPacket(matchID: match, kind: kind, reliable: reliable, payload: payload)
            outgoing.append(String(decoding: try! JSONEncoder().encode(p), as: UTF8.self))
        }
    }
    private func phone(_ id: String, _ name: String, _ server: Server, bridge: Bridge = Bridge()) -> Phone {
        let gc = GameCenterTransport(); gc.localIDOverride = id
        gc.signedIn = { true }; gc.appActive = { true }
        let maker = Maker(id, server); maker.gc = gc; gc.matchmaker = maker
        let service = MultiplayerService(sendToRuntime: { text in
            if let p = try? JSONDecoder().decode(MultiplayerPacket.self, from: Data(text.utf8)) { bridge.received.append(p) }; return true
        }, pollRuntime: { bridge.outgoing.isEmpty ? nil : bridge.outgoing.removeFirst() }, clearRuntime: {}, clock: { [unowned self] in clock })
        service.debugUseGameCenter(gc); service.setIdentity(name: name)
        service.onJoinedParty = { _ in }
        service.onMatchRequested = { bridge.launches.append($0) }; service.onReturnToLobby = {}
        let p = Phone(id: id, gc: gc, service: service); phones.append(p)
        return p
    }
    /// The app on this phone closed: Game Center drops it, and the phone does nothing more (a new `phone` with its id opens it again).
    private func close(_ p: Phone, _ server: Server) {
        p.gc.signedIn = { false }; p.gc.appActive = { false }
        p.gc.localIDOverride = "closed-" + p.id   // (its memory and packets are not the reopened app's)
        server.close(p.id)
    }
    private func lists(_ p: Phone) -> [String] { p.service.lobby?.participants.filter(\.connected).map(\.id).sorted() ?? [] }
    private func describe(_ p: Phone) -> String {
        "\(p.id): lobby \(p.service.lobby?.id.prefix(4) ?? "nil") owner \(p.service.lobby?.ownerID ?? "-") lists \(lists(p)) peers \(p.gc.peers) party \(p.gc.party.map { "\($0.leader)/\($0.members)" } ?? "nil") plan \(p.gc.planLink()) leaves \(p.service.debugLeaves)"
    }
    /// Runs the phones (their lobbies' clocks and the link's real waits) until `condition`, or fails after `seconds`.
    private func run(_ ps: [Phone], _ what: String, seconds: Double = 10, file: StaticString = #filePath, line: UInt = #line, until condition: () -> Bool) async {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end {
            clock += 0.02
            for p in ps { p.service.update() }
            if condition() { return }
            try? await Task.sleep(for: .milliseconds(5))
        }
        XCTFail("timed out: \(what)\n" + ps.map(describe).joined(separator: "\n"), file: file, line: line)
    }
    /// H invites J, J taps Join: both meet in H's group and are in H's party.
    private func together(_ server: Server, _ h: Phone, _ j: Phone, file: StaticString = #filePath, line: UInt = #line) async {
        h.gc.debugExpect(j.id)
        Task { try? await j.gc.debugJoin(h.id) }
        await run([h, j], "\(j.id) in \(h.id)'s party", file: file, line: line) { lists(h) == [h.id, j.id].sorted() && lists(j) == [h.id, j.id].sorted() }
    }

    func testAJoinMeetsInTheLeadersGroup() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        await together(server, h, j)
        XCTAssertEqual(Set(server.groups), [PartyGroup.of("H")], "both phones searched the leader's group, and only it")
        XCTAssertTrue(h.service.isOwner); XCTAssertEqual(j.service.lobby?.ownerID, "H")
        XCTAssertEqual(j.gc.party?.leader, "H"); XCTAssertEqual(h.gc.party?.members, ["H", "J"])
    }

    /// The field's error: Apple ends the match under both phones (FastSyncTransportError 4). Before: the dead match stayed, the error's
    /// text showed, every send failed. Now both phones meet again by themselves in the same party, the same lobby, nobody leaves, and
    /// the guest never takes the party over meanwhile.
    func testAppleEndingTheMatchUnderBothPhonesHealsTheSameParty() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        await together(server, h, j)
        let lobby = h.service.lobby?.id
        var notices: [String] = []
        for p in [h, j] { p.gc.onLinkNotice = { notices.append($0) } }
        // (a match Apple ends in its first seconds is not announced, 11-12; this one stands for a match that had been up a while)
        let settling = GameCenterTransport.settlingSeconds; GameCenterTransport.settlingSeconds = 0
        defer { GameCenterTransport.settlingSeconds = settling }
        for gc in server.end(server.rooms.last!) { gc.debugMatchFailed() }
        XCTAssertTrue(h.gc.peers.isEmpty && j.gc.peers.isEmpty)
        XCTAssertTrue(j.gc.waitingFor("H"), "the guest waits for its leader")
        XCTAssertThrowsError(try h.gc.send(Data("x".utf8), to: nil, reliable: true)) {
            XCTAssertFalse($0.localizedDescription.contains("FastSync"), "never Apple's error text: \($0.localizedDescription)")
        }
        await run([h, j], "back together") { lists(h) == ["H", "J"] && lists(j) == ["H", "J"] }
        XCTAssertEqual(h.service.lobby?.id, lobby); XCTAssertEqual(j.service.lobby?.id, lobby, "the same lobby on both phones")
        XCTAssertEqual(j.service.lobby?.ownerID, "H", "the guest never took over")
        XCTAssertEqual(h.service.debugLeaves, []); XCTAssertEqual(j.service.debugLeaves, [])
        XCTAssertTrue(notices.contains { $0.contains("Reconnecting") } && notices.contains("Back together!"), "\(notices)")
    }

    /// One phone's match dies (its app was in the background): the other phone sees it go, and both meet again.
    func testOnePhoneLosingItsMatchBringsBothBack() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        await together(server, h, j)
        j.gc.debugMatchFailed()
        await run([h, j], "back together") { lists(h) == ["H", "J"] && lists(j) == ["H", "J"] && server.rooms.count == 2 }
        XCTAssertEqual(j.service.lobby?.ownerID, "H")
        XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [])
    }

    /// The guest's app is closed and opened again: it goes back into the party by itself (no invite), into the leader's same lobby.
    func testAGuestWhoseAppClosedComesBackByItself() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        await together(server, h, j)
        let lobby = h.service.lobby?.id
        close(j, server)
        await run([h], "the leader sees the guest go") { !h.gc.peers.contains("J") }
        XCTAssertTrue(h.gc.waitingFor("J"))
        server.offline.remove("J")
        let j2 = phone("J", "Bea", server)
        j2.gc.debugRestore()
        await run([h, j2], "the guest back") { lists(h) == ["H", "J"] && lists(j2) == ["H", "J"] }
        XCTAssertEqual(j2.service.lobby?.id, lobby, "into the leader's lobby, as it was")
        // the reopened app numbers its packets from 1 again: they must still count (they were dropped as old before)
        try? j2.service.updateLook(nil, name: "Bea B.")
        await run([h, j2], "the reopened app heard") { h.service.lobby?.participants.first { $0.id == "J" }?.name == "Bea B." }
        XCTAssertEqual(h.service.debugLeaves, [])
    }

    /// The leader's app is closed and opened again: the guest waits (it does not take the party over), and the leader's new lobby
    /// replaces the old one on the guest's phone.
    func testALeaderWhoseAppClosedComesBackAndTheGuestWaits() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        await together(server, h, j)
        close(h, server)
        await run([j], "the guest sees the leader go") { !j.gc.peers.contains("H") }
        for _ in 0..<20 { clock += 0.05; j.service.update(); try? await Task.sleep(for: .milliseconds(5)) }
        XCTAssertEqual(j.service.lobby?.ownerID, "H", "the guest waits for its leader instead of taking over")
        XCTAssertTrue(j.gc.waitingFor("H"))
        server.offline.remove("H")
        let h2 = phone("H", "Ann", server)
        h2.gc.debugRestore()
        // (the guest's old lobby lists both too: back means the leader's new lobby has replaced it)
        await run([h2, j], "the leader back") { lists(h2) == ["H", "J"] && lists(j) == ["H", "J"] && j.service.lobby?.id == h2.service.lobby?.id }
        XCTAssertEqual(j.service.lobby?.ownerID, "H")
        XCTAssertEqual(j.service.debugLeaves, [])
    }

    /// A Join that starts before the leader expects anyone (an old card, a record that never reached the leader): the guest keeps
    /// looking in the leader's group, and the two meet as soon as the leader looks for them.
    func testAJoinBeforeTheLeaderKnowsStillMeets() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        Task { try? await j.gc.debugJoin("H") }
        await run([h, j], "the guest searching") { server.groups.count >= 1 }
        try? await Task.sleep(for: .milliseconds(300))
        XCTAssertTrue(lists(j).isEmpty)
        h.gc.debugExpect("J")
        await run([h, j], "met") { lists(h) == ["H", "J"] && lists(j) == ["H", "J"] }
    }

    /// Leaving on purpose is not a drop: the leader is told (bye) and does not look for the guest, and the other way round the guest
    /// does not wait for a leader who left.
    func testLeavingOnPurposeIsNeverWaitedFor() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        await together(server, h, j)
        j.service.leave("test: Bea leaves")
        await run([h], "the leader hears") { lists(h) == ["H"] }
        XCTAssertFalse(h.gc.waitingFor("J"))
        XCTAssertEqual(h.gc.planLink(), .idle, "nobody to look for")
        XCTAssertNil(PartyMemory.load("J", now: Date().timeIntervalSince1970, patience: 600), "the guest's phone forgets the party")
        // and a leader who leaves
        let k = phone("K", "Cy", server)
        await together(server, h, k)
        h.service.leave("test: Ann leaves")
        await run([k], "the guest hears") { !k.gc.waitingFor("H") && k.gc.planLink() == .idle }
    }

    /// Apple ends the match in the middle of a golf round: both phones meet again and the same round goes on (nobody reloads a new
    /// match, nobody leaves, the guest's game is loaded again in the owner's lobby).
    func testAppleEndingTheMatchMidRoundKeepsTheRoundGoing() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server)
        var launches: [String: Int] = [:]
        h.service.onMatchRequested = { _ in launches["H", default: 0] += 1 }; j.service.onMatchRequested = { _ in launches["J", default: 0] += 1 }
        h.service.onReturnToLobby = {}; j.service.onReturnToLobby = {}
        await together(server, h, j)
        do { try h.service.configure(.golf); try h.service.startPartyGame() } catch { XCTFail("start: \(error.localizedDescription)"); return }
        await run([h, j], "the ready check") { j.service.partyReadyCheck }
        try? j.service.setReady(true)
        await run([h, j], "the round loading") { launches == ["H": 1, "J": 1] }
        h.service.runtimeLoaded(); j.service.runtimeLoaded()
        await run([h, j], "playing") { h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing }
        let match = h.service.lobby?.matchID
        for gc in server.end(server.rooms.last!) { gc.debugMatchFailed() }
        await run([h, j], "the round going on") {
            lists(h) == ["H", "J"] && lists(j) == ["H", "J"] && h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing
            && h.service.lobby?.competitors.count == 2 && h.service.lobby?.competitors.allSatisfy(\.loaded) == true
        }
        XCTAssertEqual(h.service.lobby?.matchID, match); XCTAssertEqual(j.service.lobby?.matchID, match)
        XCTAssertEqual(launches, ["H": 1, "J": 1], "nobody loaded a new match")
        XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [])
    }

    /// Today's field case (build 15): the guest's app was closed and reopened about 40 s before an online tennis match. It rejoined,
    /// launched tennis in seat 1, set up and played, but no move crossed: the host's game had the CPU play the guest, and the guest's
    /// game never got a ball. Here the same steps run through both lobbies, and each game's moves must reach the other game.
    func testTennisMovesCrossAfterTheGuestReopenedItsApp() async {
        let server = Server(), hb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server)
        await together(server, h, j)
        close(j, server); server.offline.remove("J")
        let jb = Bridge(), j2 = phone("J", "Bea", server, bridge: jb)
        j2.gc.debugRestore()
        await run([h, j2], "the guest back") { lists(h) == ["H", "J"] && lists(j2) == ["H", "J"] }
        await tennisMovesCross(h, hb, j2, jb)
    }
    /// The likely cause of today's case: the guest's app started again and came back as the same player before the host heard it go.
    /// Its new app numbers packets from 1, while the host still held the old app's numbers from the last match (hundreds of moves), so
    /// every new move looked old and was dropped; the CPU took over on the host and the guest got no ball. The launch id fixes it.
    func testAGuestReopenedUnnoticedStillGetsItsMovesThrough() async {
        let server = Server(), hb = Bridge(), jb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server, bridge: jb)
        await together(server, h, j)
        await tennisMovesCross(h, hb, j, jb)
        guard let first = h.service.lobby?.matchID else { return }
        // (a rally's worth, over a few seconds of game time: the host takes at most 180 packets a second from one phone)
        for burst in 0..<10 {
            for i in 0..<30 { jb.send("peer", match: first, payload: "old \(burst * 30 + i)", reliable: i % 3 == 0) }
            let before = hb.received.count
            await run([h, j], "the old app's moves") { hb.received.count >= before + 30 }
            clock += 1
        }
        h.service.leaveGame()
        await run([h, j], "back in the lobby") { h.service.lobby?.phase == .lobby && j.service.lobby?.phase == .lobby }
        // the guest's app starts again and Game Center puts it straight back into the match: the host never hears it go
        j.gc.signedIn = { false }; j.gc.appActive = { false }; j.gc.localIDOverride = "closed-J"
        let jb2 = Bridge(), j2 = phone("J", "Bea", server, bridge: jb2)
        guard let link = server.reopenInPlace("J", j2.gc) else { return XCTFail("no match to reopen into") }
        try? await j2.gc.debugAttachParty(link, leader: "H", need: ["H"])
        await run([h, j2], "the reopened guest in the lobby") { lists(j2) == ["H", "J"] }
        await tennisMovesCross(h, hb, j2, jb2)
        XCTAssertEqual(h.service.debugMoves.dropped["old sequence"], nil, "\(h.service.debugMoves.line)")
    }

    /// The same match with nobody reopening (the control: if this fails too, the bug is in the match, not the reopen).
    func testTennisMovesCrossOnAFreshParty() async {
        let server = Server(), hb = Bridge(), jb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server, bridge: jb)
        await together(server, h, j)
        await tennisMovesCross(h, hb, j, jb)
    }
    /// The leader starts online tennis, the guest taps Ready, both load and set up, and then each game sends a move.
    private func tennisMovesCross(_ h: Phone, _ hb: Bridge, _ j: Phone, _ jb: Bridge, file: StaticString = #filePath, line: UInt = #line) async {
        let hl = hb.launches.count, jl = jb.launches.count, hm = hb.received.count, jm = jb.received.count
        for p in [h, j] { p.service.setScreen(true) }
        await run([h, j], "both TVs in the lobby", file: file, line: line) { h.service.lobby?.participants.allSatisfy(\.hasScreen) == true }
        do { try h.service.configure(.tennis); try h.service.startPartyGame() } catch { XCTFail("start: \(error.localizedDescription)", file: file, line: line); return }
        await run([h, j], "the ready check", file: file, line: line) { j.service.partyReadyCheck }
        try? j.service.setReady(true)
        await run([h, j], "tennis loading on both", file: file, line: line) { hb.launches.count == hl + 1 && jb.launches.count == jl + 1 }
        h.service.runtimeLoaded(); j.service.runtimeLoaded()
        await run([h, j], "setting up", file: file, line: line) { [h, j].allSatisfy { $0.service.lobby?.phase == .calibrating || $0.service.lobby?.phase == .playing } }
        h.service.runtimeCalibrated(); j.service.runtimeCalibrated()
        await run([h, j], "playing on both", file: file, line: line) { h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing }
        guard let match = h.service.lobby?.matchID else { return }
        // each game sends its moves: a reliable call and an unreliable pose, as TennisGame.Versus does
        hb.send("peer", match: match, payload: "{\"k\":\"ready\",\"s\":0}"); hb.send("peer", match: match, payload: "P0", reliable: false)
        jb.send("peer", match: match, payload: "{\"k\":\"ready\",\"s\":1}"); jb.send("peer", match: match, payload: "P1", reliable: false)
        await run([h, j], "each game's moves reaching the other", file: file, line: line) {
            Set(jb.received.dropFirst(jm).filter { $0.kind == "peer" }.map(\.payload)) == ["{\"k\":\"ready\",\"s\":0}", "P0"]
            && Set(hb.received.dropFirst(hm).filter { $0.kind == "peer" }.map(\.payload)) == ["{\"k\":\"ready\",\"s\":1}", "P1"]
        }
    }

    // MARK: closing and reopening the app at every stage (2026-10-28 brief)

    enum Stage: String, CaseIterable { case lobby, loading, setup, playing, results }
    enum Reopen: String, CaseIterable { case guest, guestUnnoticed, host }
    private func status(_ p: Phone, _ id: String) -> PlayerStatus? { p.service.lobby?.participants.first { $0.id == id }?.status }
    private func seats(_ p: Phone) -> [String] { (p.service.lobby?.participants ?? []).map { "\($0.id):\($0.seat)" }.sorted() }
    /// A fresh party (H leads, J joined) taken to `stage` of an online tennis match.
    private func drive(_ server: Server, to stage: Stage) async -> (h: Phone, hb: Bridge, j: Phone, jb: Bridge) {
        let hb = Bridge(), jb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server, bridge: jb)
        await together(server, h, j)
        for p in [h, j] { p.service.setScreen(true) }
        await run([h, j], "both TVs in the lobby") { h.service.lobby?.participants.allSatisfy(\.hasScreen) == true }
        if stage == .lobby { return (h, hb, j, jb) }
        try? h.service.configure(.tennis); try? h.service.startPartyGame()
        await run([h, j], "the ready check") { j.service.partyReadyCheck }
        try? j.service.setReady(true)
        await run([h, j], "tennis loading") { hb.launches.count == 1 && jb.launches.count == 1 }
        h.service.runtimeLoaded()
        if stage == .loading { return (h, hb, j, jb) }
        j.service.runtimeLoaded()
        await run([h, j], "setting up") { h.service.lobby?.phase == .calibrating && j.service.lobby?.phase == .calibrating }
        if stage == .setup { return (h, hb, j, jb) }
        h.service.runtimeCalibrated(); j.service.runtimeCalibrated()
        await run([h, j], "playing") { h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing }
        if stage == .playing { return (h, hb, j, jb) }
        if let match = h.service.lobby?.matchID { hb.send("result", match: match, payload: "{\"sport\":\"tennis\",\"reason\":\"complete\",\"winner\":0}") }
        await run([h, j], "the result") { h.service.lobby?.phase == .results && j.service.lobby?.phase == .results }
        return (h, hb, j, jb)
    }
    /// One phone's app closes and opens again at `stage`. Both phones must end up agreeing on the party, its lobby and the seats. A
    /// guest back in a running match reloads it and plays on at the current point (moves cross both ways); the leader's own restart
    /// ends the match it ran, and the party is back in its lobby, together.
    private func reopen(_ who: Reopen, at stage: Stage, file: StaticString = #filePath, line: UInt = #line) async {
        let server = Server()
        let (h, hb, j, jb) = await drive(server, to: stage)
        let match = h.service.lobby?.matchID ?? ""
        let running = [.loading, .setup, .playing].contains(stage)
        if who == .host {
            close(h, server); server.offline.remove("H")
            await run([j], "\(stage): the guest sees the leader go", file: file, line: line) { !j.gc.peers.contains("H") }
            XCTAssertEqual(j.service.lobby?.ownerID, "H", "\(stage): the guest waits for its leader", file: file, line: line)
            let hb2 = Bridge(), h2 = phone("H", "Ann", server, bridge: hb2)
            h2.gc.debugRestore()
            await run([h2, j], "\(stage): the leader back, one party", file: file, line: line) {
                lists(h2) == ["H", "J"] && lists(j) == ["H", "J"] && j.service.lobby?.id == h2.service.lobby?.id && seats(j) == seats(h2)
                && j.service.lobby?.phase == .lobby
            }
            if running { XCTAssertTrue(jb.received.contains { $0.kind == "stop" }, "\(stage): the match the leader ran ended on the guest", file: file, line: line) }
            XCTAssertEqual(j.service.debugLeaves, [], "\(stage)", file: file, line: line)
            return
        }
        let jb2 = Bridge(), j2: Phone
        if who == .guestUnnoticed {
            j.gc.signedIn = { false }; j.gc.appActive = { false }; j.gc.localIDOverride = "closed-J"
            j2 = phone("J", "Bea", server, bridge: jb2)
            guard let link = server.reopenInPlace("J", j2.gc) else { return XCTFail("\(stage): no match to reopen into", file: file, line: line) }
            try? await j2.gc.debugAttachParty(link, leader: "H", need: ["H"])
        } else {
            close(j, server); server.offline.remove("J")
            j2 = phone("J", "Bea", server, bridge: jb2)
            j2.gc.debugRestore()
        }
        await run([h, j2], "\(stage) \(who): back in one party", file: file, line: line) {
            lists(h) == ["H", "J"] && lists(j2) == ["H", "J"] && j2.service.lobby?.id == h.service.lobby?.id && seats(j2) == seats(h)
        }
        XCTAssertEqual(h.service.debugLeaves, [], "\(stage) \(who)", file: file, line: line)
        guard running else { return }
        // the reopened guest gets the running match again, reloads it and sets up; the same match goes on. Both phones show the
        // leader's word on where the guest is: back while it reloads, here once it plays.
        await run([h, j2], "\(stage) \(who): the match sent again", file: file, line: line) { jb2.launches.last?.matchID == match }
        await run([h, j2], "\(stage) \(who): coming back, on both phones", file: file, line: line) { status(h, "J") == .back && status(j2, "J") == .back }
        j2.service.runtimeLoaded()
        await run([h, j2], "\(stage) \(who): loaded again", file: file, line: line) { h.service.lobby?.participants.first { $0.id == "J" }?.loaded == true }
        j2.service.runtimeCalibrated(); h.service.runtimeCalibrated()
        await run([h, j2], "\(stage) \(who): playing on", file: file, line: line) {
            h.service.lobby?.phase == .playing && j2.service.lobby?.phase == .playing && h.service.lobby?.matchID == match
            && h.service.lobby?.competitors.allSatisfy { $0.loaded && $0.calibrated } == true
        }
        await run([h, j2], "\(stage) \(who): here again, on both phones", file: file, line: line) { status(h, "J") == .here && status(j2, "J") == .here }
        let hm = hb.received.count, jm = jb2.received.count
        hb.send("peer", match: match, payload: "H move"); jb2.send("peer", match: match, payload: "J move")
        await run([h, j2], "\(stage) \(who): moves crossing", file: file, line: line) {
            jb2.received.dropFirst(jm).contains { $0.kind == "peer" && $0.payload == "H move" } && hb.received.dropFirst(hm).contains { $0.kind == "peer" && $0.payload == "J move" }
        }
        _ = jb
    }
    func testReopeningAtEveryStageKeepsOneParty() async {
        for stage in Stage.allCases { for who in Reopen.allCases { await reopen(who, at: stage); for p in phones { p.service.leave("next case"); p.gc.signedIn = { false } }; phones = [] } }
    }

    /// Three phones: the third one's match dies; the leader brings it back into the match the other two are still in.
    func testAThirdPlayerDropsAndComesBackIntoTheSameMatch() async {
        let server = Server(), h = phone("H", "Ann", server), j = phone("J", "Bea", server), k = phone("K", "Cy", server)
        await together(server, h, j)
        h.gc.debugExpect("K")
        Task { try? await k.gc.debugJoin("H", players: 3) }
        await run([h, j, k], "three together") { [h, j, k].allSatisfy { lists($0) == ["H", "J", "K"] } }
        k.gc.debugMatchFailed()
        await run([h, j, k], "the third back") { [h, j, k].allSatisfy { lists($0) == ["H", "J", "K"] } }
        XCTAssertEqual(server.rooms.count, 1, "brought back into the same match: the other two never dropped")
        XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves + k.service.debugLeaves, [])
    }

    // MARK: leaving the app and coming back (2026-11-19): the same game, the same party, no taps

    enum Who: String, CaseIterable { case host, guest }
    /// The phone leaves the app (a call, the lock button, the home swipe): it stops looking for anyone and says it is away.
    private func goAway(_ p: Phone) { p.gc.appActive = { false }; p.service.appActive = { false }; p.service.setForeground(false) }
    /// The app is open again: nothing but what iOS itself does (no tap).
    private func comeBack(_ p: Phone) {
        p.gc.appActive = { true }; p.service.appActive = { true }; p.service.setForeground(true); p.gc.appBecameActive()
    }
    /// Seconds of the lobbies' time with one phone away (each phone's link still runs in real time meanwhile).
    private func wait(_ ps: [Phone], seconds: Double) async {
        for _ in 0..<Int(seconds / 0.25) { clock += 0.25; for p in ps { p.service.update() }; try? await Task.sleep(for: .milliseconds(5)) }
    }
    private func movesCross(_ h: Phone, _ hb: Bridge, _ j: Phone, _ jb: Bridge, _ match: String, _ what: String,
                            file: StaticString = #filePath, line: UInt = #line) async {
        let hm = hb.received.count, jm = jb.received.count
        hb.send("peer", match: match, payload: "H move"); jb.send("peer", match: match, payload: "J move")
        await run([h, j], "\(what): moves crossing", file: file, line: line) {
            jb.received.dropFirst(jm).contains { $0.kind == "peer" && $0.payload == "H move" } && hb.received.dropFirst(hm).contains { $0.kind == "peer" && $0.payload == "J move" }
        }
    }
    /// What this phone's game was last told about `id`: suspended (away, the CPU on their side) or not.
    private func suspended(_ b: Bridge, _ id: String) -> Bool {
        b.received.last { ($0.kind == "suspend" || $0.kind == "resumePeer") && $0.payload == id }?.kind == "suspend"
    }
    /// Two strangers Game Center paired for online tennis, playing.
    private func quickTennis(_ server: Server) async -> (h: Phone, hb: Bridge, j: Phone, jb: Bridge) {
        let hb = Bridge(), jb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server, bridge: jb)
        for p in [h, j] { p.service.setScreen(true); try? p.service.connect(using: p.gc, quick: .tennis) }
        let (lh, lj) = server.pairQuick("H", h.gc, "J", j.gc)
        h.gc.debugAttachQuick(lh); j.gc.debugAttachQuick(lj)
        await run([h, j], "quick tennis loading on both") { hb.launches.count == 1 && jb.launches.count == 1 }
        h.service.runtimeLoaded(); j.service.runtimeLoaded()
        await run([h, j], "setting up") { [h, j].allSatisfy { $0.service.lobby?.phase == .calibrating || $0.service.lobby?.phase == .playing } }
        h.service.runtimeCalibrated(); j.service.runtimeCalibrated()
        await run([h, j], "playing") { h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing }
        return (h, hb, j, jb)
    }

    /// One player of a quick match leaves the app mid-match and Apple ends the match under both phones (error 4). Before: the match was
    /// over for both ("The online match lost its connection."), with nothing to go back to. Now the other phone plays on, the one away
    /// does nothing, and when it opens again both meet in the owner's group, the same match goes on, and each player is "here".
    private func quickAway(_ who: Who, file: StaticString = #filePath, line: UInt = #line) async {
        let server = Server()
        let (h, hb, j, jb) = await quickTennis(server)
        let match = h.service.lobby?.matchID ?? "", lobby = h.service.lobby?.id
        XCTAssertTrue(h.gc.quickLinked && j.gc.quickLinked, "\(who): the link keeps the quick match", file: file, line: line)
        XCTAssertFalse(h.service.isParty || j.service.isParty, "\(who): a quick match is no friends' party", file: file, line: line)
        let away = who == .host ? h : j, stays = who == .host ? j : h, awayID = who == .host ? "H" : "J"
        goAway(away)
        await run([h, j], "\(who) away: the other phone hears it", file: file, line: line) {
            who == .host ? suspended(jb, "H") : h.service.lobby?.participants.first { $0.id == "J" }?.paused == true
        }
        for gc in server.end(server.rooms.last!) { gc.debugMatchFailed() }
        await wait([h, j], seconds: 10)
        XCTAssertEqual(stays.service.lobby?.phase, .playing, "\(who) away: the match goes on on the other phone", file: file, line: line)
        XCTAssertEqual(stays.service.lobby?.matchID, match, file: file, line: line)
        XCTAssertEqual(stays.service.lobby?.ownerID, "H", "\(who) away: nobody takes the match over", file: file, line: line)
        if case .wait = away.gc.planLink() {} else { XCTFail("\(who) away: a phone in the background looks for nobody: \(away.gc.planLink())", file: file, line: line) }
        comeBack(away)
        await run([h, j], "\(who) back: the same quick match, together, here", file: file, line: line) {
            lists(h) == ["H", "J"] && lists(j) == ["H", "J"] && h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing
            && status(h, awayID) == .here && status(j, awayID) == .here && !suspended(who == .host ? jb : hb, awayID)
        }
        XCTAssertEqual(h.service.lobby?.matchID, match, file: file, line: line); XCTAssertEqual(j.service.lobby?.matchID, match, file: file, line: line)
        XCTAssertEqual(h.service.lobby?.id, lobby, file: file, line: line)
        XCTAssertEqual(hb.launches.count + jb.launches.count, 2, "\(who): nobody loaded a new match", file: file, line: line)
        XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [], "\(who)", file: file, line: line)
        XCTAssertFalse(h.service.isParty || j.service.isParty, "\(who): still a quick match, not a party", file: file, line: line)
        await movesCross(h, hb, j, jb, match, "\(who) back", file: file, line: line)
    }
    func testAQuickMatchHostLeavingTheAppComesBackIntoTheSameMatch() async { await quickAway(.host) }

    /// 12-02 (Adnan: "make sure no one is playing on an unbearable delay unless they are specifically inviting ppl"): two strangers
    /// paired by quick play on a 400 ms round trip never start their tennis match: the owner hears the guest's check, tells it, and
    /// neither plays the other again for a while.
    func testAQuickTennisMatchOnAnUnbearableDelayNeverStarts() async {
        let server = Server()
        let hb = Bridge(), jb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server, bridge: jb)
        for p in [h, j] { p.service.setScreen(true); try? p.service.connect(using: p.gc, quick: .tennis) }
        let (lh, lj) = server.pairQuick("H", h.gc, "J", j.gc)
        for l in [lh, lj] { l.delay = 0.2; l.now = { [unowned self] in clock } }
        h.gc.debugAttachQuick(lh); j.gc.debugAttachQuick(lj)
        for _ in 0..<700 { clock += 0.02; h.service.update(); j.service.update(); try? await Task.sleep(for: .milliseconds(2)) }
        XCTAssertEqual(hb.launches.count + jb.launches.count, 0, "no match on a 400 ms round trip")
        XCTAssertTrue(h.service.avoiding("J"), "the owner turned the guest down")
        XCTAssertTrue(j.service.debugLeaves.contains { $0.contains("too slow") }, "the guest left to look again: \(j.service.debugLeaves)")
        XCTAssertTrue(j.service.avoiding("H"), "and never pairs with the same owner again for a while")
    }
    /// The same two on a usual connection: the check passes in about a second and the match starts; the lobby shows the round trip.
    func testAQuickTennisMatchOnAUsualConnectionChecksThenStarts() async {
        let server = Server()
        let hb = Bridge(), jb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server, bridge: jb)
        for p in [h, j] { p.service.setScreen(true); try? p.service.connect(using: p.gc, quick: .tennis) }
        let (lh, lj) = server.pairQuick("H", h.gc, "J", j.gc)
        for l in [lh, lj] { l.delay = 0.03; l.now = { [unowned self] in clock } }
        h.gc.debugAttachQuick(lh); j.gc.debugAttachQuick(lj)
        var rtt: Int?
        await run([h, j], "quick tennis loading after the connection check") {
            if rtt == nil { rtt = h.service.lobby?.participants.first { $0.id == "J" }?.rttMs }
            return hb.launches.count == 1 && jb.launches.count == 1
        }
        XCTAssertNotNil(rtt, "the owner heard the guest's round trip before the start")
        XCTAssertLessThan(rtt ?? 999, 150)
        XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [])
    }
    /// A friends' party is never turned down for its delay (Adnan: "unless they are specifically inviting ppl"): only quick play checks.
    func testAFriendsPartyIsNeverCheckedForDelay() {
        let h = phone("H", "Ann", Server())
        XCTAssertFalse(h.service.quickDelayChecked, "no lobby")
        try? h.service.createOnlineLobby()
        XCTAssertFalse(h.service.quickDelayChecked, "a lobby that is not quick play")
    }
    func testAQuickMatchGuestLeavingTheAppComesBackIntoTheSameMatch() async { await quickAway(.guest) }

    /// Leaving a quick match on purpose is the end of it: the other phone is told (it never waits), nothing comes back by itself, and
    /// nothing of it is kept for a relaunch.
    func testLeavingAQuickMatchOnPurposeEndsItsLink() async {
        let server = Server()
        let (h, _, j, _) = await quickTennis(server)
        XCTAssertNil(PartyMemory.load("J", now: Date().timeIntervalSince1970, patience: 600), "a quick match is never kept for a relaunch")
        j.service.leave("test: Bea leaves the quick match")
        XCTAssertFalse(j.gc.quickLinked); XCTAssertEqual(j.gc.planLink(), .idle)
        await run([h], "the owner hears") { !h.gc.peers.contains("J") && !h.gc.waitingFor("J") }
        XCTAssertEqual(h.gc.planLink(), .idle, "nobody to look for")
    }

    /// A friends' party, in the Plaza (`inGame` false) or in a running tennis match: one phone leaves the app, Apple ends the party's
    /// match under both phones, and the phone comes back. The party, its lobby and the match are the same; nobody left; nobody tapped.
    private func partyAway(_ who: Who, inGame: Bool, file: StaticString = #filePath, line: UInt = #line) async {
        let server = Server()
        let (h, hb, j, jb) = await drive(server, to: inGame ? .playing : .lobby)
        let match = h.service.lobby?.matchID ?? "", lobby = h.service.lobby?.id
        let away = who == .host ? h : j, stays = who == .host ? j : h, awayID = who == .host ? "H" : "J"
        let what = "\(who) away \(inGame ? "in a game" : "in the Plaza")"
        goAway(away)
        if inGame {
            await run([h, j], "\(what): the other phone hears it", file: file, line: line) {
                who == .host ? suspended(jb, "H") : h.service.lobby?.participants.first { $0.id == "J" }?.paused == true
            }
        }
        for gc in server.end(server.rooms.last!) { gc.debugMatchFailed() }
        await wait([h, j], seconds: 10)
        XCTAssertEqual(stays.service.lobby?.ownerID, "H", "\(what): the party keeps its leader", file: file, line: line)
        XCTAssertEqual(stays.service.lobby?.phase, inGame ? .playing : .lobby, "\(what): the other phone carries on", file: file, line: line)
        if case .wait = away.gc.planLink() {} else { XCTFail("\(what): a phone in the background looks for nobody: \(away.gc.planLink())", file: file, line: line) }
        comeBack(away)
        await run([h, j], "\(what): back, the same party", file: file, line: line) {
            lists(h) == ["H", "J"] && lists(j) == ["H", "J"] && j.service.lobby?.id == lobby && h.service.lobby?.id == lobby
            && h.service.lobby?.phase == (inGame ? .playing : .lobby) && j.service.lobby?.phase == (inGame ? .playing : .lobby)
            && (!inGame || status(h, awayID) == .here && status(j, awayID) == .here && !suspended(who == .host ? jb : hb, awayID))
        }
        XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [], what, file: file, line: line)
        XCTAssertTrue(h.service.isParty && j.service.isParty, what, file: file, line: line)
        guard inGame else { return }
        XCTAssertEqual(h.service.lobby?.matchID, match, file: file, line: line); XCTAssertEqual(j.service.lobby?.matchID, match, file: file, line: line)
        XCTAssertEqual(hb.launches.count + jb.launches.count, 2, "\(what): nobody loaded a new match", file: file, line: line)
        await movesCross(h, hb, j, jb, match, what, file: file, line: line)
    }
    func testAPartyHostLeavingTheAppInThePlazaIsBackInTheSameParty() async { await partyAway(.host, inGame: false) }
    func testAPartyGuestLeavingTheAppInThePlazaIsBackInTheSameParty() async { await partyAway(.guest, inGame: false) }
    func testAPartyHostLeavingTheAppMidGameIsBackInTheSameGame() async { await partyAway(.host, inGame: true) }
    func testAPartyGuestLeavingTheAppMidGameIsBackInTheSameGame() async { await partyAway(.guest, inGame: true) }

    // MARK: every sport, a party and a quick match, every way in and out (2026-11-19 mock online matrix)

    enum Kind: String, CaseIterable { case party, quick }
    enum Scenario: String, CaseIterable { case play, hostAway, guestAway, guestReopens, hostReopens, guestLeavesGame, resultThenLobby }
    /// Two phones in a running match of `sport`: a friends' party (invite + Join, the leader starts, the guest taps Ready) or a quick match
    /// Game Center paired (it readies and starts by itself). Both load (tennis: both set up) and play.
    private func startMatch(_ sport: MultiplayerSport, _ kind: Kind, _ server: Server, file: StaticString = #filePath, line: UInt = #line) async -> (h: Phone, hb: Bridge, j: Phone, jb: Bridge)? {
        let hb = Bridge(), jb = Bridge(), h = phone("H", "Ann", server, bridge: hb), j = phone("J", "Bea", server, bridge: jb)
        for p in [h, j] { p.service.setScreen(true) }
        if kind == .party {
            await together(server, h, j, file: file, line: line)
            await run([h, j], "\(sport) party: both TVs in the lobby", file: file, line: line) { h.service.lobby?.participants.allSatisfy(\.hasScreen) == true }
            do { try h.service.configure(sport); try h.service.startPartyGame() } catch { XCTFail("\(sport) party start: \(error.localizedDescription)", file: file, line: line); return nil }
            await run([h, j], "\(sport) party: the ready check", file: file, line: line) { j.service.partyReadyCheck }
            try? j.service.setReady(true)
        } else {
            for p in [h, j] { try? p.service.connect(using: p.gc, quick: sport) }
            let (lh, lj) = server.pairQuick("H", h.gc, "J", j.gc)
            h.gc.debugAttachQuick(lh); j.gc.debugAttachQuick(lj)
        }
        await run([h, j], "\(sport) \(kind): loading on both", file: file, line: line) { hb.launches.count == 1 && jb.launches.count == 1 }
        XCTAssertEqual(hb.launches.first?.sport, sport.rawValue, file: file, line: line)
        h.service.runtimeLoaded(); j.service.runtimeLoaded()
        if sport == .tennis {
            await run([h, j], "\(sport) \(kind): setting up", file: file, line: line) { [h, j].allSatisfy { $0.service.lobby?.phase == .calibrating || $0.service.lobby?.phase == .playing } }
            h.service.runtimeCalibrated(); j.service.runtimeCalibrated()
        }
        await run([h, j], "\(sport) \(kind): playing on both", file: file, line: line) { h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing }
        return (h, hb, j, jb)
    }
    /// The running match's traffic, each way: the guest's input reaches the host's game, the host's snapshot the guest's game, and each
    /// game's moves the other game.
    private func traffic(_ h: Phone, _ hb: Bridge, _ j: Phone, _ jb: Bridge, _ match: String, _ what: String, file: StaticString = #filePath, line: UInt = #line) async {
        let hm = hb.received.count, jm = jb.received.count, tag = UUID().uuidString.prefix(6)
        jb.send("input", match: match, payload: "{\"J\":\"\(tag)\"}"); hb.send("snapshot", match: match, payload: "{\"H\":\"\(tag)\"}")
        hb.send("peer", match: match, payload: "H \(tag)"); jb.send("peer", match: match, payload: "J \(tag)")
        await run([h, j], "\(what): input, snapshot and moves crossing", file: file, line: line) {
            hb.received.dropFirst(hm).contains { $0.kind == "input" && $0.payload == "{\"J\":\"\(tag)\"}" }
            && jb.received.dropFirst(jm).contains { $0.kind == "snapshot" && $0.payload == "{\"H\":\"\(tag)\"}" }
            && jb.received.dropFirst(jm).contains { $0.kind == "peer" && $0.payload == "H \(tag)" }
            && hb.received.dropFirst(hm).contains { $0.kind == "peer" && $0.payload == "J \(tag)" }
        }
    }
    /// One case of the matrix. Returns "n/a: why" when the case does not apply.
    private func scenario(_ sport: MultiplayerSport, _ kind: Kind, _ sc: Scenario, file: StaticString = #filePath, line: UInt = #line) async -> String? {
        let what = "\(sport) \(kind) \(sc)"
        if kind == .quick, sc == .guestReopens || sc == .hostReopens { return "n/a: a quick match is not kept across a relaunch" }
        let server = Server()
        guard let (h, hb, j, jb) = await startMatch(sport, kind, server, file: file, line: line) else { return nil }
        let match = h.service.lobby?.matchID ?? "", lobby = h.service.lobby?.id
        switch sc {
        case .play:
            await traffic(h, hb, j, jb, match, what, file: file, line: line)
        case .hostAway, .guestAway:
            let away = sc == .hostAway ? h : j, stays = sc == .hostAway ? j : h, awayID = sc == .hostAway ? "H" : "J"
            goAway(away)
            await run([h, j], "\(what): the other phone hears it", file: file, line: line) {
                sc == .hostAway ? suspended(jb, "H") : h.service.lobby?.participants.first { $0.id == "J" }?.paused == true
            }
            for gc in server.end(server.rooms.last!) { gc.debugMatchFailed() }
            await wait([h, j], seconds: 10)
            XCTAssertEqual(stays.service.lobby?.phase, .playing, "\(what): the match goes on on the other phone", file: file, line: line)
            XCTAssertEqual(stays.service.lobby?.ownerID, "H", "\(what): nobody takes over", file: file, line: line)
            comeBack(away)
            await run([h, j], "\(what): back in the same match, here", file: file, line: line) {
                lists(h) == ["H", "J"] && lists(j) == ["H", "J"] && h.service.lobby?.phase == .playing && j.service.lobby?.phase == .playing
                && status(h, awayID) == .here && status(j, awayID) == .here && !suspended(sc == .hostAway ? jb : hb, awayID)
            }
            XCTAssertEqual(h.service.lobby?.matchID, match, what, file: file, line: line); XCTAssertEqual(j.service.lobby?.matchID, match, what, file: file, line: line)
            XCTAssertEqual(hb.launches.count + jb.launches.count, 2, "\(what): nobody loaded a new match", file: file, line: line)
            XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [], what, file: file, line: line)
            await traffic(h, hb, j, jb, match, what, file: file, line: line)
        case .guestReopens:
            close(j, server); server.offline.remove("J")
            let jb2 = Bridge(), j2 = phone("J", "Bea", server, bridge: jb2)
            j2.service.setScreen(true); j2.gc.debugRestore()
            await run([h, j2], "\(what): back in one party", file: file, line: line) { lists(h) == ["H", "J"] && lists(j2) == ["H", "J"] && j2.service.lobby?.id == lobby }
            if sport == .bowling {
                // (bowling cannot bring a game back to its frame yet: the reopened bowler sits this game out and plays the next)
                await run([h, j2], "\(what): out of this game, still in the party", file: file, line: line) {
                    h.service.lobby?.participants.first { $0.id == "J" }?.seat == -1 && status(h, "J") == .gone
                }
            } else {
                await run([h, j2], "\(what): the match sent again", file: file, line: line) { jb2.launches.last?.matchID == match }
                j2.service.runtimeLoaded()
                if sport == .tennis {
                    await run([h, j2], "\(what): loaded again", file: file, line: line) { h.service.lobby?.participants.first { $0.id == "J" }?.loaded == true }
                    j2.service.runtimeCalibrated()
                }
                await run([h, j2], "\(what): playing on, the same match", file: file, line: line) {
                    h.service.lobby?.phase == .playing && j2.service.lobby?.phase == .playing && h.service.lobby?.matchID == match
                    && h.service.lobby?.competitors.allSatisfy { $0.loaded && (sport != .tennis || $0.calibrated) } == true && status(h, "J") == .here
                }
                await traffic(h, hb, j2, jb2, match, what, file: file, line: line)
            }
            XCTAssertEqual(h.service.debugLeaves, [], what, file: file, line: line)
        case .hostReopens:
            close(h, server); server.offline.remove("H")
            await run([j], "\(what): the guest sees the leader go", file: file, line: line) { !j.gc.peers.contains("H") }
            let hb2 = Bridge(), h2 = phone("H", "Ann", server, bridge: hb2)
            h2.service.setScreen(true); h2.gc.debugRestore()
            await run([h2, j], "\(what): the leader back, one party, in its lobby", file: file, line: line) {
                lists(h2) == ["H", "J"] && lists(j) == ["H", "J"] && j.service.lobby?.id == h2.service.lobby?.id && j.service.lobby?.phase == .lobby
            }
            XCTAssertTrue(jb.received.contains { $0.kind == "stop" }, "\(what): the match the leader ran ended on the guest", file: file, line: line)
            XCTAssertEqual(j.service.debugLeaves, [], what, file: file, line: line)
        case .guestLeavesGame:
            j.service.leaveGame()
            if kind == .party {
                await run([h, j], "\(what): both back in the party's lobby", file: file, line: line) {
                    h.service.lobby?.phase == .lobby && j.service.lobby?.phase == .lobby && lists(h) == ["H", "J"] && lists(j) == ["H", "J"]
                }
                XCTAssertTrue(h.service.isParty && j.service.isParty, "\(what): still a party", file: file, line: line)
                XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [], what, file: file, line: line)
            } else {
                XCTAssertNil(j.service.lobby, "\(what): the guest is out of the quick match", file: file, line: line)
                await run([h], "\(what): the host is told, and waits for nobody", file: file, line: line) {
                    !h.gc.peers.contains("J") && !h.gc.waitingFor("J") && h.gc.planLink() == .idle
                }
            }
        case .resultThenLobby:
            hb.send("result", match: match, payload: "{\"sport\":\"\(sport.rawValue)\",\"reason\":\"complete\",\"winner\":0}")
            await run([h, j], "\(what): the result on both", file: file, line: line) { h.service.lobby?.phase == .results && j.service.lobby?.phase == .results }
            try? j.service.requestReturnToLobby()
            await run([h, j], "\(what): back in the lobby together", file: file, line: line) {
                h.service.lobby?.phase == .lobby && j.service.lobby?.phase == .lobby && lists(h) == ["H", "J"] && lists(j) == ["H", "J"]
            }
            XCTAssertEqual(h.service.debugLeaves + j.service.debugLeaves, [], what, file: file, line: line)
        }
        return nil
    }
    private func matrix(_ sport: MultiplayerSport, file: StaticString = #filePath, line: UInt = #line) async {
        var rows: [String] = []
        for kind in Kind.allCases { for sc in Scenario.allCases {
            let before = testRun?.totalFailureCount ?? 0
            let note = await scenario(sport, kind, sc, file: file, line: line)
            let failed = (testRun?.totalFailureCount ?? 0) > before
            rows.append("MATRIX \(sport.rawValue) \(kind.rawValue) \(sc.rawValue): \(note ?? (failed ? "FAIL" : "PASS"))")
            for p in phones { p.service.leave("next case"); p.gc.signedIn = { false }; (p.gc.matchmaker as? Maker)?.cancel() }
            phones = []
        } }
        print(rows.joined(separator: "\n"))
    }
    func testMockOnlineMatrixTennis() async { await matrix(.tennis) }
    func testMockOnlineMatrixGolf() async { await matrix(.golf) }
    func testMockOnlineMatrixBowling() async { await matrix(.bowling) }
}
