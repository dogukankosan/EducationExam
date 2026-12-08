using FluentValidation;

namespace EducationExam.Application.Features.Categories;

public sealed record CategoryNodeDto(
    int Id, int? ParentId, string Name, string Path, int SortOrder, bool IsActive,
    int PublishedQuestionCount, int TotalQuestionCount, IReadOnlyList<CategoryNodeDto> Children);

public sealed record SaveCategoryRequest(int? ParentId, string Name, int SortOrder, bool IsActive = true);

public sealed record DifficultyLevelDto(byte Id, string Name, decimal Points, byte SortOrder);

public sealed record UpdateDifficultyRequest(string Name, decimal Points);

public sealed class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    public SaveCategoryRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Kategori adı zorunludur.")
            .Must(v => v is null || v.Trim().Length is >= 2 and <= 100).WithMessage("Kategori adı 2-100 karakter olmalıdır.")
            .Must(v => v is null || (!v.Contains('>') && !v.Contains('/'))).WithMessage("Kategori adı '>' veya '/' içeremez.");

        RuleFor(x => x.SortOrder).InclusiveBetween(0, 10_000).WithMessage("Sıra 0-10000 arasında olmalıdır.");
    }
}

public sealed class UpdateDifficultyRequestValidator : AbstractValidator<UpdateDifficultyRequest>
{
    public UpdateDifficultyRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Zorluk adı zorunludur.")
            .Must(v => v is null || v.Trim().Length <= 50).WithMessage("Zorluk adı en fazla 50 karakter olabilir.");

        RuleFor(x => x.Points)
            .GreaterThan(0).WithMessage("Puan 0'dan büyük olmalıdır.")
            .LessThanOrEqualTo(100).WithMessage("Puan en fazla 100 olabilir.")
            .Must(p => decimal.Round(p, 2) == p).WithMessage("Puan en fazla 2 ondalık basamak içerebilir.");
    }
}
