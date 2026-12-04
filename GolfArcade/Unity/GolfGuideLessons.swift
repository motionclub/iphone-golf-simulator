import AVFoundation
import SwiftUI
import UIKit

/// Settings › Guide › How to Play Golf, 12-04: the full-screen Wii-style lessons Adnan approved (work/guide-cards-1203/
/// codex-golf-guide/art/full-screen, cards 3 and 6 refitted 12-04). One idea per screen: a big italic headline with its gold words,
/// one plain line, and a demonstration made only from real game captures (the prototype's art, rendered frame for frame to
/// GuideArt/guide-golf-NN-{phone,tv}: HEVC-with-alpha loops for the moving ones, HEIC stills for the rest, so the screen's own
/// brand field shows through exactly as in the prototype).
struct GolfGuideLesson: Identifiable, Equatable {
    let id: String
    let lead: String, gold: String, trail: String
    let instruction: String
    let detail: [String]
    let animated: Bool
    var number: Int { (GolfGuideLesson.all.firstIndex(of: self) ?? 0) + 1 }
    var headline: String { lead + gold + trail }

    static let all: [GolfGuideLesson] = [
        .init(id: "gl-hole", lead: "Get the ball in the ", gold: "hole.", trail: "", instruction: "Fewest swings wins.",
              detail: ["Each hole has a par. Your score shows against it: E, +1, −1.",
                       "The lowest total after the last hole wins."], animated: true),
        .init(id: "gl-grip", lead: "Your phone is ", gold: "your club.", trail: "", instruction: "Hold it in both hands, like a golf club.",
              detail: ["Stand side-on to the screen, like a golfer at the ball.",
                       "Keep the screen facing you through the swing."], animated: false),
        .init(id: "gl-aim", lead: "", gold: "Slide", trail: " to aim.", instruction: "The arrow points where the ball will go.",
              detail: ["Slide the stick left or right, or tap its arrows.",
                       "Slide up to fly the camera up the hole."], animated: true),
        .init(id: "gl-club", lead: "Tap the arrows to ", gold: "change club.", trail: "", instruction: "Big club goes far. Small club goes short.",
              detail: ["Driver 240 yd down to Lob Wedge 50 yd.",
                       "The game starts you on a club that reaches the target."], animated: true),
        .init(id: "gl-swing", lead: "Tap, ", gold: "then swing!", trail: "", instruction: "When it says SWING!, swing your phone like a club.",
              detail: ["Tap the button again before contact to cancel.",
                       "Line up first: changing aim or club resets the swing."], animated: true),
        .init(id: "gl-power", lead: "Swing back more to ", gold: "hit it farther.", trail: "", instruction: "Small swing, short shot. Big swing, long shot.",
              detail: ["Hip-high is about half power; up behind you is full.",
                       "Swinging harder through the ball adds no distance."], animated: false),
        .init(id: "gl-strike", lead: "Smooth and steady ", gold: "= PERFECT!", trail: "", instruction: "Swing smooth. Don’t twist the phone.",
              detail: ["Twisting the phone bends the ball left or right.",
                       "Strikes are graded PERFECT!, GREAT!, GOOD or THIN."], animated: false),
        .init(id: "gl-wind", lead: "Watch ", gold: "the wind.", trail: "", instruction: "The arrow shows which way the wind pushes your ball.",
              detail: ["The badge shows the speed in mph.",
                       "Into the wind, take one more club."], animated: false),
        .init(id: "gl-putt", lead: "On the green, ", gold: "putt gently.", trail: "", instruction: "Tap the button, then a small, soft swing.",
              detail: ["The slope grid shows which way the ball will break.",
                       "A short putt needs only a short rock of the phone."], animated: true),
    ]

    /// The deck the Settings guide pages through (ids, paging and tests stay on HowToCard).
    static var cards: [HowToCard] {
        all.map { HowToCard(id: $0.id, title: $0.headline, steps: [$0.instruction] + $0.detail, art: .golfSwing, icon: "figure.golf") }
    }

    func media(tv: Bool) -> URL? {
        let name = String(format: "guide-golf-%02d-%@", number, tv ? "tv" : "phone")
        return Bundle.main.url(forResource: name, withExtension: animated ? "mov" : "heic")
    }
}

struct GolfGuideScreen: View {
    let menu: TennisMenu
    let compact: Bool
    var body: some View {
        let lessons = GolfGuideLesson.all
        let index = min(menu.howToPage, lessons.count - 1)
        let lesson = lessons[index], last = index == lessons.count - 1
        ZStack {
            GolfGuideField(compact: compact)
            if compact { phone(lesson, index: index, last: last) } else { tv(lesson, index: index, last: last) }
        }
        .foregroundStyle(.white)
        .preferredColorScheme(.dark)
        .accessibilityIdentifier("guide-card-\(lesson.id)")
    }

    // MARK: phone: header, copy, the demonstration filling the middle, progress, back + Next.
    private func phone(_ lesson: GolfGuideLesson, index: Int, last: Bool) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            GolfGuideBrand(compact: true).padding(.horizontal, 24).padding(.top, 8)
            VStack(alignment: .leading, spacing: 0) {
                GolfGuideCount(index: index, count: GolfGuideLesson.all.count, size: 13).padding(.bottom, 10)
                GolfGuideHeadline(lesson: lesson, size: 46).fixedSize(horizontal: false, vertical: true)
                Text(lesson.instruction).font(MotionBrand.font(.medium, 19)).foregroundStyle(GolfGuideField.muted)
                    .lineSpacing(2).fixedSize(horizontal: false, vertical: true).padding(.top, 13)
            }
            .padding(.horizontal, 24).padding(.top, 14)
            GolfGuideArt(url: lesson.media(tv: false), animated: lesson.animated).id(lesson.id)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            VStack(spacing: 12) {
                GolfGuideProgress(index: index, count: GolfGuideLesson.all.count)
                HStack(spacing: 12) {
                    GolfGuideBack(size: 48, focused: menu.isFocused("prev")) { menu.tap("prev") }
                        .opacity(index == 0 ? 0.35 : 1).disabled(index == 0)
                    GolfGuideNext(title: last ? "Done" : "Next", height: 48, size: 22, focused: menu.isFocused(last ? "back" : "nextPage")) {
                        menu.tap(last ? "back" : "nextPage")
                    }
                }
            }
            .padding(.horizontal, 24).padding(.bottom, 14)
        }
    }

    // MARK: TV: copy on the left, the demonstration filling the right, the nav row along the bottom.
    private func tv(_ lesson: GolfGuideLesson, index: Int, last: Bool) -> some View {
        GeometryReader { geo in
            ZStack(alignment: .topLeading) {
                GolfGuideArt(url: lesson.media(tv: true), animated: lesson.animated).id(lesson.id)
                    .frame(width: geo.size.width * 0.61, height: geo.size.height)
                    .position(x: geo.size.width * (0.39 + 0.61 / 2), y: geo.size.height / 2)
                VStack(alignment: .leading, spacing: 0) {
                    GolfGuideBrand(compact: false).fixedSize()
                    Spacer(minLength: 0)
                    GolfGuideCount(index: index, count: GolfGuideLesson.all.count, size: 17).padding(.bottom, 14)
                    GolfGuideHeadline(lesson: lesson, size: 74).fixedSize(horizontal: false, vertical: true)
                    Text(lesson.instruction).font(MotionBrand.font(.medium, 27)).foregroundStyle(GolfGuideField.muted)
                        .fixedSize(horizontal: false, vertical: true).padding(.top, 22)
                    Spacer(minLength: 0)
                    HStack(spacing: 22) {
                        GolfGuideBack(size: 58, focused: menu.isFocused("prev")) { menu.tap("prev") }
                            .opacity(index == 0 ? 0.35 : 1).disabled(index == 0)
                        GolfGuideProgress(index: index, count: GolfGuideLesson.all.count).frame(maxWidth: 300)
                    }
                    HStack(spacing: 18) {
                        if !last {
                            GolfGuideGhost(title: "Back", focused: menu.isFocused("back")) { menu.tap("back") }
                        }
                        GolfGuideNext(title: last ? "Done" : "Next", height: 58, size: 25, focused: menu.isFocused(last ? "back" : "nextPage")) {
                            menu.tap(last ? "back" : "nextPage")
                        }.frame(width: 240)
                    }.padding(.top, 18)
                }
                .frame(width: geo.size.width * 0.34, alignment: .leading)
                .padding(.leading, 56).padding(.vertical, 36)
            }
        }
    }
}

/// The prototype's field: Deep Navy into Royal with a Bright bloom where the demonstration sits, plus the faint diagonal bands.
private struct GolfGuideField: View {
    let compact: Bool
    static let muted = Color(hex: "D3E5FF")
    var body: some View {
        ZStack {
            MotionBrand.navyInk
            RadialGradient(stops: [.init(color: MotionBrand.bright, location: 0), .init(color: MotionBrand.royal, location: compact ? 0.46 : 0.39),
                                   .init(color: MotionBrand.navyInk, location: 1)],
                           center: compact ? UnitPoint(x: 0.65, y: 0.58) : UnitPoint(x: 0.72, y: 0.39), startRadius: 0, endRadius: compact ? 620 : 1100)
            Canvas { ctx, size in
                // repeating-linear-gradient(122deg, transparent 0 132px, #00164832 133px 240px)
                let angle = 122.0 * .pi / 180, period: CGFloat = 240
                let span = size.width + size.height
                ctx.translateBy(x: size.width / 2, y: size.height / 2)
                ctx.rotate(by: .radians(angle - .pi / 2))
                var x = -span
                while x < span {
                    ctx.fill(Path(CGRect(x: x + 133, y: -span, width: 107, height: span * 2)), with: .color(Color(hex: "001648").opacity(0.2)))
                    x += period
                }
            }
        }
        .ignoresSafeArea().allowsHitTesting(false).accessibilityHidden(true)
    }
}

private struct GolfGuideBrand: View {
    let compact: Bool
    var body: some View {
        if compact {
            VStack(alignment: .leading, spacing: 2) {
                wordmark(19)
                Text("How to Play Golf").font(MotionBrand.font(.semiBold, 15)).foregroundStyle(GolfGuideField.muted)
            }
        } else {
            HStack(spacing: 20) {
                wordmark(31)
                Rectangle().fill(.white.opacity(0.4)).frame(width: 1, height: 32)
                Text("How to Play Golf").font(MotionBrand.font(.semiBold, 25))
            }
        }
    }
    private func wordmark(_ size: CGFloat) -> some View {
        (Text("Motion") + Text("Sports").foregroundColor(MotionBrand.gold)).font(MotionBrand.font(.extraBoldItalic, size))
            .shadow(color: MotionBrand.textShadow, radius: 0, y: 3)
    }
}

private struct GolfGuideCount: View {
    let index: Int, count: Int
    let size: CGFloat
    var body: some View {
        (Text(String(format: "LESSON %02d ", index + 1)) + Text(String(format: "/ %02d", count)).foregroundColor(.white.opacity(0.7)))
            .font(MotionBrand.font(.extraBold, size)).tracking(size * 0.13).foregroundStyle(MotionBrand.gold)
            .accessibilityLabel("Lesson \(index + 1) of \(count)")
    }
}

/// The headline at the prototype's tight leading (0.95): SwiftUI's Text can't set line height below the font's, so a UILabel draws it.
private struct GolfGuideHeadline: UIViewRepresentable {
    let lesson: GolfGuideLesson
    let size: CGFloat
    var minimumScale: CGFloat = 0.7
    func makeUIView(context: Context) -> UILabel {
        let label = UILabel()
        label.numberOfLines = 0
        label.adjustsFontSizeToFitWidth = false
        label.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        label.accessibilityTraits = .header
        return label
    }
    func updateUIView(_ label: UILabel, context: Context) { label.attributedText = text(size) }
    func sizeThatFits(_ proposal: ProposedViewSize, uiView label: UILabel, context: Context) -> CGSize? {
        let width = proposal.width ?? 360
        // shrink in steps until the headline fits the height offered (long headlines on a small phone)
        var s = size
        while true {
            let t = text(s)
            let fit = t.boundingRect(with: CGSize(width: width, height: .greatestFiniteMagnitude), options: [.usesLineFragmentOrigin, .usesFontLeading], context: nil)
            if let h = proposal.height, fit.height > h, s > size * minimumScale { s -= 2; continue }
            if s != size { DispatchQueue.main.async { label.attributedText = t } }
            return CGSize(width: width, height: ceil(fit.height) + s * 0.07)
        }
    }
    private func text(_ s: CGFloat) -> NSAttributedString {
        MotionBrand.register()
        let font = UIFont(name: "Kanit-ExtraBoldItalic", size: s) ?? .systemFont(ofSize: s, weight: .heavy)
        let paragraph = NSMutableParagraphStyle()
        paragraph.minimumLineHeight = s * 0.98; paragraph.maximumLineHeight = s * 0.98
        let shadow = NSShadow(); shadow.shadowColor = UIColor(MotionBrand.textShadow); shadow.shadowOffset = CGSize(width: 0, height: s * 0.065); shadow.shadowBlurRadius = 0
        let base: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: UIColor.white, .paragraphStyle: paragraph, .shadow: shadow, .baselineOffset: -s * 0.08]
        let out = NSMutableAttributedString(string: lesson.lead, attributes: base)
        var gold = base; gold[.foregroundColor] = UIColor(MotionBrand.gold)
        out.append(NSAttributedString(string: lesson.gold, attributes: gold))
        out.append(NSAttributedString(string: lesson.trail, attributes: base))
        return out
    }
}

private struct GolfGuideProgress: View {
    let index: Int, count: Int
    var body: some View {
        HStack(spacing: 6) {
            ForEach(0..<count, id: \.self) { i in
                Capsule().fill(i == index ? MotionBrand.gold : i < index ? MotionBrand.gold.opacity(0.56) : Color(hex: "D3E5FF").opacity(0.33))
                    .frame(height: i == index ? 6 : 3)
            }
        }.frame(height: 8).accessibilityHidden(true)
    }
}

private struct GolfGuideBack: View {
    let size: CGFloat
    var focused = false
    let action: () -> Void
    var body: some View {
        Button(action: action) {
            Image(systemName: "chevron.left").font(.system(size: size * 0.36, weight: .heavy)).foregroundStyle(.white)
                .frame(width: size, height: size)
                .background(Color(hex: "061A4B").opacity(0.9), in: Circle())
                .overlay(Circle().strokeBorder(.white.opacity(0.4), lineWidth: 1))
        }
        .buttonStyle(.plain)
        .overlay(Circle().strokeBorder(MotionBrand.glow, lineWidth: 4).padding(-6).opacity(focused ? 1 : 0))
        .accessibilityLabel("Previous lesson").accessibilityIdentifier("guide-prev")
    }
}

private struct GolfGuideNext: View {
    let title: String
    let height: CGFloat, size: CGFloat
    var focused = false
    let action: () -> Void
    var body: some View {
        Button(action: action) {
            HStack(spacing: 15) {
                Text(title).font(MotionBrand.font(.extraBoldItalic, size))
                Image(systemName: "chevron.right").font(.system(size: size * 0.6, weight: .heavy))
            }
            .foregroundStyle(MotionBrand.navyInk)
            .frame(maxWidth: .infinity).frame(height: height)
            .background(MotionBrand.gold, in: Capsule())
            .background(Color(hex: "A97210"), in: Capsule().offset(y: 4))
        }
        .buttonStyle(.plain)
        .overlay(Capsule().strokeBorder(MotionBrand.glow, lineWidth: 4).padding(-6).opacity(focused ? 1 : 0))
        .accessibilityLabel(title).accessibilityIdentifier("guide-next")
    }
}

private struct GolfGuideGhost: View {
    let title: String
    var focused = false
    let action: () -> Void
    var body: some View {
        Button(action: action) {
            Text(title).font(MotionBrand.font(.extraBoldItalic, 22)).foregroundStyle(.white).padding(.horizontal, 26).frame(height: 54)
                .overlay(Capsule().strokeBorder(.white.opacity(0.5), lineWidth: 1.5))
        }
        .buttonStyle(.plain)
        .overlay(Capsule().strokeBorder(MotionBrand.glow, lineWidth: 4).padding(-6).opacity(focused ? 1 : 0))
        .accessibilityIdentifier("guide-back")
    }
}

/// The lesson's demonstration: a transparent still, or a transparent HEVC loop, fitted to the space it has.
private struct GolfGuideArt: View {
    let url: URL?
    let animated: Bool
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    var body: some View {
        if let url {
            if animated {
                GolfGuideLoop(url: url, playing: !reduceMotion)
            } else if let image = UIImage(contentsOfFile: url.path) {
                Image(uiImage: image).resizable().scaledToFit()
            }
        }
    }
}

private struct GolfGuideLoop: UIViewRepresentable {
    let url: URL
    var playing = true
    final class PlayerView: UIView {
        override static var layerClass: AnyClass { AVPlayerLayer.self }
        var looper: AVPlayerLooper?
        var player: AVQueuePlayer?
    }
    func makeUIView(context: Context) -> PlayerView {
        let view = PlayerView()
        view.backgroundColor = .clear
        view.isOpaque = false
        let player = AVQueuePlayer()
        player.isMuted = true
        player.preventsDisplaySleepDuringVideoPlayback = false
        view.looper = AVPlayerLooper(player: player, templateItem: AVPlayerItem(url: url))
        view.player = player
        let layer = view.layer as! AVPlayerLayer
        layer.pixelBufferAttributes = [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA]
        layer.isOpaque = false
        layer.backgroundColor = UIColor.clear.cgColor
        layer.player = player
        layer.videoGravity = .resizeAspect
        if playing { player.play() }
        return view
    }
    func updateUIView(_ view: PlayerView, context: Context) { if playing { view.player?.play() } else { view.player?.pause() } }
    static func dismantleUIView(_ view: PlayerView, coordinator: ()) { view.player?.pause(); view.looper = nil }
}
