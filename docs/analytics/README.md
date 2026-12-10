# App analytics and the live dashboard

The app records anonymous usage events (which sports are played and for how long, how matches load and end, online
matches, errors and crashes, phone performance, menus, gear and settings). The events go to a Supabase table. A live
dashboard in claude.ai reads that table.

## Where things are

| Piece | Location |
|---|---|
| Sending code | `GolfArcade/Onboarding/Analytics.swift` (`Analytics.track`, `Analytics.error`, `Analytics.screen`, `FrameMeter`, MetricKit crash reports) |
| Match / play-time events | `GolfArcade/Unity/SportsSession.swift` (search for `Analytics.`) |
| Online / party events | `GolfArcade/Multiplayer/MultiplayerService.swift` |
| Opt-out toggle | Party settings › Diagnostics › "Share anonymous usage data" (`PartySettingsView.swift`) |
| Privacy manifest | `GolfArcade/PrivacyInfo.xcprivacy` (product interaction, crash, performance and diagnostic data; not linked to the user, no tracking) |
| Database table | Supabase project `nbzoipxipqpeivqsfflh`, table `public.motionsports_events`. The schema is in [`supabase/motionsports_events.sql`](supabase/motionsports_events.sql) |
| Dashboard | https://claude.ai/artifact/J54dgmtRHwmeLtUPNdMVB3. Its source is in [`dashboard/`](dashboard) |

## How events are sent

- `Analytics.track("name", ["key": "value"])` writes a line to the on-phone diagnostics log and queues the event.
- The queue holds up to 500 events and is saved to `Caches/analytics-queue.json`. It sends every 30 s, once 25 events are
  queued, and when the app goes to the background.
- Each event becomes one row: `{client_user, session_id, type, test_mode, app_version, payload}`.
  - `client_user` is a salted SHA-256 of a random install ID, so it is never a name or Game Center ID.
  - `payload` holds the event's own keys plus the device model, OS, app version, `session_seconds` and `tv_connected`.
- Debug and simulator builds set `test_mode = true`. TestFlight and App Store builds set it to `false`.
- The app uses the Supabase **publishable** key, which is meant to be in client apps. Row-level security lets that key
  only insert rows: it can't read, change or delete them.
- TelemetryDeck is wired up as a second destination but is off while `Telemetry.appID` is `""`. Paste an app ID there to
  turn it on.
- When the player turns sharing off, nothing is queued or sent.

### Main event names

| Area | Events |
|---|---|
| Sessions | `TelemetryDeck.Session.started`, `session_start`, `app_foreground`, `app_background`, `TelemetryDeck.Acquisition.newInstallDetected`, `settings` |
| Matches | `match_start`, `match_loaded`, `match_finish`, `match_end` (`finished`/`loaded` tell a quit from a finish), `match_exit_tapped`, `play_time` (seconds, per sport, paused in the background) |
| Results | `golf_round_done`, `bowling_game_done`, `tennis_stats`, `hole_in_one_done` |
| Setup | `tv_required`, `setup_stage` (scan / timing / ready / playing), `timing_check`, `first_play` |
| Performance | `match_performance` (avg_fps, hitches_per_min = frames over 50 ms, thermal_max; from 12-07 also the game's own count of why: unity_stalls, stall_scripts/physics/animation/render/gpu_wait/other/outside, stall_gc, stall_worst_ms, stall_at = game moments, gc_per_min, cpu_ms, gpu_ms, mem_peak_mb), `thermal_state`, `memory_warning`, `daily_metrics` |
| Online | `quick_match_search/found/failed`, `party_lobby_created`, `party_joined`, `party_leave`, `party_peer_dropped/back`, `invite_sent/accepted`, `invite_friends_opened` |
| Errors | `TelemetryDeck.Error.occurred` with `id` = `match_load_failed`, `unity_error`, `multiplayer_error`, `app_crash`, `app_hang`, … |
| Menus and progress | `TelemetryDeck.Navigation.pathChanged`, `gear_equipped`, `xp_awarded`, `level_up` |

## Running the dashboard

1. Open https://claude.ai/artifact/J54dgmtRHwmeLtUPNdMVB3 while signed in to the claude.ai account that owns it.
2. When asked, connect the **Supabase** connector, using a Supabase account that can open project
   `nbzoipxipqpeivqsfflh`. Every panel runs its SQL live through the connector's `execute_sql`, so the numbers are
   current whenever the page loads. Reload the page to refresh.
3. To share it, use the artifact's Share button in claude.ai. Viewers need their own Supabase connector with access to
   the project, because the queries run as the viewer.

The dashboard covers the last 30 days. It shows daily players and sessions, retention, matches and play time per sport,
the setup and onboarding funnels, performance per phone model, skill averages, online quality, daily modes, gear,
settings, errors, screens and app versions. Test builds are included. The "test share" figure shows how much of the
data comes from them.

### Rebuilding or editing the dashboard

It is a claude.ai "Data" (dashboard) artifact, and its whole definition is in `dashboard/`:

- `dashboard/index.html` is the page: layout, charts and the in-page `dash.calc` calculations.
- `dashboard/datasets/<id>.json` holds one live query each: `{"source": {"kind": "call", "connector": "Supabase",
  "tool": "execute_sql", "args": {"project_id": …, "query": …}}}`.
- `dashboard/meta.json` holds the title.

To change it, ask Claude Code (with the Artifact tools) to edit the artifact. To make a copy, ask it to create a new
Dashboard artifact from these files: store each dataset document under `datasets/`, the page under `files/index.html`,
and the meta under `dash/meta`.

### Querying directly

Use the Supabase SQL editor for the project, or the Supabase MCP `execute_sql` tool. For example:

```sql
-- minutes played per sport, last 7 days (real players only)
select payload->>'sport' as sport, round(sum((payload->>'seconds')::numeric)/60, 1) as minutes,
       count(distinct client_user) as players
from public.motionsports_events
where type = 'play_time' and not test_mode and received_at > now() - interval '7 days'
group by 1 order by 2 desc;
```

## Setting up a new Supabase project

1. Run `supabase/motionsports_events.sql` in the new project.
2. Put the project URL and its publishable key in `Telemetry.supabaseURL` / `Telemetry.supabaseKey` in `Analytics.swift`.
3. Change `project_id` in every `dashboard/datasets/*.json`, then republish the dashboard.

## Known gaps

- Golf per-shot grades stay inside Unity and don't reach the app yet.
- TestFlight installs (including the developers' phones) report `test_mode = false`, so they count as real players.
- `match_performance` measures main-thread frame gaps from the app side. Unity's own frame log (`-benchGolf` /
  `-benchTennis` launch arguments) gives the detailed breakdown.
