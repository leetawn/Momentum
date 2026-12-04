-- Momentum Supabase Postgres Schema & Row-Level Security (RLS)
-- Apply this script in your Supabase SQL Editor when connecting Supabase Auth and Postgres.

create extension if not exists "pgcrypto";

-- 1. User Profiles (synced with auth.users)
create table if not exists public.profiles (
    id uuid primary key references auth.users (id) on delete cascade,
    email text not null,
    full_name text not null default '',
    daily_goal_minutes integer not null default 120 check (daily_goal_minutes between 30 and 480),
    created_at timestamptz not null default now()
);

alter table public.profiles enable row level security;

create policy "Users can view their own profile"
    on public.profiles for select
    using (auth.uid() = id);

create policy "Users can update their own profile"
    on public.profiles for update
    using (auth.uid() = id);

-- Trigger to provision profile automatically on Supabase Auth signup
create or replace function public.handle_new_user()
returns trigger
language plpgsql
security definer set search_path = public
as $$
begin
    insert into public.profiles (id, email, full_name)
    values (
        new.id,
        coalesce(new.email, ''),
        coalesce(new.raw_user_meta_data ->> 'full_name', '')
    );
    return new;
end;
$$;

drop trigger if exists on_auth_user_created on auth.users;
create trigger on_auth_user_created
    after insert on auth.users
    for each row execute procedure public.handle_new_user();

-- 2. Tasks
create table if not exists public.tasks (
    id uuid primary key default gen_random_uuid(),
    user_id uuid not null references auth.users (id) on delete cascade,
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

alter table public.tasks enable row level security;

create policy "Users manage their own tasks"
    on public.tasks for all
    using (auth.uid() = user_id)
    with check (auth.uid() = user_id);

-- 3. Subtasks / Micro-steps
create table if not exists public.subtasks (
    id uuid primary key default gen_random_uuid(),
    task_id uuid not null references public.tasks (id) on delete cascade,
    user_id uuid not null references auth.users (id) on delete cascade,
    title text not null,
    is_completed boolean not null default false,
    sort_order integer not null default 0
);

create index if not exists idx_subtasks_task on public.subtasks (task_id);

alter table public.subtasks enable row level security;

create policy "Users manage their own subtasks"
    on public.subtasks for all
    using (auth.uid() = user_id)
    with check (auth.uid() = user_id);

-- 4. Focus Sessions
create table if not exists public.focus_sessions (
    id uuid primary key default gen_random_uuid(),
    user_id uuid not null references auth.users (id) on delete cascade,
    task_id uuid null references public.tasks (id) on delete set null,
    task_title text not null,
    duration_minutes integer not null check (duration_minutes > 0),
    energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
    is_break boolean not null default false,
    completed_at timestamptz not null default now()
);

create index if not exists idx_focus_sessions_user_date on public.focus_sessions (user_id, completed_at desc);

alter table public.focus_sessions enable row level security;

create policy "Users manage their own focus sessions"
    on public.focus_sessions for all
    using (auth.uid() = user_id)
    with check (auth.uid() = user_id);
