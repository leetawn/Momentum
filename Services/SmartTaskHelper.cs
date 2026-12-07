using System.Text.RegularExpressions;
using Momentum.Models;

namespace Momentum.Services;

public sealed partial class SmartTaskHelper
{
    public IReadOnlyList<TaskItem> ParseBrainDump(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return [];

        var results = new List<TaskItem>();
        var lines = rawText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            line = BulletPrefixRegex().Replace(line, string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            var minutes = 30;
            var durationMatch = DurationTokenRegex().Match(line);
            if (durationMatch.Success && int.TryParse(durationMatch.Groups[1].Value, out var val))
            {
                var unit = durationMatch.Groups[2].Value.ToLowerInvariant();
                minutes = unit.StartsWith('h') ? val * 60 : val;
                minutes = Math.Clamp(minutes, 5, 240);
                line = DurationTokenRegex().Replace(line, " ").Trim();
            }

            var lower = line.ToLowerInvariant();

            var category = TaskCategory.Work;
            if (ContainsAny(lower, "workout", "gym", "run", "walk", "stretch", "yoga", "water", "sleep", "doctor"))
            {
                category = TaskCategory.Health;
            }
            else if (ContainsAny(lower, "study", "lecture", "read", "course", "chapter", "notes", "exam", "quiz", "research"))
            {
                category = TaskCategory.Learning;
            }
            else if (ContainsAny(lower, "email", "inbox", "reply", "triage", "invoice", "bill", "file", "admin", "schedule", "clean"))
            {
                category = TaskCategory.Admin;
            }
            else if (ContainsAny(lower, "groceries", "errand", "home", "family", "call", "gift", "pack"))
            {
                category = TaskCategory.Personal;
            }

            var energy = EnergyLevel.Medium;
            if (ContainsAny(lower, "high", "deep", "architect", "design", "spec", "implement", "build", "debug", "refactor", "write", "draft"))
            {
                energy = EnergyLevel.High;
            }
            else if (ContainsAny(lower, "low", "quick", "easy", "email", "inbox", "clean", "sort", "stretch", "walk", "archive") || minutes <= 15)
            {
                energy = EnergyLevel.Low;
            }

            // Strip standalone trailing energy hint tokens like "high" or "#high"
            line = EnergyHintRegex().Replace(line, " ").Trim(' ', '-', ',', ';');
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.Length > 160) line = line[..160];

            var effort = energy switch
            {
                EnergyLevel.High => MentalEffort.Deep,
                EnergyLevel.Low => MentalEffort.Light,
                _ => MentalEffort.Moderate
            };

            results.Add(new TaskItem
            {
                Title = line,
                EnergyLevel = energy,
                EstimatedMinutes = minutes,
                MentalEffort = effort,
                Category = category
            });
        }

        return results;
    }

    public IReadOnlyList<string> SuggestMicroSteps(
        string title,
        TaskCategory category,
        MentalEffort effort,
        int estimatedMinutes)
    {
        var cleanTitle = title.Trim();
        if (string.IsNullOrWhiteSpace(cleanTitle)) return [];

        var stepCount = estimatedMinutes >= 45 || effort == MentalEffort.Deep ? 4 : 3;

        List<string> steps = category switch
        {
            TaskCategory.Learning =>
            [
                $"Skim headings and key goals for {ShortSubject(cleanTitle)}",
                "Read or review core material and note 3 key takeaways",
                "Summarize concepts in your own words without looking",
                "Capture open questions or follow-up practice items"
            ],
            TaskCategory.Admin =>
            [
                $"Gather required links or details for {ShortSubject(cleanTitle)}",
                "Handle the quick decisions and replies first",
                "Verify confirmation, archive thread, and wrap up"
            ],
            TaskCategory.Health =>
            [
                $"Set aside screens and prepare for {ShortSubject(cleanTitle)}",
                "Complete the main session at a steady pace",
                "Cool down, hydrate, and note how you feel"
            ],
            TaskCategory.Personal =>
            [
                $"List what is needed before starting {ShortSubject(cleanTitle)}",
                "Complete the core action step",
                "Double-check anything left over"
            ],
            _ when effort == MentalEffort.Deep =>
            [
                $"Define the exact finish line for {ShortSubject(cleanTitle)}",
                "Outline structure or approach before diving in",
                "Execute the core deep-focus implementation pass",
                "Review edge cases, clean up, and verify results"
            ],
            _ =>
            [
                $"Open workspace and gather context for {ShortSubject(cleanTitle)}",
                "Complete the primary deliverable",
                "Quick quality check and mark ready"
            ]
        };

        return steps.Take(stepCount).ToList();
    }

    private static string ShortSubject(string title) =>
        title.Length <= 42 ? title : $"{title[..39]}...";

    private static bool ContainsAny(string text, params string[] terms) =>
        terms.Any(term => Regex.IsMatch(text, $@"\b{Regex.Escape(term)}\b", RegexOptions.IgnoreCase));

    [GeneratedRegex(@"^(?:[-*•]+|\d+[.)]|\[[ xX]?\])\s*")]
    private static partial Regex BulletPrefixRegex();

    [GeneratedRegex(@"(?:^|\s)(\d{1,3})\s*(min(?:utes?)?|m|hrs?|hours?|h)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DurationTokenRegex();

    [GeneratedRegex(@"(?:^|\s)[#@]?(high|medium|low)(?:\s+energy)?$", RegexOptions.IgnoreCase)]
    private static partial Regex EnergyHintRegex();
}
