using EducationExam.Domain.Enums;

namespace EducationExam.Domain.Entities;

public sealed class Category
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public sealed class DifficultyLevel
{
    public byte Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Points { get; set; }
    public byte SortOrder { get; set; }
}

public sealed class Question
{
    public static readonly char[] Options = ['A', 'B', 'C', 'D', 'E'];

    public int Id { get; set; }
    public int CategoryId { get; set; }
    public byte DifficultyId { get; set; }
    public string Text { get; set; } = string.Empty;
    public string OptionA { get; set; } = string.Empty;
    public string OptionB { get; set; } = string.Empty;
    public string OptionC { get; set; } = string.Empty;
    public string OptionD { get; set; } = string.Empty;
    public string OptionE { get; set; } = string.Empty;
    public string CorrectOption { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
    public string? ImagePath { get; set; }
    public QuestionStatus Status { get; set; }
    public QuestionSource Source { get; set; }
    public int? AiProviderId { get; set; }
    public int CreatedByUserId { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
