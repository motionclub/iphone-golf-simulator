# Combine check, 12-04 → 12-05

Everything made since GitHub `main` (96dd1c312, the 12-04 02:32 mega patch). Checked 12-05 22:00.

## Where it all is

- **One place:** the main folder, branch `main`, uncommitted (130 modified, 23 deleted, ~320 untracked incl. `.meta`). Nothing was committed or pushed after 96dd1c312.
- **Clones:** every clone and worktree touched since 12-04 was compared file by file against the main folder (`~/unity-clones/*`, `~/phone-build-1204`, `~/menuposes-1204`, `~/party-modes-1204-U`, …). None holds game code that the main folder lacks. The only clone-only files are capture tools (`PerfProbe.cs`, `WorldProbe.cs`, `LockerCaneCapture.cs`, `MenuPoses1204Film.cs`) and an older set of flair banners (`*.jpg`) that main replaced with `Flair/Banners/*.png`.
- **Exception:** `~/unity-clones/clothes-ingame-1205` has the new clothes in the game. That's a deliberate test install, waiting on Adnan's go-ahead (see "Not in the build").
- **Codex** (2 chats on 12-05): the `menu changes/` package is applied in the main folder (all 42 files are identical; the patch is in the tree). `work/Progression Designs/` is design art, and its flair art is in the game through the season chat.
- **Disk cleanup 12-05:** it deleted only clones from before 12-04. The code that differed from main is backed up in `work/disk-cleanup-20261205/clone-unique/`. The main `Unity/Library` was not touched.
- **Swift compile:** `GolfArcade` builds for the simulator with every change together (12-05 22:00, 0 errors). Unity was not compiled as a whole after the last edits (21:47). The export in the build step compiles it.

## In the build (installed, uncommitted)

### 12-04 night: lag pass + six open items (CHANGES_12-04 §I)
- Golf lag: the grip solver dropped from 20 ms to 2 ms, and golf garbage from 134 to 17 KB a frame (`GRIP_FAST=0` = before).
- Golf network: 30 KB/s instead of 285 KB/s. An older build can't join an all-at-once table.
- Party quick play starts by itself.
- Tournament bracket on the TV and the phone; tournament for 2 on one TV.
- Her driver finish (`GOLF_FINISH_1204=0` = before).
- Women's and men's cloth lining.
- Daily Hole in One: views checked, holes 12 and 21 dropped.
- Candy cane pin hit: the lag is gone (631 ms → 36 ms).

### 12-04 late: playtest notes (CHANGES_12-04 §J)
- Magma spires moved off the routes.
- Slopes: balls no longer creep.
- Wind flash fixed.
- Camera no longer inside the shrub (`GOLF_LEAF_NEAR=0` = before).
- Golf PIN mark, full-flight dots and landing label (`GOLF_AIM_SEE=0` = before).
- Bowling spin read from the wrist turn (+ the 12-05 "goes right" fix).
- Candy cane ball shows in the locker.
- Doubles: both partners can hit (`TENNIS_DOUBLES_BOTH=0` = before).
- Doubles camera V2, moved forward. **The 12-05 Wii camera overrides it; see decision 1.**

### 12-05
| Work | Main files | Off switch / rollback |
|---|---|---|
| Online doubles quick play (people first, then CPU partners) + party queue | `MultiplayerService/Models`, `GameCenterTransport`, `PlayFlow` | — |
| Friends vs a CPU team (seat 0 plays the CPU team) | `TennisGame.CpuTeam.cs` + hooks, `NetworkConfiguration.cpuTeam` | — |
| Tennis camera = Wii Sports, centred, 3.5 m back, every tennis view | `TennisWiiCamera.cs` | `TENNIS_CAMERA=classic`, `work/split-screen-1205/ROLLBACK_wii.sh` |
| Split-screen tennis steps 1–4 (court framing, seam HUD, set pieces, shapes) | `TennisSplitHud.cs`, `TennisSplitMoments.cs`, `TennisGame.Split.cs`, `TennisSplitCamera.cs` | `SPLIT_COURT/HUD/SEAM/SET_PIECES=0`, `ROLLBACK*.sh` |
| Season progression: levels, dailies, H2H, boards, flair, PROGRESSION tab, tap your hero | `GolfArcade/Progress/*`, `Resources/Flair`, `MenuHud.Progress/Flair/Boards.cs` | — |
| PLAY menu redesign (Codex): Choose your screen → connect → sport → mode, 19 tickets, Daily Challenges first, nearby phone/iPad screen | `PlayFlow.swift`, `NearbyPlayScreen.swift`, `PlayArtwork/`, `SportsPointCapture.mm` | `playflow.off` |
| Menu works upright (no-TV landscape lock off) | `SportsDisplays.swift:147` | — |
| Menu action poses look along the shot | `MenuSportPose.cs`, `MenuHeroGaze.cs` | `MENU_ACTION_LOOK=0` |
| 60 fps animation: OG jog, male volleys/slice re-keyed, clearance tracks re-baked at 60 Hz | `OgMoves/*/jog`, `Male_Volley*/SliceApproach.fbx`, `HeroClearance/Tracks_*.bytes` | `work/anim-fps-inventory-1205/**/ROLLBACK.sh` |
| ~~Loading screens: 30 renders of the new heroes~~ reverted to the painted ones (decision 3) | — | renders in `work/loading-shots-1205/shipped-1205` |
| Invite flow: code field removed, "Invite friends" + download link (shipping, decision 2) | `ClubHubView.swift` | — |

## Not in the build (on purpose)
- **New faces/skin, clothes (men, women, fabric look) and shoes** are Blender preview only, in `work/char-quality-1205/`, and in the test clone `~/unity-clones/clothes-ingame-1205`. The coordinator is waiting: "should I start [the port]?" Faults are still open: the skirt crosses the undershorts in 26 of 39 forehand frames, men's golf trousers bunch at the ankle, women's bowling looks glossy, golf and bowling use the court sneaker shape, and men's tennis clips show skin through at the hips and shoulders (not reported until now).
- **Plans only:** `PLAN_PhoneCasting_Tennis_iPad.md`, split-screen step 5 (frame-rate trim per half), Daily "Putt of the Day", name-change shortlist.

## Decisions (Adnan, 12-05 22:10)
1. **Doubles camera = Wii camera.** No change needed: `TennisWiiCamera.On` already wins over the V2 doubles camera (`TennisGame.cs:2660`, `TennisGame.Split.cs:309/395`). V2 still shows under `TENNIS_CAMERA=classic`.
2. **Invite change: ship it** (`ClubHubView.swift`; compiles in the 22:00 build).
3. **Loading screens: keep the painted ones for now.** Reverted: 23 painted `load-*.jpg` back, `MapSkin.loadingArt` + `LoadingShots.pool` back to main's, `GolfArcade.xcodeproj` re-swapped with `pbx.py`. The 30 hero renders are kept in `work/loading-shots-1205/shipped-1205/` for the redo after the character pass (`all.sh`). Swift build passes after the revert.
4. **New faces, skin, clothes and shoes go fully into the game** — handed to the character coordinator chat; the phone build waits for that port.

Checkpoint commit (local, not pushed): branch `combined/2026-12-05`.

## Combine steps (after the decisions)
1. Commit the main folder to `combined/2026-12-05` with every untracked game file (`GolfArcade/Progress`, `GolfArcade/Resources/Flair`, `PlayArtwork`, `NearbyPlayScreen.swift`, the new `MapSkins`, new Unity scripts/tests + `.meta`, `CHANGES_12-05.md`, the plans). Leave out the strays: `UI overhaul.zip`, `changesdonerecently.zip`, `HEAD`, `3ea00c6e9`, `old_.fbx`, `new_.fbx`, `cigar-3d-reference.png`, `ARCHIVE_VERIFICATION.json`, `Library/Captures`, `menu changes/`.
2. Build folder: mirror the main folder into `~/phone-build-1204` (or a new `-1205`) with `work/phone-build-1204/build.sh`. It runs the Unity export and then `xcodegen` on `project-unity.yml`, so `GolfArcadeUnity.xcodeproj` picks up the new files. Today's checked-in copy still lists the deleted loading pictures and lacks `Progress/*`; don't use it un-regenerated.
3. Untested on a device: Game Center doubles / CPU team, AirPlay + nearby screen casting, the upright menu, and everything from 12-04 night.
