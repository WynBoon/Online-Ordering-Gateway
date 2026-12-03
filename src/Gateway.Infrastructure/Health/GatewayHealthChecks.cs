using Gateway.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gateway.Infrastructure.Health;

/// <summary>
/// Platform health for App Service Health Check and uptime monitoring — separate from
/// Order Harmony's per-store <c>GET /health</c>, which probes the store's POS. These
/// checks never call a POS: a till being down must not get the gateway instance recycled.
///
/// Hosts map <c>/healthz/live</c> (no checks — the process answers) and
/// <c>/healthz/ready</c> (checks tagged <see cref="ReadyTag"/>).
/// </summary>
public static class GatewayHealthChecks
{
    public const string ReadyTag = "ready";
    public const string LivePath = "/healthz/live";
    public const string ReadyPath = "/healthz/ready";

    public static IHealthChecksBuilder AddGatewayHealthChecks(this IServiceCollection services) =>
        services.AddHealthChecks()
            .AddCheck<SqlReadinessCheck>("sql", HealthStatus.Unhealthy, [ReadyTag], TimeSpan.FromSeconds(5));
}

/// <summary>Gateway database reachable. The exception is kept out of the description so
/// an anonymous endpoint can't leak server names; it is still logged by the health check service.</summary>
public sealed class SqlReadinessCheck(GatewayDbContext db) : IHealthCheck
{
    // SqlClient's pooled connect runs synchronously inside OpenAsync and ignores cancellation
    // (it waits out Connect Timeout, 15s+). Push it to the thread pool and bound it ourselves,
    // otherwise the probe hangs instead of answering 503.
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(4);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connectionString = db.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return HealthCheckResult.Unhealthy("Database not configured");
            }

            // The attempt owns its connection, so if we stop waiting it can finish on its own
            // without touching this request's (soon disposed) DbContext.
            await Task.Run(async () =>
            {
                await using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(CancellationToken.None);
            }, cancellationToken).WaitAsync(ProbeTimeout, cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (TimeoutException ex)
        {
            return HealthCheckResult.Unhealthy("Database timed out", ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Database unreachable", ex);
        }
    }
}
