namespace Momentum.Models;

public class UserCheckIn
{
    public EnergyLevel CurrentEnergy { get; set; } = EnergyLevel.Medium;
    public int AvailableMinutes { get; set; } = 30;
    public MentalEffort? PreferredEffort { get; set; }
}

public class TaskRecommendation
{
    public required TaskItem Task { get; init; }
    public int MatchScore { get; init; }
    public string PrimaryReason { get; init; } = string.Empty;
    public List<string> MatchTags { get; init; } = [];
}

public class PlaylistPlan
{
    public IReadOnlyList<TaskItem> Tasks { get; init; } = [];
    public int TotalMinutes { get; init; }
    public int AvailableMinutes { get; init; }
    public double UtilizationPercent =>
        AvailableMinutes <= 0 ? 0 : Math.Clamp((double)TotalMinutes / AvailableMinutes * 100.0, 0, 100);
}
