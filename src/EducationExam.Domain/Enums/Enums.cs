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

public enum AiProviderType : byte
{
    Gemini = 1,
    Groq = 2,
    OpenRouter = 3,
    Mistral = 4,
    Cerebras = 5
}
