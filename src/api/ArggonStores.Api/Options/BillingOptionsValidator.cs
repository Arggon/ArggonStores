using ArggonStores.Application.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// Legal #1218 item 5: ArrepentimientoAutoRefundEnabled requires ConstanciaViewEnabled
/// so a decided constancia has a real delivery channel (Mi suscripción).
/// </summary>
public sealed class BillingOptionsValidator : IValidateOptions<BillingOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingOptions options)
    {
        if (options.ArrepentimientoAutoRefundEnabled && !options.ConstanciaViewEnabled)
        {
            return ValidateOptionsResult.Fail(
                "Billing:ArrepentimientoAutoRefundEnabled=true requires Billing:ConstanciaViewEnabled=true "
                + "(decided constancia must be deliverable on Mi suscripción).");
        }

        if (options.ArrepentimientoRefundMaxFailures < 1)
        {
            return ValidateOptionsResult.Fail(
                "Billing:ArrepentimientoRefundMaxFailures must be ≥ 1.");
        }

        return ValidateOptionsResult.Success;
    }
}
