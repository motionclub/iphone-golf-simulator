-- MotionSports analytics table (Supabase project nbzoipxipqpeivqsfflh, migration "motionsports_events", 2026-11-30).
-- The app may only INSERT, using the publishable key. Reading needs the dashboard (Supabase connector) or the SQL editor.
create table public.motionsports_events (
  id bigint generated always as identity primary key,
  received_at timestamptz not null default now(),
  client_user text not null check (char_length(client_user) <= 80),
  session_id text not null check (char_length(session_id) <= 80),
  type text not null check (char_length(type) between 1 and 100),
  payload jsonb not null default '{}'::jsonb check (pg_column_size(payload) < 16384),
  test_mode boolean not null default false,
  app_version text check (char_length(app_version) <= 40)
);
comment on table public.motionsports_events is 'MotionSports app analytics events (anonymous; insert-only from the app).';
create index motionsports_events_received_at on public.motionsports_events (received_at desc);
create index motionsports_events_type on public.motionsports_events (type, received_at desc);
alter table public.motionsports_events enable row level security;
revoke all on public.motionsports_events from anon, authenticated;
grant insert (client_user, session_id, type, payload, test_mode, app_version) on public.motionsports_events to anon;
create policy "app can add events" on public.motionsports_events for insert to anon with check (true);
