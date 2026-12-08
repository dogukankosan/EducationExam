using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using EducationExam.Domain.Enums;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Reports;

public interface IQuestionReportService
{
    /// <summary>User reports the question at <paramref name="orderNo"/> of one of their own exams.</summary>
    Task<Result> CreateAsync(long examId, byte orderNo, CreateReportRequest request, CancellationToken ct);

    /// <summary>Order numbers the current user already reported in this exam.</summary>
    Task<IReadOnlyList<byte>> GetReportedAsync(long examId, CancellationToken ct);

    Task<PagedResult<QuestionReportDto>> ListAsync(ReportStatus? status, int? questionId, int? page, int? pageSize, CancellationToken ct);
    Task<Result> CloseAsync(int id, CloseReportRequest request, CancellationToken ct);
    Task<Result<int>> CloseAllForQuestionAsync(int questionId, CloseReportRequest request, CancellationToken ct);
    Task<int> CountOpenAsync(CancellationToken ct);
}

public sealed class QuestionReportService(
    IQuestionReportRepository reports,
    ICategoryService categoryService,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<CreateReportRequest> createValidator,
    IValidator<CloseReportRequest> closeValidator,
    ILogger<QuestionReportService> logger) : IQuestionReportService
{
    private static readonly Error Unauthenticated = Error.Unauthorized("Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın.");

    public async Task<Result> CreateAsync(long examId, byte orderNo, CreateReportRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthenticated;
        if (await createValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        // Ownership is part of the lookup: another user's exam looks like a missing one.
        if (await reports.GetExamQuestionIdAsync(examId, userId, orderNo, ct) is not { } questionId)
            return Error.NotFound("Soru bulunamadı.");

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        var id = await reports.CreateAsync(new NewQuestionReport(questionId, userId, examId, request.Reason, note, clock.Now), ct);
        if (id is null)
            return Error.Conflict("Bu soru için açık bir bildirimin zaten var. İncelendiğinde kapanacak.");

        logger.LogInformation("User {UserId} reported question {QuestionId} ({Reason}) from exam {ExamId}", userId, questionId, request.Reason, examId);
        return Result.Success();
    }

    public async Task<IReadOnlyList<byte>> GetReportedAsync(long examId, CancellationToken ct) =>
        currentUser.UserId is { } userId ? await reports.GetReportedOrderNosAsync(examId, userId, ct) : [];

    public async Task<PagedResult<QuestionReportDto>> ListAsync(ReportStatus? status, int? questionId, int? page, int? pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var (items, total) = await reports.ListAsync(new ReportQuery(status, questionId, p, size), ct);
        var index = await categoryService.GetIndexAsync(ct);
        var dtos = items.Select(r => new QuestionReportDto(
            r.Id, r.QuestionId, r.QuestionText, index.PathOf(r.CategoryId), r.QuestionStatus.ToString(),
            r.UserId, r.UserName, r.FullName, r.ExamId,
            r.Reason.ToString(), r.Note, r.Status.ToString(), r.AdminNote,
            r.CreatedAt, r.ResolvedAt, r.ResolvedByUserName, r.OpenCountForQuestion)).ToList();
        return new PagedResult<QuestionReportDto>(dtos, total, p, size);
    }

    public async Task<Result> CloseAsync(int id, CloseReportRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } adminId)
            return Unauthenticated;
        if (await closeValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        if (!await reports.CloseAsync(id, request.Status, Clean(request.AdminNote), adminId, clock.Now, ct))
            return Error.NotFound("Açık bildirim bulunamadı (zaten kapatılmış olabilir).");

        logger.LogInformation("Admin {AdminId} closed question report {ReportId} as {Status}", adminId, id, request.Status);
        return Result.Success();
    }

    public async Task<Result<int>> CloseAllForQuestionAsync(int questionId, CloseReportRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } adminId)
            return Unauthenticated;
        if (await closeValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var count = await reports.CloseAllForQuestionAsync(questionId, request.Status, Clean(request.AdminNote), adminId, clock.Now, ct);
        logger.LogInformation("Admin {AdminId} closed {Count} reports of question {QuestionId} as {Status}", adminId, count, questionId, request.Status);
        return count;
    }

    public Task<int> CountOpenAsync(CancellationToken ct) => reports.CountOpenAsync(ct);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
