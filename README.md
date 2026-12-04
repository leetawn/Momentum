# Momentum

An energy-first task management, smart recommendation, focus studio, and progress analytics app built with **Blazor (.NET 10)** and **Tailwind CSS v4**.

Instead of organizing tasks solely by priority, **Momentum** lets you categorize tasks by **Energy Level**, **Estimated Time**, and **Mental Effort**, then recommends what to work on right now based on how you feel.

## Features

- **Product Landing Page (`/`):** Minimalist overview with a live interactive recommendation and time-boxed playlist preview, plus one-click demo access.
- **Authentication (`/login`, `/signup`):** Cookie-backed sign in, registration, demo workspace (`demo@momentum.app` / `momentum123`), and sign out with protected workspace routes.
- **Command Palette (`Ctrl+K` / `Cmd+K`):** Jump between views, switch your current energy state, start a 5-minute recovery break, search tasks, or quick-create tasks from anywhere.
- **Dashboard & Time-Boxed Playlist (`/dashboard`):** Check in with your current energy, available time (15 to 90 min), and mental effort. Choose between **Single Next Step** or **Fill Window** playlist mode with a proportional timeline bar.
- **Slide-Over Task Inspector & Subtasks:** Click any task to open the right-hand inspector drawer to edit properties and manage micro-steps/subtasks.
- **Grouped List & Energy Columns (`/tasks`):** Switch between collapsible energy-grouped lists and a 3-column energy board with one-click energy shifting and multi-axis filters.
- **Focus Studio (`/focus`):** Circular progress dial with `Focus Block` and `Recovery Break` modes, built-in WebAudio **Brown Noise** ambient sound, completion chime, live subtask checklist, session queue, and **Distraction Parking Lot** capture.
- **7-Day Progress & Rhythm (`/progress`):** Configurable daily focus goal (90 to 240 min), 7-day consistency bar chart with target line, today's time-of-day rhythm chart, peak focus window detection, and energy distribution.
- **Account & Provider Settings (`/settings`):** Update your display name, adjust your default daily focus goal, inspect Supabase connection readiness, and manage your session.

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js](https://nodejs.org/) (for Tailwind CSS v4 CLI)

### Run Locally

```bash
npm install
dotnet run --launch-profile https
```

`dotnet build` / `dotnet run` automatically compiles Tailwind CSS (`Styles/app.css` to `wwwroot/css/tailwind.css`).

## Supabase Integration (Ready for Next Phase)

User authentication and data persistence are abstracted behind [`Services/IAuthService.cs`](Services/IAuthService.cs) and [`Services/ITaskRepository.cs`](Services/ITaskRepository.cs) with per-user `UserId` isolation already enforced across tasks, subtasks, focus sessions, and daily goals.

To connect Supabase:
1. Run [`supabase/schema.sql`](supabase/schema.sql) in the Supabase SQL Editor to create `profiles`, `tasks`, `subtasks`, `focus_sessions`, and Row-Level Security (`RLS`) policies.
2. Add your project credentials in [`appsettings.json`](appsettings.json) under `Supabase:Url` and `Supabase:AnonKey`.
3. Add the `Supabase` NuGet package, implement `SupabaseAuthService : IAuthService` and `SupabaseTaskRepository : ITaskRepository`, and swap their registrations in [`Program.cs`](Program.cs).
