using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ArggonStores.Api.HealthChecks;

public class PostgreSqlHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeSpan _timeout;

    public PostgreSqlHealthCheck(IServiceScopeFactory scopeFactory)
        : this(scopeFactory, HealthCheckTimeout.Database)
    {
    }

    internal PostgreSqlHealthCheck(IServiceScopeFactory scopeFactory, TimeSpan timeout)
    {
        _scopeFactory = scopeFactory;
        _timeout = timeout;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            // Bounds connection open + query (#829 follow-up), not just the command.
            var canConnect = await HealthCheckTimeout.RunAsync(
                ct => dbContext.Database.CanConnectAsync(ct), _timeout, cancellationToken);

            return canConnect
                ? HealthCheckResult.Healthy("PostgreSQL is running")
                : HealthCheckResult.Unhealthy(
                    "PostgreSQL is not reachable",
                    new InvalidOperationException("CanConnectAsync returned false."));
        }
        catch (Exception ex)
        {
            // Issue #791: never put the exception text in the result description.
            return HealthCheckResult.Unhealthy("PostgreSQL is not reachable", ex);
        }
    }
}
