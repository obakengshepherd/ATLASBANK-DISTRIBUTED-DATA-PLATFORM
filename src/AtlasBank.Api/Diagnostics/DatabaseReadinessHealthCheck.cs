using AtlasBank.Application.Readiness;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AtlasBank.Api.Diagnostics;

/// <summary>
/// Adapts the Application readiness use case to ASP.NET Core health checks. The descriptions are never written
/// to the HTTP response (the default writer emits only the status word) and carry no connection details.
/// </summary>
internal sealed class DatabaseReadinessHealthCheck(ReadinessService readinessService) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var report = await readinessService.CheckAsync(cancellationToken);

        return report.IsReady
            ? HealthCheckResult.Healthy("PostgreSQL is reachable.")
            : HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");
    }
}
