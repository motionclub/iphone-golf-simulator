# Changes, 12-06 (menu fixes, uncommitted)

- **Play flow theme** (`PlayFlow.swift`, `PlayPrint`): translucent navy background, gold text, blue accents (was cream paper + navy ink).
- **Phone as controller when a TV shows the flow**: `PlayFlowRemote` now shows `PlayFlowPad` (arrows + SELECT + Back) once the screen is ready; the TV card lit by the arrows gets a gold outline (`PlayFlow.focusID`, `moveFocus`, `chooseFocused`). The connect step keeps the touch screen.
- **Phone to TV already connected**: picking it skips "Connect a display" and goes to the sport picker (`requireScreen(before: .sport)`).
- **Quests** moved from Daily Challenges to the plaza Home, right column (`MenuHud.BuildHomeQuests`, `MenuHud.Daily.cs`); Home now also asks for the daily state (`menuDailyLoad`).
- **Name plates** (`MenuHud.BuildPlates`): the numbered player circle is hidden; plate = name + ticket badge.
- **Daily putt**: not built. "Putt of the Day" was plans-only in `COMBINE_12-05.md`.
- Tests added in `PlayFlowTests.swift`. Not run: Xcode build, Unity compile, device.
