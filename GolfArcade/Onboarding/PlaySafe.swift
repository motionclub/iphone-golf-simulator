import SwiftUI

/// Play safe (PLAN_Onboarding_v3, Adnan 2026-11-15: "make sure they understand to not stand too close to the TV, and make sure there
/// are warnings people accept when loading into a game"). Before every lesson, and before the first game of each sport each day
/// (11-21: no longer every cold launch), the phone shows how to stand for that sport and the safety checklist; one
/// tap accepts it (Wii / Ring Fit style, research in work/onboarding-v3/RESEARCH.md). A game held for it waits on its loading screen.
/// The how-to-play animation is not here: it plays in game, on the lesson's first step (HowToGIF).
@MainActor @Observable
final class PlaySafeGate {
    static let shared = PlaySafeGate()

    /// What the card is for (11-21): one lesson, the whole Tutorial (golf, tennis, bowling), a gated sport's "lesson or skip", or the
    /// safety reminder before a game.
    enum Kind: Equatable { case lesson, tutorial, gate, game }
    struct Request: Identifiable {
        let id = UUID()
        let sport: Sport
        var kind: Kind = .lesson
        /// A lesson card of any kind (its how-to-play is the point) rather than the safety reminder before a game.
        var tutorial: Bool { kind != .game }
        /// A game is loaded behind it and waits for the accept.
        let holding: Bool
        let onAccept: @MainActor () -> Void
        /// Tennis with no TV in the Tutorial: put the lesson off.
        let onDefer: (@MainActor () -> Void)?
        /// Skip this lesson (the gate's Skip lesson, the Tutorial's Skip this one).
        var onSkip: (@MainActor () -> Void)? = nil
        /// Not now / Later.
        var onCancel: (@MainActor () -> Void)? = nil
        /// A line over the title ("Golf done. Next up, tennis (2 of 3)").
        var note: String? = nil
    }
    private(set) var request: Request?
    let defaults: UserDefaults
    init(defaults: UserDefaults = .standard) { self.defaults = defaults }
    /// How long an accepted safety card lasts (T8, 11-21: it came back on every cold launch): a day per sport.
    static let acceptedFor: TimeInterval = 24 * 3600
    private static func acceptedKey(_ s: Sport) -> String { "playsafe.accepted.\(s.rawValue).v1" }
    /// The sport's card was accepted in the last day (a game of that sport goes straight in).
    func isAccepted(_ sport: Sport, now: Date = Date()) -> Bool {
        let at = defaults.double(forKey: Self.acceptedKey(sport))
        return at > 0 && now.timeIntervalSince1970 - at < Self.acceptedFor
    }

    /// A lesson card (always shown).
    func present(sport: Sport, tutorial: Bool, onAccept: @escaping @MainActor () -> Void, onDefer: (@MainActor () -> Void)? = nil) {
        present(Request(sport: sport, kind: tutorial ? .lesson : .game, holding: false, onAccept: onAccept, onDefer: onDefer))
    }
    func present(_ r: Request) {
        request = r
        Analytics.track("playsafe_show", ["sport": r.sport.rawValue, "tutorial": String(r.tutorial), "kind": "\(r.kind)"])
        HubSession.shared.evaluate()
    }
    /// SportsSession.loadingFinished: the first game of a sport each day waits for the card. True = held (call `then` on accept).
    func hold(sport name: String, then: @escaping @MainActor () -> Void) -> Bool {
        guard let sport = Sport(rawValue: name), sport.playable, !isAccepted(sport) else { return false }
        if let r = request, r.holding { return true }
        request = Request(sport: sport, kind: .game, holding: true, onAccept: then, onDefer: nil)
        Analytics.track("playsafe_show", ["sport": sport.rawValue, "tutorial": "false"])
        return true
    }
    func needsCard(_ sport: Sport) -> Bool { !isAccepted(sport) }
    /// The tennis calibration guide (PlaySafeSheet) shows until a tennis match has been accepted once.
    static var tennisGuideSeen: Bool {
        get { UserDefaults.standard.bool(forKey: "playsafe.tennisGuide.v1") }
        set { UserDefaults.standard.set(newValue, forKey: "playsafe.tennisGuide.v1") }
    }
    func accept() {
        guard let r = request else { return }
        // the whole Tutorial's card covers all three sports' safety; a gate's covers its own
        for s in (r.kind == .tutorial ? OnboardingFlow.required : [r.sport]) { defaults.set(Date().timeIntervalSince1970, forKey: Self.acceptedKey(s)) }
        request = nil
        if r.kind == .game && r.sport == .tennis { Self.tennisGuideSeen = true }
        Analytics.track("playsafe_accept", ["sport": r.sport.rawValue])
        r.onAccept()
        HubSession.shared.evaluate()
    }
    /// Not now: a held game is left (back to the menu).
    func cancel() {
        guard let r = request else { return }
        request = nil
        if r.holding, SportsSession.shared.active { OnboardingFlow.shared.lessonSport != nil ? OnboardingFlow.shared.gameLeft() : TennisMenu.shared.goHome() }
        r.onCancel?()
        HubSession.shared.evaluate()
    }
    func deferLesson() {
        guard let r = request, let d = r.onDefer else { return }
        request = nil; d()
        HubSession.shared.evaluate()
    }
    func skipLesson() {
        guard let r = request, let skip = r.onSkip else { return }
        request = nil; skip()
        HubSession.shared.evaluate()
    }
    /// The game it held went away (left, lost the TV).
    func sessionEnded() { if request?.holding == true { request = nil } }
    /// Tests.
    func reset() { request = nil; for s in Sport.allCases { defaults.removeObject(forKey: Self.acceptedKey(s)) } }

    // MARK: words

    static func steps(_ sport: Sport, tvConnected: Bool) -> [String] {
        switch sport {
        case .golf: [
            "Stand side-on to the TV.",
            "Hold the phone like a club, screen to the target.",
            "Tap SWING, then swing back and through.",
            "Putts need only a tiny rock of the phone.",
        ] + (tvConnected ? [] : ["No TV? Golf plays on this phone."])
        case .tennis: [
            "Face the TV and hold the phone like a racket.",
            "Swing as the rings close on the ball.",
        ]
        case .bowling: [
            "Hold the phone like the ball, screen up.",
            "Hold the button, swing back, then let go at the bottom.",
        ] + (tvConnected ? [] : ["No TV? Bowling plays on this phone."])
        default: []
        }
    }
    /// The whole Tutorial's three lessons (its card).
    static let tutorialRows: [(sport: Sport, what: String, time: String)] = [
        (.golf, "Drive, approach and putting", "About 2 min"),
        (.bowling, "Roll, release and knock them down", "About 1 min"),
    ]
    static func minutes(_ sport: Sport) -> String { sport == .tennis ? "about 2 min" : tutorialRows.first { $0.sport == sport }?.time.lowercased() ?? "about 1 min" }
    /// 11-24: a first tennis match (no lesson needed): how the phone finds the TV and learns its timing, in three steps.
    static let tennisCalibration: [String] = [
        "Face the TV, about 2 m (6 ft) back.",
        "Point the phone at the TV and hold the button until the circle fills.",
        "Then just play: your first few swings fine-tune the timing.",
    ]
    /// The card's lines (11-25: three or four, a few words each): where to stand, how to swing (or, the first tennis match, how the
    /// phone finds the TV), hold on.
    static func lines(for r: Request, tv: Bool, tennisGuide: Bool) -> [(icon: String, text: String)] {
        let stand: (icon: String, text: String) = tv || r.sport == .tennis ? ("tv", "Stand 2 m (6 ft) from the TV") : ("circle.dashed", "Clear some space around you")
        let hold: (icon: String, text: String) = ("hand.raised.fill", "Hold the phone tight")
        if r.kind == .tutorial { return [stand, ("iphone.gen3", "Your phone is the club, ball or racket"), hold] }
        switch r.sport {
        case .golf: return [stand, ("figure.golf", "Tap SWING, then swing like a club"), hold]
        case .bowling: return [stand, ("figure.bowling", "Hold the button, swing, let go"), hold]
        case .tennis where tennisGuide: return [stand, ("scope", "Point at the TV, hold the button"), ("tennis.racket", "Hold until the circle fills, then play"), hold]
        case .tennis: return [stand, ("tennis.racket", "Swing as the rings close"), hold]
        default: return [stand, hold]
        }
    }
    static let safety: [(icon: String, text: String)] = [
        ("hand.raised.fill", "Hold on tight. A wrist strap helps."),
        ("circle.dashed", "Clear 2 m (6 ft) around you."),
        ("tv", "Stand 2 m (6 ft) back from the TV."),
    ]
}

/// The card itself, over everything on the phone. 11-25 (Adnan: "make those less text intensive and make them more concise, say stay
/// further from tv, calibrate this or swing like this, then anything else necessary then let them click ready"): a title, three or
/// four big icon lines of a few words, then Ready.
struct PlaySafeSheet: View {
    let request: PlaySafeGate.Request
    @State private var session = SportsSession.shared
    /// Tests: the insets of a phone held a given way.
    static var insetsOverride: EdgeInsets?
    /// The phone's safe insets: the view's own, or the window's when an edge-to-edge root left the view none (the clock, the island).
    static func insets(_ g: GeometryProxy) -> EdgeInsets {
        if let o = insetsOverride { return o }
        let w = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
            .first { $0.session.role == .windowApplication }?.windows.first(where: \.isKeyWindow)?.safeAreaInsets ?? .zero
        let s = g.safeAreaInsets
        return EdgeInsets(top: max(s.top, w.top), leading: max(s.leading, w.left), bottom: max(s.bottom, w.bottom), trailing: max(s.trailing, w.right))
    }
    var body: some View {
        GeometryReader { g in
            let safe = Self.insets(g)
            // 11-26 (Adnan: "when you click to skip the tutorial vertically, the skip button is cut off a bit"): the card's text and its
            // buttons were one fixed stack, so on a shorter phone (SE, mini) or with larger text the last button ran off the bottom.
            // Now the buttons are pinned inside the safe area and the text above them scrolls when it does not fit.
            if g.size.width > g.size.height {
                HStack(alignment: .center, spacing: 36) {
                    ScrollView(.vertical, showsIndicators: false) {
                        VStack(alignment: .leading, spacing: 16) { heading; lines }.frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .scrollBounceBehavior(.basedOnSize)
                    ScrollView(.vertical, showsIndicators: false) {
                        VStack(spacing: 10) { buttons }.background(ButtonsFrame())
                    }
                    .scrollBounceBehavior(.basedOnSize)
                    .frame(width: min(330, g.size.width * 0.38))
                }
                .frame(maxWidth: 820).frame(maxWidth: .infinity, maxHeight: .infinity)
                .padding(.leading, safe.leading + 20).padding(.trailing, safe.trailing + 20)
                .padding(.top, safe.top + 10).padding(.bottom, safe.bottom + 8)
            } else {
                VStack(alignment: .leading, spacing: 12) {
                    ScrollView(.vertical, showsIndicators: false) {
                        VStack(alignment: .leading, spacing: 22) { heading; lines }
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.top, safe.top + 28).padding(.bottom, 8)
                    }
                    .scrollBounceBehavior(.basedOnSize)
                    VStack(spacing: 10) { buttons }.background(ButtonsFrame()).accessibilityIdentifier("playsafe-buttons")
                }
                .padding(.horizontal, 24).padding(.bottom, safe.bottom + 16)
            }
        }
        .ignoresSafeArea()
        .foregroundStyle(.white)
        .background(MotionBrand.background.ignoresSafeArea())
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("playsafe-\(request.tutorial ? "lesson" : "game")-\(request.sport.rawValue)")
    }
    #if DEBUG
    /// Tests: where the card's buttons last landed, in the window's coordinates (they must sit inside the screen, PlaySafeLayoutTests).
    static var debugButtonsFrame: CGRect = .zero
    #endif
    private struct ButtonsFrame: View {
        var body: some View {
            #if DEBUG
            GeometryReader { g in
                let frame = g.frame(in: .global)
                Color.clear.onAppear { PlaySafeSheet.debugButtonsFrame = frame }.onChange(of: frame) { _, f in PlaySafeSheet.debugButtonsFrame = f }
            }
            #else
            Color.clear
            #endif
        }
    }
    private var sport: Sport { request.sport }
    private var needsTV: Bool { (request.kind == .lesson || request.kind == .gate) && sport == .tennis && !session.displayConnected }
    /// The first tennis match: how the phone finds the TV, instead of the swing alone.
    private var tennisGuide: Bool { request.kind == .game && sport == .tennis && !SportProgress.shared.finishedTutorial(.tennis) && !PlaySafeGate.tennisGuideSeen }

    @ViewBuilder private var heading: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let note = request.note {
                Label(note, systemImage: "checkmark.circle.fill").font(MotionBrand.font(.semiBold, 15)).foregroundStyle(MotionBrand.gold)
                    .lineLimit(1).minimumScaleFactor(0.8).accessibilityIdentifier("playsafe-note")
            }
            Text(title).font(MotionBrand.font(.extraBoldItalic, 36)).lineLimit(1).minimumScaleFactor(0.6)
            if let sub = subtitle {
                Text(sub).font(MotionBrand.font(.medium, 17)).foregroundStyle(MotionBrand.n300).lineLimit(2).minimumScaleFactor(0.85)
            }
        }
    }
    @ViewBuilder private var lines: some View {
        VStack(alignment: .leading, spacing: 12) {
            ForEach(Array(PlaySafeGate.lines(for: request, tv: session.displayConnected, tennisGuide: tennisGuide).enumerated()), id: \.offset) { _, line in
                HStack(spacing: 14) {
                    Image(systemName: line.icon).font(.system(size: 20, weight: .bold)).foregroundStyle(MotionBrand.navyInk)
                        .frame(width: 42, height: 42).background(MotionBrand.gold, in: Circle())
                    Text(line.text).font(MotionBrand.font(.semiBold, 19)).lineLimit(2).minimumScaleFactor(0.8)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .accessibilityElement(children: .combine)
            }
        }
        .accessibilityIdentifier(tennisGuide ? "playsafe-tennis-guide" : "playsafe-lines")
    }
    @ViewBuilder private var buttons: some View {
        if needsTV {
            Button { TVConnect.shared.present(title: "Tennis plays on your TV", sport: .tennis) } label: { Label("Connect TV", systemImage: "tv") }
                .buttonStyle(MotionButtonStyle(kind: .secondary)).accessibilityIdentifier("playsafe-connect-tv")
        }
        Button { PlaySafeGate.shared.accept() } label: { Text(needsTV ? "Waiting for a TV…" : acceptWord) }
            .buttonStyle(MotionButtonStyle(kind: .primary)).disabled(needsTV).opacity(needsTV ? 0.5 : 1)
            .accessibilityIdentifier("playsafe-accept")
        if request.onSkip != nil {
            Button { PlaySafeGate.shared.skipLesson() } label: { Text(request.kind == .tutorial ? "Skip tutorial" : "Skip lesson") }
                .buttonStyle(MotionButtonStyle(kind: .secondary)).accessibilityIdentifier("playsafe-skip")
        }
        if request.onDefer != nil {
            Button { PlaySafeGate.shared.deferLesson() } label: { Text("No TV? Skip tennis for now") }
                .buttonStyle(MotionButtonStyle(kind: .secondary)).accessibilityIdentifier("playsafe-defer")
        }
        // (11-25: the Tutorial card has Start or Skip only)
        if request.kind != .tutorial {
            Button { PlaySafeGate.shared.cancel() } label: { Text(request.holding ? "Leave game" : request.note != nil ? "Later" : "Not now") }
                .buttonStyle(MotionButtonStyle(kind: .ghost)).frame(maxWidth: .infinity)
                .accessibilityIdentifier("playsafe-cancel")
        }
    }
    private var title: String {
        let name = sport.rawValue.capitalized
        switch request.kind {
        case .tutorial: return "Tutorial"
        case .gate: return "\(name) lesson"
        case .lesson: return "\(name) lesson"
        case .game: return tennisGuide ? "Set up tennis" : "Ready to play?"
        }
    }
    private var subtitle: String? {
        switch request.kind {
        case .tutorial: return "Golf, then bowling · about 3 min"
        case .gate: let m = PlaySafeGate.minutes(sport); return m.prefix(1).uppercased() + m.dropFirst() + ", or skip it"
        case .lesson, .game: return nil
        }
    }
    private var acceptWord: String {
        switch request.kind {
        case .tutorial: return "Start tutorial"
        case .gate: return "Play the lesson"
        case .lesson, .game: return "Ready"
        }
    }
}

extension UIColor {
    /// "1F5BD8" or "#1F5BD8".
    convenience init?(hexString: String) {
        let s = hexString.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: "#", with: "")
        guard s.count == 6, let v = Int(s, radix: 16) else { return nil }
        self.init(red: CGFloat((v >> 16) & 0xFF) / 255, green: CGFloat((v >> 8) & 0xFF) / 255, blue: CGFloat(v & 0xFF) / 255, alpha: 1)
    }
}

/// Stand back: you, a dashed 2 m · 6 ft line, the TV (a still picture; no animation outside the game).
struct DistanceDiagram: View {
    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: "figure.stand").font(.system(size: 44, weight: .bold)).foregroundStyle(MotionBrand.gold)
                .frame(width: 70, height: 70).overlay(Circle().strokeBorder(MotionBrand.gold, style: StrokeStyle(lineWidth: 2.5, dash: [5, 4])))
            VStack(spacing: 4) {
                Text("2 m · 6 ft").font(MotionBrand.font(.extraBoldItalic, 20)).foregroundStyle(.white)
                Rectangle().fill(.clear).frame(height: 3)
                    .overlay(Line().stroke(.white, style: StrokeStyle(lineWidth: 3, dash: [7, 6])))
                Text("at least").font(MotionBrand.font(.medium, 13)).foregroundStyle(MotionBrand.n300)
            }
            Image(systemName: "tv").font(.system(size: 40, weight: .bold)).foregroundStyle(.white).frame(width: 70, height: 70)
        }
        .padding(16).frame(maxWidth: .infinity)
        .background(MotionBrand.navyInk.opacity(0.55), in: RoundedRectangle(cornerRadius: 22, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 22, style: .continuous).strokeBorder(.white, lineWidth: 3))
        .accessibilityElement(children: .ignore).accessibilityLabel("Stand at least 2 metres, 6 feet, back from the TV")
    }
    private struct Line: Shape {
        func path(in r: CGRect) -> Path { var p = Path(); p.move(to: CGPoint(x: 0, y: r.midY)); p.addLine(to: CGPoint(x: r.maxX, y: r.midY)); return p }
    }
}
