# PLAN — Tennis split screen, done the way the best games do it

**Asked for (Adnan, 2026-12-05):** "figure out a better way to do split screen, ours is not great and i want to know how the best games do split screen properly".
**Applies to:** one shared TV (nearby tennis, `view = split`), four-phone doubles on one TV, and the phone/iPad screen from `PLAN_PhoneCasting_Tennis_iPad.md`, where this settles decision D2.
**Status:** research done, plan only. Nothing is changed in the game yet.
**Proof board:** `work/split-screen-1205/compare_split_1205.jpg` (ours next to Fever, Switch Sports, Aces, Wii Sports and Top Spin).

## 1. What the best games do

I looked at frames from local two-player matches in Mario Tennis Fever (2026), Mario Tennis Aces, Nintendo Switch Sports, Wii Sports, Wii Sports Club, Virtua Tennis 4, TopSpin 2K25, Tennis World Tour 2 and Matchpoint (YouTube storyboard frames; no video was played).

**Two families:**

| Family | Games | Layout |
|---|---|---|
| Motion or arcade party tennis | Wii Sports, Switch Sports, Mario Tennis Aces, Mario Tennis Fever | **Side-by-side split.** Each half is behind that player's own baseline. |
| Sim tennis on a pad | TopSpin 2K25, Tennis World Tour 2, Matchpoint, Virtua Tennis 4 | **One broadcast camera.** The far player plays upside down. |

The motion games split because a swing has to match the screen. Your forehand must be on the side you see it, and with one camera the far player's left and right are reversed. Players of Aces also describe the split as what keeps shots from being disorienting. **We are a motion game, so we keep a split.** The problem is how our split looks, not that we have one.

**How the Nintendo split looks, every time:**
1. **Each half shows the whole court.** The camera is high and behind the baseline; the net sits about a third of the way down. Both sidelines, alleys included, fit edge to edge, and there's almost no sky.
2. **The camera barely moves during a rally.** It's locked, or drifts only slightly. The two halves are exact mirrors, so both players read the same picture.
3. **One shared HUD, not two copies.**
   - The score bug sits on the seam at the top, and the event banners span both halves: "MATCH POINT", "SHOT SPEED", the point-end bar, "Game".
   - Each half keeps only personal items in its outer corner: Fever's team score number, Aces' energy ring, Wii's balls.
4. **The seam is thin and dark,** never a bright line.
5. **Set pieces go full screen with one camera, then back to the split:** intro, replays, point won, game/set/match. Special shots cut in on one half while the other half stays live (Fever).
6. **Always side by side, never top and bottom.** A court seen from behind is taller than it is wide, so tall halves suit it. Rocket League splits top and bottom because driving is wide; tennis is deep.

**Ruled out: the LEGO / Voronoi dynamic split,** which merges the halves when players are close. Tennis players are always at opposite ends, so the halves would never merge.

## 2. What ours does wrong

Frames from the 12-03 shared-TV doubles harness (`work/tennis-online-resilience/runs/tvdoubles1203/`):
- **Each half uses the single-player chase camera** (`TennisShoulderCamera`), which was made for a full 16:9 screen. In an 8:9 half:
  - about 45% of the half is sky and scenery;
  - one sideline is cut off;
  - the partner at the edge is cut in half;
  - the far players are about 25 px tall at 720p.
- **The halves move on their own.** Each follows its own player sideways (rate 9), so the court jumps around and the two pictures never match.
- **Two complete HUDs:** a full `TennisHud` squeezed into each half (`ConfineTo`), giving two scoreboards, two calls and two banners.
- **The seam is a bright 5 px white line** at 85%.
- The intro already goes full screen. Replays and point ends don't.

**The right camera already exists but is off.** `TennisSplitCamera` solves a whole-court placement for any half shape and is covered by `SplitScreenFramingTests`. It's used only when that player picked **Elevated** in settings (`ElevatedCamera`, from `tennisCamera`), and the default is **Chase**. The networked split (`UpdateVersusSplit`) never uses it.

## 3. The change

### Step 1 — Split camera: the whole court, locked, mirrored (Unity)

> **Status 12-05: BUILT, installed uncommitted in Unity/** (kill switch `SPLIT_COURT=0`, undo `work/split-screen-1205/ROLLBACK.sh`). EditMode `SplitScreenFramingTests` 6/6 pass for half shapes 0.60–1.20. Networked doubles harness `split1205snap2` finished a game at TV, phone and iPad shapes; board `work/split-screen-1205/before_after_step1.jpg`. Change from the plan: the near end shows only the singles baseline (as Fever/Aces do), so the camera sits lower and closer and your own player is about twice as tall. The camera follows its player sideways by up to 2 m, so a player out wide is never cut off. The plan allowed at most 0.5 m (S1).
- In split, always use the court camera, whatever the chase/elevated setting. That setting stays for full-screen play.
- `TennisSplitCamera` changes:
  - net at ~33–38% from the top;
  - the near baseline and the player's feet just above the bottom margin;
  - alleys edge to edge;
  - HeadHeight / PlayerReach kept so nobody leaves the frame.
- **During a rally the camera is locked.** It allows at most a slow ±0.5 m sideways drift toward the ball (decision S1). The two halves are exact mirrors.
- **Singles and doubles use the same camera.** It already fits the alleys, so `TennisDoublesCamera` is no longer needed in split.
- Wire it into `UpdateSplit` and `UpdateVersusSplit`, so both the single-phone and the networked split use it.

### Step 2 — One shared HUD (Unity)

> **Status 12-05: BUILT, installed uncommitted in Unity/** (kill switch `SPLIT_HUD=0`, undo step 2 only: `work/split-screen-1205/ROLLBACK_step2.sh`). New `TennisSplitHud.cs`; `TennisHud.SplitSide(0/1)` hides the half's scoreboard, moves its serve meter and shot grade to the outer edge and its supercharge dots beside the name tag, and sends notices to the shared banner, shown once. EditMode `SplitHudTests` + `SplitScreenFramingTests` 7/7. Networked doubles harness (`splithud1205snap`, `splithud1205snap2`) played to 1–0 at TV, phone and iPad shapes, with the HUD drawn into the stills (`VersusPeerCapture` now captures overlay canvases, `MP_SNAP_HUD=0` turns that off). Board: `work/split-screen-1205/before_after_step2.jpg`. Not done: each half still shows its own rally count, and the white seam line stays until step 3.
- **A new `TennisSplitHud`** replaces the second full `TennisHud`. It holds:
  - one score bug centred on the seam at the top, with each side in its colour;
  - shared banners across the full width (call, deuce/advantage, match point, game/set/match, shot speed);
  - per half, in its outer corner: the player's name tag, serve meter and swing cue. The existing `VersusRivalCue` / `UpdateRivalServeMeter` move here.
- Each player's colour shows on their own half (name tag and a thin edge tint), so nobody asks "which one am I?".

### Step 3 — Seam and full-screen moments (Unity)

> **Status 12-05: BUILT, installed uncommitted in Unity/** (kill switches `SPLIT_SEAM=0` for the seam and `SPLIT_SET_PIECES=0` for the moments; undo step 3 only: `work/split-screen-1205/ROLLBACK_step3.sh`). New `TennisSplitMoments.cs`:
> - `SplitLayoutSwitch`: two shutters close from the edges (0.12 s), the layout swaps when they meet, then they open (0.13 s).
> - `TennisSplitShots.Winners`: one camera in front of the winning team, widening the lens and then backing off until both players fit.
> - `TennisSplitWipe`: draws the shutters.
>
> Seam: 4 px navy (`TennisSplitHud.StyleSeam`), with a lime tab and a coral tab under the score bug.
>
> Changes from the plan:
> - Ordinary points stay split: their beat is 0.8–1.2 s, too short to go full screen and back.
> - Game and set go full screen from 0.3 s after the call until the beat ends; match end stays full screen.
> - Aces and winners cut in on the scorer's half only, from 0.2 s for up to 1.15 s: a close shot of the team, a colour frame round the half, and "ACE!" or "WINNER!" across it.
> - Versus has no replays, so a replay on a shared TV is still only the existing full-screen case.
> - Banners stay up through a full-screen moment, because the banner sits outside the halves' fade group.
>
> Tests: EditMode `SplitMomentTests`, `SplitHudTests` and `SplitScreenFramingTests` pass 11/11.
>
> Harness:
> - `splitmoment1205snap2` (networked doubles, TV and iPad shapes) finished 1–0 on both seats with 0 exceptions, saving stills of a WINNER cut-in, the shutters mid-wipe and the full-screen match end.
> - `splitmoment1205snap` (2 games) ran out of time at 40–15: a 130 s scene load and a 100 s+ bot rally.
>
> Board: `work/split-screen-1205/before_after_step3.jpg`.
>
> Not seen in a harness still: a game or set going full screen and then wiping back to the split. That path is covered only by the switch test.
- **The seam:** 3–4 px dark navy, with a short colour tab for each side at the top.
- **Full screen with one camera:** intro (already done), the point-winner moment and a replay when there is one (~1.5 s), changeover, game/set/match. Then back to the split, with a 0.25 s wipe.
- **Ace or winner cut-ins** on the scorer's half only. The other half stays live.

### Step 4 — Every screen shape (Unity tests)

> **Status 12-05: BUILT, installed uncommitted in Unity/** (undo step 4 only: `work/split-screen-1205/ROLLBACK_step4.sh`). New EditMode `SplitScreenShapeTests` runs gate S-G1 at:
> - 10 real screens: TV 16:9, 4:3 and 21:9; MacBook 16:10; iPhone 19.5:9 and SE; Android 20:9; iPad 11"/13", 4:3 and mini;
> - every Mac window shape from 1.0 to 2.8.
>
> At every shape, all of these hold: alleys 100% across the near baseline; sky 5.5–9.6%; far player 7.0–10.3%; every MustFit point inside the 4% margin; nobody outside the half while the camera drifts. Two layout tests check the halves are always side by side and the bars below 4:3.
>
> Changes in `TennisSplitCamera`:
> - `HalfRect`/`HalfAspect` are now the only place the halves' layout is set (both split paths use them).
> - **A display narrower than 4:3** (a near-square Mac window) keeps 4:3's halves between navy bars (`MinHalf`, `BarFraction`). Below 4:3 the far player cannot reach 7% (it was 4.6%, with 19.7% sky, in a square window).
> - **A second solver pass for tall halves:** a half whose far player is under `FarPlayerMin` (7%) searches again, up to 18 m and on a finer grid, for the biggest court that keeps the look (`Looks`).
>   - 4:3 halves: 18 m up instead of 14 m; far player 6.4 → 7.2%; court 2.16 → 2.25.
>   - The 0.725 half also moves.
>   - TV, phone, iPad 11"/13" and iPad mini placements are unchanged from step 1.
> - **Halves wider than 1.15** (21:9 and wider) may use a 28° lens instead of 34°. At a 1.23 half the near baseline had only reached 88% across.
>
> `SplitScreenFramingTests` now sweeps the halves a display can actually give (0.667–1.4, was 0.60–1.20).
>
> Tests: `SplitScreenShapeTests`, `SplitScreenFramingTests`, `SplitMomentTests` and `SplitHudTests` pass 15/15.
>
> Harness (networked doubles, every match finished 1–0, 0 exceptions):
> - `shapes1205snap`: stills at 4:3, a square window and 21:9.
> - `shapes1205snap2`: the square window again, after a fix. The bars had been drawn above each half's HUD and covered its dots, rally count, shot grade and swing cue. They are now a layer under every HUD.
>
> Board: `work/split-screen-1205/shapes_step4.jpg`.
- Halves differ by screen:

  | Screen | Half shape |
  |---|---|
  | TV 16:9 | 0.89 |
  | Phone in landscape, 19.5:9 | 1.08 |
  | iPad, 1.43 | 0.72 |
  | Mac window | whatever its shape is |

- `SplitScreenFramingTests` gets these shapes plus the new framing rules (§4).
- Always side by side, at every shape.

### Step 5 — Cost (Unity)
- **Draw less per half.** A high camera sees less of the far scenery, so cut the backdrop for the split cameras: far set pieces at a lower LOD, crowd impostors.
- **Shadows:** one shadow distance fitted to the court.
- **The second camera** gets its post-processing reduced to what the look needs.
- **Gate:** the shared TV holds the same frame rate as today's split, measured once with the existing perf probe. Per the 12-04 speed rule, no extra test runs beyond that.

## 4. Gates (binary; proof in `work/split-screen-1205/`)
- **S-G1 FRAMING** (solver test, every shape in step 4):
  - the court with alleys spans ≥ 90% of the half's width at the near baseline;
  - sky and backdrop take ≤ 15% of the half;
  - the far player is ≥ 7% of the half's height;
  - every MustFit point is inside a 4% margin.
- **S-G2 MIRROR:** the two halves' placements mirror each other within 1% at every moment of a rally (PlayMode doubles run).
- **S-G3 NOBODY CUT:** in a doubles PlayMode match, 0 frames with any player outside their half.
- **S-G4 ONE HUD:** one score bug on screen in split. Banners span both halves. Each half shows its own serve meter and swing cue.
- **S-G5 SET PIECES:** intro, point end, changeover and match end go full screen and come back to the split. 0 frames of a half-drawn HUD.
- **S-G6 PARITY:** full-screen single-player and online (`near`) cameras are unchanged. Existing EditMode tests pass, apart from the known base failures.
- **Proof:** a new compare board with ours rebuilt at TV, phone and iPad shapes, next to the same references.

## 5. Decisions for Adnan (defaults in bold)
- **S1 Camera in a rally:** **locked, as in Switch Sports and Fever**, or a slow ±0.5 m drift toward the ball.
- **S2 The Chase / Elevated setting:** **ignored in split, always the court camera**, or still honoured.
- **S3 Phone or iPad as the shared screen** (casting plan D2): **this same split.** At phone and iPad shapes the halves are near-square or tall, which suits a court seen from behind better than a TV does.

## 6. Order and size
1. Steps 1 + 4 together: the camera and its tests. This is the biggest visible win, using a solver that already exists.
2. Step 2, the HUD. Step 3, the seam and set pieces.
3. Step 5, cost, with one measurement.

Work on a branch: the main folder has ~100 uncommitted files from other chats. Touched files: `TennisGame.Split.cs`, `TennisSplitCamera.cs`, `TennisHud.cs` (or a new `TennisSplitHud.cs`), `TennisGame.Doubles.cs` (split no longer needs `TennisDoublesCamera`) and `SplitScreenFramingTests`.

## 12-05 status: Wii Sports camera (replaces the whole-court split cameras, and tennis's camera everywhere)

Adnan rejected the step-4 18 m tall-half camera, asked how Wii Sports' camera works ("just copy it") and to make it "the permanent angle for tennis overall".
Measured from 1080p footage (Y2fnRzbW3nY, SMducjFAyIY) by fitting a camera to the court lines: about 6.2 m up and 9.4 m behind your
baseline player, 20° down, lens about 31° (split half) / 29° (16:9); it follows that player forward/back one for one and about 0.85
sideways, eased; feet about 92 % down, net about 30 %, far baseline about 20 %; your own sidelines run off the picture.
`TennisWiiCamera.cs` keeps that framing on every picture shape (tall halves widen the lens and come closer) and drives the whole
screen, every split half, and the intro's landing. Replays keep their chase. Tests: `WiiCameraTests` (5). Rollback: `work/split-screen-1205/ROLLBACK_wii.sh`
or `TENNIS_CAMERA=classic`. Not copied: Wii's flatter pre-serve shot and its wide swing at the end of a point.
