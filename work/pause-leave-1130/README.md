# Pause and Leave, one flow (11-30)

Adnan's playtest note: *"Pause menu/leave mechanism — needs to be easier to work, ex. on two phone mode u can't click leave, also needs to be simple to leave, pause, it makes no sense rn."*

Branch `claude/pause-leave-1130-e77287` (worktree). Swift only: **no Unity export is needed**. Nothing was installed on a phone.

## What was wrong with Leave on two phones

The **Leave** pill at the top of a match screen (`MultiplayerMatchOverlay`, IslandScreens.swift) did nothing when tapped.
- It called `menu.tap("net-leave")`. That only acts when `"net-leave"` is in the focus grid of the menu's *current* screen (`TennisMenu.focus`).
- During a match started from the Plaza, which covers every Local Play game, the menu has already left its online screens. `OnlineLobbyMenu.sync` moves it off them on every lobby change. So `focus` returned false and the tap was dropped without a word.
- In golf, the pill also lay over the controller's pause button in the top-right corner. On the second phone, the button you could see did nothing, and it hid the one that worked.

The same trap was in the loading screen's **Leave match** for a match: `ArcadeScreens.swift` also used `menu.tap("net-leave")`. The test `testMenuTapOfALeaveIDOffTheOnlineScreensDoesNothing` pins it down.

## The new flow

1. **One pause button on every phone.**
   - Golf: top right on the TV controller, and on the handheld deck (now bigger, with a thumb-sized target).
   - Bowling: top right **on every turn**. It used to vanish whenever someone else, or the CPU, was bowling.
   - Tennis: top right. During a rally, serve or return it still needs a hold, so a swing can't hit it by accident. Between points one tap pauses.
   - Cast screen phone: a pause button, where it used to have only an X that ended the game.
   - The extra **Exit Game** bar is gone. It left a solo tennis or bowling game in one tap with no question.
2. **The pause menu starts with two big buttons: RESUME and LEAVE MATCH.**
   - Leave asks once, in place, and says exactly what happens to the others (`MatchExit.consequence`). The rules are the leader's own.
   - Settings, tennis options, voice and chat, feedback and *Leave party* are below those two buttons.
3. **In a match with friends, everyone sees the pause.**
   - Every other phone shows **"Paused by <name>"** with **RESUME FOR EVERYONE** and **LEAVE MATCH** (`PausedByCard`).
   - Anyone can resume. The new `resumeAll` packet goes through the leader to every phone. Each phone that is paused from its own menu resumes itself, so a phone that has left the app stays away.
   - Online golf and bowling still play on by design (the 10-18 away policy). Those phones get a slim note, "<name> paused · the game goes on", which never covers the controls. The pauser's own menu says "your turns pass while you're paused".
4. **Leaving drops that player cleanly.**
   - **Host leaves:** the game ends for everyone. Each phone reads "<host> left, so the game ended." and goes back to the menu. This uses the existing 11-27 path, `stopRuntime` → `SportsSession.end()`, with its exit cover.
   - **Local Play guest leaves, golf:** the round goes on, even with only one player left.
   - **Local Play guest leaves, bowling:** the game goes on if two or more bowlers are left.
   - **Local Play guest leaves, tennis, or bowling with one bowler left:** the game ends for both, with "<name> left, so the game ended." Before, the host played a CPU "until they're back", forever.
   - **Party:** unchanged. The game goes on while two still play.
5. **Fixes found by the matrix:**
   - **Coming back to the app with the pause menu open keeps the pause.** Before, everyone's hold lifted and the game stalled on that player's turn with no explanation.
   - **A host whose own pause runs past 180 s keeps its seat.** It used to turn its own player into a CPU.
   - **Pass-the-phone (one phone) ignores its own pause for the match.** Before, a 15 s pause dropped the host and ended the round.
   - **Resuming after the match let you go** (paused longer than 180 s): you go back to the menu with "You were paused too long…". Before, you were put back into a game that no longer had you, and throws were played twice.
   - **When the TV drops, the pause menu opens with Connect TV.** Before, golf's READY and tennis's Resume stayed on screen and did nothing.
   - **The TV's pause screen is now a notice:** "Paused by X · On your phone: Resume, or Leave match". Its buttons could never be pressed.

## Matrix: before → after

Key: **BROKEN** = doesn't work · **CONFUSING** = works but misleading or inconsistent · **OK**. The full subagent reports are in `agent-reports/` (golf.md, tennis.md, bowling.md).

### Golf

| Mode / role | Before | After |
|---|---|---|
| Solo + AirPlay TV | OK, except when the TV drops: READY did nothing (golf B1) | OK. When the TV drops, the pause menu opens with Connect TV |
| Handheld (no TV) | OK; pause button 40 pt | OK; 44 pt button with a 56 pt target |
| Local Play **host** | **CONFUSING.** The Leave pill did nothing and covered pause. Only the pauser could resume. The Leave line said "You go back to the Plaza" but the game ended for everyone. Two notices at once | OK. One pause button. Others see Paused by + Resume for everyone. Leave says "the game ends for everyone", and every phone goes back to the menu with a message |
| Local Play **guest** (two-phone mode) | **BROKEN**: Leave pill did nothing (Adnan's report). Only the pauser could resume | OK. Leave match in the pause menu says "The others play on". The round goes on |
| Online host / guest | **CONFUSING**: the pause wasn't a pause (turns pass), and nothing said so | Explained. The pause menu says "your turns pass while you're paused". Others get a slim note |
| Cast screen phone | **CONFUSING**: no pause, only "End game for everyone" | OK. Pause button. The pause holds every player's game. Leave says it ends for everyone |
| Cast controller phone | **CONFUSING**: only the pauser could resume; the screen didn't say who | OK on the phones: Paused by + Resume for everyone. The screen still shows Unity's "Waiting for a player" (see Open items) |
| Pass-the-phone | **BROKEN**: a 15 s pause ended the round | OK. Its own pause never drops it |

### Tennis (always needs a TV: `Sport.playsOnPhone` is golf and bowling only; casting refuses tennis)

| Mode / role | Before | After |
|---|---|---|
| Solo + TV | **CONFUSING / BROKEN**: one-tap Exit Game bar with no confirmation. The TV pause screen's buttons couldn't be pressed. After the TV dropped, Resume did nothing | OK. Pause (hold during play, tap between points) → Resume / Leave match (asked once). The TV shows a notice. A TV drop opens the menu with Connect TV |
| Local, shared TV, host | **CONFUSING**: only the host could resume; the TV said "Use your phone" to the wrong person | OK. The guest's phone shows Paused by + Resume for everyone. The TV says "Anyone can resume from their phone" |
| Local, shared TV, guest pauses | **CONFUSING**: the shared TV froze with no message; only the guest could resume | Phones OK (the host's phone shows Paused by + Resume for everyone). The TV still only freezes: Unity text, see Open items |
| Local guest (controller only) | **CONFUSING**: Leave left the host playing a CPU forever | OK. Leave ends the match for both, with a message and every phone back at the menu |
| Online host / guest | **CONFUSING**: only the pauser could resume | OK. Paused by + Resume for everyone on the other phone. A quick-match guest leaving ends it (1 v 1); party unchanged |

### Bowling

| Mode / role | Before | After |
|---|---|---|
| Solo + TV | **CONFUSING**: pause vanished while the CPU bowled; the Exit bar had no confirmation | OK. Pause on every turn; one Leave path, asked once |
| Handheld | OK | OK |
| Pass-the-phone | OK (pause gap on the TV layout) | OK |
| Local Play host | **BROKEN**: back in the app with the menu open lifted the hold. Wrong Leave line. A long pause turned the host into a CPU | OK (all three fixed) |
| Local Play guest | **BROKEN**: same hold bug. A 2-player game went on as host vs a CPU copy of the leaver | OK. Leaving a 2-player game ends it with a message; 3 or more play on |
| Online host / guest | **CONFUSING**: no hold, play stalls on the paused player's turn | Explained, as for online golf: the pause menu and the others' note say the game goes on |
| Cast screen phone | **CONFUSING**: no pause; leaving the app gave a pause with no menu (B7) | OK. Pause button + pause menu sheet |
| Cast controller | **BROKEN**: pause only on own turn; the screen froze with no explanation | OK on the phones. The screen lane still shows no text (see Open items) |

## Files changed

| File | What |
|---|---|
| `GolfArcade/Unity/MatchPause.swift` (new) | `MatchExit` (one Leave for every button, plus the consequence line), `PauseBigButton`, `LeaveMatchConfirm`, `PauseMenuActions`, `MatchPausedByOverlay` / `PausedByCard` |
| `GolfArcade/Unity/ClubScreens.swift` | `GamePauseMenu` leads with Resume / Leave match; Leave party moved to the bottom. `IslandPauseScreen` is a TV notice. `PartyHoldBanner` removed |
| `GolfArcade/Multiplayer/MultiplayerService.swift` | `setMenuPaused`, `resumeEveryone` / `resumeAll`, `pausedBy` / `pausedByOthers`, `pauseHoldsEveryone`, `leaveEndsGame`. Changes to a Local Play guest's leave. The menu stays paused when the app comes back. The host never drops itself. Pass-the-phone ignores its own pause. `partyHold` covers the cast screen |
| `GolfArcade/Unity/SportsSession.swift` | Pause and Resume tell the match. `resumeAsked(by:)`. A TV drop opens the menu. Resume after being dropped leaves with a message |
| `GolfArcade/Unity/SportsHome.swift` | Exit Game bar removed; dead Leave pill removed; Paused-by overlay over every controller |
| `GolfArcade/Unity/IslandScreens.swift` | `MultiplayerMatchOverlay` `showsPauses`; documents why `showsLeave` is off |
| `GolfArcade/Unity/SportsDisplays.swift` | TV overlay without the dead Leave |
| `GolfArcade/Unity/ArcadeScreens.swift` | Loading screen's Leave match / Keep waiting act directly |
| `GolfArcade/Unity/BowlingController.swift` | Pause top right on every turn |
| `GolfArcade/Unity/GolfController.swift` | Bigger handheld pause; old banner removed |
| `GolfArcade/Unity/TennisPlayViews.swift` | Tap pauses between points; the options sheet closes when someone else resumes; cast screen pause + menu |
| `GolfArcade/Unity/HubSession.swift` | `leaveGameLine` = the pause menu's line during a match |
| `GolfArcadeTests/PauseLeaveTests.swift` (new) | Matrix key cases (below) |
| `GolfArcadeTests/PauseLeaveSnapshotTests.swift` (new) | Simulator screenshots |
| `GolfArcadeUITests/{MenuNavigationRegressionTests,SportsNavigationTests}.swift` | Markers that pointed at the removed Exit bar |

## Tests

Run in the iOS Simulator (iPhone 17 Pro, iOS 27): `xcodebuild test`, classes `MultiplayerTests` (with the new `PauseLeaveTests` / `PauseLeaveSnapshotTests` extensions), `HubPartyTests` and `MenuFlowRegressionTests`: **186 tests, 183 pass**.

- **All 13 new tests pass:**
  - Paused by on every other phone
  - Resume for everyone from a guest and from the host
  - No resume between games
  - Back in the app with the menu open stays paused
  - The host's long pause keeps its seat
  - The cast screen's pause holds everyone
  - A guest leaving Local Play tennis ends it
  - A guest leaving bowling ends a 2-player game only
  - A guest leaving golf plays on
  - The host leaving ends every guest's game with a message
  - The Leave line for every role
  - The dead `menu.tap("net-leave")` trap
  - The screenshots
- **The tests caught one real bug, now fixed:** a guest phone dropped the leader's `resumeAll`. It hit the owner-only control list before the guest's handler ran.
- **3 failures that were already there.** They fail the same way on the untouched base 62e7e957b; I checked by running them on the base code in this worktree. None involves pause or leave:
  - `MultiplayerTests.testTwoPhonesBowlingWorksAndTennisNeverCasts` and `testTwoPhonesTheHostMovesTheScreenToAFriendStartsAndGoesBackToNormal`: the player name is "Player 1" where the test expects "Adnan".
  - `MenuFlowRegressionTests.testTennisNeedsAnExternalScreenButGolfDoesNot`: the menu shows "map" where the test expects "connect".
- **Existing pause/leave tests still pass:** party leave tests (`HubPartyTests`), local hold (`testAPausedPlayerHoldsALocalGolfOrBowlingGameForEveryone`), host leave (`testTheHostLeavingALocalMatchEndsTheGuestsGameAtOnce`), resume (`testResumeEndsAPause…`).
- **UI tests updated, not run:** `controller-exit` was the Exit bar and is now the pause menu's Leave match. The tennis controller's marker is `tennis-pause`; golf's pause test uses `pause-resume`. The UI tests need the full app with Unity and were not run.
- **Unity:** no Unity files changed, so no EditMode/PlayMode run was needed.

## Screenshots (iOS Simulator, iPhone 17 Pro)

In `screenshots/`. They are rendered as sheets over the real controller views, in the simulator.

| File | What |
|---|---|
| `01-pause-menu-solo-golf-handheld.png` | Solo pause menu: RESUME / LEAVE MATCH first, settings below |
| `02-leave-confirm-solo.png` | The one confirmation, in place |
| `03-pause-menu-guest-golf.png` | **Two-phone guest** (Local Play): "Everyone's game is paused. Anyone can resume." |
| `04-leave-confirm-guest-golf.png` | Guest Leave: "The others play on without you." |
| `05-leave-confirm-host-golf.png` | Host Leave: "You're the host: the game ends for everyone…" |
| `06-paused-by-on-host.png` | The other phone: **Paused by Player 2**, Resume for everyone, Leave match |
| `07-paused-by-online-note.png` | Online golf/bowling: a slim note, controls stay usable |
| `08-pause-menu-solo-tennis.png` | Tennis: the same two buttons, its options below |
| `09-handheld-golf-pause.png` | Handheld golf deck, bigger pause button (the black top is the game view; there is no Unity in a unit test) |
| `10-handheld-bowling-pause.png` | Handheld bowling deck pause |
| `11-bowling-tv-controller-pause.png` | Bowling with a TV: pause top right on every turn |
| `12-pause-menu-handheld-bowling.png` | Pause menu over the handheld bowling layout |

A shot of the menu after the TV drops was dropped: the sheet didn't capture in the test host. Its behaviour (Resume waits, Connect TV button) is unchanged from before, and the menu now opens when the TV drops.

## Two-phone device checklist for Adnan

Use two iPhones on this build, Local Play (nearby). Do it once with golf, once with bowling, and once with tennis (with a TV).

1. **Leave as the guest (the original bug).**
   - Start a 2-player game.
   - On the **guest** phone, tap the pause button (top right), then **Leave match**. The confirmation says what happens. Tap **Leave match**.
   - ✅ The guest phone goes back to the menu (no black screen).
   - ✅ Golf: the host plays on.
   - ✅ Bowling and tennis: the host reads "<name> left, so the game ended." and is back at the menu.
2. **Pause as the guest.**
   - ✅ The host phone shows **Paused by <guest>** with **Resume for everyone** and **Leave match**.
   - ✅ The game is frozen on both.
3. **Resume from the other phone.**
   - On the host, tap **Resume for everyone**.
   - ✅ The guest's pause menu closes by itself, and play goes on for both.
4. **Pause, then leave the app and come back.**
   - On the guest, pause, swipe home, then reopen the app.
   - ✅ The host still shows Paused by <guest> (it does not stall silently), and the guest's menu is still open.
5. **Leave as the host.**
   - On the host, pause, then Leave match. The line says the game ends for everyone.
   - ✅ The guest reads "<host> left, so the game ended." Both phones are back at the menu, no black screen.
6. **Bowling with a TV.**
   - ✅ The pause button stays top right while the other player (or the CPU) bowls.
7. **Tennis.**
   - ✅ Between points a single tap on pause opens the menu.
   - ✅ During a rally a tap shows "Hold to pause", and a hold pauses.
   - ✅ When the phone that owns the TV pauses, the TV shows "Paused by <name> · Anyone can resume from their phone". When the other phone pauses, the TV only freezes (see Open items), and the TV phone shows the Paused by card.
8. **Solo, any sport.** There is no Exit Game bar any more.
   - ✅ Pause → Leave match → one confirmation → menu.
9. **Golf handheld (no TV).**
   - ✅ The pause button on the deck is easy to hit, and the menu is the same one.

## Open items (not done here)

- **Unity text on the TV:** the bowling lanes never draw `PauseReason`, and versus tennis shows no "paused" text (only the CPU-takeover note). The phones now say it all. Putting it on the TV needs a Unity change plus an export, which is out of scope for this Swift-only change.
- **Golf, TV dropping mid-round:** the game doesn't fall back to handheld play; the menu offers Connect TV.
- **Online post-game "Rematch / Leave"** in `MatchFinishControls` is dead code: `finishedMatch` is never set online, and `HubMatchOverPanel` is what shows.
- **Not fixed:** tapping pause before the game has loaded still pauses Unity with no menu (bowling B8).
