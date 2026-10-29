using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Data.Maintenance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace ArggonStores.Api.HealthChecks;

/// <summary>
/// #759: reports Degraded when any #759 index (global payment-id unique index, attention
/// filter, stock-restore backstop) is missing or INVALID (pg_index.indisvalid). Degraded,
/// not Unhealthy: the app keeps working (same-order duplicates are guarded by the row
/// lock), but the backfill-payment-ids job must be run. See docs/runbooks/backfill-payment-ids.md.
/// </summary>
public class PaymentIndexesHealthCheck : IHealthCheck
{
    // Security R2-P3-2 / Data L9: /health is anonymous, so descriptions stay generic and
    // the index names, states and exceptions go to the log only.
    internal const string HealthyDescription = "Payment indexes OK";
    internal const string DegradedDescription = "Payment indexes need attention; see the API logs";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentIndexesHealthCheck> _logger;

    public PaymentIndexesHealthCheck(IServiceScopeFactory scopeFactory, ILogger<PaymentIndexesHealthCheck> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var problems = await FindProblemsAsync(_scopeFactory, cancellationToken);
            if (problems.Count == 0)
            {
                return HealthCheckResult.Healthy(HealthyDescription);
            }

            _logger.LogWarning(
                "#759 payment indexes not valid ({Problems}). Run the backfill-payment-ids DbScripts job (docs/runbooks/backfill-payment-ids.md).",
                string.Join("; ", problems));
            return HealthCheckResult.Degraded(DegradedDescription);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not inspect the #759 payment indexes.");
            return HealthCheckResult.Degraded(DegradedDescription);
        }
    }

    /// <summary>"name: Missing|Invalid" for each index that is not valid.</summary>
    public static async Task<IReadOnlyList<string>> FindProblemsAsync(IServiceScopeFactory scopeFactory, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        using var platformScope = scope.ServiceProvider.GetRequiredService<ITenantContext>()
            .RunAsPlatform("health-payment-indexes");
        var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        if (dbContext.Database.GetDbConnection() is not NpgsqlConnection connection)
        {
            return [];
        }

        await dbContext.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var states = await PaymentIdIndexes.GetStatesAsync(connection, cancellationToken);
            return states.Where(s => s.Value != IndexState.Valid).Select(s => $"{s.Key}: {s.Value}").ToList();
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }
}

/// <summary>Logs a startup warning when the #759 payment indexes are missing or INVALID.</summary>
public sealed class PaymentIndexesStartupCheck : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentIndexesStartupCheck> _logger;

    public PaymentIndexesStartupCheck(IServiceScopeFactory scopeFactory, ILogger<PaymentIndexesStartupCheck> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let startup auto-migrate (#734) finish first.
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            var problems = await PaymentIndexesHealthCheck.FindProblemsAsync(_scopeFactory, stoppingToken);
            if (problems.Count > 0)
            {
                _logger.LogWarning(
                    "#759 payment indexes not valid ({Problems}). Run the backfill-payment-ids DbScripts job (docs/runbooks/backfill-payment-ids.md).",
                    string.Join("; ", problems));
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not check the #759 payment indexes at startup.");
        }
    }
}
