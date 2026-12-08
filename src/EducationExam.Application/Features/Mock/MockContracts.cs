using FluentValidation;

namespace EducationExam.Application.Features.Mock;

public sealed record MockSectionRequest(string Name, int CategoryId, int QuestionCount);

public sealed record SaveMockTemplateRequest(
    string Name, string? Description, int DurationMinutes, bool IsActive, IReadOnlyList<MockSectionRequest>? Sections);

/// <param name="AvailableCount">Published questions in the section's category tree (active categories only).</param>
public sealed record MockSectionDto(byte SortOrder, string Name, int CategoryId, string CategoryPath, int QuestionCount, int AvailableCount);

/// <param name="IsReady">Every section has enough published questions and an active category.</param>
public sealed record MockTemplateDto(
    int Id, string Name, string? Description, int DurationMinutes, bool IsActive, int TotalQuestions, bool IsReady,
    IReadOnlyList<MockSectionDto> Sections, DateTime CreatedAt, DateTime? UpdatedAt);

public sealed record StartMockRequest(int TemplateId);

public sealed class SaveMockTemplateRequestValidator : AbstractValidator<SaveMockTemplateRequest>
{
    public const int MaxTotalQuestions = 200;

    public SaveMockTemplateRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Deneme adı zorunludur.")
            .Must(v => v is null || v.Trim().Length is >= 2 and <= 100).WithMessage("Deneme adı 2-100 karakter olmalıdır.");
        RuleFor(x => x.Description).MaximumLength(500).WithMessage("Açıklama en fazla 500 karakter olabilir.");
        RuleFor(x => x.DurationMinutes).InclusiveBetween(5, 300).WithMessage("Süre 5-300 dakika olmalıdır.");
        RuleFor(x => x.Sections)
            .Must(s => s is { Count: >= 1 and <= 20 }).WithMessage("En az 1, en fazla 20 bölüm olmalıdır.")
            .Must(s => s is null || s.Sum(x => x.QuestionCount) <= MaxTotalQuestions)
            .WithMessage($"Toplam soru sayısı en fazla {MaxTotalQuestions} olabilir.");
        RuleForEach(x => x.Sections).ChildRules(s =>
        {
            s.RuleFor(x => x.Name)
                .Must(v => !string.IsNullOrWhiteSpace(v) && v.Trim().Length <= 100).WithMessage("Bölüm adı 1-100 karakter olmalıdır.");
            s.RuleFor(x => x.QuestionCount).InclusiveBetween(1, MaxTotalQuestions).WithMessage("Bölüm soru sayısı 1-200 olmalıdır.");
        });
    }
}
