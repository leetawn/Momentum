using Momentum.Models;

namespace Momentum.Services;

public class InMemoryDataStore
{
    private readonly Lock _lock = new();
    private readonly List<TaskItem> _tasks = [];
    private readonly List<FocusSession> _sessions = [];
    private readonly Dictionary<Guid, int> _dailyGoalsByUser = [];

    public event Action<Guid>? OnUserDataChanged;

    public InMemoryDataStore()
    {
        SeedDemoWorkspace(InMemoryAuthService.DemoUserId);
    }

    public int GetDailyGoal(Guid? userId)
    {
        if (!userId.HasValue) return 120;
        lock (_lock)
        {
            return _dailyGoalsByUser.TryGetValue(userId.Value, out var goal) ? goal : 120;
        }
    }

    public void SetDailyGoal(Guid userId, int minutes)
    {
        lock (_lock)
        {
            _dailyGoalsByUser[userId] = Math.Clamp(minutes, 30, 480);
            NotifyChanged(userId);
        }
    }

    public IReadOnlyList<TaskItem> GetTasks(Guid userId)
    {
        lock (_lock)
        {
            return _tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.Clone())
                .ToList();
        }
    }

    public TaskItem? GetTaskById(Guid userId, Guid taskId)
    {
        lock (_lock)
        {
            return _tasks.FirstOrDefault(t => t.UserId == userId && t.Id == taskId)?.Clone();
        }
    }

    public TaskItem AddTask(Guid userId, TaskItem task)
    {
        lock (_lock)
        {
            var copy = task.Clone();
            copy.Id = copy.Id == Guid.Empty ? Guid.NewGuid() : copy.Id;
            copy.UserId = userId;
            copy.CreatedAt = DateTime.Now;
            _tasks.Insert(0, copy);
            NotifyChanged(userId);
            return copy.Clone();
        }
    }

    public TaskItem UpdateTask(Guid userId, TaskItem task)
    {
        lock (_lock)
        {
            var index = _tasks.FindIndex(t => t.UserId == userId && t.Id == task.Id);
            if (index >= 0)
            {
                var copy = task.Clone();
                copy.UserId = userId;
                _tasks[index] = copy;
                NotifyChanged(userId);
            }
            return task.Clone();
        }
    }

    public void DeleteTask(Guid userId, Guid taskId)
    {
        lock (_lock)
        {
            var removed = _tasks.RemoveAll(t => t.UserId == userId && t.Id == taskId);
            if (removed > 0)
            {
                NotifyChanged(userId);
            }
        }
    }

    public TaskItem? ToggleComplete(Guid userId, Guid taskId)
    {
        lock (_lock)
        {
            var task = _tasks.FirstOrDefault(t => t.UserId == userId && t.Id == taskId);
            if (task is null) return null;

            task.IsCompleted = !task.IsCompleted;
            task.CompletedAt = task.IsCompleted ? DateTime.Now : null;
            NotifyChanged(userId);
            return task.Clone();
        }
    }

    public void ToggleSubtask(Guid userId, Guid taskId, Guid subtaskId)
    {
        lock (_lock)
        {
            var task = _tasks.FirstOrDefault(t => t.UserId == userId && t.Id == taskId);
            var subtask = task?.Subtasks.FirstOrDefault(s => s.Id == subtaskId);
            if (subtask is not null)
            {
                subtask.IsCompleted = !subtask.IsCompleted;
                NotifyChanged(userId);
            }
        }
    }

    public void AddSubtask(Guid userId, Guid taskId, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return;

        lock (_lock)
        {
            var task = _tasks.FirstOrDefault(t => t.UserId == userId && t.Id == taskId);
            if (task is not null)
            {
                task.Subtasks.Add(new SubtaskItem { Title = title.Trim() });
                NotifyChanged(userId);
            }
        }
    }

    public IReadOnlyList<FocusSession> GetTodayFocusSessions(Guid userId)
    {
        lock (_lock)
        {
            var today = DateTime.Today;
            return _sessions
                .Where(s => s.UserId == userId && !s.IsBreak && s.CompletedAt.Date == today)
                .OrderBy(s => s.CompletedAt)
                .ToList();
        }
    }

    public IReadOnlyList<FocusSession> GetRecentFocusSessions(Guid userId, int days = 7)
    {
        lock (_lock)
        {
            var cutoff = DateTime.Today.AddDays(-(Math.Max(1, days) - 1));
            return _sessions
                .Where(s => s.UserId == userId && !s.IsBreak && s.CompletedAt.Date >= cutoff)
                .OrderBy(s => s.CompletedAt)
                .ToList();
        }
    }

    public FocusSession LogFocusSession(Guid userId, FocusSession session)
    {
        lock (_lock)
        {
            session.Id = session.Id == Guid.Empty ? Guid.NewGuid() : session.Id;
            session.UserId = userId;
            session.CompletedAt = DateTime.Now;
            _sessions.Add(session);

            if (!session.IsBreak && session.TaskId.HasValue)
            {
                var task = _tasks.FirstOrDefault(t => t.UserId == userId && t.Id == session.TaskId.Value);
                if (task is not null)
                {
                    task.FocusMinutesSpent += session.DurationMinutes;
                }
            }

            NotifyChanged(userId);
            return session;
        }
    }

    public void SeedStarterTasksForUser(Guid userId)
    {
        var today = DateTime.Today;
        lock (_lock)
        {
            if (_tasks.Any(t => t.UserId == userId)) return;

            _dailyGoalsByUser[userId] = 120;
            _tasks.AddRange(
            [
                new TaskItem
                {
                    UserId = userId,
                    Title = "Run your first energy check-in on the dashboard",
                    Description = "Adjust energy level and available minutes to see Momentum rank your backlog.",
                    EnergyLevel = EnergyLevel.Low,
                    EstimatedMinutes = 10,
                    MentalEffort = MentalEffort.Light,
                    Category = TaskCategory.Personal,
                    CreatedAt = today.AddHours(9)
                },
                new TaskItem
                {
                    UserId = userId,
                    Title = "Plan three core priorities for this week",
                    Description = "Tag each item by realistic duration and cognitive load.",
                    EnergyLevel = EnergyLevel.Medium,
                    EstimatedMinutes = 25,
                    MentalEffort = MentalEffort.Moderate,
                    Category = TaskCategory.Work,
                    CreatedAt = today.AddHours(9.5),
                    Subtasks =
                    [
                        new SubtaskItem { Title = "List open commitments" },
                        new SubtaskItem { Title = "Estimate minutes per task" }
                    ]
                },
                new TaskItem
                {
                    UserId = userId,
                    Title = "Complete one uninterrupted 45-minute deep block",
                    Description = "Use Focus Studio with optional brown noise to build momentum.",
                    EnergyLevel = EnergyLevel.High,
                    EstimatedMinutes = 45,
                    MentalEffort = MentalEffort.Deep,
                    Category = TaskCategory.Work,
                    CreatedAt = today.AddHours(10)
                }
            ]);
        }
    }

    private void SeedDemoWorkspace(Guid userId)
    {
        var today = DateTime.Today;
        var now = DateTime.Now;
        _dailyGoalsByUser[userId] = 120;

        var demoTasks = new List<TaskItem>
        {
            new()
            {
                UserId = userId,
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
            new()
            {
                UserId = userId,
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
            new()
            {
                UserId = userId,
                Title = "Clear inbox and archive resolved threads",
                Description = "Triage unread messages and flag anything needing a longer reply.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 15,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Admin,
                DueDate = today,
                CreatedAt = today.AddHours(9)
            },
            new()
            {
                UserId = userId,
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
            new()
            {
                UserId = userId,
                Title = "Watch 20-min Blazor render modes walkthrough",
                Description = "Take light notes on InteractiveServer vs InteractiveAuto patterns.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 20,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Learning,
                CreatedAt = today.AddHours(9.5)
            },
            new()
            {
                UserId = userId,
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
            new()
            {
                UserId = userId,
                Title = "10-minute stretching and hydration break",
                Description = "Step away from the screen, stretch shoulders and neck, refill water.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 10,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Health,
                CreatedAt = today.AddHours(10.5)
            },
            new()
            {
                UserId = userId,
                Title = "Organize desktop and project bookmarks",
                Description = "Group design references and API docs into tidy folders.",
                EnergyLevel = EnergyLevel.Low,
                EstimatedMinutes = 15,
                MentalEffort = MentalEffort.Light,
                Category = TaskCategory.Personal,
                CreatedAt = today.AddHours(11)
            },
            new()
            {
                UserId = userId,
                Title = "Outline Q4 product roadmap ideas",
                Description = "Brainstorm energy analytics, calendar sync, and mobile quick-capture features.",
                EnergyLevel = EnergyLevel.Medium,
                EstimatedMinutes = 45,
                MentalEffort = MentalEffort.Deep,
                Category = TaskCategory.Work,
                CreatedAt = today.AddHours(11.5)
            },
            new()
            {
                UserId = userId,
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
            new()
            {
                UserId = userId,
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
            new()
            {
                UserId = userId,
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
        };

        _tasks.AddRange(demoTasks);

        _sessions.AddRange(
        [
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Architecture specification review",
                DurationMinutes = 50,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-6).AddHours(10)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Weekly inbox triage",
                DurationMinutes = 25,
                EnergyLevel = EnergyLevel.Low,
                CompletedAt = today.AddDays(-6).AddHours(14)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Prototype data model in C#",
                DurationMinutes = 60,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-5).AddHours(9)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Component layout exploration",
                DurationMinutes = 45,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-5).AddHours(15)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "API contract documentation",
                DurationMinutes = 40,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-4).AddHours(11)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Deep focus sprint on state sync",
                DurationMinutes = 90,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-3).AddHours(10)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Dependency cleanup and review",
                DurationMinutes = 30,
                EnergyLevel = EnergyLevel.Low,
                CompletedAt = today.AddDays(-3).AddHours(16)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "UI typography and spacing audit",
                DurationMinutes = 55,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-2).AddHours(11)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Recommendation heuristic tuning",
                DurationMinutes = 60,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddDays(-1).AddHours(9)
            },
            new FocusSession
            {
                UserId = userId,
                TaskTitle = "Team sync preparation notes",
                DurationMinutes = 35,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = today.AddDays(-1).AddHours(14)
            },
            new FocusSession
            {
                UserId = userId,
                TaskId = demoTasks[9].Id,
                TaskTitle = demoTasks[9].Title,
                DurationMinutes = 15,
                EnergyLevel = EnergyLevel.Low,
                CompletedAt = today.AddHours(8).AddMinutes(45)
            },
            new FocusSession
            {
                UserId = userId,
                TaskId = demoTasks[10].Id,
                TaskTitle = demoTasks[10].Title,
                DurationMinutes = 45,
                EnergyLevel = EnergyLevel.High,
                CompletedAt = today.AddHours(10).AddMinutes(15)
            },
            new FocusSession
            {
                UserId = userId,
                TaskId = demoTasks[11].Id,
                TaskTitle = demoTasks[11].Title,
                DurationMinutes = 25,
                EnergyLevel = EnergyLevel.Medium,
                CompletedAt = now.Hour >= 13 ? today.AddHours(13).AddMinutes(20) : today.AddHours(11).AddMinutes(40)
            }
        ]);
    }

    private void NotifyChanged(Guid userId) => OnUserDataChanged?.Invoke(userId);
}
