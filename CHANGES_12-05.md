# Changes, 12-05

## Online tennis doubles queue (uncommitted, main folder)

Adnan: "can ppl play online doubles by themselves? either quick play (if no one is searching bot fills) or they join a lobby with their friend and queue … make sure online prioritizes finding real ppl before auto filling."

Before this, online tennis quick play was 1 v 1 only (exactly 2, no CPU fill, searched until found), and party quick play refused tennis. Online doubles existed only inside a friends' party (Format: Doubles).

### What players get

| Entry (PLAY › Phone to screen › Tennis) | Alone | With a party |
|---|---|---|
| Quick Play Online | singles 1 v 1, unchanged | locked: "Singles online is 1 v 1: queue together in Quick Play Doubles" |
| **Quick Play Doubles** (new) | 2 v 2 search, CPU partners fill | the party as one team vs players found (party of 2–3; a party of 4 is told to use Play vs Friends) |

**Real people first (both paths):**
- The search looks for people for 45 s (`MultiplayerService.quickDoublesSearchSeconds`): your time zone band for 10 s, then your country. Golf uses 20 s.
- Once anyone is found, the match stays open for more until the 45 s are up, and always for at least 15 s more (`quickDoublesGatherSeconds`).
- Four people start at once.
- Only when the window closes do CPU partners take the empty spots. Unity's existing doubles plays them: a team of one swings for its CPU partner, and a missing fourth is a CPU partner. There are no lobby bots in tennis.

**Who plays with whom:**
- **Solo, 2 found:** each player plus a CPU partner, on opposite sides.
- **Solo, 3 found:** two vs one plus a CPU partner.
- **Solo, 4 found:** two a side.
- **Solo, nobody found:** offline exhibition doubles on this phone, you and a CPU partner vs two CPUs (`HubSession.playDoublesWithCPUs`), with a toast.
- **Party of 2 + strangers:** the friends are on one side (seats 0 and 2); 1 stranger plays with a CPU partner, 2 strangers make a full 2 v 2.
- **Party of 2, nobody found:** the friends play *each other*, a CPU partner each, and both phones get a notice. **Not built:** friends on the same side vs an all-CPU team online. Unity's online doubles needs a phone on each side (TennisGame.Teams: the far team is always remote-driven). That needs one phone to run the CPU team for both, which is netcode work plus a 2-device test.
- **Party of 3, nobody found:** two vs one plus a CPU partner.

**Limitation:** two parties of 2 can't be paired with each other. Game Center can only add solo searchers into an existing party match, not merge two matches.

### How (Swift only, no Unity change)

- `QuickRegion.group(…, doubles:)`: the doubles queue is separate (`…|tennis-2v2|…`). The singles group numbers are unchanged, and a test pins them, so earlier builds still pair for singles. `QuickSearchPlan.make(…, doubles:)`.
- `GameCenterTransport`: `quickMatch(doubles:)` asks for 2…4 with a flexible window; `findMore(limit:)` for the gathering; `partyFindMore(doubles:)` uses the doubles queue, up to 4.
- `MultiplayerService.quickMatch(_:doubles:)`:
  - `quickDoubles`; the lobby turns doubles on at creation, and seats are filled in arrival order (team = seat % 2).
  - Gathering is capped at the table size (4).
  - Doubles carries through a turned-down connection and through the opponent-left re-search.
  - The countdown lives in `quickSearchSecondsLeft`.
- `MultiplayerLobby.seatTeams(_:collapse:)`: the party on seats 0/2, the others on 1/3. During the search the party holds its side, so a stranger gets seat 1.
- `partyQuickMatch(.tennis)`:
  - Checks every phone has a TV before searching.
  - Its deadline moves on when the first stranger arrives.
  - Returns the fallback line.
- `startPartyGame` keeps the team seating (`partyQueueTeam`).
- UI:
  - PlayFlow: new `mode-quick-doubles` / `.quickDoubles`. Rows are compacted when six entries show, so the TV layout still fits 1080.
  - The online bench panel shows "N of 4 players" plus a live countdown.
  - The party panel headline changes while searching.

### Checks

- New tests in `GolfArcadeTests/MultiplayerTests.swift` (MARK "12-05 tennis doubles quick play") and updated `PlayFlowTests`. Results are under "Test run" below.
- **Not run:** on-device Game Center matchmaking (needs 2–4 signed-in phones with TVs), Unity export, and the CPU-doubles fallback in the running game.

### Test run (12-05)

The main folder doesn't build right now. Another session's in-progress `NearbyPlayScreen.swift` is referenced from `PlayFlow.swift` but isn't in the Xcode project, and it doesn't compile yet: missing `SportsRuntime.startScreenCast`, plus Sendable errors.

So the tests ran on a private copy (scratchpad: `xcodegen` + a stub for that one screen) on the iPhone 17 simulator, covering MultiplayerTests, PartyBotsLobbyTests, PlayFlowTests and HubPartyTests: 207 tests.

- **Passed:** all 4 new doubles tests; `testTennisPartyQuickPlaySaysItIsOneVOne`; the tennis line of `testModesFitTheWayYouPlay` (no failure at its tennis assertion); the existing doubles tests.
- **Failed, not from this change (14):**
  - **PlayFlowTests (10):** the other session's PLAY-flow rewrite ("Choose your screen" step, sport order, cast entry).
  - **HubPartyTests (1):** expects 6 games; online tennis has been forced to best-of-3 since 12-04.
  - **MultiplayerTests (3):** one fixture lives in `proof/`, which wasn't copied; two screen-moving tests show a "Player 1" vs "Adnan" name mismatch in code this change doesn't touch.
  - No baseline run without this change was made to confirm these.

## Friends vs a CPU team, online doubles (uncommitted, main folder)

Adnan: "Yes, build it". This is the missing case above: a party of two queues for doubles, nobody turns up, and the two friends now play **side by side against two CPU players**. Before, they were split up to play each other.

### How it works

Online doubles needs a phone on each side. Every phone simulates only the heroes it plays and draws the rest from the other phones' messages (TennisGame.Teams). If both friends' phones ran their own CPU, they would play two different matches. So **the phone in seat 0 plays the CPU team** for everyone:
- It runs single player's rival AI for the far team: serve, read, decision, strike.
- It speaks for that team as a third phone in **seat 1** would, a phone playing both far heroes:
  - pose at 30 Hz, with the partner's spot (`w2`)
  - each swing and the toss
  - each shot, with the pick of which friend takes it (`tk`, `sw`)
  - a ready carrying the same score for every point
- The friend's phone already plays that case (three phones, seat 1 playing both rivals), so on that side nothing new runs. Its config just counts seat 1 as a phone.

**Calls:**
- Seat 0 calls every ball going to the CPU team. Those calls reach the friend as their teammate's calls.
- A ball coming to the friend's hero is called on the friend's phone, as always.

**If seat 0 drops:** the friend's phone sees seats 0 and 1 go quiet together and plays on against its own CPU (the existing SeatGone → TakeOverRival path).

**Look:** the CPU lead comes from the match seed (Milo, Suki, Lina, Bruno or Rosa), so both phones show the same rival. The partner is Tama.

### Code

- **Unity:**
  - `Unity/Assets/Scripts/Tennis/TennisGame.CpuTeam.cs` (new).
  - Hooks:
    - `ReadSeats` calls `CpuTeamReadSeats`.
    - `ConfigureVersus` builds the CPU rival with `RebuildCpuRival`.
    - `VersusSend` sends the seat-1 ready alongside seat 0's.
    - `VersusFrameEnd` runs `CpuTeamFrameEnd`.
    - `VersusJudges` adds `CpuTeamJudges`.
    - `RemoteRival` is false on the CPU-team phone.
    - `DoublesStampPick` sends a pick already made this shot.
    - The stall watch is reset while the ball is with the CPU team.
    - `TennisGame.cs`: `CpuTeamStruck()` after the CPU's rally shot and after its serve.
  - `NetworkConfiguration.cpuTeam`. `TeamsValid` allows seats 0 and 2 with no far person when `cpuTeam` is set, and refuses a person on the CPU's side.
- **Swift:**
  - `MultiplayerParticipant.doublesCpuOK` (this build can play it).
  - `MultiplayerLobby.cpuTeam` and `playsCpuTeam`: two friends on seats 0 and 2, both on this build, each with a TV.
  - `seatTeams` keeps the pair together with `cpuTeam` when nobody else is in. A friend on an older build still collapses to playing each other.
  - `canStart` and `startReason` refuse two people on one side that cannot play the CPU team, with a reason.
  - `MultiplayerMatchConfiguration.cpuTeam` is sent to Unity.
  - The fallback line: "you two team up against a CPU team".
  - The party format note.
  - Doubles results name the winning team ("You won!" for both friends, "The CPU team won").
- **Harness:** `VersusPeerCapture` `MP_CPU_TEAM=1` (seats 0 and 2 only, the config's `cpuTeam`). `MP_REAL=-1` runs with ghost phones only. The summary adds `cpuTeam*` counts. A seat-index lookup that assumed seats 0..n in order is fixed in the harness and the ghost.

### Test run (12-05, friends vs a CPU team)

- **Two-phone proof (Unity PlayMode, `VersusPeerCapture` with `MP_CPU_TEAM=1 MP_REAL=-1`): PASS.** Seat 0 was the real editor playing the CPU team, and a ghost phone played the friend in seat 2. Output is in `work/cpu-team-1205/`.
  - Both phones finished the game 1–0 with the same final score checksum.
  - 5 points, with 0 score mismatches, resyncs, stalls or exceptions.
  - Seat 0 sent 1,714 messages for the CPU team: 15 CPU shots and 5 readies.
  - The friend's phone returned all 4 CPU shots picked for it (none missed). Seat 0 took the friend's 4 shots.
  - Calls were split: seat 0 made 3, the friend's phone 2.
  - The friend's phone was briefly marked away once. That came from an 8 s editor freeze while the Mac was swapping heavily (worst frame 8.1 s), not from the netcode. The handback worked and play stayed in step.
- **Unity EditMode** (NetworkViewTests, MultiplayerRulesTests, VersusWire, TennisDoubles): 101 of 102 pass, including both new CPU-team tests. The 1 failure is `FourGolfersCanFinishAllHolesAndReceiveMatchingTotals`, from another session's uncommitted `NetworkGolfRound.cs`.
- **Swift** (iPhone 17 simulator):
  - MultiplayerTests, PartyBotsLobbyTests, HubPartyTests and PlayFlowTests: 209 tests, 4 failures. All 4 are outside this change:
    - HubParty expects 6 games (online tennis has been best-of-3 since 12-04).
    - Another session reworded quick play's "connect a screen" error.
    - Two "Player 1" vs "Adnan" screen-moving tests.
  - PartyBotsLobbyTests 15/15, including the new `testPartyOfTwoWithNobodyFoundTeamsUpAgainstACpuTeam`. This was rerun with the final code on a private xcodegen copy, because the main folder's Xcode project is currently missing another session's new `GolfArcade/Progress/ProgressionMenu.swift`.
- **Not run:**
  - two real Unity editors as the two phones (not enough memory with the other sessions' Unity/Blender jobs)
  - on-device Game Center with two signed-in phones and TVs
  - a Unity export to the phone build
