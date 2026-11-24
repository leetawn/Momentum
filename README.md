# Momentum

An energy-first task management, smart recommendation, focus timer, and daily progress app built with **Blazor (.NET 10)** and **Tailwind CSS v4**.

Instead of organizing tasks solely by priority, **Momentum** lets you categorize tasks by **Energy Level**, **Available Time**, and **Mental Effort**, then recommends what to work on right now based on how you feel.

## Features

- **Energy & Time Check-In (`/`):** Select your current energy level (Low, Medium, High), available time window (15–90 min), and optional mental effort preference.
- **Smart Task Recommendation Engine:** Ranks active tasks with a 0–100% match score and human-friendly explanations based on energy fit, time window utilization, mental effort alignment, and due dates.
- **Task Management & Energy-Based Filters (`/tasks`):** Quick-capture bar, full Create/Edit modal, completion toggles, and multi-axis filtering by Energy Level, Max Time, Mental Effort, Status, and search query.
- **Focus Timer (`/focus` & Dashboard widget):** Circular SVG progress ring, duration presets (15/25/45/60m), task-linked sprints, live sidebar mini-timer, and one-click session logging + task completion.
- **Daily Progress Chart (`/progress` & Dashboard widget):** Pure SVG hourly focus bar chart color-coded by energy level, daily focus goal tracking, KPI cards, and an Energy Mix breakdown bar.

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js](https://nodejs.org/) (for Tailwind CSS v4 CLI)

### Run Locally

```bash
npm install
dotnet run
```

`dotnet build` / `dotnet run` automatically compiles Tailwind CSS (`Styles/app.css` -> `wwwroot/css/tailwind.css`).

## Supabase Integration (Ready for Next Phase)

Data persistence is abstracted behind [`Services/ITaskRepository.cs`](Services/ITaskRepository.cs). Currently, [`Services/InMemoryTaskRepository.cs`](Services/InMemoryTaskRepository.cs) provides pre-seeded sample tasks and focus sessions.

To connect Supabase later:
1. Add the `Supabase` NuGet package.
2. Implement `SupabaseTaskRepository : ITaskRepository`.
3. Swap the registration in [`Program.cs`](Program.cs).
