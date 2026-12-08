using EducationExam.Api.Security;
using EducationExam.Application.Features.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

[Route("api/admin")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminDashboardController(IDashboardService service) : ApiControllerBase
{
    /// <summary>Usage totals, daily exams, hardest/easiest questions (cached 60 s).</summary>
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct) => Ok(await service.GetAsync(ct));

    /// <summary>Answer statistics of one question: correct rate and option distribution.</summary>
    [HttpGet("questions/{id:int}/stats")]
    public async Task<IActionResult> QuestionStats(int id, CancellationToken ct) => FromResult(await service.GetQuestionStatsAsync(id, ct));
}
