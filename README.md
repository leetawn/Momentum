# Momentum

An energy-first task management, smart recommendation, focus studio, and progress analytics web app built with **Blazor Interactive Server (.NET 10)**, **Tailwind CSS v4**, and **Supabase Postgres**.

Instead of organizing tasks solely by priority, **Momentum** tracks **Energy Level**, **Estimated Time**, and **Mental Effort**, then matches your next task or time-boxed playlist to how you actually feel.

## Core Features

- **Landing & Editorial Overview (`/`):** Clean, distraction-free entry page with an interactive `Energy Alignment` hero preview and prominent `Log in` / `Sign up` flows.
- **Authentication (`/login`, `/register`):** Cookie-backed accounts (`Momentum.Auth`) with PBKDF2-SHA256 password hashing, optional 14-day persistence, password visibility toggles, and real-time validation.
- **Dashboard & Time-Boxed Playlists (`/dashboard`):** Onboarding quick-start card for new accounts, energy/time/effort check-in bar, scored **Single Next Step** recommendations, and **Fill Window** task playlists.
- **Tasks & Energy Board (`/tasks`):** Inline quick-add bar, batch brain-dump parser (multi-line capture with automatic duration, category, energy, and effort inference), overdue task detection with 1-click roll-to-today, slide-over task & subtask inspector (`TaskDrawer`) with smart micro-step suggestions, collapsible energy-grouped list, 3-column energy board, and multi-axis filters.
- **Focus Studio & Spotify Focus Player (`/focus`):** Circular countdown dial, break mode, multi-texture Web Audio soundscapes (`Brown`, `Rain`, `Pad`) with volume slider, Spotify focus dock with energy-matched presets and custom playlist links saved per user in Supabase, persistent floating mini-player across all pages, live step checklist, queue management, Distraction Parking Lot capture, and 1-tap post-session energy reflections.
- **Progress & Rhythm (`/progress`):** 7-day consistency bar chart, focus streak counter, time-of-day focus distribution, energy mix bar, peak window analytics, recent energy reflections, daily focus logs, and CSV report export.
- **Command Palette & Settings (`Ctrl+K`, `/settings`):** Quick jump/create palette, profile display name editing, and daily focus target configuration.

## Architecture & Security

- **UI / Services / Models separation:** Razor components under `Components/` delegate all data and auth operations to interfaces `IAuthService` and `ITaskRepository` with strongly typed models under `Models/`.
- **Supabase Postgres Persistence & RLS:** `PostgresDatabase`, `PostgresAuthService`, and `PostgresTaskRepository` persist `app_users`, `tasks`, `subtasks`, and `focus_sessions` in Supabase Postgres. Startup schema setup applies `supabase/schema.sql`, enables Row-Level Security (`RLS`) across all tables, revokes `anon` access to `app_users`, and binds session context `app.current_user_id` on every user-scoped connection.
- **No Committed Secrets:** Connection strings and keys are loaded strictly from `dotnet user-secrets` (`ConnectionStrings:Supabase`) or environment variables (`SUPABASE_DB_URL`, `SUPABASE_URL`, `SUPABASE_ANON_KEY`). `SupabaseOptions` validates that configured client keys are public `anon` keys rather than `service_role` keys.

## Running Locally

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js](https://nodejs.org/) (for Tailwind CSS v4 CLI)

### Setup

```bash
npm install
dotnet user-secrets set "ConnectionStrings:Supabase" "postgresql://postgres:YOUR_PASSWORD@db.YOUR_PROJECT_REF.supabase.co:5432/postgres"
dotnet run --launch-profile https
```

When no Postgres connection string is configured, Momentum falls back automatically to `InMemoryAuthService` and `InMemoryTaskRepository` for offline testing.

## Production Deployment (Docker / Render / Railway)

Momentum includes a multi-stage `Dockerfile` (building Tailwind CSS v4 and .NET 10), `render.yaml`, and a `/healthz` endpoint:

1. Push this repository to GitHub (`main`).
2. Create a Docker Web Service on **Render** (`render.yaml`) or **Railway** connected to the repository.
3. Configure environment variables in the host dashboard (do not commit them):
   - `ASPNETCORE_ENVIRONMENT=Production`
   - `SUPABASE_DB_URL=postgresql://postgres:YOUR_PASSWORD@db.YOUR_PROJECT_REF.supabase.co:5432/postgres` (or use the Supabase Session Pooler URI)
   - `SUPABASE_URL=https://YOUR_PROJECT_REF.supabase.co`
   - `SUPABASE_ANON_KEY=YOUR_PUBLIC_ANON_KEY`
4. Set health check path to `/healthz` (`200 OK` verifies database connectivity). Note that `PostgresDatabase` automatically routes through Supabase's IPv4 Supavisor pooler (`5432`) if direct IPv6 is unavailable inside container hosts.
