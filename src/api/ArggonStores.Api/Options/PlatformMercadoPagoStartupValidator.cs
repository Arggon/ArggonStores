using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;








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
        if (!_billing.SubscriptionsEnabled)
            return Task.CompletedTask;

        var problems = new List<string>();

        var missingToken = string.IsNullOrWhiteSpace(_platformMp.AccessToken);
        var missingWebhook = string.IsNullOrWhiteSpace(_platformMp.WebhookSecret);
        if (missingToken)
            problems.Add("AccessToken");
        if (missingWebhook)
            problems.Add("WebhookSecret");


        if (_environment.IsProduction() && !missingToken)
        {
            var token = _platformMp.AccessToken.Trim();
            if (LooksLikeSandboxOrTestToken(token))
                problems.Add("AccessToken(sandbox/TEST)");
            if (_platformMp.UseSandbox)
                problems.Add("UseSandbox");
        }

        if (problems.Count == 0)
            return Task.CompletedTask;

        var detail =
            "Billing:SubscriptionsEnabled is true but platform Mercado Pago configuration is invalid. " +
            "Set PlatformMercadoPago:AccessToken (AppHost Parameters:mercadopago-platform-access-token / " +
            "ADO MERCADOPAGO_PLATFORM_ACCESS_TOKEN) and PlatformMercadoPago:WebhookSecret " +
            "(Parameters:mercadopago-webhook-secret / ADO MERCADOPAGO_WEBHOOK_SECRET). " +
            "In Production the AccessToken must not be a TEST-/sandbox token and UseSandbox must be false. " +
            "Never commit values. Invalid/missing: " +
            string.Join(", ", problems);

        if (_environment.IsProduction())
            throw new InvalidOperationException(detail);

        _logger.LogError("{Detail}", detail);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;




    internal static bool LooksLikeSandboxOrTestToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return false;

        return token.StartsWith("TEST-", StringComparison.OrdinalIgnoreCase)
            || token.StartsWith("TEST_", StringComparison.OrdinalIgnoreCase)
            || token.StartsWith("SANDBOX-", StringComparison.OrdinalIgnoreCase)
            || token.StartsWith("SANDBOX_", StringComparison.OrdinalIgnoreCase);
    }
}
