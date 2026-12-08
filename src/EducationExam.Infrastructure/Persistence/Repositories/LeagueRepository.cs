using Dapper;
using EducationExam.Application.Abstractions;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class LeagueRepository(ISqlConnectionFactory db) : ILeagueRepository
{
    private static readonly DateTime MinDate = new(2000, 1, 1);
    private static readonly DateTime MaxDate = new(9999, 1, 1);

    public async Task<IReadOnlyList<LeagueRow>> GetStandingsAsync(DateTime? start, DateTime? end, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        // Aggregate finished exams first (IX_Exams_Finished_League), then attach every active user.
        return (await c.QueryAsync<LeagueRow>(new CommandDefinition(
            """
            WITH s AS (
                SELECT UserId, COUNT(*) AS ExamCount,
                       SUM(CAST(CorrectCount AS INT)) AS CorrectCount,
                       SUM(CAST(WrongCount AS INT)) AS WrongCount,
                       SUM(CAST(BlankCount AS INT)) AS BlankCount,
                       SUM(Net) AS Net, SUM(Score) AS Score
                FROM dbo.Exams
                WHERE Status IN (2, 3) AND Mode IN (1, 4) AND FinishedAt >= @start AND FinishedAt < @end
                GROUP BY UserId
            )
            SELECT RANK() OVER (ORDER BY ISNULL(s.Score, 0) DESC, ISNULL(s.Net, 0) DESC) AS Rank,
                   u.Id AS UserId, u.UserName, u.FullName, u.AvatarPath,
                   ISNULL(s.ExamCount, 0) AS ExamCount, ISNULL(s.CorrectCount, 0) AS CorrectCount,
                   ISNULL(s.WrongCount, 0) AS WrongCount, ISNULL(s.BlankCount, 0) AS BlankCount,
                   ISNULL(s.Net, 0) AS Net, ISNULL(s.Score, 0) AS Score
            FROM dbo.Users u
            LEFT JOIN s ON s.UserId = u.Id
            WHERE u.IsActive = 1
            ORDER BY Rank, u.FullName
            """,
            new { start = start ?? MinDate, end = end ?? MaxDate }, cancellationToken: ct))).AsList();
    }

    public async Task<IReadOnlyList<CategoryStatRow>> GetCategoryStatsAsync(int userId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<CategoryStatRow>(new CommandDefinition(
            """
            SELECT q.CategoryId,
                   SUM(CASE WHEN eq.IsCorrect = 1 THEN 1 ELSE 0 END) AS CorrectCount,
                   SUM(CASE WHEN eq.IsCorrect = 0 THEN 1 ELSE 0 END) AS WrongCount,
                   SUM(CASE WHEN eq.IsCorrect IS NULL THEN 1 ELSE 0 END) AS BlankCount,
                   ISNULL(SUM(eq.EarnedPoints), 0) AS Score
            FROM dbo.Exams e
            JOIN dbo.ExamQuestions eq ON eq.ExamId = e.Id
            JOIN dbo.Questions q ON q.Id = eq.QuestionId
            WHERE e.UserId = @userId AND e.Status IN (2, 3)
            GROUP BY q.CategoryId
            """, new { userId }, cancellationToken: ct))).AsList();
    }

    public async Task<IReadOnlyList<RecentExamRow>> GetRecentExamsAsync(int userId, int top, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<RecentExamRow>(new CommandDefinition(
            """
            SELECT TOP (@top) StartedAt, FinishedAt, Status, CorrectCount, WrongCount, BlankCount, Net, Score
            FROM dbo.Exams
            WHERE UserId = @userId AND Status IN (2, 3) AND Mode IN (1, 4)
            ORDER BY FinishedAt DESC
            """, new { userId, top }, cancellationToken: ct))).AsList();
    }
}
