import SwiftUI
import UIKit

/// A reading from the game, in the same club order and map projection as the TV HUD.
struct GolfControllerReading: Codable {
    struct PartyPlayer: Codable, Identifiable {
        var seat: Int; var name: String; var controlled: Bool; var canEmote: Bool; var emotes: [String]
        var id: Int { seat }
    }
    struct Party: Codable {
        var turn: Int; var shotID: Int64; var player: String; var outcome: String; var phase: String
        var myTurn: Bool; var shared: Bool; var putt: Bool
        var resultSeconds: Double; var carry: Double; var roll: Double; var apex: Double; var total: Double
        var players: [PartyPlayer]
        /// Golf together (12-02): everyone plays at once; `watching` names whom this phone watches once holed out ("" while it plays);
        /// `shotClock` the seconds left to strike this phone's shot.
        var together: Bool? = nil; var watching: String? = nil; var shotClock: Double? = nil
    }
    var party: Party?
    struct Point: Codable { var x: Double; var y: Double }
    var hole: Int
    var name: String
    var par: Int
    var yards: Double
    var wind: Double
    var windDegrees: Double
    var clubIndex: Int
    var clubName: String
    var clubYards: Double
    var aimDegrees: Double
    var ball: Point?
    var pin: Point?
    var landing: Point?
    var path: [Point]?
    var reach: [Point]?
    /// A putt's meter marks (25/50/75/100 %) where each rolls the ball, and their feet.
    var targets: [Point]?
    var targetLabels: [String]?
    var mapImage: String?
    var direction: Point?

    static let waiting = Self(hole: 0, name: "CONNECTING", par: 0, yards: 0, wind: 0, windDegrees: 0,
                              clubIndex: 0, clubName: "Driver", clubYards: 240, aimDegrees: 0)
    #if DEBUG
    static let reference = Self(hole: 21, name: "Obsidian Slab", par: 3, yards: 166, wind: 7, windDegrees: 90,
                                clubIndex: 7, clubName: "Lob Wedge", clubYards: 50, aimDegrees: -3)
    #endif
    /// A putt's feet to the cup.
    var puttFeet: Double { yards * 3 }
    var aimLabel: String {
        abs(aimDegrees) < 0.5 ? "STRAIGHT" : "\(Int(abs(aimDegrees).rounded()))° \(aimDegrees < 0 ? "LEFT" : "RIGHT")"
    }
}

private enum GolfControllerStyle {
    static let blue = Color(hex: "008AF5"), ink = Color(hex: "005AB5")
    static let yellow = Color(hex: "FFD300")
    static let amber = Color(hex: "F2A81D"), green = Color(hex: "00C92C")
    static func font(_ size: CGFloat) -> Font { ClubFonts.font(.ui, size: size, weight: 900, width: nil) }
}

/// Reuses the supplied illustration as an art atlas. All controls and labels are live SwiftUI.
private enum GolfControllerArtwork {
    static let atlas: UIImage? = {
        guard let url = Bundle.main.url(forResource: "golf-controller-artwork", withExtension: "png") else { return nil }
        return UIImage(contentsOfFile: url.path)
    }()
    static func sprite(_ rect: CGRect) -> UIImage? {
        guard let cg = atlas?.cgImage?.cropping(to: rect) else { return nil }
        return UIImage(cgImage: cg)
    }
    static let club = sprite(CGRect(x: 127, y: 603, width: 99, height: 108))
    #if DEBUG
    static let referenceMap = sprite(CGRect(x: 23, y: 232, width: 417, height: 296))
    #endif
}

/// Bold white type with the blue outline from the supplied controller reference.
private struct GolfControllerText: View {
    let text: String
    var size: CGFloat
    var stroke: CGFloat = 3
    var lines: Int? = nil
    private var label: some View { Text(text).lineLimit(lines).minimumScaleFactor(0.6) }
    var body: some View {
        ZStack {
            ForEach(0..<8, id: \.self) { i in
                label.offset(x: cos(Double(i) * .pi / 4) * stroke,
                                  y: sin(Double(i) * .pi / 4) * stroke + 1)
                    .foregroundStyle(GolfControllerStyle.ink)
            }
            label.foregroundStyle(.white)
        }
        .font(GolfControllerStyle.font(size)).multilineTextAlignment(.center).lineSpacing(-3)
        .fixedSize(horizontal: false, vertical: true)
        .accessibilityElement(children: .ignore).accessibilityLabel(text.replacingOccurrences(of: "\n", with: " "))
    }
}

/// The wind vane drawn through an aim pad: a shaft with an arrowhead at the top (rotated to the way the wind blows).
struct GolfPadWindVane: Shape {
    func path(in r: CGRect) -> Path {
        var p = Path()
        let shaft = r.width * 0.28, head = min(r.height * 0.3, r.width * 1.1)
        p.addRoundedRect(in: CGRect(x: r.midX - shaft / 2, y: r.minY + head * 0.8, width: shaft, height: r.height - head * 0.8), cornerSize: CGSize(width: shaft / 2, height: shaft / 2))
        p.move(to: CGPoint(x: r.midX, y: r.minY))
        p.addLine(to: CGPoint(x: r.maxX, y: r.minY + head))
        p.addLine(to: CGPoint(x: r.minX, y: r.minY + head))
        p.closeSubpath()
        return p
    }
}

/// The classic aim joystick's sizes and reading (GolfPhoneController.aimStick).
enum GolfAimStick {
    /// The round pad's own size, its centre, and the thumb travel for the knob's full 48 points.
    static let padSize: CGFloat = 156
    static let padCentre = CGPoint(x: 78, y: 78)
    static let padReach: CGFloat = 48
    /// Closer to the centre than this, the drag leaves the aim alone (the thumb is still on the knob).
    static let deadZone: CGFloat = 10
    /// The TV controller's panel draws the pad at this scale, a little above the panel's middle (room for the reading below it).
    static let panelScale: CGFloat = 1.75
    static let panelLift: CGFloat = -16
    static var panelReach: CGFloat { padReach * panelScale }

    struct Reading: Equatable { var across: Double; var forward: Double; var knob: CGSize }
    /// The aim for a thumb at `location`: the unit direction from `centre` (+across right, +forward up the course) and the knob's
    /// offset (pad points, at most 48). Nil inside the dead zone.
    static func read(_ location: CGPoint, centre: CGPoint, reach: CGFloat) -> Reading? {
        let dx = location.x - centre.x, dy = location.y - centre.y
        let distance = hypot(dx, dy)
        guard distance > deadZone, reach > 0 else { return nil }
        let length = min(reach, distance) / reach * padReach
        return Reading(across: Double(dx / distance), forward: Double(-dy / distance),
                       knob: CGSize(width: dx / distance * length, height: dy / distance * length))
    }
    /// The aerial button: up to the full aerial view, or back down to the golfer.
    static func toggledLook(_ look: Double) -> Double { look > 0.5 ? 0 : 1 }

    // 12-02 (Adnan on the phone build: "the joystick on golf moves waaay too drastically ... cannot zoom up in the air like i should
    // be able to by sliding up on the joystick. the trackpad had a good sensitivity when aiming"): while aiming, the stick works like
    // the 11-24 trackpad again. The thumb's movement nudges the aim (pointerGain per point, not the angle from the centre), and a
    // mostly vertical slide flies the camera up into the aerial view and back down. The knob still follows the thumb; the result
    // screen's menu ring keeps the plain angle reading.
    /// How far one point of thumb travel moves the aim's unit direction: about 0.2° per point (the trackpad's 11-16 gain).
    static let pointerGain: CGFloat = 0.0035
    /// Each drag is sorted once, after this much travel: mostly vertical is a look slide, anything else aims, for the rest of it.
    /// (12-08, "make it easier to aim the joystick": 14 points and clearly vertical, 1.8× the sideways travel, so a diagonal aim
    /// drag no longer flies the camera up instead of turning the shot; it was 12 points and 1.15×)
    static let decideAfter: CGFloat = 14
    static let lookSteepness: CGFloat = 1.8
    enum Axis { case aim, look }
    static func axis(translation t: CGSize) -> Axis? {
        guard hypot(t.width, t.height) >= decideAfter else { return nil }
        return abs(t.height) > abs(t.width) * lookSteepness ? .look : .aim
    }
    /// A whole climb, golfer to full aerial view, in points of slide (the trackpad's 11-24 values).
    static let panelLookRange: CGFloat = 110
    static let padLookRange: CGFloat = 70
    /// The look (0 at the golfer, 1 the full aerial view) after sliding `dy` points (up is negative) from `start`.
    static func look(start: Double, dy: CGFloat, range: CGFloat) -> Double {
        max(0, min(1, start - Double(dy / max(1, range))))
    }
    /// A quick, mostly vertical flick at the end of a look slide goes all the way up (true) or back down (false).
    static func flick(translation t: CGSize, velocity v: CGSize) -> Bool? {
        guard abs(t.height) >= decideAfter, abs(t.height) > abs(t.width) * 1.6, abs(v.height) >= 200,
              (v.height < 0) == (t.height < 0) else { return nil }
        return t.height < 0
    }
    /// Pointer acceleration (12-08, easier aiming): a thumb moving at `speed` points a second turns the aim this many times the
    /// 0.2°-per-point gain. A slow, careful move is finer (0.6×, about 0.12° a point); an ordinary move is the 12-02 feel; a quick
    /// swipe turns up to 3× as far, so a big change of aim no longer takes several swipes.
    static let accelerationSpeed: CGFloat = 300
    static func acceleration(speed: CGFloat) -> CGFloat { min(3, max(0.6, speed / accelerationSpeed)) }
    /// The aim direction `aim` (unit, +dx across right, +dy up the course) nudged by a thumb move of (`dx`, `dy`) screen points,
    /// moving at `speed` points a second (nil: an ordinary move, gain 1×).
    static func nudged(_ aim: CGVector, dx: CGFloat, dy: CGFloat, speed: CGFloat? = nil) -> CGVector {
        let gain = pointerGain * (speed.map(acceleration) ?? 1)
        let x = aim.dx + dx * gain, y = aim.dy - dy * gain
        let n = max(0.001, hypot(x, y))
        return CGVector(dx: x / n, dy: y / n)
    }
}

struct GolfPhoneController: View {
    @Bindable var session: SportsSession
    @State private var partyChat = false
    /// Leave game or Leave party, waiting on its check (online: it says what happens to the others).
    private enum Leaving { case game, party }
    @State private var leaving: Leaving?
    /// The aim is the classic joystick (11-30, Adnan: "Return to the classic joystick instead of the trackpad"): the thumb's angle
    /// from the stick's centre is the aim, as before the 11-16 trackpad. `stickOffset` is the knob, in the 48-point units the round
    /// pad was drawn in.
    @State private var stickOffset = CGSize.zero
    @State private var draggingAim = false
    @State private var lastAimSent = -Double.infinity
    /// The aerial view (GolfGame's look, as the TV stick pushed up: the aiming camera climbs and looks up the hole to the pin), 0 at
    /// the golfer, 1 the full aerial view. The stick's up is aim, so the view has its own button (GolfAerial.toggle); it stays up
    /// until tapped again or the shot.
    @State private var look: Double = 0
    /// The drag in progress (12-02, the stick aims like the trackpad): how it was sorted (GolfAimStick.axis), the thumb's last point,
    /// the aim it is nudging, the aim when it began (a look slide puts it back), and the look when it began.
    @State private var dragAxis: GolfAimStick.Axis?
    @State private var lastDrag: CGPoint?
    @State private var pointer: CGVector?
    @State private var dragStartAim: CGVector?
    @State private var lookAtDragStart: Double = 0
    @State private var lastLookSent = -Double.infinity
    /// The aim's angle (degrees) at the last haptic tick: a light tick every 2° the drag turns it, so the turn can be felt.
    @State private var aimTickDegrees: Double?
    /// The last aim sent and when: a new drag soon after starts from it, not from the game's reading (4 a second, so it lags).
    @State private var lastPointer: CGVector?
    @State private var lastPointerAt = -Double.infinity
    /// Handheld play: the hole map opened full screen from its corner of the game view.
    @State private var mapExpanded = Self.debugMapOpen
    private static var debugMapOpen: Bool {
        #if DEBUG
        ProcessInfo.processInfo.arguments.contains("-handheldMapOpen")
        #else
        false
        #endif
    }
    private var reading: GolfControllerReading { session.golfController }
    private var canAim: Bool { session.ready && session.golfPhase == "Aim" && !session.paused && (reading.party?.myTurn ?? true) }
    /// A result screen with buttons is up on the TV (a shot's result, a hole out, the round's end): the pad steers its buttons
    /// instead of the aim, and its centre taps the one that is lit.
    private var canMenu: Bool { session.ready && !session.paused && session.golfMenuOpen }
    /// The course being played: the controller wears its material (UI OVERHAUL 11-15, boards 04-06).
    private var skin: MapSkin { MapSkin.of(sport: "golf", venue: session.shownGolfCourse) }
    private var playerName: String { reading.party?.player ?? MapSkin.playerName(session) }
    private var isDesignPreview: Bool {
        #if DEBUG
        ProcessInfo.processInfo.arguments.contains("-golfControllerDesign")
        #else
        false
        #endif
    }

    var body: some View {
        Group {
            // no TV of this phone's own: the round above, the controls on a deck below (handheld play)
            if session.phonePlay { handheldLayout }
            else {
                GeometryReader { geometry in
                    let scale = min(geometry.size.width / 464, geometry.size.height / 1000)
                    ZStack {
                        MapControllerBackground(skin: skin)
                        controllerCanvas
                            .frame(width: 464, height: 1000)
                            .scaleEffect(scale)
                            .frame(width: geometry.size.width, height: geometry.size.height)
                        // (this layout ignores the safe area: the map keeps clear of the Dynamic Island and the home bar)
                        if mapExpanded {
                            ZStack { LinearGradient(colors: [skin.top, skin.bottom], startPoint: .top, endPoint: .bottom); handheldMap.padding(.top, 54).padding(.bottom, 20) }
                                .transition(.opacity)
                        }
                    }
                    .animation(.easeOut(duration: 0.18), value: mapExpanded)
                    .onChange(of: session.golfPhase) { _, phase in if phase != "Aim" { mapExpanded = false } }
                }
                .ignoresSafeArea()
            }
        }
        .statusBarHidden().persistentSystemOverlays(.hidden).preferredColorScheme(.dark)
        .sheet(isPresented: $session.menuPauseVisible) {
            GamePauseMenu(session: session)
        }
        // (the game drops the aerial look for each new shot; the controller follows)
        .onChange(of: session.golfPhase) { _, phase in if phase != "Aim" { look = 0 } }
        .onChange(of: session.paused) { _, paused in
            if paused { draggingAim = false; stickOffset = .zero }
        }
    }

    /// The 464 × 1000 canvas (boards 04-06): name plate and pause, HOLE · PAR over the yards to the pin, the club selector, the
    /// drag-to-aim panel (the hole map under it, the shot's state cards over it) and TAP TO SWING.
    private var controllerCanvas: some View {
        ZStack(alignment: .topLeading) {
            Color.clear
            // (top left is the record / mic dock, CaptureDock; feedback is in the pause menu)
            MapPlate(skin: skin, text: playerName.uppercased(), height: 104).mapEntrance(delay: 0.1).position(x: 232, y: 70)
                .accessibilityIdentifier("controller-name-plate")
            Button { session.pause() } label: { MapPauseFace(skin: skin, size: 50) }
                .buttonStyle(.plain).position(x: 414, y: 70).accessibilityLabel("Pause golf").accessibilityIdentifier("golf-pause")
            holeCard.frame(width: 260).position(x: 232, y: 184)
            tvStatus.frame(width: 78, height: 30).position(x: 52, y: 190)
            windChip.position(x: 404, y: 190)
            clubSelector.frame(width: 424, height: 88).position(x: 232, y: 298)
            aimPanel.frame(width: 424, height: 420).position(x: 232, y: 572)
            swingSlot.frame(width: 424, height: 104).position(x: 232, y: 856)
            Text(reading.party?.phase == "result" ? (reading.party?.shared == true ? "Next player starts automatically" : "Pick an emote · next player starts automatically") : reading.party?.myTurn == false ? "Watch the shot · react with your player" : "Slide to aim · slide up to fly · tap to swing")
                .font(MapFont.semi(14)).foregroundStyle(.white.opacity(0.8))
                .frame(width: 440).position(x: 232, y: 948)
        }.overlay {
            // (on one shared phone the turn just passes: no reaction panel)
            if let party=reading.party, !party.shared, party.phase == "result" || party.phase == "flight" || !party.myTurn {
                GolfPartyEmoteControls(session: session, party: party).padding(20).frame(width: 424)
                    .mapPanel(skin, radius: 22).position(x: 232, y: 572)
            }
        }.buttonStyle(GolfControllerPressStyle())
    }

    /// HOLE 1 · PAR 4 on a tab over the yards to the pin (board: "416 yd").
    private var holeCard: some View {
        VStack(spacing: -12) {
            Text("HOLE \(reading.hole) · PAR \(reading.par)").font(MapFont.bold(17)).foregroundStyle(skin.ink)
                .padding(.horizontal, 16).padding(.vertical, 5)
                .background(skin.cream, in: Capsule()).overlay(Capsule().strokeBorder(skin.frame, lineWidth: 2.5)).zIndex(1)
                .accessibilityIdentifier("golf-hole-reading")
            HStack(alignment: .firstTextBaseline, spacing: 4) {
                Text("\(Int(reading.yards.rounded()))").font(MapFont.bold(54)).monospacedDigit()
                Text("yd").font(MapFont.bold(30))
            }
            .foregroundStyle(skin.cream).frame(maxWidth: .infinity).padding(.top, 14).padding(.bottom, 4)
            .mapPanel(skin, radius: 24)
        }
        .accessibilityElement(children: .combine).accessibilityLabel("Hole \(reading.hole), par \(reading.par), \(Int(reading.yards.rounded())) yards")
    }

    /// The handheld map's hole badge.
    private var holeBadge: some View {
        Text("HOLE \(reading.hole) · PAR \(reading.par)").font(MapFont.bold(22)).foregroundStyle(skin.ink)
            .padding(.horizontal, 18).frame(maxHeight: .infinity)
            .background(skin.cream, in: Capsule()).overlay(Capsule().strokeBorder(skin.frame, lineWidth: 3))
            .accessibilityIdentifier("golf-hole-reading")
    }

    /// Calm, or the wind's speed with an arrow the way it blows.
    private var windChip: some View {
        HStack(spacing: 4) {
            if reading.wind >= 0.5 {
                Image(systemName: "location.north.fill").font(.system(size: 13, weight: .black)).rotationEffect(.degrees(reading.windDegrees))
            }
            Text(reading.wind < 0.5 ? "Calm" : "\(Int(reading.wind.rounded())) mph").font(MapFont.bold(15))
        }
        .foregroundStyle(skin.ink).padding(.horizontal, 10).frame(height: 32)
        .background(skin.cream, in: Capsule()).overlay(Capsule().strokeBorder(skin.frame, lineWidth: 2))
        .accessibilityLabel(reading.wind < 0.5 ? "Calm" : "Wind \(Int(reading.wind.rounded())) miles an hour")
    }

    /// The wind's speed (and an arrow its way, in the aim arc's frame) in the corner of an aim pad.
    private var padWindChip: some View {
        HStack(spacing: 4) {
            Image(systemName: reading.wind < 0.5 ? "wind" : "location.north.fill").font(.system(size: 12, weight: .black))
                .rotationEffect(.degrees(reading.wind < 0.5 ? 0 : reading.aimDegrees + reading.windDegrees))
            Text(reading.wind < 0.5 ? "CALM" : "\(Int(reading.wind.rounded())) MPH").font(MapFont.bold(13))
        }
        .foregroundStyle(skin.ink).padding(.horizontal, 8).frame(height: 26)
        .background(skin.cream, in: Capsule()).overlay(Capsule().strokeBorder(skin.frame, lineWidth: 2))
        .allowsHitTesting(false)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(reading.wind < 0.5 ? "Calm" : "Wind \(Int(reading.wind.rounded())) miles an hour")
        .accessibilityIdentifier("golf-pad-wind")
    }

    private var tvStatus: some View {
        Text(session.multiplayerControllerOnly ? "PARTY" : session.displayConnected ? "TV ON" : "TV OFF").font(MapFont.bold(13))
            .foregroundStyle(.white).frame(width: 72, height: 28)
            .background((session.displayConnected || session.multiplayerControllerOnly) ? Color(hex: "1FA94A") : skin.frameDeep, in: Capsule())
            .overlay(Capsule().stroke(.white.opacity(0.8), lineWidth: 2))
            .accessibilityLabel(session.multiplayerControllerOnly ? "Using the host’s display" : session.displayConnected ? "TV connected" : "TV disconnected")
    }

    /// The handheld map's stat chips: PAR 4 · 416 YD · 7 MPH.
    private func statBadge(_ text: String, icon: String?) -> some View {
        HStack(spacing: 6) {
            if let icon {
                if icon == "wind" {
                    Image(systemName: "location.north.fill").font(.system(size: 15, weight: .black)).rotationEffect(.degrees(reading.windDegrees))
                } else { Circle().fill(skin.ink).frame(width: 12, height: 12) }
            }
            Text(text).font(MapFont.bold(19)).lineLimit(1).minimumScaleFactor(0.7)
        }.foregroundStyle(skin.ink).frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(skin.cream, in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).stroke(skin.frame, lineWidth: 2.5))
    }

    /// The aim panel (the boards' drag-to-aim slot): the hole map under a tint of the course's colour, the classic joystick in the
    /// middle (a drag anywhere on the panel works the stick: the thumb's angle from its centre is the aim), the wind, the map and
    /// aerial buttons, the aim's reading, and over it all the shot's state cards (result, round over, a friend's turn, Ready).
    private var aimPanel: some View {
        GeometryReader { g in
            let size = g.size
            let centre = CGPoint(x: size.width / 2, y: size.height / 2 + GolfAimStick.panelLift)
            ZStack {
                GolfControllerMap(reading: reading, image: session.golfControllerMap, reference: isDesignPreview)
                    .opacity(0.6).accessibilityIdentifier("golf-course-preview")
                LinearGradient(colors: [skin.surface.opacity(0.5), skin.bottom.opacity(0.7)], startPoint: .top, endPoint: .bottom)
                aimStick(baseOpacity: 0.42, windChip: false)  // (see-through: the hole map and the shot's line show under the stick)
                    .frame(width: GolfAimStick.padSize, height: GolfAimStick.padSize)
                    .scaleEffect(GolfAimStick.panelScale)
                    .position(centre)
                padWindChip.offset(x: -size.width / 2 + 70, y: -size.height / 2 + 38)
                // the hole map full screen (2026-11-16, Adnan: a map "ppl can click to expand … make sure thats a thing for airplay mode")
                if session.golfControllerMap != nil || isDesignPreview {
                    Button { mapExpanded = true } label: {
                        Image(systemName: "arrow.up.left.and.arrow.down.right").font(.system(size: 17, weight: .black)).foregroundStyle(skin.ink)
                            .frame(width: 46, height: 46).background(skin.cream, in: Circle()).overlay(Circle().strokeBorder(skin.frame, lineWidth: 2.5))
                    }.buttonStyle(.plain).offset(x: size.width / 2 - 38, y: -size.height / 2 + 38)
                        .accessibilityLabel("Open the hole map").accessibilityIdentifier("golf-map-open")
                }
                HStack(alignment: .center) {
                    Text(reading.aimLabel == "STRAIGHT" ? "Slide to aim · up to fly" : reading.aimLabel.capitalized).font(MapFont.bold(19)).foregroundStyle(skin.cream)
                        .lineLimit(1).minimumScaleFactor(0.6)
                        .shadow(color: .black.opacity(0.45), radius: 2, y: 1)
                        .accessibilityIdentifier("golf-aim-reading")
                    Spacer(minLength: 8)
                    aerialButton(height: 44)
                }.padding(.horizontal, 18).frame(width: size.width).offset(y: size.height / 2 - 36)
                stateCards.padding(18)
            }
            .contentShape(Rectangle())
            .simultaneousGesture(DragGesture(minimumDistance: 8, coordinateSpace: .local)
                .onChanged { drag in stickDrag(drag, centre: centre, reach: GolfAimStick.panelReach, lookRange: GolfAimStick.panelLookRange, final: false) }
                .onEnded { drag in
                    stickDrag(drag, centre: centre, reach: GolfAimStick.panelReach, lookRange: GolfAimStick.panelLookRange, final: true)
                    releaseStick()
                })
        }
        .clipShape(RoundedRectangle(cornerRadius: 28, style: .continuous))
        .background { RoundedRectangle(cornerRadius: 28, style: .continuous).fill(skin.frameDeep).offset(y: 5) }
        .overlay(RoundedRectangle(cornerRadius: 28, style: .continuous).strokeBorder(skin.line.opacity(0.9), lineWidth: 3))
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("golf-aim-joystick")
    }

    /// What the shot is waiting on, over the aim panel: connecting, a shot's result, the round's end, a friend's turn, Ready.
    @ViewBuilder private var stateCards: some View {
        if !session.ready || !session.loading.finished {
            ProgressView("Connecting to the course").font(MapFont.semi(16)).tint(skin.ink).foregroundStyle(skin.ink)
                .padding(22).background(skin.cream, in: RoundedRectangle(cornerRadius: 20))
        } else if session.golfPhase == "Result" {
            GolfShotResultControls(session: session).padding(20).mapPanel(skin, radius: 22)
        } else if session.golfPhase == "RoundDone" {
            VStack(spacing: 14) {
                // the Daily Hole in One: share the three shots first (mockups: ArtDir/ui/daily-challenge-ui-mockups)
                if session.holeInOneDay != 0 { DailyShareButton(skin: skin, height: 84).frame(width: 320) }
                Button { session.continueGolfRound() } label: {
                    MapActionFace(skin: skin, title: session.golfHasNextHole ? "Next Hole" : TennisMenu.shared.postMatch?.golf != nil ? "Finish Round" : "Rematch", height: session.holeInOneDay != 0 ? 60 : 76)
                }.buttonStyle(.plain).frame(width: 300).accessibilityIdentifier("golf-continue")
            }
        } else if let party=reading.party, !party.myTurn && !session.paused {
            Text("\(party.player)’s turn").font(MapFont.bold(24)).foregroundStyle(skin.ink)
                .padding(.horizontal, 24).padding(.vertical, 14).background(skin.cream, in: Capsule())
                .overlay(Capsule().strokeBorder(skin.frame, lineWidth: 3))
        // (in a round with others the game readies each shot by itself)
        } else if session.paused || (session.golfPhase == "Aim" && !session.golfShotReady && reading.party == nil) {
            VStack(spacing: 10) {
                Text("Ready to swing?").font(MapFont.bold(26))
                Text("Tap Ready, then tap to swing and swing.").font(MapFont.semi(16)).multilineTextAlignment(.center)
            }.foregroundStyle(skin.ink).padding(22)
                .background(skin.cream, in: RoundedRectangle(cornerRadius: 22))
                .overlay(RoundedRectangle(cornerRadius: 22).strokeBorder(skin.frame, lineWidth: 3))
        }
    }

    /// The club selector (board: ◀ [club] Driver 240 yd ▶): the club's picture and name on a pill of the course's material.
    private var clubSelector: some View {
        HStack(spacing: 10) {
            arrowButton(right: false) { changeClub(-1) }
            GolfControllerClubIcon(index: reading.clubIndex).frame(width: 58, height: 62).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: -2) {
                Text(reading.clubName).font(MapFont.bold(26)).lineLimit(1).minimumScaleFactor(0.6)
                Text("\(Int(reading.clubYards.rounded())) yd").font(MapFont.bold(22)).monospacedDigit()
            }.foregroundStyle(skin.ink).frame(maxWidth: .infinity, alignment: .leading)
                .accessibilityElement(children: .ignore)
                .accessibilityLabel("\(reading.clubName), \(Int(reading.clubYards)) yards")
                .accessibilityIdentifier("golf-selected-club")
            arrowButton(right: true) { changeClub(1) }
        }
        .padding(.horizontal, 12)
        .frame(maxHeight: .infinity)
        .background {
            Capsule().fill(skin.frameDeep).offset(y: 5)
            Capsule().fill(LinearGradient(colors: [skin.cream, skin.cream.mix(skin.frame, 0.1)], startPoint: .top, endPoint: .bottom))
            Capsule().strokeBorder(skin.frame, lineWidth: 4)
        }
    }

    /// The handheld deck's club card (the selector's content, square).
    private var clubCard: some View {
        VStack(spacing: 4) {
            GolfControllerClubIcon(index: reading.clubIndex).frame(width: 70, height: 76).accessibilityHidden(true)
            Text(reading.clubName).font(MapFont.bold(24)).lineLimit(1).minimumScaleFactor(0.6)
            Text("\(Int(reading.clubYards.rounded())) yd").font(MapFont.bold(22)).monospacedDigit()
        }
        .foregroundStyle(skin.ink).frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(skin.cream, in: RoundedRectangle(cornerRadius: 22))
        .overlay(RoundedRectangle(cornerRadius: 22).strokeBorder(skin.frame, lineWidth: 4))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(reading.clubName), \(Int(reading.clubYards)) yards")
        .accessibilityIdentifier("golf-selected-club")
    }

    private func arrowButton(right: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: right ? "chevron.right" : "chevron.left").font(.system(size: 24, weight: .black)).foregroundStyle(skin.cream)
                .frame(width: 58, height: 58)
                .background { Circle().fill(skin.ink.opacity(0.5)).offset(y: 3); Circle().fill(skin.ink); Circle().strokeBorder(skin.cream, lineWidth: 2.5) }
        }.disabled(!canAim).accessibilityLabel(right ? "Next club" : "Previous club")
            .accessibilityIdentifier(right ? "golf-club-next" : "golf-club-previous")
    }

    /// TAP TO SWING (board: the wide accent button); Ready first when the round waits for it; dimmed while nothing can be done.
    @ViewBuilder private var swingSlot: some View {
        let waiting = session.ready && session.loading.finished && !session.menuPauseVisible
            && (session.paused || (session.golfPhase == "Aim" && !session.golfShotReady && reading.party == nil))
        if canAim && session.golfShotReady { wideSwingButton }
        else if waiting {
            Button { session.readyToPlay() } label: { MapActionFace(skin: skin, title: "READY", height: 96) }
                .buttonStyle(.plain).accessibilityIdentifier("golf-ready")
        } else {
            MapActionFace(skin: skin, title: (reading.targets ?? []).isEmpty ? "TAP TO SWING" : "TAP TO PUTT", height: 96).opacity(0.45).accessibilityHidden(true)
        }
    }

    /// One tap starts the swing at once; tap again to cancel (the live face: SWING! with a glow).
    private var wideSwingButton: some View {
        let face = session.golfTap.face
        let putting = !(reading.targets ?? []).isEmpty
        let live = face == .swinging
        return Button { session.tapGolfSwing() } label: {
            MapActionFace(skin: skin, title: live ? (putting ? "PUTT!" : "SWING!") : (putting ? "TAP TO PUTT" : "TAP TO SWING"),
                          subtitle: live ? "Tap to cancel" : nil, height: 96, pressed: live, live: live)
                .animation(.easeOut(duration: 0.1), value: face)
        }.buttonStyle(.plain)
            .accessibilityLabel(live ? (putting ? "Putting: swing now, tap to cancel" : "Swinging: swing now, tap to cancel") : (putting ? "Tap to putt" : "Tap to swing"))
            .accessibilityHint("Starts the swing at once. Tap again to cancel it.")
            .accessibilityIdentifier("golf-start-swing")
    }

    /// The classic aim joystick, drawn on the 156-point round pad (GolfAimStick.padSize) and scaled by its layout: the course's
    /// surface in a ring, chevrons that nudge the aim, the wind through it, and the knob that follows the thumb (at rest it leans the
    /// way the aim points; tapped, it is Ready, or Select on the TV's result buttons).
    private func aimStick(baseOpacity: Double, windChip: Bool) -> some View {
        ZStack {
            Circle().fill(skin.surface.opacity(baseOpacity)).overlay(Circle().stroke(skin.line, lineWidth: 5))
            if reading.wind >= 0.5 {
                // the wind through the pad: its head and tail show past the knob
                GolfPadWindVane().fill(skin.cream.opacity(0.85)).frame(width: 28, height: 118)
                    .rotationEffect(.degrees(reading.aimDegrees + reading.windDegrees))
                    .allowsHitTesting(false).accessibilityHidden(true)
            }
            aimArrow("chevron.up", x: 0, y: -58, label: "Aim up course") { lastPointerAt = -.infinity; session.aimGolf(across: 0, forward: 1) }
            aimArrow("chevron.down", x: 0, y: 58, label: "Aim down course") { lastPointerAt = -.infinity; session.aimGolf(across: 0, forward: -1) }
            aimArrow("chevron.left", x: -58, y: 0, label: "Aim left") { nudge(-1) }
            aimArrow("chevron.right", x: 58, y: 0, label: "Aim right") { nudge(1) }
            if windChip { padWindChip.scaleEffect(0.85).offset(x: -62, y: -66) }
            Button {
                if canMenu { session.selectGolfMenu() }
                else if session.paused || !session.golfShotReady { session.readyToPlay() }
            } label: {
                Circle().fill(skin.cream).frame(width: 61, height: 61).overlay(Circle().strokeBorder(skin.frame, lineWidth: 3))
                    .overlay(Circle().fill(skin.ink).frame(width: 14, height: 14))
                    .shadow(color: .black.opacity(0.3), radius: 0, y: 3)
            }.buttonStyle(.plain).offset(thumbOffset)
                .disabled(!canAim && !canMenu)
                .accessibilityLabel(canMenu ? "Select" : "Ready for shot")
                .accessibilityIdentifier("golf-aim-center")
        }
    }

    /// The handheld deck's aim stick (the classic joystick, its drag on the round pad itself).
    private var aimPad: some View {
        aimStick(baseOpacity: 1, windChip: true)
            .contentShape(Circle())
            .simultaneousGesture(DragGesture(minimumDistance: 8, coordinateSpace: .local)
                .onChanged { drag in stickDrag(drag, centre: GolfAimStick.padCentre, reach: GolfAimStick.padReach, lookRange: GolfAimStick.padLookRange, final: false) }
                .onEnded { drag in
                    stickDrag(drag, centre: GolfAimStick.padCentre, reach: GolfAimStick.padReach, lookRange: GolfAimStick.padLookRange, final: true)
                    releaseStick()
                })
            .accessibilityElement(children: .contain)   // one element for the stick (its children keep their own ids)
            .accessibilityIdentifier("golf-aim-joystick")
    }

    /// The aerial view on a button (the stick's up is aim): tap to fly up the hole, tap again for the golfer.
    private func aerialButton(height: CGFloat) -> some View {
        let up = look > 0.5
        return Button { toggleAerial() } label: {
            HStack(spacing: 6) {
                Image(systemName: "binoculars.fill").font(.system(size: height * 0.34, weight: .black))
                Text("AERIAL").font(MapFont.bold(height * 0.36))
            }
            .foregroundStyle(up ? skin.accentInk : skin.ink).padding(.horizontal, height * 0.32).frame(height: height)
            .background(up ? skin.accent : skin.cream, in: Capsule())
            .overlay(Capsule().strokeBorder(up ? skin.glow : skin.frame, lineWidth: up ? 3 : 2.5))
        }.buttonStyle(.plain).disabled(!canAim).opacity(canAim ? 1 : 0.5)
            .accessibilityLabel("Aerial view").accessibilityValue(up ? "On" : "Off")
            .accessibilityHint(up ? "Back to the golfer" : "Look up the hole from above")
            .accessibilityIdentifier("golf-aerial")
    }

    /// Tap to swing: motion counts only after this is tapped, so aiming or changing club can't be read as
    /// a swing. One tap starts the swing at once, whatever the phone is doing; tap it again to cancel.
    /// A swing left alone for a while, a new aim or a club change cancels it too. It sits beside the pad,
    /// under the thumb that just aimed.
    private var startSwingButton: some View {
        let face = session.golfTap.face
        let putting = !(reading.targets ?? []).isEmpty
        let label = face == .swinging ? (putting ? "PUTT!\nTAP: CANCEL" : "SWING!\nTAP: CANCEL") : (putting ? "TAP TO\nPUTT" : "TAP TO\nSWING")
        let live = face == .swinging
        return Button { session.tapGolfSwing() } label: {
            Text(label).font(MapFont.bold(live ? 18 : 20)).multilineTextAlignment(.center).lineLimit(2).minimumScaleFactor(0.6)
                .foregroundStyle(skin.accentInk).frame(width: 108, height: 108)
                .background { Circle().fill(skin.accentDeep).offset(y: live ? 1 : 5); Circle().fill(skin.accent) }
                .overlay(Circle().stroke(live ? skin.glow : .white.opacity(0.7), lineWidth: live ? 6 : 3))
                .scaleEffect(live ? 1.08 : 1).offset(y: live ? 3 : 0)
                .animation(.easeOut(duration: 0.1), value: face)
        }.buttonStyle(.plain)
            .accessibilityLabel(live ? (putting ? "Putting: swing now, tap to cancel" : "Swinging: swing now, tap to cancel") : (putting ? "Tap to putt" : "Tap to swing"))
            .accessibilityHint("Starts the swing at once. Tap again to cancel it.")
            .accessibilityIdentifier("golf-start-swing")
    }
    private var thumbOffset: CGSize {
        if draggingAim { return stickOffset }
        guard let direction = reading.direction else { return .zero }
        return CGSize(width: direction.x * 16, height: -direction.y * 16)
    }
    /// The classic stick: the thumb's angle from `centre` is the aim (sent every 1/60 s); `reach` is how far the thumb travels for
    /// the knob's full 48 points. On the TV's result buttons the same stick steers their menu ring.
    private func updateJoystick(_ location: CGPoint, centre: CGPoint, reach: CGFloat, final: Bool) {
        guard canAim || canMenu, let stick = GolfAimStick.read(location, centre: centre, reach: reach) else { return }
        draggingAim = true
        stickOffset = stick.knob
        let now = ProcessInfo.processInfo.systemUptime
        // (every 1/60 s: at 1/30 the aim line, marker and golfer on the TV turned in steps while the stick moved)
        guard final || now - lastAimSent >= 1.0 / 60 else { return }
        lastAimSent = now
        session.aimGolf(across: stick.across, forward: stick.forward)
    }
    /// One drag on the stick. On the result screen it is the plain stick (the menu ring); while aiming it works like the trackpad
    /// (GolfAimStick.pointerGain): sorted once by its first 12 points, a mostly vertical slide moves the aerial view with the thumb
    /// (`lookRange` points for the whole climb, a quick flick goes all the way), anything else nudges the aim gently.
    private func stickDrag(_ drag: DragGesture.Value, centre: CGPoint, reach: CGFloat, lookRange: CGFloat, final: Bool) {
        guard canAim && !canMenu else { updateJoystick(drag.location, centre: centre, reach: reach, final: final); return }
        // the knob follows the thumb either way
        let kx = drag.location.x - centre.x, ky = drag.location.y - centre.y, kd = max(0.001, hypot(kx, ky))
        let length = min(reach, kd) / max(1, reach) * GolfAimStick.padReach
        draggingAim = true; stickOffset = CGSize(width: kx / kd * length, height: ky / kd * length)
        if pointer == nil {
            let recent = ProcessInfo.processInfo.systemUptime - lastPointerAt < 1.5
            let d = (recent ? lastPointer : nil) ?? reading.direction.map { CGVector(dx: CGFloat($0.x), dy: CGFloat($0.y)) } ?? CGVector(dx: 0, dy: 1)
            let n = max(0.001, hypot(d.dx, d.dy)); pointer = CGVector(dx: d.dx / n, dy: d.dy / n)
            if dragStartAim == nil { dragStartAim = pointer }
        }
        if dragAxis == nil, let axis = GolfAimStick.axis(translation: drag.translation) {
            dragAxis = axis
            if axis == .look {
                lookAtDragStart = look
                // (the first few points went to the aim: put it back, so sliding for the view doesn't also turn the shot)
                if let start = dragStartAim { session.aimGolf(across: Double(start.dx), forward: Double(start.dy)); lastPointer = start }
            }
        }
        if dragAxis == .look { slideLook(drag, range: lookRange, final: final); return }
        if let last = lastDrag, let p = pointer {
            pointer = GolfAimStick.nudged(p, dx: drag.location.x - last.x, dy: drag.location.y - last.y,
                                          speed: hypot(drag.velocity.width, drag.velocity.height))
        }
        if let p = pointer {
            let degrees = atan2(Double(p.dx), Double(p.dy)) * 180 / .pi
            if let tick = aimTickDegrees {
                if abs(degrees - tick) >= 2 {
                    aimTickDegrees = degrees
                    if session.haptics { UISelectionFeedbackGenerator().selectionChanged() }
                }
            } else { aimTickDegrees = degrees }
        }
        lastDrag = final ? nil : drag.location
        let now = ProcessInfo.processInfo.systemUptime
        // (every 1/60 s: at 1/30 the aim line, marker and golfer on the TV turned in steps while the stick moved)
        if let p = pointer, final || now - lastAimSent >= 1.0 / 60 {
            lastAimSent = now
            session.aimGolf(across: Double(p.dx), forward: Double(p.dy))
            lastPointer = p; lastPointerAt = now
        }
    }
    private func slideLook(_ drag: DragGesture.Value, range: CGFloat, final: Bool) {
        var value = GolfAimStick.look(start: lookAtDragStart, dy: drag.translation.height, range: range)
        if final, let up = GolfAimStick.flick(translation: drag.translation, velocity: drag.velocity) { value = up ? 1 : 0 }
        let now = ProcessInfo.processInfo.systemUptime
        guard value != look || final, final || now - lastLookSent >= 1.0 / 30 else { return }
        let before = look
        look = value; lastLookSent = now
        session.lookGolf(value)
        // a tick at the top and at the bottom of the climb
        if session.haptics, value != before, value == 1 || value == 0 { UIImpactFeedbackGenerator(style: .medium).impactOccurred() }
    }
    private func releaseStick() {
        // (the TV's menu ring re-arms when the stick comes back to the middle)
        if canMenu { session.aimGolf(across: 0, forward: 0) }
        draggingAim = false; stickOffset = .zero
        dragAxis = nil; lastDrag = nil; pointer = nil; dragStartAim = nil; aimTickDegrees = nil
    }
    private func toggleAerial() {
        guard canAim && !canMenu else { return }
        look = GolfAimStick.toggledLook(look)
        session.lookGolf(look)
        if session.haptics { UIImpactFeedbackGenerator(style: .medium).impactOccurred() }
    }
    private func aimArrow(_ symbol: String, x: CGFloat, y: CGFloat, label: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol).font(.system(size: 14, weight: .black)).foregroundStyle(skin.cream)
                .shadow(color: .black.opacity(0.35), radius: 1, y: 1).frame(width: 40, height: 40)
        }.offset(x: x, y: y).disabled(!canAim && !canMenu).accessibilityLabel(label)
            .accessibilityIdentifier("golf-\(label.lowercased().replacingOccurrences(of: " ", with: "-"))")
    }
    private func nudge(_ direction: Double) {
        lastPointerAt = -.infinity   // (the next drag starts from the game's aim, not the last drag's)
        session.setAim(direction)
        if session.haptics { UISelectionFeedbackGenerator().selectionChanged() }
    }
    private func changeClub(_ direction: Int) {
        session.command("club", value: Double(direction))
        if session.haptics { UISelectionFeedbackGenerator().selectionChanged() }
    }

}

// MARK: handheld play (no TV of this phone's own, PLAN_PhonePlay_Handheld.md)

/// The phone held upright like a Game Boy: the round (Unity's camera and its HUD) in the top three quarters, the controller's
/// club card, aim pad and swing button shrunk onto a deck in the bottom quarter, and the hole map in the game view's corner,
/// a tap opening it full screen.
extension GolfPhoneController {
    private var handheldLayout: some View {
        ZStack {
            HandheldFrame {
                handheldGame
            } deck: {
                handheldDeck
            } deckBackground: {
                ZStack(alignment: .top) {
                    LinearGradient(colors: [skin.top, skin.bottom], startPoint: .top, endPoint: .bottom)
                    Rectangle().fill(skin.frame).frame(height: 4)
                }
            }
            if mapExpanded { handheldMap.transition(.opacity) }
        }
        .animation(.easeOut(duration: 0.18), value: mapExpanded)
        // the map closes for the shot itself, so the flight is seen
        .onChange(of: session.golfPhase) { _, phase in if phase != "Aim" { mapExpanded = false } }
    }

    private var mapRatio: CGFloat {
        guard let image = session.golfControllerMap, image.size.width > 0 else { return 1.4 }
        return min(2.2, max(0.6, image.size.height / image.size.width))
    }

    private var handheldGame: some View {
        ZStack(alignment: .bottomTrailing) {
            Color.clear
            VStack(spacing: 10) { Spacer(minLength: 0); handheldStateCards }
                .frame(maxWidth: .infinity).padding(.horizontal, 12).padding(.bottom, 12)
            if session.ready && session.loading.finished && session.golfPhase == "Aim" {
                // the aerial view's button over the map's corner (the stick's up is aim)
                VStack(alignment: .trailing, spacing: 10) {
                    if canAim { aerialButton(height: 32) }
                    if session.golfControllerMap != nil || isDesignPreview { miniMap }
                }.padding(12)
            }
            if showsShotDistance {
                shotDistanceCard.padding(.top, 18).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                    .transition(.opacity).allowsHitTesting(false)
            }
        }
        .animation(.easeOut(duration: 0.2), value: showsShotDistance)
    }

    /// Phone-only play, lining up your own putt, with Putt distance on (pause menu).
    private var showsShotDistance: Bool {
        session.golfShotDistance && session.ready && session.loading.finished && session.golfPhase == "Aim"
            && !session.paused && (reading.party?.myTurn ?? true) && !(reading.targets ?? []).isEmpty
    }

    /// The big see-through card over the game on a putt (12-08, "its hard to see" on a phone; putts only). At rest: the feet to
    /// the cup. Pulling back (12-08, "say how many feet it will go as ur pulling back"): the feet this putt would roll on the flat,
    /// counting up with the putter. No more than that (12-09, "cant make it so easy though"): no swing %, no short/past verdict,
    /// no bar against the cup, and the cup's number goes while pulling; slope and break are still the player's to read.
    private var shotDistanceCard: some View {
        let live = session.golfPuttLoadFeet
        let pulling = live > 0.05
        let feet = Int((pulling ? live : reading.puttFeet).rounded())
        return VStack(spacing: 2) {
            Text(pulling ? "ROLLS" : "TO THE CUP").font(MapFont.semi(14)).tracking(1).foregroundStyle(skin.line)
            HStack(alignment: .firstTextBaseline, spacing: 6) {
                GolfControllerText(text: "\(feet)", size: 64, stroke: 3)
                GolfControllerText(text: "FT", size: 26, stroke: 2)
            }.fixedSize().contentTransition(.numericText()).animation(.easeOut(duration: 0.08), value: feet)
        }
        .padding(.horizontal, 26).padding(.vertical, 12)
        .background(.black.opacity(0.38), in: RoundedRectangle(cornerRadius: 26, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 26, style: .continuous).strokeBorder(.white.opacity(0.55), lineWidth: 2))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(pulling ? "Putt rolls \(feet) feet" : "\(feet) feet to the cup")
        .accessibilityIdentifier("golf-shot-distance")
    }

    private var miniMap: some View {
        Button { mapExpanded = true } label: {
            GolfControllerMap(reading: reading, image: session.golfControllerMap, reference: isDesignPreview)
                .frame(width: 92, height: 92 * mapRatio)
                .clipShape(RoundedRectangle(cornerRadius: 12))
                .overlay(RoundedRectangle(cornerRadius: 12).stroke(.white, lineWidth: 3))
                .overlay(alignment: .topTrailing) {
                    Image(systemName: "arrow.up.left.and.arrow.down.right").font(.system(size: 10, weight: .black)).foregroundStyle(.white)
                        .frame(width: 22, height: 22).background(skin.surface, in: RoundedRectangle(cornerRadius: 7))
                        .overlay(RoundedRectangle(cornerRadius: 7).stroke(.white, lineWidth: 1.5)).padding(5)
                }
                .shadow(color: skin.ink.opacity(0.35), radius: 0, y: 3)
        }.buttonStyle(GolfControllerPressStyle())
            .accessibilityLabel("Open the hole map").accessibilityIdentifier("golf-handheld-map")
    }

    /// What the controller's map card shows over the map between shots (a result, the round's end, a friend's turn), here as
    /// cards at the foot of the game view.
    @ViewBuilder private var handheldStateCards: some View {
        if let party = reading.party, !party.shared, party.phase == "result" || party.phase == "flight" || !party.myTurn {
            GolfPartyEmoteControls(session: session, party: party).padding(16)
                .mapPanel(skin, radius: 20)
        } else if session.golfPhase == "Result" {
            GolfShotResultControls(session: session).padding(16)
                .mapPanel(skin, radius: 20)
        } else if session.golfPhase == "RoundDone" {
            HStack(spacing: 12) {
                if session.holeInOneDay != 0 { DailyShareButton(skin: skin, height: 50).frame(maxWidth: 260) }
                Button { session.continueGolfRound() } label: {
                    MapActionFace(skin: skin, title: session.golfHasNextHole ? "Next Hole" : TennisMenu.shared.postMatch?.golf != nil ? "Finish Round" : "Rematch", height: 50)
                }.buttonStyle(.plain).frame(maxWidth: 220)
                    .accessibilityIdentifier("golf-continue")
            }
        } else if let party = reading.party, !party.myTurn, !session.paused {
            Text("\(party.player)’s turn").font(Club.ui(20, 900)).foregroundStyle(.white)
                .padding(.horizontal, 18).padding(.vertical, 12).background(skin.ink.opacity(0.94), in: Capsule())
        }
    }

    /// The deck, on a 464 × 220 design canvas (HandheldFrame scales it): club bottom left, aim pad in the middle, swing bottom right.
    private var handheldDeck: some View {
        ZStack(alignment: .topLeading) {
            Color.clear
            GolfControllerText(text: "CLUB", size: 19, stroke: 3).position(x: 84, y: 16)
            GolfControllerText(text: "AIM", size: 19, stroke: 3).position(x: 232, y: 16)
            clubCard.frame(width: 240, height: 148).scaleEffect(0.6).frame(width: 144, height: 89).position(x: 84, y: 98)
            arrowButton(right: false) { changeClub(-1) }.scaleEffect(0.6).position(x: 10, y: 98)
            arrowButton(right: true) { changeClub(1) }.scaleEffect(0.6).position(x: 160, y: 98)
            aimPad.frame(width: 156, height: 156).scaleEffect(0.7).frame(width: 109, height: 109).position(x: 232, y: 100)
            GolfControllerText(text: reading.aimLabel, size: 14, stroke: 1)
                .frame(width: 112, height: 26).background(skin.ink, in: RoundedRectangle(cornerRadius: 12))
                .overlay(RoundedRectangle(cornerRadius: 12).stroke(.white, lineWidth: 2.5))
                .position(x: 232, y: 178)
                .accessibilityIdentifier("golf-aim-reading")
            handheldSwingSlot.position(x: 394, y: 100)
            Button { session.pause() } label: {
                Image(systemName: "pause.fill").font(.system(size: 19, weight: .black)).foregroundStyle(.white)
                    .frame(width: 44, height: 44).background(skin.surface, in: Circle())
                    .overlay(Circle().stroke(.white, lineWidth: 2.5))
                    .frame(width: 56, height: 56).contentShape(Circle())   // (a thumb-sized target around it, 11-30)
            }.buttonStyle(.plain).position(x: 436, y: 24).accessibilityLabel("Pause golf").accessibilityIdentifier("golf-pause")
            Text(reading.party?.myTurn == false ? "WATCH THE SHOT" : "SLIDE TO AIM · SLIDE UP TO FLY · TAP TO SWING")
                .font(GolfControllerStyle.font(10)).foregroundStyle(skin.ink)
                .frame(width: 464).position(x: 232, y: 208)
        }
    }

    /// Tap to swing when the shot is ready; Ready first when the round waits for it (after a pause, or before a solo shot).
    @ViewBuilder private var handheldSwingSlot: some View {
        let waiting = session.ready && session.loading.finished && !session.menuPauseVisible
            && (session.paused || (session.golfPhase == "Aim" && !session.golfShotReady && reading.party == nil))
        if canAim && session.golfShotReady { startSwingButton }
        else if waiting {
            Button { session.readyToPlay() } label: {
                GolfControllerText(text: "READY", size: 24, stroke: 3).frame(width: 108, height: 108)
                    .background(skin.accent, in: Circle()).overlay(Circle().stroke(.white, lineWidth: 4))
                    .shadow(color: skin.ink.opacity(0.25), radius: 0, y: 4)
            }.buttonStyle(.plain).accessibilityIdentifier("golf-ready")
        } else {
            GolfControllerText(text: "TAP TO\nSWING", size: 21, stroke: 3, lines: 2).frame(width: 108, height: 108)
                .background(skin.accent, in: Circle()).overlay(Circle().stroke(.white, lineWidth: 4))
                .opacity(0.45).accessibilityHidden(true)
        }
    }

    /// The hole map opened from the game view: the whole screen, with the hole, par, yards and wind under it.
    private var handheldMap: some View {
        ZStack {
            LinearGradient(colors: [skin.top, skin.bottom], startPoint: .top, endPoint: .bottom).ignoresSafeArea()
            VStack(spacing: 14) {
                HStack {
                    holeBadge.frame(height: 60).fixedSize()
                    Spacer()
                    Button { mapExpanded = false } label: {
                        Image(systemName: "xmark").font(.system(size: 17, weight: .black)).foregroundStyle(.white)
                            .frame(width: 44, height: 44).background(skin.surface, in: Circle()).overlay(Circle().stroke(.white, lineWidth: 3))
                    }.accessibilityLabel("Close the map")
                }
                GolfControllerMap(reading: reading, image: session.golfControllerMap, reference: isDesignPreview)
                    .aspectRatio(1 / mapRatio, contentMode: .fit)
                    .accessibilityIdentifier("golf-handheld-map-open")
                    .clipShape(RoundedRectangle(cornerRadius: 16))
                    .overlay(RoundedRectangle(cornerRadius: 16).stroke(.white, lineWidth: 5))
                    .shadow(color: skin.ink.opacity(0.16), radius: 0, y: 4)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                HStack(spacing: 8) {
                    statBadge("PAR \(reading.par)", icon: nil)
                    statBadge("\(Int(reading.yards.rounded())) YD", icon: "circle.fill")
                    statBadge("\(Int(reading.wind.rounded())) MPH", icon: "wind")
                }.frame(height: 46)
                Button { mapExpanded = false } label: {
                    GolfControllerText(text: "BACK TO SHOT", size: 22, stroke: 3).padding(.horizontal, 30).padding(.vertical, 12)
                        .background(skin.accent, in: Capsule()).overlay(Capsule().stroke(.white, lineWidth: 3))
                }.buttonStyle(GolfControllerPressStyle()).accessibilityIdentifier("golf-handheld-map-close")
            }
            .padding(.horizontal, 16).padding(.top, 8).padding(.bottom, 12)
        }
    }
}

private struct GolfControllerPressStyle: ButtonStyle {
    @Environment(\.accessibilityReduceMotion) private var reducedMotion
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.scaleEffect(configuration.isPressed ? 0.94 : 1)
            .animation(reducedMotion ? nil : .easeOut(duration: 0.12), value: configuration.isPressed)
    }
}

private struct GolfHoleFlag: View {
    var number: Int
    var body: some View {
        ZStack(alignment: .top) {
            Ellipse().fill(Color(hex: "00CF26")).frame(width: 37, height: 18).offset(y: 31)
            Rectangle().fill(.white).frame(width: 2, height: 35).offset(x: -3, y: 3)
            Text("\(number)").font(.system(size: 11, weight: .black)).foregroundStyle(.white)
                .frame(width: 24, height: 15).background(.red).rotationEffect(.degrees(6)).offset(x: 9, y: 3)
        }.accessibilityHidden(true)
    }
}

private struct GolfControllerSky: View {
    var body: some View {
        GeometryReader { g in
            LinearGradient(colors: [Color(hex: "00A5ED"), Color(hex: "00ACF0"), Color(hex: "6ED0F5")],
                           startPoint: .top, endPoint: .bottom).frame(width: g.size.width, height: g.size.height)
            ForEach(0..<5, id: \.self) { i in
                let locations: [(Double, Double, CGFloat)] = [(0.02, 0.061, 128), (-0.02, 0.611, 124), (1.06, 0.267, 112), (1.025, 0.768, 145), (0.055, 0.939, 120)]
                let p = locations[i]
                GolfCloud().frame(width: p.2 * g.size.width / 464, height: p.2 * g.size.width / 464 * 0.68)
                    .position(x: g.size.width * p.0, y: g.size.height * p.1)
            }
        }.accessibilityHidden(true)
    }
}
private struct GolfCloud: View {
    var body: some View {
        GeometryReader { g in
            ZStack {
                Ellipse().fill(.white.opacity(0.95)).frame(width: g.size.width, height: g.size.height * 0.59).offset(y: g.size.height * 0.18)
                Circle().fill(Color(hex: "F0F8FF")).frame(width: g.size.height * 0.85).offset(x: -g.size.width * 0.15, y: -g.size.height * 0.13)
                Circle().fill(.white).frame(width: g.size.height * 0.62).offset(x: g.size.width * 0.12, y: g.size.height * 0.08)
            }.frame(width: g.size.width, height: g.size.height)
        }
    }
}

private struct GolfControllerMap: View {
    var reading: GolfControllerReading
    var image: UIImage?
    var reference: Bool
    private var referenceImage: UIImage? {
        #if DEBUG
        reference ? GolfControllerArtwork.referenceMap : nil
        #else
        nil
        #endif
    }
    var body: some View {
        GeometryReader { geometry in
            ZStack {
                Color(hex: "E94C0E")
                if let image { Image(uiImage: image).resizable().scaledToFit() }
                else if let illustration = referenceImage {
                    Image(uiImage: illustration).resizable().scaledToFill()
                } else {
                    LinearGradient(colors: [Color(hex: "48BDE5"), Color(hex: "A7E8F7")], startPoint: .topLeading, endPoint: .bottomTrailing)
                    ProgressView().tint(.white)
                }
                if image != nil {
                    // Fit the marks into exactly the same aspect-fit image rectangle.
                    Canvas { context, size in
                        guard let image else { return }
                        let ratio = min(size.width / image.size.width, size.height / image.size.height)
                        let w = image.size.width * ratio, h = image.size.height * ratio
                        func point(_ p: GolfControllerReading.Point) -> CGPoint {
                            CGPoint(x: (size.width-w)/2 + p.x*w, y: (size.height-h)/2 + (1-p.y)*h)
                        }
                        for p in (reading.path ?? []) + (reading.reach ?? []) {
                            let at = point(p); context.fill(Path(ellipseIn: CGRect(x: at.x-1.7, y: at.y-1.7, width: 3.4, height: 3.4)), with: .color(.white))
                        }
                        // a putt's meter marks, coloured like the TV map's power stops, with their feet
                        let stops = [Color(red: 0.52, green: 0.85, blue: 1), Color(red: 0.5, green: 0.95, blue: 0.78), Color(red: 1, green: 0.88, blue: 0.42), Color(red: 1, green: 0.61, blue: 0.36)]
                        for (i, p) in (reading.targets ?? []).enumerated() {
                            let at = point(p), dot = Path(ellipseIn: CGRect(x: at.x-4, y: at.y-4, width: 8, height: 8))
                            context.fill(dot, with: .color(stops[i % stops.count])); context.stroke(dot, with: .color(GolfControllerStyle.ink), lineWidth: 1.2)
                            guard let labels = reading.targetLabels, i < labels.count else { continue }
                            context.draw(Text(labels[i]).font(.system(size: 10, weight: .heavy)).foregroundColor(.white),
                                         at: CGPoint(x: at.x + 8, y: at.y), anchor: .leading)
                        }
                        for (p, color, radius) in [(reading.pin, Color.red, 4.0), (reading.landing, GolfControllerStyle.yellow, 5.0), (reading.ball, Color.white, 6.0)] {
                            guard let p else { continue }; let at = point(p)
                            let shape = Path(ellipseIn: CGRect(x: at.x-radius, y: at.y-radius, width: radius*2, height: radius*2))
                            context.fill(shape, with: .color(color)); context.stroke(shape, with: .color(GolfControllerStyle.ink), lineWidth: 1.5)
                        }
                    }
                }
            }.frame(width: geometry.size.width, height: geometry.size.height).clipped()
        }.accessibilityLabel("Course preview with current ball, pin, and projected shot")
    }
}

private struct GolfControllerClubIcon: View {
    var index: Int
    var body: some View {
        ZStack {
            if index >= 2 && index <= 8, let art = GolfControllerArtwork.club {
                Image(uiImage: art).resizable().scaledToFit()
            } else {
                Canvas { context, size in
                    let sx = size.width / 99, sy = size.height / 108
                    func point(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x*sx, y: y*sy) }
                    var shaft = Path(); shaft.move(to: point(86, 6)); shaft.addLine(to: point(61, 82))
                    context.stroke(shaft, with: .color(Color(white: 0.25)), style: StrokeStyle(lineWidth: 9*sx, lineCap: .round))
                    context.stroke(shaft, with: .linearGradient(Gradient(colors: [.white, .gray, .white]), startPoint: point(77, 30), endPoint: point(88, 35)), style: StrokeStyle(lineWidth: 6*sx, lineCap: .round))
                    let bounds = index == 9 ? CGRect(x: 5*sx, y: 78*sy, width: 60*sx, height: 18*sy) : CGRect(x: 4*sx, y: 65*sy, width: 64*sx, height: 36*sy)
                    let shape = Path(roundedRect: bounds, cornerRadius: (index == 9 ? 5 : 17)*sx)
                    context.fill(shape, with: .linearGradient(Gradient(colors: [Color(white: index == 9 ? 0.92 : 0.37), Color(white: index == 9 ? 0.57 : 0.09)]), startPoint: point(30, 65), endPoint: point(40, 102)))
                    context.stroke(shape, with: .color(Color(white: 0.23)), lineWidth: 1.5*sx)
                    var glint=Path(); glint.move(to: point(15, index == 9 ? 82 : 74)); glint.addLine(to: point(51, index == 9 ? 82 : 70))
                    context.stroke(glint, with: .color(.white.opacity(0.7)), style: StrokeStyle(lineWidth: 2*sx, lineCap: .round))
                }
            }
        }
    }
}
