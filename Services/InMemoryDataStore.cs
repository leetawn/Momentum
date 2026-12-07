using Momentum.Models;

namespace Momentum.Services;

public class InMemoryDataStore
{
    private readonly Lock _lock = new();
    private readonly List<TaskItem> _tasks = [];
    private readonly List<FocusSession> _sessions = [];
    private readonly List<SavedPlaylist> _playlists = [];
    private readonly List<EnergyCheckInEntry> _checkIns = [];
    private readonly Dictionary<Guid, int> _dailyGoalsByUser = [];

    public event Action<Guid>? OnUserDataChanged;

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

    public IReadOnlyList<SavedPlaylist> GetSavedPlaylists(Guid userId)
    {
        lock (_lock)
        {
            return _playlists
                .Where(p => p.UserId == userId)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();
        }
    }

    public SavedPlaylist AddSavedPlaylist(Guid userId, SavedPlaylist playlist)
    {
        lock (_lock)
        {
            var entry = new SavedPlaylist
            {
                Id = playlist.Id == Guid.Empty ? Guid.NewGuid() : playlist.Id,
                UserId = userId,
                Name = playlist.Name.Trim(),
                SpotifyEmbedUrl = playlist.SpotifyEmbedUrl.Trim(),
                EnergyLevel = playlist.EnergyLevel,
                CreatedAt = DateTime.Now
            };
            _playlists.Insert(0, entry);
            NotifyChanged(userId);
            return entry;
        }
    }

    public void DeleteSavedPlaylist(Guid userId, Guid playlistId)
    {
        lock (_lock)
        {
            if (_playlists.RemoveAll(p => p.UserId == userId && p.Id == playlistId) > 0)
            {
                NotifyChanged(userId);
            }
        }
    }

    public IReadOnlyList<EnergyCheckInEntry> GetRecentEnergyCheckIns(Guid userId, int days = 7)
    {
        var cutoff = DateTime.Today.AddDays(-(Math.Max(1, days) - 1));
        lock (_lock)
        {
            return _checkIns
                .Where(c => c.UserId == userId && c.RecordedAt.Date >= cutoff)
                .OrderByDescending(c => c.RecordedAt)
                .ToList();
        }
    }

    public EnergyCheckInEntry LogEnergyCheckIn(Guid userId, EnergyLevel level, string note = "")
    {
        lock (_lock)
        {
            var entry = new EnergyCheckInEntry
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                EnergyLevel = level,
                Note = note.Trim(),
                RecordedAt = DateTime.Now
            };
            _checkIns.Insert(0, entry);
            NotifyChanged(userId);
            return entry;
        }
    }

    public int RollOverdueTasksToToday(Guid userId)
    {
        var today = DateTime.Today;
        lock (_lock)
        {
            var updated = 0;
            foreach (var task in _tasks.Where(t => t.UserId == userId && !t.IsCompleted && t.DueDate.HasValue && t.DueDate.Value.Date < today))
            {
                task.DueDate = today;
                updated++;
            }

            if (updated > 0)
            {
                NotifyChanged(userId);
            }

            return updated;
        }
    }

    private void NotifyChanged(Guid userId) => OnUserDataChanged?.Invoke(userId);
}
