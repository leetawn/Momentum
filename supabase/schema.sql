-- Momentum Supabase Postgres Schema
-- Auto-created at startup when ConnectionStrings:Supabase is configured.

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
