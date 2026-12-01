# Golf joystick (11-30)

Adnan: "Return to the classic joystick instead of the trackpad, just replace the trackpad with it."

The golf aim is the classic round stick again, on both the TV controller and the handheld deck: a ring, a cream knob and four
arrows. The aim follows the **angle of the thumb from the stick's centre**, not how far it moved. Up the screen is up the hole
(toward the pin; ball → pin when putting), which is how the stick worked before the 11-16 trackpad. The trackpad code is gone;
there is one aim control.

## What the stick does

| | TV controller (golf on a TV) | Handheld (no TV, game on top) |
|---|---|---|
| Where | the aim panel, drawn **over the phone's hole map** (map at 60 %, stick base 42 % so the map and shot line show through) | the AIM spot in the middle of the deck |
| Drag | anywhere in the panel, measured from the stick's centre (reach 84 pt) | on the stick (reach 48 pt) |
| Dead zone | 10 pt from the centre: no aim is sent | same |
| Knob | follows the thumb up to the ring; leans toward the current aim at rest | same |
| Arrows | ^ straight, v back down the hole, < > nudge (as before) | same |
| Tap the knob | select / ready, as before | same |
| Wind | vane inside the ring + mph chip | vane + mph chip |
| Send rate | `aimGolf(across:forward:)` at most 60 times a second | same |

On the result screen the same stick steers the menu ring. Letting go sends (0,0), so the ring can be steered again.

### Aerial view: what replaced "slide up"

On the trackpad you slid up to raise the camera. On a stick, up means *aim up the hole*, so a slide would fight aiming.
It is now an **AERIAL** button:
- TV controller: bottom-right of the aim panel.
- Handheld: just above the mini map.

One tap flies the camera up the hole (`lookGolf(1)`); a second tap brings it back (`lookGolf(0)`). It gives a medium haptic
and is filled with the accent colour while it is on. It works only in the Aim phase and switches off by itself once the aim
phase ends (the shot, the next player).

## Files changed

- `GolfArcade/Unity/GolfController.swift`
  - Removed: the trackpad (`trackpad`, `padDrag`, `slideLook`, pointer gain/state, drag-axis locking, `GolfLookFlick`,
    `GolfLookSlide`, the `AimBrackets`/`AimArc` shapes).
  - Added: the `GolfAimStick` maths; one `aimStick(...)` view used by both layouts; `updateJoystick` and `releaseStick`;
    the `aerialButton` and `toggleAerial`.
  - Changed: the footer hints now read "Stick to aim · tap to swing · tap again to cancel" and
    "STICK TO AIM · TAP TO SWING · TAP AGAIN TO CANCEL".
- `GolfArcade/Unity/HowToCards.swift`: "aim pad" → "aim stick"; the shot step now explains the stick and AERIAL.
- `GolfArcadeTests/GolfTapSwingTests.swift`: `GolfLookFlickTests` and `GolfLookSlideTests` were replaced by `GolfAimStickTests`
  (6 tests): up is up the course; the angle (not the distance) sets the aim; the aim is absolute; the knob is clamped at 48 pt;
  the dead zone; AERIAL toggles up and back.
- `GolfArcadeTests/UIOverhaulSnapshotTests.swift`: `testGolfJoystickSnapshots` draws the TV, handheld and TV-putt layouts.

No Unity change was needed. Unity already takes an absolute aim direction and a 0–1 look.

## Screenshots (iOS Simulator, iPhone 17 Pro, iOS 27; saved at half size)

- `screenshots/golf-joystick-tv.png`: TV controller, driver on hole 9; stick over the phone's hole map, wind vane, AERIAL
  bottom-right.
- `screenshots/golf-joystick-tv-putt.png`: TV controller while putting (putter, 9 yd); the same stick over the green map.
- `screenshots/golf-joystick-handheld.png`: handheld deck; club left, stick in the middle, swing right; AERIAL above the
  mini map.
- `screenshots/golf_aim.png`, `screenshots/golf_map_open.png`: the real app's handheld screen, taken by the UI test
  `HandheldPlayTests` (stand-in game frame, since the simulator has no Unity), and the expanded map.

## Tests

See "Test results" at the end of this file.

## Device checklist for Adnan

1. **TV controller**: drag in the aim panel. The shot line on the TV points where your thumb is from the stick's centre.
   Small wiggles near the centre do nothing.
2. **Handheld** (no TV): the same on the deck's stick.
3. The **^ arrow** aims straight at the pin; **< >** nudge; **v** points back down the hole.
4. **Putting**: the stick aims the putt (up = at the hole).
5. **AERIAL**: one tap → camera up the hole; another tap → back. After the shot it starts off again.
6. **Map**: the expand button (TV, top-right of the panel) and the handheld mini map still open the full map.
7. **Result screen**: the stick steers the emote ring and the knob selects; letting go stops the steering.
8. **Wind**: the vane in the ring turns with the aim; the mph chip shows.
9. **Swing cancel**: tap to swing, then move the stick. The swing is cancelled, as before.

## Test results (iOS Simulator, 11-30)

- `GolfAimStickTests` 6/6, `GolfTapSwingTests` 8/8, `UIOverhaulSnapshotTests` `testGolfJoystickSnapshots` +
  `testGolfPadWindSnapshots`: pass.
- UI tests: `HandheldPlayTests.testGolfDeckHasClubAimAndSwingUnderTheGame` (stick centred on the deck, map opens and closes),
  `HandheldPlayTests.testBowlingDeckHasTheBallUnderTheLane` and
  `SportsNavigationTests.testGolfControllerOnlyAfterLoadingAndReady` (the TV controller shows `golf-aim-joystick`): pass.
- Full `GolfArcadeTests` run: 576 tests, 46 failing tests in other areas. None are about the golf aim:
  - locker and mirror heroes, dressed heroes, match heroes, native hero rigs;
  - menu beta and hub routes (calibration);
  - multiplayer player names ("Live" vs "Adnan");
  - party voice, the daily-share clip timeout, post-match, tennis tips/menu.

  These match the stale tests that other 11-30 sessions saw on main.
- `HandheldPlayTests.testGolfPauseCanResumeWithNoTv` and
  `SportsNavigationTests.testGolfPauseProvidesSettingsResumeAndLeaveWithoutCalibration` fail. They look for a `golf-resume`
  button that no longer exists on main (the shared pause menu uses `pause-resume`). That is stale before this change, and
  the pause/leave session owns that area.
