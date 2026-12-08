using FluentValidation;

namespace EducationExam.Application.Features.Exams;

/// <summary>Empty lists mean "all" (mixed exam from every active category / difficulty).</summary>
public sealed record StartExamRequest(IReadOnlyList<int>? CategoryIds, IReadOnlyList<byte>? DifficultyIds);

public sealed record SaveAnswerRequest(string? SelectedOption);

/// <summary>In-progress exam as shown to the user. Never contains correct answers.</summary>
public sealed record ExamSessionDto(
    long Id, DateTime StartedAt, DateTime ExpiresAt, DateTime ServerNow, int RemainingSeconds,
    int QuestionCount, int AnsweredCount, IReadOnlyList<ExamSessionQuestionDto> Questions);

public sealed record ExamSessionQuestionDto(
    byte OrderNo, string CategoryPath, string DifficultyName, decimal Points, string Text,
    string OptionA, string OptionB, string OptionC, string OptionD, string OptionE, string? ImageUrl, string? SelectedOption);

public sealed record ExamResultDto(
    long Id, int UserId, string UserName, string Status, DateTime StartedAt, DateTime? FinishedAt, int UsedSeconds,
    int QuestionCount, int CorrectCount, int WrongCount, int BlankCount, decimal Net, decimal Score, decimal MaxScore,
    decimal WrongPenaltyRatio, IReadOnlyList<ExamResultQuestionDto> Questions);

public sealed record ExamResultQuestionDto(
    byte OrderNo, int QuestionId, string CategoryPath, string DifficultyName, string Text,
    string OptionA, string OptionB, string OptionC, string OptionD, string OptionE, string? ImageUrl,
    string? SelectedOption, string CorrectOption, string Outcome, decimal Points, decimal EarnedPoints, string Explanation);

/// <summary>Either the running session or the final result, depending on exam status.</summary>
public sealed record ExamViewDto(bool IsFinished, ExamSessionDto? Session, ExamResultDto? Result);

public sealed record ExamListItemDto(
    long Id, string Status, DateTime StartedAt, DateTime? FinishedAt, int QuestionCount,
    int CorrectCount, int WrongCount, int BlankCount, decimal Net, decimal Score, decimal MaxScore);

public sealed class StartExamRequestValidator : AbstractValidator<StartExamRequest>
{
    public StartExamRequestValidator()
    {
        RuleFor(x => x.CategoryIds).Must(l => l is null || l.Count <= 100).WithMessage("En fazla 100 kategori seçilebilir.");
        RuleFor(x => x.DifficultyIds).Must(l => l is null || l.Count <= 10).WithMessage("En fazla 10 zorluk seviyesi seçilebilir.");
    }
}
