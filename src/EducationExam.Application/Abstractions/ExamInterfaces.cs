using EducationExam.Domain.Enums;

namespace EducationExam.Application.Abstractions;

public interface ISettingsRepository
{
    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct);
    Task<IReadOnlyList<SettingRow>> GetDetailsAsync(CancellationToken ct);
    /// <summary>Updates existing keys or inserts missing ones, in one transaction.</summary>
    Task UpsertAsync(IReadOnlyDictionary<string, string> values, DateTime now, CancellationToken ct);
}

public sealed class SettingRow
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class ExamHeader
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public ExamStatus Status { get; set; }
    public ExamMode Mode { get; set; }
    public string FilterJson { get; set; } = "{}";
    public byte QuestionCount { get; set; }
    public short DurationMinutes { get; set; }
    public decimal WrongPenaltyRatio { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public byte CorrectCount { get; set; }
    public byte WrongCount { get; set; }
    public byte BlankCount { get; set; }
    public decimal Net { get; set; }
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
}

public sealed class ExamQuestionRow
{
    public byte OrderNo { get; set; }
    public int QuestionId { get; set; }
    public int CategoryId { get; set; }
    public byte DifficultyId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string OptionA { get; set; } = string.Empty;
    public string OptionB { get; set; } = string.Empty;
    public string OptionC { get; set; } = string.Empty;
    public string OptionD { get; set; } = string.Empty;
    public string OptionE { get; set; } = string.Empty;
    public string? ImagePath { get; set; }
    public string Explanation { get; set; } = string.Empty;
    public decimal Points { get; set; }
    public string CorrectOption { get; set; } = string.Empty;
    public string? SelectedOption { get; set; }
    public bool? IsCorrect { get; set; }
    public decimal? EarnedPoints { get; set; }
    public byte? SectionNo { get; set; }
}

public sealed record ReviewPoolRow(int QuestionId, int CategoryId);

public sealed record DrawCriteria(int UserId, IReadOnlyCollection<int> CategoryIds, IReadOnlyCollection<byte> DifficultyIds);

public sealed record NewExam(
    int UserId, ExamMode Mode, string FilterJson, IReadOnlyList<int> QuestionIds, short DurationMinutes, decimal WrongPenaltyRatio,
    DateTime StartedAt, DateTime ExpiresAt, int? MockTemplateId = null, IReadOnlyList<byte>? SectionNos = null);

public interface IExamRepository
{
    Task<long?> GetActiveExamIdAsync(int userId, CancellationToken ct);

    /// <summary>Random published questions; questions the user has not seen before come first.</summary>
    Task<IReadOnlyList<int>> DrawQuestionIdsAsync(DrawCriteria criteria, int count, CancellationToken ct);

    /// <summary>Creates the exam with snapshot points/correct options. Returns null if the user already has an active exam.</summary>
    Task<long?> CreateAsync(NewExam exam, CancellationToken ct);

    Task<ExamHeader?> GetHeaderAsync(long examId, CancellationToken ct);
    Task<IReadOnlyList<ExamQuestionRow>> GetQuestionsAsync(long examId, CancellationToken ct);

    /// <summary>
    /// Saves (or clears) one answer only if the exam belongs to the user, is in progress and not expired.
    /// With <paramref name="lockOnce"/> (instant-feedback modes) an answer can be given once and never changed.
    /// </summary>
    Task<bool> SaveAnswerAsync(long examId, int userId, byte orderNo, string? option, bool lockOnce, DateTime now, CancellationToken ct);

    /// <summary>Published questions whose latest answer by the user (in a finished exam) was wrong or blank.</summary>
    Task<IReadOnlyList<ReviewPoolRow>> GetReviewPoolAsync(int userId, CancellationToken ct);

    /// <summary>Scores and closes the exam if still in progress. Returns false if it was already finished.</summary>
    Task<bool> FinishAsync(long examId, ExamStatus status, DateTime finishedAt, CancellationToken ct);

    Task<IReadOnlyList<long>> GetExpiredExamIdsAsync(DateTime now, int top, CancellationToken ct);

    Task<(IReadOnlyList<ExamHeader> Items, int Total)> ListByUserAsync(int userId, int page, int pageSize, CancellationToken ct);
}
