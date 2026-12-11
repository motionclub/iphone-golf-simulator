import SwiftUI
import SceneKit

// The sports-arcade front end around the tennis screens: title, main menu, game select, each
// sport's hub, character, settings, how-to, the golf lesson, connecting a screen, and loading.
// Laid out for the 1280×720 TV canvas, or stacked for the phone held upright (`compact`).


// MARK: - Main menu

// A self-contained lobby design system, independent of the legacy arcade screens.


// MARK: - Game select


// MARK: - A sport's hub


// MARK: - Exhibition


// MARK: - Character


// MARK: - Settings

/// The label and value of a settings row (the phone remote's labels; the SwiftUI settings page that drew them left 2026-11-15).
@MainActor enum SettingsScreen {
    static func describe(_ id: String, _ s: SportsSession, _ p: Player?) -> (String, String) {
        switch id {
        case "level": ("Training & exhibition coach", TennisMenu.trainingLevels.first { abs($0.difficulty - s.tennisDifficulty) < 0.01 }?.name ?? "Standard")
        case "coaching": ("Coaching tips in matches", s.coachingTips ? "On" : "Off")
        case "resetTips": ("Show every coaching tip again", "Reset")
        case "resetProgress": ("Reset tutorials & campaign", TennisMenu.shared.confirmingReset ? "Press again" : "Reset…")
        case "range": ("Step to cross court", "\(Int(s.travel * 100)) cm")
        case "hand": ("Plays", p?.handedness == .left ? "Left-handed" : "Right-handed")
        case "relock": ("Court direction", "Set again")
        case "timing": ("TV timing check", "Run next match")
        case "swingPrediction": ("Swing prediction", s.swingPrediction ? "On" : "Off")
        case "howto":
            ("How to connect a TV or Mac", SportsDisplays.displayKind == .mac ? "Mac connected" : SportsDisplays.displayKind == .tv ? "TV connected" : "Open")
        case "tennisCamera": ("Tennis camera", s.tennisCamera == "elevated" ? "Elevated" : "Chase")
        case "fps": ("Frame rate", "60 fps")
        case "quality": ("Quality", GraphicsSettings.title(choice: s.graphicsQuality))
        case "overscan": ("Screen edge margin", s.overscan == 0 ? "None" : "\(Int(s.overscan * 100))%")
        case "sound": ("Sound", s.sound ? "On" : "Off")
        case "haptics": ("Haptics", s.haptics ? "On" : "Off")
        case "hapticStrength": ("Hit strength", RacketFeel.strengths[RacketFeel.strengthIndex(s.hapticStrength)].name)
        case "racketSound": ("Racket sound on the phone", s.racketSound ? "On" : "Off")
        case "feelTest": ("Feel test", TennisMenu.shared.feelTestLabel.isEmpty ? "Play" : TennisMenu.shared.feelTestLabel)
        case "bigText": ("Larger text on the phone remote", s.bigText ? "On" : "Off")
        case "reduceMotion": ("Reduce motion (still b-roll)", s.reduceMotion ? "On" : "Off")
        case "bench": ("Frame-time benchmark", "Info")
        default: (id, "")
        }
    }
}

// MARK: - How to play, and the golf lesson


// MARK: - Connect a screen (phone only)


// MARK: - Loading

// MARK: - MotionClub loading pieces (MotionClub_Brand_Guide.pdf §4–8)

/// The loading screens' type: Kanit (§5) once its TTFs are in the bundle; until then SF's heavy italic, which keeps the brand's
/// loud, slanted look (the club fonts are upright).
enum MSLoadingFont {
    static func display(_ size: CGFloat) -> Font { kanit("Kanit-ExtraBoldItalic", size) ?? .system(size: size, weight: .black).italic() }
    static func subline(_ size: CGFloat) -> Font { kanit("Kanit-MediumItalic", size) ?? .system(size: size, weight: .semibold).italic() }
    static func body(_ size: CGFloat) -> Font { kanit("Kanit-Medium", size) ?? .system(size: size, weight: .medium) }
    private static func kanit(_ name: String, _ size: CGFloat) -> Font? { UIFont(name: name, size: size) != nil ? .custom(name, fixedSize: size) : nil }
    /// `display` as a UIFont (the paced percentage draws with it).
    static func uiDisplay(_ size: CGFloat) -> UIFont {
        if let kanit = UIFont(name: "Kanit-ExtraBoldItalic", size: size) { return kanit }
        let black = UIFont.systemFont(ofSize: size, weight: .black)
        return black.fontDescriptor.withSymbolicTraits(.traitItalic).map { UIFont(descriptor: $0, size: size) } ?? black
    }
}

/// "MotionClub": white Motion, Wordmark Gold Club, no space, with its required text shadow (§6).
struct MSWordmark: View {
    let size: CGFloat
    var body: some View {
        (Text("Motion").foregroundColor(MSBrand.white) + Text("Club").foregroundColor(MSBrand.goldWordmark))
            .font(MSLoadingFont.display(size)).fixedSize()
            .shadow(color: MSBrand.textShadow.opacity(0.55), radius: size / 14, y: size / 40)
            .accessibilityLabel("MotionClub")
    }
}

/// The swing arc's head: a 4-point white sparkle with a soft glow (§7).
struct MSSparkle: View {
    var color: Color = .white
    var body: some View {
        Canvas { ctx, size in
            let c = CGPoint(x: size.width / 2, y: size.height / 2), r = min(size.width, size.height) / 2, w = r * 0.16
            var star = Path()
            star.move(to: CGPoint(x: c.x, y: c.y - r))
            star.addQuadCurve(to: CGPoint(x: c.x + r, y: c.y), control: CGPoint(x: c.x + w, y: c.y - w))
            star.addQuadCurve(to: CGPoint(x: c.x, y: c.y + r), control: CGPoint(x: c.x + w, y: c.y + w))
            star.addQuadCurve(to: CGPoint(x: c.x - r, y: c.y), control: CGPoint(x: c.x - w, y: c.y + w))
            star.addQuadCurve(to: CGPoint(x: c.x, y: c.y - r), control: CGPoint(x: c.x - w, y: c.y - w))
            ctx.drawLayer { glow in glow.addFilter(.blur(radius: r * 0.35)); glow.fill(star, with: .color(MSBrand.gold.opacity(0.9))) }
            ctx.fill(star, with: .color(color))
            ctx.fill(Path(ellipseIn: CGRect(x: c.x - w * 1.6, y: c.y - w * 1.6, width: w * 3.2, height: w * 3.2)), with: .color(.white))
        }
        .accessibilityHidden(true)
    }
}

/// The loading bar: a white-rimmed pill on Navy Ink, filled in the sport's colour with a sparkle riding its head. It runs a
/// LoadingPace on Core Animation (PacedBarView), so it keeps moving while Unity holds the main thread.
struct MSLoadingBar: View {
    let pace: LoadingPace
    var anchor: PaceAnchor = .live
    var fill: Color = MSBrand.gold
    var height: CGFloat = 20
    var body: some View {
        PacedBar(pace: pace, anchor: anchor, style: .brand(fill: fill, height: height))
            .frame(height: height)
            .shadow(color: MSBrand.shadowInk.opacity(0.43), radius: height * 0.5, y: height * 0.3)
            .accessibilityElement(children: .ignore).accessibilityLabel("Loading")
    }
}

/// The percentage beside a paced bar, on Core Animation too: one pre-drawn image per percent, switched at the moments the
/// pace crosses each one (so the number never freezes while the bar moves).
struct MSLoadingPercent: UIViewRepresentable {
    let pace: LoadingPace
    var anchor: PaceAnchor = .live
    let font: UIFont
    let color: UIColor
    func makeUIView(context: Context) -> PacedPercentView { PacedPercentView() }
    func updateUIView(_ view: PacedPercentView, context: Context) { view.apply(pace: pace, anchor: anchor, font: font, color: color) }
    func sizeThatFits(_ proposal: ProposedViewSize, uiView: PacedPercentView, context: Context) -> CGSize? { PacedPercentView.size(font) }
}

/// A paced bar (UIKit): the track, the fill and the sparkle are layers whose widths run as one keyframe animation laid out from
/// the pace, rebuilt only when the pace changes (start, ready, failed) or the bar is resized.
struct PacedBar: UIViewRepresentable {
    struct Style: Equatable {
        var fill: [UIColor], track: UIColor, rim: UIColor? = nil, rimWidth: CGFloat = 0, insetRatio: CGFloat = 0, sparkle = false
        /// The MotionClub bar: white rim, inset fill with a top-lit gradient, sparkle on the head.
        static func brand(fill: Color, height: CGFloat) -> Style {
            Style(fill: [UIColor(fill.mix(.white, 0.35)), UIColor(fill), UIColor(fill.mix(MSBrand.goldDeep, 0.25))], track: UIColor(MSBrand.navyInk),
                  rim: .white, rimWidth: max(2, height * 0.14), insetRatio: 0.22, sparkle: true)
        }
        /// A plain capsule on a faint track (the phone's small copy of the TV's bar).
        static func plain(_ fill: Color) -> Style { Style(fill: [UIColor(fill)], track: UIColor.white.withAlphaComponent(0.16)) }
    }
    let pace: LoadingPace
    var anchor: PaceAnchor = .live
    let style: Style
    func makeUIView(context: Context) -> PacedBarView { PacedBarView() }
    func updateUIView(_ view: PacedBarView, context: Context) { view.apply(pace: pace, anchor: anchor, style: style) }
}

/// Keyframes from the pace's clock now to the end of its path (`step` apart), in Core Animation's time.
@MainActor private enum PaceFrames {
    static func sample(_ pace: LoadingPace, anchor: PaceAnchor, step: Double) -> (now: Double, span: Double, values: [Double])? {
        let now = anchor.paceNow, span = min(pace.end, now + LoadingPace.horizon + 10) - now
        guard pace.isMoving, span > 0.02 else { return nil }
        let n = max(2, min(1200, Int((span / step).rounded(.up))))
        return (now, span, (0...n).map { pace.value(at: now + span * Double($0) / Double(n)) })
    }
    static func animation(_ keyPath: String, _ values: [Any], keyTimes: [Double]? = nil, span: Double, layer: CALayer, discrete: Bool = false) -> CAKeyframeAnimation {
        let a = CAKeyframeAnimation(keyPath: keyPath)
        a.values = values; a.duration = span
        a.keyTimes = (keyTimes ?? (0..<values.count).map { Double($0) / Double(max(1, values.count - 1)) }).map { NSNumber(value: $0) }
        a.calculationMode = discrete ? .discrete : .linear
        a.beginTime = layer.convertTime(CACurrentMediaTime(), from: nil)
        a.fillMode = .forwards; a.isRemovedOnCompletion = false
        return a
    }
}

final class PacedBarView: UIView {
    private var pace = LoadingPace.fixed(0), anchor = PaceAnchor.live, style: PacedBar.Style?
    private let track = CALayer(), fill = CAGradientLayer(), sparkle = CALayer(), rim = CALayer()
    private var laidOut = CGSize.zero
    override init(frame: CGRect) {
        super.init(frame: frame)
        isUserInteractionEnabled = false
        fill.anchorPoint = CGPoint(x: 0, y: 0.5); fill.startPoint = CGPoint(x: 0.5, y: 0); fill.endPoint = CGPoint(x: 0.5, y: 1)
        for l in [track, fill, rim, sparkle] { layer.addSublayer(l) }
        NotificationCenter.default.addObserver(self, selector: #selector(rebuild), name: UIApplication.willEnterForegroundNotification, object: nil)
    }
    required init?(coder: NSCoder) { fatalError() }
    func apply(pace: LoadingPace, anchor: PaceAnchor, style: PacedBar.Style) {
        guard pace != self.pace || style != self.style else { return }
        self.pace = pace; self.anchor = anchor
        if style != self.style {
            self.style = style
            fill.colors = style.fill.count > 1 ? style.fill.map(\.cgColor) : [style.fill[0].cgColor, style.fill[0].cgColor]
            track.backgroundColor = style.track.cgColor
            rim.borderColor = style.rim?.cgColor; rim.borderWidth = style.rimWidth
            sparkle.isHidden = !style.sparkle
        }
        rebuild()
    }
    override func layoutSubviews() { super.layoutSubviews(); if bounds.size != laidOut { rebuild() } }
    override func didMoveToWindow() { super.didMoveToWindow(); if window != nil { rebuild() } }

    @objc private func rebuild() {
        guard let style, bounds.width > 0, bounds.height > 0 else { return }
        laidOut = bounds.size
        let h = bounds.height, inset = h * style.insetRatio, inner = h - inset * 2, run = bounds.width - inset * 2
        func width(_ p: Double) -> CGFloat { max(inner, run * CGFloat(min(1, max(0, p.isFinite ? p : 0)))) }
        CATransaction.begin(); CATransaction.setDisableActions(true)
        for l in [track, rim] { l.frame = bounds; l.cornerRadius = h / 2 }
        fill.cornerRadius = inner / 2
        if style.sparkle, sparkle.contents == nil, let image = Self.sparkleImage() { sparkle.contents = image; sparkle.contentsScale = 3 }
        sparkle.bounds = CGRect(x: 0, y: 0, width: h * 2.4, height: h * 2.4)
        fill.removeAllAnimations(); sparkle.removeAllAnimations()
        let current = pace.value(at: anchor.paceNow)
        fill.bounds = CGRect(x: 0, y: 0, width: width(current), height: inner); fill.position = CGPoint(x: inset, y: h / 2)
        sparkle.position = CGPoint(x: inset + width(current), y: h / 2)
        if let frames = PaceFrames.sample(pace, anchor: anchor, step: 1.0 / 20) {
            let widths = frames.values.map(width)
            fill.add(PaceFrames.animation("bounds.size.width", widths, span: frames.span, layer: fill), forKey: "pace")
            sparkle.add(PaceFrames.animation("position.x", widths.map { inset + $0 }, span: frames.span, layer: sparkle), forKey: "pace")
        }
        CATransaction.commit()
    }
    @MainActor private static var sparkleCache: CGImage?
    @MainActor private static func sparkleImage() -> CGImage? {
        if let sparkleCache { return sparkleCache }
        let r = ImageRenderer(content: MSSparkle().frame(width: 48, height: 48)); r.scale = 3
        sparkleCache = r.cgImage; return sparkleCache
    }
}

final class PacedPercentView: UIView {
    private var pace = LoadingPace.fixed(0), anchor = PaceAnchor.live, font = UIFont.systemFont(ofSize: 20), color = UIColor.white
    private let text = CALayer()
    override init(frame: CGRect) {
        super.init(frame: frame)
        isUserInteractionEnabled = false
        text.contentsGravity = .right; text.contentsScale = Self.scale; layer.addSublayer(text)
        NotificationCenter.default.addObserver(self, selector: #selector(rebuild), name: UIApplication.willEnterForegroundNotification, object: nil)
    }
    required init?(coder: NSCoder) { fatalError() }
    func apply(pace: LoadingPace, anchor: PaceAnchor, font: UIFont, color: UIColor) {
        guard pace != self.pace || font != self.font || color != self.color else { return }
        self.pace = pace; self.anchor = anchor; self.font = font; self.color = color
        rebuild()
    }
    override func layoutSubviews() { super.layoutSubviews(); text.frame = bounds }
    override func didMoveToWindow() { super.didMoveToWindow(); if window != nil { rebuild() } }

    @objc private func rebuild() {
        let images = Self.images(font, color)
        func image(_ p: Double) -> CGImage { images[Int((min(1, max(0, p)) * 100).rounded())] }
        CATransaction.begin(); CATransaction.setDisableActions(true)
        text.removeAllAnimations(); text.frame = bounds
        text.contents = image(pace.value(at: anchor.paceNow))
        if let frames = PaceFrames.sample(pace, anchor: anchor, step: 1.0 / 120) {
            // one keyframe per change of the shown percent, at the moment it changes
            var values: [CGImage] = [], times: [Double] = [], last = -1
            for (i, v) in frames.values.enumerated() {
                let shown = Int((min(1, max(0, v)) * 100).rounded())
                if shown != last { last = shown; values.append(images[shown]); times.append(Double(i) / Double(frames.values.count - 1)) }
            }
            times.append(1)   // (a discrete animation has one more key time than values)
            text.add(PaceFrames.animation("contents", values, keyTimes: times, span: frames.span, layer: text, discrete: true), forKey: "pace")
        }
        CATransaction.commit()
    }
    static let scale: CGFloat = 3
    static func size(_ font: UIFont) -> CGSize {
        let s = ("100%" as NSString).size(withAttributes: [.font: font])
        return CGSize(width: ceil(s.width) + 6, height: ceil(s.height) + 4)
    }
    @MainActor private static var cache: [String: [CGImage]] = [:]
    /// "0%" … "100%", right-aligned in one size, with the label's soft shadow.
    @MainActor private static func images(_ font: UIFont, _ color: UIColor) -> [CGImage] {
        let key = "\(font.fontName)-\(font.pointSize)-\(color.description)"
        if let hit = cache[key] { return hit }
        let size = size(font), format = UIGraphicsImageRendererFormat(); format.scale = scale; format.opaque = false
        let shadow = NSShadow(); shadow.shadowColor = UIColor(MSBrand.textShadow).withAlphaComponent(0.6); shadow.shadowBlurRadius = 3; shadow.shadowOffset = CGSize(width: 0, height: 1)
        let attributes: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: color, .shadow: shadow]
        let renderer = UIGraphicsImageRenderer(size: size, format: format)
        let made = (0...100).compactMap { i -> CGImage? in
            let label = "\(i)%" as NSString, w = label.size(withAttributes: attributes).width
            return renderer.image { _ in label.draw(at: CGPoint(x: size.width - 3 - w, y: 2), withAttributes: attributes) }.cgImage
        }
        cache[key] = made; return made
    }
}

/// Loading without a spinner (§7): a short swing arc chasing round a faint ring. Drawn once and turned by Core Animation, so it
/// keeps turning while Unity holds the main thread.
struct MSArcRing: UIViewRepresentable {
    var color: Color = .white
    func makeUIView(context: Context) -> ArcRingView { ArcRingView() }
    func updateUIView(_ view: ArcRingView, context: Context) { view.set(color: color) }
}

final class ArcRingView: UIView {
    private let ring = CALayer()
    private var color: Color?
    override init(frame: CGRect) {
        super.init(frame: frame)
        isUserInteractionEnabled = false; isAccessibilityElement = false
        layer.addSublayer(ring)
        NotificationCenter.default.addObserver(self, selector: #selector(spin), name: UIApplication.willEnterForegroundNotification, object: nil)
    }
    required init?(coder: NSCoder) { fatalError() }
    func set(color: Color) {
        guard color != self.color else { return }
        self.color = color
        // the ring at 64 pt inside an 80 pt image, so its glow is not cut off
        let r = ImageRenderer(content: ZStack {
            Circle().stroke(.white.opacity(0.18), lineWidth: 4)
            Circle().trim(from: 0, to: 0.36)
                .stroke(AngularGradient(colors: [color.opacity(0), color, .white], center: .center, startAngle: .degrees(0), endAngle: .degrees(130)),
                        style: StrokeStyle(lineWidth: 5, lineCap: .round))
                .shadow(color: MSBrand.arcWarm.opacity(0.7), radius: 4)
        }.frame(width: 64, height: 64).padding(8))
        r.scale = 3
        ring.contents = r.cgImage; ring.contentsGravity = .resizeAspect
    }
    override func layoutSubviews() {
        super.layoutSubviews()
        CATransaction.begin(); CATransaction.setDisableActions(true)
        let pad = bounds.width * 8 / 64
        ring.bounds = CGRect(x: 0, y: 0, width: bounds.width + pad * 2, height: bounds.height + pad * 2)
        ring.position = CGPoint(x: bounds.midX, y: bounds.midY)
        CATransaction.commit()
        spin()
    }
    override func didMoveToWindow() { super.didMoveToWindow(); spin() }
    @objc private func spin() {
        guard window != nil, ring.animation(forKey: "spin") == nil else { return }
        let a = CABasicAnimation(keyPath: "transform.rotation.z")
        a.fromValue = 0; a.toValue = Double.pi * 2; a.duration = 1.1; a.repeatCount = .infinity; a.isRemovedOnCompletion = false
        ring.add(a, forKey: "spin")
    }
}

extension MSBrand {
    static let arcWarm = Color(hex: "EDB15D")
    /// Royal at the spotlight, Deep Navy, Navy Ink at the edges (§4 background + spotlight).
    static func backdrop(spotlight: UnitPoint = UnitPoint(x: 0.3, y: 0.46), radius: CGFloat = 900) -> some View {
        ZStack {
            LinearGradient(colors: [navyInk, navyDeep, Color(hex: "0B2C86")], startPoint: .top, endPoint: .bottom)
            RadialGradient(colors: [Color(hex: "1D4FB8"), Color(hex: "123A9A").opacity(0.6), .clear], center: spotlight, startRadius: 0, endRadius: radius)
        }
    }
}

extension Color {
    /// This colour moved `amount` of the way to `other` (sRGB).
    func mix(_ other: Color, _ amount: Double) -> Color {
        let a = UIColor(self), b = UIColor(other)
        var (r1, g1, b1, a1, r2, g2, b2, a2): (CGFloat, CGFloat, CGFloat, CGFloat, CGFloat, CGFloat, CGFloat, CGFloat) = (0, 0, 0, 0, 0, 0, 0, 0)
        a.getRed(&r1, green: &g1, blue: &b1, alpha: &a1); b.getRed(&r2, green: &g2, blue: &b2, alpha: &a2)
        let t = CGFloat(amount)
        return Color(red: Double(r1 + (r2 - r1) * t), green: Double(g1 + (g2 - g1) * t), blue: Double(b1 + (b2 - b1) * t), opacity: Double(a1 + (a2 - a1) * t))
    }
}

/// Loading into a match (venue tips, picked 2026-10-25): the venue's key art full screen, a tip card (TENNIS TIP 1/2) with a
/// headline and one line of how to play, and the bar with what is loading and how far. The TV draws it on its 1280×720 canvas;
/// the phone stacks the same pieces upright, with Leave match. The bar is LoadingModel.pace (steady, on Core Animation).
/// ITEM SHOP 12-03 (Adnan: "add to the loading screen into the game and the loading screens in between games that theres a new item shop
/// and to claim their free items"): a navy card with a gold gift, on the boot screen and every match / return loading screen, while any
/// free item in the shop is still unclaimed on this phone (ItemShop).
struct ShopNewsBadge: View {
    var scale: CGFloat = 1
    var body: some View {
        if ItemShop.unclaimedCount > 0 {
            HStack(spacing: 14 * scale) {
                Image(systemName: "gift.fill").font(.system(size: 26 * scale, weight: .bold)).foregroundStyle(MSBrand.navyInk)
                    .frame(width: 54 * scale, height: 54 * scale)
                    .background(MSBrand.gold, in: RoundedRectangle(cornerRadius: 12 * scale, style: .continuous))
                    .overlay(RoundedRectangle(cornerRadius: 12 * scale, style: .continuous).strokeBorder(.white, lineWidth: 2 * scale))
                VStack(alignment: .leading, spacing: 3 * scale) {
                    Text("NEW ITEM SHOP").font(MSLoadingFont.display(17 * scale)).tracking(1.5).foregroundStyle(MSBrand.gold)
                    Text("Claim your free items: Candy Cane gear + cigar").font(MSLoadingFont.body(18 * scale)).foregroundStyle(.white)
                        .lineLimit(2).minimumScaleFactor(0.7)
                    Text("Menu › SHOP").font(MSLoadingFont.body(14 * scale)).foregroundStyle(.white.opacity(0.75))
                }
                Spacer(minLength: 0)
            }
            .padding(.horizontal, 16 * scale).padding(.vertical, 12 * scale)
            .background(LinearGradient(colors: [Color(hex: "1A3FA0"), MSBrand.navyDeep], startPoint: .top, endPoint: .bottom),
                        in: RoundedRectangle(cornerRadius: 16 * scale, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 16 * scale, style: .continuous).strokeBorder(MSBrand.gold, lineWidth: 3 * scale))
            .shadow(color: MSBrand.shadowInk.opacity(0.4), radius: 12 * scale, y: 8 * scale)
            .accessibilityElement(children: .combine).accessibilityIdentifier("loading-shop-news")
        }
    }
}

struct LoadingScreen: View {
    let menu: TennisMenu
    let compact: Bool
    /// Leaving a game (2026-11-19, Adnan: "the same loading screens you get when entering a game"): the same screen runs on its own
    /// model while the Plaza opens again (SportsDisplays.beginExitCover), without the Leave / Retry buttons.
    var model: LoadingModel? = nil
    var returning = false
    private var session: SportsSession { .shared }
    private var loading: LoadingModel { model ?? session.loading }
    private var service: MultiplayerService { menu.online.service }
    private var lobbyLoading: Bool { service.lobby?.phase == .loading }
    private var sport: Sport {
        if lobbyLoading, let s = service.lobby?.sport { return Sport(rawValue: s.rawValue) ?? .tennis }
        if session.sport == "bowling" { return .bowling }
        if session.sport == "baseball" { return .baseball }
        return menu.launch?.sport ?? Sport(rawValue: session.sport) ?? .tennis
    }
    private var venueID: String { lobbyLoading ? service.lobby?.venue ?? (sport == .golf ? session.golfCourse : session.tennisVenue) : (sport == .golf ? session.shownGolfCourse : session.tennisVenue) }
    private var golfCourse: String { MultiplayerLobby.currentGolfVenue(MultiplayerLobby.golfRoundParts(venueID).course) }
    /// The Daily Challenge is loading (PLAY → Daily Challenges): its own screen, not a course's (Adnan 11-15: "should mention
    /// daily challenge, be focused towards daily challenge").
    private var daily: Bool { sport == .golf && !lobbyLoading && (menu.launch?.holeInOne != nil || session.holeInOneDay != 0) }
    static let dailyTitle = "Daily Challenge", dailyKicker = "DAILY CHALLENGE"
    static let dailyFacts = "Hole in one  ·  3 shots  ·  3,000 pts"
    /// "Tropical Resort", "Cliffside", "the lanes".
    private var venueName: String {
        if daily { return Self.dailyTitle }
        switch sport {
        case .golf: return GolfCourseChoice(rawValue: golfCourse)?.title ?? "Cliffside"
        case .bowling: return skin.title
        case .baseball: return "Harbor Park"
        default: return TennisVenueChoice(rawValue: venueID)?.title ?? "Tropical Resort"
        }
    }
    /// The map loading: its sculpted title, colours and loading art (UI OVERHAUL 11-15, board 11).
    private var skin: MapSkin {
        MapSkin.of(sport: sport.rawValue, venue: sport == .bowling ? session.bowlingVenue : sport == .golf ? golfCourse : venueID)
    }
    /// This load's picture (02 Loading art): one of the map's, kept for the whole load.
    private var loadingArt: UIImage? {
        let names = skin.loadingArt
        let pick = Int((loading.started?.timeIntervalSince1970 ?? 0).rounded()) % max(1, names.count)
        return MapSkin.image(names[pick])
    }
    private var modeLine: String {
        if daily { return Self.dailyFacts }
        if sport == .golf { return "Golf · Stroke Play · \(GolfCourseChoice.venueTitle(lobbyLoading || menu.launch?.daily != nil ? venueID : MultiplayerLobby.golfRound(venueID, holes: session.golfHoles, link: session.golfLinkCourses)))" }
        if sport == .bowling { return "Bowling · 10 frames" }
        if sport == .baseball { return "Baseball · \(session.baseballInnings) innings · Harbor Park" }
        if menu.launch?.mode == .training { return "Tennis · Practice · \(venueName)" }
        return "Tennis · Singles · \(venueName)"
    }
    /// The sport's colour on the bar and the percentage: tennis gold, golf green, bowling glow blue.
    private var accent: Color { sport == .golf ? MSBrand.success : sport == .bowling ? MSBrand.glow : sport == .baseball ? Color(hex: "E8692E") : MSBrand.gold }
    /// What the bar says: the venue, or why it is waiting.
    private var line: String {
        let status = loading.statusText
        return loading.phase == .loading && !loading.isStalled && loading.waitingPlayers.isEmpty ? (daily ? "Loading today's challenge…" : "Loading \(venueName)…") : status
    }
    /// The tip card sits left for tip 1 and right for tip 2, the wordmark in the other top corner (the Daily Challenge keeps its
    /// card left, under its title).
    private var cardLeading: Bool { daily || (loading.tipNumber ?? 1) == 1 }
    /// The Daily Challenge in the map's own UI (2026-11-16, Adnan: "use the same UI we use for in game now, but just name it daily
    /// challenge"): DAILY CHALLENGE lettered into the course's sculpted plate where the map's title stands, what it is on a cream
    /// tab under it (the TV intro's DAILY CHALLENGE plate is the same piece: IntroGraphics.ShowWordTitle).
    private func dailyTitle(height: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: height * 0.04) {
            MapPlate(skin: skin, text: Self.dailyKicker, height: height)
            Text(Self.dailyFacts.uppercased()).font(MapFont.bold(height * 0.12)).foregroundStyle(skin.ink).lineLimit(1).minimumScaleFactor(0.6)
                .padding(.horizontal, height * 0.1).padding(.vertical, height * 0.04)
                .background(skin.cream, in: Capsule()).overlay(Capsule().strokeBorder(skin.frame, lineWidth: max(2, height * 0.012)))
                .padding(.leading, height * 0.12)
        }
        .accessibilityElement(children: .combine).accessibilityIdentifier("loading-daily-header")
    }

    var body: some View {
        Group { if compact { phone } else { tv } }
            .accessibilityIdentifier("presentation-loading-card")
    }

    // MARK: TV (1280×720)

    /// Board 11 (Sky Tower loading): the map's loading art full screen inside a rim of its material, the sculpted title lower left,
    /// the players' ready list on the right (usernames only), and a bar along the foot: Loading… 68 %, a slim rail, a short tip.
    private var tv: some View {
        ZStack(alignment: .topLeading) {
            ZStack {
                MSBrand.backdrop()
                if let loadingArt { Image(uiImage: loadingArt).resizable().scaledToFill().mapPushIn() }
            }.frame(width: 1280, height: 720).clipped()
            LinearGradient(stops: [.init(color: .clear, location: 0.55), .init(color: skin.bottom.opacity(0.55), location: 1)], startPoint: .top, endPoint: .bottom)
            Group {
                if daily { dailyTitle(height: 190) } else { MapTitleArt(skin: skin, height: 230) }
            }
            .mapEntrance(delay: 0.15, from: CGSize(width: -60, height: 40)).mapBob()
            .frame(width: 620, height: 270, alignment: .bottomLeading).position(x: 60 + 310, y: 465)
            // (top right: the art keeps that corner clear, and the player under it in view)
            readyList(width: 330).frame(width: 330, height: 330, alignment: .top).position(x: 1280 - 56 - 165, y: 46 + 165)
            // top left (clear of the title and the ready list): the new item shop
            ShopNewsBadge().frame(width: 470).mapEntrance(delay: 0.45, from: CGSize(width: -60, height: 0)).position(x: 60 + 235, y: 46 + 50)
            if needsControls { controls.position(x: 640, y: 300) }
            footBar.mapEntrance(from: CGSize(width: 0, height: 110), scale: 1, tilt: 0).frame(width: 1280, height: 104).position(x: 640, y: 720 - 52)
            // the rim of the map's material round the screen
            RoundedRectangle(cornerRadius: 34, style: .continuous)
                .strokeBorder(LinearGradient(colors: [skin.frame, skin.frameDeep], startPoint: .top, endPoint: .bottom), lineWidth: 14)
                .frame(width: 1280, height: 720)
        }
        .frame(width: 1280, height: 720).clipped()
        .ignoresSafeArea()
        .foregroundStyle(.white)
        .animation(.easeInOut(duration: 0.35), value: loading.tipNumber)
    }

    /// Loading… 68 % · a slim rail in the map's light · the tip's headline (Keep your phone ready).
    private var footBar: some View {
        HStack(spacing: 22) {
            Text(line == "Loading \(venueName)…" || line == "Loading today's challenge…" ? "Loading…" : line)
                .font(MapFont.bold(30)).foregroundStyle(skin.cream).lineLimit(1).minimumScaleFactor(0.5).fixedSize(horizontal: line.count < 24, vertical: false)
                .accessibilityIdentifier("presentation-loading-status")
            MSLoadingPercent(pace: loading.pace, anchor: loading.anchor, font: MapFont.uiBold(30), color: UIColor(skin.cream))
            MSLoadingBar(pace: loading.pace, anchor: loading.anchor, fill: skin.glow, height: 18).frame(maxWidth: .infinity)
            Rectangle().fill(skin.cream.opacity(0.35)).frame(width: 2, height: 46)
            Text(loading.tipTitle ?? "Keep your phone ready").font(MapFont.semi(22)).italic().foregroundStyle(skin.cream)
                .lineLimit(1).minimumScaleFactor(0.6).frame(width: 300, alignment: .leading)
                .id(loading.tipNumber).transition(.opacity)
                .accessibilityIdentifier("loading-tip")
        }
        .padding(.horizontal, 44)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(LinearGradient(colors: [skin.top.opacity(0.94), skin.bottom.opacity(0.98)], startPoint: .top, endPoint: .bottom))
        .overlay(alignment: .top) { Rectangle().fill(skin.frame).frame(height: 4) }
    }

    /// Who is in this match and whether their game is ready: a check, or … while it loads.
    private struct Seat: Identifiable { let id: String; let name: String; let ready: Bool }
    private var seats: [Seat] {
        let localReady = loading.phase != .loading
        let me = MapSkin.playerName(session)
        if let lobby = service.lobby, lobby.competitors.count > 1 {
            return lobby.competitors.map { p in
                let isMe = p.name == me
                return Seat(id: "\(p.seat)", name: p.name, ready: isMe ? localReady : !loading.waitingPlayers.contains(p.name) && localReady)
            }
        }
        var list = [Seat(id: "me", name: me, ready: localReady)]
        if sport == .tennis, !session.opponentName.isEmpty { list.append(Seat(id: "cpu", name: session.opponentName, ready: true)) }
        return list
    }
    private func readyList(width: CGFloat) -> some View {
        let colors: [Color] = [Color(hex: "2F7BEA"), Color(hex: "8F5BE8"), Color(hex: "E3A21A"), Color(hex: "2FB36A")]
        return VStack(spacing: 14) {
            ForEach(Array(seats.prefix(4).enumerated()), id: \.element.id) { i, seat in
                HStack(spacing: 12) {
                    Image(systemName: "person.fill").font(.system(size: 22, weight: .bold)).foregroundStyle(.white)
                        .frame(width: 50, height: 50).background(colors[i % colors.count], in: Circle())
                        .overlay(Circle().strokeBorder(.white, lineWidth: 3))
                    Text(seat.name.uppercased()).font(MapFont.bold(24)).foregroundStyle(skin.ink).lineLimit(1).minimumScaleFactor(0.6)
                    Spacer(minLength: 4)
                    Image(systemName: seat.ready ? "checkmark" : "ellipsis").font(.system(size: 17, weight: .black))
                        .contentTransition(.symbolEffect(.replace))
                        .foregroundStyle(seat.ready ? .white : skin.ink).frame(width: 36, height: 36)
                        .background(seat.ready ? Color(hex: "2FB34E") : skin.cream.mix(skin.ink, 0.12), in: Circle())
                        .overlay(Circle().strokeBorder(.white, lineWidth: 2))
                }
                .padding(.leading, 6).padding(.trailing, 10).frame(height: 62)
                .background(skin.cream, in: Capsule())
                .mapEntrance(delay: 0.3 + Double(i) * 0.12, from: CGSize(width: 70, height: 0), scale: 0.8, tilt: 3)
                .animation(.spring(response: 0.35, dampingFraction: 0.5), value: seat.ready)
                .accessibilityElement(children: .ignore).accessibilityLabel("\(seat.name), \(seat.ready ? "ready" : "loading")")
            }
        }
        .padding(16).frame(width: width)
        .background {
            RoundedRectangle(cornerRadius: 26, style: .continuous).fill(skin.frameDeep).offset(y: 5)
            RoundedRectangle(cornerRadius: 26, style: .continuous).fill(skin.top.opacity(0.92))
            RoundedRectangle(cornerRadius: 26, style: .continuous).strokeBorder(skin.frame, lineWidth: 4)
        }
        .accessibilityIdentifier("loading-ready-list")
    }

    // MARK: Phone (upright)

    /// The phone's loading: the art and the sculpted title on top, the ready list, the bar and the tip, Leave match.
    private var phone: some View {
        GeometryReader { g in
            ZStack(alignment: .top) {
                LinearGradient(colors: [skin.top, skin.bottom], startPoint: .top, endPoint: .bottom).ignoresSafeArea()
                VStack(spacing: 0) {
                    ZStack(alignment: .bottomLeading) {
                        ZStack { MSBrand.backdrop(); if let loadingArt { Image(uiImage: loadingArt).resizable().scaledToFill().mapPushIn() } }
                            .frame(width: g.size.width, height: g.size.height * 0.44).clipped()
                        LinearGradient(colors: [.clear, .clear, skin.top], startPoint: .top, endPoint: .bottom)
                        Group {
                            if daily { dailyTitle(height: 104) } else { MapTitleArt(skin: skin, height: 120) }
                        }
                        .mapEntrance(delay: 0.15, from: CGSize(width: -40, height: 30)).mapBob(amount: 3)
                        .padding(.horizontal, 18).padding(.bottom, 4)
                    }
                    .frame(height: g.size.height * 0.44)
                    .overlay(Rectangle().fill(skin.frame).frame(height: 4), alignment: .bottom)
                    VStack(spacing: 18) {
                        readyList(width: min(360, g.size.width - 44))
                        ShopNewsBadge(scale: 0.82).frame(maxWidth: min(400, g.size.width - 44))
                        Spacer(minLength: 0)
                        VStack(spacing: 10) {
                            HStack {
                                Text(line == "Loading \(venueName)…" || line == "Loading today's challenge…" ? "Loading…" : line)
                                    .font(MapFont.bold(20)).foregroundStyle(skin.cream).lineLimit(2).minimumScaleFactor(0.6)
                                Spacer(minLength: 8)
                                MSLoadingPercent(pace: loading.pace, anchor: loading.anchor, font: MapFont.uiBold(20), color: UIColor(skin.cream))
                            }
                            MSLoadingBar(pace: loading.pace, anchor: loading.anchor, fill: skin.glow, height: 14)
                            Text(loading.tipTitle ?? "Keep your phone ready").font(MapFont.semi(16)).italic().foregroundStyle(skin.cream.opacity(0.9))
                                .frame(maxWidth: .infinity, alignment: .leading).id(loading.tipNumber).transition(.opacity)
                        }
                        .accessibilityElement(children: .combine).accessibilityIdentifier("presentation-loading-status")
                        if !returning { controls }
                    }
                    .padding(.horizontal, 22).padding(.top, 22).padding(.bottom, max(18, g.safeAreaInsets.bottom))
                }
            }
            .ignoresSafeArea()
            .foregroundStyle(.white)
            .animation(.easeInOut(duration: 0.35), value: loading.tipNumber)
        }
    }

    // MARK: Pieces

    /// TENNIS TIP 1/2 · phone icon · headline in gold · one line of how to play.
    private func tipCard(width: CGFloat?) -> some View {
        let tv = width != nil
        return HStack(alignment: .center, spacing: tv ? 18 : 14) {
            RoundedRectangle(cornerRadius: tv ? 12 : 10, style: .continuous)
                .fill(LinearGradient(colors: [MSBrand.lift, MSBrand.royal], startPoint: .top, endPoint: .bottom))
                .overlay(Image(systemName: "iphone").font(.system(size: tv ? 30 : 24, weight: .bold)).foregroundStyle(.white))
                .overlay(RoundedRectangle(cornerRadius: tv ? 12 : 10, style: .continuous).strokeBorder(.white.opacity(0.35), lineWidth: 1.5))
                .frame(width: tv ? 60 : 48, height: tv ? 60 : 48)
            VStack(alignment: .leading, spacing: tv ? 6 : 4) {
                Text(loading.tipTitle ?? "").font(MSLoadingFont.display(tv ? 30 : 22)).foregroundStyle(MSBrand.gold).lineLimit(1).minimumScaleFactor(0.7)
                Text(loading.tip ?? "").font(MSLoadingFont.body(tv ? 19 : 15)).foregroundStyle(.white).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, tv ? 22 : 16).padding(.top, tv ? 26 : 22).padding(.bottom, tv ? 20 : 16)
        .background(LinearGradient(colors: [Color(hex: "1A3FA0"), MSBrand.navyDeep], startPoint: .top, endPoint: .bottom),
                    in: RoundedRectangle(cornerRadius: tv ? 16 : 14, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: tv ? 16 : 14, style: .continuous).strokeBorder(.white, lineWidth: tv ? 4 : 3))
        .shadow(color: MSBrand.shadowInk.opacity(0.43), radius: 14, y: 11)
        .overlay(alignment: .topLeading) {
            Text("\(daily ? "DAILY" : sport.title) TIP \(loading.tipNumber ?? 1)/\(LoadingModel.tipsPerLoad)")
                .font(MSLoadingFont.display(tv ? 14 : 12)).tracking(0.5).foregroundStyle(MSBrand.navyInk)
                .padding(.horizontal, 12).padding(.vertical, 4)
                .background(MSBrand.gold, in: Capsule()).overlay(Capsule().strokeBorder(.white, lineWidth: 2))
                .offset(x: tv ? 18 : 14, y: tv ? -14 : -12)
        }
        .accessibilityElement(children: .combine).accessibilityIdentifier("loading-tip")
    }

    /// "Loading Tropical Resort…" and the percentage over the bar.
    private func bar(labelSize: CGFloat, height: CGFloat) -> some View {
        VStack(spacing: height * 0.6) {
            HStack(alignment: .center) {
                Text(line).font(MSLoadingFont.display(labelSize)).lineLimit(1).minimumScaleFactor(0.6)
                    .shadow(color: MSBrand.textShadow.opacity(0.6), radius: 4, y: 1)
                Spacer(minLength: 10)
                MSLoadingPercent(pace: loading.pace, anchor: loading.anchor, font: MSLoadingFont.uiDisplay(labelSize), color: UIColor(accent))
            }
            MSLoadingBar(pace: loading.pace, anchor: loading.anchor, fill: accent, height: height)
        }
        .accessibilityElement(children: .combine).accessibilityIdentifier("presentation-loading-status")
    }

    /// Leave / Retry / Keep waiting. The phone always offers Leave match; the TV shows them only when there is a decision.
    private var needsControls: Bool {
        !returning && (loading.isStalled || loading.phase == .failed || (session.multiplayerMatchID != nil || lobbyLoading) && service.loadingNeedsDecision)
    }
    private var controls: some View {
        HStack(spacing: 16) {
            if session.multiplayerMatchID != nil || lobbyLoading {
                if service.loadingNeedsDecision {
                    IslandAction(title: "Keep waiting", focused: menu.isFocused("net-wait"), primary: true, compact: true) { menu.online.select("net-wait", menu: menu) }
                }
                // (straight to the action: menu.tap goes through the focus grid, which has none of these once the menu has left its
                // online screens, as it does for a match started from the Plaza; the tap then did nothing, 11-30)
                IslandAction(title: "Leave match", focused: menu.isFocused("net-leave"), compact: true) { menu.online.select("net-leave", menu: menu) }
            } else {
                IslandAction(title: "Leave match", focused: menu.isFocused("loadingBack"), compact: true) { menu.tap("loadingBack") }
                if loading.isStalled || loading.phase == .failed {
                    IslandAction(title: "Retry", focused: menu.isFocused("loadingRetry"), primary: true, compact: true) { menu.tap("loadingRetry") }
                }
            }
        }
    }
    static func label(_ launch: MenuLaunch, _ opponent: TennisOpponent?) -> String {
        launch.sport == .golf ? (GolfCourseChoice(rawValue: SportsSession.shared.golfCourse)?.title ?? "Cliffside") : (TennisVenueChoice(rawValue: SportsSession.shared.tennisVenue)?.title ?? "Tropical Resort")
    }
}


extension TennisMenu {
    /// A readable name for a menu item, for the phone remote.
    static func label(for id: String) -> String {
        if id.hasPrefix("home-emote-") { return TennisMenu.homeEmoteName(String(id.dropFirst(11))) }
        if id.hasPrefix("sport-"), let s = Sport(rawValue: String(id.dropFirst(6))) { return s.title.capitalized }
        if id.hasPrefix("tab-"), let t = SettingsTab(rawValue: String(id.dropFirst(4))) { return "Settings · \(t.title)" }
        if id.hasPrefix("lk-") { return lockerLabel(id) }
        if id.hasPrefix("map-"), let v = TennisVenueChoice(rawValue: String(id.dropFirst(4))) { return v.title }
        if id.hasPrefix("rival"), let r = Int(id.dropFirst(5)) {
            let o = TennisCampaign.draw[r]
            return TennisCampaign.shared.unlocked(r) ? "Exhibition · \(o.name)" : "Exhibition · Locked"
        }
        switch id {
        case "homeCampaign": return "Campaign"
        case "store": return "Store · Coming soon"
        case "campaignPlay": return "Play Round"
        case "quickOpponent": return "Opponent"
        case "quickDifficulty": return "Difficulty"
        case "quickLength": return "Match length"
        case "quickStart": return "Start Match"
        case "homePlay": return "Play with Friends"
        case "partySolo": return "Single Player"; case "calibration": return "Calibration"
        case "partyMultiplayer": return "Multiplayer"
        case "partyOnline": return "Online"
        case "partyLocal": return "Local"
        case "partyNearby": return "Join a Friend"
        case "partyLocalGolf": return "Golf · Pass the Phone"
        case "partyLocalTennis": return "Tennis · Two Phones"
        case "partyNearbyTennis": return "Tennis with a friend nearby"
        case "partyCastGolf": return "Golf · This Phone Is the Screen"
        case "partyCastBowling": return "Bowling · This Phone Is the Screen"
        case "localPlayers2", "localPlayers3", "localPlayers4": return "\(id.dropFirst("localPlayers".count)) Players"
        case "onlineQuick": return "Quick Match"
        case "homeInvite": return "Play with Friends"
        case "homeEmotes": return "Emotes"
        case "betaFeedback": return "Feedback"
        case "loadingBack": return "Back to Home"; case "loadingRetry": return "Retry loading"
        case "play": return "Play"; case "character": return "Locker"; case "settings": return "Settings"
        case "howto": return "How to play"; case let g where g.hasPrefix("guide-"): return GuideDeck(rowID: g)?.title ?? "Guide"; case "tutorial": return "Tutorial"; case "replayTutorial": return "Replay tutorial"
        case "campaign": return "Island Circuit"; case "training": return "Training court"; case "exhibition": return "Exhibition"
        case "round": return "Play Cliffside"; case "golfCampaign": return "Golf campaign · coming soon"; case "golfTraining": return "Driving range · coming soon"
        case "nextPage", "nextCard": return "Next"; case "prev": return "Previous"; case "randomize": return "Randomize"; case "reset": return "Kit colours"
        default:
            let s = SportsSession.shared
            let p = s.players.indices.contains(s.playerIndex) ? s.players[s.playerIndex] : nil
            let (label, value) = SettingsScreen.describe(id, s, p)
            if label != id { return "\(label): \(value)" }
            switch id {
            case "body": return "Body: \(p?.standardFemale == true ? "Female" : "Male")"
            case "skin": return "Skin: \(TennisMenu.skinTones[p?.standardSkin ?? 2])"
            case "shirt": return "Shirt: \((p?.outfitName("shirt") ?? "Kit colour"))"
            case "shorts": return "\(TennisMenu.shared.lockerBottomName): \((p?.outfitName("shorts") ?? "Kit colour"))"
            case "accent": return "Bands: \((p?.outfitName("accent") ?? "Kit colour"))"
            case "racket": return "Racket: \((p?.outfitName("racket") ?? "Kit colour"))"
            default: return id.prefix(1).uppercased() + id.dropFirst()
            }
        }
    }
}
