using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using Microsoft.Extensions.Caching.Memory;

namespace EducationExam.Application.Features.League;

public interface ILeagueService
{
    Task<LeagueDto> GetLeagueAsync(LeaguePeriod period, int offset, int? page, int? pageSize, CancellationToken ct);
    Task<Result<UserStatsDto>> GetUserStatsAsync(int userId, CancellationToken ct);
}

/// <summary>
/// League is visible to every authenticated user (friends compare each other).
/// Only finished exams count; ranking by score, then net. Results cached briefly.
/// </summary>
public sealed class LeagueService(
    ILeagueRepository league,
    IUserRepository users,
    ICategoryService categoryService,
    ICurrentUser currentUser,
    IClock clock,
    IMemoryCache cache) : ILeagueService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 100;

    public async Task<LeagueDto> GetLeagueAsync(LeaguePeriod period, int offset, int? page, int? pageSize, CancellationToken ct)
    {
        if (!Enum.IsDefined(period))
            period = LeaguePeriod.Weekly;
        offset = period == LeaguePeriod.AllTime ? 0 : Math.Clamp(offset, 0, LeaguePeriods.MaxOffset);

        var (start, end, entries) = await GetEntriesAsync(period, offset, ct);

        // Only one page goes to the client; the caller's own row is always included separately.
        var size = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
        var totalPages = Math.Max(1, (entries.Count + size - 1) / size);
        var p = Math.Clamp(page ?? 1, 1, totalPages);
        var slice = entries.Skip((p - 1) * size).Take(size).ToList();

        var me = currentUser.UserId is { } id ? entries.FirstOrDefault(x => x.UserId == id) : null;
        var nextReset = offset == 0 && end is not null ? end : null;

        return new LeagueDto(period.ToString(), offset, start, end, offset == 0, nextReset, slice, me, entries.Count, entries.Count(x => x.ExamCount > 0), p, size);
    }

    /// <summary>Full standings of a period (cached briefly, shared by all users).</summary>
    private async Task<(DateTime? Start, DateTime? End, List<LeagueEntryDto> Entries)> GetEntriesAsync(LeaguePeriod period, int offset, CancellationToken ct)
    {
        var (start, end) = LeaguePeriods.GetRange(period, offset, clock.Now);
        var entries = (await cache.GetOrCreateAsync($"league:{period}:{start:yyyyMMdd}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheDuration;
            e.Size = 1;
            var rows = await league.GetStandingsAsync(start, end, ct);
            return rows.Select(ToEntry).ToList();
        }))!;
        return (start, end, entries);
    }

    public async Task<Result<UserStatsDto>> GetUserStatsAsync(int userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null || (!user.IsActive && !currentUser.IsAdmin))
            return Error.NotFound("Kullanıcı bulunamadı.");

        var weekly = (await GetEntriesAsync(LeaguePeriod.Weekly, 0, ct)).Entries;
        var monthly = (await GetEntriesAsync(LeaguePeriod.Monthly, 0, ct)).Entries;
        var allTime = (await GetEntriesAsync(LeaguePeriod.AllTime, 0, ct)).Entries;

        var index = await categoryService.GetIndexAsync(ct);
        var categories = (await league.GetCategoryStatsAsync(userId, ct))
            .Select(c => new CategoryStatDto(
                c.CategoryId, index.PathOf(c.CategoryId), c.CorrectCount, c.WrongCount, c.BlankCount, c.Score,
                LeaguePeriods.SuccessRate(c.CorrectCount, c.WrongCount)))
            .OrderBy(c => c.CategoryPath, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true))
            .ToList();

        var recent = (await league.GetRecentExamsAsync(userId, 10, ct))
            .Select(e => new RecentExamDto(e.StartedAt, e.FinishedAt, e.Status.ToString(), e.CorrectCount, e.WrongCount, e.BlankCount, e.Net, e.Score))
            .ToList();

        return new UserStatsDto(
            user.Id, user.UserName, user.FullName, ImageUploads.Url(user.AvatarPath),
            weekly.FirstOrDefault(x => x.UserId == userId),
            monthly.FirstOrDefault(x => x.UserId == userId),
            allTime.FirstOrDefault(x => x.UserId == userId),
            categories, recent);
    }

    private static LeagueEntryDto ToEntry(LeagueRow r) => new(
        (int)r.Rank, r.UserId, r.UserName, r.FullName, r.ExamCount, r.CorrectCount + r.WrongCount,
        r.CorrectCount, r.WrongCount, r.BlankCount, r.Net, r.Score, LeaguePeriods.SuccessRate(r.CorrectCount, r.WrongCount),
        ImageUploads.Url(r.AvatarPath));
}
