using EducationExam.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EducationExam.Api.Controllers;

/// <summary>
/// Errors from the browser (JS) and from the Web server, written to dbo.Logs like any API log.
/// Anonymous (errors on the login page count too) but behind the API key, size-capped and rate limited.
/// Logged only; nothing here is trusted or acted on.
/// </summary>
[Route("api/client-logs")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.ClientLogs)]
public sealed class ClientLogsController(ILogger<ClientLogsController> logger) : ApiControllerBase
{
    public const int MaxEntries = 20;

    [HttpPost]
    [RequestSizeLimit(64 * 1024)]
    public IActionResult Post([FromBody] ClientLogRequest request)
    {
        foreach (var e in (request.Entries ?? []).Take(MaxEntries))
        {
            var source = e.Source == "web" ? "web" : "browser";
            var level = e.Level == "warning" ? LogLevel.Warning : LogLevel.Error;
            logger.Log(level,
                "Client {ClientSource} error: {ClientMessage} | {ClientUrl} | {ClientStack} | {UserAgent}",
                source, Cut(e.Message, 1000) ?? "(no message)", Cut(e.Url, 500), Cut(e.Stack, 4000), Cut(e.UserAgent, 300));
        }
        return NoContent();
    }

    private static string? Cut(string? value, int max) =>
        string.IsNullOrEmpty(value) ? null : value.Length <= max ? value : value[..max];
}

public sealed record ClientLogRequest(IReadOnlyList<ClientLogEntry>? Entries);

public sealed record ClientLogEntry(string? Source, string? Level, string? Message, string? Url, string? Stack, string? UserAgent);
