using System.Text.Json;
using Dapper;
using EducationExam.Application.Abstractions;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class BadgeRepository(ISqlConnectionFactory db) : IBadgeRepository
{
    public async Task<BadgeStats> GetStatsAsync(int userId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            """
            SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Users WHERE Id = @userId) THEN 1 ELSE 0 END AS BIT) AS UserExists,
                   (SELECT COUNT(*) FROM dbo.ExamQuestions eq JOIN dbo.Exams e ON e.Id = eq.ExamId
                    WHERE e.UserId = @userId AND e.Status IN (2, 3) AND eq.SelectedOption IS NOT NULL) AS SolvedCount,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Exams WHERE UserId = @userId AND Status IN (2, 3) AND Mode IN (1, 4)
                        AND QuestionCount >= 10 AND CorrectCount * 10 >= QuestionCount * 9) THEN 1 ELSE 0 END AS BIT) AS HasAce,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Exams WHERE UserId = @userId AND Status IN (2, 3) AND Mode IN (1, 4)
                        AND QuestionCount >= 10 AND CorrectCount = QuestionCount) THEN 1 ELSE 0 END AS BIT) AS HasPerfect;
            SELECT DISTINCT CAST(FinishedAt AS DATE) AS Day FROM dbo.Exams
            WHERE UserId = @userId AND Status IN (2, 3) AND CorrectCount + WrongCount > 0
            ORDER BY Day DESC;
            SELECT BadgeCode, EarnedAt FROM dbo.UserBadges WHERE UserId = @userId;
            """, new { userId }, cancellationToken: ct));
        var stats = await multi.ReadSingleAsync<BadgeStats>();
        stats.ActiveDays = (await multi.ReadAsync<DateTime>()).ToList();
        stats.Earned = (await multi.ReadAsync<(string BadgeCode, DateTime EarnedAt)>()).ToDictionary(x => x.BadgeCode, x => x.EarnedAt);
        return stats;
    }

    public async Task<IReadOnlyList<string>> AddAsync(int userId, IReadOnlyCollection<string> codes, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        // Concurrent evaluations (finish + page load) may race: HOLDLOCK makes the existence check and insert atomic.
        return (await c.QueryAsync<string>(new CommandDefinition(
            """
            INSERT INTO dbo.UserBadges (UserId, BadgeCode, EarnedAt)
            OUTPUT INSERTED.BadgeCode
            SELECT @userId, j.value, @now
            FROM OPENJSON(@codes) j
            WHERE NOT EXISTS (SELECT 1 FROM dbo.UserBadges b WITH (UPDLOCK, HOLDLOCK) WHERE b.UserId = @userId AND b.BadgeCode = j.value)
            """, new { userId, now, codes = JsonSerializer.Serialize(codes) }, cancellationToken: ct))).ToList();
    }
}
