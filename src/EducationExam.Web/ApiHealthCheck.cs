using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EducationExam.Web;

/// <summary>Web /health: the site is up and can reach the API (whose /health also checks the database).</summary>
public sealed class ApiHealthCheck(IHttpClientFactory httpClientFactory, ILogger<ApiHealthCheck> logger) : IHealthCheck
{
    public const string ClientName = "api-health";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            using var response = await httpClientFactory.CreateClient(ClientName).GetAsync("health", ct);
            if (response.IsSuccessStatusCode)
                return HealthCheckResult.Healthy();
            logger.LogWarning("Health check: API returned {Status}", (int)response.StatusCode);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Health check: API unreachable");
        }
        return HealthCheckResult.Unhealthy();
    }
}
