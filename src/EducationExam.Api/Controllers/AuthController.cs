using EducationExam.Api.Security;
using EducationExam.Application.Features.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EducationExam.Api.Controllers;

[Route("api/auth")]
public sealed class AuthController(IAuthService authService) : ApiControllerBase
{
    /// <summary>Response for clients. Refresh token is only in the body for mobile clients.</summary>
    public sealed record AuthResponse(
        string AccessToken,
        DateTimeOffset AccessTokenExpiresAt,
        string? RefreshToken,
        DateTimeOffset RefreshTokenExpiresAt,
        CurrentUserDto User);

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);
        return result.IsSuccess ? Ok(ToResponse(result.Value)) : Problem(result.Error!);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest? request, CancellationToken ct)
    {
        var token = AuthCookie.IsMobile(Request) ? request?.RefreshToken : Request.Cookies[AuthCookie.Name];
        var result = await authService.RefreshAsync(token, ct);
        if (!result.IsSuccess)
        {
            AuthCookie.Clear(Response);
            return Problem(result.Error!);
        }

        return Ok(ToResponse(result.Value));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest? request, CancellationToken ct)
    {
        var token = AuthCookie.IsMobile(Request) ? request?.RefreshToken : Request.Cookies[AuthCookie.Name];
        await authService.LogoutAsync(token, ct);
        AuthCookie.Clear(Response);
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        FromResult(await authService.GetCurrentUserAsync(ct));

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        var result = await authService.ChangePasswordAsync(request, ct);
        if (result.IsSuccess)
            AuthCookie.Clear(Response);
        return FromResult(result);
    }

    private AuthResponse ToResponse(AuthResult r)
    {
        var mobile = AuthCookie.IsMobile(Request);
        if (!mobile)
            AuthCookie.Set(Response, r.RefreshToken, r.RefreshTokenExpiresAt);

        return new AuthResponse(r.AccessToken, r.AccessTokenExpiresAt, mobile ? r.RefreshToken : null, r.RefreshTokenExpiresAt, r.User);
    }
}
