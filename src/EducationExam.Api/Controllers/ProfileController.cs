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

    /// <summary>Uploads/replaces the profile picture (multipart field "file"). Cropped to a square and converted to WebP.</summary>
    [HttpPost("avatar")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 10 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile? file, [FromServices] IAvatarService avatarService, CancellationToken ct)
    {
        if (file is null)
            return Problem(Application.Common.Error.Validation(new Dictionary<string, string[]> { ["File"] = ["Dosya seçilmedi."] }));

        await using var stream = file.OpenReadStream();
        return FromResult(await avatarService.UploadMineAsync(stream, file.Length, ct));
    }

    [HttpDelete("avatar")]
    public async Task<IActionResult> RemoveAvatar([FromServices] IAvatarService avatarService, CancellationToken ct) =>
        FromResult(await avatarService.RemoveMineAsync(ct));
}
