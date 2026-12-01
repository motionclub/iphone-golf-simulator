# Tennis pause/leave matrix (subagent, 11-30, HEAD 62e7e957b)
Tennis always needs a TV (Sport.playsOnPhone golf/bowling only; TVConnect sheet; castSports excludes tennis). controllerOnly only = local guest on a shared TV; online guests have their own TV.
| Mode / role | Pause | Resume | Leave | Others see | Status |
|---|---|---|---|---|---|
| Solo + TV | hold plate 0.5 s (tap = "Hold to pause" hint); GamePauseMenu sheet; TV IslandPauseScreen | Resume game | menu confirm -> finishMatch(.menu); "Exit Game" bar = goHome with NO confirm | TV "Paused" screen with buttons nobody can press | CONFUSING/BROKEN |
| Local shared TV host (.split) | same; availability false -> suspend -> both hold | only host | not party: leave() -> guest hostLeft, ends | shared TV shows host's pause screen "Use your phone"; guest phone "Host paused" card | CONFUSING |
| Local guest (controllerOnly) | same | only guest | leave() -> host "X left the match", NOT ended: host's CPU takes over | shared TV frozen, no message | CONFUSING |
| Online host (.near) | same | only host | quick: guest match ends; party: returnToLobby | guest card "X paused", TV frozen silently | CONFUSING |
| Online guest | same | only guest | party: return -> playerLeft -> ends; quick: host plays CPU | same | CONFUSING |
1 One-tap Exit Game bar (SportsHome:136-148) for non-golf: exitGame -> goHome, no confirm.
2 TV IslandPauseScreen buttons can't be driven in a match; labels differ (Main Menu vs Leave game); "Use your phone" wrong for guest.
3 TV disconnect: pause reason not default -> no sheet; inline Resume stays but readyToPlay returns silently.
4 Other player's TV gives no pause message (Versus HUD only notices CPU takeover).
5 Pause > 180 s -> drop; play likely restarts while pauser still in menu.
6 Background then return online: availability true resumes rival while player still paused.
7 Non-party guest leave: host gets CPU "X disconnected · CPU PLAYING UNTIL THEY'RE BACK" forever; leaver told "You go back to the Plaza."
8 Online post-game Rematch/Leave dead code (finishedMatch never set online; HubMatchOverPanel wins).
9 Setup "Leave game" (TennisPlayViews:700) and loading "Leave match" (ArcadeScreens:650, net-leave) leave without confirm.
10 Three ways to leave in solo; only one confirms; TV one can't be pressed.
