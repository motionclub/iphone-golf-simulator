import SwiftUI

// Every menu screen on the Motion Club system (ClubDesign.swift). Each area has its own
// painted scene; all share the header, cards, focus, entrances and hint bar. TV layouts are for
// the 1280×720 canvas (fitted to 16:10 Macs); `compact` is the phone held upright.

extension TennisMenu {
    var player: Player? {
        let s = SportsSession.shared
        return s.players.indices.contains(s.playerIndex) ? s.players[s.playerIndex] : nil
    }
}

// MARK: - Title


// MARK: - Home


// MARK: - Game select


// MARK: - Sport hub


// MARK: - Adventure ladder and quick match


// MARK: - Training


// MARK: - Settings


// MARK: - How to play and the golf lesson


// MARK: - Connect a screen


// MARK: - Story and results


// MARK: - Simple Island screen family
struct IslandTitleScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View {
        GeometryReader { g in
            ZStack {
                IslandBackdrop(intro: true)
                IslandWordmark(size: compact ? 44 : 78)
                    .position(x: g.size.width * (compact ? 0.5 : 0.45), y: g.size.height * 0.22)
                IslandPlayer(player: menu.player ?? Player(name: "Player 1", colorIndex: 0))
                    .frame(width: g.size.width * (compact ? 0.95 : 0.42), height: g.size.height * 0.72)
                    .position(x: g.size.width * (compact ? 0.5 : 0.76), y: g.size.height * 0.60)
                IslandAction(title: "Play", focused: menu.isFocused("start"), primary: true, tint: .white, compact: compact, identifier: "intro-play") { menu.tap("start") }
                    .frame(width: compact ? 200 : 240)
                    .position(x: g.size.width * (compact ? 0.5 : 0.45), y: g.size.height * 0.89)
            }
        }.preferredColorScheme(.dark)
    }
}

struct IslandHomeScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View { MotionClubHome(menu: menu, compact: compact) }
}

/// Preview changes as soon as the controller or pointer focuses a sport.
struct IslandSportsScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View {
        IslandShell(title: "Select a sport", compact: compact) {
            VStack(spacing: compact ? 14 : 24) {
                GameplayPreview(sport: menu.previewSport, venue: menu.previewSport == .golf ? "cliffside" : "skyscraper")
                    .aspectRatio(16 / 9, contentMode: .fit).clipShape(RoundedRectangle(cornerRadius: 20))
                    .accessibilityIdentifier("sport-preview-\(menu.previewSport.rawValue)")
                HStack(spacing: 16) {
                    ForEach(Sport.allCases.filter(\.playable), id: \.self) { sport in
                        IslandAction(title: sport.title.capitalized, focused: menu.isFocused("sport-\(sport.rawValue)"), primary: menu.isFocused("sport-\(sport.rawValue)"), compact: compact, identifier: "select-\(sport.rawValue)") { menu.tap("sport-\(sport.rawValue)") }
                            .onHover { if $0 { menu.focus("sport-\(sport.rawValue)") } }
                    }
                }
                Spacer(minLength: 0)
                IslandAction(title: "Back", focused: menu.isFocused("back"), compact: compact) { menu.tap("back") }.frame(maxWidth: compact ? .infinity : 170)
            }
        }
    }
}

/// Bundled captures of actual play. Venue-specific stills remain visible if a clip is unavailable.
struct GameplayPreview: View {
    let sport: Sport
    let venue: String
    @Environment(\.scenePhase) private var scenePhase
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    private var art: String { sport == .golf ? "map-golf-\(venue)" : "map-\(venue)" }
    private var clip: String { "gameplay-\(sport.rawValue)-\(venue)" }
    var body: some View {
        GeometryReader { g in
            ZStack(alignment: .bottomLeading) {
                Color.black
                if let poster = UIImage(named: art + ".jpg") {
                    Image(uiImage: poster).resizable().scaledToFit().frame(width: g.size.width, height: g.size.height)
                }
                if let url = Bundle.main.url(forResource: clip, withExtension: "mp4") {
                    LoopingPlayer(url: url, playing: scenePhase == .active && !reduceMotion && !SportsSession.shared.reduceMotion, aspectFit: true).id(clip)
                }
                Text("\(sport.title.capitalized) · Gameplay preview")
                    .font(IslandUI.font(13, bold: true)).foregroundStyle(.white).padding(10)
                    .background(.black.opacity(0.65), in: Capsule()).padding(12)
            }.clipped()
        }.accessibilityLabel("\(sport.title.capitalized) gameplay preview")
    }
}

struct IslandTrainingScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View {
        IslandShell(title: "Training", compact: compact) {
            let layout = compact ? AnyLayout(VStackLayout(spacing: 20)) : AnyLayout(HStackLayout(spacing: 70))
            layout {
                VStack(alignment: .leading, spacing: 24) {
                    Text("Rally practice").font(IslandUI.font(27, bold: true)).foregroundStyle(IslandUI.ink)
                    Text("Practice timing and placement with the coach.").font(IslandUI.font(18)).foregroundStyle(IslandUI.muted)
                    IslandSelector(label: "Pace", value: TennisMenu.trainingLevels[menu.trainingLevel].name, focused: menu.isFocused("level"), compact: compact) { _ = menu.adjust("level", by: $0) }
                    IslandAction(title: "Start Practice", focused: menu.isFocused("start"), primary: true, compact: compact) { menu.tap("start") }
                    IslandAction(title: "Back", focused: menu.isFocused("back"), compact: compact) { menu.tap("back") }
                    Spacer(minLength: 0)
                }.frame(width: compact ? nil : 450)
                IslandPlayer(player: menu.player ?? Player(name: "Player 1", colorIndex: 0)).frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
    }
}

struct IslandGuideScreen: View {
    let menu: TennisMenu
    let compact: Bool
    let golf: Bool
    var body: some View {
        let cards = golf ? GolfLesson.cards : menu.guideDeck.cards
        let index = min(golf ? menu.lessonCard : menu.howToPage, cards.count - 1)
        let card = cards[index]
        IslandShell(title: golf ? "Golf Lesson" : menu.guideDeck.title, compact: compact) {
            VStack(alignment: .leading, spacing: 24) {
                ScrollView {
                    VStack(alignment: .leading, spacing: 20) {
                        Text("\(index + 1) / \(cards.count)").font(IslandUI.font(17)).foregroundStyle(IslandUI.muted)
                        HStack(spacing: 14) {
                            Image(systemName: card.icon).font(.system(size: compact ? 24 : 30, weight: .bold)).foregroundStyle(IslandUI.navy)
                                .frame(width: compact ? 46 : 56, height: compact ? 46 : 56).background(IslandUI.lime, in: Circle()).accessibilityHidden(true)
                            Text(card.title).font(IslandUI.font(compact ? 27 : 34, bold: true)).fixedSize(horizontal: false, vertical: true)
                        }
                        ForEach(Array(card.steps.enumerated()), id: \.offset) { i, text in
                            HStack(alignment: .top, spacing: 16) {
                                Text("\(i + 1)").font(IslandUI.font(20, bold: true)).foregroundStyle(IslandUI.navy).frame(width: 34, height: 34).background(IslandUI.lime, in: Circle())
                                Text(text).font(IslandUI.font(compact ? 18 : 23)).fixedSize(horizontal: false, vertical: true)
                            }
                        }
                    }.foregroundStyle(IslandUI.ink).padding(28).frame(maxWidth: compact ? .infinity : 800, alignment: .leading)
                        .background(IslandUI.card.opacity(0.92), in: RoundedRectangle(cornerRadius: 20))
                }
                HStack {
                    IslandAction(title: "Back", focused: menu.isFocused("back"), compact: compact) { menu.tap("back") }
                    if index > 0 { IslandAction(title: "Previous", focused: menu.isFocused("prev"), compact: compact) { menu.tap("prev") } }
                    let id = golf ? "nextCard" : "nextPage"
                    if index < cards.count - 1 || golf {
                        IslandAction(title: golf && index == cards.count - 1 ? "Practice" : "Next", focused: menu.isFocused(id), primary: true, compact: compact) { menu.tap(id) }
                    }
                }.frame(maxWidth: 780)
            }
        }
    }
}

struct IslandConnectScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View {
        IslandShell(title: "Connect to TV", compact: compact) {
            ScrollView {
                VStack(alignment: .leading, spacing: 24) {
                    ForEach(Array(["Open Screen Mirroring in Control Centre.", "Choose your TV or Mac.", "Use your phone to play."].enumerated()), id: \.offset) { i, text in
                        HStack(spacing: 18) {
                            Text("\(i + 1)").font(IslandUI.font(23, bold: true)).frame(width: 42, height: 42).background(IslandUI.card.opacity(0.85), in: Circle())
                            Text(text).font(IslandUI.font(compact ? 20 : 26, bold: true))
                        }
                    }
                    Text("On a Mac, enable AirPlay Receiver in System Settings → General → AirDrop & Handoff. Use the same Wi-Fi network.")
                        .font(IslandUI.font(17)).frame(maxWidth: 580, alignment: .leading)
                    Text("Waiting for a screen…").font(IslandUI.font(17))
                    Text("A connected screen is required to play. Your phone stays the controller.").font(IslandUI.font(17, bold: true))
                    IslandAction(title: "Back", focused: menu.isFocused("back"), compact: compact) { menu.tap("back") }.frame(maxWidth: compact ? .infinity : 170)
                }.foregroundStyle(IslandUI.ink).padding(24).background(IslandUI.card.opacity(0.84), in: RoundedRectangle(cornerRadius: 20))
            }
        }
    }
}

struct IslandResultsScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var postMatch = false
    var body: some View {
        let won = postMatch ? menu.postMatch?.won ?? false : menu.result?.won ?? false
        let score = postMatch ? menu.postMatch?.score ?? "" : menu.result?.score ?? ""
        IslandShell(title: menu.postMatch?.golf != nil && postMatch ? "Golf · Round results" : "Centre Court · Results", compact: compact) {
            let layout = compact ? AnyLayout(VStackLayout(spacing: 12)) : AnyLayout(HStackLayout(spacing: 40))
            layout {
                VStack(alignment: .leading, spacing: 20) {
                    ZStack(alignment: .bottomTrailing) {
                        // phone: your hero stands in the space under the score, so the screen is not half empty
                        if compact {
                            IslandPlayer(player: menu.player ?? Player(name: "Player 1", colorIndex: 0))
                                .frame(width: 220).frame(maxHeight: .infinity).padding(.top, 96).allowsHitTesting(false)
                        }
                        ScrollView {
                            ClubVictorySummary(won: won, score: score,
                                summary: menu.postMatch.flatMap { $0.score == score && $0.won == won ? $0 : nil }, compact: compact)
                                .padding(compact ? 0 : 20)
                                .background(IslandUI.paper.opacity(compact ? 0 : 0.94), in: RoundedRectangle(cornerRadius: 24))
                        }.scrollBounceBehavior(.basedOnSize)
                    }
                    let ids = postMatch ? menu.postMatchChoices : menu.rows(.results).flatMap { $0 }
                    let buttons = AnyLayout(VStackLayout(spacing: compact ? 8 : 10))
                    buttons {
                        ForEach(Array(ids.enumerated()), id: \.element) { i, id in
                            IslandAction(title: label(id), focused: menu.isFocused(id), primary: i == 0, compact: compact, identifier: id) { menu.tap(id) }
                        }
                    }
                }.frame(maxWidth: compact ? .infinity : 660)
                if !compact {
                    IslandPlayer(player: menu.player ?? Player(name: "Player 1", colorIndex: 0))
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                }
            }
        }.onAppear { if postMatch { menu.finishPostMatchReveal(immediate: true) } }
    }
    private func label(_ id: String) -> String {
        switch id {
        case "pm-next": menu.launch?.mode == .campaign ? "Next Round" : "Play Again"
        case "continue": "Next Round"
        case "pm-replay", "retry": "Rematch"
        case "pm-court", "court": menu.launch?.sport == .golf ? "Change Course" : "Change Court"
        case "restart": "New Tournament"
        default: "Main Menu"
        }
    }
}

struct IslandCourtScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View {
        IslandShell(title: menu.mapSport == .golf ? "Choose a course" : menu.mapSport == .bowling ? "Choose your lanes" : "Choose a court", compact: compact) {
            VStack(alignment: .leading, spacing: 20) {
                if !menu.notice.isEmpty { IslandMenuNotice(menu: menu, compact: compact) }
                ScrollViewReader { proxy in
                ScrollView(compact ? .vertical : .horizontal) {
                    let layout = compact ? AnyLayout(VStackLayout(spacing: 18)) : AnyLayout(HStackLayout(spacing: 24))
                    layout {
                        ForEach(menu.mapChoices) { venue in
                            let id = "map-\(venue.id)"
                            Button { menu.tap(id) } label: {
                                VStack(alignment: .leading, spacing: 14) {
                                    GeometryReader { image in
                                        Image(uiImage: UIImage(named: "\(venue.art).jpg") ?? UIImage(named: "\(venue.art).png") ?? UIImage()).resizable().scaledToFill()
                                            .frame(width: image.size.width, height: image.size.height).clipped()
                                    }.frame(height: compact ? 150 : 265)
                                    Text(venue.title).font(IslandUI.font(24, bold: true)).padding(.horizontal, 18)
                                    Text(venue.detail)
                                        .font(IslandUI.font(16)).padding(.horizontal, 18).padding(.bottom, 18)
                                }.frame(maxWidth: compact ? .infinity : 366).foregroundStyle(IslandUI.ink)
                                    .background(menu.isFocused(id) ? IslandUI.selected : IslandUI.card, in: RoundedRectangle(cornerRadius: 18))
                                    .overlay(RoundedRectangle(cornerRadius: 18).strokeBorder(menu.isFocused(id) ? IslandUI.ring : IslandUI.ink.opacity(0.28), lineWidth: menu.isFocused(id) ? 4 : 1.5))
                                    .clipShape(RoundedRectangle(cornerRadius: 18))
                            }.buttonStyle(.plain).accessibilityLabel("Play at \(venue.title)").accessibilityIdentifier(id).id(id)
                        }
                    }.padding(3)
                }
                .onChange(of: menu.focused) { _, id in
                    if !compact { withAnimation(.easeOut(duration: 0.2)) { proxy.scrollTo(id, anchor: .center) } }
                }
                .onAppear { if !compact { proxy.scrollTo(menu.focused, anchor: .center) } }
                }
                if menu.bowlingExhibition {
                    // the computer bowler: tap to cycle (rookie to pro)
                    let cpu = SportsSession.shared.bowlingOpponent
                    IslandAction(title: "Opponent: \(cpu.name) (avg \(cpu.average))", focused: menu.isFocused("bowl-cpu"), compact: compact) { menu.tap("bowl-cpu") }
                        .frame(maxWidth: 420).accessibilityIdentifier("bowl-cpu")
                }
                IslandAction(title: "Back", focused: menu.isFocused("back"), compact: compact) { menu.tap("back") }.frame(maxWidth: compact ? .infinity : 170)
            }
        }
    }
}

struct IslandStoryScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View {
        IslandShell(title: "Campaign", compact: compact) {
            VStack(alignment: .leading, spacing: 24) {
                if let line = menu.storyLine {
                    Text(TennisStory.name(for: line.speaker)).font(IslandUI.font(26, bold: true))
                    Text(line.text).font(IslandUI.font(compact ? 22 : 30)).fixedSize(horizontal: false, vertical: true)
                        .padding(28).frame(maxWidth: 760, alignment: .leading)
                        .background(IslandUI.card.opacity(0.94), in: RoundedRectangle(cornerRadius: 20))
                }
                Spacer()
                HStack {
                    IslandAction(title: "Continue", focused: menu.isFocused("next"), primary: true, compact: compact) { menu.advanceStory() }.frame(maxWidth: 320)
                    IslandAction(title: "Skip", focused: menu.isFocused("skip"), compact: compact) { menu.tap("skip") }.frame(maxWidth: 180)
                }
            }.foregroundStyle(IslandUI.ink)
        }
    }
}

struct IslandPauseScreen: View {
    var compact: Bool
    var dismiss: () -> Void = {}
    @State private var options = false
    private enum Leaving { case game, party }
    @State private var leaving: Leaving?
    @State private var partySettings = false
    private var session: SportsSession { .shared }
    private var hub: HubSession { .shared }
    private var online: Bool { session.multiplayerMatchID != nil }
    var body: some View {
        IslandShell(title: "Paused", compact: compact) {
            VStack(alignment: .leading, spacing: 16) {
                VStack(alignment: .leading, spacing: 12) {
                    IslandAction(title: "Resume game", primary: true, compact: compact) { session.readyToPlay(); dismiss() }
                    IslandAction(title: "Settings", compact: compact) { options.toggle() }
                    IslandAction(title: PartyChat.enabled ? "Voice, chat & recording" : "Sound & diagnostics", compact: compact) { partySettings = true }
                    if options {
                        ScrollView {
                            VStack(alignment: .leading, spacing: 12) {
                                Toggle("Sound", isOn: Binding(get:{session.sound},set:{session.sound=$0}))
                                if session.sport == "tennis" {
                                    Divider()
                                    Text("Recording").font(.headline)
                                    PointRecordingSettings(session: session)
                                    Divider()
                                }
                                Button("Point at the TV again") { session.menuPauseVisible = false; SportsDisplays.shared.external?.isHidden = true; session.beginAxisCapture(); dismiss() }
                                if session.sport == "tennis" {
                                    Button("Recenter racket") { session.recalibrateAiming(); dismiss() }
                                        .disabled(!session.motion.axisLocked || session.checkingTiming || session.measuringDelay)
                                }
                                Button("Flip left / right") { session.flipSteering() }

                            }.font(IslandUI.font(18)).islandMenuPanel()
                        }
                    }
                    if let leaving {
                        VStack(alignment: .leading, spacing: 10) {
                            Text(leaving == .party ? "Leave the party?" : online ? "Leave this game?" : "Leave this match?").font(IslandUI.font(20, bold: true))
                            Text(leaving == .party ? hub.leavePartyLine : online ? hub.leaveGameLine : "Your score in this match will be lost.")
                                .font(IslandUI.font(15)).foregroundStyle(IslandUI.muted)
                            HStack(spacing: 10) {
                                IslandAction(title: "Keep playing", primary: true, compact: compact) { self.leaving = nil }
                                IslandAction(title: leaving == .party ? "Leave party" : online ? "Leave game" : "Leave", compact: compact) {
                                    // Online: Leave game keeps the party (only the game is left); Leave party leaves both. finishMatch(.menu)
                                    // only ends this phone's session: the opponent's match froze behind a phone that was gone.
                                    if leaving == .party { hub.leaveParty() }
                                    else if online { hub.leaveOnlineMatch() }
                                    else { TennisMenu.shared.finishMatch(.menu) }
                                    self.leaving = nil; dismiss()
                                }
                            }
                        }.islandMenuPanel()
                    } else if online {
                        IslandAction(title: "Leave game", compact: compact) { leaving = .game }
                        if hub.inParty { IslandAction(title: "Leave party", compact: compact) { leaving = .party } }
                    } else {
                        IslandAction(title: "Main Menu", compact: compact) { leaving = .game }
                    }
                }
                .islandMenuPanel(padding: compact ? 14 : 20)
                Spacer(minLength: 0)
                if !compact { Text("Use your phone to continue.").font(IslandUI.font(17)) }
            }.foregroundStyle(IslandUI.ink).frame(maxWidth: compact ? .infinity : 485, alignment: .leading)
        }
        .sheet(isPresented: $partySettings) { PartySettingsView(dismiss: { partySettings = false }).presentationDetents([.large]) }
    }
}

/// The one pause menu on the phone, every sport (2026-11-16, Adnan: "make a standard pause menu … match all of them to be similar to
/// golf"): resume, sound and haptics (and tennis's own setup checks), voice, chat and
/// recording; feedback; leave the game or the party, each asked once.
/// 11-28: a Local Play golf or bowling game someone else paused: who, over the controller, until they are back.
struct PartyHoldBanner: View {
    var session: SportsSession
    var body: some View {
        if !session.partyHoldText.isEmpty && !session.menuPauseVisible {
            Label(session.partyHoldText, systemImage: "pause.circle.fill")
                .font(.headline).foregroundStyle(.white)
                .padding(.horizontal, 16).padding(.vertical, 10)
                .background(.black.opacity(0.72), in: Capsule())
                .padding(.top, 12)
                .accessibilityIdentifier("party-hold")
                .allowsHitTesting(false)
        }
    }
}

struct GamePauseMenu: View {
    @Bindable var session: SportsSession
    /// Closes an options sheet opened while already paused (tennis's gear); Resume also ends the pause.
    var dismiss: () -> Void = {}
    private enum Leaving { case game, party }
    @State private var leaving: Leaving?
    private var hub: HubSession { .shared }
    private var online: Bool { session.multiplayerMatchID != nil }
    private var canResume: Bool { session.displayConnected || session.multiplayerControllerOnly || session.phonePlay || session.castScreen }
    var body: some View {
        IslandShell(title: "Paused", compact: true) {
            Form {
                Section {
                    IslandAction(title: "Resume game", primary: true, compact: true, identifier: "pause-resume") {
                        session.readyToPlay(); dismiss()
                    }.disabled(!canResume).opacity(canResume ? 1 : 0.55)
                    if !canResume {
                        // the TV went away: the sheet, and the game resumes on its own once the TV is back
                        Button("Connect TV") {
                            session.menuPauseVisible = false; dismiss()
                            TVConnect.shared.present(title: "Reconnect your TV", sport: Sport(rawValue: session.sport),
                                                     onConnected: { session.readyToPlay() }, onCancel: { session.menuPauseVisible = true })
                        }.accessibilityIdentifier("pause-connect-tv")
                    }
                }
                .listRowBackground(Color.clear)
                .listRowInsets(EdgeInsets())
                Section {
                    Toggle("Sound", isOn: $session.sound)
                        .onChange(of: session.sound) { _, enabled in session.command("sound", value: enabled ? 1 : 0) }
                    Toggle("Haptics", isOn: $session.haptics)
                        .onChange(of: session.haptics) { _, enabled in session.command("haptics", value: enabled ? 1 : 0) }
                } header: { Text("Settings") } footer: {
                    // (an iPhone set not to vibrate in silent mode drops every swing tap)
                    Text("Turn your ringer on to feel your swing power and every hit.")
                }
                .listRowBackground(IslandUI.paper)
                if session.sport == "tennis" {
                    Section("Tennis") {
                        Button("Point at the TV again") { session.menuPauseVisible = false; SportsDisplays.shared.external?.isHidden = true; session.beginAxisCapture(); dismiss() }
                        Button("Recenter racket") { session.recalibrateAiming(); dismiss() }
                            .disabled(!session.motion.axisLocked || session.checkingTiming || session.measuringDelay)
                        Button("Flip left / right") { session.flipSteering() }

                        PointRecordingSettings(session: session)
                    }
                    .listRowBackground(IslandUI.paper)
                }
                PartySettingsSections()
                    .listRowBackground(IslandUI.paper)
                if PartyChat.enabled { Section("Party") {
                    Button { PartyChat.shared.stripOpen = true } label: { Label("Party chat", systemImage: "bubble.left.and.bubble.right.fill") }
                }.listRowBackground(IslandUI.paper) }
                Section {
                    Button("Send feedback") { BetaFeedback.open() }
                    Button("Leave game", role: .destructive) { leaving = .game }.accessibilityIdentifier("controller-exit")
                    if hub.inParty { Button("Leave party", role: .destructive) { leaving = .party }.accessibilityIdentifier("controller-leave-party") }
                }
                .listRowBackground(IslandUI.paper)
            }
            .scrollContentBackground(.hidden)
            .contentMargins(.horizontal, 0, for: .scrollContent)
            .contentMargins(.top, 0, for: .scrollContent)
            .font(IslandUI.font(17))
            .confirmationDialog(leaving == .party ? "Leave the party?" : "Leave this game?", isPresented: Binding(get: { leaving != nil }, set: { if !$0 { leaving = nil } }), titleVisibility: .visible) {
                if leaving == .party { Button("Leave party", role: .destructive) { leaving = nil; dismiss(); hub.leaveParty() } }
                else { Button("Leave game", role: .destructive) { leaving = nil; dismiss(); leaveGame() } }
                Button("Keep playing", role: .cancel) { leaving = nil }
            } message: { Text(leaving == .party ? hub.leavePartyLine : online ? hub.leaveGameLine : "Your score in this game will be lost.") }
        }
        .interactiveDismissDisabled().presentationDetents([.large])
        .presentationBackground(IslandUI.dark).tint(IslandUI.lime)
        .environment(\.colorScheme, .dark).foregroundStyle(IslandUI.ink)
        .accessibilityIdentifier("game-pause-menu")
    }
    /// Each sport leaves its game the way it always has (tennis's match ends through the menu; online, only the game is left).
    private func leaveGame() {
        if session.sport == "tennis" { if online { hub.leaveOnlineMatch() } else { TennisMenu.shared.finishMatch(.menu) } }
        else { session.exitGame() }
    }
}
