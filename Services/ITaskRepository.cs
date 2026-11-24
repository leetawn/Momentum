using Momentum.Models;

namespace Momentum.Services;

/// <summary>
/// Data access abstraction for Momentum tasks and focus sessions.
/// Currently backed by <see cref="InMemoryTaskRepository"/>; replace with
/// a Supabase implementation (e.g. SupabaseTaskRepository) when ready.
/// </summary>
public interface ITaskRepository
{
    event Action? OnDataChanged;

    Task<IReadOnlyList<TaskItem>> GetTasksAsync();
    Task<TaskItem?> GetTaskByIdAsync(Guid id);
    Task<TaskItem> AddTaskAsync(TaskItem task);
    Task<TaskItem> UpdateTaskAsync(TaskItem task);
    Task DeleteTaskAsync(Guid id);
    Task<TaskItem?> ToggleCompleteAsync(Guid id);

    Task<IReadOnlyList<FocusSession>> GetTodayFocusSessionsAsync();
    Task<FocusSession> LogFocusSessionAsync(FocusSession session);
}
