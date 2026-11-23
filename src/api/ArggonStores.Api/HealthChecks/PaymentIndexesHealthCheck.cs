using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Data.Maintenance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace ArggonStores.Api.HealthChecks;







public class PaymentIndexesHealthCheck : IHealthCheck
{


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
