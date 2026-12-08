namespace EducationExam.Application.Abstractions;

public sealed class DashboardTotals
{
    public int ActiveUsers { get; set; }
    public int NewUsers7d { get; set; }
    public int LoggedInToday { get; set; }
    public int ExamUsersToday { get; set; }
    public int ExamUsers7d { get; set; }
    public int ExamsInProgress { get; set; }
    public int ExamsFinishedToday { get; set; }
    public int ExamsFinished7d { get; set; }
    public int QuestionsPublished { get; set; }
    public int QuestionsDraft { get; set; }
    public int QuestionsArchived { get; set; }
    public int OpenReports { get; set; }
}

public sealed class DailyExamRow
{
    public DateTime Day { get; set; }
    public int Exams { get; set; }
    public int Users { get; set; }
}

public sealed class ModeCountRow
{
    public byte Mode { get; set; }
    public int Exams { get; set; }
}

/// <summary>Answer statistics of one question (finished Standard/Practice/Mock exams; Review is excluded as it is biased).</summary>
public sealed class QuestionStatRow
{
    public int QuestionId { get; set; }
    public string Text { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public int Attempts { get; set; }
    public int Correct { get; set; }
    public int Wrong { get; set; }
    public int Blank { get; set; }
}

public sealed class OptionCountRow
{
    public string Option { get; set; } = string.Empty;
    public int Count { get; set; }
}

public sealed record DashboardData(
    DashboardTotals Totals, IReadOnlyList<DailyExamRow> Daily, IReadOnlyList<ModeCountRow> Modes,
    IReadOnlyList<QuestionStatRow> Hardest, IReadOnlyList<QuestionStatRow> Easiest);

public interface IDashboardRepository
{
    /// <param name="today">Start of today (Turkey time).</param>
    /// <param name="minAttempts">Questions with fewer attempts are left out of hardest/easiest.</param>
    Task<DashboardData> GetAsync(DateTime today, DateTime now, int days, int minAttempts, int top, CancellationToken ct);

    /// <summary>Totals plus option distribution; null if the question does not exist.</summary>
    Task<(QuestionStatRow Stat, IReadOnlyList<OptionCountRow> Options, string CorrectOption)?> GetQuestionStatsAsync(int questionId, CancellationToken ct);
}
