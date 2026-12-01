# Golf pause/leave matrix (subagent, 11-30, HEAD 62e7e957b)
| Mode / role | Pause | Resume | Leave | Others see | Status |
|---|---|---|---|---|---|
| Solo + TV | golf-pause top-right (GolfController:237) | readyToPlay -> recalibrate -> resume | confirm -> exitGame -> goHome | TV frozen "Tap Ready on your phone" | OK; TV drop = B1 |
| Handheld | deck pause (GolfController:759-763) | same | same | n/a | OK |
| Nearby HOST | canvas/deck | only pauser | leaveOnlineMatch -> leave() -> guests hostLeft, game ends | PartyHold freeze; PartyHoldBanner AND "X paused" card; screens "Waiting for a player" | CONFUSING B2-B5 |
| Nearby GUEST | same | only pauser | owner drops seat; round ends "interrupted" below 2 golfers | same hold | CONFUSING B2-B4 |
| Online host | canvas | own | party: returnToLobby; quick: guests hostLeft | NOT frozen: turn passes after 10 s +1 stroke | CONFUSING B4 B6 |
| Online guest | canvas/deck | own | party return->playerLeft; quick leave->drop | turns skipped w/ penalty | CONFUSING B6 |
| Cast screen phone | none (only X, TennisPlayViews:1135) | n/a | X -> End game for everyone | ends for all | CONFUSING B2 B7 |
| Cast controller | canvas pause | only pauser | drop; continues while >=1 golfer | screen frozen "Waiting for a player" | CONFUSING B3 |
| Pass-the-phone | canvas/deck | same phone | leave() | n/a | BROKEN B8 |

- B1 solo TV drop: pause(reason "Display disconnected") opens no menu; READY does nothing (displayConnected guard); only pause -> grey Resume -> Connect TV works.
- B2 MultiplayerMatchOverlay "Leave" (IslandScreens:775) is DEAD: menu.tap("net-leave") needs net-leave in rows(menu.screen); sync() moves the menu off online routes each lobby revision (TennisMenu:1308), so the tap is a silent no-op. Would skip confirmation if it fired. Sits beside the canvas pause button; on cast screen also a "Watching" pill.
- B3 only the pauser can end a nearby pause; others' TAP TO SWING looks live but Unity ignores it.
- B4 pause > 180 s drops the pauser (host included: availability arms disconnected[own id]).
- B5 non-party host Leave line says "You go back to the Plaza." but ends game for all.
- B6 online pause not a pause (turns pass, DNF at 180 s); menu says nothing.
- B7 cast screen phone: no pause, only End-for-everyone.
- B8 pass-the-phone: own availability:false -> dropAfter 15 s (continuesWhileAway false for sharedPhoneHost) -> host drops itself -> round "interrupted". Backgrounding ends the match.
- B9 duplicate notices (banner + card); unused GolfPhoneController.leaving/partyChat; TV "tap Ready" vs phone "Resume game".
