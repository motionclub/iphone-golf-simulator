import XCTest
import SwiftUI
import Network
@testable import GolfArcade

@MainActor
final class MultiplayerTests: XCTestCase {
    /// One TV in the room: players set up one after the other (the TV phone first, then by seat); two TVs apart: at the same time.
    func testTwoPhonesOnTheDefaultNameReadAsPlayerOneAndPlayerTwo() throws {
        // 11-26: both phones were still "Player 1", so each saw the other as Player 1 and "Waiting for Player 1" meant either
        var lobby = MultiplayerLobby(ownerID: "host", participants: [MultiplayerParticipant(id: "host", name: "Player 1")])
        lobby.participants[0].seat = 0
        try lobby.add(MultiplayerParticipant(id: "guest", name: "Player 1"))
        try lobby.add(MultiplayerParticipant(id: "third", name: "Sam"))
        try lobby.add(MultiplayerParticipant(id: "fourth", name: "sam "))
        XCTAssertEqual(lobby.participants.map(\.name), ["Player 1", "Player 1", "Sam", "sam "], "the lobby keeps the names as sent (a friend's screen is found by name)")
        XCTAssertEqual(lobby.participants.map { lobby.displayName(of: $0) }, ["Player 1", "Player 2", "Sam 3", "sam 4"])
        let alone = MultiplayerLobby(ownerID: "a", participants: [MultiplayerParticipant(id: "a", name: "Player 1"), MultiplayerParticipant(id: "b", name: "Alex")])
        XCTAssertEqual(alone.participants.map { alone.displayName(of: $0) }, ["Player 1", "Alex"], "names no one shares stay as they are")
    }

    /// 12-03 four-phone doubles: Doubles seats four (team = seat % 2), each with their own TV; singles sends the third and fourth to watch.
    func testFourPhonesPickDoublesTwoASide() throws {
        func phone(_ id: String, _ name: String, teams: Bool = true) -> MultiplayerParticipant {
            var p = MultiplayerParticipant(id: id, name: name, hasScreen: true); p.doublesOK = true; p.doublesTeamsOK = teams ? true : nil; p.ready = true; return p
        }
        var lobby = MultiplayerLobby(ownerID: "a", participants: [phone("a", "Ana")])
        lobby.participants[0].seat = 0
        try lobby.add(phone("b", "Ben")); try lobby.add(phone("c", "Cy")); try lobby.add(phone("d", "Di"))
        XCTAssertEqual(lobby.participants.map(\.seat), [0, 1, -1, -1], "singles: two play, two watch")
        XCTAssertFalse(lobby.canPlayTeams)
        lobby.setDoubles(true)
        XCTAssertEqual(lobby.capacity, 4)
        XCTAssertEqual(lobby.participants.map(\.seat), [0, 1, 2, 3], "doubles: the watchers take seats 2 and 3 (Ana & Cy vs Ben & Di)")
        for i in lobby.participants.indices { lobby.participants[i].ready = true }
        XCTAssertTrue(lobby.valid())
        XCTAssertTrue(lobby.playsDoubles); XCTAssertTrue(lobby.canPlayTeams); XCTAssertTrue(lobby.canStart, lobby.startReason)
        // 12-03 nearby: four phones round one TV (only Ana's phone has one): it starts, her TV split, the others controllers
        var room = lobby; room.sharedScreen = true
        for i in room.participants.indices where room.participants[i].id != "a" { room.participants[i].hasScreen = false }
        XCTAssertTrue(room.canStart, room.startReason)
        var apart = room; apart.sharedScreen = nil
        XCTAssertFalse(apart.canStart, "apart, every phone needs its own TV")
        var old = lobby; old.participants[3].doublesTeamsOK = nil
        XCTAssertFalse(old.canStart); XCTAssertEqual(old.startReason, "Di must update the app to play four-player doubles")
        var three = lobby; three.participants.removeAll { $0.id == "d" }
        XCTAssertTrue(three.canStart, "three: Ben's team swings for its CPU partner too")
        var noLead = lobby; noLead.participants.removeAll { $0.id == "b" }
        XCTAssertFalse(noLead.canStart, "each team needs its lead seat"); XCTAssertEqual(noLead.startReason, "Waiting for a player on each team")
        lobby.setDoubles(false)
        XCTAssertEqual(lobby.participants.map(\.seat), [0, 1, -1, -1], "back to singles: the third and fourth watch")
        XCTAssertTrue(lobby.valid())
    }

    /// 12-03: nearby four-phone doubles: the host waits for four (or its Start), one TV is split and the rest are controllers, and the
    /// host passes each guest's moves on to the other guests (nearby links are a star: a guest reaches only the host).
    func testNearbyDoublesWaitsForFourOnOneTVAndTheHostRelaysMoves() throws {
        let bus = Bus(), ids = ["a", "b", "c", "d"]
        let runtimes = ids.map { _ in Runtime() }, services = runtimes.map { $0.service() }
        services[0].setScreen(true); for n in 1..<4 { services[n].setScreen(false) }
        try services[0].host(using: bus.link("a"), quick: .tennis, nearby: true)
        try services[0].setTennisDoubles(true)
        let p = Party(bus: bus, services: services, runtimes: runtimes); defer { p.close() }
        func join(_ n: Int) throws { let link = bus.link(ids[n]); link.reach = ["a"]; try services[n].connect(using: link, quick: .tennis, nearby: true); advance(p, by: 0.3) }
        try join(1)
        XCTAssertEqual(services[0].lobby?.competitors.count, 2)
        XCTAssertTrue(runtimes[0].configurations.isEmpty, "doubles waits for four, not the first friend")
        XCTAssertTrue(services[0].waitsForFullDoubles)
        try join(2)
        XCTAssertTrue(runtimes[0].configurations.isEmpty)
        XCTAssertEqual(services[0].lobby?.competitors.map(\.seat), [0, 1, 2])
        XCTAssertTrue(services[0].lobby?.canStart ?? false, "three may start with the host's Start: \(services[0].lobby?.startReason ?? "")")
        try join(3)
        XCTAssertEqual(runtimes.map(\.configurations.count), [1, 1, 1, 1], "the fourth phone in: it starts on every phone")
        let config = try XCTUnwrap(runtimes[0].configurations.first)
        XCTAssertEqual(config.doubles, true)
        XCTAssertEqual(config.participants.sorted { $0.seat < $1.seat }.map(\.view), [.split, .controllerOnly, .controllerOnly, .controllerOnly],
                       "one TV: the host's split, each half behind a team; the others are controllers")
        for s in services { s.runtimeLoaded() }; for s in services { s.runtimeCalibrated() }
        advancePastStart(p)
        // c (seat 2, a guest) moves: the host's game gets it, and the host passes it on to b and d, as c's
        let before = runtimes.map { $0.received.filter { $0.kind == "peer" }.count }
        let c = services[2]
        let move = MultiplayerPacket(lobbyID: c.lobby!.id, matchID: c.lobby!.matchID, sender: c.localID, sequence: 1, kind: "peer", reliable: false, payload: "pose")
        runtimes[2].outgoing.append(String(data: try JSONEncoder().encode(move), encoding: .utf8)!)
        advance(p, by: 0.2)
        let got = runtimes.map { $0.received.filter { $0.kind == "peer" } }
        for n in [0, 1, 3] {
            XCTAssertEqual(got[n].count - before[n], 1, "phone \(ids[n]) gets c's move once")
            XCTAssertEqual(got[n].last?.sender, "c", "as c's, not the host's")
        }
        XCTAssertEqual(got[2].count, before[2], "c does not get its own move back")
    }

    func testPlayersSharingATVSetUpOneAfterTheOther() {
        var tv = MultiplayerParticipant(id: "tv", name: "Ana", seat: 1, hasScreen: true, view: .split)
        var pad = MultiplayerParticipant(id: "pad", name: "Ben", seat: 0, view: .controllerOnly)
        func lobby() -> MultiplayerLobby { MultiplayerLobby(ownerID: "pad", participants: [pad, tv]) }
        XCTAssertNil(lobby().setupTurnAhead(of: "tv"), "the phone with the TV goes first, whatever its seat")
        XCTAssertEqual(lobby().setupTurnAhead(of: "pad")?.id, "tv")
        tv.setupStep = "timing"; XCTAssertEqual(lobby().setupTurnAhead(of: "pad")?.id, "tv", "still mid-setup")
        tv.setupStep = "ready"; XCTAssertNil(lobby().setupTurnAhead(of: "pad"), "through the timing check: the next player's turn")
        tv.setupStep = nil; tv.calibrated = true; XCTAssertNil(lobby().setupTurnAhead(of: "pad"))
        tv.calibrated = false; tv.connected = false
        XCTAssertNil(lobby().setupTurnAhead(of: "pad"), "nobody waits on a player who is gone")
        tv.connected = true
        // a Nearby lobby (same room) where both phones have a TV: seat order
        tv.view = .near; pad.view = .near; pad.hasScreen = true
        var room = lobby(); room.sharedScreen = true
        XCTAssertNil(room.setupTurnAhead(of: "pad")); XCTAssertEqual(room.setupTurnAhead(of: "tv")?.id, "pad")
        // apart, a TV each: no waiting
        room.sharedScreen = false
        XCTAssertNil(room.setupTurnAhead(of: "tv")); XCTAssertNil(room.setupTurnAhead(of: "pad"))
        // golf never waits
        room.sharedScreen = true; room.sport = .golf
        XCTAssertNil(room.setupTurnAhead(of: "tv"))
    }

    @MainActor final class Bus {
        var links: [String: Link] = [:]
        /// Messages on a link with delay, waiting for the test clock to reach their arrival time.
        var inFlight: [(at: Double, deliver: () -> Void)] = []
        var time = 0.0
        func link(_ id: String) -> Link { let result = Link(id: id, bus: self); links[id] = result; return result }
        /// Moves the bus clock to `now` and delivers, in order, every message that has arrived by then.
        func flush(to now: Double) {
            time = now
            let due = inFlight.filter { $0.at <= now + 1e-9 }.sorted { $0.at < $1.at }
            inFlight.removeAll { $0.at <= now + 1e-9 }
            for item in due { item.deliver() }
        }
    }
    final class Link: MultiplayerTransport {
        let localID: String
        unowned let bus: Bus
        var onData: ((Data, String) -> Void)?
        var onPeersChanged: (() -> Void)?
        var onError: ((Error) -> Void)?
        var connected = true
        /// A link that is still "connected" but delivers nothing: the player has gone quiet without the transport noticing.
        var drop = false
        var dropKinds: Set<String> = []
        /// Refuses unreliable messages bigger than this, as Apple's GameKit might.
        var refuseUnreliableOver: Int?
        var refused = 0
        /// Seconds a message takes to arrive (0 = at once). Delayed messages wait on the bus until `Bus.flush` reaches them.
        var oneWayDelay = 0.0
        /// Share of unreliable messages that never arrive (0...1), drawn from a fixed seed so a test repeats exactly.
        var lossRate = 0.0
        private var seed: UInt64 = 20261010
        private func chance() -> Double { seed = seed &* 6364136223846793005 &+ 1442695040888963407; return Double(seed >> 11) / Double(1 << 53) }
        /// The links this one reaches (nil: every other link that reaches it). A nearby guest reaches only its host (a star).
        var reach: Set<String>?
        var peers: [String] { connected ? bus.links.keys.filter { $0 != localID && (reach?.contains($0) ?? bus.links[$0]?.reach.map { $0.contains(localID) } ?? true) }.sorted() : [] }
        var sent: [MultiplayerPacket] = []
        /// How each accepted message was actually sent (the packet's own `reliable` field is only advice).
        var transportModes: [(kind: String, reliable: Bool)] = []
        init(id: String, bus: Bus) { localID = id; self.bus = bus }
        func send(_ data: Data, to ids: [String]?, reliable: Bool) throws {
            if !reliable, let limit = refuseUnreliableOver, data.count > limit { refused += 1; throw MultiplayerError.unavailable("too big to send unreliably") }
            if let packet = try? JSONDecoder().decode(MultiplayerPacket.self, from: data) { sent.append(packet); transportModes.append((kind: packet.kind, reliable: reliable)) }
            if drop || (try? JSONDecoder().decode(MultiplayerPacket.self, from: data)).map({ dropKinds.contains($0.kind) }) == true { return }
            if lossRate > 0, !reliable, chance() < lossRate { return }   // reliable messages are resent by the real transport
            for id in ids ?? peers where reach == nil || reach!.contains(id) {
                if oneWayDelay > 0 { let from = localID, network = bus; bus.inFlight.append((at: bus.time + oneWayDelay, deliver: { [weak network] in network?.links[id]?.onData?(data, from) })) }
                else { bus.links[id]?.onData?(data, localID) }
            }
        }
        func disconnect() { bus.links.removeValue(forKey: localID); for link in bus.links.values { link.onPeersChanged?() } }
    }
    @MainActor final class Runtime {
        var received: [MultiplayerPacket] = []
        var outgoing: [String] = []
        var configurations: [MultiplayerMatchConfiguration] = []
        var time: Double = 100
        func service() -> MultiplayerService {
            let s = MultiplayerService(sendToRuntime: { [self] text in
                if let p = try? JSONDecoder().decode(MultiplayerPacket.self, from: Data(text.utf8)) { received.append(p) }; return true
            }, pollRuntime: { [self] in outgoing.isEmpty ? nil : outgoing.removeFirst() }, clock: { [self] in time })
            s.onMatchRequested = { [self] in configurations.append($0) }; s.onReturnToLobby = {}
            return s
        }
    }
    @MainActor struct Party {
        let bus: Bus; let services: [MultiplayerService]; let runtimes: [Runtime]
        var host: MultiplayerService { services[0] }
        func close() { for s in services.reversed() { s.leave() } }
    }
    /// `screens[n]` says whether phone n has a TV connected; by default every phone does, as in a two-TV match.
    func party(_ count: Int = 4, screens: [Bool]? = nil, sharedScreen: Bool = true) throws -> Party {
        let bus = Bus(), runtime = Runtime(), host = runtime.service()
        host.setScreen(screens?[0] ?? true)
        try host.host(using: bus.link("a"))
        try host.setSharedScreen(sharedScreen)
        var services = [host], runtimes = [runtime]
        for n in 1..<count { let r = Runtime(), s = r.service(); s.setScreen(screens?[n] ?? true); try s.connect(using: bus.link(String(UnicodeScalar(97+n)!))); services.append(s); runtimes.append(r) }
        return Party(bus: bus, services: services, runtimes: runtimes)
    }
    func start(_ p: Party, _ sport: MultiplayerSport = .tennis) throws {
        try p.host.configure(sport)
        for s in p.services where s.localSeat >= 0 { try s.setReady(true) }
        try p.host.startMatch()
        for s in p.services where s.localSeat >= 0 { s.runtimeLoaded() }
        // Tennis players then point their phone at the TV and tap Ready; play starts when all have.
        if sport == .tennis { for s in p.services where s.localSeat >= 0 { s.runtimeCalibrated() } }
    }
    /// Disconnects the guest "b" and brings it back, as the transport would when a phone drops and returns.
    func dropAndReturn(_ p: Party, _ id: String = "b") {
        let link = p.bus.links.removeValue(forKey: id)!; link.connected = false
        p.bus.links["a"]!.onPeersChanged?(); link.onPeersChanged?()
        link.connected = true; p.bus.links[id] = link
        p.bus.links["a"]!.onPeersChanged?(); link.onPeersChanged?()
    }
    func packet(_ service: MultiplayerService, kind: String, sender: String, sequence: Int64 = 10000, payload: String = "") throws -> Data {
        try JSONEncoder().encode(MultiplayerPacket(lobbyID: service.lobby!.id, matchID: service.lobby!.matchID, sender: sender, sequence: sequence, kind: kind, payload: payload))
    }
    func testSharedPhoneGuestsLoadWithHostAndKeepIndependentLooks() throws {
        let bus=Bus(); let phone=bus.link("host"); let host=MultiplayerService(sendToRuntime:{_ in true},pollRuntime:{nil})
        host.onMatchRequested={ _ in }; defer { host.leave() }
        try host.host(using:phone,sharedPhone:true);try host.configure(.golf,venue:"cliffside")
        try host.addLocalGuest();try host.addLocalGuest();try host.addLocalGuest()
        XCTAssertEqual(host.lobby?.participants.count,4);XCTAssertTrue(host.lobby!.valid())
        let guests=host.lobby!.participants.filter(\.isGuest)
        XCTAssertEqual(Set(guests.compactMap{$0.loadout?.colours["shirt"]}).count,3)
        XCTAssertTrue(guests.allSatisfy{$0.controllerID==host.localID && $0.loadout?.valid()==true})
        // (12-02: a lobby seats 8, it was 4)
        for _ in 0..<(PartyLimits.maxPlayers-4) { try host.addLocalGuest() }
        XCTAssertEqual(host.lobby?.competitors.count,PartyLimits.maxPlayers)
        XCTAssertThrowsError(try host.addLocalGuest());try host.setReady(true);try host.startMatch();host.runtimeLoaded()
        XCTAssertEqual(host.lobby?.phase,.playing);XCTAssertTrue(host.lobby!.competitors.allSatisfy(\.loaded))
    }
    /// Pass the phone needs no network: a lobby only this phone is in (no listener, so no Local Network prompt, and nobody can
    /// join), its guests ready, straight into loading, and no "keep waiting or leave" choice however long this one phone takes.
    func testPassThePhoneIsALobbyOfOnePhoneWithNoNetwork() throws {
        var now=100.0
        let host=MultiplayerService(sendToRuntime:{_ in true},pollRuntime:{nil},clock:{now})
        host.onMatchRequested={ _ in }; defer { host.leave() }
        try host.host(using:SharedPhoneTransport(),sharedPhone:true);try host.configure(.golf)
        try host.addLocalGuest();try host.addLocalGuest()
        XCTAssertTrue(host.isNearby,"guests can be added on the shared phone")
        XCTAssertEqual(host.lobby?.participants.count,3);XCTAssertEqual(host.lobby?.venue,"cliffside")
        try host.setReady(true);try host.startMatch()
        XCTAssertEqual(host.lobby?.phase,.loading)
        now+=60;host.update()
        XCTAssertFalse(host.loadingNeedsDecision,"one phone has nobody to wait for")
    }
    func testSharedGuestsAndSeparatePhoneKeepTheirOwnSeatsAndLooks() throws {
        let bus=Bus(), runtime=Runtime(), remoteRuntime=Runtime()
        let host=runtime.service(), remote=remoteRuntime.service()
        defer { remote.leave();host.leave() }
        try host.host(using:bus.link("host"),sharedPhone:true);try host.configure(.golf,venue:"cliffside")
        try host.addLocalGuest();try host.addLocalGuest()
        let look=MultiplayerLoadout(skinHex:"A8704E",colours:["shirt":"78C5E8"],emotes:EmoteCatalog.defaults,shirtHex:"78C5E8")
        remote.setIdentity(name:"Sam",female:true,loadout:look)
        try remote.connect(using:bus.link("remote"))
        XCTAssertEqual(remote.localSeat,3);XCTAssertEqual(host.lobby,remote.lobby)
        XCTAssertEqual(host.lobby?.participants.first{$0.id=="remote"}?.loadout,look)
        XCTAssertTrue(host.lobby!.participants.allSatisfy(\.connected))
        try host.setReady(true);XCTAssertFalse(host.lobby!.canStart)
        try remote.setReady(true);try host.startMatch();host.runtimeLoaded()
        XCTAssertEqual(host.lobby?.phase,.loading)
        remote.runtimeLoaded();XCTAssertEqual(host.lobby?.phase,.playing)
        XCTAssertTrue(remoteRuntime.configurations.last!.usesHostGolfDisplay)
        XCTAssertFalse(runtime.configurations.last!.usesHostGolfDisplay)
        XCTAssertTrue(host.lobby!.competitors.allSatisfy(\.loaded))
    }
    func testGolfPartyPhoneScreens() async throws {
        let session=SportsSession.shared
        let before=session.golfController;let oldPhase=session.golfPhase;let oldReady=session.ready;let oldPaused=session.paused
        defer { session.golfController=before;session.golfPhase=oldPhase;session.ready=oldReady;session.paused=oldPaused }
        let players=(0..<4).map { GolfControllerReading.PartyPlayer(seat:$0,name:$0==0 ? "Adnan" : "Guest \($0)",controlled:true,canEmote:true,emotes:EmoteCatalog.defaults) }
        var reading=GolfControllerReading.reference
        reading.party = .init(turn:0,shotID:1,player:"Adnan",outcome:"FAIRWAY",phase:"result",myTurn:true,shared:true,putt:false,resultSeconds:2,carry:176,roll:22,apex:28,total:198,players:players)
        session.golfController=reading;session.golfPhase="Result";session.ready=true;session.paused=false
        session.loading.begin(now:.now);session.loading.markReady();session.loading.skip()
        let scene=try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap{$0 as? UIWindowScene}.first)
        let window=UIWindow(windowScene:scene);window.frame=CGRect(x:0,y:0,width:402,height:874)
        let host=UIHostingController(rootView:GolfPhoneController(session:session));host.safeAreaRegions=[]
        window.rootViewController=host;window.isHidden=false;host.view.frame=window.bounds
        defer { window.isHidden=true }
        try await Task.sleep(for:.milliseconds(500));host.view.layoutIfNeeded()
        let out=URL(fileURLWithPath:#filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("work/golf-party/native-proof")
        try FileManager.default.createDirectory(at:out,withIntermediateDirectories:true)
        let format=UIGraphicsImageRendererFormat();format.scale=2
        let image=UIGraphicsImageRenderer(size:window.bounds.size,format:format).image { _ in host.view.drawHierarchy(in:window.bounds,afterScreenUpdates:true) }
        try XCTUnwrap(image.pngData()).write(to:out.appendingPathComponent("phone-result.png"))
        XCTAssertEqual(session.golfController.party?.players.filter(\.controlled).count,4)
    }
    func testNearbyCodeAndForgedGuestOwnership() {
        XCTAssertEqual(LocalMultiplayerTransport.joinCode(for:"abc12345-6789-1234-5678-123456789012"),"ABC123")
        let host=MultiplayerParticipant(id:"host",name:"Host",seat:0)
        let guest=MultiplayerParticipant(id:"guest",name:"Guest",seat:1,controllerID:"intruder")
        XCTAssertFalse(MultiplayerLobby(ownerID:"host",sport:.golf,participants:[host,guest]).valid())
    }
    func testFourPersonPartyAgreesOnOwnerSeatsAndWatchers() throws {
        let p = try party(); defer { p.close() }
        XCTAssertEqual(p.host.localSeat, 0)
        for s in p.services { XCTAssertEqual(s.lobby, p.host.lobby); XCTAssertEqual(s.lobby?.participants.count, 4); XCTAssertEqual(s.lobby?.competitors.count, 2) }
        XCTAssertEqual(p.services[2].localSeat, -1); XCTAssertEqual(p.services[3].localSeat, -1)
    }
    func testGolfConfigurationSeatsAllFourAndClearsReady() throws {
        let p = try party(); defer { p.close() }; try p.host.setReady(true); try p.host.configure(.golf)
        XCTAssertFalse(p.host.lobby!.canStart); XCTAssertEqual(p.services.map(\.localSeat), [0,1,2,3]); XCTAssertTrue(p.host.lobby!.participants.allSatisfy { !$0.ready })
    }
    func testStartRequiresReadyCompetitorsAndOwner() throws {
        let p = try party(); defer { p.close() }; XCTAssertThrowsError(try p.host.startMatch()); XCTAssertThrowsError(try p.services[1].configure(.golf))
        try p.host.setReady(true); XCTAssertThrowsError(try p.host.startMatch())
    }
    func testObserversDoNotBlockLoadingAndEveryPhoneGetsOwnConfiguration() throws {
        let p = try party(); defer { p.close() }; try start(p)
        for (i,s) in p.services.enumerated() { XCTAssertEqual(s.lobby?.phase, .playing); XCTAssertEqual(p.runtimes[i].configurations.last?.localID,s.localID); XCTAssertEqual(p.runtimes[i].configurations.last?.matchID,p.host.lobby?.matchID) }
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "run" })
    }
    func testObserverInputAndForgedSenderCannotControlHost() throws {
        let p = try party(); defer { p.close() }; try start(p)
        let before = p.runtimes[0].received.count
        try p.bus.links["c"]!.send(packet(p.host,kind:"input",sender:"b"),to:["a"],reliable:true)
        XCTAssertEqual(before,p.runtimes[0].received.count)
        try p.bus.links["b"]!.send(packet(p.host,kind:"input",sender:"c"),to:["a"],reliable:true)
        XCTAssertEqual(p.runtimes[0].received.last?.sender,"b")
    }
    func testStaleMatchAndDuplicateSequenceAreRejected() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        var stale = MultiplayerPacket(lobbyID:p.host.lobby!.id,matchID:"old",sender:"b",sequence:10000,kind:"input")
        let before=p.runtimes[0].received.count
        try p.bus.links["b"]!.send(JSONEncoder().encode(stale),to:["a"],reliable:true); XCTAssertEqual(before,p.runtimes[0].received.count)
        stale.matchID=p.host.lobby!.matchID; stale.sequence+=1
        let data=try JSONEncoder().encode(stale); try p.bus.links["b"]!.send(data,to:["a"],reliable:true); try p.bus.links["b"]!.send(data,to:["a"],reliable:true)
        XCTAssertEqual(before+1,p.runtimes[0].received.count)
    }
    func testReturnAndSportSwitchPreservePartyButCreateFreshContest() throws {
        let p=try party(); defer { p.close() }; try start(p)
        let partyID=p.host.lobby!.id, match=p.host.lobby!.matchID
        try p.host.returnToLobby(); XCTAssertEqual(p.host.lobby?.id,partyID); XCTAssertEqual(p.host.lobby?.phase,.lobby)
        try start(p,.golf); XCTAssertNotEqual(p.host.lobby?.matchID,match); XCTAssertEqual(p.host.lobby?.participants.count,4); XCTAssertEqual(p.host.lobby?.competitors.count,4)
    }
    /// 12-02: the app's own cap is eight players and a screen (it had been four; Game Center allows sixteen).
    func testTenthPersonIsNotAdmitted() throws {
        let p=try party(PartyLimits.maxParticipants); defer { p.close() }; let r=Runtime(), extra=r.service(); defer { extra.leave() }
        try extra.connect(using:p.bus.link("z")); XCTAssertEqual(p.host.lobby?.participants.count,PartyLimits.maxParticipants); XCTAssertNotNil(p.host.lastError); XCTAssertNil(extra.lobby)
    }
    func testLateViewerGetsLaunchAndLoadedRequestsCheckpoint() throws {
        let p=try party(2); defer { p.close() }; try start(p)
        let r=Runtime(), viewer=r.service(); defer { viewer.leave() }; try viewer.connect(using:p.bus.link("c"))
        XCTAssertEqual(viewer.localSeat,-1); XCTAssertEqual(r.configurations.count,1)
        viewer.runtimeLoaded(); XCTAssertTrue(r.received.contains { $0.kind=="run" }); XCTAssertTrue(p.runtimes[0].received.contains { $0.kind=="snapshotRequest" })
    }
    func testSpectatorLeavingDoesNotSuspendPlay() throws {
        let p=try party(); defer { p.close() }; try start(p); p.services[2].leave()
        XCTAssertEqual(p.host.lobby?.phase,.playing); XCTAssertFalse(p.runtimes[0].received.contains { $0.kind=="suspend"||$0.kind=="drop" })
    }
    func testCompetitorRecoveryAndExpiry() throws {
        let p=try party(2); defer { p.close() }; try start(p)
        try p.bus.links["b"]!.send(packet(p.host,kind:"availability",sender:"b",payload:"false"),to:["a"],reliable:true)
        XCTAssertEqual(p.runtimes[0].received.last?.kind,"suspend")
        try p.bus.links["b"]!.send(packet(p.host,kind:"availability",sender:"b",sequence:10001,payload:"true"),to:["a"],reliable:true)
        XCTAssertEqual(p.runtimes[0].received.last?.kind,"resumePeer")
        try p.bus.links["b"]!.send(packet(p.host,kind:"availability",sender:"b",sequence:10002,payload:"false"),to:["a"],reliable:true)
        p.runtimes[0].time+=16;p.host.update();XCTAssertEqual(p.runtimes[0].received.last?.kind,"suspend","away, not out yet (AwayPolicy)")
        p.runtimes[0].time+=MultiplayerTuning.awayLimitSeconds;p.host.update();XCTAssertEqual(p.runtimes[0].received.last?.kind,"drop");XCTAssertEqual(p.host.lobby?.participants.first { $0.id=="b" }?.seat,-1)
    }
    func testSharedStartWaitsForTheLatestClientCoverDeadline() throws {
        let p=try party(2); defer { p.close() }
        for service in p.services { try service.setReady(true) }; try p.host.startMatch()
        p.host.runtimeLoaded(readyAfter: 0.2); p.services[1].runtimeLoaded(readyAfter: 1.5)
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated()   // tennis: the shared start follows the setup
        let starts = p.runtimes.compactMap { runtime in runtime.received.last(where: { $0.kind == "run" }).flatMap { Double($0.payload) } }
        XCTAssertEqual(starts.count, 2); XCTAssertEqual(starts[0], starts[1])
        XCTAssertGreaterThanOrEqual(starts[0], p.runtimes[0].time + 2.0)
    }

    func testLoadingTimeoutLeavesPartyRecoverable() throws {
        let p = try party(2); defer { p.close() }
        try p.host.setReady(true); try p.services[1].setReady(true); try p.host.startMatch()
        p.runtimes[0].time += 20; p.host.update()
        XCTAssertEqual(p.host.lobby?.phase, .loading); XCTAssertEqual(p.services[1].lobby?.phase, .loading)
        XCTAssertTrue(p.host.loadingNeedsDecision); XCTAssertTrue(p.services[1].loadingNeedsDecision)
        try p.services[1].keepWaitingForLoad()
        XCTAssertFalse(p.host.loadingNeedsDecision); XCTAssertFalse(p.services[1].loadingNeedsDecision)
        p.runtimes[0].time += 21; p.host.update(); XCTAssertTrue(p.host.loadingNeedsDecision)
        p.host.runtimeLoaded(); p.services[1].runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .calibrating); XCTAssertFalse(p.host.loadingNeedsDecision)
        XCTAssertFalse(p.services[1].loadingNeedsDecision)
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }
    func testRematchUsesAFreshReadinessBarrierAndRejectsRepeatedInput() throws {
        let p = try party(); defer { p.close() }; try start(p)
        try p.services[2].queueForNextMatch()
        let old = try XCTUnwrap(p.host.lobby?.matchID)
        let result = MultiplayerPacket(lobbyID:p.host.lobby!.id,matchID:old,sender:"a",kind:"result",payload:"{\"winner\":0,\"reason\":\"complete\"}")
        p.runtimes[0].outgoing.append(String(decoding:try JSONEncoder().encode(result),as:UTF8.self)); p.host.update()
        XCTAssertThrowsError(try p.services[1].rematch())
        try p.host.rematch()
        let next = try XCTUnwrap(p.host.lobby?.matchID)
        XCTAssertNotEqual(next, old)
        XCTAssertEqual(p.services.map(\.localSeat), [0,1,-1,-1], "Rematch keeps the same competitors")
        for s in p.services { XCTAssertEqual(s.lobby?.phase, .loading); XCTAssertFalse(s.lobby!.competitors.contains(where: \.loaded)) }
        XCTAssertThrowsError(try p.host.rematch())
        XCTAssertEqual(p.host.lobby?.matchID, next)
        p.host.runtimeLoaded(); XCTAssertEqual(p.host.lobby?.phase, .loading)
        p.services[1].runtimeLoaded(); XCTAssertEqual(p.host.lobby?.phase, .calibrating)
        XCTAssertFalse(p.host.lobby!.competitors.contains(where: \.calibrated), "A rematch sets the controllers up again")
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated(); XCTAssertEqual(p.host.lobby?.phase, .playing)
        for r in p.runtimes { XCTAssertEqual(r.configurations.count, 2) }
    }
    func testTheHostLeavingTheAppKeepsTheMatchGoing() throws {
        // AwayPolicy: the match goes on without the host (the guest's game hands the host's side to the CPU) and the host rejoins.
        let p=try party(2);defer {p.close()};try start(p);p.host.setForeground(false)
        XCTAssertEqual(p.host.lobby?.phase,.playing);XCTAssertEqual(p.services[1].lobby?.phase,.playing)
        XCTAssertTrue(p.runtimes[1].received.contains { $0.kind == "suspend" && $0.payload == "a" }, "the guest's game is told the host is away")
        p.host.setForeground(true)
        XCTAssertTrue(p.runtimes[1].received.contains { $0.kind == "resumePeer" && $0.payload == "a" }, "...and that it is back")
        XCTAssertEqual(p.services[1].lobby?.phase,.playing)
    }
    func testAGuestWaitsForAMissingHostUntilTheAwayLimit() throws {
        let p=try party(2);defer {p.close()};try start(p); advancePastStart(p)
        let link=p.bus.links.removeValue(forKey:"a")!;link.connected=false;p.bus.links["b"]!.onPeersChanged?()
        advance(p, by: 60)
        XCTAssertEqual(p.services[1].lobby?.phase,.playing,"the host may only be out of the app: the match waits")
        advance(p, by: MultiplayerTuning.awayLimitSeconds)
        XCTAssertEqual(p.services[1].lobby?.phase,.interrupted)
        XCTAssertEqual(p.services[1].lastError,"The host was away too long, so the match ended.")
        link.connected=true;p.bus.links["a"]=link
    }
    func testWinnerStaysAndQueuedViewerTakesLoserSeat() throws {
        let p=try party();defer {p.close()};try start(p);try p.services[2].queueForNextMatch()
        let result=MultiplayerPacket(lobbyID:p.host.lobby!.id,matchID:p.host.lobby!.matchID,sender:"a",kind:"result",payload:"{\"winner\":1,\"reason\":\"complete\"}")
        p.runtimes[0].outgoing.append(String(decoding:try JSONEncoder().encode(result),as:UTF8.self));p.host.update();try p.host.returnToLobby()
        XCTAssertEqual(p.services[1].localSeat,1);XCTAssertEqual(p.services[2].localSeat,0);XCTAssertEqual(p.host.localSeat,-1)
    }
    /// The bridge reporting dropped packets is logged and play goes on: ending the match here (owner) or leaving it (guest) was what
    /// ejected guests mid-match. A lost versus call is caught by the next point's ready check in Unity.
    func testBridgeOverflowIsLoggedAndTheMatchPlaysOn() throws {
        let p=try party(2);defer {p.close()};try start(p)
        let error=MultiplayerPacket(kind:"bridgeError",payload:"Queue overflow")
        p.runtimes[0].outgoing.append(String(decoding:try JSONEncoder().encode(error),as:UTF8.self));p.host.update()
        p.runtimes[1].outgoing.append(String(decoding:try JSONEncoder().encode(error),as:UTF8.self));p.services[1].update()
        XCTAssertEqual(p.host.lobby?.phase,.playing);XCTAssertEqual(p.services[1].lobby?.phase,.playing)
        XCTAssertNil(p.host.lastError);XCTAssertNil(p.services[1].lastError)
        XCTAssertFalse(p.runtimes[1].received.contains { $0.kind=="stop" },"the guest keeps its match")
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind=="suspend" })
    }
    func testReconnectingCompetitorReloadsBeforeResume() throws {
        // Golf: reloading the game is enough. (Tennis also needs the controller set up again: see the calibration tests.)
        let p=try party(2);defer {p.close()};try start(p,.golf)
        let link=p.bus.links.removeValue(forKey:"b")!;link.connected=false;p.bus.links["a"]!.onPeersChanged?();link.onPeersChanged?()
        XCTAssertEqual(p.runtimes[0].received.last?.kind,"suspend");XCTAssertEqual(p.services[1].lobby?.phase,.playing,"it waits to get back in (AwayPolicy)")
        let prior=p.runtimes[0].received.filter {$0.kind=="resumePeer"}.count
        link.connected=true;p.bus.links["b"]=link;p.bus.links["a"]!.onPeersChanged?();link.onPeersChanged?()
        // (it kept its match while it waited, so the owner's repeated launch is the same match and nothing new is loaded)
        XCTAssertEqual(p.runtimes[1].configurations.count,1);XCTAssertEqual(p.runtimes[0].received.filter {$0.kind=="resumePeer"}.count,prior)
        p.services[1].runtimeLoaded();XCTAssertEqual(p.runtimes[0].received.filter {$0.kind=="resumePeer"}.count,prior+1);XCTAssertEqual(p.host.lobby?.phase,.playing)
    }
    // MARK: Tennis setup (calibration) before play

    /// Both tennis phones have loaded and are now setting up their controllers.
    private func loadedTennisParty(_ count: Int = 2) throws -> Party {
        let p = try party(count)
        try p.host.setReady(true); try p.services[1].setReady(true); try p.host.startMatch()
        for s in p.services where s.localSeat >= 0 { s.runtimeLoaded() }
        return p
    }
    /// 11-26: the hold-to-fill circle's steps reach the other phone THROUGH the host (it dropped every one of them before: the shared-TV
    /// setup never finished). Earlier tests set the steps straight into the lobby, around the host, which is how this went unnoticed.
    func testHoldStepsTravelThroughTheHostBothWays() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        func step(_ id: String, on s: MultiplayerService) -> String? { s.lobby?.participants.first { $0.id == id }?.setupStep }
        for sent in [SportsGlowStep.encode(holding: true, progress: nil), SportsGlowStep.encode(holding: false, progress: nil), SportsGlowStep.done] {
            p.services[1].runtimeSetupStep(sent)
            XCTAssertEqual(step("b", on: p.host), sent, "the host keeps the guest's \(sent)")
            XCTAssertEqual(step("b", on: p.services[1]), sent, "and passes it back round")
        }
        for sent in [SportsGlowStep.encode(holding: true, progress: 40), SportsGlowStep.done] {
            p.host.runtimeSetupStep(sent)
            XCTAssertEqual(step("a", on: p.host), sent, "the host keeps its own \(sent)")
            XCTAssertEqual(step("a", on: p.services[1]), sent, "and the guest sees it")
        }
    }
    func testCalibrationCanCompleteBeforeEitherCourtLoadsAndSurvivesThePhaseChange() throws {
        let p = try party(2); defer { p.close() }
        for s in p.services { try s.setReady(true) }; try p.host.startMatch()
        p.services[1].runtimeSetupStep("ready")
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.setupStep, "ready")
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .loading)
        XCTAssertTrue(p.host.lobby!.competitors.allSatisfy(\.calibrated))
        p.host.runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .loading, "local calibration must not wait for the remote renderer")
        p.services[1].runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .playing, "loading completion must preserve both players' Ready acknowledgements")
        XCTAssertTrue(p.host.lobby!.competitors.allSatisfy(\.calibrated))
        for r in p.runtimes { XCTAssertEqual(r.received.filter { $0.kind == "run" }.count, 1) }
    }

    func testConnectionCheckRunsWhileCourtsLoadAndDoesNotAddAnotherSetupWait() throws {
        let p = try party(2); defer { p.close() }
        for service in p.services { try service.setReady(true) }; try p.host.startMatch()
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated()
        run(p, for: 4)
        XCTAssertEqual(p.host.lobby?.phase, .loading)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.linkOK, true)
        p.host.runtimeLoaded(); p.services[1].runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .playing, "the connection check must not restart when the last court loads")
    }

    func testARealRuntimeReloadCannotResendItsPreviousCalibrationAsReady() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated()
        p.services[1].runtimeLoaded()
        run(p, for: 2)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.calibrated, false)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "suspend" })
        p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.calibrated, true)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "resumePeer" })
    }

    func testDroppedCalibrationIsRetriedUntilTheHostAcknowledgesIt() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        p.host.runtimeCalibrated()
        p.bus.links["b"]!.dropKinds = ["calibrated"]
        p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .calibrating)
        p.bus.links["b"]!.dropKinds = []
        run(p, for: 1.5)
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        XCTAssertEqual(p.services[1].lobby?.participants.first { $0.id == "b" }?.calibrated, true)
    }

    func testLostLoadingAcknowledgementRetriesWithoutResettingReady() throws {
        let p = try party(2); defer { p.close() }
        for s in p.services { try s.setReady(true) }; try p.host.startMatch()
        p.bus.links["a"]!.dropKinds = ["lobby"]
        p.services[1].runtimeLoaded(); p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.services[1].lobby?.participants.first { $0.id == "b" }?.loaded, false)
        p.host.runtimeLoaded(); p.host.runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        p.bus.links["a"]!.dropKinds = []
        run(p, for: 1.5)
        XCTAssertEqual(p.services[1].lobby?.phase, .playing)
        XCTAssertTrue(p.host.lobby!.competitors.allSatisfy(\.calibrated), "repeated loaded reports must be idempotent")
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" })
    }

    func testMissingRunMessageIsRecoveredAndBothPhonesCountDownOnTheSameClock() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        p.bus.links["a"]!.dropKinds = ["run"]
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.host.startCountdown, 3)
        XCTAssertEqual(p.services[1].scheduledRunAt, 0)
        p.bus.links["a"]!.dropKinds = []
        run(p, for: 0.5)
        XCTAssertEqual(p.services[1].scheduledRunAt, p.host.scheduledRunAt)
        XCTAssertEqual(p.services[1].startCountdown, p.host.startCountdown)
        run(p, for: 3)
        XCTAssertNil(p.host.startCountdown); XCTAssertNil(p.services[1].startCountdown)
    }

    func testOnlineTennisNeedsAScreenEachUnlessSharingATVIsExplicit() throws {
        let p = try party(2, screens: [true, false], sharedScreen: false); defer { p.close() }
        for s in p.services { try s.setReady(true) }
        XCTAssertFalse(p.host.lobby!.canStart)
        XCTAssertTrue(p.host.lobby!.startReason.contains("must connect a TV"))
        XCTAssertThrowsError(try p.host.startMatch())
        try p.host.setSharedScreen(true)
        XCTAssertTrue(p.host.lobby!.canStart)
        try p.host.startMatch()
        XCTAssertEqual(p.runtimes[1].configurations.last?.localView, .controllerOnly)
    }

    func testQuickMatchRequiresTheLocalDisplayBeforeSearchingOrAuthenticating() async {
        let s = MultiplayerService()
        do { try await s.quickMatch(.tennis); XCTFail("Must connect this phone's TV first") }
        catch { XCTAssertTrue(error.localizedDescription.contains("AirPlay")) }
        XCTAssertFalse(s.searching); XCTAssertNil(s.lobby)
    }

    func testTennisWaitsForBothPlayersToSetUpTheirControllersBeforeRunning() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        for s in p.services { XCTAssertEqual(s.lobby?.phase, .calibrating) }
        XCTAssertFalse(p.runtimes.contains { $0.received.contains { $0.kind == "run" } }, "nothing starts while anyone is still setting up")
        p.host.runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .calibrating, "one player is not enough")
        XCTAssertFalse(p.runtimes.contains { $0.received.contains { $0.kind == "run" } })
        p.services[1].runtimeCalibrated()
        for s in p.services { XCTAssertEqual(s.lobby?.phase, .playing) }
        for r in p.runtimes { XCTAssertEqual(r.received.filter { $0.kind == "run" }.count, 1, "each runtime is told to start exactly once") }
        XCTAssertTrue(p.host.lobby!.competitors.allSatisfy(\.calibrated))
    }
    func testSpectatorsNeverHoldUpTheStart() throws {
        let p = try loadedTennisParty(3); defer { p.close() }
        p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated()
        for s in p.services { XCTAssertEqual(s.lobby?.phase, .playing) }
        XCTAssertEqual(p.services[2].localSeat, -1)
    }
    func testGolfGoesStraightToPlayingAndIgnoresCalibration() throws {
        let p = try party(2); defer { p.close() }; try start(p, .golf)
        for s in p.services { XCTAssertEqual(s.lobby?.phase, .playing) }
        p.services[1].runtimeCalibrated()
        XCTAssertFalse(p.host.lobby!.participants.contains(where: \.calibrated), "golf has nothing to calibrate")
    }
    func testCalibratedFromAnObserverOrAnOldMatchIsIgnored() throws {
        let p = try loadedTennisParty(3); defer { p.close() }
        p.services[2].runtimeCalibrated()
        // Sequence 0, so that the real packet from "b" later in this test is still newer than this one.
        let old = MultiplayerPacket(lobbyID: p.host.lobby!.id, matchID: "old", sender: "b", sequence: 0, kind: "calibrated")
        try p.bus.links["b"]!.send(JSONEncoder().encode(old), to: ["a"], reliable: true)
        p.host.runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .calibrating)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.calibrated, false)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "c" }?.calibrated, false)
        p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }
    func testAReconnectingPlayerDuringSetupReloadsAndSetsUpAgainBeforeTheMatchStarts() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        p.host.runtimeCalibrated()
        dropAndReturn(p)
        XCTAssertEqual(p.runtimes[1].configurations.count, 2, "the game is sent to the returning phone again")
        XCTAssertEqual(p.host.lobby?.phase, .calibrating)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.loaded, false)
        p.services[1].runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .calibrating, "loaded again is not set up again")
        p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "a" }?.calibrated, true, "the player who stayed does not repeat the setup")
    }
    func testAReloadedTennisPlayerStaysPausedUntilItHasPointedAtTheTVAgain() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        advance(p, by: 3)
        dropAndReturn(p)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.calibrated, false)
        let resumed = p.runtimes[0].received.filter { $0.kind == "resumePeer" }.count
        p.services[1].runtimeLoaded()
        XCTAssertEqual(p.runtimes[0].received.filter { $0.kind == "resumePeer" }.count, resumed, "reloading alone does not resume play")
        // Coming back to the foreground does not resume it either.
        try p.bus.links["b"]!.send(packet(p.host, kind: "availability", sender: "b", sequence: 30000, payload: "true"), to: ["a"], reliable: true)
        XCTAssertEqual(p.runtimes[0].received.filter { $0.kind == "resumePeer" }.count, resumed)
        p.services[1].runtimeCalibrated()
        XCTAssertEqual(p.runtimes[0].received.filter { $0.kind == "resumePeer" }.count, resumed + 1)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.calibrated, true)
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }
    func testAReloadedTennisPlayerGetsLongerThanADroppedConnectionToSetUpAgain() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        advance(p, by: 3)
        dropAndReturn(p); p.services[1].runtimeLoaded()
        advance(p, by: 50)   // (it used to be given up on after 15 s, then 45 s: an online match now keeps the place for the away limit)
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "drop" })
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.seat, 1)
        advance(p, by: MultiplayerTuning.awayLimitSeconds)   // ...but nobody waits forever
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "drop" && $0.payload == "b" })
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.seat, -1)
    }
    func testSetupIsAbandonedWhenAPlayerLeavesDuringIt() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        p.services[1].leave()
        XCTAssertEqual(p.host.lobby?.phase, .lobby, "the owner is not left waiting for someone who is gone")
        XCTAssertEqual(p.host.lastError, "The other player left during setup. Everyone is back in the lobby.")
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "stop" })
    }
    func testSetupThatDragsOnIsMentionedToEveryoneButNothingIsForced() throws {
        let p = try loadedTennisParty(); defer { p.close() }
        p.host.runtimeCalibrated()
        advance(p, by: 90)   // (pointing, the TV's flashes and the timing drill take most of a minute: 120 s before a word)
        XCTAssertNil(p.services[1].lastError)
        advance(p, by: 31)
        XCTAssertTrue(p.services[1].lastError?.hasPrefix("Still waiting for") == true, "everyone hears who is holding things up")
        XCTAssertTrue(p.services[1].lastError?.hasSuffix("to finish setting up.") == true)
        XCTAssertEqual(p.host.lobby?.phase, .calibrating, "...but the match is neither started nor cancelled for them")
        XCTAssertEqual(p.host.lobby?.competitors.count, 2)
    }

    // MARK: Roles: who has the TV

    private func startTennis(_ p: Party) throws {
        try p.host.configure(.tennis)
        for s in p.services where s.localSeat >= 0 { try s.setReady(true) }
        try p.host.startMatch()
    }
    func testOneTVOnTheOwnersPhoneMakesItSplitAndTheGuestAController() throws {
        let p = try party(2, screens: [true, false]); defer { p.close() }
        try startTennis(p)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "a" }?.view, .split)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.view, .controllerOnly)
        XCTAssertEqual(p.runtimes[0].configurations.last?.controllerOnly, false)
        XCTAssertEqual(p.runtimes[1].configurations.last?.controllerOnly, true, "the phone without a TV is only a controller")
        XCTAssertEqual(p.runtimes[1].configurations.last?.localView, .controllerOnly)
        XCTAssertEqual(p.services[1].lobby?.participants.first { $0.id == "a" }?.view, .split, "the guest sees the same roles")
    }
    func testOneTVOnTheGuestsPhoneMakesTheOwnerAHeadlessHost() throws {
        let p = try party(2, screens: [false, true]); defer { p.close() }
        try startTennis(p)
        XCTAssertEqual(p.runtimes[0].configurations.last?.controllerOnly, true, "the owner still runs the match, with nothing on screen")
        XCTAssertEqual(p.runtimes[1].configurations.last?.localView, .split)
        XCTAssertEqual(p.runtimes[1].configurations.last?.controllerOnly, false)
    }
    func testTwoTVsKeepEachPhoneOnItsOwnCourt() throws {
        let p = try party(2, screens: [true, true]); defer { p.close() }
        try startTennis(p)
        for i in 0..<2 {
            XCTAssertEqual(p.runtimes[i].configurations.last?.localView, .near)
            XCTAssertEqual(p.runtimes[i].configurations.last?.controllerOnly, false)
        }
    }
    func testNoTVAnywhereBlocksTennisWithAClearReason() throws {
        let p = try party(2, screens: [false, false]); defer { p.close() }
        try p.host.configure(.tennis)
        for s in p.services { try s.setReady(true) }
        XCTAssertFalse(p.host.lobby!.canStart)
        XCTAssertEqual(p.host.lobby?.startReason, "Connect one phone to a TV (AirPlay) to play")
        XCTAssertThrowsError(try p.host.startMatch())
        XCTAssertEqual(p.host.lobby?.phase, .lobby)
    }
    func testPluggingInOrLosingATVReevaluatesTheLobby() throws {
        let p = try party(2, screens: [false, false]); defer { p.close() }
        try p.host.configure(.tennis)
        for s in p.services { try s.setReady(true) }
        XCTAssertFalse(p.host.lobby!.canStart)
        p.services[1].setScreen(true)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.hasScreen, true, "the owner hears about the guest's TV")
        XCTAssertTrue(p.host.lobby!.canStart)
        XCTAssertEqual(p.services[1].lobby?.participants.first { $0.id == "b" }?.hasScreen, true, "...and so does everyone")
        p.services[1].setScreen(false)
        XCTAssertFalse(p.host.lobby!.canStart)
        p.host.setScreen(true)
        XCTAssertTrue(p.host.lobby!.canStart, "the owner's own TV counts too")
    }
    func testGolfNeedsNoScreenAndHasNoViews() throws {
        let p = try party(2, screens: [false, false]); defer { p.close() }
        try start(p, .golf)
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        XCTAssertTrue(p.host.lobby!.participants.allSatisfy { $0.view == nil })
        XCTAssertEqual(p.runtimes[0].configurations.last?.controllerOnly, false, "the golf owner's TV shows the round")
        XCTAssertEqual(p.runtimes[1].configurations.last?.controllerOnly, true, "golf guests watch the owner's TV, as before")
    }
    func testViewsAreClearedBetweenMatchesAndChosenAgainFromTheTVsThen() throws {
        let p = try party(2, screens: [true, false]); defer { p.close() }
        try startTennis(p)
        try p.host.returnToLobby()
        XCTAssertTrue(p.host.lobby!.participants.allSatisfy { $0.view == nil })
        p.services[1].setScreen(true); p.host.setScreen(false)
        for s in p.services { try s.setReady(true) }
        try p.host.startMatch()
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "a" }?.view, .controllerOnly)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.view, .split)
    }
    func testAPeerCannotClaimAViewOrASetupStateInItsHello() throws {
        let p = try party(2); defer { p.close() }
        let forged = MultiplayerParticipant(id: "x", name: "X", calibrated: true, hasScreen: true, view: .split)
        let hello = MultiplayerPacket(lobbyID: "", matchID: "", sender: "c", sequence: 1, kind: "hello", payload: String(decoding: try JSONEncoder().encode(forged), as: UTF8.self))
        try p.bus.link("c").send(JSONEncoder().encode(hello), to: ["a"], reliable: true)
        let joined = try XCTUnwrap(p.host.lobby?.participants.first { $0.id == "c" })
        XCTAssertNil(joined.view); XCTAssertFalse(joined.calibrated)
        XCTAssertTrue(joined.hasScreen, "a phone does say whether it has a TV")
    }
    func testViewsMustBeConsistentInALobby() {
        func lobby(_ sport: MultiplayerSport, _ views: [MultiplayerView?], seats: [Int] = [0, 1]) -> MultiplayerLobby {
            let people = views.enumerated().map { MultiplayerParticipant(id: "p\($0.offset)", name: "P", seat: seats[$0.offset], view: $0.element) }
            return MultiplayerLobby(ownerID: "p0", sport: sport, participants: people)
        }
        XCTAssertTrue(lobby(.tennis, [.split, .controllerOnly]).valid())
        XCTAssertTrue(lobby(.tennis, [.near, .near]).valid())
        XCTAssertTrue(lobby(.tennis, [nil, nil]).valid())
        XCTAssertFalse(lobby(.tennis, [.split, .split]).valid())
        XCTAssertFalse(lobby(.tennis, [.split, .near]).valid(), "the partner of a shared-screen phone has no screen of its own")
        XCTAssertFalse(lobby(.golf, [.near, nil]).valid(), "views are tennis only")
    }
    func testTheSharedTVsDelayReachesTheLobbyAndStaysWithinWhatTheGameWouldCredit() throws {
        let p = try party(2, screens: [true, false]); defer { p.close() }
        try startTennis(p)
        func delay(_ service: MultiplayerService, _ id: String) -> Double? { service.lobby?.participants.first { $0.id == id }?.screenDelay }
        p.host.setScreenDelay(0.17)
        XCTAssertEqual(try XCTUnwrap(delay(p.host, "a")), 0.17, accuracy: 1e-9)
        XCTAssertEqual(try XCTUnwrap(delay(p.services[1], "a")), 0.17, accuracy: 1e-9, "the controller-only phone hears it")
        p.host.setScreenDelay(5);    XCTAssertEqual(try XCTUnwrap(delay(p.host, "a")), 1, accuracy: 1e-9)
        p.host.setScreenDelay(-3);   XCTAssertEqual(try XCTUnwrap(delay(p.host, "a")), 0, accuracy: 1e-9)
        p.host.setScreenDelay(0.2);  p.host.setScreenDelay(.nan)
        XCTAssertEqual(try XCTUnwrap(delay(p.host, "a")), 0.2, accuracy: 1e-9, "a bad value is ignored")
        p.services[1].setScreenDelay(0.3)
        XCTAssertNil(delay(p.host, "b"), "a phone without a TV has no delay to report")
        try p.host.returnToLobby()
        XCTAssertNil(delay(p.host, "a"), "it is measured again for the next match")
    }
    func testAbsurdScreenDelaysAreRejectedInALobby() {
        func lobby(_ delay: Double?) -> MultiplayerLobby {
            MultiplayerLobby(ownerID: "a", participants: [MultiplayerParticipant(id: "a", name: "A", seat: 0, screenDelay: delay), MultiplayerParticipant(id: "b", name: "B", seat: 1)])
        }
        XCTAssertTrue(lobby(nil).valid()); XCTAssertTrue(lobby(0.3).valid())
        XCTAssertFalse(lobby(3).valid()); XCTAssertFalse(lobby(-0.1).valid()); XCTAssertFalse(lobby(Double.nan).valid())
    }
    /// proof/multiplayer/fixtures/tennis_one_tv_config.json is also parsed by NetworkViewTests.cs in Unity's tests, so the field
    /// names the owner writes and the ones Unity reads cannot drift apart unnoticed.
    func testTheOneTVConfigurationFixtureParsesAsTheOwnerWritesIt() throws {
        let url = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("proof/multiplayer/fixtures/tennis_one_tv_config.json")
        let data = try Data(contentsOf: url)
        let config = try JSONDecoder().decode(MultiplayerMatchConfiguration.self, from: data)
        XCTAssertTrue(config.valid())
        XCTAssertEqual(config.localView, .controllerOnly)
        XCTAssertTrue(config.controllerOnly)
        XCTAssertEqual(config.participants.first { $0.id == "host-phone" }?.view, .split)
        // Writing the same configuration produces the same field names the fixture has.
        let look = MultiplayerLoadout(gear: [:], skinHex: "E6AE7E", colours: [:], emotes: ["wave", "scuba", "spike"], shirtHex: "FF6B4A", shortsHex: "101D35")
        let host = MultiplayerParticipant(id: "host-phone", name: "Adnan", seat: 0, ready: true, hasScreen: true, view: .split, screenDelay: 0.17, loadout: look)
        let guest = MultiplayerParticipant(id: "guest-phone", name: "Sam", seat: 1, ready: true, hasScreen: false, view: .controllerOnly, female: true, left: true)
        let written = MultiplayerMatchConfiguration(lobbyID: "L", matchID: "M", hostID: "host-phone", localID: "guest-phone", sport: "tennis", venue: "resort", sets: 1, games: 3, seed: 1, participants: [host, guest])
        func keys(_ object: Any?) -> Set<String> { Set((object as? [String: Any])?.keys.map { $0 } ?? []) }
        let fixtureJSON = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let writtenJSON = try XCTUnwrap(JSONSerialization.jsonObject(with: JSONEncoder().encode(written)) as? [String: Any])
        XCTAssertEqual(keys(fixtureJSON), keys(writtenJSON))
        let fixtureHost = (fixtureJSON["participants"] as? [[String: Any]])?[0], writtenHost = (writtenJSON["participants"] as? [[String: Any]])?[0]
        XCTAssertEqual(keys(fixtureHost), keys(writtenHost))
        XCTAssertEqual(keys(fixtureHost?["loadout"]), keys(writtenHost?["loadout"]))
        XCTAssertEqual(keys((fixtureJSON["participants"] as? [[String: Any]])?[1]), keys((writtenJSON["participants"] as? [[String: Any]])?[1]))
        XCTAssertEqual((writtenHost?["view"] as? String), "split", "the enum is written as the plain word Unity reads")
        XCTAssertEqual(((writtenJSON["participants"] as? [[String: Any]])?[1]["view"] as? String), "none")
    }

    // MARK: Connection check before a tennis match

    /// Moves the clock in 10 ms steps, letting delayed messages arrive and every service run its update (pings, reports, timers).
    private func run(_ p: Party, for seconds: Double) {
        for _ in 0..<Int((seconds * 100).rounded()) {
            for r in p.runtimes { r.time += 0.01 }
            p.bus.flush(to: p.runtimes[0].time)
            for s in p.services { s.update() }
        }
    }
    /// A two-phone tennis party that has loaded; `calibrated` says whether both players have also finished setting up.
    private func linkCheckParty(delay: Double = 0, loss: Double = 0, calibrated: Bool = true) throws -> Party {
        let p = try party(2)
        try p.host.setReady(true); try p.services[1].setReady(true); try p.host.startMatch()
        for l in p.bus.links.values { l.oneWayDelay = delay; l.lossRate = loss }
        p.host.runtimeLoaded(); p.services[1].runtimeLoaded()
        run(p, for: 0.5)
        if calibrated { p.host.runtimeCalibrated(); p.services[1].runtimeCalibrated(); run(p, for: 0.5) }
        return p
    }
    func testBothPlayersReadyStartsAtOnceEvenOnAWeakConnection() throws {
        // 11-17: setup always said the connection was weak, then started anyway. Ready from both players is the only gate now.
        let p = try linkCheckParty(delay: 0.15, loss: 0.25); defer { p.close() }   // 300 ms round trip, a quarter of pings lost
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        XCTAssertEqual(p.services[1].lobby?.phase, .playing)
        XCTAssertFalse(p.host.lastError?.contains("weak") == true); XCTAssertFalse(p.services[1].lastError?.contains("weak") == true)
    }
    func testOnePlayerReadyKeepsWaitingForTheOther() throws {
        let p = try linkCheckParty(calibrated: false); defer { p.close() }
        p.host.runtimeCalibrated(); run(p, for: 12)
        XCTAssertEqual(p.host.lobby?.phase, .calibrating, "nothing starts the match until both have tapped Ready")
        p.services[1].runtimeCalibrated(); run(p, for: 0.5)
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }
    func testWithoutAGuestReportingTheOwnerDoesNotCallItSteady() throws {
        let p = try linkCheckParty(delay: 0.02, calibrated: false); defer { p.close() }
        run(p, for: 4)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.linkOK, true, "good pings for 4 s are steady")
        p.bus.links["b"]!.drop = true    // the guest goes quiet without the transport noticing
        run(p, for: 1.5)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.linkOK, false, "silence is not steadiness")
        p.bus.links["b"]!.drop = false
        run(p, for: 6)   // the pings lost during the silence must scroll out of the 20-ping window, then 1.5 s of good ones (modelled: ~4.3 s)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.linkOK, true, "...and it is steady again after a while of good pings")
    }
    func testTheConnectionCheckNeverHoldsUpGolfOrAMatchThatIsAlreadyRunning() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .golf)    // golf has no setup phase, so no check
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }
    func testLinkWindowGradesByRoundTripJitterAndLoss() {
        func window(_ rtts: [Double?]) -> LinkWindow {
            var w = LinkWindow(); var t = 0.0
            for rtt in rtts { w.sent(at: t); if let rtt { w.answered(sentAt: t, rtt: rtt) } else { w.expire(now: t + LinkWindow.lostAfter + 0.001) }; t += 0.1 }   // a hair over a second: 0.1 added twenty times is not exact
            return w
        }
        XCTAssertEqual(window(Array(repeating: 0.05, count: 20)).grade, .good)
        XCTAssertEqual(window(Array(repeating: 0.12, count: 20)).grade, .fair)
        XCTAssertEqual(window(Array(repeating: 0.20, count: 20)).grade, .poor)
        XCTAssertEqual(window(Array(repeating: 0.05, count: 9)).grade, .unknown, "fewer than ten answers cannot say")
        XCTAssertEqual(window(Array(repeating: nil, count: 12)).grade, .poor, "nothing came back")
        // Boundaries: exactly at a limit is still within it.
        XCTAssertEqual(window(Array(repeating: MultiplayerTuning.linkGoodRTT, count: 20)).grade, .good)
        XCTAssertEqual(window(Array(repeating: MultiplayerTuning.linkFairRTT, count: 20)).grade, .fair)
        XCTAssertEqual(window(Array(repeating: MultiplayerTuning.linkFairRTT + 0.001, count: 20)).grade, .poor)
        // A median that looks fine but jumps about is not.
        XCTAssertEqual(window((0..<20).map { $0 % 2 == 0 ? 0.02 : 0.12 }).grade, .poor, "jitter 100 ms")
        // Loss: one lost ping in twenty is 5% (fair); two is 10% (poor).
        XCTAssertEqual(window(Array(repeating: 0.05, count: 19) + [nil]).grade, .fair)
        XCTAssertEqual(window(Array(repeating: 0.05, count: 18) + [nil, nil]).grade, .poor)
    }
    func testLinkWindowCountsAPingNobodyAnsweredAsLostAndIgnoresStrangers() {
        var w = LinkWindow()
        w.sent(at: 10); w.sent(at: 10.1)
        w.answered(sentAt: 10.1, rtt: 0.05)
        w.answered(sentAt: 99, rtt: 0.05)       // a pong for a ping this window never sent
        w.answered(sentAt: 10.1, rtt: 0.05)     // the same pong twice
        XCTAssertEqual(w.samples.count, 1)
        w.expire(now: 10.5); XCTAssertEqual(w.samples.count, 1, "not yet a second")
        w.expire(now: 11.0); XCTAssertEqual(w.samples.count, 2)
        XCTAssertEqual(w.lossPercent, 50, accuracy: 1e-9)
        XCTAssertEqual(LinkWindow.parse(report: w.report)?.grade, .unknown)
        XCTAssertNil(LinkWindow.parse(report: "nonsense")); XCTAssertNil(LinkWindow.parse(report: "9|0.1|0|0"))
    }

    // MARK: Local play

    func testOnlyTheLocalNetworkDeniedErrorIsRecognisedAsSuch() {
        XCTAssertTrue(LocalMultiplayerTransport.isLocalNetworkDenied(.dns(-65570)), "iOS reports a denied Local Network permission this way")
        XCTAssertFalse(LocalMultiplayerTransport.isLocalNetworkDenied(.dns(-65537)))
        XCTAssertFalse(LocalMultiplayerTransport.isLocalNetworkDenied(.posix(.ECONNREFUSED)))
    }
    func testADeniedLocalNetworkIsRememberedSoTheMenuCanOfferSettingsAndForgottenOnLeaving() throws {
        let p = try party(2); let grace = MultiplayerService.localNetworkGrace; MultiplayerService.localNetworkGrace = 0
        defer { p.close(); MultiplayerService.localNetworkGrace = grace }
        XCTAssertFalse(p.host.localNetworkDenied)
        p.bus.links["a"]!.onError?(MultiplayerError.localNetworkDenied)
        XCTAssertTrue(p.host.localNetworkDenied)
        XCTAssertEqual(p.host.lastError, MultiplayerError.localNetworkDenied.localizedDescription)
        p.host.leave()
        XCTAssertFalse(p.host.localNetworkDenied)
    }

    /// 11-27: Local Play (not a party): the host leaving mid-match ends the friend's game at once instead of a 30 s wait.
    func testTheHostLeavingALocalMatchEndsTheGuestsGameAtOnce() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .bowling)
        let guest = p.services[1]
        XCTAssertFalse(guest.isParty); XCTAssertNotNil(guest.lobby)
        p.host.leave("test: host leaves")
        XCTAssertNil(guest.lobby, "the guest leaves with the host")
        XCTAssertTrue(guest.lastError?.contains("left, so the game ended") == true, guest.lastError ?? "nil")
    }

    /// 11-28: Local Play golf and bowling: a player who paused pauses the game for everyone; online, tennis and dropped phones don't.
    func testAPausedPlayerHoldsALocalGolfOrBowlingGameForEveryone() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .golf)
        var lobby = try XCTUnwrap(p.host.lobby)
        XCTAssertEqual(lobby.phase, .playing)
        XCTAssertEqual(MultiplayerService.partyHold(lobby, nearby: true, running: true), [])
        let i = try XCTUnwrap(lobby.participants.firstIndex { $0.seat == 1 })
        lobby.participants[i].paused = true
        XCTAssertEqual(MultiplayerService.partyHold(lobby, nearby: true, running: true), [lobby.participants[i].name])
        XCTAssertEqual(MultiplayerService.partyHold(lobby, nearby: false, running: true), [], "online: the others play on")
        XCTAssertEqual(MultiplayerService.partyHold(lobby, nearby: true, running: false), [])
        var bowling = lobby; bowling.sport = .bowling
        XCTAssertEqual(MultiplayerService.partyHold(bowling, nearby: true, running: true).count, 1)
        var tennis = lobby; tennis.sport = .tennis
        XCTAssertEqual(MultiplayerService.partyHold(tennis, nearby: true, running: true), [], "tennis holds through its own suspend")
        lobby.participants[i].connected = false
        XCTAssertEqual(MultiplayerService.partyHold(lobby, nearby: true, running: true), [], "a dropped phone lets the game go on")
    }
    func testTheOwnerMarksAPausedPlayerInTheLobbyAndClearsItOnReturn() throws {
        let p = try party(2); defer { p.close() }
        try start(p, .bowling)
        p.services[1].setForeground(false)
        let guestID = try XCTUnwrap(p.host.lobby?.participants.first { $0.seat == 1 }?.id)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == guestID }?.paused, true)
        p.services[1].setForeground(true)
        XCTAssertNotEqual(p.host.lobby?.participants.first { $0.id == guestID }?.paused, true)
    }

    func testLocalPartyNameFitsBonjourByteLimitWithEmoji() {
        let token=UUID().uuidString
        let name=LocalMultiplayerTransport.advertisedName(String(repeating:"🏌️~",count:30),token:token)
        XCTAssertLessThanOrEqual(name.utf8.count,63);XCTAssertEqual(name.components(separatedBy:"~").count,2);XCTAssertTrue(name.hasSuffix(token))
    }

    func testHostSeatSwapAndGuestSettingsStayProtected() throws {
        let p=try party();defer { p.close() }
        // (11-26: every phone here is "Player": the reason names the seat, so it says which one)
        XCTAssertEqual(p.host.lobby?.startReason,"Waiting for Player 1 to be ready")
        try p.host.swapSeat("c",with:"b")
        XCTAssertEqual(p.services.map(\.localSeat),[0,-1,1,-1])
        XCTAssertThrowsError(try p.services[1].swapSeat("d",with:"a"))
        XCTAssertThrowsError(try p.services[1].assignSeat("d",seat:0))
        try p.host.setReady(true);try p.services[2].setReady(true)
        XCTAssertTrue(p.host.lobby!.canStart)
    }

    func testGolfCourseIDsAreAcceptedOnlyForGolf() throws {
        let p = try party(); defer { p.close() }
        for venue in MultiplayerLobby.golfVenues {
            try p.host.configure(.golf, venue: venue)
            XCTAssertTrue(p.host.lobby!.valid()); XCTAssertEqual(p.services[1].lobby?.venue, MultiplayerLobby.golfRound(venue, holes: 9, link: true))
        }
        XCTAssertEqual(MultiplayerLobby.golfVenues, ["wildisles", "cliffside", "magma"], "easiest first (12-08)")
        XCTAssertEqual(GolfCourseChoice.allCases.map(\.rawValue), MultiplayerLobby.golfVenues)
        for venue in MultiplayerLobby.golfVenues { XCTAssertThrowsError(try p.host.configure(.tennis, venue: venue)) }
        XCTAssertThrowsError(try p.host.configure(.golf, venue: "../../invalid"))
    }
    /// Online games (not Nearby or pass-the-phone) are played to fixed rules: tennis one set, golf nine holes, whatever the host asks.
    func testOnlineGamesPlayFixedRules() throws {
        let p = try party(); defer { p.close() }
        XCTAssertTrue(p.host.playsOnlineRules)
        try p.host.configure(.tennis, venue: "resort", sets: 3, games: 6)
        XCTAssertEqual(p.host.lobby?.sets, 1); XCTAssertEqual(p.host.lobby?.games, MultiplayerService.onlineTennisGames, "12-04: online tennis is best of 3 games (first to 2)")
        XCTAssertEqual(p.services[1].lobby?.sets, 1, "every phone sees the rule")
        try p.host.configure(.golf, venue: "magma")
        let round = MultiplayerLobby.golfRoundParts(try XCTUnwrap(p.host.lobby).venue)
        XCTAssertEqual(round.course, "magma"); XCTAssertEqual(round.holes, MultiplayerService.onlineGolfHoles); XCTAssertEqual(round.holes, 9)
        XCTAssertTrue(p.host.lobby!.valid())
        XCTAssertThrowsError(try p.host.setGolfRound(holes: 18, link: false), "online golf has no other length")
        XCTAssertEqual(MultiplayerLobby.golfRoundParts(try XCTUnwrap(p.host.lobby).venue).holes, 9)
    }
    /// Local play (pass the phone, Nearby) keeps every setting.
    func testSharedPhoneGolfKeepsItsOwnRoundLength() throws {
        let host = MultiplayerService(sendToRuntime:{_ in true},pollRuntime:{nil},clock:{Date().timeIntervalSince1970})
        host.onMatchRequested = { _ in }; defer { host.leave() }
        try host.host(using: SharedPhoneTransport(), sharedPhone: true)
        XCTAssertFalse(host.playsOnlineRules)
        let saved = (SportsSession.shared.golfHoles, SportsSession.shared.golfLinkCourses); defer { SportsSession.shared.golfHoles = saved.0; SportsSession.shared.golfLinkCourses = saved.1 }
        try host.configure(.golf, venue: "cliffside")
        try host.setGolfRound(holes: 18, link: false)
        XCTAssertEqual(MultiplayerLobby.golfRoundParts(try XCTUnwrap(host.lobby).venue).holes, 18)
        try host.configure(.tennis, venue: "resort", sets: 3, games: 6)
        XCTAssertEqual(host.lobby?.sets, 3)
    }
    func testRetiredPostcardsCourseBecomesCliffside() throws {
        let p = try party(2); defer { p.close() }
        XCTAssertEqual(MultiplayerLobby.currentGolfVenue("postcards"), "cliffside")
        XCTAssertEqual(MultiplayerLobby.currentGolfVenue("magma"), "magma")
        XCTAssertNil(GolfCourseChoice(rawValue: "postcards"))
        try p.host.configure(.golf); XCTAssertEqual(p.host.lobby?.venue, "cliffside+9")
        try p.host.configure(.golf, venue: "postcards"); XCTAssertEqual(p.host.lobby?.venue, "cliffside+9")
        XCTAssertThrowsError(try p.host.configure(.tennis, venue: "postcards"))
        // A lobby from an older host still names the retired course: the guest keeps it as Cliffside instead of dropping it.
        var old = try XCTUnwrap(p.host.lobby); old.venue = "postcards"; old.revision += 10
        let payload = String(decoding: try JSONEncoder().encode(old), as: UTF8.self)
        let raw = try JSONEncoder().encode(MultiplayerPacket(lobbyID: old.id, sender: "a", sequence: 1_000_000, kind: "lobby", payload: payload))
        try p.bus.links["a"]!.send(raw, to: ["b"], reliable: true)
        XCTAssertEqual(p.services[1].lobby?.revision, old.revision); XCTAssertEqual(p.services[1].lobby?.venue, "cliffside")
    }
    func testIdentityAndLookReachEveryPeerWithoutChangingSeatsOrReady() throws {
        let p = try party(); defer { p.close() }
        var player = Player(name: "Sam", colorIndex: 1); player.setSkin(0.8); player.setOutfitHex("shirt", "D3F34B")
        p.services[1].setIdentity(name: player.name, female: true, left: true, loadout: player.multiplayerLoadout)
        for s in p.services {
            let remote = s.lobby!.participants.first { $0.id == "b" }!
            XCTAssertEqual(remote.loadout, player.multiplayerLoadout); XCTAssertTrue(remote.female); XCTAssertTrue(remote.left)
            XCTAssertEqual(remote.seat, 1); XCTAssertEqual(remote.name, "Sam")
        }
        try p.services[1].setReady(true); p.runtimes[0].time += 0.1
        player.setOutfitHex("shorts", "FF6B4A"); try p.services[1].updateLook(player.multiplayerLoadout)
        XCTAssertEqual(p.host.lobby!.participants[1].loadout, player.multiplayerLoadout)
        XCTAssertTrue(p.host.lobby!.participants[1].ready)
    }
    /// 12-02 (Adnan: "opponents should see it if equipped"): the locker's hat travels in the loadout (Unity's NetworkEmoteLoadout.hat);
    /// an older build's loadout (no hat) still reads, and a forged id is refused.
    func testTheHatTravelsInTheLoadout() throws {
        var player = Player(name: "Sam", colorIndex: 1)
        XCTAssertEqual(player.multiplayerLoadout.hat, "none")
        player.hat = .visor
        let look = player.multiplayerLoadout
        XCTAssertEqual(look.hat, "tennis_visor"); XCTAssertTrue(look.valid())
        let json = String(decoding: try JSONEncoder().encode(look), as: UTF8.self)
        XCTAssertTrue(json.contains("\"hat\":\"tennis_visor\""), json)
        var old = look; old.hat = nil; XCTAssertTrue(old.valid(), "older builds send no hat")
        var forged = look; forged.hat = "visor<script>"; XCTAssertFalse(forged.valid())
    }
    func testForgedInvalidAndRapidLookPacketsAreRejected() throws {
        let p = try party(2); defer { p.close() }
        let look = MultiplayerLoadout(skinHex: "E6AE7E", colours: ["shirt":"D3F34B"])
        func send(_ id: String, _ look: MultiplayerLoadout, _ seq: Int64) throws {
            let payload = String(decoding: try JSONEncoder().encode(MultiplayerLookUpdate(participantID: id, loadout: look)), as: UTF8.self)
            try p.bus.links["b"]!.send(packet(p.host, kind: "look", sender: "a", sequence: seq, payload: payload), to: ["a"], reliable: true)
        }
        try send("a", look, 1000); XCTAssertNil(p.host.lobby!.participants[0].loadout)
        try send("b", MultiplayerLoadout(skinHex:"BAD"), 1001); XCTAssertNil(p.host.lobby!.participants[1].loadout)
        try send("b", look, 1002); XCTAssertEqual(p.host.lobby!.participants[1].loadout, look)
        try send("b", MultiplayerLoadout(skinHex:"FFFFFF"), 1003); XCTAssertEqual(p.host.lobby!.participants[1].loadout, look)
    }
    func testEmoteEchoHasSameEventAndCooldownAndPhaseGate() throws {
        let p = try party(); defer { p.close() }
        try p.services[1].playEmote("scuba")
        let event = p.services[1].emotes["b"]!
        XCTAssertTrue(p.services.allSatisfy { $0.emotes["b"]?.id == event.id })
        XCTAssertThrowsError(try p.services[1].playEmote("wave"))
        p.runtimes[0].time += 1.5; p.runtimes[1].time += 1.5
        try p.services[1].playEmote("wave"); XCTAssertEqual(p.host.emotes["b"]?.emoteID, "wave")
        try start(p); XCTAssertThrowsError(try p.services[1].playEmote("pushups"))
    }
    func testHostEnforcesEmoteLimitEvenWhenClientBypassesIt() throws {
        let p = try party(2); defer { p.close() }
        func send(_ id: String, _ seq: Int64, _ startedAt: Double = 100) throws {
            let payload = String(decoding: try JSONEncoder().encode(MultiplayerEmote(participantID:id, emoteID:"spike", startedAt:startedAt, eventID:String(seq))), as:UTF8.self)
            try p.bus.links["b"]!.send(packet(p.host,kind:"emote",sender:"a",sequence:seq,payload:payload),to:["a"],reliable:true)
        }
        try send("a", 1000); XCTAssertTrue(p.host.emotes.isEmpty)
        try send("b", 1001); XCTAssertEqual(p.host.emotes["b"]?.id, "1001")
        try send("b", 1002); XCTAssertEqual(p.host.emotes["b"]?.id, "1001")
        p.runtimes[0].time += 1.49; try send("b",1003); XCTAssertEqual(p.host.emotes["b"]?.id,"1001")
        p.runtimes[0].time += 0.02; try send("b",1004); XCTAssertEqual(p.host.emotes["b"]?.id,"1004")
    }
    func testAnyRemoteLobbyMemberLocksSoloMenuLaunchesUntilTheyLeave() throws {
        let p = try party(2); defer { p.close() }
        XCTAssertTrue(p.host.hasFriendsInLobby, "the lock also applies to Nearby and non-party transports")
        let menu = TennisMenu(); menu.online = OnlineLobbyMenu(service: p.host)
        menu.debugShow(.exhibition)
        menu.begin(MenuLaunch(mode: .exhibition))
        XCTAssertNil(menu.launch); XCTAssertEqual(menu.notice, HubSession.soloLockMessage)
        menu.chooseCourseForPassThePhone(2)
        XCTAssertNil(menu.launch)
        p.services[1].leave()
        XCTAssertFalse(p.host.hasFriendsInLobby)
    }

    func testOldPeerShowsIncompatibleAndOptionalLookDecodes() throws {
        let p = try party(2); defer { p.close() }
        var old = MultiplayerPacket(kind:"hello"); old.version = 1
        try p.bus.links["b"]!.send(JSONEncoder().encode(old),to:["a"],reliable:true)
        XCTAssertEqual(p.host.lastError,MultiplayerError.incompatible.localizedDescription)
        XCTAssertEqual(MultiplayerPacket.version,5)
        let data = try JSONEncoder().encode(MultiplayerParticipant(id:"old",name:"Old"))
        XCTAssertNil(try JSONDecoder().decode(MultiplayerParticipant.self,from:data).loadout)
    }
    func testFourFullLoadoutsStayWithinPacketBudget() throws {
        let look = MultiplayerLoadout(gear:["tennis":["skin":"standard","racket":"standard","shoes":"standard"],"golf":["skin":"standard","club":"standard","shoes":"standard"]],skinHex:"E6AE7E",colours:["shirt":"FFFFFF","shorts":"D3F34B","accent":"FF6B4A","racket":"101D35"])
        let participants = (0..<4).map { MultiplayerParticipant(id:UUID().uuidString,name:String(repeating:"A",count:40),seat:$0,loadout:look) }
        let lobby = MultiplayerLobby(ownerID:participants[0].id,sport:.golf,venue:"cliffside",participants:participants)
        let json = try JSONEncoder().encode(lobby)
        XCTAssertLessThan(json.count,MultiplayerPacket.maximumBytes)
        let packetBytes = try JSONEncoder().encode(MultiplayerPacket(kind:"lobby",payload:String(decoding:json,as:UTF8.self))).count
        XCTAssertLessThan(packetBytes,MultiplayerPacket.maximumBytes)
        print("LOBBY_JSON_BYTES lobby=\(json.count) packet=\(packetBytes) maximum=\(MultiplayerPacket.maximumBytes)")
    }

    // MARK: Shared clock

    /// Same vector as ClockFilterModelTests.FixedVectorForTheSwiftPort (Tools/netsim): the Swift filter must match the
    /// model that was validated against simulated jitter spikes.
    func testClockFilterMatchesTheSharedVector() {
        var filter = ClockFilter()
        var samples: [(Double, Double)] = [(0.050, 100.000), (0.030, 100.002), (0.200, 100.090), (0.040, 100.004), (0.300, 99.900), (0.032, 100.003)]
        samples += Array(repeating: (0.031, 100.040), count: 8) + Array(repeating: (0.025, 100.500), count: 4)
        let expected = [100.000, 100.001, 100.002, 100.002, 100.002, 100.003, 100.003, 100.008, 100.013, 100.018, 100.023, 100.028, 100.033, 100.038, 100.040,
                        100.500, 100.500, 100.500]
        XCTAssertEqual(samples.count, expected.count)
        for (i, sample) in samples.enumerated() {
            XCTAssertEqual(filter.add(rtt: sample.0, offset: sample.1), expected[i], accuracy: 1e-9, "sample \(i)")
        }
        XCTAssertEqual(filter.medianRTT, 0.028, accuracy: 1e-9)
    }
    func testClockFilterIgnoresBadSamples() {
        var filter = ClockFilter(); filter.add(rtt: 0.04, offset: 10)
        XCTAssertEqual(filter.add(rtt: .nan, offset: 99), 10, accuracy: 1e-12)
        XCTAssertEqual(filter.add(rtt: 0.04, offset: .infinity), 10, accuracy: 1e-12)
        XCTAssertEqual(filter.add(rtt: -1, offset: 99), 10, accuracy: 1e-12)
    }
    /// A pong that took 200 ms (one leg slow, so its offset is 75 ms off) must not move a clock that a 40 ms pong set.
    func testASlowPongDoesNotMoveTheSharedClock() throws {
        let p = try party(2); defer { p.close() }
        let guest = p.services[1], runtime = p.runtimes[1]
        func pong(sent: Double, hostSentAt: Double, sequence: Int64) throws {
            let data = try JSONEncoder().encode(MultiplayerPacket(lobbyID: guest.lobby!.id, matchID: guest.lobby!.matchID, sender: "a",
                                                                   sequence: sequence, kind: "pong", reliable: false, sentAt: hostSentAt, payload: String(sent)))
            try p.bus.links["a"]!.send(data, to: ["b"], reliable: false)
        }
        runtime.time = 200.00
        try pong(sent: 199.96, hostSentAt: 5.0 + (199.96 + 200.00) / 2, sequence: 5001)
        XCTAssertEqual(guest.networkTime - runtime.time, 5.0, accuracy: 1e-6, "a good pong sets the clock")
        runtime.time = 200.50
        try pong(sent: 200.30, hostSentAt: 5.0 + (200.30 + 200.50) / 2 + 0.075, sequence: 5002)
        XCTAssertEqual(guest.networkTime - runtime.time, 5.0, accuracy: 0.006, "a slow pong may nudge the clock by at most one slew step")
        XCTAssertEqual(guest.roundTrip, 0.12, accuracy: 1e-6, "round trip is the median of the recent pongs, not the last one")
    }

    // MARK: Quiet players

    /// Moves every phone's clock forward in 0.1 s steps and lets each service run its update (heartbeats, silence checks).
    private func advance(_ p: Party, by seconds: Double) {
        for _ in 0..<Int((seconds * 10).rounded()) {
            for r in p.runtimes { r.time += 0.1 }
            for s in p.services { s.update() }
        }
    }
    private func advancePastStart(_ p: Party) {
        advance(p, by: max(0, p.host.scheduledRunAt - p.runtimes[0].time) + MultiplayerTuning.silenceGrace + 0.2)
    }
    func testTheCountdownDoesNotCountAsAQuietOpponent() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        p.bus.links["b"]!.drop = true
        advance(p, by: 3)
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" }, "the silence grace starts after the countdown")
    }
    func testAQuietCompetitorPausesPlayAfterTheSilenceLimitAndResumesWhenHeardAgain() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        advancePastStart(p)   // past the start grace, with heartbeats flowing
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" }, "a healthy link never pauses")
        p.bus.links["b"]!.drop = true
        advance(p, by: MultiplayerTuning.silenceSeconds - 0.3)
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" }, "a gap shorter than the silence limit is played through")
        advance(p, by: 0.5)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "suspend" && $0.payload == "b" }, "the owner must pause once the silence limit has passed")
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.connected, true, "...without waiting for the transport to report a disconnect")
        let resumedBefore = p.runtimes[0].received.filter { $0.kind == "resumePeer" }.count
        p.bus.links["b"]!.drop = false
        advance(p, by: 0.5)
        XCTAssertGreaterThan(p.runtimes[0].received.filter { $0.kind == "resumePeer" }.count, resumedBefore, "...and resume once it is heard again")
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }
    /// 2026-11-11: the guest's phone was heard the whole match (heartbeats) while its game sent nothing for 44 s, and the host's CPU
    /// quietly took it over. A heard phone whose game is silent is woken, and its opponent is told why play waits.
    func testAHeardPhoneWhoseGameFallsSilentIsWokenAndItsOpponentToldWhy() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        var woken = [0, 0]
        for (n, s) in p.services.enumerated() { s.gameRunning = { true }; s.appActive = { true }; s.gameState = { "test" }; s.resumeRuntime = { woken[n] += 1 } }
        advancePastStart(p)
        var sequence: Int64 = 1
        func pose(_ n: Int) {
            let s = p.services[n]
            let move = MultiplayerPacket(lobbyID: s.lobby!.id, matchID: s.lobby!.matchID, sender: s.localID, sequence: sequence, kind: "peer", reliable: false, payload: "pose")
            sequence += 1; p.runtimes[n].outgoing.append(String(data: try! JSONEncoder().encode(move), encoding: .utf8)!)
        }
        func play(_ seconds: Double, posing: [Int]) { for _ in 0..<Int(seconds * 10) { for n in posing { pose(n) }; advance(p, by: 0.1) } }
        play(2, posing: [0, 1])
        XCTAssertEqual(woken, [0, 0], "two games talking: nobody is woken")
        XCTAssertNil(p.host.lastError)
        play(MultiplayerTuning.silenceSeconds + 2.5, posing: [0])   // b's link is heard (heartbeats), its game says nothing
        XCTAssertEqual(woken[1], 1, "the silent game is woken (asked by the host and by its own phone, once per few seconds)")
        XCTAssertEqual(woken[0], 0, "the host's own game is talking")
        XCTAssertEqual(p.host.lastError, "\(MultiplayerService.waitingGamePrefix)\(p.host.lobby!.participants.first { $0.id == "b" }!.name)'s game…")
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" }, "a heard phone is not a lost connection")
        play(0.5, posing: [0, 1])
        XCTAssertNil(p.host.lastError, "the notice goes once its game talks again")
    }
    func testACompetitorQuietForTooLongIsDropped() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        advancePastStart(p)
        p.bus.links["b"]!.drop = true
        advance(p, by: 16)
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "drop" }, "a player away keeps their place (AwayPolicy)")
        advance(p, by: MultiplayerTuning.awayLimitSeconds)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "drop" && $0.payload == "b" })
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.seat, -1)
        p.bus.links["b"]!.drop = false; dropAndReturn(p); advance(p, by: 0.5)   // (its link comes back: the owner publishes the lobby)
        XCTAssertTrue(p.services[1].droppedFromMatch, "its phone knows it is out, and leaves when it opens again")
    }
    func testAGuestBackFromTheBackgroundInTimeKeepsItsPlace() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        advancePastStart(p)
        p.services[1].setForeground(false); p.bus.links["b"]!.drop = true
        advance(p, by: 120)
        p.bus.links["b"]!.drop = false; p.services[1].setForeground(true); advance(p, by: 1)
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "drop" })
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.seat, 1)
        XCTAssertFalse(p.services[1].droppedFromMatch)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "resumePeer" && $0.payload == "b" })
    }
    func testOccasionalLostPacketsDoNotPausePlay() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        advancePastStart(p)
        // About 3% of the guest's packets are lost, from a fixed seed (the longest run of lost steps is 2).
        var seed: UInt64 = 20261009
        func chance() -> Double { seed = seed &* 6364136223846793005 &+ 1442695040888963407; return Double(seed >> 11) / Double(1 << 53) }
        for _ in 0..<600 {
            p.bus.links["b"]!.drop = chance() < 0.03
            advance(p, by: 0.1)
        }
        p.bus.links["b"]!.drop = false
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" }, "occasional packet loss must not pause play")
    }
    /// Both sides watch (P2): a guest that hears nothing from the owner holds its own game, and only its own (it does not speak for
    /// the lobby), then resumes after a few packets.
    func testAGuestHoldsItsGameWhileTheOwnerIsQuietAndResumes() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        advancePastStart(p)
        XCTAssertFalse(p.runtimes[1].received.contains { $0.kind == "suspend" }, "a healthy link never holds the guest")
        p.bus.links["a"]!.drop = true
        advance(p, by: MultiplayerTuning.silenceSeconds - 0.3)
        XCTAssertFalse(p.runtimes[1].received.contains { $0.kind == "suspend" })
        advance(p, by: 0.5)
        XCTAssertTrue(p.runtimes[1].received.contains { $0.kind == "suspend" && $0.payload == "a" && $0.sender == "b" }, "the guest's own watch holds its game")
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" }, "the owner, which hears the guest, plays on")
        p.bus.links["a"]!.drop = false
        advance(p, by: 1)
        XCTAssertTrue(p.runtimes[1].received.contains { $0.kind == "resumePeer" && $0.payload == "a" }, "...and resumes once the owner is heard again")
        XCTAssertEqual(p.services[1].lobby?.phase, .playing)
    }
    /// A nearby guest whose connection broke and came back without its game reloading (LocalMultiplayerTransport dials again): its
    /// repeated load report is the same game, so play resumes for it without a reload.
    func testAGuestThatReconnectsWithoutReloadingResumes() throws {
        let p = try party(2); defer { p.close() }; try start(p, .golf)
        advancePastStart(p)
        dropAndReturn(p)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "suspend" && $0.payload == "b" })
        let prior = p.runtimes[0].received.filter { $0.kind == "resumePeer" }.count
        advance(p, by: 1.5)
        XCTAssertGreaterThan(p.runtimes[0].received.filter { $0.kind == "resumePeer" && $0.payload == "b" }.count, prior)
        XCTAssertEqual(p.host.lobby?.participants.first { $0.id == "b" }?.loaded, true)
        XCTAssertEqual(p.runtimes[1].configurations.count, 1, "nothing was loaded again")
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }
    func testASpectatorGoingQuietNeverPausesPlay() throws {
        let p = try party(3); defer { p.close() }; try start(p)
        advancePastStart(p)
        p.bus.links["c"]!.drop = true
        advance(p, by: 5)
        XCTAssertFalse(p.runtimes[0].received.contains { $0.kind == "suspend" })
    }
    func testAQuietCompetitorKeepsItsSetUpStateWhenAnotherPhoneLeaves() throws {
        let p = try party(3); defer { p.close() }; try start(p)
        advancePastStart(p)
        p.bus.links["b"]!.drop = true
        advance(p, by: MultiplayerTuning.silenceSeconds + 0.2)
        XCTAssertTrue(p.runtimes[0].received.contains { $0.kind == "suspend" && $0.payload == "b" })
        p.services[2].leave()   // the spectator goes: the owner's list of connected phones changes while b is quiet
        p.bus.links["b"]!.drop = false
        advance(p, by: 0.5)
        let b = p.host.lobby?.participants.first { $0.id == "b" }
        XCTAssertEqual(b?.loaded, true, "b never dropped, so it is the same game session")
        XCTAssertEqual(b?.calibrated, true, "...and it must not be shown as 'getting ready' for the rest of the match")
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }

    // MARK: Staying awake, statistics, big unreliable messages

    func testThePhoneStaysAwakeWhileASportsSessionIsActive() {
        let session = SportsSession()
        UIApplication.shared.isIdleTimerDisabled = false
        session.active = true
        XCTAssertTrue(UIApplication.shared.isIdleTimerDisabled, "A motion-controlled match has no touches, so the phone would auto-lock")
        session.active = false
        XCTAssertFalse(UIApplication.shared.isIdleTimerDisabled)
    }
    func testNetStatsSummarizeRoundTripsAndLoss() {
        var stats = NetStats()
        XCTAssertTrue(stats.isEmpty)
        stats.pingsSent = 10
        for rtt in [0.04, 0.05, 0.04, 0.20, 0.05, 0.04, 0.05, 0.04] { stats.note(rtt: rtt) }
        XCTAssertEqual(stats.medianRTT, 0.045, accuracy: 1e-9)
        XCTAssertEqual(stats.p95RTT, 0.20, accuracy: 1e-9)
        XCTAssertEqual(stats.lossPercent, 20, accuracy: 1e-9)
        XCTAssertGreaterThan(stats.jitter, 0)
        stats.note(rtt: .nan); stats.note(rtt: -1)
        XCTAssertEqual(stats.pongsHeard, 8, "bad samples are not counted")
        XCTAssertTrue(stats.summary.contains("rtt median 45 ms"))
        XCTAssertFalse(stats.isEmpty)
    }
    func testARefusedBigUnreliableSendFallsBackToReliableOnceAndIsRemembered() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        let link = p.bus.links["a"]!
        link.refuseUnreliableOver = 1000
        func relaySnapshot() throws {
            let packet = MultiplayerPacket(lobbyID: p.host.lobby!.id, matchID: p.host.lobby!.matchID, sender: "a", kind: "snapshot",
                                           reliable: false, payload: String(repeating: "x", count: 1500))
            p.runtimes[0].outgoing.append(String(decoding: try JSONEncoder().encode(packet), as: UTF8.self))
            p.host.update()
        }
        try relaySnapshot()
        XCTAssertEqual(link.refused, 1, "the transport refused the big unreliable message")
        XCTAssertEqual(link.transportModes.last { $0.kind == "snapshot" }?.reliable, true, "...so it was sent reliably instead")
        XCTAssertTrue(p.runtimes[1].received.contains { $0.kind == "snapshot" }, "...and the guest got it")
        try relaySnapshot()
        XCTAssertEqual(link.refused, 1, "the next one goes straight out reliably")
        XCTAssertEqual(link.transportModes.last { $0.kind == "snapshot" }?.reliable, true)
    }
    func testASmallUnreliableMessageIsNeverBlamedOnSize() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        let link = p.bus.links["a"]!
        link.refuseUnreliableOver = 100   // refuses even a small snapshot
        let packet = MultiplayerPacket(lobbyID: p.host.lobby!.id, matchID: p.host.lobby!.matchID, sender: "a", kind: "snapshot", reliable: false, payload: "{}")
        p.runtimes[0].outgoing.append(String(decoding: try JSONEncoder().encode(packet), as: UTF8.self))
        p.host.update()
        XCTAssertEqual(link.refused, 1)
        XCTAssertFalse(link.transportModes.contains { $0.kind == "snapshot" }, "a small message that fails is some other problem: it is not silently resent")
        XCTAssertNotNil(p.host.lastError)
    }
    /// Versus tennis' unreliable "peer" packets are its 30 Hz poses: a refused one is dropped, and the kind is never switched to reliable
    /// (that would queue every later pose behind any lost packet for the rest of the match). Its reliable events still go reliably.
    func testARefusedVersusPoseIsDroppedAndThePeerKindStaysUnreliable() throws {
        let p = try party(2); defer { p.close() }; try start(p)
        let link = p.bus.links["a"]!
        link.refuseUnreliableOver = 100
        func relay(_ payload: String, reliable: Bool) throws {
            let packet = MultiplayerPacket(lobbyID: p.host.lobby!.id, matchID: p.host.lobby!.matchID, sender: "a", kind: "peer", reliable: reliable, payload: payload)
            p.runtimes[0].outgoing.append(String(decoding: try JSONEncoder().encode(packet), as: UTF8.self))
            p.host.update()
        }
        try relay(String(repeating: "x", count: 1200), reliable: false)
        XCTAssertEqual(link.refused, 1)
        XCTAssertFalse(link.transportModes.contains { $0.kind == "peer" }, "the refused pose is dropped, not resent reliably")
        XCTAssertNil(p.host.lastError)
        link.refuseUnreliableOver = nil
        try relay("P|0|3|105.1234|0.5|-11.4|0|0|0|0|-1|0", reliable: false)
        XCTAssertEqual(link.transportModes.last { $0.kind == "peer" }?.reliable, false, "the next pose still goes unreliably")
        try relay("{\"k\":\"hit\"}", reliable: true)
        XCTAssertEqual(link.transportModes.last { $0.kind == "peer" }?.reliable, true)
    }
    /// The compact pose (Unity's VersusWire) on the wire as this app sends it, with real-length ids, stays far below the size Apple may
    /// refuse unreliably.
    func testAVersusPosePacketIsSmall() throws {
        let gameCenterID = "T:_" + String(repeating: "a", count: 32)
        let pose = "P|1|123|12345.6789|-3.142|-11.875|-4.25|1.5|0.875|2.375|0.42|13"
        let packet = MultiplayerPacket(lobbyID: UUID().uuidString, matchID: UUID().uuidString, sender: gameCenterID, sequence: 123456, kind: "peer", reliable: false, sentAt: 12345.678901, payload: pose)
        let bytes = try JSONEncoder().encode(packet).count
        XCTAssertLessThan(pose.utf8.count, 100)
        XCTAssertLessThan(bytes, 400, "a pose packet is \(bytes) bytes")
        XCTAssertLessThan(bytes, MultiplayerTuning.unreliableSafeBytes / 2)
    }

    // MARK: The Swift → Unity bridge must not fill up while no match is running

    /// The native queue behind `SportsRuntime.pushNetwork` (Unity/Assets/Plugins/iOS/SportsBridge.mm, `networkPush`), drained by Unity
    /// only while a match is configured and cleared at each match launch. Past 128 entries an unreliable packet evicts the oldest
    /// unreliable one (or is dropped itself); reliable packets grow the queue to 1024, and only past that is the oldest lost (reported
    /// as `bridgeError`, which is logged). It never refuses a match's packet. (work/tennis-online-resilience/bridge_test.cpp runs the
    /// real C++ against the same rules.)
    // MARK: P3: Nearby tennis made convenient (PLAN_Tennis_Latency_Online_Local §3)

    /// 11-26 (casual-player run): both phones picked Local play at once and both hosted. A phone hosting alone steps back to look and
    /// joins the other's game.
    func testTwoPhonesThatBothHostedFindEachOther() throws {
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        let savedRange = HubSession.relookRange; HubSession.relookRange = 0...0
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let bus = Bus(), runtime = Runtime(), service = runtime.service()
        let hub = HubSession(); hub.partyService = service
        defer { service.leave(); ClubHub.shared.context = savedContext; HubSession.relookRange = savedRange; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        hub.debugLive(session: "h")
        var browsing: [Bool] = [], joined: [String] = []
        hub.nearbyBrowse = { _, on in browsing.append(on) }
        hub.nearbyHost = { h in try h.partyService.host(using: bus.link("host"), quick: .tennis) }
        hub.nearbyJoin = { _, lobby in joined.append(lobby.name) }
        hub.useNearbyBench()
        XCTAssertTrue(hub.nearbyHosting)
        hub.nearbyTick(); hub.nearbyTick()
        XCTAssertFalse(hub.nearbyHosting, "hosting alone: it steps back to look")
        XCTAssertTrue(hub.nearbyRelooking, "the panel still says it waits for a friend")
        XCTAssertEqual(browsing.last, true)
        let other = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Sam", token: UUID().uuidString), name: "Sam",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "tennis", players: 1)
        service.debugSetDiscovered([other])
        hub.nearbyTick()
        XCTAssertEqual(joined, ["Sam"], "the other phone's game is joined: one game, not two")
    }

    /// 12-03 (Adnan: doubles "for local" too): the nearby panel's Format pick goes on the hosted game, both phones share one TV, and
    /// the match that starts on both is doubles. Singles again once the pick is put back.
    func testNearbyTennisPlaysDoublesOnOneSharedTV() throws {
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let bus = Bus(), hostRuntime = Runtime(), guestRuntime = Runtime()
        let hostService = hostRuntime.service(), guestService = guestRuntime.service()
        let host = HubSession(), guest = HubSession()
        let savedPick = host.nearbyDoubles
        host.partyService = hostService; guest.partyService = guestService
        defer { host.nearbyDoubles = savedPick; hostService.leave(); guestService.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        host.debugLive(session: "h"); guest.debugLive(session: "g")
        host.nearbyBrowse = { _, _ in }; guest.nearbyBrowse = { _, _ in }
        host.nearbyHost = { hub in try hub.partyService.host(using: bus.link("host"), quick: .tennis, nearby: true) }
        guest.nearbyJoin = { hub, _ in try hub.partyService.connect(using: bus.link("guest"), quick: .tennis) }

        host.nearbyDoubles = false
        host.useNearbyBench()
        XCTAssertNil(hostService.lobby?.doubles)
        host.setNearbyDoubles(true)   // the panel's Format: Doubles, while waiting for the friend
        XCTAssertEqual(hostService.lobby?.doubles, true)
        XCTAssertEqual(hostService.lobby?.sharedScreen, true, "local play shares one TV")
        XCTAssertTrue(hostService.lobby?.playsDoubles ?? false, "a shared TV no longer turns doubles into singles")
        XCTAssertTrue(UserDefaults.standard.bool(forKey: "tennis.nearbyDoubles"), "remembered for the next local game")
        host.nearbyTick()

        guest.nearbyTick()
        let found = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: UUID().uuidString), name: "Adnan",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "tennis", players: 1)
        guestService.debugSetDiscovered([found])
        guest.joinNearby()
        XCTAssertEqual(hostService.lobby?.participants.count, 2)
        // 12-03: doubles waits for four phones; the host's Start plays it two-a-side with CPU partners
        XCTAssertTrue(hostRuntime.configurations.isEmpty, "doubles waits for more friends")
        try hostService.startNearbyDoubles()
        XCTAssertEqual(hostRuntime.configurations.count, 1, "started with two by the host's Start")
        XCTAssertEqual(guestRuntime.configurations.count, 1)
        XCTAssertEqual(hostRuntime.configurations.first?.doubles, true, "the host's game is doubles")
        XCTAssertEqual(guestRuntime.configurations.first?.doubles, true, "and so is the friend's")
    }

    /// The menu's "Tennis with a friend nearby" hosts a tennis game (one action, no walking); the friend's phone, browsing in the
    /// background on its menu, offers "Join Adnan's tennis game?" and one tap joins. The match then starts by itself on both phones.
    func testOneMenuActionHostsAndTheBannerJoinsInOneTap() throws {
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let bus = Bus(), hostRuntime = Runtime(), guestRuntime = Runtime()
        let hostService = hostRuntime.service(), guestService = guestRuntime.service()
        let host = HubSession(), guest = HubSession()
        host.partyService = hostService; guest.partyService = guestService
        defer { hostService.leave(); guestService.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        host.debugLive(session: "h"); guest.debugLive(session: "g")   // (whatever menu is up: the nearby flow does not use the Plaza)
        var browsing: [Bool] = []
        host.nearbyBrowse = { _, _ in XCTFail("a hosting phone does not browse") }
        guest.nearbyBrowse = { _, on in browsing.append(on) }
        host.nearbyHost = { hub in try hub.partyService.host(using: bus.link("host"), quick: .tennis) }
        guest.nearbyJoin = { hub, _ in try hub.partyService.connect(using: bus.link("guest"), quick: .tennis) }

        host.useNearbyBench()   // the phone menu's Play › "Tennis with a friend nearby", or the pointer menu's Tennis › Nearby: 1 action
        XCTAssertEqual(host.station, HubSession.nearbyBay, "its panel shows (SportsHome)")
        XCTAssertTrue(host.nearbyHosting)
        XCTAssertEqual(hostService.lobby?.sport, .tennis)
        XCTAssertEqual(hostService.lobby?.participants.first?.ready, true, "the host is ready at once")
        host.evaluate(); host.nearbyTick()
        XCTAssertEqual(host.station, HubSession.nearbyBay, "not a menu screen evaluate would close")
        XCTAssertTrue(host.nearbyHosting)

        guest.nearbyTick()
        XCTAssertEqual(browsing, [true], "a free phone on the menu looks for nearby games in the background (no Plaza needed)")
        XCTAssertNil(guest.nearbyOffer)
        let found = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: UUID().uuidString), name: "Adnan",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "tennis", players: 1)
        guestService.debugSetDiscovered([found])
        XCTAssertEqual(guest.nearbyOffer?.name, "Adnan", "the banner: Join Adnan's tennis game?")

        guest.joinNearby()   // the banner's Join: 1 tap
        XCTAssertNotNil(guestService.lobby, "joined the host's lobby")
        XCTAssertEqual(hostService.lobby?.participants.count, 2)
        XCTAssertEqual(hostRuntime.configurations.count, 1, "the host's quick lobby started the match as soon as the friend was in")
        XCTAssertEqual(guestRuntime.configurations.count, 1)
        guest.nearbyTick()
        XCTAssertNil(guest.nearbyJoining)
        XCTAssertTrue(guest.notice.contains("Adnan"), guest.notice)
        XCTAssertFalse(guest.wantsNearbyBrowse, "no background browse while in a lobby")
        XCTAssertNil(guest.nearbyOffer)
        XCTAssertEqual(browsing, [true], "joining ends the browse itself (no second call that could drop the new connection)")
        XCTAssertTrue(TennisMenu.shared.rows(.party).contains(["partyNearbyTennis"]), "the phone menu's Play list has the one-tap row")
        XCTAssertNotNil(HubSession.route(HubSession.nearbyBay), "the pointer menu opens the same station id")
    }

    /// ✕ hides that game only; a phone that could not join now (a match, loading, onboarding: ClubHub.canJoinNow, the invite rule)
    /// neither browses nor offers; cancelling the hosted game before a match ends it; a friends' party is never broken up by it.
    func testNearbyBannerDismissBusyPhonesAndCancelling() throws {
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context
        var context = ClubHubContext(); ClubHub.shared.context = { context }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let bus = Bus(), partyBus = Bus(), runtime = Runtime(), service = runtime.service(), friend = Runtime().service()
        let hub = HubSession(); hub.partyService = service
        // (the buses outlive every leave: their links hold them unowned)
        defer { friend.leave(); service.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime((bus, partyBus)) {} }
        hub.debugLive(session: "n")
        var browsing: [Bool] = []
        hub.nearbyBrowse = { _, on in browsing.append(on) }
        hub.nearbyHost = { hub in try hub.partyService.host(using: bus.link("me"), quick: .tennis) }
        func lobby(_ name: String, players: Int = 1, sport: String = "tennis", open: Bool = true) -> LocalMultiplayerTransport.DiscoveredLobby {
            .init(id: LocalMultiplayerTransport.advertisedName(name, token: UUID().uuidString), name: name, endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: sport, players: players, open: open)
        }
        let sam = lobby("Sam")
        service.debugSetDiscovered([lobby("Golfer", sport: "golf", open: false), lobby("Bowlers", players: PartyLimits.maxParticipants, sport: "bowling"), lobby("Full", players: 2), sam])
        XCTAssertEqual(hub.nearbyOffer?.name, "Sam", "only a game with room that has not started is offered")
        service.debugSetDiscovered([lobby("Golfer", players: 3, sport: "golf"), sam])
        XCTAssertEqual(hub.nearbyOffer?.name, "Golfer", "LOCAL PLAY golf (and bowling) take up to eight phones")
        service.debugSetDiscovered([lobby("Full", players: 2), sam])
        hub.dismissNearby()
        XCTAssertNil(hub.nearbyOffer)
        service.debugSetDiscovered([sam, lobby("Sam")])
        XCTAssertEqual(hub.nearbyOffer?.name, "Sam", "a new game from the same phone is offered again")

        hub.nearbyTick(); XCTAssertEqual(browsing, [true])
        context.busyLoading = true
        hub.nearbyTick(); XCTAssertEqual(browsing, [true, false], "not joinable now (loading): the browse pauses")
        XCTAssertNil(hub.nearbyOffer, "and nothing is offered")
        context.busyLoading = false; context.onboarding = true
        hub.nearbyTick(); XCTAssertEqual(browsing, [true, false]); XCTAssertNil(hub.nearbyOffer)
        context.onboarding = false
        hub.nearbyTick(); XCTAssertEqual(browsing, [true, false, true])

        hub.useNearbyBench()
        XCTAssertEqual(browsing, [true, false, true, false], "hosting stops the browse first")
        XCTAssertTrue(hub.nearbyHosting); XCTAssertNotNil(service.lobby)
        XCTAssertNil(hub.nearbyOffer, "a hosting phone is not offered games")
        hub.leaveStation()   // the panel's Cancel
        XCTAssertFalse(hub.nearbyHosting); XCTAssertNil(service.lobby, "cancelling ends the game before a match")
        XCTAssertNil(hub.station)
        hub.nearbyTick(); XCTAssertEqual(browsing.last, true, "and the phone is free to find games again")

        // in a friends' party (another phone in the lobby) the nearby game is refused, and the party stays
        try service.host(using: partyBus.link("me2")); try friend.connect(using: partyBus.link("friend"))
        XCTAssertTrue(hub.soloLocked)
        hub.useNearbyBench()
        XCTAssertFalse(hub.nearbyHosting); XCTAssertNil(hub.station)
        XCTAssertEqual(hub.notice, HubSession.soloLockMessage)
        XCTAssertEqual(service.lobby?.participants.count, 2, "the party is not broken up")
    }

    /// Nearby over real sockets on this machine (loopback): the 30 Hz pose and other unreliable packets go as UDP datagrams, the
    /// rest over TCP; after the TCP connection breaks mid-match the guest dials again (§6's 30 s hold) and datagrams flow again.
    func testNearbyPosesTravelAsDatagramsAndSurviveAReconnect() async throws {
        let host = LocalMultiplayerTransport(), guest = LocalMultiplayerTransport()
        defer { host.disconnect(); guest.disconnect() }
        func until(_ seconds: Double, _ what: String, _ done: () -> Bool) async throws {
            let end = Date().addingTimeInterval(seconds)
            while !done() { guard Date() < end else { XCTFail("timed out: \(what)"); throw CancellationError() }; try await Task.sleep(for: .milliseconds(20)) }
        }
        try host.host(name: "Adnan")
        try await until(5, "listeners ready") { host.debugPort != nil && host.debugUDPReady }
        let lobby = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: host.debugToken), name: "Adnan",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: NWEndpoint.Port(rawValue: host.debugPort!)!))
        var atHost: [String] = [], atGuest: [String] = []
        host.onData = { data, _ in atHost.append(String(decoding: data, as: UTF8.self)) }
        guest.onData = { data, _ in atGuest.append(String(decoding: data, as: UTF8.self)) }
        try guest.join(lobby)
        try await until(5, "connected") { host.peers.count == 1 && guest.peers.count == 1 }
        try await until(5, "datagrams both ways") { guest.debugDatagramsUp(host.localID) && host.debugDatagramsUp(guest.localID) }

        try guest.send(Data("pose-1".utf8), to: nil, reliable: false)
        try guest.send(Data("hit-1".utf8), to: nil, reliable: true)
        try host.send(Data("pose-back".utf8), to: nil, reliable: false)
        try await until(5, "delivered") { atHost.contains("pose-1") && atHost.contains("hit-1") && atGuest.contains("pose-back") }
        XCTAssertEqual(guest.datagramsSent, 1, "the pose went as a datagram, the hit did not")
        XCTAssertEqual(host.datagramsReceived, 1)
        XCTAssertEqual(host.datagramsSent, 1); XCTAssertEqual(guest.datagramsReceived, 1)
        try guest.send(Data(repeating: 65, count: LocalMultiplayerTransport.datagramLimit + 1), to: nil, reliable: false)
        XCTAssertEqual(guest.datagramsSent, 1, "an unreliable packet too big for one datagram goes over TCP")

        // mid-match the host's side of the connection breaks; the guest dials again and opens a fresh datagram flow
        guest.holdForReconnect = true
        var errors = 0; guest.onError = { _ in errors += 1 }
        host.debugDropConnections()
        try await until(3, "the break is noticed") { guest.peers.isEmpty }
        try await until(8, "reconnected") { host.peers.count == 1 && guest.peers.count == 1 }
        try await until(5, "datagrams again") { guest.debugDatagramsUp(host.localID) && host.debugDatagramsUp(guest.localID) }
        XCTAssertEqual(errors, 0, "a reconnect within the hold is not an error")
        try guest.send(Data("pose-2".utf8), to: nil, reliable: false)
        try await until(5, "pose after reconnect") { atHost.contains("pose-2") }
        XCTAssertEqual(guest.datagramsSent, 2)
    }

    @MainActor final class BridgeModel {
        var queue: [String] = []
        var refused = 0, dropped = 0, clears = 0
        /// Every packet the queue accepted.
        var pushed: [MultiplayerPacket] = []
        func push(_ text: String) -> Bool {
            let unreliable = text.contains("\"reliable\":false")
            if queue.count >= 128 {
                if let oldest = queue.firstIndex(where: { $0.contains("\"reliable\":false") }) { queue.remove(at: oldest) }
                else if unreliable { dropped += 1; return true }
                else if queue.count >= 1024 { dropped += 1; queue.removeFirst() }
            }
            queue.append(text)
            if let packet = try? JSONDecoder().decode(MultiplayerPacket.self, from: Data(text.utf8)) { pushed.append(packet) }
            return true
        }
        func clear() { queue.removeAll(); clears += 1 }
    }
    /// A full bridge holding only reliable packets (Unity stalled mid-match) no longer refuses, and a match launch starts it empty.
    func testABridgeFullOfReliablePacketsKeepsTheMatchAndALaunchClearsIt() throws {
        let bus = Bus(), hostRuntime = Runtime(), guestRuntime = Runtime(), bridge = BridgeModel()
        let host = hostRuntime.service()
        let guest = MultiplayerService(sendToRuntime: { bridge.push($0) }, pollRuntime: { nil }, clearRuntime: { bridge.clear() }, clock: { guestRuntime.time })
        guest.onMatchRequested = { guestRuntime.configurations.append($0) }; guest.onReturnToLobby = {}
        host.setScreen(true); guest.setScreen(true)
        try host.host(using: bus.link("a")); try guest.connect(using: bus.link("b"))
        let party = Party(bus: bus, services: [host, guest], runtimes: [hostRuntime, guestRuntime])
        defer { party.close() }
        for n in 0..<200 { _ = bridge.push("{\"kind\":\"stale\",\"reliable\":true,\"n\":\(n)}") }
        try start(party)
        XCTAssertGreaterThanOrEqual(bridge.clears, 1, "the launch emptied the bridge of the last match's packets")
        XCTAssertFalse(bridge.queue.contains { $0.contains("stale") })
        for n in 0..<300 { XCTAssertTrue(bridge.push("{\"kind\":\"peer\",\"reliable\":true,\"n\":\(n)}")) }
        for _ in 0..<50 { guestRuntime.time += 0.1; hostRuntime.time += 0.1; host.update(); guest.update() }
        XCTAssertEqual(bridge.refused, 0); XCTAssertNil(guest.lastError); XCTAssertEqual(guest.lobby?.phase, .playing)
    }

    /// A guest that waits in the lobby: every pong used to put a reliable `clock` packet in a queue that nothing reads between matches,
    /// and after 128 of them (64 s at two pongs a second) the next match's first packet was refused and the guest ejected itself.
    func testAGuestWaitingInTheLobbyDoesNotFillTheUnityBridgeAndStillJoinsTheNextMatch() throws {
        let bus = Bus(), hostRuntime = Runtime(), guestRuntime = Runtime(), bridge = BridgeModel()
        let host = hostRuntime.service()
        let guest = MultiplayerService(sendToRuntime: { bridge.push($0) }, pollRuntime: { nil }, clock: { guestRuntime.time })
        guest.onMatchRequested = { guestRuntime.configurations.append($0) }; guest.onReturnToLobby = {}
        host.setScreen(true); guest.setScreen(true)
        try host.host(using: bus.link("a")); try guest.connect(using: bus.link("b"))
        let party = Party(bus: bus, services: [host, guest], runtimes: [hostRuntime, guestRuntime])
        defer { party.close() }

        // Three minutes in the lobby, in 0.1 s steps: the guest pings the owner twice a second and each ping is answered.
        for _ in 0..<1800 { hostRuntime.time += 0.1; guestRuntime.time += 0.1; host.update(); guest.update() }
        XCTAssertGreaterThan(bus.links["a"]!.sent.filter { $0.kind == "pong" }.count, 300, "the lobby really did exchange a pong every half second")
        XCTAssertEqual(bridge.refused, 0)
        XCTAssertLessThan(bridge.queue.count, 128, "nothing reads the bridge between matches, so nothing may be put in it")
        XCTAssertTrue(bridge.pushed.filter { $0.kind == "clock" }.isEmpty, "the shared clock is only worth sending to Unity once a match is configured")

        try start(party)
        XCTAssertEqual(guest.lobby?.phase, .playing, "the guest takes part in the match that the owner started")
        XCTAssertNil(guest.lastError)
        XCTAssertEqual(bridge.refused, 0)
        XCTAssertTrue(bridge.pushed.contains { $0.kind == "run" }, "...and Unity was handed the match")

        // During the match the clock does reach Unity, as a packet the bridge may evict rather than one that can jam it.
        for _ in 0..<50 { hostRuntime.time += 0.1; guestRuntime.time += 0.1; host.update(); guest.update() }
        let clocks = bridge.pushed.filter { $0.kind == "clock" }
        XCTAssertFalse(clocks.isEmpty)
        XCTAssertTrue(clocks.allSatisfy { !$0.reliable })
        XCTAssertEqual(bridge.refused, 0)
    }

    // MARK: Leaving the app (AwayPolicy)

    func testAwayPolicyOutcomes() {
        let limit = AwayPolicy.onlineLimit
        XCTAssertEqual(AwayPolicy.outcome(away: limit + 1, inOnlineMatch: false, inParty: false, droppedFromMatch: false), .stay, "on your own nothing is left")
        XCTAssertEqual(AwayPolicy.outcome(away: limit - 1, inOnlineMatch: true, inParty: true, droppedFromMatch: false), .stay)
        XCTAssertEqual(AwayPolicy.outcome(away: limit + 1, inOnlineMatch: true, inParty: true, droppedFromMatch: false), .leaveMatch)
        XCTAssertEqual(AwayPolicy.outcome(away: 30, inOnlineMatch: true, inParty: false, droppedFromMatch: true), .leaveMatch, "the host already gave the place up")
        // a party waits longer than a match: its phones meet again by themselves (the party link)
        XCTAssertEqual(AwayPolicy.outcome(away: limit + 1, inOnlineMatch: false, inParty: true, droppedFromMatch: false), .stay)
        XCTAssertEqual(AwayPolicy.outcome(away: AwayPolicy.partyLimit + 1, inOnlineMatch: false, inParty: true, droppedFromMatch: false), .leaveParty)
        XCTAssertTrue(AwayPolicy.notice(for: .leaveMatch).contains("3 minutes"))
        XCTAssertTrue(AwayPolicy.notice(for: .leaveParty).contains("10 minutes"))
    }
    func testAwayClockMeasuresOnlyRealAbsences() {
        let clock = AwayPolicy(); var t = Date(timeIntervalSince1970: 1000); clock.now = { t }
        XCTAssertEqual(clock.returned(), 0, "never left")
        clock.left(); t += 50; clock.left(); t += 10
        XCTAssertEqual(clock.returned(), 60, accuracy: 1e-9, "from the first time it left")
        XCTAssertEqual(clock.returned(), 0)
    }
}

// MARK: Phone casting (PLAN_PhoneCasting_GolfBowling.md): one phone is the screen, the others are the players' controllers
extension MultiplayerTests {
    /// A screen phone "a" hosting `sport`, with `players` phones joined (b, c, …), over the in-memory bus.
    @MainActor func castParty(_ sport: MultiplayerSport, players: Int) throws -> Party {
        let bus = Bus(), runtime = Runtime(), host = runtime.service()
        host.setScreen(false)
        try host.host(using: bus.link("a"), screen: sport)
        var services = [host], runtimes = [runtime]
        for n in 1...players { let r = Runtime(), s = r.service(); s.setScreen(false); try s.connect(using: bus.link(String(UnicodeScalar(97+n)!))); services.append(s); runtimes.append(r) }
        return Party(bus: bus, services: services, runtimes: runtimes)
    }

    @MainActor func testTheScreenPhoneHostsWithNoSeatAndEveryoneWhoJoinsPlays() throws {
        let p = try castParty(.golf, players: 3); defer { p.close() }
        let lobby = try XCTUnwrap(p.host.lobby)
        XCTAssertEqual(lobby.sport, .golf)
        XCTAssertEqual(lobby.castScreen?.id, "a")
        XCTAssertEqual(p.host.localSeat, -1, "the screen plays no one")
        XCTAssertEqual(lobby.competitors.map(\.id), ["b", "c", "d"])
        XCTAssertEqual(lobby.competitors.map(\.seat), [0, 1, 2])
        XCTAssertTrue(lobby.valid())
        // up to eight phones play beside the screen; a tenth phone is refused
        var more: [(Runtime, MultiplayerService)] = []; defer { for (_, s) in more { s.leave() } }
        for n in 4...PartyLimits.maxPlayers { let r = Runtime(), s = r.service(); s.setScreen(false); try s.connect(using: p.bus.link(String(UnicodeScalar(97+n)!))); more.append((r, s)) }
        XCTAssertEqual(p.host.lobby?.competitors.count, PartyLimits.maxPlayers, "eight players and the screen")
        let r = Runtime(), extra = r.service(); try extra.connect(using: p.bus.link("z")); defer { extra.leave() }
        XCTAssertNil(p.host.lobby?.participants.first { $0.id == "z" })
    }

    @MainActor func testOneControllerAndItsScreenIsAGame() throws {
        let p = try castParty(.bowling, players: 1); defer { p.close() }
        XCTAssertEqual(p.host.lobby?.minimumCompetitors, 1)
        XCTAssertFalse(p.host.lobby!.canStart, "the player is not ready yet")
        try p.services[1].setReady(true)
        XCTAssertTrue(p.host.lobby!.canStart)
        try p.host.startMatch()
        let screen = try XCTUnwrap(p.runtimes[0].configurations.last), player = try XCTUnwrap(p.runtimes[1].configurations.last)
        XCTAssertTrue(screen.valid() && player.valid())
        XCTAssertTrue(screen.castScreenLocal); XCTAssertFalse(screen.controllerOnly, "the screen shows the game")
        XCTAssertFalse(player.castScreenLocal); XCTAssertTrue(player.controllerOnly, "a player's phone is only their controller, in bowling too")
        // play waits for the screen to load as well as the player
        p.services[1].runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .loading)
        p.host.runtimeLoaded()
        XCTAssertEqual(p.host.lobby?.phase, .playing)
    }

    @MainActor func testTheScreenNeverTakesASeat() throws {
        let p = try castParty(.golf, players: 2); defer { p.close() }
        try p.host.configure(.bowling)
        XCTAssertEqual(p.host.localSeat, -1, "a sport change seats the players, not the screen")
        XCTAssertEqual(p.host.lobby?.competitors.map(\.id), ["b", "c"])
        var copy = try XCTUnwrap(p.host.lobby); XCTAssertThrowsError(try copy.assign("a", seat: 2), "the screen cannot be given a seat")
        XCTAssertThrowsError(try p.host.configure(.tennis), "tennis needs a bigger screen")
        XCTAssertEqual(p.host.lobby?.sport, .bowling)
    }

    @MainActor func testTennisIsNeverCastToAPhone() throws {
        let bus = Bus(), host = Runtime().service(); defer { host.leave() }
        XCTAssertThrowsError(try host.host(using: bus.link("a"), screen: .tennis))
        var lobby = MultiplayerLobby(ownerID: "a", sport: .tennis, participants: [
            MultiplayerParticipant(id: "a", name: "Screen", seat: -1, castScreen: true), MultiplayerParticipant(id: "b", name: "B", seat: 0)])
        XCTAssertFalse(lobby.valid())
        lobby.sport = .golf; lobby.venue = "cliffside"
        XCTAssertTrue(lobby.valid())
    }

    @MainActor func testOnlyTheOwnerCanBeTheScreenAndItNeverClaimsASeat() {
        func lobby(_ people: [MultiplayerParticipant]) -> MultiplayerLobby { MultiplayerLobby(ownerID: "a", sport: .golf, venue: "cliffside", participants: people) }
        XCTAssertFalse(lobby([MultiplayerParticipant(id: "a", name: "A", seat: 0), MultiplayerParticipant(id: "b", name: "B", seat: -1, castScreen: true)]).valid(), "a guest is not the screen")
        XCTAssertFalse(lobby([MultiplayerParticipant(id: "a", name: "A", seat: 0, castScreen: true), MultiplayerParticipant(id: "b", name: "B", seat: 1)]).valid(), "the screen holds no seat")
        XCTAssertFalse(lobby([MultiplayerParticipant(id: "a", name: "A", seat: -1, castScreen: true), MultiplayerParticipant(id: "g", name: "G", seat: 0, controllerID: "a")]).valid(),
                       "pass-the-phone guests ride on a player's phone, not the screen")
        let ok = lobby([MultiplayerParticipant(id: "a", name: "A", seat: -1, castScreen: true), MultiplayerParticipant(id: "b", name: "B", seat: 0)])
        XCTAssertTrue(ok.valid())
        XCTAssertEqual(ok.startReason, "Waiting for B to be ready")
        XCTAssertEqual(lobby([MultiplayerParticipant(id: "a", name: "A", seat: -1, castScreen: true)]).startReason, "Join from a phone to play: this phone is the screen")
    }

    @MainActor func testAJoiningPhoneCannotClaimToBeTheScreen() throws {
        let p = try castParty(.golf, players: 1); defer { p.close() }
        let forged = MultiplayerParticipant(id: "x", name: "X", seat: -1, castScreen: true)
        let hello = MultiplayerPacket(lobbyID: "", matchID: "", sender: "c", sequence: 1, kind: "hello", payload: String(decoding: try JSONEncoder().encode(forged), as: UTF8.self))
        try p.bus.link("c").send(JSONEncoder().encode(hello), to: ["a"], reliable: true)
        let joined = try XCTUnwrap(p.host.lobby?.participants.first { $0.id == "c" })
        XCTAssertFalse(joined.isCastScreen); XCTAssertEqual(joined.seat, 1)
        XCTAssertEqual(p.host.lobby?.castScreen?.id, "a")
    }

    @MainActor func testAPartyLeaderCanBecomeTheScreenAndBackForGolfAndBowlingOnly() throws {
        let p = try party(3, screens: [false, false, false]); defer { p.close() }
        try p.host.configure(.golf)
        XCTAssertEqual(p.host.localSeat, 0)
        try p.host.setCastScreen(true)
        XCTAssertEqual(p.host.localSeat, -1)
        XCTAssertEqual(p.host.lobby?.competitors.map(\.id), ["b", "c"])
        XCTAssertTrue(p.host.lobby!.valid())
        XCTAssertEqual(p.services[1].lobby?.castScreen?.id, "a", "every phone sees which phone is the screen")
        try p.host.setCastScreen(false)
        XCTAssertEqual(p.host.localSeat, 0); XCTAssertFalse(p.host.lobby!.hasCastScreen)
        try p.host.configure(.tennis)
        XCTAssertThrowsError(try p.host.setCastScreen(true))
    }

    @MainActor func testAGolfPlayerLeavingTheScreenWithOneLeftPlaysOn() throws {
        let p = try castParty(.golf, players: 2); defer { p.close() }
        for s in p.services.dropFirst() { try s.setReady(true) }
        try p.host.startMatch()
        for s in p.services { s.runtimeLoaded() }
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        XCTAssertEqual(p.runtimes[1].configurations.last?.usesHostGolfDisplay, true)
        p.services[2].leave("left the game")
        XCTAssertNotEqual(p.host.lobby?.phase, .lobby, "one player and the screen still make a game")
    }

    /// LOCAL PLAY golf, like nearby tennis: while its players / setup screens are up this phone hosts, a friend's phone is offered
    /// "Join Adnan's golf game?" and waits (ready) once in; TEE OFF then plays it the way online does, every phone its own player
    /// (golf: the friend's phone is a controller watching this phone's TV), extra players picked on the TV as guests on this phone.
    func testLocalPlayGolfOffersJoinThenTeeOffPlaysItLikeOnline() throws {
        // (11-26: LOCAL PLAY looks for a friend's game before hosting; no look here, so it hosts at once as these steps expect)
        let savedLook = HubSession.nearbyLookSeconds; HubSession.nearbyLookSeconds = 0; defer { HubSession.nearbyLookSeconds = savedLook }
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        // (a fresh simulator gates each sport behind its lesson: the gate is off here, as after the lessons)
        let gate = OnboardingFlow.shared.store.sportGate; OnboardingFlow.shared.store.sportGate = false
        defer { OnboardingFlow.shared.store.sportGate = gate }
        XCTAssertTrue(OnboardingFlow.shared.allows("bay-golf-pass"))
        let bus = Bus(), hostRuntime = Runtime(), guestRuntime = Runtime()
        let hostService = hostRuntime.service(), guestService = guestRuntime.service()
        let host = HubSession(), guest = HubSession()
        host.partyService = hostService; guest.partyService = guestService
        defer { hostService.leave(); guestService.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        host.debugLive(session: "h"); guest.debugLive(session: "g")
        host.nearbyBrowse = { _, _ in }; guest.nearbyBrowse = { _, _ in }
        host.nearbyHost = { hub in try hub.partyService.host(using: bus.link("host"), quick: hub.localPlaySport ?? .tennis, nearby: true) }
        guest.nearbyJoin = { hub, offer in try hub.partyService.connect(using: bus.link("guest"), quick: MultiplayerSport(rawValue: offer.sport), nearby: true) }

        // Golf › LOCAL PLAY on the TV (MenuHud.OpenMode): menuLocal, then its players screen
        host.receive(["type": "menuLocal", "session": "h", "message": "bay-golf-pass"])
        host.receive(["type": "menuScreen", "session": "h", "message": "players"])
        host.nearbyTick()
        XCTAssertEqual(host.localPlaySport, .golf); XCTAssertTrue(host.nearbyHosting)
        XCTAssertEqual(hostService.lobby?.sport, .golf)
        XCTAssertEqual(hostService.lobby?.participants.first?.ready, true)
        XCTAssertFalse(host.soloLocked, "this phone's own LOCAL PLAY game is not a party")

        let offer = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: UUID().uuidString), name: "Adnan",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "golf", players: 1)
        guestService.debugSetDiscovered([offer])
        XCTAssertEqual(guest.nearbyOffer?.name, "Adnan", "the banner: Join Adnan's golf game?")
        guest.joinNearby(); guest.nearbyTick()
        XCTAssertEqual(hostService.lobby?.participants.count, 2)
        XCTAssertEqual(hostService.lobby?.participants.last?.ready, true, "the friend is ready as soon as they are in")
        XCTAssertTrue(hostRuntime.configurations.isEmpty, "golf waits for TEE OFF: more friends can still join")
        XCTAssertEqual(guest.nearbyWaiting?.sport, .golf, "the friend's banner: In Adnan's golf game, with Leave")
        XCTAssertFalse(host.soloLocked)
        XCTAssertEqual(host.localPlayNames.count, 2, "the TV's setup names both players")

        // the course screen (still hosting), then TEE OFF with three players picked: the third is a guest on this phone
        host.receive(["type": "menuSetup", "session": "h", "message": "bay-golf-pass"])
        host.receive(["type": "menuScreen", "session": "h", "message": "setup"])
        host.nearbyTick()
        XCTAssertEqual(host.localPlaySport, .golf)
        XCTAssertTrue(host.startLocalPlay(.golf, players: 3))
        host.nearbyTick()
        let hosted = try XCTUnwrap(hostRuntime.configurations.last), joined = try XCTUnwrap(guestRuntime.configurations.last)
        XCTAssertEqual(hosted.participants.filter { $0.seat >= 0 }.count, 3)
        XCTAssertEqual(hosted.participants.filter(\.isGuest).count, 1)
        XCTAssertFalse(hosted.controllerOnly, "this phone shows the round on its TV")
        XCTAssertTrue(joined.controllerOnly, "the friend's phone is their controller, as in an online round")
        XCTAssertEqual(hosted.venue.hasPrefix(MultiplayerLobby.golfRoundParts(hosted.venue).course), true)
        XCTAssertNil(guest.nearbyWaiting)
        host.nearbyTick()
        XCTAssertNotNil(hostService.lobby, "the round keeps its lobby")
    }

    /// LOCAL PLAY bowling with nobody joining: START is pass the phone as before (the nearby game is closed first); leaving the
    /// setup stops the offer.
    func testLocalPlayWithNobodyJoiningPassesThePhoneAndLeavingStopsTheOffer() throws {
        // (11-26: LOCAL PLAY looks for a friend's game before hosting; no look here, so it hosts at once as these steps expect)
        let savedLook = HubSession.nearbyLookSeconds; HubSession.nearbyLookSeconds = 0; defer { HubSession.nearbyLookSeconds = savedLook }
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = true
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        // (a fresh simulator gates each sport behind its lesson: the gate is off here, as after the lessons)
        let gate = OnboardingFlow.shared.store.sportGate; OnboardingFlow.shared.store.sportGate = false
        defer { OnboardingFlow.shared.store.sportGate = gate }
        XCTAssertTrue(OnboardingFlow.shared.allows("bay-bowling-pass"))
        let bus = Bus(), runtime = Runtime(), service = runtime.service()
        let hub = HubSession(); hub.partyService = service
        defer { service.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        hub.debugLive(session: "b"); hub.nearbyBrowse = { _, _ in }
        var links = 0
        hub.nearbyHost = { hub in links += 1; try hub.partyService.host(using: bus.link("me\(links)"), quick: hub.localPlaySport ?? .tennis, nearby: true) }

        hub.receive(["type": "menuLocal", "session": "b", "message": "bay-bowling-pass"])
        hub.receive(["type": "menuScreen", "session": "b", "message": "players"])
        hub.nearbyTick()
        XCTAssertEqual(hub.localPlaySport, .bowling); XCTAssertEqual(service.lobby?.sport, .bowling)
        XCTAssertTrue(hub.localPlayNames.isEmpty)
        XCTAssertFalse(hub.startLocalPlay(.bowling, players: 2), "nobody joined: pass the phone")
        XCTAssertNil(service.lobby, "the nearby game is closed so this phone can host pass the phone")
        XCTAssertFalse(hub.nearbyHosting)

        hub.receive(["type": "menuSetup", "session": "b", "message": "bay-bowling-pass"])
        hub.receive(["type": "menuScreen", "session": "b", "message": "setup"])
        hub.nearbyTick(); XCTAssertEqual(hub.localPlaySport, .bowling, "back on the setup: offered again")
        hub.receive(["type": "menuScreen", "session": "b", "message": "bowling"])   // Back to the modes
        hub.nearbyTick()
        XCTAssertNil(hub.localPlaySport); XCTAssertNil(service.lobby); XCTAssertFalse(hub.nearbyHosting)
        hub.receive(["type": "menuSetup", "session": "b", "message": "bay-bowling-play"])
        hub.receive(["type": "menuScreen", "session": "b", "message": "setup"])
        hub.nearbyTick(); XCTAssertNil(hub.localPlaySport, "a solo game's setup offers nothing")
        XCTAssertEqual(HubSession.localPlaySport("bay-golf-pass"), .golf); XCTAssertNil(HubSession.localPlaySport("bay-tennis-nearby"))
    }

    /// 11-26 (Adnan: "local play does not let you have more than 2 ppl ... it just defaults to two"): the TV's players screen sent its
    /// count before "menuSetup", so on the first LOCAL PLAY after launch the phone had no setup open and dropped it. The count picked
    /// now always lands, and pass the phone seats all four (one hero each in Unity: a golfer view per seat, a bowler per player).
    func testLocalPlayPlayerCountReachesFourForGolfAndBowling() throws {
        let saved = MenuSetup.passPlayers; defer { MenuSetup.passPlayers = saved }
        let savedChoice = MenuSetup.everyonesPhone; MenuSetup.everyonesPhone = false; defer { MenuSetup.everyonesPhone = savedChoice }   // (11-30: the count names a one-phone game)
        for mode in ["bay-golf-pass", "bay-bowling-pass"] {
            let hub = HubSession(); hub.debugLive(session: "p")
            MenuSetup.passPlayers = 2
            // the old TV order (count first, then the setup) on a phone that has never opened a setup
            hub.receive(["type": "menuLocal", "session": "p", "message": mode])
            hub.receive(["type": "menuSet", "session": "p", "message": "players|4"])
            hub.receive(["type": "menuSetup", "session": "p", "message": mode])
            XCTAssertEqual(MenuSetup.passPlayers, 4, "\(mode): four players picked is four players")
            XCTAssertEqual(MenuSetup.localTitle, "Local play · 4 players, one phone")
            // the new order (setup, then count)
            hub.receive(["type": "menuSetup", "session": "p", "message": mode])
            hub.receive(["type": "menuSet", "session": "p", "message": "players|3"])
            XCTAssertEqual(MenuSetup.passPlayers, 3)
        }

        // golf pass the phone with four: this phone's player and three guests, every one seated
        let runtime = Runtime(), service = runtime.service()
        defer { service.leave() }
        try service.host(using: SharedPhoneTransport(), sharedPhone: true)
        try service.configure(.golf, venue: "cliffside")
        for _ in 1..<4 { try service.addLocalGuest() }
        let lobby = try XCTUnwrap(service.lobby)
        XCTAssertEqual(lobby.participants.filter { $0.seat >= 0 }.map(\.seat).sorted(), [0, 1, 2, 3])
        XCTAssertEqual(Set(lobby.participants.map(\.id)).count, 4, "four different players")
    }

    func testTheScreenMenuRowsNameGolfAndBowlingOnly() {
        XCTAssertEqual(HubSession.castSport("bay-golf-cast"), .golf)
        XCTAssertEqual(HubSession.castSport("bay-bowling-cast"), .bowling)
        XCTAssertNil(HubSession.castSport("bay-tennis-nearby"))
        XCTAssertNil(HubSession.castSport(nil))
        XCTAssertFalse(HubSession.castBays.keys.contains(.tennis))
    }
}

extension MultiplayerTests {
    /// The menu's "Phone screen" row makes this phone the screen: friends' phones get "Join Adnan's screen · Golf?", one tap joins
    /// (ready at once), and the screen's Start runs the game: the screen phone shows it, the player's phone is its controller.
    /// Writes the screen's lobby and the friend's banner to work/phone-casting/proof.
    @MainActor func testTheScreenRowHostsTheBannerJoinsAndTheScreenStarts() async throws {
        let saved = SportsSession.shared.displayConnected; SportsSession.shared.displayConnected = false
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let bus = Bus(), screenRuntime = Runtime(), playerRuntime = Runtime()
        let screenService = screenRuntime.service(), playerService = playerRuntime.service()
        let screen = HubSession(), player = HubSession()
        screen.partyService = screenService; player.partyService = playerService
        defer { playerService.leave(); screenService.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); withExtendedLifetime(bus) {} }
        screen.debugLive(session: "s", onPhone: true); player.debugLive(session: "p", onPhone: true)   // (no TV: the menu is on the phones)
        screen.nearbyBrowse = { _, _ in }; player.nearbyBrowse = { _, _ in }
        screen.nearbyHost = { hub in try hub.partyService.host(using: bus.link("screen"), screen: hub.castHosting) }
        player.nearbyJoin = { hub, offer in try hub.partyService.connect(using: bus.link("player"), quick: offer.screen ? MultiplayerSport(rawValue: offer.sport) : .tennis) }
        screenService.setIdentity(name: "Adnan"); playerService.setIdentity(name: "Sam")

        screen.useStation("bay-golf-cast")   // the pointer menu's Golf › PHONE SCREEN (or the phone menu's row): one action
        XCTAssertEqual(screen.station, "bay-golf-cast"); XCTAssertEqual(screen.castHosting, .golf); XCTAssertTrue(screen.nearbyHosting)
        XCTAssertEqual(screenService.lobby?.castScreen?.id, "screen")
        try await render(HubCastScreenPanel(hub: screen, sport: .golf), "screen_lobby_waiting")

        let offer = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: UUID().uuidString), name: "Adnan",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "golf", players: 1, screen: true)
        playerService.debugSetDiscovered([offer, .init(id: "full", name: "Full", endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "bowling", players: 4, screen: true)])
        XCTAssertEqual(player.nearbyOffer?.name, "Adnan", "a screen with room is offered; a full one is not")
        try await render(HubNearbyBanner(hub: player).padding(14).frame(maxHeight: .infinity, alignment: .top).background(Color.black), "player_banner")
        player.joinNearby()
        XCTAssertEqual(screenService.lobby?.competitors.map(\.id), ["player"])
        XCTAssertEqual(screenService.lobby?.competitors.first?.ready, true, "joining a screen readies the player")
        XCTAssertTrue(screenRuntime.configurations.isEmpty, "the screen waits for its Start: more friends can still join")
        try await render(HubCastScreenPanel(hub: screen, sport: .golf), "screen_lobby_one_player")

        screen.startCastGame()
        let shown = try XCTUnwrap(screenRuntime.configurations.last), played = try XCTUnwrap(playerRuntime.configurations.last)
        XCTAssertTrue(shown.castScreenLocal && !shown.controllerOnly)
        XCTAssertTrue(played.controllerOnly && !played.castScreenLocal)
        XCTAssertTrue(TennisMenu.shared.rows(.party).contains(["partyCastGolf"]) && TennisMenu.shared.rows(.party).contains(["partyCastBowling"]))
    }
    @MainActor private func render<V: View>(_ view: V, _ name: String) async throws {
        let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
        let window = UIWindow(windowScene: scene); window.frame = CGRect(x: 0, y: 0, width: 402, height: 874)
        let host = UIHostingController(rootView: view); host.safeAreaRegions = []
        window.rootViewController = host; window.isHidden = false; host.view.frame = window.bounds
        defer { window.isHidden = true }
        try await Task.sleep(for: .milliseconds(400)); host.view.layoutIfNeeded()
        let out = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appendingPathComponent("work/phone-casting/proof")
        try FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)
        let format = UIGraphicsImageRendererFormat(); format.scale = 2
        let image = UIGraphicsImageRenderer(size: window.bounds.size, format: format).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
        try XCTUnwrap(image.pngData()).write(to: out.appendingPathComponent("\(name).png"))
    }
}

extension MultiplayerTests {
    /// With a phone as the screen, a friend without the app plays golf on a player's phone (passed round), never on the screen's;
    /// they leave with that phone.
    @MainActor func testWithAScreenAGuestPlaysOnAPlayersPhone() throws {
        let p = try castParty(.golf, players: 2); defer { p.close() }
        XCTAssertThrowsError(try p.host.addLocalGuest(), "not on the screen phone")
        try p.host.addLocalGuest(on: "b")
        let guest = try XCTUnwrap(p.host.lobby?.participants.first(where: \.isGuest))
        XCTAssertEqual(guest.controllerID, "b"); XCTAssertEqual(guest.seat, 2); XCTAssertTrue(guest.ready)
        XCTAssertTrue(p.host.lobby!.valid())
        XCTAssertEqual(p.services[1].lobby?.participants.filter(\.isGuest).count, 1, "every phone sees the guest")
        try p.host.removeLocalGuest(on: "b"); XCTAssertFalse(p.host.lobby!.participants.contains(where: \.isGuest))
        try p.host.addLocalGuest(on: "c")
        p.services[2].leave("left")
        XCTAssertFalse(p.host.lobby!.participants.contains(where: \.isGuest), "a guest leaves with the phone they play on")
        XCTAssertEqual(p.host.lobby?.competitors.map(\.id), ["b"])
    }
    /// A player's phone has no picture of its own, so when the screen phone goes out of the app it says so, and stops when it is back.
    @MainActor func testPlayersAreToldWhenTheScreenPhoneIsAway() throws {
        let p = try castParty(.golf, players: 1); defer { p.close() }
        try p.services[1].setReady(true); try p.host.startMatch()
        for s in p.services { s.runtimeLoaded() }
        XCTAssertEqual(p.host.lobby?.phase, .playing)
        XCTAssertFalse(p.services[1].screenAway)
        p.host.setForeground(false)
        XCTAssertTrue(p.services[1].screenAway, "the player's phone says the screen is away")
        XCTAssertFalse(p.host.screenAway, "(the screen itself is not told about itself)")
        p.host.setForeground(true)
        XCTAssertFalse(p.services[1].screenAway)
    }
}

extension MultiplayerTests {
    /// 11-25 (Adnan: "sim what it would look like for someone to play with two phones, one as screen one as controller"): the whole two-phone
    /// golf game, step by step, both phones rendered from the real views. Adnan's phone is the screen, Sam's the controller.
    /// Output: $STORY_DIR (else work/phone-casting/storyboard). The screen phone's game picture comes from $STORY_GOLF_TEE (a Unity frame).
    @MainActor func testTwoPhoneStoryboard() async throws {
        let dir = ProcessInfo.processInfo.environment["STORY_DIR"] ?? (URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent().path + "/work/phone-casting/storyboard")
        let out = URL(fileURLWithPath: dir); try FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)
        func shoot<V: View>(_ view: V, _ name: String, _ size: CGSize = CGSize(width: 402, height: 874)) async throws {
            let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
            let window = UIWindow(windowScene: scene); window.frame = CGRect(origin: .zero, size: size)
            let host = UIHostingController(rootView: view); host.safeAreaRegions = []
            window.rootViewController = host; window.isHidden = false; host.view.frame = window.bounds
            defer { window.isHidden = true }
            try await Task.sleep(for: .milliseconds(500)); host.view.layoutIfNeeded()
            let format = UIGraphicsImageRendererFormat(); format.scale = 2
            let image = UIGraphicsImageRenderer(size: size, format: format).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
            try XCTUnwrap(image.pngData()).write(to: out.appendingPathComponent("\(name).png"))
        }
        let s = SportsSession.shared
        let saved = SportsSession.shared.displayConnected; s.displayConnected = false
        let savedContext = ClubHub.shared.context; ClubHub.shared.context = { ClubHubContext() }
        TennisMenu.shared.debugShow(.main); OnboardingFlow.shared.exitToMenu()
        let bus = Bus(), screenRuntime = Runtime(), playerRuntime = Runtime()
        let screenService = screenRuntime.service(), playerService = playerRuntime.service()
        let screen = HubSession(), player = HubSession()
        screen.partyService = screenService; player.partyService = playerService
        defer { playerService.leave(); screenService.leave(); ClubHub.shared.context = savedContext; HubTestState.restore(display: saved); s.debugSetOnlineMatch(nil); withExtendedLifetime(bus) {} }
        screen.debugLive(session: "s", onPhone: true); player.debugLive(session: "p", onPhone: true)
        screen.nearbyBrowse = { _, _ in }; player.nearbyBrowse = { _, _ in }
        screen.nearbyHost = { hub in try hub.partyService.host(using: bus.link("screen"), screen: hub.castHosting) }
        player.nearbyJoin = { hub, offer in try hub.partyService.connect(using: bus.link("player"), quick: offer.screen ? MultiplayerSport(rawValue: offer.sport) : .tennis) }
        screenService.setIdentity(name: "Adnan"); playerService.setIdentity(name: "Sam")
        let black = Color(red: 0.04, green: 0.06, blue: 0.12)

        // 1: Adnan picks Golf › PHONE SCREEN; this is the panel before it hosts
        try await shoot(HubCastScreenPanel(hub: screen, sport: .golf), "1-screen-pick")
        // 2: hosting, waiting; Sam's phone offers the game
        screen.useStation("bay-golf-cast")
        try await shoot(HubCastScreenPanel(hub: screen, sport: .golf), "2-screen-waiting")
        let offer = LocalMultiplayerTransport.DiscoveredLobby(id: LocalMultiplayerTransport.advertisedName("Adnan", token: UUID().uuidString), name: "Adnan",
                                                             endpoint: .hostPort(host: "127.0.0.1", port: 9), sport: "golf", players: 1, screen: true)
        playerService.debugSetDiscovered([offer])
        try await shoot(HubNearbyBanner(hub: player).padding(14).frame(maxHeight: .infinity, alignment: .top).background(black), "2-controller-offer")
        // 3: Sam joined; the screen can start
        player.joinNearby()
        try await shoot(HubCastScreenPanel(hub: screen, sport: .golf), "3-screen-one-player")
        try await shoot(HubNearbyBanner(hub: player).padding(14).frame(maxHeight: .infinity, alignment: .top).background(black), "3-controller-waiting")
        // 4: loading: the screen phone sideways, the controller upright
        s.sport = "golf"; s.golfCourse = "cliffside"
        TennisMenu.shared.debugShow(.loading, launch: MenuLaunch(sport: .golf, mode: .round))
        let start = LoadingModel.clockNow
        s.loading.begin(now: start, multiplayer: true); s.loading.reach(0.62); s.loading.tick(now: start.addingTimeInterval(LoadingModel.firstTipDelay + 0.1))
        try await shoot(SidewaysAwareLoading(menu: .shared), "4-screen-loading", CGSize(width: 874, height: 402))
        try await shoot(LoadingScreen(menu: .shared, compact: true), "4-controller-loading")
        s.loading.cancel()
        // 5: playing: the screen shows the hole sideways (only a leave button over it), the controller aims and swings
        if let tee = ProcessInfo.processInfo.environment["STORY_GOLF_TEE"], let image = UIImage(contentsOfFile: tee) {
            try await shoot(ZStack { Image(uiImage: image).resizable().scaledToFill().frame(width: 874, height: 402).clipped(); CastScreenOverlay(session: s) }, "5-screen-playing", CGSize(width: 874, height: 402))
        }
        s.debugSetOnlineMatch("cast-demo", seat: 0, controllerOnly: true)
        s.ready = true; s.paused = false; s.setupStage = .playing
        var r = GolfControllerReading.waiting
        r.hole = 9; r.name = "Hole 9"; r.par = 4; r.yards = 388; r.wind = 6; r.windDegrees = 40; r.clubIndex = 0; r.clubName = "Driver"; r.clubYards = 240
        s.golfController = r; s.golfPhase = "Aim"; s.golfShotReady = true
        try await shoot(GolfPhoneController(session: s), "5-controller-playing")
        // 6: the screen phone leaves the app (a call, a text): the controller says so and the game waits
        try await shoot(ZStack(alignment: .top) { GolfPhoneController(session: s); CastScreenAwayBanner().padding(.horizontal, 14).padding(.top, 58) }, "6-controller-screen-away")
    }
}

/// 11-25 (Adnan: "stress test the two phones mode ... whoever initiates the game gets to choose [which phone is the screen] ... a button
/// that lets them reset this and go back to normal"). Phones on the in-memory bus, driven through HubSession as the app drives them.
extension MultiplayerTests {
    @MainActor private struct TwoPhoneRoom {
        let bus: Bus; let hubs: [HubSession]; let runtimes: [Runtime]; var links: [Int: Int]
        var host: HubSession { hubs[0] }
        func tick(_ n: Int = 3) { for _ in 0..<n { for h in hubs { h.nearbyTick() } } }
        func close() { for h in hubs.reversed() { h.partyService.leave() } }
    }
    /// `phones` phones: the first hosts a LOCAL PLAY golf (or bowling) lobby, the rest join it. Each hub hosts / joins on a fresh link
    /// (a re-host after a screen move needs a new one).
    @MainActor private func twoPhoneRoom(_ phones: Int, sport: MultiplayerSport = .golf) throws -> TwoPhoneRoom {
        let bus = Bus(); var hubs: [HubSession] = []; var runtimes: [Runtime] = []
        let names = ["Adnan", "Sam", "Lee", "Kai"]
        for n in 0..<phones {
            let r = Runtime(), s = r.service(), hub = HubSession()
            hub.partyService = s; s.setScreen(false); s.setIdentity(name: names[n])
            hub.debugLive(session: "h\(n)", onPhone: true)
            var hostLinks = 0, joinLinks = 0
            hub.nearbyBrowse = { _, _ in }
            hub.nearbyHost = { hub in hostLinks += 1; try hub.partyService.host(using: bus.link("\(n)h\(hostLinks)"), quick: hub.castHosting == nil ? sport : nil, screen: hub.castHosting, nearby: true) }
            hub.nearbyJoin = { hub, offer in joinLinks += 1; try hub.partyService.connect(using: bus.link("\(n)j\(joinLinks)"), quick: offer.screen ? MultiplayerSport(rawValue: offer.sport) : sport, nearby: true) }
            hubs.append(hub); runtimes.append(r)
        }
        try hubs[0].partyService.host(using: bus.link("0h0"), quick: sport, nearby: true)
        for n in 1..<phones { try hubs[n].partyService.connect(using: bus.link("\(n)j0"), quick: sport, nearby: true) }
        return TwoPhoneRoom(bus: bus, hubs: hubs, runtimes: runtimes, links: [:])
    }
    /// What a phone's browse would see: every hosting phone's offer (name, sport, screen flag), as Bonjour would list it.
    @MainActor private func advertise(_ room: TwoPhoneRoom) {
        let offers = room.hubs.compactMap { h -> LocalMultiplayerTransport.DiscoveredLobby? in
            guard h.partyService.isOwner, let lobby = h.partyService.lobby, lobby.phase == .lobby, let me = lobby.participants.first(where: { $0.id == h.partyService.localID }) else { return nil }
            return .init(id: LocalMultiplayerTransport.advertisedName(me.name, token: lobby.id), name: me.name, endpoint: .hostPort(host: "127.0.0.1", port: 9),
                         sport: lobby.sport.rawValue, players: lobby.participants.count, screen: lobby.hasCastScreen)
        }
        for h in room.hubs where h.partyService.lobby == nil { h.partyService.debugSetDiscovered(offers) }
    }

    @MainActor func testTwoPhonesTheHostPicksThisPhoneThenBackToNormal() throws {
        let room = try twoPhoneRoom(2); defer { room.close() }
        let host = room.host, friend = room.hubs[1]
        XCTAssertEqual(host.screenChoice, .eachPhone, "a LOCAL PLAY game starts normal: every phone plays")
        XCTAssertTrue(host.partyService.isOwner, "host owns: lobby owner \(host.partyService.lobby?.ownerID ?? "-") local \(host.partyService.localID) phase \(String(describing: host.partyService.lobby?.phase)) sport \(String(describing: host.partyService.lobby?.sport))")
        host.chooseScreen(.thisPhone)
        XCTAssertEqual(host.notice, "", "chooseScreen notice")
        XCTAssertEqual(host.screenChoice, .thisPhone)
        XCTAssertEqual(host.partyService.localSeat, -1, "the screen plays no one")
        XCTAssertEqual(friend.partyService.lobby?.castScreen?.name, "Adnan", "the friend's phone knows which phone is the screen")
        XCTAssertEqual(friend.nearbyWaiting?.screen, true, "its banner says: on Adnan's screen")
        host.chooseScreen(.eachPhone)   // Back to normal, from the picker
        XCTAssertEqual(host.screenChoice, .eachPhone); XCTAssertEqual(host.partyService.localSeat, 0, "the host plays again")
        XCTAssertFalse(friend.partyService.lobby?.hasCastScreen ?? true)
        // stress: flip it back and forth; the lobby stays valid and the friend stays in
        for i in 0..<25 { host.chooseScreen(i % 2 == 0 ? .thisPhone : .eachPhone); XCTAssertTrue(host.partyService.lobby!.valid(), "flip \(i)") }
        XCTAssertEqual(host.partyService.lobby?.participants.count, 2)
    }

    @MainActor func testTwoPhonesTheHostMovesTheScreenToAFriendStartsAndGoesBackToNormal() throws {
        let room = try twoPhoneRoom(2); defer { room.close() }
        let host = room.host, friend = room.hubs[1]
        host.chooseScreen(.friend(friend.partyService.localID))
        XCTAssertTrue(host.movedScreenAway)
        room.tick()   // the friend's phone hosts a screen game; the host's phone leaves its own and looks for it
        XCTAssertEqual(friend.castHosting, .golf, "Sam's phone is the screen now")
        XCTAssertEqual(friend.partyService.lobby?.castScreen?.id, friend.partyService.localID)
        XCTAssertNil(host.partyService.lobby, "the host left its own game")
        XCTAssertNotNil(host.screenFollowing)
        advertise(room)
        room.tick()
        XCTAssertEqual(friend.partyService.lobby?.competitors.map(\.name), ["Adnan"], "the host joined Sam's screen as a player. notice=\(host.notice) joining=\(String(describing: host.nearbyJoining)) following=\(String(describing: host.screenFollowing)) err=\(host.partyService.lastError ?? "-") lobby=\(host.partyService.lobby?.id ?? "nil") camera=\(host.permissions.cameraNeedsCard)")
        XCTAssertEqual(host.nearbyWaiting?.screen, true)
        XCTAssertTrue(host.movedScreenAway, "the one who chose starts the game from their phone")
        host.startFromController(); room.tick()
        let shown = try XCTUnwrap(room.runtimes[1].configurations.last), played = try XCTUnwrap(room.runtimes[0].configurations.last)
        XCTAssertTrue(shown.castScreenLocal && !shown.controllerOnly, "Sam's phone shows the game")
        XCTAssertTrue(played.controllerOnly && !played.castScreenLocal, "Adnan's phone is the controller")
    }

    @MainActor func testTwoPhonesBackToNormalFromTheControllerEndsTheScreen() throws {
        let room = try twoPhoneRoom(2); defer { room.close() }
        let host = room.host, friend = room.hubs[1]
        host.chooseScreen(.friend(friend.partyService.localID)); room.tick(); advertise(room); room.tick()
        XCTAssertNotNil(friend.partyService.lobby?.castScreen)
        host.backToNormal(); room.tick()
        XCTAssertNil(friend.castHosting, "the screen phone is back on its menu")
        XCTAssertNil(friend.partyService.lobby); XCTAssertNil(host.partyService.lobby)
        XCTAssertFalse(host.movedScreenAway); XCTAssertNil(host.screenFollowing)
    }

    @MainActor func testThreePhonesEveryoneFollowsTheScreenToTheChosenPhone() throws {
        let room = try twoPhoneRoom(3); defer { room.close() }
        let host = room.host, sam = room.hubs[1], lee = room.hubs[2]
        host.chooseScreen(.friend(sam.partyService.localID)); room.tick()
        XCTAssertEqual(sam.castHosting, .golf)
        XCTAssertNotNil(lee.screenFollowing, "the third phone follows the screen too")
        advertise(room); room.tick()
        // (the simulated phones share one player profile, so names repeat: count the phones)
        XCTAssertEqual(Set(sam.partyService.lobby?.competitors.map(\.id) ?? []).count, 2, "Adnan's and Lee's phones both joined Sam's screen")
        XCTAssertTrue(sam.partyService.lobby!.valid())
    }

    @MainActor func testTwoPhonesTheScreenPhoneLeavingSendsEveryoneBack() throws {
        let room = try twoPhoneRoom(2); defer { room.close() }
        let host = room.host
        host.chooseScreen(.thisPhone)
        host.partyService.leave("screen phone left")
        room.tick()
        XCTAssertNil(room.hubs[1].nearbyWaiting, "the friend's banner goes: no game to wait in")
    }

    @MainActor func testTwoPhonesAFollowThatFindsNothingGivesUp() throws {
        let room = try twoPhoneRoom(2); defer { room.close() }
        let host = room.host, friend = room.hubs[1]
        friend.nearbyHost = { _ in throw MultiplayerError.unavailable("no Wi-Fi") }   // the friend's phone cannot host
        host.chooseScreen(.friend(friend.partyService.localID)); room.tick()
        XCTAssertNotNil(host.screenFollowing)
        HubSession.screenFollowSecondsOverride = 0; defer { HubSession.screenFollowSecondsOverride = nil }
        room.tick()
        XCTAssertNil(host.screenFollowing); XCTAssertFalse(host.movedScreenAway)
        XCTAssertTrue(host.notice.contains("Couldn't reach Sam's phone"))
    }

    /// Bowling too: the same choice, and tennis never offers a phone screen.
    @MainActor func testTwoPhonesBowlingWorksAndTennisNeverCasts() throws {
        let room = try twoPhoneRoom(2, sport: .bowling); defer { room.close() }
        room.host.chooseScreen(.friend(room.hubs[1].partyService.localID)); room.tick(); advertise(room); room.tick()
        XCTAssertEqual(room.hubs[1].partyService.lobby?.sport, .bowling)
        XCTAssertEqual(room.hubs[1].partyService.lobby?.competitors.map(\.name), ["Adnan"])
        let tennis = try twoPhoneRoom(2, sport: .tennis); defer { tennis.close() }
        tennis.host.chooseScreen(.thisPhone)
        XCTAssertEqual(tennis.host.screenChoice, .eachPhone, "tennis needs a TV: no phone screen")
        XCTAssertThrowsError(try tennis.host.partyService.moveScreen(to: tennis.hubs[1].partyService.localID))
    }
}

extension MultiplayerTests {
    /// 11-25: the two-phone choice as the phones show it: the host's picker, the controller's banner, the screen's panel.
    @MainActor func testTwoPhoneChoiceRenders() async throws {
        let dir = ProcessInfo.processInfo.environment["STORY_DIR"] ?? NSTemporaryDirectory() + "two-phone"
        let out = URL(fileURLWithPath: dir); try FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)
        func shoot<V: View>(_ view: V, _ name: String, _ size: CGSize) async throws {
            let scene = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first)
            let window = UIWindow(windowScene: scene); window.frame = CGRect(origin: .zero, size: size)
            let host = UIHostingController(rootView: view); host.safeAreaRegions = []
            window.rootViewController = host; window.isHidden = false; host.view.frame = window.bounds
            defer { window.isHidden = true }
            try await Task.sleep(for: .milliseconds(400)); host.view.layoutIfNeeded()
            let format = UIGraphicsImageRendererFormat(); format.scale = 2
            let image = UIGraphicsImageRenderer(size: size, format: format).image { _ in host.view.drawHierarchy(in: window.bounds, afterScreenUpdates: true) }
            try XCTUnwrap(image.pngData()).write(to: out.appendingPathComponent("\(name).png"))
        }
        let bg = Color(red: 0.07, green: 0.12, blue: 0.3)
        let room = try twoPhoneRoom(2); defer { room.close(); room.host.debugLocalPlay(nil) }
        let host = room.host, friend = room.hubs[1]
        host.debugLocalPlay(.golf)
        try await shoot(ZStack(alignment: .bottom) { bg; TwoPhoneScreenPicker(hub: host).padding(.bottom, 18) }, "1-host-picker-each", CGSize(width: 874, height: 402))
        host.chooseScreen(.thisPhone)
        try await shoot(ZStack(alignment: .bottom) { bg; TwoPhoneScreenPicker(hub: host).padding(.bottom, 18) }, "2-host-picker-this", CGSize(width: 874, height: 402))
        host.chooseScreen(.eachPhone)
        host.chooseScreen(.friend(friend.partyService.localID)); room.tick(); advertise(room); room.tick()
        try await shoot(HubNearbyBanner(hub: host).padding(14).frame(maxHeight: .infinity, alignment: .top).background(bg), "3-controller-banner", CGSize(width: 402, height: 300))
        try await shoot(HubCastScreenPanel(hub: friend, sport: .golf), "4-screen-panel", CGSize(width: 402, height: 874))
    }
}

// MARK: 8-player lobbies and bots (12-02)
@MainActor
final class PartyBotsLobbyTests: XCTestCase {
    private func person(_ id: String) -> MultiplayerParticipant { MultiplayerParticipant(id: id, name: id.capitalized) }
    private func golfLobby() -> MultiplayerLobby {
        var lobby = MultiplayerLobby(ownerID: "host", sport: .golf, venue: "cliffside", participants: [MultiplayerParticipant(id: "host", name: "Host", seat: 0)])
        lobby.configure(sport: .golf, venue: "cliffside"); return lobby
    }
    private func hostService() throws -> MultiplayerService {
        let host = MultiplayerService(sendToRuntime: { _ in true }, pollRuntime: { nil })
        host.onMatchRequested = { _ in }
        try host.host(using: SharedPhoneTransport(), sharedPhone: true)
        return host
    }

    func testALobbySeatsEightGolfersThenWatchersThenIsFull() throws {
        var lobby = golfLobby()
        for n in 1..<8 { try lobby.add(person("p\(n)")) }
        XCTAssertEqual(lobby.competitors.map(\.seat), Array(0..<8), "eight golfers, seats 0-7")
        XCTAssertTrue(lobby.valid())
        try lobby.add(person("watcher"))
        XCTAssertEqual(lobby.participants.last?.seat, -1, "the ninth person watches")
        XCTAssertThrowsError(try lobby.add(person("tenth"))) { XCTAssertEqual($0.localizedDescription, MultiplayerError.full.localizedDescription) }
        lobby.configure(sport: .tennis, venue: "resort")
        XCTAssertEqual(lobby.competitors.count, 2, "tennis seats two, the rest watch")
    }
    func testBotsFillTheEmptySeatsAndMakeWayForAPerson() throws {
        let host = try hostService(); defer { host.leave() }
        try host.configure(.golf)
        XCTAssertEqual(host.fillWithBots(to: PartyLimits.maxPlayers), PartyLimits.maxPlayers - 1)
        var lobby = host.lobby!
        XCTAssertTrue(lobby.valid()); XCTAssertEqual(lobby.competitors.count, PartyLimits.maxPlayers)
        XCTAssertTrue(lobby.bots.allSatisfy { $0.controllerID == host.localID && $0.ready && $0.seat >= 0 })
        XCTAssertEqual(Set(lobby.participants.map(\.name)).count, lobby.participants.count, "every bot has a name of its own")
        try lobby.add(person("friend"))
        XCTAssertEqual(lobby.bots.count, PartyLimits.maxPlayers - 2, "a bot gave the friend its seat")
        XCTAssertGreaterThanOrEqual(lobby.participants.first { $0.id == "friend" }?.seat ?? -1, 0)
        XCTAssertTrue(lobby.valid())
    }
    func testBotsPlayGolfAndBowlingButLeaveForTennis() throws {
        let host = try hostService(); defer { host.leave() }
        try host.configure(.bowling); host.fillWithBots(to: 4)
        XCTAssertEqual(host.lobby?.bots.count, 3); XCTAssertTrue(host.lobby!.valid())
        try host.configure(.golf); XCTAssertEqual(host.lobby?.bots.count, 3, "bots stay for golf")
        try host.configure(.tennis); XCTAssertEqual(host.lobby?.bots.count, 0, "no tennis bots")
        XCTAssertThrowsError(try host.addBot())
    }
    func testABotBelongsToTheHostsPhoneOnly() {
        var lobby = golfLobby()
        lobby.participants.append(MultiplayerParticipant(id: "bot-1", name: "Kai", seat: 1, ready: true, controllerID: "host", bot: true))
        XCTAssertTrue(lobby.valid())
        lobby.participants[1].controllerID = "someone"; XCTAssertFalse(lobby.valid(), "only the owner's phone runs bots")
        lobby.participants[1].controllerID = nil; XCTAssertFalse(lobby.valid(), "a bot is always the owner's guest")
    }
    func testPeopleSeatedFirstThenBotsMoveToTheSeatsLeft() {
        var lobby = golfLobby()
        lobby.participants.append(MultiplayerParticipant(id: "bot-1", name: "Kai", seat: 1, ready: true, controllerID: "host", bot: true))
        lobby.participants.append(MultiplayerParticipant(id: "friend", name: "Friend", seat: 1))   // (a party seating its people)
        lobby.reseatGuests()
        XCTAssertEqual(lobby.participants.first { $0.id == "friend" }?.seat, 1)
        XCTAssertEqual(lobby.participants.first { $0.id == "bot-1" }?.seat, 2)
        XCTAssertTrue(lobby.valid())
    }
    func testQuickPlayWithNobodyFoundStartsATableOfBotsAtOnce() throws {
        let host = MultiplayerService(sendToRuntime: { _ in true }, pollRuntime: { nil })
        var launched: MultiplayerMatchConfiguration?
        host.onMatchRequested = { launched = $0 }; defer { host.leave() }
        try host.playWithBots(.golf, players: 4)
        XCTAssertEqual(host.lobby?.phase, .loading)
        XCTAssertEqual(host.lobby?.competitors.count, 4); XCTAssertEqual(host.lobby?.bots.count, 3)
        let config = try XCTUnwrap(launched)
        XCTAssertTrue(config.valid())
        XCTAssertEqual(config.participants.filter(\.isBot).count, 3, "the bots reach the game (Unity plays them)")
        let json = String(decoding: try JSONEncoder().encode(config), as: UTF8.self)
        XCTAssertTrue(json.contains("\"bot\":true"), "Unity's NetworkParticipant.bot is set")
    }
    /// 12-02 (Adnan: "look for as many ppl searching to play at the time, combine the sessions and then fill it up with bots"): golf
    /// quick play is a table of eight, everyone plays together, and nobody-found golf does too.
    func testQuickPlayWithNobodyFoundGolfIsEightTogether() throws {
        let host = MultiplayerService(sendToRuntime: { _ in true }, pollRuntime: { nil })
        var launched: MultiplayerMatchConfiguration?
        host.onMatchRequested = { launched = $0 }; defer { host.leave() }
        try host.playWithBots(.golf)
        XCTAssertEqual(host.lobby?.competitors.count, PartyLimits.maxPlayers); XCTAssertEqual(host.lobby?.bots.count, 7)
        XCTAssertEqual(launched?.together, true, "everyone plays each hole at once")
        XCTAssertEqual(MultiplayerService.quickTable(.bowling), 4, "bowling, bowled in turn, fills to four")
    }
    @MainActor func testQuickPlayKeepsLookingForPeopleUntilTheWindowClosesThenFillsWithBotsAndStarts() throws {
        let bus = MultiplayerTests.Bus(), r = MultiplayerTests.Runtime(), host = r.service(), r2 = MultiplayerTests.Runtime(), friend = r2.service()
        defer { friend.leave(); host.leave(); withExtendedLifetime(bus) {} }
        try host.host(using: bus.link("a"), quick: .golf)
        host.debugQuickGather(.golf, seconds: MultiplayerService.quickSearchSeconds)   // (as Game Center pairs a quick match: the window runs on)
        try friend.connect(using: bus.link("b"), quick: .golf)
        host.update(); friend.update()
        XCTAssertEqual(host.lobby?.phase, .lobby, "two found, but the search window is still open: more may come")
        XCTAssertNotNil(host.quickGatherSecondsLeft)
        let r3 = MultiplayerTests.Runtime(), late = r3.service(); defer { late.leave() }
        try late.connect(using: bus.link("c"), quick: .golf)
        host.update()
        XCTAssertEqual(host.lobby?.participants.filter { !$0.isBot && $0.seat >= 0 }.count, 3, "someone still searching came in before the start")
        r.time += MultiplayerService.quickSearchSeconds + 1; host.update()
        XCTAssertEqual(host.lobby?.phase, .loading, "the window closed: it starts")
        XCTAssertEqual(host.lobby?.competitors.count, PartyLimits.maxPlayers, "three people and five bots")
        XCTAssertEqual(host.lobby?.bots.count, 5)
        let config = try XCTUnwrap(r.configurations.last)
        XCTAssertEqual(config.together, true)
    }

    // MARK: 12-02 quick play: nearest players in the same country, and never on an unbearable delay

    /// Adnan 12-02: "targeting ppl as close to them as possible, and within their country". Game Center pairs only the same group.
    func testQuickPlayLooksInTheTimeZoneBandFirstThenTheWholeCountryAndNeverAbroad() throws {
        let ny = try XCTUnwrap(TimeZone(identifier: "America/New_York")), chicago = try XCTUnwrap(TimeZone(identifier: "America/Chicago"))
        let london = try XCTUnwrap(TimeZone(identifier: "Europe/London")), kolkata = try XCTUnwrap(TimeZone(identifier: "Asia/Kolkata"))
        let winter = Date(timeIntervalSince1970: 1_767_225_600), summer = Date(timeIntervalSince1970: 1_782_864_000)   // Jan 1 / Jul 1 2026
        let east = QuickRegion.make(region: "US", timeZone: ny, at: winter)
        XCTAssertEqual(east, QuickRegion(country: "US", band: -10))
        XCTAssertEqual(QuickRegion.make(region: "us", timeZone: ny, at: summer), east, "daylight saving never moves a phone to another band")
        XCTAssertEqual(QuickRegion.make(region: "IN", timeZone: kolkata).band, 11, "half-hour zones keep their own band")
        XCTAssertEqual(QuickRegion.make(region: nil, timeZone: london).country, "ZZ", "no Region setting: a group of its own")
        let central = QuickRegion.make(region: "US", timeZone: chicago, at: winter), uk = QuickRegion.make(region: "GB", timeZone: london)
        XCTAssertNotEqual(east.group(.tennis, near: true), central.group(.tennis, near: true), "New York and Chicago look near first apart")
        XCTAssertEqual(east.group(.tennis, near: false), central.group(.tennis, near: false), "then the whole country together")
        XCTAssertNotEqual(east.group(.tennis, near: false), uk.group(.tennis, near: false), "never another country")
        XCTAssertNotEqual(east.group(.tennis, near: false), east.group(.golf, near: false), "each sport its own queue")
        for g in [east.group(.tennis, near: true), east.group(.golf, near: false), uk.group(.bowling, near: true)] {
            XCTAssertTrue((0x3000_0000...0x3FFF_FFFF).contains(g), "apart from party groups and the old worldwide queues")
            XCTAssertFalse((0x6000_0000...0x6FFF_FFFF).contains(g))
        }
        XCTAssertEqual(east.group(.golf, near: true), QuickRegion(country: "US", band: -10).group(.golf, near: true), "the same on every phone and launch")
        let tennis = QuickSearchPlan.make(.tennis, region: east, flexible: nil)
        XCTAssertEqual(tennis.stages.map(\.seconds), [QuickSearchPlan.nearTennis, nil], "tennis: near first, then the country until found")
        XCTAssertEqual(tennis.stages.map(\.near), [true, false])
        let golf = QuickSearchPlan.make(.golf, region: east, flexible: MultiplayerService.quickSearchSeconds)
        XCTAssertEqual(golf.stages.compactMap(\.seconds).reduce(0, +), MultiplayerService.quickSearchSeconds, accuracy: 0.001, "golf and bowling still fill with bots on time")
        XCTAssertEqual(golf.stages.first?.group, east.group(.golf, near: true))
        // 12-07: tennis singles from the hub searches on a clock too (then a CPU), the whole window spent in the player's country
        let singles = QuickSearchPlan.make(.tennis, region: east, flexible: MultiplayerService.quickSinglesSearchSeconds)
        XCTAssertEqual(singles.stages.compactMap(\.seconds).reduce(0, +), MultiplayerService.quickSinglesSearchSeconds, accuracy: 0.001)
        XCTAssertLessThan(MultiplayerService.quickSearchSeconds, 14, "bots come before players gave up on the App Store (about 14 s)")
    }

    /// 12-07: what the party shows while it carries on is logged as `party_notice`; only failures are `multiplayer_error`.
    @MainActor func testPartyNoticesAreNotErrors() {
        for notice in ["\(MultiplayerService.waitingGamePrefix)Sam's game…", "Reconnecting to your party…", "Sam closed the game.",
                       "Sam left, so the game ended.", "Sam's game restarted, so the match ended.", "You're the party leader now.",
                       "Sam left the match.", "The host left. You are the host now."] {
            XCTAssertTrue(MultiplayerService.isPartyNotice(notice), notice)
        }
        for failure in ["Couldn't find a match. Try again.", "Couldn't join Sam. Ask them to invite you again.", "No internet right now. Try again.",
                        "Lost the connection to Sam, so the game ended. Keep the phones close together, with Wi-Fi on."] {
            XCTAssertFalse(MultiplayerService.isPartyNotice(failure), failure)
        }
    }

    /// Adnan 12-02: "make sure no one is playing on an unbearable delay unless they are specifically inviting ppl".
    func testQuickPlayConnectionCheckTurnsDownUnbearableDelays() {
        func v(_ rtt: Double, jitter: Double = 0.01, loss: Double = 0, _ sport: MultiplayerSport = .tennis, grade: LinkGrade = .fair) -> QuickDelayGate.Verdict {
            QuickDelayGate.verdict(grade: grade, rtt: rtt, jitter: jitter, loss: loss, sport: sport)
        }
        XCTAssertEqual(v(0.08, grade: .unknown), .measuring, "too few pings yet")
        XCTAssertEqual(v(0.09), .ok); XCTAssertEqual(v(0.2), .ok)
        XCTAssertEqual(v(0.3), .tooSlow, "tennis is live: 300 ms round trips are turned down")
        XCTAssertEqual(v(0.3, .golf), .ok, "golf takes turns: it bears more")
        XCTAssertEqual(v(0.6, .bowling), .tooSlow)
        XCTAssertEqual(v(0.1, jitter: 0.12), .tooSlow, "a link that jumps about is as bad as a slow one")
        XCTAssertEqual(v(0.1, loss: 40), .tooSlow, "pings lost")
        var window = LinkWindow()
        for i in 0..<12 { window.sent(at: Double(i) * 0.1) }
        window.expire(now: 5)
        XCTAssertEqual(QuickDelayGate.verdict(window, sport: .golf), .tooSlow, "no answers at all")
        var good = LinkWindow()
        for i in 0..<12 { let t = Double(i) * 0.1; good.sent(at: t); good.answered(sentAt: t, rtt: 0.07) }
        XCTAssertEqual(QuickDelayGate.verdict(good, sport: .tennis), .ok)
        let parsed = LinkWindow.parseFull(report: good.report)
        XCTAssertEqual(parsed?.rtt ?? 0, 0.07, accuracy: 0.0001); XCTAssertEqual(parsed?.loss, 0)
        XCTAssertEqual(QuickDelayGate.label(83), "80 ms"); XCTAssertEqual(QuickDelayGate.label(3), "10 ms")
        // a friend's party is never checked: the lobby shows the round trip, nothing more
        var friend = MultiplayerParticipant(id: "f", name: "Sam"); friend.rttMs = 400
        XCTAssertNoThrow(try JSONDecoder().decode(MultiplayerParticipant.self, from: JSONEncoder().encode(friend)))
        let older = #"{"id":"o","name":"Old","seat":0,"ready":true,"loaded":false,"calibrated":false,"linkOK":false,"hasScreen":false,"connected":true,"female":false,"left":false,"invited":true}"#
        let decoded = try? JSONDecoder().decode(MultiplayerParticipant.self, from: Data(older.utf8))
        XCTAssertNotNil(decoded, "a lobby from a build before still reads"); XCTAssertNil(decoded?.rttMs, "builds before send no round trip")
    }

    // MARK: 12-05 tennis doubles quick play: real people first, then CPU partners

    /// Doubles has its own queue: a singles search never lands in a doubles match, and the singles queue earlier builds use is unchanged.
    func testTennisDoublesQueueIsApartFromSinglesAndLooksNearThenTheCountry() {
        let east = QuickRegion(country: "US", band: -10)
        XCTAssertEqual(east.group(.tennis, near: false), 0x308060a6, "singles keeps the group earlier builds search")
        XCTAssertEqual(east.group(.tennis, near: true), 0x3e9aa1f8)
        XCTAssertNotEqual(east.group(.tennis, near: false, doubles: true), east.group(.tennis, near: false), "doubles apart from singles")
        XCTAssertNotEqual(east.group(.tennis, near: true, doubles: true), east.group(.tennis, near: true))
        XCTAssertEqual(east.group(.golf, near: false, doubles: true), east.group(.golf, near: false), "doubles is tennis only")
        let plan = QuickSearchPlan.make(.tennis, region: east, flexible: MultiplayerService.quickDoublesSearchSeconds, doubles: true)
        XCTAssertEqual(plan.stages.map(\.near), [true, false])
        XCTAssertEqual(plan.stages.first?.seconds, QuickSearchPlan.nearTennis, "near as long as singles looks near")
        XCTAssertEqual(plan.stages.compactMap(\.seconds).reduce(0, +), MultiplayerService.quickDoublesSearchSeconds, accuracy: 0.001,
                       "then the whole country for the rest of the window, before any CPU plays")
        XCTAssertEqual(plan.stages.map(\.group), [east.group(.tennis, near: true, doubles: true), east.group(.tennis, near: false, doubles: true)])
        for g in plan.stages.map(\.group) { XCTAssertTrue((0x3000_0000...0x3FFF_FFFF).contains(g)) }
        XCTAssertGreaterThan(MultiplayerService.quickDoublesSearchSeconds, MultiplayerService.quickSearchSeconds, "doubles looks for people longer than golf")
    }

    /// Adnan 12-05: "make sure online prioritizes finding real ppl before auto filling". Two found: the match stays open for more;
    /// a third comes in on the next free seat; only when the window closes do CPU partners take the empty spot (no lobby bots).
    @MainActor func testDoublesQuickPlayKeepsLookingForPeopleThenCPUPartnersFillTheRest() throws {
        let bus = MultiplayerTests.Bus(), r = MultiplayerTests.Runtime(), host = r.service(), r2 = MultiplayerTests.Runtime(), b = r2.service(), r3 = MultiplayerTests.Runtime(), c = r3.service()
        defer { c.leave(); b.leave(); host.leave(); withExtendedLifetime(bus) {} }
        for s in [host, b, c] { s.setScreen(true) }
        try host.host(using: bus.link("a"), quick: .tennis, doubles: true)
        host.debugQuickGather(.tennis, seconds: MultiplayerService.quickDoublesGatherSeconds)   // (as Game Center pairs it: the window runs on)
        try b.connect(using: bus.link("b"), quick: .tennis, doubles: true)
        host.update(); b.update()
        XCTAssertEqual(host.lobby?.doubles, true); XCTAssertEqual(host.lobby?.capacity, 4)
        XCTAssertEqual(host.lobby?.phase, .lobby, "two people, but the window is open: more may come")
        XCTAssertEqual(host.lobby?.participants.first { $0.id == "b" }?.seat, 1, "the second person is on the other side")
        try c.connect(using: bus.link("c"), quick: .tennis, doubles: true)
        host.update(); c.update()
        XCTAssertEqual(host.lobby?.participants.first { $0.id == "c" }?.seat, 2, "the third is the first player's partner")
        XCTAssertEqual(host.lobby?.phase, .lobby, "still open for a fourth")
        r.time += MultiplayerService.quickDoublesGatherSeconds + 1; host.update()
        XCTAssertEqual(host.lobby?.phase, .loading, "the window closed: it starts with who came")
        let config = try XCTUnwrap(r.configurations.last)
        XCTAssertTrue(config.valid())
        XCTAssertEqual(config.doubles, true)
        XCTAssertEqual(config.participants.filter { $0.seat >= 0 }.count, 3)
        XCTAssertTrue(config.participants.allSatisfy { !$0.isBot }, "tennis has no lobby bots: Unity's CPU partner plays seat 3")
    }

    /// Four people found: no waiting for the window, the match starts at once, two a side.
    @MainActor func testDoublesQuickPlayStartsAtOnceWithFour() throws {
        let bus = MultiplayerTests.Bus(), r = MultiplayerTests.Runtime(), host = r.service()
        var guests: [MultiplayerService] = [], runtimes: [MultiplayerTests.Runtime] = []
        defer { for g in guests { g.leave() }; host.leave(); withExtendedLifetime((bus, runtimes)) {} }
        host.setScreen(true)
        try host.host(using: bus.link("a"), quick: .tennis, doubles: true)
        host.debugQuickGather(.tennis, seconds: MultiplayerService.quickDoublesSearchSeconds)
        for id in ["b", "c", "d"] {
            let rt = MultiplayerTests.Runtime(), g = rt.service(); g.setScreen(true); runtimes.append(rt); guests.append(g)
            try g.connect(using: bus.link(id), quick: .tennis, doubles: true); host.update(); g.update()
        }
        host.update()
        XCTAssertEqual(host.lobby?.phase, .loading, "a full table never waits")
        XCTAssertEqual(host.lobby?.competitors.map(\.seat), [0, 1, 2, 3])
        XCTAssertEqual(r.configurations.last?.doubles, true)
    }

    /// The party queue: friends on one side (seats 0 and 2), players found on the other (1 and 3); nobody found, a party of two
    /// plays each other (a CPU partner each), a party of three two against one.
    func testPartyQueueSeatsFriendsTogetherAndPlayersFoundOnTheOtherSide() throws {
        func phone(_ id: String) -> MultiplayerParticipant {
            var p = MultiplayerParticipant(id: id, name: id.capitalized, hasScreen: true); p.doublesOK = true; p.doublesTeamsOK = true; p.ready = true; return p
        }
        func seat(_ l: MultiplayerLobby, _ id: String) -> Int? { l.participants.first { $0.id == id }?.seat }
        var lobby = MultiplayerLobby(ownerID: "lead", participants: [phone("lead")])
        lobby.configure(sport: .tennis, venue: "resort")
        try lobby.add(phone("friend"))
        lobby.seatTeams(["lead", "friend"], collapse: false)
        XCTAssertEqual([seat(lobby, "lead"), seat(lobby, "friend")], [0, 2], "searching: the party holds its side")
        XCTAssertFalse(lobby.canStart, "nobody on the other side yet")
        try lobby.add(phone("s1"))
        XCTAssertEqual(seat(lobby, "s1"), 1, "the first player found comes in on the other side")
        for i in lobby.participants.indices { lobby.participants[i].ready = true }
        XCTAssertTrue(lobby.canStart, lobby.startReason)
        try lobby.add(phone("s2"))
        lobby.seatTeams(["lead", "friend"])
        XCTAssertEqual(lobby.competitors.map(\.id), ["lead", "s1", "friend", "s2"], "Lead & Friend vs S1 & S2")
        for i in lobby.participants.indices { lobby.participants[i].ready = true }
        XCTAssertTrue(lobby.canPlayTeams); XCTAssertTrue(lobby.canStart, lobby.startReason); XCTAssertTrue(lobby.valid())

        var alone = MultiplayerLobby(ownerID: "lead", participants: [phone("lead")])
        alone.configure(sport: .tennis, venue: "resort"); try alone.add(phone("friend"))
        alone.seatTeams(["lead", "friend"])
        XCTAssertEqual([seat(alone, "lead"), seat(alone, "friend")], [0, 1], "nobody found: the two play each other")
        for i in alone.participants.indices { alone.participants[i].ready = true }
        XCTAssertTrue(alone.playsDoubles); XCTAssertTrue(alone.canStart, alone.startReason)

        var three = MultiplayerLobby(ownerID: "lead", participants: [phone("lead")])
        three.configure(sport: .tennis, venue: "resort"); try three.add(phone("f1")); try three.add(phone("f2"))
        three.seatTeams(["lead", "f1", "f2"])
        XCTAssertEqual([seat(three, "lead"), seat(three, "f1"), seat(three, "f2")], [0, 2, 1], "a party of three: two against one")
        for i in three.participants.indices { three.participants[i].ready = true }
        XCTAssertTrue(three.canStart, three.startReason)
    }

    /// Adnan 12-05 "Yes, build it": a party of two whose doubles queue found nobody plays side by side against a CPU team (seat 0's
    /// phone plays it: Unity's TennisGame.CpuTeam). A friend on a build before plays the old way (each other, a CPU partner each).
    func testPartyOfTwoWithNobodyFoundTeamsUpAgainstACpuTeam() throws {
        func phone(_ id: String, cpu: Bool = true) -> MultiplayerParticipant {
            var p = MultiplayerParticipant(id: id, name: id.capitalized, hasScreen: true); p.doublesOK = true; p.doublesTeamsOK = true
            p.doublesCpuOK = cpu ? true : nil; p.ready = true; return p
        }
        func seat(_ l: MultiplayerLobby, _ id: String) -> Int? { l.participants.first { $0.id == id }?.seat }
        var lobby = MultiplayerLobby(ownerID: "lead", participants: [phone("lead")])
        lobby.configure(sport: .tennis, venue: "resort"); try lobby.add(phone("friend"))
        lobby.seatTeams(["lead", "friend"], collapse: false)
        XCTAssertNil(lobby.cpuTeam, "while the search runs it is still people")
        lobby.seatTeams(["lead", "friend"])
        XCTAssertEqual([seat(lobby, "lead"), seat(lobby, "friend")], [0, 2], "side by side")
        XCTAssertEqual(lobby.cpuTeam, true)
        for i in lobby.participants.indices { lobby.participants[i].ready = true }
        XCTAssertTrue(lobby.playsCpuTeam); XCTAssertTrue(lobby.playsDoubles); XCTAssertTrue(lobby.canStart, lobby.startReason); XCTAssertTrue(lobby.valid())
        let config = MultiplayerMatchConfiguration(lobbyID: "l", matchID: "m", hostID: "lead", localID: "friend", sport: "tennis", venue: "resort", sets: 1, games: 2, seed: 9,
                                                   participants: lobby.participants, doubles: true, cpuTeam: true)
        XCTAssertTrue(config.valid())
        let json = String(data: try JSONEncoder().encode(config), encoding: .utf8) ?? ""
        XCTAssertTrue(json.contains("\"cpuTeam\":true"), "Unity's NetworkConfiguration.cpuTeam")

        // a player who comes in after all takes the other side: people again, no CPU team
        try lobby.add(phone("late"))
        lobby.seatTeams(["lead", "friend"])
        XCTAssertNil(lobby.cpuTeam); XCTAssertEqual(seat(lobby, "late"), 1)
        for i in lobby.participants.indices { lobby.participants[i].ready = true }
        XCTAssertFalse(lobby.playsCpuTeam); XCTAssertTrue(lobby.canStart, lobby.startReason)

        // a friend on a build before 12-05: the two play each other, as that build can
        var old = MultiplayerLobby(ownerID: "lead", participants: [phone("lead")])
        old.configure(sport: .tennis, venue: "resort"); try old.add(phone("friend", cpu: false))
        old.seatTeams(["lead", "friend"])
        XCTAssertNil(old.cpuTeam); XCTAssertEqual([seat(old, "lead"), seat(old, "friend")], [0, 1])

        // a stale side-by-side seating that cannot play is refused in words, never started
        var stale = lobby; stale.participants.removeAll { $0.id == "late" }
        for i in stale.participants.indices { stale.participants[i].seat = stale.participants[i].id == "lead" ? 0 : 2; stale.participants[i].ready = true }
        stale.cpuTeam = nil
        XCTAssertFalse(stale.canStart); XCTAssertEqual(stale.startReason, "Waiting for a player on the other team")
        stale.cpuTeam = true; stale.participants[stale.participants.firstIndex { $0.id == "friend" }!].doublesCpuOK = nil
        XCTAssertFalse(stale.canStart); XCTAssertEqual(stale.startReason, "Friend must update the app to play this")
    }
}
