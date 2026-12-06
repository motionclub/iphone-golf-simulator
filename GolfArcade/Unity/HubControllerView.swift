import SwiftUI

// The menu's shared phone and TV pieces: the boot loading screen (HubLoadingScreen, LoadingShots) and the panels MenuControllerView and
// SportsHome show over the menu (a station's screen, the party's game, the online and nearby benches, match over, failed).
// (The walk-around Plaza's controller, HubControllerView with its stick, A / B and ☰ menu, was removed 2026-11-15.)

/// The TV while the game starts and the Plaza boots: the wordmark over a full-screen moment of play, the sport and venue under it,
/// and LOADING… with the bar. LOADING ACTION (Adnan 2026-11-13: "full screen action ... cycle completely random shots, not just the
/// same few"; the "Swing your phone. Play on your TV." line removed): a new shot every 3 s from LoadingShots, shuffled each boot. The
/// bar is HubSession.pace (steady, on Core Animation, so the cold Unity start cannot freeze it); at 100 % it holds a moment and fades
/// into the arrival fly-in. Drawn on the 1280×720 TV canvas (the phone with no TV shows it scaled to its screen, MenuTouchPad).
struct HubLoadingScreen: View {
    let hub: HubSession
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var reel = LoadingShots.Reel()
    /// The screen it fills: the TV's 1280×720 canvas, or an upright phone's own screen (POLISH 11-24: the 16:9 card used to sit in the
    /// middle of an upright phone between two empty navy bands).
    var upright: CGSize? = nil
    private var failed: Bool { hub.phase == .failed }
    var body: some View {
        Group { if let upright { phone(upright) } else { tv } }
        .accessibilityIdentifier("hub-loading")
        .task {
            // a new shot every 3 s (Reduce Motion: the one random still)
            reel.remember()
            guard !reduceMotion, LoadingShots.pinned == nil else { return }
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(LoadingShots.seconds))
                if Task.isCancelled { break }
                withAnimation(.easeInOut(duration: 0.7)) { reel.advance() }
            }
        }
    }

    private func status(_ size: CGFloat) -> some View {
        Text(failed ? "The Plaza didn't open · tap Try again on your phone" : "LOADING…")
            .font(MSLoadingFont.display(failed ? size * 0.86 : size)).foregroundStyle(.white)
            .shadow(color: MSBrand.textShadow.opacity(0.55), radius: 3, y: 1)
            .accessibilityLabel(failed ? "The Plaza didn't open" : hub.loadStage).accessibilityIdentifier("hub-loading-stage")
    }

    /// Upright phone: the picture blurred to the screen's edges behind, the whole picture sharp across the middle, the wordmark above it
    /// and the bar below it, all inside the safe area.
    private func phone(_ size: CGSize) -> some View {
        let shot = reel.current
        let cardH = size.width * 9 / 16
        let scale = size.width / 1280
        return ZStack {
            MSBrand.backdrop(spotlight: UnitPoint(x: 0.5, y: 0.45), radius: size.height * 0.7)
            ZStack { LoadingShotImage(shot: shot, settle: false, size: size).id(reel.step).transition(.opacity) }
                .frame(width: size.width, height: size.height).blur(radius: 28).opacity(0.55).clipped()
            LinearGradient(colors: [LoadingShots.ink.opacity(0.55), LoadingShots.ink.opacity(0.2), LoadingShots.ink.opacity(0.85)], startPoint: .top, endPoint: .bottom)
            VStack(spacing: 0) {
                Spacer(minLength: 0)
                VStack(spacing: 14) {
                    MSWordmark(size: min(60, size.width * 0.15))
                    if !shot.label.isEmpty {
                        Text(shot.label).font(MSLoadingFont.display(18)).tracking(3).foregroundStyle(MSBrand.goldWordmark)
                            .shadow(color: MSBrand.textShadow.opacity(0.8), radius: 4, y: 1)
                            .id(reel.step).transition(.opacity).accessibilityIdentifier("hub-loading-shot")
                    }
                }
                .padding(.bottom, 28)
                ZStack { LoadingShotImage(shot: shot, settle: !reduceMotion).id(reel.step).transition(.opacity) }
                    .frame(width: 1280, height: 720).scaleEffect(scale).frame(width: size.width, height: cardH).clipped()
                    .mask(LinearGradient(stops: [.init(color: .clear, location: 0), .init(color: .black, location: 0.1),
                                                 .init(color: .black, location: 0.9), .init(color: .clear, location: 1)], startPoint: .top, endPoint: .bottom))
                ShopNewsBadge(scale: 0.82).padding(.horizontal, 28).padding(.top, 18)   // ITEM SHOP 12-03
                Spacer(minLength: 0)
                VStack(spacing: 10) {
                    HStack(alignment: .center) {
                        status(20).lineLimit(2).minimumScaleFactor(0.7)
                        Spacer()
                        if !failed { MSLoadingPercent(pace: hub.pace, font: MSLoadingFont.uiDisplay(20), color: UIColor(MSBrand.gold)).fixedSize() }
                    }
                    MSLoadingBar(pace: hub.pace, fill: MSBrand.gold, height: 16)
                }
                .padding(.horizontal, 28).padding(.bottom, 64)
            }
            .padding(.top, 60)
        }
        .frame(width: size.width, height: size.height)
        .clipped()
    }

    private var tv: some View {
        let shot = reel.current
        return ZStack(alignment: .topLeading) {
            MSBrand.backdrop(spotlight: UnitPoint(x: 0.3, y: 0.47), radius: 820)
            ZStack { LoadingShotImage(shot: shot, settle: !reduceMotion).id(reel.step).transition(.opacity) }
                .frame(width: 1280, height: 720).clipped()
            // a navy shade from the left and the bottom: the wordmark and the bar read on any picture
            LinearGradient(stops: [.init(color: LoadingShots.ink.opacity(0.92), location: 0), .init(color: LoadingShots.ink.opacity(0.62), location: 0.34),
                                   .init(color: LoadingShots.ink.opacity(0), location: 0.62)], startPoint: .leading, endPoint: .trailing)
            LinearGradient(stops: [.init(color: LoadingShots.ink.opacity(0.9), location: 0), .init(color: LoadingShots.ink.opacity(0), location: 0.38)],
                           startPoint: .bottom, endPoint: .top)
            VStack(alignment: .leading, spacing: 34) {
                MSWordmark(size: 96)
                Text(shot.label).font(MSLoadingFont.display(24)).tracking(3).foregroundStyle(MSBrand.goldWordmark)
                    .shadow(color: MSBrand.textShadow.opacity(0.8), radius: 4, y: 1).padding(.leading, 8)
                    .id(reel.step).transition(.opacity)
                    .accessibilityIdentifier("hub-loading-shot")
            }
            .frame(width: 520, alignment: .leading)
            .position(x: 128 + 255, y: 318)
            // ITEM SHOP 12-03: under the wordmark, above the bar
            ShopNewsBadge().frame(width: 500).position(x: 128 + 250, y: 486)
            VStack(spacing: 12) {
                HStack(alignment: .center) {
                    status(28)
                    Spacer()
                    if !failed { MSLoadingPercent(pace: hub.pace, font: MSLoadingFont.uiDisplay(28), color: UIColor(MSBrand.gold)) }
                }
                MSLoadingBar(pace: hub.pace, fill: MSBrand.gold, height: 22)
            }
            .frame(width: 1024).position(x: 640, y: 622)
        }
        .frame(width: 1280, height: 720)
        .clipped()
        .ignoresSafeArea()
    }
}

/// The boot screen's pictures: only the 25 painted UI-overhaul loading pictures (GolfArcade/Unity/MapSkins/load-*.jpg); the 11-13 trailer
/// and in-game frames (Assets.xcassets/LoadingShots) were removed on 2026-11-16. `anchor` is which part of a picture wider than 16:9 shows
/// (0 its left edge, 1 its right).
struct LoadingShot: Equatable { let asset: String; let label: String; let anchor: CGFloat }
enum LoadingShots {
    static let seconds = 3.0
    static let ink = Color(hex: "06123F")
    /// UI OVERHAUL 11-15 (02 Loading art): the 25 painted loading pictures of our players on our maps replace the trailer frames.
    /// Map names stand alone (no sport labels); the boxing and baseball pictures have no map of ours, so they carry no label.
    static let pool: [LoadingShot] = [
        ("golf-cliffside-male", "CLIFFSIDE"), ("golf-cliffside-female", "CLIFFSIDE"), ("golf-magma-male", "MAGMA OPEN"),
        ("golf-magma-female", "MAGMA OPEN"), ("golf-wildisles-male", "WILD ISLES"),
        ("tennis-rooftop-serve", "SKY TOWER"), ("tennis-rooftop-stretch", "SKY TOWER"), ("tennis-resort-forehand", "TROPICAL RESORT"),
        ("tennis-resort-volley", "TROPICAL RESORT"), ("tennis-volcano-backhand", "MAGMA CRATER"),
        ("bowling-rooftop", "ROOFTOP LANES"), ("bowling-beachcourt", "BEACH COURT"), ("bowling-crater", "CRATER LANES"),
        ("boxing-beachside-exchange", ""), ("boxing-ringside-slip", ""), ("boxing-corner-reset", ""), ("boxing-center-footwork", ""),
        ("boxing-final-bell", ""), ("baseball-infield-grounder", ""), ("baseball-plate-catch", ""), ("baseball-seaside-pitch", ""),
        ("baseball-warning-track", ""), ("baseball-first-base-lead", ""),
    ].map { LoadingShot(asset: "load-\($0.0).jpg", label: $0.1, anchor: 0.5) }
    /// Snapshots: show this shot and hold it.
    nonisolated(unsafe) static var pinned: Int?
    static let lastKey = "loading.lastShot"

    /// Every shot once in a random order, then a fresh shuffle; never the same shot twice in a row, and a boot never opens on the
    /// shot the last one ended on.
    struct Reel {
        private(set) var order: [Int]
        private(set) var at = 0
        /// Counts every change (the views key their fade on it).
        private(set) var step = 0
        init(last: Int? = UserDefaults.standard.object(forKey: LoadingShots.lastKey) as? Int, count: Int = LoadingShots.pool.count) {
            order = Reel.shuffle(count, avoiding: last)
            if let p = LoadingShots.pinned, p < count { order = [p] }
        }
        /// The shot on screen, so the next boot does not open on it (SwiftUI re-runs a @State's initial value, so not in init).
        func remember() { UserDefaults.standard.set(index, forKey: LoadingShots.lastKey) }
        var index: Int { order[at] }
        var current: LoadingShot { LoadingShots.pool[min(index, LoadingShots.pool.count - 1)] }
        mutating func advance() {
            if at + 1 < order.count { at += 1 } else { order = Reel.shuffle(order.count, avoiding: order[at]); at = 0 }
            step += 1
            remember()
        }
        static func shuffle(_ count: Int, avoiding last: Int?) -> [Int] {
            var o = Array(0..<count).shuffled()
            if o.count > 1, let last, o[0] == last { o.swapAt(0, 1) }
            return o
        }
    }
}

/// One loading shot filling the 1280×720 canvas, its `anchor` choosing the part shown, with a slow push-in while it is up.
struct LoadingShotImage: View {
    let shot: LoadingShot
    var settle = true
    /// The frame it fills (the TV canvas; an upright phone's screen for the blurred fill behind the upright loading screen).
    var size = CGSize(width: 1280, height: 720)
    @State private var settled = false
    var body: some View {
        let image = UIImage(named: shot.asset)
        let aspect = image.map { $0.size.width / max(1, $0.size.height) } ?? size.width / size.height
        let w = max(size.width, size.height * aspect), h = max(size.height, size.width / aspect)
        ZStack(alignment: .topLeading) {
            if let image {
                Image(uiImage: image).resizable().frame(width: w, height: h)
                    .offset(x: -(w - size.width) * shot.anchor, y: -(h - size.height) / 2)
            }
        }
        .frame(width: size.width, height: size.height, alignment: .topLeading)
        .scaleEffect(settle && !settled ? 1.06 : 1)
        .clipped()
        .accessibilityLabel(shot.label.capitalized)
        .onAppear { if settle { withAnimation(.linear(duration: LoadingShots.seconds + 0.4)) { settled = true } } }
    }
}

/// A station or bay in use: the TV frames your hero; the phone shows that station's screen (the same screens as the phone menu).
struct HubStationPanel: View {
    let hub: HubSession
    var body: some View {
        let menu = TennisMenu.shared
        let canGoBack = menu.screen != .title && menu.screen != .main && !SportsSession.shared.menuPauseVisible
        // one bar: Back (within the menu) · where you are · Done (leave the station); the menu's own bar is hidden under it
        VStack(spacing: 0) {
            ZStack {
                Text("\(hub.onPhone ? "PLAZA" : "ON THE TV") · THE PLAZA").font(IslandUI.font(12, bold: true)).tracking(1.4)
                    .foregroundStyle(IslandUI.muted).lineLimit(1).minimumScaleFactor(0.7).padding(.horizontal, 110)
                HStack {
                    if canGoBack {
                        Button { menu.back() } label: { Label("Back", systemImage: "chevron.left").font(IslandUI.font(17, bold: true)).foregroundStyle(IslandUI.ink) }
                            .buttonStyle(.plain).accessibilityIdentifier("menu-back")
                    }
                    Spacer()
                    Button { hub.leaveStation() } label: {
                        Text("Done").font(IslandUI.font(16, bold: true)).foregroundStyle(IslandUI.navy)
                            .padding(.horizontal, 18).padding(.vertical, 8).background(IslandUI.lime, in: Capsule())
                    }.buttonStyle(.plain).accessibilityIdentifier("hub-station-done")
                }
            }
            .padding(.horizontal, 20).frame(minHeight: 52)
            .background(IslandUI.dark)
            ZStack { IslandBrandBackground(); TennisMenuScreen(compact: true).environment(\.menuHostsTopBar, true) }
        }
        .foregroundStyle(.white)
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("hub-station-panel")
    }
}

/// The party's game (2026-10-25 flow): the leader picks Tennis or Golf, the map and settings, and taps Start game; every other
/// phone then shows a big Ready, and the match starts on all of them when the last player taps it. The list says who is ready.
/// Leader: opened from the TV menu's Play (Tennis or Golf) or the phone's Party game button. Guests: shown while the leader's
/// Start is waiting for them.
struct HubPartyBayPanel: View {
    let hub: HubSession
    private var party: MultiplayerLobby? { hub.party }
    private var me: String { hub.partyService.localID }
    private var leader: Bool { hub.partyService.isOwner }
    private var checking: Bool { hub.partyService.partyReadyCheck }
    /// 12-04 party quick play: the leader's phone is looking for players online to join the party's game.
    private var searching: Bool { leader && hub.partyService.searching && !checking }
    private var golf: Bool { party?.sport == .golf }
    private var bowling: Bool { party?.sport == .bowling }
    private var mine: MultiplayerParticipant? { party?.participants.first { $0.id == me } }
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                HStack {
                    Text("PARTY GAME · \(golf ? "GOLF" : bowling ? "BOWLING" : "TENNIS")").font(IslandUI.font(13, bold: true)).tracking(1.4).foregroundStyle(IslandUI.lime)
                    Spacer()
                    if leader && !checking {
                        Button { hub.leaveStation() } label: { Text("Close").font(IslandUI.font(15, bold: true)).foregroundStyle(.white).padding(.horizontal, 14).padding(.vertical, 8).background(.white.opacity(0.12), in: Capsule()) }
                            .buttonStyle(.plain).accessibilityIdentifier("hub-party-leave-seat")
                    }
                }
                Text(headline).font(IslandUI.font(26, bold: true)).fixedSize(horizontal: false, vertical: true).accessibilityIdentifier("hub-party-waiting")
                if leader && !checking && !searching, let lobby = party { settings(lobby) }
                if !leader || checking, let lobby = party {
                    Text(golf ? GolfCourseChoice.venueTitle(lobby.venue) : bowling ? (BowlingVenueChoice.resolve(lobby.venue)?.title ?? lobby.venue.capitalized) + " · 10 frames" : "\(lobby.venue.capitalized) · \(lobby.sets) \(lobby.sets == 1 ? "set" : "sets") · \(lobby.games) games")
                        .font(IslandUI.font(16, bold: true)).foregroundStyle(.white.opacity(0.75))
                }
                VStack(spacing: 8) {
                    ForEach(party?.participants.filter { !$0.isGuest } ?? [], id: \.id) { p in
                        HStack {
                            Circle().fill(p.ready && p.seat >= 0 ? IslandUI.lime : .white.opacity(0.25)).frame(width: 12, height: 12)
                            Text(p.name + (p.id == party?.ownerID ? " · leader" : "") + (p.isCastScreen ? " · screen" : "") + (p.id == me ? " (you)" : "")).font(IslandUI.font(17, bold: true))
                            Spacer()
                            Text(status(p)).font(IslandUI.font(14, bold: true)).foregroundStyle(p.ready && p.seat >= 0 ? IslandUI.lime : .white.opacity(0.6))
                        }
                        .padding(12).background(.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 14))
                    }
                    if hub.partyService.joiningPeers > 0 {
                        Text("A friend is joining…").font(IslandUI.font(14, bold: true)).foregroundStyle(.white.opacity(0.6)).frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 12)
                    }
                }
                if let lobby = party, checking, !lobby.hasScreenForSport {
                    Text(lobby.startReason).font(.subheadline).foregroundStyle(IslandUI.lime).fixedSize(horizontal: false, vertical: true)
                }
                if !hub.notice.isEmpty { Text(hub.notice).font(IslandUI.font(14, bold: true)).foregroundStyle(IslandUI.lime) }
                actions
            }
            .padding(22)
        }
        .foregroundStyle(.white)
        .background(IslandBrandBackground().ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("hub-party-bay")
    }

    @ViewBuilder private var actions: some View {
        if leader {
            if searching {
                big("Cancel search", filled: false) { hub.cancelPartySearch() }.accessibilityIdentifier("hub-party-cancel-search")
            } else if checking {
                big("Cancel", filled: false) { hub.cancelPartyGame() }.accessibilityIdentifier("hub-party-cancel")
            } else {
                big("Start game", icon: "play.fill") { hub.forcePartyStart() }
                    .opacity(party != nil ? 1 : 0.4).disabled(party == nil).accessibilityIdentifier("hub-party-start")
            }
        } else if checking, (mine?.seat ?? -1) >= 0 {
            if mine?.ready == true {
                big("Not ready", filled: false) { hub.setPartyReady(false) }.accessibilityIdentifier("hub-party-unready")
            } else {
                big("READY", icon: "checkmark") { hub.setPartyReady(true) }.accessibilityIdentifier("hub-party-ready")
            }
        }
    }
    private func big(_ title: String, icon: String? = nil, filled: Bool = true, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 10) {
                if let icon { Image(systemName: icon) }
                Text(title)
            }
            .font(IslandUI.font(filled ? 24 : 18, bold: true)).foregroundStyle(filled ? IslandUI.navy : .white)
            .frame(maxWidth: .infinity, minHeight: filled ? 72 : 52)
            .background(filled ? IslandUI.lime : .white.opacity(0.12), in: Capsule())
        }.buttonStyle(.plain)
    }

    private func settings(_ lobby: MultiplayerLobby) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Picker("Game", selection: Binding(get: { lobby.sport }, set: { hub.setPartySport($0) })) {
                Text("Tennis").tag(MultiplayerSport.tennis); Text("Golf").tag(MultiplayerSport.golf); Text("Bowling").tag(MultiplayerSport.bowling)
            }.pickerStyle(.segmented).accessibilityIdentifier("hub-party-sport")
            HStack {
                Text(golf ? "Course" : bowling ? "Lanes" : "Court"); Spacer()
                Picker("Map", selection: Binding(get: { golf ? MultiplayerLobby.golfRoundParts(lobby.venue).course : lobby.venue }, set: { hub.configureParty(venue: $0) })) {
                    if golf {
                        ForEach(GolfCourseChoice.allCases, id: \.rawValue) { course in Text(course.title).tag(course.rawValue) }
                    } else if bowling {
                        ForEach(BowlingVenueChoice.allCases, id: \.rawValue) { venue in Text(venue.title).tag(venue.rawValue) }
                    } else {
                        Text("Resort").tag("resort"); Text("Skyscraper").tag("skyscraper"); Text("Volcano").tag("volcano")
                    }
                }.labelsHidden().accessibilityIdentifier("hub-party-map")
            }
            if golf || bowling {
                // phone casting: this phone shows the game for everyone, like a TV, and plays no one (PLAN_PhoneCasting_GolfBowling.md)
                Toggle("This phone is the screen", isOn: Binding(get: { lobby.castScreen?.id == hub.partyService.localID }, set: { hub.setPartyCastScreen($0) }))
                    .tint(IslandUI.lime).accessibilityIdentifier("party-cast-screen")
                if lobby.hasCastScreen {
                    // (measured: MultiplayerRulesTests.GolfSnapshotDataPerMinuteIsMeasured, work/phone-casting/data_use.txt)
                    Text("This phone shows the game sideways for everyone and plays no one; each friend plays on their own phone. Over mobile data, golf uses under 1 MB a minute per phone; bowling far less.")
                        .font(.footnote).foregroundStyle(.white.opacity(0.7)).fixedSize(horizontal: false, vertical: true)
                }
            }
            if bowling {
                Text(lobby.hasCastScreen ? "One lane, 10 frames, taking turns." : "One lane, 10 frames, taking turns. Every phone shows the game: no TV needed.").font(.footnote).foregroundStyle(.white.opacity(0.7))
            } else if golf {
                Text("\(MultiplayerService.onlineGolfHoles) holes. A tie for the lowest card: one random ball drop, one hit each, closest to the hole wins.").font(.footnote).foregroundStyle(.white.opacity(0.7))
            } else if !golf {
                HStack {
                    Text("Sets"); Spacer()
                    if hub.partyService.playsOnlineRules { Text("1 (online)").foregroundStyle(.white.opacity(0.7)).accessibilityIdentifier("hub-party-sets") }
                    else {
                        Picker("Sets", selection: Binding(get: { lobby.sets }, set: { hub.configureParty(sets: $0) })) {
                            ForEach(1...3, id: \.self) { Text("\($0)").tag($0) }
                        }.labelsHidden().accessibilityIdentifier("hub-party-sets")
                    }
                }
                HStack {
                    Text("Games per set"); Spacer()
                    Picker("Games per set", selection: Binding(get: { lobby.games }, set: { hub.configureParty(games: $0) })) {
                        ForEach([1, 3, 6], id: \.self) { Text("\($0)").tag($0) }
                    }.labelsHidden().accessibilityIdentifier("hub-party-games")
                }
                // 12-02: online doubles: you and a partner you swing for, against your friend and theirs (each with their own TV)
                HStack {
                    Text("Format"); Spacer()
                    Picker("Format", selection: Binding(get: { lobby.doubles == true }, set: { on in
                        do { try hub.partyService.setTennisDoubles(on) } catch { hub.notice = error.localizedDescription }
                    })) {
                        Text("Singles").tag(false); Text("Doubles").tag(true)
                    }.pickerStyle(.segmented).frame(maxWidth: 200).accessibilityIdentifier("hub-party-format")
                }
                if lobby.doubles == true {
                    // 12-03: up to four phones, two a side, each with their own player; a team of one swings for its CPU partner too
                    Text(lobby.competitors.count > 2 ? (lobby.canPlayTeams ? "Two a side, a player each: \(lobby.competitors.filter { $0.seat % 2 == 0 }.map { lobby.displayName(of: $0) }.joined(separator: " & ")) vs \(lobby.competitors.filter { $0.seat % 2 == 1 }.map { lobby.displayName(of: $0) }.joined(separator: " & "))." : lobby.startReason)
                         : lobby.playsCpuTeam ? "You two vs a CPU team: \(lobby.competitors.map { lobby.displayName(of: $0) }.joined(separator: " & ")) side by side."
                         : !lobby.canPlayDoubles && lobby.competitors.count >= 2 ? "A friend's app needs updating for doubles: it's played as singles."
                         : "Two a side: you swing for whichever of your team is up, like Wii Sports. Up to four can play.")
                        .font(.footnote).foregroundStyle(.white.opacity(0.7)).accessibilityIdentifier("hub-party-format-note")
                }
                Toggle("Sharing a TV", isOn: Binding(get: { lobby.sharedScreen == true }, set: { try? hub.partyService.setSharedScreen($0) }))
                    .tint(IslandUI.lime).accessibilityIdentifier("party-shared-tv")
                Text(lobby.sharedScreen == true ? "You're in the same room, watching one TV." : "Playing apart? Each player connects their own TV.")
                    .font(.footnote).foregroundStyle(.white.opacity(0.7))
                // 12-03: four can play doubles now, so this only holds for singles
                if lobby.doubles != true, lobby.participants.filter({ !$0.isGuest }).count > 2 {
                    Text("Singles is one on one: the first two play, the others watch. Pick Doubles and four can play.").font(.footnote).foregroundStyle(.white.opacity(0.7))
                        .fixedSize(horizontal: false, vertical: true).accessibilityIdentifier("hub-party-singles-note")
                }
            }
        }.tint(IslandUI.lime).frame(maxWidth: .infinity).padding(14).background(.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 14))
    }

    private var headline: String {
        guard let lobby = party else { return "Waiting for your friend…" }
        if searching {
            // 12-05: tennis queues the party as a doubles team
            if lobby.sport == .tennis { return "Finding players online to play your party at doubles…" }
            return "Finding players online for your party…"
        }
        if !checking, !leader, lobby.publicAdmission { return "\(hub.menuLeaderName) is finding players online…" }
        if !checking { return leader ? "Pick a game, then Start" : "\(hub.menuLeaderName) is picking a game" }
        if !leader, (mine?.seat ?? -1) < 0 { return "You're watching this one" }
        if !leader, mine?.ready != true { return "\(hub.menuLeaderName) started \(golf ? "golf" : bowling ? "bowling" : "tennis")! Tap Ready" }
        let waiting = lobby.participants.filter { $0.seat >= 0 && !$0.isGuest && !$0.ready }.map(\.name)
        return waiting.isEmpty ? "Everyone's ready · starting…" : "Waiting for " + waiting.joined(separator: ", ")
    }
    private func status(_ p: MultiplayerParticipant) -> String {
        let base = baseStatus(p)
        // 12-02: each friend's round trip to the leader, so a slow link is seen before a game is picked
        guard p.connected, let ms = p.rttMs else { return base }
        return base + " · " + QuickDelayGate.label(ms)
    }
    private func baseStatus(_ p: MultiplayerParticipant) -> String {
        if !p.connected { return "Reconnecting…" }
        if p.isCastScreen { return checking ? "Screen" : "Choosing" }
        guard checking else { return p.id == party?.ownerID ? "Choosing" : "In the party" }
        if p.seat < 0 { return "Watching" }
        return p.ready ? "Ready" : "Not ready"
    }
}

/// Sitting on an online bench with no party: Game Center finds other players of that sport (no screen of its own); the match
/// starts by itself once it has. Invite friends instead from Friends, then sit here together.
struct HubOnlineBenchPanel: View {
    let hub: HubSession
    var body: some View {
        let sport = hub.onlineBench == .golf ? "Golf" : hub.onlineBench == .bowling ? "Bowling" : "Tennis"
        let service = hub.partyService
        let found = service.lobby != nil && !service.isParty && !service.checkingConnection
        // 12-02: the search goes on by itself after a match turned down for its delay (MultiplayerService.connectionBearable)
        let searching = hub.searching || service.searching
        // 11-26 (casual-player run): sideways on a phone with no TV the panel ran past the screen and its Start button with it
        ScrollView(.vertical, showsIndicators: false) {
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Text("\(sport.uppercased())\(hub.onlineDoubles ? " DOUBLES" : "") · ONLINE").font(IslandUI.font(13, bold: true)).tracking(1.4).foregroundStyle(IslandUI.lime)
                Spacer()
                Button { hub.leaveStation() } label: { Text("Leave seat").font(IslandUI.font(15, bold: true)).foregroundStyle(.white).padding(.horizontal, 14).padding(.vertical, 8).background(.white.opacity(0.12), in: Capsule()) }
                    .buttonStyle(.plain).accessibilityIdentifier("hub-online-leave")
            }
            if hub.onlineDoubles {
                // 12-05 doubles: real people first; the countdown says when CPU partners (or, with nobody, CPU doubles) take over
                TimelineView(.periodic(from: .now, by: 1)) { _ in
                    VStack(alignment: .leading, spacing: 6) {
                        Text(Self.doublesStatus(service, found: found, searching: searching))
                            .font(IslandUI.font(26, bold: true)).fixedSize(horizontal: false, vertical: true).accessibilityIdentifier("hub-online-status")
                        if let line = Self.doublesCountdown(service, found: found) {
                            Text(line).font(IslandUI.font(15, bold: true)).foregroundStyle(.white.opacity(0.75)).accessibilityIdentifier("hub-online-countdown")
                        }
                    }
                }
            } else {
            Text(found ? "Found a player · starting…" : service.checkingConnection ? "Checking the connection…"
                 : searching ? "Finding a \(sport.lowercased()) player near you…" : "Play \(sport.lowercased()) online")
                .font(IslandUI.font(26, bold: true)).accessibilityIdentifier("hub-online-status")
            }
            if found, let ms = Self.connectionMs(service) {
                Text("Connection \(QuickDelayGate.label(ms))").font(IslandUI.font(15, bold: true)).foregroundStyle(.white.opacity(0.75)).accessibilityIdentifier("hub-online-connection")
            }
            if searching && !found { ProgressView().tint(IslandUI.lime).scaleEffect(1.4).frame(maxWidth: .infinity) }
            if !hub.notice.isEmpty { Text(hub.notice).font(IslandUI.font(14, bold: true)).foregroundStyle(IslandUI.lime) }
            Spacer(minLength: 0)
            if !searching && !found && !service.checkingConnection {
                Button { hub.findPlayers() } label: {
                    Text(hub.onlineDoubles ? "Find doubles players" : "Find a player").font(IslandUI.font(20, bold: true)).foregroundStyle(IslandUI.navy).frame(maxWidth: .infinity, minHeight: 58).background(IslandUI.lime, in: Capsule())
                }.buttonStyle(.plain).accessibilityIdentifier("hub-online-find")
            }
            Button { hub.inviteFriends() } label: {
                Label("Play with friends instead", systemImage: "person.2.fill").font(IslandUI.font(16, bold: true)).frame(maxWidth: .infinity, minHeight: 48).background(.white.opacity(0.12), in: Capsule())
            }.buttonStyle(.plain).accessibilityIdentifier("hub-online-friends")
        }
        .foregroundStyle(.white).padding(22)
        }
        .scrollBounceBehavior(.basedOnSize)
        .background(IslandBrandBackground().ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("hub-online-bench")
    }
}

extension HubOnlineBenchPanel {
    /// Doubles quick play's headline: looking, how many of the four are in, starting.
    static func doublesStatus(_ service: MultiplayerService, found: Bool, searching: Bool) -> String {
        if service.checkingConnection { return "Checking the connection…" }
        if found, let lobby = service.lobby {
            let people = lobby.competitors.count
            if lobby.phase != .lobby || people >= 4 || service.quickGatherSecondsLeft == nil { return "\(people) of 4 players · starting…" }
            return "\(people) of 4 players in · looking for more…"
        }
        return searching ? "Finding doubles players near you…" : "Play tennis doubles online"
    }
    /// The seconds before the search stops looking for people: CPU partners fill the empty spots (or, with nobody found, CPU doubles).
    static func doublesCountdown(_ service: MultiplayerService, found: Bool) -> String? {
        if found {
            guard let left = service.quickGatherSecondsLeft, let lobby = service.lobby, lobby.phase == .lobby, lobby.competitors.count < 4 else { return nil }
            return "CPU partners fill the empty spots in \(Int(left.rounded(.up))) s"
        }
        guard let left = service.quickSearchSecondsLeft else { return nil }
        return "No one by \(Int(left.rounded(.up))) s: you play with a CPU partner against CPUs"
    }
    /// The connection the panel shows once a match is found: a guest's own round trip to the owner; the owner's slowest guest's.
    static func connectionMs(_ service: MultiplayerService) -> Int? {
        guard let lobby = service.lobby else { return nil }
        if !service.isOwner { return service.roundTrip > 0 ? Int((service.roundTrip * 1000).rounded()) : nil }
        return lobby.participants.compactMap(\.rttMs).max()
    }
}

/// "Tennis with a friend nearby" (a menu entry, HubSession.useNearbyBench): this phone hosts a tennis game for a friend's phone in the
/// same room (one TV, or one each). Their phone offers "Join <you>'s tennis game?" by itself; the match starts as soon as they tap it.
/// No shared Wi-Fi network is needed. SportsHome shows it over whatever menu is up.
struct HubNearbyBenchPanel: View {
    let hub: HubSession
    var body: some View {
        let service = hub.partyService
        let friend = service.lobby?.participants.first { $0.id != service.localID && !$0.isGuest }
        let me = service.lobby?.participants.first { $0.id == service.localID }?.name ?? "you"
        // 11-26 (casual-player run): sideways on a phone with no TV the panel ran past the screen and its Start button with it
        ScrollView(.vertical, showsIndicators: false) {
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Text("TENNIS · NEARBY").font(IslandUI.font(13, bold: true)).tracking(1.4).foregroundStyle(IslandUI.lime)
                Spacer()
                Button { hub.leaveStation() } label: { Text("Cancel").font(IslandUI.font(15, bold: true)).foregroundStyle(.white).padding(.horizontal, 14).padding(.vertical, 8).background(.white.opacity(0.12), in: Capsule()) }
                    .buttonStyle(.plain).accessibilityIdentifier("hub-nearby-leave")
            }
            // 12-03: doubles waits for four phones (or the host's Start): say who is in
            let gathering = friend != nil && service.lobby?.doubles == true && (service.waitsForFullDoubles || service.lobby?.canStart != true && (service.lobby?.competitors.count ?? 0) > 2)
            let inNow = service.lobby?.competitors ?? []
            Text(gathering ? "\(inNow.count) of 4 in · \(inNow.map { service.lobby?.displayName(of: $0) ?? $0.name }.joined(separator: ", "))"
                 : friend.map { "\(service.lobby?.displayName(of: $0) ?? $0.name) joined · starting…" } ?? (hub.nearbyHosting || hub.nearbyRelooking ? "Waiting for a friend nearby…" : "Two phones, one TV"))
                .font(IslandUI.font(26, bold: true)).accessibilityIdentifier("hub-nearby-status")
            if gathering, let lobby = service.lobby {
                Text(lobby.canPlayTeams || inNow.count == 2 ? "Teams: \(inNow.filter { $0.seat % 2 == 0 }.map { lobby.displayName(of: $0) }.joined(separator: " & ")) vs \(inNow.filter { $0.seat % 2 == 1 }.map { lobby.displayName(of: $0) }.joined(separator: " & ")). It starts when four are in, or start now: a team of one swings for its partner." : lobby.startReason)
                    .font(IslandUI.font(16)).foregroundStyle(.white.opacity(0.85)).fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("hub-nearby-teams")
            }
            // 11-26 (casual-player run): a friend joined but neither phone has a TV: say so (it used to read "starting…" for ever)
            if friend != nil, let lobby = service.lobby, !lobby.hasScreenForSport {
                Text(lobby.startReason).font(IslandUI.font(16)).foregroundStyle(.white.opacity(0.85)).fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("hub-nearby-needs-tv")
                Button { TVConnect.shared.present(title: "Tennis plays on your TV", sport: .tennis) } label: { Label("Connect TV", systemImage: "tv") }
                    .buttonStyle(MotionButtonStyle(kind: .secondary)).accessibilityIdentifier("hub-nearby-connect-tv")
            }
            if friend == nil && (hub.nearbyHosting || hub.nearbyRelooking) {
                ProgressView().tint(IslandUI.lime).scaleEffect(1.4).frame(maxWidth: .infinity)
                // 11-26 (casual-player run): a friend's phone looks for this game only once it has opened Local play itself (that is when
                // iOS asks for Local Network), so the old "it pops up by itself" never happened on a new phone. Say what to tap.
                Text("On your friend's phone: open MotionSports, then Play \u{203A} Tennis \u{203A} Local play. It finds \(me)'s game and joins.")
                    .font(IslandUI.font(16)).foregroundStyle(.white.opacity(0.85)).fixedSize(horizontal: false, vertical: true)
                Text("No shared Wi-Fi needed: keep the phones close, with Wi-Fi turned on.").font(.footnote).foregroundStyle(.white.opacity(0.6))
                if let code = service.localJoinCode {
                    Text("Code \(code)").font(IslandUI.font(15, bold: true)).foregroundStyle(.white.opacity(0.7)).accessibilityIdentifier("hub-nearby-code")
                }
            }
            if service.localNetworkDenied {
                Text(MultiplayerError.localNetworkDenied.localizedDescription).font(.subheadline).fixedSize(horizontal: false, vertical: true)
                Button("Open Settings") { if let url = URL(string: UIApplication.openSettingsURLString) { UIApplication.shared.open(url) } }
                    .tint(IslandUI.lime).accessibilityIdentifier("hub-nearby-settings")
            }
            // 12-03 (Adnan: doubles "for local" too): singles or doubles, picked before the friend's phone joins (the game starts then)
            if friend == nil {
                HStack {
                    Text("Format").font(IslandUI.font(16, bold: true)); Spacer()
                    Picker("Format", selection: Binding(get: { hub.nearbyDoubles }, set: { hub.setNearbyDoubles($0) })) {
                        Text("Singles").tag(false); Text("Doubles").tag(true)
                    }.pickerStyle(.segmented).frame(maxWidth: 200).accessibilityIdentifier("hub-nearby-format")
                }
                if hub.nearbyDoubles {
                    Text("Two a side: you each swing for whichever of your team is up, like Wii Sports. On one TV, each half shows its team.")
                        .font(.footnote).foregroundStyle(.white.opacity(0.7)).fixedSize(horizontal: false, vertical: true)
                }
            }
            if !hub.notice.isEmpty { Text(hub.notice).font(IslandUI.font(14, bold: true)).foregroundStyle(IslandUI.lime) }
            Spacer(minLength: 0)
            if service.waitsForFullDoubles, service.isOwner, friend != nil {
                Button { do { try service.startNearbyDoubles() } catch { hub.notice = error.localizedDescription } } label: {
                    Text("Start with \(service.lobby?.competitors.count ?? 2)").font(IslandUI.font(20, bold: true)).foregroundStyle(IslandUI.navy).frame(maxWidth: .infinity, minHeight: 58).background(IslandUI.lime, in: Capsule())
                }.buttonStyle(.plain).disabled(service.lobby?.canStart != true).opacity(service.lobby?.canStart == true ? 1 : 0.5)
                    .accessibilityIdentifier("hub-nearby-start")
            }
            if !hub.nearbyHosting {
                Button { hub.useNearbyBench() } label: {
                    Text("Host a game").font(IslandUI.font(20, bold: true)).foregroundStyle(IslandUI.navy).frame(maxWidth: .infinity, minHeight: 58).background(IslandUI.lime, in: Capsule())
                }.buttonStyle(.plain).accessibilityIdentifier("hub-nearby-host")
            }
        }
        .foregroundStyle(.white).padding(22)
        }
        .scrollBounceBehavior(.basedOnSize)
        .background(IslandBrandBackground().ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("hub-nearby-bench")
    }
}

/// Phone casting (PLAN_PhoneCasting_GolfBowling.md, HubSession.useCastScreen): this phone is the game's screen, like a TV. It plays
/// no one; each friend's phone in the room offers "Play golf on <you>'s screen?" and is a player once it joins. Start runs the game here.
struct HubCastScreenPanel: View {
    let hub: HubSession
    let sport: MultiplayerSport
    var body: some View {
        let service = hub.partyService
        let lobby = service.lobby
        let players = lobby?.competitors ?? []
        let me = lobby?.castScreen?.name ?? "you"
        let game = sport == .golf ? "golf" : "bowling"
        // 11-26 (casual-player run): sideways on a phone with no TV the panel ran past the screen and its Start button with it
        ScrollView(.vertical, showsIndicators: false) {
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Text("\(game.uppercased()) · PHONE SCREEN").font(IslandUI.font(13, bold: true)).tracking(1.4).foregroundStyle(IslandUI.lime)
                Spacer()
                Button { hub.leaveStation() } label: { Text(hub.nearbyHosting ? "Back to normal" : "Cancel").font(IslandUI.font(15, bold: true)).foregroundStyle(.white).padding(.horizontal, 14).padding(.vertical, 8).background(.white.opacity(0.12), in: Capsule()) }
                    .buttonStyle(.plain).accessibilityIdentifier("hub-cast-leave")
            }
            Text(players.isEmpty ? (hub.nearbyHosting ? "Waiting for players…" : "This phone is the screen") : "\(players.count) of \(PartyLimits.maxPlayers) players in")
                .font(IslandUI.font(26, bold: true)).accessibilityIdentifier("hub-cast-status")
            if hub.nearbyHosting {
                Text("On each player's phone: open MotionSports, then Play \u{203A} \(game.capitalized) \u{203A} Local play. Each phone finds \(me)'s screen and becomes a controller.")
                    .font(IslandUI.font(16)).foregroundStyle(.white.opacity(0.85)).fixedSize(horizontal: false, vertical: true)
                ForEach(players, id: \.id) { p in
                    HStack(spacing: 10) {
                        Image(systemName: p.isGuest ? "person.fill" : "iphone.gen3").foregroundStyle(IslandUI.lime)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(p.name).font(IslandUI.font(18, bold: true))
                            if p.isGuest, let phone = players.first(where: { $0.id == p.controllerID }) {
                                Text("on \(phone.name)'s phone").font(IslandUI.font(13)).foregroundStyle(.white.opacity(0.65))
                            }
                        }
                        Spacer()
                        if p.isGuest {
                            // (golf: a friend without the app plays on this player's phone, passed round)
                            Button { try? service.removeLocalGuest(on: p.controllerID); hub.haptic() } label: {
                                Image(systemName: "minus.circle.fill").font(.system(size: 22)).foregroundStyle(.white.opacity(0.75))
                            }.buttonStyle(.plain).accessibilityLabel("Remove \(p.name)").accessibilityIdentifier("hub-cast-remove-guest")
                        } else {
                            Text(p.ready ? "Ready" : "Joining…").font(IslandUI.font(14, bold: true)).foregroundStyle(.white.opacity(0.7))
                            if sport == .golf, (lobby?.participants.count ?? PartyLimits.maxParticipants) < PartyLimits.maxParticipants {
                                Button { try? service.addLocalGuest(on: p.id); hub.haptic() } label: {
                                    Label("Guest", systemImage: "plus").font(IslandUI.font(13, bold: true)).foregroundStyle(IslandUI.navy)
                                        .padding(.horizontal, 10).frame(minHeight: 32).background(IslandUI.lime, in: Capsule())
                                }.buttonStyle(.plain).accessibilityLabel("Add a guest on \(p.name)'s phone").accessibilityIdentifier("hub-cast-add-guest")
                            }
                        }
                    }.accessibilityIdentifier("hub-cast-player")
                }
                if players.isEmpty { ProgressView().tint(IslandUI.lime).scaleEffect(1.4).frame(maxWidth: .infinity) }
                Text("No shared Wi-Fi needed: keep the phones close, with Wi-Fi turned on. Plug this phone in for long games; it turns sideways when the game starts.")
                    .font(.footnote).foregroundStyle(.white.opacity(0.6)).fixedSize(horizontal: false, vertical: true)
            }
            if service.localNetworkDenied {
                Text(MultiplayerError.localNetworkDenied.localizedDescription).font(.subheadline).fixedSize(horizontal: false, vertical: true)
                Button("Open Settings") { if let url = URL(string: UIApplication.openSettingsURLString) { UIApplication.shared.open(url) } }
                    .tint(IslandUI.lime).accessibilityIdentifier("hub-cast-settings")
            }
            if !hub.notice.isEmpty { Text(hub.notice).font(IslandUI.font(14, bold: true)).foregroundStyle(IslandUI.lime) }
            Spacer(minLength: 0)
            if hub.nearbyHosting {
                let canStart = lobby?.canStart == true
                Button { hub.startCastGame() } label: {
                    Text(canStart ? "Start \(game)" : (lobby?.startReason ?? "Waiting for players"))
                        .font(IslandUI.font(canStart ? 20 : 16, bold: true)).multilineTextAlignment(.center).minimumScaleFactor(0.7)
                        .foregroundStyle(canStart ? IslandUI.navy : .white.opacity(0.7)).frame(maxWidth: .infinity, minHeight: 58)
                        .background(canStart ? IslandUI.lime : .white.opacity(0.12), in: Capsule())
                }.buttonStyle(.plain).disabled(!canStart).accessibilityIdentifier("hub-cast-start")
            } else {
                Button { hub.useCastScreen(sport) } label: {
                    Text("Use this phone as the screen").font(IslandUI.font(20, bold: true)).foregroundStyle(IslandUI.navy).frame(maxWidth: .infinity, minHeight: 58).background(IslandUI.lime, in: Capsule())
                }.buttonStyle(.plain).accessibilityIdentifier("hub-cast-host")
            }
        }
        .foregroundStyle(.white).padding(22)
        }
        .scrollBounceBehavior(.basedOnSize)
        .background(IslandBrandBackground().ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("hub-cast-screen")
    }
}

/// 11-25 (Adnan: "whoever initiates the game gets to choose" which phone is the screen): LOCAL PLAY with friends' phones in and no
/// TV, on the host's phone. Each phone (normal), this phone, or a friend's phone is the screen; Each phone is also the way back.
struct TwoPhoneScreenPicker: View {
    let hub: HubSession
    var body: some View {
        let friends = hub.localPlayFriends
        let choice = hub.screenChoice
        HStack(spacing: 8) {
            Image(systemName: "iphone.gen3.radiowaves.left.and.right").font(.system(size: 16, weight: .bold)).foregroundStyle(IslandUI.lime)
            Text("Screen").font(IslandUI.font(15, bold: true)).foregroundStyle(.white.opacity(0.8))
            chip("Each phone", on: choice == .eachPhone, id: "hub-screen-each") { hub.chooseScreen(.eachPhone) }
            chip("This phone", on: choice == .thisPhone, id: "hub-screen-this") { hub.chooseScreen(.thisPhone) }
            ForEach(friends, id: \.id) { f in
                chip("\(f.name)'s", on: choice == .friend(f.id), id: "hub-screen-friend") { hub.chooseScreen(.friend(f.id)) }
            }
        }
        .padding(.horizontal, 12).padding(.vertical, 8)
        .background(IslandUI.dark.opacity(0.94), in: Capsule())
        .overlay(Capsule().strokeBorder(IslandUI.lime.opacity(0.6), lineWidth: 1.5))
        .accessibilityElement(children: .contain).accessibilityIdentifier("hub-screen-picker")
    }
    private func chip(_ title: String, on: Bool, id: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title).font(IslandUI.font(15, bold: true)).lineLimit(1).minimumScaleFactor(0.7)
                .foregroundStyle(on ? IslandUI.navy : .white).padding(.horizontal, 12).frame(minHeight: 36)
                .background(on ? IslandUI.lime : .white.opacity(0.12), in: Capsule())
        }.buttonStyle(.plain).accessibilityIdentifier(id).accessibilityAddTraits(on ? .isSelected : [])
    }
}

/// A friend's phone in the same room invited this one ("Adnan invites you to play golf": Join / No thanks; 12-01, it used to offer
/// every game nearby to every phone). Joined: "In Adnan's golf game" with Leave (or "Reconnecting to Adnan…"). While joining it says
/// so, with Cancel.
struct HubNearbyBanner: View {
    let hub: HubSession
    static func game(_ sport: String) -> String { sport == "golf" ? "golf" : sport == "bowling" ? "bowling" : "tennis" }
    static func icon(_ sport: String) -> String { sport == "golf" ? "figure.golf" : sport == "bowling" ? "figure.bowling" : "tennis.racket" }
    var body: some View {
        if let group = hub.nearbyGroupNames {
            // 12-01: the host's group between games (like a party): it stays together until End
            row {
                Image(systemName: "person.3.fill").font(.system(size: 18, weight: .bold)).foregroundStyle(IslandUI.lime)
                VStack(alignment: .leading, spacing: 2) {
                    Text("Your group").font(IslandUI.font(17, bold: true)).accessibilityIdentifier("hub-nearby-group")
                    Text(group.joined(separator: " · ") + " · pick any game").font(IslandUI.font(13)).foregroundStyle(.white.opacity(0.7)).lineLimit(1).minimumScaleFactor(0.7)
                }
                Spacer(minLength: 4)
                Button("End") { hub.endNearbyGroup() }.font(IslandUI.font(15, bold: true)).tint(.white).padding(.trailing, 8).accessibilityIdentifier("hub-nearby-group-end")
            }
        } else if let waiting = hub.nearbyWaiting {
            row {
                Image(systemName: Self.icon(waiting.sport.rawValue)).font(.system(size: 20, weight: .bold)).foregroundStyle(IslandUI.lime)
                VStack(alignment: .leading, spacing: 2) {
                    Text(hub.partyService.reconnectingToHost ? "Reconnecting to \(waiting.host)…" : waiting.screen ? "On \(waiting.host)'s screen" : "In \(waiting.host)'s group")
                        .font(IslandUI.font(17, bold: true)).lineLimit(1).minimumScaleFactor(0.7).accessibilityIdentifier("hub-nearby-waiting")
                    Text(hub.partyService.reconnectingToHost ? "Keep the phones close · your place is kept" : waiting.screen && hub.movedScreenAway ? "You start it when everyone's in" : "\(waiting.host) picks the game · you're ready").font(IslandUI.font(13)).foregroundStyle(.white.opacity(0.7)).lineLimit(1).minimumScaleFactor(0.7)
                }
                Spacer(minLength: 4)
                if waiting.screen, hub.movedScreenAway {
                    Button { hub.startFromController() } label: {
                        Text("Start").font(IslandUI.font(16, bold: true)).foregroundStyle(IslandUI.navy).padding(.horizontal, 14).frame(minHeight: 40).background(IslandUI.lime, in: Capsule())
                    }.buttonStyle(.plain).accessibilityIdentifier("hub-two-phone-start")
                }
                if waiting.screen {
                    Button("Back to normal") { hub.backToNormal() }.font(IslandUI.font(14, bold: true)).tint(.white).padding(.trailing, 8).accessibilityIdentifier("hub-two-phone-normal")
                } else {
                    Button("Leave") { hub.leaveNearbyGame() }.font(IslandUI.font(15, bold: true)).tint(.white).padding(.trailing, 8).accessibilityIdentifier("hub-nearby-leave-game")
                }
            }
        } else if let joining = hub.nearbyJoining {
            row {
                ProgressView().tint(IslandUI.lime)
                Text("Joining \(joining.name)'s game…").font(IslandUI.font(16, bold: true)).lineLimit(1).minimumScaleFactor(0.7)
                Spacer(minLength: 4)
                Button("Cancel") { hub.cancelNearbyJoin() }.font(IslandUI.font(15, bold: true)).tint(.white).accessibilityIdentifier("hub-nearby-cancel")
            }
        } else if let invite = hub.pendingInvite {
            // 12-01: only a phone that was invited is asked (the old banner offered every game nearby to every phone)
            row {
                Image(systemName: Self.icon(invite.sport)).font(.system(size: 20, weight: .bold)).foregroundStyle(IslandUI.lime)
                VStack(alignment: .leading, spacing: 2) {
                    Text("\(invite.name) invites you").font(IslandUI.font(17, bold: true)).lineLimit(1).minimumScaleFactor(0.7)
                        .accessibilityIdentifier("hub-nearby-invite")
                    Text("to play \(Self.game(invite.sport)) nearby").font(IslandUI.font(13)).foregroundStyle(.white.opacity(0.7)).lineLimit(1)
                }
                Spacer(minLength: 4)
                Button { hub.acceptInvite() } label: {
                    Text("Join").font(IslandUI.font(17, bold: true)).foregroundStyle(IslandUI.navy).padding(.horizontal, 18).frame(minHeight: 44).background(IslandUI.lime, in: Capsule())
                }.buttonStyle(.plain).accessibilityIdentifier("hub-nearby-invite-join")
                Button { hub.declineInvite() } label: { Text("No thanks").font(IslandUI.font(14, bold: true)).frame(minHeight: 44) }
                    .buttonStyle(.plain).padding(.trailing, 6).accessibilityIdentifier("hub-nearby-invite-decline")
            }
        }
    }
    private func row<Content: View>(@ViewBuilder _ content: () -> Content) -> some View {
        HStack(spacing: 10) { content() }
            .foregroundStyle(.white).padding(.leading, 14).padding(.trailing, 6).padding(.vertical, 6)
            .background(IslandUI.dark.opacity(0.96), in: RoundedRectangle(cornerRadius: 18, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(IslandUI.lime.opacity(0.7), lineWidth: 2))
            .shadow(color: .black.opacity(0.35), radius: 10, y: 4)
            .accessibilityElement(children: .contain).accessibilityIdentifier("hub-nearby-banner")
    }
}

/// An online match is over (or stopped): the result is on the TV; one button takes this phone (and a party, together) back to the
/// Plaza, on the same bench.
struct HubMatchOverPanel: View {
    let hub: HubSession
    var session: SportsSession = .shared
    private var skin: MapSkin { .current }
    var body: some View {
        VStack {
            Spacer(minLength: 0)
            MapSetupCard(skin: skin, name: MapSkin.playerName(session), title: "Match over") {
                Text(hub.matchOver ?? "").font(MapFont.bold(30)).multilineTextAlignment(.center).accessibilityIdentifier("hub-match-over-line")
                // the TV's winner plaque → standings, stepped from here (PostGameTV)
                if session.postGameStage == .victory {
                    MapQuietButton(skin: skin, title: "Show results") { session.advancePostGame() }.accessibilityIdentifier("hub-match-over-results")
                }
                Text(hub.partyService.isParty ? "Everyone goes back to the party together. The leader picks the next game." : "Back to the menu.")
                    .font(MapFont.semi(15)).multilineTextAlignment(.center).opacity(0.85)
                Button { hub.leaveOnlineMatch() } label: {
                    MapActionFace(skin: skin, title: "Back to the Plaza", height: 62)
                }.buttonStyle(.plain).accessibilityIdentifier("hub-match-over-back")
                if hub.inParty {
                    MapQuietButton(skin: skin, title: "Leave party") { hub.leaveParty() }.accessibilityIdentifier("hub-match-over-leave-party")
                }
            }
            Spacer(minLength: 0)
        }
        .padding(20)
        .background(MapControllerBackground(skin: skin).ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("hub-match-over")
    }
}

/// The Plaza could not open: say why and try again (the phone stays the controller; the TV says the same).
struct HubFailedPanel: View {
    let hub: HubSession
    var body: some View {
        IslandShell(title: "The Plaza didn't open", compact: true) {
            VStack(alignment: .leading, spacing: 20) {
                Label(hub.notice, systemImage: "exclamationmark.triangle.fill")
                    .font(IslandUI.font(18)).frame(maxWidth: .infinity, alignment: .leading)
                    .islandMenuPanel()
                IslandAction(title: "Try again", primary: true, compact: true, identifier: "hub-retry") { hub.retry() }
                Spacer()
            }
        }
        .accessibilityIdentifier("hub-failed")
    }
}

/// 12-01 (Adnan: "local play, then show whos near ... u can choose who to invite"): while this phone hosts a game that friends' phones
/// can join, the phones near it, each with Invite (or Join, when that friend hosts a game of their own). Friends in the game show as
/// in; one whose link dropped shows Reconnecting, and only the host's Remove takes them out (never by itself).
struct NearbyPeoplePanel: View {
    let hub: HubSession
    @State private var open = true
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Button { withAnimation(.easeOut(duration: 0.2)) { open.toggle() } } label: {
                HStack {
                    Image(systemName: "person.2.wave.2.fill").foregroundStyle(IslandUI.lime)
                    Text("People near you").font(IslandUI.font(17, bold: true))
                    if !hub.nearbyPeople.isEmpty { Text("\(hub.nearbyPeople.count)").font(IslandUI.font(14, bold: true)).foregroundStyle(IslandUI.navy).padding(.horizontal, 8).background(IslandUI.lime, in: Capsule()) }
                    Spacer()
                    Image(systemName: open ? "chevron.up" : "chevron.down").font(.system(size: 14, weight: .bold))
                }.frame(minHeight: 36).contentShape(Rectangle())
            }.buttonStyle(.plain).accessibilityIdentifier("nearby-people-toggle")
            if open {
                ForEach(hub.reconnectingFriends, id: \.id) { friend in
                    personRow(friend.name, detail: "Reconnecting… their place is kept") {
                        Button("Remove") { hub.removeFriend(friend) }.font(IslandUI.font(14, bold: true)).tint(.white).accessibilityIdentifier("nearby-remove-\(friend.name)")
                    }
                }
                if hub.nearbyPeople.isEmpty {
                    HStack(spacing: 10) {
                        ProgressView().tint(IslandUI.lime)
                        Text("Looking for phones nearby… Friends open the app with Wi-Fi on (no shared network needed).")
                            .font(IslandUI.font(13)).foregroundStyle(.white.opacity(0.75)).fixedSize(horizontal: false, vertical: true)
                    }.accessibilityIdentifier("nearby-people-empty")
                } else {
                    // (a short list stands as it is; a long one scrolls)
                    if hub.nearbyPeople.count <= 4 { VStack(spacing: 6) { ForEach(hub.nearbyPeople) { person in row(person) } } }
                    else { ScrollView { VStack(spacing: 6) { ForEach(hub.nearbyPeople) { person in row(person) } } }.frame(maxHeight: 220) }
                }
            }
        }
        .foregroundStyle(.white).padding(12)
        .background(IslandUI.dark.opacity(0.96), in: RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(IslandUI.lime.opacity(0.7), lineWidth: 2))
        .shadow(color: .black.opacity(0.35), radius: 10, y: 4)
        .accessibilityElement(children: .contain).accessibilityIdentifier("nearby-people")
    }
    @ViewBuilder private func row(_ person: NearbyPresence.Person) -> some View {
        if hub.personInGame(person) {
            personRow(person.name, detail: "In your game") { Image(systemName: "checkmark.circle.fill").foregroundStyle(IslandUI.lime).font(.system(size: 22)) }
        } else if case .hosting(let sport, _) = person.status {
            personRow(person.name, detail: "Hosting \(HubNearbyBanner.game(sport))") { action("Join", id: "nearby-join-\(person.name)") { hub.joinPerson(person) } }
        } else if person.status == .busy {
            personRow(person.name, detail: "Playing", dim: true) { EmptyView() }
        } else {
            switch hub.invited[person.id] {
            case .sent?: personRow(person.name, detail: "Invited…") { ProgressView().tint(IslandUI.lime) }
            case .accepted?: personRow(person.name, detail: "Joining…") { ProgressView().tint(IslandUI.lime) }
            case .declined?: personRow(person.name, detail: "Can't play right now") { action("Ask again", id: "nearby-invite-\(person.name)") { hub.invitePerson(person) } }
            case nil: personRow(person.name, detail: "Nearby") { action("Invite", id: "nearby-invite-\(person.name)") { hub.invitePerson(person) } }
            }
        }
    }
    private func action(_ title: String, id: String, _ run: @escaping () -> Void) -> some View {
        Button(action: run) {
            Text(title).font(IslandUI.font(15, bold: true)).foregroundStyle(IslandUI.navy).padding(.horizontal, 14).frame(minHeight: 40).background(IslandUI.lime, in: Capsule())
        }.buttonStyle(.plain).accessibilityIdentifier(id)
    }
    private func personRow<Trailing: View>(_ name: String, detail: String, dim: Bool = false, @ViewBuilder trailing: () -> Trailing) -> some View {
        HStack(spacing: 10) {
            Image(systemName: "iphone").font(.system(size: 18, weight: .semibold)).foregroundStyle(.white.opacity(dim ? 0.4 : 0.85)).frame(width: 24)
            VStack(alignment: .leading, spacing: 1) {
                Text(name).font(IslandUI.font(16, bold: true)).lineLimit(1).minimumScaleFactor(0.7)
                Text(detail).font(IslandUI.font(12)).foregroundStyle(.white.opacity(0.65)).lineLimit(1)
            }.opacity(dim ? 0.55 : 1)
            Spacer(minLength: 4)
            trailing()
        }.padding(.vertical, 4).padding(.horizontal, 6).background(.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
    }
}

/// 12-01: the host's phone during a nearby game, when a friend's link dropped: the game keeps their place and says so (nobody is
/// ever taken out by the game itself).
struct NearbyWaitingForFriendBanner: View {
    let names: [String]
    var body: some View {
        MapStatusCard(skin: .current, title: "Waiting for \(names.joined(separator: " and ")) to reconnect…",
                      detail: "Their place is kept. Keep the phones close together.") {
            ProgressView().controlSize(.small)
        }
        .accessibilityIdentifier("nearby-waiting-friend")
    }
}
