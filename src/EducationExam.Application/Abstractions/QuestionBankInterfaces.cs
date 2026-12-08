using EducationExam.Domain.Entities;
using EducationExam.Domain.Enums;

namespace EducationExam.Application.Abstractions;

public sealed record CategoryQuestionCount(int CategoryId, int Total, int Published);

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken ct);
    Task<IReadOnlyList<CategoryQuestionCount>> GetQuestionCountsAsync(CancellationToken ct);

    /// <summary>Returns null when a sibling with the same name exists.</summary>
    Task<int?> CreateAsync(Category category, CancellationToken ct);

    /// <summary>Returns false when a sibling with the same name exists.</summary>
    Task<bool> UpdateAsync(Category category, CancellationToken ct);

    Task<bool> HasChildrenAsync(int id, CancellationToken ct);
    Task<bool> HasQuestionsAsync(int id, CancellationToken ct);
    Task<bool> IsUsedByMockTemplateAsync(int id, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
}

public interface IDifficultyRepository
{
    Task<IReadOnlyList<DifficultyLevel>> GetAllAsync(CancellationToken ct);
    Task<bool> UpdateAsync(byte id, string name, decimal points, CancellationToken ct);
}

public sealed record QuestionSearch(
    QuestionStatus? Status, IReadOnlyCollection<int>? CategoryIds, byte? DifficultyId, QuestionSource? Source,
    string? Search, int Page, int PageSize);

public sealed record QuestionListRow(
    int Id, int CategoryId, byte DifficultyId, string Text, QuestionStatus Status, QuestionSource Source,
    bool HasImage, DateTime CreatedAt);

public sealed record QuestionDetailRow(Question Question, string CreatedByUserName, string? ApprovedByUserName);

public interface IQuestionRepository
{
    Task<(IReadOnlyList<QuestionListRow> Items, int Total)> SearchAsync(QuestionSearch search, CancellationToken ct);
    Task<QuestionDetailRow?> GetAsync(int id, CancellationToken ct);
    Task<Question?> GetEntityAsync(int id, CancellationToken ct);

    /// <summary>Ids of non-archived questions with identical text (SHA-256 of NVARCHAR text).</summary>
    Task<IReadOnlyCollection<byte[]>> FindExistingTextHashesAsync(IReadOnlyCollection<byte[]> hashes, int? excludeId, CancellationToken ct);

    Task<int> CreateAsync(Question question, CancellationToken ct);
    Task<int> CreateManyAsync(IReadOnlyList<Question> questions, CancellationToken ct);
    Task UpdateAsync(Question question, CancellationToken ct);

    /// <summary>Sets status for many questions; approval fields set when publishing. Returns affected count.</summary>
    Task<int> SetStatusAsync(IReadOnlyCollection<int> ids, QuestionStatus status, int userId, DateTime now, CancellationToken ct);

    Task UpdateImagePathAsync(int id, string? imagePath, DateTime now, CancellationToken ct);

    Task<bool> IsUsedInExamsAsync(int id, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
}
