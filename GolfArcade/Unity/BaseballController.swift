import SwiftUI
import UIKit

/// What Unity's BaseballGame reports 4 times a second (NativeSportsSession.Baseball.cs):
/// phase|role|inning|top|outs|balls|strikes|bases|awayRuns|homeRuns|away|home|pitch|grade|mph|sticker|batter|meter|passTo|
/// starsAway|starsHome|armed|charge|clutch|canSteal|stealFrom|zones|canPickoff.
struct BaseballControllerState: Equatable {
    var phase = "intro", role = "watch", inning = 1, top = true, outs = 0, balls = 0, strikes = 0, bases = 0
    var awayRuns = 0, homeRuns = 0, away = "", home = "", pitch = 0, grade = "", mph = "", sticker = "", batter = "", meter = ""
    /// Pass the phone: the person whose team bats now (empty otherwise).
    var passTo = ""
    /// Each team's star meter (0...3: a whole star buys a super pitch or a super swing), this player's super ready, the swing's
    /// charge (0...1) and the clutch prompt ("dive" / "leap" / "throw" while it is up for this player).
    var starsAway = 0.0, starsHome = 0.0, armed = false, charge = 0.0, clutch = ""
    /// (12-11) The STEAL button is live (this player bats, a runner can go, the pitch is not out yet), the base a runner is
    /// stealing from (0: none), the batter's hot (h) / cold (c) cells once they show (9 characters, row by row from the top as the
    /// catcher sees it; "" hidden) and the THROW OVER button (this player pitches with a runner on).
    var canSteal = false, stealFrom = 0, zones = "", canPickoff = false
    /// (12-11) This player's fielder has the ball: pick the base to throw to.
    var throwPick = false
    /// (12-11 b) The chase is on: this player's fielder is running for the ball (the stick).
    var chaseOn = false
    /// (12-11 c) How easy the catch is from where he is: 0 green, 1 yellow, 2 red.
    var chaseDifficulty = 0
    /// (12-11 d) Two phones: the other player's fielder is running for the ball (1) or they are picking the throw (2).
    var theirFielding = 0

    init() {}
    init(_ line: String) {
        let p = line.split(separator: "|", omittingEmptySubsequences: false).map(String.init)
        guard p.count >= 18 else { return }
        phase = p[0]; role = p[1]; inning = Int(p[2]) ?? 1; top = p[3] == "1"; outs = Int(p[4]) ?? 0
        balls = Int(p[5]) ?? 0; strikes = Int(p[6]) ?? 0; bases = Int(p[7]) ?? 0
        awayRuns = Int(p[8]) ?? 0; homeRuns = Int(p[9]) ?? 0; away = p[10]; home = p[11]
        pitch = Int(p[12]) ?? 0; grade = p[13]; mph = p[14]; sticker = p[15]; batter = p[16]; meter = p[17]
        if p.count > 18 { passTo = p[18] }
        if p.count > 23 {
            starsAway = Double(p[19]) ?? 0; starsHome = Double(p[20]) ?? 0; armed = p[21] == "1"; charge = Double(p[22]) ?? 0; clutch = p[23]
        }
        if p.count > 27 { canSteal = p[24] == "1"; stealFrom = Int(p[25]) ?? 0; zones = p[26]; canPickoff = p[27] == "1" }
        if p.count > 28 { throwPick = p[28] == "1" }
        if p.count > 29 { chaseOn = p[29] == "1" }
        if p.count > 30 { chaseDifficulty = Int(p[30]) ?? 0 }
        if p.count > 31 { theirFielding = Int(p[31]) ?? 0 }
    }

    /// This player's team's stars (pitching: the home side in the top half; batting: the visitors).
    var myStars: Double { pitching ? (top ? starsHome : starsAway) : batting ? (top ? starsAway : starsHome) : 0 }
    var canSuper: Bool { myStars >= 1 && (pitching ? canThrow : batting && phase != "play" && phase != "gameover") }

    var pitching: Bool { role == "pitch" }
    var batting: Bool { role == "bat" }
    /// The THROW button starts a windup only in the set (between pitches).
    var canThrow: Bool { pitching && phase == "prepitch" }
    var inWindup: Bool { pitching && phase == "windup" }
    var gameOver: Bool { phase == "gameover" }
    var skippable: Bool { phase == "play" || phase == "result" }
    func on(_ base: Int) -> Bool { bases & (1 << (base - 1)) != 0 }
}

/// The phone while playing baseball (PLAN_Baseball.md §3, §18). Motion only (12-09): no buttons in play. Pitching is The Show's
/// pinpoint pitching done with the arm: point the phone at the TV to move the target (the TV direction the tennis setup locks), then
/// throw: the way you throw picks the pitch (straight and hard a fastball, the wrist turning over a curve, a sidearm sweep a slider,
/// soft and easy a changeup), how cleanly is its grade and your arm speed its speed. Batting is Wii's: hold the phone like a bat and
/// swing when the pitch arrives (timing pulls it or sends it the other way, bat speed is power, an uppercut lifts it). Fielding:
/// point toward the ring to run, lunge to dive.
struct BaseballPhoneController: View {
    @Bindable var session: SportsSession
    @State private var holding = false
    @State private var aim = CGPoint(x: 0, y: -0.05)   // -1..1 across / up the pad (Unity BaseballGame.SetAim)
    /// Pointing the phone (SportsMotion.pointing, against the TV the setup locked): the pitch target, and in the chase the run.
    @State private var pointer = CGPoint.zero
    /// (12-11, "aim regardless of your positioning") Where the phone pointed when this pitch's aiming began: aiming is measured
    /// from there, not from the TV, so however you stand or hold it, small moves of the phone move the target. Pushed past the
    /// edge of the box, the middle comes along with the phone (it never gets stuck in a corner). Reset each pitch.
    @State private var aimRef: (across: Double, up: Double)?
    /// (12-11 c) Aim first, then lock: a locked target stops following the phone, and only then does a throw pitch.
    @State private var aimLocked = false
    /// The ring's last half second (the tap on LOCK nudges the phone: the lock takes where it pointed just before), and the thumb
    /// on the pad fine-tuning it (pointing pauses while the thumb is down).
    @State private var aimTrail: [(t: CFTimeInterval, p: CGPoint)] = []
    @State private var thumbAiming = false
    /// The motion lesson (BaseballLesson): how to aim, pitch, hit and field with the phone; on the first game, and from "How to play".
    @State private var lesson = BaseballLesson()
    private let pointTick = Timer.publish(every: 1.0 / 20, on: .main, in: .common).autoconnect()
    @State private var charging = false
    /// (12-10, Wii Sports' buttons) The pitch tapped on its card (nil: the throw's shape picks it). Stays picked until tapped again.
    @State private var picked: Int?
    /// Pointing range (degrees either side of the TV's middle) that covers the whole target box: small, so the corners are an easy
    /// tilt of the wrist (was ±22° across, ±14° up).
    static let aimAcross = 20.0, aimUp = 14.0
    /// The clutch prompt, raised by the cue the moment Unity sends it (the state line comes 4 times a second: too late for a dive).
    @State private var clutchPrompt = ""
    /// The fielding chase (Unity BaseballGame.Chase): the pad that steers the fielder nearest the ball, from "chase:on" until
    /// it is caught or drops; where the thumb is on it (-1...1).
    @State private var chasing = false
    @State private var runStick = CGPoint.zero
    /// (12-11) The thumb is on the joystick (the phone's pointing no longer steers the fielder), and the throw pick is up.
    @State private var stickOrigin: CGPoint? = nil
    @State private var lastRunSent: CFTimeInterval = 0
    @State private var throwPicking = false
    /// A base was tapped (the state line still says throwPick for a moment after).
    @State private var throwSent = false
    private var state: BaseballControllerState { BaseballControllerState(session.baseballState) }
    static let superNames = ["ROCKET", "CLIFF DROP", "ZIGZAG", "FLOATER"]

    static let pitches: [(short: String, name: String, speed: String, color: Color)] = [
        ("FB", "4-Seam", "90–99", Color(red: 0.95, green: 0.30, blue: 0.26)),
        ("CB", "Curveball", "74–82", Color(red: 0.30, green: 0.62, blue: 1.00)),
        ("SL", "Slider", "82–88", Color(red: 1.00, green: 0.78, blue: 0.24)),
        ("CH", "Changeup", "80–86", Color(red: 0.40, green: 0.86, blue: 0.48)),
    ]

    var body: some View {
        ZStack {
            panels
            if lesson.step != nil { BaseballLessonView(lesson: lesson, session: session).transition(.opacity).zIndex(5) }
            else if throwPicking || (state.throwPick && !throwSent) { throwPanel }
            else if chasing || state.chaseOn { chasePanel }
            else if state.theirFielding > 0 { theirFieldingPanel }
            else if !clutchPrompt.isEmpty { clutchButton }
        }
        .onChange(of: session.baseballCueCount) { _, _ in
            let cue = session.baseballCue
            if cue == "clutch:dive" || cue == "clutch:leap" || cue == "clutch:throw" { clutchPrompt = String(cue.dropFirst(7)) }
            else if cue.hasPrefix("clutch:") || cue == "half" { clutchPrompt = "" }
            if cue == "throw:pick" { throwPicking = true; throwSent = false; chasing = false; runStick = .zero; session.command("bbRun", value: 0, value2: 0) }
            else if cue.hasPrefix("throw:") || cue == "half" { throwPicking = false }
            if cue == "chase:on" { chasing = true; runStick = .zero; stickOrigin = nil }
            else if cue == "chase:caught" || cue == "chase:missed" || cue == "half" { chasing = false; runStick = .zero }
        }
        .onChange(of: state.phase) { _, phase in if phase != "play" { clutchPrompt = ""; chasing = false; throwPicking = false } }
        // (12-11 b) the state line is the sure word on the chase and the throw pick (a cue can be lost in a burst)
        .onChange(of: state.chaseOn) { _, on in if !on { chasing = false; runStick = .zero; stickOrigin = nil } }
        .onChange(of: state.throwPick) { _, on in if on { throwSent = false } else { throwPicking = false } }
        .onReceive(pointTick) { _ in if lesson.step != nil { lesson.tick(session) } else { followPointing() } }
    }

    /// Twenty times a second: where the phone points. Pitching, it moves the target (only while the phone is held fairly still:
    /// the windup and the throw swing it everywhere, and Unity keeps the target from the moment the windup starts); in the chase
    /// it steers the fielder, across for left and right, up for back (away from the plate) and down to come in.
    private func followPointing() {
        guard let p = session.motion.pointing() else { return }
        if chasing || state.chaseOn {
            return    // (12-11) the joystick steers him now (chasePanel's drag)
        }
        if state.pitching && state.canThrow && !state.inWindup && !aimLocked && !thumbAiming && p.rate < 2.2 {
            // ±16° across and ±10° up and down cover the whole target box, measured from where the phone pointed as this pitch's
            // aiming began (the target starts where it was)
            if aimRef == nil { aimRef = (p.across - Double(aim.x) * Self.aimAcross, p.up - Double(aim.y) * Self.aimUp) }
            guard var ref = aimRef else { return }
            var dx = p.across - ref.across
            if dx > 180 { dx -= 360 } else if dx < -180 { dx += 360 }
            var dy = p.up - ref.up
            // past the edge: drag the middle along
            if dx > Self.aimAcross { ref.across += dx - Self.aimAcross; dx = Self.aimAcross } else if dx < -Self.aimAcross { ref.across += dx + Self.aimAcross; dx = -Self.aimAcross }
            if dy > Self.aimUp { ref.up += dy - Self.aimUp; dy = Self.aimUp } else if dy < -Self.aimUp { ref.up += dy + Self.aimUp; dy = -Self.aimUp }
            aimRef = ref
            let x = max(-1, min(1, dx / Self.aimAcross)), y = max(-1, min(1, dy / Self.aimUp))
            // (12-11 c) steady: a hand's small shake is ignored, a slow move is smoothed hard, a big move follows quickly
            let d = hypot(x - aim.x, y - aim.y)
            guard d > 0.02 else { return }
            let k = min(0.55, 0.12 + d * 1.6)
            let next = CGPoint(x: aim.x + (x - aim.x) * k, y: aim.y + (y - aim.y) * k)
            aim = next
            noteAim()
            session.command("bbAim", value: aim.x, value2: aim.y)
        }
    }

    private var panels: some View {
        VStack(spacing: 14) {
            scoreBar
            if state.gameOver { Spacer(); finishButton; Spacer() }
            else if !state.passTo.isEmpty && (state.phase == "switch" || state.phase == "intro") { passPanel }
            else if state.pitching { pitchingPanel }
            else if state.batting { battingPanel }
            else { watchingPanel }
            if state.skippable && !state.gameOver {
                Button { session.command("bbSkip") } label: {
                    Text("SKIP").font(MSBrand.font(.button, 18)).foregroundStyle(MSBrand.white).padding(.horizontal, 26).frame(height: 40)
                        .overlay(Capsule().stroke(MSBrand.white.opacity(0.6), lineWidth: 2))
                }.buttonStyle(.plain).accessibilityIdentifier("baseball-skip")
            }
        }
        .padding(.horizontal, 18).padding(.vertical, 16)
        .background(LinearGradient(stops: [.init(color: MSBrand.navyDeep, location: 0), .init(color: MSBrand.royal, location: 0.24), .init(color: MSBrand.royal, location: 1)],
                                   startPoint: .top, endPoint: .bottom).ignoresSafeArea())
        .statusBarHidden().persistentSystemOverlays(.hidden)
        .onChange(of: state.phase) { _, phase in
            if phase != "prepitch" && phase != "windup" { holding = false }
            if phase == "prepitch" { aimRef = nil; aimLocked = false; thumbAiming = false; aimTrail = []; session.command("bbLock", value: 0) }    // each pitch: aiming starts from wherever the phone points now
        }
        .onDisappear { if holding { session.command("bbThrow", value: 0) }; if charging { session.command("bbCharge", value: 0) } }
        .onAppear { BaseballHaptics.prepare(); session.command("bbTouch", value: 0); lesson.openFirstTime(session) }
        .onChange(of: state.phase) { old, _ in if old.isEmpty || old == "intro" { session.command("bbTouch", value: 0) } }
    }

    // ---------------------------------------------------------------- the score bar
    private var scoreBar: some View {
        VStack(spacing: 8) {
            HStack {
                Spacer()
                Button { lesson.open(session) } label: {
                    Label("How to play", systemImage: "questionmark.circle.fill")
                        .font(MSBrand.font(.hudLabel, 13)).foregroundStyle(MSBrand.white).padding(.horizontal, 12).frame(height: 30)
                        .background(MSBrand.navyDeep.opacity(0.8), in: Capsule())
                }.buttonStyle(.plain).accessibilityIdentifier("baseball-howto")
            }
            scoreLine
        }
    }

    private var scoreLine: some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 6) {
                teamLine(state.away, state.awayRuns, stars: state.starsAway, color: Self.awayColor, up: state.top)
                teamLine(state.home, state.homeRuns, stars: state.starsHome, color: Self.homeColor, up: !state.top)
            }
            Rectangle().fill(MSBrand.white.opacity(0.18)).frame(width: 2, height: 64)
            VStack(spacing: 2) {
                Image(systemName: "triangle.fill").font(.system(size: 10, weight: .black)).foregroundStyle(state.top ? MSBrand.gold : MSBrand.white.opacity(0.18))
                Text("\(state.inning)").font(MSBrand.font(.hudNumber, 26)).foregroundStyle(MSBrand.white).monospacedDigit()
                Image(systemName: "triangle.fill").font(.system(size: 10, weight: .black)).rotationEffect(.degrees(180)).foregroundStyle(state.top ? MSBrand.white.opacity(0.18) : MSBrand.gold)
            }
            diamond
            VStack(alignment: .leading, spacing: 4) {
                countLights("B", lit: state.balls, of: 3, color: Self.ballGreen)
                countLights("S", lit: state.strikes, of: 2, color: MSBrand.gold)
                countLights("O", lit: state.outs, of: 2, color: MSBrand.error)
            }
        }
        .padding(.horizontal, 12).padding(.vertical, 10)
        .frame(maxWidth: .infinity)
        .background(MSBrand.navyDeep.opacity(0.94), in: RoundedRectangle(cornerRadius: 18))
        .overlay(RoundedRectangle(cornerRadius: 18).stroke(MSBrand.white, lineWidth: 3))
        .shadow(color: MSBrand.shadowInk.opacity(0.4), radius: 0, y: 5)
    }

    static let awayColor = Color(red: 0.16, green: 0.30, blue: 0.62), homeColor = Color(red: 0.10, green: 0.55, blue: 0.36)
    static let ballGreen = Color(red: 0.36, green: 0.88, blue: 0.46)

    private func teamLine(_ name: String, _ runs: Int, stars: Double, color: Color, up: Bool) -> some View {
        HStack(spacing: 7) {
            Circle().fill(up ? MSBrand.gold : .clear).frame(width: 7, height: 7)
            Text(String(name.uppercased().prefix(3))).font(MSBrand.font(.title, 17)).foregroundStyle(MSBrand.white)
                .frame(width: 50, height: 26).background(color, in: RoundedRectangle(cornerRadius: 7))
            HStack(spacing: 1) {
                ForEach(0..<3, id: \.self) { i in
                    Image(systemName: "star.fill").font(.system(size: 9, weight: .black))
                        .foregroundStyle(Double(i) + 1 <= stars ? MSBrand.gold : MSBrand.white.opacity(0.18))
                }
            }
            Text("\(runs)").font(MSBrand.font(.hudNumber, 24)).foregroundStyle(MSBrand.white).monospacedDigit().frame(minWidth: 22, alignment: .trailing)
                .contentTransition(.numericText()).animation(.spring(response: 0.3, dampingFraction: 0.5), value: runs)
        }
    }

    private func countLights(_ label: String, lit: Int, of count: Int, color: Color) -> some View {
        HStack(spacing: 4) {
            Text(label).font(MSBrand.font(.hudNumber, 13)).foregroundStyle(MSBrand.n300).frame(width: 12)
            ForEach(0..<count, id: \.self) { i in
                Circle().fill(i < lit ? color : MSBrand.white.opacity(0.16)).frame(width: 11, height: 11)
                    .scaleEffect(i < lit ? 1 : 0.85).animation(.spring(response: 0.25, dampingFraction: 0.45), value: lit)
            }
        }
    }

    private var diamond: some View {
        ZStack {
            Path { p in p.move(to: CGPoint(x: 22, y: 38)); p.addLine(to: CGPoint(x: 38, y: 22)); p.addLine(to: CGPoint(x: 22, y: 6)); p.addLine(to: CGPoint(x: 6, y: 22)); p.closeSubpath() }
                .stroke(MSBrand.white.opacity(0.22), lineWidth: 1.5)
            ForEach([(1, CGPoint(x: 38, y: 22)), (2, CGPoint(x: 22, y: 6)), (3, CGPoint(x: 6, y: 22))], id: \.0) { base, at in
                Rectangle().fill(state.on(base) ? MSBrand.gold : MSBrand.white.opacity(0.2)).frame(width: 12, height: 12).rotationEffect(.degrees(45)).position(at)
            }
        }
        .frame(width: 44, height: 44)
    }

    // ---------------------------------------------------------------- pitching
    /// Motion play's pitch card: no buttons, the way you throw picks the pitch (Unity BaseballPitch.ReadThrow); the pitch the
    /// last throw made lights up.
    static let motions: [(icon: String, how: String)] = [
        ("arrow.up.forward", "Throw straight and hard"),
        ("arrow.uturn.down", "Turn your wrist over as you throw"),
        ("arrow.left.and.right", "Sweep it sidearm across your body"),
        ("tortoise.fill", "Throw it soft and easy"),
    ]
    private var thrownPitch: Int? { state.pitching && (state.phase == "pitch" || state.phase == "play" || state.phase == "result") && !state.mph.isEmpty ? state.pitch : nil }

    private var pitchCard: some View {
        LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
            ForEach(Array(Self.pitches.enumerated()), id: \.offset) { i, p in
                let lit = thrownPitch.map { $0 == i } ?? (picked == i)
                HStack(spacing: 9) {
                    Image(systemName: Self.motions[i].icon).font(.system(size: 17, weight: .black)).foregroundStyle(MSBrand.navyInk)
                        .frame(width: 38, height: 38).background(p.color, in: RoundedRectangle(cornerRadius: 9))
                    VStack(alignment: .leading, spacing: 1) {
                        Text(p.name).font(MSBrand.font(.heading, 16)).foregroundStyle(MSBrand.white)
                        Text(Self.motions[i].how).font(MSBrand.font(.caption, 11)).foregroundStyle(MSBrand.n300).lineLimit(2).minimumScaleFactor(0.8)
                    }
                    Spacer(minLength: 0)
                }
                .padding(.horizontal, 9).frame(height: 60)
                .background(RoundedRectangle(cornerRadius: 14).fill(lit ? AnyShapeStyle(LinearGradient(colors: [p.color.opacity(0.55), MSBrand.bright], startPoint: .leading, endPoint: .trailing)) : AnyShapeStyle(MSBrand.navyDeep.opacity(0.92))))
                .overlay(RoundedRectangle(cornerRadius: 14).stroke(lit ? MSBrand.white : MSBrand.white.opacity(0.3), lineWidth: lit ? 3 : 1.5))
                .shadow(color: lit ? p.color.opacity(0.7) : .clear, radius: 10)
                .scaleEffect(lit ? 1.04 : 1).animation(.spring(response: 0.25, dampingFraction: 0.6), value: lit)
                .overlay(alignment: .topTrailing) {
                    if picked == i { Image(systemName: "checkmark.circle.fill").font(.system(size: 16, weight: .bold)).foregroundStyle(MSBrand.white).padding(5) }
                }
                .contentShape(Rectangle())
                .onTapGesture {
                    // tap a card to pick that pitch (the throw then only sets its speed); tap it again to let the throw pick
                    picked = picked == i ? nil : i
                    session.command("bbPitch", value: Double(picked ?? -1))
                    BaseballHaptics.cue("pick")
                }
                .accessibilityElement(children: .combine).accessibilityIdentifier("baseball-motion-\(p.short)")
                .accessibilityAddTraits(.isButton)
            }
        }
    }

    private var pitchingPanel: some View {
        VStack(spacing: 14) {
            pitchCard
            targetPad.frame(maxHeight: .infinity)
                .contentShape(Rectangle())
            if state.canThrow { lockButton }
            if state.canPickoff || state.stealFrom > 0 { pickoffRow }
            Text(state.inWindup ? (picked.map { "Now throw your \(Self.pitches[$0].name)!" } ?? "Now throw: the way you throw picks the pitch")
                 : state.canThrow ? (aimLocked ? "Locked! Now throw the phone like a pitch" : "1 · Point the phone (or drag the ring) to aim   2 · Tap LOCK   3 · Throw")
                 : state.mph.isEmpty ? "Get ready…" : "\(Self.pitches[min(3, max(0, state.pitch))].name) · \(gradeText) · \(state.mph) mph")
                .font(MSBrand.font(.caption, 15)).foregroundStyle(MSBrand.n300).multilineTextAlignment(.center)
        }
    }

    private func noteAim() {
        let now = CACurrentMediaTime()
        aimTrail.append((now, aim)); aimTrail.removeAll { now - $0.t > 0.6 }
    }

    private func toggleLock() {
        guard state.canThrow else { return }
        if !aimLocked, !thumbAiming {
            // where the ring was a quarter second before the tap (before the thumb's tap moved the phone)
            let now = CACurrentMediaTime()
            if let before = aimTrail.last(where: { now - $0.t >= 0.25 }) ?? aimTrail.first, before.p != aim {
                aim = before.p
                session.command("bbAim", value: aim.x, value2: aim.y)
            }
        }
        aimLocked.toggle()
        session.command("bbLock", value: aimLocked ? 1 : 0)
        if !aimLocked { aimRef = nil }    // aim again from wherever the phone points now
        BaseballHaptics.cue("pick")
        if aimLocked { UIImpactFeedbackGenerator(style: .heavy).impactOccurred() }
    }

    /// (12-11 c) Step two: lock the target where the phone aimed it (tap again to aim again).
    private var lockButton: some View {
        Button { toggleLock() } label: {
            Label(aimLocked ? "AIM LOCKED · tap to re-aim" : "LOCK AIM", systemImage: aimLocked ? "lock.fill" : "scope")
                .font(MSBrand.font(.button, 22)).foregroundStyle(aimLocked ? MSBrand.white : MSBrand.navyInk)
                .frame(maxWidth: .infinity).frame(height: 64)
                .background(aimLocked ? AnyShapeStyle(Color(red: 0.2, green: 0.7, blue: 0.4)) : AnyShapeStyle(LinearGradient(colors: [MSBrand.gold, MSBrand.goldWordmark], startPoint: .top, endPoint: .bottom)), in: RoundedRectangle(cornerRadius: 16))
                .overlay(RoundedRectangle(cornerRadius: 16).stroke(MSBrand.white, lineWidth: 3))
        }
        .buttonStyle(.plain).accessibilityIdentifier("baseball-lock")
    }

    /// The target: the strike zone (the inner box) inside the area a pitch can be aimed at; the ring follows where the phone points.
    private var targetPad: some View {
        GeometryReader { g in
            let w = g.size.width, h = g.size.height
            // the aim box spans x -0.36..0.36 m, y 0.32..1.22 m (Unity BaseballGame.AimMin/Max); the zone is ±0.253 m, 0.42..1.11 m
            let zx0 = w * (0.5 - 0.253 / 0.72), zx1 = w * (0.5 + 0.253 / 0.72)
            let zy0 = h * (1 - (1.11 - 0.32) / 0.90), zy1 = h * (1 - (0.42 - 0.32) / 0.90)
            ZStack {
                RoundedRectangle(cornerRadius: 14).fill(MSBrand.navyInk.opacity(0.7))
                // (12-11) the batter's hot (red) and cold (blue) spots, once he has been up before
                if state.zones.count == 9 {
                    ForEach(Array(state.zones.enumerated()), id: \.offset) { i, z in
                        if z != "." {
                            let cw = (zx1 - zx0) / 3, chh = (zy1 - zy0) / 3
                            Rectangle().fill(z == "h" ? MSBrand.error.opacity(0.45) : Color(red: 0.3, green: 0.6, blue: 1).opacity(0.4))
                                .frame(width: cw, height: chh)
                                .position(x: zx0 + cw * (CGFloat(i % 3) + 0.5), y: zy0 + chh * (CGFloat(i / 3) + 0.5))
                        }
                    }
                }
                Path { p in
                    p.addRect(CGRect(x: zx0, y: zy0, width: zx1 - zx0, height: zy1 - zy0))
                    for i in 1...2 {
                        let x = zx0 + (zx1 - zx0) * CGFloat(i) / 3, y = zy0 + (zy1 - zy0) * CGFloat(i) / 3
                        p.move(to: CGPoint(x: x, y: zy0)); p.addLine(to: CGPoint(x: x, y: zy1))
                        p.move(to: CGPoint(x: zx0, y: y)); p.addLine(to: CGPoint(x: zx1, y: y))
                    }
                }.stroke(MSBrand.white.opacity(0.7), lineWidth: 2)
                ZStack {
                    if aimLocked { Circle().fill(Self.pitches[min(3, max(0, state.pitch))].color.opacity(0.55)) }
                    Circle().stroke(aimLocked ? MSBrand.white : Self.pitches[min(3, max(0, state.pitch))].color, lineWidth: 5)
                    if aimLocked { Image(systemName: "lock.fill").font(.system(size: 14, weight: .bold)).foregroundStyle(MSBrand.white) }
                }
                .frame(width: aimLocked ? 44 : 38, height: aimLocked ? 44 : 38)
                .position(x: (aim.x + 1) / 2 * w, y: (1 - (aim.y + 1) / 2) * h)
                if state.zones.count == 9 {
                    Text("RED: HE HITS IT · BLUE: HE DOESN'T").font(MSBrand.font(.hudLabel, 10)).tracking(1).foregroundStyle(MSBrand.n300).position(x: w / 2, y: h - 28)
                }
                Text("CATCHER'S VIEW").font(MSBrand.font(.hudLabel, 11)).tracking(2).foregroundStyle(MSBrand.n300).position(x: w / 2, y: h - 12)
            }
            .contentShape(Rectangle())
            // (12-11 c) the thumb fine-tunes the ring: drag it on the pad (a tap locks, as the LOCK button does)
            .gesture(DragGesture(minimumDistance: 6)
                .onChanged { v in
                    guard state.canThrow, !aimLocked else { return }
                    thumbAiming = true
                    aim = CGPoint(x: max(-1, min(1, v.location.x / w * 2 - 1)), y: max(-1, min(1, 1 - v.location.y / h * 2)))
                    session.command("bbAim", value: aim.x, value2: aim.y)
                }
                .onEnded { _ in
                    guard thumbAiming else { return }
                    thumbAiming = false; aimRef = nil    // pointing picks up from here
                    if state.canThrow && !aimLocked { aimTrail = []; toggleLock() }   // let go: locked where the thumb left it
                })
            .simultaneousGesture(TapGesture().onEnded { toggleLock() })
            .overlay(alignment: .top) {
                Label(aimLocked ? "LOCKED · THROW!" : "POINT THE PHONE TO AIM", systemImage: aimLocked ? "lock.fill" : "scope").font(MSBrand.font(.hudLabel, 11)).tracking(1.5).foregroundStyle(MSBrand.n300).padding(.top, 8)
            }
        }
        .frame(minHeight: 170)
        .opacity(state.canThrow ? 1 : 0.6)
    }


    /// (12-11) The runner: RUNNER GOING! when the other side sends him, and THROW OVER (before the pitch) to try to pick him off.
    private var pickoffRow: some View {
        HStack(spacing: 10) {
            if state.stealFrom > 0 {
                Text("RUNNER GOING!").font(MSBrand.font(.title, 20)).foregroundStyle(MSBrand.navyInk)
                    .padding(.horizontal, 12).frame(height: 48).background(MSBrand.gold, in: RoundedRectangle(cornerRadius: 12))
                    .transition(.scale.combined(with: .opacity))
            }
            Button { session.command("bbPickoff"); BaseballHaptics.cue("pick") } label: {
                Label("THROW OVER", systemImage: "arrow.turn.up.right").font(MSBrand.font(.button, 18)).foregroundStyle(MSBrand.white)
                    .frame(maxWidth: .infinity).frame(height: 48)
                    .background(state.stealFrom > 0 ? MSBrand.error : MSBrand.navyDeep, in: RoundedRectangle(cornerRadius: 12))
                    .overlay(RoundedRectangle(cornerRadius: 12).stroke(MSBrand.white, lineWidth: 2))
            }
            .buttonStyle(.plain).disabled(!state.canPickoff).opacity(state.canPickoff ? 1 : 0.4)
            .accessibilityIdentifier("baseball-pickoff")
        }
        .animation(.spring(response: 0.3, dampingFraction: 0.6), value: state.stealFrom)
    }

    private var gradeText: String {
        switch state.grade { case "Perfect": "PERFECT!"; case "Good": "Good"; case "Ok": "OK"; case "Bad": "Missed your spot"; default: state.grade }
    }

    // ---------------------------------------------------------------- batting
    private var battingPanel: some View {
        VStack(spacing: 14) {
            batterCard
            ZStack {
                if !state.sticker.isEmpty || state.phase == "pitch" { Sunburst(color: state.sticker.isEmpty ? MSBrand.gold : Self.stickerColor(state.sticker)).frame(width: 300, height: 300).opacity(0.5) }
                if state.sticker.isEmpty && state.phase != "pitch" {
                    Text("Hold the phone like a bat").font(MSBrand.font(.heading, 22)).foregroundStyle(MSBrand.n300)
                } else {
                    ChunkyText(text: state.sticker.isEmpty ? "SWING!" : state.sticker, size: state.sticker.count > 10 ? 40 : 54,
                               fill: state.sticker.isEmpty ? MSBrand.gold : Self.stickerColor(state.sticker))
                        .id(state.sticker.isEmpty ? "swing" : state.sticker)
                        .transition(.scale(scale: 0.2).combined(with: .opacity))
                }
            }
            .frame(height: 110).clipped()
            .animation(.spring(response: 0.32, dampingFraction: 0.5), value: state.sticker)
            if state.canSteal || state.stealFrom > 0 { stealButton }
            if state.zones.count == 9 { zoneHint }
            Spacer(minLength: 0)
            BaseballMotionArt(kind: .swing).frame(height: 190)
            Spacer(minLength: 0)
            Text(state.mph.isEmpty ? "Swing the phone like a bat as the pitch arrives. Wiggle it and the bat wiggles; stop half way to check your swing; hold it flat to bunt."
                 : "Last pitch \(state.mph) mph · \(Self.pitches[min(3, max(0, state.pitch))].name)")
                .font(MSBrand.font(.caption, 15)).foregroundStyle(MSBrand.n300).multilineTextAlignment(.center)
        }
    }

    /// (12-11) STEAL: the lead runner goes on this pitch (tap before the pitch is thrown; the pitcher sees RUNNER GOING!).
    private var stealButton: some View {
        Button { session.command("bbSteal"); BaseballHaptics.cue("pick") } label: {
            HStack(spacing: 10) {
                Image(systemName: "figure.run").font(.system(size: 22, weight: .black))
                Text(state.stealFrom > 0 ? "RUNNER GOING!" : state.on(2) && !state.on(3) ? "STEAL THIRD" : "STEAL SECOND").font(MSBrand.font(.button, 20))
            }
            .foregroundStyle(state.stealFrom > 0 ? MSBrand.navyInk : MSBrand.white)
            .frame(maxWidth: .infinity).frame(height: 54)
            .background(state.stealFrom > 0 ? MSBrand.gold : Self.ballGreen.opacity(0.85), in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).stroke(MSBrand.white, lineWidth: 2))
        }
        .buttonStyle(.plain).disabled(!state.canSteal)
        .accessibilityIdentifier("baseball-steal")
    }

    /// (12-11) This batter's hot and cold spots, small: wait for a pitch in the red.
    private var zoneHint: some View {
        HStack(spacing: 10) {
            VStack(spacing: 2) {
                ForEach(0..<3, id: \.self) { r in
                    HStack(spacing: 2) {
                        ForEach(0..<3, id: \.self) { c in
                            let z = Array(state.zones)[r * 3 + c]
                            Rectangle().fill(z == "h" ? MSBrand.error : z == "c" ? Color(red: 0.3, green: 0.6, blue: 1) : MSBrand.white.opacity(0.15)).frame(width: 14, height: 14)
                        }
                    }
                }
            }
            Text("Your hot spots: wait for a pitch in the red").font(MSBrand.font(.caption, 14)).foregroundStyle(MSBrand.n300)
            Spacer(minLength: 0)
        }
        .padding(8).background(MSBrand.navyDeep.opacity(0.7), in: RoundedRectangle(cornerRadius: 12))
    }

    private var batterCard: some View {
        HStack(spacing: 12) {
            Image(systemName: "figure.baseball").font(.system(size: 28, weight: .bold)).foregroundStyle(MSBrand.white)
                .frame(width: 52, height: 52).background(state.top ? Self.awayColor : Self.homeColor, in: RoundedRectangle(cornerRadius: 12))
            VStack(alignment: .leading, spacing: 0) {
                Text("AT BAT").font(MSBrand.font(.hudLabel, 12)).tracking(2).foregroundStyle(MSBrand.gold)
                Text(state.batter.uppercased()).font(MSBrand.font(.title, 28)).foregroundStyle(MSBrand.white).lineLimit(1).minimumScaleFactor(0.6)
            }
            Spacer(minLength: 0)
            if !state.mph.isEmpty {
                VStack(alignment: .trailing, spacing: 0) {
                    Text(state.mph).font(MSBrand.font(.hudNumber, 26)).foregroundStyle(MSBrand.white)
                    Text("MPH").font(MSBrand.font(.hudLabel, 11)).tracking(1.5).foregroundStyle(MSBrand.n300)
                }
            }
        }
        .padding(10)
        .background(MSBrand.navyDeep.opacity(0.85), in: RoundedRectangle(cornerRadius: 16))
        .overlay(RoundedRectangle(cornerRadius: 16).stroke(MSBrand.white.opacity(0.4), lineWidth: 1.5))
    }

    static func stickerColor(_ s: String) -> Color {
        if s.contains("HOME RUN") || s.contains("GRAND SLAM") || s.contains("WALK-OFF") || s.contains("CATCH") || s.contains("ROBBED") { return MSBrand.gold }
        if s.contains("STRIKE") || s.contains("OUT") || s.contains("DOUBLE PLAY") || s.contains("MISS") { return MSBrand.error }
        if s.contains("SINGLE") || s.contains("DOUBLE") || s.contains("TRIPLE") || s.contains("WALK") { return ballGreen }
        return MSBrand.white
    }



    // ---------------------------------------------------------------- the arcade's moves

    /// The chase: a big run pad (drag toward the gold ring as the TV shows it: up is away from the plate) and DIVE under it.
    /// Let go and he jogs to the ring by himself; a lunge of the phone dives too.
    private var chasePanel: some View {
        // (12-11 b) a floating stick: the thumb goes down anywhere on the screen and that is the middle; drag from there
        GeometryReader { g in
            let r: CGFloat = 70
            let home = CGPoint(x: g.size.width / 2, y: g.size.height * 0.58)
            let c = stickOrigin ?? home
            ZStack {
                VStack(spacing: 8) {
                    Text(chaseWord).font(MSBrand.font(.title, 44)).foregroundStyle(chaseColor)
                        .animation(.easeInOut(duration: 0.15), value: state.chaseDifficulty)
                    Text("Put your thumb down anywhere and drag: up runs out, down comes in, left and right go across. Lunge with the phone to dive.")
                        .font(MSBrand.font(.caption, 16)).foregroundStyle(MSBrand.white.opacity(0.85)).multilineTextAlignment(.center)
                    Spacer()
                }
                .padding(22)
                Circle().fill(MSBrand.navyInk.opacity(0.75)).frame(width: r * 2.4, height: r * 2.4).position(c)
                Circle().stroke(chaseColor, lineWidth: 6).frame(width: r * 2.4, height: r * 2.4).position(c)
                Image(systemName: "arrow.up").font(.system(size: 24, weight: .bold)).foregroundStyle(MSBrand.white.opacity(0.5))
                    .position(x: c.x, y: c.y - r * 1.2 + 22)
                Circle().fill(LinearGradient(colors: [MSBrand.gold, MSBrand.goldWordmark], startPoint: .top, endPoint: .bottom))
                    .frame(width: 88, height: 88).shadow(color: MSBrand.shadowInk.opacity(0.4), radius: 8, y: 5)
                    .position(x: c.x + runStick.x * r, y: c.y - runStick.y * r)
            }
            .frame(width: g.size.width, height: g.size.height)
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0)
                .onChanged { v in
                    if stickOrigin == nil { stickOrigin = v.startLocation; BaseballHaptics.cue("pick") }
                    let o = stickOrigin ?? v.startLocation
                    var x = (v.location.x - o.x) / r, y = -(v.location.y - o.y) / r
                    let m = (x * x + y * y).squareRoot()
                    if m > 1 { x /= m; y /= m }
                    runStick = CGPoint(x: x, y: y)
                    sendRun(x, y)
                }
                .onEnded { _ in
                    stickOrigin = nil; runStick = .zero
                    sendRun(0, 0, force: true)
                })
        }
        .background(ZStack { MSBrand.royal.opacity(0.97); chaseColor.opacity(0.22) }.ignoresSafeArea())
        .animation(.easeInOut(duration: 0.2), value: state.chaseDifficulty)
        .accessibilityIdentifier("baseball-chase")
        .transition(.opacity)
    }

    /// (12-11 c) The catch's colour, as the ring on the TV: green easy, yellow hustle, red dive for it.
    private var chaseColor: Color {
        switch state.chaseDifficulty {
        case 0: Color(red: 0.25, green: 0.95, blue: 0.35)
        case 1: Color(red: 1.0, green: 0.85, blue: 0.2)
        default: Color(red: 1.0, green: 0.25, blue: 0.2)
        }
    }
    private var chaseWord: String { state.chaseDifficulty == 0 ? "EASY ONE" : state.chaseDifficulty == 1 ? "HUSTLE!" : "DIVE FOR IT!" }

    /// The stick to Unity: at most 30 times a second (every drag event would flood the bridge), always the release.
    private func sendRun(_ x: CGFloat, _ y: CGFloat, force: Bool = false) {
        let now = CACurrentMediaTime()
        if !force && now - lastRunSent < 1.0 / 30 { return }
        lastRunSent = now
        session.command("bbRun", value: Double(x), value2: Double(y))
    }

    /// (12-11 d, "each see what they need on their end") The batting player's phone while the other player fields the ball: who
    /// has it, the runners on, and that their throw is coming (the TV shows the chase).
    private var theirFieldingPanel: some View {
        VStack(spacing: 16) {
            Spacer()
            Image(systemName: state.theirFielding == 2 ? "baseball.fill" : "figure.run").font(.system(size: 64, weight: .bold)).foregroundStyle(MSBrand.gold)
            Text(state.theirFielding == 2 ? "THEY HAVE IT!" : "THEY'RE CHASING IT!").font(MSBrand.font(.title, 40)).foregroundStyle(MSBrand.white)
            Text(state.theirFielding == 2 ? "Picking where to throw… watch your runners on the TV" : "Their fielder is running it down on the TV. Run hard!")
                .font(MSBrand.font(.caption, 17)).foregroundStyle(MSBrand.white.opacity(0.85)).multilineTextAlignment(.center)
            runnersDiamond.frame(width: 150, height: 150)
            Spacer()
        }
        .padding(24)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(MSBrand.royal.opacity(0.97).ignoresSafeArea())
        .accessibilityIdentifier("baseball-their-fielding")
        .transition(.opacity)
    }

    /// The bases from above: the occupied ones lit.
    private var runnersDiamond: some View {
        GeometryReader { g in
            let w = g.size.width, h = g.size.height
            let pts: [(Int, CGPoint)] = [(2, CGPoint(x: w / 2, y: h * 0.12)), (3, CGPoint(x: w * 0.12, y: h * 0.5)), (1, CGPoint(x: w * 0.88, y: h * 0.5))]
            ZStack {
                Path { p in p.move(to: CGPoint(x: w / 2, y: h * 0.88)); p.addLine(to: pts[2].1); p.addLine(to: pts[0].1); p.addLine(to: pts[1].1); p.closeSubpath() }
                    .stroke(MSBrand.white.opacity(0.4), lineWidth: 3)
                ForEach(pts, id: \.0) { b, at in
                    Rectangle().fill(state.on(b) ? MSBrand.gold : MSBrand.navyInk).frame(width: 30, height: 30).rotationEffect(.degrees(45))
                        .overlay(Rectangle().stroke(MSBrand.white, lineWidth: 2).frame(width: 30, height: 30).rotationEffect(.degrees(45)))
                        .position(at)
                }
                Image(systemName: "pentagon.fill").font(.system(size: 22)).foregroundStyle(MSBrand.white).rotationEffect(.degrees(180)).position(x: w / 2, y: h * 0.88)
            }
        }
    }

    /// (12-11) He has the ball: where to throw it. The TV holds the play (in slow motion) until a base is picked; after a few
    /// seconds the throw goes to the best base by itself.
    private var throwPanel: some View {
        VStack(spacing: 16) {
            Text("THROW IT!").font(MSBrand.font(.title, 48)).foregroundStyle(MSBrand.gold)
            Text("Tap the base to throw to").font(MSBrand.font(.caption, 16)).foregroundStyle(MSBrand.white.opacity(0.85))
            GeometryReader { g in
                let w = g.size.width, h = g.size.height
                let pts: [(Int, String, CGPoint)] = [(2, "2B", CGPoint(x: w / 2, y: h * 0.16)), (3, "3B", CGPoint(x: w * 0.16, y: h * 0.5)),
                                                     (1, "1B", CGPoint(x: w * 0.84, y: h * 0.5)), (4, "HOME", CGPoint(x: w / 2, y: h * 0.84))]
                ZStack {
                    Path { p in p.move(to: pts[3].2); p.addLine(to: pts[2].2); p.addLine(to: pts[0].2); p.addLine(to: pts[1].2); p.closeSubpath() }
                        .stroke(MSBrand.white.opacity(0.35), lineWidth: 3)
                    ForEach(pts, id: \.0) { b, name, at in
                        Button { session.command("bbThrowTo", value: Double(b)); throwPicking = false; throwSent = true; BaseballHaptics.cue("pick") } label: {
                            Text(name).font(MSBrand.font(.title, b == 4 ? 24 : 28)).foregroundStyle(MSBrand.navyInk)
                                .frame(width: 104, height: 104)
                                .background(state.on(b) || b == 4 ? MSBrand.gold : MSBrand.white, in: RoundedRectangle(cornerRadius: 18))
                                .overlay(RoundedRectangle(cornerRadius: 18).stroke(MSBrand.navyInk, lineWidth: 3))
                                .rotationEffect(.degrees(b == 4 ? 0 : 0))
                        }
                        .buttonStyle(.plain).position(at).accessibilityIdentifier("baseball-throw-\(b)")
                    }
                }
            }
            .frame(minHeight: 300)
        }
        .padding(22)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(MSBrand.royal.opacity(0.97).ignoresSafeArea())
        .transition(.opacity)
    }

    /// The clutch play: one big button over everything, the moment the fielder goes for it (in motion play a lunge of the phone
    /// dives or leaps and a flick throws; the button works too).
    private var clutchButton: some View {
        Group {
            VStack(spacing: 8) {
                Text(clutchPrompt == "leap" ? "CLIMB!" : clutchPrompt == "throw" ? "THROW!" : "DIVE!").font(MSBrand.font(.title, 76)).foregroundStyle(MSBrand.navyInk)
                Text(clutchPrompt == "throw" ? "Flick the phone as the ring closes on the TV" : clutchPrompt == "leap" ? "Flick the phone UP as the ring closes to rob the home run" : "Lunge with the phone as the ring closes on the TV")
                    .font(MSBrand.font(.caption, 16)).foregroundStyle(MSBrand.navyInk.opacity(0.8)).multilineTextAlignment(.center)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(LinearGradient(colors: [MSBrand.gold, MSBrand.goldWordmark], startPoint: .top, endPoint: .bottom), in: RoundedRectangle(cornerRadius: 34))
            .overlay(RoundedRectangle(cornerRadius: 34).stroke(MSBrand.white, lineWidth: 5))
            .padding(18)
        }
        .allowsHitTesting(false).accessibilityIdentifier("baseball-dive")
        .transition(.scale.combined(with: .opacity))
    }

    // ---------------------------------------------------------------- pass the phone, between halves
    private var passPanel: some View {
        VStack(spacing: 14) {
            Spacer()
            Image(systemName: "arrow.left.arrow.right").font(.system(size: 54, weight: .bold)).foregroundStyle(MSBrand.gold)
            Text("Pass the phone to").font(MSBrand.font(.body, 20)).foregroundStyle(MSBrand.n300)
            Text(state.passTo).font(MSBrand.font(.title, 46)).foregroundStyle(MSBrand.white)
            Text("\(state.top ? state.away : state.home) bat now. The computer pitches for the other side.").font(MSBrand.font(.caption, 15)).foregroundStyle(MSBrand.n300).multilineTextAlignment(.center)
            Spacer()
        }
    }

    // ---------------------------------------------------------------- watching (the computer pitches, a friend bats...)
    private var watchingPanel: some View {
        VStack(spacing: 12) {
            Spacer()
            ZStack {
                Sunburst(color: state.sticker.isEmpty ? MSBrand.glow : Self.stickerColor(state.sticker)).frame(width: 340, height: 340).opacity(0.45)
                if state.sticker.isEmpty {
                    Text("\(state.batter) batting").font(MSBrand.font(.title, 32)).foregroundStyle(MSBrand.white)
                } else {
                    ChunkyText(text: state.sticker, size: state.sticker.count > 10 ? 40 : 52, fill: Self.stickerColor(state.sticker))
                        .id(state.sticker).transition(.scale(scale: 0.2).combined(with: .opacity))
                }
            }
            .animation(.spring(response: 0.32, dampingFraction: 0.5), value: state.sticker)
            Text(state.phase == "switch" ? "Switching sides…" : "Watch the TV").font(MSBrand.font(.body, 18)).foregroundStyle(MSBrand.n300)
            Spacer()
        }
    }

    private var finishButton: some View {
        Button { TennisMenu.shared.beginPostMatch() } label: {
            Text("FINISH").font(MSBrand.font(.button, 30)).foregroundStyle(MSBrand.navyInk)
                .frame(maxWidth: 320, minHeight: 72).background(LinearGradient(colors: [MSBrand.gold, MSBrand.goldWordmark], startPoint: .top, endPoint: .bottom), in: Capsule())
        }
        .buttonStyle(.plain).accessibilityIdentifier("baseball-finish")
    }
}

/// Big arcade type: the fill over a heavy navy outline and a drop (the TV's big words, on the phone).
struct ChunkyText: View {
    let text: String
    var size: CGFloat
    var fill: Color = MSBrand.gold
    var body: some View {
        let t = Text(text).font(MSBrand.font(.title, size)).multilineTextAlignment(.center)
        let w = max(2, size * 0.06)
        ZStack {
            t.foregroundStyle(MSBrand.navyInk).offset(y: w * 2)
            ForEach(0..<8, id: \.self) { i in
                let a = Double(i) * .pi / 4
                t.foregroundStyle(MSBrand.navyInk).offset(x: cos(a) * w, y: sin(a) * w)
            }
            t.foregroundStyle(fill)
        }
        .fixedSize()
    }
}

/// Rays out of the middle, turning slowly (behind a big word).
struct Sunburst: View {
    var color: Color
    var rays = 16
    var body: some View {
        TimelineView(.animation) { tl in
            let spin: Double = tl.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 60) * 12
            Canvas { ctx, size in Self.draw(ctx, size, spin: spin, rays: rays, color: color) }
        }
        .allowsHitTesting(false)
    }

    private static func draw(_ ctx: GraphicsContext, _ size: CGSize, spin: Double, rays: Int, color: Color) {
        let c = CGPoint(x: size.width / 2, y: size.height / 2)
        let r: Double = Double(min(size.width, size.height)) / 2
        let shading = GraphicsContext.Shading.radialGradient(Gradient(colors: [color.opacity(0.9), color.opacity(0)]), center: c, startRadius: 0, endRadius: r)
        let step: Double = 2 * Double.pi / Double(rays)
        for i in 0..<rays {
            let a0: Double = Double(i) * step + spin * Double.pi / 180
            let a1: Double = a0 + step * 0.45
            var p = Path()
            p.move(to: c)
            p.addLine(to: CGPoint(x: c.x + cos(a0) * r, y: c.y + sin(a0) * r))
            p.addLine(to: CGPoint(x: c.x + cos(a1) * r, y: c.y + sin(a1) * r))
            p.closeSubpath()
            ctx.fill(p, with: shading)
        }
    }
}

/// Baseball's haptics (bbCue from Unity): a firm thunk for your release (stronger when it was perfect), a crack for contact
/// scaled by how square it was, a soft tick for a called pitch.
@MainActor enum BaseballHaptics {
    private static let light = UIImpactFeedbackGenerator(style: .light), heavy = UIImpactFeedbackGenerator(style: .heavy), rigid = UIImpactFeedbackGenerator(style: .rigid)
    private static let notify = UINotificationFeedbackGenerator()
    static func prepare() { light.prepare(); heavy.prepare(); rigid.prepare() }
    static func cue(_ name: String) {
        if name.hasPrefix("release:") { heavy.impactOccurred(intensity: name.hasSuffix("perfect") ? 1 : 0.6); return }
        if name.hasPrefix("contact:"), let q = Double(name.dropFirst(8).prefix { $0 != ":" }) {
            rigid.impactOccurred(intensity: name.hasSuffix(":super") ? 1 : 0.5 + 0.5 * min(1, q))
            if name.hasSuffix(":super") { DispatchQueue.main.asyncAfter(deadline: .now() + 0.09) { heavy.impactOccurred(intensity: 1) } }
            return
        }
        switch name {
        case "strike", "ball": light.impactOccurred(intensity: 0.5)
        case "windup": light.impactOccurred(intensity: 0.4)
        case "pick": light.impactOccurred(intensity: 0.7)
        case "bunt:on": rigid.impactOccurred(intensity: 0.6)
        case "bunt:off", "checkswing": light.impactOccurred(intensity: 0.5)
        case "charged": rigid.impactOccurred(intensity: 0.8)
        case "super:on": notify.notificationOccurred(.success)
        case "clutch:dive", "clutch:leap", "clutch:throw": heavy.impactOccurred(intensity: 1); DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { heavy.impactOccurred(intensity: 1) }
        case "clutch:caught", "chase:caught": notify.notificationOccurred(.success)
        case "chase:red": notify.notificationOccurred(.warning)
        case "chase:yellow": heavy.impactOccurred(intensity: 0.5)
        case "chase:on": heavy.impactOccurred(intensity: 0.8)
        case "chase:missed": notify.notificationOccurred(.error)
        case "throw:pick": heavy.impactOccurred(intensity: 0.9)
        case "steal:go": heavy.impactOccurred(intensity: 0.9); DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) { heavy.impactOccurred(intensity: 0.9) }
        case "steal:safe", "pickoff:out": notify.notificationOccurred(.success)
        case "steal:out": notify.notificationOccurred(.error)
        case "pickoff:safe": light.impactOccurred(intensity: 0.6)
        case "clutch:missed": notify.notificationOccurred(.error)
        default: break
        }
    }
}

// ---------------------------------------------------------------- the motion lesson (12-09)

/// How to play baseball with the phone alone, live: each step waits for the move itself. Aim (point at three targets), pitch (two
/// throws), hit (two swings), field (point to run, lunge to dive). It opens over the first game (until finished or skipped once) and
/// from "How to play"; the game is held while it runs (SportsSession.holdForBaseballLesson).
@MainActor @Observable final class BaseballLesson {
    enum Step: Int, CaseIterable { case aim, pitch, swing, field, done }
    static let doneKey = "baseball.motionLessonDone"
    private(set) var step: Step?
    /// Where the phone points in the aim step (-1...1 across / up, like the pitch target), the target it is after, and progress.
    private(set) var pointer = CGPoint.zero
    private(set) var targetIndex = 0
    private(set) var hold = 0.0
    /// Throws, swings or lunges done in this step, and the last one's arm speed (mph, a rough read of the gyro peak).
    private(set) var count = 0
    private(set) var lastMph = 0
    private(set) var flash = ""
    @ObservationIgnored private var peak = 0.0
    @ObservationIgnored private var quietUntil = 0.0
    static let targets: [CGPoint] = [CGPoint(x: -0.6, y: -0.45), CGPoint(x: 0.6, y: 0.5), CGPoint(x: 0, y: -0.05)]
    static func needed(_ step: Step) -> Int { step == .field ? 1 : 2 }

    func openFirstTime(_ session: SportsSession) {
        guard step == nil, !UserDefaults.standard.bool(forKey: Self.doneKey) else { return }
        open(session)
    }
    func open(_ session: SportsSession) {
        guard step == nil else { return }
        session.holdForBaseballLesson(true)
        go(.aim)
    }
    func skip(_ session: SportsSession) { finish(session) }
    func finish(_ session: SportsSession) {
        UserDefaults.standard.set(true, forKey: Self.doneKey)
        step = nil
        session.holdForBaseballLesson(false)
    }
    private func go(_ next: Step) {
        step = next; count = 0; hold = 0; targetIndex = 0; peak = 0; flash = ""
        quietUntil = ProcessInfo.processInfo.systemUptime + 0.8
        if next == .done { UINotificationFeedbackGenerator().notificationOccurred(.success) }
    }

    /// Twenty times a second, from the controller.
    func tick(_ session: SportsSession) {
        guard let step, step != .done, let p = session.motion.pointing() else { return }
        let now = ProcessInfo.processInfo.systemUptime
        switch step {
        case .aim:
            let x = max(-1, min(1, p.across / BaseballPhoneController.aimAcross)), y = max(-1, min(1, -0.05 + p.up / BaseballPhoneController.aimUp))
            pointer = CGPoint(x: pointer.x + (x - pointer.x) * 0.35, y: pointer.y + (y - pointer.y) * 0.35)
            let t = Self.targets[targetIndex]
            let near = hypot(pointer.x - t.x, pointer.y - t.y) < 0.24
            hold = near ? hold + 1.0 / 20 : max(0, hold - 2.0 / 20)
            if hold >= 0.5 {
                UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                hold = 0; targetIndex += 1
                if targetIndex >= Self.targets.count { go(.pitch) }
            }
        case .pitch, .swing, .field:
            // a burst of rotation: a throw, a swing or a lunge (the same reading Unity's BaseballMotion makes, coarser)
            let threshold = step == .field ? 6.0 : step == .swing ? 8.0 : 9.0
            guard now >= quietUntil else { return }
            if p.rate > threshold { peak = max(peak, p.rate); return }
            guard peak > 0 else { return }
            lastMph = Int((step == .swing ? 38 : 48) + min(1, peak / (step == .swing ? 21 : 19)) * (step == .swing ? 50 : 52))
            peak = 0; quietUntil = now + 0.9; count += 1
            flash = step == .pitch ? "STRIKE! \(lastMph) mph" : step == .swing ? "CRACK! \(lastMph) mph bat" : "DIVING CATCH!"
            UIImpactFeedbackGenerator(style: .heavy).impactOccurred()
            if count >= Self.needed(step) {
                let next = Step(rawValue: step.rawValue + 1) ?? .done
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.1) { [weak self] in if self?.step == step { self?.go(next) } }
            }
        case .done: break
        }
    }
}

struct BaseballLessonView: View {
    @Bindable var lesson: BaseballLesson
    let session: SportsSession

    var body: some View {
        VStack(spacing: 14) {
            HStack {
                Text("HOW TO PLAY").font(MSBrand.font(.hudLabel, 13)).tracking(2).foregroundStyle(MSBrand.gold)
                Spacer()
                if lesson.step != .done {
                    Button("Skip") { lesson.skip(session) }.font(MSBrand.font(.button, 16)).foregroundStyle(MSBrand.white.opacity(0.8))
                        .accessibilityIdentifier("baseball-lesson-skip")
                }
            }
            progress
            Text(title).font(MSBrand.font(.title, 36)).foregroundStyle(MSBrand.white).multilineTextAlignment(.center)
            Text(detail).font(MSBrand.font(.body, 17)).foregroundStyle(MSBrand.n300).multilineTextAlignment(.center).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
            stage.frame(maxWidth: .infinity).frame(height: 260)
            Spacer(minLength: 0)
            footer
        }
        .padding(22)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(LinearGradient(colors: [MSBrand.navyDeep, MSBrand.royal], startPoint: .top, endPoint: .bottom).ignoresSafeArea())
        .accessibilityIdentifier("baseball-lesson")
    }

    private var progress: some View {
        HStack(spacing: 6) {
            ForEach(0..<4, id: \.self) { i in
                Capsule().fill(i < (lesson.step?.rawValue ?? 0) ? MSBrand.gold : i == lesson.step?.rawValue ? MSBrand.white : MSBrand.white.opacity(0.25)).frame(height: 6)
            }
        }
    }
    private var title: String {
        switch lesson.step {
        case .aim: "1 · Aim"
        case .pitch: "2 · Pitch"
        case .swing: "3 · Hit"
        case .field: "4 · Field"
        default: "Play ball!"
        }
    }
    private var detail: String {
        switch lesson.step {
        case .aim: "Point the back of the phone at the TV. Move it to put the ring on each star, and hold it there."
        case .pitch: "In a game: aim, tap LOCK, then hold the phone like a ball and throw it like a pitch. Keep a firm grip! How you throw picks the pitch."
        case .swing: "Hold the phone in both hands like a bat. When the pitch reaches the plate, swing. Faster swings hit it farther."
        case .field: "A ball hit to you slows the game down. Drag the stick to run your fielder to the gold ring (lunge with the phone to dive), then tap the base to throw to."
        default: "No buttons needed: point to aim, throw to pitch, swing to hit, lunge to dive."
        }
    }
    @ViewBuilder private var stage: some View {
        switch lesson.step {
        case .aim: aimStage
        case .pitch: VStack(spacing: 10) { BaseballMotionArt(kind: .pitch).frame(height: 150); throwKinds }
        case .swing: BaseballMotionArt(kind: .swing)
        case .field: BaseballMotionArt(kind: .lunge)
        default: Image(systemName: "figure.baseball").font(.system(size: 120, weight: .bold)).foregroundStyle(MSBrand.gold)
        }
    }
    private var throwKinds: some View {
        HStack(spacing: 8) {
            ForEach(Array(BaseballPhoneController.pitches.enumerated()), id: \.offset) { i, p in
                VStack(spacing: 3) {
                    Text(p.name).font(MSBrand.font(.heading, 13)).foregroundStyle(p.color)
                    Text(["Straight and hard", "Turn the wrist over", "Sweep it sidearm", "Soft and easy"][i]).font(MSBrand.font(.caption, 11))
                        .foregroundStyle(MSBrand.n300).multilineTextAlignment(.center).lineLimit(2).minimumScaleFactor(0.8)
                }.frame(maxWidth: .infinity)
            }
        }
    }
    private var aimStage: some View {
        GeometryReader { g in
            let w = g.size.width, h = g.size.height
            let at = { (p: CGPoint) in CGPoint(x: (p.x + 1) / 2 * w, y: (1 - (p.y + 1) / 2) * h) }
            ZStack {
                RoundedRectangle(cornerRadius: 16).fill(MSBrand.navyInk.opacity(0.75))
                RoundedRectangle(cornerRadius: 4).stroke(MSBrand.white.opacity(0.5), lineWidth: 2).frame(width: w * 0.253, height: h * 0.63).position(x: w / 2, y: h * 0.47)
                ForEach(Array(BaseballLesson.targets.enumerated()), id: \.offset) { i, t in
                    Image(systemName: i < lesson.targetIndex ? "checkmark.circle.fill" : "star.fill")
                        .font(.system(size: i == lesson.targetIndex ? 34 : 24, weight: .bold))
                        .foregroundStyle(i < lesson.targetIndex ? Color.green : i == lesson.targetIndex ? MSBrand.gold : MSBrand.white.opacity(0.3))
                        .position(at(t))
                }
                Circle().trim(from: 0, to: lesson.hold / 0.5).stroke(MSBrand.gold, style: StrokeStyle(lineWidth: 6, lineCap: .round))
                    .rotationEffect(.degrees(-90)).frame(width: 54, height: 54).position(at(lesson.pointer))
                Circle().stroke(MSBrand.white, lineWidth: 4).frame(width: 40, height: 40).position(at(lesson.pointer))
            }
        }
    }
    @ViewBuilder private var footer: some View {
        if lesson.step == .done {
            Button { lesson.finish(session) } label: {
                Text("PLAY BALL!").font(MSBrand.font(.button, 26)).foregroundStyle(MSBrand.navyInk).frame(maxWidth: .infinity).frame(height: 66)
                    .background(LinearGradient(colors: [MSBrand.gold, MSBrand.goldWordmark], startPoint: .top, endPoint: .bottom), in: Capsule())
            }.buttonStyle(.plain).accessibilityIdentifier("baseball-lesson-play")
        } else if lesson.step == .aim {
            Text("Star \(min(lesson.targetIndex + 1, 3)) of 3").font(MSBrand.font(.heading, 18)).foregroundStyle(MSBrand.white)
        } else {
            VStack(spacing: 6) {
                Text(lesson.flash.isEmpty ? " " : lesson.flash).font(MSBrand.font(.title, 30)).foregroundStyle(MSBrand.gold)
                    .id(lesson.flash + "\(lesson.count)").transition(.scale.combined(with: .opacity))
                Text("\(min(lesson.count, BaseballLesson.needed(lesson.step ?? .pitch))) of \(BaseballLesson.needed(lesson.step ?? .pitch))")
                    .font(MSBrand.font(.heading, 18)).foregroundStyle(MSBrand.white)
            }
            .animation(.spring(response: 0.3, dampingFraction: 0.55), value: lesson.count)
        }
    }
}

/// A looping picture of the move: the phone traced through a pitch, a swing or a dive.
struct BaseballMotionArt: View {
    enum Kind { case pitch, swing, lunge }
    let kind: Kind
    var body: some View {
        TimelineView(.animation) { tl in
            GeometryReader { g in frame(t: tl.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 1.6) / 1.6, size: g.size) }
        }
        .accessibilityHidden(true)
    }
    /// The path: start, end, the bend between, how far the phone turns over (degrees), as shares of the picture.
    private var path: (from: CGPoint, to: CGPoint, bend: CGPoint, spin: Double) {
        switch kind {
        case .pitch: (CGPoint(x: 0.68, y: 0.2), CGPoint(x: 0.36, y: 0.78), CGPoint(x: 0.36, y: 0.49), 160)
        case .swing: (CGPoint(x: 0.22, y: 0.25), CGPoint(x: 0.8, y: 0.62), CGPoint(x: 0.51, y: 0.62), -200)
        case .lunge: (CGPoint(x: 0.3, y: 0.35), CGPoint(x: 0.75, y: 0.7), CGPoint(x: 0.42, y: 0.52), 70)
        }
    }
    private var figure: String { kind == .swing ? "figure.baseball" : kind == .pitch ? "figure.cricket" : "figure.fall" }
    private static func bezier(_ a: CGPoint, _ b: CGPoint, _ c: CGPoint, _ e: Double) -> CGPoint {
        let u = 1 - e
        return CGPoint(x: u * u * a.x + 2 * u * e * b.x + e * e * c.x, y: u * u * a.y + 2 * u * e * b.y + e * e * c.y)
    }
    private func frame(t: Double, size: CGSize) -> some View {
        // ease out: quick through the middle, a hold at the end, like the real move
        let e: Double = t < 0.7 ? 1 - pow(1 - t / 0.7, 3) : 1
        let w = size.width, h = size.height
        let p = path
        let scale = { (q: CGPoint) in CGPoint(x: q.x * w, y: q.y * h) }
        let from = scale(p.from), to = scale(p.to), bend = scale(p.bend)
        let at = Self.bezier(from, bend, to, e)
        return ZStack {
            Path { line in line.move(to: from); line.addQuadCurve(to: to, control: bend) }
                .stroke(MSBrand.gold.opacity(0.35), style: StrokeStyle(lineWidth: 10, lineCap: .round, dash: [2, 16]))
            Image(systemName: figure).font(.system(size: min(w, h) * 0.42, weight: .bold)).foregroundStyle(MSBrand.white.opacity(0.22))
                .position(x: w / 2, y: h / 2)
            Image(systemName: "iphone.gen3").font(.system(size: 52, weight: .bold)).foregroundStyle(MSBrand.gold)
                .rotationEffect(.degrees(p.spin * e)).position(at)
                .shadow(color: MSBrand.gold.opacity(t < 0.7 ? 0.8 : 0), radius: 14)
        }
    }
}
