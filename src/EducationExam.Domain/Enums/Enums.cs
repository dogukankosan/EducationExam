namespace EducationExam.Domain.Enums;

public enum UserRole : byte
{
    Admin = 1,
    User = 2
}

public enum ThemePreference : byte
{
    Light = 1,
    Dark = 2
}

public enum QuestionStatus : byte
{
    Draft = 1,
    Published = 2,
    Archived = 3
}

public enum QuestionSource : byte
{
    Manual = 1,
    Import = 2,
    Ai = 3
}

public enum ExamStatus : byte
{
    InProgress = 1,
    Completed = 2,
    TimedOut = 3
}

public enum ExamMode : byte
{
    /// <summary>Timed, answers hidden until finish, counts in the league.</summary>
    Standard = 1,
    /// <summary>Untimed, each answer is locked and checked immediately. Not in the league.</summary>
    Practice = 2,
    /// <summary>Re-solving the user's wrong/blank questions; behaves like Practice. Not in the league.</summary>
    Review = 3,
    /// <summary>Template-based full mock exam with sections; timed, counts in the league.</summary>
    Mock = 4
}

public static class ExamModes
{
    public static bool IsTimed(this ExamMode mode) => mode is ExamMode.Standard or ExamMode.Mock;
    public static bool HasInstantFeedback(this ExamMode mode) => mode is ExamMode.Practice or ExamMode.Review;
}

public enum ReportReason : byte
{
    WrongAnswer = 1,
    TextError = 2,
    WrongExplanation = 3,
    ImageProblem = 4,
    Other = 5
}

public enum ReportStatus : byte
{
    Open = 1,
    Resolved = 2,
    Rejected = 3
}

public enum AiProviderType : byte
{
    Gemini = 1,
    Groq = 2,
    OpenRouter = 3
    // 4 (Mistral) and 5 (Cerebras) were removed: no usable free tier. Do not reuse these values.
}
