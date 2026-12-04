using System.Collections.Concurrent;

namespace Momentum.Services;

public sealed class WorkspaceStateNotifier
{
    private readonly ConcurrentDictionary<Guid, int> _dailyGoals = new();

    public event Action<Guid>? OnUserDataChanged;

    public int GetDailyGoal(Guid? userId)
    {
        if (!userId.HasValue) return 120;
        return _dailyGoals.TryGetValue(userId.Value, out var mins) ? mins : 120;
    }

    public void SetCachedDailyGoal(Guid userId, int minutes)
    {
        _dailyGoals[userId] = Math.Clamp(minutes, 30, 480);
    }

    public void Notify(Guid userId) => OnUserDataChanged?.Invoke(userId);
}
