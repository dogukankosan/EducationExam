namespace EducationExam.Application.Features.League;

public enum LeaguePeriod
{
    Weekly = 1,
    Monthly = 2,
    AllTime = 3
}

public sealed record LeagueEntryDto(
    int Rank, int UserId, string UserName, string FullName, int ExamCount, int SolvedCount,
    int CorrectCount, int WrongCount, int BlankCount, decimal Net, decimal Score, decimal SuccessRate, string? AvatarUrl);

public sealed record LeagueDto(
    string Period, int Offset, DateTime? PeriodStart, DateTime? PeriodEnd, bool IsCurrent, DateTime? NextResetAt,
    IReadOnlyList<LeagueEntryDto> Entries, LeagueEntryDto? Me, int TotalCount, int ActiveCount, int Page, int PageSize);

public sealed record CategoryStatDto(
    int CategoryId, string CategoryPath, int CorrectCount, int WrongCount, int BlankCount, decimal Score, decimal SuccessRate);

public sealed record RecentExamDto(DateTime StartedAt, DateTime? FinishedAt, string Status, int CorrectCount, int WrongCount, int BlankCount, decimal Net, decimal Score);

public sealed record UserStatsDto(
    int UserId, string UserName, string FullName, string? AvatarUrl,
    LeagueEntryDto? Weekly, LeagueEntryDto? Monthly, LeagueEntryDto? AllTime,
    IReadOnlyList<CategoryStatDto> Categories, IReadOnlyList<RecentExamDto> RecentExams);

/// <summary>Period boundaries in Turkey local time. Weeks start Monday 00:00.</summary>
public static class LeaguePeriods
{
    public const int MaxOffset = 104;

    public static (DateTime? Start, DateTime? End) GetRange(LeaguePeriod period, int offset, DateTime now)
    {
        offset = Math.Clamp(offset, 0, MaxOffset);
        var today = now.Date;
        switch (period)
        {
            case LeaguePeriod.Weekly:
                var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
                var weekStart = today.AddDays(-daysSinceMonday - 7 * offset);
                return (weekStart, weekStart.AddDays(7));
            case LeaguePeriod.Monthly:
                var monthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-offset);
                return (monthStart, monthStart.AddMonths(1));
            default:
                return (null, null);
        }
    }

    public static decimal SuccessRate(int correct, int wrong) =>
        correct + wrong == 0 ? 0 : Math.Round(correct * 100m / (correct + wrong), 1);
}
