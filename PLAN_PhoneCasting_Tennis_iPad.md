# PLAN — Phone casting for tennis, and iPads as screens

**Asked for (Adnan, 2026-12-05):** "for phone to phone casting, add the ability to play tennis (requiring two devices to play online or vs computer, 3 to play local)", then "also make sure ppl can cast to ipads as well".
**This replaces the 11-20 rule** in `PLAN_PhoneCasting_GolfBowling.md` that left tennis out ("tennis can only be played on bigger screens").
**Status:** plan only. Nothing is built yet.

## 1. What the player gets

| Mode | Devices | Who does what |
|---|---|---|
| **vs computer** (Exhibition, tournaments, doubles with a CPU partner, lessons) | **2** | your phone (the controller you swing) + a screen phone or iPad |
| **Online** (quick play, friends, online doubles) | **2 each** | you + your screen. The friend far away uses a TV or their own screen device. |
| **Local** (friends in the room) | **3** | host phone + screen + the friend's phone (each extra friend in doubles adds one phone) |

The rule behind every row is the same: **a tennis player swings their phone, so that phone can't also be the picture.** In every place the game asks "does this player have a TV?", a paired screen device now counts as one.

```
 SCREEN (phone or iPad, landscape, propped up)        CONTROLLER (in hand)
 ┌──────────────────────────────────────┐   local    ┌──────────────┐
 │ the court, TV HUD, all the sound     │ ◀───────── │ swing, serve │──── Game Center ──▶ friend far away (online)
 │ draws what the controller's game is  │ watch feed │ haptics      │──── nearby link ──▶ friend's phone in the room (local)
 └──────────────────────────────────────┘            └──────────────┘
```

## 2. The design: the screen is a wireless TV for one phone

Golf and bowling casting make the screen phone the **host** of the match. Tennis can't do the same, for three reasons:

1. **Timing is graded on the phone you swing.** In Versus (`TennisGame.Versus.cs`), each phone simulates its own player and judges swings with no network delay. That has to stay true: the controller keeps running the real match, hidden, exactly as it does today with a TV.
2. **Online, the second device is often signed in to the same Apple ID** (a family iPad, an old phone). Game Center can't put one player into a match twice, so the screen can't join the Game Center match itself.
3. **vs computer has no lobby at all.** The CPU lives in the single-player game on the controller.

So the tennis screen is a **companion of one controller**:
- It pairs over its own local link: peer-to-peer Wi-Fi when the devices are side by side, or the room's Wi-Fi. That link uses no mobile data, even when the match itself is online.
- It draws whatever that controller's game would have sent to a TV.
- The controller sends a small **watch feed**: every player's pose at 30 Hz, plus events stamped with a shared clock (swing, toss, hit with its exact launch, bounce, call, score, presentation cues). The screen runs its own copy of the court and plays the feed back with the same mirror code Versus already uses for a rival.
- **Ball flights are rebuilt from their launch**, so the ball is where it should be at each moment and the link delay doesn't add lag. Only the screen's own display lag is left, about 1–2 frames, which is less than any AirPlay TV.

This one path covers all three rows of §1, because each mode already supports a TV:
- **vs computer:** the controller plays the normal single-player game. Its feed includes the CPU, because the feed is built from what the game is drawing, not from network messages.
- **Online:** the controller is in the Game Center match as a phone with its own screen (view `near`, as with a TV). The remote player's moves reach the controller and go out to its screen in the same feed.
- **Local:** the host plays today's "Sharing a TV" nearby game (view `split`, the friend's phone is `none`), with the paired screen standing in for the TV. Four-phone doubles works the same way.

**Considered and not chosen: streaming video** from the controller's hidden render, a home-made AirPlay. It would need no game changes and every mode would work. But it adds 60–120 ms of lag that jumps around on peer-to-peer Wi-Fi, which breaks tennis timing. It also needs a new encode / transport / decode pipeline, and can't be checked without real devices. The watch feed sends about 5–10 KB/s against several Mb/s of video.

## 3. Phases

### Phase 1 — Pairing: the screen link (Swift)
- New file `GolfArcade/Multiplayer/ScreenLink.swift`:
  - its own Bonjour service (`_motionscreen._tcp`, `includePeerToPeer = true`), separate from `_motionparty._tcp`, so it can run alongside a nearby lobby or a Game Center match;
  - packets: `hello` (name, device kind phone/iPad, build, display lag), `clock` ping/pong (offset like `SportsMultiplayer.clockOffset`), `start` (match setup), `feed`, `end`, `heartbeat`;
  - reconnects by itself within 10 s.
- **Screen device:** Play → **Phone to phone** → **Be the screen** → it advertises "screen free" and shows "Open Play on your phone and pick <name>'s iPad as your screen".
  - For golf and bowling, the existing screen-hosted flow stays as it is (`useCastScreen`).
  - For tennis, the screen waits for a controller.
- **Controller:** nearby screens show up as a banner, "Use Sam's iPad as your screen?", and as a row under **Phone to phone**. After pairing, `SportsSession.pairedScreen` is set.
- **A paired screen counts as a TV.** One helper, `SportsSession.hasTennisScreen = displayConnected || pairedScreen != nil`, used in:
  - `PlayFlow` `playsTennis`, `tennisLock`, `noScreen`. Tennis unlocks under **Phone to phone** once a screen is paired.
  - `MultiplayerService.setScreen(...)`: the lobby's `hasScreen` becomes true, so `hasScreenForSport`, `startReason` and views `near`/`split` work unchanged.
  - `ConnectTV`: skipped when a screen is paired.
- The lobby strip shows the screen type: a participant field `screenKind` (`tv`/`phone`/`ipad`). It's optional, so old builds still read the lobby.

### Phase 2 — The screen draws the match (Swift + Unity)
- **Swift:** the screen uses the existing cast window (`SportsSession.castScreen`, `CastScreenOverlay`, landscape lock). It gets a new launch mode, `castScreen` + `tennisWatch`, driven by the link's `start` packet instead of a lobby.
- **New Unity file `Tennis/TennisGame.Watch.cs`:**
  - no local player and the AI switched off;
  - every actor (2, or 4 in doubles) driven through the Versus rival mirror;
  - the ball replayed from each hit's launch at feed time;
  - calls, score and presentation (intro, point, changeover, match end, emotes) taken from the feed;
  - the TV HUD, crowd and sound all on the screen.
- **Setup comes from the `start` packet:** venue, environment seed, doubles, every actor's body and loadout (the CPU's look too), and the view (`near` for vs computer and online, `split` for local).
- **The controller draws nothing,** the same as view `none`: camera off, Unity audio muted, haptics kept. That saves battery and heat.

### Phase 3 — The controller sends the watch feed (Unity)
- **New file `Tennis/TennisGame.WatchFeed.cs`,** active when the start flag `screenLink` is set:
  - poses for every actor at 30 Hz, in `VersusWire`'s compact pose with an actor slot;
  - events from the hook points Versus already uses (swing, confirm, toss, hit, whiff, point, fault, emote), for every actor: own, AI or remote;
  - presentation and HUD state changes.
- **Native bridge:** a new `screenFeed` message from Unity to Swift (`NativeSportsSession`), sent out over `ScreenLink`. The return path (`start`, `end`) goes through `SportsMultiplayer`.
- **Timing:** the controller's display delay becomes the screen's reported delay. Defaults: phone 0.04 s, iPad 0.035 s; a ProMotion screen is held at 60 Hz. The existing point+hold setup and timing check run with the screen in place of the TV. AirPlay-only steps are skipped.

### Phase 4 — Each mode end to end
- **vs computer:** Exhibition, tournament/bracket, doubles with a CPU partner, and lessons. The Swift menus stay on the controller, and only the match goes to the screen.
- **Online:** quick play, a friends' party, online doubles. The quick-play delay gate and give-back are unchanged, because the screen link isn't part of the match link.
- **Local:** nearby tennis with "Sharing a TV" when the host has a screen. The friend's phone joins as today (`none`).
  - Default: the split view on a phone screen.
  - An iPad in landscape is ~1.43:1, so each half is narrow. **Decision D2** (§7) covers this case.
- **Screen lost** (link dropped, battery, the screen app sent home): handled like the TV dropping today, with a pause and "Reconnect the screen". It reconnects by itself within 10 s. Online, the existing away rules (`AwayPolicy`, the CPU taking over) apply when the player is away past the limit.

### Phase 5 — iPads as screens, for all three sports
The app is **iPhone-only today** (`TARGETED_DEVICE_FAMILY: "1"` in `project.yml`). On an iPad it would run as a small iPhone window, so "casting to an iPad" needs the app to support iPad properly:
- **Build:**
  - `TARGETED_DEVICE_FAMILY: "1,2"` in `project.yml` and `project-unity.yml`;
  - Unity Player Settings target device set to iPhone + iPad;
  - iPad orientations: all four in `UISupportedInterfaceOrientations~ipad`.
  - iPadOS 26 deprecated `UIRequiresFullScreen`, so the Unity view has to follow its window size (Stage Manager, windowed apps) instead of assuming the whole display.
- **Role:** an iPad is a **screen only**. Nobody swings an iPad, so the Play flow on iPad shows only **Be the screen**. It can be the screen for tennis (this plan) and for golf/bowling (the existing screen-host role, which needs no new code, only the iPad build).
- **Home screen on iPad:** a simple screen home (name, nearby controllers, Be the screen, settings), not the whole phone menu laid out again for iPad.
- **Picture:**
  - camera framing for a 4:3 / 1.43 aspect, keeping the court's horizontal field of view;
  - TV HUD anchors checked at that aspect;
  - render scale capped near 1080p and 60 fps for heat.
- **Minimum device:** the phone rule (A14 / 4 GB) applies: iPad 10th gen, iPad Air 4 or newer, iPad mini 6 or newer, every M-series iPad Pro. The A13 iPad (9th gen) is out.
- **App Store:**
  - iPad screenshots become required (13" iPad);
  - **once the app ships on iPad, Apple won't let it drop iPad support.** It's a one-way door (decision D1).

## 4. Files touched (expected)
| Area | Files |
|---|---|
| New | `GolfArcade/Multiplayer/ScreenLink.swift`, `Unity/Assets/Scripts/Tennis/TennisGame.Watch.cs`, `TennisGame.WatchFeed.cs`, screen home + pairing banner views |
| Swift | `SportsSession.swift` (pairedScreen, hasTennisScreen, launch mode), `PlayFlow.swift` (tennis unlock, iPad screen-only flow), `MultiplayerService.swift` / `MultiplayerModels.swift` (setScreen, `screenKind`), `HubSession.swift` (pairing route), `SportsHome.swift` / `TennisPlayViews.swift` (overlay, banners), `SportsDisplays.swift` (iPad window size), `ConnectTV.swift` (skip when paired) |
| Unity | `NativeSportsSession.cs` (screenLink / tennisWatch flags, screenFeed bridge), `TennisGame.Versus.cs` (mirror usable for any actor), `TennisGame.Split.cs` (watch split), camera / HUD aspect for iPad |
| Build | `project.yml`, `project-unity.yml`, Unity ProjectSettings (target device), Info.plist iPad keys |

Golf and bowling casting don't change, apart from running on iPad.

## 5. Gates (binary; proof in `work/phone-casting-tennis/`)
- **T1 PAIR:**
  - a screen pairs with a controller in the simulator (iPhone + iPad simulators);
  - the screen kind shows in the lobby;
  - tennis unlocks under Phone to phone only when paired;
  - Swift tests cover `hasTennisScreen` across PlayFlow and the lobby.
- **T2 VS CPU:**
  - an Exhibition match plays to the end on the screen;
  - a checksum of the score, points and hit count from the feed matches the controller's on every point (Unity two-instance harness: one controller, one watch).
- **T3 ONLINE:**
  - two-editor Versus harness plus a watch instance on one side;
  - same score on all three, 0 mismatches over 20+ points;
  - the screen's ball is no more than 1 frame from the controller's at the same shared time.
- **T4 LOCAL:**
  - nearby shared-screen match (host + watch + friend `none`), then four-phone doubles with one watch;
  - the scores match.
- **T5 TIMING:** a swing graded on the controller is unchanged with a screen paired versus a TV at the same delay setting. Same grades in the harness, with give-back off and on.
- **T6 DROP:** the screen link is cut for 5 s and comes back. The match pauses, then resumes on the same point.
- **T7 iPAD:**
  - the app builds for iPad;
  - the iPad simulator shows the screen home;
  - tennis, golf and bowling screens fill the iPad landscape view with the HUD in place (screenshots at 11" and 13");
  - the window resize case is handled.
- **T8 PARITY:** TV tennis, golf/bowling casting and Phone only all behave as before. Existing Swift and Unity EditMode tests pass, apart from the 2–3 known base failures.

Device-only checks (feel over peer-to-peer Wi-Fi, heat on a propped-up phone, a real iPad) are noted as **not run**. No builds go on Adnan's phone.

## 6. Order and size
1. Phases 1 + 2 + 3 together. This is the core: pair, feed, watch. It's provable in Unity with two instances, and in the simulator for pairing.
2. Phase 4: the modes. vs computer first (smallest), then local, then online.
3. Phase 5: iPad. It can start alongside Phase 1, since the build and layout work doesn't touch the feed.

Build on a branch or worktree from `main`: the main folder has ~100 uncommitted files from other chats.

## 7. Decisions for Adnan (defaults in bold)
- **D1 iPad on the App Store:** adding iPad support can't be undone after release. **Default: yes, iPad as a screen-only device.**
- **D2 Local view on a small screen:** settled by `PLAN_SplitScreen_Tennis_1205.md`. It's a side-by-side split with a whole-court camera in each half, as in Switch Sports and Mario Tennis. Phone and iPad halves suit it better than a TV's.
- **D3 Should golf and bowling also get the "pair to my phone" path?** That would let a solo golfer use an iPad as a screen without hosting. **Default: no, keep their screen-host flow.** The iPad only needs the build change for them.
- **D4 Name:** **"Be the screen"** on the screen device; the controller sees "Use <name>'s iPad as your screen?".
