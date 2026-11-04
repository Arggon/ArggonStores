using ArggonStores.Application.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// QA MEDIUM: ConstanciaEmailDeliveryEnabled + Email:Provider Off/Log must fail host startup
/// outside Development/Testing. In those environments Off/Log still return non-Delivered
/// outcomes from the sender adapters.
/// </summary>
public sealed class ConstanciaEmailDeliveryProviderValidator(
    IHostEnvironment environment,
    IOptions<BillingOptions> billing) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        if (!billing.Value.ConstanciaEmailDeliveryEnabled)
            return ValidateOptionsResult.Success;

        if (options.Provider is not (EmailProvider.Off or EmailProvider.Log))
            return ValidateOptionsResult.Success;

        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            return ValidateOptionsResult.Success;

        return ValidateOptionsResult.Fail(
            "Billing:ConstanciaEmailDeliveryEnabled=true requires Email:Provider=Acs (or Smtp) outside Development/Testing; "
            + $"Off/Log are not allowed (current Provider={options.Provider}, Environment={environment.EnvironmentName}).");
    }
}
