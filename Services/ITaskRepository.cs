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

    int DailyGoalMinutes { get; }
    Task SetDailyGoalMinutesAsync(int minutes);

    Task<IReadOnlyList<TaskItem>> GetTasksAsync();
    Task<TaskItem?> GetTaskByIdAsync(Guid id);
    Task<TaskItem> AddTaskAsync(TaskItem task);
    Task<TaskItem> UpdateTaskAsync(TaskItem task);
    Task DeleteTaskAsync(Guid id);
    Task<TaskItem?> ToggleCompleteAsync(Guid id);
    Task ToggleSubtaskAsync(Guid taskId, Guid subtaskId);
    Task AddSubtaskAsync(Guid taskId, string title);

    Task<IReadOnlyList<FocusSession>> GetTodayFocusSessionsAsync();
    Task<IReadOnlyList<FocusSession>> GetRecentFocusSessionsAsync(int days = 7);
    Task<FocusSession> LogFocusSessionAsync(FocusSession session);

    Task<IReadOnlyList<SavedPlaylist>> GetSavedPlaylistsAsync();
    Task<SavedPlaylist> AddSavedPlaylistAsync(SavedPlaylist playlist);
    Task DeleteSavedPlaylistAsync(Guid id);

    Task<IReadOnlyList<EnergyCheckInEntry>> GetRecentEnergyCheckInsAsync(int days = 7);
    Task<EnergyCheckInEntry> LogEnergyCheckInAsync(EnergyLevel level, string note = "");

    Task<int> RollOverdueTasksToTodayAsync();
}
