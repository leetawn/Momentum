using Momentum.Models;

namespace Momentum.Services;

public class FocusTimerService : IDisposable
{
    private readonly ITaskRepository _repository;
    private readonly ILogger<FocusTimerService>? _logger;
    private readonly System.Timers.Timer _timer;
    private readonly List<TaskItem> _queuedTasks = [];
    private TaskItem? _savedFocusTask;
    private string _savedFocusLabel = "Focus Session";
    private EnergyLevel _savedFocusEnergy = EnergyLevel.Medium;
    private int _savedFocusTotalSeconds = 25 * 60;
    private int _savedFocusRemainingSeconds = 25 * 60;
    private bool _hasSavedFocusState;
    private bool _isCompletingLocally;
    private bool _disposed;

    public TaskItem? ActiveTask { get; private set; }
    public IReadOnlyList<TaskItem> QueuedTasks => _queuedTasks;
    public string SessionLabel { get; private set; } = "Focus Session";
    public EnergyLevel SessionEnergy { get; private set; } = EnergyLevel.Medium;
    public int TotalSeconds { get; private set; } = 25 * 60;
    public int RemainingSeconds { get; private set; } = 25 * 60;
    public bool IsRunning { get; private set; }
    public bool IsCompletedState { get; private set; }
    public bool IsBreakMode { get; private set; }
    public bool AmbientSoundEnabled { get; set; }

    public double ProgressPercent =>
        TotalSeconds <= 0 ? 0 : Math.Clamp((double)(TotalSeconds - RemainingSeconds) / TotalSeconds * 100.0, 0, 100);

    public string FormattedRemaining
    {
        get
        {
            var ts = TimeSpan.FromSeconds(Math.Max(0, RemainingSeconds));
            return ts.Hours > 0
                ? $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}"
                : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
        }
    }

    public event Action? OnStateChanged;
    public event Action<FocusSession>? OnSessionCompleted;

    public FocusTimerService(ITaskRepository repository, ILogger<FocusTimerService>? logger = null)
    {
        _repository = repository;
        _logger = logger;
        _timer = new System.Timers.Timer(1000);
        _timer.AutoReset = true;
        _timer.Elapsed += async (_, _) => await HandleTickAsync();
        _repository.OnDataChanged += HandleRepositoryDataChanged;
    }

    public void SelectTask(TaskItem task, int? overrideMinutes = null, bool autoStart = false)
    {
        StopTimerInternal();
        _hasSavedFocusState = false;
        IsBreakMode = false;
        ActiveTask = task.Clone();
        SessionLabel = task.Title;
        SessionEnergy = task.EnergyLevel;
        var minutes = Math.Clamp(overrideMinutes ?? task.EstimatedMinutes, 1, 180);
        TotalSeconds = minutes * 60;
        RemainingSeconds = TotalSeconds;
        IsCompletedState = false;

        if (autoStart)
        {
            IsRunning = true;
            _timer.Start();
        }

        NotifyStateChanged();
    }

    public void StartPlaylist(IEnumerable<TaskItem> tasks, bool autoStart = true)
    {
        var list = tasks.Select(t => t.Clone()).ToList();
        if (list.Count == 0) return;

        _queuedTasks.Clear();
        var first = list[0];
        if (list.Count > 1)
        {
            _queuedTasks.AddRange(list.Skip(1));
        }

        SelectTask(first, autoStart: autoStart);
    }

    public void EnqueueTask(TaskItem task)
    {
        if (ActiveTask?.Id == task.Id || _queuedTasks.Any(t => t.Id == task.Id))
            return;

        _queuedTasks.Add(task.Clone());
        NotifyStateChanged();
    }

    public void RemoveFromQueue(Guid taskId)
    {
        _queuedTasks.RemoveAll(t => t.Id == taskId);
        NotifyStateChanged();
    }

    public void ClearQueue()
    {
        _queuedTasks.Clear();
        NotifyStateChanged();
    }

    public bool AdvanceQueue(bool autoStart = false)
    {
        if (_queuedTasks.Count == 0) return false;

        var next = _queuedTasks[0];
        _queuedTasks.RemoveAt(0);
        SelectTask(next, autoStart: autoStart);
        return true;
    }

    public void StartBreak(int minutes = 5, bool autoStart = false)
    {
        StopTimerInternal();
        if (!IsBreakMode && !IsCompletedState)
        {
            _savedFocusTask = ActiveTask?.Clone();
            _savedFocusLabel = SessionLabel;
            _savedFocusEnergy = SessionEnergy;
            _savedFocusTotalSeconds = TotalSeconds;
            _savedFocusRemainingSeconds = RemainingSeconds;
            _hasSavedFocusState = true;
        }

        IsBreakMode = true;
        ActiveTask = null;
        SessionLabel = "Recovery Break";
        SessionEnergy = EnergyLevel.Low;
        var clamped = Math.Clamp(minutes, 1, 30);
        TotalSeconds = clamped * 60;
        RemainingSeconds = TotalSeconds;
        IsCompletedState = false;

        if (autoStart)
        {
            IsRunning = true;
            _timer.Start();
        }

        NotifyStateChanged();
    }

    public void SwitchToFocusMode(int minutes = 25)
    {
        StopTimerInternal();
        IsBreakMode = false;

        if (_hasSavedFocusState)
        {
            ActiveTask = _savedFocusTask?.Clone();
            SessionLabel = _savedFocusLabel;
            SessionEnergy = _savedFocusEnergy;
            TotalSeconds = _savedFocusTotalSeconds;
            RemainingSeconds = _savedFocusRemainingSeconds;
            _hasSavedFocusState = false;
        }
        else
        {
            ActiveTask = null;
            SessionLabel = "Focus Session";
            SessionEnergy = EnergyLevel.Medium;
            var clamped = Math.Clamp(minutes, 1, 180);
            TotalSeconds = clamped * 60;
            RemainingSeconds = TotalSeconds;
        }

        IsCompletedState = false;
        NotifyStateChanged();
    }

    public void SetPresetMinutes(int minutes)
    {
        StopTimerInternal();
        var clamped = Math.Clamp(minutes, 1, 180);
        TotalSeconds = clamped * 60;
        RemainingSeconds = TotalSeconds;
        IsCompletedState = false;
        NotifyStateChanged();
    }

    public void ClearTask()
    {
        StopTimerInternal();
        _hasSavedFocusState = false;
        IsBreakMode = false;
        ActiveTask = null;
        SessionLabel = "Focus Session";
        SessionEnergy = EnergyLevel.Medium;
        TotalSeconds = 25 * 60;
        RemainingSeconds = TotalSeconds;
        IsCompletedState = false;
        NotifyStateChanged();
    }

    public void ToggleStartPause()
    {
        if (IsCompletedState)
        {
            Reset();
        }

        if (IsRunning)
        {
            StopTimerInternal();
        }
        else
        {
            IsRunning = true;
            _timer.Start();
        }

        NotifyStateChanged();
    }

    public void Reset()
    {
        StopTimerInternal();
        RemainingSeconds = TotalSeconds;
        IsCompletedState = false;
        NotifyStateChanged();
    }

    public async Task RefreshActiveTaskAsync()
    {
        if (ActiveTask is null) return;
        var fresh = await _repository.GetTaskByIdAsync(ActiveTask.Id);
        if (fresh is not null)
        {
            ActiveTask = fresh;
            NotifyStateChanged();
        }
    }

    public async Task CompleteSessionAsync(bool markTaskComplete = false)
    {
        StopTimerInternal();
        _isCompletingLocally = true;

        try
        {
            var elapsedMinutes = Math.Max(1, (int)Math.Round((TotalSeconds - RemainingSeconds) / 60.0));
            if (RemainingSeconds == TotalSeconds)
            {
                elapsedMinutes = Math.Max(1, TotalSeconds / 60);
            }

            var session = await _repository.LogFocusSessionAsync(new FocusSession
            {
                TaskId = IsBreakMode ? null : ActiveTask?.Id,
                TaskTitle = IsBreakMode ? "Recovery Break" : (ActiveTask?.Title ?? SessionLabel),
                DurationMinutes = elapsedMinutes,
                EnergyLevel = IsBreakMode ? EnergyLevel.Low : (ActiveTask?.EnergyLevel ?? SessionEnergy),
                CompletedAt = DateTime.Now,
                IsBreak = IsBreakMode
            });

            if (!IsBreakMode && markTaskComplete && ActiveTask is not null && !ActiveTask.IsCompleted)
            {
                await _repository.ToggleCompleteAsync(ActiveTask.Id);
                ActiveTask.IsCompleted = true;
            }

            RemainingSeconds = 0;
            IsCompletedState = true;
            OnSessionCompleted?.Invoke(session);
            NotifyStateChanged();
        }
        finally
        {
            _isCompletingLocally = false;
        }
    }

    private void HandleRepositoryDataChanged()
    {
        if (_disposed || _isCompletingLocally) return;
        _ = SyncWithRepositoryAsync();
    }

    private async Task SyncWithRepositoryAsync()
    {
        try
        {
            var tasks = (await _repository.GetTasksAsync()).ToDictionary(t => t.Id);
            var changed = false;

            // Remove completed or deleted tasks from the queue and refresh any edited ones
            for (var i = _queuedTasks.Count - 1; i >= 0; i--)
            {
                if (!tasks.TryGetValue(_queuedTasks[i].Id, out var freshQueued) || freshQueued.IsCompleted)
                {
                    _queuedTasks.RemoveAt(i);
                    changed = true;
                }
                else
                {
                    _queuedTasks[i] = freshQueued.Clone();
                }
            }

            // Clear saved paused focus state if that task was completed or deleted while on break
            if (_hasSavedFocusState && _savedFocusTask is not null)
            {
                if (!tasks.TryGetValue(_savedFocusTask.Id, out var freshSaved) || freshSaved.IsCompleted)
                {
                    _savedFocusTask = null;
                    _hasSavedFocusState = false;
                    changed = true;
                }
                else
                {
                    _savedFocusTask = freshSaved.Clone();
                    _savedFocusLabel = freshSaved.Title;
                    _savedFocusEnergy = freshSaved.EnergyLevel;
                }
            }

            // Sync the currently active focus task
            if (!IsBreakMode && ActiveTask is not null && !IsCompletedState)
            {
                if (!tasks.TryGetValue(ActiveTask.Id, out var freshActive) || freshActive.IsCompleted)
                {
                    if (_queuedTasks.Count > 0)
                    {
                        AdvanceQueue(autoStart: false);
                        return;
                    }

                    ClearTask();
                    return;
                }

                ActiveTask = freshActive.Clone();
                SessionLabel = freshActive.Title;
                SessionEnergy = freshActive.EnergyLevel;
                changed = true;
            }

            if (changed)
            {
                NotifyStateChanged();
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to sync focus timer with updated repository tasks.");
        }
    }

    private async Task HandleTickAsync()
    {
        if (!IsRunning) return;

        try
        {
            if (RemainingSeconds > 1)
            {
                RemainingSeconds--;
                NotifyStateChanged();
            }
            else
            {
                RemainingSeconds = 0;
                await CompleteSessionAsync(markTaskComplete: false);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error while processing focus timer tick.");
            StopTimerInternal();
            NotifyStateChanged();
        }
    }

    private void StopTimerInternal()
    {
        IsRunning = false;
        _timer.Stop();
    }

    private void NotifyStateChanged() => OnStateChanged?.Invoke();

    public void Dispose()
    {
        _disposed = true;
        _repository.OnDataChanged -= HandleRepositoryDataChanged;
        _timer.Stop();
        _timer.Dispose();
    }
}
