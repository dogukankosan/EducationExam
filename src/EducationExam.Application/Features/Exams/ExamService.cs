using System.Text.Json;
using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using EducationExam.Application.Features.Mock;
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
    /// <summary>Null on success in timed modes; feedback (correct answer, explanation) in Practice/Review.</summary>
    Task<Result<AnswerFeedbackDto?>> SaveAnswerAsync(long examId, byte orderNo, SaveAnswerRequest request, CancellationToken ct);
    Task<ReviewSummaryDto> GetReviewSummaryAsync(CancellationToken ct);
    Task<Result<ExamSessionDto>> StartMockAsync(StartMockRequest request, CancellationToken ct);
    Task<Result<ExamResultDto>> FinishAsync(long examId, CancellationToken ct);
    Task<Result<PagedResult<ExamListItemDto>>> ListAsync(int? userId, int? page, int? pageSize, CancellationToken ct);

    /// <summary>Closes exams whose time is up (background job). Returns how many were closed.</summary>
    Task<int> FinishExpiredAsync(CancellationToken ct);
}

public sealed class ExamService(
    IExamRepository exams,
    IMockTemplateRepository mockTemplates,
    Badges.IBadgeService badgeService,
    ICategoryService categoryService,
    ISettingsService settingsService,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<StartExamRequest> startValidator,
    ILogger<ExamService> logger) : IExamService
{
    private static readonly Error NotFound = Error.NotFound("Sınav bulunamadı.");
    private static readonly Error Unauthenticated = Error.Unauthorized("Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın.");

    /// <summary>Untimed (practice/review) sessions are closed automatically after this long.</summary>
    private static readonly TimeSpan UntimedLifetime = TimeSpan.FromHours(24);

    public async Task<Result<ExamSessionDto>> StartAsync(StartExamRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthenticated;
        if (await startValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        if (await EnsureNoActiveExamAsync(userId, ct) is { } activeError)
            return activeError;

        var mode = request.Mode ?? ExamMode.Standard;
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

        IReadOnlyList<int> questionIds;
        if (mode == ExamMode.Review)
        {
            var allowed = categoryIds.ToHashSet();
            questionIds = (await exams.GetReviewPoolAsync(userId, ct))
                .Where(q => allowed.Contains(q.CategoryId))
                .Select(q => q.QuestionId)
                .OrderBy(_ => Random.Shared.Next())
                .Take(settings.QuestionCount)
                .ToList();
            if (questionIds.Count == 0)
                return Error.Conflict("Seçtiğiniz kategorilerde tekrar edilecek yanlış ya da boş soru yok.");
        }
        else
        {
            questionIds = await exams.DrawQuestionIdsAsync(new DrawCriteria(userId, categoryIds, difficultyIds), settings.QuestionCount, ct);
            // Practice may run with fewer questions; a timed exam needs the full count (fair league scores).
            if (mode == ExamMode.Practice && questionIds.Count == 0)
                return Error.Conflict("Seçtiğiniz kriterlerde soru yok. Farklı kategori veya zorluk seçin.");
            if (mode == ExamMode.Standard && questionIds.Count < settings.QuestionCount)
            {
                return Error.Conflict(
                    $"Seçtiğiniz kriterlerde yeterli soru yok ({questionIds.Count}/{settings.QuestionCount}). Farklı kategori veya zorluk seçin.");
            }
        }

        var now = clock.Now;
        var timed = mode.IsTimed();
        var minutes = timed ? settings.DurationMinutes : 0;
        var expiresAt = timed ? now.AddMinutes(minutes) : now.Add(UntimedLifetime);
        var filterJson = JsonSerializer.Serialize(new { categoryIds = selectedCategories, difficultyIds });
        var examId = await exams.CreateAsync(new NewExam(
            userId, mode, filterJson, questionIds, (short)minutes, settings.WrongPenaltyRatio, now, expiresAt), ct);

        if (examId is null)
            return Error.Conflict("Devam eden bir sınavınız var. Önce onu tamamlayın.");

        logger.LogInformation("User {UserId} started {Mode} exam {ExamId} ({Count} questions, {Minutes} min)",
            userId, mode, examId, questionIds.Count, minutes);

        var header = (await exams.GetHeaderAsync(examId.Value, ct))!;
        return await BuildSessionAsync(header, ct);
    }

    public async Task<Result<ExamSessionDto>> StartMockAsync(StartMockRequest request, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthenticated;
        if (await EnsureNoActiveExamAsync(userId, ct) is { } activeError)
            return activeError;

        var template = await mockTemplates.GetAsync(request.TemplateId, ct);
        if (template is null || !template.IsActive || template.Sections.Count == 0)
            return Error.NotFound("Deneme bulunamadı.");

        var settings = await settingsService.GetExamSettingsAsync(ct);
        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);

        // Draw each section separately; a question is used only once even if sections share categories.
        var questionIds = new List<int>();
        var sectionNos = new List<byte>();
        foreach (var section in template.Sections)
        {
            var categoryIds = index.Exists(section.CategoryId)
                ? index.SelfAndDescendants(section.CategoryId).Where(index.IsEffectivelyActive).ToList()
                : [];
            var picked = categoryIds.Count == 0
                ? []
                : (await exams.DrawQuestionIdsAsync(
                        new DrawCriteria(userId, categoryIds, difficulties.Keys.ToList()), section.QuestionCount + questionIds.Count, ct))
                    .Where(id => !questionIds.Contains(id))
                    .Take(section.QuestionCount)
                    .ToList();
            if (picked.Count < section.QuestionCount)
                return Error.Conflict($"'{section.Name}' bölümünde yeterli soru yok ({picked.Count}/{section.QuestionCount}). Yöneticinize bildirin.");

            questionIds.AddRange(picked);
            sectionNos.AddRange(Enumerable.Repeat(section.SortOrder, picked.Count));
        }

        var now = clock.Now;
        var filter = new MockFilter(template.Id, template.Name,
            template.Sections.Select(s => new MockFilterSection(s.SortOrder, s.Name, s.CategoryId, s.QuestionCount)).ToList());
        var examId = await exams.CreateAsync(new NewExam(
            userId, ExamMode.Mock, JsonSerializer.Serialize(filter, FilterJsonOptions), questionIds, template.DurationMinutes,
            settings.WrongPenaltyRatio, now, now.AddMinutes(template.DurationMinutes), template.Id, sectionNos), ct);
        if (examId is null)
            return Error.Conflict("Devam eden bir sınavınız var. Önce onu tamamlayın.");

        logger.LogInformation("User {UserId} started mock exam {ExamId} from template {TemplateId} ({Count} questions, {Minutes} min)",
            userId, examId, template.Id, questionIds.Count, template.DurationMinutes);

        var header = (await exams.GetHeaderAsync(examId.Value, ct))!;
        return await BuildSessionAsync(header, ct);
    }

    private async Task<Error?> EnsureNoActiveExamAsync(int userId, CancellationToken ct)
    {
        if (await exams.GetActiveExamIdAsync(userId, ct) is not { } activeId)
            return null;
        // Lazily close it if time is already up; otherwise the user must continue it.
        return await CloseIfExpiredAsync(activeId, ct)
            ? null
            : Error.Conflict($"Devam eden bir sınavınız var. Önce onu tamamlayın. (Sınav no: {activeId})");
    }

    /// <summary>Snapshot of the template stored in Exams.FilterJson (the template may change later).</summary>
    private sealed record MockFilter(int TemplateId, string Name, List<MockFilterSection> Sections);

    private sealed record MockFilterSection(byte No, string Name, int CategoryId, int Count);

    private static readonly JsonSerializerOptions FilterJsonOptions = new(JsonSerializerDefaults.Web);

    private static MockFilter? ReadMockFilter(ExamHeader header)
    {
        if (header.Mode != ExamMode.Mock)
            return null;
        try
        {
            return JsonSerializer.Deserialize<MockFilter>(header.FilterJson, FilterJsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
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

    public async Task<Result<AnswerFeedbackDto?>> SaveAnswerAsync(long examId, byte orderNo, SaveAnswerRequest request, CancellationToken ct)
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

        var header = await exams.GetHeaderAsync(examId, ct);
        if (header is null || header.UserId != userId)
            return NotFound; // do not reveal other users' exams

        var feedbackMode = header.Mode.HasInstantFeedback();
        if (feedbackMode && option is null)
            return Error.Validation(new Dictionary<string, string[]> { ["SelectedOption"] = ["Pratikte cevap boş bırakılamaz."] });

        var now = clock.Now;
        if (await exams.SaveAnswerAsync(examId, userId, orderNo, option, feedbackMode, now, ct))
            return feedbackMode ? await FeedbackAsync(examId, orderNo, ct) : (AnswerFeedbackDto?)null;

        // Find out why it failed.
        if (header.Status != ExamStatus.InProgress)
            return Error.Conflict("Bu sınav tamamlandı, cevap değiştirilemez.");
        if (header.ExpiresAt <= now)
        {
            await CloseIfExpiredAsync(examId, ct);
            return Error.Conflict("Sınav süresi doldu. Sınavınız otomatik olarak tamamlandı.");
        }
        if (feedbackMode && (await exams.GetQuestionsAsync(examId, ct)).Any(q => q.OrderNo == orderNo))
            return Error.Conflict("Bu soruyu zaten cevapladın; pratikte cevap değiştirilemez.");
        return Error.NotFound("Soru bulunamadı.");
    }

    private async Task<AnswerFeedbackDto?> FeedbackAsync(long examId, byte orderNo, CancellationToken ct)
    {
        var row = (await exams.GetQuestionsAsync(examId, ct)).First(q => q.OrderNo == orderNo);
        return ToFeedback(row);
    }

    private static AnswerFeedbackDto? ToFeedback(ExamQuestionRow r) =>
        r.SelectedOption is null ? null : new AnswerFeedbackDto(r.SelectedOption == r.CorrectOption, r.CorrectOption, r.Explanation);

    public async Task<ReviewSummaryDto> GetReviewSummaryAsync(CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return new ReviewSummaryDto(0, []);

        var index = await categoryService.GetIndexAsync(ct);
        var tr = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true);
        var categories = (await exams.GetReviewPoolAsync(userId, ct))
            .Where(q => index.Exists(q.CategoryId) && index.IsEffectivelyActive(q.CategoryId))
            .GroupBy(q => q.CategoryId)
            .Select(g => new ReviewCategoryDto(g.Key, index.PathOf(g.Key), g.Count()))
            .OrderBy(c => c.CategoryPath, tr)
            .ToList();
        return new ReviewSummaryDto(categories.Sum(c => c.Count), categories);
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
            IReadOnlyList<Badges.BadgeDto>? newBadges = null;
            if (closed)
            {
                logger.LogInformation("User {UserId} finished exam {ExamId} ({Status})", userId, examId, timedOut ? "TimedOut" : "Completed");
                newBadges = await badgeService.EvaluateAsync(userId, ct);
            }
            header = (await exams.GetHeaderAsync(examId, ct))!;
            var result = await BuildResultAsync(header, ct);
            return newBadges is { Count: > 0 } ? result with { NewBadges = newBadges } : result;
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
            e.Id, e.Status.ToString(), e.Mode.ToString(), e.StartedAt, e.FinishedAt, e.QuestionCount,
            e.CorrectCount, e.WrongCount, e.BlankCount, e.Net, e.Score, e.MaxScore, ReadMockFilter(e)?.Name)).ToList();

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
        {
            logger.LogInformation("Exam {ExamId} of user {UserId} timed out", examId, header.UserId);
            await badgeService.EvaluateAsync(header.UserId, ct);
        }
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
            r.Text, r.OptionA, r.OptionB, r.OptionC, r.OptionD, r.OptionE, ImageUrl(r.ImagePath), r.SelectedOption,
            header.Mode.HasInstantFeedback() ? ToFeedback(r) : null)).ToList();

        return new ExamSessionDto(
            header.Id, header.Mode.ToString(), header.Mode.IsTimed(), header.StartedAt, header.ExpiresAt, now,
            Math.Max(0, (int)(header.ExpiresAt - now).TotalSeconds),
            questions.Count, questions.Count(q => q.SelectedOption is not null), questions,
            ReadMockFilter(header)?.Name, SessionSections(header, rows));
    }

    private static IReadOnlyList<ExamSectionDto>? SessionSections(ExamHeader header, IReadOnlyList<ExamQuestionRow> rows)
    {
        if (ReadMockFilter(header) is not { } filter)
            return null;
        return filter.Sections
            .Select(s => (s, items: rows.Where(r => r.SectionNo == s.No).ToList()))
            .Where(x => x.items.Count > 0)
            .Select(x => new ExamSectionDto(x.s.No, x.s.Name, x.items.Min(r => r.OrderNo), x.items.Max(r => r.OrderNo)))
            .ToList();
    }

    private static IReadOnlyList<ExamSectionResultDto>? ResultSections(ExamHeader header, IReadOnlyList<ExamQuestionRow> rows)
    {
        if (ReadMockFilter(header) is not { } filter)
            return null;
        return filter.Sections
            .Select(s => (s, items: rows.Where(r => r.SectionNo == s.No).ToList()))
            .Where(x => x.items.Count > 0)
            .Select(x =>
            {
                var correct = x.items.Count(r => r.IsCorrect == true);
                var wrong = x.items.Count(r => r.IsCorrect == false);
                return new ExamSectionResultDto(x.s.No, x.s.Name, x.items.Count, correct, wrong, x.items.Count - correct - wrong,
                    correct - wrong * header.WrongPenaltyRatio, x.items.Sum(r => r.EarnedPoints ?? 0));
            })
            .ToList();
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
            r.Points, r.EarnedPoints ?? 0, r.Explanation, r.SectionNo)).ToList();

        var end = header.FinishedAt ?? clock.Now;
        return new ExamResultDto(
            header.Id, header.UserId, header.UserName, header.Status.ToString(), header.Mode.ToString(), header.StartedAt, header.FinishedAt,
            Math.Max(0, (int)(end - header.StartedAt).TotalSeconds), header.QuestionCount,
            header.CorrectCount, header.WrongCount, header.BlankCount, header.Net, header.Score, header.MaxScore,
            header.WrongPenaltyRatio, questions, ReadMockFilter(header)?.Name, ResultSections(header, rows));
    }

    private static string? ImageUrl(string? path) => path is null ? null : $"/uploads/{path}";
}
