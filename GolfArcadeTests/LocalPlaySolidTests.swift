import XCTest
import Network
@testable import GolfArcade

/// 11-30 (Adnan: "Local play keeps disconnecting the person who joined. Local play should be bullet proof"): the joining phone keeps
/// its place through link drops (lobby, loading and play), the host keeps hosting through a moment out of the app, a stale link is
/// noticed and dialled again, and golf / bowling LOCAL PLAY asks "One phone (pass it)" or "Everyone's phone".
/// Cause → fix table: work/local-play-1130/README.md.
@MainActor
final class LocalPlaySolidTests: XCTestCase {

    // MARK: an in-memory Nearby star (host + guests) whose guest links can be cut, healed or given up, like LocalMultiplayerTransport

    @MainActor final class Star {
        var nodes: [String: Node] = [:]
        var cut: Set<String> = []
        let hostID: String
        init(hostID: String) { self.hostID = hostID }
        func node(_ id: String) -> Node { let n = Node(id: id, star: self); nodes[id] = n; return n }
        func reachable(_ a: String, _ b: String) -> Bool {
            guard nodes[a] != nil, nodes[b] != nil, a != b else { return false }
            if a == hostID { return !cut.contains(b) }
            if b == hostID { return !cut.contains(a) }
            return false   // (guests never talk to each other: a star)
        }
        /// The guest's link breaks; its transport is dialling back (rejoining).
        func cutLink(_ guest: String) { cut.insert(guest); nodes[guest]?.rejoining = true; notify() }
        /// Its dial got through: the same id, back on the same lobby.
        func heal(_ guest: String) { cut.remove(guest); nodes[guest]?.rejoining = false; notify() }
        /// Its patience ran out: the transport reports it, as LocalMultiplayerTransport.giveUp does.
        func giveUp(_ guest: String) {
            nodes[guest]?.rejoining = false
            nodes[guest]?.onError?(MultiplayerError.unavailable("Lost the connection."))
            nodes[guest]?.onPeersChanged?()
        }
        /// (the host hears a link come back first, as on the real transport: it reads the guest's hello before answering it)
        func notify() { for id in nodes.keys.sorted(by: { a, b in a == hostID ? true : b == hostID ? false : a < b }) { nodes[id]?.onPeersChanged?() } }
    }
    final class Node: RejoiningTransport {
        let localID: String
        unowned let star: Star
        var onData: ((Data, String) -> Void)?
        var onPeersChanged: (() -> Void)?
        var onError: ((Error) -> Void)?
        var rejoining = false
        var rejoinSeconds = MultiplayerTuning.nearbyRejoinSeconds
        var resumed = 0
        init(id: String, star: Star) { localID = id; self.star = star }
        var peers: [String] { star.nodes.keys.filter { star.reachable(localID, $0) }.sorted() }
        func send(_ data: Data, to ids: [String]?, reliable: Bool) throws {
            for id in ids ?? peers where star.reachable(localID, id) { star.nodes[id]?.onData?(data, localID) }   // (a cut link loses it)
        }
        func disconnect() { star.nodes.removeValue(forKey: localID); star.notify() }
        func resumeLink() { resumed += 1 }
    }

    struct Pair { let star: Star; let host, guest: MultiplayerService; let hostRuntime, guestRuntime: MultiplayerTests.Runtime }
    /// A golf (or bowling) LOCAL PLAY lobby on everyone's phone: the host and one friend's phone, both ready.
    func nearbyLobby(_ sport: MultiplayerSport = .golf) throws -> Pair {
        let star = Star(hostID: "h"), hostRuntime = MultiplayerTests.Runtime(), guestRuntime = MultiplayerTests.Runtime()
        let host = hostRuntime.service(), guest = guestRuntime.service()
        host.setScreen(true); guest.setScreen(false)
        try host.host(using: star.node("h"), quick: sport, nearby: true)
        try guest.connect(using: star.node("g"), quick: sport, nearby: true)
        XCTAssertEqual(host.lobby?.participants.count, 2)
        XCTAssertEqual(guest.lobby?.ownerID, "h")
        XCTAssertEqual(host.lobby?.participants.allSatisfy(\.ready), true, "the friend is ready as soon as they are in")
        return Pair(star: star, host: host, guest: guest, hostRuntime: hostRuntime, guestRuntime: guestRuntime)
    }
    func close(_ p: Pair) { p.guest.leave(); p.host.leave(); withExtendedLifetime(p.star) {} }
    func play(_ p: Pair) throws {
        try p.host.startMatch()
        XCTAssertEqual(p.host.lobby?.phase, .loading)
        XCTAssertNotNil(p.guestRuntime.configurations.last, "the friend's phone loads the game")
        p.host.runtimeLoaded(); p.guest.runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }

    // MARK: the service: a guest whose link drops keeps its place

    /// The main report: in the lobby (the host still picking a course) a link blip made the friend's phone the "host" of a lobby
    /// nobody could reach (Nearby is a star), and nothing dialled back. Now it says Reconnecting, keeps its seat and is back in.
    func testALinkBlipInTheLobbyKeepsTheFriendInTheirSeat() throws {
        let p = try nearbyLobby(); defer { close(p) }
        let seat = p.host.lobby?.participants.first { $0.id == "g" }?.seat
        p.star.cutLink("g")
        XCTAssertNotNil(p.guest.lobby, "the friend's phone keeps the game")
        XCTAssertFalse(p.guest.isOwner, "never the host of a lobby nobody can reach")
        XCTAssertTrue(p.guest.reconnectingToHost, "it says Reconnecting to the host")
        XCTAssertNil(p.guest.lastError)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "g" }?.connected, false, "the host shows the friend away")
        XCTAssertEqual(p.host.lobby?.participants.count, 2, "…and keeps their place")
        p.star.heal("g")
        XCTAssertFalse(p.guest.reconnectingToHost)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "g" }?.connected, true)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "g" }?.seat, seat, "the same seat")
        XCTAssertEqual(p.host.lobby?.canStart, true, "TEE OFF plays with them")
    }

    /// The host keeps a dropped friend's place while their phone dials back, then frees it (START never waits on a ghost).
    func testTheHostHoldsADroppedFriendsPlaceThenFreesIt() throws {
        let p = try nearbyLobby(); defer { close(p) }
        p.star.cutLink("g")
        p.hostRuntime.time += MultiplayerTuning.nearbyRejoinSeconds; p.host.update()
        XCTAssertEqual(p.host.lobby?.participants.count, 2, "within the guest's own patience: still listed")
        XCTAssertGreaterThanOrEqual(MultiplayerTuning.nearbyHostGraceSeconds, MultiplayerTuning.nearbyRejoinSeconds, "the host waits at least as long as the guest dials")
        p.hostRuntime.time += MultiplayerTuning.nearbyHostGraceSeconds - MultiplayerTuning.nearbyRejoinSeconds + 1; p.host.update()
        XCTAssertEqual(p.host.lobby?.participants.map(\.id), ["h"], "gone longer: the place is free")
    }

    /// A blip while the round loads used to end the friend's match at once ("The host disconnected"); now it waits and carries on.
    func testALinkBlipWhileLoadingDoesNotEndTheFriendsMatch() throws {
        let p = try nearbyLobby(); defer { close(p) }
        try p.host.startMatch()
        XCTAssertEqual(p.guest.lobby?.phase, .loading)
        p.star.cutLink("g")
        XCTAssertEqual(p.guest.lobby?.phase, .loading, "not interrupted")
        XCTAssertFalse(p.guestRuntime.received.contains { $0.kind == "stop" }, "the friend's game was not stopped")
        XCTAssertTrue(p.guest.reconnectingToHost)
        p.star.heal("g")
        p.host.runtimeLoaded(); p.guest.runtimeLoaded()
        p.guestRuntime.time += 1; p.guest.update()   // (its loaded report goes again until the host has it)
        XCTAssertEqual(p.host.lobby?.phase, .playing, "both loaded: play starts with the friend in it")
        XCTAssertGreaterThanOrEqual(p.host.lobby?.participants.first { $0.id == "g" }?.seat ?? -1, 0)
    }

    /// What the host sent while the link was down is lost with it; the host sends it again once the friend is back, and a packet the
    /// friend already had is not taken twice (its sequence number).
    func testReliableMovesLostInABrokenLinkAreSentAgainOnceTheFriendIsBack() throws {
        let p = try nearbyLobby(); defer { close(p) }
        try play(p)
        let config = try XCTUnwrap(p.hostRuntime.configurations.last)
        func shot(_ n: Int) -> String {
            let packet = MultiplayerPacket(lobbyID: config.lobbyID, matchID: config.matchID, sender: "h", sequence: Int64(n), kind: "golfShot", reliable: true, payload: "shot-\(n)")
            return String(decoding: try! JSONEncoder().encode(packet), as: UTF8.self)
        }
        func shots() -> [String] { p.guestRuntime.received.filter { $0.kind == "golfShot" }.map(\.payload) }
        p.hostRuntime.outgoing.append(shot(1)); p.host.update()
        XCTAssertEqual(shots(), ["shot-1"])
        p.star.cutLink("g")
        p.hostRuntime.outgoing.append(shot(2)); p.host.update()
        XCTAssertEqual(shots(), ["shot-1"], "lost with the broken link")
        p.star.heal("g")
        XCTAssertEqual(shots(), ["shot-1", "shot-2"], "sent again when the friend is back, once each")
        XCTAssertEqual(p.guest.lobby?.phase, .playing)
    }

    /// The friend's own reliable sends (golf inputs) lost in the break reach the host too.
    func testTheFriendsOwnInputsLostInTheBreakReachTheHost() throws {
        let p = try nearbyLobby(); defer { close(p) }
        try play(p)
        let config = try XCTUnwrap(p.guestRuntime.configurations.last)
        let input = MultiplayerPacket(lobbyID: config.lobbyID, matchID: config.matchID, sender: "g", sequence: 1, kind: "input", reliable: true, payload: "swing")
        p.star.cutLink("g")
        p.guestRuntime.outgoing.append(String(decoding: try JSONEncoder().encode(input), as: UTF8.self)); p.guest.update()
        XCTAssertFalse(p.hostRuntime.received.contains { $0.kind == "input" })
        p.star.heal("g")
        XCTAssertEqual(p.hostRuntime.received.filter { $0.kind == "input" }.map(\.payload), ["swing"])
    }

    /// The host gone for good (the transport gave up dialling): the friend's phone leaves the game and says why.
    func testAHostGoneForGoodSendsTheFriendHomeWithAReason() throws {
        let p = try nearbyLobby(); defer { close(p) }
        p.star.cutLink("g")
        XCTAssertNotNil(p.guest.lobby)
        p.star.giveUp("g")
        XCTAssertNil(p.guest.lobby, "out of the game")
        XCTAssertFalse(p.guest.reconnectingToHost)
        XCTAssertTrue(p.guest.lastError?.contains("Lost the connection") == true, p.guest.lastError ?? "")
    }

    /// After their first game a friend's phone stayed un-ready (its quick flag went with the launch), so the next TEE OFF waited on it.
    func testTheFriendIsReadyForTheNextGameToo() throws {
        let p = try nearbyLobby(); defer { close(p) }
        try play(p)
        try p.host.returnToLobby()
        XCTAssertEqual(p.host.lobby?.phase, .lobby)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "g" }?.ready, true, "ready again by itself")
        try p.host.setReady(true)   // (the host's TEE OFF readies the host: HubSession.startLocalPlay)
        XCTAssertEqual(p.host.lobby?.canStart, true, "the next TEE OFF starts at once")
    }

    /// Back in the app: the link is told (a guest dials at once, a host listens again).
    func testComingBackToTheAppWakesTheLink() throws {
        let p = try nearbyLobby(); defer { close(p) }
        p.guest.setForeground(true); p.host.setForeground(true)
        XCTAssertEqual(p.star.nodes["g"]?.resumed, 1); XCTAssertEqual(p.star.nodes["h"]?.resumed, 1)
    }

    // MARK: the host's phone keeps hosting through a moment away

    func testHostingSurvivesControlCenterAndTheScreenLockingButNotLeavingLocalPlay() throws {
        let savedLook = HubSession.nearbyLookSeconds; HubSession.nearbyLookSeconds = 0; defer { HubSession.nearbyLookSeconds = savedLook }
        let savedChoice = MenuSetup.everyonesPhone; MenuSetup.everyonesPhone = true; defer { MenuSetup.everyonesPhone = savedChoice }
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let gate = OnboardingFlow.shared.store.sportGate; OnboardingFlow.shared.store.sportGate = false
        defer { OnboardingFlow.shared.store.sportGate = gate }
        let bus = MultiplayerTests.Bus(), hostRuntime = MultiplayerTests.Runtime(), guestRuntime = MultiplayerTests.Runtime()
        let hostService = hostRuntime.service(), guestService = guestRuntime.service()
        let host = HubSession(), guest = HubSession()
        host.partyService = hostService; guest.partyService = guestService
        defer { hostService.leave(); guestService.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        host.debugLive(session: "h"); guest.debugLive(session: "g")
        host.nearbyBrowse = { _, _ in }; guest.nearbyBrowse = { _, _ in }
        host.nearbyHost = { hub in try hub.partyService.host(using: bus.link("host"), quick: hub.localPlaySport ?? .tennis, nearby: true) }
        guest.nearbyJoin = { hub, offer in try hub.partyService.connect(using: bus.link("guest"), quick: MultiplayerSport(rawValue: offer.sport), nearby: true) }

        host.receive(["type": "menuLocal", "session": "h", "message": "bay-golf-pass"])
        host.receive(["type": "menuSetup", "session": "h", "message": "bay-golf-pass"])
        host.receive(["type": "menuScreen", "session": "h", "message": "setup"])
        host.nearbyTick()
        XCTAssertTrue(host.nearbyHosting)
        let offer = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: UUID().uuidString), name: "Adnan",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "golf", players: 1)
        guestService.debugSetDiscovered([offer])
        guest.joinNearby(); guest.nearbyTick()
        XCTAssertEqual(hostService.lobby?.participants.count, 2)

        // Control Center (to AirPlay the TV) or a notification: inactive. It used to close the game and send the friend home.
        host.setForeground(false, leaving: false); host.nearbyTick(); host.nearbyTick()
        XCTAssertTrue(host.nearbyHosting, "inactive: still hosting")
        XCTAssertEqual(hostService.lobby?.participants.count, 2); XCTAssertNotNil(guestService.lobby, "the friend is still in")
        // the screen locking: the background
        host.setForeground(false, leaving: true); host.nearbyTick()
        XCTAssertEqual(hostService.lobby?.participants.count, 2, "locked: still hosting")
        XCTAssertNotNil(guestService.lobby)
        host.setForeground(true); host.nearbyTick()
        XCTAssertTrue(host.nearbyHosting); XCTAssertEqual(host.localPlaySport, .golf)
        XCTAssertEqual(host.localPlayNames.count, 2)
        // the TV's menu booting again (moved between TV and phone): not live for a moment
        host.debugSetPhase(.booting); host.nearbyTick()
        XCTAssertEqual(hostService.lobby?.participants.count, 2, "a menu reboot keeps the game")
        host.debugLive(session: "h"); host.nearbyTick()

        // a dropped friend shows on the TV as reconnecting, keeps their place
        XCTAssertFalse(host.localPlayNames.contains { $0.contains("reconnecting") })

        // Back to the golf modes: the player left LOCAL PLAY, so the game closes (and the friend hears why)
        host.receive(["type": "menuScreen", "session": "h", "message": "modes:golf"])
        host.nearbyTick()
        XCTAssertFalse(host.nearbyHosting); XCTAssertNil(hostService.lobby)
        XCTAssertNil(guestService.lobby, "the friend's phone left with it")
        XCTAssertTrue(guestService.lastError?.contains("closed the game") == true, guestService.lastError ?? "")
    }

    /// A lone host steps back to look for a friend's game after a few seconds (two phones that both hosted find each other); never
    /// while a friend's phone is connecting to it (its hello on the way), which closed the game under them.
    func testALoneHostDoesNotStepBackWhileAFriendIsConnecting() throws {
        let savedLook = HubSession.nearbyLookSeconds; HubSession.nearbyLookSeconds = 0; defer { HubSession.nearbyLookSeconds = savedLook }
        let savedRange = HubSession.relookRange; HubSession.relookRange = 0...0; defer { HubSession.relookRange = savedRange }
        let savedChoice = MenuSetup.everyonesPhone; MenuSetup.everyonesPhone = true; defer { MenuSetup.everyonesPhone = savedChoice }
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let gate = OnboardingFlow.shared.store.sportGate; OnboardingFlow.shared.store.sportGate = false
        defer { OnboardingFlow.shared.store.sportGate = gate }
        let bus = MultiplayerTests.Bus(), runtime = MultiplayerTests.Runtime(), service = runtime.service()
        let hub = HubSession(); hub.partyService = service
        defer { service.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        hub.debugLive(session: "b"); hub.nearbyBrowse = { _, _ in }
        hub.nearbyHost = { hub in try hub.partyService.host(using: bus.link("me"), quick: hub.localPlaySport ?? .tennis, nearby: true) }
        hub.receive(["type": "menuLocal", "session": "b", "message": "bay-bowling-pass"])
        hub.receive(["type": "menuSetup", "session": "b", "message": "bay-bowling-pass"])
        hub.receive(["type": "menuScreen", "session": "b", "message": "setup"])
        hub.nearbyTick()
        XCTAssertTrue(hub.nearbyHosting)
        _ = bus.link("friend")   // connected, not in the lobby yet
        XCTAssertEqual(service.joiningPeers, 1)
        hub.nearbyTick(); hub.nearbyTick(); hub.nearbyTick()
        XCTAssertTrue(hub.nearbyHosting, "a friend is connecting: keep hosting")
        XCTAssertNotNil(service.lobby)
    }

    // MARK: One phone (pass it) or Everyone's phone

    func testGolfAndBowlingLocalPlayAskOnePhoneOrEveryonesPhone() throws {
        let savedChoice = MenuSetup.everyonesPhone; defer { MenuSetup.everyonesPhone = savedChoice }
        let savedPlayers = MenuSetup.passPlayers; defer { MenuSetup.passPlayers = savedPlayers }
        for mode in ["bay-golf-pass", "bay-bowling-pass"] {
            MenuSetup.everyonesPhone = true
            let rows = try XCTUnwrap(MenuSetup.state(mode)?.rows)
            XCTAssertEqual(rows.first?.key, "phones", "\(mode): the first row on the setup")
            XCTAssertEqual(rows.first?.choices, ["One phone (pass it)", "Everyone's phone"])
            XCTAssertEqual(rows.first?.value, 1)
            XCTAssertTrue(MenuSetup.json(mode)?.contains("Everyone's phone") == true)
            MenuSetup.set(mode, "phones|0")
            XCTAssertFalse(MenuSetup.everyonesPhone)
            XCTAssertEqual(MenuSetup.state(mode)?.rows.first?.value, 0)
            MenuSetup.passPlayers = 3
            XCTAssertEqual(MenuSetup.localTitle, "Local play · 3 players, one phone")
            MenuSetup.set(mode, "phones|1")
            XCTAssertTrue(MenuSetup.everyonesPhone)
            XCTAssertEqual(MenuSetup.localTitle, "Local play · waiting for friends' phones")
        }
        XCTAssertNil(MenuSetup.state("bay-golf-round")?.rows.first { $0.key == "phones" }, "solo golf has no phone choice")
        XCTAssertNil(MenuSetup.state("bay-tennis-exhibition")?.rows.first { $0.key == "phones" }, "tennis: always a phone each")
    }

    /// "One phone" never hosts (no friends' banner, no Local Network prompt); "Everyone's phone" hosts on the setup screen, and its
    /// START with nobody in says how friends join instead of quietly turning into a one-phone game.
    func testOnePhoneNeverHostsAndEveryonesPhoneWaitsForFriends() throws {
        let savedLook = HubSession.nearbyLookSeconds; HubSession.nearbyLookSeconds = 0; defer { HubSession.nearbyLookSeconds = savedLook }
        let savedChoice = MenuSetup.everyonesPhone; defer { MenuSetup.everyonesPhone = savedChoice }
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let gate = OnboardingFlow.shared.store.sportGate; OnboardingFlow.shared.store.sportGate = false
        defer { OnboardingFlow.shared.store.sportGate = gate }
        let bus = MultiplayerTests.Bus(), runtime = MultiplayerTests.Runtime(), service = runtime.service()
        let hub = HubSession(); hub.partyService = service
        defer { service.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        hub.debugLive(session: "c"); hub.nearbyBrowse = { _, _ in }
        var hosted = 0
        hub.nearbyHost = { hub in hosted += 1; try hub.partyService.host(using: bus.link("me\(hosted)"), quick: hub.localPlaySport ?? .tennis, nearby: true) }

        MenuSetup.everyonesPhone = false
        hub.receive(["type": "menuLocal", "session": "c", "message": "bay-golf-pass"])
        hub.receive(["type": "menuSetup", "session": "c", "message": "bay-golf-pass"])
        hub.receive(["type": "menuScreen", "session": "c", "message": "setup"])
        hub.nearbyTick()
        XCTAssertNil(hub.localPlaySport); XCTAssertFalse(hub.nearbyHosting); XCTAssertEqual(hosted, 0, "one phone: nothing hosted")
        // picking Everyone's phone on the TV: hosted at the next tick
        hub.receive(["type": "menuSet", "session": "c", "message": "phones|1"])
        hub.nearbyTick()
        XCTAssertTrue(hub.nearbyHosting); XCTAssertEqual(hosted, 1)
        // START with nobody in: how to join, nothing started, still hosting
        XCTAssertFalse(hub.localPlayHasFriends)
        hub.noFriendsJoinedYet(.golf)
        XCTAssertTrue(hub.notice.contains("Local play"), hub.notice)
        XCTAssertTrue(hub.nearbyHosting)
        // back to One phone: the game nearby closes
        hub.receive(["type": "menuSet", "session": "c", "message": "phones|0"])
        hub.nearbyTick()
        XCTAssertFalse(hub.nearbyHosting); XCTAssertNil(service.lobby)
    }

    // MARK: the real transport, over loopback sockets

    func until(_ seconds: Double, _ what: String, _ done: @escaping () -> Bool) async throws {
        let end = Date().addingTimeInterval(seconds)
        while !done() { guard Date() < end else { XCTFail("timed out: \(what)"); throw CancellationError() }; try await Task.sleep(for: .milliseconds(20)) }
    }
    func loopback(_ host: LocalMultiplayerTransport) async throws -> LocalMultiplayerTransport.DiscoveredLobby {
        try host.host(name: "Adnan")
        try await until(5, "listeners ready") { host.debugPort != nil && host.debugUDPReady }
        return LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: host.debugToken), name: "Adnan",
                                                         endpoint: .hostPort(host: "127.0.0.1", port: NWEndpoint.Port(rawValue: host.debugPort!)!), sport: "golf")
    }

    /// In the lobby (no match yet, nothing told it to hold) a guest whose link breaks dials back with the same id, quietly.
    func testAGuestDialsBackAfterABreakInTheLobby() async throws {
        let host = LocalMultiplayerTransport(), guest = LocalMultiplayerTransport()
        defer { host.disconnect(); guest.disconnect() }
        let lobby = try await loopback(host)
        var errors: [String] = []; guest.onError = { errors.append($0.localizedDescription) }
        var hostErrors = 0; host.onError = { _ in hostErrors += 1 }
        var sawRejoining = false; guest.onPeersChanged = { if guest.rejoining { sawRejoining = true } }
        try guest.join(lobby)
        try await until(5, "connected") { host.peers == [guest.localID] && guest.peers == [host.localID] }
        XCTAssertFalse(guest.holdForReconnect, "a lobby, not a match")
        host.debugDropConnections()
        try await until(5, "the break is noticed") { guest.peers.isEmpty }
        XCTAssertTrue(sawRejoining, "the service hears 'reconnecting', never 'gone'")
        try await until(8, "back in") { host.peers == [guest.localID] && guest.peers == [host.localID] }
        XCTAssertFalse(guest.rejoining)
        XCTAssertEqual(errors, [], "a dial back is not an error"); XCTAssertEqual(hostErrors, 0)
        XCTAssertGreaterThanOrEqual(guest.redials, 1)
        var atHost: [String] = []; host.onData = { data, _ in atHost.append(String(decoding: data, as: UTF8.self)) }
        try guest.send(Data("hello-again".utf8), to: nil, reliable: true)
        try await until(5, "talking again") { atHost.contains("hello-again") }
    }

    /// A link that stalls without closing (peer-to-peer Wi-Fi, a phone that froze) is noticed by its silence: the host lets it go and
    /// the guest is back on a fresh link. Heartbeats are empty frames and never reach the game.
    func testASilentLinkIsNoticedAndTheGuestComesBack() async throws {
        let host = LocalMultiplayerTransport(), guest = LocalMultiplayerTransport()
        defer { host.disconnect(); guest.disconnect() }
        for t in [host, guest] { t.heartbeatSeconds = 0.1; t.staleSeconds = 0.8 }
        let lobby = try await loopback(host)
        var atHost: [Data] = [], atGuest: [Data] = []
        host.onData = { data, _ in atHost.append(data) }; guest.onData = { data, _ in atGuest.append(data) }
        try guest.join(lobby)
        try await until(5, "connected") { host.peers.count == 1 && guest.peers.count == 1 }
        try await Task.sleep(for: .milliseconds(600))
        XCTAssertEqual(host.staleDrops + guest.staleDrops, 0, "heartbeats keep a quiet link alive")
        XCTAssertTrue(atHost.isEmpty && atGuest.isEmpty, "heartbeats are not packets")
        guest.debugMute = true   // the guest's heartbeats stop: the host hears nothing
        try await until(5, "the host lets the silent link go") { host.staleDrops >= 1 }
        try await until(8, "the guest is back") { host.peers == [guest.localID] && guest.peers == [host.localID] }
    }

    /// iOS can take a suspended app's listener away; the host listens again on the same port with the same lobby secret, so a guest
    /// can dial it back. (It used to report the failure, which ended the match for everyone, and never listen again.)
    func testAHostWhoseListenerFailsListensAgainAndTheGuestGetsBack() async throws {
        let host = LocalMultiplayerTransport(), guest = LocalMultiplayerTransport()
        defer { host.disconnect(); guest.disconnect() }
        let lobby = try await loopback(host)
        let port = host.debugPort, token = host.debugToken
        var hostErrors = 0; host.onError = { _ in hostErrors += 1 }
        try guest.join(lobby)
        try await until(5, "connected") { host.peers.count == 1 && guest.peers.count == 1 }
        host.debugFailListener()
        try await until(5, "listening again") { (host.debugPort ?? 0) != 0 && host.listenerRestarts == 1 }
        XCTAssertEqual(host.debugPort, port, "the same port"); XCTAssertEqual(host.debugToken, token, "the same lobby")
        host.debugDropConnections()
        try await until(8, "the guest dialled the new listener") { host.peers == [guest.localID] && guest.peers == [host.localID] }
        XCTAssertEqual(hostErrors, 0)
    }

    /// A dial that never finishes its hello (a phone that walked away mid-join) is let go by the host without an error: until 11-30
    /// the host reported it, which interrupted the running match for everyone.
    func testAHalfOpenDialNeverBecomesAnErrorOnTheHost() async throws {
        let host = LocalMultiplayerTransport()
        defer { host.disconnect() }
        _ = try await loopback(host)
        var hostErrors: [String] = []; host.onError = { hostErrors.append($0.localizedDescription) }
        let raw = NWConnection(host: "127.0.0.1", port: NWEndpoint.Port(rawValue: host.debugPort!)!, using: .tcp)
        raw.start(queue: .main); defer { raw.cancel() }
        try await Task.sleep(for: .seconds(11))
        XCTAssertEqual(hostErrors, [])
    }
}
