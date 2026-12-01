# Frame rate + quality settings, 2026-11-30

Adnan: "Game fps optimization works terrible, game skips a lot. Reverse what we did to this, just have fps and quality settings in game,
we auto set it once someone loads in and they can change it themselves, should always be 60fps no matter what and try our best to be at
1080p 60 fps."

**State:** committed on branch `claude/fps-settings-1130-7ed79c` (not pushed, not merged). Unity EditMode and Swift unit tests were run
on this Mac. Nothing was built for or run on a phone or a TV: the device checklist at the end covers that.

## The rule now

- **60 fps, always**: on the phone's own screen, in handheld play (golf, bowling) and on a TV. Nothing ever lowers it or raises it.
- **One Graphics preset**, fixed for as long as the game is up. It changes only when the player changes it in Settings.
- **First load:** the preset comes from the phone's model (table below). From then on Settings shows `Auto · <preset>` until the player
  picks one; their pick is saved (`sports.graphicsQuality` in UserDefaults) and wins over the table from then on. Picking Auto again goes
  back to the table.
- **TV:** drawn at the preset's size, at most 1080 lines (a 4K TV streams 1080, as before), at 60.

### Settings → Display

| Row | Values | Notes |
|---|---|---|
| Quality | Auto · *X* / Low / Medium / High / Ultra (stepper) | Applies at once to the running menu (Unity `graphics` command) and to every later menu/match load |
| Frame rate | 60 fps (fixed) | Shown so players see it; no other value offered (see below) |

Removed from Settings: **Picture** (Smooth/Sharp), **Phone frame rate** (Auto/60/120), Controls → **120 Hz swing input**.

**Why only 60:** 120 makes no sense for this game: the measured iPhone 17 Pro Max (the fastest phone) needs 14.9-16.5 ms of GPU for a
bowling frame and 10.8-15.4 ms for golf (`work/device-spec-1126`), so no phone holds an 8.3 ms 120 Hz frame; offering it would bring the
skipping back. 30 is what Adnan ruled out. Adding 120 later is a new value in `GraphicsSettings.swift` plus `GameGraphics.Fps`.

### Presets

| Preset | Drawn lines (phone: short side; TV: height) | Effects (`TennisQuality.Settings`) |
|---|---|---|
| Low | 720 | Low tier: 2x MSAA, hard shadows 1024, no AO, no bloom; bowling lane mirror at a quarter size |
| Medium | 900 | Standard tier: 4x MSAA, soft shadows 2048, no AO |
| High | 1080 | Standard tier |
| Ultra | 1080 | High tier: 4x MSAA, shadows 4096, screen-space AO, depth of field |

On the phone's own screen the 3D is drawn at the preset's lines and scaled up under the interface (the panel is 1179-1320 lines; the
interface stays at full sharpness), as the 1080-line cap always did.

### Device → default preset (first load)

By the chip's GPU against the A19 Pro's (`PhoneClass.GpuShare`, 3DMark Wild Life Extreme ratios from `work/device-spec-1126`). Only the
17 Pro Max is measured; the rest are projections that the device checklist should confirm.

| iPhone | Model ids | Chip (GPU share) | Default | Phone | TV |
|---|---|---|---|---|---|
| 17 Pro, 17 Pro Max, newer | iPhone18,1-2, 19+ | A19 Pro (1.00) | **Ultra** | 1080 lines, every effect | 1080p60 |
| Air | iPhone18,4 | A19 Pro 5-core (0.85) | **High** | 1080 | 1080p60 |
| 17 | iPhone18,3 | A19 (0.72) | **High** | 1080 | 1080p60 |
| 16 Pro, 16 Pro Max | iPhone17,1-2 | A18 Pro (0.76) | **High** | 1080 | 1080p60 |
| 16, 16 Plus | iPhone17,3-4 | A18 (0.61) | **Medium** | 900 | 1600x900 at 60 |
| 15 Pro, 15 Pro Max | iPhone16,x | A17 Pro (0.55) | **Medium** | 900 | 1600x900 at 60 |
| 14 Pro, 14 Pro Max, 15, 15 Plus | iPhone15,x | A16 (0.51) | **Medium** | 900 | 1600x900 at 60 |
| 16e | iPhone17,5 | A18 4-core (0.48) | **Low** | 720 | 1280x720 at 60 |
| 13 Pro, 13 Pro Max, 14, 14 Plus | iPhone14,2-3/7-8 | A15 5-core (0.45) | **Low** | 720 | 1280x720 at 60 |
| 13 mini, 13, SE (3rd) | iPhone14,4-6 | A15 4-core (0.38) | **Low** | 720 | 1280x720 at 60 |
| 12 family, 11 family, SE 2, older | iPhone13,x and lower | A14 and older | **Low** | 720 | 1280x720 at 60 |
| Simulator, Editor, Mac, iPad | — | unknown | **High** | 1080 | 1080p60 |

The cut-offs: Ultra at ≥ 0.95, High ≥ 0.70, Medium ≥ 0.50, else Low. The same table is in Swift (`GraphicsSettings.autoQuality`, which
the app uses and sends to Unity) and in Unity (`GameGraphics.AutoFor`, used only when no preset arrives: Editor, older app, a test).
Both have tests over the same rows.

## What was removed (everything that adapted the game mid-play)

File:line refer to `main` 115e4cad3 (the store build) before this change.

| What | Where | What it did |
|---|---|---|
| Frame governor core | `Unity/Assets/Scripts/Game/FramePace.cs` (whole file: `FrameWindow` 24-75, `PacePolicy` 82-110, `FramePace.Govern` 151-212, `ApplyLadder` 140-148, 30→60 up-probe 194-205) | Measured late/heavy frames in 2 s windows; at 2 % late twice in a row dropped 120→60, then stepped effects, then resolution, then 30 fps; tried back up from 30 |
| `PhoneRate` | `FramePace.cs:217-240` | After a 120→60 drop, the next 5 launches of that sport started at 60 (PlayerPrefs `rate.v1.*`) |
| Governor hosts | `Tennis/TennisFrameGovernor.cs:8-21` (added by `TennisGame.cs:324`, `GolfGame.cs:160`, `BowlingGame.cs:185`); `Environment/LuminousCoastFrameBudget.cs` (added by `LuminousCoastPilot.cs:79`, `DreamEnvironment.cs:87`); `MenuFrameGovernor` `FramePace.cs:244-250` (added by `NativeSportsSession.Hub.cs:70`) | Ran the governor in tennis, golf, bowling, the dream courses and the menu |
| Quality ladder + its memory | `Tennis/TennisQuality.cs`: `Apply(sport, external)` 67-80, `BeginMenu` 171-183, `Ladder` 128-134, `StepResolution` 138-150, `StepThirty`/`LeaveThirty` 152-168, `StepDown` 276-305, `Sharp`, `Reductions`, `ResolutionSteps`, `Thirty`, `CapFps`, `Changed`, `MarkHeld` | Stepped MSAA, AO, bowling mirror, shadow cascades/distance, LOD bias, render scale (-10 % per step to 720) and 30 fps mid-game; replayed remembered steps at the next launch (PlayerPrefs `quality.v1.*`) |
| 120 Hz swing-input loop | `Game/InputRate.cs` (whole file; started at `NativeSportsSession.cs:474`) | Ran tennis at 120 and drew every other loop (`OnDemandRendering.renderFrameInterval = 2`); its own late-frame watcher fell back to 60 mid-match |
| TV link levels | `Game/TVLink.cs`: `TVLevels` 31-60, `TVLinkPolicy` 72-180, `Judge`/`Apply` 318-377, per-TV memory 343-352, stream memory 340-341, `BeforePrepare` 237-243 | Moved the TV picture between full/guarded/light/lean (1080→720 lines) and steady 30 every 2 s, by waits/skips/thermal; remembered per TV |
| TV frame skipping | `Plugins/iOS/SportsTVLink.mm:82-101` (`ShouldSkip`, `TVPresentTo`, the `presentWith:toMainScreen:` hook) | Dropped TV frames when AirPlay still held the drawables (needed the off-size "guarded" drawing) |
| 720-line TV stream | `Plugins/iOS/SportsUnityAppController.mm:46-59` (`SportsTVLinkSetLines`, `sportsTVMaxLines`) | Picked a 720 screen mode for a TV that struggled last time |
| TV clock switching | `SportsUnityAppController.mm:184-204` (`SportsTVLinkClock`, its watchdog, the loop-tick counter 137-139) | Switched the game loop to the TV's display link mid-session when frame gaps were uneven |
| TV network check | `GolfArcade/Unity/TVLinkMonitor.swift:82-186` (+ `HubSession.sendTVNetwork`, Unity `tvNetwork` command) | TCP handshakes to the TV's AirPlay port 4x a second for 20 s then every 2 s, during play, fed into the TV ladder |
| TV tips | `TVLinkMonitor.swift:188-252`, `SportsHome.swift:90-93` | Banners naming TV levels (slow TV, steady 30, warm phone, Wi-Fi) |
| Phone 120 Hz Auto | `SportsSession.swift:43-74` (`phoneFrameRate`, `phoneFps`, `chipGeneration`), `fastInput`/`inputHz` 171-182, `picture` 52-56 | Picked 120 on ProMotion A17 Pro+ phones; Smooth/Sharp; 120 Hz input |
| `_airplay._tcp` Bonjour + Local Network text "checks the connection to your TV" | `SportsInfo.plist:44, 49`; `docs/PRIVACY_DATA_INVENTORY.md` row 4 | Only existed for the network check |
| Ladder log events | `perfStep`/`perfFloor` (Unity `NativeSportsSession.cs:141-142`, Swift `SportsSession.swift:2048-2049`, `HubSession.swift:1526-1527`) | — |
| Tests of the above | EditMode `TVLinkTests`, `InputRateTests`, `LuminousCoastFrameBudgetTests`, parts of `PhoneLadderTests`, `TennisPolishTests`, `FrameRate60bEditTests`; Swift `TVLinkMonitorTests` (network/tip parts) | — |

Not adaptive, so untouched: `SportsPostProcessing.cs` reads the effects tier every frame (bloom/DoF), but the tier no longer changes
mid-game, so neither does it. `PresentationPolicy.Constrained` (fewer particles when Reduce Motion is on, the phone is hot *at launch*, or
the preset is Low) is set once at load.

## What was kept, and why

| Kept | Where | Why |
|---|---|---|
| Unity → app event cap 512 KB (was 4 KB) | `SportsBridge.mm` (untouched) | A bug fix: golf's phone map picture (8-30 KB) never arrived with the old cap |
| TV layer queues 3 drawables (not 2) | `SportsUnityAppController.mm` `SportsCapExternalQueue` | Fixed TV stalls whenever AirPlay took a frame late; it is a fixed setting, not adaptation (`-sportsTVQueuedFrames 2` still compares) |
| TV screen mode capped at 1080p | `SportsCapExternalMode` | 1080p is the target; a 4K TV would cost 4x the pixels |
| `nextDrawable` timing + presented handlers on the TV layer | `SportsTVLink.mm`, logged every 10 s by `TVLink.Tick` | Measuring only (nothing reacts to it): the device run's log shows whether the TV makes the game wait. `-sportsTVLink NO` turns it off |
| `-sportsTVClock YES` (opt-in experiment) | `SportsUnityAppController.mm` | Off unless launched with the flag; fixed for the session |
| Low-memory handler | `NativeSportsSession.cs` `LowMemory` | Unloads assets/GC (deferred to a pause); never changes quality or frame rate |
| `FrameRate.Lift` (60 floor on every scene load) | `Game/FrameProbe.cs` | Keeps every scene at 60 (Unity's iOS default is 30) |
| App size / compression work (LZ4HC, animation + mesh compression, exporter thresholds) | build settings, importers | Unrelated to frame pacing |
| 11-22 hitch fixes (weather shader warm-up, announcer preload, AsyncGPUReadback golf map, bowling interpolation, garbage fixes, slower background checks in solo matches) | various | Remove hitches without adapting anything |
| `PhoneClass` chip table | `Game/PhoneClass.cs` | Now only feeds the first-load preset |
| `LoadTest` flags (`-sportsLoadMs`, `-sportsGpuLoad`) | moved to `Game/GameGraphics.cs` | Test-only, to fake a slower phone |
| Frame Timing Stats in Player Settings, `FrameProbe`, `PhonePerfProbe` | — | Measure and log only |

## Files

- Unity: `Scripts/Game/GameGraphics.cs` (new: presets, the table, `Apply`), `Scripts/Game/TVLink.cs` (rewritten: fixed size at 60 + a
  log line), `Scripts/Tennis/TennisQuality.cs` (ladder removed; `FitScreen` uses the preset), `NativeSportsSession.cs` / `.Hub.cs` /
  `.Handheld.cs` (`quality` field, `graphics` command, every load applies the preset), `PhoneClass.cs`, `FrameProbe.cs`, `GolfGame.cs`,
  `BowlingGame.cs`, `TennisGame.cs`, `LuminousCoastPilot.cs`, `DreamEnvironment.cs`, telemetry; `Plugins/iOS/SportsTVLink.mm`,
  `SportsUnityAppController.mm`.
- Swift: `GolfArcade/Unity/GraphicsSettings.swift` (new: presets, the table, persistence), `SportsSession.swift` (`graphicsQuality`,
  start message `quality`, `--visual-quality` bench flag), `HubSession.swift` (menu start `quality`, `sendGraphics`), `TennisMenu.swift`,
  `IslandScreens.swift`, `ArcadeScreens.swift` (Settings rows), `TVLinkMonitor.swift` (log only), `SportsHome.swift`, `SportsInfo.plist`.
- Projects: `GolfArcade.xcodeproj` and `GolfArcadeUnity.xcodeproj` regenerated with xcodegen (only the two new Swift files added).
- Tests: Unity `Tests/EditMode/GameGraphicsTests.cs` (new, 9); Swift `GolfArcadeTests/GraphicsSettingsTests.swift` (new, 7),
  `TVLinkMonitorTests.swift` (rewritten).

## Verified on this Mac

See `TESTS.md` in this folder for the numbers.

## Device checklist for Adnan (about 15 minutes; build from this branch)

Phone only (no TV):
1. Fresh install, open Settings → Display. Quality reads `Auto · <preset>` matching the table for this phone (17 Pro Max: `Auto · Ultra`);
   Frame rate reads `60 fps`. Picture, Phone frame rate and 120 Hz swing input are gone.
2. Play 3 minutes each of handheld golf and bowling and the menu. Pass: no stutter/skips; the log (`Documents/SportsDiagnostics.log` or the
   Xcode console) has `[Graphics] … 60 fps` at each load and **no** `[FramePace]`, `[InputRate]` or `stepped down` lines.
3. Set Quality to Low in Settings: the menu behind it gets visibly softer at once. Quit and relaunch: still Low. Set Auto again: back to
   the table's preset.
4. Optional numbers: launch with `-benchGolf` (or `-benchTennis`) and `--visual-quality ultra` / `high` / `medium` / `low`; the frame probe
   logs average fps, 1 % low and hitches every 10 s. Pass for the default preset: 1 % low ≥ 55 fps.

AirPlay TV:
5. AirPlay to the TV (the LG and the MacBook). In the menu, tennis, golf and bowling for 3 minutes each. The log shows
   `[TVLink] <Preset>|attach|60|1080|airplay|<TV name>` (900/720 lines on Medium/Low) and a `[TVLink] … waits …` line every 10 s.
6. Pass: steady 60 on the MacBook; on the LG, no game freezes on the phone controller. If the LG still looks choppy while the waits stay
   near 0, the lag is the TV's Wi-Fi (the 11-26 measurement), not the game: a network cable to the TV, an Apple TV, or a USB-C to HDMI
   cable are the fixes.
7. Change Quality while the menu is on the TV: the TV picture follows at once (`[TVLink] …|preset|…`).
8. Start a handheld golf round, then AirPlay mid-game: the round moves to the TV at the preset's size, still 60.

If a phone's default preset stutters in bowling (the heaviest sport), lower that row of the table in both `GraphicsSettings.autoQuality`
and `GameGraphics.AutoFor` and their tests.
