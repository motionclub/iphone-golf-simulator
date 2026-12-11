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
// drawn here in SwiftUI. With a TV, the choices appear on both screens and the phone handles touch. A picked mode hands
// over to the existing match
// setup (MenuSetup: exhibition, local play), a station (quick play, a party game, phone casting, tennis nearby), or a new party mode.
// The first PLAY of all (the onboarding's Tutorial) is left to the menu as before: the flow only opens once onboarding is done.

/// Step 1: how the game is seen and played.
enum PlayDevice: String, CaseIterable, Identifiable {
    case phoneOnly, phoneToPhone, phoneToScreen
    var id: String { rawValue }
    var title: String {
        switch self { case .phoneOnly: "Phone only"; case .phoneToPhone: "Phone to phone or iPad"; case .phoneToScreen: "Phone to TV or Mac" }
    }
    var line: String {
        switch self {
        case .phoneOnly: "Play on this iPhone"
        case .phoneToPhone: "Play with this iPhone. Watch on a second device."
        case .phoneToScreen: "Use this iPhone as the controller"
        }
    }
    var icon: String {
        switch self { case .phoneOnly: "iphone"; case .phoneToPhone: "ipad.landscape"; case .phoneToScreen: "tv" }
    }
    var playsTennis: Bool { self != .phoneOnly }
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
        /// Quick match with the friends in your party against other players online (tennis: your party on one side of doubles).
        case partyQuick(MultiplayerSport)
        /// 12-05: tennis doubles quick play alone: players online first, CPU partners in the spots nobody takes.
        case quickDoubles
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
    var pairedScreen: String?

    func screenReady(for device: PlayDevice) -> Bool {
        switch device {
        case .phoneOnly: true
        case .phoneToPhone: pairedScreen != nil
        case .phoneToScreen: displayConnected
        }
    }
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
                           pairedScreen: NearbyPlayScreen.shared.pairedName,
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
            do {
                let line = try await service.partyQuickMatch(sport)
                // players found: the party's game starts by itself (friends tap Ready; the players found are ready already)
                // (12-05 tennis doubles with nobody found: two friends team up against a CPU team, three play two against one; it says so)
                try service.startPartyGame(); hub.notice = line ?? ""
                if let line { hub.toast(line) }
            }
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
    static var tournament: (@MainActor () -> Void)? = { try? ensureDraw(); TennisBracketOverlay.showThen { startTournament() } }   // 12-04: the bracket first

    /// The draw the entry plays: the one under way, or a new one. Made before the bracket shows, so a new draw's bracket is seen
    /// before its first match too (12-04).
    static func ensureDraw(pair: Bool = false) throws {
        let hub = HubSession.shared, play = TennisTournamentPlay.shared
        if let lobby = hub.party {
            let people = lobby.participants.filter { !$0.isGuest }.map { TennisTournament.Entrant(id: $0.id, name: $0.name) }
            let size = TennisTournament.sizes.first { $0 >= people.count } ?? 16
            if play.current?.venue != .friends || play.current?.isComplete != false || play.current?.nextMatch == nil {
                play.begin(try TennisTournament.create(size: size, entrants: Array(people.prefix(16)), venue: .friends))
            }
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
    }

    static func startTournament(pair: Bool = false) {
        let hub = HubSession.shared, play = TennisTournamentPlay.shared
        do {
            try ensureDraw(pair: pair)
            if hub.party != nil {
                PlayFlow.unity("menuGo", "home")
                hub.useStation("bay-tennis-online")
                if PartyModes.lobbyMode != nil { try? PartyModes.setLobbyMode(nil) }
                try play.launchPartyMatch()
                return
            }
            if case .localPair? = play.nextLaunch() {
                // two people on one TV: the menu's own two-phones nearby tennis (its panel with Cancel on this phone, the Join banner
                // on the friend's), singles; the result moves the bracket on (TennisTournamentPlay.partyResult)
                PlayFlow.unity("menuGo", "home")
                if hub.nearbyDoubles { hub.nearbyDoubles = false }
                hub.useStation(HubSession.nearbyBay)
                play.launchLocalPair()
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

    enum Step { case device, connection, sport, mode }
    /// The flow is up (over the menu).
    private(set) var open = false
    private(set) var step: Step = .device
    private(set) var device: PlayDevice
    private(set) var selectedOutput: PlayDevice?
    private(set) var sport: Sport = .golf
    /// A short line under the list: why a press was refused, or what happens next.
    private(set) var notice = ""
    /// 12-06: the entry the phone's arrows have lit on the TV (the phone is the controller while a TV shows the flow).
    private(set) var focusID: String?
    /// Tests: the context instead of the app's.
    @ObservationIgnored var context: () -> PlayContext = { PlayContext.live() }
    /// What a picked entry does (tests record instead).
    @ObservationIgnored var perform: (PlayOption.Action) -> Void = { PlayFlow.run($0) }
    /// Kill switch: `defaults write … playflow.off -bool YES` gives the old PLAY (the menu's own Sport and Modes screens).
    static var enabled: Bool { !UserDefaults.standard.bool(forKey: "playflow.off") }
    static let deviceKey = "playflow.device.v1"
    /// Reopen on the modes after a station closes (quick play cancelled, phone casting closed), not back at step 1.
    @ObservationIgnored private var resumeOnStationClose = false
    private var afterConnection: Step = .sport
    var screenReady: Bool { context().screenReady(for: device) }
    var pairedScreenName: String? { context().pairedScreen }
    var connectionAction: String { afterConnection == .mode ? "Continue to modes" : "Continue to sports" }

    init() {
        device = UserDefaults.standard.string(forKey: Self.deviceKey).flatMap(PlayDevice.init(rawValue:)) ?? .phoneToScreen
    }

    // MARK: the entries

    static func devices(_ c: PlayContext) -> [PlayOption] {
        PlayDevice.allCases.map { device in
            let line = switch device {
            case .phoneToScreen where c.displayConnected: "Display connected"
            case .phoneToPhone where c.pairedScreen != nil: c.pairedScreen ?? device.line
            default: device.line
            }
            return PlayOption(id: "device-" + device.rawValue, title: device.title, line: line,
                              icon: device.icon, action: .device(device))
        }
    }

    static let partyLock = "Your party is here: play together"
    static let tennisLock = "Choose a TV, Mac, phone or iPad screen to play tennis"
    /// Baseball is on the TV like tennis (the phone is the bat and the ball).
    static let baseballLock = "Choose a TV, Mac, phone or iPad screen to play baseball"
    /// Online tennis singles is 1 v 1: a party (two or more of you) queues for doubles instead (12-05).
    static let tennisPartyQuickLock = "Singles online is 1 v 1: queue together in Quick Play Doubles"
    /// A party of four fills both doubles teams on its own.
    static let tennisPartyFullLock = MultiplayerService.partyFillsDoubles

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
            PlayOption(id: "sport-baseball", title: "Baseball", line: "Three innings at Harbor Park",
                       icon: "figure.baseball", action: .sport(.baseball), lock: device.playsTennis ? nil : baseballLock),
            PlayOption(id: "sport-training", title: "Training", line: "Lessons and the coach", icon: "graduationcap.fill", action: .training,
                       lock: c.hasParty ? partyLock : nil)
        ]
    }

    /// Step 3. Exhibition (solo), Quick Play Online and Play vs Friends on every sport, plus what fits the way you play.
    static func modes(_ device: PlayDevice, _ sport: Sport, _ c: PlayContext) -> [PlayOption] {
        let soon = "Coming soon"
        guard let ms = MultiplayerSport(rawValue: sport.rawValue) else { return [] }
        if sport == .tennis {
            let noScreen = device.playsTennis ? nil : tennisLock
            return [
                PlayOption(id: "mode-exhibition", title: "Exhibition", line: "Solo: pick your rival, set the rules", icon: "person.fill",
                           action: .setup("bay-tennis-exhibition"), lock: noScreen ?? (c.hasParty ? partyLock : nil)),
                quick(ms, c, line: c.hasParty ? "Your party against players online" : "Players near you, best of 3 games",
                      lock: noScreen ?? (c.hasParty ? tennisPartyQuickLock : nil)),
                // 12-05: 2 v 2 online; alone or with your party (on one side). People first, CPU partners fill what's left
                PlayOption(id: "mode-quick-doubles", title: "Quick Play Doubles",
                           line: c.hasParty ? "Your party as a team against players online" : "2 v 2 against players online",
                           icon: "person.2.wave.2.fill", action: c.hasParty ? .partyQuick(.tennis) : .quickDoubles,
                           lock: noScreen ?? (c.partyFriends >= 3 ? tennisPartyFullLock : c.hasParty && !c.partyQuickMatch ? "Party quick play: coming soon" : nil)),
                PlayOption(id: "mode-friends", title: "Play vs Friends", line: c.hasParty ? "Your party, one court" : "Two controllers share one court",
                           icon: "person.2.fill", action: c.hasParty ? .station("bay-tennis-online") : .station(HubSession.nearbyBay), lock: noScreen),
                PlayOption(id: "mode-tournament", title: "Tournament", line: c.hasParty ? "Your party in a knockout draw, up to 16" : PlayFlowModes.tournamentLine ?? "Knockout draw of 8, you against CPUs", icon: "trophy.fill",
                           action: .tournament, lock: noScreen ?? (c.tournament ? nil : soon)),
                PlayOption(id: "mode-tournament-2", title: "Tournament for 2", line: "You and a friend in an 8-player draw", icon: "person.2.circle.fill",
                           action: .tournamentPair, lock: noScreen ?? (c.hasParty ? partyLock : nil))
            ]
        }
        if sport == .baseball {
            let noScreen = device.playsTennis ? nil : baseballLock
            return [
                // 12-09: solo, pick your side: the visitors bat first, the home team pitches first and bats last
                PlayOption(id: "mode-exhibition", title: "Exhibition · Away", line: "Solo vs the computer: you bat first", icon: "person.fill",
                           action: .station("bay-baseball-play"), lock: noScreen ?? (c.hasParty ? partyLock : nil)),
                PlayOption(id: "mode-exhibition-home", title: "Exhibition · Home", line: "Solo vs the computer: you pitch first, bat last", icon: "house.fill",
                           action: .station("bay-baseball-home"), lock: noScreen ?? (c.hasParty ? partyLock : nil)),
                quick(ms, c, line: c.hasParty ? "Your party against players online" : "One against one, visitors and home", lock: noScreen),
                PlayOption(id: "mode-friends", title: "Play vs Friends", line: c.hasParty ? "Your party, one ballpark" : "Pass this phone each half inning",
                           icon: "person.2.fill", action: c.hasParty ? .station("bay-baseball-online") : .station("bay-baseball-pass"), lock: noScreen)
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
        case .connection: []
        case .sport: Self.sports(device, c)
        case .mode: Self.modes(device, sport, c)
        }
    }
    var title: String {
        switch step {
        case .device: "Choose your screen"
        case .connection: device == .phoneToPhone ? "Pair a screen" : "Connect a display"
        case .sport: "Pick a sport"
        case .mode: "Pick a mode"
        }
    }
    /// The picks so far ("Phone to screen · Golf").
    var trail: String {
        switch step { case .device: ""; case .connection, .sport: device.title; case .mode: device.title + " · " + sport.title.capitalized }
    }

    // MARK: open, steps, input

    /// PLAY: step 1, the device lit as last time (a TV just connected: Phone to screen).
    func begin(at start: Step = .device, sport: Sport? = nil) {
        if let sport { self.sport = sport }
        if start == .device, context().displayConnected, device == .phoneOnly { device = .phoneToScreen }
        open = true; notice = ""; resumeOnStationClose = false
        if start == .device { go(.device) } else { requireScreen(before: start) }
        PlayFlowTV.shared.sync()
    }
    func close() {
        guard open else { return }
        open = false; notice = ""
        PlayFlowTV.shared.sync()
    }
    private func go(_ next: Step) {
        step = next
        notice = ""
        focusID = options.first(where: { $0.enabled })?.id ?? options.first?.id
    }

    /// An arrow on the phone's remote: moves the lit entry on the TV. Rows follow the TV's grid (device 3 across, sport 4, mode 2).
    func moveFocus(_ direction: String) {
        let all = options
        guard !all.isEmpty else { return }
        let main = all.filter { $0.action != .training }
        let columns = step == .sport ? 4 : step == .device ? 3 : 2
        let current = all.firstIndex(where: { $0.id == focusID }) ?? 0
        var next = current
        let inTraining = all[current].action == .training
        switch direction {
        case "left": next = max(0, current - 1)
        case "right": next = min(all.count - 1, current + 1)
        case "up":
            if inTraining { next = max(0, main.count - 1 - ((main.count - 1) % columns)) }   // up from Training: the last row's first
            else { next = current >= columns ? current - columns : current }
        case "down":
            if inTraining { next = current }
            else if current + columns < main.count { next = current + columns }
            else if all.count > main.count { next = all.count - 1 }   // Training sits under the grid
        default: break
        }
        focusID = all[next].id
    }
    /// Select on the phone's remote: the lit entry, as a finger on it.
    func chooseFocused() {
        if let id = focusID ?? options.first?.id { choose(id) }
    }

    func continueAfterConnection() {
        guard open, step == .connection, screenReady else { return }
        go(afterConnection)
    }

    func screenConnectionChanged() {
        guard open, step == .sport || step == .mode, !screenReady else { return }
        requireScreen(before: step)
    }

    /// The match setup can stay open long enough for a display to disconnect.
    func ensureSelectedScreenForLaunch() -> Bool {
        guard let selectedOutput, !context().screenReady(for: selectedOutput) else { return true }
        device = selectedOutput
        begin(at: .mode)
        notice = "Your screen disconnected. Reconnect to continue."
        Self.unity("menuGo", "home")
        return false
    }

    private func requireScreen(before next: Step) {
        if screenReady { go(next); return }
        afterConnection = next
        go(.connection)
    }
    /// A finger on an entry, or Select.
    func choose(_ id: String) {
        guard let option = options.first(where: { $0.id == id }) else { return }
        if let lock = option.lock { notice = lock; return }
        if step == .sport || step == .mode, !screenReady {
            requireScreen(before: step)
            return
        }
        switch option.action {
        case .device(let d):
            selectedOutput = d
            device = d; UserDefaults.standard.set(d.rawValue, forKey: Self.deviceKey)
            NearbyPlayScreen.shared.selectAsGameScreen(d == .phoneToPhone)
            // 12-06: a display (or paired screen) that is already connected goes straight to the sport picker
            requireScreen(before: .sport)
        case .sport(let s):
            sport = s
            // a sport whose lesson comes first asks (lesson or skip) before its modes, as its modes screen did
            if context().lessonFirst.contains(s) { perform(.sport(s)); return }
            go(.mode)
        default:
            resumeOnStationClose = { if case .station = option.action { return true }; return option.action == .quickDoubles }()
            close()
            perform(option.action)
        }
    }
    /// Back: one step back; from step 1 the flow closes and the menu is back on Home.
    func back() {
        switch step {
        case .device:
            selectedOutput = nil
            NearbyPlayScreen.shared.selectAsGameScreen(false)
            close()
            Self.unity("menuGo", "home")
        case .connection, .sport: go(.device)
        case .mode: requireScreen(before: .sport)
        }
    }
    /// A gated sport's Skip: on to its modes.
    func showModes(_ sport: Sport) {
        self.sport = sport
        if !open { open = true; PlayFlowTV.shared.sync() }
        requireScreen(before: .mode)
    }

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
        // (another game picked: a two-phone tournament match that never started is not waiting any more)
        if action != .tournamentPair { TennisTournamentPlay.shared.disarmPair() }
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
            hub.benchDoublesPick = false   // (the tennis bench's singles: Quick Play Doubles is its own entry)
            unity("menuGo", "home")   // (the TV: the line-up behind "Finish on your phone"; the phone has the station's panel)
            hub.useStation(id)
            // Play vs Friends after an elimination: the party's next game is the usual one again
            if HubSession.partyBays.contains(id), hub.party != nil, PartyModes.lobbyMode != nil { try? PartyModes.setLobbyMode(nil) }
        case .partyQuick(let sport): PlayFlowModes.partyQuickMatch?(sport)
        case .quickDoubles:
            unity("menuGo", "home")   // (as a station: the TV shows the line-up, the phone the search)
            hub.useDoublesBench()
        case .elimination(let sport): PlayFlowModes.elimination?(sport)
        case .tournament: PlayFlowModes.tournament?()
        case .tournamentPair: try? PlayFlowModes.ensureDraw(pair: true); TennisBracketOverlay.showThen { PlayFlowModes.startTournament(pair: true) }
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
    func debugShow(_ step: Step, device: PlayDevice? = nil, sport: Sport? = nil) {
        if let device { self.device = device }
        if let sport { self.sport = sport }
        open = true; go(step)
    }
    func debugResetFocus() { focusID = options.first(where: { $0.enabled })?.id }
    func debugReset() { selectedOutput = nil; open = false; step = .device; notice = ""; resumeAt = nil; resumeOnStationClose = false; afterConnection = .sport
        context = { PlayContext.live() }; perform = { PlayFlow.run($0) }; PlayFlow.debugUnity = nil }
    #endif
}

// MARK: - Play screens

private enum PlayPrint {
    // 12-06: the Play menu wears the Motion theme (Adnan: translucent background, yellow text, blue accents): navy glass, gold type.
    static let stock = Color(hex: "061A52").opacity(0.80)
    static let solid = Color(hex: "061A52")
    static let panel = Color(hex: "0E2C80").opacity(0.62)
    static let ivory = Color(hex: "FFF9EC")
    /// Primary text: the menu's gold.
    static let ink = Color(hex: "F5C542")
    /// Text that sits on a gold fill.
    static let onGold = Color(hex: "0B1E55")
    static let secondary = Color(hex: "C4D2F5")
    /// Accent blue.
    static let royal = Color(hex: "3F7BFF")
    static let line = Color.white.opacity(0.20)
    static let gold = Color(hex: "F5C542")
}

struct PlayFlowScreen: View {
    @Bindable var flow: PlayFlow = .shared
    var tv = false
    var remote = false

    var body: some View {
        GeometryReader { geometry in
            if tv {
                let scale = min(geometry.size.width / 960, geometry.size.height / 540)
                content(wide: true, compact: false)
                    .padding(.horizontal, 38).padding(.vertical, 25)
                    .frame(width: 960, height: 540)
                    .scaleEffect(scale)
                    .frame(width: geometry.size.width, height: geometry.size.height)
            } else {
                let wide = geometry.size.width >= 580
                let compact = geometry.size.height < 480
                content(wide: wide, compact: compact)
                    .padding(.horizontal, wide ? 22 : 18)
                    .padding(.vertical, compact ? 3 : 10)
                    .frame(maxWidth: 960)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            }
        }
        .background(PlayPrint.stock.ignoresSafeArea())
        .foregroundStyle(PlayPrint.ink)
        .preferredColorScheme(.light)
        .accessibilityIdentifier(remote ? "play-remote" : "play-flow")
    }

    private func content(wide: Bool, compact: Bool) -> some View {
        VStack(alignment: .leading, spacing: compact ? 5 : 10) {
            // (Adnan 12-06: "remove where it says motionclub in full yellow, as well as screen sport mode and that line below each": the TV
            // has no header row; the phone keeps only its Back)
            if !tv { navigation }
            heading(compact: compact)
            ScrollView {
                if flow.step == .connection {
                    connection(wide: wide, compact: compact)
                } else {
                    choices(wide: wide, compact: compact)
                }
            }
            .scrollIndicators(.hidden)
            .defaultScrollAnchor(.top)
            .id(flow.step)
            if !flow.notice.isEmpty {
                Label(flow.notice, systemImage: "info.circle.fill")
                    .font(MotionBrand.font(.medium, 14))
                    .foregroundStyle(PlayPrint.onGold)
                    .padding(.horizontal, 12).padding(.vertical, 7)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(PlayPrint.gold, in: RoundedRectangle(cornerRadius: 8))
                    .accessibilityIdentifier("play-flow-notice")
            }
            if flow.step == .connection, !tv, !NearbyPlayScreen.shared.receiving {
                Button { flow.continueAfterConnection() } label: {
                    Label(flow.connectionAction, systemImage: "arrow.right")
                        .frame(maxWidth: .infinity, minHeight: 44)
                        .font(MotionBrand.font(.extraBoldItalic, 19))
                        .foregroundStyle(flow.screenReady ? PlayPrint.onGold : PlayPrint.secondary)
                        .background(flow.screenReady ? PlayPrint.gold : PlayPrint.line, in: RoundedRectangle(cornerRadius: 9))
                }
                .buttonStyle(.plain)
                .disabled(!flow.screenReady)
                .accessibilityIdentifier("play-connect-continue")
            }
        }
    }

    private var navigation: some View {
        HStack(spacing: 10) {
            Button {
                if NearbyPlayScreen.shared.receiving { NearbyPlayScreen.shared.disconnect() }
                else { flow.back() }
            } label: {
                Label(flow.step == .device ? "Home" : "Back", systemImage: "chevron.left")
                    .font(MotionBrand.font(.semiBold, 14))
                    .padding(.horizontal, 12).frame(minHeight: 44)
                    .background {
                        Capsule().strokeBorder(PlayPrint.line, lineWidth: 1)
                            .padding(.vertical, 4)
                    }
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("play-flow-back")
            Spacer(minLength: 0)
        }
        .foregroundStyle(PlayPrint.ink)
    }

    private func heading(compact: Bool) -> some View {
        VStack(alignment: .leading, spacing: compact ? -1 : 1) {
            PlayTitle(text: flow.title, size: compact ? 32 : tv ? 53 : 42, tracking: compact ? -0.6 : -1.1)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier("play-flow-title")
            if flow.step != .device {
                Label(flow.trail, systemImage: flow.device.icon)
                    .font(MotionBrand.font(.medium, compact ? 12 : 14))
                    .foregroundStyle(PlayPrint.royal)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    @ViewBuilder private func choices(wide: Bool, compact: Bool) -> some View {
        let large = flow.step == .sport || flow.step == .device
        let count = wide ? (flow.step == .sport ? 4 : flow.step == .device ? 3 : 2) : 1
        let columns = Array(repeating: GridItem(.flexible(), spacing: 10), count: count)
        let options = flow.options
        let main = options.filter { $0.action != .training }
        LazyVGrid(columns: columns, spacing: compact ? 7 : 9) {
            ForEach(main) { option in
                card(option, poster: wide && large, featured: large, compact: compact)
            }
        }
        if let training = options.first(where: { $0.action == .training }) {
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 2), spacing: 8) {
                card(training, poster: false, featured: false, compact: compact, extra: true)
            }
        }
    }

    @ViewBuilder private func card(_ option: PlayOption, poster: Bool, featured: Bool, compact: Bool, extra: Bool = false) -> some View {
        let card = PlayChoiceCard(option: option, sport: flow.sport, poster: poster, featured: featured, compact: compact, extra: extra, tv: tv)
            .overlay { if tv && flow.focusID == option.id { RoundedRectangle(cornerRadius: 10).strokeBorder(PlayPrint.gold, lineWidth: 4) } }
            .scaleEffect(tv && flow.focusID == option.id ? 1.03 : 1)
            .animation(.easeOut(duration: 0.12), value: flow.focusID)
        if tv {
            card
        } else {
            Button {
                flow.choose(option.id)
                if SportsSession.shared.haptics { UISelectionFeedbackGenerator().selectionChanged() }
            } label: { card }
                .buttonStyle(.plain)
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("play-\(option.id)")
        }
    }

    private func connection(wide: Bool, compact: Bool) -> some View {
        let nearby = flow.device == .phoneToPhone
        let art = nearby ? "play-connect-nearby" : "play-connect-display"
        return Group {
            if wide {
                HStack(alignment: .top, spacing: 14) {
                    PlayPrintImage(art: art).frame(height: compact ? 173 : 226)
                        .clipShape(.rect(cornerRadius: 12))
                        .frame(maxWidth: .infinity)
                    connectionDetails(nearby: nearby, showDemo: false)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
            } else {
                VStack(alignment: .leading, spacing: 12) {
                    PlayPrintImage(art: art).frame(height: 133)
                        .clipShape(.rect(cornerRadius: 12))
                    connectionDetails(nearby: nearby, showDemo: !compact)
                }
            }
        }
        .onAppear { if nearby && !tv { NearbyPlayScreen.shared.browse() } }
        .onDisappear { if nearby && !tv { NearbyPlayScreen.shared.stopBrowsing() } }
    }

    @ViewBuilder private func connectionDetails(nearby: Bool, showDemo: Bool) -> some View {
        if tv {
            status(flow.screenReady ? "Connected. Continue on your iPhone." : "Finish connecting on your iPhone.",
                   ready: flow.screenReady)
        } else if nearby {
            nearbyConnection
        } else {
            VStack(alignment: .leading, spacing: 7) {
                status(flow.screenReady ? "Display connected" : "Waiting for a display", ready: flow.screenReady)
                if !flow.screenReady {
                    instruction("Open Control Center", "Swipe down from the top-right corner of your iPhone.", icon: "arrow.down.to.line")
                    instruction("Choose Screen Mirroring", "Pick your AirPlay TV or Mac. An HDMI adapter also works.", icon: "rectangle.on.rectangle")
                    Text("Use the same Wi-Fi. On a Mac, turn on AirPlay Receiver in Settings.")
                        .font(MotionBrand.font(.medium, 13)).foregroundStyle(PlayPrint.secondary)
                    if showDemo {
                        ScreenMirroringDemo()
                            .scaleEffect(0.76, anchor: .top).frame(height: 220, alignment: .top)
                            .frame(maxWidth: .infinity)
                            .accessibilityHidden(true)
                    }
                }
            }
            .task {
                while !Task.isCancelled {
                    if !flow.screenReady { SportsDisplays.shared.refresh() }
                    try? await Task.sleep(for: .seconds(1))
                }
            }
        }
    }

    private var nearbyConnection: some View {
        let nearby = NearbyPlayScreen.shared
        return VStack(alignment: .leading, spacing: 8) {
            status(flow.pairedScreenName.map { "Connected to \($0)" } ?? "Looking for a nearby screen", ready: flow.screenReady)
            if !flow.screenReady {
                instruction("Set up the other phone or iPad", "Open MotionClub and tap Use as a screen. On the main menu, find it under Play → Phone to phone or iPad.", icon: "ipad.landscape")
                ForEach(nearby.discovered) { screen in
                    Button { nearby.connect(screen) } label: {
                        Label(screen.name, systemImage: "ipad.landscape")
                            .font(MotionBrand.font(.semiBold, 17))
                            .frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
                            .padding(.horizontal, 12)
                            .background(PlayPrint.panel, in: RoundedRectangle(cornerRadius: 8))
                    }
                    .buttonStyle(.plain).disabled(nearby.connecting)
                }
                if let message = nearby.message {
                    Text(message).font(MotionBrand.font(.medium, 14)).foregroundStyle(PlayPrint.secondary)
                }
            }
            if flow.screenReady {
                Button("Disconnect screen") { nearby.disconnect() }
                    .frame(minHeight: 44)
            } else {
                Button { nearby.receive() } label: {
                    Label("Use this device as the screen", systemImage: "ipad.landscape")
                        .font(MotionBrand.font(.semiBold, 15))
                        .frame(maxWidth: .infinity, minHeight: 44)
                        .foregroundStyle(PlayPrint.ink)
                        .background(PlayPrint.panel, in: RoundedRectangle(cornerRadius: 8))
                        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(PlayPrint.line))
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("play-use-device-as-screen")
            }
        }
    }

    private func instruction(_ title: String, _ detail: String, icon: String) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: icon).font(.system(size: 16, weight: .semibold)).frame(width: 24)
                .foregroundStyle(PlayPrint.royal)
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(MotionBrand.font(.semiBold, 16))
                Text(detail).font(MotionBrand.font(.medium, 13)).foregroundStyle(PlayPrint.secondary)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(9)
        .background(PlayPrint.panel, in: RoundedRectangle(cornerRadius: 8))
        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(PlayPrint.line))
    }

    private func status(_ title: String, ready: Bool) -> some View {
        Label(title, systemImage: ready ? "checkmark.circle.fill" : "circle.dotted")
            .font(MotionBrand.font(.semiBold, tv ? 21 : 16))
            .padding(.horizontal, 10).padding(.vertical, 6)
            .foregroundStyle(ready ? Color(hex: "174A35") : PlayPrint.ivory)
            .background(ready ? Color(hex: "CEE9C6") : PlayPrint.royal, in: RoundedRectangle(cornerRadius: 6))
            .accessibilityIdentifier("play-connect-status")
    }
}

/// A Play title the plaza's way (Adnan 12-06: "text is in white and then a word in yellow with black outlines like at the top left in the
/// plaza menu"): Kanit ExtraBold Italic capitals, white with the last word gold, a near-black outline drawn as eight offset copies.
struct PlayTitle: View {
    let text: String
    var size: CGFloat = 42
    var tracking: CGFloat = -1.1
    var body: some View {
        let words = text.uppercased().split(separator: " ").map(String.init)
        let head = words.dropLast().joined(separator: " "), tail = words.last ?? ""
        let styled = Text(head.isEmpty ? "" : head + " ").foregroundColor(.white) + Text(tail).foregroundColor(MotionBrand.goldWordmark)
        let w = max(1.5, size / 18)
        ZStack(alignment: .leading) {
            ForEach(0..<8, id: \.self) { i in
                let a = Double(i) * .pi / 4
                line(Text(text.uppercased()).foregroundColor(MotionBrand.shadowInk)).offset(x: cos(a) * w, y: sin(a) * w)
            }
            line(Text(text.uppercased()).foregroundColor(MotionBrand.shadowInk)).offset(y: w * 1.6).opacity(0.55)
            line(styled)
        }
        .padding(w)
        .accessibilityElement().accessibilityLabel(text)
    }
    private func line(_ t: Text) -> some View {
        t.font(MotionBrand.font(.extraBoldItalic, size)).tracking(tracking).lineLimit(1).minimumScaleFactor(0.65)
    }
}

private struct PlayPrintImage: View {
    let art: String
    var alignment: Alignment = .center

    var body: some View {
        GeometryReader { geometry in
            Image(art)
                .resizable()
                .scaledToFill()
                .frame(width: geometry.size.width, height: geometry.size.height, alignment: alignment)
                .clipped()
        }
        .accessibilityHidden(true)
        .allowsHitTesting(false)
    }
}

/// The live label is printed on one side. The artwork can fill the other side without getting covered by the text.
private struct PlayChoiceCard: View {
    let option: PlayOption
    let sport: Sport
    let poster: Bool, featured: Bool, compact: Bool, extra: Bool, tv: Bool

    private var ink: Color {
        switch option.id {
        case "device-phoneOnly", "mode-quick", "sport-training": Color(hex: "183FA8")
        case "device-phoneToPhone", "mode-exhibition", "sport-tennis": Color(hex: "39205F")
        case "device-phoneToScreen", "mode-tournament-2": Color(hex: "702B27")
        case "sport-golf": Color(hex: "174D3C")
        case "sport-bowling", "mode-friends": Color(hex: "182E6A")
        case "sport-daily", "mode-tournament": Color(hex: "33234B")
        case "mode-quick-doubles": Color(hex: "692642")
        default: Color(hex: "183FA8")
        }
    }

    private var picture: some View {
        let art: String = switch (option.id, sport) {
        case ("mode-exhibition", .golf): "play-mode-exhibition-golf"
        case ("mode-exhibition", .bowling): "play-mode-exhibition-bowling"
        default: "play-\(option.id)"
        }
        return PlayPrintImage(art: art, alignment: option.id == "device-phoneOnly" ? .trailing : .center)
            .saturation(option.enabled ? 1 : 0.42)
    }

    private func titleSize(narrow: Bool) -> CGFloat {
        if extra { return narrow ? 14 : 16 }
        if compact { return featured ? 21 : 18 }
        if narrow { return 19 }
        return featured ? 27 : 22
    }

    private func copy(narrow: Bool = false) -> some View {
        VStack(alignment: .leading, spacing: compact ? 0 : 2) {
            Text(option.title)
                .font(MotionBrand.font(.extraBoldItalic, titleSize(narrow: narrow)))
                .tracking(-0.25)
                .lineLimit(featured || extra ? 2 : 1)
                .minimumScaleFactor(0.8)
                .fixedSize(horizontal: false, vertical: true)
            Text(option.lock ?? option.line)
                .font(MotionBrand.font(.medium, extra || compact || narrow ? 11 : 13))
                .foregroundStyle(option.enabled ? PlayPrint.ivory.opacity(0.94) : PlayPrint.gold)
                .lineLimit(extra ? 2 : 3)
                .fixedSize(horizontal: false, vertical: true)
        }
        .foregroundStyle(PlayPrint.ivory)
        .padding(.horizontal, extra || compact || narrow ? 8 : 12)
        .padding(.vertical, 3)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        .background(ink)
    }

    var body: some View {
        Group {
            if poster {
                VStack(spacing: 0) {
                    picture.frame(height: compact ? 87 : 147)
                    GeometryReader { geometry in
                        copy(narrow: geometry.size.width < 235)
                    }
                    .frame(height: compact ? 67 : 87)
                }
            } else {
                GeometryReader { geometry in
                    let narrow = geometry.size.width < (extra ? 174 : 332)
                    let imageWidth = geometry.size.width * (extra ? 0.27 : featured ? 0.45 : 0.39)
                    HStack(spacing: 0) {
                        copy(narrow: narrow)
                        picture.frame(width: imageWidth)
                            .overlay(alignment: .leading) {
                                VStack {
                                    Circle().frame(width: 11, height: 11)
                                    Spacer(minLength: 0)
                                    Circle().frame(width: 11, height: 11)
                                }
                                .foregroundStyle(PlayPrint.solid)
                                .padding(.vertical, -5)
                                .offset(x: -5.5)
                                .accessibilityHidden(true)
                            }
                    }
                }
                .frame(height: extra ? (compact ? 59 : 68) : compact ? 72 : featured ? 126 : 92)
            }
        }
        .overlay(alignment: .topTrailing) {
            if !tv || !option.enabled {
                Image(systemName: option.enabled ? "arrow.up.right" : "lock.fill")
                    .font(.system(size: extra || compact ? 8 : 10, weight: .bold))
                    .foregroundStyle(option.enabled ? PlayPrint.ivory : PlayPrint.gold)
                    .frame(width: extra || compact ? 16 : 21, height: extra || compact ? 16 : 21)
                    .background(ink, in: Circle())
                    .padding(extra || compact ? 4 : 6)
                    .accessibilityHidden(true)
                    .allowsHitTesting(false)
            }
        }
        .clipShape(.rect(cornerRadius: 10))
        .contentShape(.rect(cornerRadius: 10))
    }
}

struct PlayReceiverStandby: View {
    let title: String
    let detail: String

    var body: some View {
        GeometryReader { geometry in
            VStack(spacing: 0) {
                PlayPrintImage(art: "play-connect-nearby")
                    .frame(height: min(geometry.size.height * 0.49, 240))
                VStack(spacing: 3) {
                    Text(title)
                        .font(MotionBrand.font(.extraBoldItalic, geometry.size.height < 430 ? 28 : 37))
                        .accessibilityAddTraits(.isHeader)
                    Text(detail)
                        .font(MotionBrand.font(.medium, 16))
                        .foregroundStyle(PlayPrint.ivory.opacity(0.9))
                }
                .multilineTextAlignment(.center)
                .padding(12)
                .frame(maxWidth: .infinity)
                .foregroundStyle(PlayPrint.ivory)
                .background(Color(hex: "39205F"))
            }
            .frame(maxWidth: 610)
            .clipShape(.rect(cornerRadius: 12))
            .padding(.horizontal, 20).padding(.top, 42)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(PlayPrint.solid.ignoresSafeArea())
    }
}

/// A connected TV shows the choices; this phone is the controller (arrows + Select + Back) once the screen is ready. Before that (the
/// connection step: how to mirror, pairing) it keeps the touch screen.
struct PlayFlowRemote: View {
    @Bindable var flow: PlayFlow = .shared
    @Bindable var session: SportsSession = .shared
    var body: some View {
        if session.displayConnected && flow.step != .connection { PlayFlowPad(flow: flow) }
        else { PlayFlowScreen(flow: flow, remote: true) }
    }
}

/// The remote: what the TV has lit, the arrows, a big Select, then Invite + Back along the bottom: the same layout as the menu's
/// remote (MenuPointerPad), so Back stays where the thumb knows it (Adnan 12-06: "back button shouldn't be moved").
struct PlayFlowPad: View {
    @Bindable var flow: PlayFlow
    @State private var pressed = false
    private var lit: String { flow.options.first(where: { $0.id == flow.focusID })?.title ?? "Use the arrows" }
    var body: some View {
        VStack(spacing: 16) {
            HStack {
                PlayTitle(text: flow.title, size: 26, tracking: -0.5)
                Spacer()
            }
            .frame(height: 36)
            VStack(alignment: .leading, spacing: 2) {
                Text("SELECTED").font(MotionBrand.font(.semiBold, 15)).tracking(3.5).foregroundStyle(MotionBrand.n300)
                Text(lit).font(MotionBrand.font(.extraBoldItalic, 44)).foregroundStyle(MotionBrand.gold).lineLimit(1).minimumScaleFactor(0.6)
                    .accessibilityIdentifier("play-pointing")
                if !flow.notice.isEmpty { Text(flow.notice).font(MotionBrand.font(.medium, 15)).foregroundStyle(.white.opacity(0.9)) }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            MenuArrowPad { flow.moveFocus($0) }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .accessibilityIdentifier("play-arrows")
            ZStack {
                ZStack(alignment: .bottom) {
                    RoundedRectangle(cornerRadius: 32, style: .continuous).fill(MotionBrand.goldDeep)
                    RoundedRectangle(cornerRadius: 32, style: .continuous)
                        .fill(LinearGradient(colors: [MotionBrand.gold, MotionBrand.goldWordmark], startPoint: .top, endPoint: .bottom))
                        .padding(.bottom, pressed ? 0 : 6)
                }
                Text("SELECT").font(MotionBrand.font(.extraBoldItalic, 36)).foregroundStyle(MotionBrand.navyInk)
            }
            .frame(height: 120)
            .scaleEffect(pressed ? 0.95 : 1).animation(.easeOut(duration: 0.12), value: pressed)
            .shadow(color: MotionBrand.shadowInk.opacity(0.43), radius: 14, y: 12)
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0)
                .onChanged { _ in if !pressed { pressed = true } }
                .onEnded { _ in pressed = false; flow.chooseFocused() })
            .accessibilityElement().accessibilityLabel("Select").accessibilityAddTraits(.isButton)
            .accessibilityAction { flow.chooseFocused() }
            .accessibilityIdentifier("play-select")
            HStack(spacing: 12) {
                Button { ClubHub.shared.inviteFriends() } label: { Label("Invite", systemImage: "paperplane.fill") }
                    .buttonStyle(MotionButtonStyle(kind: .secondary)).accessibilityIdentifier("play-invite-friends")
                Button { flow.back() } label: { Label("Back", systemImage: "chevron.left") }
                    .buttonStyle(MotionButtonStyle(kind: .secondary)).accessibilityIdentifier("play-flow-back")
            }
        }
        .foregroundStyle(.white)
        .padding(.horizontal, 20).padding(.top, 16).padding(.bottom, 12)
        .background(ZStack { MotionBrand.background; RadialGradient(colors: [MotionBrand.lift.opacity(0.55), .clear], center: .center, startRadius: 0, endRadius: 360) }.ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("play-remote-pad")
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
