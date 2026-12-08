using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Mock;

public interface IMockTemplateService
{
    /// <summary>Admins see all templates; users only active ones.</summary>
    Task<IReadOnlyList<MockTemplateDto>> ListAsync(bool includeInactive, CancellationToken ct);
    Task<Result<MockTemplateDto>> GetAsync(int id, CancellationToken ct);
    Task<Result<MockTemplateDto>> CreateAsync(SaveMockTemplateRequest request, CancellationToken ct);
    Task<Result<MockTemplateDto>> UpdateAsync(int id, SaveMockTemplateRequest request, CancellationToken ct);

    /// <summary>Deletes the template; if exams already used it, it is deactivated instead (history keeps working).</summary>
    Task<Result<string>> DeleteAsync(int id, CancellationToken ct);
}

public sealed class MockTemplateService(
    IMockTemplateRepository templates,
    ICategoryService categoryService,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<SaveMockTemplateRequest> validator,
    ILogger<MockTemplateService> logger) : IMockTemplateService
{
    private static readonly Error NotFound = Error.NotFound("Deneme bulunamadı.");
    private static readonly Error DuplicateName = Error.Conflict("Bu isimde bir deneme zaten var.");

    public async Task<IReadOnlyList<MockTemplateDto>> ListAsync(bool includeInactive, CancellationToken ct)
    {
        var list = await templates.GetAllAsync(activeOnly: !includeInactive, ct);
        var (index, available) = await LookupsAsync(ct);
        return list.Select(t => ToDto(t, index, available)).ToList();
    }

    public async Task<Result<MockTemplateDto>> GetAsync(int id, CancellationToken ct)
    {
        var t = await templates.GetAsync(id, ct);
        if (t is null)
            return NotFound;
        var (index, available) = await LookupsAsync(ct);
        return ToDto(t, index, available);
    }

    public async Task<Result<MockTemplateDto>> CreateAsync(SaveMockTemplateRequest request, CancellationToken ct)
    {
        var built = await BuildAsync(request, ct);
        if (!built.IsSuccess)
            return built.Error!;

        var template = built.Value;
        template.CreatedAt = clock.Now;
        if (await templates.CreateAsync(template, ct) is not { } id)
            return DuplicateName;

        logger.LogInformation("Admin {AdminId} created mock template {TemplateId} ({Name})", currentUser.UserId, id, template.Name);
        return await GetAsync(id, ct);
    }

    public async Task<Result<MockTemplateDto>> UpdateAsync(int id, SaveMockTemplateRequest request, CancellationToken ct)
    {
        if (await templates.GetAsync(id, ct) is null)
            return NotFound;

        var built = await BuildAsync(request, ct);
        if (!built.IsSuccess)
            return built.Error!;

        var template = built.Value;
        template.Id = id;
        template.UpdatedAt = clock.Now;
        if (!await templates.UpdateAsync(template, ct))
            return DuplicateName;

        logger.LogInformation("Admin {AdminId} updated mock template {TemplateId}", currentUser.UserId, id);
        return await GetAsync(id, ct);
    }

    public async Task<Result<string>> DeleteAsync(int id, CancellationToken ct)
    {
        if (await templates.GetAsync(id, ct) is null)
            return NotFound;

        var deleted = await templates.DeleteOrDeactivateAsync(id, clock.Now, ct);
        logger.LogInformation("Admin {AdminId} {Action} mock template {TemplateId}", currentUser.UserId, deleted ? "deleted" : "deactivated", id);
        return deleted ? "Deleted" : "Deactivated";
    }

    private async Task<Result<MockTemplate>> BuildAsync(SaveMockTemplateRequest request, CancellationToken ct)
    {
        if (await validator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var index = await categoryService.GetIndexAsync(ct);
        if (request.Sections!.Any(s => !index.Exists(s.CategoryId)))
            return Error.Validation(new Dictionary<string, string[]> { ["Sections"] = ["Bölümlerden birinin kategorisi bulunamadı."] });

        return new MockTemplate
        {
            Name = request.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            DurationMinutes = (short)request.DurationMinutes,
            IsActive = request.IsActive,
            Sections = request.Sections!.Select((s, i) => new MockTemplateSection
            {
                SortOrder = (byte)(i + 1),
                Name = s.Name.Trim(),
                CategoryId = s.CategoryId,
                QuestionCount = (byte)s.QuestionCount
            }).ToList()
        };
    }

    /// <summary>Published question counts per category (subtree, active categories only).</summary>
    private async Task<(CategoryIndex Index, Dictionary<int, int> Available)> LookupsAsync(CancellationToken ct)
    {
        var index = await categoryService.GetIndexAsync(ct);
        var available = new Dictionary<int, int>();
        void Walk(IEnumerable<CategoryNodeDto> nodes)
        {
            foreach (var n in nodes)
            {
                available[n.Id] = n.PublishedQuestionCount;
                Walk(n.Children);
            }
        }
        Walk(await categoryService.GetTreeAsync(includeInactive: false, ct));
        return (index, available);
    }

    private static MockTemplateDto ToDto(MockTemplate t, CategoryIndex index, Dictionary<int, int> available)
    {
        var sections = t.Sections.Select(s => new MockSectionDto(
            s.SortOrder, s.Name, s.CategoryId, index.PathOf(s.CategoryId), s.QuestionCount,
            available.GetValueOrDefault(s.CategoryId))).ToList();
        var ready = sections.Count > 0 && sections.All(s => s.AvailableCount >= s.QuestionCount);
        return new MockTemplateDto(t.Id, t.Name, t.Description, t.DurationMinutes, t.IsActive,
            sections.Sum(s => s.QuestionCount), ready, sections, t.CreatedAt, t.UpdatedAt);
    }
}
