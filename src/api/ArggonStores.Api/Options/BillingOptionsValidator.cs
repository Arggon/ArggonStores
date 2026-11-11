using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// Legal #1218 item 5: ArrepentimientoAutoRefundEnabled requires ConstanciaViewEnabled
/// so a decided constancia has a real delivery channel (Mi suscripción).
/// </summary>
public sealed class BillingOptionsValidator : IValidateOptions<BillingOptions>
{
    /// <summary>
    /// Constant startup / validator warning when the tripwire is on and the issuer CUIT
    /// is missing or not 11 digits. Contains no CUIT value.
    /// </summary>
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

            // Empty / invalid CUIT is a warning only (Finance: startup must not fail,
            // because that would take billing down). The daily sweep logs Error and
            // increments billing.monotributo_tripwire.skipped instead of summing.
        }

        return ValidateOptionsResult.Success;
    }

    /// <summary>
    /// Warning when the tripwire is on and the issuer CUIT is missing or not 11 digits
    /// (dashes/spaces stripped via <see cref="MonotributoIssuerCuit.TryNormalize"/>).
    /// Never fails <see cref="Validate"/> / ValidateOnStart.
    /// </summary>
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
