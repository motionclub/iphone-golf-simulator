import Foundation
import Network

/// 12-01 (Adnan: "add something to where it shows you ppl near u to play locally and then u can choose who to invite, not just pop up
/// a join on the other persons screen. local play, then show whos near"): every phone with the app open says it is here over Bonjour
/// (peer-to-peer Wi-Fi, so no shared network is needed: only Wi-Fi turned on), and lists the phones near it. The host of a LOCAL PLAY
/// game picks who to invite; only that phone is asked "Adnan invites you to play golf", and its answer comes back to the host.
/// One small TCP exchange per invite: invite → answer, then the link closes. The game itself runs on LocalMultiplayerTransport.
@MainActor
final class NearbyPresence {
    enum Status: Equatable {
        /// On a menu, free to be invited.
        case free
        /// Hosting a nearby game of this sport; `lobby` is its Bonjour service name (anyone near can join it).
        case hosting(sport: String, lobby: String)
        /// In a game or a lobby already.
        case busy
        var txt: String {
            switch self {
            case .free: return "free"
            case .busy: return "busy"
            case .hosting(let sport, _): return "host:" + sport
            }
        }
    }
    struct Person: Identifiable, Equatable {
        var id: String
        var name: String
        var status: Status
        var endpoint: NWEndpoint
        static func == (a: Person, b: Person) -> Bool { a.id == b.id && a.name == b.name && a.status == b.status }
    }
    struct Invite: Codable, Equatable, Identifiable {
        var id = UUID().uuidString
        /// The inviting phone (its presence id) and player name.
        var from: String
        var name: String
        var sport: String
        /// The host's game: its Bonjour service name (LocalMultiplayerTransport.serviceName), dialled directly.
        var lobby: String
        var version = MultiplayerPacket.version
    }
    private struct Message: Codable { var invite: Invite?; var answer: Bool?; var inviteID: String? }

    static let service = "_motionnear._tcp"
    let id = UUID().uuidString
    private(set) var people: [Person] = []
    var onPeople: (([Person]) -> Void)?
    /// An invite for this phone arrived (answer it with `answer`).
    var onInvite: ((Invite) -> Void)?
    /// The answer to an invite this phone sent: invite id, accepted. A phone that never answered (gone, or the invite timed out) is false.
    var onAnswer: ((String, Bool) -> Void)?
    var onError: ((Error) -> Void)?
    private var listener: NWListener?
    private var browser: NWBrowser?
    private let queue = DispatchQueue(label: "MotionClub.nearby.presence")
    private var name = "Player"
    private var status: Status = .free
    private var generation = 0
    /// Invites this phone received and has not answered yet (their links wait for the answer).
    private var waiting: [String: NWConnection] = [:]
    /// Invites this phone sent, waiting for an answer.
    private var sent: [String: NWConnection] = [:]
    /// How long an invite waits for its answer.
    static var answerSeconds = 60.0
    var running: Bool { listener != nil }

    private func parameters() -> NWParameters {
        let p = NWParameters(tls: nil, tcp: NWProtocolTCP.Options()); p.includePeerToPeer = true
        return p
    }
    static func serviceName(_ name: String, id: String) -> String { LocalMultiplayerTransport.advertisedName(name, token: id) }
    private func txt() -> NWTXTRecord {
        var t = ["s": status.txt, "v": String(MultiplayerPacket.version)]
        if case .hosting(_, let lobby) = status, lobby.utf8.count <= 200 { t["l"] = lobby }
        return NWTXTRecord(t)
    }

    /// Say this phone is here (and listen for invites), and look for the others.
    func start(name: String, status: Status) {
        guard listener == nil else { update(name: name, status: status); return }
        generation += 1; let epoch = generation
        self.name = name; self.status = status
        guard let l = try? NWListener(using: parameters()) else { return }
        l.service = NWListener.Service(name: Self.serviceName(name, id: id), type: Self.service, txtRecord: txt().data)
        l.newConnectionHandler = { [weak self] c in Task { @MainActor in
            guard let self, self.generation == epoch else { c.cancel(); return }
            c.start(queue: self.queue); self.receiveInvite(on: c, epoch: epoch)
        } }
        l.stateUpdateHandler = { [weak self] state in
            if case .failed(let e) = state { Task { @MainActor [weak self] in
                guard let self, self.generation == epoch else { return }
                // (iOS can take a sleeping app's listener away: say we are here again)
                self.listener = nil; let (n, s) = (self.name, self.status); self.stopBrowsing(); self.start(name: n, status: s); self.onError?(e)
            } }
        }
        listener = l; l.start(queue: queue)
        let b = NWBrowser(for: .bonjourWithTXTRecord(type: Self.service, domain: nil), using: parameters())
        b.browseResultsChangedHandler = { [weak self] results, _ in
            let found = results.compactMap { r -> Person? in
                guard case .service(let service, _, _, _) = r.endpoint else { return nil }
                let parts = service.components(separatedBy: "~")
                guard parts.count >= 2, let pid = parts.last, UUID(uuidString: pid) != nil else { return nil }
                let t: NWTXTRecord? = { if case .bonjour(let t) = r.metadata { return t }; return nil }()
                let s = t?["s"] ?? "free"
                let status: Status = s == "busy" ? .busy : s.hasPrefix("host:") ? .hosting(sport: String(s.dropFirst(5)), lobby: t?["l"] ?? "") : .free
                return Person(id: pid, name: parts.dropLast().joined(separator: "~"), status: status, endpoint: r.endpoint)
            }
            Task { @MainActor in
                guard let self, self.generation == epoch else { return }
                self.people = Self.merge(found.filter { $0.id != self.id })
                self.onPeople?(self.people)
            }
        }
        browser = b; b.start(queue: queue)
    }
    /// One entry per phone, sorted by name (Bonjour can list a phone on two interfaces).
    static func merge(_ found: [Person]) -> [Person] {
        var seen = Set<String>(); var out: [Person] = []
        for p in found where seen.insert(p.id).inserted { out.append(p) }
        return out.sorted { ($0.name.lowercased(), $0.id) < ($1.name.lowercased(), $1.id) }
    }
    func update(name: String, status: Status) {
        guard let listener, name != self.name || status != self.status else { return }
        self.name = name; self.status = status
        listener.service = NWListener.Service(name: Self.serviceName(name, id: id), type: Self.service, txtRecord: txt().data)
    }
    private func stopBrowsing() { browser?.cancel(); browser = nil }
    func stop() {
        generation += 1
        listener?.cancel(); listener = nil; stopBrowsing(); people = []; onPeople?([])
        waiting.values.forEach { $0.cancel() }; waiting.removeAll()
        sent.values.forEach { $0.cancel() }; sent.removeAll()
    }

    // MARK: invites

    /// Ask that phone to join this phone's game. Returns the invite's id; the answer comes to `onAnswer`.
    @discardableResult func invite(_ person: Person, sport: String, lobby: String) -> String { invite(at: person.endpoint, sport: sport, lobby: lobby) }
    @discardableResult func invite(at endpoint: NWEndpoint, sport: String, lobby: String) -> String {
        let invite = Invite(from: id, name: name, sport: sport, lobby: lobby)
        let c = NWConnection(to: endpoint, using: parameters()); sent[invite.id] = c
        let epoch = generation
        c.stateUpdateHandler = { [weak self] state in Task { @MainActor in
            guard let self, self.generation == epoch else { return }
            switch state {
            case .ready:
                Self.write(Message(invite: invite), on: c)
                Self.read(c) { [weak self] message in
                    guard let self, self.generation == epoch, self.sent.removeValue(forKey: invite.id) != nil else { return }
                    c.cancel(); self.onAnswer?(invite.id, message?.answer == true)
                }
            case .failed, .cancelled:
                if self.sent.removeValue(forKey: invite.id) != nil { self.onAnswer?(invite.id, false) }
            default: break
            }
        } }
        c.start(queue: queue)
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(Self.answerSeconds + 5))
            guard let self, self.generation == epoch, let c = self.sent.removeValue(forKey: invite.id) else { return }
            c.cancel(); self.onAnswer?(invite.id, false)
        }
        return invite.id
    }
    private func receiveInvite(on c: NWConnection, epoch: Int) {
        Self.read(c) { [weak self] message in
            guard let self, self.generation == epoch, let invite = message?.invite, invite.version == MultiplayerPacket.version,
                  UUID(uuidString: invite.from) != nil, invite.from != self.id, invite.name.count <= 60, invite.lobby.utf8.count <= 200 else { c.cancel(); return }
            self.waiting[invite.id] = c
            self.onInvite?(invite)
            Task { @MainActor [weak self] in
                try? await Task.sleep(for: .seconds(Self.answerSeconds))
                guard let self, self.generation == epoch, self.waiting[invite.id] != nil else { return }
                self.answer(invite.id, accept: false)
            }
        }
    }
    /// Say yes or no to an invite this phone received (the inviter's list shows it).
    func answer(_ inviteID: String, accept: Bool) {
        guard let c = waiting.removeValue(forKey: inviteID) else { return }
        Self.write(Message(answer: accept, inviteID: inviteID), on: c, thenClose: true)
    }

    // MARK: framing (4-byte length, JSON), as LocalMultiplayerTransport frames

    private static func write(_ m: Message, on c: NWConnection, thenClose: Bool = false) {
        guard let body = try? JSONEncoder().encode(m) else { return }
        let n = UInt32(body.count)
        var framed = Data([UInt8((n >> 24) & 255), UInt8((n >> 16) & 255), UInt8((n >> 8) & 255), UInt8(n & 255)]); framed.append(body)
        c.send(content: framed, completion: .contentProcessed { _ in if thenClose { DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { c.cancel() } } })
    }
    private static func read(_ c: NWConnection, _ done: @escaping @MainActor (Message?) -> Void) {
        c.receive(minimumIncompleteLength: 4, maximumLength: 4) { head, _, _, error in
            guard error == nil, let head, head.count == 4 else { Task { @MainActor in done(nil) }; return }
            let n = head.reduce(0) { ($0 << 8) | Int($1) }
            guard n > 0, n <= 4096 else { Task { @MainActor in done(nil) }; return }
            c.receive(minimumIncompleteLength: n, maximumLength: n) { body, _, _, error in
                let m = error == nil ? body.flatMap { try? JSONDecoder().decode(Message.self, from: $0) } : nil
                Task { @MainActor in done(m) }
            }
        }
    }
    #if DEBUG
    /// Tests: the invite listener's port (loopback invites).
    var debugPort: UInt16? { listener?.port?.rawValue }
    #endif
}
