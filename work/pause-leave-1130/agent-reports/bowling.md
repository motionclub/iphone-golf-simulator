# Bowling pause/leave matrix (subagent, 11-30, lines at HEAD 62e7e957b)

| Mode / role | Pause control | Resume | Leave | Others see | Status |
|---|---|---|---|---|---|
| Solo + TV | Pause in LAST THROW, hidden while a CPU bowls (BowlingController:87); "Exit Game" bar at top (SportsHome:136) | Own menu | Menu confirm -> goHome; top bar exits with NO confirmation (SportsHome:142) | TV pause screen | CONFUSING |
| Handheld | Pause on deck, always | Own menu | Confirm, exits | n/a | OK |
| Pass-the-phone | as solo/handheld | Own menu | as solo | n/a | OK (TV: CPU-turn gap) |
| Nearby HOST | TV: only own turn; handheld always | Own menu | ends game for everyone (hostLeft) but line says "You go back to the Plaza." | lane frozen + banner "X paused the game"; Unity shows no text on any lane | BROKEN B2 B3 B5 B6 |
| Nearby GUEST | as host | Own menu | host's game bowls a CPU for them; 2-player game never ends | freeze + banner | BROKEN B2 B3 |
| Online host/guest | as nearby | Own menu | party: playerLeft; leader leaving ends; quick match guest -> CPU, host -> hostLeft | NO hold; stalls on paused player's turn up to 180 s; overlay "X paused" | CONFUSING B3 B4 |
| Cast: screen phone | none (only X, TennisPlayViews:1133) | none | "End game for everyone" -> leave() -> controllers get hostLeft | controllers show CastScreenAwayBanner when away | CONFUSING B7 |
| Cast: controller | TV-style: pause only on own turn | Own menu | screen's game bowls CPU for them | screen freezes, no explanation | BROKEN B1 B5 |

- B1 pause disappears when not your turn (BowlingController:87 `if waiting { emotes } else { lastThrow }`).
- B2 guest back to foreground sends availability true while its pause menu is still open -> hold lifts, everyone stalls at guest's turn with no banner (MultiplayerService setForeground). Host's setForeground never clears paused: host/guest differ.
- B3 paused > 180 s -> silently dropped (seat -1, CPU bowls); paused phone never told; after Resume both phones bowl that seat -> double throws, scores disagree. Host paused 180 s turns its own bowler into a CPU.
- B4 online: no hold (partyHold nearby only; bowling ignores suspend).
- B5 bowling lanes never draw NativeSportsSession.PauseReason (golf/tennis do). CastScreenOverlay has no PartyHoldBanner.
- B6 Leave warning wrong for Local Play host; non-party guest leave has no minimum-player check -> 2-player continues host vs CPU copy.
- B7 cast screen phone: pause() sets menuPauseVisible but CastScreenOverlay has no sheet -> stuck paused, no Resume.
- B8 pause before ready/loading.finished: Unity pauses but no menu appears.
