namespace EducationExam.Application.Abstractions;

/// <summary>Everything the badge rules need about one user, read in one round trip.</summary>
public sealed class BadgeStats
{
    public bool UserExists { get; set; }
    /// <summary>Answered (non-blank) questions in finished exams, all modes.</summary>
    public int SolvedCount { get; set; }
    /// <summary>A Standard/Mock exam with at least 10 questions and ≥90% correct.</summary>
    public bool HasAce { get; set; }
    /// <summary>A Standard/Mock exam with at least 10 questions, all correct.</summary>
    public bool HasPerfect { get; set; }
    /// <summary>Distinct days (Turkey time) with a finished exam that has at least one answer, newest first.</summary>
    public IReadOnlyList<DateTime> ActiveDays { get; set; } = [];
    public IReadOnlyDictionary<string, DateTime> Earned { get; set; } = new Dictionary<string, DateTime>();
}

public interface IBadgeRepository
{
    Task<BadgeStats> GetStatsAsync(int userId, CancellationToken ct);

    /// <summary>Stores badges; codes the user already has are ignored. Returns the codes actually added.</summary>
    Task<IReadOnlyList<string>> AddAsync(int userId, IReadOnlyCollection<string> codes, DateTime now, CancellationToken ct);
}
