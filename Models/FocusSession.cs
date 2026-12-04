namespace Momentum.Models;

public class FocusSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? TaskId { get; set; }
    public string TaskTitle { get; set; } = "Deep Focus Session";
    public int DurationMinutes { get; set; }
    public EnergyLevel EnergyLevel { get; set; } = EnergyLevel.Medium;
    public DateTime CompletedAt { get; set; } = DateTime.Now;
    public bool IsBreak { get; set; }
}
