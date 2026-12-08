using System.Data;
using Dapper;
using EducationExam.Application.Abstractions;
using EducationExam.Domain.Enums;
using Microsoft.Data.SqlClient;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class SettingsRepository(ISqlConnectionFactory db) : ISettingsRepository
{
    public async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var rows = await c.QueryAsync<(string Key, string Value)>(new CommandDefinition(
            "SELECT [Key], Value FROM dbo.Settings", cancellationToken: ct));
        return rows.ToDictionary(r => r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<SettingRow>> GetDetailsAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<SettingRow>(new CommandDefinition(
            "SELECT [Key], Value, Description, UpdatedAt FROM dbo.Settings WHERE IsEncrypted = 0", cancellationToken: ct))).AsList();
    }

    public async Task UpsertAsync(IReadOnlyDictionary<string, string> values, DateTime now, CancellationToken ct)
    {
        const string sql =
            """
            UPDATE dbo.Settings SET Value = @Value, UpdatedAt = @Now WHERE [Key] = @Key;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.Settings ([Key], Value, UpdatedAt) VALUES (@Key, @Value, @Now);
            """;
        await using var c = await db.OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        foreach (var (key, value) in values)
            await c.ExecuteAsync(new CommandDefinition(sql,
                new { Key = SqlParams.Varchar(key, 100), Value = value, Now = now }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
    }
}

public sealed class ExamRepository(ISqlConnectionFactory db) : IExamRepository
{
    private const string HeaderSelect =
        """
        SELECT e.Id, e.UserId, u.UserName, e.Status, e.Mode, e.FilterJson, e.QuestionCount, e.DurationMinutes, e.WrongPenaltyRatio,
               e.StartedAt, e.ExpiresAt, e.FinishedAt, e.CorrectCount, e.WrongCount, e.BlankCount, e.Net, e.Score,
               (SELECT ISNULL(SUM(eq.Points), 0) FROM dbo.ExamQuestions eq WHERE eq.ExamId = e.Id) AS MaxScore
        FROM dbo.Exams e
        JOIN dbo.Users u ON u.Id = e.UserId
        """;

    public async Task<long?> GetActiveExamIdAsync(int userId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT Id FROM dbo.Exams WHERE UserId = @userId AND Status = 1", new { userId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<int>> DrawQuestionIdsAsync(DrawCriteria criteria, int count, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var ids = await c.QueryAsync<int>(new CommandDefinition(
            """
            -- Questions the user has already seen are collected once (via IX_Exams_User_StartedAt), not probed per candidate.
            WITH seen AS (
                SELECT DISTINCT eq.QuestionId
                FROM dbo.Exams e
                JOIN dbo.ExamQuestions eq ON eq.ExamId = e.Id
                WHERE e.UserId = @userId
            )
            SELECT TOP (@count) q.Id
            FROM dbo.Questions q
            LEFT JOIN seen s ON s.QuestionId = q.Id
            WHERE q.Status = 2 AND q.CategoryId IN @categoryIds AND q.DifficultyId IN @difficultyIds
            ORDER BY CASE WHEN s.QuestionId IS NULL THEN 0 ELSE 1 END, NEWID()
            """,
            new { count, criteria.UserId, categoryIds = criteria.CategoryIds, difficultyIds = criteria.DifficultyIds },
            cancellationToken: ct));
        return ids.AsList();
    }

    public async Task<long?> CreateAsync(NewExam exam, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        try
        {
            var examId = await c.ExecuteScalarAsync<long>(new CommandDefinition(
                """
                INSERT INTO dbo.Exams (UserId, Status, Mode, MockTemplateId, FilterJson, QuestionCount, DurationMinutes, WrongPenaltyRatio, StartedAt, ExpiresAt)
                OUTPUT INSERTED.Id
                VALUES (@UserId, 1, @Mode, @MockTemplateId, @FilterJson, @QuestionCount, @DurationMinutes, @WrongPenaltyRatio, @StartedAt, @ExpiresAt)
                """,
                new
                {
                    exam.UserId, Mode = (byte)exam.Mode, exam.MockTemplateId, exam.FilterJson, QuestionCount = (byte)exam.QuestionIds.Count, exam.DurationMinutes,
                    exam.WrongPenaltyRatio, exam.StartedAt, exam.ExpiresAt
                }, tx, cancellationToken: ct));

            // Snapshot points and correct option; order is the random draw order.
            var order = exam.QuestionIds.Select((id, i) => new { Id = id, OrderNo = (byte)(i + 1), SectionNo = exam.SectionNos?[i] }).ToList();
            await c.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO dbo.ExamQuestions (ExamId, OrderNo, QuestionId, Points, CorrectOption, SectionNo)
                SELECT @examId, o.OrderNo, q.Id, d.Points, q.CorrectOption, o.SectionNo
                FROM OPENJSON(@order) WITH (Id INT '$.Id', OrderNo TINYINT '$.OrderNo', SectionNo TINYINT '$.SectionNo') o
                JOIN dbo.Questions q ON q.Id = o.Id
                JOIN dbo.DifficultyLevels d ON d.Id = q.DifficultyId
                """,
                new { examId, order = System.Text.Json.JsonSerializer.Serialize(order) }, tx, cancellationToken: ct));

            await tx.CommitAsync(ct);
            return examId;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            await tx.RollbackAsync(ct);
            return null; // UX_Exams_User_InProgress: concurrent start
        }
    }

    public async Task<ExamHeader?> GetHeaderAsync(long examId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<ExamHeader>(new CommandDefinition(
            HeaderSelect + " WHERE e.Id = @examId", new { examId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<ExamQuestionRow>> GetQuestionsAsync(long examId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<ExamQuestionRow>(new CommandDefinition(
            """
            SELECT eq.OrderNo, eq.QuestionId, q.CategoryId, q.DifficultyId, q.Text,
                   q.OptionA, q.OptionB, q.OptionC, q.OptionD, q.OptionE, q.ImagePath, q.Explanation,
                   eq.Points, eq.CorrectOption, eq.SelectedOption, eq.IsCorrect, eq.EarnedPoints, eq.SectionNo
            FROM dbo.ExamQuestions eq
            JOIN dbo.Questions q ON q.Id = eq.QuestionId
            WHERE eq.ExamId = @examId
            ORDER BY eq.OrderNo
            """, new { examId }, cancellationToken: ct))).AsList();
    }

    public async Task<bool> SaveAnswerAsync(long examId, int userId, byte orderNo, string? option, bool lockOnce, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE eq
            SET SelectedOption = @option, AnsweredAt = CASE WHEN @option IS NULL THEN NULL ELSE @now END
            FROM dbo.ExamQuestions eq
            JOIN dbo.Exams e ON e.Id = eq.ExamId
            WHERE eq.ExamId = @examId AND eq.OrderNo = @orderNo
              AND e.UserId = @userId AND e.Status = 1 AND e.ExpiresAt > @now
              AND (@lockOnce = 0 OR (eq.SelectedOption IS NULL AND @option IS NOT NULL))
            """,
            new { examId, userId, orderNo, option = SqlParams.Char(option), lockOnce, now },
            cancellationToken: ct)) > 0;
    }

    public async Task<IReadOnlyList<ReviewPoolRow>> GetReviewPoolAsync(int userId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<ReviewPoolRow>(new CommandDefinition(
            """
            WITH answers AS (
                SELECT eq.QuestionId, eq.IsCorrect,
                       ROW_NUMBER() OVER (PARTITION BY eq.QuestionId ORDER BY e.FinishedAt DESC, e.Id DESC) AS rn
                FROM dbo.Exams e
                JOIN dbo.ExamQuestions eq ON eq.ExamId = e.Id
                WHERE e.UserId = @userId AND e.Status IN (2, 3)
            )
            SELECT q.Id AS QuestionId, q.CategoryId
            FROM answers a
            JOIN dbo.Questions q ON q.Id = a.QuestionId
            WHERE a.rn = 1 AND ISNULL(a.IsCorrect, 0) = 0 AND q.Status = 2
            """, new { userId }, cancellationToken: ct))).AsList();
    }

    public async Task<bool> FinishAsync(long examId, ExamStatus status, DateTime finishedAt, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        await using var tx = await c.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Lock the exam row; only an in-progress exam is scored (idempotent, race-safe).
        var penalty = await c.ExecuteScalarAsync<decimal?>(new CommandDefinition(
            "SELECT WrongPenaltyRatio FROM dbo.Exams WITH (UPDLOCK, ROWLOCK) WHERE Id = @examId AND Status = 1",
            new { examId }, tx, cancellationToken: ct));
        if (penalty is null)
        {
            await tx.RollbackAsync(ct);
            return false;
        }

        await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.ExamQuestions
            SET IsCorrect = CASE WHEN SelectedOption IS NULL THEN NULL WHEN SelectedOption = CorrectOption THEN 1 ELSE 0 END,
                EarnedPoints = CASE WHEN SelectedOption IS NULL THEN 0
                                    WHEN SelectedOption = CorrectOption THEN Points
                                    ELSE -ROUND(Points * @penalty, 2) END
            WHERE ExamId = @examId;

            UPDATE e
            SET Status = @status, FinishedAt = @finishedAt,
                CorrectCount = s.CorrectCount, WrongCount = s.WrongCount, BlankCount = s.BlankCount,
                Net = s.CorrectCount - s.WrongCount * @penalty, Score = s.Score
            FROM dbo.Exams e
            CROSS APPLY (
                SELECT SUM(CASE WHEN IsCorrect = 1 THEN 1 ELSE 0 END) AS CorrectCount,
                       SUM(CASE WHEN IsCorrect = 0 THEN 1 ELSE 0 END) AS WrongCount,
                       SUM(CASE WHEN IsCorrect IS NULL THEN 1 ELSE 0 END) AS BlankCount,
                       ISNULL(SUM(EarnedPoints), 0) AS Score
                FROM dbo.ExamQuestions WHERE ExamId = e.Id) s
            WHERE e.Id = @examId;
            """,
            new { examId, penalty, status = (byte)status, finishedAt }, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<long>> GetExpiredExamIdsAsync(DateTime now, int top, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<long>(new CommandDefinition(
            "SELECT TOP (@top) Id FROM dbo.Exams WHERE Status = 1 AND ExpiresAt <= @now ORDER BY ExpiresAt",
            new { top, now }, cancellationToken: ct))).AsList();
    }

    public async Task<(IReadOnlyList<ExamHeader> Items, int Total)> ListByUserAsync(int userId, int page, int pageSize, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT COUNT(*) FROM dbo.Exams WHERE UserId = @userId;
            {HeaderSelect}
            WHERE e.UserId = @userId
            ORDER BY e.StartedAt DESC OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;
            """, new { userId, offset = (page - 1) * pageSize, pageSize }, cancellationToken: ct));
        var total = await multi.ReadSingleAsync<int>();
        var items = (await multi.ReadAsync<ExamHeader>()).AsList();
        return (items, total);
    }
}
