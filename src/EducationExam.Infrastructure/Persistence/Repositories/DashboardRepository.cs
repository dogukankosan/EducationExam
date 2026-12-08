using Dapper;
using EducationExam.Application.Abstractions;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class DashboardRepository(ISqlConnectionFactory db) : IDashboardRepository
{
    // Finished rows only (EarnedPoints is set on finish); Review (3) re-solves the user's own mistakes and would skew the rates.
    private const string StatsSource =
        """
        FROM dbo.ExamQuestions eq
        JOIN dbo.Exams e ON e.Id = eq.ExamId
        WHERE eq.EarnedPoints IS NOT NULL AND e.Mode <> 3
        """;

    public async Task<DashboardData> GetAsync(DateTime today, DateTime now, int days, int minAttempts, int top, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var args = new { today, now, week = today.AddDays(-6), from = today.AddDays(-(days - 1)), minAttempts, top };
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT
                (SELECT COUNT(*) FROM dbo.Users WHERE IsActive = 1) AS ActiveUsers,
                (SELECT COUNT(*) FROM dbo.Users WHERE CreatedAt >= @week) AS NewUsers7d,
                (SELECT COUNT(*) FROM dbo.Users WHERE LastLoginAt >= @today) AS LoggedInToday,
                (SELECT COUNT(DISTINCT UserId) FROM dbo.Exams WHERE StartedAt >= @today) AS ExamUsersToday,
                (SELECT COUNT(DISTINCT UserId) FROM dbo.Exams WHERE StartedAt >= @week) AS ExamUsers7d,
                (SELECT COUNT(*) FROM dbo.Exams WHERE Status = 1 AND ExpiresAt > @now) AS ExamsInProgress,
                (SELECT COUNT(*) FROM dbo.Exams WHERE Status IN (2, 3) AND FinishedAt >= @today) AS ExamsFinishedToday,
                (SELECT COUNT(*) FROM dbo.Exams WHERE Status IN (2, 3) AND FinishedAt >= @week) AS ExamsFinished7d,
                (SELECT COUNT(*) FROM dbo.Questions WHERE Status = 2) AS QuestionsPublished,
                (SELECT COUNT(*) FROM dbo.Questions WHERE Status = 1) AS QuestionsDraft,
                (SELECT COUNT(*) FROM dbo.Questions WHERE Status = 3) AS QuestionsArchived,
                (SELECT COUNT(*) FROM dbo.QuestionReports WHERE Status = 1) AS OpenReports;

            SELECT CAST(FinishedAt AS DATE) AS Day, COUNT(*) AS Exams, COUNT(DISTINCT UserId) AS Users
            FROM dbo.Exams WHERE Status IN (2, 3) AND FinishedAt >= @from
            GROUP BY CAST(FinishedAt AS DATE);

            SELECT Mode, COUNT(*) AS Exams FROM dbo.Exams WHERE Status IN (2, 3) AND FinishedAt >= @week GROUP BY Mode;

            SELECT eq.QuestionId, COUNT(*) AS Attempts,
                   SUM(CASE WHEN eq.IsCorrect = 1 THEN 1 ELSE 0 END) AS Correct,
                   SUM(CASE WHEN eq.IsCorrect = 0 THEN 1 ELSE 0 END) AS Wrong,
                   SUM(CASE WHEN eq.IsCorrect IS NULL THEN 1 ELSE 0 END) AS Blank
            INTO #stats
            {StatsSource}
            GROUP BY eq.QuestionId
            HAVING COUNT(*) >= @minAttempts;

            SELECT TOP (@top) s.*, LEFT(q.Text, 200) AS Text, q.CategoryId
            FROM #stats s JOIN dbo.Questions q ON q.Id = s.QuestionId
            WHERE q.Status = 2
            ORDER BY CAST(s.Correct AS FLOAT) / s.Attempts, s.Attempts DESC;

            SELECT TOP (@top) s.*, LEFT(q.Text, 200) AS Text, q.CategoryId
            FROM #stats s JOIN dbo.Questions q ON q.Id = s.QuestionId
            WHERE q.Status = 2
            ORDER BY CAST(s.Correct AS FLOAT) / s.Attempts DESC, s.Attempts DESC;

            DROP TABLE #stats;
            """, args, cancellationToken: ct));

        var totals = await multi.ReadSingleAsync<DashboardTotals>();
        var daily = (await multi.ReadAsync<DailyExamRow>()).ToDictionary(d => d.Day.Date);
        var modes = (await multi.ReadAsync<ModeCountRow>()).ToList();
        var hardest = (await multi.ReadAsync<QuestionStatRow>()).ToList();
        var easiest = (await multi.ReadAsync<QuestionStatRow>()).ToList();

        // One row per day, including days without exams.
        var series = Enumerable.Range(0, days)
            .Select(i => args.from.AddDays(i))
            .Select(d => daily.GetValueOrDefault(d) ?? new DailyExamRow { Day = d })
            .ToList();
        return new DashboardData(totals, series, modes, hardest, easiest);
    }

    public async Task<(QuestionStatRow Stat, IReadOnlyList<OptionCountRow> Options, string CorrectOption)?> GetQuestionStatsAsync(int questionId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT Id AS QuestionId, LEFT(Text, 200) AS Text, CategoryId, CorrectOption FROM dbo.Questions WHERE Id = @questionId;

            SELECT COUNT(*) AS Attempts,
                   ISNULL(SUM(CASE WHEN eq.IsCorrect = 1 THEN 1 ELSE 0 END), 0) AS Correct,
                   ISNULL(SUM(CASE WHEN eq.IsCorrect = 0 THEN 1 ELSE 0 END), 0) AS Wrong,
                   ISNULL(SUM(CASE WHEN eq.IsCorrect IS NULL THEN 1 ELSE 0 END), 0) AS Blank
            {StatsSource} AND eq.QuestionId = @questionId;

            SELECT eq.SelectedOption AS [Option], COUNT(*) AS Count
            {StatsSource} AND eq.QuestionId = @questionId AND eq.SelectedOption IS NOT NULL
            GROUP BY eq.SelectedOption;
            """, new { questionId }, cancellationToken: ct));

        var question = await multi.ReadSingleOrDefaultAsync<(int QuestionId, string Text, int CategoryId, string CorrectOption)>();
        if (question.QuestionId == 0)
            return null;
        var stat = await multi.ReadSingleAsync<QuestionStatRow>();
        stat.QuestionId = question.QuestionId;
        stat.Text = question.Text;
        stat.CategoryId = question.CategoryId;
        var options = (await multi.ReadAsync<OptionCountRow>()).ToList();
        return (stat, options, question.CorrectOption);
    }
}
