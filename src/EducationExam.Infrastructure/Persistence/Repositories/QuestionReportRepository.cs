using Dapper;
using EducationExam.Application.Abstractions;
using EducationExam.Domain.Enums;
using Microsoft.Data.SqlClient;

namespace EducationExam.Infrastructure.Persistence.Repositories;

public sealed class QuestionReportRepository(ISqlConnectionFactory db) : IQuestionReportRepository
{
    public async Task<int?> GetExamQuestionIdAsync(long examId, int userId, byte orderNo, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<int?>(new CommandDefinition(
            """
            SELECT eq.QuestionId
            FROM dbo.ExamQuestions eq
            JOIN dbo.Exams e ON e.Id = eq.ExamId
            WHERE eq.ExamId = @examId AND eq.OrderNo = @orderNo AND e.UserId = @userId
            """, new { examId, userId, orderNo }, cancellationToken: ct));
    }

    public async Task<int?> CreateAsync(NewQuestionReport report, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        try
        {
            return await c.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                INSERT INTO dbo.QuestionReports (QuestionId, UserId, ExamId, Reason, Note, CreatedAt)
                OUTPUT INSERTED.Id VALUES (@QuestionId, @UserId, @ExamId, @Reason, @Note, @CreatedAt)
                """, new { report.QuestionId, report.UserId, report.ExamId, Reason = (byte)report.Reason, report.Note, report.CreatedAt },
                cancellationToken: ct));
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return null; // UX_QuestionReports_OpenPerUser
        }
    }

    public async Task<(IReadOnlyList<QuestionReportRow> Items, int Total)> ListAsync(ReportQuery query, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        var args = new { status = (byte?)query.Status, query.QuestionId, offset = (query.Page - 1) * query.PageSize, query.PageSize };
        const string where = "WHERE (@status IS NULL OR r.Status = @status) AND (@QuestionId IS NULL OR r.QuestionId = @QuestionId)";
        using var multi = await c.QueryMultipleAsync(new CommandDefinition(
            $"""
            SELECT COUNT(*) FROM dbo.QuestionReports r {where};
            SELECT r.Id, r.QuestionId, LEFT(q.Text, 300) AS QuestionText, q.CategoryId, q.Status AS QuestionStatus,
                   r.UserId, u.UserName, u.FullName, r.ExamId, r.Reason, r.Note, r.Status, r.AdminNote, r.CreatedAt, r.ResolvedAt,
                   rb.UserName AS ResolvedByUserName,
                   (SELECT COUNT(*) FROM dbo.QuestionReports o WHERE o.QuestionId = r.QuestionId AND o.Status = 1) AS OpenCountForQuestion
            FROM dbo.QuestionReports r
            JOIN dbo.Questions q ON q.Id = r.QuestionId
            JOIN dbo.Users u ON u.Id = r.UserId
            LEFT JOIN dbo.Users rb ON rb.Id = r.ResolvedByUserId
            {where}
            ORDER BY r.CreatedAt DESC, r.Id DESC
            OFFSET @offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """, args, cancellationToken: ct));
        var total = await multi.ReadSingleAsync<int>();
        var items = (await multi.ReadAsync<QuestionReportRow>()).ToList();
        return (items, total);
    }

    public async Task<bool> CloseAsync(int id, ReportStatus status, string? adminNote, int adminId, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.QuestionReports
            SET Status = @status, AdminNote = @adminNote, ResolvedAt = @now, ResolvedByUserId = @adminId
            WHERE Id = @id AND Status = 1
            """, new { id, status = (byte)status, adminNote, adminId, now }, cancellationToken: ct)) == 1;
    }

    public async Task<int> CloseAllForQuestionAsync(int questionId, ReportStatus status, string? adminNote, int adminId, DateTime now, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE dbo.QuestionReports
            SET Status = @status, AdminNote = @adminNote, ResolvedAt = @now, ResolvedByUserId = @adminId
            WHERE QuestionId = @questionId AND Status = 1
            """, new { questionId, status = (byte)status, adminNote, adminId, now }, cancellationToken: ct));
    }

    public async Task<int> CountOpenAsync(CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM dbo.QuestionReports WHERE Status = 1", cancellationToken: ct));
    }

    public async Task<IReadOnlyList<byte>> GetReportedOrderNosAsync(long examId, int userId, CancellationToken ct)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<byte>(new CommandDefinition(
            """
            SELECT DISTINCT eq.OrderNo
            FROM dbo.QuestionReports r
            JOIN dbo.ExamQuestions eq ON eq.ExamId = r.ExamId AND eq.QuestionId = r.QuestionId
            WHERE r.ExamId = @examId AND r.UserId = @userId
            ORDER BY eq.OrderNo
            """, new { examId, userId }, cancellationToken: ct))).ToList();
    }
}
