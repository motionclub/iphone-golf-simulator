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
