using EducationExam.Domain.Enums;

namespace EducationExam.Application.Abstractions;

public sealed record NewQuestionReport(int QuestionId, int UserId, long? ExamId, ReportReason Reason, string? Note, DateTime CreatedAt);

public sealed class QuestionReportRow
{
    public int Id { get; set; }
    public int QuestionId { get; set; }
    public string QuestionText { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public QuestionStatus QuestionStatus { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public long? ExamId { get; set; }
    public ReportReason Reason { get; set; }
    public string? Note { get; set; }
    public ReportStatus Status { get; set; }
    public string? AdminNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedByUserName { get; set; }
    /// <summary>Open reports of the same question (to spot questions many users complain about).</summary>
    public int OpenCountForQuestion { get; set; }
}

public sealed record ReportQuery(ReportStatus? Status, int? QuestionId, int Page, int PageSize);

public interface IQuestionReportRepository
{
    /// <summary>Question id at <paramref name="orderNo"/> of the exam, only if the exam belongs to the user.</summary>
    Task<int?> GetExamQuestionIdAsync(long examId, int userId, byte orderNo, CancellationToken ct);

    /// <summary>Returns the new id, or null if the user already has an open report for the question.</summary>
    Task<int?> CreateAsync(NewQuestionReport report, CancellationToken ct);

    Task<(IReadOnlyList<QuestionReportRow> Items, int Total)> ListAsync(ReportQuery query, CancellationToken ct);

    /// <summary>Closes an open report. Returns false if it does not exist or is already closed.</summary>
    Task<bool> CloseAsync(int id, ReportStatus status, string? adminNote, int adminId, DateTime now, CancellationToken ct);

    /// <summary>Closes all open reports of a question (e.g. after the question was fixed). Returns how many.</summary>
    Task<int> CloseAllForQuestionAsync(int questionId, ReportStatus status, string? adminNote, int adminId, DateTime now, CancellationToken ct);

    Task<int> CountOpenAsync(CancellationToken ct);

    /// <summary>Order numbers of the exam's questions the user has reported (any status).</summary>
    Task<IReadOnlyList<byte>> GetReportedOrderNosAsync(long examId, int userId, CancellationToken ct);
}
