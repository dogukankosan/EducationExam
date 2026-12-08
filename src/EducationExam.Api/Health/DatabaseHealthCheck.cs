using Dapper;
using EducationExam.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EducationExam.Api.Health;

/// <summary>
/// /health: the API is up and the database answers. Result is cached briefly so the public endpoint
/// cannot be used to hammer the database; the response carries no details (only Healthy/Unhealthy).
/// </summary>
public sealed class DatabaseHealthCheck(ISqlConnectionFactory db, ILogger<DatabaseHealthCheck> logger) : IHealthCheck
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static (DateTime At, HealthCheckResult Result)? _last;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (_last is { } last && DateTime.UtcNow - last.At < CacheFor)
            return last.Result;

        HealthCheckResult result;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Timeout);
            await using var c = await db.OpenAsync(cts.Token);
            await c.ExecuteScalarAsync<int>(new CommandDefinition("SELECT 1", cancellationToken: cts.Token));
            result = HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Health check: database unreachable");
            result = HealthCheckResult.Unhealthy();
        }

        _last = (DateTime.UtcNow, result);
        return result;
    }
}
