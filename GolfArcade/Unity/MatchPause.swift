import SwiftUI

// 11-30 (Adnan, playtest: "Pause menu/leave mechanism — needs to be easier to work, ex. on two phone mode u can't click leave, also
// needs to be simple to leave, pause, it makes no sense rn"). One flow on every phone, every sport and every mode:
//   • one pause button on every controller (the controllers already draw it);
//   • the pause menu leads with two big buttons, RESUME and LEAVE MATCH; Leave asks once, in place, and says what happens to the others;
//   • in a match with friends a pause shows "Paused by <name>" on every other phone, and anyone can resume for everyone;
//   • Leave match is one function (MatchExit.leave), so every button that leaves a match does the same thing.
// The in-match "Leave" pill that sat over the top of the controllers is gone: it went through the menu's focus grid, which has no
// "net-leave" unless the menu is on an online screen, so in a Local Play (two-phone) match the tap did nothing (and on golf it lay over
// the pause button).

/// Leaving a match, from any button that does it.
@MainActor enum MatchExit {
    enum Role: Equatable { case solo, host, guest, onlineGuest, castScreen }
    /// What this phone is in the running match.
    static func role(_ session: SportsSession = .shared, service: MultiplayerService = HubSession.shared.partyService) -> Role {
        guard session.multiplayerMatchID != nil, service.lobby != nil else { return .solo }
        if session.castScreen { return .castScreen }
        if service.isOwner { return .host }
        return service.isNearby ? .guest : .onlineGuest
    }
    /// The one line the Leave confirmation shows: what happens to this player and to the others.
    static func consequence(_ session: SportsSession = .shared, service: MultiplayerService = HubSession.shared.partyService) -> String {
        consequence(role: role(session, service: service), sport: session.sport, party: service.isParty, lobby: service.lobby, localID: service.localID)
    }
    static func consequence(role: Role, sport: String, party: Bool, lobby: MultiplayerLobby?, localID: String) -> String {
        let othersLeft = lobby?.competitors.filter { $0.id != localID }.count ?? 0
        switch role {
        case .solo:
            return "Your score in this game won't be saved."
        case .host, .castScreen:
            return party ? "You're the host: the game ends for everyone, and the party goes back to the Plaza together."
                         : "You're the host: the game ends for everyone, and every phone goes back to the menu."
        case .guest, .onlineGuest:
            if lobby?.phase == .results { return "Everyone goes back to the Plaza together." }
            // the same rules the leader applies (MultiplayerService.playerLeft for a party, leaveEndsGame for Local Play)
            let ends = party ? othersLeft < (lobby?.minimumCompetitors ?? 2)
                             : MultiplayerService.leaveEndsGame(sport: MultiplayerSport(rawValue: sport) ?? .golf, competitorsLeft: othersLeft,
                                                                minimum: lobby?.minimumCompetitors ?? 2)
            if ends { return party ? "Nobody is left to play: the game ends for everyone, and the party goes back to the Plaza together."
                                   : "Nobody is left to play: the game ends for everyone, and every phone goes back to the menu." }
            return "The others play on without you. You go back to the menu."
        }
    }
    /// Leave match: this phone is back in the menu at once (the exit cover, then the Plaza), whatever the sport or mode.
    static func leave(_ session: SportsSession = .shared) {
        SportsDiagnostics.write("leave match sport=\(session.sport) role=\(role(session)) online=\(session.multiplayerMatchID != nil)")
        session.menuPauseVisible = false
        if session.multiplayerMatchID != nil { HubSession.shared.leaveOnlineMatch() }
        else if session.sport == "tennis" && !(OnboardingFlow.shared.lessonSport != nil || LessonCenter.shared.active) { TennisMenu.shared.finishMatch(.menu) }
        else { session.exitGame() }
    }
}

/// A big pause-menu button: readable at arm's length, the whole width, one tap.
struct PauseBigButton: View {
    let title: String
    let icon: String
    var style: Style = .primary
    var identifier = ""
    let action: () -> Void
    enum Style { case primary, leave, quiet }
    var body: some View {
        Button(action: action) {
            HStack(spacing: 14) {
                Image(systemName: icon).font(.system(size: 22, weight: .black))
                Text(title).font(MotionBrand.font(.extraBoldItalic, 26)).lineLimit(1).minimumScaleFactor(0.7)
                Spacer(minLength: 0)
            }
            .foregroundStyle(style == .primary ? IslandUI.navy : .white)
            .padding(.horizontal, 24).frame(maxWidth: .infinity, minHeight: 68)
            .background(background, in: RoundedRectangle(cornerRadius: 20))
            .overlay(RoundedRectangle(cornerRadius: 20).strokeBorder(style == .quiet ? IslandUI.ink.opacity(0.5) : .clear, lineWidth: 2))
            .contentShape(RoundedRectangle(cornerRadius: 20))
        }
        .buttonStyle(.plain).accessibilityLabel(title).accessibilityIdentifier(identifier)
    }
    private var background: Color {
        switch style { case .primary: IslandUI.lime; case .leave: IslandUI.danger; case .quiet: IslandUI.paper }
    }
}

/// Leave match, asked once in place: what happens, then Leave or Keep playing (big, side by side).
struct LeaveMatchConfirm: View {
    let line: String
    let leave: () -> Void
    let keep: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("Leave the match?").font(MotionBrand.font(.extraBoldItalic, 28)).foregroundStyle(.white)
            Text(line).font(IslandUI.font(18)).foregroundStyle(IslandUI.muted).fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("leave-consequence")
            PauseBigButton(title: "Leave match", icon: "rectangle.portrait.and.arrow.right", style: .leave, identifier: "pause-leave-confirm", action: leave)
            PauseBigButton(title: "Keep playing", icon: "play.fill", style: .primary, identifier: "pause-leave-cancel", action: keep)
        }
        .padding(18).frame(maxWidth: .infinity, alignment: .leading)
        .background(IslandUI.card, in: RoundedRectangle(cornerRadius: 24))
        .overlay(RoundedRectangle(cornerRadius: 24).strokeBorder(IslandUI.danger.opacity(0.8), lineWidth: 2.5))
    }
}

/// The top of every pause menu: who paused and what the others see, then RESUME and LEAVE MATCH (or the Leave confirmation).
struct PauseMenuActions: View {
    @Bindable var session: SportsSession
    var canResume = true
    var dismiss: () -> Void = {}
    @Binding var confirmingLeave: Bool
    var service: MultiplayerService = HubSession.shared.partyService
    /// One line under the title in a match with friends: everyone waits, or the game goes on.
    private var whoWaits: String? {
        guard session.multiplayerMatchID != nil, service.lobby != nil else { return nil }
        if session.castScreen { return "Everyone's game is paused on this screen." }
        return service.pauseHoldsEveryone ? "Everyone's game is paused. Anyone can resume." : "The others play on: your turns pass while you're paused."
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let whoWaits {
                Label(whoWaits, systemImage: "person.2.fill").font(IslandUI.font(16, bold: true)).foregroundStyle(IslandUI.muted)
                    .fixedSize(horizontal: false, vertical: true).accessibilityIdentifier("pause-who-waits")
            }
            if confirmingLeave {
                LeaveMatchConfirm(line: MatchExit.consequence(session, service: service), leave: {
                    confirmingLeave = false; dismiss(); MatchExit.leave(session)
                }, keep: { confirmingLeave = false })
            } else {
                PauseBigButton(title: "Resume", icon: "play.fill", identifier: "pause-resume") {
                    session.readyToPlay(); dismiss()
                }
                .disabled(!canResume).opacity(canResume ? 1 : 0.5)
                PauseBigButton(title: "Leave match", icon: "rectangle.portrait.and.arrow.right", style: .quiet, identifier: "controller-exit") {
                    withAnimation(.easeOut(duration: 0.18)) { confirmingLeave = true }
                }
            }
        }
    }
}

/// Over every other phone's controller while a friend has the match paused: "Paused by <name>", RESUME FOR EVERYONE and LEAVE MATCH.
/// Where the game goes on without the paused player (online golf and bowling) it is a slim note that never covers the controls.
struct MatchPausedByOverlay: View {
    @Bindable var session: SportsSession
    var service: MultiplayerService = HubSession.shared.partyService
    static func names(_ session: SportsSession, _ service: MultiplayerService) -> [String] {
        guard session.active, session.multiplayerMatchID != nil, session.loading.finished, session.finishedMatch == nil,
              !session.menuPauseVisible else { return [] }
        return service.pausedByOthers
    }
    var body: some View {
        let names = Self.names(session, service)
        if !names.isEmpty {
            PausedByCard(session: session, service: service, who: ListFormatter.localizedString(byJoining: names), holds: service.pauseHoldsEveryone)
        }
    }
}

/// "Paused by <name>": a card over the controller with Resume for everyone and Leave match where everyone waits; a slim note that
/// never covers the controls where the game goes on.
struct PausedByCard: View {
    @Bindable var session: SportsSession
    var service: MultiplayerService = HubSession.shared.partyService
    let who: String
    let holds: Bool
    @State var confirmingLeave = false
    var body: some View {
        if holds {
            ZStack {
                Color.black.opacity(0.62).ignoresSafeArea()
                VStack(alignment: .leading, spacing: 14) {
                    Label("PAUSED", systemImage: "pause.circle.fill").font(MotionBrand.font(.extraBoldItalic, 22)).foregroundStyle(IslandUI.lime)
                    Text("Paused by \(who)").font(MotionBrand.font(.extraBoldItalic, 34)).foregroundStyle(.white)
                        .lineLimit(2).minimumScaleFactor(0.6).accessibilityIdentifier("paused-by")
                    Text("The game waits. Anyone can resume it.").font(IslandUI.font(17)).foregroundStyle(IslandUI.muted)
                    if confirmingLeave {
                        LeaveMatchConfirm(line: MatchExit.consequence(session, service: service), leave: {
                            confirmingLeave = false; MatchExit.leave(session)
                        }, keep: { confirmingLeave = false })
                    } else {
                        PauseBigButton(title: "Resume for everyone", icon: "play.fill", identifier: "paused-by-resume") {
                            service.resumeEveryone()
                        }
                        PauseBigButton(title: "Leave match", icon: "rectangle.portrait.and.arrow.right", style: .quiet, identifier: "paused-by-leave") {
                            confirmingLeave = true
                        }
                    }
                }
                .padding(22).frame(maxWidth: 480)
                .background(IslandUI.paper, in: RoundedRectangle(cornerRadius: 28))
                .overlay(RoundedRectangle(cornerRadius: 28).strokeBorder(IslandUI.lime.opacity(0.7), lineWidth: 2.5))
                .padding(18)
            }
            .accessibilityIdentifier("paused-by-card")
            .transition(.opacity)
        } else {
            Label("\(who) paused · the game goes on", systemImage: "pause.circle.fill")
                .font(.headline).foregroundStyle(.white)
                .padding(.horizontal, 16).padding(.vertical, 10)
                .background(.black.opacity(0.72), in: Capsule())
                .padding(.top, 12).frame(maxHeight: .infinity, alignment: .top)
                .accessibilityIdentifier("paused-by-note")
                .allowsHitTesting(false)
        }
    }
}
