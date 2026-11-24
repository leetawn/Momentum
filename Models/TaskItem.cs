namespace Momentum.Models;

public class TaskItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public EnergyLevel EnergyLevel { get; set; } = EnergyLevel.Medium;
    public int EstimatedMinutes { get; set; } = 30;
    public MentalEffort MentalEffort { get; set; } = MentalEffort.Moderate;
    public TaskCategory Category { get; set; } = TaskCategory.Work;
    public bool IsCompleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? CompletedAt { get; set; }
    public int FocusMinutesSpent { get; set; }
    public DateTime? DueDate { get; set; }

    public TaskItem Clone() => new()
    {
        Id = Id,
        Title = Title,
        Description = Description,
        EnergyLevel = EnergyLevel,
        EstimatedMinutes = EstimatedMinutes,
        MentalEffort = MentalEffort,
        Category = Category,
        IsCompleted = IsCompleted,
        CreatedAt = CreatedAt,
        CompletedAt = CompletedAt,
        FocusMinutesSpent = FocusMinutesSpent,
        DueDate = DueDate
    };
}
