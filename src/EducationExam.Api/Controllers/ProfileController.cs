using EducationExam.Application.Features.Auth;
using EducationExam.Application.Features.Users;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Controllers;

/// <summary>Current user's own profile. User id always comes from the token.</summary>
[Route("api/me")]
public sealed class ProfileController(IAuthService authService, IUserService userService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        FromResult(await authService.GetCurrentUserAsync(ct));

    [HttpPut("theme")]
    public async Task<IActionResult> UpdateTheme([FromBody] UpdateThemeRequest request, CancellationToken ct) =>
        FromResult(await userService.UpdateMyThemeAsync(request, ct));
}
