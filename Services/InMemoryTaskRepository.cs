using Momentum.Models;

namespace Momentum.Services;

public class InMemoryTaskRepository : ITaskRepository, IDisposable
{
    private readonly InMemoryDataStore _store;
    private readonly CurrentUserService _currentUser;

    public event Action? OnDataChanged;

    public int DailyGoalMinutes => _store.GetDailyGoal(_currentUser.CachedUserId);

    public InMemoryTaskRepository(InMemoryDataStore store, CurrentUserService currentUser)
    {
        _store = store;
        _currentUser = currentUser;
        _store.OnUserDataChanged += HandleStoreChanged;
    }

    public async Task SetDailyGoalMinutesAsync(int minutes)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (userId.HasValue)
        {
            _store.SetDailyGoal(userId.Value, minutes);
        }
    }

    public async Task<IReadOnlyList<TaskItem>> GetTasksAsync()
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.GetTasks(userId.Value) : [];
    }

    public async Task<TaskItem?> GetTaskByIdAsync(Guid id)
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.GetTaskById(userId.Value, id) : null;
    }

    public async Task<TaskItem> AddTaskAsync(TaskItem task)
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.AddTask(userId.Value, task) : task;
    }

    public async Task<TaskItem> UpdateTaskAsync(TaskItem task)
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.UpdateTask(userId.Value, task) : task;
    }

    public async Task DeleteTaskAsync(Guid id)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (userId.HasValue)
        {
            _store.DeleteTask(userId.Value, id);
        }
    }

    public async Task<TaskItem?> ToggleCompleteAsync(Guid id)
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.ToggleComplete(userId.Value, id) : null;
    }

    public async Task ToggleSubtaskAsync(Guid taskId, Guid subtaskId)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (userId.HasValue)
        {
            _store.ToggleSubtask(userId.Value, taskId, subtaskId);
        }
    }

    public async Task AddSubtaskAsync(Guid taskId, string title)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (userId.HasValue)
        {
            _store.AddSubtask(userId.Value, taskId, title);
        }
    }

    public async Task<IReadOnlyList<FocusSession>> GetTodayFocusSessionsAsync()
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.GetTodayFocusSessions(userId.Value) : [];
    }

    public async Task<IReadOnlyList<FocusSession>> GetRecentFocusSessionsAsync(int days = 7)
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.GetRecentFocusSessions(userId.Value, days) : [];
    }

    public async Task<FocusSession> LogFocusSessionAsync(FocusSession session)
    {
        var userId = await _currentUser.GetUserIdAsync();
        return userId.HasValue ? _store.LogFocusSession(userId.Value, session) : session;
    }

    private void HandleStoreChanged(Guid changedUserId)
    {
        if (_currentUser.CachedUserId == changedUserId)
        {
            OnDataChanged?.Invoke();
        }
    }

    public void Dispose()
    {
        _store.OnUserDataChanged -= HandleStoreChanged;
    }
}
