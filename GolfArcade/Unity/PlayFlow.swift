import SwiftUI
import UIKit

// MARK: - PLAY flow (12-04)
//
// Adnan 12-02: "someone clicks play, then they are met with the choice of phone only, phone to phone, or phone to screen (tv/laptop),
// then they are asked what sport, then they are met with the game modes. game modes will be either exhibition (solo), quick play online
// or play vs friends. then if someone has ppl in their lobby, some stuff will be locked obviously. but ppl in a lobby can still do quick
// match vs other ppl online, can play vs each other, etc."
//
// PLAY on the menu (Unity's MenuHud, on the TV or on the phone's own screen) still goes to its Sport screen; the phone sees that screen
// come up (menuScreen "sport") and opens this flow over it instead: step 1 how you play, step 2 the sport, step 3 the modes. The flow is
// drawn here, in SwiftUI: over the whole phone with no TV (upright or sideways), and with a TV in a window over the TV's picture while
// the phone shows an arrow pad + Select + Back (PlayFlowRemote). A picked mode hands over to what already plays it: the TV's own match
// setup (MenuSetup: exhibition, local play), a station (quick play, a party game, phone casting, tennis nearby), or a new party mode.
// The first PLAY of all (the onboarding's Tutorial) is left to the menu as before: the flow only opens once onboarding is done.

/// Step 1: how the game is seen and played.
enum PlayDevice: String, CaseIterable, Identifiable {
    case phoneOnly, phoneToPhone, phoneToScreen
    var id: String { rawValue }
    var title: String {
        switch self { case .phoneOnly: "Phone only"; case .phoneToPhone: "Phone to phone"; case .phoneToScreen: "Phone to screen" }
    }
    var line: String {
        switch self {
        case .phoneOnly: "No TV. Play right here in your hand"
        case .phoneToPhone: "Friends' phones together, one can be the screen"
        case .phoneToScreen: "Your TV or laptop is the screen"
        }
    }
    var icon: String {
        switch self { case .phoneOnly: "iphone"; case .phoneToPhone: "iphone.gen3.radiowaves.left.and.right"; case .phoneToScreen: "tv" }
    }
    /// Tennis needs a bigger screen (11-20: not phone only, not phone casting).
    var playsTennis: Bool { self == .phoneToScreen }
}

/// One entry on a step: what it is, and why it is locked (nil = open).
struct PlayOption: Identifiable, Equatable {
    enum Action: Equatable {
        case device(PlayDevice)
        case sport(Sport)
        case daily, training
        /// The TV's own match setup for a bay (MenuSetup).
        case setup(String)
        /// LOCAL PLAY (golf / bowling): everyone on this one phone (false), or friends' phones nearby (true).
        case local(MultiplayerSport, everyonesPhone: Bool?)
        /// A station: an online bench (quick match alone, the party's game with friends), phone casting, tennis nearby.
        case station(String)
        /// Quick match with the friends in your party against other players online.
        case partyQuick(MultiplayerSport)
        case elimination(MultiplayerSport)
        case tournament
        /// 12-04: you + a friend (two phones, one TV) in a local draw of 8 with CPUs
        case tournamentPair
        case invite
    }
    let id: String
    let title: String
    let line: String
    let icon: String
    let action: Action
    var lock: String?
    var enabled: Bool { lock == nil }
}

/// What the flow's locks depend on. `live()` reads the app; tests build their own.
struct PlayContext: Equatable {
    /// Friends (people, not guests) in this phone's party.
    var partyFriends = 0
    /// This phone drives the menu (no party, or the party's leader).
    var leader = true
    var displayConnected = false
    /// A sport's games wait for its lesson (or a skip) first.
    var lessonFirst: Set<Sport> = []
    /// Party modes another chat builds (PlayFlowModes): false = not in this build yet.
    var partyQuickMatch = false
    var elimination = false
    var tournament = false
    var hasParty: Bool { partyFriends > 0 }

    @MainActor static func live() -> PlayContext {
        let hub = HubSession.shared, service = hub.partyService
        let friends = service.lobby?.participants.filter { !$0.isGuest && $0.id != service.localID }.count ?? 0
        return PlayContext(partyFriends: service.isParty || friends > 0 ? friends : 0, leader: hub.menuLeader, displayConnected: SportsSession.shared.displayConnected,
                           lessonFirst: Set([Sport.golf, .tennis, .bowling].filter { OnboardingFlow.shared.needsLesson($0) }),
                           partyQuickMatch: PlayFlowModes.partyQuickMatch != nil, elimination: PlayFlowModes.elimination != nil,
                           tournament: PlayFlowModes.tournament != nil)
    }
}

/// The party modes built by the mega patch's agent D (elimination golf + bowling, tennis tournaments, quick play with a party).
/// D's launch calls are wired here (see work/COORDINATION_mega-1204.md, Contracts); an entry whose call is nil shows "Coming soon".
@MainActor
enum PlayFlowModes {
    /// Your party (2+) searches quick play together, against other players online.
    /// 12-04: the party's online bench for the sport, then MultiplayerService.partyQuickMatch (the owner fills the empty seats with
    /// players searching online; members follow the owner).
    static var partyQuickMatch: (@MainActor (MultiplayerSport) -> Void)? = { sport in
        let hub = HubSession.shared, service = hub.partyService
        PlayFlow.unity("menuGo", "home")
        hub.useStation("bay-\(sport.rawValue)-online")   // (sets the party's sport first, as elimination does)
        if HubSession.partyBays.contains("bay-\(sport.rawValue)-online"), PartyModes.lobbyMode != nil { try? PartyModes.setLobbyMode(nil) }
        Task { @MainActor in
            do { try await service.partyQuickMatch(sport) }
            catch is CancellationError {}
            catch { hub.notice = error.localizedDescription; hub.toast(hub.notice) }
        }
    }
    /// Elimination golf or bowling (PartyModes, agent D): alone, this phone + 7 bots at once; with your party, the party's next game is
    /// elimination (bots fill the empty seats to 8) and the party's game bay runs its ready check as usual.
    static var elimination: (@MainActor (MultiplayerSport) -> Void)? = { sport in
        let hub = HubSession.shared
        let mode: PartyMode = sport == .golf ? .eliminationGolf : .eliminationBowling
        do {
            if hub.party != nil {
                PlayFlow.unity("menuGo", "home")
                hub.useStation(sport == .golf ? "bay-golf-online" : "bay-bowling-online")   // (sets the party's sport first)
                try PartyModes.setLobbyMode(mode)
            } else if sport == .golf { try PartyModes.startEliminationGolf() }
            else { try PartyModes.startEliminationBowling() }
        } catch {
            hub.notice = error.localizedDescription; hub.toast(hub.notice)
        }
    }
    /// A tennis tournament (TennisTournament.swift, agent D): alone, a draw of 8 with CPUs, played match by match (PLAY → Tennis →
    /// Tournament again carries on with the next round); with your party, the party's people in a draw of 4, 8 or 16 (byes fill it),
    /// each match seated in the party's game bay.
    static var tournament: (@MainActor () -> Void)? = { TennisBracketOverlay.showThen { startTournament() } }   // 12-04: the bracket first

    static func startTournament(pair: Bool = false) {
        let hub = HubSession.shared, play = TennisTournamentPlay.shared
        do {
            if let lobby = hub.party {
                let people = lobby.participants.filter { !$0.isGuest }.map { TennisTournament.Entrant(id: $0.id, name: $0.name) }
                let size = TennisTournament.sizes.first { $0 >= people.count } ?? 16
                if play.current?.venue != .friends || play.current?.isComplete != false || play.current?.nextMatch == nil {
                    play.begin(try TennisTournament.create(size: size, entrants: Array(people.prefix(16)), venue: .friends))
                }
                PlayFlow.unity("menuGo", "home")
                hub.useStation("bay-tennis-online")
                if PartyModes.lobbyMode != nil { try? PartyModes.setLobbyMode(nil) }
                try play.launchPartyMatch()
                return
            }
            // alone: carry on with the draw you are in, or a new one (you and seven CPUs)
            // TOURNAMENT FOR 2 (12-04): you + a friend in the draw; a draw with the other number of people starts over
            let humans = play.current?.entrants.filter { !$0.cpu }.count ?? 0
            if play.current?.venue != .local || play.current?.isComplete != false || play.current?.nextLaunch == nil || (pair ? humans < 2 : humans > 1) {
                let me = SportsSession.shared.players.indices.contains(SportsSession.shared.playerIndex) ? SportsSession.shared.players[SportsSession.shared.playerIndex].name : "You"
                var people = [TennisTournament.Entrant(id: "me", name: me)]
                if pair { people.append(TennisTournament.Entrant(id: "p2", name: "Player 2")) }
                play.begin(try TennisTournament.create(size: 8, entrants: people, venue: .local))
            }
            if case .localPair? = play.nextLaunch() {
                // two people on one TV: the two-phones nearby tennis lobby, the result moves the bracket on (TennisTournamentPlay)
                let menu = TennisMenu.shared
                menu.online.identity(menu)
                try play.launchLocalPair()
                menu.openFromPlaza(.online(.lobby))
                return
            }
            guard case let .vsCPU(launch, _, _)? = play.nextLaunch() else { return }
            var match = launch; match.tournament = true
            hub.startFromMenu("bay-tennis-exhibition") {
                TennisMenu.shared.openFromPlaza(.exhibition); TennisMenu.shared.begin(match, skipMap: true)
            }
        } catch {
            hub.notice = error.localizedDescription; hub.toast(hub.notice)
        }
    }
    /// The tournament entry's line: where your draw stands.
    static var tournamentLine: String? {
        guard let t = TennisTournamentPlay.shared.current, t.venue == .local, !t.isComplete, let m = t.nextMatch,
              t.roundTitles.indices.contains(m.round) else { return nil }
        return "Continue your draw: " + t.roundTitles[m.round]
    }
}

@MainActor @Observable
final class PlayFlow {
    static let shared = PlayFlow()

    enum Step: Int { case device = 1, sport = 2, mode = 3 }
    /// The flow is up (over the menu).
    private(set) var open = false
    private(set) var step: Step = .device
    private(set) var device: PlayDevice
    private(set) var sport: Sport = .golf
    /// The lit entry on the current step (the arrow pad moves it; Select presses it; a finger presses one directly).
    private(set) var focus = 0
    /// A short line under the list: why a press was refused, or what happens next.
    private(set) var notice = ""
    /// Bumped on a refused press (the lit entry shakes).
    private(set) var refusals = 0
    /// Tests: the context instead of the app's.
    @ObservationIgnored var context: () -> PlayContext = { PlayContext.live() }
    /// What a picked entry does (tests record instead).
    @ObservationIgnored var perform: (PlayOption.Action) -> Void = { PlayFlow.run($0) }
    /// Kill switch: `defaults write … playflow.off -bool YES` gives the old PLAY (the menu's own Sport and Modes screens).
    static var enabled: Bool { !UserDefaults.standard.bool(forKey: "playflow.off") }
    static let deviceKey = "playflow.device.v1"
    /// Reopen on the modes after a station closes (quick play cancelled, phone casting closed), not back at step 1.
    @ObservationIgnored private var resumeOnStationClose = false

    init() {
        device = UserDefaults.standard.string(forKey: Self.deviceKey).flatMap(PlayDevice.init(rawValue:)) ?? .phoneToScreen
    }

    // MARK: the entries

    static func devices(_ c: PlayContext) -> [PlayOption] {
        PlayDevice.allCases.map { d in
            var line = d.line
            if d == .phoneToScreen, !c.displayConnected { line = "Your TV or laptop is the screen. Connect it any time" }
            return PlayOption(id: "device-" + d.rawValue, title: d.title, line: line, icon: d.icon, action: .device(d))
        }
    }

    static let partyLock = "Your party is here: play together"
    static let tennisLock = "Tennis needs a TV or laptop screen"

    static func sports(_ device: PlayDevice, _ c: PlayContext) -> [PlayOption] {
        let daily = DailyHoleInOne.shared.playedToday ? "Today's done: see the world board" : "Today's Hole in One, one go a day"
        return [
            PlayOption(id: "sport-daily", title: "Daily Challenges", line: daily, icon: "calendar", action: .daily, lock: c.hasParty ? partyLock : nil),
            PlayOption(id: "sport-tennis", title: "Tennis", line: c.lessonFirst.contains(.tennis) ? "Lesson first, or skip it" : "Serve, rally, and take the set",
                       icon: "figure.tennis", action: .sport(.tennis), lock: device.playsTennis ? nil : tennisLock),
            PlayOption(id: "sport-golf", title: "Golf", line: c.lessonFirst.contains(.golf) ? "Lesson first, or skip it" : "Chase par, chase your friends",
                       icon: "figure.golf", action: .sport(.golf)),
            PlayOption(id: "sport-bowling", title: "Bowling", line: c.lessonFirst.contains(.bowling) ? "Lesson first, or skip it" : "Ten frames, one perfect 300",
                       icon: "figure.bowling", action: .sport(.bowling)),
            PlayOption(id: "sport-training", title: "Training", line: "Lessons and the coach", icon: "graduationcap.fill", action: .training,
                       lock: c.hasParty ? partyLock : nil)
        ]
    }

    /// Step 3. Exhibition (solo), Quick Play Online and Play vs Friends on every sport, plus what fits the way you play.
    static func modes(_ device: PlayDevice, _ sport: Sport, _ c: PlayContext) -> [PlayOption] {
        let soon = "Coming soon"
        guard let ms = MultiplayerSport(rawValue: sport.rawValue) else { return [] }
        if sport == .tennis {
            let noScreen = device.playsTennis ? (c.displayConnected ? nil : "Connect your TV or laptop first") : tennisLock
            return [
                PlayOption(id: "mode-exhibition", title: "Exhibition", line: "Solo: pick your rival, set the rules", icon: "person.fill",
                           action: .setup("bay-tennis-exhibition"), lock: noScreen ?? (c.hasParty ? partyLock : nil)),
                quick(ms, c, line: c.hasParty ? "Your party against players online" : "Players near you, best of 3 games", lock: noScreen),
                PlayOption(id: "mode-friends", title: "Play vs Friends", line: c.hasParty ? "Your party, one court" : "Two phones, one TV, one court",
                           icon: "person.2.fill", action: c.hasParty ? .station("bay-tennis-online") : .station(HubSession.nearbyBay), lock: noScreen),
                PlayOption(id: "mode-tournament", title: "Tournament", line: c.hasParty ? "Your party in a knockout draw, up to 16" : PlayFlowModes.tournamentLine ?? "Knockout draw of 8, you against CPUs", icon: "trophy.fill",
                           action: .tournament, lock: noScreen ?? (c.tournament ? nil : soon)),
                PlayOption(id: "mode-tournament-2", title: "Tournament for 2", line: "You and a friend in a draw of 8, two phones, one TV", icon: "person.2.circle.fill",
                           action: .tournamentPair, lock: noScreen ?? (c.hasParty ? partyLock : nil))
            ]
        }
        let golf = sport == .golf
        var list: [PlayOption] = [
            PlayOption(id: "mode-exhibition", title: "Exhibition", line: golf ? "Solo: your pace, nine holes or eighteen" : "Solo: face a CPU, rookie to pro",
                       icon: "person.fill", action: .setup(golf ? "bay-golf-round" : "bay-bowling-exhibition"), lock: c.hasParty ? partyLock : nil),
            quick(ms, c, line: c.hasParty ? "Your party against players online" : golf ? "Everyone tees off at once, up to 8" : "Ten frames, up to 8 players", lock: nil)
        ]
        // Play vs Friends: your party's game (everyone on their own phone) or, alone, friends in the room
        let friendsLine: String, friendsAction: PlayOption.Action
        if c.hasParty { friendsLine = "Your party, everyone on their own phone"; friendsAction = .station(golf ? "bay-golf-online" : "bay-bowling-online") }
        else {
            switch device {
            case .phoneOnly: friendsLine = "Pass this phone round, 2 to 4 players"; friendsAction = .local(ms, everyonesPhone: false)
            case .phoneToPhone: friendsLine = "Friends nearby join from their phones"; friendsAction = .local(ms, everyonesPhone: true)
            case .phoneToScreen: friendsLine = "Friends in the room: pass yours or join on theirs"; friendsAction = .local(ms, everyonesPhone: nil)
            }
        }
        list.append(PlayOption(id: "mode-friends", title: "Play vs Friends", line: friendsLine, icon: "person.2.fill", action: friendsAction))
        if device == .phoneToPhone {
            list.append(PlayOption(id: "mode-cast", title: "Phone Screen", line: golf ? "This phone is the screen, friends' phones play" : "This phone is the screen, friends' phones bowl",
                                   icon: "iphone.landscape", action: .station(golf ? "bay-golf-cast" : "bay-bowling-cast"), lock: c.hasParty ? partyLock : nil))
        }
        list.append(PlayOption(id: "mode-elimination", title: "Elimination", line: golf ? "Lowest score each hole is out" : "Lowest frame is out, last bowler wins",
                               icon: "flag.checkered", action: .elimination(ms), lock: c.elimination ? nil : soon))
        return list
    }

    private static func quick(_ ms: MultiplayerSport, _ c: PlayContext, line: String, lock: String?) -> PlayOption {
        // with friends here the party searches together (agent D's party quick match); alone, the online bench's quick match
        let action: PlayOption.Action = c.hasParty ? .partyQuick(ms) : .station("bay-\(ms.rawValue)-online")
        let partyLock = c.hasParty && !c.partyQuickMatch ? "Party quick play: coming soon" : nil
        return PlayOption(id: "mode-quick", title: "Quick Play Online", line: line, icon: "globe", action: action, lock: lock ?? partyLock)
    }

    /// The entries on the step showing now.
    var options: [PlayOption] { options(context()) }
    func options(_ c: PlayContext) -> [PlayOption] {
        switch step {
        case .device: Self.devices(c)
        case .sport: Self.sports(device, c)
        case .mode: Self.modes(device, sport, c)
        }
    }
    var title: String {
        switch step { case .device: "How are you playing?"; case .sport: "Pick a sport"; case .mode: sport.title.capitalized }
    }
    /// The picks so far ("Phone to screen · Golf").
    var trail: String {
        switch step { case .device: ""; case .sport: device.title; case .mode: device.title + " · " + sport.title.capitalized }
    }
    var lit: PlayOption? { let o = options; return o.indices.contains(focus) ? o[focus] : nil }

    // MARK: open, steps, input

    /// PLAY: step 1, the device lit as last time (a TV just connected: Phone to screen).
    func begin(at start: Step = .device, sport: Sport? = nil) {
        if let sport { self.sport = sport }
        if start == .device, context().displayConnected, device == .phoneOnly { device = .phoneToScreen }
        open = true; notice = ""; resumeOnStationClose = false
        go(start)
        PlayFlowTV.shared.sync()
    }
    func close() {
        guard open else { return }
        open = false; notice = ""
        PlayFlowTV.shared.sync()
    }
    private func go(_ next: Step) {
        step = next; notice = ""
        let list = options
        switch next {
        case .device: focus = list.firstIndex { $0.action == .device(device) } ?? 0
        case .sport: focus = list.firstIndex { $0.action == .sport(sport) && $0.enabled } ?? list.firstIndex { $0.enabled } ?? 0
        case .mode: focus = list.firstIndex { $0.enabled } ?? 0
        }
    }
    /// Arrows: up / down step through the list (left / right too, for a remote held sideways).
    func move(_ direction: String) {
        let count = options.count
        guard count > 0 else { return }
        let step = direction == "up" || direction == "left" ? -1 : 1
        focus = (focus + step + count) % count
        notice = ""
    }
    /// Select: press the lit entry.
    func select() { if let lit { choose(lit.id) } }
    /// A finger on an entry, or Select.
    func choose(_ id: String) {
        let list = options
        guard let index = list.firstIndex(where: { $0.id == id }) else { return }
        focus = index
        let option = list[index]
        if let lock = option.lock { notice = lock; refusals += 1; return }
        switch option.action {
        case .device(let d):
            device = d; UserDefaults.standard.set(d.rawValue, forKey: Self.deviceKey)
            go(.sport)
        case .sport(let s):
            sport = s
            // a sport whose lesson comes first asks (lesson or skip) before its modes, as its modes screen did
            if context().lessonFirst.contains(s) { perform(.sport(s)); return }
            go(.mode)
        default:
            resumeOnStationClose = { if case .station = option.action { return true }; return false }()
            close()
            perform(option.action)
        }
    }
    /// Back: one step back; from step 1 the flow closes and the menu is back on Home.
    func back() {
        switch step {
        case .device: close(); Self.unity("menuGo", "home")
        case .sport: go(.device)
        case .mode: go(.sport)
        }
    }
    /// A gated sport's Skip: on to its modes.
    func showModes(_ sport: Sport) { self.sport = sport; if !open { open = true; PlayFlowTV.shared.sync() }; go(.mode) }

    // MARK: the menu around it

    /// The menu changed screen (Unity's menuScreen). PLAY lands on "sport": the flow opens there. A sport's modes screen (Back from its
    /// match setup, or a lesson skipped from the menu's own gate) opens the flow on that sport's modes. Anything else is the menu's own.
    func menuScreenChanged(_ screen: String, onboardingDone: Bool, matchActive: Bool) {
        guard Self.enabled, onboardingDone, !matchActive, context().leader else { return }
        // (the menu goes back to Home under the flow: the line-up stands clear behind it, and no old list shows through)
        if screen == "sport" { if !open { begin(at: resumeAt ?? .device) }; resumeAt = nil; Self.unity("menuGo", "home") }
        else if screen.hasPrefix("modes:"), let s = Sport(rawValue: String(screen.dropFirst(6))) { begin(at: .mode, sport: s); Self.unity("menuGo", "home") }
        else if open, screen == "locker" || screen == "shop" || screen == "feedback" { close() }
    }
    /// Daily Challenges / Training are the menu's own screens: their Back lands on "sport", which reopens the flow on step 2.
    @ObservationIgnored private var resumeAt: Step?
    /// A station closed (its panel's Close / Cancel) with no game started: back on the modes it came from.
    func stationClosed(matchActive: Bool) {
        guard resumeOnStationClose else { return }
        resumeOnStationClose = false
        if !matchActive, Self.enabled, context().leader { begin(at: .mode) }
    }
    /// A match began (or the menu went away): nothing to resume.
    func matchStarted() { resumeOnStationClose = false; resumeAt = nil; close() }

    // MARK: what each entry does

    /// The real actions (tests swap `perform`).
    static func run(_ action: PlayOption.Action) {
        let hub = HubSession.shared
        switch action {
        case .device, .sport(.football), .sport(.boxing): break
        case .sport(let s):
            // lesson or skip (the play-safe card); Skip goes on to this sport's modes
            OnboardingFlow.shared.gate(s) { PlayFlow.shared.showModes(s) }
        case .daily:
            shared.resumeAt = .sport
            hub.openDailyChallenge()
        case .training:
            shared.resumeAt = .sport
            unity("menuGo", "training")
        case .setup(let mode):
            // the TV's own match setup (court / course / lane strip, the options, START): described by MenuSetup, then shown
            hub.menuEvent("menuSetup", mode)
            unity("menuGo", "setup")
        case .local(let sport, let everyones):
            if let everyones { MenuSetup.everyonesPhone = everyones }
            let bay = sport == .golf ? "bay-golf-pass" : "bay-bowling-pass"
            hub.menuEvent("menuLocal", bay)
            hub.menuEvent("menuSetup", bay)
            unity("menuGo", "setup")
        case .station(let id):
            unity("menuGo", "home")   // (the TV: the line-up behind "Finish on your phone"; the phone has the station's panel)
            hub.useStation(id)
            // Play vs Friends after an elimination: the party's next game is the usual one again
            if HubSession.partyBays.contains(id), hub.party != nil, PartyModes.lobbyMode != nil { try? PartyModes.setLobbyMode(nil) }
        case .partyQuick(let sport): PlayFlowModes.partyQuickMatch?(sport)
        case .elimination(let sport): PlayFlowModes.elimination?(sport)
        case .tournament: PlayFlowModes.tournament?()
        case .tournamentPair: TennisBracketOverlay.showThen { PlayFlowModes.startTournament(pair: true) }
        case .invite: ClubHub.shared.inviteFriends()
        }
    }

    /// A command to the menu (Unity), under the menu's session: menuGo home / setup / training.
    static func unity(_ action: String, _ mode: String) {
        let hub = HubSession.shared
        #if DEBUG
        debugUnity?(action, mode)
        #endif
        guard hub.phase == .live, !hub.sessionID.isEmpty else { return }
        let message: [String: Any] = ["version": 1, "session": hub.sessionID, "action": action, "mode": mode]
        guard let data = try? JSONSerialization.data(withJSONObject: message), let text = String(data: data, encoding: .utf8) else { return }
        SportsRuntime.shared().send(text)
    }
    #if DEBUG
    /// Tests: the menu commands the flow sent.
    @ObservationIgnored nonisolated(unsafe) static var debugUnity: ((String, String) -> Void)?
    /// Tests and snapshots: a step on show.
    func debugShow(_ step: Step, device: PlayDevice? = nil, sport: Sport? = nil, focus: Int? = nil) {
        if let device { self.device = device }
        if let sport { self.sport = sport }
        open = true; go(step)
        if let focus { self.focus = focus }
    }
    func debugReset() { open = false; step = .device; focus = 0; notice = ""; refusals = 0; resumeAt = nil; resumeOnStationClose = false
        context = { PlayContext.live() }; perform = { PlayFlow.run($0) }; PlayFlow.debugUnity = nil }
    #endif
}

// MARK: - The screen (phone upright, phone sideways, TV)

/// The flow, drawn for the space it gets: the TV's 1920×1080 frame (or a phone held sideways) has the list on the left over a scrim,
/// the line-up's hero clear on the right; upright, the hero keeps the top and the list sits in a navy panel below (MenuHud.Phone's split).
struct PlayFlowScreen: View {
    @Bindable var flow: PlayFlow = .shared
    /// The TV's picture: no touch, the hint row shows the remote's buttons.
    var tv = false
    var body: some View {
        GeometryReader { g in
            if g.size.height > g.size.width { upright(g) } else { sideways(g) }
        }
        .ignoresSafeArea()
        .foregroundStyle(.white)
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("play-flow")
    }

    // sideways / TV: the 1920×1080 design scaled to fit, extended with the scrim to the edges
    private func sideways(_ g: GeometryProxy) -> some View {
        let scale = min(g.size.width / 1920, g.size.height / 1080)
        return ZStack(alignment: .topLeading) {
            LinearGradient(stops: [.init(color: MotionBrand.navyInk.opacity(0.92), location: 0), .init(color: MotionBrand.navyInk.opacity(0.72), location: 0.36),
                                   .init(color: MotionBrand.navyInk.opacity(0.0), location: 0.62)], startPoint: .leading, endPoint: .trailing)
            VStack(alignment: .leading, spacing: 0) {
                header(kicker: 26, title: 96, trail: 30)
                list(width: 900, row: 104, title: 48, line: 26, icon: 40, gap: 14).padding(.top, 34)
                Spacer(minLength: 0)
                footer(size: 26)
            }
            .padding(.leading, 120).padding(.top, 150).padding(.bottom, 70)
            .frame(width: 1920, height: 1080, alignment: .topLeading)
            .scaleEffect(scale, anchor: .topLeading)
            .frame(width: 1920 * scale, height: 1080 * scale, alignment: .topLeading)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .center)
        }
    }

    // upright: the top ~36 % stays clear for the hero, the steps in a navy panel under it
    private func upright(_ g: GeometryProxy) -> some View {
        let w = g.size.width
        let k = min(1.2, max(0.82, w / 402))
        return VStack(spacing: 0) {
            Spacer(minLength: g.size.height * 0.30)
            VStack(alignment: .leading, spacing: 0) {
                header(kicker: 13 * k, title: 40 * k, trail: 15 * k)
                list(width: nil, row: 66 * k, title: 25 * k, line: 13.5 * k, icon: 24 * k, gap: 8 * k).padding(.top, 14 * k)
                Spacer(minLength: 8)
                footer(size: 15 * k)
            }
            .padding(.horizontal, 18).padding(.top, 20 * k).padding(.bottom, max(14, g.safeAreaInsets.bottom + 6))
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(alignment: .top) {
                UnevenRoundedRectangle(topLeadingRadius: 28, topTrailingRadius: 28, style: .continuous)
                    .fill(LinearGradient(stops: [.init(color: MotionBrand.navyDeep, location: 0), .init(color: MotionBrand.royal, location: 0.5),
                                                 .init(color: MotionBrand.navyDeep, location: 1)], startPoint: .top, endPoint: .bottom))
                    .overlay(alignment: .top) { Capsule().fill(MotionBrand.gold).frame(width: 64, height: 5).padding(.top, 9) }
                    .shadow(color: MotionBrand.shadowInk.opacity(0.5), radius: 18, y: -6)
                    .ignoresSafeArea(edges: .bottom)
            }
        }
        .frame(width: g.size.width, height: g.size.height)
        .background(LinearGradient(colors: [.clear, MotionBrand.navyInk.opacity(0.35)], startPoint: .top, endPoint: .bottom))
    }

    private func header(kicker: CGFloat, title: CGFloat, trail: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: kicker * 0.4) {
            HStack(spacing: kicker * 0.6) {
                Text("PLAY").font(MotionBrand.font(.extraBold, kicker)).tracking(kicker * 0.18).foregroundStyle(MotionBrand.gold)
                // three pips: the step you are on, gold
                HStack(spacing: kicker * 0.35) {
                    ForEach(1...3, id: \.self) { i in
                        Capsule().fill(i <= flow.step.rawValue ? MotionBrand.gold : .white.opacity(0.28))
                            .frame(width: i == flow.step.rawValue ? kicker * 1.8 : kicker * 0.7, height: kicker * 0.38)
                    }
                }
                Text("STEP \(flow.step.rawValue) OF 3").font(MotionBrand.font(.semiBold, kicker)).tracking(kicker * 0.14).foregroundStyle(MotionBrand.n300)
            }
            Text(flow.title).font(MotionBrand.font(.extraBoldItalic, title)).lineLimit(1).minimumScaleFactor(0.6)
                .shadow(color: MotionBrand.textShadow.opacity(0.55), radius: title / 40, y: title / 30)
                .accessibilityIdentifier("play-flow-title")
            if !flow.trail.isEmpty {
                Text(flow.trail).font(MotionBrand.font(.semiBold, trail)).foregroundStyle(MotionBrand.glow).lineLimit(1)
            }
        }
    }

    private func list(width: CGFloat?, row: CGFloat, title: CGFloat, line: CGFloat, icon: CGFloat, gap: CGFloat) -> some View {
        let options = flow.options
        return VStack(alignment: .leading, spacing: gap) {
            ForEach(Array(options.enumerated()), id: \.element.id) { i, option in
                PlayFlowRow(option: option, lit: i == flow.focus, refusals: i == flow.focus ? flow.refusals : 0,
                            height: row, title: title, line: line, icon: icon)
                    .frame(maxWidth: width ?? .infinity, alignment: .leading)
                    .contentShape(Rectangle())
                    .onTapGesture { if !tv { flow.choose(option.id) } }
                    .accessibilityElement(children: .combine).accessibilityAddTraits(.isButton)
                    .accessibilityIdentifier("play-\(option.id)")
            }
        }
    }

    private func footer(size: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: size * 0.6) {
            if !flow.notice.isEmpty {
                Label(flow.notice, systemImage: "lock.fill").font(MotionBrand.font(.medium, size)).foregroundStyle(MotionBrand.gold)
                    .accessibilityIdentifier("play-flow-notice")
            }
            if PlaySafeGate.shared.request != nil && tv {
                Text("Finish on your phone").font(MotionBrand.font(.mediumItalic, size)).foregroundStyle(.white.opacity(0.85))
            }
            HStack(spacing: size * 0.8) {
                if tv {
                    hint("arrow.up.arrow.down", "Move", size); hint("a.circle.fill", "Select", size); hint("b.circle.fill", "Back", size)
                } else {
                    Button { flow.back() } label: {
                        Label(flow.step == .device ? "Home" : "Back", systemImage: "chevron.left")
                            .font(MotionBrand.font(.extraBoldItalic, size * 1.15)).textCase(.uppercase)
                            .padding(.horizontal, size * 1.1).frame(height: size * 2.7)
                            .background(MotionBrand.navyDeep, in: Capsule()).overlay(Capsule().strokeBorder(.white, lineWidth: 2.5))
                    }
                    .buttonStyle(.plain).accessibilityIdentifier("play-flow-back")
                    if flow.step == .mode, !SportsSession.shared.displayConnected, flow.device == .phoneToScreen { ConnectTVChip() }
                }
            }
        }
    }
    private func hint(_ icon: String, _ word: String, _ size: CGFloat) -> some View {
        Label(word, systemImage: icon).font(MotionBrand.font(.semiBold, size)).foregroundStyle(.white.opacity(0.82))
    }
}

/// One entry: an icon, the name big (Kanit ExtraBold Italic) and its line; lit = a gold skewed plate with navy words; locked = dimmed
/// with a lock and the reason as its line.
struct PlayFlowRow: View {
    let option: PlayOption
    let lit: Bool
    let refusals: Int
    let height: CGFloat, title: CGFloat, line: CGFloat, icon: CGFloat
    var body: some View {
        let ink = lit ? MotionBrand.navyInk : .white
        HStack(spacing: icon * 0.55) {
            Image(systemName: option.enabled ? option.icon : "lock.fill").font(.system(size: icon * 0.78, weight: .bold))
                .frame(width: icon * 1.4, height: icon * 1.4)
                .background((lit ? MotionBrand.navyInk.opacity(0.12) : Color.white.opacity(0.1)), in: RoundedRectangle(cornerRadius: icon * 0.36, style: .continuous))
            VStack(alignment: .leading, spacing: 0) {
                Text(option.title.uppercased()).font(MotionBrand.font(.extraBoldItalic, title)).lineLimit(1).minimumScaleFactor(0.6)
                Text(option.lock ?? option.line).font(MotionBrand.font(option.enabled ? .medium : .mediumItalic, line))
                    .foregroundStyle(lit ? MotionBrand.navyInk.opacity(0.78) : option.enabled ? MotionBrand.n300 : MotionBrand.gold.opacity(0.9))
                    .lineLimit(1).minimumScaleFactor(0.7)
            }
            Spacer(minLength: 0)
            if lit { Image(systemName: "chevron.right").font(.system(size: icon * 0.6, weight: .heavy)) }
        }
        .foregroundStyle(ink)
        .padding(.horizontal, icon * 0.5)
        .frame(height: height)
        .background {
            PlayFlowSlant()
                .fill(lit ? AnyShapeStyle(LinearGradient(colors: [MotionBrand.gold, MotionBrand.goldWordmark], startPoint: .top, endPoint: .bottom))
                          : AnyShapeStyle(MotionBrand.navyInk.opacity(0.55)))
                .overlay(PlayFlowSlant().strokeBorder(lit ? Color.white : Color.white.opacity(0.16), lineWidth: lit ? 3 : 1.5))
                .shadow(color: MotionBrand.shadowInk.opacity(lit ? 0.45 : 0.2), radius: lit ? 10 : 4, y: lit ? 6 : 2)
        }
        .opacity(option.enabled ? 1 : 0.6)
        .modifier(PlayFlowShake(shakes: CGFloat(refusals)))
        .animation(.easeOut(duration: 0.14), value: lit)
    }
}

/// The brand's skewed plate (Unity's BrandUi.Slant): a parallelogram leaning right.
struct PlayFlowSlant: InsettableShape {
    var inset: CGFloat = 0
    func path(in rect: CGRect) -> Path {
        let r = rect.insetBy(dx: inset, dy: inset), lean = min(r.height * 0.18, 16)
        var p = Path()
        p.move(to: CGPoint(x: r.minX + lean, y: r.minY)); p.addLine(to: CGPoint(x: r.maxX, y: r.minY))
        p.addLine(to: CGPoint(x: r.maxX - lean, y: r.maxY)); p.addLine(to: CGPoint(x: r.minX, y: r.maxY)); p.closeSubpath()
        return p
    }
    func inset(by amount: CGFloat) -> PlayFlowSlant { var s = self; s.inset += amount; return s }
}

private struct PlayFlowShake: GeometryEffect {
    var shakes: CGFloat
    var animatableData: CGFloat { get { shakes } set { shakes = newValue } }
    func effectValue(size: CGSize) -> ProjectionTransform { ProjectionTransform(CGAffineTransform(translationX: 8 * sin(shakes * .pi * 4), y: 0)) }
}

// MARK: - The phone with a TV: the remote

/// The leader's phone while the flow is on the TV: what is lit, the arrow pad, SELECT and Back (MenuPointerPad's layout).
struct PlayFlowRemote: View {
    @Bindable var flow: PlayFlow = .shared
    var body: some View {
        VStack(spacing: 16) {
            HStack {
                MotionWordmark(size: 30)
                Spacer()
                Text("STEP \(flow.step.rawValue) OF 3").font(MotionBrand.font(.semiBold, 14)).tracking(2.5).foregroundStyle(MotionBrand.n300)
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(flow.title.uppercased()).font(MotionBrand.font(.semiBold, 15)).tracking(3).foregroundStyle(MotionBrand.n300).lineLimit(1)
                Text(flow.lit?.title ?? "Use the arrows").font(MotionBrand.font(.extraBoldItalic, 44)).foregroundStyle(MotionBrand.gold)
                    .lineLimit(1).minimumScaleFactor(0.6).accessibilityIdentifier("play-remote-lit")
                Text(flow.notice.isEmpty ? (flow.lit.map { $0.lock ?? $0.line } ?? "") : flow.notice)
                    .font(MotionBrand.font(.medium, 15)).foregroundStyle(flow.lit?.enabled == false || !flow.notice.isEmpty ? MotionBrand.gold : .white.opacity(0.9))
                    .lineLimit(2)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            MenuArrowPad { flow.move($0); haptic() }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .accessibilityIdentifier("play-remote-arrows")
            Button { flow.select(); haptic(.medium) } label: {
                Text("SELECT").font(MotionBrand.font(.extraBoldItalic, 36)).frame(maxWidth: .infinity).frame(height: 110)
            }
            .buttonStyle(MotionButtonStyle(kind: .primary, height: 110)).accessibilityIdentifier("play-remote-select")
            Button { flow.back(); haptic() } label: { Label(flow.step == .device ? "Home" : "Back", systemImage: "chevron.left") }
                .buttonStyle(MotionButtonStyle(kind: .secondary)).accessibilityIdentifier("play-remote-back")
        }
        .foregroundStyle(.white)
        .padding(.horizontal, 20).padding(.top, 16).padding(.bottom, 12)
        .background(ZStack { MotionBrand.background; RadialGradient(colors: [MotionBrand.lift.opacity(0.55), .clear], center: .center, startRadius: 0, endRadius: 360) }.ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("play-remote")
    }
    private func haptic(_ style: UIImpactFeedbackGenerator.FeedbackStyle = .light) {
        if SportsSession.shared.haptics { UIImpactFeedbackGenerator(style: style).impactOccurred() }
    }
}

// MARK: - The TV window

/// The flow on the TV: a window of its own over the menu's picture (as the tennis setup's rings are), shown while the flow is open
/// with a TV and the menu on it.
@MainActor
final class PlayFlowTV {
    static let shared = PlayFlowTV()
    private var window: UIWindow?
    func sync() {
        let flow = PlayFlow.shared, session = SportsSession.shared
        let want = flow.open && session.displayConnected && !session.active && !HubSession.shared.onPhone
        if want, window == nil, let scene = SportsDisplays.shared.external?.windowScene {
            let w = UIWindow(windowScene: scene); w.windowLevel = UIWindow.Level(rawValue: UIWindow.Level.normal.rawValue + 4)
            let host = UIHostingController(rootView: PlayFlowScreen(tv: true)); host.view.backgroundColor = .clear
            w.backgroundColor = .clear; w.rootViewController = host; w.isUserInteractionEnabled = false; w.isHidden = false
            window = w
        } else if !want, let w = window { w.isHidden = true; window = nil }
    }
    var showing: Bool { window != nil }
}
