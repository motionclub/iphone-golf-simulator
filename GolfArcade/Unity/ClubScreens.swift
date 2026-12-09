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

/// Settings › Guide: one card of a topic at a time. 12-03 (Adnan: the cards must "fit the screen properly" and "look like it
/// belongs"): built like the permission and lesson cards (gold-ringed icon, italic title, one navy panel of numbered steps, brand
/// pills), the steps shrink to fit the screen before they ever scroll, and the buttons are only Previous and Next (Done on the last
/// card). The phone's own top bar carries Back; on the TV, Back sits at the left of the same row the remote moves along.
struct IslandGuideScreen: View {
    let menu: TennisMenu
    let compact: Bool
    let golf: Bool
    var body: some View {
        // 12-04: How to Play Golf is the full-screen lesson set Adnan approved (GolfGuideLessons.swift).
        if !golf && menu.guideDeck == .golf { GolfGuideScreen(menu: menu, compact: compact) } else { deck }
    }

    @ViewBuilder private var deck: some View {
        let cards = golf ? GolfLesson.cards : menu.guideDeck.cards
        let index = min(golf ? menu.lessonCard : menu.howToPage, cards.count - 1)
        let card = cards[index], last = index == cards.count - 1
        // (the last card's primary is Done, i.e. back; the golf lesson's is Practice)
        let primaryID = golf ? "nextCard" : last ? "back" : "nextPage"
        let primaryTitle = golf && last ? "Practice" : last ? "Done" : "Next"
        IslandShell(title: golf ? "Golf Lesson" : menu.guideDeck.title, compact: compact) {
            if compact {
                VStack(spacing: 16) {
                    GuideProgress(count: cards.count, index: index)
                    ViewThatFits(in: .vertical) {
                        phoneCard(card, index: index, count: cards.count, scale: 1)
                        phoneCard(card, index: index, count: cards.count, scale: 0.9)
                        phoneCard(card, index: index, count: cards.count, scale: 0.8)
                        phoneCard(card, index: index, count: cards.count, scale: 0.72)
                        // (a small phone with the longest cards: it scrolls, and the fade says there is more)
                        ScrollView { phoneCard(card, index: index, count: cards.count, scale: 0.72).padding(.bottom, 28) }.scrollIndicators(.hidden)
                            .mask(GuideFade())
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                    HStack(spacing: 12) {
                        GuideButton(title: "Previous", focused: menu.isFocused("prev"), identifier: "guide-prev") { menu.tap("prev") }
                            .opacity(index == 0 ? 0.35 : 1).disabled(index == 0)
                        GuideButton(title: primaryTitle, kind: .primary, focused: menu.isFocused(primaryID), identifier: "guide-next") { menu.tap(primaryID) }
                    }
                }
            } else {
                HStack(alignment: .top, spacing: 48) {
                    VStack(alignment: .leading, spacing: 20) {
                        GuideIcon(symbol: card.icon, diameter: 108)
                        Text("\(index + 1) OF \(cards.count)").font(MotionBrand.font(.extraBold, 18)).tracking(1.6).foregroundStyle(MotionBrand.gold)
                        Text(card.title).font(MotionBrand.font(.extraBoldItalic, 50)).foregroundStyle(.white)
                            .lineLimit(3).minimumScaleFactor(0.6).fixedSize(horizontal: false, vertical: true)
                            .shadow(color: MotionBrand.textShadow.opacity(0.5), radius: 0, y: 3)
                        GuideProgress(count: cards.count, index: index).frame(width: 320)
                    }.frame(width: 360, alignment: .leading)
                    VStack(spacing: 24) {
                        ViewThatFits(in: .vertical) {
                            GuideSteps(steps: card.steps, size: 25)
                            GuideSteps(steps: card.steps, size: 22)
                            GuideSteps(steps: card.steps, size: 19)
                            GuideSteps(steps: card.steps, size: 17)
                            ScrollView { GuideSteps(steps: card.steps, size: 17).padding(.bottom, 28) }.scrollIndicators(.hidden).mask(GuideFade())
                        }
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                        HStack(spacing: 18) {
                            if !golf && !last {
                                GuideButton(title: "Back", kind: .ghost, focused: menu.isFocused("back"), identifier: "guide-back") { menu.tap("back") }
                            }
                            Spacer(minLength: 0)
                            GuideButton(title: "Previous", focused: menu.isFocused("prev"), identifier: "guide-prev") { menu.tap("prev") }
                                .frame(width: 250).opacity(index == 0 ? 0.35 : 1).disabled(index == 0)
                            GuideButton(title: primaryTitle, kind: .primary, focused: menu.isFocused(primaryID), identifier: "guide-next") { menu.tap(primaryID) }
                                .frame(width: 270)
                        }
                    }
                }
            }
        }
        .accessibilityIdentifier("guide-card-\(card.id)")
    }

    private func phoneCard(_ card: HowToCard, index: Int, count: Int, scale s: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: 16 * s) {
            HStack(alignment: .center, spacing: 14) {
                GuideIcon(symbol: card.icon, diameter: 60 * s)
                VStack(alignment: .leading, spacing: 3) {
                    Text("\(index + 1) OF \(count)").font(MotionBrand.font(.extraBold, 13)).tracking(1.3).foregroundStyle(MotionBrand.gold)
                    Text(card.title).font(MotionBrand.font(.extraBoldItalic, 28 * s)).foregroundStyle(.white)
                        .lineLimit(2).minimumScaleFactor(0.75).fixedSize(horizontal: false, vertical: true)
                }
            }
            GuideSteps(steps: card.steps, size: 17 * s)
        }
    }
}

/// The bottom of a scrolling card fades out, so more below is plain to see.
private struct GuideFade: View {
    var body: some View {
        LinearGradient(stops: [.init(color: .black, location: 0), .init(color: .black, location: 0.88), .init(color: .clear, location: 1)], startPoint: .top, endPoint: .bottom)
    }
}

/// The topic's cards as a row of segments, filled up to the one shown.
private struct GuideProgress: View {
    let count: Int
    let index: Int
    var body: some View {
        HStack(spacing: 6) {
            ForEach(0..<count, id: \.self) { i in
                Capsule().fill(i <= index ? MotionBrand.gold : .white.opacity(0.22)).frame(height: 6)
            }
        }.accessibilityElement().accessibilityLabel("Card \(index + 1) of \(count)")
    }
}

/// The card's symbol in the gold ring the permission and lesson cards use.
private struct GuideIcon: View {
    let symbol: String
    let diameter: CGFloat
    var body: some View {
        Image(systemName: symbol).font(.system(size: diameter * 0.44, weight: .bold)).foregroundStyle(MotionBrand.gold)
            .frame(width: diameter, height: diameter)
            .background(MotionBrand.navyInk.opacity(0.55), in: Circle())
            .overlay(Circle().strokeBorder(MotionBrand.gold, lineWidth: 2.5))
            .accessibilityHidden(true)
    }
}

/// The numbered steps in one navy panel, as on the permission card; `size` is the step text's point size.
private struct GuideSteps: View {
    let steps: [String]
    let size: CGFloat
    var body: some View {
        VStack(alignment: .leading, spacing: size * 0.8) {
            ForEach(Array(steps.enumerated()), id: \.offset) { i, line in
                HStack(alignment: .top, spacing: 12) {
                    Text("\(i + 1)").font(MotionBrand.font(.extraBold, size * 0.85)).foregroundStyle(MotionBrand.navyInk)
                        .frame(width: size * 1.6, height: size * 1.6).background(MotionBrand.gold, in: Circle())
                    Text(line).font(MotionBrand.font(.medium, size)).foregroundStyle(.white)
                        .lineSpacing(size * 0.12).fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading).padding(.top, size * 0.18)
                }
            }
        }
        .padding(size * 0.95).frame(maxWidth: .infinity, alignment: .leading)
        .background(MotionBrand.navyInk.opacity(0.55), in: RoundedRectangle(cornerRadius: 20, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 20, style: .continuous).strokeBorder(.white.opacity(0.25), lineWidth: 1.5))
    }
}

/// A brand pill (MotionButtonStyle) that also shows the TV remote's focus.
private struct GuideButton: View {
    let title: String
    var kind: MotionButtonStyle.Kind = .secondary
    var focused = false
    var identifier = ""
    let action: () -> Void
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    var body: some View {
        Button(action: action) { Text(title).lineLimit(1).minimumScaleFactor(0.7).padding(.horizontal, kind == .ghost ? 6 : 16) }
            .buttonStyle(MotionButtonStyle(kind: kind))
            .overlay(Capsule().strokeBorder(MotionBrand.glow, lineWidth: 4).padding(-6).opacity(focused ? 1 : 0))
            .scaleEffect(focused && !reduceMotion ? 1.04 : 1)
            .animation(reduceMotion ? nil : .easeOut(duration: 0.15), value: focused)
            .accessibilityLabel(title).accessibilityIdentifier(identifier)
            .accessibilityAddTraits(focused ? .isSelected : [])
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

/// The pause screen on the TV (and, unreachable in practice, the phone's own menu with no TV). 11-30: the TV only says what is going on
/// (its buttons could never be pressed during a match, and named things differently from the phone's menu); the phone in the player's
/// hand has Resume and Leave match.
struct IslandPauseScreen: View {
    var compact: Bool
    var dismiss: () -> Void = {}
    @State private var confirmingLeave = false
    private var session: SportsSession { .shared }
    private var service: MultiplayerService { HubSession.shared.partyService }
    /// Who has it paused, as the TV says it: this phone's player, or a friend's name in a match.
    private var line: String {
        let others = service.pausedByOthers
        if session.multiplayerMatchID != nil, !others.isEmpty, !session.paused { return "Paused by \(ListFormatter.localizedString(byJoining: others))" }
        return session.multiplayerMatchID != nil ? "Paused by \(MapSkin.playerName(session))" : "Game paused"
    }
    var body: some View {
        IslandShell(title: "Paused", compact: compact) {
            if compact {
                PauseMenuActions(session: SportsSession.shared, dismiss: dismiss, confirmingLeave: $confirmingLeave)
            } else {
                VStack(alignment: .leading, spacing: 22) {
                    Text(line).font(MotionBrand.font(.extraBoldItalic, 56)).foregroundStyle(IslandUI.ink).lineLimit(2).minimumScaleFactor(0.6)
                    HStack(spacing: 18) {
                        Image(systemName: "iphone").font(.system(size: 44, weight: .bold)).foregroundStyle(IslandUI.lime)
                        Text(session.multiplayerMatchID != nil ? "Anyone can resume from their phone: Resume, or Leave match."
                                                               : "On your phone: Resume, or Leave match.")
                            .font(IslandUI.font(30, bold: true)).foregroundStyle(IslandUI.ink).fixedSize(horizontal: false, vertical: true)
                    }
                    .padding(28).frame(maxWidth: 900, alignment: .leading)
                    .background(IslandUI.card.opacity(0.94), in: RoundedRectangle(cornerRadius: 26))
                    Spacer(minLength: 0)
                }
                .accessibilityIdentifier("tv-pause-screen")
            }
        }
    }
}

/// The one pause menu on the phone, every sport (2026-11-16, Adnan: "make a standard pause menu … match all of them to be similar to
/// golf"): resume, sound and haptics (and tennis's own setup checks), voice, chat and
/// recording; feedback; leave the game or the party, each asked once.
/// 11-28 PartyHoldBanner ("X paused the game", not tappable) became MatchPausedByOverlay (MatchPause.swift, 11-30): the same news on
/// every sport, with Resume for everyone and Leave match.
struct GamePauseMenu: View {
    @Bindable var session: SportsSession
    /// Closes an options sheet opened while already paused (tennis's gear); Resume also ends the pause.
    var dismiss: () -> Void = {}
    var service: MultiplayerService = HubSession.shared.partyService
    @State var confirmingLeave = false
    @State private var leavingParty = false
    private var hub: HubSession { .shared }
    private var canResume: Bool { session.hasPlayScreen || session.multiplayerControllerOnly || session.phonePlay || session.castScreen }
    var body: some View {
        IslandShell(title: "Paused", compact: true) {
            Form {
                // 11-30: RESUME and LEAVE MATCH first, big, the same on every phone (MatchPause.swift); settings below
                Section {
                    PauseMenuActions(session: session, canResume: canResume, dismiss: dismiss, confirmingLeave: $confirmingLeave, service: service)
                    if !canResume && !confirmingLeave {
                        // the TV went away: the sheet, and the game resumes on its own once the TV is back
                        PauseBigButton(title: "Connect TV", icon: "tv", style: .quiet, identifier: "pause-connect-tv") {
                            session.menuPauseVisible = false; dismiss()
                            TVConnect.shared.present(title: "Reconnect your TV", sport: Sport(rawValue: session.sport),
                                                     onConnected: { session.readyToPlay() }, onCancel: { session.menuPauseVisible = true })
                        }
                    }
                }
                .listRowBackground(Color.clear)
                .listRowInsets(EdgeInsets(top: 4, leading: 0, bottom: 4, trailing: 0))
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
                if session.sport == "golf" && session.phonePlay {
                    Section {
                        Toggle("Putt distance", isOn: $session.golfShotDistance).accessibilityIdentifier("pause-golf-shot-distance")
                    } header: { Text("Golf") } footer: {
                        Text("Show how far each putt is, and how far it will roll as you pull back, big over the game.")
                    }
                }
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
                    // leaving the party is a bigger step than leaving the match: down here, asked once
                    if hub.inParty { Button("Leave party", role: .destructive) { leavingParty = true }.accessibilityIdentifier("controller-leave-party") }
                }
                .listRowBackground(IslandUI.paper)
            }
            .scrollContentBackground(.hidden)
            .contentMargins(.horizontal, 0, for: .scrollContent)
            .contentMargins(.top, 0, for: .scrollContent)
            .font(IslandUI.font(17))
            .confirmationDialog("Leave the party?", isPresented: $leavingParty, titleVisibility: .visible) {
                Button("Leave party", role: .destructive) { leavingParty = false; dismiss(); session.menuPauseVisible = false; hub.leaveParty() }
                Button("Keep playing", role: .cancel) { leavingParty = false }
            } message: { Text(hub.leavePartyLine) }
        }
        .interactiveDismissDisabled().presentationDetents([.large])
        .presentationBackground(IslandUI.dark).tint(IslandUI.lime)
        .environment(\.colorScheme, .dark).foregroundStyle(IslandUI.ink)
        .accessibilityIdentifier("game-pause-menu")
    }
}
