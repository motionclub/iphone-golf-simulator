# Friend invites, all through Game Center (2026-11-30)

Adnan's playtest note: *"Inviting friends mechanisms are horrible. Should be 1 click invite friends via text, one click add friends,
added friends on Game Center need to pop up, text an invite actually needs to have an auto filled message that auto invites them to the
game by them just clicking it. Need to prompt allow game center earlier, when someone clicks invites friends they need to be prompted to
allow Game Center immediately."*

Then, on the link domain question: *"its all through game center, why do we need a site or repo"*. So this pass is **Game Center only**:
there is no web page, no apple-app-site-association file, no new repo and no custom URL scheme.

Branch: `claude/invites-1tap-1130-bf2f67`. Swift only, so no Unity re-export is needed.

## Before → after

| | Before (main, 11-28 store build) | After |
|---|---|---|
| **Invite friends by text** | Menu → Friends sheet → "Text an invite". That needed iCloud and made a CloudKit code. The message said *"…open Friends and enter code ABC-234"*, with no link and no App Store link (ClubAppStoreURL was empty). The friend had to install the game, open Friends and type the code. That's 4+ taps for the host, and typing for the friend. | **One tap**: **Invite** on the leader's phone remote, or **Invite friends** at the top of the Friends sheet. It opens **Game Center's own invite screen**, where the host picks Game Center friends, contacts or any phone number. Game Center sends the invite through Messages with our words: *"Ann wants to play MotionSports with you! Tap to join the party."* |
| **Friend taps the invite** | (codes only) | Game Center → the game opens → `player(_:didAccept:)` → `GKMatchmaker.match(for:)` → the host's party. There are no screens in between. During a match or a load, the join is held and happens by itself in the Plaza. This path already existed; it now has a host side that sends these invites. |
| **Add friend** | Friends sheet → "Add a friend" row near the bottom (or the big button when the list was empty). | **One tap**: **Add friend** at the top of the Friends sheet opens Apple's friend request sheet. |
| **Game Center friends** | Shown only after a "Show my friends" button. The list was read once when the sheet opened. | The friends-list question is asked **as soon as the Friends sheet opens**. While the sheet is open, the list is read again every 8 s. A friend who appears (they accepted your request, or got the game) **pops up**: *"Dee is now your friend! Tap Invite to play."* plus a haptic. Every friend row keeps its one-tap **Invite**, which is the existing stored Game Center invite: 15 minutes, and the host keeps playing. |
| **Game Center sign-in** | Not asked by Friends / Invite / Add friend. The sheet opened signed out, with disabled buttons and a small "Sign in". | **Every** friends or invite button asks for Game Center sign-in **first** and does nothing else until it is done: the menu's Friends / + INVITE / Play with Friends, the leader's Invite, Invite friends, Add friend, a friend row's Invite, and party chat's "invite" button. Closing the sign-in opens nothing. |

## In a game: nothing in the way (12-01)

Adnan: *"make sure theres no button preventing ppl from inviting/joining friends in game, it should just immediately work"*.

| | Before | After |
|---|---|---|
| **Join during a game** | The banner was hidden for the whole match. A Join (a notification or a Game Center invite tapped in Messages) waited until the player was back in the Plaza by themselves. A Club Hub invite said *"Return to the Plaza to join your friend."* and did nothing. | The banner shows over the game (still no buzz, and no TV toast). **Join** leaves the game at once, exactly like the pause menu's Leave game, says *"Leaving this game to join Ann…"*, and the join finishes in the Plaza with no second tap. The same happens for Apple's Messages invite tapped mid-game. A rejoin nobody tapped never ends a game. Banners still wait out a load or the arrival fly-in (a few seconds). |
| **Invite during a game** | Invite friends and a friend row's Invite said *"Return to the Plaza before inviting…"*. The pause menu had no invite. | Both work mid-game. The pause menu (Party settings, which this branch owns, not ClubScreens) has **Invite friends** at the top. A friend who comes in during a party's game is added to it (the leader's lobby already sends the running match to a late joiner). A friend invited during a solo game is in your party when it ends. |
| **Friend row Invite signed out** | Greyed out, so the tap could not even ask for sign-in. | Always tappable: it asks for Game Center sign-in, then invites. |

Still blocked, on purpose:
- **Only the party leader invites more people into a party.** A guest's invite would bring a player that the leader's phone has not let in, and Game Center would connect them to nobody. A guest sees *"The party host can invite more friends."*. Making guests' invites work means the leader admitting them, and it needs a two-phone test first. This is a possible follow-up.
- **Inviting from an online quick match** (strangers) still says *"Leave quick match before inviting friends."*. That match isn't a party.

## What Game Center can and can't do (checked against the iOS SDK headers in this Xcode)

- **Our wording: yes.** `GKMatchRequest.inviteMessage` is set to our text. The header says it *"may be modified if using
  GKMatchmakerViewController"*: the player can edit it on Apple's screen. It also returns nil for an underage or restricted player.
  How Messages displays it on iOS 26 is Apple's choice and can only be seen on a device (checklist step 3).
- **Inviting people who aren't Game Center friends: yes, through Apple's screen.** Apple's guide says the screen lets the player
  invite *"nearby or recent players, friends, contacts, Game Center or Message groups, and anyone with a phone number or email
  address."* Not verified on a device yet (step 4).
- **A friend without the game:** Apple's invite goes to Messages, so what a non-installed phone sees (App Store or nothing) is Apple's
  behaviour. **Not verified**, and we can't change it. That is the price of "no site": we have no page to send them to the App Store.
- **One tap to join: yes, on the friend's side.** The tap goes Game Center → game → party, as above.
- **The host must keep Apple's invite screen open until a friend connects.** This is how `GKMatchmakerViewController` works: the
  screen holds the match it is making, and closing it withdraws the invite. Once the first friend is in, the screen closes and that
  match becomes the party. **This can't be changed in Game Center.** A friend row's **Invite** (our stored turn-based invite) doesn't
  have this limit: it lasts 15 minutes and the host can keep playing. Use that one for Game Center friends.
- **Online / in-game state of friends:** GameKit has no presence API. The Friends list shows Online/Offline only through the app's own
  CloudKit presence, which already ships when the player is signed in to iCloud. Without iCloud the list says "Your friends" with no
  status.
- **Who shows up in the list:** Apple's `loadFriends` lists only *mutual* Game Center friends who have this game and allowed the friends
  list. A friend request still pending, or a friend who hasn't opened MotionSports, won't show. This is Apple's rule.
- **Cold launch from an invite:** GameKit delivers the accepted invite after the game signs in to Game Center. That happens by itself at
  launch for a player already signed in on the phone. **Not verified on a device** (step 6).

Built and then removed when Adnan chose Game Center only: an https party link on
`motionclub.github.io/iphone-golf-simulator/join/` with an AASA file and a web fallback page. Nothing from that route is in this
branch.

## Removed

- The `motionclub://` URL scheme (`CFBundleURLTypes` in SportsInfo.plist) and its `.onOpenURL` / `ClubHub.open(url:)` handler. Game
  Center's invites don't use it. Typing a CloudKit code in "Got a code?" still works.
- The CloudKit "Text an invite" row, which sent a code with no link. Apple's invite screen replaces it.

## Files changed

| File | Change |
|---|---|
| `GolfArcade/Multiplayer/GameCenterTransport.swift` | `presentInviteScreen(on:message:)`: Apple's `GKMatchmakerViewController`, invite-only, `inviteMessage` set, `canStartWithMinimumPlayers`, the host's own party group. A party with friends connected invites into its own live match (`addPlayers(to:)`). Its found match becomes the host's party (`invitedMatch`: invitees let in, then the normal attach/adopt). The party link waits while the screen is up. Cancel and fail are handled. `debugInvitedMatch` is added for tests. |
| `GolfArcade/Multiplayer/MultiplayerService.swift` | `presentGameCenterInvites(message:)`: the same leader/quick-match rules as a friend row's invite, then the screen on the top view controller. |
| `GolfArcade/Social/ClubHub.swift` | `requireGameCenter` seam (PermissionGate). `openFriends()`, `inviteFriends()`, `addFriend()` and a friend row's `invite` all sign in first. `inviteMessage(from:)`. `showFriendsNow()` asks for the friends list at once. New friends are announced. `open(url:)` is removed. |
| `GolfArcade/Social/ClubHubLive.swift` | Wires `nativeInviteScreen` to the service. |
| `GolfArcade/Social/ClubHubView.swift` | Big **Invite friends** / **Add friend** buttons at the top. Friends-list question on open, refresh every 8 s while open. The old Text-an-invite row and `MessageComposer` are removed. |
| `GolfArcade/Unity/MenuControllerView.swift` | Leader's phone remote: **Invite** next to Back (one tap to Apple's invite screen). |
| `GolfArcade/Unity/HubSession.swift`, `GolfArcade/Party/PartyChatView.swift` | Friends buttons go through `openFriends()` (sign-in first). |
| `GolfArcade/Unity/SportsHome.swift`, `GolfArcade/Unity/SportsInfo.plist` | URL scheme and handler removed. |
| 12-01: `ClubHub.swift`, `ClubHubLive.swift`, `GameCenterTransport.swift`, `MultiplayerService.swift`, `ClubHubView.swift`, `Party/PartySettingsView.swift` | In-game: `leaveGame` seam (the pause menu's Leave game), `leaveGameToJoin`, banners over games, `onJoinHeld` for Apple's invite, no Plaza guards on inviting, Invite friends in the pause menu, the friend row's Invite is never greyed out. |
| `GolfArcadeTests/FriendInvitesTests.swift` (new), `GolfArcadeTests/PartyJoinHarnessTests.swift` | Tests below. Both pbxproj files list the new test file. |

## Tests (iOS Simulator, iPhone 18 Pro / iOS 27 and iPhone 17 Pro / iOS 26.5)

- `FriendInvitesTests`:
  - our invite words;
  - every friends/invite button waits for Game Center sign-in, and closing the sign-in opens nothing;
  - errors are said in words;
  - the friends list is asked for at once, and a new friend pops up once.
- `PartyJoinHarnessTests.testGameCenterInviteScreenMatchIsTheHostsParty`: the match from Apple's invite screen and the friend's
  accepted invite end in ONE party, led by the inviter, with both lobbies listing both. It uses the real MultiplayerService +
  GameCenterTransport on both phones over the in-memory match.
- `PartyJoinHarnessTests.testInviteScreenNeedsGameCenter`: signed out, the screen never shows.
- Full unit suite: see "Results" below.

**What the simulator cannot show:** Game Center sign-in fails in these simulators (GKErrorDomain 3, "error communicating with the
server", in the test logs). So Apple's invite screen, Messages and the accept tap can only be checked on two phones (below). The Friends
sheet renders are in `proof/` (written by `ClubHubTests.testInviteScreensReadPlainly` with `TEST_RUNNER_MENU_SNAP_DIR`).

## What Adnan needs to set up

Nothing new. Game Center (the entitlement and the App Store Connect capability) and the friends-list text
(`NSGKFriendListUsageDescription`) are already in the store build. No domain, site, AASA, associated domains, new repo or App Store
Connect change.

## Two-phone checklist (Adnan runs this himself; both phones on this build)

1. Phone A: open the game. Tap **+ INVITE** (or Friends) on the menu. → If A isn't signed in to Game Center, Apple's sign-in comes up
   **right away**. After sign-in the Friends sheet opens, and the "allow friends list" question comes up by itself the first time.
2. Phone A, Friends sheet: tap **Add friend** → Apple's friend request sheet, in one tap. Send B a request. On B, accept it in Game
   Center. → Within ~8 s A's open Friends list shows B and says *"B is now your friend! Tap Invite to play."* (B needs to have opened
   MotionSports once and allowed the friends list.)
3. Phone A: tap **Invite friends** (or **Invite** on the phone remote with a TV). → Game Center's invite screen opens. Check that the
   message reads *"<A> wants to play MotionSports with you! Tap to join the party."*, or note what Apple shows instead.
4. On Apple's screen, pick B **by phone number / contact** (not only as a Game Center friend). Send. **Keep A's screen open.**
5. Phone B (game in the background): tap the invite in Messages. → Game Center → MotionSports opens → B is in A's party with no other
   taps. A's invite screen closes by itself, and both line-ups show both players.
6. Repeat 4–5 with B's game **force-quit** (cold launch). Note whether B lands in the party.
7. Repeat 4–5 with B **in a match**. → B's game ends at once ("Leaving this game to join A…"), then B is in A's party with no other tap.
7b. B in a match gets a friend-row invite from A. → The banner shows over B's game. Tap **Join**, and B's game ends and B joins A.
7c. A, in a game (solo, or a party game as leader): pause → **Invite friends** → invite C. → C joins (into the running party game, or
    the party once A's solo game ends).
8. With A and B in a party, A invites C the same way. → C joins the same party, and B stays connected.
9. On A, close Apple's invite screen before anyone accepts. → No error, and A's party is unchanged.
10. Friend-row invite still works: A taps **Invite** on B's row in Friends, and B gets our banner/notification → Join. A can keep
    playing meanwhile.
11. Send `Documents/SportsDiagnostics.log` from both phones if anything fails. Lines start with `invite screen:` and `party link:`.

## Results

iOS Simulator (iPhone 18 Pro, iOS 27), with the in-game changes, 12-01:

- **Pass:** FriendInvitesTests, ClubHubTests (with the new mid-game join tests), PartyJoinHarnessTests (with the invite-screen party
  test and "Invite friends is not blocked in a game"), HubPartyTests, PermissionGateTests, OnboardingTests, and the rest of HubSession
  and Multiplayer.
- **Fail here and on unchanged main (62e7e957b, run in a separate checkout):** DressedHeroSnapshotTests (kit manifest),
  HubRouteTests.testEveryOldMenuDestinationIsReachable, MenuBetaTests calibration/play routes,
  MenuFlowRegressionTests.testTennisNeedsAnExternalScreenButGolfDoesNot, HubSessionTests.testVenueLoadingSnapshots (timing 0.93 vs
  0.9), and MultiplayerTests' two one-TV screen-move tests. These are expectations from before the store build, not invites.
- **Also failing, in files this branch doesn't touch:** Locker/LockerMirror/MatchHeroLocker, TennisMenuSnapshot, TennisCampaign
  (the same "map" vs "connect" route as MenuFlowRegression), MotionClubReview. Not checked against main one by one.
- **FriendsLobbyProofTests.testTheInviteBannerShowsAboveASheet** fails only inside the big batch run. Run alone on this branch it passes
  (the banner shows and takes its taps), so another test is leaving state behind.
- PartyVoiceEngineTests hung on the microphone permission prompt in the full run (no output for 7 minutes), so that run was stopped there.
- Apple's invite screen, Messages and the accept tap can't run in the simulator (Game Center sign-in fails, GKErrorDomain 3). They need
  the two-phone checklist above.
