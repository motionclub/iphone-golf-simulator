import SwiftUI

/// The app's root. The phone is always a controller: with no match on it drives the menu (on the TV, or on the phone's own screen
/// with no TV), and during a match it is the racket or the golf controller. Nothing else takes the phone's screen: no lobby
/// screens, no old menus, no Game Center sheets.
/// 11-24: the phone's loading screen upright, or the TV's layout scaled to fit when the phone is sideways (no TV: loading is landscape only).
struct SidewaysAwareLoading: View {
    let menu: TennisMenu
    var body: some View {
        GeometryReader { g in
            if g.size.height >= g.size.width { LoadingScreen(menu: menu, compact: true) }
            else {
                ZStack {
                    Club.lagoonDeep
                    LoadingScreen(menu: menu, compact: false).frame(width: 1280, height: 720)
                        .scaleEffect(min(g.size.width / 1280, g.size.height / 720))
                }.frame(width: g.size.width, height: g.size.height)
            }
        }.ignoresSafeArea()
    }
}

struct SportsHome: View {
    @State private var session = SportsSession.shared
    @State private var menu = TennisMenu.shared
    @State private var onboarding = OnboardingFlow.shared
    @State private var playSafe = PlaySafeGate.shared
    @State private var permissions = PermissionGate.shared
    @State private var hub = HubSession.shared
    @State private var clubHub = ClubHub.shared
    @State private var partyUI = PartyUI.shared
    @Environment(\.scenePhase) private var scenePhase
    private var showsOnlineMatchOverlay: Bool {
        session.active && session.multiplayerMatchID != nil && !session.showsOnlineTennisSetup && hub.matchOver == nil && session.loading.finished
    }
    @State private var playFlow = PlayFlow.shared
    @State private var nearbyScreen = NearbyPlayScreen.shared
    /// The PLAY flow has the phone (a station's own panel, a party's game or a failed menu still come first).
    private var showsPlayFlow: Bool {
        playFlow.open && (hub.phase == .live || playFlow.step == .connection) && hub.menuLeader && !hub.panelOpen && hub.onlineBench == nil
            && !(hub.party != nil && (hub.partyService.partyReadyCheck || (hub.station.map { HubSession.partyBays.contains($0) } ?? false)))
    }
    // (the screen on its own: one long chain inside body is too much for the type checker in Xcode 26.2)
    @ViewBuilder private var screen: some View {
        // hosting tennis for a friend's phone nearby (the menu's "Tennis with a friend nearby"), over any menu
        if !session.active && hub.station == HubSession.nearbyBay { HubNearbyBenchPanel(hub: hub) }
        // this phone is the screen for friends' phones (phone casting): its lobby, then the game fills it
        else if !session.active, let sport = HubSession.castSport(hub.station) { HubCastScreenPanel(hub: hub, sport: sport) }
        // no match: the menu's controller, whatever else happens (invites, a party, a friend joining, the menu loading or failing)
        // 12-04 PLAY flow (PlayFlow.swift): how you play → sport → mode, over the menu on this phone, or the remote for it on the TV
        else if !session.active {
            if showsPlayFlow {
                if hub.onPhone { PlayFlowScreen() } else { PlayFlowRemote() }
            } else if hub.runtimeMissing {
                TennisPhoneMenu()
            } else { MenuControllerView() }
        }
        // an online match is over: its result is on the TV, the phone takes everyone back to the Plaza
        else if session.multiplayerMatchID != nil && hub.matchOver != nil { HubMatchOverPanel(hub: hub) }
        else if session.showsOnlineTennisSetup { TennisRacketController(session: session) }
        else if session.active && (!session.loading.finished || (session.sport == "golf" && !session.ready)) { SidewaysAwareLoading(menu: menu) }
        else if session.active && session.castScreen { CastScreenOverlay(session: session) }
        // the end of the game, stepped from here while the TV shows it (tennis; golf and bowling with a TV)
        else if session.active && (session.finishedMatch != nil || (session.postGameStage != nil && session.postGameBoard != nil)) {
            MatchFinishControls(session: session)
        }
        // (paused: each controller stays, under the one pause menu every sport shares, GamePauseMenu)
        else if session.active && session.sport == "golf" {
            GolfPhoneController(session: session)
        }
        else if session.active && session.sport == "bowling" { BowlingPhoneController(session: session) }
        else { TennisRacketController(session: session) }
    }

    // (the root in stages: one long chain of sheets and overlays is too much for the type checker in Xcode 26.2)
    private var withSheets: some View {
        Group { screen }
        .sheet(item: Binding(get: { menu.online.sheet }, set: { menu.online.sheet = $0 }), onDismiss: { menu.online.sheetDismissed() }) { sheet in
            OnlineGameCenterSheet(controller: sheet.controller).ignoresSafeArea()
        }
        // Friends (who is online, one tap to invite, invites you got) opens over the controller. An invite arrives as a banner in a
        // window of its own above everything (sheets, the plaza on the phone), so it is always seen (InviteBannerWindow).
        .sheet(isPresented: $clubHub.hubOpen) { ClubHubView(dismiss: { clubHub.hubOpen = false }).presentationDetents([.large]) }
        // Record the TV, talk and chat with your party, and their settings: one row of buttons over every phone screen
        .overlay(alignment: .top) { if !showsPlayFlow { CaptureDock().padding(.top, 4) } }
        // a lesson after three misses at one station: move on from the phone (the TV says so)
        .overlay(alignment: .bottom) {
            if session.active && LessonCenter.shared.skipOffered {
                Button { LessonCenter.shared.skipStep() } label: {
                    Label("SKIP THIS STEP", systemImage: "forward.end.fill").font(Onb.font(18, 900))
                        .foregroundStyle(Onb.ink).padding(.horizontal, 22).frame(height: 52).background(Onb.goldHi, in: Capsule())
                }.buttonStyle(.plain).padding(.bottom, 24).accessibilityIdentifier("lesson-skip")
            }
        }
        // phone casting: the screen phone is away (out of the app, or its connection dropped): this phone has no picture, so it says so
        .overlay(alignment: .top) {
            if session.active && session.multiplayerCasting && !session.castScreen && hub.partyService.screenAway { CastScreenAwayBanner().padding(.horizontal, 14).padding(.top, 58) }
        }
        // 11-30: a Nearby match whose link to the host broke: this phone dials it again and says so
        .overlay(alignment: .top) {
            if session.active, hub.partyService.reconnectingToHost { NearbyReconnectingBanner(host: hub.partyService.hostName).padding(.horizontal, 14).padding(.top, 58) }
        }
        // a friend's phone nearby is hosting tennis: "Join <name>'s tennis game?", one tap joins (over any menu; never in a match)
        .overlay(alignment: .top) {
            if !session.active && !showsPlayFlow {
                VStack(spacing: 8) {
                    HubNearbyBanner(hub: hub)
                    // 12-01: LOCAL PLAY on everyone's phone (and nearby tennis): who is near, to invite
                    if hub.showsPeopleNear { NearbyPeoplePanel(hub: hub) }
                }.padding(.horizontal, 14).padding(.top, 58)
            }
        }
        // 12-01: the host's phone mid-game when a friend's link dropped: their place is kept, and it says so
        .overlay(alignment: .top) {
            if session.active, hub.partyService.isOwner, hub.partyService.nearbyPhones, hub.partyService.lobby?.phase == .playing,
               case let away = (hub.partyService.lobby?.participants ?? []).filter({ !$0.connected && $0.seat >= 0 && !$0.isGuest }).map(\.name), !away.isEmpty {
                NearbyWaitingForFriendBanner(names: away).padding(.horizontal, 14).padding(.top, 58)
            }
        }
        // two phones: the host picks which phone is the screen (no TV; a TV is the screen otherwise)
        .overlay(alignment: .bottom) {
            if !session.active, !session.hasPlayScreen, let sport = hub.localPlaySport, MultiplayerLobby.castSports.contains(sport),
               !hub.localPlayFriends.isEmpty || hub.screenChoice == .thisPhone {
                TwoPhoneScreenPicker(hub: hub).padding(.bottom, 18)
            }
        }
        .task { while !Task.isCancelled { hub.nearbyTick(); try? await Task.sleep(for: .milliseconds(250)) } }
        .sheet(isPresented: $partyUI.settingsOpen) { PartySettingsView(dismiss: { partyUI.settingsOpen = false }).presentationDetents([.large]) }
        // how to play + play safe: before each lesson, and before the first game of each sport each time the app runs
        .overlay { if let request = playSafe.request { PlaySafeSheet(request: request).transition(.move(edge: .bottom)) } }
        // Game Center / Local Network / camera, asked in context (11-21), over everything including the play-safe card
        .overlay { if let request = permissions.request { PermissionSheet(request: request).transition(.move(edge: .bottom)) } }
        .animation(.spring(response: 0.42, dampingFraction: 0.9), value: playSafe.request?.id)
        .animation(.spring(response: 0.42, dampingFraction: 0.9), value: permissions.request?.id)
    }

    private var withBars: some View {
        withSheets
        .safeAreaInset(edge: .bottom, spacing: 0) {
            // Not during an online match either: the bar opens Messages, and a palm on it mid-swing leaves the app, which ends the match
            // for the host and starts the guest's 15 s forfeit clock. Golf hides it for its own reasons.
            // (nor in handheld play: the deck is the bottom of the screen, level with the game above it)
            // (nor over the menu on a phone with no TV: it fills the screen; Feedback has its own tab)
            // (11-26: nor while tennis sets up: on a small phone the hold card ran under it)
            if (!session.active && !hub.onPhone && !showsPlayFlow) || (session.active && session.sport != "golf" && session.multiplayerMatchID == nil && !session.phonePlay
                && !(session.sport == "tennis" && session.setupStage != .playing)) { BetaFeedbackBar() }
        }
        .simultaneousGesture(TapGesture().onEnded {
            guard session.active, session.loading.finished, !session.paused, session.multiplayerMatchID == nil else { return }
            // (a tap skips only the intro's flyover: the character intros always play; online only the button asks)
            let intro = session.tennisPhase == "intro" || session.golfPhase == "Intro"
            if (intro && session.introSkip != nil && !session.canPlayEmote && !session.canPickGolfIntroEmote)
                || ["point", "finished"].contains(session.tennisPhase) || session.golfPhase == "Result" {
                session.command("presentationSkip")
            }
        })
        // 11-30: no "Exit Game" bar over the controller any more. It left a solo game in one tap with no question, and in a match it
        // was a second, different way out next to the pause button. Every controller has one pause button, and the pause menu has
        // Resume and Leave match (MatchPause.swift).
    }

    private var withOverlays: some View {
        withBars
        .overlay(alignment: .bottom) {
            TimelineView(.periodic(from: .now, by: 0.1)) { _ in
                if session.loading.finished, !session.showsOnlineTennisSetup, session.loading.tipRemaining > 0, let tip = session.loading.tip {
                    MapStatusCard(skin: .current, title: session.loading.tipTitle ?? "Tip", detail: tip) {
                        Image(systemName: "lightbulb.fill").font(.system(size: 14, weight: .semibold))
                    }
                    .padding(.horizontal, 16)
                    .handheldLift(session.phonePlay, base: 48)
                }
            }
        }
        .overlay(alignment: .bottom) {
            VStack(spacing: 12) {
                // golf: the golfer up picks their intro emote while the flyover plays (tennis has its own row on the racket screen)
                if session.canPickGolfIntroEmote {
                    EquippedEmoteControls(title: "YOUR INTRO · PICK AN EMOTE", ids: golfIntroEmotes,
                        enabled: true, notice: "Your golfer does it on the tee.", identifier: "golf-intro-emote") { slot in
                            session.command("golfEmote", value: Double(slot), value2: Double(session.golfController.party?.turn ?? -1))
                        }
                        .padding(16).mapPanel(.current, radius: 20).padding(.horizontal, 16)
                }
                // the flyover's skip; online it is skipped once everyone has asked (the intros themselves always play)
                if session.active && session.loading.finished && !session.paused, let skip = session.introSkip,
                   session.tennisPhase == "intro" || session.golfPhase == "Intro" {
                    // (the map's own pill, UI overhaul: lit in its accent until this phone has asked)
                    Button { session.command("presentationSkip") } label: {
                        MapPill(skin: .current, height: 54, lit: !skip.mine) {
                            Text(skip.needed > 1 ? (skip.mine ? "Waiting · \(skip.voted)/\(skip.needed)" : "Skip intro · \(skip.voted)/\(skip.needed)") : "Skip intro")
                        }
                    }
                    .buttonStyle(.plain).disabled(skip.mine)
                    .accessibilityIdentifier("presentation-skip")
                }
            }.handheldLift(session.phonePlay, base: 16)
        }
        // who is waiting on whom (reconnecting, setting up, left); never a Leave of its own (the pause menu has it) and never a pause
        // (MatchPausedByOverlay says that, with Resume for everyone)
        .overlay(alignment: .top) {
            if showsOnlineMatchOverlay { MultiplayerMatchOverlay(showsLeave: false, showsPauses: false) }
        }
        // a friend paused the match: "Paused by <name>", Resume for everyone, Leave match, over every controller
        .overlay { MatchPausedByOverlay(session: session).animation(.easeOut(duration: 0.2), value: hub.partyService.pausedByOthers) }
    }

    private var withWatches: some View {
        withOverlays
        .animation(.easeInOut(duration: 0.3), value: session.active)
        .animation(.easeInOut(duration: 0.3), value: session.displayConnected)
        // The Plaza (PLAN_MenuHub_WalkableWorld) opens and closes with the TV, matches and the menu screen.
        .onChange(of: session.displayConnected) { _, _ in hub.evaluate() }
        .onChange(of: session.active) { _, _ in hub.evaluate() }
        .onChange(of: menu.screen) { _, _ in hub.evaluate() }
        .onChange(of: session.active) { _, _ in clubHub.updateBanner(); clubHub.publishPresence() }
        .onChange(of: hub.arriving) { _, _ in clubHub.updateBanner() }
        .onChange(of: hub.phase) { _, _ in clubHub.updateBanner() }
    }

    // (split up so the type checker takes the body a piece at a time)
    private var withLobbyWatches: some View {
        withWatches
        .onChange(of: menu.online.service.lobby?.revision) { _, _ in clubHub.publishPresence() }
        .onChange(of: onboarding.step) { _, _ in hub.evaluate() }
        .onChange(of:menu.online.service.lobby?.revision) { _,_ in menu.online.sync(menu) }
        .onChange(of:menu.online.service.lastError) { _,error in if let error { menu.onlineNotice(error); if hub.drivesPhone { hub.notice = error } } }
        .onChange(of: hub.drivesPhone) { _, _ in SportsDisplays.shared.phoneSeeThrough(hub.drivesPhone && hub.onPhone) }
        .onChange(of: hub.onPhone) { _, _ in SportsDisplays.shared.phoneSeeThrough(hub.drivesPhone && hub.onPhone); SportsDisplays.shared.phoneOrientationChanged() }
        .onChange(of: session.active) { _, _ in SportsDisplays.shared.phoneOrientationChanged() }
        .onChange(of: session.displayConnected) { _, on in SportsDisplays.shared.phoneOrientationChanged(); if !on { RecordingService.shared.displayLost() } }
    }

    // 12-04 PLAY flow: PLAY on the menu opens it; a match, a lost menu or a guest's phone closes it; a closed station goes back to it
    private var withPlayFlowWatches: some View {
        withLobbyWatches
        .onChange(of: hub.menuScreen) { _, screen in playFlow.menuScreenChanged(screen, onboardingDone: onboarding.step == .done, matchActive: session.active) }
        .onChange(of: session.active) { _, active in if active { playFlow.matchStarted() } else { PlayFlowTV.shared.sync() } }
        .onChange(of: session.displayConnected) { _, _ in playFlow.screenConnectionChanged(); PlayFlowTV.shared.sync() }
        .onChange(of: nearbyScreen.pairedName) { _, _ in playFlow.screenConnectionChanged() }
        .onChange(of: hub.onPhone) { _, _ in PlayFlowTV.shared.sync() }
        .onChange(of: hub.phase) { _, phase in
            if phase != .live {
                playFlow.screenConnectionChanged()
                if playFlow.step != .connection { playFlow.close() }
            }
        }
        .onChange(of: hub.menuLeader) { _, leader in if !leader { playFlow.close() } }
        .onChange(of: hub.station) { old, now in if old != nil, now == nil { playFlow.stationClosed(matchActive: session.active) } }
    }

    var body: some View {
        Group {
            if UIDevice.current.userInterfaceIdiom == .pad {
                VStack(spacing: 20) {
                    MotionWordmark(size: 42)
                    Text("Use this iPad as your game screen")
                        .font(MotionBrand.font(.extraBoldItalic, 32)).multilineTextAlignment(.center)
                    Button { nearbyScreen.receive() } label: { Label("Use as a screen", systemImage: "ipad.landscape") }
                        .buttonStyle(MotionButtonStyle(kind: .primary))
                        .frame(maxWidth: 340)
                }
                .padding(24).frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(MotionBrand.navyInk.ignoresSafeArea()).foregroundStyle(.white)
            } else {
                phoneBody
            }
        }
        .opacity(nearbyScreen.receiving ? 0 : 1)
        .accessibilityHidden(nearbyScreen.receiving)
        .overlay { if nearbyScreen.receiving { NearbyReceiverView() } }
    }

    private var phoneBody: some View {
        withPlayFlowWatches
        .overlay(alignment: .bottomTrailing) {
            if !session.active, onboarding.step != .done, !showsPlayFlow,
               playSafe.request == nil, permissions.request == nil {
                Button { nearbyScreen.receive() } label: {
                    Label("Use as a screen", systemImage: "ipad.landscape")
                        .font(MotionBrand.font(.semiBold, 14)).foregroundStyle(.white)
                        .padding(.horizontal, 12).frame(minHeight: 44)
                        .background(MotionBrand.navyInk, in: Capsule())
                }
                .buttonStyle(.plain).padding(12)
                .accessibilityIdentifier("receiver-shortcut")
            }
        }
        .task { await launch() }
        .background(DisplayRegistration().frame(width:0,height:0))
        .onChange(of:scenePhase) { _,phase in scenePhaseChanged(phase) }
        // putting the game on a TV: one sheet for every place that needs one, over everything, the play-safe card included (ConnectTV.swift)
        .overlay { if let request = TVConnect.shared.request { ConnectTVSheet(request: request).transition(.move(edge: .bottom)) } }
        .animation(.spring(response: 0.42, dampingFraction: 0.9), value: TVConnect.shared.request?.id)
    }

    private func launch() async {
        InviteBannerWindow.install()
        clubHub.configureLive(); clubHub.start()
        PartySafety.shared.refresh()
        menu.online.installCallbacks(menu)
        // a recording cut short by the app closing is saved now (the native recorder writes a playable file as it goes)
        Task { await RecordingService.shared.recoverLeftovers() }
        let args = ProcessInfo.processInfo.arguments
        #if DEBUG
        if args.contains("-golfControllerDesign") {
            OnboardingFlow.shared.exitToMenu()
            SportsDisplays.shared.external = UIWindow(frame: CGRect(x: 0, y: 0, width: 1920, height: 1080))
            session.sport = "golf"; session.active = true; session.ready = true
            session.displayConnected = true; session.paused = false
            session.golfShotReady = true; session.golfPhase = "Aim"
            session.golfController = .reference; session.loading.cancel()
            if args.contains("-golfControllerNotReady") { session.ready = false }
            // the swing button as tapped: swinging, tap again to cancel
            if args.contains("-golfControllerSwinging") {
                let now = ProcessInfo.processInfo.systemUptime
                _ = session.golfTap.tap(canArm: true, now: now); session.golfSwingState = 2
                _ = session.golfTap.observe(phase: "Aim", shotReady: true, unityState: 2, now: now)
            }
            if args.contains("-golfControllerLoading") { session.loading.begin(now: Date()) }
        }
        // the TV sheet (simulator): -tvConnectCheck looking|connected [golf|tennis|bowling]
        if let i = args.firstIndex(of: "-tvConnectCheck") {
            OnboardingFlow.shared.exitToMenu()
            let sport = args[safe: i + 2].flatMap(Sport.init(rawValue:))
            TVConnect.shared.debugShow(sport: sport, connected: args[safe: i + 1] == "connected" ? "Living Room TV" : nil, phone: sport?.playsOnPhone ?? false)
        }
        // handheld play without Unity (simulator): a game frame from a file stands in for the round above the deck
        //   -handheldCheck golf|bowling <frame.jpg> [-handheldMap <map.png>] [-handheldMapOpen]
        if let i = args.firstIndex(of: "-handheldCheck"), let sport = args[safe: i + 1] {
            OnboardingFlow.shared.exitToMenu(); session.displayConnected = false
            session.sport = sport; session.active = true; session.ready = true; session.paused = false; session.loading.cancel()
            session.debugPhonePlay()
            if sport == "golf" {
                session.golfShotReady = true; session.golfPhase = "Aim"
                session.golfController = GolfControllerReading(hole: 1, name: "Cliffside", par: 4, yards: 416, wind: 6, windDegrees: 40,
                                                               clubIndex: 0, clubName: "Driver", clubYards: 240, aimDegrees: 0)
                if let m = args.firstIndex(of: "-handheldMap"), let path = args[safe: m + 1] { session.golfControllerMap = UIImage(contentsOfFile: path) }
                // -handheldPutt: an 18 ft putt with the meter's marks (the Putt distance card)
                if args.contains("-handheldPutt") {
                    session.golfController.yards = 6; session.golfController.clubName = "Putter"; session.golfController.clubYards = 13
                    session.golfController.targets = (1...4).map { .init(x: 0.5, y: 0.5 - Double($0) * 0.08) }
                    session.golfController.targetLabels = ["8 ft", "17 ft", "28 ft", "40 ft"]
                    // -handheldPuttPull <feet>: the putter part way back, rolling that far
                    if let p = args.firstIndex(of: "-handheldPuttPull"), let feet = Double(args[safe: p + 1] ?? "") { session.golfPuttLoadFeet = feet }
                }
            } else {
                session.bowlingState = "Setup|Adnan|4|1|20|Early|16.4|3|280|1,2,3,4,5,6,7,8,9,10|1|0|0"
            }
            // (after the phone's plaza has come and gone for the match)
            let frame = args[safe: i + 2]
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { SportsDisplays.shared.debugFakePhonePlay(image: frame) }
        }
        if args.contains("-controllerMenuCheck") {
            SportsDisplays.shared.external = UIWindow(frame: CGRect(x: 0, y: 0, width: 1920, height: 1080))
            session.displayConnected = true
        }
        if let i = args.firstIndex(of: "-controllerPhaseCheck"), let phase = args[safe: i + 1] {
            SportsDisplays.shared.external = UIWindow(frame: CGRect(x: 0, y: 0, width: 1920, height: 1080))
            session.displayConnected = true; session.active = true; session.ready = true
            session.sport = "tennis"; session.loading.cancel()
            session.setupStage = .playing; session.paused = false; session.tennisPhase = phase
            session.emoteWindow = phase == "point" ? "point" : ""
            if phase == "timing" { session.offerTimingCalibration() }
            if phase == "pointHold" { session.setupStage = .scan; session.paused = true; session.axisGate = SportsAxisGate(); session.axisGate.message = SportsMotion.pointPrompt }
            if phase == "ready" { session.setupStage = .ready; session.paused = true }
        }
        OnlineLobbyProofDriver.start(menu,args:args)
        #endif
        if let index = args.firstIndex(of:"--lobby-mock"), let count = args[safe:index+1].flatMap(Int.init) {
            try? menu.online.service.enableMock(count:count,player:menu.player ?? Player(name:"Player 1",colorIndex:0)); menu.showOnline(.lobby)
        }
        if ProcessInfo.processInfo.arguments.contains("--resume-tennis-round-2") {
            menu.resumeCampaign(round: 1)
        }
        if ProcessInfo.processInfo.arguments.contains("--resume-tennis-round-3") {
            menu.resumeCampaign(round: 2)
        }
        if ProcessInfo.processInfo.arguments.contains("--resume-tennis-round-4") {
            menu.resumeCampaign(round: 3)
        }
        if ProcessInfo.processInfo.arguments.contains("--resume-tennis-round-5") {
            menu.resumeCampaign(round: 4)
        }
        if ProcessInfo.processInfo.arguments.contains("--lobby"), menu.screen == .title { menu.tap("start") }
        if ProcessInfo.processInfo.arguments.contains("--character-editor") { menu.openCharacterEditor() }
        // `-benchTennis`: play a self-driving rally on the phone and log frame times.
        if args.contains("--playability-check") { await PlayabilityCheck.run(); return }
        // the Plaza is the menu from the first frame, with a TV or without (a TV arriving later re-evaluates by itself)
        hub.evaluate()
        if SportsSession.benchmark && !session.active {
            session.sport = args.contains("-benchGolf") ? "golf" : "tennis"
            session.start(preview:!session.displayConnected)
        }
    }

    private func scenePhaseChanged(_ phase: ScenePhase) {
        if session.multiplayerMatchID != nil {
            SportsDiagnostics.write("app \(phase) in an online match")
            MultiplayerService.shared.shareDiagnostic("app \(phase)")
        }
        // Leaving the app (AwayPolicy): only .background is leaving; .inactive is Control Center or a banner over the app.
        if phase == .active {
            PermissionGate.shared.appBecameActive()   // back from Settings or Apple's prompt: what is now allowed goes on
            let away = AwayPolicy.shared.returned()
            ReviewPrompter.shared.appBecameActive(away: away); RetentionNotifications.shared.appBecameActive()
            hub.returned(after: away)
            clubHub.returned(after: away)
            ClubSignIn.presentPending(); clubHub.start(); Task { await clubHub.refresh() }
        } else if phase == .background { AwayPolicy.shared.left(); clubHub.background(); RetentionNotifications.shared.reschedule() }
        clubHub.updateBanner()
        // a local match pauses; in an online match only this player's controller rests (the match goes on): Ready takes it back
        // Online, only the background is leaving: a banner or Control Center over the app (inactive) left the player "away" and the
        // CPU on their side until they tapped Ready (2026-11-11), while the game itself keeps running (SportsRuntime.keepPlayingWhenInactive).
        if phase == .background || (phase == .inactive && session.multiplayerMatchID == nil) {
            session.pause(reason:"App inactive — return to the controller and tap Ready")
        }
        // UIKit notifications forward Unity's lifecycle once, at the actual boundary.
        hub.setForeground(phase == .active, leaving: phase == .background)
    }
}

@MainActor private enum PlayabilityCheck {
    static func run() async {
        let session = SportsSession.shared, menu = TennisMenu.shared
        OnboardingFlow.shared.exitToMenu()
        guard session.displayConnected else { SportsDiagnostics.write("PLAYABILITY CHECK requires external screen; phone gameplay disabled"); return }
        for sport in [Sport.golf, .tennis] {
            menu.begin(MenuLaunch(sport: sport, mode: sport == .golf ? .round : .exhibition, round: sport == .tennis ? 0 : nil))
            guard menu.screen == .map else { SportsDiagnostics.write("PLAYABILITY FAIL map \(sport)"); return }
            let key = sport == .golf ? "cliffside" : "resort"
            menu.tap("map-\(key)")
            for _ in 0..<400 {
                if session.ready && session.loading.finished || !session.active { break }
                try? await Task.sleep(for: .milliseconds(100))
            }
            guard session.active && session.ready && !session.paused else {
                SportsDiagnostics.write("PLAYABILITY FAIL \(sport) \(session.status)"); return
            }
            SportsDiagnostics.write("PLAYABILITY READY \(sport) map=\(key) external=\(session.displayConnected)")
            if sport == .golf {
                // Golf is swung with the phone only, so the check stops at a shot lined up and ready to swing.
                var aim = false
                for _ in 0..<80 {
                    aim = session.golfPhase == "Aim" && session.golfShotReady
                    if aim { break }
                    try? await Task.sleep(for: .milliseconds(100))
                }
                SportsDiagnostics.write("PLAYABILITY \(aim ? "PASS" : "FAIL") golf ready to swing state=\(session.golfPhase) feedback=\(session.feedback)")
            } else {
                try? await Task.sleep(for: .seconds(12))
                SportsDiagnostics.write("PLAYABILITY \(session.active && !session.paused && session.contacts.count > 0 ? "PASS" : "FAIL") tennis contacts=\(session.contacts.count) phase=\(session.tennisPhase)")
            }
            session.end()
            try? await Task.sleep(for: .seconds(1))
        }
        menu.goHome()
        SportsDiagnostics.write("PLAYABILITY CHECK COMPLETE")
    }
}

/// Shot statistics and reactions remain visible until the automatic handoff.
struct GolfShotResultControls: View {
    @Bindable var session: SportsSession
    private var skin: MapSkin { .current }
    var body: some View {
        if let party=session.golfController.party {
            VStack(spacing:12) {
                Text(party.outcome).font(MapFont.bold(24)).foregroundStyle(skin.cream)
                HStack {
                    stat("CARRY",party.carry); stat("ROLL",party.roll); stat("TOTAL",party.total)
                }
                Text("Next player in \(Int(ceil(party.resultSeconds)))").font(MapFont.semi(16)).monospacedDigit().foregroundStyle(skin.cream)
                ProgressView(value:max(0,min(1,party.resultSeconds/3))).tint(skin.glow)
            }.accessibilityIdentifier("golf-party-shot-result")
        } else {
            EquippedEmoteControls(title:"Your shot",ids:session.matchEmotes,
                enabled:!session.paused && session.golfPhase == "Result",notice:"Next shot starts automatically.",identifier:"golf-emote") {
                    session.command("golfEmote",value:Double($0))
                }
        }
    }
    private func stat(_ title:String,_ yards:Double) -> some View {
        VStack(spacing: 2) {
            Text(title).font(MapFont.semi(11))
            Text("\(Int((yards * (session.golfController.party?.putt == true ? 3 : 1)).rounded())) \(session.golfController.party?.putt == true ? "ft" : "yd")")
                .font(MapFont.bold(21)).monospacedDigit().lineLimit(1).minimumScaleFactor(0.7)
        }
        .padding(.vertical, 8).frame(maxWidth: .infinity)
        .foregroundStyle(skin.ink).background(skin.cream, in: RoundedRectangle(cornerRadius: 10))
    }
}

/// A host can choose any guest sharing this phone; peers only receive controls for their own seat.
extension SportsHome {
    /// The emotes the golfer up can greet the gallery with: online, that player's own three; alone, the equipped three.
    var golfIntroEmotes: [String] {
        if let party = session.golfController.party, let up = party.players.first(where: { $0.seat == party.turn }) { return up.emotes }
        return session.matchEmotes
    }
}

struct GolfPartyEmoteControls: View {
    @Bindable var session: SportsSession
    let party: GolfControllerReading.Party
    @State private var selectedSeat: Int = -1
    private var skin: MapSkin { .current }
    private var localPlayers: [GolfControllerReading.PartyPlayer] { party.players.filter(\.controlled) }
    private var selected: GolfControllerReading.PartyPlayer? {
        localPlayers.first { $0.seat == selectedSeat } ?? localPlayers.first { $0.seat == party.turn } ?? localPlayers.first
    }
    var body: some View {
        VStack(alignment:.leading,spacing:14) {
            if let watching = party.watching, !watching.isEmpty {
                // golf together, holed out: whom to watch until the hole is over (GolfGame.Together.cs)
                HStack(spacing:12) {
                    Button { session.command("golfSpectate", value: -1) } label: { Image(systemName:"chevron.left").font(.system(size:22,weight:.heavy)).frame(width:52,height:52) }
                        .accessibilityIdentifier("golf-watch-previous")
                    VStack(spacing:2) {
                        Text("WATCHING").font(MapFont.semi(13)).opacity(0.8)
                        Text(watching).font(MapFont.bold(24)).lineLimit(1).minimumScaleFactor(0.6)
                    }.frame(maxWidth:.infinity)
                    Button { session.command("golfSpectate", value: 1) } label: { Image(systemName:"chevron.right").font(.system(size:22,weight:.heavy)).frame(width:52,height:52) }
                        .accessibilityIdentifier("golf-watch-next")
                }.foregroundStyle(skin.cream).buttonStyle(.plain)
            } else if party.together == true {
                Text(party.phase == "result" ? "Your shot" : "Your ball's in the air").font(MapFont.bold(24)).foregroundStyle(skin.cream)
            } else {
            Text(party.phase == "result" ? "Everyone can react" : "\(party.player)’s turn")
                .font(MapFont.bold(24)).foregroundStyle(skin.cream)
            }
            if party.shared {
                Text(party.phase == "result" ? "Choose a player, then an emote." : "React as a guest while \(party.player) takes their shot.").font(MapFont.semi(14)).foregroundStyle(skin.cream)
            }
            if localPlayers.count > 1 {
                Picker("Emote as",selection:Binding(get:{selected?.seat ?? -1},set:{selectedSeat=$0})) {
                    ForEach(localPlayers) { player in Text(player.name).tag(player.seat) }
                }.pickerStyle(.menu).tint(skin.cream).accessibilityIdentifier("golf-emote-player")
            }
            if let selected {
                EquippedEmoteControls(title:selected.name.uppercased(),ids:selected.emotes,
                    enabled:selected.canEmote && !session.paused,notice:selected.canEmote ? "Pick an emote" : "Watch the shot · react after it lands",identifier:"golf-party-emote") { slot in
                        session.command("golfEmote",value:Double(slot),value2:Double(selected.seat))
                    }
            }
        }.accessibilityIdentifier("golf-party-controls")
    }
}
