import Foundation
import Observation
import UIKit
import GameKit

/// Public integration surface for future UI. Creating the singleton never starts networking.
@MainActor @Observable
final class MultiplayerService {
    static let shared = MultiplayerService()
    private(set) var lobby: MultiplayerLobby?
    private(set) var lastError: String? {
        didSet {
            guard let lastError, lastError != oldValue else { return }
            // 12-07: what the party is doing (waiting, reconnecting, someone left) is not a failure: its own event, so
            // `multiplayer_error` counts only what went wrong
            if Self.isPartyNotice(lastError) { Analytics.track("party_notice", ["message": lastError, "kind": partyKind]) }
            else { Analytics.error("multiplayer_error", message: lastError, ["kind": partyKind]) }
        }
    }
    /// A status line the party shows while it carries on (someone waited for, reconnecting, a player or the leader left, a new
    /// leader), as opposed to something that failed.
    static func isPartyNotice(_ text: String) -> Bool {
        let starts = [waitingGamePrefix, slowSetupNoticePrefix, "Reconnecting", "You're the party leader now", "The host left. You are the host now"]
        let contains = [" closed the game.", " left, so the game ended.", " left the match.", " left the party, so the game ended.",
                        "'s game restarted, so the match ended.", " took you out of the party."]
        return starts.contains { text.hasPrefix($0) } || contains.contains { text.contains($0) }
    }
    /// For analytics: what kind of lobby this is.
    private var partyKind: String {
        guard transport != nil else { return quickSport != nil ? "quick" : "none" }
        if local != nil || sharedPhoneHost { return "nearby" }
        if quickSport != nil { return "quick" }
        return (transport as AnyObject?) === (gameCenter as AnyObject?) ? "gamecenter" : "friends"
    }
    private(set) var searching = false
    private(set) var loadingNeedsDecision = false
    /// The player turned Local Network access off for this app: phones in the same room cannot find each other until they turn it on.
    private(set) var localNetworkDenied = false
    private(set) var discoveredLobbies: [LocalMultiplayerTransport.DiscoveredLobby] = []
    private(set) var roundTrip: Double = 0
    private(set) var emotes: [String: MultiplayerEmote] = [:]
    #if DEBUG
    @ObservationIgnored var proofRecording = false
    @ObservationIgnored private(set) var proofSnapshot: String?
    @ObservationIgnored private var proofPeers: Set<String> = []
    @ObservationIgnored private var proofKinds: Set<String> = []
    #endif
    var onMatchRequested: ((MultiplayerMatchConfiguration) -> Void)?
    /// The Plaza's party traffic (PLAN_MenuHub_WalkableWorld §4): where each friend is and what they do, any phone to all,
    /// only while the lobby is idle. (kind, payload, sender)
    @ObservationIgnored var onHub: ((String, String, String) -> Void)?
    func sendHub(_ kind: String, payload: String, reliable: Bool) {
        guard lobby?.phase == .lobby, ["hubPresence", "hubEvent"].contains(kind), payload.utf8.count <= 2048 else { return }
        try? broadcast(kind, payload: payload, reliable: reliable)
    }
    /// The party channel: typed chat, voice frames and "I am recording" notices between the phones of ONE lobby, in every phase (the lobby,
    /// loading, a match). Only real players of this lobby can send (the receiver checks), nothing is stored here, and nothing is sent to
    /// Unity or any server. (kind, payload, sender)
    @ObservationIgnored var onParty: ((String, String, String) -> Void)?
    static let partyKinds: Set<String> = ["partyChat", "partyVoice"]
    func sendParty(_ kind: String, payload: String, reliable: Bool) {
        guard lobby != nil, !sharedPhoneHost, Self.partyKinds.contains(kind), payload.utf8.count <= 4096 else { return }
        try? broadcast(kind, payload: payload, reliable: reliable)
    }
    /// The other phones in this party (real players, connected), for who can hear and read what you send.
    var partyMembers: [MultiplayerParticipant] { lobby?.participants.filter { !$0.isGuest && $0.id != localID && $0.connected } ?? [] }
    var onReturnToLobby: (() -> Void)?
    /// A party match connected (the host's id): the Plaza takes this phone to them. Nil: the app's HubSession (tests give each phone its own).
    @ObservationIgnored var onJoinedParty: (@MainActor (String) -> Void)?
    var onResult: ((String) -> Void)?
    @ObservationIgnored private var transport: (any MultiplayerTransport)?
    @ObservationIgnored private var gameCenter: GameCenterTransport?
    @ObservationIgnored private var local: LocalMultiplayerTransport?
    @ObservationIgnored private var timer: Timer?
    @ObservationIgnored private var encoder = JSONEncoder()
    @ObservationIgnored private var decoder = JSONDecoder()
    @ObservationIgnored private var sequence: Int64 = 0
    @ObservationIgnored private var seen: [String: Int64] = [:]
    /// This app's launch, sent with every packet; and each other phone's last launch heard (a new one: that app started again).
    let launchID = UUID().uuidString
    @ObservationIgnored private var launchOf: [String: String] = [:]
    /// The leader's app started again: its next lobby is taken, whatever its id or revision.
    @ObservationIgnored private var ownerRestarted = false
    /// Game moves this match, written to SportsDiagnostics.log every 10 s.
    @ObservationIgnored private var moves = MoveStats()
    /// When each other competitor's game last sent a move (tennis versus: its poses go out 30 times a second), and when this phone's
    /// own game last handed one over. A link that is heard while its game says nothing is a stuck game, not a lost connection
    /// (2026-11-11: the guest's heartbeat never stopped, its game was silent for 44 s, the host's CPU took it over).
    @ObservationIgnored private var lastMoveFrom: [String: Double] = [:]
    @ObservationIgnored private var lastOwnMove = -Double.infinity
    /// Each guest's app launch as seen in the moves the nearby host relays from it (relayMove).
    @ObservationIgnored private var relayedLaunch: [String: String] = [:]
    @ObservationIgnored private var nextWake: [String: Double] = [:]
    @ObservationIgnored private var nextSelfWake = 0.0
    @ObservationIgnored private var waitingNotice: Set<String> = []
    /// Lines shared with the other phones of the match (`shareDiagnostic`) this second.
    @ObservationIgnored private var diagBudget = (at: 0.0, count: 0)
    @ObservationIgnored private var nextMoveReport: Double = 0
    /// Guest: the match this phone left (Leave game) while its leader still runs it. The leader is asked once a second until its
    /// lobby lets this phone go, and that match never pulls this phone back in.
    @ObservationIgnored private var leftMatch: String?
    @ObservationIgnored private var nextLeaveRequest: Double = 0
    /// Guest, in a match: whether this phone last said it is playing (true) or away (false). The leader's lobby is checked against it
    /// each second and told again when it disagrees: "back" said the moment the app opens goes out before the link has healed and was
    /// lost, so the leader kept this player away (the CPU on their side) for the rest of the match (2026-11-19).
    @ObservationIgnored private var saidAvailable: Bool?
    #if DEBUG
    var debugMoves: MoveStats { moves }
    #endif
    @ObservationIgnored private var hello: [String: MultiplayerParticipant] = [:]
    @ObservationIgnored private var disconnected: [String: Double] = [:]
    @ObservationIgnored private var epoch = 0
    @ObservationIgnored private var prepared = false
    @ObservationIgnored private var loadingStarted: Double = 0
    @ObservationIgnored private var presentationReadyAt: [String: Double] = [:]
    private(set) var scheduledRunAt: Double = 0
    @ObservationIgnored private var localLoadReport: String?
    @ObservationIgnored private var localCalibrationReported = false
    @ObservationIgnored private var nextSetupReport: Double = 0
    @ObservationIgnored private var loadReports: [String: String] = [:]
    @ObservationIgnored private var winnerSeat: Int = -1
    @ObservationIgnored private var searchGeneration = 0
    @ObservationIgnored private(set) var matchConfiguration: MultiplayerMatchConfiguration?
    @ObservationIgnored private var quickSport: MultiplayerSport?
    /// Phone casting: this phone hosts as the game's screen for this sport (golf or bowling); nil otherwise.
    @ObservationIgnored private(set) var castScreenSport: MultiplayerSport?
    @ObservationIgnored private var clockOffset: Double = 0
    @ObservationIgnored private var clockFilter = ClockFilter()
    @ObservationIgnored private var nextPing: Double = 0
    @ObservationIgnored private var nextHello: Double = 0
    // Noticing a player who goes quiet without Apple (or Wi-Fi) reporting a disconnect.
    @ObservationIgnored private var lastHeard: [String: Double] = [:]
    @ObservationIgnored private var silent: [String: Int] = [:]
    @ObservationIgnored private var nextHeartbeat: Double = 0
    @ObservationIgnored private var silenceArmedAt: Double = .infinity
    /// Guests: when the host's phone went missing mid-match (it may only be out of the app).
    private var ownerMissingSince: Double?
    /// 11-30: a Nearby guest whose link to the host broke and is being dialled again (RejoiningTransport): the lobby, seat and
    /// match are kept and the phone says "Reconnecting to X…" (HubSession.nearbyWaiting, SportsHome) instead of leaving.
    private(set) var reconnectingToHost = false
    /// The host's name while `reconnectingToHost` (for the banner).
    var hostName: String { lobby.flatMap { l in l.participants.first { $0.id == l.ownerID }?.name } ?? "the host" }
    /// 11-30: the last reliable match packets this phone sent, replayed to a phone whose link broke and came back (whatever was
    /// written into the dead link is lost with it; the receiver drops the ones it already had by their sequence numbers).
    @ObservationIgnored private var recentReliable: [(to: [String]?, data: Data)] = []
    static let replayKept = 128
    /// Phone casting: the screen phone (the host) said it went out of the app, and has not said it is back.
    private var screenSuspended = false
    /// Phone casting, on a player's phone: the screen phone is away (out of the app, or its connection dropped). The game waits for it
    /// for the usual away limit; the player's phone says so, as it has no picture of its own (SportsHome's CastScreenAwayBanner).
    var screenAway: Bool { !isOwner && lobby?.hasCastScreen == true && lobby?.phase == .playing && (screenSuspended || ownerMissingSince != nil) }
    @ObservationIgnored private var stats = NetStats()
    // Connection grade during tennis setup: the guest grades its own pings and reports to the owner (see LinkWindow), which marks
    // `linkOK` for the logs. It never holds up the start (11-17: setup always said the connection was weak, then started anyway):
    // play begins once every player has finished setup and tapped Ready.
    @ObservationIgnored private var linkWindow = LinkWindow()
    @ObservationIgnored private var nextLinkReport: Double = 0
    @ObservationIgnored private var linkSteadySince: [String: Double] = [:]
    @ObservationIgnored private var linkHeardAt: [String: Double] = [:]
    // Tennis setup between loading and play: when it began, whether the "still waiting" note went out, and which competitors
    // reloaded mid-match (play stays paused for them until they point their phone at the TV again).
    @ObservationIgnored private var calibrationStarted: Double = 0
    @ObservationIgnored private var calibrationNoticed = false
    @ObservationIgnored private var awaitingCalibration: Set<String> = []
    /// Kinds Apple refused to send unreliably (too big): sent reliably from then on.
    @ObservationIgnored private var unreliableRefused: Set<String> = []
    @ObservationIgnored private var rate: [String: (Double, Int)] = [:]
    @ObservationIgnored private var name = "Player"
    @ObservationIgnored private var hasScreen = false
    @ObservationIgnored private var female = false
    @ObservationIgnored private var left = false
    @ObservationIgnored private var loadout: MultiplayerLoadout?
    @ObservationIgnored private var lastLook: [String: Double] = [:]
    @ObservationIgnored private var lastEmote: [String: Double] = [:]
    @ObservationIgnored private var localEmoteAt = -Double.infinity
    @ObservationIgnored private let runtimeSend: @MainActor (String) -> Bool
    @ObservationIgnored private let runtimePoll: @MainActor () -> String?
    @ObservationIgnored private let runtimeClear: @MainActor () -> Void
    @ObservationIgnored private let clock: @MainActor () -> Double
    var localID: String { transport?.localID ?? "" }
    var isOwner: Bool { lobby?.ownerID == localID && !localID.isEmpty }
    var localSeat: Int { lobby?.participants.first { $0.id == localID }?.seat ?? -1 }
    private var now: Double { clock() }
    var networkTime: Double { now + (isOwner ? 0 : clockOffset) }
    var emoteCooldown: Double { max(0, MultiplayerEmote.cooldown - (now - localEmoteAt)) }
    @ObservationIgnored private var sharedPhoneHost = false
    /// Joining a friend's party: this phone must not elect itself owner while the invited host's lobby is on its way.
    @ObservationIgnored private var expectingHost: String?
    /// A friends' party over the Club Hub relay (invited from the Friends list), not a quick match or a nearby lobby.
    private var nativeParty = false
    /// Leader handed the party to this player: their lobby is the party's from now on.
    @ObservationIgnored private var promotedTo: (lobbyID: String, to: String)?
    /// Leader: party members whose phone dropped (they did not leave), since when. The party link brings them back by itself.
    @ObservationIgnored private var dropped: [String: Double] = [:]
    var isParty: Bool { transport is any PartyTransport || (nativeParty && transport === gameCenter) }
    var hasFriendsInLobby: Bool { lobby?.participants.contains { !$0.isGuest && $0.id != localID } ?? false }
    /// Phones connected to this party that its lobby does not list yet (they are still joining: their hello or the lobby is on its way).
    var joiningPeers: Int {
        guard let transport else { return 0 }
        let listed = Set(lobby?.participants.map(\.id) ?? [])
        return transport.peers.filter { !listed.contains($0) }.count
    }
    var isNearby: Bool { (local != nil || sharedPhoneHost || injectedNearby) && transport != nil }
    /// Friends' phones in the same room (Nearby, not pass the phone, not a party): nobody is ever dropped automatically (12-01).
    var nearbyPhones: Bool { isNearby && !isParty && !sharedPhoneHost }
    @ObservationIgnored private var injectedNearby = false
    var localJoinCode: String? { isNearby && isOwner ? local?.joinCode : nil }
    /// The Bonjour name of the Nearby game this phone hosts (an invite from People near you names it).
    var localServiceName: String? { isOwner ? local?.serviceName : nil }
    func joinLocal(code: String) throws {
        let clean = code.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        let matches = discoveredLobbies.filter { LocalMultiplayerTransport.joinCode(for: $0.id.components(separatedBy: "~").last ?? "") == clean }
        guard clean.count == 6, matches.count == 1, let item = matches.first else {
            throw MultiplayerError.invalidOperation("Lobby not found. Check the six-character code and keep both phones close together.")
        }
        try joinLocal(item)
    }
    /// `phone`: phone casting (the owner is the screen, which plays no one): the guest plays on that player's phone, passed round there.
    func addLocalGuest(on phone: String? = nil) throws {
        try requireOwnerIdle()
        // (with a phone as the screen everyone is in one room, watching it, whatever link the phones use)
        guard isNearby || lobby?.hasCastScreen == true, lobby?.sport == .golf else { throw MultiplayerError.invalidOperation("Shared-phone guests are available in local golf.") }
        let controller = phone ?? localID
        guard lobby!.guestController(controller) else { throw MultiplayerError.invalidOperation(lobby!.hasCastScreen ? "Add the guest to a player's phone: this phone is the screen." : "Guests play on the host's phone.") }
        // (a guest plays: with every seat taken by people it would only watch; a bot gives its seat up)
        guard lobby!.freeSeat != nil || !lobby!.bots.isEmpty else { throw MultiplayerError.full }
        let number = (1...PartyLimits.maxPlayers).first { n in !lobby!.participants.contains { $0.name == "Guest \(n)" } } ?? PartyLimits.maxPlayers
        let palette = ["F4A65A", "78C5E8", "C997DF", "8AD0AD", "F19DAB", "F5DD7C"]
        let used = Set(lobby!.participants.compactMap { $0.loadout?.colours["shirt"] })
        let shirt = palette.filter { !used.contains($0) }.randomElement() ?? palette[0]
        let shorts = ["23344D", "F0E2CC", "425D4D"].randomElement()!
        let skin = ["F2D0AF", "D5A17C", "A8704E", "754B37"].randomElement()!
        let look = MultiplayerLoadout(skinHex: skin, colours: ["shirt":shirt,"shorts":shorts], emotes: EmoteCatalog.defaults, shirtHex:shirt, shortsHex:shorts)
        try lobby?.add(MultiplayerParticipant(id: UUID().uuidString, name: "Guest \(number)", ready: true, female: Bool.random(), loadout:look, controllerID:controller))
        publishLobby()
    }
    func removeLocalGuest(on phone: String? = nil) throws {
        try requireOwnerIdle()
        let controller = phone ?? localID
        guard let index = lobby?.participants.lastIndex(where: { $0.controllerID == controller }) else { return }
        lobby?.participants.remove(at:index); lobby?.revision += 1; publishLobby()
    }
    var authenticated: Bool { GKLocalPlayer.local.isAuthenticated }
    func clearError() { lastError = nil }

    init(sendToRuntime: @escaping @MainActor (String) -> Bool = { SportsRuntime.shared().pushNetwork($0) },
         pollRuntime: @escaping @MainActor () -> String? = { SportsRuntime.shared().pollNetwork() },
         clearRuntime: @escaping @MainActor () -> Void = { SportsRuntime.shared().clearNetwork() },
         clock: @escaping @MainActor () -> Double = { ProcessInfo.processInfo.systemUptime }) {
        self.runtimeSend = sendToRuntime; self.runtimePoll = pollRuntime; self.runtimeClear = clearRuntime; self.clock = clock
    }
    /// Shared host path also permits an injected transport for protocol verification. `quick`: as hostLocal's.
    /// `screen`: this phone hosts as the game's screen for that sport (phone casting; golf or bowling), as `hostLocal(screen:)` does.
    /// `nearby`: the injected link stands for the nearby (Bonjour) transport, so the lobby plays by nearby rules (tests).
    /// `doubles`: a tennis doubles quick match (12-05), as `quickMatch(.tennis, doubles: true)` makes one.
    func host(using connection: any MultiplayerTransport, sharedPhone: Bool = false, quick: MultiplayerSport? = nil, screen: MultiplayerSport? = nil, nearby: Bool = false, doubles: Bool = false) throws {
        guard transport == nil, !searching else { throw MultiplayerError.invalidOperation("Leave the current lobby first.") }
        if let screen, !MultiplayerLobby.castSports.contains(screen) { throw MultiplayerError.invalidOperation("Tennis needs a TV or Mac.") }
        injectedNearby = nearby; sharedPhoneHost = sharedPhone; quickSport = screen == nil ? quick : nil; castScreenSport = screen
        quickDoubles = doubles && quickSport == .tennis; bind(connection); createLobby(owner: localID)
    }
    func connect(using connection: any MultiplayerTransport, quick: MultiplayerSport? = nil, nearby: Bool = false, doubles: Bool = false) throws {
        guard transport == nil, !searching else { throw MultiplayerError.invalidOperation("Leave the current lobby first.") }
        injectedNearby = nearby; quickSport = quick; quickDoubles = doubles && quick == .tennis; bind(connection)
    }
    /// Register invitation/lifecycle listeners without presenting authentication or matchmaking UI.
    func prepare() {
        guard !prepared, !ProcessInfo.processInfo.arguments.contains("--lobby-mock") else { return }; prepared = true
        _ = ensureGameCenter()
        NotificationCenter.default.addObserver(forName: UIApplication.didEnterBackgroundNotification, object: nil, queue: .main) { [weak self] _ in Task { @MainActor in self?.setForeground(false) } }
        NotificationCenter.default.addObserver(forName: UIApplication.didBecomeActiveNotification, object: nil, queue: .main) { [weak self] _ in
            // (back in the app: a party match that died in the background meets again now, and a friend who tapped Join while this
            // phone was away is brought in now, not at the next poll)
            Task { @MainActor in self?.setForeground(true); self?.gameCenter?.appBecameActive(); await self?.gameCenter?.refreshInvitations() }
        }
    }
    func createOnlineLobby() throws {
        guard transport == nil, !searching else { throw MultiplayerError.invalidOperation("Already in a lobby.") }
        local?.disconnect(); local = nil; discoveredLobbies = []
        let gc=ensureGameCenter()
        guard GKLocalPlayer.local.isAuthenticated else { throw MultiplayerError.unavailable("Sign in to Game Center first.") }
        bind(gc); createLobby(owner: localID)
    }
    func setIdentity(name: String, female: Bool = false, left: Bool = false, loadout: MultiplayerLoadout? = nil) {
        guard loadout?.valid() ?? true else { return }
        self.name = String(name.prefix(40)); self.female = female; self.left = left; self.loadout = loadout
        if lobby?.phase == .lobby { try? updateLook(loadout, name: self.name, female: female, left: left) }
        else if lobby == nil, transport != nil { try? broadcast("hello", payload: json(identity())) }
    }
    /// This phone gained or lost a TV or Mac. Tennis needs one on at least one of its two players' phones, and the lobby shows who has it.
    func setScreen(_ connected: Bool) {
        guard connected != hasScreen else { return }
        hasScreen = connected
        if lobby != nil { try? sendControl("display", payload: connected ? "true" : "false") }
        else if transport != nil { try? broadcast("hello", payload: json(identity())) }
    }
    /// Phone casting over a party (local or Game Center, mobile data included): the leader's phone becomes the game's screen (no seat,
    /// plays no one) or a player again. Golf and bowling only; between games.
    func setCastScreen(_ on: Bool) throws {
        try requireOwnerIdle()
        guard var state = lobby, let i = state.participants.firstIndex(where: { $0.id == localID }) else { return }
        if on, !MultiplayerLobby.castSports.contains(state.sport) { throw MultiplayerError.invalidOperation("Tennis needs a TV or Mac, not a phone screen.") }
        guard state.participants[i].isCastScreen != on else { return }
        if on { state.participants.removeAll { $0.controllerID == localID } }   // (pass-the-phone guests ride on a player's phone, not the screen)
        state.participants[i].castScreen = on ? true : nil
        state.configure(sport: state.sport, venue: state.venue)
        state.readyCheck = nil
        castScreenSport = on ? state.sport : nil
        lobby = state; publishLobby()
    }
    // MARK: Two phones (11-25, Adnan: "make sure theres a selection process in which phone is the controller vs screen. whoever initiates
    // the game gets to choose. then there should be a button that lets them reset this and go back to normal")

    /// A screen move this phone was told about: become the screen yourself, or follow the phone that will be (join its screen game).
    enum ScreenMove: Equatable { case become(MultiplayerSport), follow(name: String, sport: MultiplayerSport) }
    /// Set when the host moves the screen (HubSession acts on it, then clears it).
    var screenMove: ScreenMove?
    /// A player asked the screen phone to end two-phone mode, or to start (the host acts on these through HubSession).
    var endCastRequested = false
    var startCastRequested = false
    /// Host: a friend's phone becomes the screen. Only the host's phone can be a screen (it runs the game), so that phone hosts a
    /// screen game of its own and every phone here, this one too, joins it as a controller.
    func moveScreen(to id: String) throws {
        guard isOwner, let state = lobby, state.phase == .lobby, MultiplayerLobby.castSports.contains(state.sport),
              let target = state.participants.first(where: { $0.id == id && !$0.isGuest && $0.connected && $0.id != localID }) else {
            throw MultiplayerError.invalidOperation("Pick a friend's phone in this game, between games (golf or bowling).")
        }
        try broadcast("screenMove", payload: id)
        screenMove = .follow(name: target.name, sport: state.sport)
    }
    /// A player's "Back to normal": the screen phone ends two-phone mode (everyone back to the menu). On the screen itself: ends it.
    func requestEndCast() throws {
        if isOwner { endCastRequested = true } else { try sendControl("endCast") }
    }
    /// The player who set two-phone mode up starts the game from their own phone (the screen phone may be across the room).
    func requestCastStart() throws {
        if isOwner { startCastRequested = true } else { try sendControl("startCast") }
    }

    /// The host explicitly confirms that both people can see the same TV.
    func setSharedScreen(_ shared: Bool) throws {
        try requireOwnerIdle()
        lobby?.sharedScreen = shared; lobby?.revision += 1; publishLobby()
    }
    var startCountdown: Int? {
        guard lobby?.sport == .tennis, lobby?.phase == .playing, scheduledRunAt > networkTime,
              scheduledRunAt - networkTime <= 3 else { return nil }
        return max(1, Int(ceil(scheduledRunAt - networkTime)))
    }
    /// The phone with the TV tells the lobby how late its picture is, so the other player's swings are judged against the same picture.
    func setScreenDelay(_ seconds: Double) {
        guard lobby != nil, seconds.isFinite else { return }
        try? sendControl("screenDelay", payload: String(seconds))
    }
    func updateLook(_ look: MultiplayerLoadout?, name: String? = nil, female: Bool? = nil, left: Bool? = nil) throws {
        guard lobby?.phase == .lobby, look?.valid() ?? true else { throw MultiplayerError.invalidOperation("Change clothes between matches.") }
        let update = MultiplayerLookUpdate(participantID: localID, name: name, female: female, left: left, loadout: look)
        try sendControl("look", payload: json(update))
        self.loadout = look
        if let name { self.name = String(name.prefix(40)) }; if let female { self.female = female }; if let left { self.left = left }
    }
    /// Local response is immediate; the owner confirms the timestamp and rebroadcasts the same event id.
    func playEmote(_ id: String) throws {
        guard lobby?.phase == .lobby, MultiplayerEmote.ids.contains(id) else { throw MultiplayerError.invalidOperation("Emotes are available in the lobby.") }
        guard emoteCooldown == 0 else { throw MultiplayerError.invalidOperation("Wait a moment before the next emote.") }
        let event = MultiplayerEmote(participantID: localID, emoteID: id, startedAt: networkTime, eventID: UUID().uuidString)
        try sendControl("emote", payload: json(event))
        if !isOwner { emotes[localID] = event }
        localEmoteAt = now
    }
    func authenticate(present: @escaping (UIViewController) -> Void) async throws {
        let gc = ensureGameCenter(); try await gc.authenticate(present: present)
    }
    private func ensureGameCenter() -> GameCenterTransport {
        if let gameCenter { return gameCenter }
        let gc = GameCenterTransport(); gameCenter = gc
        return wire(gc)
    }
    #if DEBUG
    /// Tests: this service's Game Center transport (two phones in one process), wired as the app wires its own.
    func debugUseGameCenter(_ gc: GameCenterTransport) { gameCenter = gc; _ = wire(gc) }
    /// Tests: every leave() that had something to leave, with its reason.
    @ObservationIgnored private(set) var debugLeaves: [String] = []
    #endif
    private func wire(_ gc: GameCenterTransport) -> GameCenterTransport {
        gc.onInvitations = { ClubHub.shared.gameCenterInvitations($0) }
        gc.onInvitationSent = { ClubHub.shared.gameCenterInvitationSent(to: $0, match: $1, players: $2) }
        gc.onInvitationOpened = { ClubHub.shared.accept($0) }
        gc.onOutgoing = { ClubHub.shared.gameCenterOutgoing(to: $0, $1) }
        gc.onSharePlayInvited = { ClubHub.shared.say("\($0) from your call is invited. They tap Join to come in.") }
        gc.onJoinStage = { ClubHub.shared.gameCenterJoinStage($0) }
        gc.joinAvailable = { ClubHub.shared.canJoinNow }
        gc.onJoinHeld = { ClubHub.shared.leaveGameToJoin($0) }
        // A friend tapped Join: bring them in when this phone is in the Plaza. Never while this phone is a guest in another party
        // (its own invitations are void then); later while it is joining someone, searching, in another kind of lobby or a match.
        gc.hostAvailable = { [weak self, weak gc] in
            guard let self, let gc else { return nil }
            if self.transport === gc && self.isParty && !self.isOwner { return nil }
            if gc.joining || self.searching || ClubHub.shared.cloud.knocking != nil { return false }
            if self.transport != nil && !(self.transport === gc && self.isParty) { return false }
            return ClubHub.shared.canJoinNow
        }
        gc.inConnectedParty = { [weak self] in self?.inConnectedParty ?? false }
        gc.partyInLobby = { [weak self, weak gc] in
            guard let self, let gc else { return false }
            return self.transport === gc && (self.nativeParty || gc.quickLinked) && self.lobby != nil
        }
        // the leader never came back (gone longer than a party waits): back to the Plaza on this phone's own
        gc.onPartyLost = { [weak self, weak gc] name in
            guard let self else { return }
            let quick = gc?.quickLinked == true || !self.nativeParty
            let text = quick ? "\(name) didn't come back, so the match ended." : "Lost the connection to \(name)'s party."
            self.leave(quick ? "the quick match's other phone never came back" : "\(name)'s party never came back")
            self.lastError = text; ClubHub.shared.say(text)
        }
        gc.onLinkNotice = { ClubHub.shared.say($0) }
        gc.invitationAllowed = { gameID, teamID in
            !ClubHub.shared.blocked.contains(gameID) && !ClubHub.shared.blocked.contains(teamID)
            && !PartySafety.shared.isBlocked(gameID) && !PartySafety.shared.isBlocked(teamID)
        }
        gc.onConnected = { [weak self, weak gc] in if let gc { self?.nativeParty = false; self?.bind(gc) } }
        // Going into a friend's party: the one you go into wins over the one you are in. Not for a join nobody tapped (a rejoin, a
        // resumed or crossed join): that one never leaves a party with friends connected (it used to, every time: cause 1, 10-26).
        gc.canAcceptParty = { [weak self] automatic in
            guard let self, !SportsSession.shared.active else { return false }
            if automatic && self.inConnectedParty { return false }
            if self.transport != nil || self.searching { self.cancelSearch(); self.leave("going into a friend's party\(automatic ? " (automatic)" : "")") }
            return true
        }
        gc.onAuthenticationController = { ClubSignIn.offer($0) }
        gc.onError = { [weak self] error in self?.lastError = error.localizedDescription; ClubHub.shared.say(error.localizedDescription) }
        gc.onAuthenticationChanged = { ClubSignIn.authenticationFinished(); Task { @MainActor in await ClubHub.shared.refresh() } }
        gc.onPartyConnected = { [weak self, weak gc] host in
            guard let self, let gc else { return }
            // The same party back after its match was lost (the background, Wi-Fi, Apple's error 4): the lobby, the Plaza and a match in
            // progress carry on; hellos and the lobby go round again.
            if self.transport === gc, self.nativeParty, let lobby = self.lobby, lobby.ownerID == host {
                SportsDiagnostics.write("multiplayer: party back together (\(lobby.participants.count) in the lobby, \(lobby.phase.rawValue))")
                self.bind(gc); return
            }
            // A quick match back after Apple ended it (2026-11-19): the same lobby and match go on; it never becomes a friends' party.
            if self.transport === gc, gc.quickLinked {
                SportsDiagnostics.write("multiplayer: quick match back together (\(self.lobby.map { "\($0.participants.count) in the lobby, \($0.phase.rawValue)" } ?? "no lobby yet"))")
                self.bind(gc); return
            }
            if self.transport !== gc { self.leave("party match connected over Game Center, another lobby goes") }
            self.nativeParty = true; self.quickSport = nil; self.expectingHost = host
            self.bind(gc)
            // The host keeps the party it leads: binding has just sent that lobby to the friend, and a second, new lobby made here was
            // refused by the friend's phone (another lobby id), so it never got the party, Plaza or Ready (10-27 harness: every party
            // that dropped and formed again).
            if host == self.localID, !(self.lobby.map { $0.ownerID == host && $0.phase == .lobby } ?? false) { self.createLobby(owner: host) }
            if let joined = self.onJoinedParty { joined(host) } else { HubSession.shared.joinedParty(host: host) }
            ClubHub.shared.hubOpen = false
        }
        return gc
    }
    func acceptGameCenterInvitation(_ invite: HubInvite) async throws {
        guard !SportsSession.shared.active else { throw MultiplayerError.invalidOperation("Return to the Plaza to join your friend.") }
        let gc = ensureGameCenter()
        // (opened from the invite's notification: Game Center may still be signing in)
        try await gc.untilSignedIn()
        TennisMenu.shared.online.identity(TennisMenu.shared)
        setScreen(SportsSession.shared.hasPlayScreen)
        Analytics.track("invite_accepted", ["via": "gamecenter"])
        try await gc.acceptStoredInvitation(invite)
    }
    /// In a lobby with other phones connected now: an automatic join never takes this phone out of it.
    var inConnectedParty: Bool { lobby != nil && !(transport?.peers.isEmpty ?? true) }
    func declineGameCenterInvitation(_ invite: String) { ensureGameCenter().declineStoredInvitation(invite) }
    func cancelGameCenterJoin() { gameCenter?.cancelJoin() }
    /// Everyone on this phone's FaceTime call can join the party (SharePlay); stops when the party is left.
    func startSharePlay() throws {
        let gc = ensureGameCenter()
        if transport != nil && !(transport === gc && isParty && isOwner) { throw MultiplayerError.invalidOperation("Only the party leader can invite people.") }
        gc.startSharePlay()
    }
    var sharePlayOn: Bool { gameCenter?.sharing ?? false }

    // MARK: CloudKit drop-in and codes (ClubCloud): the same private Game Center match, met through a knock instead of an invite
    /// This phone's party for someone knocking: its group, its size with them in, and capacity. Nil while it is a guest elsewhere or
    /// in a quick match or nearby lobby.
    func cloudHostParty() -> (group: UInt32, size: Int, capacity: Int)? {
        guard GKLocalPlayer.local.isAuthenticated else { return nil }
        let gc = ensureGameCenter()
        if transport != nil && !(transport === gc && isParty && isOwner) { return nil }
        if gc.joining { return nil }   // (going into someone else's party: none of its own to offer)
        return (gc.hostGroup(), gc.peers.count + 2, gc.capacity)
    }
    /// Host: someone who knocked can be let in now (not joining anyone, in the Plaza).
    var canLetIn: Bool {
        guard let gc = gameCenter, !gc.joining else { return false }
        return gc.hostAvailable?() == true
    }
    /// Joiner: a knock on `host`'s party starts (it stops a Join from an invitation). Nil: not now.
    func beginKnock(host: String, onCancel: @escaping () -> Void) -> Int? { ensureGameCenter().beginKnockJoin(host: host, onCancel: onCancel) }
    func endKnock(_ token: Int) { gameCenter?.endKnock(token) }
    func letIn(_ gameID: String, group: UInt32, players: Int) async throws {
        let gc = ensureGameCenter()
        if transport === gc { try? broadcast("partyAdmission", payload: gameID) }
        try await gc.letIn(gameID, group: group, players: players)
    }
    func joinGroup(host: String, group: UInt32, players: Int) async throws {
        guard !SportsSession.shared.active else { throw MultiplayerError.invalidOperation("Return to the Plaza to join your friend.") }
        TennisMenu.shared.online.identity(TennisMenu.shared)
        setScreen(SportsSession.shared.hasPlayScreen)
        forgetParty()
        let gc = ensureGameCenter()
        if transport != nil || searching { cancelSearch(); leave() }   // (one party at a time: the one you are going into wins)
        try await gc.joinGroup(host: host, group: group, players: players)
    }
    func cancelGameCenterInvite(_ player: GKPlayer) { gameCenter?.cancelInvite(player.gamePlayerID) }
    /// Invite friends (11-30): Game Center's own invite screen over whatever is on top (friends, contacts, any phone number, through
    /// Messages). Its match becomes this phone's party; a party already connected invites into its own match. Mid-game too (12-01): a
    /// friend who comes in during a party's game is added to it (the leader's lobby sends them the running match), and one invited
    /// during a solo game is in the party when it ends.
    func presentGameCenterInvites(message: String) throws {
        let gc = ensureGameCenter()
        if transport != nil && transport !== gc { throw MultiplayerError.invalidOperation("Leave your current party before starting a Game Center party.") }
        if transport === gc && !isParty { throw MultiplayerError.invalidOperation("Leave quick match before inviting friends.") }
        if transport === gc && !isOwner { throw MultiplayerError.invalidOperation("The party host can invite more friends.") }
        guard let top = GameKitFriendsSource.topViewController() else { throw MultiplayerError.unavailable("There is nothing to show Game Center on right now.") }
        Analytics.track("invite_sent", ["via": "gamecenter_screen"])
        try gc.presentInviteScreen(on: top, message: message)
    }
    func refreshGameCenterInvitations() async { await ensureGameCenter().refreshInvitations() }
    func inviteGameCenterFriend(_ player: GKPlayer) async throws {
        let gc = ensureGameCenter()
        if transport != nil && transport !== gc { throw MultiplayerError.invalidOperation("Leave your current party before starting a Game Center party.") }
        if transport === gc && !isParty { throw MultiplayerError.invalidOperation("Leave quick match before inviting a friend.") }
        if transport === gc && !isOwner { throw MultiplayerError.invalidOperation("The party host can invite more friends.") }
        if transport === gc { try broadcast("partyAdmission", payload: player.gamePlayerID) }
        Analytics.track("invite_sent", ["via": "gamecenter"])
        try await gc.invite(player)
    }
    // MARK: friends' parties (the Club Hub relay: invites from the Friends list, no Game Center screen at any step)

    /// Host a friends' party over this relay room (made by the first invite). Any other lobby is left first.
    func hostParty(over connection: any MultiplayerTransport) throws {
        if transport != nil || searching { cancelSearch(); leave() }
        local?.disconnect(); local = nil; discoveredLobbies = []
        bind(connection); createLobby(owner: localID)
    }
    /// Join a friend's party over this relay room (an invite accepted with one tap). Waits up to 10 s for the host's lobby, and
    /// leaves again if it is not the invited host's.
    func joinParty(over connection: any MultiplayerTransport, host: String) async throws {
        if transport != nil || searching { cancelSearch(); leave() }
        local?.disconnect(); local = nil; discoveredLobbies = []
        expectingHost = host
        defer { if transport === connection { expectingHost = nil } }
        bind(connection)
        let deadline = now + 10
        while now < deadline, lobby == nil, transport === connection {
            if let relay = connection as? HubRoomTransport, relay.entered == false { break }
            try await Task.sleep(for: .milliseconds(50))
        }
        guard transport === connection else { throw CancellationError() }
        guard lobby?.ownerID == host else {
            let why = (connection as? HubRoomTransport)?.refusal
            leave(); throw MultiplayerError.unavailable(why ?? "Could not reach your friend's party. Ask them to invite you again.")
        }
    }
    /// Quick play's table size for golf and bowling: the search takes anyone it finds up to this many, and bots fill the rest (12-02).
    /// Golf fills all eight places (everyone plays each hole at once, so a full table is no longer to wait through); bowling, still
    /// bowled in turn, fills to four.
    static let quickPlayers = 4
    static func quickTable(_ sport: MultiplayerSport) -> Int { sport == .golf ? PartyLimits.maxPlayers : quickPlayers }
    /// Quick play golf online (and quick play's table of bots): every golfer plays each hole at the same time (Unity's
    /// NetworkGolfState.together). Kept through rematches; gone when the lobby is left.
    @ObservationIgnored private(set) var playTogether = false
    /// Quick play online (golf, bowling): until then, the lobby's owner keeps the match open to everyone else searching (Game Center
    /// adds them to it), so the people searching at the same time play together; then bots take the places left and it starts.
    @ObservationIgnored private(set) var quickGatherUntil: Double?
    @ObservationIgnored private var gatherRunning = false
    /// Seconds left before quick play stops looking for more people and starts (nil: not gathering).
    var quickGatherSecondsLeft: Double? { quickGatherUntil.map { max(0, $0 - now) } }
    private var gathering: Bool {
        guard let until = quickGatherUntil, now < until, let lobby else { return false }
        // (the sport's table: eight for golf and bowling, four for tennis doubles)
        return lobby.participants.filter { $0.seat >= 0 && !$0.isBot }.count < min(PartyLimits.maxPlayers, lobby.capacity)
    }
    /// How long quick play looks for other people before it plays with whoever it found, or with bots alone.
    /// (12-07: 10 s, was 20. Players on the App Store gave up after about 14 s, almost always before the bots came.)
    static var quickSearchSeconds: Double = 10
    /// 12-07: tennis singles quick play from the hub (`cpuFallback`) looks this long, then the caller plays a CPU opponent on this
    /// phone, as doubles does. Before, singles searched until the player gave up (one waited 236 s).
    static var quickSinglesSearchSeconds: Double = 20
    /// The size quick play is filling to (golf and bowling), while it searches and in its lobby until the match starts.
    @ObservationIgnored private(set) var quickBotTarget: Int?
    /// 12-05 (Adnan: "online prioritizes finding real ppl before auto filling"): tennis doubles quick play, two a side. It looks for
    /// people for `quickDoublesSearchSeconds` (the time zone band first, then the country). Once anyone is found the match stays open
    /// to more for the rest of that window, and for at least `quickDoublesGatherSeconds`; only then do CPU partners take the seats
    /// left (Unity plays them: a team of one swings for its CPU partner). Nobody at all: the caller plays doubles against CPUs offline.
    @ObservationIgnored private(set) var quickDoubles = false
    static var quickDoublesSearchSeconds: Double = 45
    static var quickDoublesGatherSeconds: Double = 15
    /// When the search for people gives up (doubles: then CPUs play), for the panel's countdown. Nil: not searching on a clock.
    @ObservationIgnored private(set) var quickSearchUntil: Double?
    var quickSearchSecondsLeft: Double? { quickSearchUntil.map { max(0, $0 - now) } }
    /// `cpuFallback` (12-07, tennis singles): search on a clock and throw `nobodyFound` when nobody came, so the caller plays a CPU.
    func quickMatch(_ sport: MultiplayerSport, golfPlayers: Int? = nil, doubles: Bool = false, cpuFallback: Bool = false) async throws {
        let doubles = doubles && sport == .tennis
        let singlesCPU = cpuFallback && sport == .tennis && !doubles
        let golfPlayers = golfPlayers ?? Self.quickTable(sport)
        guard transport == nil, !searching else { throw MultiplayerError.invalidOperation("Leave the current lobby first.") }
        guard gameCenter?.joining != true else { throw MultiplayerError.invalidOperation("Finish joining your friend first.") }
        guard sport != .tennis || hasScreen else {
            throw MultiplayerError.unavailable("Connect a screen before searching for an online tennis opponent. Sharing a screen? Choose Play vs Friends.")
        }
        searching = true; quickSport = sport; quickDoubles = doubles
        Analytics.track("quick_match_search", ["sport": sport.rawValue, "players": String(golfPlayers), "doubles": String(doubles)])
        searchGeneration += 1; let operation = searchGeneration
        defer { if operation == searchGeneration { searching = false; quickSearchUntil = nil } }
        let began = now
        let bots = MultiplayerLobby.botSports.contains(sport)
        // (golf and bowling fill with bots, tennis doubles with CPU partners: both search on a clock; tennis singles until found)
        let fills = bots || doubles || singlesCPU
        let searchSeconds = doubles ? Self.quickDoublesSearchSeconds : singlesCPU ? Self.quickSinglesSearchSeconds : Self.quickSearchSeconds
        quickBotTarget = bots ? min(PartyLimits.maxPlayers, max(2, golfPlayers)) : nil
        quickSearchUntil = fills ? began + searchSeconds : nil
        do {
            while true {
                // (the search takes up to eight people whatever the table size: everyone searching at once plays together)
                // golf and bowling: what is left of the search window (a match turned down for its delay searched part of it)
                let window = max(4, searchSeconds - max(0, now - began))
                try await ensureGameCenter().quickMatch(sport: sport, count: bots ? PartyLimits.maxPlayers : doubles ? 4 : golfPlayers, flexible: fills ? window : nil, doubles: doubles)
                // 12-02: a stranger's match is played only on a bearable connection (QuickDelayGate); the owner waits for its guests'
                if try await connectionBearable(sport, operation: operation) { break }
                Analytics.track("quick_match_too_slow", ["sport": sport.rawValue, "seconds": String(Int(now - began))])
                try await Task.sleep(for: .seconds(QuickDelayGate.retryPause))
                guard operation == searchGeneration else { throw CancellationError() }
                if fills, now - began >= searchSeconds { throw MultiplayerError.nobodyFound }   // (bots / CPUs below)
            }
            Analytics.track("quick_match_found", ["sport": sport.rawValue, "seconds": String(Int(now - began)), "doubles": String(doubles)])
            // found someone: the match stays open to anyone else still searching until the search window is up (update: gather)
            if bots { quickGatherUntil = max(began + Self.quickSearchSeconds, now + 3); playTogether = sport == .golf }
            // doubles: real people first: open for more until the window is up, and never less than quickDoublesGatherSeconds
            if doubles { quickGatherUntil = max(began + searchSeconds, now + Self.quickDoublesGatherSeconds) }
        }
        catch MultiplayerError.nobodyFound where bots && operation == searchGeneration {
            // nobody else is playing right now: a table of bots on this phone (no network), so the player never waits for nothing
            Analytics.track("quick_match_bots", ["sport": sport.rawValue, "seconds": String(Int(now - began))])
            searching = false
            try playWithBots(sport, players: quickBotTarget ?? Self.quickPlayers)
        }
        catch MultiplayerError.nobodyFound where doubles && operation == searchGeneration {
            // nobody searching doubles right now: the caller (HubSession) plays doubles against CPUs on this phone
            Analytics.track("quick_match_cpu_doubles", ["seconds": String(Int(now - began))])
            searching = false; quickSport = nil; quickDoubles = false
            throw MultiplayerError.nobodyFound
        }
        catch MultiplayerError.nobodyFound where singlesCPU && operation == searchGeneration {
            // 12-07: nobody searching singles right now: the caller (HubSession) plays a CPU opponent on this phone
            Analytics.track("quick_match_cpu_singles", ["seconds": String(Int(now - began))])
            searching = false; quickSport = nil
            throw MultiplayerError.nobodyFound
        }
        catch {
            var props = ["sport": sport.rawValue, "seconds": String(Int(now - began)), "cancelled": String(error is CancellationError)]
            // 12-07: Game Center's own error behind "Couldn't find a match" (domain and code), so the cause can be read
            if let cause = gameCenter?.lastMatchmakingError { props["gc_error"] = cause }
            Analytics.track("quick_match_failed", props)
            // (12-07: a cancelled search is no error to show: players saw "Swift.CancellationError error 1")
            if operation == searchGeneration { quickSport = nil; quickDoubles = false; if !(error is CancellationError) { lastError = error.localizedDescription } }
            throw error
        }
    }
    // MARK: quick play's connection check (12-02, QuickDelayGate)

    /// Quick play is checking the connection to the players Game Center paired (the panel says so instead of "starting").
    private(set) var checkingConnection = false
    /// Players turned down for a slow link (their id → until when): never played with again for a while, whoever is the owner.
    @ObservationIgnored private var quickAvoid: [String: Double] = [:]
    /// Owner: guests of this quick match whose connection passed the check (the match starts only with them).
    @ObservationIgnored private var linkCleared: Set<String> = []
    /// Guest: the owner found this phone's connection too slow (its own check says so too, this is the owner's word).
    @ObservationIgnored private var toldTooSlow = false
    @ObservationIgnored private var aloneSince: Double?
    /// A quick play lobby over Game Center (strangers), before its match: the one kind of lobby whose delay is checked.
    var quickDelayChecked: Bool {
        quickSport != nil && !isNearby && transport != nil && transport === gameCenter && gameCenter?.quickLinked == true && lobby?.phase == .lobby
    }
    func avoiding(_ id: String) -> Bool { (quickAvoid[id] ?? 0) > now }
    /// After Game Center paired this phone: true once the link to the owner is bearable (the owner itself: at once). False: this phone
    /// left the match (too slow, or the owner said so) and the caller looks again.
    private func connectionBearable(_ sport: MultiplayerSport, operation: Int) async throws -> Bool {
        let began = now
        toldTooSlow = false; linkWindow = LinkWindow(); nextPing = 0; nextLinkReport = 0
        checkingConnection = true; defer { checkingConnection = false }
        while true {
            guard operation == searchGeneration else { throw CancellationError() }
            if let lobby, lobby.ownerID == localID { return true }   // the owner checks its guests (noteLink) and starts only with them
            if transport == nil { return false }                       // the match fell apart under us: look again
            let owner = lobby?.ownerID
            var verdict = QuickDelayGate.verdict(linkWindow, sport: sport)
            if toldTooSlow || owner.map(avoiding) == true { verdict = .tooSlow }
            if verdict == .measuring, now - began > QuickDelayGate.patience { verdict = .tooSlow }
            switch verdict {
            case .ok:
                SportsDiagnostics.write(String(format: "quick match: connection to the owner %.0f ms (jitter %.0f ms, loss %.0f%%), playing", linkWindow.medianRTT * 1000, linkWindow.jitter * 1000, linkWindow.lossPercent))
                return true
            case .tooSlow:
                SportsDiagnostics.write(String(format: "quick match: connection to the owner too slow for %@ (%.0f ms, jitter %.0f ms, loss %.0f%%%@), looking again",
                                               sport.rawValue, linkWindow.medianRTT * 1000, linkWindow.jitter * 1000, linkWindow.lossPercent, toldTooSlow ? ", the owner said so" : ""))
                if let owner { quickAvoid[owner] = now + QuickDelayGate.avoidSeconds }
                let keep = (quickSport, quickBotTarget, quickDoubles, quickSearchUntil)
                leave("quick match: connection too slow")
                // (leave ends any search; this one goes on: same search, same table)
                (quickSport, quickBotTarget, quickDoubles, quickSearchUntil) = keep; searchGeneration = operation; searching = true
                return false
            case .measuring:
                try await Task.sleep(for: .milliseconds(100))
            }
        }
    }
    /// Owner of a quick match: every remote player seated has passed the connection check (bots and this phone need none).
    private var quickLinksCleared: Bool {
        guard quickDelayChecked, let lobby else { return true }
        return lobby.participants.filter { $0.seat >= 0 && !$0.isBot && !$0.isGuest && $0.id != localID }.allSatisfy { linkCleared.contains($0.id) }
    }
    /// Owner: a guest's connection report while a quick match gathers (and in any lobby, for the round trip the lobby shows).
    private func noteLobbyLink(from peer: String, report: String) {
        guard let state = lobby, state.phase == .lobby, let i = state.participants.firstIndex(where: { $0.id == peer }),
              let r = LinkWindow.parseFull(report: report) else { return }
        if r.grade != .unknown {
            let ms = Int((r.rtt * 1000).rounded())
            if let old = state.participants[i].rttMs, abs(old - ms) < 15 {} else { lobby!.participants[i].rttMs = ms; lobby!.revision += 1; publishLobby() }
        }
        guard quickDelayChecked, let sport = quickSport, !linkCleared.contains(peer) else { return }
        switch QuickDelayGate.verdict(grade: r.grade, rtt: r.rtt, jitter: r.jitter, loss: r.loss, sport: sport) {
        case .ok: linkCleared.insert(peer); SportsDiagnostics.write("quick match: \(peer.suffix(6))'s connection passed (\(Int(r.rtt * 1000)) ms)"); advancePhase()
        case .tooSlow:
            // its own check leaves on the same numbers; this makes sure (and nobody plays it again for a while)
            quickAvoid[peer] = now + QuickDelayGate.avoidSeconds
            SportsDiagnostics.write("quick match: \(peer.suffix(6))'s connection too slow (\(Int(r.rtt * 1000)) ms), told to look again")
            try? transmit("tooSlow", to: [peer])
        case .measuring: break
        }
    }
    /// Owner of a quick match: a guest that has not passed the check long after it came in is told to look again (its report never
    /// arrived, or it never finished measuring); the match never starts with it.
    @ObservationIgnored private var uncheckedSince: [String: Double] = [:]
    @ObservationIgnored private var nextUncheckedNudge: Double = 0
    private func quickUncheckedTick() {
        guard isOwner, quickDelayChecked, let lobby else { uncheckedSince.removeAll(); return }
        let waiting = lobby.participants.filter { $0.seat >= 0 && !$0.isBot && !$0.isGuest && $0.id != localID && !linkCleared.contains($0.id) }.map(\.id)
        uncheckedSince = uncheckedSince.filter { waiting.contains($0.key) }
        for id in waiting where uncheckedSince[id] == nil { uncheckedSince[id] = now }
        guard now >= nextUncheckedNudge else { return }
        let late = uncheckedSince.filter { now - $0.value > QuickDelayGate.patience + 4 }.map(\.key)
        guard !late.isEmpty else { return }
        nextUncheckedNudge = now + 2
        SportsDiagnostics.write("quick match: \(late.count) player(s) never passed the connection check, told to look again")
        try? transmit("tooSlow", to: late)
    }
    /// Owner of a quick tennis match whose opponent left before it started (too slow, or gone): look for another at once.
    private func quickAloneTick() {
        quickUncheckedTick()
        guard isOwner, quickDelayChecked, quickSport == .tennis, !searching, let lobby, let transport else { aloneSince = nil; return }
        guard transport.peers.isEmpty, lobby.competitors.filter({ $0.id != localID }).isEmpty else { aloneSince = nil; return }
        if aloneSince == nil { aloneSince = now; return }
        guard now - aloneSince! > 1.5 else { return }
        aloneSince = nil
        SportsDiagnostics.write("quick match: the tennis opponent left before the start, looking again")
        let doubles = quickDoubles
        leave("quick match: the opponent left before the start")
        Task { @MainActor [weak self] in try? await self?.quickMatch(.tennis, doubles: doubles) }
    }

    func cancelSearch() { searchGeneration += 1; gameCenter?.cancelSearch(); searching = false; quickSearchUntil = nil; if transport == nil { quickSport = nil; quickBotTarget = nil; quickGatherUntil = nil; playTogether = false; quickDoubles = false } }
    /// `quick`: a lobby for that sport that readies itself and starts as soon as it can (two phones playing tennis in one room). Golf and
    /// bowling (LOCAL PLAY on the menu) ready themselves too, but wait for the host's START: more friends can still join.
    /// `screen`: phone casting (PLAN_PhoneCasting_GolfBowling.md): this phone is the screen for that sport (golf or bowling). It
    /// hosts with no seat; each phone that joins is a player, and the screen starts the game when its players are in.
    func hostLocal(name: String = "Friends", quick: MultiplayerSport? = nil, screen: MultiplayerSport? = nil) throws {
        guard transport == nil, !searching else { throw MultiplayerError.invalidOperation("Leave the current lobby first.") }
        if let screen, !MultiplayerLobby.castSports.contains(screen) { throw MultiplayerError.invalidOperation("Tennis needs a TV or Mac.") }
        local?.disconnect()
        let lan = LocalMultiplayerTransport(); local = lan; bind(lan)
        quickSport = screen == nil ? quick : nil; castScreenSport = screen
        do { try lan.host(name: name); createLobby(owner: localID) }
        catch { leave(); throw error }
    }
    /// `quiet`: the Plaza looking for nearby games in the background (the join banner). Its errors are not the player's business:
    /// only a refused Local Network permission is noted (and the browse stops).
    func browseLocal(quiet: Bool = false) {
        guard transport == nil else { return }
        let lan = local ?? LocalMultiplayerTransport(); local = lan
        lan.onError = { [weak self] error in
            guard let self else { return }
            if !quiet { self.localTransportError(error); return }
            self.noteLocalNetwork(error); if self.localNetworkDenied, self.transport == nil { self.local?.disconnect(); self.local = nil }
        }
        lan.onDiscovery = { [weak self] in self?.discoveredLobbies = $0; if !$0.isEmpty { self?.localNetworkAllowed() } }
        lan.onReady = { [weak self] in self?.localNetworkAllowed() }; lan.browse()
    }
    func stopBrowsing() { if transport == nil { local?.disconnect(); local = nil; discoveredLobbies = []; localNetworkDenied = false } }
    private func localTransportError(_ error: Error) { noteLocalNetwork(error); lastError = error.localizedDescription }
    /// Back from Settings (PermissionGate): forget the refusal, so the next look for phones asks the system again.
    func recheckLocalNetwork() { localNetworkDenied = false }
    /// 11-27 (first launch: "the other person's local play didn't work; after a reset it worked every time"): iOS reports -65570
    /// while its own Local Network prompt is still on screen, before the player has answered, and the browser or listener comes up
    /// on its own after Allow. That early report was taken as a refusal: the browse was torn down, hosting stopped and the
    /// "turn on Local Network" card showed. Now a refusal only counts once the app is active again (the prompt answered) and a
    /// moment has passed with no `.ready` and no lobbies found since. 0 = at once (tests).
    static var localNetworkGrace: TimeInterval = 2.5
    @ObservationIgnored private var localNetworkReadyAt = Date.distantPast
    private func localNetworkAllowed() { localNetworkReadyAt = Date(); localNetworkDenied = false }
    private func noteLocalNetwork(_ error: Error) {
        guard let e = error as? MultiplayerError, case .localNetworkDenied = e else { return }
        if Self.localNetworkGrace <= 0 { localNetworkDenied = true; return }
        let seen = Date(), grace = Self.localNetworkGrace
        Task { @MainActor [weak self] in
            var waited = 0.0
            while UIApplication.shared.applicationState != .active && waited < 180 { try? await Task.sleep(nanoseconds: 250_000_000); waited += 0.25 }
            try? await Task.sleep(nanoseconds: UInt64(grace * 1_000_000_000))
            guard let self, self.localNetworkReadyAt < seen else { return }
            SportsDiagnostics.write("nearby: Local Network refused (no answer after the prompt)")
            self.localNetworkDenied = true
        }
    }
    func swapSeat(_ incoming: String, with outgoing: String) throws {
        try requireOwnerIdle()
        guard var state = lobby, let seat = state.participants.first(where: { $0.id == outgoing })?.seat,
              seat >= 0, state.participants.contains(where: { $0.id == incoming && $0.seat == -1 }) else { throw MultiplayerError.invalidOperation("Choose a spectator and a playing seat.") }
        try state.assign(outgoing, seat: -1); try state.assign(incoming, seat: seat); lobby = state; publishLobby()
    }
    func requestReturnToLobby() throws {
        guard lobby?.phase == .results || lobby?.phase == .interrupted else { throw MultiplayerError.invalidOperation("The match must finish first.") }
        if isOwner { try returnToLobby() } else { try sendControl("return") }
    }
    /// Joining a tennis lobby readies you at once: there is nothing to choose, the host starts when both phones are in.
    func joinLocal(_ item: LocalMultiplayerTransport.DiscoveredLobby) throws {
        guard transport == nil, !searching else { throw MultiplayerError.invalidOperation("Leave the current lobby first.") }
        let lan = local ?? LocalMultiplayerTransport(); local = lan; bind(lan)
        // (a phone that is the screen: its players are ready as soon as they are in, and the screen starts the game)
        // (nearby golf and bowling too, LOCAL PLAY: the guest is ready as soon as it is in, and the host's TEE OFF / START begins)
        quickSport = MultiplayerSport(rawValue: item.sport) ?? .tennis
        do { try lan.join(item) } catch { leave(); throw error }
    }
    /// Online games (a quick match, or a friends' party over Game Center or the hub) are played to fixed rules, the same for every
    /// player: tennis is one set, golf is nine holes (a tie for the lowest card is settled by one random ball drop, one hit each,
    /// closest to the hole wins: Unity's NetworkGolfRound), bowling is ten frames. Nearby and pass-the-phone games, like solo play,
    /// keep every setting.
    static let onlineSets = 1, onlineGolfHoles = 9
    /// 12-04 (Adnan: "online play is only bo3 games"): online tennis is the best of 3 games (first to 2). With a player on a build from
    /// before (no `partyModesOK`, which would refuse a 2-game match) it stays first to 3 games, the shortest those builds know.
    static let onlineTennisGames = 2, olderBuildTennisGames = 3
    var playsOnlineRules: Bool { transport != nil && !isNearby }
    /// Brings the lobby to the online rules (nothing changes for a nearby lobby). Called wherever the lobby is set up or started, so
    /// the screens show the real rules and a settings change from an older phone cannot start a longer match.
    private func applyOnlineRules() {
        guard playsOnlineRules, let l = lobby else { return }
        if l.sport == .tennis, l.sets != Self.onlineSets { lobby?.sets = Self.onlineSets; lobby?.revision += 1 }
        if l.sport == .tennis {
            let games = l.competitors.isEmpty || l.canPlayPartyModes ? Self.onlineTennisGames : Self.olderBuildTennisGames
            if l.games != games { lobby?.games = games; lobby?.revision += 1 }
        }
        // (elimination golf is its own five holes: configure sets its venue through PartyModes.golfVenue)
        if l.sport == .golf, l.mode != PartyMode.eliminationGolf.rawValue {
            let course = MultiplayerLobby.currentGolfVenue(MultiplayerLobby.golfRoundParts(l.venue).course)
            let fixed = MultiplayerLobby.golfRound(MultiplayerLobby.golfVenues.contains(course) ? course : "cliffside", holes: Self.onlineGolfHoles, link: true)
            if fixed != l.venue { lobby?.venue = fixed; lobby?.revision += 1 }
        }
    }
    func configure(_ sport: MultiplayerSport, venue: String? = nil, sets: Int = 1, games: Int = 3) throws {
        try requireOwnerIdle()
        // golf: the course, played as long as this host last chose (its own holes, 9 or 18, linked on or round again)
        let session = SportsSession.shared
        let venue = sport == .golf ? MultiplayerLobby.golfRound(MultiplayerLobby.golfRoundParts(venue ?? "cliffside").course, holes: session.golfHoles, link: session.golfLinkCourses)
            : sport == .bowling ? (venue.flatMap { BowlingVenueChoice.resolve($0)?.rawValue } ?? session.bowlingVenue) : (venue ?? "resort")
        guard MultiplayerLobby.validVenue(venue, sport: sport), (1...3).contains(sets), [1,3,6].contains(games) else { throw MultiplayerError.invalidOperation("Invalid match settings.") }
        if lobby?.hasCastScreen == true, !MultiplayerLobby.castSports.contains(sport) { throw MultiplayerError.invalidOperation("Tennis needs a TV or Mac, not a phone screen.") }
        // (pass-the-phone guests are golf's; bots play golf and bowling)
        lobby?.participants.removeAll { $0.isBot ? !MultiplayerLobby.botSports.contains(sport) : $0.isGuest && sport != .golf }
        lobby?.configure(sport: sport, venue: venue)
        if let mode = lobby?.mode, PartyMode(rawValue: mode)?.sport != sport { lobby?.mode = nil }   // (12-04: a party mode is one sport's)
        if lobby?.mode == PartyMode.eliminationGolf.rawValue { lobby?.venue = PartyModes.golfVenue(venue) }
        lobby?.readyCheck = nil   // (another game: the leader presses Start again)
        for i in lobby!.participants.indices where lobby!.participants[i].isGuest { lobby!.participants[i].ready = true }
        lobby?.sets = sets; lobby?.games = games
        // golf has no round twists (10-27): said on the wire too, so a phone on an earlier build deals none either
        lobby?.twistsOff = sport == .golf ? true : nil
        applyOnlineRules()
        publishLobby()
    }
    /// Tennis singles or doubles (12-02): the leader's pick, kept until changed. Played as doubles only when everyone's build can.
    func setTennisDoubles(_ on: Bool) throws {
        try requireOwnerIdle()
        guard lobby?.sport == .tennis else { throw MultiplayerError.invalidOperation("Doubles is tennis only.") }
        lobby?.setDoubles(on)   // (12-03: four seats in doubles, two in singles)
        publishLobby()
    }
    /// Golf's round length: the course's own holes (0), 9 or 18, and whether a longer round goes on into the next courses or
    /// round the same course again; remembered for the next round like the twists. The seats and who is ready stay as they are.
    func setGolfRound(holes: Int, link: Bool) throws {
        try requireOwnerIdle()
        guard !playsOnlineRules else { throw MultiplayerError.invalidOperation("Online golf is always \(Self.onlineGolfHoles) holes.") }
        let session = SportsSession.shared
        session.golfHoles = holes; session.golfLinkCourses = link
        guard let l = lobby, l.sport == .golf else { return }
        lobby?.venue = MultiplayerLobby.golfRound(MultiplayerLobby.golfRoundParts(l.venue).course, holes: holes, link: link)
        lobby?.revision += 1; publishLobby()
    }
    func assignSeat(_ player: String, seat: Int) throws { try requireOwnerIdle(); try lobby?.assign(player, seat: seat); publishLobby() }
    /// Host of a friends' party: the competitors are exactly these players (in order, up to the sport's seats); everyone else
    /// watches from the menu. Being ready is the ready check's (`startPartyGame`), never a seat's: a player who loses their seat is
    /// no longer ready. Publishes only when something changed.
    func seatParty(_ ids: [String]) {
        guard isOwner, isParty, var state = lobby, state.phase == .lobby else { return }
        let want = Array(ids.prefix(state.capacity))
        var changed = false
        for i in state.participants.indices where !state.participants[i].isGuest {
            let seat = want.firstIndex(of: state.participants[i].id) ?? -1
            if state.participants[i].seat != seat { state.participants[i].seat = seat; changed = true }
            if seat < 0, state.participants[i].ready { state.participants[i].ready = false; changed = true }
        }
        let before = state.participants.map { "\($0.id)#\($0.seat)" }
        state.reseatGuests(); if state.participants.map({ "\($0.id)#\($0.seat)" }) != before { changed = true }
        guard changed else { return }
        state.queue.removeAll(); state.revision += 1; lobby = state; publishLobby()
    }
    /// Leader of a friends' party: play the game that is set up now (its sport, map and settings). Everyone connected takes a seat
    /// (up to the sport's seats, the leader first, then in the order they joined); the leader is ready, and each other player's phone
    /// asks them to tap Ready. The match starts when the last one does.
    func startPartyGame() throws {
        guard isParty, isOwner, var state = lobby, state.phase == .lobby else { throw MultiplayerError.invalidOperation("Only the party leader can start a game.") }
        let players = state.participants.filter { !$0.isGuest && $0.connected && !$0.isCastScreen }
        guard players.count >= state.minimumCompetitors else { throw MultiplayerError.invalidOperation("Invite a friend to play together.") }
        let order = (state.participants.contains { $0.id == localID && $0.isCastScreen } ? [] : [localID]) + players.map(\.id).filter { $0 != localID }
        let seats = Array(order.prefix(state.capacity))
        for i in state.participants.indices where !state.participants[i].isGuest {
            let seat = seats.firstIndex(of: state.participants[i].id) ?? -1
            state.participants[i].seat = seat
            state.participants[i].ready = state.participants[i].id == localID
        }
        // 12-05: a doubles queue with friends: the party on one side, the players it found on the other (nobody: a CPU team)
        state.cpuTeam = nil
        if let team = partyQueueTeam, state.sport == .tennis {
            state.seatTeams(team)
            for i in state.participants.indices where !state.participants[i].isGuest { state.participants[i].ready = state.participants[i].id == localID }
        }
        partyQueueTeam = nil
        state.reseatGuests()
        // Tennis is played on a TV: a game that could never begin is refused now, in words, instead of a ready check that never ends
        // (10-27 harness: the guest tapped Ready and nothing ever happened).
        guard state.hasScreenForSport else { throw MultiplayerError.invalidOperation(state.startReason) }
        state.queue.removeAll(); state.readyCheck = true; state.revision += 1; lobby = state; publishLobby()
        SportsDiagnostics.write("party game: \(state.sport.rawValue) \(state.venue), ready check for \(seats.count) players")
        advancePhase()
    }
    /// Leader: not this game after all (back to choosing). Nobody is ready any more.
    func cancelPartyGame() {
        guard isParty, isOwner, lobby?.phase == .lobby, lobby?.readyCheck == true else { return }
        lobby?.readyCheck = nil
        for i in lobby!.participants.indices where !lobby!.participants[i].isGuest { lobby!.participants[i].ready = false }
        lobby?.revision += 1; publishLobby()
    }
    /// A party game is waiting for its players to tap Ready.
    var partyReadyCheck: Bool { isParty && lobby?.phase == .lobby && lobby?.readyCheck == true }
    func setReady(_ ready: Bool) throws {
        if ready, onMatchRequested == nil, SportsSession.shared.active { throw MultiplayerError.invalidOperation("Finish the current sport session before becoming ready.") }
        try sendControl("ready", payload: ready ? "true" : "false")
    }
    func queueForNextMatch(_ queue: Bool = true) throws { try sendControl("queue", payload: queue ? "true" : "false") }
    func startMatch() throws {
        try requireOwnerIdle()
        guard onMatchRequested != nil || !SportsSession.shared.active else { throw MultiplayerError.invalidOperation("Finish the current sport session first.") }
        guard var lobby, lobby.canStart else { throw MultiplayerError.invalidOperation(lobby?.startReason ?? "Invite another player to play.") }
        // 12-04 party modes (PartyModes): played when every build can; the empty seats fill with bots to eight
        let mode = PartyModes.modeForMatch(lobby)
        if mode != nil, fillWithBots(to: PartyModes.players, publish: false) > 0, let filled = self.lobby { lobby = filled }
        presentationReadyAt.removeAll(); scheduledRunAt = 0; silent.removeAll(); silenceArmedAt = .infinity; stats = NetStats()
        awaitingCalibration.removeAll(); calibrationNoticed = false
        loadReports.removeAll()
        linkSteadySince.removeAll(); linkHeardAt.removeAll()
        assignViews()
        applyOnlineRules()
        if let fresh = self.lobby { lobby = fresh }   // (12-04: the match is played to the rules just applied: online tennis's games)
        let id = UUID().uuidString
        self.lobby?.matchID = id; self.lobby?.phase = .loading; self.lobby?.readyCheck = nil; emotes.removeAll()
        loadingStarted = now; loadingNeedsDecision = false; winnerSeat = -1; quickSport = nil; quickDoubles = false
        for i in self.lobby!.participants.indices { self.lobby!.participants[i].loaded = false; self.lobby!.participants[i].calibrated = false; self.lobby!.participants[i].setupStep = nil; self.lobby!.participants[i].linkOK = false; self.lobby!.participants[i].paused = nil }
        self.lobby?.revision += 1; publishLobby()
        let config = MultiplayerMatchConfiguration(lobbyID: lobby.id, matchID: id, hostID: localID, localID: "", sport: lobby.sport.rawValue, venue: lobby.venue, sets: lobby.sets, games: lobby.games, seed: Int.random(in: 1...Int(Int32.max)), participants: self.lobby!.participants, twistsOff: lobby.twistsOff,
                                                    together: playTogether && lobby.sport == .golf && !lobby.hasCastScreen ? true : nil,
                                                    doubles: lobby.playsDoubles || lobby.playsCpuTeam ? true : nil, mode: mode?.rawValue,
                                                    cpuTeam: lobby.playsCpuTeam ? true : nil)
        let payload = try json(config)
        try broadcast("launch", payload: payload); launch(payload)
    }
    func rematch() throws {
        guard isOwner, lobby?.phase == .results,
              (lobby?.competitors.filter(\.connected).count ?? 0) >= (lobby?.minimumCompetitors ?? 2) else {
            throw MultiplayerError.invalidOperation("The host can rematch after the result with at least two connected competitors.")
        }
        try returnToLobby(rotateSeats: false, rematching: true)
        for i in lobby!.participants.indices {
            lobby!.participants[i].ready = lobby!.participants[i].connected && lobby!.participants[i].seat >= 0
        }
        try startMatch()
    }
    /// Leave game (any phone, any moment of a match, its result too): this phone is back in the Plaza at once, and stays in its party.
    /// The leader runs the game, so the leader leaving ends it for everyone. A guest leaving is out of it: the game goes on while two
    /// still play, and otherwise ends with everyone back in the party (`playerLeft`). Not a party: the match and its lobby are left.
    func leaveGame() {
        // 12-01 (Adnan: "when someone joins locally, they should join the party, not just be in the game, so when you leave the game
        // they are still there, ex. rocket league"): phones in the same room are a group like a party: leaving the game (or its end)
        // keeps everyone together in the lobby for the next one.
        guard isParty || nearbyPhones else { leave("left the game"); return }
        guard let state = lobby, state.phase != .lobby else { if matchConfiguration != nil { stopRuntime() }; return }
        if isOwner { try? returnToLobby(rotateSeats: false); return }
        SportsDiagnostics.write("multiplayer: this phone leaves the game (\(state.phase.rawValue)); the party stays")
        leftMatch = state.matchID.isEmpty ? matchConfiguration?.matchID : state.matchID
        stopRuntime()
        try? sendControl("return"); nextLeaveRequest = now + 1
    }
    func returnToLobby(rotateSeats: Bool = true, rematching: Bool = false) throws {
        guard isOwner else { throw MultiplayerError.invalidOperation("Only the lobby owner can end the match.") }
        try broadcast("stop", payload: rematching ? "rematch" : ""); stopRuntime(retainDirection: rematching)
        lobby?.phase = .lobby; lobby?.matchID = ""; lobby?.readyCheck = nil
        lobby?.participants.removeAll { !$0.connected }
        let remaining = Set(lobby!.participants.map(\.id))
        lobby?.queue.removeAll { !remaining.contains($0) }
        if rotateSeats && lobby?.sport == .tennis { rotate() }
        // 12-01: a Nearby group plays its next game together: a friend who left the last one (Leave game) has a seat again
        if nearbyPhones, var state = lobby {
            for i in state.participants.indices where state.participants[i].seat < 0 && !state.participants[i].isCastScreen {
                if let free = (0..<state.capacity).first(where: { n in !state.participants.contains { $0.seat == n } }) { state.participants[i].seat = free }
            }
            lobby = state
        }
        for i in lobby!.participants.indices { lobby!.participants[i].ready = lobby!.participants[i].isGuest; lobby!.participants[i].loaded = false; lobby!.participants[i].calibrated = false; lobby!.participants[i].linkOK = false; lobby!.participants[i].view = nil; lobby!.participants[i].screenDelay = nil }
        awaitingCalibration.removeAll()
        lobby?.revision += 1; publishLobby()
    }
    func findMorePlayers() async throws {
        try requireOwnerIdle(); guard !searching, let gc = gameCenter, transport === gc else { throw MultiplayerError.invalidOperation("Public matching needs an idle online lobby.") }
        guard lobby!.participants.filter({ !$0.isBot }).count < PartyLimits.maxPlayers else { throw MultiplayerError.full }
        lobby?.publicAdmission = true; publishLobby(); searching = true
        searchGeneration += 1; let operation = searchGeneration
        defer { if operation == searchGeneration { searching = false; lobby?.publicAdmission = false; lobby?.revision += 1; publishLobby() } }
        try await gc.findMore(sport: lobby!.sport)
    }
    /// 12-04 party quick play: the party's owner fills the party's empty seats with players searching quick play for `sport` online, in
    /// the party's own Game Center match (the party stays one group; its members follow the owner as always). Searches for up to
    /// `quickSearchSeconds`; throws `nobodyFound` when nobody came. Additive: the party join/handshake is untouched unless this is called.
    ///
    /// 12-05 tennis: the party queues for doubles, its people on one side (seats 0 and 2) and players found online on the other
    /// (`seatTeams`). Real people first: it looks for `quickDoublesSearchSeconds`, and once one is found keeps looking for the fourth
    /// for at least `quickDoublesGatherSeconds` more; a seat still empty then is a CPU partner. With nobody found it does not throw: a
    /// party of two plays each other (a CPU partner each), a party of three plays two against one and a CPU, and `notice` says so.
    /// Returns what the party is told when it plays without anyone found (tennis doubles), else nil.
    @discardableResult func partyQuickMatch(_ sport: MultiplayerSport) async throws -> String? {
        try requireOwnerIdle()
        guard !searching, let gc = gameCenter, transport === gc, isParty else {
            throw MultiplayerError.invalidOperation("Party quick play needs an idle online party.")
        }
        if lobby?.sport != sport { try configure(sport) }
        let doubles = sport == .tennis
        let limit = doubles ? 4 : PartyLimits.maxPlayers
        let humans = { [weak self] in self?.lobby?.participants.filter { !$0.isBot && !$0.isGuest && !$0.isCastScreen && $0.connected }.count ?? 0 }
        let start = humans()
        // (who was here before the search: a friend leaving while a player comes in still counts as a player found)
        let before = Set(lobby?.participants.filter { !$0.isBot }.map(\.id) ?? [])
        guard start < limit else {
            throw doubles ? MultiplayerError.invalidOperation(Self.partyFillsDoubles) : MultiplayerError.full
        }
        var team: [String] = []
        if doubles {
            // every phone in the match needs its own TV (online tennis): said now, not after a search
            if let lobby, let missing = lobby.participants.first(where: { !$0.isGuest && !$0.isBot && $0.connected && !$0.hasScreen }) {
                throw MultiplayerError.invalidOperation("\(lobby.displayName(of: missing)) must connect a TV (AirPlay) to play tennis online")
            }
            team = [localID] + (lobby?.participants.filter { !$0.isGuest && !$0.isBot && $0.connected && $0.id != localID }.map(\.id) ?? [])
            lobby?.seatTeams(team, collapse: false)
        }
        lobby?.publicAdmission = true; publishLobby(); searching = true
        searchGeneration += 1; let operation = searchGeneration
        defer {
            if operation == searchGeneration { searching = false; lobby?.publicAdmission = false; lobby?.revision += 1; publishLobby() }
            // (cancelled: the party's lobby stops saying it takes players from the queue)
            else if !searching, isOwner, lobby?.publicAdmission == true { lobby?.publicAdmission = false; lobby?.revision += 1; publishLobby() }
        }
        Analytics.track("party_quick_match_search", ["sport": sport.rawValue, "party": String(start)])
        let window = doubles ? Self.quickDoublesSearchSeconds : Self.quickSearchSeconds
        partySearchDeadline = now + window; quickSearchUntil = partySearchDeadline
        // (doubles counts only the players found who are still here: one who came and went leaves the party's side to play itself)
        let foundSoFar = { [weak self] in self?.lobby?.participants.filter { !$0.isBot && !before.contains($0.id) && (!doubles || $0.connected) }.count ?? 0 }
        // (the deadline can move on: doubles keeps looking for the fourth for a while after the third comes in)
        let timer = Task { @MainActor [weak self, weak gc] in
            var extended = false
            while !Task.isCancelled, let self {
                // doubles: the first player found keeps the search open for the fourth a while longer (real people first)
                if doubles, !extended, foundSoFar() > 0 {
                    extended = true
                    self.partySearchDeadline = max(self.partySearchDeadline, self.now + Self.quickDoublesGatherSeconds)
                    self.quickSearchUntil = self.partySearchDeadline
                    SportsDiagnostics.write("party quick play: a player found for doubles, looking for the fourth until the window closes")
                }
                let left = self.partySearchDeadline - self.now
                if left <= 0 { gc?.cancelSearch(); return }
                try? await Task.sleep(for: .seconds(min(left, 0.5)))
            }
        }
        defer { timer.cancel(); quickSearchUntil = nil }
        while operation == searchGeneration, now < partySearchDeadline, humans() < limit {
            do { try await gc.partyFindMore(sport: sport, doubles: doubles) }
            catch MultiplayerError.full { break }
            catch is CancellationError { break }
            catch { if now >= partySearchDeadline || operation != searchGeneration { break }; try? await Task.sleep(for: .milliseconds(500)) }
        }
        guard operation == searchGeneration else { throw CancellationError() }
        let found = foundSoFar()
        Analytics.track("party_quick_match_done", ["sport": sport.rawValue, "found": String(found)])
        if doubles {
            // the party on one side, the players found on the other (startPartyGame keeps it); nobody found: seatTeams has the
            // party of two team up against a CPU team (12-05; a build before plays each other)
            lobby?.seatTeams(team); partyQueueTeam = team
            // (12-06: nobody found starts the game without a word about CPUs, like a match found online)
            return nil
        }
        if found <= 0 {
            // (the friends' phones hear it too: the party is still together, nothing started)
            try? broadcast("notice", payload: "Nobody else is playing right now. Your party is still together.")
            throw MultiplayerError.nobodyFound
        }
        return nil
    }
    /// A party of four already fills both doubles teams.
    static let partyFillsDoubles = "Your party fills both teams: play each other with Play vs Friends"
    /// Party quick play's deadline (it can move on: doubles keeps the search open for the fourth player).
    @ObservationIgnored private var partySearchDeadline: Double = 0
    /// 12-05: the party from its last doubles queue (leader first): its game seats them on one side (startPartyGame).
    @ObservationIgnored private(set) var partyQueueTeam: [String]?
    /// Quick play's gathering (owner): Game Center adds anyone searching for the sport to this match while the window is open; then the
    /// search stops, bots take the places left (they were already sitting in them, and made way for each person who came) and it starts.
    private func gatherTick() {
        guard let until = quickGatherUntil else { return }
        if now >= until || lobby?.phase != .lobby || quickSport == nil {
            quickGatherUntil = nil
            if gatherRunning { gatherRunning = false; gameCenter?.cancelSearch() }
            if let target = quickBotTarget, isOwner { fillWithBots(to: target) }
            advancePhase(); return
        }
        guard isOwner, !gatherRunning, gathering, let gc = gameCenter, transport === gc, let sport = quickSport else { return }
        gatherRunning = true
        Task { @MainActor [weak self] in
            // one addPlayers after another until the window closes (cancelled then) or the table is full of people
            while let self, self.gatherRunning, self.gathering {
                do { try await gc.findMore(sport: sport, limit: self.quickDoubles ? self.lobby?.capacity : nil) } catch { if case MultiplayerError.full = error { break }; try? await Task.sleep(for: .milliseconds(500)) }
            }
            self?.gatherRunning = false
        }
    }
    /// Tests: as if Game Center had paired this quick match a moment ago (the gathering window from now).
    func debugQuickGather(_ sport: MultiplayerSport, seconds: Double) { quickGatherUntil = now + seconds; quickBotTarget = Self.quickTable(sport); playTogether = sport == .golf }

    // MARK: bots (12-02: "we will need to fill lobbies")

    /// The names bots play under: plain first names, so a table reads like friends (the lobby still marks them as bots).
    static let botNames = ["Kai", "Nova", "Remy", "Juno", "Milo", "Zara", "Otto", "Luca", "Ivy", "Theo", "Rosa", "Finn", "Mae", "Arlo", "Skye", "Dex"]
    /// A computer player for this lobby: a guest of the owner's phone, ready, with a look of its own and a name nobody in the lobby has.
    private func makeBot(in state: MultiplayerLobby) -> MultiplayerParticipant {
        let taken = Set(state.participants.map { $0.name.lowercased() })
        let name = Self.botNames.shuffled().first { !taken.contains($0.lowercased()) } ?? "Guest \(state.bots.count + 1)"
        let shirt = ["F4A65A", "78C5E8", "C997DF", "8AD0AD", "F19DAB", "F5DD7C", "E86A5C", "5C8DE8"].randomElement()!
        let shorts = ["23344D", "F0E2CC", "425D4D", "2D2A32"].randomElement()!
        let skin = ["F2D0AF", "E3B48F", "D5A17C", "A8704E", "8A5A3E", "754B37"].randomElement()!
        let look = MultiplayerLoadout(skinHex: skin, colours: ["shirt": shirt, "shorts": shorts], emotes: EmoteCatalog.defaults, shirtHex: shirt, shortsHex: shorts)
        return MultiplayerParticipant(id: "bot-" + UUID().uuidString, name: name, ready: true, female: Bool.random(), invited: false, loadout: look,
                                      controllerID: state.ownerID, bot: true)
    }
    /// Owner, in the lobby: one more bot in the next free seat (golf and bowling).
    func addBot() throws {
        try requireOwnerIdle()
        guard let state = lobby, MultiplayerLobby.botSports.contains(state.sport) else { throw MultiplayerError.invalidOperation("Bots play golf and bowling.") }
        guard state.freeSeat != nil, state.participants.count < PartyLimits.maxParticipants else { throw MultiplayerError.full }
        try lobby?.add(makeBot(in: state)); publishLobby()
    }
    /// Owner, in the lobby: the last bot added leaves.
    func removeBot() throws {
        try requireOwnerIdle()
        guard let index = lobby?.participants.lastIndex(where: \.isBot) else { return }
        lobby?.participants.remove(at: index); lobby?.revision += 1; publishLobby()
    }
    /// Owner: bots into the free seats until `count` play (golf and bowling; never past the sport's seats). Returns how many came in.
    @discardableResult func fillWithBots(to count: Int, publish: Bool = true) -> Int {
        guard isOwner, var state = lobby, state.phase == .lobby, MultiplayerLobby.botSports.contains(state.sport) else { return 0 }
        var added = 0
        while state.participants.filter({ $0.seat >= 0 }).count < min(count, state.capacity), state.freeSeat != nil,
              state.participants.count < PartyLimits.maxParticipants, (try? state.add(makeBot(in: state))) != nil { added += 1 }
        guard added > 0 else { return 0 }
        lobby = state
        if publish { publishLobby() }
        SportsDiagnostics.write("bots: \(added) in (\(state.sport.rawValue), \(state.competitors.count) playing)")
        return added
    }
    /// Quick play found nobody: this phone and bots, on no network at all (like passing the phone), started at once.
    func playWithBots(_ sport: MultiplayerSport, players: Int? = nil) throws {
        guard MultiplayerLobby.botSports.contains(sport) else { throw MultiplayerError.invalidOperation("Bots play golf and bowling.") }
        let players = players ?? Self.quickTable(sport)
        if transport != nil { leave("playing with bots instead") }
        try host(using: SharedPhoneTransport(), sharedPhone: true)
        playTogether = sport == .golf
        try configure(sport)
        fillWithBots(to: players)
        quickBotTarget = nil
        try setReady(true)
        try startMatch()
    }

    // MARK: 12-04 party modes (PartyModes.swift) and tennis tournaments (TennisTournament.swift)

    /// Leader, in the lobby: the next game is this party mode (its sport set up for it), or nil for the usual game. Bots fill the
    /// empty seats to eight when it starts (startMatch).
    func setPartyMode(_ mode: PartyMode?) throws {
        try requireOwnerIdle()
        guard let mode else { if lobby?.mode != nil { lobby?.mode = nil; lobby?.revision += 1; publishLobby() }; return }
        if lobby?.hasCastScreen == true, !MultiplayerLobby.castSports.contains(mode.sport) { throw MultiplayerError.invalidOperation("That needs a TV.") }
        lobby?.mode = mode.rawValue
        try configure(mode.sport, venue: lobby?.sport == mode.sport ? lobby?.venue : nil)
    }
    /// This phone and seven bots, on no network at all (as quick play's bots table), started at once. `together`: golf's everyone-at-once
    /// play (as the bots table plays it); false: turns.
    func playPartyModeWithBots(_ mode: PartyMode, venue: String? = nil, together: Bool = true) throws {
        if transport != nil { leave("playing \(mode.title) with bots") }
        try host(using: SharedPhoneTransport(), sharedPhone: true)
        playTogether = mode == .eliminationGolf && together
        lobby?.mode = mode.rawValue
        try configure(mode.sport, venue: venue)
        fillWithBots(to: PartyModes.players)
        quickBotTarget = nil
        try setReady(true)
        try startMatch()
    }
    /// Every match result (the payload Unity sends), for listeners beside `onResult` (TennisTournamentPlay records its matches).
    @ObservationIgnored var resultListeners: [String: (String) -> Void] = [:]
    /// Leader of a tennis lobby: the tournament's next match is these two (everyone else watches); in a friends' party each then taps
    /// Ready, as for any party game.
    func seatTournamentMatch(_ a: String, _ b: String) throws {
        try requireOwnerIdle()
        guard var state = lobby, state.sport == .tennis, a != b,
              state.participants.contains(where: { $0.id == a && $0.connected && !$0.isGuest }),
              state.participants.contains(where: { $0.id == b && $0.connected && !$0.isGuest }) else {
            throw MultiplayerError.invalidOperation("Both players need to be in the lobby.")
        }
        if state.doubles == true { state.setDoubles(false) }
        for i in state.participants.indices where !state.participants[i].isGuest && !state.participants[i].isCastScreen {
            let id = state.participants[i].id
            state.participants[i].seat = id == a ? 0 : id == b ? 1 : -1
            state.participants[i].ready = isParty ? id == localID : state.participants[i].ready
        }
        state.queue.removeAll(); state.readyCheck = isParty ? true : nil; state.revision += 1; lobby = state; publishLobby()
        SportsDiagnostics.write("tournament: \(a) vs \(b)")
        if isParty { advancePhase() }
    }

    // MARK: the party leader's tools (a friends' party), and getting back in after a drop

    /// Leader: take a player out of the party. Their phone leaves and says why; they need a new invite to come back.
    func removeFromParty(_ id: String) throws {
        guard isParty, isOwner, lobby?.phase == .lobby, id != localID, lobby?.participants.contains(where: { $0.id == id }) == true else {
            throw MultiplayerError.invalidOperation("Only the party leader can do that, between games.")
        }
        // out of the list first: their phone's own "leave" can arrive while the kick is still being sent
        lobby?.participants.removeAll { $0.id == id || $0.controllerID == id }; lobby?.queue.removeAll { $0 == id }
        dropped[id] = nil
        gameCenter?.disallowPartyPlayer(id)
        lobby?.revision += 1; publishLobby()
        try? transmit("kick", to: [id])
    }
    /// Leader: hand the party to another member. Their phone publishes the lobby from now on (the party follows them).
    func makeLeader(_ id: String) throws {
        guard isParty, isOwner, let state = lobby, state.phase == .lobby, id != localID,
              state.participants.contains(where: { $0.id == id && $0.connected && !$0.isGuest }) else {
            throw MultiplayerError.invalidOperation("Only the party leader can do that, between games.")
        }
        try broadcast("promote", payload: id)
        promotedTo = (state.id, id)
        lobby?.ownerID = id   // (this phone is a member now; the new leader's lobby arrives in a moment)
        dropped = [:]
        rememberParty(leader: id, name: state.participants.first { $0.id == id }?.name ?? "")
    }
    /// The party this phone was last in as a member, for 15 minutes: an invite back from its leader is accepted by itself.
    var lastPartyLeader: String? {
        let d = UserDefaults.standard
        guard let id = d.string(forKey: "party.lastLeader"), Date().timeIntervalSince1970 - d.double(forKey: "party.lastLeaderAt") < 15 * 60 else { return nil }
        return id
    }
    private func rememberParty(leader: String, name: String) {
        UserDefaults.standard.set(leader, forKey: "party.lastLeader"); UserDefaults.standard.set(Date().timeIntervalSince1970, forKey: "party.lastLeaderAt")
    }
    /// The player left on purpose, was taken out, or went to another party: no invite back is accepted by itself.
    func forgetParty() { UserDefaults.standard.removeObject(forKey: "party.lastLeader"); gameCenter?.stopSharePlay() }
    /// Leader: a member whose phone dropped (not one who left) keeps their place while the party link brings them back (both phones
    /// meet again in this party's group; until 2026-10-27 the leader sent a rejoin invitation, which raced Apple's own reconnect). A
    /// member gone for longer than a party waits leaves the party list.
    private func pruneDroppedMembers() {
        guard isOwner, isParty, lobby?.phase == .lobby, let gc = gameCenter, transport === gc else { return }
        for (id, at) in dropped where now - at > GameCenterTransport.patience {
            dropped[id] = nil
            lobby?.participants.removeAll { ($0.id == id || $0.controllerID == id) && !$0.connected }; lobby?.revision += 1; publishLobby()
        }
    }

    /// Leaves the lobby (and its connection). `why` and the caller go to SportsDiagnostics.log whenever there was something to leave
    /// (10-27: a joiner dropped 1 s after hello and no line said who hung up).
    func leave(_ why: String = "", file: String = #fileID, line: Int = #line) {
        if transport != nil || lobby != nil {
            Analytics.track("party_leave", ["kind": partyKind, "owner": String(isOwner), "players": String(lobby?.participants.count ?? 0),
                                            "why": String((why.isEmpty ? "\(file):\(line)" : why).prefix(60))])
            #if DEBUG
            debugLeaves.append(why.isEmpty ? "\(file):\(line)" : why)
            #endif
            SportsDiagnostics.write("multiplayer leave (\(lobby.map { "\($0.participants.count) in lobby, \(isOwner ? "owner" : "guest")" } ?? "no lobby"), peers=\(transport?.peers.count ?? 0)) — \(why.isEmpty ? "from \(file):\(line)" : why)")
        }
        sharedPhoneHost = false; injectedNearby = false; nativeParty = false; expectingHost = nil; promotedTo = nil; dropped = [:]; leftMatch = nil; saidAvailable = nil
        if transport != nil { try? broadcast("leave") }
        epoch += 1; searchGeneration += 1; timer?.invalidate(); timer = nil; stopRuntime()
        // (a Nearby browse that never became the lobby's transport stops too, rather than running on unowned)
        if let local, (transport as AnyObject?) !== local { local.disconnect() }
        transport?.onPeersChanged = nil; transport?.disconnect(); transport = nil; local = nil; discoveredLobbies = []
        #if DEBUG
        proofPeers.removeAll();proofSnapshot=nil
        #endif
        ownerMissingSince = nil; screenSuspended = false; reconnectingToHost = false; recentReliable.removeAll()
        loadingNeedsDecision = false; lobby = nil; hello.removeAll(); dropNotes.removeAll(); seen.removeAll(); launchOf.removeAll(); ownerRestarted = false; loggedStatus.removeAll(); disconnected.removeAll(); rate.removeAll(); matchConfiguration = nil; quickSport = nil; quickBotTarget = nil; quickGatherUntil = nil; gatherRunning = false; playTogether = false; castScreenSport = nil; searching = false
        quickDoubles = false; quickSearchUntil = nil; partyQueueTeam = nil
        lastLook.removeAll(); lastEmote.removeAll(); emotes.removeAll(); localEmoteAt = -Double.infinity; clockOffset = 0; clockFilter = ClockFilter(); nextPing = 0; lastHeard.removeAll(); silent.removeAll(); nextHeartbeat = 0; silenceArmedAt = .infinity
        awaitingCalibration.removeAll(); calibrationNoticed = false; localNetworkDenied = false
        localLoadReport = nil; localCalibrationReported = false; loadReports.removeAll(); scheduledRunAt = 0
        linkWindow = LinkWindow(); nextLinkReport = 0; linkSteadySince.removeAll(); linkHeardAt.removeAll()
        linkCleared.removeAll(); toldTooSlow = false; aloneSince = nil; roundTrip = 0; uncheckedSince.removeAll()
    }
    private func requireOwnerIdle() throws {
        guard isOwner, lobby?.phase == .lobby else { throw MultiplayerError.invalidOperation("The owner can change this only in the lobby.") }
    }
    private func bind(_ connection: any MultiplayerTransport) {
        if transport === connection { peersChanged(); return }
        // any other kind of lobby (Game Center, a friends' party) ends a background Nearby browse
        if let local, (connection as AnyObject) !== local { local.disconnect(); self.local = nil; discoveredLobbies = [] }
        transport = connection; epoch += 1; let token = epoch
        connection.onData = { [weak self] data, peer in self?.receive(data, from: peer) }
        connection.onPeersChanged = { [weak self] in self?.peersChanged() }
        connection.onError = { [weak self] error in
            guard let self else { return }; self.noteLocalNetwork(error)
            // 11-30: a Nearby guest's link still dialling its host is not an error: its lobby and match wait (peersChanged)
            if (self.transport as? RejoiningTransport)?.rejoining == true { SportsDiagnostics.write("multiplayer: link error while reconnecting (\(error.localizedDescription)); still trying"); return }
            self.lastError = error.localizedDescription
            if self.matchConfiguration != nil {
                if self.isOwner { self.interrupt(error.localizedDescription) }
                else { try? self.sendControl("availability", payload: "false"); self.stopRuntime() }
            }
        }
        if let lan = connection as? LocalMultiplayerTransport { lan.onReady = { [weak self] in self?.localNetworkAllowed() } }
        timer?.invalidate(); let t = Timer(timeInterval: 1.0 / 60, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.update() } }
        timer = t; RunLoop.main.add(t, forMode: .common); peersChanged()
        // Existing owners respond to hello before the initial deterministic election.
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .milliseconds(750))
            guard let self, self.epoch == token, self.lobby == nil, self.local == nil, self.expectingHost == nil, let transport = self.transport else { return }
            let owner = ([transport.localID] + transport.peers).sorted().first!
            if owner == self.localID { self.createLobby(owner: owner) }
        }
    }
    private func createLobby(owner: String) {
        Analytics.track("party_lobby_created", ["kind": partyKind, "owner": String(owner == localID)])
        var me = identity(); me.seat = 0
        // (phone casting: the host is the screen, with no seat: everyone who joins plays)
        if castScreenSport != nil, owner == localID { me.seat = -1; me.castScreen = true }
        lobby = MultiplayerLobby(ownerID: owner, participants: [me])
        lobby?.sharedScreen = isNearby
        for p in hello.values.sorted(by: { $0.id < $1.id }) { try? lobby?.add(p) }
        if let sport = quickSport ?? castScreenSport { lobby?.configure(sport: sport, venue: sport == .golf ? "cliffside" : sport == .bowling ? SportsSession.shared.bowlingVenue : "resort") }
        // 12-05 tennis doubles quick play: four seats, team = seat % 2, in the order people came (a missing seat is a CPU partner)
        if quickSport == .tennis, quickDoubles { lobby?.setDoubles(true) }
        applyOnlineRules()
        // quick play online (golf, bowling): the people Game Center found, bots in the seats left (they make way for anyone who comes in)
        if let target = quickBotTarget, quickSport != nil, !isNearby, owner == localID { fillWithBots(to: target, publish: false) }
        if quickSport == .golf, !isNearby, quickBotTarget != nil { playTogether = true }
        publishLobby()
        if quickSport != nil { try? setReady(true) }
    }
    private func identity() -> MultiplayerParticipant { var me = MultiplayerParticipant(id: localID, name: name, hasScreen: hasScreen, female: female, left: left, invited: quickSport == nil, loadout: loadout); me.doublesOK = true; me.doublesTeamsOK = true; me.doublesCpuOK = true; me.partyModesOK = true; me.gcID = GKLocalPlayer.local.isAuthenticated ? GKLocalPlayer.local.teamPlayerID : nil; me.level = ProfileStore.shared.level.level; return me }
    private func peersChanged() {
        guard let transport else { return }
        try? broadcast("hello", payload: (try? json(identity())) ?? "")
        if isOwner {
            var cameBack = false
            for i in lobby!.participants.indices where lobby!.participants[i].id != localID && !lobby!.participants[i].isGuest {
                let id = lobby!.participants[i].id, connected = transport.peers.contains(id)
                #if DEBUG
                if proofPeers.contains(id) { continue }
                #endif
                if !connected && lobby!.participants[i].connected { disconnected[id] = now; lobby!.participants[i].connected = false
                    if isParty { dropped[id] = now }
                    Analytics.track("party_peer_dropped", ["kind": partyKind, "phase": lobby!.phase.rawValue])
                    if lobby!.participants[i].seat >= 0 { try? broadcast("suspend", payload: id); pushRuntime("suspend", payload: id) }
                }
                if connected {
                    if !lobby!.participants[i].connected, let gone = dropped[id] ?? disconnected[id] {
                        Analytics.track("party_peer_back", ["kind": partyKind, "seconds_away": String(Int(now - gone)), "phase": lobby!.phase.rawValue])
                    }
                    dropped[id] = nil
                    if disconnected[id] != nil, [.loading,.calibrating,.playing].contains(lobby!.phase) {
                        // A phone whose connection really dropped reloads the game when it comes back, so it is neither loaded nor set up any more.
                        // One that was only quiet or in the background never dropped (it is still marked connected) and keeps its state.
                        if !lobby!.participants[i].connected { lobby!.participants[i].loaded = false; lobby!.participants[i].calibrated = false; lobby!.participants[i].linkOK = false; linkSteadySince[id] = nil }
                    }
                    else { disconnected.removeValue(forKey: id) }
                    if !lobby!.participants[i].connected { cameBack = true; replay(to: id) }
                    lobby!.participants[i].connected = true
                }
            }
            // (a player's pass-the-phone guests come and go with the phone they play on)
            for g in lobby!.participants.indices where lobby!.participants[g].isGuest {
                if let phone = lobby!.participants.first(where: { $0.id == lobby!.participants[g].controllerID }) { lobby!.participants[g].connected = phone.connected }
            }
            lobby?.revision += 1; publishLobby()
            // The leader's own "back" (resumePeer, setForeground) went out while its link was still down after the background and was
            // lost: the other phones' games kept the leader suspended (the CPU on its side). Said again whenever phones come back to it
            // mid-match while it is open (2026-11-19).
            if cameBack, lobby?.phase == .playing, continuesWhileAway, appActive() { try? broadcast("resumePeer", payload: localID) }
            if lobby?.readyCheck == true, lobby?.phase == .lobby { partyReadyAdvance() }
        } else if let owner = lobby?.ownerID, !transport.peers.contains(owner) {
            SportsDiagnostics.write("multiplayer: host \(owner.prefix(8)) not connected (phase \(lobby!.phase.rawValue), peers=\(transport.peers.count))")
            // 11-30 (Adnan: "local play keeps disconnecting the person who joined"): Nearby is a star (every phone talks only to the
            // host), so the old idle-lobby hand-over made a guest whose link blinked the "host" of a lobby nobody could reach, and a
            // blip while loading or setting up ended its match at once. Now a guest whose link is being dialled again keeps
            // everything and says it is reconnecting; only a host that is gone for good (the transport gave up) ends it.
            if isNearby, !isParty {
                if (transport as? RejoiningTransport)?.rejoining == true {
                    if !reconnectingToHost { reconnectingToHost = true; Analytics.track("nearby_reconnecting", ["phase": lobby!.phase.rawValue]) }
                    if lobby?.phase == .playing, ownerMissingSince == nil { ownerMissingSince = now }
                    return
                }
                hostLost(); return
            }
            // The leader's phone dropped (it did not leave): the party link brings it back, and nobody takes the party over meanwhile
            // (that made two leaders the moment it came back). Mid-match the usual away limit still applies.
            // (a quick match's owner too, in any phase: its link brings it back, or ends the match after the away limit)
            if let gc = gameCenter, transport === gc, gc.waitingFor(owner) {
                if lobby?.phase == .playing, continuesWhileAway, ownerMissingSince == nil { ownerMissingSince = now }
                return
            }
            if lobby?.phase == .lobby, handOver(from: owner) { return }
            // Mid-match the host may only be out of the app: the match waits for it (update() ends it after awayLimitSeconds).
            if lobby?.phase == .playing, continuesWhileAway { if ownerMissingSince == nil { ownerMissingSince = now }; return }
            lobby?.phase = .interrupted; stopRuntime(); lastError = "The host disconnected. Leave and create a new lobby."
        } else if !isOwner {
            ownerMissingSince = nil
            if reconnectingToHost, let owner = lobby?.ownerID {
                reconnectingToHost = false
                SportsDiagnostics.write("multiplayer: back with the host after reconnecting (\(lobby!.phase.rawValue))")
                Analytics.track("nearby_reconnected", ["phase": lobby!.phase.rawValue])
                replay(to: owner)
                // (the host may have marked this phone away meanwhile: say again what this phone is doing)
                if lobby?.phase == .playing, let said = saidAvailable { try? sendControl("availability", payload: said ? "true" : "false") }
            }
        }
    }
    /// Host (Nearby): the group from the last game (friends still in this lobby) plays the next one: this sport now, everyone ready
    /// again by themselves (a Nearby guest re-readies), and tennis starts by itself once all are in, as a fresh nearby tennis game does.
    func adoptNearbyGroup(for sport: MultiplayerSport, venue: String? = nil) throws {
        guard isOwner, nearbyPhones, let state = lobby, state.phase == .lobby else { throw MultiplayerError.invalidOperation("There is no group to play with.") }
        if state.sport != sport || (venue != nil && state.venue != venue) {
            try configure(sport, venue: venue ?? (sport == .golf ? "cliffside" : sport == .bowling ? SportsSession.shared.bowlingVenue : "resort"))
        }
        quickSport = sport
        try? setReady(true)
        SportsDiagnostics.write("multiplayer: the nearby group plays \(sport.rawValue) next (\(lobby?.participants.count ?? 0) in it)")
    }
    /// Host (Nearby): take a friend's phone out of this game on purpose (the people list's Remove, for a phone that is not coming
    /// back). Never done automatically (12-01). Their phone hears why if it is still there.
    func removeNearbyPlayer(_ id: String) throws {
        guard isOwner, nearbyPhones, id != localID, let state = lobby, let i = state.participants.firstIndex(where: { $0.id == id }) else {
            throw MultiplayerError.invalidOperation("Only the host can do that.")
        }
        let name = state.participants[i].name
        if [.loading, .calibrating, .playing].contains(state.phase), state.participants[i].seat >= 0 {
            playerLeft(id, "was removed by the host")
        }
        lobby?.participants.removeAll { $0.id == id || $0.controllerID == id }; lobby?.queue.removeAll { $0 == id }
        disconnected[id] = nil; silent[id] = nil; awaitingCalibration.remove(id)
        lobby?.revision += 1; publishLobby()
        try? transmit("notice", payload: "\(hostName) took you out of the game.", to: [id])
        SportsDiagnostics.write("multiplayer: the host removed \(name)")
    }
    /// Guest (Nearby): the host's phone is gone for good (its link could not be dialled again). Out of its lobby and game, and why.
    private func hostLost() {
        let name = hostName, playing = matchConfiguration != nil
        SportsDiagnostics.write("multiplayer: the host's phone could not be reached again; leaving (\(lobby?.phase.rawValue ?? "-"))")
        leave("lost the host")
        lastError = playing ? "Lost the connection to \(name), so the game ended. Keep the phones close together, with Wi-Fi on."
                            : "Lost the connection to \(name)'s game. Keep the phones close together, with Wi-Fi on, and join again."
    }
    /// Sends again the reliable match packets a phone may have lost with its broken link (see `recentReliable`).
    private func replay(to id: String) {
        guard let transport, !recentReliable.isEmpty else { return }
        var sent = 0
        for item in recentReliable where item.to == nil || item.to!.contains(id) { if (try? transport.send(item.data, to: [id], reliable: true)) != nil { sent += 1 } }
        if sent > 0 { SportsDiagnostics.write("multiplayer: replayed \(sent) reliable packets to \(id.prefix(8)) after its link came back") }
    }
    /// Guest: the leader left the party during a game. The game it ran is over here too (nobody waits minutes for a leader who is not
    /// coming back), and the party goes on: its lobby is idle again, so the next phone in line takes it over (handOver).
    private func hostLeft(_ state: MultiplayerLobby) {
        let host = state.participants.first { $0.id == state.ownerID }?.name ?? "The host"
        SportsDiagnostics.write("multiplayer: the host left (\(state.phase.rawValue)); this phone leaves too")
        local?.holdForReconnect = false
        let playing = state.phase != .lobby
        leave("the host left")
        lastError = playing ? "\(host) left, so the game ended." : "\(host) closed the game."
    }
    private func leaderLeftGame() {
        guard let state = lobby else { return }
        SportsDiagnostics.write("multiplayer: the leader left the party during the game (\(state.phase.rawValue))")
        leftMatch = nil; ownerMissingSince = nil; screenSuspended = false
        lobby?.phase = .lobby; lobby?.matchID = ""; lobby?.readyCheck = nil
        for i in lobby!.participants.indices { lobby!.participants[i].ready = lobby!.participants[i].isGuest; lobby!.participants[i].loaded = false; lobby!.participants[i].calibrated = false; lobby!.participants[i].linkOK = false; lobby!.participants[i].view = nil; lobby!.participants[i].screenDelay = nil }
        if matchConfiguration != nil { stopRuntime() }
        lastError = "\(state.participants.first { $0.id == state.ownerID }?.name ?? "The leader") left the party, so the game ended."
        if let transport, !transport.peers.contains(state.ownerID) { _ = handOver(from: state.ownerID) }
    }
    /// The host left an idle lobby: the remaining phone with the lowest id takes it over and publishes it; the others accept that.
    private func handOver(from owner: String) -> Bool {
        guard var state = lobby, let transport else { return false }
        let remaining = state.participants.filter { !$0.isGuest && $0.id != owner && ($0.id == localID || transport.peers.contains($0.id)) }.map(\.id).sorted()
        guard let next = remaining.first, remaining.count >= 1 else { return false }
        if next != localID { return true }   // wait for the successor's lobby
        state.participants.removeAll { $0.id == owner || $0.controllerID == owner }
        state.ownerID = localID; state.queue.removeAll { $0 == owner }
        for i in state.participants.indices { state.participants[i].ready = false }
        state.revision += 1; lobby = state; publishLobby(); lastError = "The host left. You are the host now."
        return true
    }
    /// That phone's app was closed and opened again (its packets carry a new launch): it numbers its packets from 1, knows no lobby and
    /// runs no match. Whatever the transport saw (it may never have reported it gone), this phone starts over with it: its old packet
    /// numbers go (they dropped every move of a reopened guest as old), and its hello is taken as new. The leader then sends it
    /// everything: the lobby, and the running match's launch, so it reloads and plays on at the current score while play waits for it
    /// as for any phone that dropped. A leader that started again sends a new lobby, which is taken (and ends the match it ran).
    private func peerRestarted(_ peer: String) {
        SportsDiagnostics.write("multiplayer: \(peer.prefix(8))'s app started again: starting over with it")
        seen = seen.filter { !$0.key.hasPrefix(peer + ":") }
        rate[peer] = nil; hello[peer] = nil; silent[peer] = nil; lastHeard[peer] = now; loadReports[peer] = nil; presentationReadyAt[peer] = nil
        if isOwner, let i = lobby?.participants.firstIndex(where: { $0.id == peer }) {
            // Bowling cannot bring a game back to the current frame yet: its restarted bowler is out of this game at once (the host
            // bowls the rest for them, as for anyone gone) and plays from the next one, rather than two score sheets that disagree.
            if lobby?.sport == .bowling, let phase = lobby?.phase, [.loading, .calibrating, .playing].contains(phase), lobby!.participants[i].seat >= 0 {
                SportsDiagnostics.write("multiplayer: a bowler's app started again mid-game: the host bowls for them until the next game")
                try? broadcast("drop", payload: peer); pushRuntime("drop", payload: peer)
                lobby!.participants[i].seat = -1; disconnected[peer] = nil
            }
            if let phase = lobby?.phase, [.loading, .calibrating, .playing].contains(phase), lobby!.participants[i].seat >= 0 {
                lobby!.participants[i].loaded = false; lobby!.participants[i].calibrated = false; lobby!.participants[i].linkOK = false; linkSteadySince[peer] = nil
                if lobby!.participants[i].seat >= 0, disconnected[peer] == nil {
                    disconnected[peer] = now
                    if phase == .playing { try? broadcast("suspend", payload: peer); pushRuntime("suspend", payload: peer) }
                }
            }
            lobby!.participants[i].connected = true
            lobby?.revision += 1; publishLobby()
        } else if lobby?.ownerID == peer {
            ownerRestarted = true
        }
    }
    /// A game move from another phone in the running match: to this phone's game. What counts is the match (its id, and the sender
    /// seated in its launch configuration), not this phone's copy of the lobby.
    private func takeMove(_ packet: MultiplayerPacket, from peer: String) {
        guard let config = matchConfiguration else { moves.drop("no match running here"); return }
        guard packet.matchID == config.matchID else { moves.drop("another match"); return }
        guard config.participants.contains(where: { $0.id == peer && $0.seat >= 0 }) else { moves.drop("sender not seated in the match"); return }
        var move = packet; move.lobbyID = config.lobbyID   // (the game checks its match's lobby; the sender's copy may be another)
        moves.received += 1; lastMoveFrom[peer] = now
        if waitingNotice.remove(peer) != nil {
            SportsDiagnostics.write("multiplayer: \(peer.suffix(6))'s game is talking again")
            if lastError?.hasPrefix(Self.waitingGamePrefix) == true { lastError = nil }
        }
        pushRuntimePacket(move)
        relayMove(packet, from: peer, config)
    }
    /// 12-03 four-phone doubles, nearby: the host's links are a star (each guest reaches only the host), so a tennis move from one
    /// guest is passed on to every other seated guest the host can reach. Two-phone matches have nobody else to pass it to.
    private func relayMove(_ packet: MultiplayerPacket, from peer: String, _ config: MultiplayerMatchConfiguration) {
        guard isOwner, isNearby, config.sport == "tennis", packet.origin == nil, let transport else { return }
        let others = config.participants.filter { $0.seat >= 0 && $0.id != peer && $0.id != localID && transport.peers.contains($0.id) }.map(\.id)
        guard !others.isEmpty else { return }
        var p = packet; p.origin = peer
        do { try sendPacket(p, to: others); moves.relayed += 1 } catch { moves.sendFailed += 1 }
    }
    /// The moves line in SportsDiagnostics.log (every 10 s during a tennis or bowling match, and when it ends).
    private func reportMoves() {
        guard let config = matchConfiguration, config.sport == "tennis" || config.sport == "bowling" else { return }
        let line = "multiplayer moves \(config.sport) \(isOwner ? "owner" : "guest"): \(moves.line)"
        SportsDiagnostics.write(line); shareDiagnostic(line)
    }
    /// Diagnostics: why packets were dropped (each reason logged a few times, so the log says what went wrong between two phones).
    @ObservationIgnored private var dropNotes: [String: Int] = [:]
    private func noteDrop(_ reason: String, _ peer: String) {
        let n = dropNotes[reason, default: 0]; dropNotes[reason] = n + 1
        if n < 3 { SportsDiagnostics.write("multiplayer dropped a packet from \(peer.prefix(8)): \(reason)") }
    }
    private func receive(_ data: Data, from peer: String) {
        guard data.count <= MultiplayerPacket.maximumBytes, let transport else { return }
        guard transport.peers.contains(peer) else { noteDrop("not a connected player", peer); return }
        guard var packet = try? decoder.decode(MultiplayerPacket.self, from: data) else { noteDrop("unreadable", peer); return }
        guard packet.version == MultiplayerPacket.version else {
            noteDrop("version \(packet.version), this phone \(MultiplayerPacket.version)", peer)
            lastError = MultiplayerError.incompatible.localizedDescription; return
        }
        // Another guest's move passed on by the nearby host (relayMove): it counts as that guest's, never as the host's own (its
        // launch, sequence and rate are the guest's). Only a game move, and only from the host.
        let relayed: String? = packet.kind == "peer" ? packet.origin.flatMap { $0 != localID && $0 != peer && peer == lobby?.ownerID ? $0 : nil } : nil
        if packet.origin != nil && relayed == nil { noteDrop("relayed by someone who is not the host", peer); return }
        let who = relayed ?? peer
        // a new launch of that phone's app (it was closed and opened again): everything known about it starts again
        if relayed == nil, let launch = packet.launch, launchOf[peer] != launch {
            if launchOf[peer] != nil { peerRestarted(peer) }
            launchOf[peer] = launch
        }
        let bucket = rate[who] ?? (now, 0)
        if now - bucket.0 < 1 && bucket.1 >= 180 { if packet.kind == "peer" { moves.drop("over the rate limit") }; return }
        rate[who] = now - bucket.0 >= 1 ? (now,1) : (bucket.0,bucket.1+1)
        packet.sender = who
        // (a relayed guest whose app started again numbers its moves from 1: its old sequence is forgotten)
        if let relayed, let launch = packet.launch, relayedLaunch[relayed] != launch {
            if relayedLaunch[relayed] != nil { seen = seen.filter { !$0.key.hasPrefix(relayed + ":") } }
            relayedLaunch[relayed] = launch
        }
        let key = who + ":" + packet.kind + ":" + String(packet.reliable)
        guard packet.sequence > (seen[key] ?? -1) else { if packet.kind == "peer" { moves.drop("old sequence") }; return }
        seen[key] = packet.sequence
        lastHeard[peer] = now
        if silent[peer] != nil { quietPeerHeard(peer) }
        if packet.kind == "hello" {
            guard var p = try? decoder.decode(MultiplayerParticipant.self, from: Data(packet.payload.utf8)) else { noteDrop("unreadable hello", peer); return }
            // a look this build cannot show is left out, never the player (it used to drop the whole hello: they never joined)
            if !(p.loadout?.valid() ?? true) { noteDrop("hello look not valid here", peer); p.loadout = nil }
            if let g = p.gcID, g.isEmpty || g.utf8.count > 128 { p.gcID = nil }
            if let l = p.level, l < 1 || l > 100_000 { p.level = nil }
            p.controllerID = nil; p.castScreen = nil; p.id = peer; p.name = String(p.name.prefix(40)); p.seat = -1; p.ready = false; p.loaded = false; p.calibrated = false; p.view = nil; p.screenDelay = nil; p.connected = true; p.rttMs = nil; p.invited = !(lobby?.publicAdmission ?? false)
            if hello[peer] == nil { SportsDiagnostics.write("multiplayer hello from \(peer.prefix(8)) (\(isOwner ? "added to the lobby" : "not the host"))") }
            hello[peer] = p
            if isOwner { do {
                try lobby?.add(p); publishLobby()
                if var config=matchConfiguration, [.loading,.calibrating,.playing,.results].contains(lobby!.phase), lobby!.competitors.count >= lobby!.minimumCompetitors {
                    config.localID=""; config.participants=lobby!.participants
                    try transmit("launch", payload: json(config), to: [peer])
                }
            } catch { lastError = error.localizedDescription; try? transmit("notice",payload:error.localizedDescription,to:[peer]) } }
            return
        }
        if packet.kind == "lobby" {
            guard var state = try? decoder.decode(MultiplayerLobby.self, from: Data(packet.payload.utf8)) else { noteDrop("unreadable lobby", peer); return }
            if state.sport == .golf { state.venue = MultiplayerLobby.currentGolfVenue(state.venue) }
            // (a handed-over lobby: the old owner is gone and its successor publishes the same lobby with a newer revision)
            let handover = lobby.map { $0.id == state.id && state.revision > $0.revision && !transport.peers.contains($0.ownerID) } ?? false
            // (the leader made this player leader: their lobby wins from now on)
            let promoted = promotedTo.map { $0.lobbyID == state.id && $0.to == peer } ?? false
            // looks this build cannot show are left out, as in a hello: the lobby still counts
            for i in state.participants.indices where !(state.participants[i].loadout?.valid() ?? true) { state.participants[i].loadout = nil }
            guard state.valid() else { noteDrop("lobby not valid here", peer); return }
            guard state.ownerID == peer, expectingHost == nil || expectingHost == peer else { noteDrop("lobby from someone who is not the host", peer); return }
            // (the host this phone just went into, or its leader's lobby after its app started again: peerRestarted)
            let awaited = expectingHost == peer
            let restarted = ownerRestarted && lobby?.ownerID == peer
            guard lobby == nil || awaited || restarted || handover || promoted || (lobby?.ownerID == peer && lobby?.id == state.id && state.revision > lobby!.revision) else { return }
            if restarted {
                ownerRestarted = false
                SportsDiagnostics.write("multiplayer: the leader's new lobby replaces its old one (\(state.participants.count) players)")
            }
            // The match this phone runs is not the leader's any more: it ended (its "stop" was missed while this phone was away or the
            // link was healing), or it ran on the leader's old app. It ends here too; the party goes on.
            if let running = matchConfiguration, running.matchID != state.matchID {
                SportsDiagnostics.write("multiplayer: the leader's lobby has no match \(running.matchID.prefix(8)) (\(state.phase.rawValue)): it ends here too")
                stopRuntime()
                if restarted { lastError = "\(state.participants.first { $0.id == peer }?.name ?? "The leader")'s game restarted, so the match ended." }
            }
            if lobby == nil { SportsDiagnostics.write("multiplayer lobby from host \(peer.prefix(8)): \(state.participants.count) players") }
            if promoted { promotedTo = nil }
            lobby = state; expectingHost = nil; syncPartyLeader()
            if isParty, !isOwner { rememberParty(leader: state.ownerID, name: state.participants.first { $0.id == state.ownerID }?.name ?? "") }
            if state.phase != .loading { loadingNeedsDecision = false }
            if state.phase != .lobby { emotes.removeAll() }
            // (11-30: a Nearby guest stays ready between games too: it has no Ready button, and after its first match quickSport is gone,
            // so the host's next TEE OFF waited on it for ever)
            if (quickSport != nil || (isNearby && !isParty)) && state.phase == .lobby && !(state.participants.first { $0.id == localID }?.ready ?? true) { try? setReady(true) }
            return
        }
        // A game move: the running match decides (its launch configuration), never this phone's copy of the lobby, which can be a
        // revision behind (2026-10-28: no tennis move crossed between two phones, and the CPU played the guest on the host's TV).
        if packet.kind == "peer" { takeMove(packet, from: who); return }
        // The other phone's own account of the match (its game's stats, its pauses, setup and lifecycle), written into this phone's
        // log too: either player's log then tells both sides (older builds ignore both kinds).
        if packet.kind == "diag" {
            guard matchConfiguration != nil, packet.payload.utf8.count <= 1200 else { return }
            SportsDiagnostics.write("peer \(peer.suffix(6)) says: \(packet.payload)"); return
        }
        // The other phone hears this phone's link but not its game: wake the game.
        if packet.kind == "wake" {
            guard let config = matchConfiguration, packet.matchID == config.matchID else { return }
            wakeOwnGame("\(peer.suffix(6)) hears this phone but not its game"); return
        }
        guard let state = lobby, packet.lobbyID == state.id else { return }
        if packet.kind == "partyAdmission", peer == state.ownerID, state.phase == .lobby, packet.payload.utf8.count <= 128 {
            gameCenter?.allowPartyPlayer(packet.payload); return
        }
        if packet.kind == "screenMove", peer == state.ownerID, state.phase == .lobby, packet.payload.utf8.count <= 128,
           MultiplayerLobby.castSports.contains(state.sport) {
            if packet.payload == localID { screenMove = .become(state.sport) }
            else { screenMove = .follow(name: state.participants.first { $0.id == packet.payload }?.name ?? "", sport: state.sport) }
            return
        }
        if packet.kind == "promote", isParty, peer == state.ownerID, state.phase == .lobby, packet.payload.utf8.count <= 128 {
            promotedTo = (state.id, packet.payload)
            // every phone switches leaders the moment it hears this (the new leader's own lobby may arrive before or after it)
            var next = state; next.ownerID = packet.payload
            for i in next.participants.indices { next.participants[i].ready = next.participants[i].isGuest }
            if packet.payload == localID {
                next.revision += 1; lobby = next; publishLobby(); forgetParty()
                lastError = "You're the party leader now."
            } else {
                lobby = next; rememberParty(leader: packet.payload, name: next.participants.first { $0.id == packet.payload }?.name ?? ""); syncPartyLeader()
            }
            return
        }
        if packet.kind == "kick", isParty, peer == state.ownerID, state.phase == .lobby {
            let leader = state.participants.first { $0.id == peer }?.name ?? "The party leader"
            forgetParty(); leave("kicked by the leader")
            lastError = "\(leader) took you out of the party."
            return
        }
        if Self.partyKinds.contains(packet.kind) {
            guard packet.payload.utf8.count <= 4096, state.participants.contains(where: { $0.id == peer && !$0.isGuest }) else { return }
            onParty?(packet.kind, packet.payload, peer); return
        }
        if packet.kind == "hubPresence" || packet.kind == "hubEvent" {
            guard state.phase == .lobby, packet.payload.utf8.count <= 2048, state.participants.contains(where: { $0.id == peer }) else { return }
            onHub?(packet.kind, packet.payload, peer); return
        }
        if packet.kind == "emote", !isOwner {
            guard peer == state.ownerID, state.phase == .lobby,
                  let event = try? decoder.decode(MultiplayerEmote.self, from: Data(packet.payload.utf8)),
                  event.startedAt.isFinite, MultiplayerEmote.ids.contains(event.emoteID), state.participants.contains(where: { $0.id == event.participantID }) else { return }
            emotes[event.participantID] = event
            #if DEBUG
            if proofRecording { OnlineLobbyProofDriver.event("emote-received","\(event.participantID) \(event.emoteID) sent=\(event.startedAt)") }
            #endif
            return
        }
        // the leader left the party in the middle of a game: the game it ran is over here too, and the party picks a new leader
        if packet.kind == "leave", !isOwner, isParty, peer == state.ownerID, state.phase != .lobby { leaderLeftGame(); return }
        // 11-27: Local Play (not a party): the host left. The guest dropped this packet (owner-only below), waited ~30 s for the
        // host to come back, then ended on an error. Now it ends at once and says why.
        if packet.kind == "leave", !isOwner, !isParty, peer == state.ownerID { hostLeft(state); return }
        // Resume for everyone: a guest's ask goes to the leader (a control, below); the leader's word comes back to every guest
        if packet.kind == "resumeAll", !isOwner { if peer == state.ownerID { resumeAllArrived(from: packet.payload) }; return }
        if ["ready","queue","loaded","calibrated","setupStep","startRequest","display","screenDelay","leave","availability","look","emote","return","keepWaiting","endCast","startCast","resumeAll"].contains(packet.kind) {
            if isOwner { handleControl(packet) }; return
        }
        if packet.kind == "input" {
            guard isOwner, packet.matchID == state.matchID, state.phase == .playing,
                  state.participants.contains(where: { $0.id == peer && $0.seat >= 0 && $0.connected }) else { return }
            pushRuntimePacket(packet); return
        }
        if packet.kind == "ping", isOwner { try? transmit("pong", payload: packet.payload, reliable: false, to: [peer]); return }
        if packet.kind == "link", isOwner {
            if state.phase == .lobby { noteLobbyLink(from: peer, report: packet.payload) } else { noteLink(from: peer, report: packet.payload) }
            return
        }
        guard peer == state.ownerID else { return }
        switch packet.kind {
        case "loadTimeout": if packet.matchID == state.matchID && state.phase == .loading { loadingNeedsDecision = true }
        case "loadContinue": if packet.matchID == state.matchID && state.phase == .loading { loadingNeedsDecision = false }
        case "notice": lastError = String(packet.payload.prefix(200))
        case "tooSlow":
            // quick play: the owner found this phone's connection too slow. While it checks, connectionBearable leaves; after (the owner
            // never heard it pass), it leaves here and looks again.
            toldTooSlow = true
            if !checkingConnection, quickDelayChecked, let sport = quickSport {
                quickAvoid[state.ownerID] = now + QuickDelayGate.avoidSeconds
                let doubles = quickDoubles
                leave("quick match: the owner found the connection too slow")
                Task { @MainActor [weak self] in try? await Task.sleep(for: .seconds(QuickDelayGate.retryPause)); try? await self?.quickMatch(sport, doubles: doubles) }
            }
        case "launch": guard packet.matchID == state.matchID, [.loading,.calibrating,.playing,.results].contains(state.phase) else { return }; launch(packet.payload)
        case "run":
            guard packet.matchID == state.matchID, let at = Double(packet.payload), at.isFinite else { return }
            scheduledRunAt = at; clearSetupNotices(); pushRuntimePacket(packet)
            // the guest watches the owner from the shared start (its clock is the owner's minus the offset)
            if silenceArmedAt == .infinity { silenceArmedAt = at - clockOffset + MultiplayerTuning.silenceGrace; lastHeard[state.ownerID] = now }
        case "snapshot", "golfShot": guard packet.matchID == state.matchID else { return }; pushRuntimePacket(packet)
        case "suspend", "resumePeer", "drop":
            if packet.payload == state.ownerID, state.hasCastScreen { screenSuspended = packet.kind == "suspend" }
            pushRuntimePacket(packet)
        case "result": guard packet.matchID == state.matchID else { return }; pushRuntimePacket(packet); rememberResult(packet.payload); onResult?(packet.payload)
        case "stop": stopRuntime(retainDirection: packet.payload == "rematch")
        case "pong":
            guard let sent = Double(packet.payload) else { return }
            // One slow packet must not move the shared clock: keep the least-delayed samples and slew (ClockFilter).
            stats.note(rtt: max(0, now - sent)); linkWindow.answered(sentAt: sent, rtt: max(0, now - sent))
            clockOffset = clockFilter.add(rtt: max(0, now - sent), offset: packet.sentAt - (sent + now) / 2)
            roundTrip = clockFilter.medianRTT
            pushRuntime("clock", payload: String(clockOffset))
        default: break
        }
    }
    /// A competitor that went quiet is heard again: after a few packets, resume play. (A guest's quiet owner: its own game only.)
    private func quietPeerHeard(_ id: String) {
        guard let heard = silent[id] else { return }
        silent[id] = heard + 1
        guard heard + 1 >= MultiplayerTuning.resumeBeats else { return }
        silent.removeValue(forKey: id); stats.resumes += 1
        guard isOwner else { pushRuntime("resumePeer", payload: id); return }
        disconnected.removeValue(forKey: id)
        try? broadcast("resumePeer", payload: id); pushRuntime("resumePeer", payload: id)
    }
    private func handleControl(_ p: MultiplayerPacket) {
        guard let i = lobby?.participants.firstIndex(where: { $0.id == p.sender }) else { return }
        switch p.kind {
        case "startRequest":
            guard p.matchID == lobby?.matchID, lobby?.phase == .playing, lobby!.participants[i].connected else { return }
            try? transmit("run", payload: String(scheduledRunAt), to: [p.sender]); return
        case "keepWaiting":
            guard lobby?.phase == .loading, p.matchID == lobby?.matchID, loadingNeedsDecision else { return }
            loadingStarted = now; loadingNeedsDecision = false; try? broadcast("loadContinue"); return
        case "resumeAll":
            // anyone may end a pause (11-30): every phone hears who asked, and each one paused from its own menu resumes itself
            guard [.calibrating, .playing].contains(lobby?.phase ?? .lobby) else { return }
            try? broadcast("resumeAll", payload: p.sender); resumeAllArrived(from: p.sender); return
        case "return":
            // after the result anyone may bring the lobby back; in a friends' party a player may leave the game early (Leave game)
            if lobby?.phase == .results || lobby?.phase == .interrupted { try? returnToLobby(rotateSeats: !isParty) }
            else if isParty || nearbyPhones, [.loading, .calibrating, .playing].contains(lobby?.phase ?? .lobby) { playerLeft(p.sender, "left the game") }
            return
        case "look":
            guard lobby?.phase == .lobby, now - (lastLook[p.sender] ?? -Double.infinity) >= 0.1 - 1e-6,
                  let update = try? decoder.decode(MultiplayerLookUpdate.self, from: Data(p.payload.utf8)),
                  update.participantID == p.sender, update.loadout?.valid() ?? true else { return }
            lastLook[p.sender] = now; lobby!.participants[i].loadout = update.loadout
            #if DEBUG
            if proofRecording { OnlineLobbyProofDriver.event("look-accepted","\(p.sender) sent=\(p.sentAt)") }
            #endif
            if let name = update.name { lobby!.participants[i].name = String(name.prefix(40)) }
            if let female = update.female { lobby!.participants[i].female = female }
            if let left = update.left { lobby!.participants[i].left = left }
        case "emote":
            guard lobby?.phase == .lobby, now - (lastEmote[p.sender] ?? -Double.infinity) >= MultiplayerEmote.cooldown,
                  var event = try? decoder.decode(MultiplayerEmote.self, from: Data(p.payload.utf8)),
                  event.participantID == p.sender, event.startedAt.isFinite, MultiplayerEmote.ids.contains(event.emoteID),
                  (event.eventID?.utf8.count ?? 0) <= 64 else { return }
            lastEmote[p.sender] = now; event.startedAt = now; emotes[p.sender] = event
            try? broadcast("emote", payload: json(event)); return
        case "ready": if lobby?.phase == .lobby {
            lobby!.participants[i].ready = p.payload == "true"
            for g in lobby!.participants.indices where lobby!.participants[g].controllerID == p.sender { lobby!.participants[g].ready = p.payload == "true" }
        }
        case "queue": if lobby!.participants[i].seat == -1 {
            lobby!.queue.removeAll { $0 == p.sender }; if p.payload == "true" { lobby!.queue.append(p.sender) }
        }
        case "loaded": if p.matchID == lobby?.matchID {
            guard [.loading, .calibrating, .playing, .results].contains(lobby!.phase) else { return }
            // Retries keep the same report ID. A duplicate acknowledgement must never clear completed setup.
            // The same report after a reconnect is the same Unity load (a nearby guest's link came back without the game reloading): it
            // is loaded and still in the match, whatever the reconnect reset, so play resumes for it.
            if loadReports[p.sender] == p.payload {
                if !lobby!.participants[i].loaded { lobby!.participants[i].loaded = true; lobby!.revision += 1 }
                if lobby!.phase == .playing, !awaitingCalibration.contains(p.sender), disconnected.removeValue(forKey: p.sender) != nil {
                    silent.removeValue(forKey: p.sender); lastHeard[p.sender] = now
                    try? broadcast("resumePeer", payload: p.sender); pushRuntime("resumePeer", payload: p.sender)
                }
                publishLobby(); return
            }
            let reported = Double(p.payload.split(separator: "|").first.map(String.init) ?? "") ?? now
            guard reported.isFinite else { return }
            loadReports[p.sender] = p.payload
            presentationReadyAt[p.sender] = max(now, min(now + 2, reported))
            lobby!.participants[i].loaded = true
            for g in lobby!.participants.indices where lobby!.participants[g].controllerID == p.sender {
                lobby!.participants[g].loaded = true
                presentationReadyAt[lobby!.participants[g].id] = presentationReadyAt[p.sender]
            }
            silent.removeValue(forKey: p.sender); lastHeard[p.sender] = now
            // A tennis competitor that has just (re)loaded has no court direction yet, whatever it reported before.
            let setUpAgain = lobby!.sport == .tennis && lobby!.participants[i].seat >= 0 && [.calibrating, .playing].contains(lobby!.phase)
            if setUpAgain { lobby!.participants[i].calibrated = false }
            if setUpAgain, lobby!.phase == .playing {
                // Mid-match: play stays paused for this player until it reports `calibrated` (it gets longer than a plain
                // dropped connection to do so).
                awaitingCalibration.insert(p.sender)
                if disconnected[p.sender] == nil { try? broadcast("suspend", payload: p.sender); pushRuntime("suspend", payload: p.sender) }
                disconnected[p.sender] = now
            } else if disconnected.removeValue(forKey: p.sender) != nil {
                try? broadcast("resumePeer", payload: p.sender); pushRuntime("resumePeer", payload: p.sender)
            }
            if lobby?.phase == .playing || lobby?.phase == .results { try? transmit("run", payload: String(scheduledRunAt), to: [p.sender]); pushRuntime("snapshotRequest") }
        }
        case "calibrated":
            // Tennis only: the player has pointed the phone at the TV and tapped Ready.
            guard p.matchID == lobby?.matchID, lobby!.sport == .tennis, lobby!.participants[i].seat >= 0,
                  [.loading, .calibrating, .playing].contains(lobby!.phase), lobby!.participants[i].connected else { return }
            if !lobby!.participants[i].calibrated {
                SportsDiagnostics.write("multiplayer setup accepted seat=\(lobby!.participants[i].seat) phase=\(lobby!.phase.rawValue)")
            }
            lobby!.participants[i].calibrated = true
            silent.removeValue(forKey: p.sender); lastHeard[p.sender] = now
            awaitingCalibration.remove(p.sender)
            if lobby!.phase == .playing, disconnected.removeValue(forKey: p.sender) != nil {
                try? broadcast("resumePeer", payload: p.sender); pushRuntime("resumePeer", payload: p.sender)
            }
        case "setupStep":
            guard p.matchID == lobby?.matchID, lobby!.sport == .tennis, lobby!.participants[i].seat >= 0,
                  [.loading, .calibrating].contains(lobby!.phase), MultiplayerLobby.isSetupStep(p.payload) else { return }
            lobby!.participants[i].setupStep = p.payload
        case "display": lobby!.participants[i].hasScreen = p.payload == "true"
        case "endCast": if lobby!.hasCastScreen, lobby!.phase == .lobby, !lobby!.participants[i].isCastScreen { endCastRequested = true }
        case "startCast": if lobby!.hasCastScreen, lobby!.phase == .lobby { startCastRequested = true }
        case "screenDelay":
            // Only a phone with a TV has a delay to report; keep it within what the game would ever credit.
            if lobby!.participants[i].hasScreen, let seconds = Double(p.payload), seconds.isFinite { lobby!.participants[i].screenDelay = min(1, max(0, seconds)) }
        case "leave":
            // a friend out of the party mid-game leaves it as Leave game does (the game goes on while two still play)
            if isParty { playerLeft(p.sender, "left the party") }
            else {
                if lobby!.participants[i].seat >= 0 && lobby!.phase == .playing { lastError = "\(lobby!.participants[i].name) left the match." }
                if lobby!.participants[i].seat >= 0 { try? broadcast("drop", payload: p.sender); pushRuntime("drop", payload: p.sender) }
            }
            let leaver = lobby!.participants[i]
            lobby!.participants.removeAll { $0.id == p.sender || $0.controllerID == p.sender }; lobby!.queue.removeAll { $0 == p.sender }; awaitingCalibration.remove(p.sender)
            dropped[p.sender] = nil
            // 11-30: a Local Play guest who leaves a one-against-one game ends it for everyone, with a clear message, instead of leaving
            // the host against a CPU "until they're back" (tennis) or a CPU copy of them (bowling). Golf plays on: its round passes
            // a golfer who left and finishes with whoever is still there.
            if !isParty, leaver.seat >= 0, lobby!.phase == .playing, Self.leaveEndsGame(sport: lobby!.sport, competitorsLeft: lobby!.competitors.count, minimum: lobby!.minimumCompetitors) {
                interrupt("\(leaver.name) left, so the game ended.")
                try? broadcast("notice", payload: lastError ?? ""); return
            }
        case "availability":
            // one phone passed round (pass-the-phone): nobody else to wait for, and its own pause must never drop it from its own game
            guard !sharedPhoneHost else { return }
            lobby!.participants[i].paused = p.payload == "false"
            if lobby!.participants[i].seat >= 0 && lobby!.phase == .playing {
                if p.payload == "false" { disconnected[p.sender] = now; try? broadcast("suspend", payload: p.sender); pushRuntime("suspend", payload: p.sender) }
                // Coming back to the foreground does not resume a player who still has to point at the TV.
                else if !awaitingCalibration.contains(p.sender) { disconnected.removeValue(forKey: p.sender); silent.removeValue(forKey: p.sender); lastHeard[p.sender] = now; try? broadcast("resumePeer", payload: p.sender); pushRuntime("resumePeer", payload: p.sender) }
            }
        default: break
        }
        lobby?.revision += 1; publishLobby()
        advancePhase()
    }
    /// Moves the lobby along when what it was waiting for has happened: everyone loaded; for tennis, everyone set up and Ready.
    private func advancePhase() {
        // (phone casting: the screen phone shows the game, so play waits for it to load too)
        if lobby?.phase == .loading, lobby!.competitors.count >= lobby!.minimumCompetitors, lobby!.competitors.allSatisfy(\.loaded), lobby!.castScreen?.loaded ?? true {
            loadingNeedsDecision = false
            if lobby!.sport == .tennis { beginCalibration(); advancePhase() } else { beginPlay() }
        } else if lobby?.phase == .calibrating, lobby!.competitors.count >= 2, lobby!.competitors.allSatisfy({ $0.loaded && $0.calibrated }) {
            beginPlay()
        } else if abortSetupIfShort() {
            return
        } else if let quick = quickSport, quick == .tennis || !isNearby, lobby?.canStart == true, !(isOwner && gathering), !isOwner || quickLinksCleared,
                  !waitsForFullDoubles { try? startMatch() }   // (nearby golf and bowling: the host's TEE OFF / START, HubSession.startLocalPlay)
        else if isOwner, isParty, lobby?.readyCheck == true, lobby?.phase == .lobby { partyReadyAdvance() }
    }
    /// 12-03: nearby tennis with Doubles picked starts by itself only once four phones are in (two a side); with two or three the
    /// host starts it (startNearbyDoubles). Singles still starts the moment a friend joins.
    var waitsForFullDoubles: Bool {
        guard isNearby, let lobby, lobby.sport == .tennis, lobby.doubles == true, !nearbyStartNow else { return false }
        return lobby.competitors.count < lobby.capacity
    }
    @ObservationIgnored private var nearbyStartNow = false
    /// The nearby host's "Start" with fewer than four in doubles (a team of one swings for its CPU partner).
    func startNearbyDoubles() throws {
        guard isOwner, isNearby else { throw MultiplayerError.invalidOperation("Only the host starts the game.") }
        nearbyStartNow = true; defer { nearbyStartNow = false }
        try startMatch()
    }
    /// The party's ready check: everyone seated tapped Ready, so the game starts; a player gone (or too few left) ends the check.
    private func partyReadyAdvance() {
        guard let state = lobby else { return }
        let seated = state.participants.filter { $0.seat >= 0 && !$0.isGuest }
        if seated.filter(\.connected).count < state.minimumCompetitors {
            cancelPartyGame(); lastError = "Not enough players for that game. Pick it again when your friends are back."
            try? broadcast("notice", payload: lastError ?? ""); return
        }
        guard state.canStart else { return }
        do { try startMatch() } catch { lastError = error.localizedDescription }
    }
    /// A guest's grade for its own connection: steady means Fair or better for 1.5 s in a row.
    private func noteLink(from peer: String, report: String) {
        guard let phase = lobby?.phase, [.loading, .calibrating].contains(phase), let i = lobby?.participants.firstIndex(where: { $0.id == peer && $0.seat >= 0 }),
              let result = LinkWindow.parse(report: report) else { return }
        linkHeardAt[peer] = now
        if result.grade >= .fair { linkSteadySince[peer] = linkSteadySince[peer] ?? now } else { linkSteadySince[peer] = nil }
        let steady = linkSteadySince[peer].map { now - $0 >= MultiplayerTuning.linkStableSeconds } ?? false
        if lobby!.participants[i].linkOK != steady { lobby!.participants[i].linkOK = steady; lobby!.revision += 1; publishLobby() }
        advancePhase()
    }
    /// Who shows a tennis match how. Both players have a TV: each sees their own court, as before. Exactly one TV: that phone shows both
    /// players and the other is only a controller. Spectators and golf get no view (golf guests always watch the host's TV).
    private func assignViews() {
        guard lobby != nil else { return }
        let competitors = lobby!.competitors
        let screens = competitors.filter(\.hasScreen).count
        // a TV each: every phone draws its own end. Otherwise one TV is split (each half behind one side) and the other phones are
        // controllers: two phones with one TV, or (12-03) three or four nearby phones with only some TVs: the first seat's TV is used.
        let ownEnds = competitors.count > 2 ? screens == competitors.count : screens >= 2
        let tv = competitors.first(where: \.hasScreen)?.id
        for i in lobby!.participants.indices {
            let p = lobby!.participants[i]
            guard lobby!.sport == .tennis, p.seat >= 0 else { lobby!.participants[i].view = nil; continue }
            let view: MultiplayerView = ownEnds ? .near : (p.id == tv || (competitors.count <= 2 && p.hasScreen) ? .split : .controllerOnly)
            lobby!.participants[i].view = view
        }
    }
    /// Everyone has loaded. Tennis now lets each player set up their controller; the owner starts play when all are done.
    private func beginCalibration() {
        SportsDiagnostics.write("multiplayer all courts loaded; retaining completed controller setup")
        calibrationStarted = now; calibrationNoticed = false; awaitingCalibration.removeAll()
        // Direction/centre can already be complete while another phone was loading. Keep those acknowledgements.
        lobby!.phase = .calibrating; lobby!.revision += 1; publishLobby()
    }
    /// The notice setup can post (slow setup) starts with this.
    private static let slowSetupNoticePrefix = "Still waiting for "
    /// That notice is about setup; once play begins it would only sit on the screen all match.
    private func clearSetupNotices() {
        if let text = lastError, text.hasPrefix(Self.slowSetupNoticePrefix) { lastError = nil }
    }
    /// Schedule the shared start (after the slowest phone's loading cover has gone) and tell everyone.
    private func beginPlay() {
        clearSetupNotices()
        scheduledRunAt = max(now, (lobby!.competitors + [lobby!.castScreen].compactMap { $0 }).map { presentationReadyAt[$0.id] ?? now }.max() ?? now) + max(lobby!.sport == .tennis ? 3 : 0.5, roundTrip * 2)
        SportsDiagnostics.write("multiplayer shared start scheduled in \(String(format: "%.2f", scheduledRunAt - now)) s")
        lobby!.phase = .playing; lobby!.revision += 1; publishLobby()
        try? broadcast("run", payload: String(scheduledRunAt)); pushRuntime("run", payload: String(scheduledRunAt))
        silenceArmedAt = scheduledRunAt + MultiplayerTuning.silenceGrace; silent.removeAll()
        for c in lobby!.competitors { lastHeard[c.id] = now }
    }
    /// Leader: a player left a party's game on purpose (Leave game, or out of the party). They are out of it at once, and nobody waits
    /// for them: the game goes on while two still play, and otherwise it ends and everyone is back in the party. The others are told.
    private func playerLeft(_ id: String, _ what: String) {
        guard let i = lobby?.participants.firstIndex(where: { $0.id == id }), lobby!.participants[i].seat >= 0,
              [.loading, .calibrating, .playing].contains(lobby!.phase) else { return }
        let name = lobby!.participants[i].name
        SportsDiagnostics.write("multiplayer: \(id.prefix(8)) \(what) (\(lobby!.phase.rawValue))")
        try? broadcast("drop", payload: id); pushRuntime("drop", payload: id)
        lobby!.participants[i].seat = -1; disconnected[id] = nil; silent[id] = nil; awaitingCalibration.remove(id); linkSteadySince[id] = nil
        for g in lobby!.participants.indices where lobby!.participants[g].controllerID == id { lobby!.participants[g].seat = -1 }   // (and the guests on their phone)
        let others = lobby!.participants.filter { $0.id != id && $0.id != localID && !$0.isGuest }.map(\.id)
        let ended = lobby!.competitors.count < lobby!.minimumCompetitors
        let text = ended ? "\(name) \(what), so the game ended." : "\(name) \(what). The game goes on."
        if ended { try? returnToLobby(rotateSeats: false) } else { lobby?.revision += 1; publishLobby(); advancePhase() }
        lastError = text; if !others.isEmpty { try? transmit("notice", payload: text, to: others) }
    }
    /// Setup cannot finish with fewer than two seated players (one left, or was dropped): go back to the lobby, not wait forever.
    @discardableResult private func abortSetupIfShort() -> Bool {
        guard isOwner, lobby?.phase == .calibrating, lobby!.participants.filter({ $0.seat >= 0 }).count < 2 else { return false }
        let text = "The other player left during setup. Everyone is back in the lobby."
        try? returnToLobby(rotateSeats: false)
        lastError = text; try? broadcast("notice", payload: text)
        return true
    }
    func runtimeLoaded(readyAfter: Double = 0) {
        // A second renderer launch is a real reload, not an acknowledgement retry.
        if localLoadReport != nil { localCalibrationReported = false }
        localLoadReport = String(networkTime + min(2, max(0, readyAfter))) + "|" + UUID().uuidString
        SportsDiagnostics.write("multiplayer local renderer ready; reporting to owner")
        try? sendControl("loaded", payload: localLoadReport!)
    }
    /// Tennis: this phone's controller is set up (court direction found and centre taken).
    func runtimeCalibrated() { localCalibrationReported = true; try? sendControl("calibrated") }
    func runtimeSetupStep(_ step: String) { try? sendControl("setupStep", payload: step) }
    func keepWaitingForLoad() throws {
        guard lobby?.phase == .loading else { return }
        try sendControl("keepWaiting")
    }
    func runtimeUnavailable(_ reason: String) {
        if isOwner { interrupt(reason) }
        else { saidAvailable = nil; try? sendControl("availability", payload: "false"); stopRuntime(); lastError = reason }
    }
    func setForeground(_ foreground: Bool) {
        // 11-30: back in the app: a Nearby link that broke while it slept is dialled again at once (guest), a listener iOS took
        // away listens again (host)
        if foreground, let link = transport as? RejoiningTransport { link.resumeLink() }
        guard let state = lobby, state.phase == .playing else { return }
        guard isOwner else {
            // nothing was heard from the owner while this phone slept: its silence clock starts afresh
            if foreground { lastHeard[state.ownerID] = now; silenceArmedAt = now + MultiplayerTuning.silenceGrace }
            // 11-30: back in the app with its pause menu still open, the player is still paused (before, coming back lifted everyone's
            // hold while this phone sat paused, so the game stalled on their turn with no word why)
            let here = foreground && !(SportsSession.shared.menuPauseVisible && SportsSession.shared.paused)
            saidAvailable = here
            try? sendControl("availability", payload: here ? "true" : "false"); return
        }
        // The host leaving no longer ends the match: tennis goes on on the other phone against the CPU, golf waits for the host's
        // simulation. Everyone is told, so their games mark the host as away, and the host has awayLimitSeconds to come back.
        guard continuesWhileAway else { if !foreground { interrupt("The host entered the background.") }; return }
        if foreground {
            // nothing was heard while this phone slept: start the competitors' silence clocks afresh instead of suspending them all
            for p in state.participants where p.id != localID { lastHeard[p.id] = now }
            silenceArmedAt = now + MultiplayerTuning.silenceGrace
            try? broadcast("resumePeer", payload: localID); pushRuntime("resumePeer", payload: localID)
        } else {
            try? broadcast("suspend", payload: localID)
        }
    }
    /// An online match goes on while a player is away (AwayPolicy); only a match on one shared phone has nobody to go on with.
    var continuesWhileAway: Bool { !sharedPhoneHost && (lobby?.sport == .tennis || lobby?.sport == .golf || lobby?.sport == .bowling) }
    /// How long a competitor who went quiet or left the app keeps their place in the match.
    private func dropAfter(_ id: String) -> Double {
        // 12-01 (Adnan: "even if its laggy, it should not disconnect someone locally, never do that"): phones in the same room keep
        // their place in the game for as long as it lasts; their turns pass or the CPU covers them meanwhile, and they play on when
        // they are back. Only Leave (theirs) or the host's Remove takes a player out.
        if nearbyPhones { return .infinity }
        if continuesWhileAway { return MultiplayerTuning.awayLimitSeconds }
        return awaitingCalibration.contains(id) ? MultiplayerTuning.recalibrationSeconds : 15
    }
    /// Has this phone been left out of its match while it was away (the host's timer ran out)? It then leaves when it opens again.
    var droppedFromMatch: Bool {
        guard let lobby, matchConfiguration != nil, [.playing, .results].contains(lobby.phase) else { return false }
        let mine = matchConfiguration?.participants.first { $0.id == localID }?.seat ?? -1
        return mine >= 0 && (lobby.participants.first { $0.id == localID }?.seat ?? -1) < 0
    }
    private func sendControl(_ kind: String, payload: String = "") throws {
        guard let lobby else { throw MultiplayerError.invalidOperation("There is no connected lobby.") }
        if isOwner { var p = packet(kind, payload: payload); p.sender = localID; handleControl(p) }
        else { try transmit(kind, payload: payload, to: [lobby.ownerID]) }
    }
    private func publishLobby() {
        if isOwner { stampStatus() }
        guard let lobby else { return }
        if isOwner { local?.advertise(sport:lobby.sport.rawValue,players:lobby.participants.count,screen:lobby.hasCastScreen,open:lobby.phase == .lobby,room:lobby.capacity) }
        syncPartyLeader()
        try? broadcast("lobby", payload: (try? json(lobby)) ?? "")
    }
    /// Leader: each player's status from what this phone knows (PlayerStatus), stamped on the lobby it publishes; a change is logged.
    @ObservationIgnored private var loggedStatus: [String: PlayerStatus] = [:]
    private func stampStatus() {
        guard var state = lobby else { return }
        let inMatch = [.loading, .calibrating, .playing, .results].contains(state.phase)
        var changed = false
        for i in state.participants.indices where !state.participants[i].isGuest {
            let p = state.participants[i]
            let wasSeated = inMatch && (matchConfiguration?.participants.first { $0.id == p.id }?.seat ?? -1) >= 0
            let status = Self.status(connected: p.connected, paused: p.paused == true,
                                     comingBack: inMatch && (disconnected[p.id] != nil || awaitingCalibration.contains(p.id)),
                                     outOfMatch: wasSeated && p.seat < 0)
            if p.status != status { state.participants[i].status = status; changed = true }
            if loggedStatus[p.id] != status {
                if let was = loggedStatus[p.id] { SportsDiagnostics.write("multiplayer: \(p.id.prefix(8)) \(was.rawValue) → \(status.rawValue) (\(state.phase.rawValue))") }
                loggedStatus[p.id] = status
            }
        }
        if changed { lobby = state }   // (unchanged: nothing observing the lobby is woken)
    }
    /// One status per player, the leader's (PlayerStatus).
    static func status(connected: Bool, paused: Bool, comingBack: Bool, outOfMatch: Bool) -> PlayerStatus {
        if outOfMatch { return .gone }
        if !connected || paused { return .away }
        return comingBack ? .back : .here
    }
    /// The party link meets in the leader's group: it follows the lobby's leader (handed over, or made leader).
    private func syncPartyLeader() {
        guard let gc = gameCenter, transport === gc, isParty || gc.quickLinked, let lobby else { return }
        gc.setLeader(lobby.ownerID, name: lobby.participants.first { $0.id == lobby.ownerID }?.name ?? "your friend")
    }
    private func packet(_ kind: String, payload: String = "", reliable: Bool = true) -> MultiplayerPacket {
        sequence += 1
        return MultiplayerPacket(lobbyID: lobby?.id ?? "", matchID: lobby?.matchID ?? "", sender: localID, sequence: sequence, kind: kind, reliable: reliable, sentAt: now, payload: payload, launch: launchID)
    }
    private func broadcast(_ kind: String, payload: String = "", reliable: Bool = true) throws { try transmit(kind, payload: payload, reliable: reliable, to: nil) }
    private func transmit(_ kind: String, payload: String = "", reliable: Bool = true, to: [String]? = nil) throws {
        guard transport != nil else { return }
        try sendPacket(packet(kind, payload: payload, reliable: reliable), to: to)
    }
    private func sendPacket(_ p: MultiplayerPacket, to ids: [String]?) throws {
        guard let transport else { return }
        let data = try encoder.encode(p)
        stats.largestPacket = max(stats.largestPacket, data.count)
        let reliable = p.reliable || unreliableRefused.contains(p.kind)
        if reliable, matchConfiguration != nil, isNearby {
            recentReliable.append((ids, data)); if recentReliable.count > Self.replayKept { recentReliable.removeFirst(recentReliable.count - Self.replayKept) }
        }
        do { try transport.send(data, to: ids, reliable: reliable) }
        catch {
            // Versus tennis' unreliable peer packets are its 30 Hz poses: one refused is dropped (the next is 33 ms away). Sending
            // the "peer" kind reliably from then on would put every pose behind every lost packet for the rest of the match.
            if !reliable, p.kind == "peer" {
                stats.unreliableRefused += 1
                if stats.unreliableRefused <= 3 { SportsDiagnostics.write("unreliable peer packet refused at \(data.count) bytes (\(error.localizedDescription)); dropped") }
                return
            }
            // Apple limits how big an unreliable message may be and does not say how much. If it refuses a big one, send that
            // kind reliably from now on; any other failure is not about size, so let it through.
            guard !reliable, data.count > MultiplayerTuning.unreliableSafeBytes else { throw error }
            unreliableRefused.insert(p.kind); stats.unreliableRefused += 1
            SportsDiagnostics.write("unreliable \(p.kind) refused at \(data.count) bytes (\(error.localizedDescription)); sending it reliably from now on")
            try transport.send(data, to: ids, reliable: true)
        }
    }
    /// Write this match's link statistics to the local diagnostics log (nothing is uploaded), then start afresh.
    private func reportStats() {
        reportMoves()
        guard !stats.isEmpty else { return }
        // (Nearby: how many unreliable packets went as UDP datagrams, sent/received; 0/0 means they all went over TCP)
        let datagrams = local.map { " datagrams=\($0.datagramsSent)/\($0.datagramsReceived)" } ?? ""
        SportsDiagnostics.write("multiplayer \(lobby?.sport.rawValue ?? "?") \(isOwner ? "owner" : "guest"): \(stats.summary)\(datagrams)")
        stats = NetStats()
    }
    private func json<T: Encodable>(_ value: T) throws -> String { String(decoding: try encoder.encode(value), as: UTF8.self) }
    private func launch(_ payload: String) {
        guard var config = try? decoder.decode(MultiplayerMatchConfiguration.self, from: Data(payload.utf8)), config.matchID != matchConfiguration?.matchID else { return }
        config.localID = localID
        if config.sport == "golf" { config.venue = MultiplayerLobby.currentGolfVenue(config.venue) }
        guard config.valid(), config.hostID == lobby?.ownerID, config.lobbyID == lobby?.id, config.matchID == lobby?.matchID else { lastError = "Invalid match configuration."; return }
        guard onMatchRequested != nil || !SportsSession.shared.active else { lastError = "Finish the current sport session before joining this match."; return }
        // In a friends' party only the people on the bench play: everyone else stays where they are in the Plaza. A game this phone
        // left (Leave game) never takes it back.
        if isParty, (config.participants.first { $0.id == localID }.map { $0.seat >= 0 || $0.isCastScreen } ?? false) == false || config.matchID == leftMatch { return }
        if nearbyPhones, leftMatch != nil, config.matchID == leftMatch { return }   // (a game this phone left stays left; the group goes on)
        // the last match's packets (and any overflow report) must not use up this match's room in the bridge
        runtimeClear()
        silent.removeAll(); silenceArmedAt = .infinity; local?.holdForReconnect = true; recentReliable.removeAll()
        // (a Nearby guest whose link breaks mid-match keeps dialling its host, as in the lobby: never given up by itself)
        if let link = transport as? RejoiningTransport { link.rejoinSeconds = MultiplayerTuning.nearbyRejoinSeconds }
        matchConfiguration = config; quickSport = nil; lastError = nil; stats = NetStats(); moves = MoveStats(); nextMoveReport = now + 10
        lastMoveFrom.removeAll(); lastOwnMove = -Double.infinity; nextWake.removeAll(); nextSelfWake = 0; waitingNotice.removeAll(); saidAvailable = nil
        localLoadReport = nil; localCalibrationReported = false; nextSetupReport = 0; scheduledRunAt = 0
        SportsDiagnostics.write("multiplayer launch \(config.sport) \(isOwner ? "owner" : "guest") seat=\(config.participants.first { $0.id == localID }?.seat ?? -1) peers=\(transport?.peers.count ?? 0) \(SportsDiagnostics.memory)")
        #if DEBUG
        if proofRecording { OnlineLobbyProofDriver.event("launch-config","bytes=\(payload.utf8.count) \(payload)") }
        #endif
        if let onMatchRequested { onMatchRequested(config) } else { SportsSession.shared.startMultiplayer(config) }
    }
    private func pushRuntimePacket(_ packet: MultiplayerPacket) {
        #if DEBUG
        if proofRecording && packet.kind == "run" { OnlineLobbyProofDriver.event("runtime-run",(try? json(packet)) ?? "") }
        if proofRecording && packet.kind == "snapshot" { proofSnapshot=packet.payload }
        #endif
        // Unity reads the bridge only while a match is configured, and the bridge holds 128 packets. The shared clock is worth sending
        // during a match and never otherwise: a guest waiting in a lobby (or on the results screen) used to put a reliable clock packet in
        // with every pong, twice a second, and after 64 s the bridge was full. The next match launch was then refused, and the guest
        // ejected itself half a second after the TV began to load.
        if packet.kind == "clock" && matchConfiguration == nil { return }
        if let text = try? json(packet), !runtimeSend(text), matchConfiguration != nil {
            SportsDiagnostics.write("multiplayer bridge refused a \(packet.kind) packet")
            lastError="The Unity multiplayer bridge is unavailable or full. Re-export Unity before playing."
        }
    }
    /// A clock update is stale a second later, so it goes as a packet the bridge may evict when it is under pressure; a bridge that holds
    /// nothing but reliable packets can only refuse (and then ends the match).
    private func pushRuntime(_ kind: String, payload: String = "") { pushRuntimePacket(packet(kind, payload: payload, reliable: kind != "clock")) }
    private func stopRuntime(retainDirection: Bool = false) {
        reportStats()
        if retainDirection, SportsSession.shared.multiplayerMatchID == lobby?.matchID {
            SportsSession.shared.retainCourtDirectionForRematch = true
        }
        localLoadReport = nil; localCalibrationReported = false; local?.holdForReconnect = false; recentReliable.removeAll()
        if let link = transport as? RejoiningTransport { link.rejoinSeconds = MultiplayerTuning.nearbyRejoinSeconds }
        pushRuntime("stop"); matchConfiguration = nil
        if let onReturnToLobby { onReturnToLobby() }
        else if SportsSession.shared.multiplayerMatchID != nil { SportsSession.shared.end() }
    }
    private func rotate() {
        guard var state = lobby, let next = state.queue.first, let waiting = state.participants.firstIndex(where: { $0.id == next && $0.connected && $0.seat == -1 }) else { return }
        let vacant = (0..<2).first { n in !state.participants.contains { $0.seat == n } } ?? (winnerSeat == 1 ? 0 : 1)
        if let outgoing = state.participants.firstIndex(where: { $0.seat == vacant }) { state.participants[outgoing].seat = -1 }
        state.participants[waiting].seat = vacant; state.queue.removeFirst(); lobby = state
    }
    private func rememberResult(_ payload: String) {
        if let data = payload.data(using: .utf8), let result = try? JSONSerialization.jsonObject(with: data) as? [String: Any] { winnerSeat = result["winner"] as? Int ?? -1 }
        for listen in resultListeners.values { listen(payload) }
    }
    private func interrupt(_ reason: String) {
        SportsDiagnostics.write("multiplayer interrupted: \(reason)")
        lobby?.phase = .interrupted; lobby?.revision += 1; publishLobby()
        try? broadcast("stop"); stopRuntime(); lastError = reason
    }
    // MARK: a game that stops talking while its link is up

    static let waitingGamePrefix = "Waiting for "
    /// Seconds a competitor's game may send nothing while its phone is still heard before it is woken (its poses go 30 times a second).
    static let gameQuietSeconds = 3.0
    /// Versus tennis (both phones play the point; their games send each other moves the whole match): a phone that is heard (heartbeat,
    /// pings) while its game sends nothing has a stuck game, not a lost link. It is told to wake its game, and its opponent sees why
    /// play waits, instead of the CPU quietly taking it over. This phone checks its own game the same way.
    private func watchGames() {
        guard let config = matchConfiguration, config.sport == "tennis", lobby?.phase == .playing, localSeat >= 0, now >= silenceArmedAt else { return }
        for p in config.participants where p.seat >= 0 && p.id != localID && !p.isGuest {
            // only a game that has talked in this match (a match without versus moves never has) and whose phone is heard now
            guard let moved = lastMoveFrom[p.id], now - moved >= Self.gameQuietSeconds,
                  now - (lastHeard[p.id] ?? -Double.infinity) < MultiplayerTuning.silenceSeconds, now >= nextWake[p.id] ?? 0 else { continue }
            nextWake[p.id] = now + Self.gameQuietSeconds
            SportsDiagnostics.write("multiplayer: \(p.id.suffix(6))'s link is up but its game has said nothing for \(String(format: "%.1f", now - moved)) s; waking it")
            var w = packet("wake"); w.matchID = config.matchID; w.lobbyID = config.lobbyID
            try? sendPacket(w, to: [p.id])
            if waitingNotice.insert(p.id).inserted { lastError = "\(Self.waitingGamePrefix)\(p.name)'s game…" }
        }
        // this phone's own game: it has talked in this match and stopped while the app is open
        if lastOwnMove > -Double.infinity, !lastMoveFrom.isEmpty, now - lastOwnMove >= Self.gameQuietSeconds, now >= nextSelfWake, appActive() {
            wakeOwnGame("this phone's game has sent nothing for \(String(format: "%.1f", now - lastOwnMove)) s")
        }
    }
    /// Whether the app is in front (a stuck game in the background is the AwayPolicy's case, not this).
    @ObservationIgnored var appActive: () -> Bool = { UIApplication.shared.applicationState != .background }
    /// This phone's game is up (tests: no Unity), and what it was doing, for the log.
    @ObservationIgnored var gameRunning: () -> Bool = { SportsSession.shared.active }
    @ObservationIgnored var gameState: () -> String = {
        "app=\(UIApplication.shared.applicationState.rawValue) session paused=\(SportsSession.shared.paused) setup=\(SportsSession.shared.setupStage) \(SportsSession.shared.bridgeLine)"
    }
    /// Lets this phone's game run again (tests: counted).
    @ObservationIgnored var resumeRuntime: () -> Void = { SportsRuntime.shared().pause(false) }
    /// Wakes this phone's game: Unity resumed (whatever paused it), the shared start and the latest score asked for again, and the
    /// state that led here written to the log and shared with the other phone.
    private func wakeOwnGame(_ why: String) {
        // (asked by the other phone and noticed here at once: one wake every few seconds whoever asks)
        guard matchConfiguration != nil, gameRunning(), now >= nextSelfWake else { return }
        nextSelfWake = now + Self.gameQuietSeconds
        let state = gameState()
        SportsDiagnostics.write("multiplayer wake: \(why); \(state)")
        shareDiagnostic("woke its game: \(why); \(state)")
        resumeRuntime()
        if !isOwner, scheduledRunAt == 0 { try? sendControl("startRequest") }
        pushRuntime("snapshotRequest")
    }
    /// One line of this phone's account, to the other phones of the running match (at most 4 a second; they write it in their log).
    func shareDiagnostic(_ line: String) {
        guard let config = matchConfiguration, transport != nil, !(transport?.peers.isEmpty ?? true) else { return }
        if now - diagBudget.at >= 1 { diagBudget = (now, 0) }
        guard diagBudget.count < 4 else { return }
        diagBudget.count += 1
        var p = packet("diag", payload: String(line.prefix(1000))); p.matchID = config.matchID; p.lobbyID = config.lobbyID
        try? sendPacket(p, to: nil)
    }

    // MARK: pause and resume, for everyone (11-30, Adnan: "on two phone mode u can't click leave ... it makes no sense rn")

    /// This phone's pause menu opened or closed. The match hears it at once from here, not only through the game: the game says so
    /// too (SportsMultiplayer.Command), but a phone that only controls may have no game running to say it. Same packet, so a repeat is
    /// harmless.
    func setMenuPaused(_ paused: Bool) {
        let screen = lobby?.participants.first { $0.id == localID }?.isCastScreen == true
        guard matchConfiguration != nil, lobby?.phase == .playing, localSeat >= 0 || screen, !sharedPhoneHost else { return }
        if !isOwner { saidAvailable = !paused }
        try? sendControl("availability", payload: paused ? "false" : "true")
    }
    /// Resume for everyone: any player may end a pause, whoever paused it. The leader passes the word to every phone
    /// (`resumeAll`), and each phone that is paused from its own pause menu resumes itself; a phone that is out of the app stays away.
    func resumeEveryone() {
        guard [.calibrating, .playing].contains(lobby?.phase ?? .lobby) else { return }
        SportsDiagnostics.write("multiplayer: resume for everyone")
        try? sendControl("resumeAll")
    }
    /// This phone resumed after the match had let it go: the menu says why.
    func noteDroppedWhilePaused() { lastError = "You were paused too long, so the game went on without you." }
    /// Who asked to resume (their id), heard on this phone; tests read the last one.
    private(set) var lastResumeAsk: String?
    var onResumeAsked: ((String) -> Void)?
    private func resumeAllArrived(from id: String) {
        lastResumeAsk = id
        guard id != localID else { return }
        let name = lobby.flatMap { l in l.participants.first { $0.id == id }.map { l.displayName(of: $0) } } ?? "A player"
        if let onResumeAsked { onResumeAsked(name) } else { SportsSession.shared.resumeAsked(by: name) }
    }
    /// The players who paused the running match on another phone (their pause menu, or out of the app), as every phone shows them.
    static func pausedBy(_ lobby: MultiplayerLobby?, localID: String) -> [String] {
        guard let lobby, lobby.phase == .playing else { return [] }
        return lobby.participants.filter { $0.id != localID && $0.paused == true && $0.connected && ($0.seat >= 0 || $0.isCastScreen) }.map { lobby.displayName(of: $0) }
    }
    /// A Local Play (not a party) guest leaving mid-game: does the game end for everyone? Tennis is one against one, and bowling has no
    /// way to drop a bowler but a CPU copy, so they end when too few are left; golf passes the golfer and plays on.
    static func leaveEndsGame(sport: MultiplayerSport, competitorsLeft: Int, minimum: Int) -> Bool {
        sport != .golf && competitorsLeft < max(2, minimum)
    }
    var pausedByOthers: [String] { Self.pausedBy(lobby, localID: localID) }
    /// A pause holds the whole match (everyone waits): tennis always, and Local Play golf and bowling (`partyHold`). Online golf and
    /// bowling play on, passing the away player's turns (AwayPolicy, 10-18).
    var pauseHoldsEveryone: Bool { lobby?.sport == .tennis || isNearby || lobby?.hasCastScreen == true }

    /// 11-28 (Adnan: a pause "needs to actually work as a pause, especially local"): in a Local Play golf or bowling game, a player
    /// who paused (or left the app) pauses it for everyone until they are back. Online their turns still pass and the others play on;
    /// tennis already holds its match while anyone is away. Read from the lobby every phone has (`paused`, set by the owner from each
    /// phone's availability), so it needs no packets of its own. A phone that drops (not `connected`) lets the game go on as before.
    private(set) var heldBy: [String] = []
    static func partyHold(_ lobby: MultiplayerLobby?, nearby: Bool, running: Bool) -> [String] {
        // (phone casting holds too, over data as well: the screen phone draws everyone's game, so its pause is everyone's)
        guard let lobby, nearby || lobby.hasCastScreen, running, lobby.phase == .playing, lobby.sport == .golf || lobby.sport == .bowling else { return [] }
        return lobby.participants.filter { $0.paused == true && $0.connected && ($0.seat >= 0 || $0.isCastScreen) }.map(\.name)
    }
    private func updatePartyHold() {
        let names = Self.partyHold(lobby, nearby: isNearby, running: matchConfiguration != nil)
        guard names != heldBy else { return }
        heldBy = names
        SportsDiagnostics.write("multiplayer: party hold \(names.isEmpty ? "off" : "by " + names.joined(separator: ", "))")
        SportsSession.shared.setPartyHold(names)
    }
    /// 12-04 (perf audit, M4): one long frame on THIS phone must not look like a dropped player. Its heartbeats and its silence watch
    /// both run from this tick; after a stall the others' packets are still waiting to be read, so the gap is taken off everyone's
    /// silence (their last-heard time moves on by it, never past now). Real time, not the match clock.
    @ObservationIgnored private var lastUpdateUptime: Double = 0
    private func forgiveOwnStall() {
        let up = ProcessInfo.processInfo.systemUptime
        let gap = lastUpdateUptime > 0 ? up - lastUpdateUptime : 0
        lastUpdateUptime = up
        guard gap > MultiplayerTuning.ownStallSeconds, lobby?.phase == .playing, !lastHeard.isEmpty else { return }
        let t = now
        for (id, heard) in lastHeard { lastHeard[id] = min(t, heard + gap) }
        SportsDiagnostics.write("multiplayer: this phone's own tick came \(Int(gap * 1000)) ms late; nobody is judged silent for it")
    }
    /// A match with other phones is on and everyone in it is there (nobody dropped, quiet or away, the host in reach): the app's
    /// background checks wait as they do in a solo match (SportsSession.matchQuiet). Anything amiss, and they run as usual, so a
    /// rejoin or an invitation is never held up.
    var matchLinkSteady: Bool {
        guard let lobby, lobby.phase == .playing, matchConfiguration != nil, let transport else { return false }
        return silent.isEmpty && disconnected.isEmpty && ownerMissingSince == nil && (!transport.peers.isEmpty || sharedPhoneHost)
    }
    func update() {
        forgiveOwnStall()
        updatePartyHold()
        guard let transport else { return }
        gatherTick()
        if matchConfiguration != nil, now >= nextMoveReport { nextMoveReport = now + 10; reportMoves() }
        watchGames()
        // Leave game: asked again each second (a lost request must not keep this phone in the game) until the leader lets it go
        if let left = leftMatch, now >= nextLeaveRequest {
            if isOwner || lobby?.matchID != left || localSeat < 0 { leftMatch = nil }
            else { nextLeaveRequest = now + 1; try? sendControl("return") }
        }
        if let phase = lobby?.phase, [.loading, .calibrating, .playing].contains(phase), now >= nextSetupReport {
            nextSetupReport = now + 1
            let me = lobby?.participants.first { $0.id == localID }
            if me?.loaded == false, let report = localLoadReport { try? sendControl("loaded", payload: report) }
            if me?.calibrated == false, localCalibrationReported { try? sendControl("calibrated") }
            // what this phone last said about being here, again, until the leader's lobby agrees (lost while the link was healing)
            if !isOwner, matchConfiguration != nil, let said = saidAvailable, let me, me.seat >= 0, (me.paused == true) == said {
                try? sendControl("availability", payload: said ? "true" : "false")
            }
            if !isOwner, matchConfiguration != nil, phase == .playing, scheduledRunAt == 0 { try? sendControl("startRequest") }
        }
        // Ping often enough to keep the clock filter fed (5/s in a match, 2/s otherwise). Unreliable, so a lost ping is
        // skipped instead of queueing behind other traffic and arriving late.
        // During tennis setup they go out 10 times a second, so the connection can be graded within two seconds; so do they while a
        // quick match checks its connection before it starts (12-02, QuickDelayGate).
        let fastPings = [.loading, .calibrating].contains(lobby?.phase ?? .lobby) || quickDelayChecked
        if now >= nextPing { nextPing = now + (lobby?.phase == .playing ? 0.2 : fastPings ? MultiplayerTuning.linkPingInterval : 0.5)
            if !isOwner, let owner = lobby?.ownerID { stats.pingsSent += 1; linkWindow.sent(at: now); try? transmit("ping", payload: String(now), reliable: false, to: [owner]) }
        }
        if !isOwner { linkWindow.expire(now: now) }
        if !isOwner, [.loading, .calibrating].contains(lobby?.phase ?? .lobby), localSeat >= 0, now >= nextLinkReport, let owner = lobby?.ownerID {
            nextLinkReport = now + MultiplayerTuning.linkReportInterval
            try? transmit("link", payload: linkWindow.report, reliable: false, to: [owner])
        }
        // 12-02: in the lobby too, for the round trip it shows by each player (and quick play's check, 4 times a second)
        else if !isOwner, lobby?.phase == .lobby, now >= nextLinkReport, let owner = lobby?.ownerID {
            nextLinkReport = now + (quickDelayChecked ? MultiplayerTuning.linkReportInterval : 1)
            try? transmit("link", payload: linkWindow.report, reliable: false, to: [owner])
        }
        quickAloneTick()
        // A competitor's phone tells the owner it is still there, 10 times a second during play.
        if !isOwner, lobby?.phase == .playing, localSeat >= 0, now >= nextHeartbeat, let owner = lobby?.ownerID {
            nextHeartbeat = now + MultiplayerTuning.heartbeatInterval
            try? transmit("hb", reliable: false, to: [owner])
        }
        if now >= nextHello { nextHello = now + 1
            // A phone not in the lobby keeps saying hello: its first one can go out before the connection to the host is up, and a
            // lobby that arrived before the host heard it does not list it (2026-10-25: neither phone ever saw the other).
            if lobby == nil || (!isOwner && lobby?.participants.contains(where: { $0.id == localID }) != true) {
                try? broadcast("hello", payload: (try? json(identity())) ?? "")
            }
            // ...and the host keeps sending its lobby to a connected phone it does not list yet, so that phone has a host to talk to
            if isOwner, joiningPeers > 0, lobby?.phase == .lobby { publishLobby() }
            pruneDroppedMembers()
        }
        if isOwner {
            // (one shared phone loads on its own: there is nobody to wait for, so no "keep waiting or leave" choice)
            if lobby?.phase == .loading, !loadingNeedsDecision, !sharedPhoneHost, now - loadingStarted >= 20 {
                loadingNeedsDecision = true
                try? broadcast("loadTimeout")
            }
            // A competitor we have heard nothing from pauses the match for everyone until it is heard again. Apple only
            // reports a disconnect after a while, and meanwhile the opponent would keep scoring.
            if lobby?.phase == .playing, now >= silenceArmedAt {
                for p in lobby!.participants where p.seat >= 0 && p.connected && !p.isGuest && p.id != localID {
                    guard disconnected[p.id] == nil, silent[p.id] == nil else { continue }
                    if now - (lastHeard[p.id] ?? now) >= MultiplayerTuning.silenceSeconds {
                        silent[p.id] = 0; disconnected[p.id] = now; stats.silences += 1
                        try? broadcast("suspend", payload: p.id); pushRuntime("suspend", payload: p.id)
                    }
                }
            }
            // A guest whose reports stopped arriving is no longer known to be steady.
            if [.loading, .calibrating].contains(lobby?.phase ?? .lobby) {
                for (id, heard) in linkHeardAt where now - heard > 1.0 {
                    linkHeardAt.removeValue(forKey: id); linkSteadySince[id] = nil
                    if let i = lobby?.participants.firstIndex(where: { $0.id == id }), lobby!.participants[i].linkOK { lobby!.participants[i].linkOK = false; lobby?.revision += 1; publishLobby() }
                }
            }
            // Setup that drags on is mentioned to everyone (nobody is forced to wait: Leave is always on screen).
            if lobby?.phase == .calibrating, !calibrationNoticed, now - calibrationStarted >= MultiplayerTuning.calibrationNoticeSeconds {
                calibrationNoticed = true
                let waiting = lobby!.competitors.filter { !$0.calibrated }.map(\.name)
                if !waiting.isEmpty {
                    let text = "\(Self.slowSetupNoticePrefix)\(waiting.joined(separator: " and ")) to finish setting up."
                    lastError = text; try? broadcast("notice", payload: text)
                }
            }
            // A dropped connection gets 15 s; a player who came back mid-match and has to point at the TV again gets longer.
            // (never this phone: a host whose own pause ran long would turn its own player into a CPU; its game waits, and anyone can resume it)
            for (id, since) in disconnected where id != localID && now - since >= dropAfter(id) {
                SportsDiagnostics.write("multiplayer dropped \(id == localID ? "this phone" : String(id.prefix(8))) after \(Int(now - since)) s paused or silent")
                disconnected.removeValue(forKey: id); silent.removeValue(forKey: id); awaitingCalibration.remove(id); stats.drops += 1; try? broadcast("drop", payload: id); pushRuntime("drop", payload: id)
                if let i = lobby?.participants.firstIndex(where: { $0.id == id }) { lobby!.participants[i].seat = -1; lobby!.participants[i].connected = id == localID || transport.peers.contains(id) }
                lobby?.revision += 1; publishLobby()
                abortSetupIfShort()
            }
        }
        // Tennis: a guest watches the owner as the owner watches it (the owner's poses or snapshots never stop during play). A quiet
        // owner holds this phone's game; it resumes after resumeBeats packets (quietPeerHeard).
        if !isOwner, lobby?.phase == .playing, lobby?.sport == .tennis, localSeat >= 0, now >= silenceArmedAt, let owner = lobby?.ownerID,
           silent[owner] == nil, now - (lastHeard[owner] ?? now) >= MultiplayerTuning.silenceSeconds {
            silent[owner] = 0; stats.silences += 1; pushRuntime("suspend", payload: owner)
            SportsDiagnostics.write("multiplayer owner silent \(String(format: "%.1f", now - (lastHeard[owner] ?? now))) s; holding")
        }
        // A guest whose host has been gone from the match for the whole away limit: the match is over.
        if !isOwner, !nearbyPhones, let since = ownerMissingSince, now - since >= MultiplayerTuning.awayLimitSeconds {
            ownerMissingSince = nil
            if lobby?.phase == .playing { let screen = lobby?.hasCastScreen == true; lobby?.phase = .interrupted; stopRuntime(); lastError = screen ? "The screen phone was away too long, so the game ended." : "The host was away too long, so the match ended." }
        }
        for _ in 0..<64 {
            guard let text = runtimePoll() else { break }
            #if DEBUG
            if proofRecording, let raw = try? JSONSerialization.jsonObject(with:Data(text.utf8)) as? [String:Any],let kind=raw["kind"] as? String,proofKinds.insert(kind).inserted { OnlineLobbyProofDriver.event("runtime-output",text) }
            #endif
            guard let data = text.data(using: .utf8), let outgoing = try? decoder.decode(MultiplayerPacket.self, from: data) else { continue }
            // The bridge dropped packets it had no room for (it never refuses a match's traffic any more). Logged only: ending the
            // match here was what ejected guests. A lost versus call is caught by the next point's ready check (score and point number).
            if outgoing.kind == "bridgeError" {
                SportsDiagnostics.write("multiplayer bridge overflow during \(matchConfiguration == nil ? "no match" : "a match"): \(outgoing.payload)")
                continue
            }
            guard outgoing.matchID == (matchConfiguration?.matchID ?? lobby?.matchID) else { if outgoing.kind == "peer" { moves.drop("from another match") }; continue }
            if outgoing.kind == "stats" { SportsDiagnostics.write("unity network stats: \(outgoing.payload)"); shareDiagnostic("unity network stats: \(outgoing.payload)"); continue }
            do {
                if outgoing.kind == "availability" { if !isOwner { saidAvailable = outgoing.payload != "false" }; try sendControl("availability", payload: outgoing.payload) }
                else if outgoing.kind == "peer" {
                    // to every other phone in the match (the other player; on one shared TV, the phone drawing it). Seated in the running
                    // match is what counts, not this phone's copy of the lobby.
                    guard let config = matchConfiguration, (config.participants.first { $0.id == localID }?.seat ?? -1) >= 0 else {
                        moves.drop("this phone is not seated in the match"); continue
                    }
                    var p = packet("peer", payload: outgoing.payload, reliable: outgoing.reliable); p.lobbyID = config.lobbyID; p.matchID = config.matchID
                    lastOwnMove = now
                    do { try sendPacket(p, to: nil); moves.sent += 1 } catch { moves.sendFailed += 1 }
                }
                else if outgoing.kind == "input" {
                    guard localSeat >= 0, lobby?.phase == .playing else { continue }
                    if isOwner { var p = packet("input", payload: outgoing.payload, reliable: outgoing.reliable); p.sender = localID; pushRuntimePacket(p) }
                    else { try transmit("input", payload: outgoing.payload, reliable: outgoing.reliable, to: [lobby!.ownerID]) }
                } else if isOwner, ["snapshot","golfShot","result"].contains(outgoing.kind) {
                    try sendPacket(packet(outgoing.kind, payload: outgoing.payload, reliable: outgoing.reliable), to: nil)
                    #if DEBUG
                    if proofRecording && outgoing.kind == "snapshot" { proofSnapshot=outgoing.payload }
                    #endif
                    if outgoing.kind == "result" { rememberResult(outgoing.payload); lobby?.phase = .results; lobby?.revision += 1; publishLobby(); onResult?(outgoing.payload) }
                }
            } catch { lastError = error.localizedDescription }
        }
    }
}

/// Pass the phone: every player is on this phone, so the lobby needs no network at all (no listener, no Local Network
/// permission, nobody else can join). Messages go nowhere; the host plays the round on this phone.
@MainActor final class SharedPhoneTransport: MultiplayerTransport {
    let localID = UUID().uuidString
    var peers: [String] { [] }
    var onData: ((Data,String)->Void)?
    var onPeersChanged: (()->Void)?
    var onError: ((Error)->Void)?
    func send(_ data:Data,to peers:[String]?,reliable:Bool) throws { }
    func disconnect() { }
}

/// No sockets or Game Center: a deterministic party for screenshots and animation checks.
@MainActor private final class LobbyMockTransport: MultiplayerTransport {
    let localID = "00000000-0000-0000-0000-000000000001"
    var peers: [String] { [] }
    var onData: ((Data,String)->Void)?
    var onPeersChanged: (()->Void)?
    var onError: ((Error)->Void)?
    func send(_ data:Data,to peers:[String]?,reliable:Bool) throws { }
    func disconnect() { }
}

extension MultiplayerService {
    func enableMock(count: Int, player: Player) throws {
        leave(); setIdentity(name:player.name,female:player.standardFemale,left:player.handedness == .left,loadout:player.multiplayerLoadout)
        try host(using:LobbyMockTransport())
        let names = ["Sam","Maya","Leo"]
        for i in 1..<max(1,min(4,count)) {
            var p = Player(name:names[i-1],colorIndex:i,handedness:i == 2 ? .left : .right)
            p.standardFemale = i % 2 == 1; p.setSkin(Double(i) * 0.23)
            p.setOutfitHex("shirt",["D3F34B","FF6B4A","34435A"][i-1]); p.setOutfitHex("shorts",i == 2 ? "101D35" : "FAF8F3")
            try lobby?.add(MultiplayerParticipant(id:String(format:"00000000-0000-0000-0000-%012d",i+1),name:p.name,ready:i != 1,hasScreen:true,female:p.standardFemale,left:p.handedness == .left,loadout:p.multiplayerLoadout))
        }
        lobby?.participants[0].hasScreen = true
        lobby?.revision += 1; publishLobby()
    }
    #if DEBUG
    func mockState(phase:MultiplayerPhase, ready:Bool = false, disconnected:Bool = false, paused:Bool = false, spectator:Bool = false, guest:Bool = false, error:String? = nil) {
        guard transport is LobbyMockTransport else { return }
        lobby?.phase = phase
        if phase == .loading { loadingStarted = now; loadingNeedsDecision = false }
        lastError = error
        if guest, let peer = lobby?.participants.first(where:{ $0.id != localID }) { lobby?.ownerID = peer.id }
        for i in lobby!.participants.indices { lobby!.participants[i].ready = ready; lobby!.participants[i].loaded = i % 2 == 0; lobby!.participants[i].calibrated = phase == .playing || phase == .results }
        if lobby!.participants.count > 1 { lobby!.participants[1].connected = !disconnected; lobby!.participants[1].paused = paused }
        if spectator { lobby!.participants[0].seat = -1 }
        lobby?.revision += 1
    }
    /// Tests: one TV for two phones. The other player's phone has it (and is at `otherStep` of its setup); this one is a controller.
    func mockOneTV(otherStep: String?, mineHasTV: Bool = false) {
        guard transport is LobbyMockTransport, lobby != nil else { return }
        for i in lobby!.participants.indices {
            let local = lobby!.participants[i].id == localID, tv = local == mineHasTV
            lobby!.participants[i].view = tv ? .split : .controllerOnly; lobby!.participants[i].hasScreen = tv
            if !local { lobby!.participants[i].setupStep = otherStep }
        }
        lobby?.revision += 1
    }
    /// Tests: what a background Nearby browse found.
    func debugSetDiscovered(_ lobbies: [LocalMultiplayerTransport.DiscoveredLobby]) { discoveredLobbies = lobbies }
    /// Tests: iOS refused Local Network (the browse or host saw the policy error).
    func debugSetLocalNetworkDenied(_ on: Bool) { localNetworkDenied = on }
    func mockNearby() {
        discoveredLobbies = [LocalMultiplayerTransport.DiscoveredLobby(id:"proof-nearby",name:"Sam",endpoint:.service(name:"Sam",type:"_partysports._tcp",domain:"local.",interface:nil),sport:"golf",players:3)]
    }
    func mockStartCountdown() {
        guard transport is LobbyMockTransport else { return }
        lobby?.phase = .playing; scheduledRunAt = networkTime + 3
        for i in lobby!.participants.indices { lobby!.participants[i].loaded = true; lobby!.participants[i].calibrated = true }
    }
    #endif
}

#if DEBUG
extension MultiplayerService {
    func breakProofConnection() { transport?.disconnect() }
    func addProofSpectators() throws {
        try requireOwnerIdle()
        for (i,name) in ["Maya","Leo"].enumerated() {
            let id="lobby-proof-\(i)";if lobby!.participants.contains(where:{$0.id==id}) {continue}
            var p=Player(name:name,colorIndex:i+2);p.standardFemale=i == 0;p.setSkin(Double(i)*0.6+0.1);p.setOutfitHex("shirt",i == 0 ? "D3F34B" : "34435A")
            try lobby?.add(MultiplayerParticipant(id:id,name:name,seat:-1,ready:true,female:p.standardFemale,loadout:p.multiplayerLoadout));proofPeers.insert(id)
        }
        for i in lobby!.participants.indices where proofPeers.contains(lobby!.participants[i].id) { lobby!.participants[i].seat = -1 }
        lobby?.revision+=1;publishLobby()
    }
    func removeProofSpectator() { guard isOwner else {return};lobby?.participants.removeAll { $0.id == "lobby-proof-1" };proofPeers.remove("lobby-proof-1");lobby?.revision+=1;publishLobby() }
    func sendProofInput(_ input:[String:Any]) throws {
        guard lobby?.phase == .playing,localSeat>=0 else { return }
        let payload=String(decoding:try JSONSerialization.data(withJSONObject:input),as:UTF8.self)
        if isOwner { pushRuntimePacket(packet("input",payload:payload)) } else { try transmit("input",payload:payload,to:[lobby!.ownerID]) }
    }
}
#endif
