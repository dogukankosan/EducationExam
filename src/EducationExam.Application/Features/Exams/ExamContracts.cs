using EducationExam.Domain.Enums;
using FluentValidation;

namespace EducationExam.Application.Features.Exams;

/// <summary>
/// Empty lists mean "all" (mixed exam from every active category / difficulty).
/// Mode: Standard (default), Practice or Review. Review draws from the user's wrong/blank questions (DifficultyIds ignored).
/// </summary>
public sealed record StartExamRequest(IReadOnlyList<int>? CategoryIds, IReadOnlyList<byte>? DifficultyIds, ExamMode? Mode = null);

/// <summary>Returned when answering in Practice/Review mode (the answer is locked).</summary>
public sealed record AnswerFeedbackDto(bool IsCorrect, string CorrectOption, string Explanation);

public sealed record ReviewSummaryDto(int Total, IReadOnlyList<ReviewCategoryDto> Categories);

public sealed record ReviewCategoryDto(int CategoryId, string CategoryPath, int Count);

public sealed record SaveAnswerRequest(string? SelectedOption);

/// <summary>
/// In-progress exam as shown to the user. Timed modes never contain correct answers;
/// instant-feedback modes include them only for questions already answered (locked).
/// </summary>
public sealed record ExamSessionDto(
    long Id, string Mode, bool IsTimed, DateTime StartedAt, DateTime ExpiresAt, DateTime ServerNow, int RemainingSeconds,
    int QuestionCount, int AnsweredCount, IReadOnlyList<ExamSessionQuestionDto> Questions,
    string? Title = null, IReadOnlyList<ExamSectionDto>? Sections = null);

/// <summary>Mock exam section: questions FromOrderNo..ToOrderNo (inclusive).</summary>
public sealed record ExamSectionDto(byte No, string Name, int FromOrderNo, int ToOrderNo);

public sealed record ExamSectionResultDto(
    byte No, string Name, int QuestionCount, int CorrectCount, int WrongCount, int BlankCount, decimal Net, decimal Score);

public sealed record ExamSessionQuestionDto(
    byte OrderNo, string CategoryPath, string DifficultyName, decimal Points, string Text,
    string OptionA, string OptionB, string OptionC, string OptionD, string OptionE, string? ImageUrl, string? SelectedOption,
    AnswerFeedbackDto? Feedback = null);

public sealed record ExamResultDto(
    long Id, int UserId, string UserName, string Status, string Mode, DateTime StartedAt, DateTime? FinishedAt, int UsedSeconds,
    int QuestionCount, int CorrectCount, int WrongCount, int BlankCount, decimal Net, decimal Score, decimal MaxScore,
    decimal WrongPenaltyRatio, IReadOnlyList<ExamResultQuestionDto> Questions,
    string? Title = null, IReadOnlyList<ExamSectionResultDto>? Sections = null,
    IReadOnlyList<Badges.BadgeDto>? NewBadges = null);

public sealed record ExamResultQuestionDto(
    byte OrderNo, int QuestionId, string CategoryPath, string DifficultyName, string Text,
    string OptionA, string OptionB, string OptionC, string OptionD, string OptionE, string? ImageUrl,
    string? SelectedOption, string CorrectOption, string Outcome, decimal Points, decimal EarnedPoints, string Explanation,
    byte? SectionNo = null);

/// <summary>Either the running session or the final result, depending on exam status.</summary>
public sealed record ExamViewDto(bool IsFinished, ExamSessionDto? Session, ExamResultDto? Result);

public sealed record ExamListItemDto(
    long Id, string Status, string Mode, DateTime StartedAt, DateTime? FinishedAt, int QuestionCount,
    int CorrectCount, int WrongCount, int BlankCount, decimal Net, decimal Score, decimal MaxScore, string? Title = null);

public sealed class StartExamRequestValidator : AbstractValidator<StartExamRequest>
{
    public StartExamRequestValidator()
    {
        RuleFor(x => x.CategoryIds).Must(l => l is null || l.Count <= 100).WithMessage("En fazla 100 kategori seçilebilir.");
        RuleFor(x => x.DifficultyIds).Must(l => l is null || l.Count <= 10).WithMessage("En fazla 10 zorluk seviyesi seçilebilir.");
        RuleFor(x => x.Mode).Must(m => m is null or ExamMode.Standard or ExamMode.Practice or ExamMode.Review)
            .WithMessage("Geçersiz sınav türü.");
    }
}
