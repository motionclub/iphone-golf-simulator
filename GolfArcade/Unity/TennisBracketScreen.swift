import SwiftUI
import UIKit

/// TOURNAMENT BRACKET 12-04: PLAY → Tennis → Tournament with a draw under way shows the bracket first (who is through, your next
/// match), then PLAY MATCH carries on (PlayFlowModes.startTournament). A new or finished draw goes straight to its first match.
@MainActor
enum TennisBracketOverlay {
    private static weak var shown: UIViewController?

    /// Shows the running draw's bracket, then `play` on PLAY MATCH. No draw under way: `play` at once.
    static func showThen(_ play: @escaping @MainActor () -> Void) {
        guard let t = TennisTournamentPlay.shared.current, !t.isComplete, t.nextMatch != nil, let top = topController() else { play(); return }
        let host = UIHostingController(rootView: TennisBracketScreen(tournament: t,
            onPlay: { dismiss { play() } },
            onQuit: { TennisTournamentPlay.shared.abandon(); dismiss {} },
            onBack: { dismiss {} }))
        host.modalPresentationStyle = .overFullScreen; host.view.backgroundColor = .clear
        shown = host
        top.present(host, animated: true)
    }

    private static func dismiss(_ then: @escaping @MainActor () -> Void) {
        guard let vc = shown else { then(); return }
        vc.dismiss(animated: true) { Task { @MainActor in then() } }
    }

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
    let onPlay: () -> Void
    let onQuit: () -> Void
    let onBack: () -> Void

    private var nextLine: String {
        guard let m = tournament.nextMatch else { return "" }
        let title = tournament.roundTitles.indices.contains(m.round) ? tournament.roundTitles[m.round] : "Next match"
        return "\(title): \(tournament.entrant(m.a)?.name ?? "?") vs \(tournament.entrant(m.b)?.name ?? "?")"
    }

    var body: some View {
        ZStack {
            Color.black.opacity(0.82).ignoresSafeArea()
            VStack(spacing: 14) {
                HStack {
                    Button(action: onBack) { Image(systemName: "chevron.left").font(.system(size: 20, weight: .bold)).padding(12) }
                        .foregroundStyle(.white).accessibilityLabel("Back")
                    Spacer()
                    Text("TOURNAMENT").font(.system(size: 26, weight: .black)).italic().foregroundStyle(.white)
                    Spacer()
                    Button("Quit", action: onQuit).font(.system(size: 15, weight: .bold)).foregroundStyle(.white.opacity(0.7)).padding(12)
                }
                Text(nextLine).font(.system(size: 17, weight: .heavy)).foregroundStyle(Color(red: 1, green: 0.82, blue: 0.2))
                ScrollView([.horizontal, .vertical], showsIndicators: false) {
                    TennisBracketView(tournament, highlight: tournament.nextMatch.map { _ in "me" })
                        .clipShape(RoundedRectangle(cornerRadius: 18))
                }
                Button(action: onPlay) {
                    Text("PLAY MATCH").font(.system(size: 22, weight: .black)).italic().foregroundStyle(Color(red: 0.03, green: 0.08, blue: 0.2))
                        .frame(maxWidth: 360).padding(.vertical, 16)
                        .background(Color(red: 1, green: 0.82, blue: 0.2), in: Capsule())
                }.accessibilityLabel("Play match")
            }.padding(18)
        }
    }
}
