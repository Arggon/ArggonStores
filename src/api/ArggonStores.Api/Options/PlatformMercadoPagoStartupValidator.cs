using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// #973 Slice 3a (T-mp-3): Production + Billing:SubscriptionsEnabled + missing platform
/// token or webhook secret → fail host startup. Non-Production logs Error and continues
/// so flag-off / local paths keep working.
/// </summary>
public sealed class PlatformMercadoPagoStartupValidator : IHostedService
{
    private readonly IHostEnvironment _environment;
    private readonly BillingOptions _billing;
    private readonly PlatformMercadoPagoOptions _platformMp;
    private readonly ILogger<PlatformMercadoPagoStartupValidator> _logger;

    public PlatformMercadoPagoStartupValidator(
        IHostEnvironment environment,
        IOptions<BillingOptions> billing,
        IOptions<PlatformMercadoPagoOptions> platformMp,
        ILogger<PlatformMercadoPagoStartupValidator> logger)
    {
        _environment = environment;
        _billing = billing.Value;
        _platformMp = platformMp.Value;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var missingToken = string.IsNullOrWhiteSpace(_platformMp.AccessToken);
        var missingWebhook = string.IsNullOrWhiteSpace(_platformMp.WebhookSecret);
        if (!missingToken && !missingWebhook)
            return Task.CompletedTask;

        if (!_billing.SubscriptionsEnabled)
            return Task.CompletedTask;

        var detail =
            "Billing:SubscriptionsEnabled is true but platform Mercado Pago secrets are missing. " +
            "Set PlatformMercadoPago:AccessToken (AppHost Parameters:mercadopago-platform-access-token / " +
            "ADO MERCADOPAGO_PLATFORM_ACCESS_TOKEN) and PlatformMercadoPago:WebhookSecret " +
            "(Parameters:mercadopago-webhook-secret / ADO MERCADOPAGO_WEBHOOK_SECRET). " +
            "Never commit values. Missing: " +
            string.Join(", ", new[]
            {
                missingToken ? "AccessToken" : null,
                missingWebhook ? "WebhookSecret" : null,
            }.Where(s => s is not null));

        if (_environment.IsProduction())
            throw new InvalidOperationException(detail);

        _logger.LogError("{Detail}", detail);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
