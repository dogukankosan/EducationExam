using EducationExam.Application.Abstractions;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Application.Common;
using Microsoft.Extensions.Logging;

namespace EducationExam.Application.Features.Badges;

public sealed record BadgeDto(
    string Code, string Name, string Description, string Icon, string Color,
    bool Earned, DateTime? EarnedAt, int Progress, int Target);

public sealed record UserBadgesDto(int CurrentStreak, int BestStreak, bool ActiveToday, int SolvedCount, IReadOnlyList<BadgeDto> Badges);

public interface IBadgeService
{
    /// <summary>Streak, totals and the full catalog with earned flags. Missing badges are awarded on the way.</summary>
    Task<Result<UserBadgesDto>> GetAsync(int userId, CancellationToken ct);

    /// <summary>Awards every badge the user now qualifies for; returns only the newly earned ones.</summary>
    Task<IReadOnlyList<BadgeDto>> EvaluateAsync(int userId, CancellationToken ct);
}

public sealed class BadgeService(IBadgeRepository badges, IClock clock, ILogger<BadgeService> logger) : IBadgeService
{
    public async Task<Result<UserBadgesDto>> GetAsync(int userId, CancellationToken ct)
    {
        var stats = await badges.GetStatsAsync(userId, ct);
        if (!stats.UserExists)
            return Error.NotFound("Kullanıcı bulunamadı.");

        var (current, best) = BadgeCatalog.Streaks(stats.ActiveDays, clock.Now);
        var earned = new Dictionary<string, DateTime>(stats.Earned);
        foreach (var code in await AwardAsync(userId, stats, best, ct))
            earned[code] = clock.Now;

        var list = BadgeCatalog.All.Select(b => ToDto(b, stats, best, earned)).ToList();
        var activeToday = stats.ActiveDays.Count > 0 && stats.ActiveDays[0].Date == clock.Now.Date;
        return new UserBadgesDto(current, best, activeToday, stats.SolvedCount, list);
    }

    public async Task<IReadOnlyList<BadgeDto>> EvaluateAsync(int userId, CancellationToken ct)
    {
        var stats = await badges.GetStatsAsync(userId, ct);
        if (!stats.UserExists)
            return [];
        var (_, best) = BadgeCatalog.Streaks(stats.ActiveDays, clock.Now);
        var added = (await AwardAsync(userId, stats, best, ct)).ToHashSet();
        var earned = added.ToDictionary(c => c, _ => clock.Now);
        return BadgeCatalog.All.Where(b => added.Contains(b.Code)).Select(b => ToDto(b, stats, best, earned)).ToList();
    }

    private async Task<IReadOnlyList<string>> AwardAsync(int userId, BadgeStats stats, int bestStreak, CancellationToken ct)
    {
        var due = BadgeCatalog.All
            .Where(b => !stats.Earned.ContainsKey(b.Code) && BadgeCatalog.Progress(b, stats, bestStreak) >= b.Target)
            .Select(b => b.Code)
            .ToList();
        if (due.Count == 0)
            return [];

        var added = await badges.AddAsync(userId, due, clock.Now, ct);
        if (added.Count > 0)
            logger.LogInformation("User {UserId} earned badges {Badges}", userId, string.Join(", ", added));
        return added;
    }

    private static BadgeDto ToDto(BadgeDefinition b, BadgeStats stats, int bestStreak, IReadOnlyDictionary<string, DateTime> earned)
    {
        var has = earned.TryGetValue(b.Code, out var at);
        return new BadgeDto(b.Code, b.Name, b.Description, b.Icon, b.Color, has, has ? at : null,
            has ? b.Target : BadgeCatalog.Progress(b, stats, bestStreak), b.Target);
    }
}
