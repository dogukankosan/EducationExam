using System.Security.Cryptography;
using System.Text;
using EducationExam.Domain.Enums;
using FluentValidation;

namespace EducationExam.Application.Features.Questions;

public sealed record QuestionListQuery(
    QuestionStatus? Status, int? CategoryId, bool IncludeSubcategories, byte? DifficultyId, QuestionSource? Source,
    string? Search, int? Page, int? PageSize);

public sealed record QuestionListItemDto(
    int Id, int CategoryId, string CategoryPath, byte DifficultyId, string DifficultyName, string TextPreview,
    string Status, string Source, bool HasImage, DateTime CreatedAt);

public sealed record QuestionDetailDto(
    int Id, int CategoryId, string CategoryPath, byte DifficultyId, string DifficultyName, decimal Points,
    string Text, string OptionA, string OptionB, string OptionC, string OptionD, string OptionE,
    string CorrectOption, string Explanation, string? ImageUrl, string Status, string Source,
    string CreatedBy, DateTime CreatedAt, string? ApprovedBy, DateTime? ApprovedAt, DateTime? UpdatedAt);

public record SaveQuestionRequest(
    int CategoryId, byte DifficultyId, string Text,
    string OptionA, string OptionB, string OptionC, string OptionD, string OptionE,
    string CorrectOption, string Explanation);

public sealed record CreateQuestionRequest(
    int CategoryId, byte DifficultyId, string Text,
    string OptionA, string OptionB, string OptionC, string OptionD, string OptionE,
    string CorrectOption, string Explanation, bool Publish = false)
    : SaveQuestionRequest(CategoryId, DifficultyId, Text, OptionA, OptionB, OptionC, OptionD, OptionE, CorrectOption, Explanation);

public sealed record BulkStatusRequest(IReadOnlyList<int> Ids, QuestionStatus Status);

public sealed record BulkStatusResult(int Requested, int Updated);

/// <summary>JSON import. Category by path ("KPSS > Tarih") or id; difficulty by name ("Kolay") or id.</summary>
public sealed record QuestionImportRequest(IReadOnlyList<QuestionImportItem>? Questions);

public sealed record QuestionImportItem(
    string? Category, int? CategoryId, string? Difficulty, byte? DifficultyId,
    string? Text, QuestionImportOptions? Options, string? CorrectOption, string? Explanation);

public sealed record QuestionImportOptions(string? A, string? B, string? C, string? D, string? E);

public sealed record ImportIssue(int Index, string Message, bool IsDuplicate);

public sealed record QuestionImportResult(int Received, int Imported, int Skipped, IReadOnlyList<ImportIssue> Issues);

public static class QuestionText
{
    public const int PreviewLength = 150;

    /// <summary>Trim and normalize line endings so duplicate detection is stable.</summary>
    public static string Normalize(string? value) =>
        (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    /// <summary>Same as SQL HASHBYTES('SHA2_256', NVARCHAR) (UTF-16LE).</summary>
    public static byte[] Hash(string normalizedText) => SHA256.HashData(Encoding.Unicode.GetBytes(normalizedText));

    public static string Preview(string text) =>
        text.Length <= PreviewLength ? text : string.Concat(text.AsSpan(0, PreviewLength), "…");
}

public sealed class SaveQuestionRequestValidator : AbstractValidator<SaveQuestionRequest>
{
    public SaveQuestionRequestValidator()
    {
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Kategori seçilmelidir.");
        RuleFor(x => x.DifficultyId).GreaterThan((byte)0).WithMessage("Zorluk seviyesi seçilmelidir.");

        RuleFor(x => x.Text)
            .Must(v => QuestionText.Normalize(v).Length >= 10).WithMessage("Soru metni en az 10 karakter olmalıdır.")
            .Must(v => QuestionText.Normalize(v).Length <= 2000).WithMessage("Soru metni en fazla 2000 karakter olabilir.");

        Option(x => x.OptionA, "A");
        Option(x => x.OptionB, "B");
        Option(x => x.OptionC, "C");
        Option(x => x.OptionD, "D");
        Option(x => x.OptionE, "E");

        RuleFor(x => x)
            .Must(x => new[] { x.OptionA, x.OptionB, x.OptionC, x.OptionD, x.OptionE }
                .Select(o => QuestionText.Normalize(o).ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")))
                .Distinct().Count() == 5)
            .WithName("Options").WithMessage("Şıklar birbirinden farklı olmalıdır.");

        RuleFor(x => x.CorrectOption)
            .Must(v => v is not null && v.Trim().Length == 1 && "ABCDE".Contains(char.ToUpperInvariant(v.Trim()[0])))
            .WithMessage("Doğru cevap A, B, C, D veya E olmalıdır.");

        RuleFor(x => x.Explanation)
            .Must(v => QuestionText.Normalize(v).Length >= 5).WithMessage("Çözüm açıklaması en az 5 karakter olmalıdır.")
            .Must(v => QuestionText.Normalize(v).Length <= 2000).WithMessage("Çözüm açıklaması en fazla 2000 karakter olabilir.");
    }

    private void Option(System.Linq.Expressions.Expression<Func<SaveQuestionRequest, string>> selector, string letter) =>
        RuleFor(selector)
            .Must(v => QuestionText.Normalize(v).Length >= 1).WithMessage($"{letter} şıkkı boş olamaz.")
            .Must(v => QuestionText.Normalize(v).Length <= 500).WithMessage($"{letter} şıkkı en fazla 500 karakter olabilir.");
}

public sealed class BulkStatusRequestValidator : AbstractValidator<BulkStatusRequest>
{
    public BulkStatusRequestValidator()
    {
        RuleFor(x => x.Ids)
            .NotEmpty().WithMessage("En az bir soru seçilmelidir.")
            .Must(ids => ids is null || ids.Count <= 500).WithMessage("Tek seferde en fazla 500 soru güncellenebilir.");
        RuleFor(x => x.Status).IsInEnum().WithMessage("Geçersiz durum.");
    }
}
