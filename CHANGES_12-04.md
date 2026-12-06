# Local changes inventory, 12-04

This inventory covers every local change that is not on GitHub `main` (62e7e957b). It also checks that each change made it into the one working copy.

**Where the final build lives:** the main folder, on branch `combined/2026-12-02` (0b578d362, local, not pushed), plus that folder's uncommitted changes (221 modified, 223 untracked). There is no other copy of the game that holds work missing from here. The exceptions are deliberate leave-outs, listed at the end.

**Compile check (12-04):** every Unity runtime script, the EditMode tests and the PlayMode tests compile together. The check was compiler-only (`Tools/check.sh` minus HeroClearanceTests, which fails on every base because it uses an Editor-only type). These were not run: Unity export, Xcode build, Swift compile, device.

---

## A. Committed on `combined/2026-12-02`, not pushed (21 commits since main)

| Work | Commit |
|---|---|
| Frame rate + Graphics settings (adaptive governors removed) | fa62bdddd, 246ba5e31 |
| Pause and leave: one flow on every phone | 3ef09b598 |
| Local Play: keep the friend who joined, One phone / Everyone's phone, People near you, group survives leaving | e154de4fd … 2024df7b5 |
| Invites: one tap through Game Center, join/invite mid-game | 1e3eebe87, fba59c4d7 |
| Golf: classic aim joystick (later made trackpad-feel again, see B11) | 7493a79dd |
| Cosmetics: cigar (face slot + smoking) + candy cane club/racket/ball | 15eead134 |
| Build 1.0.9 (32) (11-30 playtest fixes) | dac22a0f5 |
| Locker: equip cigar on phone, candy cane gear on TV | 187984879 |
| Six new heroes (Hero1130: white/black/hispanic × male/female): rig, garments, face maps, grips, golf address/lead-arm fixes | 9197ab6b7 |
| Bowling over-the-shoulder hold cam; female matched tennis clips + HeroTennisDriver override | 03087dc53 |
| Golf notes 12-01: PERFECT = listed yardage, PlaysLike counts falling ground, livelier green, hop-in cup, no loading chips, chase cam fix | 48fad1c98 |
| Notifications + review prompt (daily challenge live/ending, come-back) | 74b0e1f16 |

## B. Uncommitted in the main folder (12-02 → 12-04)

| # | Work | Main files | Switch / notes | Proof |
|---|---|---|---|---|
| 1 | Six heroes rebuilt on v17 lean-athletic upper body, neck −25 mm; Hero1130 bodies ON by default | `Characters/Hero1130/**`, `Resources/Hero1130/**`, `Hero1130Body.cs`, `Editor/Hero1130Install.cs` | `HERO_1130=0` = classic heroes | work/heroes-v17-rebuild-1202 |
| 2 | Male + female face-map detail pass | Hero1130 FaceMap/FaceDetail pngs | | work/face-detail-1202 |
| 3 | Sport outfits (M1/F1 tennis, golf, bowling; women's golf skort), increment 1 | Hero1130 outfit assets, `Hero1130Body.Sport` | `HERO_1130_OUTFITS=0` = plain kit | work/sport-outfits-install-1202/round2 |
| 4 | Outfit fit-guard + body tee-band / neck-ring cleanup | `Hero1130Body.cs`, `Hero1130OutfitFitTests.cs` | | work/menu-lod-1202 |
| 5 | Tennis visor fitted per hero; HAT pick is tennis-only, no hat by default | `HeroVisor.cs`, `Resources/Accessories/Hero1130/`, `HeroAccessories.cs`, `Player.swift` HatChoice | | work/tennis-visor-1202 |
| 6 | OG movement set (menu, golf, bowling only; tennis stays as shipped) | `OgMoves.cs`, `Characters/OgMoves/`, `Resources/HeroMovesOG/`, `Editor/OgMovesBake.cs`, `HubHeroAnimator.cs`, `GolferView.cs` | `OG_MOVES=0` off | work/og-moves-install-1202 |
| 7 | Golf full-swing finishes for all clubs, elbow fix, post-shot arm, hispanic_female soft hair | `GolfSwingClearance.cs`, `GolfElbowGuard.cs`, `GolfArmProbe.cs`, `GolfSoftHair.cs`, `GolferView.cs` | `GOLF_ELBOWS_1202` | work/menu-poses-1202/golf-* |
| 8 | Arm-torso bake: her tennis strokes + bowling arms clear the torso | `HeroArmTorsoBake.cs`, `HeroArmTorsoGuard.cs`, `Resources/ArmTorsoBake/` | `ARM_TORSO_BAKE=0`, `ARM_TORSO_1202=0`; ROLLBACK in work/armtorso-1202/backup | work/armtorso-1202/proof_final |
| 9 | Party bots + 8-player cap + golf "together" (everyone at once) for quick play | `BotSkills.cs`, `GolfGame.Together.cs`, `NetworkGolfRound.cs`, `SportsMultiplayer.cs`, `MultiplayerService.swift` (PartyLimits) | Friends' online golf stays turn-based | work/party-bots-1202/proof |
| 10 | Quick play: nearest players in your country, delay gate, tennis give-back | `MultiplayerModels.swift`, `GameCenterTransport.swift`, `MultiplayerService.swift`, `TennisGame.Versus.cs` | Quick play only; parties/invites/nearby never gated | — |
| 11 | Golf stick feels like the trackpad again; Magma lag fix (shader warm-up under the loading cover) | `GolfController.swift`, `GolfGame.Warmup.cs`, `NativeSportsSession.cs` | | phone-build-1202 notes |
| 12 | Tennis doubles: rules + positioning (offline), online 2-phone and 4-phone, nearby one shared TV | `TennisDoubles.cs`, `TennisGame.Doubles.cs`, `TennisGame.Teams.cs`, `VersusWire.cs`, `HubSession.swift` | | work/tennis-doubles-1202, work/four-phone-doubles-1203 |
| 13 | Locker: Equipment section (racket/club/ball), big sport picker, racket/club colour locked | `MenuHud.Locker.cs`, `LockerTV.swift`, `LockerCatalog.swift`, `LockerStudio.swift` | | work/locker-shop-1202/shots |
| 14 | Item Shop: free claim unlocks locker shelves; tiles + item page with looping clip; loading-screen badge; cigar fit on all six heroes; cigar held between the fingers | `MenuHud.Shop.cs`, `Resources/Shop/`, `ItemShop` in `LockerCatalog.swift`, `ArcadeScreens.swift`, `HeroCigar.cs`, `HeroSmoking.cs` | Claims per phone (`shop.claimed.v1`) | work/candy-cane-cosmetics/shop |
| 15 | Peppermint Party / Frostbite: candy cane gear effects (frozen rope trail, present burst, frost on bounce/pins) | `TennisGame/GolfGame/BowlingGame.Frostbite.cs`, `FrostbiteFx.cs`, `FrozenRope.cs`, `PeppermintPresent.cs`, `CandyFxKit.cs`, `CandyCaneBall.cs`, `Resources/CandyCane/` | Looks only; no physics change | work/candy-cane-cosmetics/frostbite |
| 16 | Tennis predicted-landing ring removed | `TennisGame.cs` | | — |
| 17 | Memory: footprint probe, hero mesh cache purge, iOS memory plugin | `PhoneMemory.cs`, `HeroMeshCache.cs`, `Plugins/iOS/GolfMemory.mm`, `PhonePerfProbe.cs` | | work/memory-plan-1202 |
| 18 | Menus: Clubhouse → Shop, Trophies removed, How to Play, guide/onboarding text, nearby/online waiting states | `ClubScreens.swift`, `TennisMenu.swift`, `OnboardingFlow.swift`, `HowToCards.swift`, `MenuHud*.cs` | | work/guide-cards-1203, work/menu-flow-1203 |
| 19 | Tests + film tools for all of the above | `Tests/EditMode/*` (GolfTogether, PartyBots, TennisDoubles, Hero1130OutfitFit), `Tests/PlayMode/*` (ArmTorso*, PartyBotsPlay, TennisDoublesPlay, VersusPeerGhost, MenuLockerFilm, VisorFilm, RipSweep…), `Hero1130Audit` | | |

### The ten files that had no `.meta` (looked at one by one, 12-04)

They were missing `.meta` only because the open editor had not refreshed since 12-03 evening. The 12-04 phone-build export generated the `.meta` files (Unity's own GUIDs), and they were copied back into main, so main and the build share the same GUIDs.

- `Scripts/Hub/Menu/MenuHud.Shop.cs` (297 lines): the TV **ITEM SHOP** screen.
  - Peppermint Party tiles: racket (featured), club, bowling ball, cigar. Each shows FREE/OWNED and a NEW! ribbon.
  - Item page: a looping in-game clip, a description, and CLAIM · FREE, which becomes EQUIP IN LOCKER.
  - Upright phone layout.
  - Talks to the phone via `menuShop` / `menuShopClaim` / `menuShopState` (ItemShop in LockerCatalog.swift).
  - **Behaviour change:** candy cane gear and the cigar stay hidden in the Locker until claimed. Anything already being worn stays listed.
- `Resources/Shop/item_{racket,club,bowl}_candycane.png`, `item_cigar.png`: 900×900 cut-out renders on transparent backgrounds.
- `Resources/Shop/fx_racket_candycane.mp4` (5 s), `fx_club_candycane.mp4` (7 s), `fx_bowl_candycane.mp4` (7.5 s), `fx_cigar.mp4` (8.5 s; re-cut 12-04 after the finger fix): 640×360 in-game effect clips. The 8 files total about 4.3 MB.
- `Scripts/Game/GolfSoftHair.cs` (153 lines): in golf, hair points inside an arm part around it, and arm clearance measures against the skull.
  - On for hispanic_female only. Switches: `GOLF_SOFT_HAIR=0`, `GOLF_SOFT_HAIR_HEROES=`.
  - Her arm-in-head frames: driver 88→5, 7-iron 63→0, wedge →0.
  - Hooked from `GolferView.cs` and `GolfArmProbe.cs`.

## Mega patch phone build (12-04)

`~/phone-build-1204` is a copy-on-write clone of `~/phone-build-1202` (its iOS Library is already warm). Its Unity/Assets, Packages, ProjectSettings, GolfArcade, GolfArcadeTests, GolfArcadeUITests, project.yml and project-unity.yml are rsync `--delete` mirrors of the main folder, so it holds everything in sections A and B. `HEAD.txt`, `status-at-snapshot.txt` and `SNAPSHOT_TIME.txt` record the snapshot. Scripts and logs are in `work/phone-build-1204/` (build.sh, install.sh). Unlike 12-02, nothing was filtered out and there is no cigar/candy cane auto-equip seed.

## C. Every other place checked

| Place | Result |
|---|---|
| 13 worktrees under `.claude/worktrees` + `~/build-1201`, `~/golf-notes-1201`, `~/archive-1120`, `~/mcv-src`, `~/baseline-main-1026` | No commits missing from combined. Uncommitted files are identical to the main folder or older versions of it: four-phone doubles (`zealous-goodall`), notify-review, golf-notes, invites |
| 11-30 → 12-01 branches (local-play-solid, invites-1tap, golf-joystick, fps-settings, pause-leave, notify-review, golf-notes, build/1201) | All merged |
| 26 Unity clones in `~` (heroes-1130, grips, golf-address ×3, faces ×2, tripo-anims, cigar, candycane, fps-settings, bowl-holdcam, golf-notes, rec-1202, bots, ogmoves, outfits-1202c, poses, armtorso, guide, v17, phone-build-1201/1202, online-resilience U/U2) | All game edits are in main, or main has a newer version of the same edit |
| Side-session patches (four-phone-doubles-1203.patch etc.) | Applied |
| October/early-November branches (final-build, main-nov-10, nov-24-main, codex/*, calibration, golf-events-10-13 …) and old Codex worktrees under Documents/Codex/2026-10-* | Superseded: brought in by the 10-26/11-16/11-22 integrations and the 11-28 App Store tree (115e4cad3). Their code has since been rewritten |
| 4 git stashes (10-11 → 10-22) | Old; noted at the time as "all code is in main" |

## D. Deliberately NOT in the build (decisions on record)

- Revamp-1129 Tripo heroes (`~/revamp-1129`): replaced by the six Hero1130 heroes.
- OG tennis movement clips (racket idle/jog/side/back, hop, shock, walk_club): Adnan chose "as shipped better" for tennis.
- HeroArmGuard / HeroArmClear / HeroBodySdf arm-through-body solver (`~/grips-1201`): paused by Adnan.
- Outfit round 3 (`~/outfits-1202c`): rejected (606 vs 31 rip pixels).
- Menu poses (hold your sport's equipment on the menu): proposal only, waiting on Adnan (`work/menu-poses-1202`).
- One-time cigar + candy cane auto-equip seed (`withTryCosmetics`): phone-build-1202 clone only.
- Editor-reserialized `.mat` files in the clones (TropicalV3, KitV3_016, racket): an editor side effect, not an intended change.
- QualitySettings shadow bump in `~/unity-clones/fps-settings-1130`: an editor side effect; the settings apply at runtime.
- Clone-only film/capture tools (GolfAddressFilm, GripFilmTests, MenuTourFilm, CigarMenuCapture, CandyCaneGearCapture, BandDump, FILM_TVHUD/MAPDUMP switches).
- Deferred: emotes (no emote work), black_female soft hair, her SliceApproach arm, polo neckline zig-zag.

## E. Junk in the repo root (don't commit)

`3ea00c6e9`, `HEAD`, `new_.fbx`, `old_.fbx` (all 0 bytes), `Library/Captures/…`, `UI overhaul.zip` (90 MB), `changesdonerecently.zip` (49 MB), `cigar-3d-reference.png`, `ARCHIVE_VERIFICATION.json`.

## F. Asked for since 11-29 but NOT built yet (found 12-04 ~01:10)
These were never finished in any chat or folder, so no combine could include them:
- **New Play flow** (12-02 22:40): Play → phone only / phone to phone / phone to screen → sport → Exhibition / Quick play / vs Friends, lobby locks, and **elimination golf + bowling**. Only the 8-player caps, bots and quick play were built. No code exists for the flow or for elimination.
- **Menu poses** (12-02/03): built only in the clone `~/poses-1202` (code in `work/menu-poses-1202/code`, proof in `proof/`). Not installed. The README estimates about 2–3 days. They were blocked by clothes ripping in the poses, and outfit round 3 was rejected.
- **Hole-in-one challenge** (12-04 02:01): random spawns that don't block the view, less wind, 100–175 yd. The chat only read code; no edits.
- **Full-screen golf guide** (12-04 05:40, "make sure these are implemented now"): the chat was interrupted after 1 minute; still in the Codex mock only. Being put into the app on 12-04.

## G. Locker fixes (12-04, late)

- **Cigar:** a FACE row (None / Cigar) now always shows in the TV locker (Body page) and the phone locker (Customize). Picking the cigar claims it, so it no longer has to be claimed in the Item Shop first.
  - Files: `LockerTV.swift`, `LockerStudio.swift`, `TennisMenu.swift` (`lk-face`).
- **Golf clubs:** only Standard and Candy Cane are left. Icebreaker, Home Run, Pop Hound and Sugar Rush were removed from `LockerCatalog.all`.
  - A saved pick of a removed club falls back to Standard.
  - The runtime still draws a removed club for peers on older builds.
- **Equipment preview:** on Locker > EQUIPMENT the menu hero holds that sport's picked gear in its regular pose:
  - tennis: the racket skin;
  - golf: the club skin, with the picked golf ball at the club head, drawn at 1.6× scale;
  - bowling: the hugged ball skin.
  - A new pick re-poses the hero at once.
  - How it works:
    - The hub look now carries `clubSkin`, `ballSkin`, `racketSkin` and `bowlingBallSkin` (`HubSession.lookFields`).
    - New `MenuGear` in `MenuPoses.cs`.
    - Changes in `MenuSportPose` (`local`, `GolfBall`) and `NativeSportsSession.Hub.cs`.

## H. Final push (12-04)

- **Tournament bracket screen:** new `GolfArcade/Unity/TennisBracketScreen.swift`. Opening Tournament mid-draw shows the bracket first, with Play Match, Back and Quit.
- **Tournament for 2:** a new PLAY → Tennis entry (`PlayFlow.swift` `.tournamentPair`). You and "Player 2" are in a draw of 8 with CPUs.
  - When the two of you meet, the match runs in the two-phones-one-TV lobby (`TennisTournamentPlay.launchLocalPair`).
- **Party quick play:** `MultiplayerService.partyQuickMatch` plus `GameCenterTransport.partyFindMore`. The leader's phone fills the party's match with strangers from the quick-play queue. Not tried on two phones.
- **Daily Hole in One:**
  - `NoView` = holes 14 and 22, which are never dealt. No spot 100–175 yd out can see the flag on them.
  - The view check is now required in every fallback.
  - The sweep before this change: 35/42 passed. All 5 view failures were on holes 14 and 22.
- **Driver finish:** the arm margin (`GolfSwingClearance.FinishChestMargin`) is in the code but off by default.
- **Women's cloth:** the agent's edits were reverted at Adnan's request.

- **Accessories (12-04, last):** the cigar moved to Locker > EQUIPMENT > ACCESSORIES, under the racket / club / ball picks, on the TV and on the phone (Gear tab). It is gone from Body / Customize.

## I. Lag pass + the six open items + candy cane lag (12-04 night, uncommitted in the main folder)

Asked 12-04: "golf was super laggy", 60 fps on iPhone 16 and newer, stable online / local play, then the six open items from section H and
"on the collision of the pins with the candy cane it lags". Audit, numbers and tools: `work/perf-1204/README.md`. Proof: `work/final-1204/`.
Nothing was run on a phone. Editor numbers (M5).

- **Golf lag (the cause):** `HeroGripPolish.GolfHandsOnGrip` cost 5.6 ms a call and ran 3 to 5 times a frame for every golfer.
  - Same finger solve, written without per-step bone writes and allocations (`WrapDigits`, `ThumbOnto`, `PalmDepth`, `HeroGripSeat.Pocket`
    cache), and the fingers are wrapped once a frame (the last seat) instead of in every pass (`HeroGripPolish.FingersLater`, set by `GolferView`).
  - Pose compared old against new on every bone: male 55 poses, 53 identical, 2 differ by 8-10 deg on one finger joint; female 49 poses, all identical.
  - Golf hero scripts at address 17.0 → 4.1 ms a frame; one pose pass + seat 20.6 → 1.8 ms (male), 35.5 → 2.4 ms (female).
  - `GRIP_FAST=0` runs the old solver.
- **Tennis** uses the same finger solver: hero scripts in a rally 4.5 → 1.6 ms a frame.
- **Garbage:** golf 134 → 17 KB a frame at address (`GolfGarmentCorrectives.Init` re-read its JSON every frame when a kit had no corrective
  shapes; text keys built per golfer per frame in `GolfGame.Together.cs`; lists and sorts in the grip solver). Tennis 47 → 32 KB.
- **Golf finish rescue cost:** an arm the rescue could not clear ran all 80 passes of its search every frame of the finish and the wait after
  it. It now stops after 10 passes without improvement (`GolfSwingClearance.FinishGiveUp`).
- **Online / local stability** (`Scripts/Multiplayer/*`, `GolfGame.Network.cs`, Swift `Multiplayer/*`, `SportsSession.swift`, `ClubCloud.swift`):
  - Golf host updates: 30 a second at 9.5-11.5 KB → 10 a second at 4.5-4.8 KB plus one on every change (284-346 → 41-55 KB/s to each guest,
    simulated 8 golfers). Still over the 900-byte unreliable limit, so still sent reliably. An older build cannot join an all-at-once table.
  - Aim line sent unreliably while turning, reliably when it stops; bot shots' 22 trial simulations spread over the frames before the swing;
    a phone's own long frame no longer reads as every other player gone silent; NSLog per Unity event is Debug only; Game Center inbox and
    CloudKit polling pause while a multiplayer match is running with everyone connected; party player list cached.
  - Not done: heartbeat from a background timer (a phone frozen over 1.5 s still looks silent to the others), bowling turn clock, golf host hand-over.
- **Party quick play:** the party's game now starts by itself once players are found; the leader sees "Finding players online for your
  party…" with Cancel search; friends are told on a failed search; online tennis with a party is locked with its reason (it is 1 v 1).
  Still needs the two-phone test.
- **Tournament bracket:** shown before the first match of a new draw, after every match (win or loss), and on the TV as well as the phone.
  A rematch no longer counts as the next round's result.
- **Tournament for 2 on one TV:** uses the same nearby tennis bench as Play vs Friends (it opened a lobby nobody could see); the winner is
  read from each phone's own seat. Needs the two-phone test.
- **Driver finish (women):** her trail arm either stayed 3-6 cm inside the chest for the whole finish or her hands were thrown straight up
  overhead, depending on the run. Three causes: the rescue pushed the grip UP (the chest volume's nearest way out under the shoulder); it
  took every step of its search whether or not it helped; and the elbow's swivel travelled between two clear places the long way round,
  through the chest (they are neighbours across +-180 deg). Now it pushes forward, returns the best point it passed (at most 18 cm of push,
  40 deg of trail shoulder) and the swivel is circular (`GolfSwingClearance.Finish1204`, `GOLF_FINISH_1204=0` = before). These rules apply
  while she holds the finish; as she lowers the club the 12-02 rules take over (`held`). Three test swings: held finish 0-7 mm (on the
  surface), hands beside the head. **Still there:** the follow-through just after impact (0.25-0.55 s) reads 35-46 mm as before (the clip's
  own motion, the rescue is still rising); a 3-frame blip of 35-53 mm at 1.9 s in 2 of 3 swings; and, not new (the 12-04 build does the
  same in 2 of 3 swings), about 0.3-1 s at 3.4 s where the hands jump ~15 cm in a frame and the lead forearm rests 3-5 cm into the belly
  as she lowers the club. The man's drive was already clear and is unchanged (arm never closer than 2 cm).
  hispanic_female keeps the 12-03 path (`Legacy`). `work/final-1204/driver-finish/`.
- **Women's cloth (tennis):** what showed was the 12-04 cloth lining, 1 mm outside the skin under a close dress. On her Top it now sits
  3 mm inside and takes no triangles on hair, neck or arms (`Hero1130Lining.Dress`). The men's tops had the same patches in golf and take
  the same placement (`Hero1130Lining.Men`). Small skin specks remain on the back; the rip audit did not confirm an improvement on backhands.
  `work/final-1204/women-cloth/`.
- **Daily Hole in One views:** the check now uses the two places the address camera really stands (TV and handheld) plus the centred one.
  Holes 12 and 21 join 14 and 22 as never dealt (`NoView`). Sweep on built holes: 51/51 dealt shots see the flag (51/60 before).
  Pool is 8 holes, so `DailyHoleInOneTests.EachDayIsNew` now asks for more than 2/5 distinct line-ups (166 a year) plus holes-and-cups
  distinct on 19 days of 20. `work/final-1204/hole-in-one/final_sweep/contact_sheet.jpg`.
- **Candy cane ball, pin hit:** the first hit of a session cost a 631 ms frame then a 228 ms one (every effect built and first drawn on the
  impact frames), and every cane throw played the pins at 6 % speed for 0.32 s. Effects are now built and drawn once at match load when a
  player has the cane ball (`FrostbiteFx.Prewarm`, `BowlingGame.FrostbiteWearCane`); worst first-hit frame 36.5 ms. Hit-stop 0.32 → 0.10 s
  (`BowlingGame.FrostHitStop`). Golf and tennis cane effects are not prewarmed.
- **Tests on the combined tree (12-04 night):** Unity EditMode 921 of 930 pass; the 9 that fail also fail with main's scripts (main: 917 of
  927, where `EachDayIsNew` already failed at 239 of 365 days). `FourGolfersCanFinishAllHolesAndReceiveMatchingTotals` is a step budget
  in the test: the four holes tie at 35, the playoff then takes until step 324,228 against a budget of 255,960. Swift: simulator build
  succeeds; unit tests 861 run, 806 pass, 5 skipped, 48 fail, 2 crash the test host. Run again on main's Swift files, 47 of those 50 fail
  the same way; the other 3 (HubPartyTests:216, PermissionGateTests:227, PostMatchSnapshotTests:83) fail only in the full-suite order and
  pass on both. UI tests: 11 of 12 fail (app crashes in `CloudKitClubStore.init` on the unsigned build), not compared against main.
  PlayMode tests (including the new `DailyHoleInOneViewSweepTests`) not run. No phone, no two-phone run.

## J. Playtest notes (12-04 late night, uncommitted in the main folder)

Eight notes from a play session. Proof for each is in `work/playtest-1204b/<item>/`. Editor and simulated swings only: no phone, no TV.

- **Magma hole with a pass-through mountain:** hole 23 (Caldera Crown) had a 64 yd spire standing on the fairway and one in the lagoon you
  carry; hole 10 (Crater) had one dead ahead behind the first bend. Landmarks were placed 100+ yd off the straight tee-to-pin line, which
  only clears a straight hole, and they have no collision. On the Magma Open they now stand off the land and clear of every leg of the
  route (`DreamWorldArt.Landmarks`, `ClearOfPlay`). Shots through a spire: hole 23 113 → 18 of 726, hole 10 23 → 7 of 507, hole 16 3 → 0.
  The ones left are wild shots already heading into the lava. Spires still have no collision (many dressing systems read
  `hole.Obstacles`); hole 10's boundary column wall and the Wild Isles spires are unchanged.
- **Balls creeping on slopes (looked frozen):** the roll only ended under 0.02 yd/s on a slope pulling less than 0.9 of the grass's hold;
  a little steeper and the ball crept at 0.006 yd/s until the 30 s cap. New rest rule `CourseShot.AtRest` (+ `SlowGrip`, `CreepSeconds`,
  `LongRollSeconds`). On 19,848 identical simulated shots over 14 holes: shots that ran to the cap 1,575 → 0; putts with a slow stretch
  over 5 s 138 → 0; putts holed 238 → 238; no clean shot moved more than 0.09 yd. Side effect: a ball at rest on a slope just past
  the old limit now stays put.
- **Flashing light when windy:** grass waves and cloud shadows were session clock × speed with the speed following the gust, so every
  change in the gust jumped the whole pattern, worse the longer the session ran (hole 15, 5 min in: 4-8 brightness swings a second on
  the green). The travel is now added up frame by frame (`MajesticWeather.WaveDrift`, `_MajWavePhase`, `_MajDrift`): 0.3 swings a second.
  Tennis uses the same shader path. Not the cause (measured): pin light column, strike effect, sunbeams, lightning value. Left alone:
  volcanic lightning on the magma holes (three flickers of the ash column every 5-12 s, `MagmaBackdrop.cs`).
- **Camera inside a bush (found on the way, Magma hole 21 tee island):** the address camera sat inside a leaf-card bush, the whole screen
  dark leaves, for the address and the first 1.5 s of the flight. The blocker was an instanced shrub (`GolfBotanical`), not the leaf
  cards. Leaves nearer the lens than 2.2 yd are now cut away, dithered to whole at 4 yd, in both shaders (`NearCut` in
  `GolfBotanical.shader` and `GolfLeafCards.shader`, set by `GolfLeafCards.Build`; `GOLF_LEAF_NEAR=0` = before). Green parts only:
  a palm trunk at the lens stays solid. A shrub 2-4 yd from the lens shows a light stipple. Shadows are not cut.
- **Golf "see the hole and hit it there":** the aim dots stopped at half the flight, the landing ring is a few pixels tall from the tee
  and the power bar said nothing about the pin. Now (`GolfGame.AimSee`, `GOLF_AIM_SEE=0` = before): a red PIN mark on the power bar at
  the power that reaches the pin, with the gold zone moved onto it (`GolfGame.PinPower`, `GolfShotHud.SetPinPower`; no mark when the pin
  is out of reach); the dots run the whole flight, white to amber (`AimDots.Lay(whole:)`); an amber target and a "DRIVER 232 yd" label
  where a full swing lands (`Hud.SetLandingMarker`), stacked above the pin label when the two are close. Camera unchanged. Handheld
  layout not captured.
- **Bowling spin and direction:** both readings were tied to the thumb lift. Direction kept adding up through the follow-through, and
  "wrist turn" was the phone's turn about world-up in the 0.18 s before the lift, so an arm drifting across the body read as hook and a
  real turn at the bottom was missed when the thumb came off late. Now direction is read from 40° before the arm hangs to 12° after,
  hook is the phone's spin about the forearm from 0.10 s before to 0.18 s after the bottom, and the ball waits up to 0.12 s for a wrist
  that is still turning (`BowlingSwingDetector`, `BowlingGame.SpinWait`). 45° handshake turn: read 27° → 45°, head pin board 25.3 → 27.3;
  with a late thumb it read 0° (dead straight) and now 45°. A 35° drift with a late thumb moved the ball 8.6 boards, now 0. Lane model,
  network format, CPU bowlers unchanged. `BowlingReleaseTests` (19 new), bowling EditMode 173 of 173.
  **12-05 follow-up** (Adnan: "it should be able to tell when someones spinning the ball, right now when i try to spin it it just
  goes to the right instead"): reproduced on the shipped code. Off the bottom of the swing, a turn about the forearm is partly a
  horizontal spin along the swing's own line, and the old code read that as the swing pointing right (7-25° right; 1° of launch is
  12 boards). Of 576 simulated spin attempts (30-90° turns, three follow-throughs, four grips, four thumb timings) the shipped code
  sent 168 right of a still-wrist ball and hooked 172; the fix sends 0 right and hooks 540. One more cause found and fixed: a wrist
  wound back at the top tilted the backswing's reference line (`backLine`, weighted by the arm's rate, stops at the top). Swing
  direction still aims the ball as before (3° dead zone, 0.12° of launch per degree, 2.5° cap). Sign and axes checked against
  `SportsMotion.swift` (no flips on the way in; counter-clockwise from above = hook left; grip does not matter). Bowling EditMode
  195 of 195 (41 in `BowlingReleaseTests`). Open: a slow 0.4 s turn reads about 60 % (`TurnAfter`); a lefty's late-thumb pull is on
  the wrong side (bowling ignores the "Plays: Left" setting).
- **Candy cane ball in the locker:** both lockers still drew the item's old round swirl ball. The menu hero now holds the cane in the
  bowling stance (`CandyCaneBall.Prop/Held`, `MenuSportPose.CaneInHand`) and the Swift tile draws a cane (`NativeGolfEquipment`).
  Not fixed: candy cane club and racket tiles use 12-01 art; a friend's hero on Home still shows the club ball.
- **Doubles, both partners can hit:** `DoublesPick()` gave each incoming ball to one partner once per shot and never looked again, and
  every swing and contact test acted on that one player, so a ball that got past the picked partner could not be hit by the other
  (with a phone per player the teammate's swing was dropped outright). Now (`TENNIS_DOUBLES_BOTH=0` = before) the pick only says who is
  best placed: the other partner covers a ball it can reach on its own half (`TennisDoubles.CoverSpot`), a swing goes to whichever
  partner's racket reaches the ball (`DoublesSwingTaker`, tie to your own hero), and a ball past the picked partner is handed over
  (`DoublesHandOver`). Still one hit per team per ball. Staged: a ball aimed at the net partner and swung at when it reaches the back
  player was 0 hits and a lost point, now the back player hits it. Self-play: 520 team hits split 261 / 259, no double hits, points
  71-2 (before 71-0). Runs, split step, recover, ReadyIdle, timing and grading untouched; singles untouched. Three or four phones:
  new `"live"` message and `cap` flag, on only when every phone has it; not run at runtime.
- **Doubles camera, three versions to pick from:** `TennisDoublesCamera.Version` (`TennisShoulderCamera.cs`; `TENNIS_DOUBLES_CAM=0|1|2|3`,
  0 = the shipped close view on the back player's shoulder, 5.6 m behind / 3.3 m up). V1 high-middle 7.6 m / 5.5 m, V2 middle
  7.2 m / 4.75 m (default until Adnan picks), V3 low-middle 6.8 m / 4.1-4.3 m. All are centred on the team, pull back for a lob or
  when the partners spread, and work on a whole TV and a shared-TV half. Sheets: `work/playtest-1204b/tennis-doubles/sheets/
  camera_three_versions_<court>[_sharedTV].jpg`. The doubles view overrides the "Elevated" camera setting in doubles.
  **Picked 12-05: V2, moved forward** (Adnan: "v2 camera is good. but move us a bit forward"): the middle view now stands 6.3 m behind
  the back player instead of 7.2, same 4.75 m height (`TennisDoublesCamera.MiddleBack`; `TENNIS_DOUBLES_CAM_BACK=7.2` = as first
  shown). Back player 22 % → 23 % of the picture's height; the court fills more of the frame. Sheets `camera_v2_forward_<court>.jpg`.
- **Tests on the combined tree after the playtest notes (12-05 00:54):** compiles with every change together. Unity EditMode 967 run,
  955 pass, 12 fail: the same 9 as the earlier 12-04 night run, plus 3 that only fail because this clone has no `GolfArcade` / `proof`
  folders beside it (`HeroAssetRegistryTests`, `NetworkViewTests`, `TennisLatencyTests`; same 3 as the earlier no-symlink run). 37 new
  tests (bowling release 19, ball rest 7, wind pattern 4, doubles 7). Results: `work/playtest-1204b/combined/editmode.xml`. Swift app
  not rebuilt after the locker tile change beyond the locker agent's own test build; PlayMode not run; no phone.
