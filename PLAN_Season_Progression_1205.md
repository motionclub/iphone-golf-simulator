# PLAN — Seasons, XP, Daily Challenges, Head-to-Head, Leaderboards (2026-12-05)

Adnan, 12-05: XP/progression that sticks to the player's **Game Center profile and game profile** and **survives deleting the app**.
A **season level 1–100** that resets each season. No item rewards for now: **bragging rights only**, so the badges, banners and
titles are the reward and must be designed as a full set. **Daily challenges must matter for levelling**, Fortnite-style dailies that
pay a lot. Also requested:

- permanent **head-to-head (H2H)** records;
- H2H for **daily challenges**;
- **leaderboards for daily challenges**;
- **leaderboards in general**.

Open the [interactive season hub](art/season-hub.html) in a browser. The [proof captures](art/proof/season-hub/) cover desktop, iPhone and TV. The [visual study](art/season-flair.html) is also available.

The interactive design uses a warm white hub, violet courts and chartreuse for primary actions and the selected row. Kanit shapes the season headlines and Inter carries the scores, labels and XP. The hub puts the player's current level and next milestone directly below the season artwork, followed by today's challenges and friends' scores. The flair locker previews equipped art in the player card, nameplates and leaderboard rows. The 16:9 TV layouts use a dark surface, large score numerals and a bright selection state for couch viewing.

The prototype uses a sample season snapshot. The December 5 runtime status and outstanding integrations are recorded in §11.

---

## 0. What exists today (audited 12-05)

| Piece | Where | State |
|---|---|---|
| XP + levels | `GolfArcade/Unity/Progression.swift` | Levels 1–99 on a rising curve (200 → ~65k XP a level), 7 rank names. Match XP lines exist for tennis, golf and bowling, plus the tutorial reward. |
| Where XP is saved | `UserDefaults "sports.progression.v1"`, keyed by the **local Player UUID** | **Lost when the app is deleted.** Not tied to Game Center. Not in iCloud. |
| Daily Hole in One | `DailyHoleInOne.swift` | Same 3 shots for the whole world (ET date seed), 3,000 pts. Game Center recurring board `motionsports.daily.holeinone` (needs the App Store Connect (ASC) entry). Results are local only. |
| Golf daily forecast round | `DailyGolf` in `Progression.swift` | First round of the day pays 150 XP plus a streak. Local only. |
| Level on screen | `IslandProfilePill` (Home ring), `MotionClubMenus` post-game bar, `PostGameTV` | Number + ring only. No badge art, banner or title. |
| CloudKit | `ClubCloud.swift`, container `iCloud.com.adnanandrew.motionsports` | **Public** DB already used for presence, parties and invites. **The private DB is unused.** The entitlement is already in place. |
| Game Center | `GameCenterTransport`, `FriendsSource` (`teamPlayerID`, `loadFriends`), `GKGameActivity` party | Sign-in, friends and matches work. **No achievements. Only one leaderboard.** |
| H2H | — | **Nothing.** |
| Shop claims | `UserDefaults "shop.claimed.v1"` | Per phone, lost on delete. Same problem; fix it in the same pass. |

---

## 1. Research → what we take (and what we don't)

Sources are at the bottom. We take the **structure, not the look**, as with the item shop and the post-game screens.

| Idea | Seen in | Take it? |
|---|---|---|
| **Daily quests pay a big share of the season.** About 3 a day, unfinished ones stack for a few days, **1 free reroll a day** | Fortnite (dailies stack to 3; one swap a day; XP per daily raised mid-season because levelling felt slow) | **Yes, the core.** |
| **Weekly challenges** that reset on a fixed weekday | Fortnite (weeklies refresh every Tuesday) | **Yes.** 5 a week. |
| **Catch-up XP** after time away ("Supercharged XP") | Fortnite (turns on after a day or more away) | **Yes**, as **Rested XP** (see §3.4). It also makes the come-back push stronger ("2× XP is waiting"). |
| **Flat XP per level**, so every level costs the same and the bar is easy to read | Fortnite (Ch2 onward). Battlefield players hated levels getting more expensive (2K → 5.5K per point) | **Yes.** Replaces today's rising curve. |
| Season length of **1–2 months** | Roblox season-pass guide (one month is a good start); mobile norm 45–60 days | **8 weeks** (recommendation, see the open questions). |
| A moderate daily player finishes **most of the season** in 20–30 minutes a day | Season-pass calibration guidance | **Yes.** Pace targets in §3.2. |
| **Streaks with slack**: a freeze that saves a missed day | Duolingo (a 7-day streak makes people 2.4× likelier to come back; research says slack motivates more than rigid rules) | **Yes.** Daily streak + earned freezes. |
| A **skill rank separate from XP** (XP = effort, rank = skill) | Switch Sports Pro League (E→A, gauge fills on wins, drops on losses; per sport) | **Later (Phase 8).** XP is for everyone. A ranked ladder is a second, optional brag. |
| **Game Center challenges** built on a leaderboard (iOS 26 Games app) | Apple `GKChallengeDefinition` | **Later.** Wire the Daily Hole in One board to it. Forum threads report bugs, so it comes after our own Friend Challenge. |
| Paid battle pass, premium track, currency | Everyone | **No.** Bragging only, as asked. The level track still shows what each milestone unlocks (flair). |

---

## 2. Persistence: "sticky to Game Center + game profile, survives delete"

### 2.1 The rule
**Progress belongs to the Game Center player** (`GKLocalPlayer.local.teamPlayerID`), not to the phone or the local `Player` UUID.
It is saved in **three places**, and any one of them can bring it back:

| Layer | What it holds | Survives delete? | Tied to |
|---|---|---|---|
| **A. CloudKit private DB**, zone `Progress` (source of truth) | Full profile: every season, XP, quests, streak, H2H ledger, unlocked flair, daily history, shop claims | **Yes.** It lives in the player's iCloud until they wipe the app's iCloud data themselves | iCloud account. Records are named with the `teamPlayerID`, so two Game Center accounts on one iCloud stay apart |
| **B. Game Center** (backup + identity) | Season XP and career XP as **leaderboard scores** (Game Center keeps each player's best, and our XP only goes up, so best = current). Lifetime milestones as **achievements**. The score `context` (64 bits) packs streak days, stars and the equipped badge/banner ids | **Yes.** Stored by Apple on the Game Center account | **Game Center account**. Works even with iCloud off |
| **C. CloudKit public DB**: `PlayerCard` record (what others see) | Name, season, level, stars, badge tier, banner, title, streak, headline stats | Yes | Written only by its creator. Readable by all, so friends' lobbies, leaderboards and the plaza can draw your banner |
| D. Local cache (`UserDefaults`/file) | A copy of A, for speed and offline play | No (cache only) | — |

Apple's saved-games API (`GKSavedGame`) is **not used**. It is tied to iCloud Drive rather than Game Center, and the forums report empty fetches right after install. CloudKit (A), plus Game Center scores and achievements (B), gives us both identities.

### 2.2 Restore on reinstall (the delete test)
1. Game Center signs in, which gives the `teamPlayerID`.
2. Fetch `Profile` and `SeasonProgress` from the CloudKit private DB. Found: done.
3. Not found, or iCloud is off: read **our own entry** on `motionsports.s<N>.xp` and `motionsports.career.xp`, plus achievements. Rebuild the season XP, level, stars, streak and equipped flair (from `context`). Unlocked flair is recomputed from achievements and the season XP history.
4. Merge with anything local (below), save to every layer, and show it all. **Target: under 10 s after Game Center sign-in.**

### 2.3 Merge rules (no lost XP, no double XP)
- **Season XP is a per-device counter.** `xpByDevice[deviceID]` holds what each device earned, and the total is the sum. Two phones playing offline both keep their XP, and a replay never counts twice.
- Quests done, flair unlocked, shop claims: **union**.
- Bests (high scores, longest streak, best season level): **max**.
- H2H: a **ledger of match ids**, merged as a union. A match is counted once even when both phones and the cloud all report it.

### 2.4 Edge cases
- **Not signed in to Game Center:** XP builds up as *pending* on the phone. On the first sign-in it is asked once: "Add your 4 levels to this Game Center profile?" Without Game Center there are no leaderboards and no H2H.
- **iCloud off, Game Center on:** layer B keeps level, season XP and achievements. H2H stays local, and Settings shows "Turn on iCloud to keep your rivalries forever."
- **DECIDED 12-05:** **every phone earns XP for its own Game Center player.** Two phones playing each other locally (nearby tennis or golf, shared TV) both get full XP, and the match counts for H2H. Extra local profiles on *one* phone share that phone's Game Center player and earn nothing on their own.
- **Existing players** (local levels 1–99 today): everyone starts Season 1 at level 1. Anyone with a pre-season save gets the permanent **Founding Member** banner and title, and their old level is kept as a "Beta" badge in their season history.

### 2.5 CloudKit schema (deploy to Production in the CloudKit console)
```
PRIVATE DB · zone "Progress"
  Profile          profile-<tpid>        founder:Bool, equipped{badgeStyle,banner,title}, flair:[String], shop:[String],
                                         career{xp,matches,wins,tennisWins,golfAces,bowlingHigh,dailyBest,longestStreak,...},
                                         seasons{ "S1": {level,stars,xp,finalRankPct} , ... }, daily{yyyymmdd:score} (rolling 400 days)
  SeasonProgress   season-<sid>-<tpid>   xpByDevice{dev:xp}, quests{id:progress|done}, weekly{id:progress}, rerollDay, rested{bank,lastDay},
                                         streak{days,lastDay,freezes}, firstWinDay
  Rival            rival-<tpid>-<opp>    oppName, sports{tennis:{w,l},golf:{w,l},bowling:{w,l}}, daily{w,l,t}, last[ {matchId,sport,won,date} ×50 ],
                                         streak (+ = my run, − = theirs), firstMet, lastMet
PUBLIC DB
  PlayerCard       card-<tpid>           name, season, level, stars, badgeTier, banner, title, streak, headline (3 stats), updated
```

---

## 3. The season

### 3.1 Calendar
- **DECIDED 12-05 (Adnan):** **Season 0** starts **Mon 2026-12-07 00:00 ET**. Its **end date is TBD**: the season runs open-ended until Adnan sets an end in `SeasonCalendar`. Every season starts at the **weekly reset (Monday 00:00 ET)**. Dailies reset at 00:00 ET, the same moment as the Daily Hole in One board.
- Season 0 banners and badges carry the **S0** emblem. Season 0 is the first real season (XP, levels, banners and boards all count). Anyone who played before 12-07 still gets **Founding Member**.
- Later seasons default to 8 weeks unless Adnan picks otherwise.
- In the last week a "Season ends in 3 days" banner and push. When the season ends: a TV **season recap** card (final level, stars, world %, best rival, flair earned), then the level goes back to 1.
- **What resets:** season level, season XP, weeklies and the season leaderboards. **What stays forever:** flair earned, season history badges, career stats, H2H, streak and achievements.

### 3.2 Level curve
- **10,000 XP per level, flat.** Level 100 = 990,000 season XP.
- **Past 100:** every extra 10,000 XP is a **star** (100 ★1, ★2 …) with no cap. Grinders keep climbing the season board.
- **Pace targets** (gate G-PACE simulates these):

| Player | Plays | Lands at end of season |
|---|---|---|
| Casual | 3 days/wk, 2 games/day, does the dailies on days played | **Level 60–70** (with Rested XP) |
| Regular | 5 days/wk, 3 games/day, all dailies + most weeklies | **Level 100 in week 6–7** |
| Grinder | Daily, 10+ games | **Level 100 by week 3–4**, then stars |

- For the regular player about **70% of the XP comes from dailies, weeklies and streaks**, and 30% from match play. That is the "dailies matter" lever; tune it with one number (`QuestXPScale`).

### 3.3 XP sources (all numbers are tuning knobs in one table, `SeasonTuning`)

| Source | XP | Notes |
|---|---|---|
| **Match XP** (existing breakdown lines) | existing lines **×5** → ~1,500–2,500 a match | Tennis, golf, bowling. Practice is still half. Losing still pays ("Good effort") |
| **First win of the day** | 1,500 | Once a day, any sport |
| **Daily Quests (3)** | **2,500 each** | §4 |
| **Daily Hole in One** | **2,500 for playing + up to 2,500 for score** (score/3000 × 2,500) | Once a day (first finish counts) |
| **Daily Sweep** (all 3 quests + Daily Hole in One) | **+3,000** | The "do your dailies" payoff |
| **Daily streak** | +250 × streak day (max 7 → +1,750), paid on the first daily quest each day | Freeze earned every 7 days (hold 2) |
| **Weekly challenges (5)** | **7,500 each** + **5/5 bonus 10,000** | §4.3 |
| **Party bonus** | +10% per *human friend* in the match, max +30% | Party game: playing together levels faster. Bots don't count |
| **Rested XP** | Each full day away banks 15,000 (max 4 days = 60,000). Match XP pays **double** until the bank is empty | Catch-up. "2× XP waiting" push |
| **Late-season boost** | Last 3 weeks: match XP ×1.5 for anyone below season pace | Keeps late joiners in |
| Golf forecast round | Folds into a daily quest ("Finish today's forecast round") | Its 150 XP line is removed, so nothing is paid twice |

A regular player's day works out to: 3 matches ≈ 6,000, 3 dailies 7,500, Hole in One ≈ 3,750, first win 1,500, sweep 3,000 and streak ≈ 1,000. That is ≈ 22,750, or **about 2 levels a day**.

---

## 4. Daily Challenges (the heart of levelling)

### 4.1 The Daily card (PLAY → DAILY CHALLENGES, already a tab)
```
TODAY · resets in 6h 12m                         🔥 12-day streak  ❄️×1
┌ DAILY HOLE IN ONE ─────────── world board ─┐    2,500 + score bonus
├ Quest 1  Win a bowling game            0/1 ┤    2,500   [↻ reroll — 1 left]
├ Quest 2  Make 3 birdies (any round)    1/3 ┤    2,500
├ Quest 3  Hit 10 perfect-timed shots    4/10┤    2,500
└ SWEEP: finish all four  → +3,000 ─────────┘
Yesterday's unfinished: Quest "Land 3 strikes in a row"  (expires tonight)
```
- **The same 3 quests for everyone each day**, seeded from the ET date as the Daily Hole in One is. That makes them shareable and comparable ("did you get the bowling one?"), and friends talk about the same thing. The reroll is personal.
- **Unfinished quests carry over 1 day** (max 6 on the card), as Fortnite's stacking does.
- **At least 2 of the 3 can be done without a TV** (golf, bowling or any sport), because tennis needs the TV. The tennis-only quest always has an "any sport" twin that the reroll swaps to.
- Progress ticks on the post-game screen ("Quest 2: 3/3 ✓ +2,500").

### 4.2 Quest catalog (start with about 60, tagged by sport and difficulty; each day = 1 easy, 1 medium, 1 spicy)
- **Any sport:** play 3 games · win 2 games · play with a friend · play 2 different sports · finish a party game with 3+ people.
- **Golf:** 3 birdies · finish today's forecast round · a putt over 20 ft · land on the green from 150+ yd · finish under par · collect 20 coins · a bounty hole.
- **Bowling:** score 150 · 3 strikes in a row (Turkey) · pick up a split · a clean game · 5 spares.
- **Tennis:** win a match · 5 aces · a 15-shot rally · 10 perfect-timed shots · win a set without losing a game.
- **Daily Hole in One:** score 1,500+ · land within 10 ft · beat a friend's score today.

Unity already sends what these need: the `matchStats`, `golfRound`, `bowlingGame` and `holeInOne` events. Missing pieces (putt length, green-from-distance, longest strike run) become new keys in those same lines. **No new Unity screens are needed for quests.**

### 4.3 Weekly challenges (5, reset Monday 00:00 ET)
Bigger and broader, for example: win 10 games · 15 birdies · play the Daily Hole in One 5 days · bowl 2 games over 180 · beat 3 different friends. All 5 → +10,000.

### 4.4 Daily streak
A day counts when **at least one daily quest or the Daily Hole in One** is finished. Every 7 days earns a **freeze** (hold 2), used automatically on a missed day. The flame shows on the nameplate (bragging). Streak milestones (7/30/100/365) give permanent banners.

---

## 5. Head-to-Head (permanent)

### 5.1 Match H2H
- Counted for **every finished match between two Game Center players**: online, nearby and shared-TV, all sports. Bots, guests and practice don't count.
- Each phone writes **its own view** to its `Rival` record (ledger of match ids, so it's idempotent).
- In a party match with several people (bowling 4, golf 8) **each pair** gets a W/L by finish order. "Beat 3" means 3 H2H wins.
- **Where you see it:**
  - **Versus card before a match** — both banners and badges, plus "**Sam leads 7–4** · last 5: W L L W W".
  - **Post-game** — "You now lead Sam 8–4."
  - **Rivals screen** (profile) — sorted by games played, with records per sport, the streak and when you last met.
- **Rival tags** (just labels, bragging):
  - **Rival**: 10+ games, within 2 of each other.
  - **Nemesis**: they beat you 4 in a row.
  - **On a heater**: you won the last 5.
  - **Owns you / You own them**: 70%+ over 10+ games.

### 5.2 Daily-challenge H2H
- After each day's board closes, the app reads the **previous day's** Daily Hole in One board (`GKLeaderboard.loadPreviousOccurrence`) for **friends only**, and records a **daily W/L/T against every friend who played**. "You've beaten Sam on **12 of 19** dailies."
- **Today, live:** the Daily card lists friends who already played and their score. It shows whether you're ahead or behind ("Sam: 2,410 — you need 2,411").
- **Yesterday's #1 among friends** wears the **Daily Crown** on their nameplate for 24 h.
- Friends come from `GKLocalPlayer.loadFriends` (`FriendsSource` already asks for permission).

---

## 6. Leaderboards (Game Center, ASC IDs)

Limits found: **100 leaderboards per app, or 500 with leaderboard sets**. A recurring board can run **30 days at most**, so an 8-week season board must be a **classic board per season**. Leaderboards **can't be deleted** once live, so name them carefully.

| Set | Leaderboard ID | Type | Order |
|---|---|---|---|
| Daily | `motionsports.daily.holeinone` *(exists in code)* | Recurring 1 day, 00:00 ET | High |
| Daily | `motionsports.daily.quests` (daily XP from the dailies) | Recurring 1 day | High |
| Weekly | `motionsports.weekly.xp` | Recurring 7 days, Mon 00:00 ET | High |
| Season | `motionsports.s0.xp` (+ `s1`, `s2`… one per season) | Classic | High. **Also the restore backup** |
| Season | `motionsports.s0.dailytotal` (sum of Daily Hole in One scores) | Classic | High. Rewards turning up every day |
| Daily | `motionsports.daily.best` (best single Daily Hole in One day) | Classic | High |
| Career | `motionsports.career.bestlevel` (highest season level ×100 + stars) | Classic | High |
| Career | `motionsports.career.xp` | Classic | High. **Restore backup** |
| Career | `career.seasons100` (seasons maxed) · `daily.beststreak` · `daily.best` · `h2h.wins` | Classic | High |
| Tennis | `tennis.wins` · `tennis.longestrally` · `tennis.aces` | Classic | High |
| Golf | `golf.best.<course>` ×7 · `golf.aces` | Classic | **Low** (fewest strokes) / High |
| Bowling | `bowling.high` · `bowling.strikes` | Classic | High |

About 30 at launch plus 2 a season, which leaves plenty of room.

### 6.1 Daily challenges: global + friends (DECIDED 12-05)
- **Daily Hole in One — today:** `motionsports.daily.holeinone`, **Global** (world rank, "Top X%") and **Friends** (every friend who played today). It starts over at 00:00 ET.
- **Daily Hole in One — all-time best:** `motionsports.daily.best`, **Global + Friends**. Your best single day ever.
- **Daily quests — today:** `motionsports.daily.quests` (XP from today's dailies), **Global + Friends**.
- **Season daily total:** `motionsports.s0.dailytotal` (the sum of every Daily Hole in One score this season), **Global + Friends**. This is the "shows up every day" board.
- **Best streak:** `motionsports.daily.beststreak`, **Global + Friends**.

### 6.2 Friend records ("who holds the record")
A **Friend Records** screen. Each category shows the **friend who holds the record** (or you), the record itself, and when it was set:

| Record | From board |
|---|---|
| Best Daily Hole in One day | `daily.best` |
| Longest daily streak | `daily.beststreak` |
| Highest season level ever | `career.bestlevel` |
| Bowling high game | `bowling.high` |
| Most strikes in a game | `bowling.strikes` |
| Best round per golf course (×7) | `golf.best.<course>` |
| Most aces (golf) | `golf.aces` |
| Longest tennis rally | `tennis.longestrally` |
| Most tennis aces in a match | `tennis.aces` |
| Most H2H wins vs friends | `h2h.wins` |

- Loaded with `GKLeaderboard.loadEntries(for: [friends + me])`. The top entry is the holder.
- **Record broken:**
  - The post-game screen says "**NEW FRIEND RECORD** — you took Bowling high game from Sam (224 → 237)".
  - The old holder gets a push: "Adnan broke your bowling record".
  - The record holder shows a small 🏆 on their nameplate for that sport's venue.
- The holder's banner and badge are drawn on each record row, using the public `PlayerCard`.
- Friend records are **all-time** and never reset. The season boards are where resets happen.

### 6.3 Leaderboard screen
**Our leaderboard screen** (TV-first, Mario Kart/Wii structure, our look):
- Tabs: **Daily · Weekly · Season · All-time · Sport**.
- Filter: **Friends · World · Around me**.
- Every row: banner strip + level badge + name + score. You are pinned at the bottom. A "Top X%" chip comes from rank/players, the same as the Daily Hole in One percentile today.

**Achievements** (permanent, at most 100 and 1,000 points): Reach level 25/50/100 in any season · Max 3 seasons · 30/100-day streak · Daily Hole in One ace · Perfect 300 · Beat 10 different friends · Founding Member. They mirror the evergreen flair, so flair can be rebuilt from Game Center alone.

---

## 7. Flair: the bragging system (the reward)

The [Court Keys collection](art/season-rewards.html#badges) presents the new reward art. Keys change silhouette and material at each tier. [Match Tickets](art/season-rewards.html#banners) use perforated ticket stubs and printed sport illustrations. The [level track](art/season-rewards.html#track) previews milestone stamps, the Master Key and post-100 stars. §12 records the earlier runtime treatment.

### 7.1 Level badge (shown everywhere the name is)
The number sits on the face of a molded locker key. The eyelet stays on the left, and both outline and material change at each tier.

| Levels | Tier name | Material | Shape |
|---|---|---|---|
| 1–9 | Rookie | Chalk | Rounded fob with a single tooth |
| 10–19 | Club Player | Copper | Angled pill |
| 20–29 | Regular | Alloy | Offset polygon |
| 30–39 | Contender | Sun amber | Slanted wedge |
| 40–49 | Semi-Pro | Jade | Double-cut tag |
| 50–59 | Pro | Cobalt | Long octagon |
| 60–69 | All-Star | Heat red | Twin-point tag |
| 70–79 | Elite | Iris | Stepped tag |
| 80–89 | Legend | Obsidian and gold | Faceted lock plate |
| 90–99 | Icon | Ice glass | Two high teeth and an offset face |
| **100** | **Champion** | **Chartreuse and brass** | **Master Key with a radial crown** |
| 100★n | Champion ★n | Same Master Key | Star count under the level |

These keep the existing rank names (Rookie → Legend) and add four (All-Star, Elite, Icon, Champion).

**Small sizes.** Below 48 px, the key drops engraved details and increases the numeral size. The 64 and 96 px previews show the Champion star count.

### 7.2 Banners (the player card background)
A wide match ticket with a dark text stub and a printed right panel. The same art can back a name on the **player card**, **versus card**, **leaderboard row**, **lobby slot**, **post-game** and **share card**. Earned banners stay on the account. Past-season banners are restricted to their original season.

- **Season banners (6 per season):** L1 (season base), L10, L25, L50, L75, **L100 "Season Champion"**.
- **Evergreen banners:**
  - **Streaks:** 7 · 30 · 100 · 365-day.
  - **Sport feats:** Hole-in-One Club (Daily ace) · Perfect 300 · Golden Set (6-0 set) · Albatross.
  - **Rivals:** Rival (beat the same friend 10 times) · Giant Slayer (beat a player 30+ levels above you).
  - **Placings:** Daily Top 1% · Daily #1 among friends ×10 · Season Top 1%.
  - **Founding Member.**

### 7.3 Titles (one line under the name)
About 25 for Season 1, earned from feats. Examples: *Ace Machine* (50 aces), *Turkey Hunter* (25 turkeys), *Pin Seeker* (Daily within 3 ft ×10), *Daily Devotee* (30-day streak), *Nemesis* (be someone's nemesis), *Season 1 Champion*, *Founding Member*.

### 7.4 Season history (on the player card)
A row of past season badges at the highest tier each reached: "S1 100★4 · S2 63 · S3 100". Never resets.

### 7.5 Moments
- **Level up:** a TV burst on the badge, a controller haptic, and the number ticks up. Every **10th level** gets a bigger celebration that shows the new badge shape. **Level 100** gets a full-screen Champion card plus a share card.
- Hero emotes are **not touched**, because there is a standing no-emote-work rule. Celebrations use badge/UI animation and the existing post-game hero.

### 7.6 Where flair appears (one `PlayerCard` model everywhere)
- **Home:** the player card replaces `IslandProfilePill`.
- Party lobby slots · plaza nameplates over heroes (badge + name, plus the flame and crown) · versus card · post-game TV · leaderboards · Rivals · daily share card · Friend Challenge card.
- **Locker → "Card" tab:** pick the banner, title and badge style. Badge style = show the current season level or a past season's best.

---

## 8. Build phases

| # | Phase | Main files | Done when |
|---|---|---|---|
| 0 | **ASC + CloudKit setup (Adnan)** | App Store Connect, CloudKit console | Leaderboards in §6 and sets created · achievements created · CloudKit schema deployed to Production · `motionsports.daily.holeinone` exists |
| 1 | **ProfileStore + persistence** | new `GolfArcade/Progress/ProfileStore.swift`, `CloudProgressStore.swift` (private DB), `GameCenterBackup.swift`; `Progression.swift` keyed by `teamPlayerID` | G-PERSIST passes |
| 2 | **Season engine** | `SeasonCalendar.swift`, `SeasonTuning.swift`; new flat curve + stars; rested, party and late boost; migration + Founder | G-PACE, G-RESET pass |
| 3 | **Daily + weekly quests** | `QuestCatalog.swift`, `DailyQuests.swift` (date seed), new keys in the Unity stat lines; Daily card screen; post-game ticks | G-DAILY passes |
| 4 | **H2H** | `RivalStore.swift`, versus card, post-game line, Rivals screen, daily H2H settle | G-H2H passes |
| 5 | **Leaderboards** | `Leaderboards.swift` (submit + load all boards), TV leaderboard screen | G-LB passes |
| 6 | **Flair art + PlayerCard everywhere** | badges/banners as layered PNG/SVG for SwiftUI + Unity sprites (`Resources/Flair/`); nameplates in plaza/lobby/post-game via a `playerCard` message | G-FLAIR passes |
| 7 | **Moments + notifications** | level-up FX, season recap; `RetentionPlan` new lines: "Dailies are ready", "2× XP waiting", "Sam beat your daily", "Season ends in 3 days" | G-MOMENTS passes |
| 8 | *(later)* Ranked ladder per sport (Switch Sports style), Game Center Challenges from the daily board | — | — |

Phases 1→2→3 come in order. Phase 6 art can run **in parallel** from day one because it only needs this doc's tier table.

---

## 9. Gates (binary)

- **G-PERSIST:**
  - Earn XP, finish a quest, play an H2H match, unlock a banner. **Delete the app, reinstall, sign in.** Level, XP, quests, streak, flair and H2H are all back within 10 s → PASS.
  - Repeat with **iCloud off**. Level, season XP, streak and equipped flair come back from Game Center → PASS.
  - Two simulators on the same account play offline, then sync. The total is the sum and nothing is counted twice → PASS.
- **G-PACE:** a scripted season sim of casual, regular and grinder players lands in the §3.2 bands → PASS.
- **G-RESET:**
  - Fake the clock across the season boundary. Level goes to 1. History shows S1 with its level and stars. Flair is kept. The S1 board stops taking scores and S2 starts → PASS.
- **G-DAILY:**
  - Two phones on the same ET date get the same 3 quests.
  - The reroll is personal.
  - Carry-over expires after 1 day.
  - The sweep pays once.
  - At least 2 of 3 can be done without a TV on 365 seeded days.
  - The streak freeze works.
- **G-H2H:**
  - A 2-phone online match writes the same result on both phones.
  - A replayed result event doesn't double-count.
  - A 4-person bowling game gives 6 pair results.
  - Daily H2H settles from the previous board for friends only.
- **G-LB:** every board in §6 takes a submit and loads Friends, World and Around-me in a sandbox Game Center account.
- **G-FLAIR:**
  - All 11 badge tiers + stars are legible at **28 px** on the phone and at plaza-nameplate size on a 1080p TV capture.
  - Banners read with the name over them in light, dark and saturated colours.
  - Proof images go in `work/season-progression/proof/`.
- **G-MOMENTS:** level-up, level 10× and level 100 celebrations captured on the TV. No emote code changed.

---

## 10. Decisions (Adnan, 12-05)

1. **Season length:** Season 0's end is **TBD** (open-ended until set).
2. **Daily quests:** **the same 3 for everyone.**
3. **Local play:** every phone earns XP for its own Game Center player. Two phones playing each other locally both get XP.
4. **Season 0 starts Mon 2026-12-07.**
5. **Cheating:** client-side XP is fine for now (daily XP sanity cap, only computed totals submitted).
6. **Leaderboards:** a **global** daily-challenge leaderboard, **friend** leaderboards everywhere, and **friend record holders** (§6.1).

---

## Sources
- Fortnite dailies stack to 3 and one swap a day: gamewith.net/fortnite/article/show/216 · Epic help "How to earn XP" (daily/weekly reset, Supercharged XP): epicgames.com/help/…/how-to-earn-xp-in-fortnite-a17775130 · daily XP raised 30k→45k mid-season: gamespot.com/articles/fortnite-xp-gains-increased-for-the-fourth-time-in-two-weeks/1100-6497040/ · Ch6 "levelling is a chore" backlash: gamesradar.com (fortnite players lament…)
- Season length / calibration: create.roblox.com/docs/production/game-design/season-pass-design · foxdata.com/en/glossary/battle-pass/
- Rising-curve complaints: forums.ea.com (Battlefield 2042 Season 6 battle pass discussion)
- Streaks: blog.duolingo.com/how-duolingo-streak-builds-habit · blog.duolingo.com/improving-the-streak
- Switch Sports Pro League: dotesports.com/general/news/nintendo-switch-sports-ranked-explained · samurai-gamers.com/nintendo-switch-sports/pro-league-mode-guide/
- Game Center leaderboards (recurring 5 min–30 days, can't delete, 100/500 limits): developer.apple.com/help/app-store-connect/configure-game-center/manage-leaderboards · developer.apple.com/jp/help/app-store-connect/reference/game-center/game-center-properties/
- Game Center challenges (iOS 26): developer.apple.com/documentation/gamekit/gkchallengedefinition · developer.apple.com/forums/thread/801034
- Saved games tied to iCloud, not Game Center: developer.apple.com/library/archive/…/SavedGames.html · CloudKit data surviving reinstall: developer.apple.com/forums/thread/755901

---

## 11. Built 12-05 (part 2: head-to-head + leaderboards, uncommitted)

**Head-to-head** (`GolfArcade/Progress/Rivals.swift`, `SeasonProfile.rivals`)
- One hook for all three sports: the network "result" packet every phone gets (`MultiplayerService.resultListeners["rivals"]`).
- Each phone's hello now carries its Game Center teamPlayerID (`MultiplayerParticipant.gcID`). The transports' own ids differ (a launch UUID nearby, gamePlayerID online), so this is what keys a rival.
- Who counts as an opponent:
  - Tennis: the other side (`seat % 2`). A teammate is not an opponent.
  - Golf: every pair, by total. A DNF loses to anyone who finished.
  - Bowling: the winner beat everyone (the packet has no other places).
- Bots, guests, cast screens, spectators and signed-out players never count.
- Idempotent: match id + opponent, kept in `h2hSeen`. The tally is per install, like XP, so phones merge without doubling.
- Tags: Rival / Nemesis / On a heater / You own them / Owns you. Form: last 10.
- Daily H2H: `Leaderboards.settleDailyH2H` reads yesterday's Daily Hole in One occurrence, friends only, once a day. It counts W/L/T as sport "daily".
- Post-game: "You now lead Sam 8–4" plus any NEW FRIEND RECORD line, under the results sheet (`PostGameTV`, `Leaderboards.postGameNote`).

**Boards** (`GolfArcade/Progress/Leaderboards.swift`)
- Every ID uses the `motionsports.` prefix (e.g. `motionsports.tennis.wins`, `motionsports.golf.best.cliffside`).
- Golf best per course: the 3 real courses (cliffside, wildisles, magma), sent as 1000 + to par (LOW order in ASC).
- Stats submit after each game in `ProfileStore.push → submitStats`. Unchanged values are skipped. Recurring boards resend each day.
- New stored stats:
  - `dayXP`, `dailyXP`, `holeInOneScores` (season);
  - `golfBest`, `tennisWins` (career).
- Every profile field is now decoded "if present", so older saves still read.

**TV** (`MenuHud.Boards.cs`)
- PLAY → Daily Challenges → **LEADERBOARDS**. It replaces the old WORLD LEADERBOARD entry; the world daily board is still reached from the Hole in One entry once played.
- Tabs: Daily · Weekly · Season · All-time · Sport · Friend Records · Rivals. Plus FRIENDS/WORLD/AROUND ME and NEXT BOARD.
- The phone owns state and text: `menuBoardTab` / `Scope` / `Next` / `Load` / `Open` → `menuBoardState`.

**Tests**
- `RivalsLeaderboardsTests`: 8, all pass.
- `SeasonProgressTests`: 11, all pass.
- Unity runtime compiles (`Unity/Tools/check.sh`). The EditMode test assembly has an existing, unrelated error: `HeroClearanceTests` `Fingerprint`.

**Not done**
- The push to the old record holder ("Adnan broke your record") needs a server.
- The versus-card H2H line in the TV lobby (`Rivals.versusLine` is ready).
- Banners/badges drawn in Unity rows (art is in the mockup only).
- The Unity menu was not run on device.

**Adnan (App Store Connect):** create every board in the §6 table with the `motionsports.` prefix:
- `daily.quests`: recurring 1 day.
- `weekly.xp`: recurring 7 days, Mon 00:00 ET.
- `golf.best.*`: low order.
- All the rest: classic, high.

---

## 12. Visual & UI Redesign (12-05)

- **Aligned to refined MotionSports brand direction** (`ArtDir/ui/brand-sculpted-2026-11-15/`): deep coastal navy `#061A4B`, warm cream `#FFF6E5`, signature gold `#F5C542`, real `Kanit` + `Inter` typography, zero system emoji (custom geometric SVG icons), zero crude clip-art.
- **12 Machined Athletic Level Badges + Compact LOD:** redesigned in `season-flair.html` and exported as 22 transparent 256×256 PNG sprites (`Unity/Assets/Resources/Flair/Badges/tier_0..10[_sm].png`), with compact small-size LOD automatically stripping micro-ornaments at ≤44 px.
- **14 Bespoke Soft-3D Coastal Banners:** 6 Season 0 ("First Serve") + 8 Evergreen plates in `art/assets/` and focal-cropped 768×192 Unity strips in `Unity/Assets/Resources/Flair/Banners/`.
- **7 Retina Proof Boards:** rendered and verified in `work/season-progression-1205/art/proof/` (mirrored to `ArtDir/ui/season-progression/proof/`), including the full 16:9 TV Leaderboards screen, Daily Challenges + Season 0 Milestone Track, and Locker → Card + Post-Game TV moments.
- **Live Game Wiring:**
  - New `GolfArcade/Progress/FlairCatalog.swift` (catalog, auto-unlocks, SwiftUI `LevelBadgeView` & `PostGameFlairCallout`).
  - `ProfileStore.rerollQuest(id:)` wired end-to-end from TV `REROLL QUEST` button (`MenuHud.Daily.cs` → `menuQuestReroll` → `HubSession.swift`).
  - `Leaderboards.swift` `BoardRowOut` enriched with `level`, `stars`, `tier`, `banner`, `tag`, `form`, `crown`, `trophy`.
  - New `Unity/Assets/Scripts/Hub/Menu/MenuHud.Flair.cs` + redesigned `MenuHud.Boards.cs` (frosted navy card, scope pills, real banner strips, level medallions, gold rail, rich-text W/L form) and `MenuHud.Daily.cs` (quest cards with progress rails, cream+gold Sweep bar, reroll action, bespoke Hole in One banner).
  - `PostGameTV.swift` upgraded with `LevelBadgeView` in the XP bar and sleek gold-rail `PostGameFlairCallout`.

## 13. Royal Blue implementation + Progression tab (12-05, part 3)
Selected design from `work/Progression Designs/` (Royal Blue Ticket Stubs + 20 Match Tickets) is now in the game; the older
machined badges / coastal banners are replaced (moved to `work/season-progression-1205/replaced-flair-art-older-style/`).
- **Art:** iOS `GolfArcade/Resources/Flair/flair-badge-<stop>[-compact].png` + `flair-ticket-<id>.png`; Unity
  `Resources/Flair/Badges/tier_<0..10>[_sm].png` + `Banners/<id>.png`. Numbers and ticket words are live text.
- **FlairCatalog.swift:** Royal tiers (Rookie … Champion, per-tier number colours), 20 tickets, legacy id map (old `s0-*`/`ever-*`
  ids in iCloud profiles migrate on load), `LevelBadgeView` (sprite + numeral at 35 %/50 %, compact < 48 pt, ★ chip),
  `TicketBannerView`, `RoyalXPRail`, `AnimatedXPAward` (165 ms full-bar hold, 320/510 ms badge pop, multi-level carry, Reduced Motion = end state),
  `PostGameFlairCallout` as NEW FRIEND RECORD / RIVAL UPDATE rows.
- **New unlocks:** Year on Fire (365 streak), Golden Set (won without dropping a game, ≥6 games), Albatross (Unity golf stats now send
  `albatrosses`), Giant Slayer (hello carries `level`; win vs 30+ higher), Daily Top 1 % (yesterday's world board, ≥100 players),
  Club Favorite (#1 among friends on 10 days, `career.friendsFirst`). Season Top 1 % waits for a season end.
- **Surfaces:** Home profile pill (badge + 10-segment meter, 460 ms reveal), phone results card, phone controller XP stage,
  TV post-match XP sheet (season card + breakdown + Total + callout rows).
- **PROGRESSION tab** (Adnan 12-05): top bar is now PLAZA · PROGRESSION · LOCKER · SHOP · FEEDBACK. `MenuHud.Progress.cs`: season card,
  11-stop badge track, LEADERBOARDS / DAILY CHALLENGES, Match Tickets (Season 0 prints / Feats; select an unlocked one to equip).
  Phone side `ProgressionMenu.swift` (`menuProgress` / `menuFlairEquip` → `menuProgressState`).
- **Click your character:** the emote picker now ends in a gold `LV 48 · PROGRESSION ›` button that goes to the tab; your level shows on
  the name chip (`LV 48 · ADNAN`) and as a Ticket Stub badge on your plate over your hero.
- Proof: `work/season-progression-1205/proof-progress-tab/`. Capture: PlayMode `MenuProgressCapture` (MP_OUT), stills `ProgressionRenderProof` (TEST_RUNNER_PROOF_OUT).
