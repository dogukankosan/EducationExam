using EducationExam.Infrastructure.Security;
using Microsoft.AspNetCore.Mvc;

namespace EducationExam.Api.Security;

/// <summary>
/// Every /api request must carry a valid X-Api-Key identifying a registered client (web, mobile).
/// Note: a key shipped inside a browser app is not a secret; user security relies on JWT + roles.
/// </summary>
public sealed class ApiKeyMiddleware(RequestDelegate next, ILogger<ApiKeyMiddleware> logger)
{
    public const string HeaderName = "X-Api-Key";

    public async Task InvokeAsync(HttpContext context, IApiKeyValidator validator, IProblemDetailsService problemDetails)
    {
        var path = context.Request.Path;
        if (HttpMethods.IsOptions(context.Request.Method) || !path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        if (!await validator.IsValidAsync(context.Request.Headers[HeaderName], context.RequestAborted))
        {
            logger.LogWarning("Request rejected: missing or invalid API key for {Path}", path);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await problemDetails.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Geçersiz istemci anahtarı.",
                    Extensions = { ["code"] = "invalid_api_key" }
                }
            });
            return;
        }

        await next(context);
    }
}
