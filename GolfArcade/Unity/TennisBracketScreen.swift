import SwiftUI
import UIKit

/// TOURNAMENT BRACKET 12-04: every tournament entry (PLAY → Tennis → Tournament / Tournament for 2, alone or with a party) shows the
/// bracket first (who is through, your next match), then PLAY MATCH carries on (PlayFlowModes.startTournament). It shows again after
/// each tournament match, win or loss (`matchEnded`), and one last time with the champion. With a TV connected the same bracket is on
/// the TV, sized to fill it; the phone has the buttons.
@MainActor
enum TennisBracketOverlay {
    private static weak var shown: UIViewController?
    private static var tvWindow: UIWindow?

    /// Shows the draw's bracket, then `play` on PLAY MATCH. No draw under way (or nowhere to show it): `play` at once.
    static func showThen(_ play: @escaping @MainActor () -> Void) {
        guard let t = TennisTournamentPlay.shared.current, !t.isComplete, t.nextMatch != nil, present(t, onPlay: play) else { play(); return }
    }

    /// A tournament match ended and the menu is coming back (HubSession.sessionEnded): the bracket with the result in it, win or
    /// loss. It waits for the match and its rewards screen to be gone, so it never covers them.
    static func matchEnded(tries: Int = 0) {
        let play = TennisTournamentPlay.shared
        guard play.bracketDue, let t = play.current else { return }
        if SportsSession.shared.active || TennisMenu.shared.screen == .postMatch || shown != nil {
            if tries < 90 { DispatchQueue.main.asyncAfter(deadline: .now() + 1) { matchEnded(tries: tries + 1) } }
            return
        }
        let pair = t.venue == .local && t.entrants.filter { !$0.cpu }.count > 1
        if present(t, onPlay: { PlayFlowModes.startTournament(pair: pair) }) { play.bracketDue = false }
    }

    @discardableResult
    private static func present(_ t: TennisTournament, onPlay: @escaping @MainActor () -> Void) -> Bool {
        guard shown == nil, let top = topController() else { return false }
        let host = UIHostingController(rootView: TennisBracketScreen(tournament: t,
            onPlay: { dismiss(onPlay) },
            onQuit: { TennisTournamentPlay.shared.abandon(); dismiss {} },
            onBack: { dismiss {} }))
        host.modalPresentationStyle = .overFullScreen; host.view.backgroundColor = .clear
        shown = host
        top.present(host, animated: true)
        showTV(t)
        return true
    }

    private static func dismiss(_ then: @escaping @MainActor () -> Void) {
        hideTV()
        guard let vc = shown else { then(); return }
        shown = nil
        vc.dismiss(animated: true) { Task { @MainActor in then() } }
    }

    /// The TV's copy (no buttons: the phone has them), over the menu, as the PLAY flow's own TV screen is (PlayFlowTV).
    private static func showTV(_ t: TennisTournament) {
        let session = SportsSession.shared
        guard tvWindow == nil, session.displayConnected, !session.active, !HubSession.shared.onPhone,
              let scene = SportsDisplays.shared.external?.windowScene else { return }
        let w = UIWindow(windowScene: scene); w.windowLevel = UIWindow.Level(rawValue: UIWindow.Level.normal.rawValue + 4)
        let host = UIHostingController(rootView: TennisBracketScreen(tournament: t, tv: true, onPlay: {}, onQuit: {}, onBack: {}))
        host.view.backgroundColor = .clear
        w.backgroundColor = .clear; w.rootViewController = host; w.isUserInteractionEnabled = false; w.isHidden = false
        tvWindow = w
    }
    private static func hideTV() { tvWindow?.isHidden = true; tvWindow = nil }

    private static func topController() -> UIViewController? {
        let scenes = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
        let window = scenes.flatMap(\.windows).first { $0.isKeyWindow } ?? scenes.first?.windows.first
        var top = window?.rootViewController
        while let next = top?.presentedViewController { top = next }
        return top
    }
}

struct TennisBracketScreen: View {
    let tournament: TennisTournament
    /// The TV's copy: the bracket as large as the screen takes, no buttons.
    var tv = false
    let onPlay: () -> Void
    let onQuit: () -> Void
    let onBack: () -> Void

    private static let gold = Color(red: 1, green: 0.82, blue: 0.2)
    /// Nothing left to play: the draw has its champion.
    private var over: Bool { tournament.isComplete || tournament.nextMatch == nil }
    private var nextLine: String {
        if let champion = tournament.champion { return "Champion: \(champion.name)" }
        guard let m = tournament.nextMatch else { return "" }
        let title = tournament.roundTitles.indices.contains(m.round) ? tournament.roundTitles[m.round] : "Next match"
        return "\(title): \(tournament.entrant(m.a)?.name ?? "?") vs \(tournament.entrant(m.b)?.name ?? "?")"
    }
    /// How the next match is played, when it is not this phone's player against a CPU.
    private var howLine: String? {
        guard !over, let m = tournament.nextMatch, let a = tournament.entrant(m.a), let b = tournament.entrant(m.b) else { return nil }
        if !a.cpu, !b.cpu { return tournament.venue == .local ? "Two phones, one TV: your friend joins from their phone" : "\(a.name) and \(b.name) play, everyone else watches" }
        let person = a.cpu ? b : a
        if tournament.venue == .local, person.id != "me" { return "\(person.name) plays this one: hand them this phone" }
        return nil
    }
    /// This phone's player in the draw (lit in the bracket).
    private var mine: String { tournament.venue == .local ? "me" : MultiplayerService.shared.localID }
    /// The bracket's own size (TennisBracketView: 190 a round, 18 between, the champion's 150, 64 a first-round match, 20 of padding).
    static func natural(_ t: TennisTournament) -> CGSize {
        let rounds = CGFloat(t.rounds.count), rows = CGFloat(t.rounds.first?.count ?? 1)
        return CGSize(width: rounds * 208 + 150 + 40, height: rows * 64 + 86)
    }
    /// The bracket's scale on a screen: the TV fills its space; a phone never goes under 0.85 (it scrolls instead).
    static func scale(_ natural: CGSize, in space: CGSize, tv: Bool) -> CGFloat {
        guard natural.width > 0, natural.height > 0, space.width > 0, space.height > 0 else { return 1 }
        let fit = min(space.width / natural.width, space.height / natural.height)
        return tv ? min(fit, 3) : min(1.15, max(fit, 0.85))
    }

    var body: some View {
        let k: CGFloat = tv ? 2 : 1
        ZStack {
            Color.black.opacity(tv ? 0.9 : 0.82).ignoresSafeArea()
            VStack(spacing: 14 * k) {
                HStack {
                    if !tv {
                        Button(action: onBack) { Image(systemName: "chevron.left").font(.system(size: 20, weight: .bold)).padding(12) }
                            .foregroundStyle(.white).accessibilityLabel("Back").accessibilityIdentifier("bracket-back")
                    }
                    Spacer()
                    Text("TOURNAMENT").font(.system(size: 26 * k, weight: .black)).italic().foregroundStyle(.white)
                    Spacer()
                    if !tv, !over {
                        Button("Quit", action: onQuit).font(.system(size: 15, weight: .bold)).foregroundStyle(.white.opacity(0.7)).padding(12)
                            .accessibilityIdentifier("bracket-quit")
                    } else if !tv { Color.clear.frame(width: 44, height: 44) }
                }
                Text(nextLine).font(.system(size: 17 * k, weight: .heavy)).foregroundStyle(Self.gold)
                    .multilineTextAlignment(.center).minimumScaleFactor(0.7).lineLimit(2).accessibilityIdentifier("bracket-next")
                if let howLine {
                    Text(howLine).font(.system(size: 14 * k, weight: .semibold)).foregroundStyle(.white.opacity(0.8)).multilineTextAlignment(.center)
                }
                GeometryReader { geo in
                    let natural = Self.natural(tournament), s = Self.scale(natural, in: geo.size, tv: tv)
                    ScrollView([.horizontal, .vertical], showsIndicators: false) {
                        TennisBracketView(tournament, highlight: mine)
                            .fixedSize()
                            .clipShape(RoundedRectangle(cornerRadius: 18))
                            .scaleEffect(s, anchor: .topLeading)
                            .frame(width: natural.width * s, height: natural.height * s, alignment: .topLeading)
                            .frame(minWidth: geo.size.width, minHeight: geo.size.height)
                    }
                }
                if tv {
                    Text(over ? "Press Done on your phone" : "Press PLAY MATCH on your phone")
                        .font(.system(size: 30, weight: .heavy)).foregroundStyle(.white.opacity(0.85))
                } else {
                    Button(action: over ? onBack : onPlay) {
                        Text(over ? "DONE" : "PLAY MATCH").font(.system(size: 22, weight: .black)).italic().foregroundStyle(Color(red: 0.03, green: 0.08, blue: 0.2))
                            .frame(maxWidth: 360).padding(.vertical, 16)
                            .background(Self.gold, in: Capsule())
                    }.accessibilityLabel(over ? "Done" : "Play match").accessibilityIdentifier("bracket-play")
                }
            }.padding(18 * k)
        }
    }
}
