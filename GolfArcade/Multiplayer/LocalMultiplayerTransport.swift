import Foundation
import Network

@MainActor
final class LocalMultiplayerTransport: RejoiningTransport {
    /// `screen`: phone casting, the host is the game's screen (it plays no one, so `players` counts it too).
    /// `open`: the lobby is still gathering players (no match under way); an older host that says nothing counts as open.
    struct DiscoveredLobby: Identifiable { var id: String; var name: String; var endpoint: NWEndpoint; var sport: String = "tennis"; var players: Int = 1; var screen = false; var open = true
        /// How many can play in it (12-03: tennis doubles takes four); nil from older builds (tennis: two).
        var room: Int? = nil
    }
    let localID = UUID().uuidString
    var peers: [String] { Array(connections.keys) }
    var onData: ((Data, String) -> Void)?
    var onPeersChanged: (() -> Void)?
    var onError: ((Error) -> Void)?
    var onDiscovery: (([DiscoveredLobby]) -> Void)?
    /// 11-27: the browser or listener came up (`.ready`): Local Network is allowed, whatever an earlier -65570 said.
    var onReady: (() -> Void)?
    private var listener: NWListener?
    private var browser: NWBrowser?
    private var connections: [String: NWConnection] = [:]
    private var pending: [UUID: NWConnection] = [:]
    private let queue = DispatchQueue(label: "MotionClub.multiplayer.local")
    private let service = "_motionparty._tcp"
    private var advertisedHost = "Friends"
    private var advertisedMetadata = ""
    private var registered = false
    private var pendingMetadata: (String,Int,Bool,Bool)?
    /// The advertised room (DiscoveredLobby.room), kept with the metadata above.
    private var advertisedRoom: Int?
    /// What the lobby last advertised (a listener started again advertises the same).
    private var lastMetadata: (String,Int,Bool,Bool) = ("tennis",1,false,true)
    private var host = false
    /// This phone runs a lobby (from host() until disconnect()): its listener is kept up, started again if it fails.
    private var hosting = false
    private var generation = 0
    private var sending: Set<String> = []
    private var outbound: [String: [Data]] = [:]
    private var latest: [String: Data] = [:]
    /// `udp`: the host's datagram port (see "Datagrams" below); an older phone sends none and everything stays on TCP.
    /// `hb`: this phone sends link heartbeats (empty frames, 11-30) and understands them; an older phone gets none (it would hang up).
    private struct Hello: Codable { var id: String; var version: Int; var token: String; var reason: String?; var udp: UInt16?; var hb: Bool? }
    // Datagrams (P3): the 30 Hz pose and the other unreliable packets (pings, heartbeats) go over UDP, so one lost packet is just
    // lost instead of stalling everything behind it on TCP. Lobby, hit and point messages stay on TCP. The host listens on a UDP port
    // (no Bonjour service of its own) and names it in its TCP hello; the guest sends a datagram hello (its id and the lobby secret)
    // every half second, which the host answers. A peer counts as reachable by datagram only while one has arrived from it in the
    // last `datagramQuiet` seconds; otherwise unreliable packets fall back to TCP (a network that blocks UDP still plays).
    private var udpListener: NWListener?
    private var udpPort: UInt16?
    private var datagrams: [String: NWConnection] = [:]
    private var unclaimed: [ObjectIdentifier: NWConnection] = [:]
    private var datagramHeard: [String: Double] = [:]
    static let datagramLimit = 1200, datagramQuiet = 1.5
    private enum Datagram: UInt8 { case hello = 1, packet = 2 }
    /// Diagnostics and tests: unreliable packets sent and received as datagrams.
    private(set) var datagramsSent = 0, datagramsReceived = 0

    // MARK: staying connected (11-30)
    // Adnan: "Local play keeps disconnecting the person who joined." A guest that has been in the lobby once now dials its host
    // again whenever the link breaks, in the lobby too (it used to only mid-match, so a blip while the host picked a course was
    // the end of it), for `rejoinSeconds`; meanwhile `rejoining` says so and the service keeps the guest's lobby, seat and match.
    // Both ends send an empty frame every `heartbeatSeconds`; a link that carries nothing for `staleSeconds` is dead (a peer-to-peer
    // Wi-Fi stall, a phone that slept): the guest hangs it up and dials again, the host drops it and keeps the place open.

    /// Legacy switch (MultiplayerService set it for a match): a guest dials again even if it never got into the lobby.
    var holdForReconnect = false
    var rejoinSeconds = MultiplayerTuning.nearbyRejoinSeconds
    var heartbeatSeconds = MultiplayerTuning.linkHeartbeatSeconds
    var staleSeconds = MultiplayerTuning.linkStaleSeconds
    var rejoining: Bool { reconnectUntil != nil }
    private var joined: DiscoveredLobby?
    /// Guest: it reached the host's lobby at least once (from then on a broken link is dialled again, not reported).
    private var connectedOnce = false
    /// 12-01: until when a first join keeps dialling (peer-to-peer Wi-Fi can take several tries to meet the first time).
    private var firstJoinUntil = 0.0
    private var reconnectUntil: Double?
    /// When anything last arrived over each peer's TCP link (heartbeats included); peers that send heartbeats.
    private var heard: [String: Double] = [:]
    private var heartbeatPeers: Set<String> = []
    /// Diagnostics and tests: links hung up as stale, re-dials made, listeners started again.
    private(set) var staleDrops = 0, redials = 0, listenerRestarts = 0
    /// Most links the host keeps (four players: the host and three phones); a full host still answers a phone that dials back.
    static let maxGuests = 3
    private var token = ""
    var joinCode: String { Self.joinCode(for: token) }
    /// The Bonjour name this lobby is advertised under (an invite names it, so the friend's phone can dial it directly).
    var serviceName: String? { hosting ? Self.advertisedName(advertisedHost, token: token) : nil }
    static func joinCode(for token: String) -> String {
        String(token.replacingOccurrences(of: "-", with: "").prefix(6)).uppercased()
    }
    private var uptime: Double { ProcessInfo.processInfo.systemUptime }

    static func advertisedName(_ name: String, token: String) -> String {
        var prefix = ""
        for character in name.replacingOccurrences(of: "~", with: " ") {
            if prefix.utf8.count + String(character).utf8.count > 26 { break }
            prefix.append(character)
        }
        return (prefix.isEmpty ? "Friends" : prefix) + "~" + token
    }

    /// iOS reports "the user said no to Local Network" as a waiting state with this DNS-SD error, not as a failure.
    /// (`nonisolated`: it is a pure check, called from Network.framework's state handlers, which run on the transport's own queue.)
    nonisolated static func isLocalNetworkDenied(_ error: NWError) -> Bool {
        if case .dns(let code) = error { return code == -65570 }
        return false
    }
    private func parameters() -> NWParameters {
        let tcp = NWProtocolTCP.Options(); tcp.noDelay = true
        // A phone that vanishes without closing the connection (Wi-Fi lost, app killed) is noticed even by an older phone that sends
        // no heartbeats. 11-30: 3 s idle + 3 × 2 s (was 2 + 3 × 1, which cut links in ordinary peer-to-peer Wi-Fi stalls); phones
        // that send heartbeats are never idle that long, and judge their links by `staleSeconds` instead.
        tcp.enableKeepalive = true; tcp.keepaliveIdle = 3; tcp.keepaliveInterval = 2; tcp.keepaliveCount = 3
        // Peer-to-peer Wi-Fi (AWDL) for the listener, the browser and every connection: two phones find and reach each other with no
        // shared Wi-Fi network (only Wi-Fi turned on).
        let p = NWParameters(tls: nil, tcp: tcp); p.includePeerToPeer = true
        return p
    }
    private func datagramParameters() -> NWParameters {
        let p = NWParameters.udp; p.includePeerToPeer = true
        p.serviceClass = .interactiveVoice   // Wi-Fi's lowest-latency queue
        return p
    }
    func host(name: String) throws {
        disconnect(); host = true; hosting = true; advertisedHost = name; token = UUID().uuidString
        lastMetadata = ("tennis",1,false,true)
        try listen(epoch: generation, port: nil)
        listenForDatagrams(epoch: generation)
        keepLinks(epoch: generation)
    }
    /// The lobby's Bonjour listener. Started again (same name and secret, the same port if it is free) if it fails: iOS can take a
    /// suspended app's listener away, and a host whose listener is gone can never be dialled back by its guests.
    private func listen(epoch: Int, port: NWEndpoint.Port?) throws {
        let listener: NWListener
        if let port, let same = try? NWListener(using: parameters(), on: port) { listener = same } else { listener = try NWListener(using: parameters()) }
        registered = false; advertisedMetadata = ""; pendingMetadata = lastMetadata
        listener.service = NWListener.Service(name: Self.advertisedName(advertisedHost, token: token), type: service, txtRecord:NWTXTRecord(["sport":"tennis","players":"1","version":String(MultiplayerPacket.version)]).data)
        listener.serviceRegistrationUpdateHandler = { [weak self] change in
            Task { @MainActor in
                guard let self, self.generation == epoch else { return }
                if case .add = change { self.registered = true; if let (sport,players,screen,open) = self.pendingMetadata { self.pendingMetadata = nil; self.advertise(sport:sport,players:players,screen:screen,open:open,room:self.advertisedRoom) } }
                #if DEBUG
                OnlineLobbyProofDriver.event("advertisement",String(describing:change))
                #endif
            }
        }
        listener.newConnectionHandler = { [weak self] c in Task { @MainActor in guard self?.generation == epoch else { c.cancel(); return }; self?.connect(c) } }
        listener.stateUpdateHandler = { [weak self, weak listener] state in
            #if DEBUG
            Task { @MainActor in OnlineLobbyProofDriver.event("listener",String(describing:state)) }
            #endif
            if case .waiting(let error) = state, Self.isLocalNetworkDenied(error) { Task { @MainActor [weak self] in self?.onError?(MultiplayerError.localNetworkDenied) } }
            if case .ready = state { Task { @MainActor [weak self] in self?.onReady?() } }
            // 11-30: a failed listener is started again, not reported (reporting it ended the match for everyone)
            if case .failed(let error) = state {
                Task { @MainActor [weak self] in
                    guard let self, self.generation == epoch, self.listener === listener else { return }
                    SportsDiagnostics.write("nearby: lobby listener failed (\(error)); listening again")
                    self.restartListener(epoch: epoch)
                }
            }
        }
        self.listener = listener; listener.start(queue: queue)
    }
    private func restartListener(epoch: Int) {
        guard hosting, generation == epoch else { return }
        let port = listener?.port
        listener?.stateUpdateHandler = nil; listener?.cancel(); listener = nil
        listenerRestarts += 1
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .milliseconds(300))
            guard let self, self.hosting, self.generation == epoch, self.listener == nil else { return }
            do { try self.listen(epoch: epoch, port: port) }
            catch {
                SportsDiagnostics.write("nearby: could not listen again (\(error.localizedDescription)); trying in a second")
                try? await Task.sleep(for: .seconds(1)); self.restartListener(epoch: epoch)
            }
        }
    }
    private func listenForDatagrams(epoch: Int) {
        guard let udp = try? NWListener(using: datagramParameters()) else { return }   // (TCP carries everything then)
        udp.newConnectionHandler = { [weak self] c in Task { @MainActor in
            guard let self, self.generation == epoch, self.unclaimed.count < 8 else { c.cancel(); return }
            self.unclaimed[ObjectIdentifier(c)] = c
            c.start(queue: self.queue); self.receiveDatagram(c, epoch: epoch)
            // a flow that never says a valid hello is dropped
            Task { @MainActor [weak self] in
                try? await Task.sleep(for: .seconds(10))
                if self?.unclaimed.removeValue(forKey: ObjectIdentifier(c)) != nil { c.cancel() }
            }
        } }
        udp.stateUpdateHandler = { [weak self] state in
            if case .ready = state { Task { @MainActor [weak self] in guard let self, self.generation == epoch else { return }; self.udpPort = udp.port?.rawValue } }
            // (a failed datagram listener is opened again; guests that dial back learn its new port, the others use TCP meanwhile)
            if case .failed = state { Task { @MainActor [weak self] in
                guard let self, self.generation == epoch, self.udpListener === udp else { return }
                udp.cancel(); self.udpListener = nil; self.udpPort = nil
                try? await Task.sleep(for: .seconds(1))
                guard self.generation == epoch, self.hosting, self.udpListener == nil else { return }
                self.listenForDatagrams(epoch: epoch)
            } }
        }
        udpListener = udp; udp.start(queue: queue)
    }
    /// `open`: false once the match is under way, so phones nearby stop offering "Join …?" for it.
    func advertise(sport: String, players: Int, screen: Bool = false, open: Bool = true, room: Int? = nil) {
        guard host, let listener else { return }; let key = "\(sport)-\(players)-\(screen)-\(open)-\(room ?? 0)"
        lastMetadata = (sport,players,screen,open); advertisedRoom = room
        guard key != advertisedMetadata else { return }
        guard registered else { pendingMetadata = (sport,players,screen,open); return }; advertisedMetadata = key
        var txt = ["sport":sport,"players":String(players),"version":String(MultiplayerPacket.version)]
        if let room { txt["room"] = String(room) }
        if screen { txt["screen"] = "1" }
        if !open { txt["open"] = "0" }
        listener.service = NWListener.Service(name: Self.advertisedName(advertisedHost, token: token), type: service, txtRecord: NWTXTRecord(txt).data)
    }
    func browse() {
        browser?.cancel()
        let b = NWBrowser(for: .bonjourWithTXTRecord(type: service, domain: nil), using: parameters())
        b.browseResultsChangedHandler = { [weak self] results, _ in
            let lobbies = results.compactMap { result -> DiscoveredLobby? in
                guard case .service(let name, _, _, _) = result.endpoint else { return nil }
                let txt: NWTXTRecord? = { if case .bonjour(let txt) = result.metadata { return txt }; return nil }()
                return DiscoveredLobby(id: name, name: name.components(separatedBy: "~").first ?? name, endpoint: result.endpoint, sport: txt?["sport"] ?? "tennis", players: max(1,min(PartyLimits.maxParticipants,Int(txt?["players"] ?? "1") ?? 1)), screen: txt?["screen"] == "1", open: txt?["open"] != "0", room: txt?["room"].flatMap { Int($0) })
            }.sorted { $0.name < $1.name }
            Task { @MainActor in self?.onDiscovery?(lobbies) }
        }
        b.stateUpdateHandler = { [weak self] state in
            #if DEBUG
            Task { @MainActor in OnlineLobbyProofDriver.event("browser",String(describing:state)) }
            #endif
            if case .failed(let e) = state { Task { @MainActor [weak self] in self?.onError?(e) } }
            if case .waiting(let e) = state, Self.isLocalNetworkDenied(e) { Task { @MainActor [weak self] in self?.onError?(MultiplayerError.localNetworkDenied) } }
            if case .ready = state { Task { @MainActor [weak self] in self?.onReady?() } } }
        browser = b; b.start(queue: queue)
    }
    func join(_ lobby: DiscoveredLobby) throws {
        guard connections.isEmpty, pending.isEmpty, listener == nil else { throw MultiplayerError.invalidOperation("Leave the current lobby first.") }
        guard let secret = lobby.id.components(separatedBy: "~").last, UUID(uuidString: secret) != nil else { throw MultiplayerError.incompatible }
        browser?.cancel(); browser = nil; host = false; hosting = false; token = secret; joined = lobby; reconnectUntil = nil; connectedOnce = false
        firstJoinUntil = uptime + MultiplayerTuning.nearbyFirstJoinSeconds
        keepLinks(epoch: generation)
        connect(NWConnection(to: lobby.endpoint, using: parameters()))
    }
    /// A guest that has been in its host's lobby (or was told to hold for a match) dials it again when the link breaks.
    private var canRejoin: Bool { !host && joined != nil && (connectedOnce || holdForReconnect) }
    /// A first join still within its window dials again instead of reporting the first failure.
    private var firstJoinRetrying: Bool { !host && joined != nil && !connectedOnce && !holdForReconnect && uptime < firstJoinUntil }
    private func connect(_ c: NWConnection) {
        // (the host takes more dials than it has room for: a phone dialling back may come in before its old link is noticed gone;
        // room is checked once the hello says who it is)
        guard pending.count + connections.count < (host ? Self.maxGuests * 2 : 1) else {
            guard host else { c.cancel(); return }
            c.stateUpdateHandler = { [weak self] state in
                if case .ready = state { Task { @MainActor in
                    guard let self, let data = try? JSONEncoder().encode(Hello(id:self.localID,version:MultiplayerPacket.version,token:self.token,reason:MultiplayerError.full.localizedDescription)) else { c.cancel(); return }
                    self.write(data,connection:c) { c.cancel() }
                } }
            }; c.start(queue:queue); return
        }
        let key = UUID(), epoch = generation; pending[key] = c
        c.stateUpdateHandler = { [weak self] state in
            Task { @MainActor in
                guard let self, epoch == self.generation else { return }
                switch state {
                case .ready:
                    // 11-30: the host reads the guest's hello first and answers it (a full lobby says so in its answer); the guest
                    // says hello at once, as before, so an older phone on either side still connects.
                    if !self.host, let data = try? JSONEncoder().encode(self.hello()) { self.write(data, connection: c) { } }
                    self.readHello(c, key: key, epoch: epoch)
                case .failed(let error): self.linkBroke(c, key: key, error: error)
                case .cancelled: self.linkBroke(c, key: key, error: MultiplayerError.unavailable("The local lobby closed the connection."))
                default: break
                }
            }
        }
        c.start(queue: queue)
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(10))
            guard let self, self.generation == epoch, self.pending[key] != nil else { return }
            // (a host only lets a dial that never finished go: nothing to report, its own guests are fine)
            c.cancel(); self.remove(c, key: key)
            if !self.host { self.lost(MultiplayerError.unavailable("Local lobby connection timed out. Keep both phones close together, with Wi-Fi turned on (no shared network needed).")) }
        }
    }
    private func hello(reason: String? = nil) -> Hello {
        Hello(id: localID, version: MultiplayerPacket.version, token: token, reason: reason, udp: host ? udpPort : nil, hb: true)
    }
    /// A link closed or failed. The guest starts dialling back before anyone hears the host is missing (so the service sees it as
    /// reconnecting, never as gone); the host just lets it go.
    private func linkBroke(_ c: NWConnection, key: UUID, error: Error) {
        let wasLink = connections.values.contains { $0 === c }
        if !host, wasLink, canRejoin, reconnectUntil == nil {
            reconnectUntil = uptime + rejoinSeconds
            SportsDiagnostics.write("nearby: link to the host broke (\(error.localizedDescription)); dialling it again\(rejoinSeconds.isFinite ? " for \(Int(rejoinSeconds)) s" : " until it is back")")
        }
        guard pending[key] != nil || wasLink else { return }   // (a link already replaced or removed)
        remove(c, key: key)
        if !host { lost(error) }
    }
    /// A guest lost (or could not reach) the host. Once it has been in the lobby it dials again, once a second, until rejoinSeconds
    /// have passed; otherwise, or after that, the error goes up (the service then leaves the lobby, or its match ends).
    private func lost(_ error: Error) {
        guard !host else { return }
        if firstJoinRetrying, let lobby = joined, connections.isEmpty {
            // (no "reconnecting" here: the service has no lobby yet, the join banner says "Joining…")
            guard pending.isEmpty else { return }
            let epoch = generation
            Task { @MainActor [weak self] in
                try? await Task.sleep(for: .seconds(1))
                guard let self, self.generation == epoch, self.connections.isEmpty, self.pending.isEmpty, !self.connectedOnce else { return }
                self.redials += 1; self.connect(NWConnection(to: lobby.endpoint, using: self.parameters()))
            }
            return
        }
        guard canRejoin, let lobby = joined, connections.isEmpty else { reconnectUntil = nil; onError?(error); return }
        let until = reconnectUntil ?? uptime + rejoinSeconds; reconnectUntil = until
        guard uptime < until else { giveUp(lobby, error); return }
        guard pending.isEmpty else { return }   // (a dial is already under way; its own failure comes back here)
        let epoch = generation
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(1))
            guard let self, self.generation == epoch, !self.host, self.connections.isEmpty, self.pending.isEmpty, self.reconnectUntil != nil else { return }
            self.redials += 1
            self.connect(NWConnection(to: lobby.endpoint, using: self.parameters()))
        }
    }
    private func giveUp(_ lobby: DiscoveredLobby, _ error: Error) {
        reconnectUntil = nil
        SportsDiagnostics.write("nearby: gave up dialling \(lobby.name) (\(error.localizedDescription))")
        onError?(MultiplayerError.unavailable("Lost the connection to \(lobby.name)'s game. Keep the phones close together, with Wi-Fi on."))
        onPeersChanged?()
    }
    private func readHello(_ c: NWConnection, key: UUID, epoch: Int) {
        read(c) { [weak self] data in
            guard let self, self.generation == epoch, self.pending[key] === c else { return }
            guard let data, let hello = try? JSONDecoder().decode(Hello.self, from: data) else { c.cancel(); return }
            if let reason = hello.reason {
                // (a guest dialling back to a host that still holds its dead link may hear "full": it dials again, quietly)
                if !self.canRejoin && !self.firstJoinRetrying { self.onError?(MultiplayerError.unavailable(reason)) }
                c.cancel(); return
            }
            guard hello.version == MultiplayerPacket.version else { self.onError?(MultiplayerError.incompatible); c.cancel(); return }
            guard hello.token == self.token, UUID(uuidString: hello.id) != nil, hello.id != self.localID else { c.cancel(); return }
            if self.host {
                // room is for phones not already in: one dialling back replaces its old link, a new one needs a free place
                if self.connections[hello.id] == nil, self.connections.count >= Self.maxGuests {
                    if let full = try? JSONEncoder().encode(self.hello(reason: MultiplayerError.full.localizedDescription)) { self.pending.removeValue(forKey: key); Self.sendThenClose([full], on: c) }
                    return
                }
                guard let answer = try? JSONEncoder().encode(self.hello()) else { c.cancel(); return }
                self.write(answer, connection: c) { }
            }
            if let stale = self.connections[hello.id] {
                // The same player dialled in again (it knows the lobby's secret): its old connection is dead and this one replaces it.
                guard self.host else { c.cancel(); return }
                self.connections.removeValue(forKey: hello.id); self.outbound.removeValue(forKey: hello.id); self.latest.removeValue(forKey: hello.id); self.sending.remove(hello.id)
                self.dropDatagrams(hello.id)
                stale.cancel()
                SportsDiagnostics.write("nearby: \(hello.id.prefix(8)) dialled back in; its old link is replaced")
            }
            if !self.host {
                if self.reconnectUntil != nil { SportsDiagnostics.write("nearby: back in the host's lobby") }
                self.connectedOnce = true
            }
            self.reconnectUntil = nil
            self.heard[hello.id] = self.uptime
            if hello.hb == true { self.heartbeatPeers.insert(hello.id) } else { self.heartbeatPeers.remove(hello.id) }
            self.pending.removeValue(forKey: key); self.connections[hello.id] = c; self.onPeersChanged?(); self.readPacket(c, id: hello.id, epoch: epoch)
            // a guest opens its datagram flow to the host it has just reached (after every reconnect too: a fresh flow)
            if !self.host, let port = hello.udp.flatMap(NWEndpoint.Port.init(rawValue:)), case .hostPort(let address, _)? = c.currentPath?.remoteEndpoint {
                self.openDatagrams(to: address, port: port, peer: hello.id, epoch: epoch)
            }
        }
    }
    private func readPacket(_ c: NWConnection, id: String, epoch: Int) {
        read(c) { [weak self] data in
            guard let self, self.generation == epoch, self.connections[id] === c else { return }
            guard let data else { c.cancel(); return }
            self.heard[id] = self.uptime
            if !data.isEmpty { self.onData?(data, id) }   // (an empty frame is a heartbeat: it only says the link is alive)
            self.readPacket(c, id: id, epoch: epoch)
        }
    }
    /// TCP has no message boundaries. Read the exact header, then a bounded body. A zero length is a heartbeat (empty data).
    private func read(_ c: NWConnection, completion: @escaping @MainActor (Data?) -> Void) {
        c.receive(minimumIncompleteLength: 4, maximumLength: 4) { data, _, complete, error in
            guard error == nil, !complete, let data, data.count == 4 else { Task { @MainActor in completion(nil) }; return }
            let n = data.reduce(0) { ($0 << 8) | Int($1) }
            if n == 0 { Task { @MainActor in completion(Data()) }; return }
            guard n <= MultiplayerPacket.maximumBytes else { c.cancel(); Task { @MainActor in completion(nil) }; return }
            c.receive(minimumIncompleteLength: n, maximumLength: n) { body, _, done, error in
                Task { @MainActor in completion(error == nil && !done && body?.count == n ? body : nil) }
            }
        }
    }
    /// The heartbeat and the stale-link watch, while this lobby (host or guest) lasts.
    private func keepLinks(epoch: Int) {
        Task { @MainActor [weak self] in
            var last = ProcessInfo.processInfo.systemUptime
            while let self, self.generation == epoch {
                try? await Task.sleep(for: .seconds(self.heartbeatSeconds))
                guard self.generation == epoch else { return }
                let now = self.uptime
                // the app was suspended (no timer ran): nothing could be heard meanwhile, so every link gets a fresh chance
                if now - last > max(2, self.heartbeatSeconds * 4) { for id in self.heard.keys { self.heard[id] = now } }
                last = now
                self.beat(now: now)
            }
        }
    }
    private func beat(now: Double) {
        for (id, c) in connections where heartbeatPeers.contains(id) {
            if !sending.contains(id) { write(Data(), connection: c) { } }
            if now - (heard[id] ?? now) > staleSeconds {
                staleDrops += 1
                SportsDiagnostics.write("nearby: nothing from \(id.prefix(8)) for \(String(format: "%.1f", now - (heard[id] ?? now))) s; \(host ? "letting the link go (it can dial back)" : "dialling the host again")")
                heard[id] = now; c.cancel()   // (its .cancelled state removes it; a guest dials again from there)
            }
        }
    }
    /// The last reliable packets of a link being closed, framed as write frames them; the link is cancelled once they are sent
    /// (or after a second, whatever happens).
    private static func sendThenClose(_ packets: [Data], on c: NWConnection) {
        for (i, data) in packets.enumerated() {
            let n = UInt32(data.count)
            var framed = Data([UInt8((n >> 24) & 255), UInt8((n >> 16) & 255), UInt8((n >> 8) & 255), UInt8(n & 255)]); framed.append(data)
            let last = i == packets.count - 1
            c.send(content: framed, completion: .contentProcessed { _ in if last { c.cancel() } })
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1) { c.cancel() }
    }
    private func write(_ data: Data, connection: NWConnection, completion: @escaping @MainActor () -> Void) {
        let n = UInt32(data.count)
        var framed = Data([UInt8((n >> 24) & 255), UInt8((n >> 16) & 255), UInt8((n >> 8) & 255), UInt8(n & 255)]); framed.append(data)
        connection.send(content: framed, completion: .contentProcessed { [weak self] error in
            Task { @MainActor in
                if let error, let self {
                    // a host lets the link go (its guest dials back); a guest hangs up and dials again (its .cancelled state does that)
                    if self.host || self.canRejoin { connection.cancel() } else { self.onError?(error) }
                }
                completion()
            }
        })
    }
    /// Reliable packets waiting for one peer before its link counts as stuck (it is then hung up and, for a guest, dialled again).
    static let stuckQueue = 256
    func send(_ data: Data, to ids: [String]?, reliable: Bool) throws {
        guard data.count <= MultiplayerPacket.maximumBytes else { throw MultiplayerError.invalidOperation("Network packet is too large.") }
        for id in ids ?? peers {
            guard let c = connections[id] else { continue }
            if reliable {
                guard (outbound[id]?.count ?? 0) < Self.stuckQueue else {
                    // 11-30: was an error thrown at the caller (which stopped sending to the other phones too): a link this far behind
                    // is stuck, so it is started afresh
                    SportsDiagnostics.write("nearby: \(Self.stuckQueue) packets waiting for \(id.prefix(8)); starting its link again")
                    outbound[id] = nil; c.cancel(); continue
                }
                outbound[id, default: []].append(data)
            } else if let flow = datagrams[id], datagramsUp(id), data.count <= Self.datagramLimit {
                var datagram = Data([Datagram.packet.rawValue]); datagram.append(data)
                flow.send(content: datagram, completion: .idempotent); datagramsSent += 1
                continue
            } else { latest[id] = data } // Coalesce snapshots under backpressure, never grow indefinitely.
            flush(id)
        }
    }
    private func flush(_ id: String) {
        guard !sending.contains(id), let c = connections[id] else { return }
        let data: Data?
        if !(outbound[id]?.isEmpty ?? true) { data = outbound[id]?.removeFirst() }
        else { data = latest.removeValue(forKey: id) }
        guard let data else { return }; sending.insert(id)
        let epoch = generation
        write(data, connection: c) { [weak self] in guard let self, self.generation == epoch else { return }; self.sending.remove(id); self.flush(id) }
    }
    private func remove(_ c: NWConnection, key: UUID) {
        pending.removeValue(forKey: key)
        for id in Array(connections.keys) where connections[id] === c { connections.removeValue(forKey: id); outbound.removeValue(forKey: id); latest.removeValue(forKey: id); sending.remove(id); dropDatagrams(id); heard[id] = nil }
        onPeersChanged?()
    }
    func resumeLink() {
        let now = uptime
        for id in heard.keys { heard[id] = now }
        if hosting {
            // a listener iOS took away while the app slept: listening again, same lobby
            let alive: Bool = { guard let listener else { return false }; switch listener.state { case .failed, .cancelled: return false; default: return true } }()
            if !alive { SportsDiagnostics.write("nearby: the lobby listener is gone after the app slept; listening again"); restartListener(epoch: generation) }
        } else if reconnectUntil != nil, let lobby = joined {
            reconnectUntil = now + rejoinSeconds
            if connections.isEmpty, pending.isEmpty { redials += 1; connect(NWConnection(to: lobby.endpoint, using: parameters())) }
        }
    }

    // MARK: datagrams

    private func datagramsUp(_ id: String) -> Bool {
        guard let heard = datagramHeard[id] else { return false }
        return ProcessInfo.processInfo.systemUptime - heard < Self.datagramQuiet
    }
    private func dropDatagrams(_ id: String) {
        datagrams.removeValue(forKey: id)?.cancel(); datagramHeard.removeValue(forKey: id)
    }
    private func helloDatagram() -> Data {
        var d = Data([Datagram.hello.rawValue]); d.append(Data("\(localID)|\(token)".utf8)); return d
    }
    /// Guest: the flow to the host's datagram port, and the hello every half second that keeps it open and tells both ends it works.
    private func openDatagrams(to address: NWEndpoint.Host, port: NWEndpoint.Port, peer: String, epoch: Int) {
        dropDatagrams(peer)
        let flow = NWConnection(host: address, port: port, using: datagramParameters())
        datagrams[peer] = flow
        flow.start(queue: queue); receiveDatagram(flow, epoch: epoch)
        Task { @MainActor [weak self] in
            while let self, self.generation == epoch, self.datagrams[peer] === flow {
                flow.send(content: self.helloDatagram(), completion: .idempotent)
                try? await Task.sleep(for: .milliseconds(500))
            }
        }
    }
    private func receiveDatagram(_ c: NWConnection, epoch: Int) {
        c.receiveMessage { [weak self] data, _, _, error in
            Task { @MainActor in
                guard let self, self.generation == epoch else { return }
                guard error == nil else {
                    self.unclaimed.removeValue(forKey: ObjectIdentifier(c))
                    for (id, flow) in self.datagrams where flow === c {
                        self.datagrams.removeValue(forKey: id)
                        // a guest's flow that failed (the port was briefly unreachable) is opened again while the host is still there
                        if !self.host, case .hostPort(let address, let port) = c.endpoint {
                            Task { @MainActor [weak self] in
                                try? await Task.sleep(for: .seconds(1))
                                guard let self, self.generation == epoch, self.datagrams[id] == nil, self.connections[id] != nil else { return }
                                self.openDatagrams(to: address, port: port, peer: id, epoch: epoch)
                            }
                        }
                    }
                    c.cancel(); return
                }
                if let data, data.count > 1, data.count <= MultiplayerPacket.maximumBytes + 1 { self.datagram(data, on: c) }
                self.receiveDatagram(c, epoch: epoch)
            }
        }
    }
    private func datagram(_ data: Data, on c: NWConnection) {
        let body = data.dropFirst()
        switch Datagram(rawValue: data[data.startIndex]) {
        case .hello:
            let parts = String(decoding: body, as: UTF8.self).split(separator: "|").map(String.init)
            guard parts.count == 2, parts[1] == token, connections[parts[0]] != nil, parts[0] != localID else { return }
            let id = parts[0]
            if host {
                // this flow is that guest's now (a re-dialled guest opens a new one, which replaces the old)
                unclaimed.removeValue(forKey: ObjectIdentifier(c))
                if datagrams[id] !== c { datagrams.removeValue(forKey: id)?.cancel(); datagrams[id] = c }
                c.send(content: helloDatagram(), completion: .idempotent)
            } else if datagrams[id] !== c { return }
            datagramHeard[id] = ProcessInfo.processInfo.systemUptime
        case .packet:
            guard let id = datagrams.first(where: { $0.value === c })?.key, connections[id] != nil else { return }
            datagramHeard[id] = ProcessInfo.processInfo.systemUptime; datagramsReceived += 1
            onData?(Data(body), id)
        case nil: break
        }
    }
    func disconnect() {
        generation += 1; hosting = false; registered = false; pendingMetadata = nil; advertisedMetadata = ""; browser?.cancel(); browser = nil; listener?.cancel(); listener = nil
        udpListener?.cancel(); udpListener = nil; udpPort = nil
        datagrams.values.forEach { $0.cancel() }; unclaimed.values.forEach { $0.cancel() }; datagrams.removeAll(); unclaimed.removeAll(); datagramHeard.removeAll()
        joined = nil; reconnectUntil = nil; holdForReconnect = false; connectedOnce = false; heard.removeAll(); heartbeatPeers.removeAll()
        // 11-27: reliable packets still queued (the "leave" just broadcast, above all) go out before the link closes; until now they
        // were thrown away, so the friend's phone never heard the host had left and sat waiting for it to come back.
        var flushing = Set<ObjectIdentifier>()
        for (id, queued) in outbound where !queued.isEmpty { if let c = connections[id] { flushing.insert(ObjectIdentifier(c)); Self.sendThenClose(queued, on: c) } }
        let all = Array(connections.values) + Array(pending.values); connections.removeAll(); pending.removeAll()
        outbound.removeAll(); latest.removeAll(); sending.removeAll(); all.filter { !flushing.contains(ObjectIdentifier($0)) }.forEach { $0.cancel() }; onPeersChanged?()
    }
    #if DEBUG
    /// Tests: the listener's TCP port, the lobby secret and whether a peer is reachable by datagram (a loopback lobby).
    var debugPort: UInt16? { listener?.port?.rawValue }
    var debugToken: String { token }
    var debugUDPReady: Bool { udpPort != nil }
    func debugDatagramsUp(_ id: String) -> Bool { datagramsUp(id) }
    /// Tests: the host's TCP connections break (as a Wi-Fi blip would) while its listeners stay up.
    func debugDropConnections() { connections.values.forEach { $0.cancel() } }
    /// Tests: this phone stops sending heartbeats and answering (a link that stalls without closing, as peer-to-peer Wi-Fi can).
    var debugMute = false { didSet { if debugMute { heartbeatPeers.removeAll() } } }
    /// Tests: the listener fails as iOS can fail a suspended app's listener.
    func debugFailListener() { restartListener(epoch: generation) }
    #endif
}
