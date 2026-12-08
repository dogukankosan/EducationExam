using System.Net;
using EducationExam.Infrastructure.Security;
using Microsoft.AspNetCore.Mvc;
using Serilog.Context;

namespace EducationExam.Api.Security;

/// <summary>
/// Every /api request must carry a valid X-Api-Key identifying a registered client (web proxy, mobile).
/// Trusted proxies (the Web UI, which adds the key server-side) may pass the real client IP in X-Forwarded-For;
/// it is applied before authentication and rate limiting so per-IP limits and lockouts keep working.
/// </summary>
public sealed class ApiKeyMiddleware(RequestDelegate next, ILogger<ApiKeyMiddleware> logger)
{
    public const string HeaderName = "X-Api-Key";
    private const string ForwardedForHeader = "X-Forwarded-For";

    public async Task InvokeAsync(HttpContext context, IApiKeyValidator validator, IProblemDetailsService problemDetails)
    {
        var path = context.Request.Path;
        if (HttpMethods.IsOptions(context.Request.Method) || !path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var check = await validator.ValidateAsync(context.Request.Headers[HeaderName], context.RequestAborted);
        if (check == ApiKeyCheck.Invalid)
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

        if (check == ApiKeyCheck.ValidTrustedProxy && TryGetForwardedIp(context.Request, out var clientIp))
        {
            context.Connection.RemoteIpAddress = clientIp;
            using (LogContext.PushProperty("ClientIp", clientIp.ToString()))
                await next(context);
            return;
        }

        await next(context);
    }

    /// <summary>The proxy appends the address it saw last, so the last entry is the one it vouches for.</summary>
    private static bool TryGetForwardedIp(HttpRequest request, out IPAddress ip)
    {
        ip = IPAddress.None;
        var header = request.Headers[ForwardedForHeader].ToString();
        if (string.IsNullOrWhiteSpace(header) || header.Length > 500)
            return false;

        var last = header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        if (last is null || !IPAddress.TryParse(last, out var parsed))
            return false;

        ip = parsed.IsIPv4MappedToIPv6 ? parsed.MapToIPv4() : parsed;
        return true;
    }
}
