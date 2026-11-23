using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;





public sealed class BillingOptionsValidator : IValidateOptions<BillingOptions>
{




    public const string IssuerCuitNotConfiguredWarning =
        "Billing:MonotributoIssuerCuit must be an 11-digit CUIT when MonotributoTripwireEnabled=true; "
        + "the tripwire skips the total until it is set. Warning only — startup does not fail.";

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

        if (options.ArrepentimientoRefundInFlightUnknownHours is < 1 or > 720)
        {
            return ValidateOptionsResult.Fail(
                "Billing:ArrepentimientoRefundInFlightUnknownHours must be between 1 and 720.");
        }

        if (options.PlatformInvoicingIssueSlaHours is < 1 or > 168)
        {
            return ValidateOptionsResult.Fail(
                "Billing:PlatformInvoicingIssueSlaHours must be between 1 and 168.");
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






    public static string? GetMonotributoIssuerCuitWarning(BillingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.MonotributoTripwireEnabled)
            return null;
        if (MonotributoIssuerCuit.TryNormalize(options.MonotributoIssuerCuit, out _))
            return null;
        return IssuerCuitNotConfiguredWarning;
    }
}
