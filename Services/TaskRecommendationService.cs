using Momentum.Models;

namespace Momentum.Services;

public class TaskRecommendationService
{
    public IReadOnlyList<TaskRecommendation> GetRecommendations(
        IEnumerable<TaskItem> tasks,
        UserCheckIn checkIn,
        int maxResults = 5)
    {
        var activeTasks = tasks.Where(t => !t.IsCompleted).ToList();
        if (activeTasks.Count == 0)
            return [];

        var scored = activeTasks
            .Select(task => ScoreTask(task, checkIn))
            .OrderByDescending(r => r.MatchScore)
            .ThenBy(r => r.Task.EstimatedMinutes)
            .Take(maxResults)
            .ToList();

        return scored;
    }

    public PlaylistPlan BuildTimeBoxedPlaylist(
        IEnumerable<TaskItem> tasks,
        UserCheckIn checkIn,
        int maxItems = 4)
    {
        var activeTasks = tasks.Where(t => !t.IsCompleted).ToList();
        var available = Math.Max(5, checkIn.AvailableMinutes);

        if (activeTasks.Count == 0)
        {
            return new PlaylistPlan
            {
                Tasks = [],
                TotalMinutes = 0,
                AvailableMinutes = available
            };
        }

        // Rank all candidates by current energy and effort fit first
        var candidates = activeTasks
            .Select(t => ScoreTask(t, checkIn))
            .OrderByDescending(r => r.MatchScore)
            .ThenBy(r => r.Task.EstimatedMinutes)
            .ToList();

        var picked = new List<TaskItem>();
        var remaining = available;

        foreach (var rec in candidates)
        {
            if (picked.Count >= maxItems) break;

            if (rec.Task.EstimatedMinutes <= remaining)
            {
                picked.Add(rec.Task);
                remaining -= rec.Task.EstimatedMinutes;
            }
        }

        // If nothing fit within the window, fall back to the shortest active task as a realistic starting block
        if (picked.Count == 0)
        {
            var shortest = candidates.OrderBy(r => r.Task.EstimatedMinutes).First().Task;
            picked.Add(shortest);
        }

        return new PlaylistPlan
        {
            Tasks = picked,
            TotalMinutes = picked.Sum(t => t.EstimatedMinutes),
            AvailableMinutes = available
        };
    }

    private static TaskRecommendation ScoreTask(TaskItem task, UserCheckIn checkIn)
    {
        var score = 0;
        var tags = new List<string>();
        var reasons = new List<string>();

        // 1. Energy Match (up to 40 pts)
        var energyDiff = (int)task.EnergyLevel - (int)checkIn.CurrentEnergy;
        if (energyDiff == 0)
        {
            score += 40;
            tags.Add("Exact energy match");
            reasons.Add($"matches your {checkIn.CurrentEnergy.ToString().ToLower()} energy");
        }
        else if (energyDiff < 0)
        {
            score += energyDiff == -1 ? 28 : 20;
            tags.Add("Comfortable pace");
            reasons.Add("easy win for your current energy");
        }
        else
        {
            score += energyDiff == 1 ? 10 : 0;
            tags.Add("Higher energy needed");
        }

        // 2. Time Window Fit (up to 35 pts)
        if (task.EstimatedMinutes <= checkIn.AvailableMinutes)
        {
            var utilization = (double)task.EstimatedMinutes / Math.Max(1, checkIn.AvailableMinutes);
            if (utilization >= 0.55)
            {
                score += 35;
                tags.Add($"Fits {checkIn.AvailableMinutes}m window");
                reasons.Add($"fits cleanly in your {checkIn.AvailableMinutes}-min slot");
            }
            else if (utilization >= 0.25)
            {
                score += 29;
                tags.Add("Quick win");
                reasons.Add($"quick {task.EstimatedMinutes}-min win");
            }
            else
            {
                score += 24;
                tags.Add("Micro-task");
                reasons.Add($"fast {task.EstimatedMinutes}-min momentum builder");
            }
        }
        else
        {
            var overflow = task.EstimatedMinutes - checkIn.AvailableMinutes;
            score += overflow <= 15 ? 12 : 2;
            tags.Add($"Needs +{overflow}m");
        }

        // 3. Mental Effort Fit (up to 20 pts)
        var targetEffort = checkIn.PreferredEffort ?? checkIn.CurrentEnergy switch
        {
            EnergyLevel.Low => MentalEffort.Light,
            EnergyLevel.Medium => MentalEffort.Moderate,
            _ => MentalEffort.Deep
        };

        var effortDiff = Math.Abs((int)task.MentalEffort - (int)targetEffort);
        if (effortDiff == 0)
        {
            score += 20;
            if (checkIn.PreferredEffort.HasValue)
            {
                tags.Add($"{task.MentalEffort} focus");
            }
        }
        else if (effortDiff == 1)
        {
            score += 12;
        }
        else
        {
            score += 4;
        }

        // 4. Due Date Nudge (up to 5 pts)
        if (task.DueDate.HasValue && task.DueDate.Value.Date <= DateTime.Today)
        {
            score += 5;
            tags.Add("Due today");
        }

        score = Math.Clamp(score, 0, 100);

        var primaryReason = reasons.Count > 0
            ? $"Recommended because it {string.Join(" and ", reasons.Take(2))}."
            : "Available in your backlog, though it may require more energy or time than selected.";

        return new TaskRecommendation
        {
            Task = task,
            MatchScore = score,
            PrimaryReason = primaryReason,
            MatchTags = tags.Take(3).ToList()
        };
    }
}
