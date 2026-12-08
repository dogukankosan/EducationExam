using EducationExam.Application.Abstractions;
using EducationExam.Application.Features.Badges;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>Streaks and badges. Visible to every signed-in user (like league stats).</summary>
[Route("api/badges")]
public sealed class BadgesController(IBadgeService service, ICurrentUser currentUser) : ApiControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Mine(CancellationToken ct) =>
        currentUser.UserId is { } id ? FromResult(await service.GetAsync(id, ct)) : Unauthorized();

    [HttpGet("users/{id:int}")]
    public async Task<IActionResult> OfUser(int id, CancellationToken ct) => FromResult(await service.GetAsync(id, ct));
}
