# PLAN — Baseball, the fourth sport (2026-10-27)

Ask (Andrew, 10-27): "create baseball now, reuse the standardized character and models if possible, should be Wii Sports
style and MLB The Show pitching style almost."

## Decisions (Andrew, 10-27)

- **D1 Pitching: motion throw + meter.** Pick a pitch, drag the target in the zone (MLB The Show), hold THROW and throw with the
  phone (Wii). Arm speed sets the velocity; when the arm snaps through against The Show–style meter's yellow line sets the accuracy.
  A tap meter (start · power · accuracy) is the fallback without motion.
- **D2 Display: TV required, like tennis.** The phone is only the controller; the game is on AirPlay / an external display.
- **D3 First cut: everything, including multiplayer.** Solo vs the computer, pass the phone, two phones on one TV, online.

Defaults taken (change any):
- **D4 Game length 3 innings** (Wii Sports), extra innings up to 3 more, then a tie. 10-run mercy rule after the 2nd inning.
- **D5 Characters:** every player on the field is the standard match hero (`HeroAssets.Match`, male or female), shirts in team
  colours, the golf cap recoloured as a ball cap (`HeroAccessories golf_cap`). No new garments (clothes-scope rule). The player is
  their own hero with their locker look, and both bats and pitches for their team; the other eight are generated teammates.
- **D6 Fielding and base running are automatic** (Wii Sports). A deterministic play simulation decides catches, throws, force
  outs, double plays, extra bases and tagging up, so every phone in a network game plays the same play from the same swing.
- **D7 One ballpark** for now: "Harbor Park", a seaside club ballpark built in code (the club look: cream, navy, brass, palms).
- **D8 Right-handed** batters and pitchers for now (left-handed is the player setting later, as in bowling).

## 1. How the games we copy do it

**Wii Sports baseball:** three innings, one remote. Batting: hold the remote like a bat and swing; timing alone decides
pull / centre / opposite field / foul, swing speed decides power; the Mii's swing follows the remote. Pitching: swing the remote
overhand; holding buttons picks the pitch (fastball, curve, screwball, splitter); swing speed sets the speed. Fielding and running are
automatic. The camera sits behind the batter for both roles, and cuts to a high follow camera on contact.

**MLB The Show pitching (Meter):** pick a pitch from your arsenal (each with velocity and break), move the target in or around
the zone, press to start the meter, press at the top for effort (past the line = max effort: faster, wilder), press on the yellow
line for accuracy. A perfect release puts the pitch on the target; a bad one misses by up to a ball width or two, and the worst
"hangs" the break over the middle. Pinpoint / Pulse are the other modes.

**What we take:** Wii's motion swing for batting and its automatic fielding; The Show's pitch select + target + meter, with the
meter driven by the real throwing motion (D1).

## 2. Baseball we implement

- Field: 90 ft bases (27.43 m), mound 60 ft 6 in (18.44 m) to the point of the plate, mound 10 in high, fences 98 m lines /
  118 m centre (party-sized: real parks are 100 / 122), wall 3 m.
- Count: 4 balls walk, 3 strikes out, a foul is a strike until two strikes, a caught foul pop is an out, 3 outs a half.
- Strike zone: 17 in plate (0.432 m) wide plus a ball's radius each side; knees 0.46 m to letters 1.07 m.
- Runs: walk-off when the home team leads in the bottom of the last inning; the bottom of the last is skipped if the home team leads.
- Plays: fly out, line out, ground out (force or throw to first), double play (ground ball, runner on first, < 2 outs), single,
  double, triple, home run (over the fence; inside-the-park is possible), sac fly (runner on third tags on a deep fly, < 2 outs),
  runners advance on hits by how far the ball is from the fielders.
- Pitches (velocity is what the TV shows; the ball flies at `PlayPace` × that so a person can hit on a TV with delay):

| Pitch | mph | Spin | Break (target-relative) |
|---|---|---|---|
| 4-Seam Fastball | 90–99 | 2300 rpm backspin | carries (~0.3 m less drop than gravity) |
| Curveball | 74–82 | 2600 rpm topspin | big 12-6 drop (~0.35 m more than a fastball) |
| Slider | 82–88 | 2400 rpm gyro/side | sweeps 0.25 m glove side, small drop |
| Changeup | 80–86 | 1700 rpm | fades 0.15 m arm side and sinks; same arm action as the fastball |

The flight is an integrator with gravity, drag and the Magnus force (`BaseballFlight`), and the release direction is solved so a
perfect pitch crosses the plate on the target. Accuracy error moves the crossing point; a BAD release also "hangs" (break × 0.4,
drifting to the middle).

## 3. Controls (phone = controller, TV = game)

### 3.1 Pitching (D1)
1. **Pitch select:** four big buttons (FB · CB · SL · CH) with their speed range; the TV shows the pick on the pitcher's card.
2. **Aim:** a strike-zone pad on the phone. Drag the ring anywhere in or around the zone (edges and chase spots outside it).
   Your own TV shows the target; a TV shared with the batter (two phones, one TV) does not.
3. **Throw:** press and hold THROW. The pitcher starts his windup (fixed tempo, 1.15 s) and the meter rises. Throw your arm
   forward with the phone (overhand, like Wii). The detector reads the arm's peak rotation rate (effort) and when it peaks
   (release). Effort fills the meter past the top: 100 % = the pitch's top speed; past 100 % (red) adds 1–2 mph but widens the
   miss. The release is judged against the yellow line (the pitcher's release frame), latency-compensated:

| Release vs yellow line | Grade | Miss radius |
|---|---|---|
| ±40 ms | PERFECT | 0–2 cm |
| ±90 ms | GOOD | ≤ 7 cm |
| ±160 ms | OK | ≤ 15 cm |
| beyond | BAD | 15–30 cm, the break hangs |

Lifting the thumb before the throw steps off (no pitch). Holding past the window throws a BAD pitch on its own.
4. **Tap fallback** (motion off): tap THROW to start the meter, tap at the top for effort, tap on the yellow line for accuracy.

### 3.2 Batting (Wii)
Hold the phone like a bat (bottom of the phone is the knob). Swing when the pitch arrives. The detector reads the swing's peak
horizontal rotation rate (bat speed) and its moment (contact), plus the swing plane (uppercut / level / chop) from the bat tip's
vertical velocity. The phone shows only the count, the bases and "SWING!"; no button needed.
- **Timing** (latency-compensated against the ball at the contact point): early pulls, late goes the other way; outside ±45° it
  is foul; outside ±95 ms (scaled by pitch speed) it is a miss.
- **Bat speed** → exit velocity 55–112 mph (× timing quality × location: pitches off the plate are weaker, far off are misses).
- **Swing plane + pitch height** → launch angle: uppercuts lift, chops make grounders; low pitches tend to grounders, high to flies.
- **Take:** no swing = ball or strike by where the ball crossed the zone.

## 4. Network (D3)

Like bowling: every phone runs the whole game; only the inputs travel (`BaseballGame.Network`, "peer" packets).
- **Pitch** (pitcher's phone, at the release): pitch number, type, target, grade, effort, miss offset. The batter's phone starts
  the same flight the moment it arrives (the flight is the same length on both sides).
- **Swing** (batter's phone, decided locally against its own picture): pitch number, take | miss | contact(exit velocity, launch,
  spray). Every phone resolves the count / play from it with the same seed: the play simulation is deterministic.
- A dropped player is replaced by the computer (host).
- **Pass the phone (one phone):** the half-inning's batting player holds the phone and bats against the computer's pitching; the
  phone is passed at every half inning.
- **Two phones, one TV:** the host's TV shows the game; the guest's phone is a controller (view "none"), as tennis.

## 5. Characters and animation

Standard match heroes (`HeroAssets.Match`) with `HubHeroAnimator` (idle / walk / run / emotes, all already on both sexes). Baseball
moves are posed in code on top (`BaseballHero`): bat-driven batting (the bat is keyed along its path, both hands are IK'd to its
grip), a keyed pitching delivery (set, leg lift, stride, cock, release, follow-through: hand / foot IK + pelvis / chest turns),
fielders' ready crouch, catch reach and throw, the catcher's squat. Runners use the walk/run blend. Emotes (FistPump, JumpJoy,
Victory, Slump, Shock) are the reactions. Authored Blender clips can replace the coded poses later (like Bowl_*).

## 6. Presentation

- Cameras: pitcher's view (behind and above the mound, The Show), batter's view (behind the catcher, Wii); on contact a high
  follow camera from behind the plate, then an outfield camera for deep balls; a home-run trot camera.
- HUD (TV): the score bug (teams, runs, inning ▲▼, outs dots, bases diamond, count), the pitch card (type, mph), The Show meter
  while pitching, release grade sticker, result stickers (STRIKE / BALL / FOUL / SINGLE / HOME RUN!), a line score at each
  half-inning and the final.
- Audio: synthesised bat crack (by exit velocity), mitt pop, umpire call tones, crowd swell on contact / homers (the tennis crowd
  files), organ sting between innings.

## 7. Files

Unity `Scripts/Baseball/`: `BaseballRules` (count, outs, bases, innings, line score), `BaseballPitch` (pitch types, release
solve), `BaseballFlight` (pitched and batted ball integrator, bounces, fence), `BaseballContact` (swing → batted ball),
`BaseballPlay` (automatic fielding and running), `BaseballCpu`, `BaseballSwingDetector` + `BaseballThrowDetector`,
`BaseballField` (ballpark), `BaseballHero` (posing), `BaseballGame` (+ `.Network`), `BaseballHud`, `BaseballAudio`.
Glue: `NativeSportsSession.Baseball.cs`, `Scenes/Baseball.unity`, `SportsMultiplayer` / `NetworkConfiguration` ("baseball").
Swift: `Sport.baseball`, `BaseballController.swift`, `SportsSession.startBaseball`, menu rows (Unity `MenuHud`, `HubSession`,
`TennisMenu`), `MultiplayerSport.baseball`, how-to cards, XP (`BaseballGameStats`).

## 8. Gates

- **R1** `BaseballRules` EditMode tests: walks force runners, strikeout, foul with two strikes, 3 outs switch, walk-off, skipped
  bottom of the last, mercy rule, extra innings.
- **F1** Pitch solve: a PERFECT pitch of every type crosses within 2 cm of its target; time to the plate 0.45–0.75 s.
- **F2** Batted ball: 100 mph at 28° carries 115–130 m; 100 mph at 8° is a line drive under 4 m high at the infield.
- **P1** Play sim: a routine grounder to short with nobody on is an out at first; the same with a runner on first and < 2 outs is
  a double play; a fly to the warning track with a runner on third and < 2 outs scores him; a ball over the fence is a home run.
- **N1** Two simulated phones, same pitch + swing packets → identical line scores over a full game.
- **V1** Captures (batchmode): pitcher's view, batter's view, a hit in flight, a home run, the score bug — in `proof/baseball/`.
- **DV** On the phone + TV: the swing and the throw feel right (Andrew's call).

## 9. Status 10-27 (first cut, uncommitted on `party-lobby-10-26` beside that branch's own work)

Built and checked:
- **Unity `Scripts/Baseball/`**: rules, pitch arsenal + release solve + The Show grades, drag/Magnus flight, contact model,
  automatic fielding/running play, computer pitcher/batter, motion bursts (bat swing and throw), Harbor Park, the posed heroes
  (golf kit as the uniform: cap, polo, belt, trousers, batting gloves; procedural glove/mitt/bat/ball), the game loop (human /
  computer / remote per side, pass the phone), TV HUD (score bug, pitch list, zone + target, meter with the yellow line, stickers,
  banners, line score), synthesised bat crack / mitt pop + the crowd recordings, network packets (windup, pitch, swing).
- **Glue**: `NativeSportsSession.Baseball.cs` (commands `bbPitch`, `bbAim`, `bbThrow`, `bbSwing`, `bbSkip`, `bbTouch`, `latency`; events
  `baseball`, `bbCue`, `baseballGame`), `Scenes/Baseball.unity` in the build, `SportsMultiplayer` / `NetworkConfiguration` accept
  "baseball" (2 seats). TV pointer menu: a fourth sport card and Baseball modes (Play, Local play, Online).
- **Swift**: `Sport.baseball`, `BaseballPhoneController` (pitch buttons, target pad, THROW hold/taps, batting screen, pass-the-phone
  prompt, Motion/Buttons switch, haptics), `SportsSession.startBaseball`, Plaza routes `bay-baseball-play|pass|online`,
  `MultiplayerSport.baseball` (one against one, Harbor Park, a TV on every phone), Game Center player group 0x4d500204, XP
  (`BaseballGameStats`, `Progression.awardBaseball`), how-to tips, loading copy.
- **Gates**: Unity EditMode `BaseballTests` 19/19 (R1, F1, F2, P1, N1 determinism over 12 seeded games, 200-game balance: 4.2 runs and
  67 pitches a 3-inning game). Swift `BaseballMenuTests` 5/5, plus BowlingMenuTests 5/5 and HubPartyTests 21/21 still pass.
  Proof stills: `proof/baseball/film` (Unity batch film, `BaseballFilm.Run`).
- **Batting animation** (Andrew 10-27: "a normal batting stance, not a deformed one, the bat in the right spot"): the bat path is keyed
  as the top hand's grip point + barrel direction through stance, load, launch, contact, extension, wrap and finish; both hands
  grip the handle for real (`BaseballHero.GripBat`: each hand's palm grip point goes onto the handle, the hand turned square to it
  with the index finger toward the barrel and the wrist following the forearm, two IK passes), the bat is placed where the top hand
  actually is, fingers curl toward the palm (palm side found from the hand's own bones). Pose sheet from three angles at ten
  points of the swing: `BB_FILM_BATTER=1 … BaseballFilm.Run` → `proof/baseball/batter-2/sheet_1.jpg`, `sheet_2.jpg`.

Not done yet:
- **On a phone + TV** (DV): the motion thresholds (`BaseballMotion.Start/FullSwing/FullThrow`) and the swing plane sign are set from
  reasoning, not recorded swings; the hold-at-the-plate while a TV-delayed swing resolves needs a real AirPlay check.
- **Two phones, one TV** for baseball (tennis's split/controller-only views) is not wired: online needs a TV on each phone.
- `GolfArcadeUnity.xcodeproj` (the App Store project) is generated by xcodegen and was already missing bowling; regenerate it.
- Authored Blender clips to replace the coded poses; umpire; left-handed batters/pitchers; more parks; announcer lines.

## 10. The arcade pass (Andrew 10-28: "make it more like Mario Super Sluggers gameplay, better cinematics, smoother animations")

Branch `baseball-arcade-10-28` (worktree `iPhoneGolfSimulator-baseball`, on Adnan's main 3ff23b2a; the 10-27 work came from the parked
WIP commit fde1a11c without the party-lobby menu changes main already has or replaced). We borrow the arcade *genre's* ideas, with
our own heroes, park, names and rules; no characters, items or stadiums from that game.

**Gameplay** (`BaseballGame.Arcade.cs`, `BaseballContact`, `BaseballPitch`, `BaseballPlay`, `BaseballCpu`)
- **Star meters**: each team has 0..3 stars (starts with 1). Earned from data every phone has: a PERFECT release +0.25, a strikeout +1,
  a single +0.5, an extra-base hit or homer +1, a clutch catch +1, a double play +0.5. A whole star buys one super move.
- **Super pitches** (SUPER on the phone before THROW): fastball ROCKET (+8 mph, fire trail), curveball CLIFF DROP (more spin and bite:
  `LiftFor`, the solve still lands it on target), slider ZIGZAG (drawn weaving: `SuperOffset`, zero at the hand and the bat), changeup
  FLOATER (hangs then darts: `SuperWarp`, monotonic, on time at the bat). Against a super pitch the batter's window ×0.78, power ×0.92.
- **Super swing** (SUPER while batting): window ×1.3, exit ×1.17, contact pulled toward a line drive; spent on any swing (not a take).
- **Charged swing** (hold CHARGE with the thumb while swinging; buttons mode: hold SWING, let go to swing): full after 0.6 s;
  window ×0.85, exit ×1.1.
- **Clutch catches**: a ball that drops just out of a fielder's reach (a dive buys 0.45 s infield / 0.6 s outfield) or a homer that
  clears the wall by < 1.3 m in reach of an outfielder is a `BaseballPlay.Chance`. The play runs normally, the TV slows to 0.3× for the
  last 0.75 play-seconds while a ring closes on the fielder; the fielding player taps DIVE / LEAP (or flicks the phone) as it meets
  the inner ring (±0.12 play-s as the TV shows it, AirPlay delay included). Made → the same play `Resolve(.., robbed: true)` (identical
  up to the moment: same ball, same run by the fielder), missed → the fielder lies there 0.75 s and the runners take the extra base.
  The computer makes 30-62% by skill. Online the fielding phone decides and sends a `clutch` packet; the other phone holds the frame.
- Computer: a super pitch with two strikes in a big spot or 2+ balls (45%) or with a full meter (30%), a super swing in a big spot
  (40%) or with a full meter (12%), a charged swing ahead in the count (35%). 200 computer games (3 innings): 5.6 runs, 2.1 HR,
  6.6 super moves and 2.2 clutch chances a game.

**Cinematics** (`BaseballGame.Cinema.cs`): an opening (flyover in to the plate, both teams on the baselines, PLAY BALL), a walk-up for
each new batter (close-up, practice swing, the card with today's line), hit-stop on contact (0.05–0.16 s by quality / super) with
sparks, a white flash and shake; a big hit cuts low beside the plate in 0.4× slow motion, a homer to the seats with fireworks, the
bat flip, the trot and the teammates waiting at the plate; clutch chances low behind the fielder in slow motion; strikeouts on the
umpire's punch-out (new: the home-plate umpire, set / strike / out / safe signals, hidden behind the plate camera); the change of
sides as a crane while the new fielders jog out; the end circles the winners mobbing the mound with confetti and fireworks and a
Player of the Game line. Shots cut or ease (0.65 s smootherstep); follow shots glide (SmoothDamp).

**Animation smoothing** (`BaseballHero`): keyed moves (swing, delivery, throw, umpire calls) are Catmull-Rom splines through their
keys (eased at the ends) instead of a stop at every key; the bat's barrel is splined as heading + pitch (one continuous sweep); every
change of move blends from the pose last shown (0.12–0.45 s), including letting go of the bat and settling back into the stance;
glove and look targets are smoothed; runners and fielders accelerate out of a start and settle into a stop while still arriving on
the play's times; the run cycle follows a smoothed ground speed; the catcher tosses the ball back to the mound between pitches.

**Phone** (`BaseballController.swift`): SUPER button with the team's stars (pitching: the selected pitch's super name), CHARGE pad
(motion) / hold-to-charge SWING (buttons), a full-screen DIVE! / LEAP! button raised by the `clutch:*` cue; haptics for charged,
super, the clutch prompt and its result. State line +5 fields: `starsAway|starsHome|armed|charge|clutch`. Commands `bbSuper`,
`bbCharge`, `bbDive`; network packets `arm`, `clutch`; `Thrown.super`, `BaseballHit.power`.

**Gates**: Unity `BaseballTests` 24/24 (+ super pitches land on target and their drawn effects meet the real flight, the super curve
drops ≥1.7×, charged/super windows and power, a clutch chance is the same play up to the catch, CPU clutch rate, the 200-game
balance with stars). Swift `BaseballMenuTests` 6/6 (+ the arcade fields), `HubPartyTests` 20/20. Proof: `proof/baseball/arcade-*`.

## 11. Captured motion (Andrew 10-29/11-04: "make the animations for swinging, diving, catching ... everything", "super polished, use open source repos")

The body moves now come from real ballplayers in the CMU Graphics Lab Motion Capture Database (free for commercial use; credit in
`blender/scripts/baseball_mocap.py`, BVH conversion github.com/Shriinivas/cmubvh fetched into `blender/cmubaseball/`, gitignored):
124_07 baseball swing, 124_02 baseball pitch (also the throwing arm), 124_05 jump shot (the wall leap), 140_01 get up face down.
`baseball_mocap.py` reads the BVH, cuts each move, pins its events to the game's own clock for that move (swing 0..1 with the stride
down at .28 and contact at .5; the delivery in seconds with the ball out at Windup; the throw 0..1 out at ThrowRelease; the leap 0..1
off at .2, peak .53, down .86) and writes every sample as a `BaseballHero.Pose` into `BaseballMocap.Data.cs` (generated): hips offset,
turn, lean and roll; the chest's turn, bend and roll above them; each foot's ball, heel and toe turn, knee direction; each hand's reach
out of its own shoulder in arm lengths with the elbow's direction and which way the fingers and palm face. Lengths are in leg lengths
so each hero sizes them by its own legs and arms (`BaseballHero.Mocap.cs`).
- Swing: the body is captured; the barrel's heading keeps its keys; the top hand is the captured hand out of the hero's own shoulder,
  reaching out over the plate through the zone; the swing stands where the sweet spot meets the pitch at contact.
- Delivery: from the set (feet together, side on) straight into the leg lift (the capture's rocker step is skipped), the arm at its
  real speed from the lift to the release; the pitch's flight takes the ball out of the hand over its first 0.1 s.
- Throw: the same arm with a step instead of a leg kick. Leap: the dip, up off both feet with both hands high (the glove to the ball),
  the lift, the drift and the turn in the air taken out (the game lifts the root). Dive: keyed flight to laid out with the hips a
  body's length past the root, then the captured get-up folding back onto the feet where the root is (`DiveGloveReach` 1.9 m,
  `DiveRecover` 1.05 s). Catches, the catcher and the umpire stay keyed.
- Feet pivot on the ball even off the ground (a lifted foot can point its toes up); hips can roll.
- Bat: two-tone wood (natural handle, stained barrel); the swing and ball trails fade along their length (`GolfArcade/ParticleSoft`).

## 12. The show pass (Andrew 11-16: "super good animations and cinematics like Mario Super Sluggers and a better UI")

Same branch and worktree, still uncommitted. Genre ideas only again (own names, own art, no Nintendo characters or screens).

**TV HUD, rebuilt** (`BaseballHud.cs`, `BaseballHud.Show.cs`, `BaseballHudWord.cs`, `BaseballHudArt.cs`)
- Scoreboard: each team's colour block, its three stars (a real star shape, pulsing when a super is ready) and runs that pop gold
  when they change; the inning arrows, a diamond with base paths, and the count as lights (B three green, S two yellow, O two red)
  that bounce on.
- Matchup strip (bottom left): the batter's number in his team's colour, his name, the last pitch (mph gold, type, super name);
  it swings in for a new batter as NOW BATTING with today's line (replaces the walk-up card).
- Big words: letters drop in one by one and bounce (`BaseballHudWord`); big moments (HOME RUN, STRIKEOUT, DOUBLE PLAY, ROBBED,
  catches, the winners) over a turning sunburst, the rest (BALL, STRIKE, FOUL, SINGLE...) on a slanted ribbon. PLAY BALL!, TOP 2
  and the final use the same, with a sub-line plate.
- Opening VS card: the two teams' slanted colour panels with speed lines sweep in from both sides, a VS medallion over a sunburst.
- Super cut-in: when a super pitch or swing is armed (this phone, the other phone's `arm` packet, or the computer's super pitch at
  its windup) a slanted band in the team's colour streams across with the hero's face (`BaseballPortrait`: a camera drawn by hand
  only while a cut-in shows, 640x400) and the move's name. The computer's super swing is still only known at release, so it keeps
  the contact callout.
- Letterbox: cinematic shots (`BaseballGame.Cinematic`) slide bars in and fade the scoreboard and strip away.
- Contact: a sunburst flash at the bat's screen point; the full-screen flash is now 0.09 s at 30% (it used to wash the frame).
- The show's clock (`BaseballHudArt.Now`/`Dt`) is unscaled time on the phone and the capture clock in a recorded film, so films
  show what a player sees.

**Cinematics** (`BaseballGame.Cinema.cs`)
- Home run: low contact shot, then the CHASE: in behind the ball as it climbs (the ball drawn 3.2x with a wider streak, arcade
  style), then the wall from the outfield grass with the shells over the seats, the trot from in front of the runner, the welcome
  from up the third-base line.
- Strikeout: the umpire's punch-out, then the pitcher's fist pump from in front of the mound.
- Walk-up framed on the batter's own head, pushing in.

**Animation and effects**: the ball squashes and stretches along its flight (a fast pitch reads as a streak); a shockwave ring
off the bat (two for a super swing, always square to the camera); round sparks instead of cubes; the pitcher celebrates a strikeout.

**Phone** (`BaseballController.swift`): scoreboard with team colour chips, stars, inning arrows, a diamond and B/S/O lights;
pitch cards with the pitch's colour stripe and glow; the batter as a card (number chip, name, last mph); calls as chunky outlined
words that spring in over a turning sunburst (`ChunkyText`, `Sunburst`). Snapshot test `BaseballMenuTests.testControllerSnapshots`.

## 13. Adnan's new heroes and moves (2026-12-07)
Baseball moved onto Adnan's main of 12-06 (worktree `iPhoneGolfSimulator-bb1207`, branch `baseball-hero1130-12-07`, staged, not committed).
Same wiring as his bowling (`BowlingHero.Spawn`):
- The golf kit prefab through `MatchHeroLook` now gets the **Hero1130** body, face and golf outfit (`Hero1130Body.Apply`), tinted to the team by `Look.SetKit`.
- `HubHeroAnimator.Attach` gives the **OG moves** idle / walk / jog (`OgMoves`). Base runners at 7.9 m/s set `MaxRunRate = 2.3` (new field, default 1.45 everywhere else).
- Bat grip: `GripPoint` / `Palm` use the measured hands (`HeroGripSeat`, racket seat + the handle radius) on the new heroes, as bowling and golf do.
- `HeroLodExempt` on every player; the batting helmet is sized on the bald head when the classic cap is gone.
- Phone: Baseball row + modes in `PlayFlow` (Exhibition, Quick Play Online, Play vs Friends); needs a screen like tennis.
Proof: `proof/baseball-hero1130/` (BaseballFilm). - Six heroes mixed (12-07): `BaseballGame.HeroFor` gives each lineup slot one of `Hero1130Body.Ids` (each team's three women one of each, six men each look twice; same on every phone), the umpire is `black_male`, the phone's own player keeps their Locker hero. `BaseballHero.Spawn(..., heroId)` sets `Hero1130Body.ForceId` only around its `Instantiate` (the body is built in `MatchHeroLook.Awake`). The six carry their own skin, so `Dress` passes no skin tone to them.
- Fixed: the player's own look was wiped by the second `NewGame` (it refilled the lineup after `SetPlayerLook`); the lineup was spawned twice at load (once empty).
Not yet: device test.

## 14. Tripo moves on the rigged Tripo bodies (12-07)
The captured moves (swing, delivery, throw, wall leap, dive get-up) now come from Tripo instead of CMU, one set per body:
- Tripo motions: `pitch_baseball` preset (delivery; the throw is cut from it at the release), text-to-motion swing
  ("A person swings a baseball bat with full power, twisting the whole body"; Tripo made it left-handed, mirrored on load),
  wall leap, get-up from face down. Retargeted (free) onto the rigged male 01a22e31-4bcd… and female 01a22e31-5868….
- Clips: `blender/tripobaseball/<sex>/<move>.glb` (gitignored) → `blender/scripts/baseball_tripo_dump.py` (Blender, npz with the
  rest T-pose as frame 0) → `python3 blender/scripts/baseball_mocap.py` (events found per clip, retimed onto the same game clocks)
  → `BaseballMocap.Data.cs` with `MocapData` (male) and `MocapDataFemale`; `BaseballHero.Mocap.cs` picks the set by `Female`.
- `python3 blender/scripts/baseball_mocap.py cmu` still bakes the CMU trials (needs blender/cmubaseball).
- Rejected takes: the first text swing/delivery/throw (barely moved), swing2 (wandered), throw2 (weak).
- Proof: proof/baseball-tripo-moves/. Not device-tested.

## 15. Swing: real batter body, both hands, no twisting (12-08)
- Swing body is the CMU right-handed batter 124_07 again (both bodies): seven Tripo swing takes (text prompts + mirrored) all
  held the hands 0.8–1.5 arm lengths apart, i.e. never one bat. Delivery, throw, leap and get-up stay Tripo.
  Needs `blender/cmubaseball/124_07.bvh` to rebake (gitignored, copy from the baseball worktree).
- Arms follow the bat, keyed in the CHEST's frame (`SwingBat`, 10 keys, origin between the real shoulders, turning with the
  captured trunk): hands by the back shoulder, load, slot (barrel above the hands), contact out front square over the plate,
  extension, roll-over, high two-hand finish over the front shoulder; elbow poles in the same frame. The capture's own wrists
  (15–35 cm apart, no bat) are not used for the hands — mixing them with a keyed bat made the arms contort (user: "arms don't
  look right").
- Both hands on the handle (`GripBat`): `Reachable()` keeps the grip inside both arms' reach, the bat shifts toward a hand still short of it and both regrip, and
  `AcrossArms()` keeps the bat at least 50° off each shoulder→hand line (a bat along the forearm rolled the wrist and splayed the
  fingers at the finish). Measured miss: 0.000 m both hands at all ten film points (was up to 5 cm at contact, 7.7 cm at finish).
- Collarbones: `BendClavicle()` turns each shoulder bone 30% (≤22°) toward its grip, so the reach isn't all at the shoulder joint
  (the shirt bulged there at the finish); put back next frame unless a clip posed it.
- Knees (`KneePole`, every move): the knee aims between the toes and the pelvis unless the pose's own knee is clearly bent that
  way. The straight back leg at the finish used to flip 175° against the hips (thigh +63° vs hips −112°), wringing the trousers;
  now within ~20° of the pelvis. Pitch/leap/throw/dive re-filmed, unchanged to the eye.
- Proof: scratchpad films only (batter sheet male, pose film female). Not device-tested.

## 16. Motion pitching and the throw chance (Andrew 12-09: "make the pitching and fielding use the phone for motion but still easy like wii sports"; "you pick the pitches using your motion, like MLB The Show almost")
Motion play replaces §3.1's pitch buttons and yellow line (Buttons-only play keeps them unchanged):
- **The throw picks the pitch** (`BaseballPitch.ReadThrow`, like The Show's pinpoint gestures). `BaseballMotion` sums the burst's
  turning into the arm's turn (across the phone's long axis) and the phone's roll (about it): the arm's share round a vertical
  axis is the **sweep**, the roll's share of all turning the **twist**. Sweep ≥ .55 slider (sidearm across the body); twist ≥ .30
  curveball (wrist turned over); otherwise effort < .60 changeup (soft and easy), else fastball (straight and hard). Never a wrong
  throw: the unclear is the nearest pitch.
- **Grade = how cleanly** it was thrown (distance from the other pitches' lines): PERFECT ≥ .6, GOOD ≥ .3, else OK (never BAD).
  Arm speed is the mph (a changeup's soft arm spans its whole range).
- **Flow:** hold THROW, the pitcher winds up and **holds set at the top** (`Cocked`, .14 s before release) until the throw, then
  lets it go .14 s later. Bursts under 8 rad/s (`MinThrow`) are the arm going back and are ignored. Holding 6 s steps off; a
  step-off is now sent to the other phone (`stepoff`), whose pitcher also holds at the top until the pitch arrives.
- **TV:** the pitch list teaches each throw; the meter is the live arm speed (no yellow line), THROW! once set; the pitch the
  throw made shows on the strip with its grade. **Phone:** a pitch card (icon + motion per pitch, the thrown one lights up).
- **Fielding:** the clutch dive/leap already reads a lunge of the phone; new **throw chance** (`Chance.Throw`): an outfielder's
  throw on a runner who makes an extra base by < .8 s (`CloseThrow`, no other out on the play). A flick (or THROW! tap) in the
  ring's window and he is out ("THROWN OUT!" / "OUT AT THE PLATE!"); both versions are the same play up to the throw. ~3% of
  balls in play. Grounders were never close at first (outs by ≥ .5 s), so the chance lives in the outfield.
- Tests: `TheThrowsShapePicksThePitch`, `ThePhonesTurningReadsAsTheThrowsShape`, `ACloseExtraBaseIsAThrowChance` (31/31 pass).
  Film: `BB_FILM_MOTION=1` (synthetic curveball samples → PERFECT 83 mph curve; throw chance → THROWN OUT at second).
- Not yet tuned on a real phone: the thresholds come from synthetic throws; `[Baseball] throw read …` logs each throw's numbers.
- Also: `Progression.awardBaseball` now banks through `bank()` (the old `entries`/`save()` were gone), and
  `LocalMultiplayerTransport` UDP state tasks capture `[weak self]` (Xcode 26.2 rejected the old capture).

## 17. 12-09: pick your side, easier pitching, the fielding chase

- **Home or away (solo).** Play → Baseball has Exhibition · Away (bat first) and Exhibition · Home (pitch first, bat last).
  Start mode "exhibition-home" puts the player on team 1; their team is still the Gulls in their shirt. A rematch keeps the side.
- **Pitching.** Phone test: "pitching doesnt work". A tap on THROW, or letting go before the throw, stepped off. Now THROW only
  starts the windup, he waits at the top (6 s) for the throw, and a throw in the set with no button is the pitch too.
- **The fielding chase** (BaseballGame.Chase.cs), The Show style. A fly ball or liner with ≥ 1.25 s hang time, landing fair, hit
  while this phone's player fields (solo only, not online or pass-the-phone), is theirs to run down:
  - The game slows to 0.45×, a gold ring marks the landing and shrinks as the ball falls, and the TV shot goes in behind
    whichever of fielder or ring is nearer the plate.
  - The phone's run pad steers the nearest fielder ("up" = away from the plate). He runs 12 % faster than the computer's
    fielders. With no touch he jogs to the ring at 70 %.
  - Under it (within 1.5 m at catching height) is a catch. DIVE, or a lunge of the phone, lays out for a ball coming down in
    the next 0.12–0.5 s within reach plus 1.9 m.
  - The play is resolved as a drop (BaseballPlay chase version: no air catch, no dive chance). A catch swaps in
    BaseballPlay.ResolveCaught from the fielder's spot.
  - Editor film: BB_FILM_CHASE=1.

## 18. Tennis calibration, motion only, the motion lesson (12-09)

- **Same setup as tennis.** Baseball now loads into tennis's point-and-hold circle on the TV (SportsSession.pointsAtTV; beginTennisSetup,
  the glow, quick start with this TV's saved timing). It locks the TV direction and times the TV, and the measured latency goes to Unity.
  While it runs the phone shows the tennis setup flow; BaseballPhoneController takes over once setupStage is .playing.
- **Motion only.** There are no play buttons: the Buttons/Motion toggle, the target drag, THROW, SUPER, CHARGE and DIVE are all gone.
  - SportsMotion.pointing() gives where the back of the phone points against the middle of the TV, in degrees (right +, up +).
  - Pitching: pointing moves the target, ±22° across and ±14° up. It only follows while the phone is fairly still (rate < 1.6 rad/s),
    and BaseballGame.SetAim ignores changes once the windup starts. Throwing the phone pitches ("thrown from the set").
  - Batting: swing the phone.
  - Chase: pointing steers the fielder (across is left/right, up runs back, down comes in; 0.14 dead zone), and a lunge dives.
  - Clutch plays: the prompt is only a picture now; a lunge or flick does it.
- **The motion lesson** (BaseballLesson in BaseballController.swift) opens over the first game and from "How to play". The game is
  held while it runs (holdForBaseballLesson pauses Unity, and the TV says "LEARNING THE MOVES ON THE PHONE"). Each step waits for the real move:
  1. Aim: put the ring on 3 stars and hold.
  2. Pitch: 2 throws, with the four throw shapes shown.
  3. Hit: 2 swings.
  4. Field: 1 lunge.
  5. PLAY BALL. Skip ends it at any step; finishing or skipping sets baseball.motionLessonDone.

## 19. Wii Sports feel: the batter's box, easier hitting and pitching, the bat on the phone (12-10)

Andrew after playing on the TV: "need to make hitting and pitching easier, think of wii sport style where we can see the bat bigger
and the view is more from the batters box not behind it", then "u should be able to wiggle ur bat around with the phone and half
swing, bunt, etc".

**What Wii Sports Baseball does** (Wikibooks "Wii Sports/Baseball"; no Nintendo assets used): batting is timing only ("all you have
to have is the right timing"), the harder the swing the harder the hit; pitching holds a button for the pitch (none fastball, A
screwball, B curve, A+B splitter), the D-pad nudges the aim off the middle, and the whip of the throw sets the speed. The page calls
hitting "rather simple"; pitching is where the skill is.

**Batting camera** (`BaseballGame.Cinema.BatterCam`): from behind the catcher (0, 1.62, -4.1, fov 31: the bat read as a toothpick) to
the batter's box: (-.35, 1.8, -2.9) looking at (.25, 0, 9), fov 44. The batter is big on the left with the whole bat, the zone and
the pitcher centre. The catcher is not drawn while this camera is near him (`ShowCatcher`, `forceRenderingOff`: he would cover the
zone); the umpire's hiding now also covers the old plate camera spot.

**Hitting** (`BaseballContact.HumanAssist` 1.55, only for a person's swing; the computer keeps 1, so 200 computer games still score
5.2 runs): the timing window ±163 ms at 85 mph (was ±105), the bat reaches further off the plate, contact noise × ~0.7 and a lean
toward line drives; the take waits out the wider window. `BaseballMotion.FullSwing` 21 → 17 rad/s (a relaxed swing is full power).

**Pitching:**
- **Tap a pitch card** on the phone to pick it (Wii's held buttons; tap again to let the throw's shape pick, §16). Picked, any throw
  makes that pitch: firm (effort ≥ .55) PERFECT, soft GOOD, a changeup always PERFECT (`BaseballPitch.PickedGrade`). The TV's pitch
  list lights the picked row at once. Unity `PickedPitch` (`bbPitch` -1 clears; reset by `NewGame`).
- Aiming: ±16° across, ±10° up cover the target box (was ±22° / ±14°); the target follows while the phone turns under 2.2 rad/s (was 1.6).
- Looser reads: `FullThrow` 19 → 16, `MinThrow` 8 → 6.5, changeup line .60 → .66 (the same soft arm), shape grades PERFECT ≥ .45,
  GOOD ≥ .15 (were .6 / .3); motion pitches miss their spot by 60 % of the old radius (`MotionMiss`).

**The bat on the phone** (`BaseballGame.FollowBat`, `BaseballHero.BatWiggle/Bunt`):
- **Wiggle:** the phone's long axis against a slowly following middle (~1.5 s) tips the bat in the stance (it follows any way you stand).
- **Check swing:** a burst that turns under 1.2 rad (~70°) or never reaches 8.5 rad/s is a check swing: the batter goes half way
  round and back (0.4 s), no swing is called, the umpire calls the pitch. (`Burst.Turn`, `BaseballMotion.FullTurn/FullRate`.)
- **Bunt:** the phone held flat (long axis within ~22° of level) and still for 0.3 s squares the batter around (the contact pose,
  knees bent, the bat level across the plate at the chest); lifting it up like a bat again swings away. The bat meets the pitch on its
  own: in reach it is a soft roller 18-34 mph (launch -12..2°, a high pitch pops it up), the edges tip foul, well off the plate is a
  miss; the wiggle angles it toward first or third (`BaseballContact.Bunt`).
- Phone: haptics for bunt on/off and the check swing; the batting tip teaches all three.

Tests: `BaseballTests` 34/34 (new `APersonGetsTheWiiSizedWindow`; the throw-shape test checks the new grades and `PickedGrade`).
Films: `BB_FILM_BOX=1` (batter's-box view, a late swing a person still hits, a picked slider), `BB_FILM_BAT=1` (wiggle, check swing,
bunt from made-up phone samples). Stills in `proof/baseball-wii-box/` (gitignored).
Not yet: device feel (the wiggle gain, the level angle for the bunt, the check-swing line all come from reasoning and synthetic samples).

## 20. Not every hit a homer; the reference video's cameras and park (12-11)

Andrew: "we need a way to make it so that everytime its not a home run", then a reference video (a Wii-Sports-like clip, ideas only)
with: a low locked view behind the plate for the pitch and swing; a snappy trailing cut off the bat; a tilted 45–60° overview
for the play (not flat top-down: the ball's height over its shadow, fielder spacing and runners read at once); a slow contact beat
and a sweeping crane toward the bleachers for home runs ("dont follow the ball the way this video does").

**Home runs** (`BaseballContact`, person only; the computer is unchanged): the wide §19 window still decides *contact*, but power is
judged against the computer's narrow window and falls off straight from perfect (`powerQ`); a wild phone swing counts as no more than
full (speed ≤ 1.05); the line-drive lean aims at ~15° when the timing is off and keeps the lift only for a perfectly timed swing.
Gate `APersonsHomersNeedThePerfectSwing` (simulated hard swingers, 85–95 mph pitches anywhere near the zone):
| swings | before | now |
|---|---|---|
| everyday, ±60 ms timing | 21 % of balls in play went out | 5 % |
| perfect (±12 ms), hard | – | 21 % |
| soft | – | < 3 % |

**Cameras** (`BaseballGame.Cinema`):
- Batting: low and locked behind the plate, (.05, 1.25, -2.3) → (.1, 1.0, 18), fov 46: the batter big on the left, the plate in front,
  the pitcher in the middle (catcher hidden, §19).
- Contact (`Shot.Trail`, every ball in play but a homer, 1.0 s or until fielded): from behind the plate, riding out after the ball.
- The play (`Shot.Overview`, replaces the old tight broadcast follow): high behind the plate, ~50° down, fov 50, drifting after the ball.
- Home run: the slow low contact beat (as before), then a crane sweeping up and round toward the seats where it lands (`Shot.Crane`;
  replaces the old camera glued in behind the ball), then the wall with the fireworks, the trot, the plate.

**Park** (`BaseballField`): straight mown bands (toward centre in the outfield, across on the infield) instead of the crossing diagonal,
a ballpark-green outfield wall and low walls (were navy) with plain colour boards along the wall, the outfield seats wrap further
round and deeper (12 rows, 10°–45° each side). Not done: a dusk sky with the lights on (needs a new sky picture; the park keeps its
harbour day sky).

## 21. Camera styles, steals and pickoffs, hot and cold zones, the wall climb (12-11)

**Cameras after the hit.** `BaseballGame.CameraStyle` picks one of three (the batting, home-run and clutch shots are the same in all):
- `Party`: one camera, no cuts. It lifts from behind home and pans and zooms after the ball.
- `Broadcast`: a high TV camera behind home pans and zooms, keeping about 30 m of field in frame. When the ball is fielded it cuts across the diamond to show the throw.
- `Arcade` (the default for now): a close chase behind and above the ball, aimed down at it and the grass, then a tilted follow (~42°) for the throws.

The camera aims between the ball and the ground, so a high fly no longer fills the screen with sky. The films are `BB_FILM_CAM=Party|Broadcast|Arcade` → `proof/baseball-camera/camera_*.mp4`. The user still has to pick one.

**Steal / pickoff** (`BaseballGame.Steal.cs`, `BaseballRules.Steal/PickedOff`):
- The batting phone gets STEAL (`bbSteal`) when the lead runner has the next base open, any time before the pitch leaves the hand.
- The TV and the pitching phone show RUNNER GOING!, and the runner breaks with the pitch.
- If the pitch is put in play, fouled or walks him, the steal is off. Otherwise the catcher's throw decides it, from the pitch type and speed and the seed (`StealSafe`): 49% on a 97 mph fastball, 76% on a changeup, harder for third.
- The pitching phone gets THROW OVER (`bbPickoff`) with a runner on. It picks off a runner who is going 60% of the time; one who isn't going just gets back, and the pitch starts again.
- The computer steals 14% of eligible pitches (fewer than 2 outs) and throws over at 40% of steals it sees.
- Network: "steal" / "pickoff" packets carry `seq` (the pickoffs made on this pitch), so a steal sent across a pickoff is dropped on both phones.
- The state line gained `canSteal|stealFrom|zones|canPickoff`.

**Hot and cold zones** (`BaseballZones`):
- 3×3 per batter, from the seed, the team and the slot: two hot cells and one or two cold cells away from them.
- A ball in play off a hot cell is +6 mph; off a cold one, -8.
- They show from a batter's second trip to the plate, on the TV's strike zone and on the pitcher's aim pad (red/blue), and as a little grid on the batter's phone.

**Wall climb:**
- Home runs that cross within 4 m over the 3 m wall, with an outfielder there within 1 s, are a climb chance. The fielder climbs the padding (`Lift` up to 3.9 m) to rob it.
- The phone says CLIMB! (flick UP), and any burst of the phone counts.
- 14% of a grid of home runs (most of the rest are crushed too high); the computer's catch rate is unchanged.

**Proof:** `proof/baseball-steal-zones/` (BB_FILM_STEAL=1: the zones on the pitcher's target, a walk, a steal → caught stealing second). BaseballTests 39/39 (new: steals, steal odds, zones, climb chances); computer games: 4.8 runs, 1.88 HR a game.

**Not done:**
- The catcher's throw to the base isn't animated; the runner just arrives, or slumps if out.
- A runner going on a ball put in play gets no extra jump.
- No double steal.
