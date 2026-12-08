using EducationExam.Domain.Enums;

namespace EducationExam.Application.Abstractions;

public sealed class LeagueRow
{
    public long Rank { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? AvatarPath { get; set; }
    public int ExamCount { get; set; }
    public int CorrectCount { get; set; }
    public int WrongCount { get; set; }
    public int BlankCount { get; set; }
    public decimal Net { get; set; }
    public decimal Score { get; set; }
}

public sealed class CategoryStatRow
{
    public int CategoryId { get; set; }
    public int CorrectCount { get; set; }
    public int WrongCount { get; set; }
    public int BlankCount { get; set; }
    public decimal Score { get; set; }
}

public sealed class RecentExamRow
{
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public ExamStatus Status { get; set; }
    public byte CorrectCount { get; set; }
    public byte WrongCount { get; set; }
    public byte BlankCount { get; set; }
    public decimal Net { get; set; }
    public decimal Score { get; set; }
}

public interface ILeagueRepository
{
    /// <summary>All active users ranked by score then net for finished exams in [start, end). Null range = all time.</summary>
    Task<IReadOnlyList<LeagueRow>> GetStandingsAsync(DateTime? start, DateTime? end, CancellationToken ct);

    Task<IReadOnlyList<CategoryStatRow>> GetCategoryStatsAsync(int userId, CancellationToken ct);

    Task<IReadOnlyList<RecentExamRow>> GetRecentExamsAsync(int userId, int top, CancellationToken ct);
}
