using EducationExam.Api.Security;
using EducationExam.Application.Features.Categories;
using EducationExam.Application.Features.Questions;
using EducationExam.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>Read-only lookups for every authenticated user (exam setup screens).</summary>
[Route("api")]
public sealed class LookupsController(ICategoryService categoryService) : ApiControllerBase
{
    [HttpGet("categories")]
    public async Task<IActionResult> Categories(CancellationToken ct) =>
        Ok(await categoryService.GetTreeAsync(includeInactive: false, ct));

    [HttpGet("difficulty-levels")]
    public async Task<IActionResult> DifficultyLevels(CancellationToken ct) =>
        Ok(await categoryService.GetDifficultiesAsync(ct));
}

[Route("api/admin")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminCategoriesController(ICategoryService categoryService) : ApiControllerBase
{
    [HttpGet("categories")]
    public async Task<IActionResult> Tree(CancellationToken ct) =>
        Ok(await categoryService.GetTreeAsync(includeInactive: true, ct));

    [HttpPost("categories")]
    public async Task<IActionResult> Create([FromBody] SaveCategoryRequest request, CancellationToken ct)
    {
        var result = await categoryService.CreateAsync(request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : Problem(result.Error!);
    }

    [HttpPut("categories/{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveCategoryRequest request, CancellationToken ct) =>
        FromResult(await categoryService.UpdateAsync(id, request, ct));

    [HttpDelete("categories/{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        FromResult(await categoryService.DeleteAsync(id, ct));

    [HttpPut("difficulty-levels/{id:int}")]
    public async Task<IActionResult> UpdateDifficulty(byte id, [FromBody] UpdateDifficultyRequest request, CancellationToken ct) =>
        FromResult(await categoryService.UpdateDifficultyAsync(id, request, ct));
}

[Route("api/admin/questions")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminQuestionsController(IQuestionService questionService, ICategoryService categoryService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] QuestionStatus? status, [FromQuery] int? categoryId, [FromQuery] byte? difficultyId,
        [FromQuery] QuestionSource? source, [FromQuery] string? search, [FromQuery] int? page, [FromQuery] int? pageSize,
        [FromQuery] bool includeSubcategories = true, CancellationToken ct = default) =>
        Ok(await questionService.ListAsync(
            new QuestionListQuery(status, categoryId, includeSubcategories, difficultyId, source, search, page, pageSize), ct));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) =>
        FromResult(await questionService.GetAsync(id, ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateQuestionRequest request, CancellationToken ct)
    {
        var result = await questionService.CreateAsync(request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : Problem(result.Error!);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveQuestionRequest request, CancellationToken ct) =>
        FromResult(await questionService.UpdateAsync(id, request, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        FromResult(await questionService.DeleteAsync(id, ct));

    /// <summary>Publish (approve), archive or move back to draft; one or many questions.</summary>
    [HttpPost("status")]
    public async Task<IActionResult> SetStatus([FromBody] BulkStatusRequest request, CancellationToken ct) =>
        FromResult(await questionService.SetStatusAsync(request, ct));

    [HttpPost("import")]
    public async Task<IActionResult> Import([FromBody] QuestionImportRequest request, CancellationToken ct) =>
        FromResult(await questionService.ImportAsync(request, ct));

    /// <summary>Uploads/replaces the question image (multipart field "file"). Converted to WebP and resized.</summary>
    [HttpPost("{id:int}/image")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 10 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(
        int id, IFormFile? file, [FromServices] IQuestionImageService imageService, CancellationToken ct)
    {
        if (file is null)
            return Problem(Application.Common.Error.Validation(new Dictionary<string, string[]> { ["File"] = ["Dosya seçilmedi."] }));

        await using var stream = file.OpenReadStream();
        return FromResult(await imageService.UploadAsync(id, stream, file.Length, ct));
    }

    [HttpDelete("{id:int}/image")]
    public async Task<IActionResult> RemoveImage(int id, [FromServices] IQuestionImageService imageService, CancellationToken ct) =>
        FromResult(await imageService.RemoveAsync(id, ct));

    /// <summary>JSON template for bulk import, including valid category paths and difficulty names.</summary>
    [HttpGet("import-template")]
    public async Task<IActionResult> ImportTemplate(CancellationToken ct)
    {
        var index = await categoryService.GetIndexAsync(ct);
        var difficulties = await categoryService.GetDifficultiesAsync(ct);
        var paths = new List<string>();
        void Walk(IEnumerable<Domain.Entities.Category> nodes)
        {
            foreach (var c in nodes)
            {
                paths.Add(index.PathOf(c.Id));
                Walk(index.ChildrenOf(c.Id));
            }
        }
        Walk(index.Roots);

        return Ok(new
        {
            aciklama = new[]
            {
                $"Tek seferde en fazla {QuestionService.MaxImportCount} soru aktarılabilir. Aktarılan sorular 'Taslak' olarak eklenir, yayına almak için onaylayın.",
                "category: kategori yolu (örnek: 'KPSS > Tarih') veya categoryId kullanılabilir.",
                "difficulty: zorluk adı (örnek: 'Orta') veya difficultyId kullanılabilir.",
                "options: A-E arası 5 şık zorunludur ve birbirinden farklı olmalıdır. correctOption: A, B, C, D veya E.",
                "explanation: sınav sonunda gösterilecek çözüm açıklaması (zorunlu).",
                "Aynı metne sahip sorular atlanır."
            },
            gecerliKategoriler = paths,
            gecerliZorluklar = difficulties.Select(d => d.Name),
            questions = new[]
            {
                new QuestionImportItem(
                    "KPSS > Tarih", null, "Kolay", null,
                    "Osmanlı Devleti hangi yıl kurulmuştur?",
                    new QuestionImportOptions("1071", "1299", "1453", "1517", "1923"),
                    "B",
                    "Osmanlı Devleti 1299 yılında Osman Bey tarafından kurulmuştur.")
            }
        });
    }
}
