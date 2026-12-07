-- Momentum Supabase Postgres Schema & Row-Level Security (RLS)
-- Automatically created and verified at startup when ConnectionStrings:Supabase / SUPABASE_DB_URL is configured.

create table if not exists public.app_users (
    id uuid primary key,
    email text not null unique,
    full_name text not null default '',
    password_hash text not null,
    daily_goal_minutes integer not null default 120 check (daily_goal_minutes between 30 and 480),
    created_at timestamptz not null default now()
);

create table if not exists public.tasks (
    id uuid primary key,
    user_id uuid not null references public.app_users (id) on delete cascade,
    title text not null,
    description text not null default '',
    energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
    estimated_minutes integer not null default 30 check (estimated_minutes between 1 and 480),
    mental_effort smallint not null default 2 check (mental_effort in (1, 2, 3)),
    category text not null default 'Work',
    is_completed boolean not null default false,
    focus_minutes_spent integer not null default 0,
    due_date date null,
    created_at timestamptz not null default now(),
    completed_at timestamptz null
);

create index if not exists idx_tasks_user_completed on public.tasks (user_id, is_completed);

create table if not exists public.subtasks (
    id uuid primary key,
    task_id uuid not null references public.tasks (id) on delete cascade,
    user_id uuid not null references public.app_users (id) on delete cascade,
    title text not null,
    is_completed boolean not null default false,
    sort_order integer not null default 0
);

create index if not exists idx_subtasks_task on public.subtasks (task_id);

create table if not exists public.focus_sessions (
    id uuid primary key,
    user_id uuid not null references public.app_users (id) on delete cascade,
    task_id uuid null references public.tasks (id) on delete set null,
    task_title text not null,
    duration_minutes integer not null check (duration_minutes > 0),
    energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
    is_break boolean not null default false,
    completed_at timestamptz not null default now()
);

create index if not exists idx_focus_sessions_user_date on public.focus_sessions (user_id, completed_at desc);

create table if not exists public.saved_playlists (
    id uuid primary key,
    user_id uuid not null references public.app_users (id) on delete cascade,
    name text not null,
    spotify_embed_url text not null,
    energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
    created_at timestamptz not null default now()
);

create index if not exists idx_saved_playlists_user on public.saved_playlists (user_id, created_at desc);

create table if not exists public.energy_checkins (
    id uuid primary key,
    user_id uuid not null references public.app_users (id) on delete cascade,
    energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
    note text not null default '',
    recorded_at timestamptz not null default now()
);

create index if not exists idx_energy_checkins_user_date on public.energy_checkins (user_id, recorded_at desc);

-- Row-Level Security (RLS)
alter table public.app_users enable row level security;
alter table public.tasks enable row level security;
alter table public.subtasks enable row level security;
alter table public.focus_sessions enable row level security;
alter table public.saved_playlists enable row level security;
alter table public.energy_checkins enable row level security;

-- Prevent unauthenticated PostgREST anon access to user accounts & password hashes
do $$
begin
    if exists (select 1 from pg_roles where rolname = 'anon') then
        revoke all on table public.app_users from anon;
    end if;
    if exists (select 1 from pg_roles where rolname = 'authenticated') then
        revoke all on table public.app_users from authenticated;
    end if;
end
$$;

drop policy if exists "app_users_select_own" on public.app_users;
create policy "app_users_select_own"
    on public.app_users for select
    using (id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

drop policy if exists "app_users_update_own" on public.app_users;
create policy "app_users_update_own"
    on public.app_users for update
    using (id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
    with check (id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

drop policy if exists "tasks_manage_own" on public.tasks;
create policy "tasks_manage_own"
    on public.tasks for all
    using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
    with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

drop policy if exists "subtasks_manage_own" on public.subtasks;
create policy "subtasks_manage_own"
    on public.subtasks for all
    using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
    with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

drop policy if exists "focus_sessions_manage_own" on public.focus_sessions;
create policy "focus_sessions_manage_own"
    on public.focus_sessions for all
    using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
    with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

drop policy if exists "saved_playlists_manage_own" on public.saved_playlists;
create policy "saved_playlists_manage_own"
    on public.saved_playlists for all
    using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
    with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

drop policy if exists "energy_checkins_manage_own" on public.energy_checkins;
create policy "energy_checkins_manage_own"
    on public.energy_checkins for all
    using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
    with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));
