using EducationExam.Application.Features.Badges;

namespace EducationExam.Tests.Badges;

public class BadgeStreakTests
{
    private static readonly DateTime Today = new(2026, 12, 10, 15, 30, 0);

    private static List<DateTime> Days(params int[] daysAgo) => daysAgo.Select(d => Today.Date.AddDays(-d)).ToList();

    [Fact]
    public void NoActivity_IsZero() => Assert.Equal((0, 0), BadgeCatalog.Streaks([], Today));

    [Fact]
    public void ConsecutiveDaysEndingToday() => Assert.Equal((3, 3), BadgeCatalog.Streaks(Days(0, 1, 2), Today));

    [Fact]
    public void EndingYesterday_StillCurrent() => Assert.Equal((2, 2), BadgeCatalog.Streaks(Days(1, 2), Today));

    [Fact]
    public void GapOfTwoDays_BreaksCurrent_KeepsBest() => Assert.Equal((0, 4), BadgeCatalog.Streaks(Days(2, 3, 4, 5), Today));

    [Fact]
    public void BestIsLongestRun() => Assert.Equal((1, 3), BadgeCatalog.Streaks(Days(0, 5, 6, 7, 9), Today));

    [Fact]
    public void Progress_IsCappedAtTarget()
    {
        var badge = BadgeCatalog.All.First(b => b.Code == "solved-100");
        Assert.Equal(100, BadgeCatalog.Progress(badge, new() { SolvedCount = 250 }, 0));
        Assert.Equal(40, BadgeCatalog.Progress(badge, new() { SolvedCount = 40 }, 0));
    }

    [Fact]
    public void Codes_AreUnique() =>
        Assert.Equal(BadgeCatalog.All.Count, BadgeCatalog.All.Select(b => b.Code).Distinct().Count());
}
