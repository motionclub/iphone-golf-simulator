# Tennis setup: point and fill (2026-11-22)

Adnan wanted something friendlier than the flashing TV, and the swing timing drill gone ("too much friction"). With two phones on one TV, both must point at the TV at the same time. Mock: https://claude.ai/artifact/6JUqPwq2YVuf81GC5AJ9Q8

**Status:** built, Swift only. 11-23: changed to hold to fill (below), uncommitted. Unit tests pass in the simulator. Not run on a phone or a real TV yet.

## The flow now (hold to fill, 11-23)

Adnan, 11-23: "someone holds their camera to the tv, and then the person holds a button on the phone then it fills up as it goes", and it must be easy, without needing "the most precise holding".

1. The court loads. The TV shows the card "Point at the TV" (or "Point at the TV together") with a circle and "Hold the button on your phone".
2. The phone shows the camera view with corners and a big **HOLD** button with the circle round it.
3. **The circle fills only while the button is held.** Letting go pauses it; it never drains. "Hold the button again to finish."
4. Behind the TV card the picture slowly dims and brightens (`SportsGlow.wave`). While the button is held, the camera reads it whenever it has the TV in view: the TV's direction and its delay.
5. **Forgiving:** with the TV in view (or lost for under 1.5 s) the circle fills in about 2.6 s. Out of view it still fills, at 55 % speed (about 4.7 s). So a drifting hand or a dim room only slows it.
6. When it's full: with 3+ camera readings, the TV's delay is measured and kept, as before. With fewer (camera off, or it never caught the TV), the TV's saved timing is used and TennisLagLearner fine-tunes from the first swings. The direction comes from the camera when it saw the TV, else from where the phone points. The match starts: no flashes, no drill, no Ready tap.
7. Two phones on one TV: the circle fills while **both** hold. Lobby steps `glow:on` / `glow:off` now mean holding / not holding.

The circle is stepped ten times a second by a timer (`SportsSession.tickGlow`), so it fills with the camera off too. There is no "Use where I'm pointing" button any more, because holding always finishes. VoiceOver's action on the HOLD button still does that.

## Where

| What | File |
|---|---|
| Wave, reader (finds the TV and its delay), circle, lobby steps | `GolfArcade/Unity/SportsGlow.swift` (new) |
| Camera frames → reader, 10 Hz; exposure locked once the TV is seen | `SportsMotion.swift`, `// MARK: - Point and fill` |
| Circle state, sharing, finish, flow without flashes or drill | `SportsSession.swift`: `beginGlow`, `receiveGlow`, `finishGlow`, `advanceCalibration` |
| TV card, circle, glow veil, chips | `TennisCalibrationTV.swift`: `.scan`, `TVFillRing`, `TVGlowVeil` |
| Phone card (viewfinder, corners, circle) | `TennisPlayViews.swift`: `GlowRingPanel` |
| Tests | `GolfArcadeTests/SportsGlowTests.swift` (synthetic camera frames, circle, steps, proof stills); rewritten flow tests in `MenuFlowRegressionTests`, `TennisQuickStartTests`, `SportsDelayProbeTests` |
| Proof stills | `work/glow-setup-1122/proof/` |

**Lobby steps** while the circle is up: `glow:on` / `glow:off`. The TV phone adds its percentage, as in `glow:on:40`, then sends `glowDone`. The glow clock is the multiplayer network clock when phones share a TV, so every phone reads the wave the TV phone draws.

**Unity:** nothing changed, so there's nothing to re-export. The old `flash` command and the timing drill code are still there, just no longer called.

## Tuning on a device

| Constant | Now | Watch for |
|---|---|---|
| `SportsGlow.dimmest` / `lightest` | 0.46 / 0.04 | The glow is too faint to read on some TVs (auto brightness or dynamic contrast), or too obvious |
| `SportsGlow.gameFrameLead` | 1/60 s | The glow is timed at frame presentation, while the old flash was timed at Unity's frame stamp. Compare one TV both ways. |
| `SportsGlowReader.minimumMatch` / `cellMatch` | 0.8 / 0.6 | False "TV found" from a lamp or window, or a TV that's never found |
| `SportsGlowFill.seconds` / `unseen` / `grace` | 2.6 s / 0.55 / 1.5 s | How long holding feels; how much slower off the TV; how long the TV may drop out of view |

`SportsDiagnostics` logs these lines:
- `glow begin …`
- `glow read begin offset=…`
- `glow done delay=… lag=… readings=… spread=…`
- `glow locked tvHeading=…`

## Device checklist

1. Solo, AirPlay to Apple TV:
   - the circle fills in about 3 s;
   - `glow done delay` is within ~30 ms of the old flash reading for the same TV;
   - the first serves feel on time.
2. Let go halfway: the circle waits. Hold again: it finishes. Point roughly at the TV (part of it out of the frame): it still fills.
3. A bright room with a lamp in view: it doesn't fill until the TV is in the corners.
4. Two phones, one TV:
   - the circle stays at 0 % until both hold;
   - it pauses when either one lets go;
   - both phones go to the match together.
5. Camera permission off: holding still fills (slower), and the match starts with the saved timing.
6. Rematch on the same TV: no circle (the direction is still held). Settings → TV timing check: the circle runs again.

## Trade-offs

- **Pointing under the loading screen (T4) is off** (`SportsSession.pointUnderLoading`), because the circle needs the court on the TV to glow behind it. It could come back if the circle is drawn over the loading cover.
- **A known TV now takes about 2.6 s of pointing instead of a 1 s hold.** A rematch is still instant.

## Unrelated failures in the simulator

These were already failing and aren't caused by this change:
- `MenuBetaTests.testPlayRoutesAndBackPaths` and `testCalibrationIsOnThePlayListAndLaunchesTheAimPracticeCourt`: the Calibration row was removed on 11-16, and cast rows were added since;
- `MenuFlowRegressionTests.testTennisNeedsAnExternalScreenButGolfDoesNot`: map → connect.
