using EducationExam.Application.Features.League;

namespace EducationExam.Tests.League;

public class LeaguePeriodsTests
{
    [Theory]
    [InlineData("2026-12-07 00:00", "2026-12-07")] // Monday 00:00 -> new week starts
    [InlineData("2026-12-06 23:59", "2026-11-30")] // Sunday night -> previous week
    [InlineData("2026-12-10 15:00", "2026-12-07")] // Thursday
    public void Weekly_StartsMondayMidnight(string now, string expectedStart)
    {
        var (start, end) = LeaguePeriods.GetRange(LeaguePeriod.Weekly, 0, DateTime.Parse(now));

        Assert.Equal(DateTime.Parse(expectedStart), start);
        Assert.Equal(start!.Value.AddDays(7), end);
    }

    [Fact]
    public void Weekly_Offset_GoesBackWholeWeeks()
    {
        var (start, _) = LeaguePeriods.GetRange(LeaguePeriod.Weekly, 2, new DateTime(2026, 12, 10));
        Assert.Equal(new DateTime(2026, 11, 23), start);
    }

    [Fact]
    public void Monthly_Offset_CrossesYear()
    {
        var (start, end) = LeaguePeriods.GetRange(LeaguePeriod.Monthly, 12, new DateTime(2026, 12, 8));
        Assert.Equal(new DateTime(2025, 12, 1), start);
        Assert.Equal(new DateTime(2026, 1, 1), end);
    }

    [Fact]
    public void AllTime_HasNoRange() =>
        Assert.Equal((null, null), LeaguePeriods.GetRange(LeaguePeriod.AllTime, 0, DateTime.Now));

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(3, 1, 75)]
    [InlineData(1, 2, 33.3)]
    public void SuccessRate(int correct, int wrong, decimal expected) =>
        Assert.Equal(expected, LeaguePeriods.SuccessRate(correct, wrong));
}
