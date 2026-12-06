# Changes, 12-06 (menu fixes, uncommitted)

- **Play flow theme** (`PlayFlow.swift`, `PlayPrint`): translucent navy background, gold text, blue accents (was cream paper + navy ink).
- **Phone as controller when a TV shows the flow**: `PlayFlowRemote` now shows `PlayFlowPad` (arrows + SELECT + Back) once the screen is ready; the TV card lit by the arrows gets a gold outline (`PlayFlow.focusID`, `moveFocus`, `chooseFocused`). The connect step keeps the touch screen.
- **Phone to TV already connected**: picking it skips "Connect a display" and goes to the sport picker (`requireScreen(before: .sport)`).
- **Quests** moved from Daily Challenges to the plaza Home, right column (`MenuHud.BuildHomeQuests`, `MenuHud.Daily.cs`); Home now also asks for the daily state (`menuDailyLoad`).
- **Name plates** (`MenuHud.BuildPlates`): the numbered player circle is hidden; plate = name + ticket badge.
- **Daily putt**: not built. "Putt of the Day" was plans-only in `COMBINE_12-05.md`.
- Tests added in `PlayFlowTests.swift`. Not run: Xcode build, Unity compile, device.

## Menu fixes, 12-06 night (Adnan's 6 notes)
- **Quest drawer** (`MenuHud.Daily.cs` BuildHomeQuests / SetQuestsOpen / TickQuestDrawer): Home's quests are a tab on the right edge (arrow, QUESTS, done count). Select slides the panel in, drawn over the + spots. The quests are steps for the arrows. Back or the arrow closes it.
- **Upright phone PLAY** (`MenuHud.Phone.cs`): bottom left at its TV size, not a bar across the bottom.
- **Play menu** (`PlayFlow.swift`):
  - No yellow MotionClub wordmark, no Screen › Sport › Mode steps, no rule under them.
  - Titles are white with the last word gold and a near-black outline (`PlayTitle`).
- **Play menu controller** (`PlayFlowPad`): the menu remote's layout. Select is 120 tall; Invite + Back sit along the bottom, so Back is where it is on the main controller.
- **Names** (`MapSkin.shownName`, `HubSession`):
  - A placeholder name ("Player 1", or none) shows the Game Center name.
  - The menu remote's name chip lost its "1" circle.
  - The plate's level ticket is 64 → 128.
- Proof: `work/menu-fixes-1206/shots/` (Unity, clone capture) and `work/play-menu-redesign/proof/` (`02-step2-sport-pad.png` new). Unity capture test is in `work/menu-fixes-1206/tools/`.

## Quick play search + new icon (319d48788)

- Adnan: "users CANNOT KNOW" quick play fills seats with CPUs, and no timer for when the queue ends. Removed the small line under the doubles search status ("No one by N s: … CPUs" / "CPU partners fill the empty spots in N s"), the CPU toast and party notices when nobody is found, the how-to card's bots sentence, and the Play menu's CPU wording. Bot fallback name is "Guest N". The CPU fill itself still happens, silently.
- New MotionClub app icon (two heroes jumping, two-tone wordmark). The old icon is in work/menu-fixes-1206/backup/.
- Tests: MultiplayerTests + PlayFlowTests + MenuBetaTests 181/184; the 3 failures were already failing before tonight.
