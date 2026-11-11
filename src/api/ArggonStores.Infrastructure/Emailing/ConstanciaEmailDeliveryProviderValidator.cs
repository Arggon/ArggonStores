using ArggonStores.Application.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// QA MEDIUM / #1206: AcuseEmailDeliveryEnabled or ConstanciaEmailDeliveryEnabled +
/// Email:Provider Off/Log must fail host startup outside Development/Testing.
/// In those environments Off/Log still return non-Delivered outcomes from the sender
/// adapters (so a flag-on local run cannot record a false Delivered).
/// </summary>
public sealed class ConstanciaEmailDeliveryProviderValidator(
    IHostEnvironment environment,
    IOptions<BillingOptions> billing) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        var billingValue = billing.Value;
        if (!billingValue.AcuseEmailDeliveryEnabled && !billingValue.ConstanciaEmailDeliveryEnabled)
            return ValidateOptionsResult.Success;

        if (options.Provider is not (EmailProvider.Off or EmailProvider.Log))
            return ValidateOptionsResult.Success;

        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            return ValidateOptionsResult.Success;

        var flags = new List<string>(2);
        if (billingValue.AcuseEmailDeliveryEnabled)
            flags.Add("Billing:AcuseEmailDeliveryEnabled=true");
        if (billingValue.ConstanciaEmailDeliveryEnabled)
            flags.Add("Billing:ConstanciaEmailDeliveryEnabled=true");

        return ValidateOptionsResult.Fail(
            string.Join(" and ", flags)
            + " require Email:Provider=Acs (or Smtp) outside Development/Testing; "
            + $"Off/Log are not allowed (current Provider={options.Provider}, Environment={environment.EnvironmentName}).");
    }
}
