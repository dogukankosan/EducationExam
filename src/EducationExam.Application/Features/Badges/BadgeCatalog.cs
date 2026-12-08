using EducationExam.Application.Abstractions;

namespace EducationExam.Application.Features.Badges;

public enum BadgeKind
{
    Streak,
    Solved,
    Ace,
    Perfect
}

/// <param name="Target">Days for streaks, questions for solved; 1 for one-off achievements.</param>
public sealed record BadgeDefinition(string Code, string Name, string Description, string Icon, string Color, BadgeKind Kind, int Target);

/// <summary>All badges. Codes are stored in UserBadges: never rename or reuse one.</summary>
public static class BadgeCatalog
{
    public static readonly IReadOnlyList<BadgeDefinition> All =
    [
        new("streak-3", "Isınma turu", "3 gün üst üste sınav çöz", "fire", "warning", BadgeKind.Streak, 3),
        new("streak-7", "Haftalık seri", "7 gün üst üste sınav çöz", "fire", "orange", BadgeKind.Streak, 7),
        new("streak-30", "Durdurulamaz", "30 gün üst üste sınav çöz", "fire", "danger", BadgeKind.Streak, 30),
        new("solved-100", "İlk 100", "100 soru çöz", "check2-square", "info", BadgeKind.Solved, 100),
        new("solved-500", "Soru avcısı", "500 soru çöz", "check2-square", "primary", BadgeKind.Solved, 500),
        new("solved-1000", "Bin soru", "1.000 soru çöz", "check2-all", "purple", BadgeKind.Solved, 1000),
        new("solved-5000", "Soru makinesi", "5.000 soru çöz", "lightning-charge-fill", "dark", BadgeKind.Solved, 5000),
        new("ace-90", "Keskin nişancı", "En az 10 soruluk bir sınav ya da denemede %90 doğru yap", "bullseye", "success", BadgeKind.Ace, 1),
        new("perfect", "Kusursuz", "En az 10 soruluk bir sınav ya da denemede hepsini doğru yap", "trophy-fill", "gold", BadgeKind.Perfect, 1)
    ];

    /// <summary>Current progress toward a badge (capped at its target).</summary>
    public static int Progress(BadgeDefinition b, BadgeStats stats, int bestStreak) => Math.Min(b.Target, b.Kind switch
    {
        BadgeKind.Streak => bestStreak,
        BadgeKind.Solved => stats.SolvedCount,
        BadgeKind.Ace => stats.HasAce ? 1 : 0,
        BadgeKind.Perfect => stats.HasPerfect ? 1 : 0,
        _ => 0
    });

    /// <summary>(current, best) streak in days. Current counts only if the last active day is today or yesterday.</summary>
    public static (int Current, int Best) Streaks(IReadOnlyList<DateTime> daysNewestFirst, DateTime today)
    {
        int best = 0, run = 0, current = 0;
        DateTime? prev = null;
        foreach (var day in daysNewestFirst.Select(d => d.Date))
        {
            run = prev is { } p && (p - day).Days == 1 ? run + 1 : 1;
            best = Math.Max(best, run);
            prev = day;
        }

        if (daysNewestFirst.Count > 0 && (today.Date - daysNewestFirst[0].Date).Days <= 1)
        {
            current = 1;
            for (var i = 1; i < daysNewestFirst.Count && (daysNewestFirst[i - 1].Date - daysNewestFirst[i].Date).Days == 1; i++)
                current++;
        }
        return (current, best);
    }
}
