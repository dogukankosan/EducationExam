using System.Security.Claims;
using System.Text.RegularExpressions;
using Serilog.Context;

namespace EducationExam.Api.Middleware;

/// <summary>
/// Pushes CorrelationId, ClientIp and RequestPath into the log context for every request.
/// Correlation id is accepted from X-Correlation-Id (validated) or generated, and echoed in the response.
/// </summary>
public sealed partial class RequestLogContextMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";
    private const int MaxPathLength = 400;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[HeaderName].ToString();
        if (string.IsNullOrEmpty(correlationId) || !SafeCorrelationId().IsMatch(correlationId))
            correlationId = Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        var path = context.Request.Path.Value ?? string.Empty;
        if (path.Length > MaxPathLength)
            path = path[..MaxPathLength];

        // UserId is pushed later by UserLogContextMiddleware (after authentication).
        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("ClientIp", context.Connection.RemoteIpAddress?.ToString()))
        using (LogContext.PushProperty("RequestPath", path))
        {
            await next(context);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9-]{8,64}$")]
    private static partial Regex SafeCorrelationId();
}
