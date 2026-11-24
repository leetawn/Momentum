using Momentum.Models;

namespace Momentum.Services;

public class FocusTimerService : IDisposable
{
    private readonly ITaskRepository _repository;
    private readonly System.Timers.Timer _timer;

    public TaskItem? ActiveTask { get; private set; }
    public string SessionLabel { get; private set; } = "Focus Session";
    public EnergyLevel SessionEnergy { get; private set; } = EnergyLevel.Medium;
    public int TotalSeconds { get; private set; } = 25 * 60;
    public int RemainingSeconds { get; private set; } = 25 * 60;
    public bool IsRunning { get; private set; }
    public bool IsCompletedState { get; private set; }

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

    public FocusTimerService(ITaskRepository repository)
    {
        _repository = repository;
        _timer = new System.Timers.Timer(1000);
        _timer.AutoReset = true;
        _timer.Elapsed += async (_, _) => await HandleTickAsync();
    }

    public void SelectTask(TaskItem task, int? overrideMinutes = null, bool autoStart = false)
    {
        StopTimerInternal();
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

    public async Task CompleteSessionAsync(bool markTaskComplete = false)
    {
        StopTimerInternal();

        var elapsedMinutes = Math.Max(1, (int)Math.Round((TotalSeconds - RemainingSeconds) / 60.0));
        if (RemainingSeconds == TotalSeconds)
        {
            // User clicked finish immediately or testing: log planned duration
            elapsedMinutes = Math.Max(1, TotalSeconds / 60);
        }

        var session = await _repository.LogFocusSessionAsync(new FocusSession
        {
            TaskId = ActiveTask?.Id,
            TaskTitle = ActiveTask?.Title ?? SessionLabel,
            DurationMinutes = elapsedMinutes,
            EnergyLevel = ActiveTask?.EnergyLevel ?? SessionEnergy,
            CompletedAt = DateTime.Now
        });

        if (markTaskComplete && ActiveTask is not null && !ActiveTask.IsCompleted)
        {
            await _repository.ToggleCompleteAsync(ActiveTask.Id);
            ActiveTask.IsCompleted = true;
        }

        RemainingSeconds = 0;
        IsCompletedState = true;
        OnSessionCompleted?.Invoke(session);
        NotifyStateChanged();
    }

    private async Task HandleTickAsync()
    {
        if (!IsRunning) return;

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

    private void StopTimerInternal()
    {
        IsRunning = false;
        _timer.Stop();
    }

    private void NotifyStateChanged() => OnStateChanged?.Invoke();

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
    }
}
