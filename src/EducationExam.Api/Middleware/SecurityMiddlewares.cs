using System.Security.Claims;
using EducationExam.Infrastructure.Security;
using Serilog.Context;

namespace EducationExam.Api.Middleware;

/// <summary>Security headers for a JSON API.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h.XContentTypeOptions = "nosniff";
            h.XFrameOptions = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            h["Cross-Origin-Resource-Policy"] = "same-site";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            h.Remove("Server");
            return Task.CompletedTask;
        });
        return next(context);
    }
}

/// <summary>Adds the authenticated user id to the log context (runs after authentication).</summary>
public sealed class UserLogContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (int.TryParse(context.User.FindFirstValue(AppClaims.UserId), out var userId))
        {
            using (LogContext.PushProperty("UserId", userId))
                await next(context);
            return;
        }

        await next(context);
    }
}
