import SwiftUI
import Network

/// The menu (PLAN_PointerMenu.md): Unity's Hub scene is the game's only menu and the phone is its controller (MenuControllerView).
/// This owns that session: when to open the menu, the runtime start, the menu's commands and Unity's menu events, and the party's
/// presence relay. (The walk-around Plaza it replaced was removed 2026-11-15; "plaza", "station" and "bay" live on as names.)
///
/// With a TV the menu is on the TV. With none it is on the phone itself, full screen (MenuTouchPad; connecting a TV moves it onto
/// the TV). It never runs during a match (SportsSession owns the runtime then) or first-run onboarding. A station's own screen
/// (the locker, settings, a mode's match options) opens as a panel on the phone; nothing else ever replaces the controller: no
/// lobby screens, no Game Center sheets.
@MainActor @Observable
final class HubSession {
    static let shared = HubSession()
    enum Phase: Equatable { case off, booting, live, suspended, failed }

    private(set) var phase: Phase = .off
    /// The station or bay in use: the TV frames the hero, the phone shows its panel (the existing menu screen for it).
    private(set) var station: String?
    var notice = ""
    private(set) var sessionID = ""
    private var token: Int32 = 0
    /// The plaza scene is what Unity has loaded right now (false once a match replaced it).
    private(set) var loaded = false
    /// The TV's loading bar while the plaza boots, 0...1: the runtime starting, Unity's scene load, the plaza's build (Unity's
    /// loadProgress / buildProgress); 1 = ready, then the loading screen fades into the arrival fly-in.
    private(set) var loadProgress = 0.0
    /// What the loading bar is doing, from its progress.
    var loadStage: String {
        loadProgress >= 1 ? "Ready! Into the Plaza" : loadProgress >= 0.95 ? "Opening the gates"
            : loadProgress >= 0.72 ? "Getting your player ready" : loadProgress >= 0.12 ? "Building the Plaza" : "Starting up"
    }
    /// Seconds the full bar holds before the loading screen fades, and the fade (the fly-in starts with it).
    static let readyHold = 0.45, revealFade = 0.35
    private func progress(_ value: Double) {
        guard value.isFinite else { return }
        loadProgress = max(loadProgress, min(1, value))
    }

    /// What the bars draw: a LoadingPace (one steady speed over the time a boot usually takes, learned; eased to full once the
    /// plaza is ready), run by Core Animation, so the cold Unity start and the plaza's build, which hold the main thread, cannot
    /// freeze it (Adnan 10-26: "stuck on 12, then instantly fills"; 10-28: "freezing, then loading sporadically").
    private(set) var pace = LoadingPace.fixed(0)
    /// The bar now, 0...1.
    var loadShown: Double { pace.value(at: ProcessInfo.processInfo.systemUptime) }
    /// A boot starts: the bar sets off at the pace earlier boots took.
    private func beginPace() {
        paceKey = Self.bootsThisRun == 0 ? "hub-cold" : "hub"; Self.bootsThisRun += 1
        pace = LoadingPace(start: ProcessInfo.processInfo.systemUptime, expected: LoadingPace.expected(for: paceKey, default: paceKey == "hub-cold" ? 6 : 3))
    }
    /// The first boot starts Unity itself (slower than a boot back from a match): each is learned on its own.
    @ObservationIgnored private var paceKey = "hub"
    private static var bootsThisRun = 0
    @ObservationIgnored private var timer: Timer?
    @ObservationIgnored private var bootStarted = Date.distantPast
    @ObservationIgnored private var windowRetries = 0
    private(set) var foreground = true

    /// The TV went away while the app was out of sight (slid out), with the menu up on it: the menu waits for it (displayLost).
    @ObservationIgnored private var tvLostAt: Date?
    @ObservationIgnored private var foregroundAt = Date.distantPast
    /// How long after the app is back the held menu waits for its TV before it boots again on the phone.
    static let tvGrace: TimeInterval = 20
    /// `leaving`: the app went to the background. 11-27: only then does the nearby browse stop. A system prompt over the app
    /// (camera, Local Network) only makes it inactive, and stopping there wiped the friends' games found, so a join waiting on the
    /// prompt had nothing to join after Allow.
    func setForeground(_ active: Bool, leaving: Bool = true) {
        guard active != foreground else { if active { evaluate() } else if leaving { endNearbyBrowse() }; return }
        foreground = active
        if active { foregroundAt = Date() }
        if active { evaluate() } else { if leaving { endNearbyBrowse() }; updatePointer() }
    }

    private var session: SportsSession { .shared }
    private var menu: TennisMenu { .shared }

    // MARK: the pointer menu (PLAN_PointerMenu.md): the phone points at the TV

    /// The TV's screen: home, sport, modes:tennis, modes:golf, locker, shop, loading.
    private(set) var menuScreen = "home"
    /// The mode the TV's match setup is open for (MenuSetup), nil before the first.
    private(set) var menuSetupMode: String?
    /// What the TV's locker is showing (LockerTV): its sport and section.
    @ObservationIgnored private var lockerTVSport = "tennis"
    @ObservationIgnored private var lockerTVSection = "top"
    /// What the TV has lit under the pointer ("" = nothing).
    private(set) var menuHoverLabel = ""
    @ObservationIgnored private var menuHoverID = ""
    private(set) var recentred = false
    /// This phone drives the menu: no party, or the party's leader. Guests' TVs follow the leader's.
    var menuLeader: Bool { party == nil || partyService.isOwner }
    var menuLeaderName: String { party.flatMap { p in p.participants.first { $0.id == p.ownerID }?.name } ?? "The host" }
    var menuPlayerName: String? { session.players.indices.contains(session.playerIndex) ? MapSkin.shownName(session.players[session.playerIndex].name) : nil }
    @ObservationIgnored private var menuPhoneSent = false
    @ObservationIgnored private var menuPartySent = ""
    @ObservationIgnored private var menuStateScreen = ""
    @ObservationIgnored private var menuPhoneTitle: String?
    @ObservationIgnored private var menuTutorialSent = ""
    @ObservationIgnored private var menuCoachSent = ""
    @ObservationIgnored private var celebrationShown: Sport?
    /// The first-launch tip over the menu (OnboardingFlow.coach → MenuHud.Coach), sent whenever it changes. Back from a finished lesson the
    /// menu opens straight on the Tutorial, where the tip points at the next lesson.
    private func syncCoach() {
        guard phase == .live, menuLeader else { return }
        let flow = OnboardingFlow.shared
        if let done = flow.celebrating, flow.locked, celebrationShown != done, menuScreen == "home" {
            celebrationShown = done; menuCommand("menuGo", mode: "tutorial")
        }
        let tip = flow.coachJSON(tv: !onPhone)
        guard tip != menuCoachSent else { return }
        menuCoachSent = tip
        menuCommand("menuCoach", mode: tip)
    }
    /// Play's Tutorial lock and the lessons' state, for the TV's menu (MenuHud.Tutorial); sent whenever it changes.
    private func syncTutorial() {
        guard phase == .live else { return }
        let state = OnboardingFlow.shared.menuState
        guard state != menuTutorialSent else { return }
        menuTutorialSent = state
        menuCommand("menuTutorialState", mode: state)
    }

    /// ARROW FOCUS (Adnan 10-28): the TV's highlight moves with the arrow pad; Select presses what is lit (no cursor is sent).
    static let menuArrows = true
    func menuSelect(_ down: Bool) {
        if down { if session.haptics { UIImpactFeedbackGenerator(style: .medium).impactOccurred() } }
        if Self.menuArrows { if down { menuCommand("menuSelect") }; return }
        MenuPointerSource.shared.select(down)
    }
    /// One arrow step ("up", "down", "left", "right").
    func menuMove(_ direction: String) {
        menuCommand("menuMove", mode: direction)
        if session.haptics { UISelectionFeedbackGenerator().selectionChanged() }
    }
    /// The menu thumbstick moves the cursor.
    func menuStick(x: Double, y: Double, magnitude: Double) { MenuPointerSource.shared.stick(x: x, y: y, magnitude: magnitude) }
    func menuBack() { menuCommand("menuBack"); haptic() }
    func menuRecenter() {
        MenuPointerSource.shared.recenter(); menuCommand("menuRecenter"); haptic()
        recentred = true; DispatchQueue.main.asyncAfter(deadline: .now() + 1.4) { [weak self] in self?.recentred = false }
    }
    func menuTouch(x: Double, y: Double, down: Bool) {
        guard phase == .live, foreground, token != 0 else { return }
        MenuPointerSource.shared.touch(token: token, x: x, y: y, down: down, shown: true)
    }
    /// A menu command, under the menu's own session.
    private func menuCommand(_ action: String, mode: String? = nil, extra: [String: Any] = [:]) {
        guard foreground, phase == .live else { return }
        var message: [String: Any] = ["version": 1, "session": sessionID, "action": action]
        if let mode { message["mode"] = mode }
        message.merge(extra) { _, new in new }
        sendJSON(message)
    }
    /// The pointer runs while this phone drives the menu on the TV (not with a detail screen open on the phone, never with a match).
    private func updatePointer() {
        let want = !Self.menuArrows && foreground && !onPhone && menuLeader && !panelOpen && onlineBench == nil && !ClubHub.shared.hubOpen
            && phase == .live && !session.active && token != 0
        if want { MenuPointerSource.shared.start(token: token) } else if MenuPointerSource.shared.isRunning { MenuPointerSource.shared.stop() }
    }
    /// The phone's detail screen opened or closed: the TV dims ("Finish on your phone") or comes back.
    private func syncMenuPhone(force: Bool = false) {
        guard phase == .live else { return }
        // (a lesson's play-safe card is on the phone too: the TV says so; the first-launch tips are on the menu itself, MenuHud.Coach)
        let safe = PlaySafeGate.shared.request, asking = permissions.request
        let open = panelOpen || onlineBench != nil || ClubHub.shared.hubOpen || (station.map { Self.partyBays.contains($0) } ?? false && party != nil) || safe != nil || asking != nil
        // (a permission card, 11-21: the TV says what the phone is asking about)
        let title = asking.map { r -> String in
            switch r.kind {
            case .camera: "Camera for tennis"
            case .localNetwork: "Phones nearby"
            case .gameCenter: "Game Center"
            case .notifications: "Notifications"
            }
        } ?? safe.map { r -> String in
            switch r.kind {
            case .tutorial: "Tutorial"
            case .gate: "\(r.sport.title.capitalized) lesson or skip"
            case .lesson: "\(r.sport.title.capitalized) lesson"
            case .game: "Play safe"
            }
        }
        guard open != menuPhoneSent || force || (open && title != nil && title != menuPhoneTitle) else { return }
        menuPhoneSent = open; menuPhoneTitle = title
        menuCommand("menuPhone", mode: open ? "on" : "off", extra: title.map { ["reason": $0] } ?? [:])
    }
    /// Who drives (leader) and whether the solo modes are locked (friends here): the TV styles its lists by it.
    private func syncMenuParty() {
        guard phase == .live else { return }
        let key = "\(menuLeader)|\(soloLocked)"
        guard key != menuPartySent else { return }
        menuPartySent = key
        menuCommand("menuParty", extra: ["leader": menuLeader, "soloLocked": soloLocked])
        if let p = party, !menuLeader { menuCommand("menuTag", mode: "HOST", extra: ["remote": p.ownerID]) }
    }
    /// The mode name for the TV's loader, from the bench the match was started from.
    var menuLaunchLabel: String {
        switch station ?? returnBay ?? "" {
        case "bay-tennis-exhibition": "Exhibition"; case "bay-tennis-campaign": "Campaign"; case "bay-tennis-training": "Training"; case "bay-tennis-calibration": "Calibration"
        case "bay-golf-round": "Round"; case "bay-golf-daily": "Daily Hole in One"; case "bay-golf-pass", "bay-bowling-pass", "bay-baseball-pass": "Pass the phone"; case "bay-tennis-online", "bay-golf-online", "bay-bowling-online", "bay-baseball-online": "Online"
        case "bay-bowling-play": "10 frames"; case "bay-bowling-exhibition": "Exhibition"; case "bay-baseball-play": "Exhibition"; case "bay-baseball-home": "Exhibition (home)"
        default: ""
        }
    }
    // MARK: Daily Hole in One (DailyHoleInOne.swift)

    /// Today's Daily Hole in One from the TV's Daily Challenges: one go a day (played: the world board instead).
    func startHoleInOne() {
        let daily = DailyHoleInOne.shared
        if daily.playedToday { menuCommand("menuGo", mode: MenuDaily.board); return }
        let day = daily.today
        startFromMenu("bay-golf-daily") {
            TennisMenu.shared.openFromPlaza(.main)
            var launch = MenuLaunch(sport: .golf, mode: .round); launch.holeInOne = day
            TennisMenu.shared.begin(launch, skipMap: true)
        }
    }
    /// A Daily Challenge notification was tapped: the menu opens on Daily Challenges (the world board once played), now or as soon as it is up.
    @ObservationIgnored private var dailyRequested = false
    func openDailyChallenge() {
        dailyRequested = true
        // (tapped from the lock screen: the app comes to the front and the menu may still be booting; the plaza's ready also checks)
        Task { @MainActor [weak self] in
            for _ in 0..<60 {
                guard let self, self.dailyRequested else { return }
                if self.phase == .live, self.loaded, self.foreground, !self.session.active { self.dailyRequested = false; self.goToDaily(); return }
                try? await Task.sleep(for: .milliseconds(500))
            }
        }
    }
    private func goToDaily() { menuCommand("menuGo", mode: DailyHoleInOne.shared.playedToday ? MenuDaily.board : MenuDaily.screen) }
    /// Today's challenge and the world board to the TV's daily screens.
    func sendDaily() { menuCommand("menuDailyState", mode: DailyHoleInOne.shared.boardJSON()) }
    /// The Leaderboards screen's tab, board and rows to the TV (Leaderboards.json).
    func sendBoards() { menuCommand("menuBoardState", mode: Leaderboards.shared.json()) }
    /// The PROGRESSION tab's level, track and Match Tickets (ProgressionMenu.json); also the level on the TV's name chip and plate.
    func sendProgress() { menuCommand("menuProgressState", mode: ProgressionMenu.json()) }
    /// The plaza is back: the board as it stands, and straight to it after a finished challenge.
    private func syncDaily() {
        sendDaily()
        sendProgress()
        let daily = DailyHoleInOne.shared
        if daily.boardPending { daily.boardPending = false; menuCommand("menuGo", mode: MenuDaily.board) }
        else if dailyRequested, !session.active { dailyRequested = false; goToDaily() }
    }

    /// A menu event while a match loads behind the menu (SportsSession owns the runtime's events then).
    func menuEvent(_ type: String, _ message: String) { handleMenu(type, message) }

    private func handleMenu(_ type: String, _ message: String) {
        switch type {
        case "menuScreen": menuScreen = message; Analytics.screen(message); OnboardingFlow.shared.menuScreenChanged(message)
        // NEXT on a first-launch tip over the menu (MenuHud.Coach)
        case "menuCoach": OnboardingFlow.shared.coachNext(message)
        case "menuHover":
            let f = message.split(separator: "|", maxSplits: 1, omittingEmptySubsequences: false).map(String.init)
            let id = f.first ?? "", label = f.count > 1 ? f[1] : ""
            if id != menuHoverID, !id.isEmpty, session.haptics { UISelectionFeedbackGenerator().selectionChanged() }
            menuHoverID = id; menuHoverLabel = label
        case "menuOpen":
            guard !message.isEmpty else { return }
            notice = ""
            useStation(message)
            syncMenuPhone(force: true); updatePointer()
        case "menuLook":
            let f = message.split(separator: "|", maxSplits: 1, omittingEmptySubsequences: false).map(String.init)
            guard f.count == 2, Player.outfitSlots.contains(f[0]), session.players.indices.contains(session.playerIndex) else { return }
            if f[1].isEmpty { session.players[session.playerIndex].clearOutfit(f[0]) } else { session.players[session.playerIndex].setOutfitHex(f[0], f[1]) }
            session.savePlayers()
        // the TV's locker (LockerTV): which sport and section it is showing, and each pick on it
        case "menuLocker":
            let f = message.split(separator: "|", maxSplits: 1, omittingEmptySubsequences: false).map(String.init)
            guard f.count == 2 else { return }
            lockerTVSport = f[0]; lockerTVSection = f[1]
            if let json = LockerTV.json(sport: lockerTVSport, section: lockerTVSection) { menuCommand("menuLockerState", mode: json) }
        case "menuLockerSet":
            let f = message.split(separator: "|", maxSplits: 1, omittingEmptySubsequences: false).map(String.init)
            guard f.count == 2 else { return }
            if session.haptics { UISelectionFeedbackGenerator().selectionChanged() }
            LockerTV.set(f[0], f[1])
            if let json = LockerTV.json(sport: lockerTVSport, section: lockerTVSection) { menuCommand("menuLockerState", mode: json) }
        // the TV's ITEM SHOP (12-03): describe it, and CLAIM (free) puts an item on this phone's locker shelves
        case "menuShop":
            if let json = ItemShop.json() { menuCommand("menuShopState", mode: json) }
        case "menuShopClaim":
            if ItemShop.claim(message), session.haptics { UINotificationFeedbackGenerator().notificationOccurred(.success) }
            if let json = ItemShop.json() { menuCommand("menuShopState", mode: json) }
        case "menuStart": if session.haptics { UINotificationFeedbackGenerator().notificationOccurred(.success) }
        // the TV's match setup (MenuSetup): describe the screen, apply a change, start
        case "menuSetup":
            menuSetupMode = message; menuLocalMode = Self.localPlaySport(message) != nil ? message : nil; localPlaySent = ""
            if let json = MenuSetup.json(message) { menuCommand("menuSetupState", mode: json) }
        case "menuSet":
            // 11-26 (Adnan: "local play ... just defaults to two"): the players screen sends its count before "menuSetup", so on the first
            // LOCAL PLAY after launch there was no setup mode yet and the pick was dropped (passPlayers stayed 2). The count belongs to
            // the LOCAL PLAY that is open ("menuLocal" came first), whatever setup was open before.
            let players = message.hasPrefix("players|")
            guard let mode = players ? (menuLocalMode ?? menuSetupMode) : menuSetupMode else { return }
            if session.haptics { UISelectionFeedbackGenerator().selectionChanged() }
            MenuSetup.set(mode, message)
            if let json = MenuSetup.json(mode) { menuCommand("menuSetupState", mode: json) }
        // LOCAL PLAY (golf or bowling) opened on the menu: its players screen comes first, and phones nearby are offered the game
        case "menuLocal": menuLocalMode = Self.localPlaySport(message) != nil ? message : nil
        case "menuSetupStart":
            guard MenuSetup.modes.contains(message) else { return }
            if session.haptics { UINotificationFeedbackGenerator().notificationOccurred(.success) }
            MenuSetup.start(message)
        case "menuCancel": if session.active { session.end() }
        // PLAY → Daily Challenges (MenuHud.Daily.cs): start today's Daily Hole in One; reroll a daily quest; refresh world board
        case "menuDaily": startHoleInOne()
        case "menuDailyLoad": sendDaily(); Task { await DailyHoleInOne.shared.load() }
        case "menuQuestReroll":
            if ProfileStore.shared.rerollQuest(id: message) != nil { haptic(); sendDaily() }
        // SEASONS 12-05: the Leaderboards screen (MenuHud.Boards.cs): a tab, Friends/World/Around me, the next board, or a fresh load
        case "menuBoardLoad", "menuBoardTab", "menuBoardScope", "menuBoardNext", "menuBoardOpen":
            Leaderboards.shared.handle(type, message); sendBoards()
        // PROGRESSION tab (12-05): describe it; equip an unlocked Match Ticket
        case "menuProgress": sendProgress()
        case "menuFlairEquip":
            if ProgressionMenu.equip(message) { haptic() }
            sendProgress()
        case "menuState":
            // the leader's screen and cursor, for the party's TVs (≤15 a second; a screen change goes reliably)
            guard let party, partyService.isOwner, party.participants.count >= 2 else { return }
            let screen = message.split(separator: "|").first.map(String.init) ?? ""
            let changed = screen != menuStateScreen; menuStateScreen = screen
            partyService.sendHub("hubEvent", payload: "menu|" + message, reliable: changed)
        default: break
        }
    }

    /// Should the plaza be up right now? Whenever no match has the runtime: on the TV with one connected, on the phone without.
    var wanted: Bool {
        !session.active && !SportsSession.benchmark && phase != .failed && !runtimeMissing
    }
    /// The menu is on this phone's own screen (no TV): Unity draws it full screen, under MenuTouchPad.
    private(set) var onPhone = false
    /// No Unity in this build (the simulator): the plaza cannot open at all.
    private(set) var runtimeMissing = false
    /// A station's own screen is open on the phone (the locker, settings, a bay's match options). Never a lobby or home screen.
    var panelOpen: Bool { station != nil && Self.panelScreens(menu.screen) }
    /// The phone is the plaza's controller (the plaza is opening, on, or could not open and offers Try again).
    var drivesPhone: Bool { wanted && (phase == .booting || phase == .live) }
    /// Screens a station's panel may show. Anything else (home, the old play / online / lobby screens) ends the station.
    static func panelScreens(_ screen: MenuScreen) -> Bool {
        switch screen {
        case .character, .settings, .howTo, .campaign, .training, .exhibition, .localPlayers, .map, .loading, .story, .results, .postMatch: true
        default: false
        }
    }

    /// Called whenever something the decision depends on changes (display, match, menu screen, settings).
    func evaluate() {
        guard foreground else { return }
        // the panel's own Back / Done went past the station's screens (home, or an old menu screen): the station is finished
        if let s = station, !Self.partyBays.contains(s), s != Self.nearbyBay, Self.castSport(s) == nil, !Self.panelScreens(menu.screen) {
            station = nil; returnBay = nil
            if menu.screen != .main && menu.screen != .title { menu.openFromPlaza(.main) }
        }
        // the plaza never shows a lobby screen: a party lives in the plaza itself
        if drivesPhone, menu.screen.isOnline { menu.openFromPlaza(.main) }
        if wanted { enter() } else if phase == .live || phase == .booting { suspend() }
        syncMenuPhone(); updatePointer()
    }

    // MARK: lifecycle

    private func enter() {
        let wantPhone = !session.displayConnected
        if let lost = tvLostAt {
            if !wantPhone, phase == .live, loaded, let tv = SportsDisplays.shared.external {
                // the TV is back: the same menu goes on there (no loading screen)
                tvLostAt = nil
                SportsDiagnostics.write(String(format: "hub: TV back after %.0f s, menu kept", Date().timeIntervalSince(lost)))
                SportsRuntime.shared().attach(to: tv)
                command("hubDisplay", mode: "tv")
                startTimer(); syncMenuPhone(force: true); syncMenuParty(); updatePointer()
                let launch = sessionID
                DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self] in
                    guard let self, self.sessionID == launch, self.phase == .live, !self.onPhone else { return }
                    self.reveal()
                }
                return
            }
            let waited = Date().timeIntervalSince(foregroundAt)
            if phase == .live, wantPhone, waited < Self.tvGrace {
                DispatchQueue.main.asyncAfter(deadline: .now() + Self.tvGrace - waited + 0.1) { [weak self] in self?.evaluate() }
                return
            }
            // no TV in time: the menu boots again on the phone
            tvLostAt = nil
            SportsDiagnostics.write("hub: TV did not come back, menu moves to the phone")
            if !onPhone { endUnitySession(); phase = .off; loaded = false; station = nil; returnBay = nil; arriving = false }
        }
        // 11-25 (Adnan: "when someone airplays while in the menu, it shouldnt restart the app and make them do a loading screen again"):
        // a TV connected under the running menu: its picture moves there as it is, with no reload (MoveHubDisplay in Unity)
        if phase == .live, loaded, onPhone, !wantPhone, !arriving, let tv = SportsDisplays.shared.external {
            moveToTV(tv); return
        }
        // a TV was connected or went away: the plaza moves to the screen there is now (it boots again there)
        if phase != .off, phase != .failed, onPhone != wantPhone {
            SportsDiagnostics.write("hub moves to the \(wantPhone ? "phone" : "TV")")
            endUnitySession()
            timer?.invalidate(); timer = nil; phase = .off; loaded = false; station = nil; arriving = false
            if onPhone { SportsDisplays.shared.endPhonePlaza() }
        }
        switch phase {
        case .live: reveal(); return
        case .booting: return
        case .suspended where loaded:
            SportsRuntime.shared().pause(false); phase = .live; reveal(); startTimer(); sendLook(); return
        default: break
        }
        onPhone = wantPhone
        guard let window = onPhone ? SportsDisplays.shared.phonePlazaWindow() : SportsDisplays.shared.external else {
            // (at launch the app's own window may not be registered yet: look again shortly)
            if onPhone, windowRetries < 20 { windowRetries += 1; DispatchQueue.main.asyncAfter(deadline: .now() + 0.25) { [weak self] in self?.evaluate() } }
            return
        }
        windowRetries = 0
        phase = .booting; bootStarted = Date(); lastBootSignal = bootStarted; heardFromUnity = false
        notice = ""; loadProgress = 0; beginPace(); progress(0.03); revealedOnPhone = false
        sessionID = UUID().uuidString; token = Int32.random(in: 1...Int32.max); loaded = false
        menuScreen = "home"; menuHoverLabel = ""; menuHoverID = ""; menuPhoneSent = false; menuPartySent = ""
        if onPhone { returnBay = nil }   // (no benches without a TV)
        SportsDiagnostics.write("hub boot session=\(sessionID) on \(onPhone ? "phone" : "TV")")
        // A display cycle first: the first Unity start blocks the main thread while it boots.
        let launch = sessionID, phone = onPhone
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in
            guard let self, self.sessionID == launch, self.phase == .booting, self.wanted else { return }
            // UIKit may have become inactive before SwiftUI delivered scenePhase.
            // Starting Unity here could render after iOS has suspended Metal.
            guard self.foreground, UIApplication.shared.applicationState == .active else { self.phase = .off; return }
            do { try SportsRuntime.shared().load(in: window, controllerReplica: phone); RacketFeel.apply() }
            catch {
                // no Unity in this build (the simulator): there is no plaza to show at all
                if (error as NSError).domain == "SportsRuntime" && (error as NSError).code == 1 { self.runtimeMissing = true }
                if phone { SportsDisplays.shared.endPhonePlaza() }
                self.fail(error.localizedDescription); return
            }
            if phone { SportsDisplays.shared.showPhonePlaza() }
            self.progress(0.12)
            SportsRuntime.shared().pause(false)
            self.lastBootSignal = Date()   // (a cold Unity start blocked until now)
            self.startTimer()
            self.sendStart()
        }
    }

    /// The live menu goes from the phone's own screen to the TV that just connected, without a new boot: Unity's view goes back to
    /// its own window, its camera to the TV, and the TV's own window lifts once Unity has drawn there (hubDisplayReady).
    private func moveToTV(_ tv: UIWindow) {
        SportsDiagnostics.write("hub moves to the TV (no reload)")
        onPhone = false; revealedOnPhone = false; menuPhoneSent = false
        SportsDisplays.shared.endPhonePlaza()
        SportsRuntime.shared().attach(to: tv)
        command("hubDisplay", mode: "tv")
        SportsDisplays.shared.phoneOrientationChanged()
        syncMenuPhone(force: true); syncMenuParty(); updatePointer()
        // (a TV that never shows a frame: the TV window lifts anyway, the menu still answers the phone)
        let launch = sessionID
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self] in
            guard let self, self.sessionID == launch, self.phase == .live, !self.onPhone else { return }
            self.reveal()
        }
    }

    /// A match takes the runtime: idle Unity (the match's own screens take over).
    private func suspend() {
        endNearbyBrowse()
        if phase == .booting { phase = .off; timer?.invalidate(); timer = nil; if onPhone { SportsDisplays.shared.endPhonePlaza() }; return }
        phase = .suspended; timer?.invalidate(); timer = nil
        if onPhone { SportsDisplays.shared.endPhonePlaza() } else { SportsDisplays.shared.showMenu() }
        if !session.active { SportsRuntime.shared().pause(true) }
    }

    /// What the last match was launched from (bayForLaunch). Back from it, the start says `screen: home` and there is no arrival.
    private(set) var returnBay: String?

    // MARK: after an online match (a party's, or a quick match from an online bench)

    /// The match's result is on the TV: the phone offers Back to the Plaza (the line says who won). Nil otherwise.
    private(set) var matchOver: String?
    func onlineMatchFinished(_ line: String) { matchOver = line; searching = false }
    /// Leave game: back to the Plaza from an online match, at its end or mid-match, at once. In a party you stay in it (the game ends
    /// for everyone when the leader leaves it or fewer than two would play on: MultiplayerService.leaveGame); a quick match is left.
    func leaveOnlineMatch(_ lobby: MultiplayerService? = nil) {
        matchOver = nil
        let service = lobby ?? partyService
        if service.lobby != nil { service.leaveGame() }
        if session.multiplayerMatchID != nil { session.end() }
    }
    /// Leave party (from a game too): out of the game and the party; this phone is back in its own Plaza.
    func leaveParty() {
        matchOver = nil
        // 12-01: a friend leaving a Nearby group (pause › Leave party): out of the game and the group; the others play on
        if partyService.nearbyPhones, !partyService.isOwner { partyService.leave("left the group"); nearbyJoinedID = nil }
        ClubHub.shared.leaveParty()
        if session.multiplayerMatchID != nil { session.end() }
        if menu.screen != .main && menu.screen != .title { menu.openFromPlaza(.main) }
        evaluate()
    }
    /// What each choice does for this player now (the pause menus say it before they leave).
    var leaveGameLine: String {
        // in a match: the line the pause menu's Leave match says (MatchExit), so every leave button tells the same story
        if session.multiplayerMatchID != nil, partyService.lobby != nil { return MatchExit.consequence(session, service: partyService) }
        let service = partyService
        // 12-01 (Adnan: "if the host leaves, everyone leaves and stays in the party, if a person leaves and they arent the host they can
        // choose to leave the game only or leave the lobby as well")
        if service.nearbyPhones, let lobby = service.lobby {
            if service.isOwner || lobby.phase == .results { return "The game ends for everyone, and your group stays together for the next one." }
            let ends = lobby.competitors.filter { $0.id != service.localID }.count < 2
            return ends ? "The game ends, and you stay in the group with everyone." : "The others play on. You stay in the group and wait for them."
        }
        guard service.isParty, let lobby = service.lobby else { return "You go back to the Plaza." }
        if lobby.phase == .results { return "Everyone goes back to the Plaza together." }
        let ends = service.isOwner || lobby.competitors.filter { $0.id != service.localID }.count < 2
        return ends ? "The game ends for everyone, and the party goes back to the Plaza together." : "The others play on. You wait for them in the Plaza."
    }
    var leavePartyLine: String {
        if partyService.nearbyPhones, !partyService.isOwner {
            return "You leave \(partyService.hostName)'s group and its game. To play together again, they invite you again."
        }
        let leader = partyService.lobby.flatMap { l in l.participants.first { $0.id == l.ownerID } }
        let whose = partyService.isOwner || leader == nil ? "the party" : "\(leader!.name)'s party"
        return "You leave \(whose) and go back to your own Plaza. To play together again, you need a new invite."
    }
    /// In a friends' party (the pause menus offer Leave party too).
    /// (12-01: a friend in a Nearby group too: Leave game keeps the group, Leave party leaves it. The host only leaves the game,
    /// which brings everyone back to the group.)
    var inParty: Bool { partyService.lobby != nil && (partyService.isParty || partyService.nearbyPhones && !partyService.isOwner) }
    /// The app is open again after `seconds` in the background (AwayPolicy): past the away limit an online match or a party is left
    /// (the others have already gone on without this phone), and the phone is back in the Plaza with a line saying why.
    func returned(after seconds: TimeInterval) {
        let service = partyService
        let inMatch = session.multiplayerMatchID != nil
        let outcome = AwayPolicy.outcome(away: seconds, inOnlineMatch: inMatch, inParty: service.lobby != nil || ClubHub.shared.party != nil,
                                         droppedFromMatch: service.droppedFromMatch)
        guard outcome != .stay else { return }
        // 12-01: phones in the same room never leave their game by themselves, however long the app was away
        if service.nearbyPhones { SportsDiagnostics.write("away \(Int(seconds)) s: staying in the nearby game"); return }
        SportsDiagnostics.write("away \(Int(seconds)) s: \(outcome)")
        matchOver = nil
        // too long for the match, not for the party (it waits partyLimit): only the game is left
        if outcome == .leaveMatch, service.isParty { service.leaveGame() }
        else { service.leave(); ClubHub.shared.leaveParty() }
        if inMatch { session.end() }
        notice = AwayPolicy.notice(for: outcome)
        if menu.screen != .main { menu.openFromPlaza(.main) }
        evaluate()
    }
    /// The online match stopped on this phone (its lobby is back in the plaza, or it was left).
    func onlineMatchEnded() { matchOver = nil; if menu.screen != .main { menu.openFromPlaza(.main) } }
    /// A match ended. Stopped while loading or quit early: `returnBay` is forgotten.
    func sessionEnded(finished: Bool) {
        if !finished { returnBay = nil }; updatePointer()
        // 12-04: a tournament match just ended (win or loss): its bracket shows once the menu is back
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) { TennisBracketOverlay.matchEnded() }
    }
    /// Leader: stop the party's quick play search (the party stays as it was).
    func cancelPartySearch() {
        guard partyService.isParty, partyService.isOwner, partyService.searching else { return }
        partyService.cancelSearch(); notice = "Search cancelled."; haptic()
    }
    /// What a launch from the menu on the TV is made from (a party's guests too): the mode's station ("bay-…"), or "menu". Nil when
    /// the menu is not up on a TV (it is on the phone, or not loaded): a normal launch.
    func bayForLaunch() -> String? {
        guard phase == .live, loaded, !onPhone else { return nil }
        return station.flatMap { $0.hasPrefix("bay-") ? $0 : nil } ?? "menu"
    }
    /// A match took the runtime (SportsSession.start): its scene replaces the plaza (from a bay: once it is ready behind it).
    /// Launches made from a bay (behind the plaza), for tests and diagnostics.
    private(set) var bayLaunches = 0
    func runtimeTaken(bay: String? = nil) {
        if let bay { returnBay = bay; bayLaunches += 1 }
        timer?.invalidate(); timer = nil; station = nil; endNearbyBrowse(); nearbyJoining = nil
        // 11-27 (Adnan: "when one person finishes/leaves the game, their screen goes black and they have to reset the app"): the
        // menu on a phone with no TV kept its window here (suspend() never ran: the phase was already .suspended), and the next
        // menu reused it with Unity's view gone from it. Let it go now, as suspend() does, before the match attaches its own.
        if onPhone { SportsDisplays.shared.endPhonePlaza(); revealedOnPhone = false }
        if phase != .off { phase = .suspended }
        loaded = false
    }

    /// The TV went away: the plaza on it is gone (it opens again on the phone).
    func displayLost() {
        guard !onPhone else { return }
        // 11-25 (Adnan: "when someone slides out of the game on accident, it should pause it and let them come back for at least 15
        // seconds or a short period of time before forcing a reset"): iOS takes the AirPlay screen away about a second after the app
        // leaves the screen. The menu keeps running and waits for the TV (tvGrace after the app is back) instead of booting again.
        if UIApplication.shared.applicationState != .active, phase == .live, loaded {
            tvLostAt = Date(); timer?.invalidate(); timer = nil; endNearbyBrowse()
            SportsDiagnostics.write("hub: TV gone while away, holding the menu for it")
            return
        }
        timer?.invalidate(); timer = nil; endNearbyBrowse()
        endUnitySession()
        phase = .off; loaded = false; station = nil; returnBay = nil; arriving = false
    }

    private func fail(_ message: String) {
        SportsDiagnostics.write("hub failed: \(message)")
        timer?.invalidate(); timer = nil; loaded = false; endNearbyBrowse()
        phase = .failed; notice = message; pace.hold(at: ProcessInfo.processInfo.systemUptime)
        if !onPhone { SportsDisplays.shared.showMenu() }   // (the TV says so; the phone offers Try again)
    }
    /// Try the plaza again after a failure.
    func retry() { if phase == .failed { phase = .off; notice = ""; autoRetried = false; evaluate() } }

    /// Unity drops a plaza start while it is still loading another one, so a boot that is given up (the plaza moving to a TV that
    /// just connected, or a stalled boot) is ended first: otherwise the new boot waits forever and only a manual retry got through.
    private func endUnitySession() {
        if (loaded || phase == .booting) && !session.active { sendJSON(["version": 1, "session": sessionID, "action": "end"]) }
    }
    /// The boot's last sign of life from Unity (its start, a progress event), and whether Unity has answered this session at all.
    @ObservationIgnored private var lastBootSignal = Date.distantPast
    @ObservationIgnored private var lastStartSent = Date.distantPast
    @ObservationIgnored private var heardFromUnity = false
    @ObservationIgnored private var autoRetried = false
    /// A boot with no progress for this long is given up (Unity's own display and first-frame waits are 8 s each).
    static let bootStall: TimeInterval = 20
    /// Unity has not answered a start for this long: send it again (a start for the same session is ignored once it is loading).
    static let startResend: TimeInterval = 3
    /// No progress: end it and boot once more by itself, as a tap on Try again would; only a second stall shows the failure.
    private func bootStalled() {
        guard !autoRetried else { fail("The plaza did not open. Showing the classic menu."); return }
        autoRetried = true
        SportsDiagnostics.write("hub boot stalled after \(String(format: "%.1f", Date().timeIntervalSince(bootStarted))) s: booting again")
        endUnitySession()
        timer?.invalidate(); timer = nil; loaded = false; phase = .off
        if onPhone { SportsDisplays.shared.endPhonePlaza() }
        evaluate()
    }

    /// On a phone with no TV: the loading screen has faded and the plaza shows above the controls.
    private(set) var revealedOnPhone = false
    private func reveal() {
        guard phase == .live, !arriving else { return }
        SportsDisplays.shared.hubRevealing()
        if onPhone { revealedOnPhone = true } else { SportsDisplays.shared.external?.isHidden = true }
    }
    /// The loading screen fading into the arrival (between the full bar and the plaza on the TV).
    private(set) var arriving = false
    /// A fresh boot reached 100 %: the full bar holds a moment, then the loading screen fades off the TV as Unity's camera flies in
    /// from high over the plaza to behind the hero (hubArrive).
    /// The friends-list prompt (once ever), once the player is in the plaza: Apple only lists friends who both allowed it.
    private func askForFriendsOnce() { ClubSignIn.askForFriendsOnce() }
    private func arrive() {
        arriving = true
        let launch = sessionID
        // the bar eases the rest of the way before the full bar's hold starts
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.readyHold + max(0, pace.end - ProcessInfo.processInfo.systemUptime)) { [weak self] in
            guard let self, self.sessionID == launch else { return }
            self.command("hubArrive")
            SportsDisplays.shared.hubRevealing()   // (the cover of a return from a game lifts with the reveal)
            if self.onPhone {
                withAnimation(.easeOut(duration: Self.revealFade)) { self.revealedOnPhone = true }
                DispatchQueue.main.asyncAfter(deadline: .now() + Self.revealFade) { self.arriving = false; self.askForFriendsOnce() }
                return
            }
            guard self.phase == .live, self.wanted, let tv = SportsDisplays.shared.external else { self.arriving = false; return }
            UIView.animate(withDuration: Self.revealFade, animations: { tv.alpha = 0 }) { _ in
                tv.isHidden = true; tv.alpha = 1; self.arriving = false; self.askForFriendsOnce()
            }
        }
    }

    /// A menu screen on the phone over the plaza (☰ shortcuts, the Party button), with `taps` made on it.
    func openPanel(_ screen: MenuScreen, taps: [String] = []) {
        menu.openFromPlaza(screen)
        for tap in taps { menu.tap(tap) }
        evaluate()
    }

    // MARK: stations and bays (phase 2: each opens the existing menu screen for it on the phone)

    /// What a station or bay opens: a menu screen (as a panel on the phone, with `taps` made on it), or an action.
    struct Route { var screen: MenuScreen?; var taps: [String] = []; var action: (@MainActor () -> Void)? = nil }
    static func route(_ id: String) -> Route? {
        switch id {
        case "rack-club": Route(screen: .character, taps: ["lk-sport-golf", "lk-slot-club"])
        case "look-mirror": Route(screen: .character, taps: ["lk-tab-customize"])
        case "emote-mirror": Route(screen: .character, taps: ["lk-tab-emotes"])
        case "desk-settings": Route(screen: .settings)
        case "screen-howto": Route(screen: .howTo)
        case "shelf-trophies": Route(screen: .campaign)
        case "mailbox-feedback": Route(action: { BetaFeedback.open() })
        case "board-invite": Route(action: { HubSession.shared.inviteFriends() })
        // every bench is one sport and one mode, straight to its own screen
        case "bay-tennis-exhibition": Route(screen: .exhibition)
        case "bay-tennis-training": Route(screen: .training)
        // aim calibration: the practice court where the player swings at left / straight / right targets (SportsSession.beginAimingSetup)
        case "bay-golf-round": Route(action: { TennisMenu.shared.openFromPlaza(.main); TennisMenu.shared.begin(MenuLaunch(sport: .golf, mode: .round)) })   // the course picker
        case "bay-golf-pass": Route(screen: .localPlayers)   // how many players, then straight into the round
        // bowling (pointer menu rows): the venue picker; how many bowlers then the venue
        case "bay-bowling-play": Route(action: { TennisMenu.shared.openFromPlaza(.main); TennisMenu.shared.begin(MenuLaunch(sport: .bowling, mode: .round)) })
        case "bay-bowling-pass": Route(action: { TennisMenu.shared.passThePhone(.bowling) })
        case "bay-bowling-exhibition": Route(action: { TennisMenu.shared.openFromPlaza(.main); TennisMenu.shared.begin(MenuLaunch(sport: .bowling, mode: .exhibition)) })
        // the online benches: with your party, its bench (that sport); alone, a quick match with other players of that sport
        case "bay-tennis-online": Route(action: { let hub = HubSession.shared; hub.useOnlineBench(.tennis, doubles: hub.benchDoublesPick); hub.benchDoublesPick = false })
        case "bay-golf-online": Route(action: { HubSession.shared.useOnlineBench(.golf) })
        case "bay-bowling-online": Route(action: { HubSession.shared.useOnlineBench(.bowling) })
        // baseball: one park; you against the computer, or two people passing the phone (each bats their half)
        case "bay-baseball-play": Route(action: { TennisMenu.shared.startBaseball(pass: false) })
        case "bay-baseball-home": Route(action: { TennisMenu.shared.startBaseball(pass: false, home: true) })
        case "bay-baseball-pass": Route(action: { TennisMenu.shared.startBaseball(pass: true) })
        case "bay-baseball-online": Route(action: { HubSession.shared.useOnlineBench(.baseball) })
        // two phones in one room, one TV (a menu entry, not a place to walk to): hosts a nearby tennis game; the friend's phone offers "Join …?"
        case "bay-tennis-nearby": Route(action: { HubSession.shared.useNearbyBench() })
        // phone casting (PLAN_PhoneCasting_GolfBowling.md): this phone is the screen; friends' phones nearby join as the players
        case "bay-golf-cast": Route(action: { HubSession.shared.useCastScreen(.golf) })
        case "bay-bowling-cast": Route(action: { HubSession.shared.useCastScreen(.bowling) })
        // PLAY → TUTORIAL (MenuHud.Tutorial): a lesson's how-to-play + safety card on the phone, then the lesson
        case "bay-tutorial-golf": Route(action: { OnboardingFlow.shared.startLesson(.golf) })
        case "bay-tutorial-tennis": Route(action: { OnboardingFlow.shared.startLesson(.tennis) })
        case "bay-tutorial-bowling": Route(action: { OnboardingFlow.shared.startLesson(.bowling) })
        // a sport picked before its lesson (MenuHud.Tutorial.LessonFirst, 11-21): play the lesson, or skip it and open the sport
        case "bay-gate-golf": Route(action: { HubSession.shared.openGate(.golf) })
        case "bay-gate-tennis": Route(action: { HubSession.shared.openGate(.tennis) })
        case "bay-gate-bowling": Route(action: { HubSession.shared.openGate(.bowling) })
        default: nil
        }
    }

    /// The single-player stations: locked while friends are in your party.
    static let soloStations: Set<String> = ["bay-tennis-exhibition", "bay-tennis-campaign", "bay-tennis-training", "bay-tennis-calibration", "bay-golf-round", "bay-golf-pass", "bay-golf-daily", "shelf-trophies", "bay-tennis-nearby",
                                             "bay-golf-cast", "bay-bowling-cast",
                                             "bay-bowling-play", "bay-bowling-exhibition", "bay-bowling-pass", "bay-baseball-play", "bay-baseball-home", "bay-baseball-pass"]
    /// (friends who joined this phone's own LOCAL PLAY golf or bowling game are playing it with you: that is not a party)
    var soloLocked: Bool { partyService.hasFriendsInLobby && localPlaySport == nil }
    static let soloLockMessage = "Single-player is locked while friends are in your party. Choose Party game to play together."
    static let friendJoiningMessage = "Your friend is still joining. One moment…"
    /// START on the TV's own match setup (MenuSetup): the bay is in use as if its panel had launched the match.
    /// A gated sport's "lesson or skip" card; Skip opens the sport's modes on the TV.
    func openGate(_ sport: Sport) {
        OnboardingFlow.shared.gate(sport) { [weak self] in
            guard let self else { return }
            self.syncTutorial()   // the TV hears the gate is open before it is asked to go there
            self.menuCommand("menuGo", mode: "modes:\(sport.rawValue)")
        }
    }
    func startFromMenu(_ id: String, _ go: () -> Void) {
        // (a skip from here leaves the setup screen up: START again plays)
        if !OnboardingFlow.shared.allows(id) { OnboardingFlow.shared.lessonFirst(id); return }
        if soloLocked, Self.soloStations.contains(id) { notice = Self.soloLockMessage; toast(notice); return }
        station = id
        go()
        evaluate()
    }
    func useStation(_ id: String) {
        // first launch: a sport's own lesson comes before its games, unless skipped (11-21: the card asks)
        if !OnboardingFlow.shared.allows(id) { OnboardingFlow.shared.lessonFirst(id) { HubSession.shared.useStation(id) }; return }
        if soloLocked, Self.soloStations.contains(id) {
            notice = Self.soloLockMessage; toast(notice); return
        }
        // a friend is still joining this phone's party (connected, their lobby on its way): an online game would leave them behind
        if Self.partyBays.contains(id), party == nil, partyService.isParty, partyService.joiningPeers > 0 {
            notice = Self.friendJoiningMessage; toast(notice); return
        }
        // 11-21: asked in context, never at launch. An online bench with no party is the first online game: Game Center's
        // sign-in now. A tennis bench (online or nearby): the camera, before a friend or a match is waiting on this phone.
        if Self.partyBays.contains(id), party == nil, !permissions.gameCenterSignedIn() {
            permissions.requireGameCenter(then: { [weak self] in self?.useStation(id) }); return
        }
        if (Self.partyBays.contains(id) || id == Self.nearbyBay), Self.benchSport(id) == .tennis, permissions.cameraNeedsCard {
            permissions.requireCamera(then: { [weak self] in self?.useStation(id) }); return
        }
        if Self.partyBays.contains(id), let party {
            // a party's game: the bench's sport becomes the party's (leader), the phone shows the party, the leader picks the map and
            // settings and taps Start, and everyone taps Ready on their own phone
            station = id
            let sport = Self.benchSport(id)
            if partyService.isOwner, party.sport != sport { try? partyService.configure(sport, venue: sport == .golf ? session.golfCourse : sport == .bowling ? session.bowlingVenue : sport == .baseball ? "harbor" : session.tennisVenue) }
            haptic(); evaluate(); return
        }
        if id == Self.nearbyBay { station = id; useNearbyBench(); evaluate(); return }
        if let sport = Self.castSport(id) { station = id; useCastScreen(sport); evaluate(); return }
        guard let route = Self.route(id) else { return }
        if let action = route.action {
            // a mode's action keeps its station open (its panel is the course picker / the search); a station's just happens
            if id.hasPrefix("bay-") { station = id; action(); evaluate() } else { action() }
            return
        }
        if let screen = route.screen { menu.openFromPlaza(screen) }
        for tap in route.taps { menu.tap(tap) }
        station = id
        evaluate()
    }

    // MARK: quick match from an online bench (no party): other players of that sport, found by Game Center with no screen

    /// Sitting on an online bench with no party: that bench's sport (its panel finds other players of it). Nil otherwise.
    private(set) var onlineBench: MultiplayerSport?
    /// Game Center is looking for players for the online bench (it shows no screen of its own).
    private(set) var searching = false
    @ObservationIgnored private var searchTask: Task<Void, Never>?
    /// An online bench with no party: look for players of its sport at once.
    /// 12-05: the tennis bench searches doubles (two a side, CPU partners in the seats nobody takes) instead of singles.
    private(set) var onlineDoubles = false
    /// The PLAY flow's Quick Play Doubles picked the tennis bench (read once by its route, which may run after a sign-in card).
    @ObservationIgnored var benchDoublesPick = false
    func useOnlineBench(_ sport: MultiplayerSport, doubles: Bool = false) { onlineBench = sport; onlineDoubles = doubles && sport == .tennis; findPlayers() }
    /// Quick Play Doubles (PLAY flow, alone): the tennis bench, searching doubles.
    func useDoublesBench() { benchDoublesPick = true; useStation("bay-tennis-online") }
    /// Nobody was searching doubles online (12-05: real people first, for the whole search window): doubles against CPUs right here,
    /// you and a CPU partner against two (the exhibition's doubles, with its own rival and length).
    func playDoublesWithCPUs() {
        searchTask?.cancel(); searchTask = nil; searching = false; onlineBench = nil; onlineDoubles = false
        if !partyService.isParty, partyService.lobby != nil { partyService.leave("no doubles players online: doubles against CPUs") }
        Analytics.track("quick_doubles_cpu")
        notice = ""   // (12-06: no "CPU" toast: the match just starts, as one found online would)
        startFromMenu("bay-tennis-exhibition") {
            var match = MenuLaunch(mode: .exhibition, round: menu.quickOpponent)
            match.difficulty = TennisMenu.trainingLevels[menu.quickDifficulty].difficulty
            let length = TennisMenu.matchLength(menu.quickLength); match.sets = length.sets; match.games = length.games
            match.doubles = true
            menu.openFromPlaza(.exhibition); menu.begin(match, skipMap: true)
        }
    }
    func findPlayers() {
        guard party == nil, let sport = onlineBench else { return }
        guard partyService.authenticated else { notice = "Sign in to Game Center to play online (Friends › Sign in)."; return }
        searching = true; notice = ""
        searchTask?.cancel()
        searchTask = Task { @MainActor [weak self] in
            guard let self else { return }
            TennisMenu.shared.online.identity(TennisMenu.shared)
            self.partyService.setScreen(self.session.hasPlayScreen)
            // (a party of one, waiting for an invite to be answered, is given up for the quick match; never one a friend is joining)
            if self.partyService.isParty, self.partyService.joiningPeers > 0 || self.partyService.hasFriendsInLobby {
                self.searching = false; self.notice = Self.friendJoiningMessage; return
            }
            if self.partyService.isParty { ClubHub.shared.leaveParty() } else if self.partyService.lobby != nil { self.partyService.leave() }
            let doubles = self.onlineDoubles && sport == .tennis
            do { try await self.partyService.quickMatch(sport, doubles: doubles) }
            catch is CancellationError {}
            catch MultiplayerError.nobodyFound where doubles {
                guard self.searching, self.onlineBench == sport else { return }
                self.playDoublesWithCPUs()
            }
            catch {
                guard self.searching, self.onlineBench == sport else { return }
                self.searching = false; self.notice = error.localizedDescription
            }
        }
    }
    func stopSearching() {
        searchTask?.cancel(); searchTask = nil
        if searching { searching = false; partyService.cancelSearch() }
        if !partyService.isParty, partyService.lobby?.phase == .lobby { partyService.leave() }
    }
    /// Done, Close or Leave seat: the station's screen closes and the menu has the phone again.
    func leaveStation() {
        guard station != nil || panelOpen else { return }
        if onlineBench != nil { stopSearching(); onlineBench = nil; onlineDoubles = false }
        benchDoublesPick = false
        // 12-04: the leader closes the party's bay while it searches quick play: the search stops with it
        if partyService.isParty, partyService.isOwner, partyService.searching { partyService.cancelSearch() }
        if station == Self.nearbyBay || Self.castSport(station) != nil { stopHostingNearby() }
        if station == Self.nearbyBay, nearbyLookingSince != nil { nearbyLookingSince = nil; endNearbyBrowse(); notice = "" }
        if station != nil { station = nil; returnBay = nil }
        if menu.screen != .main && menu.screen != .title { menu.openFromPlaza(.main) }
        evaluate()
    }
    /// Friends: the Friends list over the controller (who is online, one tap to invite anyone, invites you got), after Game Center's
    /// sign-in when the player is not signed in yet (11-30). It never opens a lobby screen. `afterSheet`: called as one of the controller's own sheets (☰) closes.
    func inviteFriends(afterSheet: Bool = false) {
        Analytics.track("invite_friends_opened")
        haptic()
        if afterSheet { DispatchQueue.main.asyncAfter(deadline: .now() + 0.45) { [weak self] in self?.presentInvite() } }
        else { presentInvite() }
    }
    /// What Friends does: opens the Friends list. Tests count the calls instead.
    @ObservationIgnored var presentInvite: @MainActor () -> Void = { ClubHub.shared.openFriends() }
    /// Joined a friend's party: whatever was open on this phone closes (the party is in the menu's line-up).
    func joinedParty(host: String) {
        Analytics.track("party_joined")
        station = nil; returnBay = nil; onlineBench = nil
        if menu.screen != .main { menu.openFromPlaza(.main) }
    }
    /// A short message on the TV in the plaza (an invite arrived, a friend is joining): Unity draws it over the plaza.
    func toast(_ text: String) { command("hubToast", mode: text) }
    func showChat(_ message: PartyChatMessage) {
        guard party != nil, message.kind != .system else { return }
        command("hubChat", mode: message.text, remote: message.mine ? "" : message.senderID)
    }

    // MARK: the look, the start, commands

    @ObservationIgnored private var lookSent = ""
    /// A locker change was saved: show it on the plaza hero now (LOCKER_LIVE).
    func lookChanged() {
        guard loaded, phase == .live || phase == .suspended, session.players.indices.contains(session.playerIndex) else { return }
        let signature = lookFields(session.players[session.playerIndex]).sorted { $0.key < $1.key }.map { "\($0.key)=\($0.value)" }.joined(separator: ";")
        guard signature != lookSent else { return }
        lookSent = signature; sendLook()
        // friends in your plaza see the change too (your party look)
        if party != nil { menu.online.identity(menu) }
    }
    /// The locker's look reached the plaza hero (live, on every change).
    func sendLook() {
        guard loaded, session.players.indices.contains(session.playerIndex) else { return }
        var message = lookFields(session.players[session.playerIndex])
        message["version"] = 1; message["session"] = sessionID; message["action"] = "hubLook"
        sendJSON(message)
    }

    func haptic() { if session.haptics { UIImpactFeedbackGenerator(style: .light).impactOccurred() } }

    private func lookFields(_ p: Player) -> [String: Any] {
        ["female": p.standardFemale, "skin": p.standardSkin, "skinHex": p.skinHex,
         "shirt": p.outfitHex("shirt") ?? "", "shorts": p.outfitHex("shorts") ?? "", "accent": p.outfitHex("accent") ?? "", "racket": p.outfitHex("racket") ?? "",
         "back": p.backCarry.accessoryID, "hat": p.hat.accessoryID, "face": p.face.accessoryID, "accessorySkin": p.equipped(.accessory, sport: .tennis).id,
         // LOCKER 12-04: the equipment the menu hero holds on the locker's EQUIPMENT page
         "clubSkin": p.equipped(.club, sport: .golf).id, "ballSkin": p.equipped(.ball, sport: .golf).id,
         "racketSkin": p.equipped(.racket, sport: .tennis).id, "bowlingBallSkin": p.equipped(.ball, sport: .bowling).id]   // MENU HERO: the locker's back pick (HeroAccessories golf_bag | racket_back)
    }

    private func sendStart() {
        let p = session.players[min(session.playerIndex, max(0, session.players.count - 1))]
        var message = lookFields(p)
        message.merge(["version": 1, "session": sessionID, "action": "start", "sport": "hub", "token": Int(token),
                       "sound": session.sound, "haptics": session.haptics, "touch": true, "external": !onPhone, "phoneOnly": onPhone,
                       "fps": GraphicsSettings.fps, "quality": session.graphicsPreset.rawValue, "left": p.handedness == .left, "emotes": p.equippedEmotes]) { _, new in new }
        if let returnBay, !onPhone { message["bay"] = returnBay }
        lastStartSent = Date()
        message["menu"] = true; message["leader"] = menuLeader; message["soloLocked"] = soloLocked; message["playerName"] = MapSkin.shownName(p.name)
        message["colour"] = party?.participants.firstIndex { $0.id == partyService.localID } ?? 0
        if returnBay != nil { message["screen"] = "home" }   // back from a match: straight onto the menu, no fly-in
        sendJSON(message)
    }

    /// Settings → Display → Quality changed: the running menu applies the new preset at once (Unity GameGraphics).
    func sendGraphics() {
        guard phase == .live, foreground else { return }
        sendJSON(["version": 1, "session": sessionID, "action": "graphics", "quality": session.graphicsPreset.rawValue])
    }
    private func command(_ action: String, mode: String? = nil, remote: String? = nil) {
        guard phase == .live, foreground else { return }
        var message: [String: Any] = ["version": 1, "session": sessionID, "action": action]
        if let mode { message["mode"] = mode }
        if let remote { message["remote"] = remote }
        sendJSON(message)
    }
    #if DEBUG
    /// Tests: every message that would go to Unity.
    var debugSent: (([String: Any]) -> Void)?
    #endif
    private func sendJSON(_ object: [String: Any]) {
        #if DEBUG
        debugSent?(object)
        #endif
        guard let data = try? JSONSerialization.data(withJSONObject: object), let text = String(data: data, encoding: .utf8) else { return }
        SportsRuntime.shared().send(text)
    }

    private func startTimer() {
        timer?.invalidate()
        // 60 Hz: Unity's events come back here, and the party and the menu's state are kept in step.
        let t = Timer(timeInterval: 1.0 / 60, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.tick() } }
        RunLoop.main.add(t, forMode: .common); timer = t
    }

    private func tick() {
        guard foreground else { return }
        guard !session.active else { timer?.invalidate(); timer = nil; return }
        partyTick()
        syncMenuParty(); syncMenuPhone(); syncTutorial(); syncCoach(); updatePointer()
        if phase == .booting {
            let now = Date()
            if now.timeIntervalSince(lastBootSignal) > Self.bootStall { bootStalled(); return }
            if !heardFromUnity && now.timeIntervalSince(lastStartSent) > Self.startResend { sendStart() }
        }
        for _ in 0..<64 {
            guard let json = SportsRuntime.shared().pollEvent(), let data = json.data(using: .utf8),
                  let event = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] else { break }
            receive(event)
        }
    }

    #if DEBUG
    /// Tests and snapshots: pretend the menu is up (no Unity in the simulator).
    func debugLive(session: String = "debug-hub", onPhone: Bool = false) {
        sessionID = session; phase = .live; loaded = true; self.onPhone = onPhone; revealedOnPhone = onPhone; runtimeMissing = false
    }
    /// Tests: the boot message the menu would send (no Unity in the simulator).
    func debugBoot(session: String, onPhone: Bool = false) { sessionID = session; token = 7; phase = .booting; loadProgress = 0; beginPace(); lastBootSignal = Date(); heardFromUnity = false; self.onPhone = onPhone; sendStart() }
    /// Tests: the menu back on Home, nothing sent yet (no Unity in the simulator).
    func debugMenu(leader: Bool = true) { menuScreen = "home"; menuPartySent = ""; menuPhoneSent = false }
    func debugPartyTick() { partyTick() }
    /// Tests and snapshots: the people near this phone.
    func debugPeople(_ people: [NearbyPresence.Person]) { nearbyPeople = people }
    /// Tests: the menu not live for a moment (booting again on the TV or the phone).
    func debugSetPhase(_ next: Phase) { phase = next }
    /// Tests: LOCAL PLAY open for this sport (the menu's players screen), hosting already done by the test.
    func debugLocalPlay(_ sport: MultiplayerSport?) { localPlaySport = sport }
    /// Tests: the arrival fly-in finished (or never ran).
    func debugArrived() { arriving = false }
    /// Snapshots: sitting on an online bench (searching or not), no Game Center.
    func debugOnlineBench(_ sport: MultiplayerSport, searching: Bool) { station = sport == .golf ? "bay-golf-online" : "bay-tennis-online"; onlineBench = sport; self.searching = searching }
    func debugReset() { timer?.invalidate(); timer = nil; phase = .off; autoRetried = false; heardFromUnity = false; loaded = false; loadProgress = 0; pace = .fixed(0); arriving = false; station = nil; returnBay = nil; notice = ""; lookSent = ""; debugSent = nil
        foreground = true; onPhone = false; revealedOnPhone = false; runtimeMissing = false; searching = false; onlineBench = nil; searchTask?.cancel(); matchOver = nil
        nearbyHosting = false; nearbyJoining = nil; nearbyDismissed = []; nearbyBrowsing = false
        nearbyBrowse = Self.browseNearby; nearbyHost = Self.hostNearby; nearbyJoin = Self.joinNearby
        menuScreen = "home"; menuHoverLabel = ""; menuHoverID = ""; menuPhoneSent = false; menuPartySent = ""; MenuPointerSource.shared.stop()
        presentInvite = { ClubHub.shared.openFriends() } }
    #endif

    // MARK: party (friends in your line-up, the party's game, the ready check)

    static let partyBays: Set<String> = ["bay-tennis-online", "bay-golf-online", "bay-bowling-online", "bay-baseball-online"]
    /// The sport a bench is for, by its id.
    static func benchSport(_ bay: String) -> MultiplayerSport { bay.contains("golf") ? .golf : bay.contains("bowling") ? .bowling : bay.contains("baseball") ? .baseball : .tennis }
    /// The lobby the party lives in (tests inject their own service).
    @ObservationIgnored var partyService: MultiplayerService = .shared { didSet { installParty() } }
    /// Game Center, Local Network and camera, asked in context (PermissionGate; tests give a hub its own).
    @ObservationIgnored var permissions: PermissionGate = .shared
    /// The friends' party while it is idle (in the plaza) and someone has joined you; nil once a match is on, alone (an invite
    /// still on its way), or in a quick match's lobby.
    var party: MultiplayerLobby? {
        guard partyService.isParty, let lobby = partyService.lobby, lobby.phase == .lobby, lobby.participants.filter({ !$0.isGuest }).count >= 2 else { return nil }
        return lobby
    }
    @ObservationIgnored private var lastPose = ""
    /// Seconds, for pacing the pose relay (tests run it on their own clock).
    @ObservationIgnored var uptime: () -> Double = { ProcessInfo.processInfo.systemUptime }
    @ObservationIgnored private var presenceSent = 0.0
    @ObservationIgnored private var reliablePresenceSent = -Double.infinity
    @ObservationIgnored private var presenceKey = (place: "", bay: "")
    @ObservationIgnored private var rosterSent = ""
    @ObservationIgnored private var partyInstalled = false

    struct Presence: Codable { var place: String; var x, y, z, yaw, speed: Double; var bay: String; var emote: String }

    func installParty() {
        partyService.onHub = { [weak self] kind, payload, sender in self?.partyMessage(kind, payload: payload, from: sender) }
        partyInstalled = true
    }

    /// My pose (Unity's hubPose, ~10 Hz) to the party.
    private func sendPresence() {
        guard party != nil, loaded, !lastPose.isEmpty else { return }
        let f = lastPose.split(separator: "|", omittingEmptySubsequences: false).map(String.init)
        guard f.count >= 8, let x = Double(f[1]), let y = Double(f[2]), let z = Double(f[3]), let yaw = Double(f[4]), let speed = Double(f[5]) else { return }
        let p = Presence(place: f[0], x: x, y: y, z: z, yaw: yaw, speed: speed, bay: f[6], emote: f[7])
        // ~10 a second, but sitting down, standing up or going through a door goes out at once (and reliably): the bench and the
        // friends' plazas must never miss it
        let now = uptime(), changed = p.bay != presenceKey.bay || p.place != presenceKey.place || now - reliablePresenceSent >= 1
        guard changed || now - presenceSent >= 0.09 else { return }
        guard let data = try? JSONEncoder().encode(p), let text = String(data: data, encoding: .utf8) else { return }
        presenceSent = now; if changed { reliablePresenceSent = now }; presenceKey = (p.place, p.bay); partyService.sendHub("hubPresence", payload: text, reliable: changed)
    }

    /// A friend's presence or event, from the lobby.
    func partyMessage(_ kind: String, payload: String, from sender: String) {
        guard let party, sender != partyService.localID else { return }
        switch kind {
        case "hubPresence":
            guard let p = try? JSONDecoder().decode(Presence.self, from: Data(payload.utf8)),
                  let index = party.participants.firstIndex(where: { $0.id == sender }) else { return }
            let who = party.participants[index], look = who.loadout
            var remote: [String: Any] = ["id": sender, "name": who.name, "colour": index, "female": who.female, "place": p.place,
                                         "x": p.x, "y": p.y, "z": p.z, "yaw": p.yaw, "speed": p.speed, "bay": p.bay, "emote": p.emote]
            remote["skinHex"] = look?.skinHex ?? ""
            remote["shirt"] = look?.shirtHex ?? look?.colours["shirt"] ?? ""
            remote["shorts"] = look?.shortsHex ?? look?.colours["shorts"] ?? ""
            remote["accent"] = look?.colours["accent"] ?? ""
            guard let data = try? JSONSerialization.data(withJSONObject: remote), let text = String(data: data, encoding: .utf8) else { return }
            command("hubRemote", remote: text)
        case "hubEvent":
            let f = payload.split(separator: "|", omittingEmptySubsequences: false).map(String.init)
            // the leader's menu (screen, lit item, cursor): this TV follows it
            if f.first == "menu", sender == party.ownerID, !partyService.isOwner {
                menuCommand("menuMirror", mode: f.dropFirst().joined(separator: "|"))
                if let screen = f.dropFirst().first { menuScreen = screen }
                return
            }
        default: break
        }
    }

    func setPartyReady(_ ready: Bool) {
        do { try partyService.setReady(ready) } catch { notice = error.localizedDescription }
        if ready, session.haptics { UINotificationFeedbackGenerator().notificationOccurred(.success) } else { haptic() }
    }
    /// Leader: start the party's game (the sport, map and settings chosen on this panel). Every phone in the party asks its player
    /// to tap Ready; the match starts on all of them when the last one has.
    func forcePartyStart() {
        guard partyService.isOwner, party != nil else { return }
        do { try partyService.startPartyGame(); notice = "" } catch { notice = error.localizedDescription }
        haptic()
    }
    /// Leader: back to choosing (nobody is ready any more).
    func cancelPartyGame() { partyService.cancelPartyGame(); haptic() }
    /// Leader (golf, bowling): this phone is the party game's screen (it shows the game for everyone and plays no one), or a player again.
    func setPartyCastScreen(_ on: Bool) {
        guard partyService.isOwner, party != nil else { return }
        do { try partyService.setCastScreen(on); notice = "" } catch { notice = error.localizedDescription }
        haptic()
    }
    /// Leader: the party's game is tennis, golf or bowling (on the same panel).
    func setPartySport(_ sport: MultiplayerSport) {
        guard partyService.isOwner, let lobby = party, lobby.sport != sport else { return }
        // (tennis needs a bigger screen than a phone: this phone plays again)
        if lobby.hasCastScreen, !MultiplayerLobby.castSports.contains(sport) { try? partyService.setCastScreen(false) }
        do { try partyService.configure(sport, venue: sport == .golf ? session.golfCourse : sport == .bowling ? session.bowlingVenue : sport == .baseball ? "harbor" : session.tennisVenue) } catch { notice = error.localizedDescription }
        station = sport == .golf ? "bay-golf-online" : sport == .bowling ? "bay-bowling-online" : sport == .baseball ? "bay-baseball-online" : "bay-tennis-online"
        haptic()
    }
    /// The leader's Party game button (the phone, not the TV menu): the party panel for the party's sport.
    func openPartyGame() {
        guard let lobby = party else { inviteFriends(); return }
        useStation(lobby.sport.onlineBay)
        syncMenuPhone(force: true); updatePointer()
    }
    func configureParty(venue: String? = nil, sets: Int? = nil, games: Int? = nil) {
        guard partyService.isOwner, let lobby = party else { return }
        do { try partyService.configure(lobby.sport, venue: venue ?? lobby.venue, sets: sets ?? lobby.sets, games: games ?? lobby.games) }
        catch { notice = error.localizedDescription }
    }
    /// Leader, with the party's game open: everyone connected is in (the menu has no benches to sit on).
    private func updatePartySeats() {
        guard partyService.isOwner, let bay = station, Self.partyBays.contains(bay), let lobby = party else { return }
        partyService.seatParty(lobby.participants.filter { $0.connected && !$0.isGuest }.map(\.id))
    }

    private func partyTick() {
        if !partyInstalled { installParty() }
        guard phase == .live else { return }
        // the member list: anyone who left is taken out of the line-up
        let ids = party?.participants.map(\.id).filter { $0 != partyService.localID }.sorted() ?? []
        let roster = ids.joined(separator: ",")
        if roster != rosterSent { rosterSent = roster; command("hubRoster", mode: roster) }
        // the leader pressed Start: every other phone buzzes and the TV says so (the phone shows the big Ready button)
        let check = partyService.partyReadyCheck
        if check != readyCheckSeen {
            readyCheckSeen = check
            if check, !partyService.isOwner, let lobby = party {
                let game = lobby.sport.rawValue
                toast("\(menuLeaderName) started \(game) · tap READY on your phone")
                if session.haptics { UINotificationFeedbackGenerator().notificationOccurred(.warning) }
            }
        }
        if !check { updatePartySeats() }
    }
    @ObservationIgnored private var readyCheckSeen = false

    // MARK: Nearby tennis (PLAN_Tennis_Latency_Online_Local §3): one menu action hosts, a friend's phone offers one-tap Join
    //
    // Nothing here depends on walking in the Plaza: the host's entry is a menu row (the phone's Play list, the pointer menu's Tennis
    // modes) that opens the "bay-tennis-nearby" station; the guest's banner shows over whatever menu is up (SportsHome), whenever
    // ClubHub.canJoinNow says this phone could join (the same rule the Game Center invite handshake uses), and SportsHome drives
    // nearbyTick.

    static let nearbyBay = "bay-tennis-nearby"
    /// 12-03: nearby tennis as doubles (you each swing for whichever of your team is up), remembered between launches. Put on the
    /// hosted game as it is hosted and whenever it changes; a friend on an older build plays singles (MultiplayerLobby.playsDoubles).
    var nearbyDoubles: Bool = UserDefaults.standard.bool(forKey: "tennis.nearbyDoubles") {
        didSet { UserDefaults.standard.set(nearbyDoubles, forKey: "tennis.nearbyDoubles") }
    }
    func setNearbyDoubles(_ on: Bool) { nearbyDoubles = on; applyNearbyDoubles() }
    /// The pick on the hosted nearby tennis game (only while it is this phone's, in the lobby, and tennis).
    func applyNearbyDoubles() {
        guard nearbyHosting, let lobby = partyService.lobby, lobby.sport == .tennis, (lobby.doubles == true) != nearbyDoubles else { return }
        try? partyService.setTennisDoubles(nearbyDoubles)
    }
    /// Hosting a nearby tennis game from the menu (Bonjour, peer-to-peer Wi-Fi: no shared network needed). It starts by itself as
    /// soon as a friend's phone has joined.
    private(set) var nearbyHosting = false
    /// Joining a nearby game from the banner: whose, and since when (the banner says "Joining …" until the lobby arrives).
    private(set) var nearbyJoining: (id: String, name: String, since: Double)?
    @ObservationIgnored private var nearbyDismissed: Set<String> = []
    @ObservationIgnored private var nearbyBrowsing = false
    /// How long a join may take before the banner gives up (the transport's own connection timeout is 10 s).
    static let nearbyJoinSeconds = 35.0   // (12-01: a first peer-to-peer join dials again for up to 30 s: LocalMultiplayerTransport)
    /// Network seams (tests use an in-memory link). Each gets the hub, so no closure keeps one alive.
    @ObservationIgnored var nearbyBrowse: @MainActor (HubSession, Bool) -> Void = HubSession.browseNearby
    @ObservationIgnored var nearbyHost: @MainActor (HubSession) throws -> Void = HubSession.hostNearby
    @ObservationIgnored var nearbyJoin: @MainActor (HubSession, LocalMultiplayerTransport.DiscoveredLobby) throws -> Void = HubSession.joinNearby
    static let browseNearby: @MainActor (HubSession, Bool) -> Void = { hub, on in if on { hub.partyService.browseLocal(quiet: true) } else { hub.partyService.stopBrowsing() } }
    static let hostNearby: @MainActor (HubSession) throws -> Void = { hub in
        let p = hub.session.players.indices.contains(hub.session.playerIndex) ? hub.session.players[hub.session.playerIndex].name : "Friends"
        if let sport = hub.castHosting { try hub.partyService.hostLocal(name: p, screen: sport) }
        else { try hub.partyService.hostLocal(name: p, quick: hub.localPlaySport ?? .tennis) }
    }
    static let joinNearby: @MainActor (HubSession, LocalMultiplayerTransport.DiscoveredLobby) throws -> Void = { hub, lobby in try hub.partyService.joinLocal(lobby) }

    /// Look for nearby games in the background whenever this phone could join one: on a menu (ClubHub.canJoinNow: no match, nothing
    /// loading, not onboarding, in the foreground), in no lobby, not searching, and Local Network not refused. (The first browse is
    /// when iOS asks for Local Network access.)
    var wantsNearbyBrowse: Bool {
        foreground && !session.active && !SportsSession.benchmark && ClubHub.shared.canJoinNow && onlineBench == nil
            && nearbyJoining == nil && !nearbyHosting && partyService.lobby == nil && !partyService.searching && !partyService.localNetworkDenied
            && permissions.localPlayAsked   // 11-21: not before the player has picked a local match (iOS asks on the first look)
            && nearbyLookingSince == nil
    }
    /// A nearby tennis game with room for this phone, shown as "Join <name>'s tennis game?" (one tap joins). Nil when there is none,
    /// the player dismissed it, or this phone is busy.
    var nearbyOffer: LocalMultiplayerTransport.DiscoveredLobby? {
        guard !session.active, ClubHub.shared.canJoinNow, nearbyJoining == nil, !nearbyHosting, partyService.lobby == nil else { return nil }
        return partyService.discoveredLobbies.first {
            guard $0.open, !nearbyDismissed.contains($0.id), let sport = MultiplayerSport(rawValue: $0.sport) else { return false }
            return $0.players < (sport == .tennis && !$0.screen ? $0.room ?? 2 : PartyLimits.maxPlayers)   // (12-03: four in doubles)
        }
    }

    // MARK: Phone casting (PLAN_PhoneCasting_GolfBowling.md): this phone is the screen, friends' phones are the controllers

    /// The menu rows that make this phone the screen, by sport (golf and bowling: tennis needs a bigger screen).
    static let castBays: [MultiplayerSport: String] = [.golf: "bay-golf-cast", .bowling: "bay-bowling-cast"]
    static func castSport(_ station: String?) -> MultiplayerSport? { castBays.first { $0.value == station }?.key }
    /// The sport this phone is hosting as the screen (nil when it is not).
    private(set) var castHosting: MultiplayerSport?
    /// "Use this phone as the screen": host a nearby game for that sport with this phone as its screen. Phones in the room get
    /// "Play golf on <name>'s screen?"; each that joins is a player, and this phone starts the game (HubCastScreenPanel).
    func useCastScreen(_ sport: MultiplayerSport) {
        guard MultiplayerLobby.castSports.contains(sport), let bay = Self.castBays[sport] else { return }
        guard !soloLocked || castHosting == sport else {
            notice = Self.soloLockMessage; if station == bay { station = nil }; return
        }
        station = bay
        endNearbyBrowse(); stopLocalPlay()
        if castHosting == sport, nearbyHosting, partyService.lobby != nil { return }
        nearbyHosting = false; castHosting = sport
        if partyService.isParty { ClubHub.shared.leaveParty() } else if partyService.lobby != nil { partyService.leave() }
        nearbyIdentity()
        do { try nearbyHost(self); nearbyHosting = true; notice = ""; applyNearbyDoubles() }
        catch { notice = error.localizedDescription; castHosting = nil }
        SportsDiagnostics.write("cast screen \(sport.rawValue): hosting=\(nearbyHosting)\(notice.isEmpty ? "" : " (\(notice))")")
    }
    /// The screen's Start: every phone that joined plays.
    func startCastGame() {
        haptic()
        do { try partyService.startMatch(); notice = "" } catch { notice = error.localizedDescription }
    }
    /// The menu's "Tennis with a friend nearby": host a nearby tennis game (a quick lobby: it readies itself and starts when the
    /// friend's phone is in). Its panel (HubNearbyBenchPanel) shows while this station is open.
    func useNearbyBench() {
        // friends in your party play together from the Online modes; a nearby game would break the party up
        guard !soloLocked || nearbyHosting else {
            notice = Self.soloLockMessage; if station == Self.nearbyBay { station = nil }; return
        }
        station = Self.nearbyBay
        // 11-21: the first local match is when iOS asks for Local Network (our card first). That phone has never looked for
        // games, so it looks for a moment before hosting: a friend who picked Local play too joins their game, not a second one.
        if !permissions.localPlayAsked {
            permissions.requireLocalNetwork(then: { [weak self] in self?.lookThenHostNearby() }, onCancel: { [weak self] in self?.leaveStation() })
            return
        }
        if partyService.localNetworkDenied { nearbyRefused(); return }
        if nearbyLookingSince != nil { return }
        endNearbyBrowse(); stopLocalPlay()
        if nearbyHosting, partyService.lobby != nil { return }   // (already hosting; a hosted game that went is hosted again)
        if ownsNearbyGroup {   // (12-01: the group from the last game plays tennis next)
            do { try partyService.adoptNearbyGroup(for: .tennis); nearbyHosting = true; notice = ""; applyNearbyDoubles() } catch { notice = error.localizedDescription }
            return
        }
        nearbyHosting = false
        // a party of one waiting on an invite, or a stale lobby, gives way to the nearby game
        if partyService.isParty { ClubHub.shared.leaveParty() } else if partyService.lobby != nil { partyService.leave() }
        nearbyIdentity()
        do { try nearbyHost(self); nearbyHosting = true; notice = ""; applyNearbyDoubles() }
        catch { notice = error.localizedDescription }
        SportsDiagnostics.write("nearby bench: hosting=\(nearbyHosting)\(notice.isEmpty ? "" : " (\(notice))")")
    }
    /// The first local match: looking for a friend's game (since when, in foreground seconds) before hosting one.
    private(set) var nearbyLookingSince: Double?
    @ObservationIgnored private var nearbyLookedFor = 0.0
    /// How long the first local match looks for a friend's game before hosting its own (foreground time: not while iOS asks).
    static var nearbyLookSeconds = 3.0
    private func lookThenHostNearby() {
        guard station == Self.nearbyBay || station == nil else { return }
        station = Self.nearbyBay
        nearbyLookingSince = ProcessInfo.processInfo.systemUptime; nearbyLookedFor = 0
        notice = "Looking for a friend's game nearby…"
        nearbyIdentity()
        nearbyBrowsing = true; nearbyBrowse(self, true)
        evaluate()
    }
    /// nearbyTick, while looking: a friend's game appears → join it; time's up → host one; Local Network refused → its card.
    private func nearbyLookTick(_ dt: Double) {
        guard nearbyLookingSince != nil else { return }
        if station != Self.nearbyBay { nearbyLookingSince = nil; endNearbyBrowse(); return }
        if partyService.localNetworkDenied { nearbyLookingSince = nil; endNearbyBrowse(); nearbyRefused(); return }
        if foreground { nearbyLookedFor += dt }
        if nearbyOffer != nil { nearbyLookingSince = nil; joinNearby(); return }
        if nearbyLookedFor >= Self.nearbyLookSeconds { nearbyLookingSince = nil; notice = ""; useNearbyBench() }
    }
    /// Local Network is off: the card says how to turn it on, and the local match tries again once the player is back.
    private func nearbyRefused() {
        if nearbyHosting { stopHostingNearby() }
        permissions.localNetworkRefused(retry: { [weak self] in
            guard let self, self.station == Self.nearbyBay else { return }
            self.nearbyLookingSince = nil; self.useNearbyBench()
        }, onCancel: { [weak self] in self?.leaveStation() })
    }
    /// Leaving the nearby panel before a match: the game is no longer offered.
    // 11-26 (casual-player run): two phones that both picked Local play within the same few seconds both hosted, and a hosting phone does
    // not look for games, so each waited for the other for ever. A phone hosting with nobody in steps back after a random 5–9 s to look
    // for 3 s (at most twice, early on, so a join code on screen stays put after that): one of the two finds the other's game and joins.
    @ObservationIgnored private var hostAloneSince: Double?
    @ObservationIgnored private var hostRelookAfter = 0.0
    @ObservationIgnored private var hostRelooks = 0
    static var maxHostRelooks = 2
    static var relookRange: ClosedRange<Double> = 5...9
    /// Stepped back from hosting for a moment to look: the panel keeps saying it waits for a friend.
    private(set) var nearbyRelooking = false
    private func relookTick(_ now: Double) {
        if nearbyHosting || nearbyJoining != nil { nearbyRelooking = false }
        if !nearbyHosting, nearbyLookingSince == nil, localPlayLookUntil == nil, station != Self.nearbyBay, localPlaySport == nil {
            hostRelooks = 0; nearbyRelooking = false; hostAloneSince = nil; return
        }
        // (11-30: a phone still joining, its hello on the way, counts: stepping back then closed the game under it)
        let someoneIn = partyService.lobby?.participants.contains { $0.id != partyService.localID && !$0.isGuest } ?? true || partyService.joiningPeers > 0
        guard nearbyHosting, station == Self.nearbyBay, !someoneIn, castHosting == nil, hostRelooks < Self.maxHostRelooks else { hostAloneSince = nil; return }
        guard let since = hostAloneSince else { hostAloneSince = now; hostRelookAfter = Double.random(in: Self.relookRange); return }
        guard now - since >= hostRelookAfter else { return }
        hostAloneSince = nil; hostRelooks += 1
        SportsDiagnostics.write("nearby: hosting alone, looking again for a friend's game (\(hostRelooks) of \(Self.maxHostRelooks))")
        if station == Self.nearbyBay {
            stopHostingNearby(); nearbyRelooking = true
            nearbyLookingSince = now; nearbyLookedFor = 0
            nearbyBrowsing = true; nearbyBrowse(self, true)
        }   // (LOCAL PLAY golf/bowling no longer steps back to look: friends' games show in People near you, 12-01)
    }
    private func stopHostingNearby() {
        castHosting = nil
        guard nearbyHosting else { return }
        nearbyHosting = false
        if partyService.lobby?.phase == .lobby || partyService.lobby == nil { partyService.leave() }
    }
    /// The banner's Join: close any station, and join that game (the match then starts on its own: the host's lobby readies
    /// this phone and starts as soon as it is in).
    func joinNearby(_ specific: LocalMultiplayerTransport.DiscoveredLobby? = nil) {
        guard let offer = specific ?? nearbyOffer else { return }
        // (tennis: the camera before the match starts by itself on both phones; 11-26: only tennis, golf and bowling never use it)
        if offer.sport == MultiplayerSport.tennis.rawValue, permissions.cameraNeedsCard {
            // 11-27: the lobby that was found, not `specific` (nil from the banner and the first-match look): the camera prompt
            // made the app inactive, which cleared the found lobbies, so the retry after Allow found nothing and the join was lost.
            permissions.requireCamera(then: { [weak self] in self?.joinNearby(offer) }); return
        }
        haptic()
        if station != nil || panelOpen { leaveStation() }
        nearbyIdentity()
        do {
            try nearbyJoin(self, offer)
            nearbyBrowsing = false   // (joining ends the browse itself)
            nearbyJoining = (offer.id, offer.name, ProcessInfo.processInfo.systemUptime); nearbyJoinedID = offer.id; notice = ""
            SportsDiagnostics.write("nearby join \(offer.name)")
        } catch { notice = error.localizedDescription }
    }
    /// This phone's player, look and TV, on the lobby it is about to host or join.
    private func nearbyIdentity() {
        if let p = menu.player { partyService.setIdentity(name: p.name, female: p.standardFemale, left: p.handedness == .left, loadout: p.multiplayerLoadout) }
        partyService.setScreen(session.hasPlayScreen)
        partyService.clearError()
    }
    /// The banner's ✕: not this game (a new game from the same phone is offered again).
    func dismissNearby() { if let offer = nearbyOffer { nearbyDismissed.insert(offer.id) } }
    func cancelNearbyJoin() {
        guard nearbyJoining != nil else { return }
        nearbyJoining = nil; partyService.leave()
    }
    private func endNearbyBrowse() {
        guard nearbyBrowsing else { return }
        nearbyBrowsing = false; nearbyBrowse(self, false)
    }
    /// Four times a second from SportsHome (whatever menu is up): starts and stops the background browse, and follows a join.
    @ObservationIgnored private var lastNearbyTick: Double?
    func nearbyTick() {
        let now = ProcessInfo.processInfo.systemUptime
        let dt = lastNearbyTick.map { min(1, max(0, now - $0)) } ?? 0; lastNearbyTick = now
        twoPhoneTick(now)
        relookTick(now)
        if nearbyLookingSince != nil { nearbyLookTick(dt); return }
        if station == Self.nearbyBay, nearbyHosting, partyService.localNetworkDenied, permissions.request == nil { nearbyRefused() }
        if station == Self.nearbyBay { applyNearbyDoubles() }   // (the hosted game can arrive a moment after hosting starts)
        let want = wantsNearbyBrowse
        if want != nearbyBrowsing { nearbyBrowsing = want; nearbyBrowse(self, want) }
        if let joining = nearbyJoining {
            if partyService.lobby != nil {
                nearbyJoining = nil; notice = partyService.lobby?.hasCastScreen == true ? "Joined \(joining.name)'s screen · the game starts there" : "Joined \(joining.name)'s game · the match starts on the TV"
                if session.haptics { UINotificationFeedbackGenerator().notificationOccurred(.success) }
            } else if let error = partyService.lastError, !error.isEmpty {
                nearbyJoining = nil; partyService.leave(); notice = error
            } else if ProcessInfo.processInfo.systemUptime - joining.since > Self.nearbyJoinSeconds {
                nearbyJoining = nil; partyService.leave(); notice = "Couldn't reach \(joining.name)'s game. Keep the phones close and try again."
            }
        }
        // the hosted game went (left, or its match ended and was left): nothing is hosted any more
        if nearbyHosting, partyService.lobby == nil, station != Self.nearbyBay, Self.castSport(station) == nil { nearbyHosting = false; castHosting = nil; localPlaySport = nil }
        localPlayTick()
        keepAwakeInNearbyLobby()
        presenceTick()
    }

    // MARK: People near you (12-01, Adnan: "shows you ppl near u to play locally and then u can choose who to invite, not just pop up a
    // join on the other persons screen. local play, then show whos near")

    /// Every phone with the app open says it is here (NearbyPresence) once Local Network has been asked; off under unit tests unless a
    /// test turns it on (it opens real sockets).
    static var presenceEnabled = !PermissionGate.unitTestHost
    @ObservationIgnored var presence: NearbyPresence?
    @ObservationIgnored var makePresence: @MainActor () -> NearbyPresence = { NearbyPresence() }
    /// The Bonjour name of the game this phone hosts (what an invite names). Tests on the in-memory bus give one.
    @ObservationIgnored var nearbyLobbyName: @MainActor (HubSession) -> String? = { $0.partyService.localServiceName }
    /// The phones near this one, by name (not this phone).
    private(set) var nearbyPeople: [NearbyPresence.Person] = []
    enum InviteState: Equatable { case sent, accepted, declined }
    /// What happened to the invites this phone's game sent, by person.
    private(set) var invited: [String: InviteState] = [:]
    @ObservationIgnored private var inviteFor: [String: String] = [:]
    /// An invite this phone received, waiting for Join / No thanks.
    private(set) var pendingInvite: NearbyPresence.Invite?
    var wantsPresence: Bool {
        Self.presenceEnabled && foreground && !SportsSession.benchmark && permissions.localPlayAsked && !partyService.localNetworkDenied
    }
    /// What the others see this phone doing.
    var presenceStatus: NearbyPresence.Status {
        if session.active { return .busy }
        if nearbyHosting, partyService.isOwner, let lobby = partyService.lobby, lobby.phase == .lobby, let name = nearbyLobbyName(self) {
            return .hosting(sport: lobby.sport.rawValue, lobby: name)
        }
        return partyService.lobby == nil && nearbyJoining == nil ? .free : .busy
    }
    private var presenceName: String { menu.player?.name ?? menuPlayerName ?? "Player" }
    private func presenceTick() {
        guard wantsPresence else {
            if let p = presence { p.stop(); presence = nil; nearbyPeople = [] }
            return
        }
        let p = presence ?? startPresence()
        p.start(name: presenceName, status: presenceStatus)
        if !nearbyHosting, !invited.isEmpty { invited = [:]; inviteFor = [:] }
    }
    @discardableResult private func startPresence() -> NearbyPresence {
        let p = makePresence(); presence = p
        p.onPeople = { [weak self] people in self?.nearbyPeople = people }
        p.onInvite = { [weak self] invite in self?.received(invite) }
        p.onAnswer = { [weak self] inviteID, accepted in
            guard let self, let person = self.inviteFor.removeValue(forKey: inviteID) else { return }
            self.invited[person] = accepted ? .accepted : .declined
            if !accepted, let name = self.nearbyPeople.first(where: { $0.id == person })?.name { self.toast("\(name) can't play right now") }
        }
        return p
    }
    /// Whether the people list is up: this phone hosts a game friends' phones can join (LOCAL PLAY on everyone's phone, or the
    /// tennis "two phones" game), before it starts.
    var showsPeopleNear: Bool {
        guard !session.active, nearbyHosting, partyService.isOwner, partyService.lobby?.phase == .lobby else { return false }
        return localPlaySport != nil || station == Self.nearbyBay
    }
    /// Ask that phone to join this phone's game.
    func invitePerson(_ person: NearbyPresence.Person) {
        guard showsPeopleNear, let lobby = partyService.lobby, let name = nearbyLobbyName(self), let presence else { return }
        haptic()
        let id = presence.invite(person, sport: lobby.sport.rawValue, lobby: name)
        inviteFor[id] = person.id; invited[person.id] = .sent
        SportsDiagnostics.write("nearby: invited \(person.name) to \(lobby.sport.rawValue)")
    }
    /// A friend's phone in this phone's game (by name: the presence and the game are separate links).
    func personInGame(_ person: NearbyPresence.Person) -> Bool { localPlayFriendsAll.contains { $0.name == person.name } }
    private var localPlayFriendsAll: [MultiplayerParticipant] {
        partyService.lobby?.participants.filter { !$0.isGuest && !$0.isCastScreen && $0.id != partyService.localID } ?? []
    }
    private func received(_ invite: NearbyPresence.Invite) {
        // (a phone in a game says no by itself; a newer invite replaces an older one, which is turned down)
        if session.active || (partyService.lobby != nil && !nearbyHosting) || nearbyJoining != nil { presence?.answer(invite.id, accept: false); return }
        if let old = pendingInvite, old.id != invite.id { presence?.answer(old.id, accept: false) }
        pendingInvite = invite
        if session.haptics { UINotificationFeedbackGenerator().notificationOccurred(.warning) }
        SportsDiagnostics.write("nearby: \(invite.name) invited this phone to \(invite.sport)")
    }
    /// The invite card's Join.
    func acceptInvite() {
        guard let invite = pendingInvite else { return }
        pendingInvite = nil
        presence?.answer(invite.id, accept: true)
        joinHostedGame(name: invite.name, sport: invite.sport, lobby: invite.lobby)
    }
    /// The invite card's No thanks.
    func declineInvite() {
        guard let invite = pendingInvite else { return }
        pendingInvite = nil; presence?.answer(invite.id, accept: false)
    }
    /// People near you: a friend hosting a game of their own: Join it.
    func joinPerson(_ person: NearbyPresence.Person) {
        guard case .hosting(let sport, let lobby) = person.status, !lobby.isEmpty else { return }
        joinHostedGame(name: person.name, sport: sport, lobby: lobby)
    }
    private func joinHostedGame(name: String, sport: String, lobby: String) {
        // this phone's own game (nobody in it yet) gives way
        if localPlaySport != nil { stopLocalPlay() }
        if station == Self.nearbyBay { stopHostingNearby(); station = nil }
        if partyService.lobby != nil { partyService.leave("joining a friend's game") }
        let endpoint = NWEndpoint.service(name: lobby, type: "_motionparty._tcp", domain: "local.", interface: nil)
        joinNearby(LocalMultiplayerTransport.DiscoveredLobby(id: lobby, name: name, endpoint: endpoint, sport: sport, players: 1))
    }
    /// The host's Remove, for a friend's phone that is not coming back (never done by itself).
    func removeFriend(_ participant: MultiplayerParticipant) {
        do { try partyService.removeNearbyPlayer(participant.id); haptic() } catch { notice = error.localizedDescription }
    }
    /// Friends' phones in this game whose link dropped (they keep their place; the host may Remove them).
    var reconnectingFriends: [MultiplayerParticipant] { localPlayFriendsAll.filter { !$0.connected } }
    /// 11-30: a phone hosting or waiting in a Nearby game stays awake (the idle timer was off only during a match, so a host picking
    /// a course, or a friend waiting for TEE OFF, could auto-lock and drop the game).
    @ObservationIgnored private var keptAwake = false
    private func keepAwakeInNearbyLobby() {
        let awake = partyService.isNearby && partyService.lobby != nil && (partyService.hasFriendsInLobby || !partyService.isOwner)
        if awake, !UIApplication.shared.isIdleTimerDisabled { UIApplication.shared.isIdleTimerDisabled = true }
        if awake != keptAwake {
            keptAwake = awake
            if !awake { UIApplication.shared.isIdleTimerDisabled = session.active }
        }
    }

    // MARK: Two phones: who is the screen (11-25, Adnan: "a selection process in which phone is the controller vs screen. whoever
    // initiates the game gets to choose. then there should be a button that lets them reset this and go back to normal")

    /// The host's choice, in LOCAL PLAY with friends' phones in (no TV): every phone plays as usual, this phone is the screen, or a
    /// friend's phone is.
    enum ScreenChoice: Equatable { case eachPhone, thisPhone, friend(String) }
    var screenChoice: ScreenChoice {
        guard let lobby = partyService.lobby, let screen = lobby.castScreen else { return .eachPhone }
        return screen.id == partyService.localID ? .thisPhone : .friend(screen.id)
    }
    /// Following a screen that moved to a friend's phone: its name, sport, and since when (this phone joins its screen game).
    private(set) var screenFollowing: (name: String, sport: MultiplayerSport, since: Double)?
    /// This phone moved the screen to a friend's: it starts the game and may end two-phone mode from its own phone.
    private(set) var movedScreenAway = false
    static let screenFollowSeconds = 15.0
    /// Tests.
    static var screenFollowSecondsOverride: Double?
    func chooseScreen(_ choice: ScreenChoice) {
        guard partyService.isOwner, let lobby = partyService.lobby, lobby.phase == .lobby else { return }
        haptic()
        do {
            switch choice {
            case .eachPhone: try partyService.setCastScreen(false)
            case .thisPhone: try partyService.setCastScreen(true)
            case .friend(let id): try partyService.moveScreen(to: id); movedScreenAway = true
            }
            notice = ""
        } catch { notice = error.localizedDescription; toast(notice) }
        SportsDiagnostics.write("two phones: screen \(choice)")
    }
    /// "Back to normal": two-phone mode ends. The screen phone (or the host choosing Each phone) carries on as a normal game; a
    /// screen phone that a friend moved the game to ends it, and every phone is back on its menu.
    func backToNormal() {
        haptic()
        movedScreenAway = false; screenFollowing = nil
        if partyService.isOwner, localPlaySport != nil { try? partyService.setCastScreen(false); return }
        if partyService.isOwner { leaveStation(); return }
        try? partyService.requestEndCast()
        partyService.leave("back to normal")
    }
    /// The player who set two-phone mode up starts the game from their phone.
    func startFromController() { haptic(); try? partyService.requestCastStart() }
    private func twoPhoneTick(_ now: Double) {
        if let move = partyService.screenMove {
            partyService.screenMove = nil
            switch move {
            case .become(let sport):
                // a friend made this phone the screen: it hosts a screen game, the friends' phones follow and join it
                partyService.leave("becoming the screen")
                useCastScreen(sport)
                toast("This phone is the screen now")
            case .follow(let name, let sport):
                if partyService.isOwner { stopLocalPlay() }
                partyService.leave("following the screen")
                screenFollowing = (name, sport, now)
                notice = "Moving the game to \(name)'s phone…"
            }
        }
        if let f = screenFollowing, partyService.lobby == nil, nearbyJoining == nil {
            // the chosen phone's screen game: by its name, or the only screen game of that sport nearby (two phones may share a name)
            let screens = partyService.discoveredLobbies.filter { $0.screen && $0.open && $0.sport == f.sport.rawValue }
            if let offer = screens.first(where: { $0.name == f.name }) ?? (screens.count == 1 ? screens.first : nil) {
                screenFollowing = nil; joinNearby(offer)
            } else if now - f.since > (Self.screenFollowSecondsOverride ?? Self.screenFollowSeconds) {
                screenFollowing = nil; movedScreenAway = false; notice = "Couldn't reach \(f.name)'s phone. Keep the phones close and try again."; toast(notice)
            } else if !nearbyBrowsing { nearbyBrowsing = true; nearbyBrowse(self, true) }
        }
        if partyService.endCastRequested { partyService.endCastRequested = false; if castHosting != nil { leaveStation(); toast("Back to normal") } }
        if partyService.startCastRequested { partyService.startCastRequested = false; if castHosting != nil, partyService.lobby?.canStart == true { startCastGame() } }
        // the game began (or ended): the move is done
        if session.active { movedScreenAway = false }
    }

    // MARK: LOCAL PLAY with friends' phones (golf and bowling): like nearby tennis, phones in the room are offered "Join …?"
    //
    // While the menu's LOCAL PLAY setup is open (its players screen, then the course / lane and TEE OFF / START), this phone hosts a
    // nearby lobby for that sport. Each friend's phone that taps Join is a player in it, and the TV's setup lists them. START then
    // plays the game the way online does: every phone is its own player, taking turns (golf guests watch this phone's TV; bowling
    // phones each show the lane). Nobody joined: START is pass the phone, as before.

    static let localPlayBays: [MultiplayerSport: String] = [.golf: "bay-golf-pass", .bowling: "bay-bowling-pass"]
    static func localPlaySport(_ mode: String?) -> MultiplayerSport? { localPlayBays.first { $0.value == mode }?.key }
    /// The LOCAL PLAY mode the menu has open (its players or setup screen), from Unity's menuLocal / menuSetup.
    @ObservationIgnored private(set) var menuLocalMode: String?
    /// The sport of the LOCAL PLAY game this phone is hosting for phones nearby (nil when it is not).
    private(set) var localPlaySport: MultiplayerSport?
    /// TEE OFF / START with friends in: the start waits (a few seconds at most) until every phone is ready on the picked course.
    @ObservationIgnored private var localPlayStartAt: Double?
    @ObservationIgnored private var localPlaySent = ""
    /// Which nearby game this phone joined from the banner (its ✕ / Leave hides that game afterwards).
    @ObservationIgnored private var nearbyJoinedID: String?
    static let localPlayStartSeconds = 6.0
    @ObservationIgnored private var localPlayRetryAt = 0.0

    /// Should this phone be hosting LOCAL PLAY right now, and for which sport: the menu shows that mode's players or setup screen,
    /// nothing else has the phone (no match, no other lobby, no friends' party, no lesson first).
    var wantsLocalPlay: MultiplayerSport? {
        // 11-30 (Adnan: "local play keeps disconnecting the person who joined"): a phone already hosting keeps its game through a
        // moment away. Control Center (to AirPlay the TV), a notification, the screen locking or the menu booting again on the TV
        // used to close the game, and every friend in it was sent home. Only the menu really leaving LOCAL PLAY (or "One phone")
        // closes it.
        if let sport = localPlaySport, nearbyHosting, partyService.isNearby, partyService.isOwner, partyService.lobby?.phase == .lobby,
           !foreground || phase != .live || !wanted { return sport }
        guard foreground, phase == .live, wanted, !SportsSession.benchmark, menuScreen == "players" || menuScreen == "setup",
              let mode = menuLocalMode, let sport = Self.localPlaySport(mode), OnboardingFlow.shared.allows(mode), MenuSetup.everyonesPhone,
              nearbyJoining == nil, castHosting == nil, screenFollowing == nil, station != Self.nearbyBay, !partyService.searching, !partyService.localNetworkDenied else { return nil }
        if localPlaySport == sport { return sport }
        if ProcessInfo.processInfo.systemUptime < localPlayRetryAt { return nil }   // (hosting just failed: try again in a moment)
        // (a party of one waiting on an invite gives way, as for nearby tennis; friends in a party, or someone else's lobby, do not)
        if partyService.lobby != nil, partyService.hasFriendsInLobby || !partyService.isParty, !ownsNearbyGroup { return nil }
        return sport
    }
    /// The friends' phones in this phone's LOCAL PLAY game.
    var localPlayFriends: [MultiplayerParticipant] {
        guard localPlaySport != nil, let lobby = partyService.lobby else { return [] }
        return lobby.participants.filter { !$0.isGuest && !$0.isCastScreen && $0.id != partyService.localID }
    }
    /// Who plays when START is pressed with friends in: this phone's player, then each phone that joined.
    var localPlayNames: [String] {
        let friends = localPlayFriends
        guard !friends.isEmpty else { return [] }
        let me = partyService.lobby?.participants.first { $0.id == partyService.localID }?.name ?? menuPlayerName ?? "You"
        // (a friend whose link dropped keeps their place while their phone dials back: the TV says so)
        return [me] + friends.map { $0.connected ? $0.name : "\($0.name) (reconnecting)" }
    }
    @ObservationIgnored private var localPlayLookUntil: Double?
    /// The player said Not now to our Local Network card on this LOCAL PLAY screen: nothing is hosted until they come back to it.
    @ObservationIgnored private var localPlayDeclined = false
    /// LOCAL PLAY for golf or bowling with phones (11-26, like nearby tennis): the Local Network card the first time (no cold iOS prompt),
    /// then a short look for a friend's game before hosting one.
    private func beginLocalPlay(_ sport: MultiplayerSport) {
        localPlaySport = sport; localPlayStartAt = nil
        if localPlayDeclined { return }
        guard permissions.localPlayAsked else {
            permissions.requireLocalNetwork(then: { [weak self] in
                guard let self, self.localPlaySport == sport else { return }
                self.lookThenHostLocal(sport)
            }, onCancel: { [weak self] in self?.localPlayDeclined = true })
            return
        }
        lookThenHostLocal(sport)
    }
    private func lookThenHostLocal(_ sport: MultiplayerSport) {
        // 12-01 (Adnan: "local play, then show whos near ... u can choose who to invite"): LOCAL PLAY hosts at once and lists the
        // phones near it (People near you). It no longer looks for a friend's game and joins it by itself: a friend already hosting
        // shows in the list with Join, so the player chooses.
        localPlaySport = sport
        hostLocalPlay(sport)
    }
    private func hostLocalPlay(_ sport: MultiplayerSport) {
        endNearbyBrowse()
        // 12-01 (Adnan: "they should join the party ... so when you leave the game they are still there, ex. rocket league"): the
        // group from the last game plays this one; nobody has to be invited again
        if ownsNearbyGroup {
            localPlaySport = sport; localPlayStartAt = nil
            do { try partyService.adoptNearbyGroup(for: sport); nearbyHosting = true; SportsDiagnostics.write("local play \(sport.rawValue): the group from the last game plays") }
            catch { localPlaySport = nil; notice = error.localizedDescription }
            return
        }
        if partyService.isParty { ClubHub.shared.leaveParty() } else if partyService.lobby != nil { partyService.leave() }
        localPlaySport = sport; localPlayStartAt = nil
        nearbyIdentity()
        do { try nearbyHost(self); nearbyHosting = true }
        catch { localPlaySport = nil; localPlayRetryAt = ProcessInfo.processInfo.systemUptime + 5; SportsDiagnostics.write("local play \(sport.rawValue): could not host (\(error.localizedDescription))"); return }
        SportsDiagnostics.write("local play \(sport.rawValue): hosting for phones nearby")
    }
    /// The menu left LOCAL PLAY (or its match began): nothing is offered any more. A match under way keeps its lobby.
    func stopLocalPlay() {
        guard localPlaySport != nil else { return }
        localPlaySport = nil; localPlayStartAt = nil; localPlayLookUntil = nil; localPlayDeclined = false
        guard nearbyHosting else { return }
        nearbyHosting = false
        // (12-01: friends in the group stay together when the menu leaves LOCAL PLAY; End on the group banner closes it)
        if ownsNearbyGroup { return }
        if partyService.lobby == nil || partyService.lobby?.phase == .lobby { partyService.leave("local play closed") }
    }
    /// This phone hosts a Nearby group with friends' phones in it, between games: it stays together like a party (12-01).
    var ownsNearbyGroup: Bool {
        partyService.nearbyPhones && partyService.isOwner && partyService.hasFriendsInLobby && partyService.lobby?.phase == .lobby
    }
    /// The host's group banner (outside LOCAL PLAY): who is in it, with End.
    var nearbyGroupNames: [String]? {
        guard ownsNearbyGroup, !showsPeopleNear, !session.active else { return nil }
        return localPlayFriendsAll.map(\.name)
    }
    /// End the group (the host's banner, or a one-phone game): every friend's phone is told and leaves.
    func endNearbyGroup(_ why: String = "ended the group") {
        guard partyService.nearbyPhones, partyService.isOwner else { return }
        nearbyHosting = false; localPlaySport = nil; invited = [:]
        partyService.leave(why)
    }
    private func localPlayTick() {
        let want = wantsLocalPlay
        if want != localPlaySport {
            // (a START that is waiting on the friends keeps the game hosted until it begins)
            if localPlayStartAt == nil || want != nil { stopLocalPlay(); if let want { beginLocalPlay(want) } }
        }
        guard let sport = localPlaySport else { return }
        // 11-26 (casual-player run): looking before hosting. A friend's game of this sport nearby is joined; after a moment with none,
        // this phone hosts. So two friends who both pick LOCAL PLAY end up in one game, not two.
        if let until = localPlayLookUntil, !nearbyHosting {
            if let friend = partyService.discoveredLobbies.first(where: { $0.open && $0.sport == sport.rawValue && $0.players < PartyLimits.maxPlayers }) {
                localPlayLookUntil = nil; localPlaySport = nil
                SportsDiagnostics.write("local play \(sport.rawValue): joining \(friend.name)'s game")
                joinNearby(friend); return
            }
            if ProcessInfo.processInfo.systemUptime >= until { localPlayLookUntil = nil; hostLocalPlay(sport) }
            return
        }
        // the TV's setup names the players as they join (and leave)
        let names = localPlayNames.joined(separator: "|")
        if names != localPlaySent, let mode = menuSetupMode, mode == menuLocalMode {
            localPlaySent = names
            if let json = MenuSetup.json(mode) { menuCommand("menuSetupState", mode: json) }
        }
        if let since = localPlayStartAt {
            guard let lobby = partyService.lobby, lobby.phase == .lobby else { localPlayStartAt = nil; return }
            if lobby.canStart {
                localPlayStartAt = nil
                do { try partyService.startMatch(); notice = "" } catch { notice = error.localizedDescription; toast(notice) }
            } else if ProcessInfo.processInfo.systemUptime - since > Self.localPlayStartSeconds {
                localPlayStartAt = nil; notice = lobby.startReason; toast(notice)
            }
        }
    }
    /// TEE OFF / START on LOCAL PLAY. Friends' phones joined: their game begins (true). Nobody joined: false, and the hosting stops
    /// so this phone can be passed round instead.
    func startLocalPlay(_ sport: MultiplayerSport, players: Int) -> Bool {
        guard localPlaySport == sport, !localPlayFriends.isEmpty, let lobby = partyService.lobby, lobby.phase == .lobby else {
            stopLocalPlay(); return false
        }
        haptic()
        // the course / lane picked on the setup screen (a change un-readies everyone: their phones ready again by themselves)
        let pick = sport == .golf ? session.golfCourse : session.bowlingVenue
        let venue = sport == .golf
            ? MultiplayerLobby.golfRound(MultiplayerLobby.golfRoundParts(pick).course, holes: session.golfHoles, link: session.golfLinkCourses)
            : (BowlingVenueChoice.resolve(pick)?.rawValue ?? lobby.venue)
        if lobby.sport != sport || lobby.venue != venue { try? partyService.configure(sport, venue: pick) }
        // golf: more players picked than phones in, the rest take turns on this phone (guests)
        if sport == .golf {
            let seated = partyService.lobby?.participants.filter { $0.seat >= 0 }.count ?? 0
            for _ in 0..<max(0, min(players, PartyLimits.maxPlayers) - seated) { try? partyService.addLocalGuest() }
        }
        try? partyService.setReady(true)
        localPlayStartAt = ProcessInfo.processInfo.systemUptime
        localPlayTick()
        return true
    }
    /// LOCAL PLAY on everyone's phones has at least one friend's phone in.
    var localPlayHasFriends: Bool { !localPlayFriends.isEmpty }
    /// START on "Everyone's phone" with nobody in yet: how friends join (nothing starts; "One phone" plays at once).
    func noFriendsJoinedYet(_ sport: MultiplayerSport) {
        notice = nearbyHosting
            ? "No friends' phones yet. On their phones: Play › \(sport == .golf ? "Golf" : "Bowling") › Local play, then Join. Or pick One phone."
            : "Looking for friends' phones… On theirs: Play › \(sport == .golf ? "Golf" : "Bowling") › Local play. Or pick One phone."
        toast(notice); haptic()
    }
    /// A phone waiting in someone else's nearby golf or bowling game (joined from the banner, the host still setting up).
    var nearbyWaiting: (host: String, sport: MultiplayerSport, screen: Bool)? {
        guard partyService.isNearby, !partyService.isOwner, let lobby = partyService.lobby, lobby.phase == .lobby,
              lobby.sport != .tennis || lobby.hasCastScreen || partyService.reconnectingToHost || partyService.nearbyPhones
        else { return nil }
        let host = lobby.participants.first { $0.id == lobby.ownerID }?.name ?? "the host"
        return (host, lobby.sport, lobby.hasCastScreen)
    }
    /// The waiting banner's Leave: out of that game, and it is not offered again.
    func leaveNearbyGame() {
        haptic()
        if let id = nearbyJoinedID { nearbyDismissed.insert(id) }
        nearbyJoinedID = nil
        partyService.leave("left the nearby game")
    }

    /// One Unity event (also called directly by tests).
    func receive(_ event: [String: Any]) {
        let type = event["type"] as? String ?? ""
        if type == "boot" { if phase == .booting { progress(0.15); sendStart() }; return }   // Unity's first frame: a milestone of its own
        guard event["session"] as? String == sessionID else { return }
        let message = event["message"] as? String ?? ""
        if phase == .booting { heardFromUnity = true; lastBootSignal = Date() }
        switch type {
        case "loadProgress": progress(0.12 + 0.18 * (Double(message) ?? 0))
        case "buildProgress": progress(0.30 + 0.65 * (Double(message) ?? 0))
        case "ready":
            loaded = true; progress(1)
            let now = ProcessInfo.processInfo.systemUptime
            if phase == .booting, pace.isMoving, pace.readyAt == nil { LoadingPace.learn(paceKey, took: now - pace.start) }
            pace.markReady(at: now)
            let fresh = phase == .booting && returnBay == nil
            if phase == .booting { phase = .live; autoRetried = false; SportsDiagnostics.write("hub ready after \(String(format: "%.2f", Date().timeIntervalSince(bootStarted))) s") }
            // back from a match the menu opens on Home (the start said so): the flag has done its work
            returnBay = nil; menuPartySent = ""; menuTutorialSent = ""; menuCoachSent = ""; syncMenuParty(); syncTutorial(); syncCoach(); updatePointer(); syncDaily()
            if !wanted { suspend() } else if fresh { arrive() } else { reveal() }
        case "hubDisplayReady": SportsDiagnostics.write("hub on the TV after a move"); reveal()
        case "hubPose": lastPose = message; sendPresence()
        case "emoteResult": notice = message
        case "tvLink": TVLinkMonitor.shared.receive(message)
        case "error": if phase == .booting { fail(message) } else { notice = message }
        default: if type.hasPrefix("menu") { handleMenu(type, message) }
        }
    }
}
