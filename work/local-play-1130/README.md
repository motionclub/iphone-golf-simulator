# Local Play, solid (11-30, follow-up 12-01)

Adnan, 11-30 playtest: *"Local play keeps disconnecting the person who joined. Local play should be bullet proof, people should be able to easily play with ppl right next to them. Also have a choice between one phone local play and multi phone local play for other sports."*

Branch `claude/local-play-solid-1130-7cdcc0`, based on main `62e7e957b` (the App Store build plus analytics). Swift changes are in `GolfArcade/`. Unity has one new EditMode test and no game-code change. **Nothing was run on a phone.**

## What was checked first

Earlier local-play fixes recorded in memory, and whether main has them. Main is the 11-28 store build from `~/phone-build-mappolish`.

| Note | In main? |
|---|---|
| local-play-fixes-1127 (setForeground stops the browse only on background, Local Network grace, host leave reaches the guest) | yes |
| local-play-four-players-1126 (`players|N` filed under `menuLocalMode`) | yes |
| local-play-join-golf-bowling-1121 (`localPlayTick`, `startLocalPlay`, join banner) | yes |
| shared-tv-hold-1126 (`isSetupStep` takes `glow:*`, `displayName(of:)`) | yes |
| 11-26 casual run (relook, `beginLocalPlay` look-then-host) | yes |
| tennis-local-p3 (UDP poses, TCP fallback) | yes |
| party-join-fix-1026 (Game Center parties) | yes (it does not cover Nearby) |

None of those fixes dealt with a guest's link breaking outside a match, or with the host leaving the app. Those turned out to be the causes.

## Causes → fixes

The join → lobby → match → end path was mapped for tennis, golf and bowling on both Swift and Unity before anything was changed. Each cause below names the code that misbehaved.

| # | Cause (why the friend's phone was dropped) | When it hit | Fix |
|---|---|---|---|
| 1 | **The host's phone closed the game whenever it stopped being the active app.** `HubSession.wantsLocalPlay` needed `foreground` (and `phase == .live`, `wanted`). Opening Control Center (to AirPlay the TV), a notification, a call, Siri, auto-lock, or the menu rebooting on the TV made it nil. `localPlayTick` then ran `stopLocalPlay` → `leave("local play closed")`, and every guest got "X closed the game". | Golf/bowling LOCAL PLAY while the host is on the players/setup screen. This is routine: it happens every time the host connects the TV. | A phone already hosting keeps hosting while the app is inactive, in the background, or while the menu reboots. Only the menu leaving LOCAL PLAY (Back), or picking "One phone", closes the game. `HubSession.swift` `wantsLocalPlay`. |
| 2 | **Auto-lock.** The idle timer was off only during a match, so a host picking a course, or a friend waiting for TEE OFF, could lock. On the host that triggers #1; on the guest the socket dies. | Any lobby wait longer than the auto-lock time | `HubSession.keepAwakeInNearbyLobby`: a phone hosting with friends in, or waiting in a friend's game, stays awake. |
| 3 | **Outside a match, a guest never dialled back.** `LocalMultiplayerTransport.lost` re-dialled only when `holdForReconnect` was set, and the service set it only in `launch()`. Any break in the lobby (an AWDL stall, a lock, the old 5 s TCP keepalive) was final. | Lobby: the host picking a course, waiting for friends | A guest that has reached the lobby once always dials back: 90 s in the lobby (`nearbyRejoinSeconds`), the 180 s away limit in a match. It keeps the same id, so it gets the same seat. `rejoining` is visible to the service (new `RejoiningTransport` protocol). |
| 4 | **The guest made itself the "host" of an empty lobby.** On a lobby-phase break, `MultiplayerService.peersChanged` ran `handOver`, which was built for Game Center parties. Nearby is a star, so the guest's only peer was the host, and the guest elected itself ("The host left. You are the host now."). It then had no banner, no Leave button and no join offer until it found another menu path or the app restarted. | Lobby | Nearby guests never hand over. While the transport is re-dialling, the guest keeps its lobby, seat and match, and `reconnectingToHost` drives a "Reconnecting to X…" banner. Only when the transport gives up does `hostLost()` leave, with "Lost the connection to X's game". |
| 5 | **A break while loading or setting up ended the guest's match at once.** In `.loading` / `.calibrating`, `peersChanged` set `phase = .interrupted` and `stopRuntime` before the transport's re-dial could land. | Loading a round; tennis setup | Same as #4: wait while re-dialling. The host already reloads a returning phone. |
| 6 | **The host ended the match for everyone on a transport error.** A dial that never finished its hello (a phone walking off mid-join, or a guest's own re-dial over a flaky link) timed out after 10 s and called `lost`. On the host, `lost` went straight to `onError`, which mid-match calls `interrupt()` and ends the match for everyone. A failed listener did the same. | Any match with a flaky re-dial | The host lets a half-open dial go quietly. A failed listener is started again on the same port, with the same name and secret (`restartListener`), as is the datagram listener. `resumeLink()` re-checks the listener when the app comes back. |
| 7 | **Nobody could dial back after the host's listener died.** iOS can take a suspended app's listener away, and nothing listened again, so every guest re-dial failed until it timed out. | Host locked the phone or left the app | Same as #6. |
| 8 | **A rejoin met "full".** The host counted pending dials plus links against 3. A guest dialling back while the host still held its dead link was told "The lobby already has four people" and ended its match through the service's `onError`. | 4-player games | Room is now checked once the hello says who is dialling: a phone already in replaces its old link. A rejoining guest treats "full" as "try again". |
| 9 | **Stuck links were never noticed, and blips were cut too early.** TCP keepalive (2 s + 3 × 1 s) hung up during ordinary peer-to-peer Wi-Fi stalls, yet a link with unacknowledged data could hang for minutes. | Any time | **Heartbeat:** each side sends an empty frame every 0.5 s, but only to phones whose hello says they understand them (`hb`), so older builds are unaffected. A link silent for 6 s is stale: the guest hangs up and dials again, and the host lets it go and keeps the seat. App suspension is detected (the timer gap) and does not count as silence. Keepalive is relaxed to 3 s + 3 × 2 s for older peers. A peer 256 reliable packets behind gets a fresh link instead of an error that stopped sends to everyone. |
| 10 | **Packets written into a dead link were lost for good.** On reconnect nothing was re-sent. This affects bowling throws (Unity waits on `remoteBalls` for ever), golf `golfHoleReady` / `golfResultDone` (sent once), and shots. | Mid-match break | `MultiplayerService` keeps the last 128 reliable match packets it sent and replays them to a phone when its link comes back, on both host and guest. The receiver drops the ones it already had by sequence number. |
| 11 | **The host kept ghost seats.** A dropped guest stayed listed as disconnected for ever in the lobby, so START said "Waiting for X to reconnect". | Lobby | The host keeps the place for 105 s (`nearbyHostGraceSeconds`, longer than the guest dials), then frees it. The TV's setup heading shows "Sam (reconnecting)" meanwhile. |
| 12 | **A lone host's relook could close the game under a joining friend.** `relookTick` counted only listed participants, not phones whose hello was still on the way. | The 5–9 s window after hosting | `someoneIn` also counts `joiningPeers`. |
| 13 | **The second game waited for ever on the friend.** The guest auto-readied only while `quickSport` was set, and that was cleared at the first launch. After one game the next TEE OFF waited on an un-ready friend who had no Ready button. | Every rematch | A Nearby guest (not a party) re-readies itself in every lobby. |

## The choice: One phone or Everyone's phone (golf and bowling)

- The LOCAL PLAY setup screen on the TV now has a first row, **PLAY ON: One phone (pass it) | Everyone's phone**. It comes from Swift (`MenuSetup.phonesRow`); Unity draws two-choice rows by itself, so no Unity change or re-export was needed. The choice is remembered (`localPlay.everyonesPhone`) and defaults to Everyone's phone, which was the old behaviour.
- **One phone:** nothing is hosted (no banner on friends' phones, no Local Network prompt). START plays pass-the-phone as before. The heading reads "Local play · 3 players, one phone".
- **Everyone's phone:** this phone hosts while the setup is open. The heading lists who joined, or says "Local play · waiting for friends' phones". START with nobody in says how friends join and does not start: "On their phones: Play › Golf › Local play, then Join. Or pick One phone." It no longer quietly turns into a one-phone game.
- Tennis is unchanged (always one phone per player).
- The existing pass-the-phone and nearby-lobby code paths are untouched underneath. The choice only decides which one runs.

## 12-01 follow-up: never drop anyone, and pick who to invite

Adnan, 12-01: *"even if its laggy, it should not disconnect someone locally, never do that. it should work properly as well, i dont know why it just disconnects the person joining now, it shouldnt require same internet connection either it should just be anyone near u. also add something to where it shows you ppl near u to play locally and then u can choose who to invite, not just pop up a join on the other persons screen. local play, then show whos near"*

### Nobody is ever dropped by the game itself

- **A friend keeps their place for as long as it takes:**
  - The guest never gives up dialling (`nearbyRejoinSeconds` = ∞). It shows "Reconnecting to X…" with Leave.
  - The host never frees a dropped friend's place, in the lobby or mid-game. For nearby phones, `dropAfter` is ∞.
  - The guest never ends its game because the host is away (no away-limit interrupt).
  - Coming back to the app after any time away stays in the nearby game (`HubSession.returned` exempts it).
- **Meanwhile:** golf passes their turns, tennis has the CPU cover them, and bowling waits for them. The host's phone shows "Waiting for Sam to reconnect… Their place is kept."
- **The only ways out:** the player's own Leave, or the host's **Remove** in the people list. Remove only shows for a friend who is reconnecting.
- **Lag:** a laggy link now waits 10 s before re-dialling (was 6 s). A re-dial never costs the seat.

### "It shouldn't require the same internet"

It already doesn't, and the code confirms it. Every listener, browser and connection sets `includePeerToPeer`, so phones meet over peer-to-peer Wi-Fi (AWDL) with no shared network. Both phones need **Wi-Fi turned on**; they don't need to be connected to a network. Bluetooth alone isn't enough, and neither is a phone with Wi-Fi switched off.

The disconnects on the current App Store build are the 11-30 causes above, mainly #1 (the host leaving the app for a moment closed the game) and #3/#4. That build has none of these fixes.

One more weak spot: a *first* join over peer-to-peer Wi-Fi can take several tries for the radios to meet. It used to fail after one 10 s dial (and the banner after 15 s). It now dials again for 30 s (`nearbyFirstJoinSeconds`), and the join banner waits 35 s.

### People near you + invites (replaces the pop-up)

- Every phone with the app open (once Local Network has been asked) says it is here over Bonjour (`_motionnear._tcp`, peer-to-peer). This is `GolfArcade/Multiplayer/NearbyPresence.swift`. It advertises a name and a state: free, hosting a game, or playing.
- **LOCAL PLAY → Everyone's phone** hosts at once and shows **People near you** on the phone. Each phone near you gets one of:
  - **Invite**
  - **Join** (they are hosting their own game)
  - "Playing" (busy)
  - "In your game"
  - "Invited…", "Joining…" or "Can't play right now" (with Ask again)
- The tennis "two phones, one TV" game shows the same list.
- **Only the invited phone is asked:** "Adnan invites you · to play golf nearby", with **Join** and **No thanks**. Join dials the host's game directly by its Bonjour name. An invite nobody answers counts as no after 60 s. A phone in a game says no by itself.
- **Removed:** the unsolicited "Join X's game?" banner that every phone near a host saw, and LOCAL PLAY's look-then-auto-join of a friend's game (and its relook). Two friends who both open Local Play now see each other as "Hosting golf · Join".
- Tennis's own "two phones" pairing (look, then host) is unchanged.
- Info.plist `NSBonjourServices` gains `_motionnear._tcp`, which iOS requires before it lets the app browse it.
- Picture of the list: `proof/people-near-you.png` (SwiftUI render from the test).

### Joining makes a group, like a party (12-01, Rocket League style)

Adnan: *"when someone joins locally, they should join the party, not just be in the game, so when you leave the game they are still there"* and *"if the host leaves, everyone leaves and stays in the party, if a person leaves and they arent the host they can choose to leave the game only or leave the lobby as well."*

- **Leaving a game keeps the group.** Leave game, or the game ending, sends everyone back to the group lobby. It no longer breaks the group up (`MultiplayerService.leaveGame` treats `nearbyPhones` like a party).
- **The host leaves the game:** the game ends for everyone, and everyone stays in the group. The host's pause menu only has Leave game.
- **A friend leaves:** the pause menu offers **Leave game** (they wait in the group; the others play on if 2+ are still playing) or **Leave party** (they leave the group too).
- **Between games:**
  - The host's phone shows **"Your group · Sam · Lee · pick any game"** with **End**.
  - Friends see **"In Adnan's group · Adnan picks the game · you're ready"** with Leave.
  - Opening any Local Play (golf, bowling, or the tennis "two phones" game) plays the **same group**, with no new invites. The sport changes, friends re-ready by themselves, and anyone who left the last game gets a seat again.
- **Leaving Local Play** (Back) keeps the group. Only **End**, or the host starting a One-phone game, closes it.

## Files changed

- `GolfArcade/Multiplayer/LocalMultiplayerTransport.swift`: re-dial in every phase, heartbeat and stale detection, listener restart, host reads hello first, room checked by id, no host-side error escalation, stuck queue → fresh link, `resumeLink`.
- `GolfArcade/Multiplayer/MultiplayerModels.swift`: `RejoiningTransport` protocol; tuning `nearbyRejoinSeconds` 90, `nearbyHostGraceSeconds` 105, `linkHeartbeatSeconds` 0.5, `linkStaleSeconds` 6.
- `GolfArcade/Multiplayer/MultiplayerService.swift`: `reconnectingToHost`, `hostLost`, no Nearby hand-over, waiting while re-dialling in every phase, reliable-packet replay, lobby grace on the host, guest re-ready, `resumeLink` on foreground, rejoin window per phase.
- `GolfArcade/Unity/HubSession.swift`: host keeps hosting while away; keep-awake in a Nearby lobby; relook counts joining phones; "(reconnecting)" in the TV heading; One phone / Everyone's phone gating; `noFriendsJoinedYet`; `debugSetPhase`.
- `GolfArcade/Unity/MenuSetup.swift`: the PLAY ON row, headings, START branching.
- `GolfArcade/Unity/HubControllerView.swift`: the waiting banner says "Reconnecting to X… · your place is kept".
- `GolfArcade/Unity/SportsHome.swift` and `TennisPlayViews.swift`: the in-match `NearbyReconnectingBanner`.
- 12-01: `GolfArcade/Multiplayer/NearbyPresence.swift` (new: presence + invites).
- 12-01: `GolfArcade/Unity/SportsInfo.plist` (`_motionnear._tcp`).
- 12-01: `HubSession.swift` (people near, invites, join a hosting friend, Remove, no auto-join, away exemption).
- 12-01: `HubControllerView.swift` (`NearbyPeoplePanel`, invite card, `NearbyWaitingForFriendBanner`).
- 12-01: `MultiplayerService.swift` (`nearbyPhones`, never drop, `removeNearbyPlayer`).
- Tests: `GolfArcadeTests/LocalPlaySolidTests.swift` (new); `GolfArcadeTests/MultiplayerTests.swift` (the four-player title test now names one-phone mode); `Unity/Assets/Tests/EditMode/MultiplayerRulesTests.cs` (one new test).
- `GolfArcade.xcodeproj`: regenerated by xcodegen for the new test file (no other drift).

## Tests run

### Swift

iOS Simulator (a private `localplay-1130` iPhone 17 Pro; `xcodegen generate`, then `xcodebuild test -scheme GolfArcade CODE_SIGNING_ALLOWED=NO`).

**`LocalPlaySolidTests`: 22/22 pass** (12-01 run, with the never-drop, invite and people-list tests; `PermissionGateTests` 13/13; `MultiplayerTests` 129/131, the 2 being the pre-existing name failures below).

Simulated drops and rejoins over an in-memory Nearby "star" (`RejoiningTransport`):
- lobby blip keeps the seat
- host holds, then frees, a dropped place
- a blip while loading doesn't end the match
- reliable moves lost in the break are replayed once (both directions)
- a host gone for good sends the friend home with a reason
- the friend re-readies for the next game
- coming back to the app wakes the link

HubSession:
- hosting survives inactive, background and a menu reboot
- Back still closes the game
- relook doesn't fire while a friend is connecting
- One phone / Everyone's phone row, headings, and hosting gating

Real `LocalMultiplayerTransport` over loopback sockets:
- the guest dials back after a break in the lobby
- a silent link is noticed by heartbeat and the guest comes back
- a failed listener listens again on the same port and secret
- a half-open dial is never an error on the host

**Related suites, run in the same batch (231 tests).** Every failure outside the new suite is in code this branch doesn't touch:

| Suite | Result |
|---|---|
| `PartyJoinHarnessTests` | 7/7 pass |
| `PermissionGateTests` | 13/13 pass |
| `HubPartyTests` | 20/20 pass |
| `MultiplayerTests` | 129/131 |
| `HubSessionTests` | 13/14 |
| `MenuBetaTests` | 4/8 |
| `MenuFlowRegressionTests` | 21/22 |

The failures:
- `MultiplayerTests` two-phone tests: names come from the simulator's player profile ("Player 1" instead of "Adnan").
- `HubSessionTests.testVenueLoadingSnapshots`: a timing threshold (0.93 vs < 0.9).
- `MenuBetaTests`: stale route lists (`partyCastGolf` / `partyCastBowling` are missing from the expectations) and the Calibration row.
- `MenuFlowRegressionTests.testTennisNeedsAnExternalScreenButGolfDoesNot`.

**Baseline:** all 6 of those failing tests also fail on untouched main (`62e7e957b`, a detached checkout run on the same simulator), the same way. They are pre-existing, not caused by this branch.

### Unity

EditMode, Unity 6000.3.24f1, batchmode through `work/delegation-2026-10-17/heavy.sh`, in a copy-on-write clone of the store-build Unity project (`~/localplay-1130-Unity`; its scripts are identical to this branch's). Suites run: `MultiplayerRulesTests`, `NetworkTimingTests`, `NetworkViewTests`, `VersusWireTests`, `NativeBridgeTests`.

**90/92 pass**, including the new `GolfALinkBlipShorterThanTheAwayPassKeepsTheTurnAndAReplayedSwingAppliesOnce`. The 2 failures are pre-existing:
- `FourGolfersCanFinishAllHolesAndReceiveMatchingTotals` already failed on the base (11-21 note).
- `TheOneTVFixtureWrittenBySwiftParsesAndIsValid` reads a fixture by a path relative to the repo, which a clone outside the repo doesn't have.

The first attempt was stopped by heavy.sh's emergency brake; it was re-run once the machine was quiet.

## Not done / follow-ups

- **Device run:** none. Adnan runs the checklist below himself.
- **Unity bowling** still has no "away" message on the guest and no resync for a phone that *reloads* mid-game (a dropped-and-reloaded bowler plays on from frame 1 on its own phone). A link blip no longer reloads anything, and lost throws are now replayed, so this only matters after an app restart.
- **A golfer away longer than the 180 s limit** is out for the rest of that round (`dnf`). This is by design (AwayPolicy), not changed.
- **After a match, the host tapping Back to the Plaza still ends the Nearby lobby.** Friends are invited again from People near you for the next game. Keeping the group across games ("rematch with the same phones") is a separate improvement.
- The phone-only fallback screen (`IslandScreens` `.localPlayers`, used without the Unity menu) has no phone-choice row.
- Unity Players-screen copy ("Take your turn, then hand the phone on…") could mention friends' phones. That is a Unity text edit and needs an export.

## Two-phone checklist (for Adnan)

Use two iPhones with this build, Wi-Fi on (no shared network needed) and Bluetooth on. Phone A hosts, phone B joins. Do golf first, then repeat steps 2–8 with bowling.

1. **Choice.** A: Play › Golf › Local play › pick 2 players. The setup shows **PLAY ON: One phone (pass it) | Everyone's phone**. Pick *One phone*: no People near you list, B is never asked, and TEE OFF starts pass-the-phone on A. Leave that game.
2. **People near you.** B: just have the app open on any menu, with Wi-Fi on. **Try it with both phones off any Wi-Fi network** (Wi-Fi on, not joined; or one phone on cellular with Wi-Fi on). A: Local play again › *Everyone's phone*. A's phone shows **People near you** with B's name and **Invite**. B sees nothing yet.
3. **Invite.** A taps Invite next to B. B shows "A invites you · to play golf nearby" › **Join**. A's list shows B as "In your game", and the TV heading lists both names. Also try **No thanks** once: A shows "Can't play right now" with Ask again.
4. **Both opened Local play.** B also opens Golf › Local play › Everyone's phone. Each phone lists the other as "Hosting golf · Join"; tap Join on one of them.
5. **Host leaves the app for a moment (the main bug).** On A, open Control Center and AirPlay to the TV (or pull down notifications), wait 10 s, come back. **B must still be in the game.**
6. **Locks.** Lock A for 30 s, then lock B for 2 minutes. Each comes back still in the game. B may show "Reconnecting to A…", and A's list may show "B · Reconnecting… their place is kept" with Remove. It clears by itself.
7. **Walk away / Wi-Fi off.** Turn B's Wi-Fi off for a minute and back on. B shows "Reconnecting to A…" for that whole minute (it never gives up) and gets back in its seat.
8. **Mid-round.** TEE OFF. During B's turn, lock B for 5 s and unlock: still B's turn, with no extra stroke. During A's turn, turn B's Wi-Fi off for 2 minutes: A shows "Waiting for B to reconnect…", and B's turns pass meanwhile. B comes back and plays on in the same seat, with every shot that happened meanwhile shown.
9. **Second game.** Finish the round. A invites B again from the list (or B joins from it), and A's next TEE OFF starts at once.
10. **Remove.** In a lobby, force-quit B. A's list shows B reconnecting, and B is **never** taken out by itself. A taps Remove to free the place.
11. **Bowling.** Repeat 2–3 and 8 with bowling. While B is away, the game waits for B's ball.
12. **Tennis (two phones, one TV).** Start nearby tennis: A's list shows B › Invite › B joins. Lock B for 5 s mid-point: the CPU covers B, then B plays on.

If anything fails, please send `SportsDiagnostics.log` from both phones (Voice & chat settings › Send diagnostics). New lines to look for are `nearby: …` (link broke / dialling again / back in / listener …) and `multiplayer: … reconnecting`.
