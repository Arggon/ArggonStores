using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ArggonStores.Api.HealthChecks;









public class MercadoPagoHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopeFactory;

    public MercadoPagoHealthCheck(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            using var platformScope = scope.ServiceProvider.GetRequiredService<ITenantContext>()
                .RunAsPlatform("health-mercadopago");
            var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();


            var enabledStores = await HealthCheckTimeout.RunAsync(ct => dbContext.StoreSettings
                .Where(settings => settings.MercadoPagoEnabled == true)
                .Select(settings => new
                {
                    settings.StoreId,
                    settings.MercadoPagoAccessTokenEncrypted
                })
                .ToListAsync(ct), HealthCheckTimeout.Database, cancellationToken);

            if (enabledStores.Count == 0)
            {
                return HealthCheckResult.Healthy("MercadoPago disabled by per-store configuration.");
            }

            var misconfiguredStores = new List<string>();
            var configuredCount = 0;

            foreach (var store in enabledStores)
            {
                if (string.IsNullOrWhiteSpace(store.MercadoPagoAccessTokenEncrypted))
                {
                    misconfiguredStores.Add($"Store {store.StoreId}: enabled but no access token is configured.");
                    continue;
                }

                try
                {
                    var token = await protector.DecryptAsync(store.MercadoPagoAccessTokenEncrypted, cancellationToken);

                    if (IsPlaceholderValue(token))
                    {
                        misconfiguredStores.Add($"Store {store.StoreId}: access token has a placeholder value.");
                        continue;
                    }

                    configuredCount++;
                }
                catch (Exception)
                {
                    misconfiguredStores.Add($"Store {store.StoreId}: stored access token cannot be decrypted.");
                }
            }

            if (misconfiguredStores.Count > 0)
            {
                return HealthCheckResult.Degraded(
                    $"MercadoPago is misconfigured for {misconfiguredStores.Count} store(s): {string.Join("; ", misconfiguredStores)}");
            }

            return HealthCheckResult.Healthy($"MercadoPago is configured for {configuredCount} store(s).");
        }
        catch (Exception ex)
        {


            return HealthCheckResult.Unhealthy("MercadoPago health check failed", ex);
        }
    }

    private static bool IsPlaceholderValue(string value)
    {
        var trimmed = value.Trim();
        return string.Equals(trimmed, "YOUR_ACCESS_TOKEN", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_ACCESS_TOKEN_HERE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_PUBLIC_KEY", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_PUBLIC_KEY_HERE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_WEBHOOK_SECRET", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "YOUR_WEBHOOK_SECRET_HERE", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("TEST_TOKEN_", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("access_token=", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("xxxxxxxx");
    }
}
