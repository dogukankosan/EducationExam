using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using EducationExam.Domain.Entities;
using EducationExam.Domain.Enums;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Questions;

public interface IQuestionService
{
    Task<PagedResult<QuestionListItemDto>> ListAsync(QuestionListQuery query, CancellationToken ct);
    Task<Result<QuestionDetailDto>> GetAsync(int id, CancellationToken ct);
    Task<Result<QuestionDetailDto>> CreateAsync(CreateQuestionRequest request, CancellationToken ct);
    Task<Result<QuestionDetailDto>> UpdateAsync(int id, SaveQuestionRequest request, CancellationToken ct);
    Task<Result<BulkStatusResult>> SetStatusAsync(BulkStatusRequest request, CancellationToken ct);
    Task<Result> DeleteAsync(int id, CancellationToken ct);
    Task<Result<QuestionImportResult>> ImportAsync(QuestionImportRequest request, CancellationToken ct);

    /// <summary>Validates, de-duplicates and inserts items as drafts (shared by JSON import and AI generation).</summary>
    Task<QuestionImportResult> ImportDraftsAsync(
        IReadOnlyList<QuestionImportItem> items, QuestionSource source, int? aiProviderId, CancellationToken ct);
}

public sealed class QuestionService(
    IQuestionRepository questions,
    ICategoryService categoryService,
    IFileStorage storage,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<SaveQuestionRequest> saveValidator,
    IValidator<BulkStatusRequest> bulkValidator,
    ILogger<QuestionService> logger) : IQuestionService
{
    public const int MaxImportCount = 500;
    private static readonly Error NotFound = Error.NotFound("Soru bulunamadı.");
    private static readonly Error Duplicate = Error.Conflict("Aynı metne sahip bir soru zaten mevcut.");

    public async Task<PagedResult<QuestionListItemDto>> ListAsync(QuestionListQuery query, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);
        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);

        IReadOnlyCollection<int>? categoryIds = null;
        if (query.CategoryId is { } categoryId)
            categoryIds = query.IncludeSubcategories ? index.SelfAndDescendants(categoryId) : [categoryId];

        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        if (search is { Length: > 200 })
            search = search[..200];

        var (rows, total) = await questions.SearchAsync(
            new QuestionSearch(query.Status, categoryIds, query.DifficultyId, query.Source, search, page, pageSize), ct);

        var items = rows.Select(r => new QuestionListItemDto(
            r.Id, r.CategoryId, index.PathOf(r.CategoryId), r.DifficultyId,
            difficulties.TryGetValue(r.DifficultyId, out var d) ? d.Name : "?",
            QuestionText.Preview(r.Text), r.Status.ToString(), r.Source.ToString(), r.HasImage, r.CreatedAt)).ToList();

        return new PagedResult<QuestionListItemDto>(items, total, page, pageSize);
    }

    public async Task<Result<QuestionDetailDto>> GetAsync(int id, CancellationToken ct)
    {
        var row = await questions.GetAsync(id, ct);
        if (row is null)
            return NotFound;

        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);
        var q = row.Question;
        difficulties.TryGetValue(q.DifficultyId, out var d);

        return new QuestionDetailDto(
            q.Id, q.CategoryId, index.PathOf(q.CategoryId), q.DifficultyId, d?.Name ?? "?", d?.Points ?? 0,
            q.Text, q.OptionA, q.OptionB, q.OptionC, q.OptionD, q.OptionE, q.CorrectOption, q.Explanation,
            q.ImagePath is null ? null : $"/uploads/{q.ImagePath}", q.Status.ToString(), q.Source.ToString(),
            row.CreatedByUserName, q.CreatedAt, row.ApprovedByUserName, q.ApprovedAt, q.UpdatedAt);
    }

    public async Task<Result<QuestionDetailDto>> CreateAsync(CreateQuestionRequest request, CancellationToken ct)
    {
        var validation = await ValidateAsync(request, ct);
        if (validation is not null)
            return validation;

        var now = clock.Now;
        var question = Map(request, new Question
        {
            Status = request.Publish ? QuestionStatus.Published : QuestionStatus.Draft,
            Source = QuestionSource.Manual,
            CreatedByUserId = currentUser.UserId!.Value,
            CreatedAt = now,
            ApprovedByUserId = request.Publish ? currentUser.UserId : null,
            ApprovedAt = request.Publish ? now : null
        });

        if ((await questions.FindExistingTextHashesAsync([QuestionText.Hash(question.Text)], null, ct)).Count > 0)
            return Duplicate;

        var id = await questions.CreateAsync(question, ct);
        categoryService.InvalidateQuestionCounts();
        logger.LogInformation("Admin {AdminId} created question {QuestionId} ({Status})", currentUser.UserId, id, question.Status);
        return await GetAsync(id, ct);
    }

    public async Task<Result<QuestionDetailDto>> UpdateAsync(int id, SaveQuestionRequest request, CancellationToken ct)
    {
        var existing = await questions.GetEntityAsync(id, ct);
        if (existing is null)
            return NotFound;

        var validation = await ValidateAsync(request, ct);
        if (validation is not null)
            return validation;

        var updated = Map(request, existing);
        updated.UpdatedAt = clock.Now;

        if ((await questions.FindExistingTextHashesAsync([QuestionText.Hash(updated.Text)], id, ct)).Count > 0)
            return Duplicate;

        // Running/finished exams keep their own snapshot (points, correct option), so editing is safe.
        await questions.UpdateAsync(updated, ct);
        categoryService.InvalidateQuestionCounts();
        logger.LogInformation("Admin {AdminId} updated question {QuestionId}", currentUser.UserId, id);
        return await GetAsync(id, ct);
    }

    public async Task<Result<BulkStatusResult>> SetStatusAsync(BulkStatusRequest request, CancellationToken ct)
    {
        if (await bulkValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var ids = request.Ids.Where(i => i > 0).Distinct().ToList();
        var updated = await questions.SetStatusAsync(ids, request.Status, currentUser.UserId!.Value, clock.Now, ct);
        categoryService.InvalidateQuestionCounts();

        logger.LogInformation("Admin {AdminId} set status {Status} on {Updated}/{Requested} questions",
            currentUser.UserId, request.Status, updated, ids.Count);
        return new BulkStatusResult(ids.Count, updated);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct)
    {
        var existing = await questions.GetEntityAsync(id, ct);
        if (existing is null)
            return NotFound;

        if (await questions.IsUsedInExamsAsync(id, ct))
            return Error.Conflict("Bu soru sınavlarda kullanıldığı için silinemez. Arşivleyebilirsiniz.");

        await questions.DeleteAsync(id, ct);
        storage.Delete(existing.ImagePath);
        categoryService.InvalidateQuestionCounts();
        logger.LogInformation("Admin {AdminId} deleted question {QuestionId}", currentUser.UserId, id);
        return Result.Success();
    }

    public async Task<Result<QuestionImportResult>> ImportAsync(QuestionImportRequest request, CancellationToken ct)
    {
        var items = request.Questions;
        if (items is null || items.Count == 0)
            return Error.Validation(new Dictionary<string, string[]> { ["Questions"] = ["İçe aktarılacak soru bulunamadı."] });
        if (items.Count > MaxImportCount)
            return Error.Validation(new Dictionary<string, string[]> { ["Questions"] = [$"Tek seferde en fazla {MaxImportCount} soru aktarılabilir."] });

        return await ImportDraftsAsync(items, QuestionSource.Import, null, ct);
    }

    public async Task<QuestionImportResult> ImportDraftsAsync(
        IReadOnlyList<QuestionImportItem> items, QuestionSource source, int? aiProviderId, CancellationToken ct)
    {
        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultyMapAsync(ct);
        var trCompare = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);
        var issues = new List<ImportIssue>();
        var candidates = new List<(int Index, Question Question, byte[] Hash)>();
        var now = clock.Now;
        var userId = currentUser.UserId!.Value;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var categoryId = item.CategoryId ?? (string.IsNullOrWhiteSpace(item.Category) ? null : index.FindByPath(item.Category));
            if (categoryId is null || !index.Exists(categoryId.Value))
            {
                issues.Add(new ImportIssue(i, $"Kategori bulunamadı: '{item.Category ?? item.CategoryId?.ToString()}'", false));
                continue;
            }

            var difficultyId = item.DifficultyId ??
                difficulties.Values.FirstOrDefault(d => trCompare.Equals(d.Name, item.Difficulty?.Trim()))?.Id;
            if (difficultyId is null || !difficulties.ContainsKey(difficultyId.Value))
            {
                issues.Add(new ImportIssue(i, $"Zorluk seviyesi bulunamadı: '{item.Difficulty ?? item.DifficultyId?.ToString()}'", false));
                continue;
            }

            var save = new SaveQuestionRequest(
                categoryId.Value, difficultyId.Value, item.Text ?? "",
                item.Options?.A ?? "", item.Options?.B ?? "", item.Options?.C ?? "", item.Options?.D ?? "", item.Options?.E ?? "",
                item.CorrectOption ?? "", item.Explanation ?? "");

            var validation = await saveValidator.ValidateAsync(save, ct);
            if (!validation.IsValid)
            {
                issues.Add(new ImportIssue(i, string.Join(" ", validation.Errors.Select(e => e.ErrorMessage).Distinct()), false));
                continue;
            }

            var question = Map(save, new Question
            {
                Status = QuestionStatus.Draft,
                Source = source,
                AiProviderId = aiProviderId,
                CreatedByUserId = userId,
                CreatedAt = now
            });
            candidates.Add((i, question, QuestionText.Hash(question.Text)));
        }

        // Duplicates: inside the file and against existing questions.
        var existing = (await questions.FindExistingTextHashesAsync(candidates.Select(c => c.Hash).ToList(), null, ct))
            .Select(Convert.ToHexString).ToHashSet();
        var seen = new HashSet<string>();
        var toInsert = new List<Question>();
        foreach (var (i, question, hash) in candidates)
        {
            var hex = Convert.ToHexString(hash);
            if (existing.Contains(hex))
                issues.Add(new ImportIssue(i, "Aynı metne sahip soru zaten mevcut.", true));
            else if (!seen.Add(hex))
                issues.Add(new ImportIssue(i, "Bu soru dosya içinde tekrar ediyor.", true));
            else
                toInsert.Add(question);
        }

        var imported = toInsert.Count == 0 ? 0 : await questions.CreateManyAsync(toInsert, ct);
        categoryService.InvalidateQuestionCounts();

        logger.LogInformation("Admin {AdminId} added {Imported}/{Received} {Source} questions as draft ({Skipped} skipped)",
            userId, imported, items.Count, source, items.Count - imported);

        return new QuestionImportResult(items.Count, imported, items.Count - imported, issues.OrderBy(x => x.Index).ToList());
    }

    private async Task<Error?> ValidateAsync(SaveQuestionRequest request, CancellationToken ct)
    {
        if (await saveValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var index = await categoryService.GetIndexAsync(ct);
        if (!index.Exists(request.CategoryId))
            return Error.Validation(new Dictionary<string, string[]> { ["CategoryId"] = ["Kategori bulunamadı."] });

        var difficulties = await categoryService.GetDifficultyMapAsync(ct);
        if (!difficulties.ContainsKey(request.DifficultyId))
            return Error.Validation(new Dictionary<string, string[]> { ["DifficultyId"] = ["Zorluk seviyesi bulunamadı."] });

        return null;
    }

    private static Question Map(SaveQuestionRequest r, Question target)
    {
        target.CategoryId = r.CategoryId;
        target.DifficultyId = r.DifficultyId;
        target.Text = QuestionText.Normalize(r.Text);
        target.OptionA = QuestionText.Normalize(r.OptionA);
        target.OptionB = QuestionText.Normalize(r.OptionB);
        target.OptionC = QuestionText.Normalize(r.OptionC);
        target.OptionD = QuestionText.Normalize(r.OptionD);
        target.OptionE = QuestionText.Normalize(r.OptionE);
        target.CorrectOption = r.CorrectOption.Trim().ToUpperInvariant();
        target.Explanation = QuestionText.Normalize(r.Explanation);
        return target;
    }
}
