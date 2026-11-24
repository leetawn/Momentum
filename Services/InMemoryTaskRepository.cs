using Momentum.Models;

namespace Momentum.Services;

public class InMemoryTaskRepository : ITaskRepository
{
    private readonly Lock _lock = new();
    private readonly List<TaskItem> _tasks;
    private readonly List<FocusSession> _sessions;

    public event Action? OnDataChanged;

    public InMemoryTaskRepository()
    {
        var today = DateTime.Today;
        var now = DateTime.Now;

        _tasks =
        [
            new TaskItem
            {
                Title = "Design Supabase database schema & RLS policies",
                Description = "Define tables for tasks, energy check-ins, and focus sessions with row-level security.",
                EnergyLevel = EnergyLevel.High,
                EstimatedMinutes = 60,
                MentalEffort = MentalEffort.Deep,
                Category = TaskCategory.Work,
                DueDate = today.AddDays(1),
                CreatedAt = today.AddHours(8)
            },
            new TaskItem
            {
                Title = "Draft weekly project status update",
                Description = "Summarize key milestones, blockers, and next week's priorities for the team.",
                EnergyLevel = EnergyLevel.Medium,
                EstimatedMinutes = 25,
                MentalEffort = MentalEffort.Moderate,
                Category = TaskCategory.Work,
                DueDate = today,
                CreatedAt = today.AddHours(8.5)
            },
            new TaskItem
            {
                Title = "Clear inbox & archive resolved threads",
                Description = "Quickly triage unread messages and flag anything needing a longer reply.",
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
                CreatedAt = today.AddHours(9.2)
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
                CreatedAt = today.AddHours(10)
            },
            new TaskItem
            {
                Title = "10-minute stretching & hydration break",
                Description = "Step away from the screen, stretch shoulders and neck, refill water.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 10,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Health,
                CreatedAt = today.AddHours(10.5)
            },
            new TaskItem
            {
                Title = "Organize desktop & project bookmarks",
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
            // Completed tasks from earlier today so Daily Progress Chart has immediate life
            new TaskItem
            {
                Title = "Morning planning & energy check-in",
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

    public Task<IReadOnlyList<FocusSession>> GetTodayFocusSessionsAsync()
    {
        lock (_lock)
        {
            var today = DateTime.Today;
            var result = _sessions
                .Where(s => s.CompletedAt.Date == today)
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

            if (session.TaskId.HasValue)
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
