using System.Text.Json;
using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using EducationExam.Application.Features.Settings;
using EducationExam.Domain.Enums;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Exams;

public interface IExamService
{
    Task<Result<ExamSessionDto>> StartAsync(StartExamRequest request, CancellationToken ct);
    Task<ExamSessionDto?> GetActiveAsync(CancellationToken ct);
    Task<Result<ExamViewDto>> GetAsync(long examId, CancellationToken ct);
    Task<Result> SaveAnswerAsync(long examId, byte orderNo, SaveAnswerRequest request, CancellationToken ct);
    Task<Result<ExamResultDto>> FinishAsync(long examId, CancellationToken ct);
    Task<Result<PagedResult<ExamListItemDto>>> ListAsync(int? userId, int? page, int? pageSize, CancellationToken ct);

    /// <summary>Closes exams whose time is up (background job). Returns how many were closed.</summary>
    Task<int> FinishExpiredAsync(CancellationToken ct);
}

public sealed class ExamService(
    IExamRepository exams,
    ICategoryService categoryService,
    ISettingsService settingsService,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<StartExamRequest> startValidator,
    ILogger<ExamService> logger) : IExamService
{
    private static readonly Error NotFound = Error.NotFound("Sınav bulunamadı.");
    private static readonly Error Unauthenticated = Error.Unauthorized("Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın.");

    public async Task<Result<ExamSessionDto>> StartAsync(StartExamRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthenticated;
        if (await startValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        if (await exams.GetActiveExamIdAsync(userId, ct) is { } activeId)
        {
            // Lazily close it if time is already up; otherwise the user must continue it.
            if (!await CloseIfExpiredAsync(activeId, ct))
                return Error.Conflict($"Devam eden bir sınavınız var. Önce onu tamamlayın. (Sınav no: {activeId})");
        }

        var settings = await settingsService.GetExamSettingsAsync(ct);
        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);

        var selectedCategories = request.CategoryIds is { Count: > 0 } ids ? ids.Distinct().ToList() : index.Roots.Select(c => c.Id).ToList();
        if (selectedCategories.Any(id => !index.Exists(id)))
            return Error.Validation(new Dictionary<string, string[]> { ["CategoryIds"] = ["Seçilen kategorilerden biri bulunamadı."] });

        var categoryIds = selectedCategories
            .SelectMany(index.SelfAndDescendants)
            .Where(index.IsEffectivelyActive)
            .Distinct()
            .ToList();
        if (categoryIds.Count == 0)
            return Error.Validation(new Dictionary<string, string[]> { ["CategoryIds"] = ["Seçilen kategoriler aktif değil."] });

        var difficultyIds = request.DifficultyIds is { Count: > 0 } d ? d.Distinct().ToList() : difficulties.Keys.ToList();
        if (difficultyIds.Any(id => !difficulties.ContainsKey(id)))
            return Error.Validation(new Dictionary<string, string[]> { ["DifficultyIds"] = ["Seçilen zorluk seviyelerinden biri bulunamadı."] });

        var criteria = new DrawCriteria(userId, categoryIds, difficultyIds);
        var questionIds = await exams.DrawQuestionIdsAsync(criteria, settings.QuestionCount, ct);
        if (questionIds.Count < settings.QuestionCount)
        {
            return Error.Conflict(
                $"Seçtiğiniz kriterlerde yeterli soru yok ({questionIds.Count}/{settings.QuestionCount}). Farklı kategori veya zorluk seçin.");
        }

        var now = clock.Now;
        var filterJson = JsonSerializer.Serialize(new { categoryIds = selectedCategories, difficultyIds });
        var examId = await exams.CreateAsync(new NewExam(
            userId, filterJson, questionIds, (short)settings.DurationMinutes, settings.WrongPenaltyRatio,
            now, now.AddMinutes(settings.DurationMinutes)), ct);

        if (examId is null)
            return Error.Conflict("Devam eden bir sınavınız var. Önce onu tamamlayın.");

        logger.LogInformation("User {UserId} started exam {ExamId} ({Count} questions, {Minutes} min)",
            userId, examId, questionIds.Count, settings.DurationMinutes);

        var header = (await exams.GetHeaderAsync(examId.Value, ct))!;
        return await BuildSessionAsync(header, ct);
    }

    public async Task<ExamSessionDto?> GetActiveAsync(CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return null;
        if (await exams.GetActiveExamIdAsync(userId, ct) is not { } examId)
            return null;
        if (await CloseIfExpiredAsync(examId, ct))
            return null;

        var header = await exams.GetHeaderAsync(examId, ct);
        return header is null ? null : await BuildSessionAsync(header, ct);
    }

    public async Task<Result<ExamViewDto>> GetAsync(long examId, CancellationToken ct)
    {
        var access = await GetAccessibleHeaderAsync(examId, ct);
        if (!access.IsSuccess)
            return access.Error!;

        var header = access.Value;
        if (header.Status == ExamStatus.InProgress && await CloseIfExpiredAsync(examId, ct))
            header = (await exams.GetHeaderAsync(examId, ct))!;

        if (header.Status == ExamStatus.InProgress)
        {
            // Only the owner sees a running exam (admins see it after it is finished).
            if (header.UserId != currentUser.UserId)
                return Error.Forbidden("Devam eden başka bir kullanıcının sınavını görüntüleyemezsiniz.");
            return new ExamViewDto(false, await BuildSessionAsync(header, ct), null);
        }

        return new ExamViewDto(true, null, await BuildResultAsync(header, ct));
    }

    public async Task<Result> SaveAnswerAsync(long examId, byte orderNo, SaveAnswerRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthenticated;

        string? option = null;
        if (!string.IsNullOrWhiteSpace(request.SelectedOption))
        {
            option = request.SelectedOption.Trim().ToUpperInvariant();
            if (option.Length != 1 || !"ABCDE".Contains(option))
                return Error.Validation(new Dictionary<string, string[]> { ["SelectedOption"] = ["Cevap A, B, C, D veya E olmalıdır."] });
        }

        var now = clock.Now;
        if (await exams.SaveAnswerAsync(examId, userId, orderNo, option, now, ct))
            return Result.Success();

        // Find out why it failed, without revealing other users' exams.
        var header = await exams.GetHeaderAsync(examId, ct);
        if (header is null || header.UserId != userId)
            return NotFound;
        if (header.Status != ExamStatus.InProgress)
            return Error.Conflict("Bu sınav tamamlandı, cevap değiştirilemez.");
        if (header.ExpiresAt <= now)
        {
            await CloseIfExpiredAsync(examId, ct);
            return Error.Conflict("Sınav süresi doldu. Sınavınız otomatik olarak tamamlandı.");
        }
        return Error.NotFound("Soru bulunamadı.");
    }

    public async Task<Result<ExamResultDto>> FinishAsync(long examId, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthenticated;

        var header = await exams.GetHeaderAsync(examId, ct);
        if (header is null || header.UserId != userId)
            return NotFound;

        if (header.Status == ExamStatus.InProgress)
        {
            var now = clock.Now;
            var timedOut = header.ExpiresAt <= now;
            var closed = await exams.FinishAsync(
                examId, timedOut ? ExamStatus.TimedOut : ExamStatus.Completed, timedOut ? header.ExpiresAt : now, ct);
            if (closed)
                logger.LogInformation("User {UserId} finished exam {ExamId} ({Status})", userId, examId, timedOut ? "TimedOut" : "Completed");
            header = (await exams.GetHeaderAsync(examId, ct))!;
        }

        return await BuildResultAsync(header, ct);
    }

    public async Task<Result<PagedResult<ExamListItemDto>>> ListAsync(int? userId, int? page, int? pageSize, CancellationToken ct)
    {
        if (currentUser.UserId is not { } me)
            return Unauthenticated;

        var targetUserId = userId ?? me;
        if (targetUserId != me && !currentUser.IsAdmin)
            return Error.Forbidden();

        var (p, size) = Paging.Normalize(page, pageSize);
        var (items, total) = await exams.ListByUserAsync(targetUserId, p, size, ct);
        var dtos = items.Select(e => new ExamListItemDto(
            e.Id, e.Status.ToString(), e.StartedAt, e.FinishedAt, e.QuestionCount,
            e.CorrectCount, e.WrongCount, e.BlankCount, e.Net, e.Score, e.MaxScore)).ToList();

        return new PagedResult<ExamListItemDto>(dtos, total, p, size);
    }

    public async Task<int> FinishExpiredAsync(CancellationToken ct)
    {
        var closed = 0;
        foreach (var id in await exams.GetExpiredExamIdsAsync(clock.Now, 200, ct))
        {
            if (await CloseIfExpiredAsync(id, ct))
                closed++;
        }
        if (closed > 0)
            logger.LogInformation("Closed {Count} expired exams", closed);
        return closed;
    }

    /// <summary>Closes the exam as TimedOut (finish time = expiry time) if its time is up.</summary>
    private async Task<bool> CloseIfExpiredAsync(long examId, CancellationToken ct)
    {
        var header = await exams.GetHeaderAsync(examId, ct);
        if (header is null || header.Status != ExamStatus.InProgress || header.ExpiresAt > clock.Now)
            return false;

        if (await exams.FinishAsync(examId, ExamStatus.TimedOut, header.ExpiresAt, ct))
            logger.LogInformation("Exam {ExamId} of user {UserId} timed out", examId, header.UserId);
        return true;
    }

    private async Task<Result<ExamHeader>> GetAccessibleHeaderAsync(long examId, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthenticated;

        var header = await exams.GetHeaderAsync(examId, ct);
        if (header is null || (header.UserId != userId && !currentUser.IsAdmin))
            return NotFound; // do not reveal other users' exam ids
        return header;
    }

    private async Task<ExamSessionDto> BuildSessionAsync(ExamHeader header, CancellationToken ct)
    {
        var rows = await exams.GetQuestionsAsync(header.Id, ct);
        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);
        var now = clock.Now;

        var questions = rows.Select(r => new ExamSessionQuestionDto(
            r.OrderNo, index.PathOf(r.CategoryId), difficulties.TryGetValue(r.DifficultyId, out var d) ? d.Name : "?", r.Points,
            r.Text, r.OptionA, r.OptionB, r.OptionC, r.OptionD, r.OptionE, ImageUrl(r.ImagePath), r.SelectedOption)).ToList();

        return new ExamSessionDto(
            header.Id, header.StartedAt, header.ExpiresAt, now,
            Math.Max(0, (int)(header.ExpiresAt - now).TotalSeconds),
            questions.Count, questions.Count(q => q.SelectedOption is not null), questions);
    }

    private async Task<ExamResultDto> BuildResultAsync(ExamHeader header, CancellationToken ct)
    {
        var rows = await exams.GetQuestionsAsync(header.Id, ct);
        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);

        var questions = rows.Select(r => new ExamResultQuestionDto(
            r.OrderNo, r.QuestionId, index.PathOf(r.CategoryId), difficulties.TryGetValue(r.DifficultyId, out var d) ? d.Name : "?",
            r.Text, r.OptionA, r.OptionB, r.OptionC, r.OptionD, r.OptionE, ImageUrl(r.ImagePath),
            r.SelectedOption, r.CorrectOption,
            r.SelectedOption is null ? "Blank" : r.IsCorrect == true ? "Correct" : "Wrong",
            r.Points, r.EarnedPoints ?? 0, r.Explanation)).ToList();

        var end = header.FinishedAt ?? clock.Now;
        return new ExamResultDto(
            header.Id, header.UserId, header.UserName, header.Status.ToString(), header.StartedAt, header.FinishedAt,
            Math.Max(0, (int)(end - header.StartedAt).TotalSeconds), header.QuestionCount,
            header.CorrectCount, header.WrongCount, header.BlankCount, header.Net, header.Score, header.MaxScore,
            header.WrongPenaltyRatio, questions);
    }

    private static string? ImageUrl(string? path) => path is null ? null : $"/uploads/{path}";
}
