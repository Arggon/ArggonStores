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

        if (options.MonotributoTripwireEnabled)
        {
            if (options.MonotributoCapArs <= 0m)
            {
                return ValidateOptionsResult.Fail(
                    "Billing:MonotributoCapArs must be > 0 when MonotributoTripwireEnabled=true.");
            }

            if (string.IsNullOrWhiteSpace(options.MonotributoCapLabel))
            {
                return ValidateOptionsResult.Fail(
                    "Billing:MonotributoCapLabel is required when MonotributoTripwireEnabled=true.");
            }

            if (options.MonotributoWatchRatio <= 0m || options.MonotributoWatchRatio >= 1m)
            {
                return ValidateOptionsResult.Fail(
                    "Billing:MonotributoWatchRatio must be in (0, 1).");
            }

            if (options.MonotributoUrgentRatio <= options.MonotributoWatchRatio
                || options.MonotributoUrgentRatio >= 1m)
            {
                return ValidateOptionsResult.Fail(
                    "Billing:MonotributoUrgentRatio must be > WatchRatio and < 1.");
            }

            if (options.MonotributoExitCapArs < 0m)
            {
                return ValidateOptionsResult.Fail(
                    "Billing:MonotributoExitCapArs cannot be negative (use 0 to disable the regime-exit track).");
            }

            if (options.MonotributoUnitPriceMaxArs <= 0m)
            {
                return ValidateOptionsResult.Fail(
                    "Billing:MonotributoUnitPriceMaxArs must be > 0.");
            }
        }

        return ValidateOptionsResult.Success;
    }
}
