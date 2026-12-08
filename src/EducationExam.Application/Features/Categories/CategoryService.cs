using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Domain.Entities;
using FluentValidation;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Categories;

public interface ICategoryService
{
    Task<CategoryIndex> GetIndexAsync(CancellationToken ct);
    Task<IReadOnlyList<CategoryNodeDto>> GetTreeAsync(bool includeInactive, CancellationToken ct);
    Task<Result<CategoryNodeDto>> CreateAsync(SaveCategoryRequest request, CancellationToken ct);
    Task<Result<CategoryNodeDto>> UpdateAsync(int id, SaveCategoryRequest request, CancellationToken ct);
    Task<Result> DeleteAsync(int id, CancellationToken ct);
    void InvalidateQuestionCounts();

    Task<IReadOnlyList<DifficultyLevelDto>> GetDifficultiesAsync(CancellationToken ct);
    Task<IReadOnlyDictionary<byte, DifficultyLevel>> GetDifficultyMapAsync(CancellationToken ct);
    Task<Result<DifficultyLevelDto>> UpdateDifficultyAsync(byte id, UpdateDifficultyRequest request, CancellationToken ct);
}

public sealed class CategoryService(
    ICategoryRepository categories,
    IDifficultyRepository difficulties,
    IMemoryCache cache,
    ICurrentUser currentUser,
    IClock clock,
    IValidator<SaveCategoryRequest> saveValidator,
    IValidator<UpdateDifficultyRequest> difficultyValidator,
    ILogger<CategoryService> logger) : ICategoryService
{
    private const string IndexKey = "categories:index";
    private const string CountsKey = "categories:counts";
    private const string DifficultyKey = "difficulty:map";
    private static readonly Error NotFound = Error.NotFound("Kategori bulunamadı.");

    public async Task<CategoryIndex> GetIndexAsync(CancellationToken ct) =>
        (await cache.GetOrCreateAsync(IndexKey, async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            e.Size = 1;
            return new CategoryIndex(await categories.GetAllAsync(ct));
        }))!;

    public async Task<IReadOnlyList<CategoryNodeDto>> GetTreeAsync(bool includeInactive, CancellationToken ct)
    {
        var index = await GetIndexAsync(ct);
        var counts = await GetCountsAsync(ct);

        List<CategoryNodeDto> Build(IEnumerable<Category> nodes) =>
            nodes.Where(c => includeInactive || c.IsActive)
                .Select(c =>
                {
                    var children = Build(index.ChildrenOf(c.Id));
                    var own = counts.GetValueOrDefault(c.Id);
                    return new CategoryNodeDto(
                        c.Id, c.ParentId, c.Name, index.PathOf(c.Id), c.SortOrder, c.IsActive,
                        (own?.Published ?? 0) + children.Sum(x => x.PublishedQuestionCount),
                        (own?.Total ?? 0) + children.Sum(x => x.TotalQuestionCount),
                        children);
                })
                .ToList();

        return Build(index.Roots);
    }

    public async Task<Result<CategoryNodeDto>> CreateAsync(SaveCategoryRequest request, CancellationToken ct)
    {
        if (await saveValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var index = await GetIndexAsync(ct);
        if (request.ParentId is { } parentId && !index.Exists(parentId))
            return Error.Validation(new Dictionary<string, string[]> { ["ParentId"] = ["Üst kategori bulunamadı."] });

        var category = new Category
        {
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            SortOrder = request.SortOrder,
            IsActive = request.IsActive,
            CreatedAt = clock.Now
        };

        var id = await categories.CreateAsync(category, ct);
        if (id is null)
            return Error.Conflict("Aynı üst kategori altında bu isimde bir kategori zaten var.");

        InvalidateIndex();
        logger.LogInformation("Admin {AdminId} created category {CategoryId} ({Name})", currentUser.UserId, id, category.Name);
        return await FindNodeAsync(id.Value, ct);
    }

    public async Task<Result<CategoryNodeDto>> UpdateAsync(int id, SaveCategoryRequest request, CancellationToken ct)
    {
        if (await saveValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        var index = await GetIndexAsync(ct);
        var existing = index.Get(id);
        if (existing is null)
            return NotFound;

        if (request.ParentId is { } parentId)
        {
            if (!index.Exists(parentId))
                return Error.Validation(new Dictionary<string, string[]> { ["ParentId"] = ["Üst kategori bulunamadı."] });
            if (index.SelfAndDescendants(id).Contains(parentId))
                return Error.Validation(new Dictionary<string, string[]> { ["ParentId"] = ["Kategori kendisinin veya alt kategorisinin altına taşınamaz."] });
        }

        var updated = new Category
        {
            Id = id,
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            SortOrder = request.SortOrder,
            IsActive = request.IsActive,
            CreatedAt = existing.CreatedAt,
            UpdatedAt = clock.Now
        };

        if (!await categories.UpdateAsync(updated, ct))
            return Error.Conflict("Aynı üst kategori altında bu isimde bir kategori zaten var.");

        InvalidateIndex();
        logger.LogInformation("Admin {AdminId} updated category {CategoryId}", currentUser.UserId, id);
        return await FindNodeAsync(id, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct)
    {
        var index = await GetIndexAsync(ct);
        if (!index.Exists(id))
            return NotFound;

        if (await categories.HasChildrenAsync(id, ct))
            return Error.Conflict("Alt kategorisi olan kategori silinemez. Önce alt kategorileri silin veya pasife alın.");
        if (await categories.HasQuestionsAsync(id, ct))
            return Error.Conflict("Sorusu olan kategori silinemez. Kategoriyi pasife alabilirsiniz.");
        if (await categories.IsUsedByMockTemplateAsync(id, ct))
            return Error.Conflict("Bir deneme şablonunda kullanılan kategori silinemez. Önce şablonu düzenleyin.");

        await categories.DeleteAsync(id, ct);
        InvalidateIndex();
        logger.LogInformation("Admin {AdminId} deleted category {CategoryId} ({Path})", currentUser.UserId, id, index.PathOf(id));
        return Result.Success();
    }

    public void InvalidateQuestionCounts() => cache.Remove(CountsKey);

    public async Task<IReadOnlyList<DifficultyLevelDto>> GetDifficultiesAsync(CancellationToken ct) =>
        (await GetDifficultyMapAsync(ct)).Values
            .OrderBy(d => d.SortOrder)
            .Select(d => new DifficultyLevelDto(d.Id, d.Name, d.Points, d.SortOrder))
            .ToList();

    public async Task<IReadOnlyDictionary<byte, DifficultyLevel>> GetDifficultyMapAsync(CancellationToken ct) =>
        (await cache.GetOrCreateAsync(DifficultyKey, async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            e.Size = 1;
            return (IReadOnlyDictionary<byte, DifficultyLevel>)(await difficulties.GetAllAsync(ct)).ToDictionary(d => d.Id);
        }))!;

    public async Task<Result<DifficultyLevelDto>> UpdateDifficultyAsync(byte id, UpdateDifficultyRequest request, CancellationToken ct)
    {
        if (await difficultyValidator.ValidateToErrorAsync(request, ct) is { } validationError)
            return validationError;

        if (!await difficulties.UpdateAsync(id, request.Name.Trim(), request.Points, ct))
            return Error.NotFound("Zorluk seviyesi bulunamadı.");

        cache.Remove(DifficultyKey);
        logger.LogInformation("Admin {AdminId} updated difficulty {DifficultyId}: {Name} = {Points} points",
            currentUser.UserId, id, request.Name, request.Points);

        var d = (await GetDifficultyMapAsync(ct))[id];
        return new DifficultyLevelDto(d.Id, d.Name, d.Points, d.SortOrder);
    }

    private async Task<Dictionary<int, CategoryQuestionCount>> GetCountsAsync(CancellationToken ct) =>
        (await cache.GetOrCreateAsync(CountsKey, async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            e.Size = 1;
            return (await categories.GetQuestionCountsAsync(ct)).ToDictionary(c => c.CategoryId);
        }))!;

    private async Task<Result<CategoryNodeDto>> FindNodeAsync(int id, CancellationToken ct)
    {
        static CategoryNodeDto? Find(IEnumerable<CategoryNodeDto> nodes, int id)
        {
            foreach (var n in nodes)
            {
                if (n.Id == id) return n;
                if (Find(n.Children, id) is { } found) return found;
            }
            return null;
        }

        var node = Find(await GetTreeAsync(includeInactive: true, ct), id);
        return node is null ? NotFound : node;
    }

    private void InvalidateIndex() => cache.Remove(IndexKey);
}
