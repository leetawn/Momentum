using Momentum.Models;

namespace Momentum.Services;

public class InMemoryTaskRepository : ITaskRepository
{
    private readonly Lock _lock = new();
    private readonly List<TaskItem> _tasks;
    private readonly List<FocusSession> _sessions;

    public int DailyGoalMinutes { get; private set; } = 120;

    public event Action? OnDataChanged;

    public InMemoryTaskRepository()
    {
        var today = DateTime.Today;
        var now = DateTime.Now;

        _tasks =
        [
            new TaskItem
            {
                Title = "Design Supabase database schema and RLS policies",
                Description = "Define tables for tasks, energy check-ins, and focus sessions with row-level security.",
                EnergyLevel = EnergyLevel.High,
                EstimatedMinutes = 60,
                MentalEffort = MentalEffort.Deep,
                Category = TaskCategory.Work,
                DueDate = today.AddDays(1),
                CreatedAt = today.AddHours(8),
                Subtasks =
                [
                    new SubtaskItem { Title = "Draft tasks and focus_sessions SQL tables", IsCompleted = true },
                    new SubtaskItem { Title = "Add row-level security policies per user_id", IsCompleted = false },
                    new SubtaskItem { Title = "Verify composite index on completed_at", IsCompleted = false }
                ]
            },
            new TaskItem
            {
                Title = "Draft weekly project status update",
                Description = "Summarize key milestones, blockers, and next week priorities for the team.",
                EnergyLevel = EnergyLevel.Medium,
                EstimatedMinutes = 25,
                MentalEffort = MentalEffort.Moderate,
                Category = TaskCategory.Work,
                DueDate = today,
                CreatedAt = today.AddHours(8.5),
                Subtasks =
                [
                    new SubtaskItem { Title = "Pull completed sprint tickets", IsCompleted = true },
                    new SubtaskItem { Title = "Highlight open risks and blockers", IsCompleted = false }
                ]
            },
            new TaskItem
            {
                Title = "Clear inbox and archive resolved threads",
                Description = "Triage unread messages and flag anything needing a longer reply.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 15,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Admin,
                DueDate = today,
                CreatedAt = today.AddHours(9)
            },
            new TaskItem
            {
                Title = "Refactor recommendation scoring algorithm",
                Description = "Fine-tune weights for energy match, time window fit, and mental fatigue protection.",
                EnergyLevel = EnergyLevel.High,
                EstimatedMinutes = 45,
                MentalEffort = MentalEffort.Deep,
                Category = TaskCategory.Work,
                DueDate = today.AddDays(2),
                CreatedAt = today.AddHours(9.2),
                Subtasks =
                [
                    new SubtaskItem { Title = "Audit edge cases when available minutes < 15", IsCompleted = false },
                    new SubtaskItem { Title = "Validate playlist greedy packing weights", IsCompleted = false }
                ]
            },
            new TaskItem
            {
                Title = "Watch 20-min Blazor render modes walkthrough",
                Description = "Take light notes on InteractiveServer vs InteractiveAuto patterns.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 20,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Learning,
                CreatedAt = today.AddHours(9.5)
            },
            new TaskItem
            {
                Title = "Review pull requests for UI components",
                Description = "Check accessibility, responsive spacing, and state updates on 2 open PRs.",
                EnergyLevel = EnergyLevel.Medium,
                EstimatedMinutes = 30,
                MentalEffort = MentalEffort.Moderate,
                Category = TaskCategory.Work,
                DueDate = today,
                CreatedAt = today.AddHours(10),
                Subtasks =
                [
                    new SubtaskItem { Title = "Verify keyboard focus rings on drawer", IsCompleted = false },
                    new SubtaskItem { Title = "Leave summary review comments", IsCompleted = false }
                ]
            },
            new TaskItem
            {
                Title = "10-minute stretching and hydration break",
                Description = "Step away from the screen, stretch shoulders and neck, refill water.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 10,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Health,
                CreatedAt = today.AddHours(10.5)
            },
            new TaskItem
            {
                Title = "Organize desktop and project bookmarks",
                Description = "Group design references and API docs into tidy folders.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 15,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Personal,
                CreatedAt = today.AddHours(11)
            },
            new TaskItem
            {
                Title = "Outline Q4 product roadmap ideas",
                Description = "Brainstorm energy analytics, calendar sync, and mobile quick-capture features.",
                EnergyLevel = EnergyLevel.Medium,
                EstimatedMinutes = 45,
                MentalEffort = MentalEffort.Deep,
                Category = TaskCategory.Work,
                CreatedAt = today.AddHours(11.5)
            },
            new TaskItem
            {
                Title = "Morning planning and energy check-in",
                Description = "Review calendar blocks and tag today's top tasks by energy and effort.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 15,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Personal,
                IsCompleted = true,
                FocusMinutesSpent = 15,
                CreatedAt = today.AddHours(8),
                CompletedAt = today.AddHours(8).AddMinutes(45)
            },
            new TaskItem
            {
                Title = "Implement Tailwind design tokens",
                Description = "Set up typography, color palette, and spacing scale for Momentum.",
                EnergyLevel = EnergyLevel.High,
                EstimatedMinutes = 45,
                MentalEffort = MentalEffort.Deep,
                Category = TaskCategory.Work,
                IsCompleted = true,
                FocusMinutesSpent = 45,
                CreatedAt = today.AddHours(9),
                CompletedAt = today.AddHours(10).AddMinutes(15)
            },
            new TaskItem
            {
                Title = "Reply to client feedback notes",
                Description = "Confirm timeline and share updated prototype screenshots.",
                EnergyLevel = EnergyLevel.Medium,
                EstimatedMinutes = 25,
                MentalEffort = MentalEffort.Moderate,
                Category = TaskCategory.Work,
                IsCompleted = true,
                FocusMinutesSpent = 25,
                CreatedAt = today.AddHours(11),
                CompletedAt = now.Hour >= 13 ? today.AddHours(13).AddMinutes(20) : today.AddHours(11).AddMinutes(40)
            }
        ];

        _sessions =
        [
            // Past 6 days so the 7-day consistency chart is immediately populated
            new FocusSession
            {
                TaskTitle = "Architecture specification review",
                DurationMinutes = 50,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-6).AddHours(10)
            },
            new FocusSession
            {
                TaskTitle = "Weekly inbox triage",
                DurationMinutes = 25,
                EnergyLevel = EnergyLevel.Low,
                CompletedAt = today.AddDays(-6).AddHours(14)
            },
            new FocusSession
            {
                TaskTitle = "Prototype data model in C#",
                DurationMinutes = 60,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-5).AddHours(9)
            },
            new FocusSession
            {
                TaskTitle = "Component layout exploration",
                DurationMinutes = 45,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-5).AddHours(15)
            },
            new FocusSession
            {
                TaskTitle = "API contract documentation",
                DurationMinutes = 40,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-4).AddHours(11)
            },
            new FocusSession
            {
                TaskTitle = "Deep focus sprint on state sync",
                DurationMinutes = 90,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-3).AddHours(10)
            },
            new FocusSession
            {
                TaskTitle = "Dependency cleanup and review",
                DurationMinutes = 30,
                EnergyLevel = EnergyLevel.Low,
                CompletedAt = today.AddDays(-3).AddHours(16)
            },
            new FocusSession
            {
                TaskTitle = "UI typography and spacing audit",
                DurationMinutes = 55,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-2).AddHours(11)
            },
            new FocusSession
            {
                TaskTitle = "Recommendation heuristic tuning",
                DurationMinutes = 60,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-1).AddHours(9)
            },
            new FocusSession
            {
                TaskTitle = "Team sync preparation notes",
                DurationMinutes = 35,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-1).AddHours(14)
            },
            // Today's sessions
            new FocusSession
            {
                TaskId = _tasks[9].Id,
                TaskTitle = _tasks[9].Title,
                DurationMinutes = 15,
                EnergyLevel = EnergyLevel.Low,
                CompletedAt = today.AddHours(8).AddMinutes(45)
            },
            new FocusSession
            {
                TaskId = _tasks[10].Id,
                TaskTitle = _tasks[10].Title,
                DurationMinutes = 45,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddHours(10).AddMinutes(15)
            },
            new FocusSession
            {
                TaskId = _tasks[11].Id,
                TaskTitle = _tasks[11].Title,
                DurationMinutes = 25,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = now.Hour >= 13 ? today.AddHours(13).AddMinutes(20) : today.AddHours(11).AddMinutes(40)
            }
        ];
    }

    public void SetDailyGoalMinutes(int minutes)
    {
        lock (_lock)
        {
            DailyGoalMinutes = Math.Clamp(minutes, 30, 480);
            NotifyChanged();
        }
    }

    public Task<IReadOnlyList<TaskItem>> GetTasksAsync()
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<TaskItem>>(_tasks.Select(t => t.Clone()).ToList());
        }
    }

    public Task<TaskItem?> GetTaskByIdAsync(Guid id)
    {
        lock (_lock)
        {
            return Task.FromResult(_tasks.FirstOrDefault(t => t.Id == id)?.Clone());
        }
    }

    public Task<TaskItem> AddTaskAsync(TaskItem task)
    {
        lock (_lock)
        {
            var copy = task.Clone();
            copy.Id = copy.Id == Guid.Empty ? Guid.NewGuid() : copy.Id;
            copy.CreatedAt = DateTime.Now;
            _tasks.Insert(0, copy);
            NotifyChanged();
            return Task.FromResult(copy.Clone());
        }
    }

    public Task<TaskItem> UpdateTaskAsync(TaskItem task)
    {
        lock (_lock)
        {
            var index = _tasks.FindIndex(t => t.Id == task.Id);
            if (index >= 0)
            {
                _tasks[index] = task.Clone();
                NotifyChanged();
            }
            return Task.FromResult(task.Clone());
        }
    }

    public Task DeleteTaskAsync(Guid id)
    {
        lock (_lock)
        {
            _tasks.RemoveAll(t => t.Id == id);
            NotifyChanged();
            return Task.CompletedTask;
        }
    }

    public Task<TaskItem?> ToggleCompleteAsync(Guid id)
    {
        lock (_lock)
        {
            var task = _tasks.FirstOrDefault(t => t.Id == id);
            if (task is null) return Task.FromResult<TaskItem?>(null);

            task.IsCompleted = !task.IsCompleted;
            task.CompletedAt = task.IsCompleted ? DateTime.Now : null;
            NotifyChanged();
            return Task.FromResult<TaskItem?>(task.Clone());
        }
    }

    public Task ToggleSubtaskAsync(Guid taskId, Guid subtaskId)
    {
        lock (_lock)
        {
            var task = _tasks.FirstOrDefault(t => t.Id == taskId);
            var subtask = task?.Subtasks.FirstOrDefault(s => s.Id == subtaskId);
            if (subtask is not null)
            {
                subtask.IsCompleted = !subtask.IsCompleted;
                NotifyChanged();
            }
            return Task.CompletedTask;
        }
    }

    public Task AddSubtaskAsync(Guid taskId, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return Task.CompletedTask;

        lock (_lock)
        {
            var task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task is not null)
            {
                task.Subtasks.Add(new SubtaskItem { Title = title.Trim() });
                NotifyChanged();
            }
            return Task.CompletedTask;
        }
    }

    public Task<IReadOnlyList<FocusSession>> GetTodayFocusSessionsAsync()
    {
        lock (_lock)
        {
            var today = DateTime.Today;
            var result = _sessions
                .Where(s => !s.IsBreak && s.CompletedAt.Date == today)
                .OrderBy(s => s.CompletedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<FocusSession>>(result);
        }
    }

    public Task<IReadOnlyList<FocusSession>> GetRecentFocusSessionsAsync(int days = 7)
    {
        lock (_lock)
        {
            var cutoff = DateTime.Today.AddDays(-(Math.Max(1, days) - 1));
            var result = _sessions
                .Where(s => !s.IsBreak && s.CompletedAt.Date >= cutoff)
                .OrderBy(s => s.CompletedAt)
                .ToList();
            return Task.FromResult<IReadOnlyList<FocusSession>>(result);
        }
    }

    public Task<FocusSession> LogFocusSessionAsync(FocusSession session)
    {
        lock (_lock)
        {
            session.Id = session.Id == Guid.Empty ? Guid.NewGuid() : session.Id;
            session.CompletedAt = DateTime.Now;
            _sessions.Add(session);

            if (!session.IsBreak && session.TaskId.HasValue)
            {
                var task = _tasks.FirstOrDefault(t => t.Id == session.TaskId.Value);
                if (task is not null)
                {
                    task.FocusMinutesSpent += session.DurationMinutes;
                }
            }

            NotifyChanged();
            return Task.FromResult(session);
        }
    }

    private void NotifyChanged() => OnDataChanged?.Invoke();
}
