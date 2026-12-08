using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using EducationExam.Domain.Enums;
using Microsoft.Extensions.Caching.Memory;

namespace EducationExam.Application.Features.Dashboard;

public sealed record DailyExamsDto(DateTime Day, int Exams, int Users);

public sealed record QuestionStatDto(
    int QuestionId, string Text, string CategoryPath, int Attempts, int Correct, int Wrong, int Blank,
    decimal CorrectRate, decimal BlankRate);

public sealed record DashboardDto(
    DashboardTotals Totals, IReadOnlyList<DailyExamsDto> Daily, IReadOnlyDictionary<string, int> ModesLast7Days,
    int MinAttempts, IReadOnlyList<QuestionStatDto> Hardest, IReadOnlyList<QuestionStatDto> Easiest, DateTime GeneratedAt);

public sealed record OptionStatDto(string Option, int Count, decimal Rate, bool IsCorrect);

public sealed record QuestionStatsDto(QuestionStatDto Summary, IReadOnlyList<OptionStatDto> Options, string CorrectOption);

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(CancellationToken ct);
    Task<Result<QuestionStatsDto>> GetQuestionStatsAsync(int questionId, CancellationToken ct);
}

public sealed class DashboardService(
    IDashboardRepository repository,
    ICategoryService categoryService,
    IClock clock,
    IMemoryCache cache) : IDashboardService
{
    private const int Days = 14;
    private const int Top = 10;
    /// <summary>Rates from a handful of answers are noise: hardest/easiest lists need at least this many.</summary>
    public const int MinAttempts = 10;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    public async Task<DashboardDto> GetAsync(CancellationToken ct) =>
        (await cache.GetOrCreateAsync("admin:dashboard", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheDuration;
            e.Size = 1;
            var now = clock.Now;
            var data = await repository.GetAsync(now.Date, now, Days, MinAttempts, Top, ct);
            var index = await categoryService.GetIndexAsync(ct);
            var modes = Enum.GetValues<ExamMode>().ToDictionary(
                m => m.ToString(), m => data.Modes.FirstOrDefault(x => x.Mode == (byte)m)?.Exams ?? 0);
            return new DashboardDto(
                data.Totals,
                data.Daily.Select(d => new DailyExamsDto(d.Day, d.Exams, d.Users)).ToList(),
                modes, MinAttempts,
                data.Hardest.Select(s => ToDto(s, index)).ToList(),
                data.Easiest.Select(s => ToDto(s, index)).ToList(),
                now);
        }))!;

    public async Task<Result<QuestionStatsDto>> GetQuestionStatsAsync(int questionId, CancellationToken ct)
    {
        if (await repository.GetQuestionStatsAsync(questionId, ct) is not { } data)
            return Error.NotFound("Soru bulunamadı.");

        var index = await categoryService.GetIndexAsync(ct);
        var answered = data.Stat.Correct + data.Stat.Wrong;
        var options = "ABCDE".Select(ch => ch.ToString()).Select(o =>
        {
            var count = data.Options.FirstOrDefault(x => x.Option == o)?.Count ?? 0;
            return new OptionStatDto(o, count, Rate(count, answered), o == data.CorrectOption);
        }).ToList();
        return new QuestionStatsDto(ToDto(data.Stat, index), options, data.CorrectOption);
    }

    private static QuestionStatDto ToDto(QuestionStatRow s, CategoryIndex index) => new(
        s.QuestionId, s.Text, index.PathOf(s.CategoryId), s.Attempts, s.Correct, s.Wrong, s.Blank,
        Rate(s.Correct, s.Attempts), Rate(s.Blank, s.Attempts));

    /// <summary>Percentage with one decimal; 0 when there is no data.</summary>
    private static decimal Rate(int part, int total) => total == 0 ? 0 : Math.Round(part * 100m / total, 1);
}
