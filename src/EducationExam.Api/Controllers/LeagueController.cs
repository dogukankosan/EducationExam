using EducationExam.Application.Features.League;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>League standings and user statistics, visible to every authenticated user (read-only).</summary>
[Route("api/league")]
public sealed class LeagueController(ILeagueService leagueService) : ApiControllerBase
{
    /// <param name="period">Weekly (default), Monthly or AllTime.</param>
    /// <param name="offset">0 = current period, 1 = previous, ...</param>
    /// <param name="pageSize">Default 50, max 100. The caller's own row is always returned in Me.</param>
    [HttpGet]
    public async Task<IActionResult> Standings([FromQuery] LeaguePeriod period = LeaguePeriod.Weekly, [FromQuery] int offset = 0,
        [FromQuery] int? page = null, [FromQuery] int? pageSize = null, CancellationToken ct = default) =>
        Ok(await leagueService.GetLeagueAsync(period, offset, page, pageSize, ct));

    [HttpGet("users/{userId:int}")]
    public async Task<IActionResult> UserStats(int userId, CancellationToken ct) =>
        FromResult(await leagueService.GetUserStatsAsync(userId, ct));
}
