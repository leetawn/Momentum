namespace Momentum.Models;

public class EnergyCheckInEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public EnergyLevel EnergyLevel { get; set; } = EnergyLevel.Medium;
    public string Note { get; set; } = string.Empty;
    public DateTime RecordedAt { get; set; } = DateTime.Now;
}
