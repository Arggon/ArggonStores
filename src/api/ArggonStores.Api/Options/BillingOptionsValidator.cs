using ArggonStores.Application.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Options;

/// <summary>
/// Startup validation for <see cref="BillingOptions"/> (ValidateOnStart in Program).
/// Legal #1218 item 5: ArrepentimientoAutoRefundEnabled requires ConstanciaViewEnabled.
/// #974 worker-issue-sla: CbteFch service window days must stay within ARCA ±10 (Legal).
/// </summary>
public sealed class BillingOptionsValidator : IValidateOptions<BillingOptions>
{
    /// <summary>ARCA service Factura C max ± calendar days (Legal research 2026-11-09).</summary>
    public const int MaxCbteFchServiceWindowDays = 10;

    /// <summary>Minimum meaningful ± window (0 would accept any past date).</summary>
    public const int MinCbteFchServiceWindowDays = 1;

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

        if (options.PlatformInvoicingCbteFchServiceWindowDays < MinCbteFchServiceWindowDays
            || options.PlatformInvoicingCbteFchServiceWindowDays > MaxCbteFchServiceWindowDays)
        {
            return ValidateOptionsResult.Fail(
                "Billing:PlatformInvoicingCbteFchServiceWindowDays must be between "
                + $"{MinCbteFchServiceWindowDays} and {MaxCbteFchServiceWindowDays} "
                + "(ARCA service ±10 calendar days; contador may tighten, never widen).");
        }

        return ValidateOptionsResult.Success;
    }
}
