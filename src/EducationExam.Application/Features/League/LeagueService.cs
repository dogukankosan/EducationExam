using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using EducationExam.Application.Features.Categories;
using Microsoft.Extensions.Caching.Memory;

namespace EducationExam.Application.Features.League;

public interface ILeagueService
{
    Task<LeagueDto> GetLeagueAsync(LeaguePeriod period, int offset, CancellationToken ct);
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

    public async Task<LeagueDto> GetLeagueAsync(LeaguePeriod period, int offset, CancellationToken ct)
    {
        if (!Enum.IsDefined(period))
            period = LeaguePeriod.Weekly;
        offset = period == LeaguePeriod.AllTime ? 0 : Math.Clamp(offset, 0, LeaguePeriods.MaxOffset);

        var now = clock.Now;
        var (start, end) = LeaguePeriods.GetRange(period, offset, now);

        var entries = (await cache.GetOrCreateAsync($"league:{period}:{start:yyyyMMdd}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheDuration;
            e.Size = 1;
            var rows = await league.GetStandingsAsync(start, end, ct);
            return rows.Select(ToEntry).ToList();
        }))!;

        var me = currentUser.UserId is { } id ? entries.FirstOrDefault(x => x.UserId == id) : null;
        var nextReset = offset == 0 && end is not null ? end : null;

        return new LeagueDto(period.ToString(), offset, start, end, offset == 0, nextReset, entries, me);
    }

    public async Task<Result<UserStatsDto>> GetUserStatsAsync(int userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null || (!user.IsActive && !currentUser.IsAdmin))
            return Error.NotFound("Kullanıcı bulunamadı.");

        var weekly = await GetLeagueAsync(LeaguePeriod.Weekly, 0, ct);
        var monthly = await GetLeagueAsync(LeaguePeriod.Monthly, 0, ct);
        var allTime = await GetLeagueAsync(LeaguePeriod.AllTime, 0, ct);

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
            weekly.Entries.FirstOrDefault(x => x.UserId == userId),
            monthly.Entries.FirstOrDefault(x => x.UserId == userId),
            allTime.Entries.FirstOrDefault(x => x.UserId == userId),
            categories, recent);
    }

    private static LeagueEntryDto ToEntry(LeagueRow r) => new(
        (int)r.Rank, r.UserId, r.UserName, r.FullName, r.ExamCount, r.CorrectCount + r.WrongCount,
        r.CorrectCount, r.WrongCount, r.BlankCount, r.Net, r.Score, LeaguePeriods.SuccessRate(r.CorrectCount, r.WrongCount),
        ImageUploads.Url(r.AvatarPath));
}
