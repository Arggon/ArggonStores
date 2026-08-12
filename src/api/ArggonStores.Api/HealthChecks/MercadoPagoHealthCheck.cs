using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ArggonStores.Api.HealthChecks;

public class MercadoPagoHealthCheck : IHealthCheck
{
    private readonly PosSettings _posSettings;

    public MercadoPagoHealthCheck(PosSettings posSettings)
    {
        _posSettings = posSettings;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (!_posSettings.MercadoPago.Enabled)
        {
            return Task.FromResult(HealthCheckResult.Healthy("MercadoPago disabled by configuration."));
        }

        var token = MercadoPago.Config.MercadoPagoConfig.AccessToken;

        if (string.IsNullOrWhiteSpace(token))
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                "MercadoPago AccessToken is not configured."));
        }

        if (IsPlaceholderValue(token))
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                "MercadoPago AccessToken has a placeholder value."));
        }

        return Task.FromResult(HealthCheckResult.Healthy("MercadoPago is configured."));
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
