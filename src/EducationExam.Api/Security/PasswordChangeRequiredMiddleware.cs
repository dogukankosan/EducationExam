using EducationExam.Infrastructure.Security;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Security;

/// <summary>
/// Users flagged MustChangePassword can only reach auth/profile endpoints until they change their password.
/// </summary>
public sealed class PasswordChangeRequiredMiddleware(RequestDelegate next)
{
    private static readonly PathString[] AllowedPrefixes = ["/api/auth"];

    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetails)
    {
        var mustChange = context.User.HasClaim(AppClaims.MustChangePassword, "1");
        var path = context.Request.Path;
        var allowed = AllowedPrefixes.Any(p => path.StartsWithSegments(p)) ||
                      (path.StartsWithSegments("/api/me") && HttpMethods.IsGet(context.Request.Method));

        if (!mustChange || allowed || !path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await problemDetails.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Devam etmek için şifrenizi değiştirmeniz gerekiyor.",
                Extensions = { ["code"] = "password_change_required" }
            }
        });
    }
}
